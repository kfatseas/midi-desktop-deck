using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AkaiControl
{
    // Opt-in interactive check. Only targets two disposable windows with unique
    // executable names. No real ports, audio sessions or profile I/O.
    internal static class FocusCheck
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);

        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly WindowsApps apps = new WindowsApps();

        // Give the foreground test process the most recent input after every
        // switch so a second switch cannot simply reuse the caller's permission.
        [StructLayout(LayoutKind.Explicit, Size=40)]
        struct Release
        {
            [FieldOffset(0)] public uint Type;
            [FieldOffset(8)] public ushort VirtualKey;
            [FieldOffset(12)] public uint Flags;
        }
        [DllImport("user32.dll")] static extern uint SendInput(uint count,Release[] key,int size);

        static void Fixture(int i)
        {
            var screens = Screen.AllScreens;
            var bounds = screens[i % screens.Length].WorkingArea;
            using (var form = new Form { Text = "Deck focus check " + (i+1), Width = 205, Height = 62,
                StartPosition=FormStartPosition.Manual, Left=bounds.Left+18, Top=bounds.Top+18+i*68 })
            using (var timer = new System.Windows.Forms.Timer { Interval=12000 })
            {
                form.Activated+=delegate {
                    if (GetForegroundWindow()!=form.Handle) return;
                    var keys=new[]{new Release { Type=1, VirtualKey=0xE8 }, new Release { Type=1, VirtualKey=0xE8, Flags=2 }};
                    SendInput(2,keys,Marshal.SizeOf(typeof(Release)));
                };
                timer.Tick += delegate { form.Close(); };
                timer.Start();
                Application.Run(form);
            }
        }

        static AppInfo WaitWindow(Process p)
        {
            var wait=Stopwatch.StartNew();
            while (wait.ElapsedMilliseconds < 4000)
            {
                var app=apps.ScanWindows().FirstOrDefault(w=>w.ProcessId==p.Id);
                if (app!=null) return app;
                Thread.Sleep(25);
            }
            throw new Exception("Test window did not appear.");
        }

        static bool Check(AppInfo target,string action,bool minimize)
        {
            if (minimize)
            {
                const int SW_SHOWMINNOACTIVE=7;
                ShowWindowAsync(target.Handle,SW_SHOWMINNOACTIVE);
                if (!SpinWait.SpinUntil(()=>IsIconic(target.Handle),800)) throw new Exception("Could not minimize test window.");
            }
            var p=new Profile();
            var live=new Live { Audio=new AudioSnapshot() };
            // Keep both instances of the test app on a multi-monitor desktop.
            // No other executable is eligible for the test pad.
            var displays=apps.Displays();
            live.UpdateWindows(displays,apps.ScanWindows().Where(w=>w.Id==target.Id &&
                (displays.Count>1 || w.Handle==target.Handle)).ToList());
            int note=56;
            if (action=="screen")
            {
                note=48;
                p.Rows[1]=Profile.ScreenBinding(live.Screen(target.DisplayId).Display,0,"screen");
                if(live.Slot(p,note)==null || live.Slot(p,note).Handle!=target.Handle)
                    throw new Exception("Unexpected screen slot.");
            }
            else
            {
                p.Pads[note]=Binding.App(action,target,37);
                p.Pads[note].Path=""; // A missed match must never start another process.
            }
            var engine=new Engine(); // Intentionally never started. No device I/O.
            var type=typeof(Engine);
            type.GetField("profile",Private).SetValue(engine,p);
            type.GetField("live",Private).SetValue(engine,live);
            bool already=GetForegroundWindow()==target.Handle && !IsIconic(target.Handle);
            var timer=Stopwatch.StartNew();
            using (var midi=new ApcMidi())
            {
                midi.Pad+=n=>type.GetMethod("Pad",Private).Invoke(engine,new object[]{n,0L});
                midi.Dispatch(0x7F0090 | (note<<8));
                midi.Dispatch(0x7F0080 | (note<<8));
            }
            string message=(string)type.GetField("message",Private).GetValue(engine);
            bool active=GetForegroundWindow()==target.Handle && !IsIconic(target.Handle);
            long ms=timer.ElapsedMilliseconds;
            Thread.Sleep(35);
            bool ok=active && GetForegroundWindow()==target.Handle && !IsIconic(target.Handle)
                && message.StartsWith(Engine.PadName(note)) && message.EndsWith(action=="screen"
                    ? live.Screen(target.DisplayId).Display.Name : "Focused");
            Console.WriteLine("{0}  {1} {2} {3}ms  {4}",ok ? "PASS" : "FAIL",action,
                minimize ? "restored" : already ? "already active" : "background",ms,message);
            return ok;
        }

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length==1) { Fixture(Int32.Parse(args[0])); return 0; }
            var previous=GetForegroundWindow();
            using (var one=Process.Start(new ProcessStartInfo(args[0],"0"){UseShellExecute=false,CreateNoWindow=true}))
            using (var two=Process.Start(new ProcessStartInfo(args[1],"1"){UseShellExecute=false,CreateNoWindow=true}))
            {
                try
                {
                    var a=WaitWindow(one);
                    var b=WaitWindow(two);
                    // Start with a fixture in front. Stop if Windows doesn't
                    // activate it, so no test input goes to an unrelated app.
                    if (GetForegroundWindow()!=a.Handle && GetForegroundWindow()!=b.Handle)
                    {
                        ShowWindowAsync(a.Handle,7);
                        if (!SpinWait.SpinUntil(()=>IsIconic(a.Handle),1000))
                            throw new Exception("Test window did not minimize.");
                        ShowWindowAsync(a.Handle,9);
                        if (!SpinWait.SpinUntil(()=>GetForegroundWindow()==a.Handle && !IsIconic(a.Handle),1000))
                            throw new Exception("Windows could not activate the test fixture.");
                    }
                    Thread.Sleep(100); // Let both windows finish their initial activation.
                    Console.WriteLine((a.DisplayId==b.DisplayId ? "One screen" : "Two screens") +
                        (a.Id==b.Id ? ", same app" : ", different apps"));
                    bool ok=false;
                    var worker=new Thread(new ThreadStart(delegate {
                        try
                        {
                            var first=GetForegroundWindow()==a.Handle ? b : a;
                            var second=first==a ? b : a;
                            if (first.Id==second.Id)
                            {
                                // A row must select its own display even if the
                                // same executable is active on another display.
                                ok=Check(first,"screen",false) & Check(second,"screen",false) &
                                    Check(first,"screen",true) & Check(second,"screen",true);
                                return;
                            }
                            ok=true;
                            for (int i=0;i<2;i++)
                                ok &= Check(first,"screen",false) & Check(second,"focus",false) &
                                    Check(first,"open",false) & Check(second,"screen",true) &
                                    Check(first,"open",true) & Check(second,"screen",false);
                        }
                        catch(Exception ex) { Console.Error.WriteLine(ex); }
                    }));
                    worker.SetApartmentState(ApartmentState.MTA);
                    worker.Start();
                    worker.Join();
                    var current=GetForegroundWindow();
                    if ((current==a.Handle || current==b.Handle) && previous!=IntPtr.Zero)
                        SetForegroundWindow(previous);
                    return ok ? 0 : 1;
                }
                finally
                {
                    foreach (var child in new[]{one,two})
                    {
                        if (!child.HasExited) { child.CloseMainWindow(); child.WaitForExit(15000); }
                    }
                }
            }
        }
    }
}
