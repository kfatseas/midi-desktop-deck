using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AkaiControl
{
    internal sealed partial class Deck
    {
        bool lightRow, readingLights;
        ComboBox brightness,pattern;
        readonly string[] effects={"steady","blink","pulse"};
        readonly string[] speeds={"Slow","Normal","Fast"};
        readonly int[] periods={2400,1400,750};
        readonly DispatcherTimer ledTimer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(50) };

        int LightingRow { get { return 7-index/8; } }
        LedStyle StyleToEdit { get { return lightRow ? Profile.RowLights[LightingRow] : Profile.Style(index); } }

        void WireLights()
        {
            brightness=Get<ComboBox>("Brightness");
            brightness.ItemsSource=Lighting.Peaks.Select(n=>n+"%").ToArray();
            pattern=Get<ComboBox>("Pattern");
            pattern.ItemsSource=new[]{"Steady","Blink","Pulse"};
            brightness.SelectionChanged+=delegate
            {
                if (brightness.SelectedIndex>=0 && !readingLights) EditLight(s=>s.Brightness=Lighting.Peaks[brightness.SelectedIndex]);
            };
            pattern.SelectionChanged+=delegate
            {
                if (pattern.SelectedIndex>=0 && !readingLights) EditLight(s=>s.Effect=effects[pattern.SelectedIndex]);
            };
            for (int i=0;i<speeds.Length;i++)
            {
                int speed=periods[i];
                Button(speeds[i]).Click+=delegate { EditLight(s=>s.Period=speed); };
            }
            Button("OneLight").Click+=delegate { lightRow=false; Paint(); };
            Button("RowLight").Click+=delegate { lightRow=true; Paint(); };
            Button("Inherit").Click+=delegate
            {
                if (fader) return;
                Remember();
                if (lightRow) Profile.SetRowStyle(LightingRow,StyleToEdit);
                else Profile.PadLights[index]=null;
                Save(false); Paint();
            };
            ledTimer.Tick+=delegate
            {
                if (disposed || !window.IsVisible || window.WindowState==WindowState.Minimized)
                {
                    ledTimer.Stop();
                    return;
                }
                long now=LedStyle.Now;
                foreach (var t in tiles)
                    if (!t.Fader && t.Light>0) t.Frame(Profile.Style(t.Index),now);
                if (!library && !fader) PreviewLight(now);
            };
        }

        void EditLight(Action<LedStyle> edit)
        {
            if (settings==null || fader || changing) return;
            var style=StyleToEdit.Copy();
            edit(style);
            Remember();
            if (lightRow) Profile.SetRowStyle(LightingRow,style);
            else Profile.PadLights[index]=style;
            Save(false);
            Paint();
        }

        void SyncLightTimer()
        {
            bool animate=!preview && window.IsVisible && window.WindowState!=WindowState.Minimized &&
                ((!library && !fader && StyleToEdit.Effect!="steady") ||
                 tiles.Any(t=>!t.Fader && t.Light>0 && Profile.Style(t.Index).Effect!="steady"));
            if (animate!=ledTimer.IsEnabled) ledTimer.IsEnabled=animate;
        }
        void PreviewLight(long now)
        {
            int color=live.Light(Profile,index);
            if (color==0) color=Selected.Empty ? 3 : Selected.Kind.StartsWith("mute",StringComparison.Ordinal)
                ? live.AudioPadColor(Profile,Selected) : Selected.Color;
            var dot=Get<System.Windows.Shapes.Ellipse>("LightSample");
            dot.Fill=Theme.Swatch(color);
            dot.Opacity=StyleToEdit.Level(!lightRow && live.Dim(Profile,index),now)/100.0;
        }
        void MarkChoice(string name,bool active)
        {
            Button(name).Background=active ? Theme.Ink("394634") : Theme.Ink("24272A");
            Button(name).Foreground=Theme.Ink(active ? "C1F485" : "BBC2CA");
        }
        void PaintLights()
        {
            bool show=!fader && (rowMode || !Selected.Empty);
            Show("LightingBlock",show);
            if (!show) return;
            var style=StyleToEdit;
            readingLights=true;
            try
            {
                brightness.SelectedIndex=Array.IndexOf(Lighting.Peaks,style.Brightness);
                pattern.SelectedIndex=Array.IndexOf(effects,style.Effect);
            }
            finally { readingLights=false; }
            string row="Row "+(char)('A'+LightingRow);
            Button("OneLight").Content=Engine.PadName(index);
            Button("RowLight").Content=row;
            MarkChoice("OneLight",!lightRow);
            MarkChoice("RowLight",lightRow);
            Show("SpeedBlock",style.Effect!="steady");
            for (int i=0;i<speeds.Length;i++) MarkChoice(speeds[i],style.Period==periods[i]);
            bool custom=Profile.PadLights[index]!=null;
            bool overrides=Profile.PadLights.Skip(index/8*8).Take(8).Any(x=>x!=null);
            Show("Inherit",lightRow ? overrides : custom);
            Button("Inherit").Content=lightRow ? "Reset overrides" : "Use row settings";
            Text("LightStatus").Text=lightRow ? (overrides ? "Row changes replace pad settings." :
                "Changes apply to all eight pads in "+row+".") :
                custom ? "Custom pad settings" : "Using "+row+" settings. Changes affect this pad only.";
            PreviewLight(LedStyle.Now);
        }
    }
}
