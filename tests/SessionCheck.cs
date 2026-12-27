using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace AkaiControl
{
    // Compiled as a uniquely named process by session.ps1. The test only ever
    // writes to this process's session, using the same API as app faders.
    internal static class SessionCheck
    {
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern bool PlaySound(IntPtr sound, IntPtr module, int flags);

        static byte[] SilentWave()
        {
            // One second of signed 16-bit mono PCM. All sample bytes stay zero.
            const int rate = 44100, bytes = rate * 2;
            var wave = new byte[44 + bytes];
            using (var w = new BinaryWriter(new MemoryStream(wave)))
            {
                w.Write("RIFF".ToCharArray());
                w.Write(wave.Length - 8);
                w.Write("WAVEfmt ".ToCharArray());
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(rate);
                w.Write(bytes);
                w.Write((short)2);
                w.Write((short)16);
                w.Write("data".ToCharArray());
                w.Write(bytes);
            }
            return wave;
        }

        static readonly string PathToSelf = typeof(SessionCheck).Assembly.Location;
        static readonly string Id = Path.GetFileNameWithoutExtension(PathToSelf);

        static AudioTarget WaitFor(WindowsAudio mixer, string step, Predicate<AudioTarget> matches)
        {
            var timer = Stopwatch.StartNew();
            do
            {
                var app = mixer.Scan().Apps.Find(a => String.Equals(a.Id, Id, StringComparison.OrdinalIgnoreCase));
                if (app != null)
                {
                    if (!String.Equals(app.Path, PathToSelf, StringComparison.OrdinalIgnoreCase))
                        throw new Exception("Unexpected process with the same name.");
                    if (matches(app))
                    {
                        Console.WriteLine("PASS {0} ({1:P0}, muted={2})", step, app.Volume, app.Muted);
                        return app;
                    }
                }
                Thread.Sleep(60);
            } while (timer.ElapsedMilliseconds < 4000);
            throw new Exception("Timed out waiting for " + step);
        }

        static void Check(WindowsAudio mixer)
        {
            const string prefix = "APC-Session-";
            Guid suffix;
            if (!Id.StartsWith(prefix) || !Guid.TryParseExact(Id.Substring(prefix.Length), "N", out suffix))
                throw new Exception("Use tests/session.ps1 to create an isolated test process.");
            if (mixer.Scan().Apps.Exists(a => String.Equals(a.Id, Id, StringComparison.OrdinalIgnoreCase)))
                throw new Exception("The test session already exists.");

            const int Async = 1, NoDefault = 2, Memory = 4, Loop = 8;
            var wave = GCHandle.Alloc(SilentWave(), GCHandleType.Pinned);
            try
            {
                if (!PlaySound(wave.AddrOfPinnedObject(), IntPtr.Zero, Async | NoDefault | Memory | Loop))
                    throw new Exception("Could not start a silent stream. Connect a playback device.");
                var initial = WaitFor(mixer, "session discovery", a => true);
                float desired = initial.Volume > .5f ? .27f : .63f;
                if (!mixer.SetVolume("app", Id, desired)) throw new Exception("Volume write failed.");
                WaitFor(mixer, "volume change", a => Math.Abs(a.Volume - desired) < .001f && a.Muted == initial.Muted);
                if (!mixer.ToggleMute("app", Id)) throw new Exception("Mute toggle failed.");
                WaitFor(mixer, "mute toggle", a => a.Muted != initial.Muted && Math.Abs(a.Volume - desired) < .001f);
                if (!mixer.ToggleMute("app", Id) || !mixer.SetVolume("app", Id, initial.Volume))
                    throw new Exception("Could not restore the test session.");
                WaitFor(mixer, "restore", a => a.Muted == initial.Muted && Math.Abs(a.Volume - initial.Volume) < .001f);
            }
            finally
            {
                PlaySound(IntPtr.Zero, IntPtr.Zero, 0);
                wave.Free();
            }
        }

        [MTAThread]
        static int Main()
        {
            try
            {
                using (var mixer = new WindowsAudio()) Check(mixer);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.Message);
                return 1;
            }
        }
    }
}
