using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace AkaiControl
{
    // One owner thread polls and paints the grid. Input events are raised on
    // WinMM's callback thread. Handlers should only enqueue work.
    internal sealed class ApcMidi : IDisposable
    {
        public event Action<int, int> Fader;
        public event Action<int> Pad;
        public event Action<int> PadReleased;
        public event Action<int> Scene;
        public int InputGeneration { get; private set; }
        public bool InputConnected { get { return input != IntPtr.Zero && !lostInput; } }
        public bool OutputConnected { get { return output != IntPtr.Zero; } }
        public string Status { get; private set; }

        readonly MidiInProc callback;
        volatile IntPtr input;
        IntPtr output;
        volatile bool lostInput;
        bool disposed, shiftHeld;
        int inputId = -1, outputId = -1;
        string device;
        int[] lastLights;

        public ApcMidi()
        {
            callback = OnMidi;
            Status = "Looking for APC mini mk2";
        }

        // Port 0 normally has the bare model name. Windows may prepend a
        // device number. Never fall back to MIDIIN2/MIDIOUT2 (Note Mode).
        static readonly Regex PrimaryPort = new Regex(
            @"^(?:\d+\s*-\s*)?(?:Akai(?: Professional)?\s+)?APC\s*mini\s*mk2(?:\s+MIDI\s*1)?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static string PortName(bool isInput, IntPtr indexOrHandle)
        {
            Caps caps;
            uint error = isInput ? midiInGetDevCapsW(indexOrHandle, out caps, 76)
                                 : midiOutGetDevCapsW(indexOrHandle, out caps, 84);
            return error == 0 && caps.Name != null ? caps.Name.Trim() : "";
        }

        static int FindPort(bool isInput, ref string match)
        {
            int count = isInput ? midiInGetNumDevs() : midiOutGetNumDevs();
            for (int id = 0; id < count; ++id)
            {
                string name = PortName(isInput, new IntPtr(id));
                if (match == null ? PrimaryPort.IsMatch(name)
                                  : String.Equals(name, match, StringComparison.OrdinalIgnoreCase))
                {
                    match = name;
                    return id;
                }
            }
            return -1;
        }

        public void Poll()
        {
            if (disposed) return;
            string name = null;
            int id = FindPort(true, ref name);
            // A quick USB reconnect can leave both the old name and the
            // numeric ID in the list while invalidating the open handle.
            if (input != IntPtr.Zero &&
                (lostInput || inputId != id || device != name || PortName(true, input) != name))
            {
                ClosePorts();
                // Publish a disconnect before retrying so fader pickup resets.
                Status = id < 0 ? "APC mini mk2 disconnected" : "Reconnecting to APC mini mk2";
                return;
            }
            if (id < 0)
            {
                Status = "APC mini mk2 disconnected";
                return;
            }

            // Acquire input first. If another program owns the controller,
            // don't change that program's lights.
            if (!InputConnected)
            {
                IntPtr handle;
                int generation = unchecked(InputGeneration + 1);
                uint error = midiInOpen(out handle, id, callback, new IntPtr(generation), 0x30000); // CALLBACK_FUNCTION
                if (error == 0)
                {
                    // Publish the connection identity before midiInStart can deliver notes.
                    InputGeneration = generation;
                    inputId = id;
                    device = name;
                    lostInput = false;
                    input = handle;
                    error = PortName(true, input) == name ? midiInStart(input) : 2;
                }
                if (error != 0)
                {
                    ClosePorts();
                    Status = Error("input", error);
                    return;
                }
            }

            id = FindPort(false, ref name);
            if (OutputConnected && (id != outputId || PortName(false, output) != name))
                CloseOutput();
            if (id < 0)
            {
                Status = "MIDI output missing. Lights unavailable";
                return;
            }
            if (!OutputConnected)
            {
                IntPtr handle;
                uint error = midiOutOpen(out handle, id, IntPtr.Zero, IntPtr.Zero, 0);
                if (error == 0)
                {
                    outputId = id;
                    output = handle;
                    // Recheck the open handle in case IDs changed while opening.
                    if (PortName(false, output) != name) error = 2;
                }
                if (error != 0)
                {
                    CloseOutput();
                    Status = Error("output", error);
                    return;
                }
            }
            Status = device;
        }

        static string Error(string port, uint code)
        {
            return "MIDI " + port + (code == 4 ? " busy. Close other MIDI apps" : " error " + code);
        }

        void OnMidi(IntPtr handle, uint message, IntPtr instance, UIntPtr data, UIntPtr time)
        {
            // A reconnected device may reuse the previous WinMM handle.
            if (handle != input || instance != new IntPtr(InputGeneration)) return;
            if (message == 0x3C2) lostInput = true; // MIM_CLOSE
            if (message != 0x3C3 && message != 0x3CC) return; // MIM_DATA, MIM_MOREDATA
            try { Dispatch(unchecked((int)data.ToUInt64())); }
            catch (Exception) { lostInput = true; } // Never unwind through WinMM.
        }

        // Akai APC mini mk2 Communications Protocol v1.0, pp. 2-4, 15-16.
        internal void Dispatch(int packed)
        {
            int status = packed & 255, key = (packed >> 8) & 255, value = (packed >> 16) & 255;
            if (value > 127) return;
            if (status == 0xB0 && key >= 48 && key <= 56)
            {
                var handler = Fader;
                if (handler != null) handler(key - 48, value);
            }
            // Shift + Scene is reserved for the controller's built-in modes.
            if (key == 0x7A && (status == 0x90 || status == 0x80))
                shiftHeld = status == 0x90 && value > 0;
            if (!shiftHeld && status == 0x90 && key >= 0x70 && key <= 0x77 && value > 0)
            {
                var handler = Scene;
                if (handler != null) handler(key - 0x70); // Top to bottom.
            }
            // Note Off (any velocity) and zero-velocity Note On both release
            // a pad. Exclude Drum Mode (channel 10) on both transitions.
            int type = status & 0xF0;
            if ((type == 0x90 || type == 0x80) && (status & 15) != 9 && key < 64)
            {
                var handler = type == 0x90 && value > 0 ? Pad : PadReleased;
                if (handler != null) handler(key);
            }
        }

        internal static int LedMessage(int note, int color)
        {
            return LedMessage(note, color, false);
        }

        internal static int LedMessage(int note, int color, bool dim)
        {
            return LedLevelMessage(note, color, dim ? 25 : 100);
        }

        public static int LedLevelMessage(int note, int color, int percent)
        {
            if (color == 0 || percent <= 0) return 0x96 | (note << 8);
            int status = 0x90 + Lighting.SolidChannel(percent);
            return status | (note << 8) | (color << 16);
        }

        public void SetLights(int[] palette)
        {
            SetLights(palette, null);
        }

        public void SetLights(int[] palette, bool[] dim)
        {
            if (dim == null) { SetLevels(palette, null); return; }
            if (dim.Length != 64) throw new ArgumentException("Expected 64 brightness flags.");
            var levels = new int[64];
            for (int i = 0; i < 64; ++i) levels[i] = dim[i] ? 25 : 100;
            SetLevels(palette, levels);
        }

        public void SetLevels(int[] palette, int[] percentages)
        {
            if (!OutputConnected || !InputConnected) return;
            if (palette == null || palette.Length != 64) throw new ArgumentException("Expected 64 pad colors.");
            if (percentages != null && percentages.Length != 64) throw new ArgumentException("Expected 64 brightness levels.");
            for (int i = 0; i < 64; ++i)
                if (palette[i] < 0 || palette[i] > 127) throw new ArgumentOutOfRangeException("palette");

            uint error = 0;
            if (lastLights == null)
            {
                error = Introduce();
                lastLights = new int[64];
            }
            for (int i = 0; error == 0 && i < 64; ++i)
            {
                // Cache the whole packet so a brightness change alone repaints.
                int message = LedLevelMessage(i, palette[i], percentages == null ? 100 : percentages[i]);
                if (message == lastLights[i]) continue;
                error = midiOutShortMsg(output, message);
                if (error == 0) lastLights[i] = message;
            }
            if (error != 0)
            {
                CloseOutput();
                Status = Error("output", error);
            }
        }

        // Akai's application introduction, sent only before first LED use.
        // Firmware replies with fader positions as SysEx. Never treat those
        // positions as actual movement or apply them to Windows at startup.
        uint Introduce()
        {
            byte[] intro = { 0xF0, 0x47, 0x7F, 0x4F, 0x60, 0, 4, 0, 1, 0, 0, 0xF7 };
            // Packed MIDIHDR contains 12 pointer-sized fields and 4 DWORDs.
            int size = 12 * IntPtr.Size + 16;
            IntPtr header = Marshal.AllocHGlobal(size + intro.Length);
            bool prepared = false;
            try
            {
                Marshal.Copy(new byte[size], 0, header, size);
                Marshal.Copy(intro, 0, header + size, intro.Length);
                Marshal.WriteIntPtr(header, header + size);
                Marshal.WriteInt32(header, IntPtr.Size, intro.Length);
                Marshal.WriteInt32(header, IntPtr.Size + 4, intro.Length);
                uint error = midiOutPrepareHeader(output, header, size);
                if (error != 0) return error;
                prepared = true;
                error = midiOutLongMsg(output, header, size);
                // Some WinMM drivers complete asynchronously. Don't free
                // the packet until the driver relinquishes the buffer.
                uint result;
                for (int retry = 0; ; ++retry)
                {
                    result = midiOutUnprepareHeader(output, header, size);
                    if (result != 65 || retry >= 60) break; // MIDIERR_STILLPLAYING
                    if (retry == 50) midiOutReset(output);
                    Thread.Sleep(2);
                }
                // Only STILLPLAYING means the driver may still use the
                // packet. Invalid handles after unplugging own no buffers.
                prepared = result == 65;
                return error != 0 ? error : result;
            }
            finally
            {
                if (!prepared) Marshal.FreeHGlobal(header);
            }
        }

        void CloseOutput()
        {
            if (OutputConnected)
            {
                if (lastLights != null)
                    for (int i = 0; i < 64; ++i)
                        if ((lastLights[i] >> 16) != 0) midiOutShortMsg(output, LedMessage(i, 0));
                midiOutClose(output);
            }
            output = IntPtr.Zero;
            outputId = -1;
            lastLights = null;
        }

        void ClosePorts()
        {
            IntPtr handle = input;
            input = IntPtr.Zero;
            if (handle != IntPtr.Zero)
            {
                midiInStop(handle);
                midiInClose(handle);
                GC.KeepAlive(callback);
            }
            inputId = -1;
            shiftHeld = false;
            lostInput = false;
            device = null;
            CloseOutput();
        }

        public void Dispose()
        {
            disposed = true;
            ClosePorts();
            Status = "Disconnected";
        }

        // Common prefix of MIDIINCAPSW (76 bytes) and MIDIOUTCAPSW (84).
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Size = 84)]
        struct Caps
        {
            public ushort Manufacturer, Product;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        }
        delegate void MidiInProc(IntPtr handle, uint message, IntPtr instance, UIntPtr data, UIntPtr time);
        const string WinMM = "winmm.dll";
        [DllImport(WinMM)] static extern int midiInGetNumDevs();
        [DllImport(WinMM)] static extern int midiOutGetNumDevs();
        [DllImport(WinMM)] static extern uint midiInGetDevCapsW(IntPtr id, out Caps caps, int size);
        [DllImport(WinMM)] static extern uint midiOutGetDevCapsW(IntPtr id, out Caps caps, int size);
        [DllImport(WinMM)] static extern uint midiInOpen(out IntPtr handle, int id, MidiInProc proc, IntPtr instance, uint flags);
        [DllImport(WinMM)] static extern uint midiInStart(IntPtr handle);
        [DllImport(WinMM)] static extern uint midiInStop(IntPtr handle);
        [DllImport(WinMM)] static extern uint midiInClose(IntPtr handle);
        [DllImport(WinMM)] static extern uint midiOutOpen(out IntPtr handle, int id, IntPtr proc, IntPtr instance, uint flags);
        [DllImport(WinMM)] static extern uint midiOutShortMsg(IntPtr handle, int message);
        [DllImport(WinMM)] static extern uint midiOutPrepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport(WinMM)] static extern uint midiOutLongMsg(IntPtr handle, IntPtr header, int size);
        [DllImport(WinMM)] static extern uint midiOutUnprepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport(WinMM)] static extern uint midiOutReset(IntPtr handle);
        [DllImport(WinMM)] static extern uint midiOutClose(IntPtr handle);
    }
}
