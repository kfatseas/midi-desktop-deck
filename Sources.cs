using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AkaiControl
{
    internal sealed class Source
    {
        public Binding Value;
        public string Name { get { return Value.Name; } }
        public string Info { get; set; }
        public string Tip { get { return Name+"\n"+(String.IsNullOrEmpty(Value.Path) || Catalog.IsPackaged(Value.Path) ? Info : Value.Path); } }
        public string Badge { get; set; }
        public Brush BadgeColor { get; set; }
        public Brush NameColor { get { return AppColor==0 ? Theme.Ink("ECEDF0") : Theme.Led(AppColor); } }
        public int AppColor { get; set; }
        public string Glyph { get { return Value.Kind=="output" || Value.Kind=="master" ? "\uE767" : Icon==null ? "\uECAA" : ""; } }
        public ImageSource Icon { get { return AppIcon(Value.Path); } }
        // Only visible items ask for an image. Cache the small WPF copy, never an HICON.
        static readonly Dictionary<string,BitmapSource> icons=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);
        public static BitmapSource AppIcon(string path)
        {
            if (String.IsNullOrEmpty(path) || Catalog.IsPackaged(path)) return null;
            BitmapSource icon;
            if (icons.TryGetValue(path,out icon)) return icon;
            try
            {
                using (var appIcon=System.Drawing.Icon.ExtractAssociatedIcon(path))
                {
                    icon=Imaging.CreateBitmapSourceFromHIcon(appIcon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromWidthAndHeight(24,24));
                    icon.Freeze();
                }
            }
            catch (Exception) { icon=null; }
            icons[path]=icon;
            return icon;
        }

        public Binding ForControl(bool fader,bool mute)
        {
            Binding b=Value.Copy();
            if (b.Kind=="screen") b.Kind=fader ? "follow" : "screen";
            else if (b.Kind=="output") b.Kind=fader ? "output" : "muteOutput";
            else if (b.Kind=="master") b.Kind=fader ? "master" : "muteMaster";
            else if (fader) b.Kind="app";
            else if (mute || b.Kind=="app") b.Kind="muteApp";
            return b;
        }
    }

    internal sealed partial class Deck
    {
        bool library=true, rowMode;
        int sourceTab=1;
        string listKey="", monitorKey="";
        ListBox list;
        TextBox filter;
        Source armed, dragging;
        Point anchor;
        bool inDrag;
        string notice="";
        DateTime noticeUntil;
        readonly List<Profile> undo=new List<Profile>();
        readonly List<Button> rowHandles=new List<Button>();
        readonly List<Source> browsed=new List<Source>();
        readonly string[] filters={ "AllList","OpenList","OutList" };

        void Toast(string text)
        {
            notice=text;
            noticeUntil=DateTime.UtcNow.AddSeconds(4);
            Text("Activity").Text=text;
        }
        void Remember()
        {
            if (undo.Count>=32) undo.RemoveAt(0);
            undo.Add(Profile.Copy());
            Button("Undo").IsEnabled=true;
        }
        void ResetUndo()
        {
            undo.Clear();
            Button("Undo").IsEnabled=false;
        }
        void Undo()
        {
            if (undo.Count==0) return;
            settings.Profiles[settings.Current]=undo[undo.Count-1];
            undo.RemoveAt(undo.Count-1);
            Button("Undo").IsEnabled=undo.Count>0;
            Save(true);
            bool wasLibrary=library;
            Select(fader,index);
            SwitchPane(wasLibrary);
            Toast("Mapping change undone");
        }

        void WireSources()
        {
            list=Get<ListBox>("Sources");
            filter=Get<TextBox>("Filter");
            for (int i=0;i<8;i++)
            {
                int row=i;
                var button=new Button { Content=((char)('A'+i)).ToString(), Padding=new Thickness(0), Margin=new Thickness(2,3,2,3),
                    FontSize=12, Height=Double.NaN, MinHeight=16, BorderThickness=new Thickness(1) };
                button.Click+=delegate
                {
                    if (armed!=null && armed.Value.Kind=="screen") { Place(armed,false,(7-row)*8,false); return; }
                    SelectRow(row);
                };
                WireDrop(button,false,(7-row)*8,true);
                rowHandles.Add(button);
                Get<Panel>("RowHandles").Children.Add(button);
            }
            for (int i=0;i<filters.Length;i++)
            {
                int tab=i;
                Button(filters[i]).Click+=delegate { ChooseList(tab); };
            }
            Button("SourcesTab").Click+=delegate { SwitchPane(true); };
            Button("MapTab").Click+=delegate { SwitchPane(false); };
            Button("ClearFilter").Click+=delegate { filter.Clear(); filter.Focus(); };
            Button("PickFile").Click+=delegate
            {
                var app=PickApplication();
                if (app==null) return;
                var source=AppSource(app,false,false);
                browsed.RemoveAll(x=>Profile.Same(x.Value.Path,app.Path));
                browsed.Insert(0,source);
                ChooseList(0);
                filter.Text=source.Name;
                Arm(source);
            };
            filter.TextChanged+=delegate { Disarm(); listKey=""; PaintSources(); };
            list.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e)
            {
                var item=ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) as ListBoxItem;
                if (item==null) return;
                var source=item.DataContext as Source;
                if (source==null) return;
                anchor=e.GetPosition(window);
                dragging=source;
                if (armed==source) Disarm(); else Arm(source);
                list.Focus();
                e.Handled=true;
            };
            window.PreviewMouseMove+=DragMove;
            window.PreviewMouseLeftButtonUp+=delegate { if (!inDrag) dragging=null; };
            window.Deactivated+=delegate { if (!inDrag) dragging=null; };
            Button("Undo").Click+=delegate { Undo(); };
            window.PreviewKeyDown+=delegate(object sender,KeyEventArgs e)
            {
                if (e.Key==Key.Escape) { Disarm(); noticeUntil=DateTime.MinValue; }
                if (Keyboard.Modifiers!=ModifierKeys.Control) return;
                if (e.Key==Key.Z && !(Keyboard.FocusedElement is TextBox)) { Undo(); e.Handled=true; }
                if (e.Key==Key.F) { SwitchPane(true); filter.Focus(); filter.SelectAll(); e.Handled=true; }
            };
        }
        void SelectRow(int row)
        {
            if (settings==null) return;
            fader=false;
            index=(7-row)*8;
            rowMode=true;
            lightRow=true;
            draft=Profile.Rows[row].Kind;
            SwitchPane(false);
            PopulateEditor();
        }
        void SwitchPane(bool showSources)
        {
            library=showSources;
            Disarm();
            Show("Library",library);
            Show("Inspector",!library);
            Button("SourcesTab").Foreground=Theme.Ink(library ? "C1F485" : "BEC3CB");
            Button("MapTab").Foreground=Theme.Ink(library ? "BEC3CB" : "C1F485");
            Get<Border>("SourcesLine").BorderBrush=library ? Theme.Ink("C1F485") : Brushes.Transparent;
            Get<Border>("MapLine").BorderBrush=library ? Brushes.Transparent : Theme.Ink("C1F485");
            if (library) PaintSources();
            else Get<ScrollViewer>("Inspector").ScrollToHome();
        }
        void ChooseList(int tab)
        {
            sourceTab=tab;
            Disarm();
            listKey="";
            filter.Clear();
            PaintSources();
        }

        void Disarm()
        {
            armed=null;
            if (list!=null) list.SelectedIndex=-1;
        }
        void Arm(Source source)
        {
            armed=source;
            list.SelectedItem=source.Value.Kind=="screen" ? null : source;
            Text("Activity").Text=source.Value.Kind=="screen" ? "Select a row or fader for "+source.Name+". Esc cancels." :
                "Click a pad or fader to assign "+source.Name+". Esc cancels.";
        }
        void DragMove(object sender,MouseEventArgs e)
        {
            if (inDrag) return;
            if (e.LeftButton!=MouseButtonState.Pressed) { dragging=null; return; }
            if (dragging==null) return;
            Point now=e.GetPosition(window);
            if (Math.Abs(now.X-anchor.X)<SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(now.Y-anchor.Y)<SystemParameters.MinimumVerticalDragDistance) return;
            inDrag=true;
            Arm(dragging);
            try { DragDrop.DoDragDrop((DependencyObject)sender,new DataObject("Deck.Source","local"),DragDropEffects.Copy); }
            finally
            {
                inDrag=false;
                dragging=null;
                Disarm();
                ClearHighlight();
                Paint();
            }
        }
        void ClearHighlight()
        {
            foreach (var t in tiles) t.Highlight(false);
        }
        void WireDrop(FrameworkElement element,bool isFader,int i,bool rowOnly)
        {
            element.AllowDrop=true;
            DragEventHandler over=delegate(object s,DragEventArgs e)
            {
                bool internalDrag=inDrag && dragging!=null && e.Data.GetDataPresent("Deck.Source");
                bool screen=internalDrag && dragging.Value.Kind=="screen";
                bool allowed=settings!=null && (internalDrag || e.Data.GetDataPresent(DataFormats.FileDrop)) &&
                    (screen || !rowOnly && (isFader || Profile.Row(i).Empty));
                e.Effects=allowed ? DragDropEffects.Copy : DragDropEffects.None;
                foreach (var t in tiles)
                    t.Highlight(allowed && t.Fader==isFader && (t.Index==i || (screen && !isFader && t.Index/8==i/8)));
                if (allowed)
                    Text("Activity").Text=screen ? (isFader ? "Follow the front app's volume" : "Use this row to switch apps on "+dragging.Name) :
                        (isFader ? "Assign volume to fader "+(i+1) : "Assign "+Engine.PadName(i));
                else if (internalDrag) Text("Activity").Text="This row follows a screen. Choose a manual row or unlink the screen first.";
                e.Handled=true;
            };
            element.DragEnter+=over;
            element.DragOver+=over;
            element.DragLeave+=delegate { ClearHighlight(); };
            element.Drop+=delegate(object sender,DragEventArgs e)
            {
                ClearHighlight();
                Source item=inDrag ? dragging : null;
                if (item==null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    var files=e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files!=null && files.Length==1)
                    {
                        var id=WindowsApps.IdFor(files[0]);
                        if (!String.IsNullOrEmpty(id))
                            item=AppSource(new AppInfo { Id=id, Name=Path.GetFileNameWithoutExtension(files[0]), Path=files[0] },false,false);
                    }
                }
                e.Effects=DragDropEffects.None;
                if (item!=null && (!rowOnly || item.Value.Kind=="screen") &&
                    Place(item,isFader,i,(e.KeyStates&DragDropKeyStates.ShiftKey)!=0)) e.Effects=DragDropEffects.Copy;
                else if (item==null) Toast("Drop one local application or Windows shortcut.");
                e.Handled=true;
            };
        }
        bool Place(Source item,bool isFader,int i,bool mute)
        {
            var b=item.ForControl(isFader,mute);
            if (!isFader && b.Kind!="screen" && !Profile.Row(i).Empty)
            {
                Toast("Unlink this screen row before assigning individual pads.");
                return false;
            }
            Remember();
            Disarm();
            fader=isFader; index=i;
            rowMode=b.Kind=="screen";
            lightRow=rowMode;
            if (rowMode) Profile.Rows[7-i/8]=b;
            else if (fader) Profile.Faders[i]=b;
            else Profile.Pads[i]=b;
            draft=b.Kind;
            Save(false);
            PopulateEditor();
            Toast((rowMode ? "Row "+(char)('A'+7-i/8) : fader ? "Fader "+(i+1) : Engine.PadName(i))+"   ·   "+b.Name+"   ·   Ctrl+Z to undo");
            return true;
        }

        static Source AppSource(AppInfo app,bool open,bool audioOnly)
        {
            return new Source { Value=Binding.App(audioOnly ? "app" : open ? "focus" : "open",app,open ? 48 : 37),
                Info=audioOnly ? "Audio session" : open ? "Open window" : Catalog.IsPackaged(app.Path) ? "Windows app" : "Desktop app",
                Badge="",BadgeColor=Theme.Ink("C1F485") };
        }

        List<Source> Items()
        {
            var items=new List<Source>();
            if (sourceTab==2)
            {
                var master=Binding.Master(); master.Color=33;
                items.Add(new Source { Value=master, Info="Windows default output", Badge="Master", BadgeColor=Theme.Ink("C1F485") });
                foreach (var t in live.Audio.Outputs)
                {
                    var b=Binding.Audio("output",t); b.Color=33;
                    items.Add(new Source { Value=b, Info=Profile.Same(live.Audio.DefaultId,t.Id) ? "Default output" : "Playback device",
                        Badge=t.Muted ? "Muted" : Math.Round(t.Volume*100)+"%", BadgeColor=t.Muted ? Theme.Led(5) : Theme.Led(33) });
                }
                return items;
            }
            if (sourceTab==0)
            {
                items.AddRange(browsed);
                foreach (var app in live.Shortcuts)
                    if (!browsed.Any(x=>Profile.Same(x.Value.Path,app.Path))) items.Add(AppSource(app,false,false));
                foreach (var w in live.Windows)
                    if (!items.Any(x=>Profile.Same(w.Id,x.Value.Id))) items.Add(AppSource(w,false,false));
                foreach (var item in items)
                    if (live.Windows.Any(w=>Profile.Same(w.Id,item.Value.Id))) item.Badge="Open";
                return items.OrderBy(s=>s.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
            }
            foreach (var w in live.Windows)
            {
                var item=AppSource(w,true,false);
                var screens=live.Screens.Where(s=>s.Slots.Any(a=>a!=null && Profile.Same(a.Id,w.Id))).ToList();
                item.Info=screens.Count==0 ? "Open window" : String.Join("  /  ",screens.Select(s=>s.Display.Name.Split('·')[0].Trim()));
                if (w.Minimized) item.Info+="   ·   Minimized";
                else if (screens.Any(s=>s.Front!=null && Profile.Same(s.Front.Id,w.Id))) item.Info+="   ·   Front";
                var audio=live.Audio.Apps.FirstOrDefault(a=>Profile.Same(a.Id,w.Id));
                item.Badge=audio==null ? "" : audio.Muted ? "Muted" : "Audio";
                if (audio!=null && audio.Muted) item.BadgeColor=Theme.Led(5);
                items.Add(item);
            }
            foreach (var t in live.Audio.Apps)
            {
                if (live.Windows.Any(w=>Profile.Same(w.Id,t.Id))) continue;
                var item=AppSource(new AppInfo { Name=t.Name,Id=t.Id,Path=t.Path },true,true);
                item.Info="Audio only   ·   No window";
                item.Badge=t.Muted ? "Muted" : "Audio";
                if (t.Muted) item.BadgeColor=Theme.Led(5);
                items.Add(item);
            }
            return items;
        }

        void PaintSources()
        {
            if (live==null || settings==null || !library || inDrag || dragging!=null) return;
            string query=filter.Text.Trim();
            for (int i=0;i<3;i++)
            {
                bool active=i==sourceTab;
                Button(filters[i]).Background=active ? Theme.Ink("353B3E") : Brushes.Transparent;
                Button(filters[i]).Foreground=Theme.Ink(active ? "F2F4F6" : "A4ABB4");
            }
            Show("PickFile",sourceTab==0);
            Show("SearchHint",filter.Text.Length==0);
            Show("ClearFilter",filter.Text.Length!=0);
            Text("DropHelp").Text=sourceTab==0 ? "Drag an app to a pad to assign a shortcut, or to a fader to assign volume." :
                sourceTab==1 ? "Assign focus to a pad or volume to a fader. Shift-drop on a pad to assign mute." :
                "Assign volume to a fader or mute to a pad. Master follows your default output.";
            // A stable source list keeps the user's scroll position and selection
            // when only the MIDI meter or current message changed.
            var key=sourceTab+"|"+query+"|"+live.Shortcuts.GetHashCode()+"|"+
                String.Join(",",live.Windows.Select(w=>w.Id+w.Minimized+w.DisplayId+w.Path))+"|"+
                String.Join(",",live.Audio.Apps.Select(t=>t.Id+t.Muted))+"|"+
                String.Join(",",live.Screens.Select(s=>s.Display.Id+(s.Front==null ? "" : s.Front.Id)+s.Count))+"|"+
                (sourceTab==2 ? live.Audio.DefaultId+String.Join(",",live.Audio.Outputs.Select(t=>t.Id+t.Name+t.Muted+Math.Round(t.Volume*100))) : "");
            if (key!=listKey)
            {
                listKey=key;
                var entries=Items();
                foreach (var item in entries)
                {
                    int source=live.AppShortcut(Profile,item.Value);
                    item.AppColor=source<0 ? 0 : Profile.Pads[source].Color;
                }
                var filtered=entries.Where(x=>query=="" || (x.Name+" "+x.Value.Id+" "+x.Info).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).ToList();
                list.ItemsSource=filtered;
                if (armed!=null)
                {
                    var match=filtered.FirstOrDefault(x=>x.Value.Kind==armed.Value.Kind && x.Value.Id==armed.Value.Id && x.Value.Path==armed.Value.Path);
                    if (match!=null) Arm(match);
                    else if (armed.Value.Kind!="screen") Disarm();
                }
                Text("SearchHint").Text="Search "+entries.Count+" "+(sourceTab==2 ? "outputs" : "apps");
                Text("EmptyMessage").Text=filtered.Count!=0 ? "" : query!="" ? "No matches" : sourceTab==0 ? "Reading the Start menu…" : "No apps open";
            }
            string monitor=String.Join("|",live.Screens.Select(s=>s.Display.Id+s.Display.Name+s.Count))+
                String.Join("|",Profile.Rows.Select(r=>r.Id+r.Color));
            if (monitorKey!=monitor)
            {
                monitorKey=monitor;
                var panel=Get<Panel>("Monitors");
                panel.Children.Clear();
                for (int i=0;i<live.Screens.Count;i++) panel.Children.Add(MonitorSource(live.Screens[i],i));
            }
        }
        Border MonitorSource(ScreenState screen,int number)
        {
            var b=Profile.ScreenBinding(screen.Display,number,"screen");
            int row=Array.FindIndex(Profile.Rows,r=>Profile.Same(r.Id,b.Id));
            if (row>=0) b.Color=Profile.Rows[row].Color;
            var source=new Source { Value=b };
            var box=new Border { Background=Theme.Led(b.Color,"10"), BorderBrush=Theme.Led(b.Color,"56"),
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8), Cursor=Cursors.Hand,
                Margin=new Thickness(3,2,3,2),Height=57, Padding=new Thickness(9,0,6,0),
                ToolTip=b.Name+"\nDrag to any pad row to list its apps, or to a fader to follow the front app." };
            var layout=new DockPanel();
            layout.Children.Add(new TextBlock { Text="\uE7F4", FontFamily=new FontFamily("Segoe MDL2 Assets"), FontSize=18,
                Foreground=Theme.Led(b.Color),Margin=new Thickness(0,0,9,0) });
            var labels=new StackPanel { VerticalAlignment=VerticalAlignment.Center };
            labels.Children.Add(new TextBlock { Text=b.Name.Replace("Screen ",""), FontSize=13, FontWeight=FontWeights.SemiBold, Foreground=Theme.Led(b.Color) });
            labels.Children.Add(new TextBlock { Text=screen.Count+(screen.Count==1 ? " app" : " apps")+(row>=0 ? "  ·  Row "+(char)('A'+row) : ""),
                FontSize=11, Foreground=Theme.Ink("C2C8CF"), Margin=new Thickness(0,2,0,0) });
            layout.Children.Add(labels);
            box.Child=layout;
            box.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e)
            {
                anchor=e.GetPosition(window); dragging=source;
                if (armed==source) Disarm(); else Arm(source);
                e.Handled=true;
            };

            return box;
        }
    }
}
