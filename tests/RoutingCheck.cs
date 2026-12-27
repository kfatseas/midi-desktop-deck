using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace AkaiControl
{
    // Only the uniquely named player changes policy, and only for its own PID.
    // The observer runs under a separate executable identity because Windows
    // can report the player's preferred device as its own default.
    internal static class RoutingCheck
    {
        static readonly string Self = typeof(RoutingCheck).Assembly.Location;

        // Ask Windows for the player's default each time. Never pass the
        // expected device to the renderer or address a device by ID.
        sealed class SilentStream : IDisposable
        {
            IAudioClient client;
            bool started;

            public void Start()
            {
                var clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
                Guid iid = typeof(IMMDeviceEnumerator).GUID;
                IMMDeviceEnumerator devices;
                Marshal.ThrowExceptionForHR(CoCreateInstance(ref clsid,IntPtr.Zero,1,ref iid,out devices));
                IMMDevice device = null;
                IAudioRenderClient render = null;
                IntPtr format = IntPtr.Zero;
                try
                {
                    devices.GetDefaultAudioEndpoint(0,1,out device); // Render, multimedia
                    iid = typeof(IAudioClient).GUID;
                    device.Activate(ref iid,23,IntPtr.Zero,out client);
                    client.GetMixFormat(out format);
                    client.Initialize(0,0,10000000,0,format,IntPtr.Zero); // Shared, one second
                    uint frames;
                    client.GetBufferSize(out frames);
                    iid = typeof(IAudioRenderClient).GUID;
                    client.GetService(ref iid,out render);
                    IntPtr data;
                    render.GetBuffer(frames,out data);
                    render.ReleaseBuffer(frames,2); // AUDCLNT_BUFFERFLAGS_SILENT
                    client.Start();
                    started = true;
                }
                finally
                {
                    Marshal.FreeCoTaskMem(format);
                    if (render != null) Marshal.ReleaseComObject(render);
                    if (device != null) Marshal.ReleaseComObject(device);
                    Marshal.ReleaseComObject(devices);
                }
            }

            public void Dispose()
            {
                if (client == null) return;
                try { if (started) client.Stop(); }
                finally { Marshal.ReleaseComObject(client); client = null; started = false; }
            }
        }

        [DllImport("ole32.dll")]
        static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, int context, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IMMDeviceEnumerator devices);

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints();
            void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            void Activate(ref Guid iid, int context, IntPtr parameters, out IAudioClient client);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            void Initialize(int share, int flags, long duration, long period, IntPtr format, IntPtr session);
            void GetBufferSize(out uint frames);
            void GetStreamLatency();
            void GetCurrentPadding();
            void IsFormatSupported();
            void GetMixFormat(out IntPtr format);
            void GetDevicePeriod();
            void Start();
            void Stop();
            void Reset();
            void SetEventHandle();
            void GetService(ref Guid iid, out IAudioRenderClient render);
        }

        [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioRenderClient
        {
            void GetBuffer(uint frames, out IntPtr data);
            void ReleaseBuffer(uint frames, uint flags);
        }

        static bool Same(string a, string b)
        {
            return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);
        }

        // A stopped stream can leave an inactive session on the old endpoint.
        // Only active sessions from this exact temporary process count.
        static bool WaitForStream(WindowsAudio mixer, int pid, string endpoint)
        {
            var time = Stopwatch.StartNew();
            int consecutive = 0;
            string status = "";
            do
            {
                var snapshot = mixer.Scan();
                var own = snapshot.Sessions.FindAll(s => s.ProcessId == pid && Same(s.Path,Self));
                var active = own.FindAll(s => s.Active);
                bool matches = endpoint == null ? active.Count == 0 :
                    active.Count > 0 && active.TrueForAll(s => Same(s.OutputId,endpoint));
                consecutive = matches && snapshot.Error == "" ? consecutive + 1 : 0;
                status = String.Format("active {0}, inactive {1}, expected active {2}, process default matches {3}",
                    active.Count,own.Count-active.Count,active.FindAll(s => Same(s.OutputId,endpoint)).Count,
                    Same(snapshot.DefaultId,endpoint));
                if (consecutive >= 2)
                {
                    if (endpoint != null) Console.WriteLine("INFO  " + status);
                    return true;
                }
                Thread.Sleep(100);
            } while (time.ElapsedMilliseconds < 3000);
            Console.WriteLine("INFO  " + status);
            return false;
        }

        static void FreshStream(WindowsAudio mixer, int pid, SilentStream stream, string endpoint, string step)
        {
            stream.Dispose();
            if (!WaitForStream(mixer,pid,null)) throw new Exception("Test playback did not stop.");
            stream.Start();
            if (!WaitForStream(mixer,pid,endpoint)) throw new Exception(step + " failed.");
            Console.WriteLine("PASS  " + step);
        }

        static string Read(AppRouting policy, int pid)
        {
            string value, error;
            if (!policy.GetOutput(pid,out value,out error)) throw new Exception("Read failed. " + error);
            return value;
        }

        static void SetAndCheck(AppRouting policy, int pid, string output, string step)
        {
            string error;
            if (!policy.SetOutput(pid,output,out error)) throw new Exception(step + " failed. " + error);
            if (!Same(Read(policy,pid),output)) throw new Exception(step + " did not persist.");
            Console.WriteLine("PASS  " + step);
        }

        static void Play(WindowsAudio mixer)
        {
            int pid = Process.GetCurrentProcess().Id;
            var before = mixer.Scan();
            var other = before.Outputs.Find(o => !Same(o.Id,before.DefaultId));
            if (String.IsNullOrEmpty(before.DefaultId) || other == null)
                throw new Exception("This test needs a default output and a second active playback device.");

            using (var stream = new SilentStream())
            {
                FreshStream(mixer,pid,stream,before.DefaultId,"Start on the Windows default");
                using (var policy = new AppRouting())
                {
                    string original = Read(policy,pid);
                    try
                    {
                        SetAndCheck(policy,pid,other.Id,"Select an alternate output");
                        FreshStream(mixer,pid,stream,other.Id,"Fresh stream on selected output");
                        Thread.Sleep(300); // Let the independent observer sample during the override.
                        SetAndCheck(policy,pid,"","Reset to the Windows default");
                        FreshStream(mixer,pid,stream,before.DefaultId,"Fresh stream on Windows default after reset");
                    }
                    finally
                    {
                        SetAndCheck(policy,pid,original,"Restore original player preference");
                    }
                }
            }
        }

        static void Observe(WindowsAudio mixer, string player)
        {
            string baseline = mixer.Scan().DefaultId;
            if (String.IsNullOrEmpty(baseline)) throw new Exception("No Windows default output.");
            using (var child = Process.Start(new ProcessStartInfo(player) { UseShellExecute = false }))
            {
                bool changed = false;
                do
                {
                    changed |= !Same(mixer.Scan().DefaultId,baseline);
                } while (!child.WaitForExit(100));
                if (changed || !Same(mixer.Scan().DefaultId,baseline))
                    throw new Exception("The Windows default output changed during the test.");
                Console.WriteLine("PASS  Windows default output unchanged");
                if (child.ExitCode != 0) throw new Exception("The isolated routing check failed.");
            }
        }

        [MTAThread]
        static int Main()
        {
            try
            {
                const string prefix = "APC-Routing-";
                string name = Path.GetFileNameWithoutExtension(Self);
                bool observer = name.EndsWith("-observer",StringComparison.Ordinal);
                if (observer) name = name.Substring(0,name.Length - "-observer".Length);
                Guid suffix;
                if (!name.StartsWith(prefix,StringComparison.Ordinal) ||
                    !Guid.TryParseExact(name.Substring(prefix.Length),"N",out suffix) ||
                    !Same(Self,Path.GetFullPath(Path.Combine(Path.GetTempPath(),Path.GetFileName(Self)))))
                    throw new Exception("Use tests/routing.ps1 to create an isolated test process.");
                using (var mixer = new WindowsAudio())
                {
                    if (observer) Observe(mixer,Path.Combine(Path.GetDirectoryName(Self),name + ".exe"));
                    else Play(mixer);
                }
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
        }
    }
}
