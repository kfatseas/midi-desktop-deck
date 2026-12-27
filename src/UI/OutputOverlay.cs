using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace AkaiControl
{
    internal sealed partial class Deck
    {
        Window outputWindow;
        OutputGuide shownGuide;
        TextBlock outputCountdown;

        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr handle,int index);
        [DllImport("user32.dll")]
        static extern int SetWindowLong(IntPtr handle,int index,int value);

        // Independent of the editor. The focused app keeps keyboard and mouse
        // input, including when Deck started hidden in the notification area.
        void ShowOutputGuide(OutputGuide guide,int seconds)
        {
            if (shownGuide==guide)
            {
                if (outputCountdown!=null) outputCountdown.Text=seconds+" s";
                return;
            }
            shownGuide=guide;
            outputCountdown=null;
            if (outputWindow!=null) { outputWindow.Close(); outputWindow=null; }
            if (guide==null) return;
            try
            {
                var panel=OutputPanel(guide,seconds,out outputCountdown);
                var dialog=outputWindow=new Window {
                    WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize,
                    Background=Brushes.Transparent, AllowsTransparency=true,
                    ShowInTaskbar=false, Topmost=true, Focusable=false,
                    ShowActivated=false, IsHitTestVisible=false,
                    WindowStartupLocation=WindowStartupLocation.Manual,
                    SizeToContent=SizeToContent.WidthAndHeight, Content=panel
                };
                var handle=new WindowInteropHelper(dialog).EnsureHandle();
                const int style=-20, noActivate=0x08000000, transparent=0x20, tool=0x80;
                SetWindowLong(handle,style,GetWindowLong(handle,style)|noActivate|transparent|tool);
                var screen=Forms.Screen.FromHandle(guide.Window).WorkingArea;
                var scale=HwndSource.FromHwnd(handle).CompositionTarget.TransformFromDevice;
                var area=Rect.Transform(new Rect(screen.X,screen.Y,screen.Width,screen.Height),scale);
                panel.Width=Math.Min(panel.Width,Math.Max(240,area.Width-24));
                panel.Measure(area.Size);
                dialog.Left=area.Left+(area.Width-panel.DesiredSize.Width)/2;
                dialog.Top=Math.Max(area.Top,area.Bottom-panel.DesiredSize.Height-36);
                dialog.Show();
            }
            catch (Exception ex)
            {
                // A disconnected screen must not stop MIDI or bring up the editor.
                System.Diagnostics.Trace.WriteLine(ex);
                if (outputWindow!=null) outputWindow.Close();
                outputWindow=null;
                outputCountdown=null;
            }
        }

        static TextBlock GuideText(string text,double size,Brush ink,bool bold=false)
        {
            return new TextBlock { Text=text, Foreground=ink, FontSize=size,
                VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis,
                FontWeight=bold ? FontWeights.SemiBold : FontWeights.Normal };
        }

        static Border OutputPanel(OutputGuide guide,int seconds,out TextBlock countdown)
        {
            var content=new StackPanel();
            var card=new Border { Width=434, CornerRadius=new CornerRadius(14),
                Background=Theme.Ink("181B1E"), BorderBrush=Theme.Ink("42464B"),
                BorderThickness=new Thickness(1), Padding=new Thickness(18,15,18,16), Child=content };
            var title=new DockPanel();
            content.Children.Add(title);
            countdown=null;
            if (guide.IsMenu)
            {
                countdown=GuideText(seconds+" s",13,Theme.Ink("ABB2BA"));
                DockPanel.SetDock(countdown,Dock.Right);
                title.Children.Add(countdown);
            }
            var marker=new Border { Width=4, Height=17, Background=Theme.Swatch(guide.Color),
                Margin=new Thickness(0,0,10,0), CornerRadius=new CornerRadius(2) };
            title.Children.Add(marker);
            title.Children.Add(GuideText(guide.App+"   ·   Audio output",16,Brushes.White,true));
            if (!guide.IsMenu)
            {
                var result=GuideText(guide.Message,14,Theme.Ink("D4DAE0"));
                result.TextWrapping=TextWrapping.Wrap;
                result.Margin=new Thickness(0,9,0,0);
                content.Children.Add(result);
                return card;
            }

            var list=new StackPanel { Margin=new Thickness(0,10,0,10) };
            content.Children.Add(list);
            foreach (var device in guide.Options)
            {
                var row=new DockPanel { Margin=new Thickness(0,3,0,3) };
                var key=GuideText(device.Key,13,Theme.Led(device.Color),true);
                key.HorizontalAlignment=HorizontalAlignment.Center;
                row.Children.Add(new Border { Background=Theme.Led(device.Color,"22"), Child=key,
                    Width=38, Height=27, CornerRadius=new CornerRadius(6), Margin=new Thickness(0,0,12,0) });
                if (device.Current)
                {
                    var current=GuideText("Current",12,Theme.Ink("C1F485"),true);
                    current.Margin=new Thickness(12,0,0,0);
                    DockPanel.SetDock(current,Dock.Right);
                    row.Children.Add(current);
                }
                row.Children.Add(GuideText(device.Name,14,Theme.Ink("F0F2F4")));
                list.Children.Add(row);
            }
            var note=Engine.PadName(guide.Source).Substring(4);
            var help="Select an output on the APC. Press "+note+" to cancel.";
            if (guide.Pages>1) help+="   "+Engine.PadName(guide.NextNote).Substring(4)+"   Next page ("+(guide.Page+1)+"/"+guide.Pages+")";
            if (guide.Waiting) help+="\nThe selection will apply when the app plays audio.";
            var footer=GuideText(help,12,Theme.Ink("B3BAC2"));
            footer.TextWrapping=TextWrapping.Wrap;
            content.Children.Add(new Border { Child=footer, Padding=new Thickness(0,10,0,0),
                BorderBrush=Theme.Ink("33383D"), BorderThickness=new Thickness(0,1,0,0) });
            return card;
        }
    }
}
