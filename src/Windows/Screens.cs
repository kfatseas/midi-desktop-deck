using System;
using System.Collections.Generic;
using System.Linq;

namespace AkaiControl
{
    // Rows are overlays. Assigning a monitor never overwrites the eight pad bindings underneath it.
    public sealed partial class Profile
    {
        public Binding[] Rows = EmptyBindings(8);
        public bool ScreensInitialized;

        internal bool InitializeScreens(List<DisplayInfo> displays)
        {
            if (ScreensInitialized || displays.Count==0) return false;
            ScreensInitialized = true;
            int n=0;
            foreach (int row in new[]{1,2,3,4,5,6,0,7})
            {
                if (n>=Math.Min(2,displays.Count)) break;
                if (!Rows[row].Empty || Pads.Skip((7-row)*8).Take(8).Any(p=>!p.Empty)) continue;
                Rows[row]=ScreenBinding(displays[n],n,"screen");
                n++;
            }
            return true;
        }

        internal static Binding ScreenBinding(DisplayInfo screen,int order,string kind)
        {
            int[] colors={37,48,9,53,13,33};
            return new Binding { Id=screen.Id, Name=screen.Name, Kind=kind, Color=colors[order%colors.Length] };
        }

        public Binding Row(int note) { return Rows[7-note/8]; }
    }

    // One entry per app per monitor. Enumeration returns Z order, but the
    // positions on the physical controller should not change on every switch.
    internal sealed class ScreenState
    {
        public DisplayInfo Display;
        public List<AppInfo> Slots = new List<AppInfo>();
        public AppInfo Front;
        public int Page;
        public int Pages { get { return Math.Max(1,(Slots.Count+7)/8); } }
        public int Count { get { return Slots.Count(a=>a!=null); } }
        public AppInfo At(int column)
        {
            int i=Page*8+column;
            return i<Slots.Count ? Slots[i] : null;
        }
        public ScreenState Next()
        {
            return new ScreenState { Display=Display, Slots=Slots, Front=Front, Page=(Page+1)%Pages };
        }
        public static ScreenState Scan(DisplayInfo display,List<AppInfo> windows,ScreenState previous)
        {
            var result=new ScreenState { Display=display };
            var apps=windows.Where(w=>Profile.Same(w.DisplayId,display.Id))
                .GroupBy(w=>w.Id,StringComparer.OrdinalIgnoreCase)
                .Select(g=>g.OrderByDescending(w=>w.Front).ThenBy(w=>w.Minimized).First())
                .ToDictionary(w=>w.Id,StringComparer.OrdinalIgnoreCase);
            result.Front=apps.Values.FirstOrDefault(w=>w.Front);
            if (previous!=null)
            {
                foreach (var old in previous.Slots)
                {
                    AppInfo current;
                    if (old!=null && apps.TryGetValue(old.Id,out current))
                    {
                        result.Slots.Add(current);
                        apps.Remove(old.Id);
                    }
                    else result.Slots.Add(null);
                }
            }
            foreach (var app in apps.Values.OrderBy(w=>w.Name,StringComparer.CurrentCultureIgnoreCase))
            {
                int vacant=result.Slots.IndexOf(null);
                if (vacant<0) result.Slots.Add(app);
                else result.Slots[vacant]=app;
            }
            var slots=result.Slots;
            // Keep holes on a single page for muscle memory. Collapse surplus pages.
            int limit=Math.Max(8,((result.Count+7)/8)*8);
            for (int i=limit; i<slots.Count; ++i)
                if (slots[i]!=null) { int empty=slots.IndexOf(null); slots[empty]=slots[i]; slots[i]=null; }
            while (slots.Count>0 && slots[slots.Count-1]==null) slots.RemoveAt(slots.Count-1);
            result.Page=previous==null ? 0 : Math.Min(previous.Page,result.Pages-1);
            if (result.Front!=null && (previous==null || previous.Front==null ||
                !Profile.Same(previous.Front.Id,result.Front.Id) || previous.Pages!=result.Pages))
                result.Page=slots.IndexOf(result.Front)/8;
            return result;
        }
    }

    internal sealed partial class Live
    {
        public List<ScreenState> Screens=new List<ScreenState>();
        public ScreenState Screen(string id) { return Screens.FirstOrDefault(s=>Profile.Same(s.Display.Id,id)); }
        public AppInfo Front(string id)
        {
            var screen=Screen(id);
            return screen==null ? null : screen.Front;
        }
        internal static void IdentifyPackages(List<AppInfo> windows)
        {
            foreach (var app in windows)
                if (app.ProcessId>0) app.PackagePath="appx:"+Catalog.PackageId(app.ProcessId);
        }

        // The editor groups windows by executable. A pending output choice
        // tracks a specific window even when a sibling moves to the front.
        List<AppInfo> allWindows=new List<AppInfo>();
        internal bool HasWindow(AppInfo app)
        {
            return allWindows.Any(w=>w.Handle==app.Handle && w.ProcessId==app.ProcessId &&
                Profile.Same(w.Path,app.Path));
        }

        public void UpdateWindows(List<DisplayInfo> displays,List<AppInfo> windows)
        {
            allWindows=windows;
            IdentifyPackages(windows);
            Screens=displays.Select(d=>ScreenState.Scan(d,windows,Screen(d.Id))).ToList();
            Windows=windows.GroupBy(a=>a.Id,StringComparer.OrdinalIgnoreCase).Select(g=>g.First())
                .OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        public AppInfo Slot(Profile p,int note)
        {
            var row=p.Row(note);
            if (row.Empty) return null;
            var screen=Screen(row.Id);
            return screen==null ? null : screen.At(note%8);
        }
        public bool Dim(Profile p,int note)
        {
            if (!p.Row(note).Empty)
            {
                var app=Slot(p,note);
                return app!=null && !app.Front;
            }
            // Red is a valid shortcut color. Dim a red audio pad on mute
            // so the change is still visible on the hardware.
            var pad=p.Pads[note];
            if (!pad.Kind.StartsWith("mute",StringComparison.Ordinal)) return false;
            var target=Resolve(p.Linked(pad));
            return target!=null && target.Muted && AudioPadColor(p,pad)==5;
        }
    }
}
