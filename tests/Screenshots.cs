using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AkaiControl
{
    // Test-only entry point. Render the real WPF controls from an in-memory
    // example, never the signed-in user's devices, apps, icons or saved profile.
    internal static class Screenshots
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            new Application();
            Deck.RenderExamples(args[0]);
        }
    }

    internal sealed partial class Deck
    {
        internal static void RenderExamples(string folder)
        {
            using (var deck = new Deck(true))
            {
                deck.LoadExample();
                deck.Select(true,8);
                deck.SwitchPane(true);
                deck.Snapshot(folder,"overview",false);
                deck.Select(true,7);
                deck.Snapshot(folder,"follow",true);
                deck.SelectRow(1);
                deck.Snapshot(folder,"screen",true);
                deck.Profile.PadLights[56] = new LedStyle { Brightness=75, Effect="pulse", Period=1400 };
                deck.Select(false,56);
                deck.Snapshot(folder,"lighting",true);
                deck.OutputExample(folder);
            }
        }

        void OutputExample(string folder)
        {
            var pad=Profile.Pads[56];
            var picker=new OutputPicker(56,pad,pad.Color,0);
            picker.Show(Profile,live.Audio.Outputs,"speakers",OutputPicker.HoldMs);
            System.Windows.Controls.TextBlock countdown;
            var panel=OutputPanel(picker.Guide,OutputPicker.TimeoutMs/1000,out countdown);
            panel.Measure(new Size(panel.Width,Double.PositiveInfinity));
            panel.Arrange(new Rect(panel.DesiredSize));
            panel.UpdateLayout();
            const int scale=2;
            var view=new RenderTargetBitmap((int)Math.Ceiling(panel.ActualWidth*scale),
                (int)Math.Ceiling(panel.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);
            view.Render(panel);
            SaveExample(folder,"output",view);
        }

        void LoadExample()
        {
            settings = new Settings();
            settings.Profiles.Add(new Profile { Name="Studio demo", ScreensInitialized=true });
            var displays = new List<DisplayInfo> {
                new DisplayInfo { Id="main", Name="Screen 1 · Primary", Primary=true },
                new DisplayInfo { Id="side", Name="Screen 2 · Left" }
            };
            var audio = new AudioSnapshot { DefaultId="headphones" };
            audio.Outputs.Add(new AudioTarget { Id="headphones", Name="Headset", Volume=.67f });
            audio.Outputs.Add(new AudioTarget { Id="speakers", Name="Speakers", Volume=.34f });
            audio.Outputs.Add(new AudioTarget { Id="display", Name="HDMI display", Volume=.20f });
            live = new Live { Audio=audio, Device="APC mini mk2", Input=true, Output=true,
                Launchable=new HashSet<string>() };
            string[] names = { "Spotify","Chrome","Discord","OBS Studio","VLC","Teams","VS Code","Explorer",
                               "Notepad","Terminal","Calculator","Photos" };
            string[] ids = { "Spotify","chrome","Discord","obs64","vlc","Teams","Code","explorer",
                             "notepad","WindowsTerminal","calc","Photos" };
            int[] colors = { 33,8,40,56,9,116,37,109,114,3,119,4 };
            int[] screen = { 1,0,1,0,1,1,0,0,-1,0,-1,-1 };
            float[] volumes = { .78f,.28f,.54f,.90f,.72f,.42f };
            var windows = new List<AppInfo>();
            for (int i=0;i<names.Length;i++)
            {
                var app = new AppInfo { Id=ids[i], Name=names[i], Path="appx:demo!"+ids[i] };
                live.Launchable.Add(app.Path);
                live.Shortcuts.Add(app);
                Profile.Pads[i<8 ? 56+i : 16+i-8]=Binding.App("open",app,colors[i]);
                if (screen[i]>=0)
                {
                    app.DisplayId=displays[screen[i]].Id;
                    app.Handle=new IntPtr(i+1);
                    app.Front=i==6 || i==4;
                    app.Foreground=i==6;
                    windows.Add(app);
                }
                if (i<volumes.Length)
                    audio.Apps.Add(new AudioTarget { Id=app.Id, Name=app.Name, Path=app.Path,
                        Volume=volumes[i], Muted=i==5 });
            }
            live.UpdateWindows(displays,windows);
            for (int i=0;i<2;i++)
            {
                Profile.Rows[i+1]=Profile.ScreenBinding(displays[i],i,"screen");
                Profile.Faders[i]=Binding.Audio("output",audio.Outputs[i]);
            }
            int[] mix={0,1,2,3,5};
            for (int i=0;i<mix.Length;i++) Profile.Faders[2+i]=Binding.Audio("app",audio.Apps[mix[i]]);
            Profile.Faders[7]=Profile.ScreenBinding(displays[1],1,"follow");
            Profile.Faders[8]=Binding.Master();
            for (int i=0;i<8;i++) Profile.Pads[i]=Binding.Mute(i);
            Profile.Pads[15]=Binding.Mute(8);
            RefreshProfiles();
        }

        void Snapshot(string folder,string name,bool inspector)
        {
            Paint();
            var content=(FrameworkElement)window.Content;
            const int w=1320, scale=2;
            int h=inspector ? 726 : 741;
            content.Measure(new Size(w,h));
            content.Arrange(new Rect(0,0,w,h));
            content.UpdateLayout();
            if (inspector && !fader) PreviewLight(0);
            var view=new RenderTargetBitmap(w*scale,h*scale,96*scale,96*scale,PixelFormats.Pbgra32);
            var backdrop=new DrawingVisual();
            using (var dc=backdrop.RenderOpen())
                dc.DrawRectangle(window.Background,null,new Rect(0,0,w,h));
            view.Render(backdrop);
            view.Render(content);
            BitmapSource output=view;
            if (inspector)
                output=new CroppedBitmap(view,new Int32Rect((w-350)*scale,65*scale,350*scale,(h-99)*scale));
            SaveExample(folder,name,output);
        }

        static void SaveExample(string folder,string name,BitmapSource output)
        {
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(output));
            using (var stream=File.Create(Path.Combine(folder,name+".png"))) png.Save(stream);
        }
    }
}
