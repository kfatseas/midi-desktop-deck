using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;

namespace AkaiControl
{
    internal static class Catalog
    {
        const string Prefix = "appx:";
        // Build a fresh index on the shortcuts worker. Readers never wait on the shell.
        static volatile Dictionary<string, AppInfo> packages =
            new Dictionary<string, AppInfo>(StringComparer.OrdinalIgnoreCase);

        public static List<AppInfo> All(List<AppInfo> shortcuts)
        {
            var next = new Dictionary<string, AppInfo>(StringComparer.OrdinalIgnoreCase);
            try
            {
                ReadPackages(next);
                packages = next;
            }
            catch (Exception)
            {
                // Keep desktop shortcuts and the previous index if Explorer is restarting.
                next = packages;
            }

            var result = new List<AppInfo>(next.Values);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var app in result) seen.Add(app.Id + "\0" + app.Name);
            foreach (var app in shortcuts)
                if (seen.Add(app.Id + "\0" + app.Name)) result.Add(app);
            result.Sort(delegate(AppInfo a, AppInfo b)
            {
                int order = StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
                return order != 0 ? order : StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path);
            });
            return result;
        }

        static void ReadPackages(Dictionary<string, AppInfo> index)
        {
            // AppsFolder is filtered to the current user's Start menu, unlike a
            // list of every installed package and its background components.
            dynamic shell = null, folder = null, items = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true));
                folder = shell.NameSpace("shell:AppsFolder");
                items = folder.Items();
                int count = items.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic item = null;
                    try
                    {
                        item = items.Item(i);
                        if (item == null) continue;
                        string family = item.ExtendedProperty("System.AppUserModel.PackageFamilyName") as string;
                        if (String.IsNullOrEmpty(family)) continue;
                        string aumid = item.Path;
                        if (!aumid.StartsWith(family + "!", StringComparison.OrdinalIgnoreCase)) continue;
                        string root = item.ExtendedProperty("System.AppUserModel.PackageInstallPath") as string;
                        string name = item.Name;
                        string path = Prefix + aumid;
                        index[path] = new AppInfo {
                            Path = path, Name = String.IsNullOrWhiteSpace(name) ? aumid : name,
                            Id = ProcessName(root, aumid.Substring(family.Length + 1)) ?? aumid
                        };
                    }
                    catch (COMException) { } // A single app may have been uninstalled.
                    finally { Release((object)item); }
                }
            }
            finally
            {
                Release((object)items);
                Release((object)folder);
                Release((object)shell);
            }
        }

        // Match mixer and window IDs across package updates. An AUMID can still
        // launch or focus a hosted app even if it has no standalone executable.
        static string ProcessName(string root, string appId)
        {
            if (String.IsNullOrEmpty(root)) return null;
            try
            {
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
                using (var xml = XmlReader.Create(Path.Combine(root, "AppxManifest.xml"), settings))
                {
                    while (xml.Read())
                    {
                        if (xml.NodeType != XmlNodeType.Element || xml.LocalName != "Application" ||
                            !String.Equals(xml.GetAttribute("Id"), appId, StringComparison.OrdinalIgnoreCase)) continue;
                        string exe = xml.GetAttribute("Executable");
                        if (String.IsNullOrEmpty(exe) || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) break;
                        // Spotify registers a migrator that hands off to the player.
                        if (String.Equals(exe, "SpotifyMigrator.exe", StringComparison.OrdinalIgnoreCase) &&
                            File.Exists(Path.Combine(root, "Spotify.exe"))) return "Spotify";
                        return Path.GetFileNameWithoutExtension(exe);
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (XmlException) { }
            return null;
        }

        public static bool IsPackaged(string path)
        {
            return path != null && path.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);
        }

        public static bool Exists(string path)
        {
            return IsPackaged(path) && packages.ContainsKey(path);
        }

        public static string PackageId(int pid)
        {
            IntPtr process = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (process == IntPtr.Zero) return "";
            try
            {
                int size = 256;
                var id = new StringBuilder(size);
                return GetApplicationUserModelId(process, ref size, id) == 0 ? id.ToString() : "";
            }
            finally { CloseHandle(process); }
        }

        public static AppInfo ForProcess(int pid)
        {
            AppInfo app;
            return packages.TryGetValue(Prefix + PackageId(pid), out app) ? app : null;
        }

        public static bool Launch(string path, out string error)
        {
            AppInfo app;
            if (!IsPackaged(path) || !packages.TryGetValue(path, out app))
            {
                error = "This app is not in the Windows Start menu. Refresh the app list.";
                return false;
            }
            IApplicationActivationManager manager = null;
            try
            {
                manager = (IApplicationActivationManager)new ApplicationActivationManager();
                int pid;
                const int NoErrorUI = 2;
                manager.ActivateApplication(app.Path.Substring(Prefix.Length), null, NoErrorUI, out pid);
                error = "";
                return true;
            }
            catch (Exception e)
            {
                error = "Windows could not open " + app.Name + ". " + e.Message;
                return false;
            }
            finally { Release(manager); }
        }

        static void Release(object obj)
        {
            if (obj != null) Marshal.ReleaseComObject(obj);
        }

        [DllImport("kernel32.dll")]
        static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int GetApplicationUserModelId(IntPtr handle, ref int length, StringBuilder id);

        [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
        class ApplicationActivationManager { }

        [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IApplicationActivationManager
        {
            void ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
                                     [MarshalAs(UnmanagedType.LPWStr)] string arguments, int options, out int pid);
        }
    }
}
