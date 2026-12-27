using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;

namespace AkaiControl
{
    internal sealed class DisplayInfo
    {
        public string Id, Name;
        public bool Primary;
    }

    internal sealed class AppInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Path { get; set; }
        public bool Foreground { get; set; }
        public string DisplayId, PackagePath;
        public IntPtr Handle;
        public bool Minimized, Front;
        public int ProcessId;
    }

    internal sealed class WindowsApps
    {
        private readonly Dictionary<string, string> names =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly int ownPid = Process.GetCurrentProcess().Id;

        public string Error { get; private set; }

        public WindowsApps() { Error = ""; }

        private sealed class Monitor
        {
            public IntPtr Handle;
            public Rect Bounds;
            public DisplayInfo Info;
        }

        private static string MonitorId(string adapter)
        {
            // Ask for the physical monitor's interface rather than relying on
            // DISPLAY1, DISPLAY2, etc., which can change after docking.
            const int EDD_GET_DEVICE_INTERFACE_NAME = 1, DISPLAY_DEVICE_ACTIVE = 1;
            var device = new DisplayDevice { Size = Marshal.SizeOf(typeof(DisplayDevice)) };
            for (int i = 0; EnumDisplayDevices(adapter, i, ref device, EDD_GET_DEVICE_INTERFACE_NAME); i++)
                if ((device.Flags & DISPLAY_DEVICE_ACTIVE) != 0 && !String.IsNullOrEmpty(device.Id))
                    return device.Id;
            return adapter; // Virtual or remote display with no monitor interface.
        }

        private static List<Monitor> Monitors()
        {
            var monitors = new List<Monitor>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
                delegate(IntPtr handle, IntPtr dc, IntPtr rect, IntPtr data)
                {
                    var m = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                    if (GetMonitorInfo(handle, ref m) && !String.IsNullOrEmpty(m.Device))
                        monitors.Add(new Monitor {
                            Handle = handle, Bounds = m.Bounds,
                            Info = new DisplayInfo { Id = MonitorId(m.Device), Primary = (m.Flags & 1) != 0 }
                        });
                    return true;
                }, IntPtr.Zero);
            monitors.Sort(delegate(Monitor a, Monitor b)
            {
                if (a.Info.Primary != b.Info.Primary) return a.Info.Primary ? -1 : 1;
                int x = a.Bounds.Left.CompareTo(b.Bounds.Left);
                if (x != 0) return x;
                int y = a.Bounds.Top.CompareTo(b.Bounds.Top);
                return y != 0 ? y : StringComparer.OrdinalIgnoreCase.Compare(a.Info.Id, b.Info.Id);
            });
            for (int i = 0; i < monitors.Count; ++i)
            {
                var monitor = monitors[i];
                var main = monitors[0].Bounds;
                var bounds = monitor.Bounds;
                string position = monitor.Info.Primary ? "Primary" :
                    bounds.Right <= main.Left ? "Left" : bounds.Left >= main.Right ? "Right" :
                    bounds.Bottom <= main.Top ? "Above" : "Below";
                monitor.Info.Name = "Screen " + (i + 1) + " \u00b7 " + position;
            }
            return monitors;
        }

        public List<DisplayInfo> Displays()
        {
            return Monitors().ConvertAll(m => m.Info);
        }

        // Z order is significant. Each display has its own frontmost eligible
        // window even while the Deck editor itself has the keyboard focus.
        public List<AppInfo> ScanWindows()
        {
            var monitors = Monitors();
            var results = new List<AppInfo>();
            var occupied = new HashSet<IntPtr>();
            IntPtr foreground = GetForegroundWindow();
            IntPtr desktop = GetShellWindow();
            EnumWindows(delegate(IntPtr window, IntPtr unused)
            {
                if (window == desktop || !IsWindowVisible(window) || !IsWindowEnabled(window)) return true;
                int pid;
                GetWindowThreadProcessId(window, out pid);
                if (pid == ownPid || pid == 0 || GetWindowTextLength(window) == 0) return true;
                const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
                if ((GetWindowLong(window, GWL_EXSTYLE) & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) != 0)
                    return true;
                const int DWMWA_CLOAKED = 14;
                int cloaked;
                if (DwmGetWindowAttribute(window, DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0)
                    return true;

                string path = ImagePath(pid);
                if (path.Length == 0) return true;
                // Older Store applications share a frame host. Match the app
                // process behind the frame, while still activating the frame.
                if (path.EndsWith(@"\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
                {
                    IntPtr child = FindWindowEx(window, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                    if (child == IntPtr.Zero) return true;
                    GetWindowThreadProcessId(child, out pid);
                    path = ImagePath(pid);
                    if (path.Length == 0) return true;
                }
                string id = Path.GetFileNameWithoutExtension(path);
                if (id.Length == 0) return true;
                // A second instance (for example during an upgrade) must not
                // count as the user's front app on its display.
                if (id.Equals("Deck", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        if (FileVersionInfo.GetVersionInfo(path).ProductName == "Deck for APC mini mk2")
                            return true;
                    }
                    catch (IOException) { return true; }
                    catch (UnauthorizedAccessException) { return true; }
                }
                // Explorer also owns the desktop, taskbar and other shell surfaces.
                if (id.Equals("explorer", StringComparison.OrdinalIgnoreCase))
                {
                    var cls = new StringBuilder(128);
                    GetClassName(window, cls, cls.Capacity);
                    if (cls.ToString() != "CabinetWClass" && cls.ToString() != "ExploreWClass") return true;
                }
                // Windows uses the largest overlap, including the pre-minimize
                // rectangle for an iconic window. Skip windows entirely offscreen.
                const int MONITOR_DEFAULTTONULL = 0;
                IntPtr screen = MonitorFromWindow(window, MONITOR_DEFAULTTONULL);
                var monitor = monitors.Find(m => m.Handle == screen);
                if (monitor == null) return true;
                bool minimized = IsIconic(window);
                results.Add(new AppInfo {
                    Id = id, Path = path, Name = DisplayName(path, id),
                    Handle = window, ProcessId = pid, DisplayId = monitor.Info.Id,
                    Foreground = window == foreground, Minimized = minimized,
                    Front = !minimized && occupied.Add(screen)
                });
                return true;
            }, IntPtr.Zero);
            return results;
        }

        private static int CompareNames(AppInfo left, AppInfo right)
        {
            return StringComparer.CurrentCultureIgnoreCase.Compare(left.Name, right.Name);
        }

        private static string ImagePath(int pid)
        {
            const int PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
            IntPtr process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (process == IntPtr.Zero) return "";
            try
            {
                int length = 1024;
                var name = new StringBuilder(length);
                return QueryFullProcessImageName(process, 0, name, ref length) ? name.ToString() : "";
            }
            finally { CloseHandle(process); }
        }

        private string DisplayName(string path, string id)
        {
            string name;
            if (names.TryGetValue(path, out name)) return name;
            try
            {
                var info = FileVersionInfo.GetVersionInfo(path);
                name = info.FileDescription;
                if (String.IsNullOrWhiteSpace(name)) name = info.ProductName;
            }
            catch (Exception) { /* Process may have exited or access may be restricted. */ }
            return names[path] = String.IsNullOrWhiteSpace(name) ? id : name.Trim();
        }

        public bool FocusWindow(AppInfo app)
        {
            // Do not substitute some other window of the same app if this
            // window was closed, moved, or had its native handle recycled.
            if (app == null || !ScanWindows().Exists(a => a.Handle == app.Handle &&
                a.ProcessId == app.ProcessId && String.Equals(a.Id, app.Id, StringComparison.OrdinalIgnoreCase) &&
                String.Equals(a.DisplayId, app.DisplayId, StringComparison.OrdinalIgnoreCase)))
            {
                Error = "This window is no longer available on that screen.";
                return false;
            }
            return Activate(app.Handle);
        }

        private static bool IsActive(IntPtr handle)
        {
            return GetForegroundWindow() == handle && !IsIconic(handle);
        }

        // Foreground activation and restore both complete on the target's UI
        // thread. Bound the wait so an unresponsive app cannot stall the mixer.
        private static bool WaitActive(IntPtr handle, int timeout)
        {
            var timer = Stopwatch.StartNew();
            while (!IsActive(handle))
            {
                if (timer.ElapsedMilliseconds >= timeout) return false;
                System.Threading.Thread.Sleep(5);
            }
            return true;
        }

        private bool Activate(IntPtr handle)
        {
            Error = "";
            if (IsActive(handle)) return true;
            IntPtr previous = GetForegroundWindow();
            int owner;
            int thread = GetWindowThreadProcessId(handle, out owner);
            const int SW_RESTORE = 9;
            if (IsIconic(handle))
            {
                if (!ShowWindowAsync(handle, SW_RESTORE))
                {
                    Error = "Windows could not restore the minimized window.";
                    return false;
                }
                var wait = Stopwatch.StartNew();
                while (IsIconic(handle) && wait.ElapsedMilliseconds < 180)
                    System.Threading.Thread.Sleep(5);
                if (IsActive(handle)) return true;
            }
            if (SameWindow(handle,thread,owner) && SetForegroundWindow(handle) && WaitActive(handle,90)) return true;

            // WinMM input alone doesn't give Deck foreground permission. Only
            // retry this pad gesture while the original window still has focus.
            // VK 0xE8 is unassigned. A release alone types nothing and leaves
            // the user's modifiers, pointer and foreground settings untouched.
            if (GetForegroundWindow() == previous && SameWindow(handle,thread,owner))
            {
                const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 2;
                var input = new InputRecord { Type = INPUT_KEYBOARD, VirtualKey = 0xE8, Flags = KEYEVENTF_KEYUP };
                if (SendInput(1,ref input,Marshal.SizeOf(typeof(InputRecord))) == 1)
                {
                    // Depending on scheduling, the input can be processed just
                    // before or just after the first request. Never retry once
                    // the user has switched to another window.
                    if (GetForegroundWindow()==previous && SameWindow(handle,thread,owner) &&
                        !SetForegroundWindow(handle) && !WaitActive(handle,16) &&
                        GetForegroundWindow()==previous && SameWindow(handle,thread,owner))
                        SetForegroundWindow(handle);
                }
            }
            if (WaitActive(handle,120)) return true;
            Error = "Windows did not switch to this window.";
            return false;
        }

        private static bool SameWindow(IntPtr handle,int thread,int owner)
        {
            int pid;
            return thread!=0 && GetWindowThreadProcessId(handle,out pid)==thread && pid==owner &&
                IsWindowVisible(handle) && IsWindowEnabled(handle);
        }

        // Win64 INPUT, with the KEYBDINPUT member of the union.
        [StructLayout(LayoutKind.Explicit, Size=40)]
        private struct InputRecord
        {
            [FieldOffset(0)] public uint Type;
            [FieldOffset(8)] public ushort VirtualKey;
            [FieldOffset(12)] public uint Flags;
        }
        [DllImport("user32.dll")]
        private static extern uint SendInput(uint count,ref InputRecord input,int size);

        public List<AppInfo> Shortcuts()
        {
            var shortcuts = new List<AppInfo>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var location in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
            {
                string folder = Environment.GetFolderPath(location);
                if (!Local(folder)) continue;
                foreach (string link in Links(folder))
                {
                    string id;
                    string target = ResolveTarget(link, out id);
                    if (target.Length == 0) continue;
                    string name = Path.GetFileNameWithoutExtension(link);
                    if (seen.Add(name + "|" + target))
                        shortcuts.Add(new AppInfo { Id = id, Name = name, Path = link });
                }
            }
            shortcuts.Sort(CompareNames);
            return shortcuts;
        }

        private static IEnumerable<string> Links(string folder)
        {
            FileSystemInfo[] entries;
            try { entries = new DirectoryInfo(folder).GetFileSystemInfos(); }
            catch (UnauthorizedAccessException) { yield break; }
            catch (IOException) { yield break; }
            foreach (var entry in entries)
            {
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if (entry is DirectoryInfo)
                {
                    foreach (string link in Links(entry.FullName)) yield return link;
                }
                else if (entry.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
                    yield return entry.FullName;
            }
        }

        private static bool Local(string path)
        {
            if (String.IsNullOrEmpty(path) || path.Length < 4 || path[1] != ':' ||
                path[2] != '\\' || path.IndexOf(':', 2) != -1) return false;
            const int DRIVE_FIXED = 3, DRIVE_REMOVABLE = 2;
            int drive = GetDriveType(path.Substring(0, 3));
            return drive == DRIVE_FIXED || drive == DRIVE_REMOVABLE;
        }

        public static string ExecutableFor(string path)
        {
            string id;
            return ResolveTarget(path, out id);
        }

        public static string IdFor(string path)
        {
            string id;
            return ResolveTarget(path, out id).Length == 0 ? "" : id;
        }

        // Read shortcut metadata only. Never invoke IShellLink.Resolve, which
        // may show prompts or search the network during discovery.
        private static string ResolveTarget(string path, out string id)
        {
            id = "";
            try
            {
                if (String.IsNullOrEmpty(path)) return "";
                if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Local(path) || !File.Exists(path)) return "";
                    var link = (IShellLinkW)new ShellLink();
                    try
                    {
                        ((IPersistFile)link).Load(path, 0);
                        var raw = new StringBuilder(260);
                        const int SLGP_RAWPATH = 4;
                        if (link.GetPath(raw, raw.Capacity, IntPtr.Zero, SLGP_RAWPATH) != 0) return "";
                        path = Environment.ExpandEnvironmentVariables(raw.ToString());
                        // Squirrel shortcuts launch Update.exe --processStart App.exe.
                        // Use the real process for focus, but keep the link for launch.
                        if (path.EndsWith(@"\Update.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            var args = new StringBuilder(2048);
                            if (link.GetArguments(args, args.Capacity) == 0)
                            {
                                var match = Regex.Match(args.ToString(),
                                    @"(?:^|\s)--processStart(?:\s+|=)""?([^""\\/:]+?)\.exe""?(?:\s|$)",
                                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                                if (match.Success) id = match.Groups[1].Value;
                            }
                        }
                    }
                    finally { Marshal.ReleaseComObject(link); }
                }
                if (!Local(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(path)) return "";
                if (id.Length == 0) id = Path.GetFileNameWithoutExtension(path);
                return Path.GetFullPath(path);
            }
            catch (Exception) { return ""; } // Broken, inaccessible or unsupported link.
        }

        public bool Launch(string path)
        {
            Error = "";
            string target = ExecutableFor(path);
            if (target.Length == 0)
            {
                Error = "Choose an existing local .exe or a shortcut to one.";
                return false;
            }
            try
            {
                // Preserve the selected link's arguments and working directory.
                bool shortcut = path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
                var start = new ProcessStartInfo(shortcut ? Path.GetFullPath(path) : target)
                {
                    WorkingDirectory = Path.GetDirectoryName(target),
                    UseShellExecute = shortcut
                };
                using (Process.Start(start)) { }
                return true;
            }
            catch (Exception ex) { Error = ex.Message; return false; }
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkW
        {
            [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,
                                      int length, IntPtr findData, int flags);
            // Unused slots up to IShellLinkW::GetArguments.
            void GetIDList();
            void SetIDList();
            void GetDescription();
            void SetDescription();
            void GetWorkingDirectory();
            void SetWorkingDirectory();
            [PreserveSig] int GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int length);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MonitorInfo
        {
            public int Size;
            public Rect Bounds, Work;
            public int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DisplayDevice
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
        }

        private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")]
        private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplayDevices(string adapter, int index, ref DisplayDevice device, int flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
        private delegate bool EnumCallback(IntPtr window, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumCallback callback, IntPtr data);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd, int command);
        [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder cls, int maxLength);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr hwnd, IntPtr after, string cls, string name);
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int length);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetDriveType(string root);
    }
}
