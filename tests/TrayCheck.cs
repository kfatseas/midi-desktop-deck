using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace AkaiControl
{
    internal static class TrayCheck
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        static void Expect(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                using (var watchdog = new Timer(delegate {
                    Console.Error.WriteLine("Tray lifecycle test timed out.");
                    Environment.Exit(2);
                }, null, 15000, Timeout.Infinite))
                    Check(args.Contains("--exit-hidden"));
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        static void Check(bool exitHidden)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            // Preview constructor only. Never invoke Deck.Start, read a profile,
            // start the engine, signal the real Deck instance or toggle startup.
            using (var request = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var deck = (Deck)Activator.CreateInstance(typeof(Deck), Private, null, new object[] { true }, null))
            {
                var window = (Window)typeof(Deck).GetField("window", Private).GetValue(deck);
                window.ShowInTaskbar = false;
                window.ShowActivated = false;
                window.Opacity = 0;
                window.IsHitTestVisible = false;
                typeof(Deck).GetMethod("SetupTray", Private).Invoke(deck, new object[] { request });
                var tray = (Forms.NotifyIcon)typeof(Deck).GetField("tray", Private).GetValue(deck);
                tray.Text = "Deck tray lifecycle test";
                var items = tray.ContextMenuStrip.Items.OfType<Forms.ToolStripMenuItem>().ToList();
                var show = items.Single(i => i.Text == "Show Deck");
                var exit = items.Single(i => i.Text == "Exit Deck");
                Expect(items.Any(i => i.Text == "Start with Windows"), "Missing startup option");

                int step = 0;
                bool exiting = false;
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
                timer.Tick += delegate
                {
                    if (step == 1 || step == 3)
                    {
                        if (step == 1 && !window.IsVisible) return; // Asynchronous restore request.
                        Expect(window.IsVisible, "Show Deck did not restore the window");
                        window.Close();
                    }
                    else
                    {
                        Expect(!window.IsVisible && tray.Visible, "Expected hidden editor and visible tray at step " + step);
                        if (exitHidden || step == 4)
                        {
                            timer.Stop();
                            exiting = true;
                            exit.PerformClick();
                            return;
                        }
                        if (step == 0) request.Set();
                        else show.PerformClick();
                    }
                    ++step;
                };
                timer.Start();
                int status = app.Run();
                Expect(exiting && status == 0, "Unexpected shutdown before Exit Deck");
            }
            Console.WriteLine(exitHidden ? "PASS  Exit before first show" : "PASS  Restore, close to tray twice, exit");
        }
    }
}
