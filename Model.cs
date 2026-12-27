using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace AkaiControl
{
    // All persistent IDs survive process restarts. A fader link is zero-based.
    public sealed class Binding
    {
        public string Kind = "", Id = "", Name = "", Path = "", Label = "";
        public int Color = 37;
        public Binding Copy() { return (Binding)MemberwiseClone(); }
        [ScriptIgnore] public string Title { get { return String.IsNullOrWhiteSpace(Label) ? Name : Label; } }
        [ScriptIgnore] public bool Empty { get { return String.IsNullOrEmpty(Kind); } }

        internal static Binding App(string kind, AppInfo app, int color)
        {
            return new Binding { Kind = kind, Id = app.Id, Name = app.Name, Path = app.Path, Color = color };
        }

        internal static Binding Audio(string kind, AudioTarget target)
        {
            return new Binding { Kind = kind, Id = target.Id, Name = target.Name, Path = target.Path };
        }

        public static Binding Master()
        {
            return new Binding { Kind = "master", Name = "Master" };
        }

        public static Binding Mute(int index)
        {
            return new Binding { Kind = "mute", Id = index.ToString(), Name = "Fader " + (index + 1), Color = 33 };
        }
    }

    public sealed partial class Profile
    {
        public string Name = "Everyday";
        public Binding[] Faders = EmptyBindings(9), Pads = EmptyBindings(64);
        public bool Pickup = true;
        private static Binding[] EmptyBindings(int n)
        {
            return Enumerable.Range(0,n).Select(i => new Binding()).ToArray();
        }
        public Profile Copy()
        {
            return new Profile { Name = Name, Pickup = Pickup,
                                 RowLights=RowLights.Select(x=>x.Copy()).ToArray(),
                                 PadLights=PadLights.Select(x=>x==null ? null : x.Copy()).ToArray(), ScreensInitialized=ScreensInitialized, Rows=Rows.Select(x=>x.Copy()).ToArray(), Faders = Faders.Select(x => x.Copy()).ToArray(),
                                 Pads = Pads.Select(x => x.Copy()).ToArray() };
        }
        public Binding Linked(Binding pad)
        {
            int i;
            return pad.Kind == "mute" && Int32.TryParse(pad.Id, out i) && i >= 0 && i < 9 ? Faders[i] : pad;
        }
        internal static Profile Starter(AudioSnapshot audio, List<AppInfo> windows, List<AppInfo> shortcuts = null)
        {
            var profile = new Profile();
            // Match exact shortcut names so utilities such as VLC's reset command
            // never become starter launch actions.
            var candidates = new List<AppInfo>(windows);
            if (shortcuts != null)
                candidates.AddRange(shortcuts.Where(x => (Same(x.Id,"Discord") && Same(x.Name,"Discord")) ||
                    (Same(x.Id,"vlc") && Same(x.Name,"VLC media player")) ||
                    (Same(x.Id,"Spotify") && Same(x.Name,"Spotify"))));
            var outputs = audio.Outputs.OrderByDescending(t => Same(t.Id,audio.DefaultId))
                .ThenBy(t => t.Name,StringComparer.CurrentCultureIgnoreCase).Take(8);
            int i = 0;
            foreach (var t in outputs) profile.Faders[i++] = Binding.Audio("output",t);
            var appOrder = new[] {"chrome","Spotify","msedge","Discord","VLC","firefox","ChatGPT","Teams","Steam","Zoom"};
            foreach (var t in audio.Apps.Where(t => Rank(t.Id,appOrder)<99).OrderBy(t => Rank(t.Id,appOrder)))
            {
                if (i == 8) break;
                profile.Faders[i++] = Binding.Audio("app",t);
            }
            foreach (var id in appOrder)
            {
                if (i == 8) break;
                var w = candidates.FirstOrDefault(x => Same(x.Id,id));
                if (w != null && !profile.Faders.Any(f => f.Kind == "app" && Same(f.Id,id)))
                    profile.Faders[i++] = Binding.App("app", w, 37);
            }
            profile.Faders[8] = Binding.Master();
            for (i = 0; i < 8; ++i)
                if (!profile.Faders[i].Empty) profile.Pads[i] = Binding.Mute(i);
            profile.Pads[15] = Binding.Mute(8);
            int[] colors = {37,48,9,53,13,41,33,116};
            i = 0;
            foreach (var id in new [] {"chrome","msedge","ChatGPT","Spotify","Discord","vlc","firefox","Code","WindowsTerminal","ShareX","notepad","calc","CalculatorApp","explorer"})
            {
                if (i >= 8) break;
                var app = candidates.FirstOrDefault(x => Same(x.Id,id));
                if (app == null) continue;
                // Only known desktop apps are opened on demand. Other buttons focus a running window.
                bool open = new [] {"chrome","msedge","firefox","Spotify","Discord","vlc","notepad","explorer"}.Any(x => Same(x,id))
                    && File.Exists(app.Path);
                profile.Pads[56+i] = Binding.App(open ? "open" : "focus",app,colors[i]);
                i++;
            }
            return profile;
        }
        private static int Rank(string text, string[] order)
        {
            var i = Array.FindIndex(order, s => text.IndexOf(s,StringComparison.OrdinalIgnoreCase) >= 0);
            return i < 0 ? 99 : i;
        }
        public static bool Same(string a, string b) { return String.Equals(a,b,StringComparison.OrdinalIgnoreCase); }
    }

    public sealed class Settings
    {
        public int Version = 1, Current = 0;
        public List<Profile> Profiles = new List<Profile>();
        [ScriptIgnore] public Profile Active { get { return Profiles[Current]; } }
        public static readonly string FileName = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),"APC Deck","profiles.json");

        public static Settings Load(string file)
        {
            if (!File.Exists(file)) return null;
            var data = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(file));
            if (data == null || data.Version != 1 || data.Profiles == null || data.Current < 0 || data.Current >= data.Profiles.Count)
                throw new InvalidDataException("Invalid profile list.");
            foreach (var p in data.Profiles)
            {
                if (p == null || p.Faders == null || p.Faders.Length != 9 || p.Pads == null || p.Pads.Length != 64 ||
                    p.Rows==null || p.Rows.Length!=8 || p.Faders.Concat(p.Pads).Concat(p.Rows).Any(b => b == null || b.Kind == null || b.Id == null || b.Name == null || b.Path == null || b.Color < 1 || b.Color > 127))
                    throw new InvalidDataException("Invalid control mappings.");
                p.ValidateLighting();
            }
            return data;
        }

        public void Save(string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + ".tmp";
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(this));
            if (File.Exists(file)) File.Replace(temp, file, file + ".bak");
            else File.Move(temp,file);
        }
    }

    internal sealed class Pickup
    {
        public int Position = -1;
        public bool Caught;
        public string Target;
        public float LastVolume = -1;
        public void Reset()
        {
            Caught = false;
            LastVolume = -1;
            Position = -1;
            Target = null;
        }
        public void Observe(Binding binding, AudioTarget item)
        {
            if (item == null) { Reset(); return; }
            string key = binding.Kind + "/" + item.Id;
            if (!Profile.Same(key,Target)) Reset();
            else if (Caught && Math.Abs(LastVolume - item.Volume) > 0.02) Caught = false;
            Target = key;
            LastVolume = item.Volume;
        }
        public bool Accept(int value, bool enabled)
        {
            if (Target == null) return false;
            float target = LastVolume * 127;
            bool crossed = Position >= 0 && (Position - target) * (value - target) <= 0;
            Position = value;
            if (!enabled || crossed || Math.Abs(target - value) <= 2) Caught = true;
            if (Caught) LastVolume = value / 127f;
            return Caught;
        }
    }

    internal sealed partial class Live
    {
        public AudioSnapshot Audio;
        public List<AppInfo> Windows = new List<AppInfo>();
        public List<AppInfo> Shortcuts = new List<AppInfo>();
        public bool Input, Output, Paused, Learn;
        public HashSet<string> Launchable;
        public string Device = "", Message = "";
        public int[] Positions = new int[9];
        public bool[] Waiting = new bool[9];

        public AudioTarget Resolve(Binding b)
        {
            if (b.Kind=="follow")
            {
                var app=Front(b.Id);
                return app==null ? null : Audio.Apps.FirstOrDefault(t=>Profile.Same(t.Id,app.Id));
            }
            if (b.Kind == "master" || b.Kind == "muteMaster")
                return Audio.Outputs.FirstOrDefault(t => Profile.Same(t.Id,Audio.DefaultId));
            if (b.Kind == "output" || b.Kind == "muteOutput")
                return Audio.Outputs.FirstOrDefault(t => Profile.Same(t.Id,b.Id));
            if (b.Kind == "app" || b.Kind == "muteApp")
                return Audio.Apps.FirstOrDefault(t => Profile.Same(t.Id,b.Id));
            return null;
        }
        // A shortcut can point at several windows. Preserve Z order within each
        // group and never substitute a different known app in a shared host.
        internal static AppInfo ShortcutWindow(Binding b,List<AppInfo> windows)
        {
            if (b.Kind!="open" && b.Kind!="focus") return null;
            bool packaged=Catalog.IsPackaged(b.Path);
            AppInfo best=null;
            int rank=-1;
            foreach (var w in windows)
            {
                bool exact=packaged && Profile.Same(w.PackagePath,b.Path);
                if (!exact && (String.IsNullOrEmpty(b.Id) || !Profile.Same(b.Id,w.Id) ||
                    (packaged && Catalog.IsPackaged(w.PackagePath) && w.PackagePath.Length>5))) continue;
                int score=(exact ? 3 : 0) + (w.Foreground ? 2 : w.Minimized ? 0 : 1);
                if (score>rank) { best=w; rank=score; }
            }
            return best;
        }

        public AppInfo FindWindow(Binding b)
        {
            if (b.Kind=="open" || b.Kind=="focus") return ShortcutWindow(b,Windows);
            return Windows.FirstOrDefault(x => Profile.Same(x.Id,b.Id) || (Catalog.IsPackaged(b.Path) && Profile.Same(x.PackagePath,b.Path)));
        }

        // Resolve from the current profile on every refresh. Audio can outlive
        // the window, so the executable ID alone is enough for desktop apps.
        public int AppShortcut(Profile p,Binding binding)
        {
            var b=p.Linked(binding);
            if (b.Kind=="follow") return p.ShortcutNote(Front(b.Id));
            if (b.Kind!="app" && b.Kind!="muteApp" && b.Kind!="open" &&
                b.Kind!="launch" && b.Kind!="focus") return -1;
            if (Catalog.IsPackaged(b.Path)) return p.ShortcutNote(b.Id,b.Path);
            var app=FindWindow(b);
            return p.ShortcutNote(b.Id,app==null ? null : app.PackagePath);
        }

        public int AudioPadColor(Profile p,Binding pad)
        {
            int source=AppShortcut(p,pad);
            return source<0 ? pad.Color : p.Pads[source].Color;
        }

        public int Light(Profile p,int note)
        {
            var row=p.Row(note);
            if (!row.Empty)
            {
                var app=Slot(p,note);
                if (app==null) return 0;
                int source=p.ShortcutNote(app);
                return source<0 ? row.Color : p.Pads[source].Color;
            }
            var b = p.Pads[note];
            if (b.Empty) return 0;
            if (b.Kind == "open" || b.Kind == "focus" || b.Kind == "launch")
            {
                var app = FindWindow(b);
                if (app != null && b.Kind != "launch") return b.Color;
                return b.Kind != "focus" && (Launchable == null ? (Catalog.IsPackaged(b.Path) ? Catalog.Exists(b.Path) : WindowsApps.IdFor(b.Path) != "") :
                    Launchable.Contains(b.Path)) ? b.Color : 0;
            }
            var volume = Resolve(p.Linked(b));
            return volume == null ? 0 : volume.Muted ? 5 : AudioPadColor(p,b);
        }
    }
}
