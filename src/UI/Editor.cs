using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace AkaiControl
{
    internal sealed class Choice
    {
        public string Key, Text;
        public Binding Value;
        public Choice(string key,string text) { Key=key; Text=text; }
        public Choice(string text,Binding value) { Key=value.Id; Text=text; Value=value; }
        public override string ToString() { return Text; }
    }

    internal sealed partial class Deck
    {
        Settings settings;
        Live live;
        Profile Profile { get { return settings.Active; } }
        bool changing, fader = true;
        int index = 8;
        string draft = "";
        readonly List<Tile> tiles = new List<Tile>();
        readonly List<Border> swatches = new List<Border>();
        ComboBox actions,targets,profiles;
        TextBox label;
        Binding Selected { get { return fader ? Profile.Faders[index] : rowMode ? Profile.Row(index) : Profile.Pads[index]; } }
        T Get<T>(string name) where T : FrameworkElement { return (T)window.FindName(name); }
        TextBlock Text(string name) { return Get<TextBlock>(name); }
        Button Button(string name) { return Get<Button>(name); }
        void Show(string name, bool value) { Get<FrameworkElement>(name).Visibility = value ? Visibility.Visible : Visibility.Collapsed; }

        void WireEditor()
        {
            for (int i=0; i<64; i++) AddTile(false,56-i/8*8+i%8);
            for (int i=0; i<9; i++) AddTile(true,i);
            WireSources();
            WireLights();
            profiles = Get<ComboBox>("Profiles");
            actions = Get<ComboBox>("Actions");
            targets = Get<ComboBox>("Targets");
            label = Get<TextBox>("Label");
            for (int i=0; i<Theme.Palette.Length; i++)
            {
                int color = Theme.Palette[i];
                var dot = new Border { Width=19,Height=19,CornerRadius=new CornerRadius(10),Background=Theme.Swatch(color) };
                var ring = new Border { Width=26,Height=26,CornerRadius=new CornerRadius(13),BorderThickness=new Thickness(1.5),
                    Background=Brushes.Transparent, Child=dot, ToolTip=Theme.Names[i], Cursor=Cursors.Hand };
                ring.MouseLeftButtonDown += delegate { var b = Selected.Copy(); b.Color=color; Commit(b,false); };
                Get<Panel>("Colors").Children.Add(ring);
                swatches.Add(ring);
            }
            profiles.SelectionChanged += delegate
            {
                if (changing || profiles.SelectedIndex < 0 || settings == null) return;
                ResetUndo();
                settings.Current=profiles.SelectedIndex;
                Save(true); Select(fader,index);
            };
            actions.SelectionChanged += delegate
            {
                if (changing || actions.SelectedItem == null) return;
                var kind = ((Choice)actions.SelectedItem).Key;
                if (kind == "") { Commit(new Binding(),true); return; }
                if (kind == "master" || kind == "muteMaster")
                {
                    var b = Binding.Master(); b.Kind=kind; b.Color=33; Commit(b,true); return;
                }
                if (AppKind(kind) && AppKind(Selected.Kind) && !String.IsNullOrEmpty(Selected.Id))
                {
                    var b = Selected.Copy(); b.Kind=kind; Commit(b,true); return;
                }
                draft = kind;
                PopulateEditor();
            };
            targets.DropDownOpened += delegate { if (!changing) PopulateTargets(); };
            targets.SelectionChanged += delegate
            {
                if (changing || targets.SelectedItem == null) return;
                var choice = (Choice)targets.SelectedItem;
                if (choice.Value == null) return;
                Binding b = choice.Value.Copy();
                if (!Selected.Empty && !rowMode) b.Color = Selected.Color;
                if (b.Kind == Selected.Kind && b.Id == Selected.Id) b.Label = Selected.Label;
                Commit(b,true);
            };
            label.TextChanged += delegate
            {
                if (changing || Selected.Empty) return;
                var b = Selected.Copy(); b.Label=label.Text; Commit(b,false);
            };
            Button("EditAppColor").Click += delegate
            {
                int source=live.AppShortcut(Profile,Selected);
                if (source>=0) Select(false,source);
            };
            Button("Pickup").Click += delegate { Remember(); Profile.Pickup = !Profile.Pickup; Save(true); Paint(); };
            Button("Clear").Click += delegate { Commit(new Binding(),true); };
            Button("Pause").Click += delegate { if (live != null) engine.SetPaused(!live.Paused); };
            Button("Learn").Click += delegate { if (live != null) engine.Learn(!live.Learn); };
            Button("Browse").Click += delegate { Browse(); };
            Button("Manage").Click += delegate { Manage(); };
            Button("Tray").Click += delegate { Hide(); };
            window.PreviewKeyDown += delegate(object sender,KeyEventArgs e)
            {
                if (e.Key == Key.Escape && live != null && live.Learn) engine.Learn(false);
            };
        }
        void AddTile(bool isFader,int i)
        {
            var tile = new Tile(isFader,i);
            WireDrop(tile,isFader,i,false);
            tile.Place=delegate
            {
                if (armed==null) return false;
                Place(armed,isFader,i,(Keyboard.Modifiers & ModifierKeys.Shift)!=0);
                return true;
            };
            tile.Select += Select;
            tiles.Add(tile);
            Get<Panel>(isFader ? "Faders" : "Pads").Children.Add(tile);
        }
        void Select(bool isFader,int i)
        {
            if (settings == null) return;
            fader=isFader; index=i;
            rowMode=!fader && !Profile.Row(i).Empty;
            lightRow=false;
            SwitchPane(false);
            draft=Selected.Kind;
            PopulateEditor();
            if (live.Learn) engine.Learn(false);
        }
        void Commit(Binding b,bool reload)
        {
            Remember();
            if (rowMode)
            {
                Profile.Rows[7-index/8]=b;
                if (b.Empty) { rowMode=false; lightRow=false; b=Profile.Pads[index]; }
            }
            else if (fader) Profile.Faders[index] = b;
            else Profile.Pads[index] = b;
            draft = b.Kind;
            Save(false);
            if (reload) PopulateEditor();
            else Paint();
        }
        void Save(bool reset)
        {
            listKey="";
            engine.SetProfile(Profile,reset);
            if (preview) return;
            try
            {
                settings.Save(Settings.FileName);
                Text("Saved").Text = "Saved locally";
                Text("Saved").Foreground=Theme.Ink("A8AEB7");
                Text("Saved").ToolTip=Settings.FileName;
            }
            catch (Exception ex)
            {
                Text("Saved").Text = "Save failed";
                Text("Saved").Foreground=Theme.Led(5);
                Text("Saved").ToolTip=ex.Message;
            }
        }
        void RefreshProfiles()
        {
            changing=true;
            profiles.ItemsSource=settings.Profiles.Select(p=>p.Name).ToList();
            profiles.SelectedIndex=settings.Current;
            changing=false;
        }
        static bool AppKind(string kind)
        {
            return kind == "open" || kind == "launch" || kind == "focus" || kind == "app" || kind == "muteApp";
        }
        void PopulateEditor()
        {
            changing=true;
            var options = new List<Choice> { new Choice("","Unassigned") };
            if (rowMode)
            {
                options.Clear();
                options.Add(new Choice("","Manual pads"));
                options.Add(new Choice("screen","Switch apps on screen"));
            }
            else if (fader)
            {
                options.Add(new Choice("master","Master volume"));
                options.Add(new Choice("output","Output volume"));
                options.Add(new Choice("app","App volume"));
                options.Add(new Choice("follow","Front app on screen"));
            }
            else
            {
                options.Add(new Choice("open","Launch or focus app"));
                options.Add(new Choice("focus","Focus open app"));
                options.Add(new Choice("launch","Launch shortcut"));
                options.Add(new Choice("mute","Mute / unmute fader"));
                options.Add(new Choice("muteMaster","Mute / unmute master"));
                options.Add(new Choice("muteOutput","Mute / unmute output"));
                options.Add(new Choice("muteApp","Mute / unmute app"));
            }
            actions.ItemsSource=options;
            actions.SelectedItem=options.FirstOrDefault(x=>x.Key == draft);
            label.Text = Selected.Label ?? "";
            Show("TargetBlock",draft!="" && draft!="master" && draft!="muteMaster");
            Show("Browse",AppKind(draft));
            Text("ActionCaption").Text=rowMode ? "Row mode" : "Action";
            Text("TargetCaption").Text=rowMode || draft=="follow" ? "Screen" : AppKind(draft) ? "Application" : draft=="mute" ? "Linked fader" : "Audio output";
            PopulateTargets();
            changing=false;
            Paint();
        }

        void PopulateTargets()
        {
            var items = new List<Choice>();
            string prompt = "Choose a target…";
            if (draft=="screen" || draft=="follow")
            {
                prompt="Choose a screen…";
                for (int i=0;i<live.Screens.Count;i++)
                {
                    var screen=live.Screens[i];
                    items.Add(new Choice(screen.Display.Name,Profile.ScreenBinding(screen.Display,i,draft)));
                }
            }
            else if (draft == "mute")
            {
                prompt = "Choose a fader…";
                for (int i=0;i<9;i++)
                {
                    var b=Profile.Faders[i];
                    items.Add(new Choice((i+1)+"   ·   "+(b.Empty ? "Unassigned" : b.Title),Binding.Mute(i)));
                }
            }
            else if (draft == "output" || draft == "muteOutput")
            {
                prompt = "Choose an output…";
                foreach (var t in live.Audio.Outputs)
                    items.Add(new Choice(t.Name,Binding.Audio(draft,t)));
            }
            else if (AppKind(draft))
            {
                prompt = "Choose an app or type to find…";
                var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in live.Audio.Apps)
                    if (listed.Add(t.Id) && (!String.IsNullOrEmpty(t.Path) || draft=="app" || draft=="muteApp"))
                        items.Add(new Choice(t.Name+"   ·   Audio",Binding.Audio(draft,t)));
                foreach (var w in live.Windows)
                    if (listed.Add(w.Id)) items.Add(new Choice(w.Name+"   ·   Open",Binding.App(draft,w,37)));
                foreach (var w in live.Shortcuts)
                    items.Add(new Choice(w.Name+"   ·   Start menu",Binding.App(draft,w,48)));
            }
            Choice current = null;
            if (draft == Selected.Kind && !Selected.Empty)
            {
                current=items.FirstOrDefault(x=>Profile.Same(x.Key,Selected.Id) &&
                    (!AppKind(draft) || Profile.Same(x.Value.Path,Selected.Path)));
                if (current == null)
                {
                    current = new Choice(Selected.Name,Selected);
                    items.Insert(0,current);
                }
            }
            else
            {
                current=new Choice("",prompt);
                items.Insert(0,current);
            }
            bool previous=changing;
            changing=true;
            targets.ItemsSource=items;
            targets.SelectedItem=current;
            targets.ToolTip=current.Value == null ? prompt : String.IsNullOrEmpty(current.Value.Path) ? current.Value.Name : current.Value.Path;
            changing=previous;
        }
        AppInfo PickApplication()
        {
            var chooser = new Microsoft.Win32.OpenFileDialog {
                Title="Choose an application or shortcut",Filter="Applications and shortcuts|*.exe;*.lnk",
                DereferenceLinks=false,CheckFileExists=true };
            if (chooser.ShowDialog(window)!=true) return null;
            var id=WindowsApps.IdFor(chooser.FileName);
            if (String.IsNullOrEmpty(id))
            {
                MessageBox.Show(window,"Choose a local .exe or a shortcut pointing to one.","Unsupported application");
                return null;
            }
            return new AppInfo { Id=id,Name=Path.GetFileNameWithoutExtension(chooser.FileName),Path=chooser.FileName };
        }
        void Browse()
        {
            var app=PickApplication();
            if (app!=null) Commit(Binding.App(draft,app,Selected.Empty ? 37 : Selected.Color),true);
        }

        void Paint()
        {
            if (settings == null || live == null) return;
            foreach (var t in tiles) t.Update(Profile,live,!library && t.Fader==fader && t.Index==index);
            for (int r=0;r<8;r++)
            {
                var row=Profile.Rows[r];
                var button=rowHandles[r];
                var monitor=live.Screen(row.Id);
                button.Foreground=row.Empty ? Theme.Ink("9DA4AE") : Theme.Led(row.Color);
                button.Background=row.Empty ? Brushes.Transparent : Theme.Led(row.Color,"16");
                button.BorderBrush=row.Empty ? Brushes.Transparent : Theme.Led(row.Color,"68");
                button.ToolTip=row.Empty ? "Edit lighting or add a screen switcher on row "+(char)('A'+r) :
                    (monitor==null ? row.Name+" disconnected" : monitor.Display.Name+"   ·   "+monitor.Count+" apps")+
                    "\nClick to change the screen or restore manual pads.";
            }
            PaintSources();
            Get<System.Windows.Shapes.Ellipse>("Connected").Fill = live.Paused ? Theme.Led(0) :
                live.Input && live.Output ? Theme.Ink("C1F485") : Theme.Led(9);
            Text("Device").Text = live.Paused ? "MIDI paused" : live.Device;
            Text("Device").ToolTip=live.Device;
            string title="Deck  •  "+(live.Paused ? "MIDI paused" : live.Device);
            if (window.Title!=title) window.Title=title;
            Text("PauseText").Text = live.Paused ? "Resume" : "Pause";
            Text("PauseIcon").Text = live.Paused ? "\uE768" : "\uE769";
            Button("Pause").ToolTip = live.Paused ? "Connect to APC mini mk2" : "Release MIDI ports for other apps";
            Button("Learn").IsEnabled = live.Input;
            Text("LearnText").Text = live.Learn ? "Cancel selection" : "Select by MIDI";
            Button("Learn").Background = Theme.Ink(live.Learn ? "3D5729" : "292C30");
            if (!inDrag && armed==null) Text("Activity").Text = live.Learn ? "Move a fader or press a pad to edit its mapping. Press Esc to cancel." :
                DateTime.UtcNow<noticeUntil ? notice :
                live.Message != "" ? live.Message : live.Audio.Error != "" ? live.Audio.Error :
                live.Paused ? "MIDI paused. The controller is available to other apps." :
                !live.Input || !live.Output ? live.Device + "   ·   Retrying automatically" :
                "Click a pad or fader to edit it. Use the APC to run actions and adjust volume.";
            Text("Summary").Text = live.Audio.Outputs.Count + " outputs     ·     " + live.Audio.Apps.Count + " audio apps";
            Get<Border>("Switch").Background=Theme.Ink(Profile.Pickup ? "C1F485" : "838A94");
            Get<System.Windows.Shapes.Ellipse>("Knob").HorizontalAlignment=Profile.Pickup ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            if (!library) UpdateInspector();
            SyncLightTimer();
        }
        void PaintRowInspector(Binding b)
        {
            var screen=live.Screen(b.Id);
            var app=live.Slot(Profile,index);
            Text("Selected").Text="Row "+(char)('A'+7-index/8)+(b.Empty ? "    ·    Manual pads" : "    ·    Screen selector");
            Text("EditorIcon").Text="\uE7F4";
            Text("Availability").Text=b.Empty ? (draft=="screen" ? "Choose a display" : "Individual actions") : screen==null ? "Disconnected" :
                screen.Count+(screen.Count==1 ? " app" : " apps")+"   ·   Page "+(screen.Page+1)+" of "+screen.Pages;
            Text("Availability").Foreground=screen==null ? Theme.Led(0) : Theme.Led(b.Color);
            Show("Customize",!b.Empty);
            Show("ColorBlock",true);
            for (int i=0;i<swatches.Count;i++) swatches[i].BorderBrush=b.Color==Theme.Palette[i] ? Brushes.White : Brushes.Transparent;
            int source=Profile.ShortcutNote(app);
            Text("Details").Text=app==null ? (b.Empty ? "Manual row" : b.Name) :
                Engine.PadName(index)+"   ·   "+app.Name+(app.Front ? "   ·   Front" : app.Minimized ? "   ·   Minimized" : "");
            Text("Details").ToolTip=Text("Details").Text;
            if (source>=0) Text("ColorCaption").Text="Fallback color   ·   "+Engine.PadName(index)+" follows "+Engine.PadName(source);
            Text("Hint").Text=b.Empty ? "Choose Switch apps on screen to show open apps here. Your manual pad assignments will stay saved." :
                (source>=0 ? "Color follows "+Engine.PadName(source)+". " : "")+"Apps without a matching shortcut use the fallback color." +
                (screen!=null && screen.Pages>1 ? "\n\nUse the scene button to the right of this row to turn the page." : "");
            Show("InfoPanel",b.Empty || screen==null || screen.Pages>1);
            Text("Selected").ToolTip=Text("Hint").Text+(b.Empty ? "" : "\nHold an app pad for 5 seconds to select its audio output.");
            Show("Clear",!b.Empty);
        }
        void UpdateInspector()
        {
            var b=Selected;
            Show("InfoPanel",fader || b.Empty || draft!=b.Kind);
            Show("LinkedColor",false);
            Show("LabelCaption",!rowMode);
            Show("LabelBlock",!rowMode);
            Text("ColorCaption").Text=rowMode ? "Fallback color for apps without shortcuts" : "Pad color";
            PaintLights();
            Button("Clear").Content=rowMode ? "Restore manual pads" : "Clear mapping";
            if (rowMode) { PaintRowInspector(b); return; }
            var linked=Profile.Linked(b);
            var target=live.Resolve(linked);
            bool pending = draft != b.Kind;
            bool configured = !b.Empty && !pending;
            bool available = configured && (fader ? target!=null : live.Light(Profile,index)!=0);
            bool audio = fader || draft.StartsWith("mute");
            var app = live.FindWindow(b);
            Text("Selected").Text = fader ? "Fader "+(index+1) : Engine.PadName(index);
            Text("EditorIcon").Text = fader ? "\uE9E9" : "\uE80A";
            Text("Availability").Text = pending ? "Choose a target to apply" : b.Empty ? "Unassigned" :
                !available ? "Inactive" : target!=null ? (target.Muted ? "Muted" : "Active") + "   ·   " + Math.Round(target.Volume*100)+"%" :
                app!=null && b.Kind!="launch" ? (app.Foreground ? "Focused" : "Window open") : "Ready to launch";
            Text("Availability").Foreground = Theme.Ink(pending ? "F8B86D" : !available ? "A8AEB7" : target!=null && target.Muted ? "FF747B" : "C1F485");
            Show("Customize",configured);
            int colorSource=configured && audio ? live.AppShortcut(Profile,b) : -1;
            Show("ColorBlock",!fader && colorSource<0);
            if (colorSource>=0)
            {
                var shortcut=Profile.Pads[colorSource];
                Show("LinkedColor",true);
                Get<System.Windows.Shapes.Ellipse>("AppSwatch").Fill=Theme.Swatch(shortcut.Color);
                Text("AppColorLabel").Text="Color from "+Engine.PadName(colorSource)+"   ·   "+Theme.Short(shortcut);
                Button("EditAppColor").ToolTip="Edit the shortcut color for "+shortcut.Title;
            }
            Show("Clear",!b.Empty || pending);
            Text("Placeholder").Text = linked.Empty ? b.Name : linked!=b ? Theme.Short(linked) : Theme.Short(new Binding {Kind=linked.Kind,Name=linked.Name,Id=linked.Id});
            Show("Placeholder",String.IsNullOrEmpty(label.Text));
            for (int i=0;i<swatches.Count;i++) swatches[i].BorderBrush = b.Color == Theme.Palette[i] ? Brushes.White : Brushes.Transparent;
            string detail="",hint="";
            if (!configured)
            {
                detail=pending ? "Select a target" : "Choose an action";
                hint=pending ? "Your previous mapping stays in place until you choose a target." :
                    fader ? "Control the Windows default, a specific output or an app's audio sessions." :
                    "Assign an app shortcut, focus an open window or toggle mute for an audio control.";
            }
            else if (audio)
            {
                detail=target==null ? (linked.Empty ? "Unassigned fader" : linked.Name) : target.Name;
                if (linked.Kind=="follow")
                {
                    var front=live.Front(linked.Id);
                    detail=linked.Name+"   ·   "+(front==null ? "No front app" : front.Name);
                    hint=available ? "Volume follows the front app on this display. Changing apps resets soft takeover." :
                        "Waiting for a front app with an audio session on this screen.";
                }
                else if (linked.Empty) hint="Assign an audio target to this fader to enable the pad.";
                else if (linked.Kind=="app" || linked.Kind=="muteApp")
                    hint=available ? "Controls all audio sessions for " + linked.Id + ".exe across outputs." :
                        "Waiting for " + linked.Id + ".exe to create an audio session. Try playing sound in the app.";
                else if (linked.Kind=="master" || linked.Kind=="muteMaster")
                    hint="Follows the Windows default output when you switch devices.";
                else hint=available ? "Stays linked to this output when the Windows default changes." : "Reconnect this output to restore control.";
                if (fader && available && Profile.Pickup)
                    hint+="\n\nMove the fader to "+Math.Round(target.Volume*100)+"% to take control without a jump.";
                if (!fader) hint+=live.AudioPadColor(Profile,b)==5 ?
                    " The red pad dims when muted." : " A red pad means muted.";
            }
            else
            {
                detail=b.Name;
                hint = draft=="focus" ? "Only active while a window is open. A green dot in Deck shows focus." :
                    draft=="launch" ? "Launches the shortcut on each press. The pad goes dark if the target is missing." :
                    "Focuses an open window or launches the app. A green dot in Deck shows focus.";
                if (available) hint+="\nHold the pad for 5 seconds to select the app's audio output.";
                if (!available && draft!="focus") hint="The selected app is unavailable. Browse to its new location.";
            }
            Text("Details").Text=detail; Text("Details").ToolTip=detail;
            Show("InfoPanel",fader || !configured || !available);
            Text("Selected").ToolTip=hint;
            Text("Hint").Text=hint;
        }
    }
}
