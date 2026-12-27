using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace AkaiControl
{
    // One writer owns both WinMM ports and all Core Audio pointers. Commands from
    // WinMM and WPF are serialized here, and published snapshots are immutable.
    internal sealed partial class Engine : IDisposable
    {
        readonly Thread worker;
        readonly ConcurrentQueue<Action> jobs = new ConcurrentQueue<Action>();
        readonly AutoResetEvent signal = new AutoResetEvent(false);
        readonly Stopwatch time = Stopwatch.StartNew();
        readonly Pickup[] pickups = Enumerable.Range(0,9).Select(i => new Pickup()).ToArray();
        readonly WindowsApps apps = new WindowsApps();
        readonly WindowsAudio mixer = new WindowsAudio();
        ApcMidi midi;
        Profile profile;
        Live live = new Live { Audio = new AudioSnapshot() };
        List<AppInfo> shortcuts = new List<AppInfo>();
        volatile bool stopping;
        bool paused, learn, dirty, rescan;
        int ignoreFader = -1;
        string message = "";
        long nextPoll, nextScan, nextPublish, messageEnd, ignoreEnd;

        public event Action<Live> Changed;
        public event Action<bool,int> Selected;

        public Engine()
        {
            worker = new Thread(Run) { IsBackground = true, Name = "Mixer and controller" };
            worker.SetApartmentState(ApartmentState.MTA);
        }
        bool discoverFirst;
        long checkPaths, nextWindows;
        long nextShortcutScan = 120000;
        HashSet<string> launchable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public void Start(bool firstRun)
        {
            discoverFirst = firstRun;
            worker.Start();
            RefreshApps();
        }
        public void RefreshApps()
        {
            var scanThread = new Thread(new ThreadStart(delegate
            {
                try
                {
                    var items = Catalog.All(new WindowsApps().Shortcuts());
                    Post(delegate { shortcuts = items; checkPaths=0; dirty = true; });
                }
                catch (Exception ex) { Post(delegate { Say(ex.Message); }); }
            }));
            scanThread.IsBackground=true;
            scanThread.SetApartmentState(ApartmentState.STA);
            scanThread.Start();
        }
        void Post(Action job)
        {
            if (stopping) return;
            jobs.Enqueue(job);
            signal.Set();
        }
        public void SetProfile(Profile source, bool reset)
        {
            var copy = source.Copy();
            Post(delegate
            {
                ClearRouting();
                if (reset) ResetPickups();
                profile = copy;
                Observe();
                checkPaths = 0;
                learn = false;
                rescan = dirty = true;
            });
        }
        void Observe()
        {
            if (profile != null)
                for (int i=0; i<9; i++) pickups[i].Observe(profile.Faders[i],live.Resolve(profile.Faders[i]));
        }

        string TargetId(Binding b)
        {
            if (b.Kind=="follow")
            {
                var app=live.Front(b.Id);
                return app==null ? "" : app.Id;
            }
            return b.Kind == "master" || b.Kind == "muteMaster" ? live.Audio.DefaultId : b.Id;
        }

        public void SetPaused(bool value)
        {
            Post(delegate
            {
                ClearRouting();
                paused = value;
                learn = false;
                ResetPickups();
                if (midi != null && paused) { midi.Dispose(); midi = null; }
                nextPoll = 0;
                dirty = true;
                Say(paused ? "MIDI ports released. You can use the controller in another app." : "Reconnecting to APC mini mk2…");
            });
        }
        public void Learn(bool value)
        {
            Post(delegate { ClearRouting(); learn = value && midi != null && midi.InputConnected; dirty = true; });
        }
        void Say(string text)
        {
            message = text;
            messageEnd = time.ElapsedMilliseconds + 4400;
            dirty = true;
        }
        void ResetPickups()
        {
            foreach (var pick in pickups) pick.Reset();
        }
        void Poll()
        {
            if (paused) return;
            if (midi == null)
            {
                // The physical controller is the sole source of mapped actions.
                var port = midi = new ApcMidi();
                port.Fader += (i,v) => Post(delegate { if (port == midi) Fader(i,v); });
                port.Scene += row => Post(delegate { if (port == midi && !learn) Page(row); });
                port.Pad += n => {
                    int generation=port.InputGeneration;
                    long pressed=time.ElapsedMilliseconds;
                    Post(delegate { if (port==midi && port.InputConnected && port.InputGeneration==generation) Pad(n,pressed); });
                };
                port.PadReleased += n => {
                    int generation=port.InputGeneration;
                    long released=time.ElapsedMilliseconds;
                    Post(delegate { if (port==midi && port.InputGeneration==generation) EndHold(n,released); });
                };
            }
            midi.Poll();
            if (!midi.InputConnected) { ResetPickups(); learn = false; }
            if ((picker!=null || pendingOutputs.Count!=0) && !ControllerReady()) ClearRouting();
            dirty = true;
        }
        bool Select(bool fader, int index)
        {
            if (!learn) return false;
            learn = false;
            if (fader)
            {
                ignoreFader = index;
                ignoreEnd = time.ElapsedMilliseconds + 350;
                pickups[index].Reset();
            }
            Selected(fader,index);
            Say("Selected " + (fader ? "fader " + (index + 1) : PadName(index)) + " for editing.");
            return true;
        }
        public static string PadName(int note)
        {
            return "Pad " + (char)('A'+7-note/8) + (note%8+1);
        }
        void Fader(int index,int value)
        {
            if (profile == null || paused || Select(true,index)) return;
            if (index == ignoreFader && time.ElapsedMilliseconds < ignoreEnd)
            {
                ignoreEnd = time.ElapsedMilliseconds + 350;
                return;
            }
            var b = profile.Faders[index];
            if (!StillFront(b)) return;
            string id = "Fader " + (index + 1) + "   ·   ";
            string name = id + b.Title + "   ·   ";
            var pick = pickups[index];
            if (b.Empty) { Say(id + "Unassigned"); return; }
            if (live.Resolve(b) == null) { Say(name + "Waiting for target"); return; }
            if (!pick.Accept(value,profile.Pickup))
            {
                Say(name + (value/127f < pick.LastVolume ? "Move up to " : "Move down to ") + Math.Round(pick.LastVolume*100) + "% to take control");
                return;
            }
            if (mixer.SetVolume(b.Kind=="follow" ? "app" : b.Kind,TargetId(b),value/127f))
                Say(name + Math.Round(value*100/127f) + "%");
            else { pick.Reset(); Say(name + "Volume unavailable"); }
            rescan = true;
        }
        void Mute(Binding b)
        {
            if (!StillFront(b)) return;
            string kind = b.Kind=="follow" ? "app" : b.Kind == "muteMaster" ? "master" : b.Kind == "muteOutput" ? "output" : b.Kind == "muteApp" ? "app" : b.Kind;
            var target = live.Resolve(b);
            if (target == null) { Say("No audio target available for this control."); return; }
            if (mixer.ToggleMute(kind,TargetId(b))) Say(b.Title + (target.Muted ? " unmuted" : " muted"));
            else Say("Unable to change mute for " + b.Title);
            rescan = true;
        }
        // A foreground change between polls must not write to the previous app.
        bool StillFront(Binding b)
        {
            if (b.Kind!="follow") return true;
            var target=apps.ScanWindows().FirstOrDefault(w=>w.Front && Profile.Same(w.DisplayId,b.Id));
            var previous=live.Front(b.Id);
            if ((target==null && previous==null) || (target!=null && previous!=null && target.Handle==previous.Handle && target.ProcessId==previous.ProcessId)) return true;
            nextWindows=0;
            rescan=true;
            Say("The front app changed. Move the fader again to pick up its volume.");
            return false;
        }
        void Page(int row)
        {
            if (picker!=null)
            {
                if (picker.Open) { FinishRouting("Output selection cancelled."); return; }
                picker=null;
            }
            if (profile==null || profile.Rows[row].Empty) return;
            var screen=live.Screen(profile.Rows[row].Id);
            if (screen==null || screen.Pages<2) return;
            var next=screen.Next();
            live.Screens=live.Screens.Select(s=>s==screen ? next : s).ToList();
            Say(screen.Display.Name+"   ·   Page "+(next.Page+1)+" of "+next.Pages);
        }
        void Pad(int note,long pressed)
        {
            if (profile == null || paused || Select(false,note) || RoutePad(note)) return;
            if (!profile.Row(note).Empty)
            {
                var app=live.Slot(profile,note);
                if (app==null) return;
                bool focused=apps.FocusWindow(app);
                if (focused) StartHold(note,Binding.App("focus",app,37),app,pressed);
                Say(PadName(note)+"   ·   "+app.Name+"   ·   "+(focused ? live.Screen(app.DisplayId).Display.Name : apps.Error));
                nextWindows=0;
                return;
            }
            var b = profile.Pads[note];
            if (b.Empty) { Say(PadName(note) + "   ·   Unassigned"); return; }
            if (b.Kind == "focus" || b.Kind == "launch" || b.Kind == "open")
            {
                bool packaged=Catalog.IsPackaged(b.Path);
                AppInfo existing=null;
                if (b.Kind!="launch")
                {
                    var windows=apps.ScanWindows();
                    if (packaged) Live.IdentifyPackages(windows);
                    existing=Live.ShortcutWindow(b,windows);
                }
                nextWindows=0;
                string prefix=PadName(note)+"   ·   "+b.Title+"   ·   ";
                if (existing!=null)
                {
                    // Use the exact same validated window path as screen rows.
                    // A blocked switch must never launch a duplicate instance.
                    bool focused=apps.FocusWindow(existing);
                    if (focused) StartHold(note,b,existing,pressed);
                    Say(prefix+(focused ? "Focused" : apps.Error));
                    return;
                }
                if (b.Kind=="focus") { Say(prefix+"No open window on this desktop."); return; }
                string error="";
                bool opened=packaged ? Catalog.Launch(b.Path,out error) : apps.Launch(b.Path);
                if (opened) StartHold(note,b,null,pressed);
                Say(prefix+(opened ? "Opened" : String.IsNullOrEmpty(error) ? apps.Error : error));
            }
            else
            {
                var linked = profile.Linked(b);
                if (live.Resolve(linked) == null) { Say(PadName(note) + "   ·   Waiting for audio target"); return; }
                Mute(linked);
            }
            nextWindows = 0;
            nextScan = 0;
        }
        readonly int[] colors=new int[64], levels=new int[64];
        readonly bool[] dim=new bool[64];
        bool motion;
        long nextFrame;

        void RenderLights(Live update)
        {
            motion=false;
            if (midi==null || profile==null || !midi.OutputConnected) return;
            long time=LedStyle.Now;
            if (picker!=null && picker.Open)
            {
                picker.Guide.Lights(colors,levels,time);
                midi.SetLevels(colors,levels);
                motion=true;
                nextFrame=this.time.ElapsedMilliseconds+40;
                return;
            }
            for (int i=0;i<64;i++)
            {
                if (update!=null)
                {
                    colors[i]=update.Light(profile,i);
                    dim[i]=update.Dim(profile,i);
                }
                var style=profile.Style(i);
                if (colors[i]!=0 && style.Effect!="steady") motion=true;
                levels[i]=colors[i]==0 ? 0 : style.Level(dim[i],time);
            }
            midi.SetLevels(colors,levels);
            nextFrame=this.time.ElapsedMilliseconds+40;
        }

        void Publish()
        {
            var snapshot = new Live
            {
                Windows = live.Windows, Screens=live.Screens, Audio = live.Audio, Shortcuts = shortcuts, Launchable = launchable,
                Input = midi != null && midi.InputConnected, Output = midi != null && midi.OutputConnected,
                Device = midi == null ? "Paused" : midi.Status, Paused = paused, Learn = learn, Message = message,
                OutputGuide = picker!=null && picker.Open ? picker.Guide : receipt,
                OutputSeconds = picker!=null && picker.Open ? (int)Math.Max(0,(picker.Deadline-time.ElapsedMilliseconds+999)/1000) : 0
            };
            for (int i=0; i<9; ++i)
            {
                var pick = pickups[i];
                snapshot.Positions[i] = pick.Position;
                snapshot.Waiting[i] = profile != null && profile.Pickup && !pick.Caught && pick.Position >= 0;
            }
            RenderLights(snapshot);
            if (profile != null && snapshot.Output)
            {
                snapshot.Output = midi.OutputConnected;
                snapshot.Device = midi.Status;
            }
            Changed(snapshot);
            dirty = false;
        }
        void Run()
        {
            try
            {
                if (discoverFirst)
                {
                    try { shortcuts = apps.Shortcuts(); }
                    catch (Exception ex) { Say(ex.Message); }
                }
                while (!stopping)
                {
                    try
                    {
                        Action job;
                        for (int c=0; c<128 && jobs.TryDequeue(out job); c++) job();
                        long now = time.ElapsedMilliseconds;
                        if (now >= nextPoll) { nextPoll = now+1300; Poll(); }
                        if (now >= nextWindows)
                        {
                            nextWindows = now+320;
                            live.UpdateWindows(apps.Displays(),apps.ScanWindows());
                            for (int i=0; i<9 && profile!=null; ++i)
                            {
                                var b=profile.Faders[i];
                                if (b.Kind=="follow") pickups[i].Observe(b,live.Resolve(b));
                            }
                            dirty = true;
                        }
                        if (now >= nextScan || (rescan && now >= nextPublish))
                        {
                            if (now >= nextScan) nextScan = now+750;
                            live.Audio = mixer.Scan();
                            Observe();
                            CheckPendingOutputs();
                            rescan = false;
                            dirty = true;
                        }
                        if (now >= nextShortcutScan)
                        {
                            nextShortcutScan = now + 120000;
                            RefreshApps();
                        }
                        if (profile != null && now >= checkPaths)
                        {
                            checkPaths = now+2700;
                            var paths = profile.Pads.Where(b => b.Kind=="open" || b.Kind=="launch")
                                .Select(b => b.Path).Distinct(StringComparer.OrdinalIgnoreCase);
                            launchable = new HashSet<string>(paths.Where(p => Catalog.IsPackaged(p) ? Catalog.Exists(p) : WindowsApps.IdFor(p)!=""),StringComparer.OrdinalIgnoreCase);
                            dirty = true;
                        }
                        RoutingTick(time.ElapsedMilliseconds);
                        if (now >= messageEnd && message != "") { message = ""; dirty = true; }
                        if (dirty && now >= nextPublish) { nextPublish = now+35; Publish(); }
                        else if (motion && now>=nextFrame && !dirty)
                        {
                            RenderLights(null);
                            if (midi!=null && !midi.OutputConnected) dirty=true;
                        }
                        if (jobs.IsEmpty)
                        {
                            int sleep=(dirty || rescan) ? 12 : 65;
                            if (motion) sleep=Math.Min(sleep,(int)Math.Max(4,nextFrame-time.ElapsedMilliseconds));
                            signal.WaitOne(sleep);
                        }
                    }
                    catch (Exception e)
                    {
                        ClearRouting();
                        ResetPickups();
                        live.Audio = new AudioSnapshot { Error = e.Message };
                        Say(e.Message);
                        nextScan = 0;
                        try { Publish(); } catch (Exception) { /* retry after a transient device error */ }
                        Thread.Sleep(500);
                    }
                }
            }
            finally
            {
                if (midi != null) midi.Dispose();
                routes.Dispose();
                mixer.Dispose();
            }
        }
        public void Dispose()
        {
            stopping = true;
            signal.Set();
            if (worker.IsAlive) worker.Join(2500);
        }
    }
}
