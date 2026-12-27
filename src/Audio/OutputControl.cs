using System;
using System.Linq;
using System.Collections.Generic;

namespace AkaiControl
{
    internal sealed partial class Live
    {
        public OutputGuide OutputGuide;
        public int OutputSeconds;
    }

    internal sealed partial class Engine
    {
        // A newly launched app may not have opened an audio session yet.
        // Keep a choice only while that same window and device are present.
        sealed class PendingOutput
        {
            public AppInfo App;
            public OutputPicker Request;
            public OutputOption Choice;
        }
        readonly List<PendingOutput> pendingOutputs=new List<PendingOutput>();
        readonly AppRouting routes=new AppRouting();
        OutputPicker picker;
        OutputGuide receipt;
        long receiptUntil;
        int holdGeneration;

        // Capture the app at Note On. Focus changes and row refreshes must
        // never change which process a later output selection refers to.
        void StartHold(int note, Binding shortcut, AppInfo app, long pressed)
        {
            if (midi==null || !midi.InputConnected || !midi.OutputConnected) return;
            var target=shortcut.Copy();
            if (app!=null)
            {
                target.Id=app.Id;
                target.Path=Catalog.IsPackaged(shortcut.Path) ? shortcut.Path : app.Path;
            }
            int color=profile.Row(note).Empty ? shortcut.Color : live.Light(profile,note);
            holdGeneration=midi.InputGeneration;
            picker=new OutputPicker(note,target,color==0 ? shortcut.Color : color,pressed);
            picker.Window=app==null ? IntPtr.Zero : app.Handle;
        }

        void EndHold(int note,long released)
        {
            if (picker==null || !picker.Release(note,released)) return;
            if (picker.Open) { dirty=true; message=""; }
            picker=null;
        }

        void ClearRouting()
        {
            if (picker!=null || receipt!=null) dirty=true;
            picker=null;
            receipt=null;
            pendingOutputs.Clear();
        }

        bool ControllerReady()
        {
            return !paused && !learn && midi!=null && midi.InputConnected &&
                midi.OutputConnected && holdGeneration==midi.InputGeneration;
        }

        AppInfo RoutingWindow(OutputPicker request)
        {
            var windows=apps.ScanWindows();
            if (Catalog.IsPackaged(request.Target.Path)) Live.IdentifyPackages(windows);
            var app=Live.ShortcutWindow(request.Target,windows);
            if (app==null) return null;
            if (request.Window!=IntPtr.Zero)
                app=windows.FirstOrDefault(w=>w.Handle==request.Window && Profile.Same(w.Id,request.Target.Id)) ?? app;
            if (!String.IsNullOrEmpty(request.Target.Path) && request.Target.Path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) &&
                !Profile.Same(request.Target.Path,app.Path)) return null;
            request.Window=app.Handle;
            // Bind a resolved Start menu shortcut to its executable as well.
            // A same-named app elsewhere must not take over a visible menu.
            if (!Catalog.IsPackaged(request.Target.Path)) request.Target.Path=app.Path;
            return app;
        }

        PlaybackSession FindPlayback(OutputPicker request,AppInfo app,bool allowIdle=true)
        {
            var process=OutputPicker.Resolve(request.Target,app,live.Audio);
            // Windows can already know a previously used app before playback.
            // Only rely on the window PID after a successful policy read.
            if (allowIdle && process==null && app!=null && app.ProcessId>0 && !String.IsNullOrEmpty(app.Path))
            {
                string ignored, error;
                if (routes.GetOutput(app.ProcessId,out ignored,out error))
                    process=new PlaybackSession { Id=app.Id, ProcessId=app.ProcessId, Path=app.Path };
            }
            if (process==null || !Profile.Same(WindowsAudio.ProcessPath(process.ProcessId),process.Path)) return null;
            if (Catalog.IsPackaged(request.Target.Path))
            {
                var package=Catalog.PackageId(process.ProcessId);
                if (package!="" && !Profile.Same(request.Target.Path,"appx:"+package)) return null;
                if (app==null && package=="") return null;
            }
            return process;
        }

