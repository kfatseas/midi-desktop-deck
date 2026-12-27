using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AkaiControl
{
    internal sealed class AudioTarget
    {
        public string Id = "", Name = "", Path = "";
        public float Volume;
        public bool Muted;
    }

    internal sealed class PlaybackSession
    {
        public string Id, Path, OutputId;
        public int ProcessId;
        public bool Active;
    }

    internal sealed class AudioSnapshot
    {
        public List<AudioTarget> Outputs = new List<AudioTarget>();
        public List<AudioTarget> Apps = new List<AudioTarget>();
        public List<PlaybackSession> Sessions = new List<PlaybackSession>();
        public string DefaultId = "", Error = "";
    }

    // All Core Audio objects stay on the mixer thread. Only plain snapshots leave it.
    internal sealed class WindowsAudio : IDisposable
    {
        private IMMDeviceEnumerator devices;
        private readonly Dictionary<string, IAudioEndpointVolume> outputs =
            new Dictionary<string, IAudioEndpointVolume>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<ISimpleAudioVolume>> apps =
            new Dictionary<string, List<ISimpleAudioVolume>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> products =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public AudioSnapshot Scan()
        {
            ReleaseControls();
            var snapshot = new AudioSnapshot();
            IMMDeviceCollection list = null;
            try
            {
                if (devices == null) devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                snapshot.DefaultId = ReadDefaultId();
                devices.EnumAudioEndpoints(0, 1, out list); // eRender, DEVICE_STATE_ACTIVE
                int count;
                list.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IMMDevice device = null;
                    try
                    {
                        list.Item(i, out device);
                        ReadOutput(device, snapshot);
                        ReadSessions(device, snapshot);
                    }
                    catch (COMException e)
                    {
                        // An endpoint can disappear halfway through a refresh.
                        snapshot.Error = "An audio device is unavailable (" + e.ErrorCode.ToString("X8") + ").";
                    }
                    finally { Release(device); }
                }
            }
            catch (COMException e)
            {
                snapshot.Error = "Windows audio is unavailable (" + e.ErrorCode.ToString("X8") + ").";
                Release(devices);
                devices = null; // Retry after an audio service restart.
            }
            finally { Release(list); }
            snapshot.Outputs.Sort(ByName);
            snapshot.Apps.Sort(ByName);
            return snapshot;
        }

        private static int ByName(AudioTarget a, AudioTarget b)
        {
            int order = StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
            return order != 0 ? order : StringComparer.OrdinalIgnoreCase.Compare(a.Id, b.Id);
        }

        private string ReadDefaultId()
        {
            IMMDevice current = null;
            try
            {
                devices.GetDefaultAudioEndpoint(0, 1, out current); // eRender, eMultimedia
                string id;
                current.GetId(out id);
                return id;
            }
            catch (COMException) { return ""; }
            finally { Release(current); }
        }

        private void ReadOutput(IMMDevice device, AudioSnapshot snapshot)
        {
            var target = new AudioTarget();
            device.GetId(out target.Id);
            target.Name = FriendlyName(device, target.Id);
            object volume = null;
            try
            {
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                device.Activate(ref iid, 23, IntPtr.Zero, out volume); // CLSCTX_ALL
                var control = (IAudioEndpointVolume)volume;
                control.GetMasterVolumeLevelScalar(out target.Volume);
                control.GetMute(out target.Muted);
                outputs.Add(target.Id, control);
                volume = null; // The dictionary now owns this reference.
                snapshot.Outputs.Add(target);
            }
            finally { Release(volume); }
        }

        private static string FriendlyName(IMMDevice device, string fallback)
        {
            IPropertyStore store = null;
            PropVariant value = new PropVariant();
            try
            {
                device.OpenPropertyStore(0, out store);
                var key = new PropertyKey { Format = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };
                store.GetValue(ref key, out value); // PKEY_Device_FriendlyName
                if (value.Type == 31 && value.Text != IntPtr.Zero)
                    return Marshal.PtrToStringUni(value.Text);
            }
            catch (COMException) { }
            finally
            {
                PropVariantClear(ref value);
                Release(store);
            }
            return fallback;
        }

        private void ReadSessions(IMMDevice device, AudioSnapshot snapshot)
        {
            object manager = null;
            IAudioSessionEnumerator sessions = null;
            try
            {
                Guid iid = typeof(IAudioSessionManager2).GUID;
                device.Activate(ref iid, 23, IntPtr.Zero, out manager);
                string outputId;
                device.GetId(out outputId);
                ((IAudioSessionManager2)manager).GetSessionEnumerator(out sessions);
                int count;
                sessions.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    object session = null;
                    try
                    {
                        sessions.GetSession(i, out session);
                        if (AddSession(session, snapshot, outputId)) session = null; // Owned by apps.
                    }
                    catch (COMException) { } // Sessions may close during enumeration.
                    catch (InvalidCastException) { } // No simple volume control.
                    finally { Release(session); }
                }
            }
            finally
            {
                Release(sessions);
                Release(manager);
            }
        }

        private bool AddSession(object session, AudioSnapshot snapshot, string outputId)
        {
            var control = (IAudioSessionControl2)session;
            int state, pid;
            control.GetState(out state);
            if (state == 2) return false; // Expired. Paused apps can still have an inactive session.
            control.GetProcessId(out pid);
            if (pid == 0) return false; // System sounds
            string path = ProcessPath(pid);
            if (path.Length == 0) return false; // The process has exited or is inaccessible.

            var volume = (ISimpleAudioVolume)session;
            float level;
            bool muted;
            volume.GetMasterVolume(out level);
            volume.GetMute(out muted);
            string id = Path.GetFileNameWithoutExtension(path);
            List<ISimpleAudioVolume> controls;
            if (!apps.TryGetValue(id, out controls))
            {
                controls = new List<ISimpleAudioVolume>();
                apps.Add(id, controls);
                snapshot.Apps.Add(new AudioTarget {
                    Id = id, Path = path, Name = ProductName(path, id), Volume = level, Muted = muted
                });
            }
            else
            {
                // A browser, for example, can have sessions on several devices.
                AudioTarget target = snapshot.Apps.Find(t => StringComparer.OrdinalIgnoreCase.Equals(t.Id, id));
                target.Volume = Math.Max(target.Volume, level);
                target.Muted &= muted;
            }
            snapshot.Sessions.Add(new PlaybackSession {
                Id=id, Path=path, OutputId=outputId, ProcessId=pid, Active=state==1
            });
            controls.Add(volume);
            return true;
        }

        internal static string ProcessPath(int pid)
        {
            IntPtr process = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (process == IntPtr.Zero) return "";
            try
            {
                int size = 32768;
                var path = new StringBuilder(size);
                return QueryFullProcessImageName(process, 0, path, ref size) ? path.ToString() : "";
            }
            finally { CloseHandle(process); }
        }

        private string ProductName(string path, string fallback)
        {
            string product;
            if (!products.TryGetValue(path, out product))
            {
                try { product = FileVersionInfo.GetVersionInfo(path).ProductName; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (System.ComponentModel.Win32Exception) { }
                if (String.IsNullOrWhiteSpace(product)) product = fallback;
                products[path] = product;
            }
            return product;
        }

        public bool SetVolume(string kind, string target, float value)
        {
            if (Single.IsNaN(value) || Single.IsInfinity(value)) return false;
            return Change(kind, target, Math.Max(0f, Math.Min(value, 1f)));
        }

        public bool ToggleMute(string kind, string target)
        {
            return Change(kind, target, null);
        }

        private bool Change(string kind, string target, float? level)
        {
            if (devices == null) return false;
            if (kind == "app")
            {
                List<ISimpleAudioVolume> controls;
                if (!apps.TryGetValue(target ?? "", out controls)) return false;
                bool allMuted = true;
                if (!level.HasValue)
                {
                    foreach (var control in controls)
                    {
                        try
                        {
                            bool muted;
                            control.GetMute(out muted);
                            if (!muted) { allMuted = false; break; }
                        }
                        catch (COMException) { }
                    }
                }
                bool changed = false;
                foreach (var control in controls)
                {
                    try
                    {
                        if (level.HasValue) control.SetMasterVolume(level.Value, IntPtr.Zero);
                        else control.SetMute(!allMuted, IntPtr.Zero);
                        changed = true;
                    }
                    catch (COMException) { }
                }
                return changed;
            }

            // Resolve master again so a pending scan cannot send changes to an old default.
            if (kind == "master")
            {
                string latest = ReadDefaultId();
                // Do not write to a newly selected device using the old device's pickup.
                if (!String.IsNullOrEmpty(target) && !String.Equals(target, latest, StringComparison.OrdinalIgnoreCase)) return false;
                target = latest;
            }
            else if (kind != "output") return false;
            IAudioEndpointVolume output;
            if (!outputs.TryGetValue(target ?? "", out output)) return false;
            try
            {
                if (level.HasValue) output.SetMasterVolumeLevelScalar(level.Value, IntPtr.Zero);
                else
                {
                    bool muted;
                    output.GetMute(out muted);
                    output.SetMute(!muted, IntPtr.Zero);
                }
                return true;
            }
            catch (COMException) { return false; }
        }

        private static void Release(object obj)
        {
            if (obj != null) Marshal.ReleaseComObject(obj);
        }

        private void ReleaseControls()
        {
            foreach (var group in apps.Values)
                foreach (var control in group) Release(control);
            apps.Clear();
            foreach (var control in outputs.Values) Release(control);
            outputs.Clear();
        }

        public void Dispose()
        {
            ReleaseControls();
            Release(devices);
            devices = null;
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey { public Guid Format; public int Id; }
        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct PropVariant
        {
            [FieldOffset(0)] public ushort Type;
            [FieldOffset(8)] public IntPtr Text;
        }
        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PropVariant value);

        // These declarations preserve the native vtable order. Unused slots are
        // placeholders only. The CLR converts failing HRESULTs to exceptions.
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection list);
            void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            void GetCount(out int count);
            void Item(int index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            void Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object value);
            void OpenPropertyStore(int mode, out IPropertyStore store);
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            void GetCount();
            void GetAt();
            void GetValue(ref PropertyKey key, out PropVariant value);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            void RegisterControlChangeNotify();
            void UnregisterControlChangeNotify();
            void GetChannelCount();
            void SetMasterVolumeLevel();
            void SetMasterVolumeLevelScalar(float value, IntPtr context);
            void GetMasterVolumeLevel();
            void GetMasterVolumeLevelScalar(out float value);
            void SetChannelVolumeLevel();
            void SetChannelVolumeLevelScalar();
            void GetChannelVolumeLevel();
            void GetChannelVolumeLevelScalar();
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, IntPtr context);
            void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
        }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            void GetAudioSessionControl();
            void GetSimpleAudioVolume();
            void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            void GetCount(out int count);
            void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
        }

        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            void GetState(out int state);
            void GetDisplayName();
            void SetDisplayName();
            void GetIconPath();
            void SetIconPath();
            void GetGroupingParam();
            void SetGroupingParam();
            void RegisterAudioSessionNotification();
            void UnregisterAudioSessionNotification();
            void GetSessionIdentifier();
            void GetSessionInstanceIdentifier();
            void GetProcessId(out int pid);
        }

        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            void SetMasterVolume(float value, IntPtr context);
            void GetMasterVolume(out float value);
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, IntPtr context);
            void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
        }
    }
}
