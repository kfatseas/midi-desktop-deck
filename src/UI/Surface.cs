using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Automation;
using System.Windows.Media.Imaging;

namespace AkaiControl
{
    internal static class Theme
    {
        public static readonly int[] Palette=PadPalette.Values;
        public static readonly string[] Names=PadPalette.Names;
        static readonly Dictionary<int,string> colors=new Dictionary<int,string>();
        static Theme()
        {
            // Lighten the label ink on dark surfaces. The swatches and the
            // foreground fills use the unmodified APC color instead.
            colors[0]="868C94";
            foreach (var item in PadPalette.Hex)
            {
                var rgb=Swatch(item.Key).Color;
                double amount=rgb.R+rgb.G+rgb.B<260 ? .52 : .33;
                Func<int,string> lift=n=>((int)(n+(255-n)*amount)).ToString("X2");
                colors[item.Key]=lift(rgb.R)+lift(rgb.G)+lift(rgb.B);
            }
        }
        public static SolidColorBrush Swatch(int color)
        {
            string hex;
            return Ink(PadPalette.Hex.TryGetValue(color,out hex) ? hex : "FFFFFF");
        }
        static readonly Dictionary<string,SolidColorBrush> brushes = new Dictionary<string,SolidColorBrush>();
        public static SolidColorBrush Ink(string hex)
        {
            SolidColorBrush b;
            if (!brushes.TryGetValue(hex,out b))
            {
                b = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+hex));
                b.Freeze();
                brushes[hex] = b;
            }
            return b;
        }
        public static SolidColorBrush Led(int color, string alpha = "")
        {
            return Ink(alpha + (colors.ContainsKey(color) ? colors[color] : "FFFFFF"));
        }
        public static string Short(Binding b)
        {
            if (!String.IsNullOrWhiteSpace(b.Label)) return b.Label;
            switch (b.Id.ToLowerInvariant())
            {
                case "chrome": return "Chrome";
                case "vlc": return "VLC";
                case "msedge": return "Edge";
                case "windowsterminal": return "Terminal";
                case "explorer": return "Explorer";
                case "code": return "VS Code";
            }
            if (b.Kind == "output" || b.Kind == "muteOutput")
            {
                // Use the device model to distinguish similarly named headsets.
                int start=b.Name.IndexOf(" (",StringComparison.Ordinal);
                if (start>0 && b.Name.EndsWith(")",StringComparison.Ordinal))
                {
                    string model=b.Name.Substring(start+2,b.Name.Length-start-3).Trim();
                    if (model.EndsWith(" Audio",StringComparison.OrdinalIgnoreCase))
                        model=model.Substring(0,model.Length-6).Trim();
                    if (model.Length>0 && model.Length<14) return model;
                }
            }
            return b.Name;
        }
    }

    // One drawing surface per pad or channel. Mouse, keyboard and device selection
    // all open the same editor. Live levels and mute indicators are read-only.
    internal sealed class Tile : FrameworkElement
    {
        public readonly bool Fader;
        public readonly int Index;
        public event Action<bool,int> Select;
        public bool Selected;
        public int Light;
        public int AppColor { get; private set; }
        public AudioTarget Target;
        public Binding Mapping;
        public string Caption = "";
        public int Position;
        public bool Waiting;
        BitmapSource icon;
        public Func<bool> Place;
        bool dimmed,highlighted,focused;
        int intensity;
        public void Frame(LedStyle style,long now)
        {
            int value=style.Level(dimmed,now);
            if (value==intensity) return;
            intensity=value;
            InvalidateVisual();
        }
        IntPtr slotHandle;
        public void Highlight(bool value)
        {
            if (highlighted==value) return;
            highlighted=value; InvalidateVisual();
        }
        static readonly Typeface regular = new Typeface("Segoe UI");
        static readonly Typeface bold = new Typeface("Segoe UI Semibold");
        static readonly Typeface symbols = new Typeface("Segoe MDL2 Assets");

        public Tile(bool fader,int index)
        {
            Fader = fader; Index = index;
            Margin = new Thickness(3);
            Cursor = Cursors.Hand;
            Focusable = true;
            SnapsToDevicePixels = true;
        }

        public void Update(Profile profile,Live data,bool selected)
        {
            var row=Fader ? null : profile.Row(Index);
            bool dynamicRow=row!=null && !row.Empty;
            var slot=dynamicRow ? data.Slot(profile,Index) : null;
            var b=Fader ? profile.Faders[Index] : dynamicRow ? row : profile.Pads[Index];
            var linked=profile.Linked(b);
            string caption=!String.IsNullOrEmpty(b.Label) ? b.Label : Theme.Short(linked);
            if (b.Kind=="mute" && linked.Empty) caption=b.Name;
            if (dynamicRow) caption=slot==null ? "" : Theme.Short(Binding.App("focus",slot,37));
            if (linked.Kind=="follow" && String.IsNullOrEmpty(b.Label))
            {
                var app=data.Front(linked.Id);
                caption=app==null ? linked.Name.Split('·')[0] : Theme.Short(Binding.App("focus",app,37));
            }
            int color=Fader ? 0 : data.Light(profile,Index);
            int source=Fader ? data.AppShortcut(profile,b) : -1;
            int appColor=source<0 ? 0 : profile.Pads[source].Color;
            var target=data.Resolve(linked);
            bool waiting=Fader && data.Waiting[Index];
            bool dim=!Fader && data.Dim(profile,Index);
            var current=slot==null ? IntPtr.Zero : slot.Handle;
            var appWindow=!Fader && (b.Kind=="open" || b.Kind=="focus") ? data.FindWindow(b) : null;
            bool foreground=appWindow!=null && appWindow.Foreground;
            int level=Fader || color==0 ? 0 : profile.Style(Index).Level(dim,LedStyle.Now);
            if (Mapping == b && Caption == caption && Selected == selected && Light == color && AppColor == appColor && Waiting == waiting &&
                foreground==focused && level==intensity && dim==dimmed && slotHandle==current && (!waiting || Position == data.Positions[Index]) &&
                (Target == target || (Target != null && target != null &&
                 Target.Volume == target.Volume && Target.Muted == target.Muted && Target.Name == target.Name))) return;
            Selected=selected;
            Light=color;
            AppColor=appColor;
            Target=target;
            Mapping=b;
            Caption=caption;
            Waiting=waiting;
            dimmed=dim;
            intensity=level;
            focused=foreground;
            slotHandle=current;
            if (Fader) Position=data.Positions[Index];
            icon=Fader || b.Kind.StartsWith("mute") ? null : Source.AppIcon(slot==null ? b.Path : slot.Path);
            string description=(Fader ? "Fader "+(Index+1) : Engine.PadName(Index)) + "   ·   " +
                (b.Empty ? "Unassigned" : (b.Kind.StartsWith("mute") ? "Mute " : "") + (linked.Empty ? b.Name : linked.Name));
            if (dynamicRow) description+=slot==null ? "\nWaiting for an app" : "\n"+slot.Name+(slot.Front ? " is in front" : "");
            else if (!Fader && !b.Empty && Light==0) description+="   ·   Inactive";
            ToolTip=description+(dynamicRow ? "\nClick to configure this pad and its screen row." : "\nClick to edit this mapping.");
            AutomationProperties.SetName(this,description);
            InvalidateVisual();
        }

        void Text(DrawingContext dc,string text,double x,double y,double size,Brush ink,Typeface face,double width,bool center)
        {
            if (width < 2 || String.IsNullOrEmpty(text)) return;
            var ft = new FormattedText(text,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,face,size,ink,
                VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = width, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            if (center) ft.TextAlignment = TextAlignment.Center;
            dc.DrawText(ft, new Point(Math.Round(x),Math.Round(y-ft.Height/2)));
        }
        static void Box(DrawingContext dc,Brush fill,Brush line,double x,double y,double w,double h,double radius)
        {
            if (w < 1 || h < 1) return;
            dc.DrawRoundedRectangle(fill,line == null ? null : new Pen(line,1),new Rect(x,y,w,h),radius,radius);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth,h = ActualHeight;
            if (w < 8 || h < 8 || Mapping == null) return;
            var edge = Selected || highlighted ? Theme.Ink("C1F485") : IsMouseOver || IsKeyboardFocused ? Theme.Ink("838890") : null;
            if (Fader)
            {
                bool on = Target != null;
                bool mute = on && Target.Muted;
                var text = Theme.Ink(on ? "E9EDF0" : "8C929A");
                var accent = on && !mute && AppColor!=0 ? Theme.Led(AppColor) :
                    Theme.Ink(!on ? "4C5056" : mute ? "FF747B" : "BCF080");
                var labelInk=on && AppColor!=0 ? Theme.Led(AppColor) : text;
                Box(dc,Theme.Ink(highlighted ? "3C502B" : Selected ? "272E24" : IsMouseOver ? "282B2F" : "202327"),edge ?? Theme.Ink("303338"),.5,.5,w-1,h-1,8);
                Text(dc,(Index+1).ToString(),10,15,12,Theme.Ink(Selected ? "C1F485" : "A3AAB3"),bold,18,false);
                Text(dc,on ? (mute ? "\uE74F" : "\uE767") : "\uE711",w-25,15,on ? 15 : 10,
                    on ? (mute ? accent : text) : Theme.Ink("646B73"),symbols,16,true);
                Text(dc,Mapping.Empty ? "Assign" : Caption,5,34,w<80 ? 11 : 12,labelInk,bold,w-10,true);
                double height = Math.Max(12,h-81), x = Math.Round(w/2), top = 51;
                double amount = on ? Target.Volume : 0;
                double knob = Math.Round(top+(1-amount)*height);
                Box(dc,Theme.Ink("111316"),null,x-3,top-3,6,height+6,3);
                for (int tick=0;tick<=4;tick++)
                {
                    double y = Math.Round(top+tick*height/4);
                    Box(dc,Theme.Ink("494E54"),null,x-17,y,6,1,0);
                    Box(dc,Theme.Ink("494E54"),null,x+11,y,6,1,0);
                }
                if (on)
                {
                    Box(dc,accent,null,x-2,knob,4,top+height-knob+2,2);
                    Box(dc,Theme.Ink("141618"),null,x-13,knob-4,26,12,4);
                    Box(dc,mute ? accent : Theme.Ink("E3E7E8"),null,x-13,knob-5,26,10,3);
                    Box(dc,Theme.Ink("74797F"),null,x-9,knob,18,1,0);
                    if (Waiting) Box(dc,Theme.Ink("FFB564"),null,x-9,Math.Round(top+(1-Position/127.0)*height)-1,18,3,1);
                }
                Text(dc,on ? Math.Round(amount*100)+"%" : "—",2,h-14,13,mute ? accent : text,bold,w-4,true);
                return;
            }
            bool screen=Mapping.Kind=="screen";
            bool empty=Mapping.Empty || (screen && Light==0);
            bool front=screen && !empty && !dimmed;
            double strength=intensity/100.0;
            var fill=Theme.Swatch(Light);
            var rgb=fill.Color;
            double luminance=(rgb.R*.299+rgb.G*.587+rgb.B*.114)*strength+32*(1-strength);
            var ink = front ? Theme.Ink(luminance>140 ? "101315" : "F4F7FA") :
                intensity==0 ? Theme.Led(0) : dimmed ? Theme.Led(Light,"DC") : Theme.Led(Light);
            Brush outline = edge ?? (intensity>0 ? Theme.Led(Light,dimmed ? "50" : "80") :
                screen ? Theme.Led(Mapping.Color,"32") : Theme.Ink("303337"));
            Box(dc,Theme.Ink(highlighted ? "40512F" : IsMouseOver ? "2E3236" : "202326"),outline,.5,.5,w-1,h-1,6);
            if (Light>0 && intensity>0)
            {
                dc.PushOpacity(strength*(front ? .96 : dimmed ? .34 : .17));
                Box(dc,fill,null,1,1,w-2,h-2,5);
                dc.Pop();
                if (front) Box(dc,Theme.Led(Light),null,w/2-9,h-3,18,2,1);
            }
            if (focused) dc.DrawEllipse(Theme.Ink("62E692"),null,new Point(w-7,7),2.6,2.6);
            if (empty)
            {
                if (highlighted || (!screen && (Selected || IsMouseOver))) Text(dc,"+",0,h/2-1,18,Theme.Ink("C1F485"),regular,w,true);
                else dc.DrawEllipse(Theme.Ink("484B50"),null,new Point(w/2,h/2),1.6,1.6);
                return;
            }
            double left = w>100 ? 10 : 7;
            if (icon != null)
            {
                if (intensity == 0 || dimmed) dc.PushOpacity(dimmed ? .64 : .4);
                dc.DrawImage(icon,new Rect(left,Math.Round(h/2)-8,16,16));
                if (intensity == 0 || dimmed) dc.Pop();
            }
            else
            {
                var glyph = Mapping.Kind.StartsWith("mute") ? (Target != null && Target.Muted ? "\uE74F" : "\uE767") : "\uE8A7";
                Text(dc,glyph,left,h/2,14,ink,symbols,17,true);
            }
            Text(dc,Caption,left+22,h/2,12,ink,bold,w-left-27,false);
        }

        void Edit()
        {
            if (Place==null || !Place()) Select(Fader,Index);
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus();
            Edit();
            e.Handled=true;
        }
        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            Focus();
            Select(Fader,Index);
            e.Handled=true;
        }
        protected override void OnMouseEnter(MouseEventArgs e) { InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { InvalidateVisual(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key==Key.Enter || e.Key==Key.Space) { Edit(); e.Handled=true; }
        }
    }
}