        void RoutingTick(long now)
        {
            if (receipt!=null && now>=receiptUntil) { receipt=null; dirty=true; }
            if (picker==null) return;
            if (!ControllerReady()) { ClearRouting(); return; }
            if (picker.Open)
            {
                if (now>=picker.Deadline) FinishRouting("Output selection timed out.");
                return;
            }
            // Drain releases queued during a long scan before displaying the menu.
            if (now<picker.Due || !jobs.IsEmpty) return;
            // Do not open a menu for a controller unplugged during the hold.
            Poll();
            if (picker==null || !ControllerReady()) { ClearRouting(); return; }
            live.Audio=mixer.Scan();
            Observe();
            if (live.Audio.Outputs.Count==0) { FinishRouting("No playback devices are available."); return; }
            var app=RoutingWindow(picker);
            var session=FindPlayback(picker,app);
            if (app==null && session==null) { FinishRouting("The app is unavailable. Try again after it opens.",true); return; }
            if (app==null && !Catalog.IsPackaged(picker.Target.Path)) picker.Target.Path=session.Path;
            string current=null, error;
            if (session!=null && !routes.GetOutput(session.ProcessId,out current,out error))
            {
                FinishRouting(error,true);
                return;
            }
            picker.Show(profile,live.Audio.Outputs,current,time.ElapsedMilliseconds);
            Say(picker.Target.Title+"   ·   Select a playback device on the APC.");
        }

        void FinishRouting(string text,bool failed=false)
        {
            ReportRouting(picker,text,failed);
            picker=null;
        }

        void ReportRouting(OutputPicker request,string text,bool failed)
        {
            receipt=new OutputGuide { App=request.Target.Title, Window=request.Window, Message=text,
                Color=failed ? 4 : request.Color, Source=request.Note };
            receiptUntil=time.ElapsedMilliseconds+(failed ? 5000 : 2800);
            Say(receipt.App+"   ·   "+text);
        }

        bool OutputConnected(OutputOption choice)
        {
            return choice.Id=="" || live.Audio.Outputs.Any(d=>Profile.Same(d.Id,choice.Id));
        }

        void ApplyOutput(OutputPicker request,OutputOption choice,PlaybackSession session)
        {
            string error;
            if (!routes.SetOutput(session.ProcessId,choice.Id,out error)) ReportRouting(request,error,true);
            else
            {
                ReportRouting(request,"Output saved   ·   "+choice.Name,false);
                nextScan=0;
            }
        }

        void CheckPendingOutputs()
        {
            if (pendingOutputs.Count==0) return;
            if (!ControllerReady()) { pendingOutputs.Clear(); return; }
            for (int i=pendingOutputs.Count-1;i>=0;i--)
            {
                var job=pendingOutputs[i];
                if (!live.HasWindow(job.App) || !OutputConnected(job.Choice))
                {
                    pendingOutputs.RemoveAt(i);
                    continue;
                }
                if (picker!=null) continue;
                var session=FindPlayback(job.Request,job.App,false);
                if (session==null) continue;
                pendingOutputs.RemoveAt(i);
                ApplyOutput(job.Request,job.Choice,session);
            }
        }

        // Every press while the picker is up is consumed, including cancellation.
        // Never allow a temporary output key to run its normal mute or shortcut.
        bool RoutePad(int note)
        {
            if (receipt!=null) { receipt=null; dirty=true; }
            if (picker==null) return false;
            if (note==picker.Note && !picker.Released) return true;
            if (!picker.Open) { picker=null; return false; }
            var menu=picker.Guide;
            long now=time.ElapsedMilliseconds;
            if (!ControllerReady()) { ClearRouting(); return true; }
            if (now>=picker.Deadline) { FinishRouting("Output selection timed out."); return true; }
            if (menu.Pages>1 && note==menu.NextNote)
            {
                picker.Next(now);
                dirty=true;
                return true;
            }
            var choice=menu.Options.FirstOrDefault(x=>x.Note==note);
            if (choice==null) { FinishRouting("Output selection cancelled."); return true; }

            live.Audio=mixer.Scan();
            Observe();
            if (!OutputConnected(choice))
            {
                FinishRouting("The selected playback device disconnected.",true);
                return true;
            }
            var app=RoutingWindow(picker);
            var session=FindPlayback(picker,app);
            if (session==null && (app==null || app.ProcessId<=0 || String.IsNullOrEmpty(app.Path)))
            {
                FinishRouting("The app is unavailable. Start playback and try again.",true);
                return true;
            }
            string path=session!=null ? session.Path : app.Path;
            pendingOutputs.RemoveAll(j=>Profile.Same(j.App.Path,path));
            if (session==null)
            {
                pendingOutputs.Add(new PendingOutput { Request=picker, Choice=choice, App=app });
                nextWindows=0;
                FinishRouting("Will use "+choice.Name+" when the app plays audio.");
            }
            else
            {
                ApplyOutput(picker,choice,session);
                picker=null;
            }
            return true;
        }
    }
}
