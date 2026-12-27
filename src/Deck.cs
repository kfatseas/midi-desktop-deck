using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Forms=System.Windows.Forms;

[assembly: AssemblyTitle("Deck")]
[assembly: AssemblyProduct("Deck for APC mini mk2")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace AkaiControl
{
    internal sealed partial class Deck : IDisposable
    {
        readonly Window window;
        readonly Engine engine = new Engine();
        readonly bool preview;
        Forms.NotifyIcon tray;
        RegisteredWaitHandle showRequest;
        bool disposed, exiting;

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr handle,int flag,ref int value,int size);
        static void Dark(Window target)
        {
            target.SourceInitialized += delegate
            {
                int enabled=1;
                DwmSetWindowAttribute(new WindowInteropHelper(target).Handle,20,ref enabled,4);
            };
        }

        [STAThread]
        public static int Main(string[] args)
        {
            bool test = args.Contains("--preview");
            bool background = args.Contains(SignIn.TrayArgument,StringComparer.OrdinalIgnoreCase);
            try
            {
                bool single;
                using (var request = new EventWaitHandle(false,EventResetMode.AutoReset,test ? null : @"Local\APCDeck.Window.v1",out single))
                {
                    if (!test && !single)
                    {
                        if (!background) request.Set();
                        return 0;
                    }
                    var application = new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                    using (var deck = new Deck(test))
                    {
                        if (test) { deck.Previews(); return 0; }
                        application.MainWindow=deck.window;
                        deck.Start(request);
                        if (!background) deck.window.Show();
                        application.Run();
                    }
                }
                return 0;
            }
            catch (Exception ex)
            {
                if (test)
                    File.WriteAllText("preview-error.txt",ex.ToString());
                else
                    MessageBox.Show(ex.Message, "Deck could not start",MessageBoxButton.OK,MessageBoxImage.Error);
                return 1;
            }
        }

        Deck(bool test)
        {
            preview = test;
            using (var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                window=(Window)XamlReader.Load(s);
            Dark(window);
            var area=SystemParameters.WorkArea;
            window.MinWidth=Math.Min(window.MinWidth,area.Width);
            window.MinHeight=Math.Min(window.MinHeight,area.Height);
            window.Width=Math.Min(window.Width,area.Width);
            window.Height=Math.Min(window.Height,area.Height);
            WireEditor();
        }
        void Start(EventWaitHandle request)
        {
            try { settings=Settings.Load(Settings.FileName); }
            catch (Exception readError)
            {
                string broken=Settings.FileName+".invalid-"+DateTime.Now.ToString("yyyyMMdd-HHmmss");
                Settings backup = null;
                try { backup=Settings.Load(Settings.FileName+".bak"); } catch (Exception) { }
                File.Move(Settings.FileName,broken);
                settings=backup;
                if (settings!=null) settings.Save(Settings.FileName);
                MessageBox.Show("Deck preserved your unreadable profile file at "+broken+".\n"+
                    (backup == null ? "A new starter profile will be created." : "Your previous save has been restored.")+
                    "\n\n"+readError.Message,"Deck profile recovery");
            }
            SetupTray(request);
            window.IsEnabled=false;
            bool first=true;
            engine.Selected += (f,i)=> window.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (exiting || disposed || !window.IsVisible) return;
                Select(f,i);
                Restore();
            }));
            engine.Changed += snapshot => window.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (disposed || exiting) return;
                live=snapshot;
                ShowOutputGuide(snapshot.OutputGuide,snapshot.OutputSeconds);
                if (first)
                {
                    first=false;
                    bool creating=settings==null;
                    if (creating)
                    {
                        settings=new Settings();
                        settings.Profiles.Add(Profile.Starter(live.Audio,live.Windows,live.Shortcuts));
                    }
                    if (Profile.InitializeScreens(live.Screens.Select(s=>s.Display).ToList()) || creating) Save(true);
                    else
                    {
                        engine.SetProfile(Profile,true);
                        Text("Saved").ToolTip=Settings.FileName;
                    }
                    RefreshProfiles();
                    window.IsEnabled=true;
                    Select(true,8);
                    SwitchPane(true);
                    Paint();
                }
                else if (window.IsVisible) Paint();
            }));
            engine.Start(settings==null);
        }
        void SetupTray(EventWaitHandle request)
        {
            tray=new Forms.NotifyIcon { Text="Deck • APC mini mk2",Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location) };
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("Show Deck",null,delegate { Restore(); });
            var startup=new Forms.ToolStripMenuItem("Start with Windows");
            menu.Items.Add(startup);
            menu.Opening+=delegate
            {
                try { startup.Checked=SignIn.Enabled; startup.Enabled=true; startup.ToolTipText=""; }
                catch (Exception ex) { startup.Enabled=false; startup.ToolTipText=ex.Message; }
            };
            startup.Click+=delegate
            {
                try { SignIn.Enabled=!startup.Checked; startup.Checked=SignIn.Enabled; }
                catch (Exception ex) { MessageBox.Show(ex.Message,"Deck could not change startup",MessageBoxButton.OK,MessageBoxImage.Warning); }
            };
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Exit Deck",null,delegate
            {
                if (exiting) return;
                exiting=true;
                Application.Current.Shutdown();
            });
            tray.ContextMenuStrip=menu;
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) { if (e.Button==Forms.MouseButtons.Left) Restore(); };
            tray.Visible=true;
            Application.Current.SessionEnding+=delegate { exiting=true; };
            window.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e)
            {
                if (exiting || disposed || window.Dispatcher.HasShutdownStarted) return;
                e.Cancel=true;
                Hide();
            };
            showRequest=ThreadPool.RegisterWaitForSingleObject(request,delegate
            {
                if (!window.Dispatcher.HasShutdownStarted) window.Dispatcher.BeginInvoke(new Action(Restore));
            },null,-1,false);
        }

        void Restore()
        {
            if (disposed || exiting) return;
            window.Show();
            if (window.WindowState==WindowState.Minimized) window.WindowState=WindowState.Normal;
            window.Activate();
            Paint();
        }
        void Hide()
        {
            if (tray == null) return;
            if (live != null && live.Learn) engine.Learn(false);
            ledTimer.Stop();
            window.Hide();
        }
        public void Dispose()
        {
            disposed=true;
            ledTimer.Stop();
            if (showRequest != null) showRequest.Unregister(null);
            if (tray != null)
            {
                tray.Visible=false;
                tray.ContextMenuStrip.Dispose();
                tray.Icon.Dispose();
                tray.Dispose();
            }
            if (!preview) engine.Dispose();
        }

        void Manage()
        {
            var dialog=new Window { Owner=window, Title="Manage profile", Background=Theme.Ink("1B1D20"),
                Foreground=Brushes.White, Width=405, SizeToContent=SizeToContent.Height, ResizeMode=ResizeMode.NoResize,
                ShowInTaskbar=false, WindowStartupLocation=WindowStartupLocation.CenterOwner };
            Dark(dialog);
            dialog.Resources.MergedDictionaries.Add(window.Resources);
            var stack=new StackPanel { Margin=new Thickness(22) };
            dialog.Content=stack;
            stack.Children.Add(new TextBlock { Text="Profile name",FontWeight=FontWeights.SemiBold,FontSize=16 });
            var name=new TextBox { Text=Profile.Name,MaxLength=32, Margin=new Thickness(0,12,0,10) };
            stack.Children.Add(name);
            var hint=new TextBlock { Text="Enter a new name to rename this profile, save a copy or create an empty profile.",
                TextWrapping=TextWrapping.Wrap, Foreground=Theme.Ink("B9BEC5"), Margin=new Thickness(0,0,0,16) };
            stack.Children.Add(hint);
            var buttons = new System.Windows.Controls.Primitives.UniformGrid { Columns=2 };
            stack.Children.Add(buttons);
            foreach (string op in new[]{"Rename","Save a copy","Create empty","Delete"})
            {
                var button=new Button { Content=op,Margin=new Thickness(3),IsEnabled=op!="Delete" || settings.Profiles.Count>1 };
                if (op=="Delete") button.Foreground=Theme.Led(5);
                buttons.Children.Add(button);
                button.Click += delegate
                {
                    string value=name.Text.Trim();
                    if (op=="Delete")
                    {
                        if (MessageBox.Show(dialog,"Delete the profile “"+Profile.Name+"” and its mappings?","Delete profile",
                            MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
                        settings.Profiles.RemoveAt(settings.Current);
                        settings.Current=0;
                    }
                    else
                    {
                        if (value=="" || settings.Profiles.Any(p=> Profile.Same(p.Name,value) && (p!=Profile || op!="Rename")))
                        {
                            hint.Text="Enter a unique profile name first.";
                            hint.Foreground=Theme.Led(9); return;
                        }
                        if (op=="Rename") Profile.Name=value;
                        else
                        {
                            var copy=op=="Save a copy" ? Profile.Copy() : new Profile { ScreensInitialized=true };
                            copy.Name=value;
                            settings.Profiles.Add(copy);
                            settings.Current=settings.Profiles.Count-1;
                        }
                    }
                    dialog.Close();
                    ResetUndo(); Save(true); RefreshProfiles(); Select(true,8); SwitchPane(true); Paint();
                };
            }
            name.SelectAll();
            dialog.Loaded += delegate { name.Focus(); };
            dialog.PreviewKeyDown += (s,e)=> { if (e.Key==System.Windows.Input.Key.Escape) dialog.Close(); };
            dialog.ShowDialog();
        }

        // Exercise the same routed click as a local edit, including on active
        // screen selectors, with the MIDI engine stopped and persistence disabled.
        void CheckSelection(bool isFader,int control)
        {
            var tile=tiles.Single(t=>t.Fader==isFader && t.Index==control);
            var original=Profile;
            var mapping=isFader ? Profile.Faders[control] : Profile.Pads[control];
            SwitchPane(true);
            for (int click=0;click<2;click++)
            {
                var mouse=new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
                    Environment.TickCount,System.Windows.Input.MouseButton.Left)
                    { RoutedEvent=UIElement.MouseDownEvent };
                tile.RaiseEvent(mouse);
                if (!mouse.Handled || library || fader!=isFader || index!=control || Profile!=original ||
                    rowMode!=(!isFader && !Profile.Row(control).Empty) ||
                    mapping!=(isFader ? Profile.Faders[control] : Profile.Pads[control]))
                    throw new Exception("Click must only select the existing mapping for editing.");
            }
        }

        // Deterministic UI smoke test. Never opens MIDI ports, launches an app,
        // writes profiles, or sets volume. The background uses real Windows data.
        void Previews()
        {
            var windows=new WindowsApps();
            using (var audio=new WindowsAudio())
                live=new Live { Audio=audio.Scan(), Shortcuts=Catalog.All(windows.Shortcuts()), Device="Preview • MIDI off" };
            live.UpdateWindows(windows.Displays(),windows.ScanWindows());
            settings=new Settings();
            settings.Profiles.Add(Profile.Starter(live.Audio,live.Windows,live.Shortcuts));
            Profile.InitializeScreens(live.Screens.Select(s=>s.Display).ToList());
            RefreshProfiles();
            var sample=settings;
            var saved=Settings.Load(Settings.FileName);
            if (saved!=null)
            {
                settings=saved;
                Profile.InitializeScreens(live.Screens.Select(s=>s.Display).ToList());
                RefreshProfiles();
            }
            var content=(FrameworkElement)window.Content;
            Select(true,8);
            SwitchPane(true); Paint();
            Capture(content,"preview.png",1286,701);
            var inherited=tiles.FirstOrDefault(t=>!t.Fader && Profile.Row(t.Index).Empty &&
                Profile.Pads[t.Index].Kind.StartsWith("mute",StringComparison.Ordinal) &&
                live.AppShortcut(Profile,Profile.Pads[t.Index])>=0);
            if (inherited!=null)
            {
                int n=inherited.Index;
                int source=live.AppShortcut(Profile,Profile.Pads[n]);
                CheckSelection(false,n);
                if (Get<Border>("LinkedColor").Visibility!=Visibility.Visible ||
                    Get<StackPanel>("ColorBlock").Visibility==Visibility.Visible)
                    throw new Exception("Inherited pad should show the shortcut instead of a separate palette.");
                Capture(content,"preview-linked.png",1286,701);
                Button("EditAppColor").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                if (fader || rowMode || index!=source)
                    throw new Exception("Edit color should select the source shortcut.");
            }
            CheckSelection(true,8);
            CheckSelection(false,0);
            CheckSelection(false,56);
            Capture(content,"preview-color.png",1286,701);
            SwitchPane(true);
            ChooseList(0);
            Capture(content,"preview-all.png",1286,701);
            ChooseList(2);
            Capture(content,"preview-outputs.png",1286,701);
            int firstRow=Array.FindIndex(Profile.Rows,r=>!r.Empty);
            if (firstRow>=0)
            {
                var first=(7-firstRow)*8;
                var occupied=Enumerable.Range(first,8).Where(n=>live.Slot(Profile,n)!=null);
                CheckSelection(false,occupied.DefaultIfEmpty(first).First());
                Capture(content,"preview-screen.png",1286,701);
            }
            settings=sample;
            RefreshProfiles();
            if (live.Screens.Count>0)
            {
                var screen=new Source { Value=Profile.ScreenBinding(live.Screens[0].Display,0,"screen") };
                if (!Place(screen,false,33,false) || Profile.Row(33).Kind!="screen") throw new Exception("Screen drop failed");
                if (!Place(screen,true,7,false) || Profile.Faders[7].Kind!="follow") throw new Exception("Follow drop failed");
                Undo(); Undo();
                if (!Profile.Row(33).Empty) throw new Exception("Undo failed");
                if (Profile.Row(48).Empty) throw new Exception("Screen initialization failed");
                Select(false,48);
                Commit(new Binding(),true);
                if (!Profile.Row(48).Empty || rowMode) throw new Exception("Unlink failed");
                SelectRow(1);
                actions.SelectedIndex=1;
                targets.SelectedIndex=1;
                if (Profile.Row(48).Empty || !rowMode) throw new Exception("Row selector failed");
            }
            if (live.Windows.Count!=0)
            {
                var item=AppSource(live.Windows[0],true,false);
                if (!Place(item,true,7,false) || Profile.Faders[7].Kind!="app") throw new Exception("App volume drop failed");
                if (!Place(item,false,21,false) || Profile.Pads[21].Kind!="focus") throw new Exception("App focus drop failed");
                if (!Place(item,false,21,true) || Profile.Pads[21].Kind!="muteApp") throw new Exception("Mute drop failed");
                Undo(); Undo(); Undo();
            }
            if (live.Audio.Outputs.Count>0)
            {
                var item=new Source { Value=Binding.Audio("output",live.Audio.Outputs[0]) };
                if (!Place(item,true,8,false) || Profile.Faders[8].Kind!="output") throw new Exception("Output drop failed");
                if (!Place(item,false,0,false) || Profile.Pads[0].Kind!="muteOutput") throw new Exception("Output mute failed");
                Undo(); Undo();
            }
            SelectRow(0);
            if (!lightRow) throw new Exception("Expected row lighting scope");
            brightness.SelectedIndex=2;
            pattern.SelectedIndex=1;
            if (Profile.Style(62).Brightness!=65 || Profile.Style(56).Effect!="blink") throw new Exception("Row lighting failed");
            Select(false,56);
            pattern.SelectedIndex=2;
            if (Profile.Style(57).Effect!="blink" || Profile.Style(56).Effect!="pulse") throw new Exception("Pad override failed");
            Capture(content,"preview-pad.png",1286,701);
            Button("Inherit").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if (Profile.Style(56).Effect!="blink") throw new Exception("Pad inheritance failed");
            pattern.SelectedIndex=0;
            Button("RowLight").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Button("Inherit").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if (Profile.PadLights[56]!=null || Profile.Style(56).Effect!="blink") throw new Exception("Row reset failed");
            Select(false,21);
            actions.SelectedIndex=4;
            targets.SelectedIndex=2;
            if (Selected.Kind!="mute" || Selected.Id!="1") throw new Exception("Pad editor failed");
            Select(true,7);
            actions.SelectedIndex=2;
            if (live.Audio.Outputs.Count==0) actions.SelectedIndex=1;
            else targets.SelectedIndex=1;
            if (live.Audio.Outputs.Count>0 && Selected.Kind!="output") throw new Exception("Fader editor failed");
            label.Text="Custom";
            if (Selected.Label!="Custom") throw new Exception("Custom label failed");
            Select(false,0);
            Capture(content,"preview-mute.png",1218,701);
        }
        static void Capture(FrameworkElement content,string file,int w,int h)
        {
            content.Measure(new Size(w,h));
            content.Arrange(new Rect(0,0,w,h));
            content.UpdateLayout();
            var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            var visual=new DrawingVisual();
            using (var dc=visual.RenderOpen()) dc.DrawRectangle(Theme.Ink("121416"),null,new Rect(0,0,w,h));
            bmp.Render(visual); bmp.Render(content);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var stream=File.Create(file)) png.Save(stream);
        }
    }
}
