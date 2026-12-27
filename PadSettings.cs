using System;
using System.Diagnostics;
using System.Linq;

namespace AkaiControl
{
    // Lighting belongs to the physical control, independently of its current
    // action. A null slot inherits its row's default, including on a live row.
    public sealed class LedStyle
    {
        public int Brightness = 100;
        public string Effect = "steady";
        public int Period = 1400;

        public LedStyle Copy() { return (LedStyle)MemberwiseClone(); }

        internal bool Valid()
        {
            return Lighting.Peaks.Contains(Brightness) &&
                (Effect=="steady" || Effect=="blink" || Effect=="pulse") &&
                (Period==750 || Period==1400 || Period==2400);
        }

        static readonly Stopwatch clock = Stopwatch.StartNew();
        internal static long Now { get { return clock.ElapsedMilliseconds; } }

        internal int Level(bool dim,long time)
        {
            return Lighting.Level(Brightness,Effect,Period,dim,time);
        }
    }

    public sealed partial class Profile
    {
        public LedStyle[] RowLights=Enumerable.Range(0,8).Select(i=>new LedStyle()).ToArray();
        public LedStyle[] PadLights=new LedStyle[64];

        public LedStyle Style(int note)
        {
            return PadLights[note] ?? RowLights[7-note/8];
        }

        public void SetRowStyle(int row,LedStyle style)
        {
            RowLights[row]=style.Copy();
            Array.Clear(PadLights,(7-row)*8,8);
        }

        internal void ValidateLighting()
        {
            // Recover only invalid lighting fields from hand-edited files.
            if (RowLights==null || RowLights.Length!=8) RowLights=new LedStyle[8];
            if (PadLights==null || PadLights.Length!=64) PadLights=new LedStyle[64];
            for (int i=0;i<8;i++)
                if (RowLights[i]==null || !RowLights[i].Valid()) RowLights[i]=new LedStyle();
            for (int i=0;i<64;i++)
                if (PadLights[i]!=null && !PadLights[i].Valid()) PadLights[i]=null;
        }

        // Prefer visible launch shortcuts over focus-only bindings, in physical
        // reading order A1..H8. A matching package ID also handles hosted apps.
        internal int ShortcutNote(AppInfo app)
        {
            return app==null ? -1 : ShortcutNote(app.Id,app.PackagePath);
        }
        internal int ShortcutNote(string id,string packagePath)
        {
            int focus=-1;
            for (int r=0;r<8;r++)
            {
                if (!Rows[r].Empty) continue;
                for (int col=0;col<8;col++)
                {
                    int note=(7-r)*8+col;
                    var pad=Pads[note];
                    if (pad.Kind!="open" && pad.Kind!="launch" && pad.Kind!="focus") continue;
                    bool match=Catalog.IsPackaged(pad.Path) && !String.IsNullOrEmpty(packagePath) && packagePath!="appx:"
                        ? Same(pad.Path,packagePath) : !String.IsNullOrEmpty(id) && Same(pad.Id,id);
                    if (!match) continue;
                    if (pad.Kind!="focus") return note;
                    if (focus<0) focus=note;
                }
            }
            return focus;
        }
    }
}
