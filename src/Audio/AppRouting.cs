using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AkaiControl
{
    // One instance per mixer worker. First use and Dispose must be on that MTA.
    // These are Windows' persisted app preferences, not live stream endpoints.
    internal sealed class AppRouting : IDisposable
    {
        const int Render = 0, ConsoleRole = 0, Multimedia = 1;
        const string PolicyClass = "Windows.Media.Internal.AudioPolicyConfig";
        const string DevicePrefix = @"\\?\SWD#MMDEVAPI#";
        const string RenderSuffix = "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
        const int NoInterface = unchecked((int)0x80004002);

        IntPtr factory;
        SetEndpoint set;
        GetEndpoint get;
        bool initialized, disposed;

        public bool GetOutput(int processId, out string endpointId, out string error)
        {
            endpointId = "";
            error = "";
            try
            {
                EnsurePolicy(processId);
                endpointId = Read(processId, Multimedia);
                return true;
            }
            catch (Exception ex)
            {
                error = "Cannot read the app output. " + ex.Message;
                return false;
            }
        }

        public bool SetOutput(int processId, string endpointId, out string error)
        {
            error = "";
            try
            {
                EnsurePolicy(processId);
                if (endpointId == null || endpointId.IndexOf('\0') >= 0)
                    throw new ArgumentException("Invalid playback device.");
                if (endpointId.Length != 0) CheckOutput(endpointId);

                // Keep the process object alive across both writes. A recycled PID
                // must never receive the second half of a previous app's change.
                using (var process = OpenProcess(0x1000, false, processId))
                {
                    if (process.IsInvalid) throw new InvalidOperationException("The app closed or is inaccessible.");
                    string media = Read(processId, Multimedia);
                    string console = Read(processId, ConsoleRole);
                    // Target ordinary playback only. Calls and input devices keep
                    // their own routing. An empty preference follows the default.
                    bool wroteMedia = false, wroteConsole = false;
                    try
                    {
                        Write(processId, Multimedia, endpointId);
                        wroteMedia = true;
                        Write(processId, ConsoleRole, endpointId);
                        wroteConsole = true;
                        if (!Same(endpointId, Read(processId, Multimedia)) ||
                            !Same(endpointId, Read(processId, ConsoleRole)))
                            throw new InvalidOperationException("Windows did not confirm both playback roles.");
                    }
                    catch (Exception ex)
                    {
                        bool restored = true;
                        if (wroteConsole) restored &= Restore(processId, ConsoleRole, console);
                        if (wroteMedia) restored &= Restore(processId, Multimedia, media);
                        if (!restored)
                            throw new InvalidOperationException(ex.Message + " Check the app in Windows Volume Mixer.");
                        throw;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "Cannot change the app output. " + ex.Message;
                return false;
            }
        }

        static bool Same(string a, string b)
        {
            return String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        bool Restore(int processId, int role, string previous)
        {
            try
            {
                Write(processId, role, previous);
                return Same(previous, Read(processId, role));
            }
            catch (Exception) { return false; }
        }

        string Read(int processId, int role)
        {
            IntPtr path = IntPtr.Zero;
            try
            {
                int hr = get(factory, processId, Render, role, out path);
                // A live process without an audio session can return E_INVALIDARG.
                // That is distinct from a successful read of the default (null).
                if (hr == unchecked((int)0x80070057))
                    throw new InvalidOperationException("No audio session available. Try playing sound in the app.");
                Marshal.ThrowExceptionForHR(hr);
                if (path == IntPtr.Zero) return "";
                int length;
                IntPtr text = WindowsGetStringRawBuffer(path, out length);
                if (length == 0) return "";
                string id = Marshal.PtrToStringUni(text, length);
                if (id.StartsWith(DevicePrefix, StringComparison.OrdinalIgnoreCase))
                    id = id.Substring(DevicePrefix.Length);
                if (id.EndsWith(RenderSuffix, StringComparison.OrdinalIgnoreCase))
                    id = id.Substring(0, id.Length - RenderSuffix.Length);
                return id;
            }
            finally { WindowsDeleteString(path); }
        }

        void Write(int processId, int role, string endpointId)
        {
            IntPtr value = endpointId.Length == 0 ? IntPtr.Zero : HString(DevicePrefix + endpointId + RenderSuffix);
            try { Marshal.ThrowExceptionForHR(set(factory, processId, Render, role, value)); }
            finally { WindowsDeleteString(value); }
        }

        // AudioPolicyConfig can accept a stale or nonexistent device. Check the
        // actual MMDevice state and data flow immediately before changing policy.
        static void CheckOutput(string id)
        {
            // WindowsAudio already declares the managed enumerator coclass.
            // Activate by IID to avoid a second, incompatible CLR wrapper type
            // for the same COM identity when both are used on this worker.
            Guid clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
            Guid iid = typeof(IMMDeviceEnumerator).GUID;
            IMMDeviceEnumerator devices;
            Marshal.ThrowExceptionForHR(CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out devices));
            IMMDevice device = null;
            try
            {
                devices.GetDevice(id, out device);
                int state, flow;
                device.GetState(out state);
                ((IMMEndpoint)device).GetDataFlow(out flow);
                if (state != 1 || flow != Render)
                    throw new InvalidOperationException("Choose a connected playback device.");
            }
            finally
            {
                if (device != null) Marshal.ReleaseComObject(device);
                Marshal.ReleaseComObject(devices);
            }
        }

        void EnsurePolicy(int processId)
        {
            if (disposed) throw new ObjectDisposedException("AppRouting");
            if (processId <= 0) throw new ArgumentException("No running application selected.");
            if (factory != IntPtr.Zero) return;
            if (!initialized)
            {
                Marshal.ThrowExceptionForHR(RoInitialize(1)); // RO_INIT_MULTITHREADED
                initialized = true;
            }

            // This WinRT contract is internal. Request only the known interfaces,
            // never infer the layout from a possibly virtualized OS version.
            // ABI reference: github.com/File-New-Project/EarTrumpet/discussions/1543
            Guid modern = new Guid("ab3d4648-e242-459f-b02f-541c70306324"); // Windows 11
            Guid legacy = new Guid("2a59116d-6c4f-45e0-a74f-707e3fef9258"); // Windows 10 1803+
            IntPtr name = HString(PolicyClass), instance = IntPtr.Zero;
            try
            {
                int hr = RoGetActivationFactory(name, ref modern, out instance);
                if (hr == NoInterface) hr = RoGetActivationFactory(name, ref legacy, out instance);
                if (hr < 0 || instance == IntPtr.Zero)
                    throw new COMException("Per-app routing unavailable on this Windows build (0x" + hr.ToString("X8") + ").", hr);

                // Both IIDs have the same slots after IInspectable's six entries
                // and 19 unrelated policy methods. No global reset is exposed.
                IntPtr table = Marshal.ReadIntPtr(instance);
                set = (SetEndpoint)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table, 25 * IntPtr.Size), typeof(SetEndpoint));
                get = (GetEndpoint)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table, 26 * IntPtr.Size), typeof(GetEndpoint));
                factory = instance;
                instance = IntPtr.Zero;
            }
            finally
            {
                if (instance != IntPtr.Zero) Marshal.Release(instance);
                WindowsDeleteString(name);
            }
        }

        static IntPtr HString(string text)
        {
            IntPtr result;
            Marshal.ThrowExceptionForHR(WindowsCreateString(text, text.Length, out result));
            return result;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (factory != IntPtr.Zero) Marshal.Release(factory);
            if (initialized) RoUninitialize();
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int SetEndpoint(IntPtr self, int pid, int flow, int role, IntPtr path);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int GetEndpoint(IntPtr self, int pid, int flow, int role, out IntPtr path);

        [DllImport("kernel32.dll")]
        static extern SafeProcessHandle OpenProcess(int access, bool inherit, int pid);
        [DllImport("combase.dll")]
        static extern int RoInitialize(int type);
        [DllImport("combase.dll")]
        static extern void RoUninitialize();
        [DllImport("combase.dll")]
        static extern int RoGetActivationFactory(IntPtr name, ref Guid iid, out IntPtr instance);
        [DllImport("combase.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int WindowsCreateString(string text, int length, out IntPtr result);
        [DllImport("combase.dll")]
        static extern IntPtr WindowsGetStringRawBuffer(IntPtr text, out int length);
        [DllImport("combase.dll")]
        static extern int WindowsDeleteString(IntPtr text);

        [DllImport("ole32.dll")]
        static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, int context, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IMMDeviceEnumerator devices);

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints();
            void GetDefaultAudioEndpoint();
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            void Activate();
            void OpenPropertyStore();
            void GetId();
            void GetState(out int state);
        }

        [ComImport, Guid("1BE09788-6894-4089-8586-9A2A6C265AC5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMEndpoint { void GetDataFlow(out int flow); }
    }
}
