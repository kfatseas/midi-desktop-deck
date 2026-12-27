using System;
using System.Collections.Generic;
using System.Linq;

namespace AkaiControl
{
    // Published snapshots are never modified after they reach the editor.
    internal sealed class OutputOption
    {
        public int Note, Color;
        public string Id, Name;
        public bool Current;
        public string Key { get { return Engine.PadName(Note).Substring(4); } }
    }

    internal sealed class OutputGuide
    {
        public string App, Message;
        public IntPtr Window;
        public int Source, Color, Page, Pages, NextNote;
        public OutputOption[] Options;
        public bool Waiting;
        public bool IsMenu { get { return Options!=null; } }

        public void Lights(int[] colors,int[] levels,long now)
        {
            Array.Clear(colors,0,64);
            Array.Clear(levels,0,64);
            bool on=(now/380)%2==0;
            colors[Source]=Color;
            levels[Source]=on ? 100 : 0;
            foreach (var option in Options)
            {
                colors[option.Note]=option.Color;
                levels[option.Note]=option.Current ? 100 : on ? 90 : 25;
            }
            if (Pages>1) { colors[NextNote]=109; levels[NextNote]=100; }
        }
    }

    // One gesture captures one app, never a reference to a changing screen slot.
    // The device order is frozen on entry. Recheck device IDs on selection.
    internal sealed class OutputPicker
    {
        internal const int HoldMs=5000, TimeoutMs=15000;
        static readonly int[] PadColors={37,48,33,9,56,113,40,114};
        public readonly int Note, Color;
        public readonly Binding Target;
        public readonly long Due;
        public long Deadline { get; private set; }
        public OutputGuide Guide { get; private set; }
        public bool Open { get { return Guide!=null; } }
        public IntPtr Window;
        public bool Released;
        List<AudioTarget> slots;
        string current;

        public OutputPicker(int note, Binding target, int color, long pressed)
        {
            Note=note;
            Target=target.Copy();
            Target.Kind="open";
            Color=color>0 ? color : 113;
            Due=pressed+HoldMs;
        }

        public bool Release(int note,long now)
        {
            if (note!=Note) return false;
            Released=true;
            // Use the physical release time even if a scan delayed its delivery.
            return now<Due;
        }

        public void Show(Profile profile,List<AudioTarget> outputs,string currentId,long now)
        {
            current=currentId;
            slots=Enumerable.Repeat<AudioTarget>(null,8).ToList();
            var left=new List<AudioTarget>(outputs);
            // Keep connected devices in their fader columns. Other devices
            // use the first free pads and then additional pages.
            for(int col=0;col<8;col++)
            {
                var fader=profile.Faders[col];
                if (fader.Kind!="output") continue;
                var match=left.FirstOrDefault(t=>Profile.Same(t.Id,fader.Id));
                if (match!=null) { slots[col]=match; left.Remove(match); }
            }
            foreach (var output in left)
            {
                int vacant=slots.IndexOf(null);
                if (vacant<0) slots.Add(output);
                else slots[vacant]=output;
            }
            SetPage(0,now);
        }

        public void Next(long now) { SetPage((Guide.Page+1)%Guide.Pages,now); }

        void SetPage(int page,long now)
        {
            var options=new List<OutputOption>();
            int row=Note<8 ? 8 : 0;
            int auxiliary=Note<8 || Note/8==1 ? 16 : 8;
            for (int col=0;col<8 && page*8+col<slots.Count;col++)
            {
                var t=slots[page*8+col];
                if (t==null) continue;
                options.Add(new OutputOption { Note=row+col, Name=t.Name, Id=t.Id,
                    Color=PadColors[col], Current=Profile.Same(current,t.Id) });
            }
            options.Add(new OutputOption { Note=auxiliary+7, Id="", Name="Windows default",
                Color=3, Current=current=="" });
            Guide=new OutputGuide { Source=Note, Color=Color, App=Target.Title, Window=Window,
                Options=options.ToArray(), Waiting=current==null, Page=page, Pages=(slots.Count+7)/8, NextNote=auxiliary+6 };
            Deadline=now+TimeoutMs;
        }

        // A browser's audio often belongs to a child process. Match its image
        // path to the selected window. Wait for a real session before routing.
        public static PlaybackSession Resolve(Binding target,AppInfo window,AudioSnapshot audio)
        {
            string id=window==null ? target.Id : window.Id;
            if (String.IsNullOrEmpty(id)) return null;
            string image=window==null ? target.Path : window.Path;
            bool exact=!String.IsNullOrEmpty(image) && image.EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
            var candidates=audio.Sessions.Where(x=>Profile.Same(x.Id,id) && (!exact || Profile.Same(x.Path,image)))
                .OrderByDescending(x=>x.Active).ThenByDescending(x=>window!=null && window.ProcessId==x.ProcessId).ToList();
            if (candidates.Count!=0)
            {
                if (candidates.Any(x=>!Profile.Same(x.Path,candidates[0].Path))) return null;
                return candidates[0];
            }
            return null;
        }
    }
}
