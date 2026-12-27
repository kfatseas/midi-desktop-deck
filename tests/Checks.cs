using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Xml.Linq;

namespace AkaiControl
{
    // Deliberately offline. Never call Poll, SetLights, Launch, or WindowsAudio.
    internal static class Checks
    {
        static void Expect(bool condition, string description)
        {
            if (!condition) throw new Exception(description);
        }

        static void ConfigurationOnly()
        {
            // WPF shares the engine's assembly, so internal commands are callable too.
            // Action handlers must stay private to the physical MIDI input path.
            const BindingFlags declared = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static |
                                          BindingFlags.Public | BindingFlags.NonPublic;
            string[] allowed = { "Start", "Dispose", "SetPaused", "Learn", "RefreshApps", "SetProfile", "PadName",
                                 "add_Changed", "remove_Changed", "add_Selected", "remove_Selected" };
            var unexpected = typeof(Engine).GetMethods(declared).Where(m => !m.IsPrivate && !allowed.Contains(m.Name))
                .Select(m => m.Name).ToArray();
            Expect(unexpected.Length == 0, "Review newly exposed engine commands: " + String.Join(", ",unexpected));
            Expect(typeof(Engine).GetFields(declared).All(f => f.IsPrivate), "Do not expose engine state to the editor");
            var events = typeof(Tile).GetEvents(declared).Select(e => e.Name);
            Expect(events.SequenceEqual(new[] { "Select" }), "Tiles should only raise selection events");

            // Inspect the markup as XML, without constructing a window or loading WPF controls.
            XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
            using (var stream = typeof(Checks).Assembly.GetManifestResourceStream("Main.xaml"))
            {
                var names = XDocument.Load(stream).Descendants().Attributes(xaml + "Name").Select(a => a.Value);
                Expect(!names.Any(n => n == "Test" || n == "Next"), "Mapped action and page buttons are hardware-only");
            }
        }

        static void SignInCommand()
        {
            string path=@"C:\Program Files\Deck\Deck.exe";
            Expect(SignIn.Command(path)=="\""+path+"\" --tray","Quote the executable and start hidden");
            try { SignIn.Command(@"C:\"+new string('a',240)+@"\Deck.exe"); }
            catch (Exception ex)
            {
                if (ex is InvalidOperationException || ex is PathTooLongException) return;
                throw;
            }
            throw new Exception("Do not write a truncated startup command");
        }

        static void Midi()
        {
            using (var midi = new ApcMidi())
            {
                int pads = 0, releases = 0, faders = 0, scenes = 0;
                midi.Scene += index => {
                    Expect(index == scenes, "Unexpected scene index " + index);
                    ++scenes;
                };
                midi.Pad += note => {
                    Expect(note == pads, "Unexpected grid note " + note);
                    ++pads;
                };
                midi.PadReleased += note => {
                    Expect(note == releases / 3, "Unexpected released note " + note);
                    ++releases;
                };
                midi.Fader += (index, value) => {
                    Expect(index == faders / 128 && value == faders % 128, "Unexpected fader or value");
                    ++faders;
                };
                for (int i = 0; i < 64; ++i)
                {
                    midi.Dispatch(0x7F0090 | i << 8);
                    midi.Dispatch(0x7F0080 | i << 8); // Note Off, nonzero release velocity
                    midi.Dispatch(0x8F | i << 8);     // Note Off, zero velocity on channel 16
                    midi.Dispatch(0x90 | i << 8);     // Note On, zero velocity
                    midi.Dispatch(0x7F0099 | i << 8); // Drum Mode
                    midi.Dispatch(0x7F0089 | i << 8);
                    midi.Dispatch(0x99 | i << 8);
                }
                midi.Dispatch(0x7F4090);
                midi.Dispatch(0x7F6490);
                midi.Dispatch(0x7F7A90); // Shift down
                midi.Dispatch(0x7F7590); // Shift + Drum must not switch pages
                midi.Dispatch(0x007A80); // Shift up
                for (int note = 112; note <= 119; ++note)
                {
                    midi.Dispatch(0x7F0090 | note << 8);
                    midi.Dispatch(0x7F0080 | note << 8);
                    midi.Dispatch(0x90 | note << 8);
                    midi.Dispatch(0x7F0091 | note << 8);
                }
                Expect(scenes == 8, "Unexpected scene count");
                for (int cc = 48; cc <= 56; ++cc)
                    for (int value = 0; value < 128; ++value)
                        midi.Dispatch(0xB0 | cc << 8 | value << 16);
                midi.Dispatch(0x7F2FB0);
                midi.Dispatch(0x7F39B0);
                Expect(pads == 64 && releases == 192 && faders == 1152, "Wrong MIDI event count");
                Expect(ApcMidi.LedMessage(0, 5) == 0x050096 && ApcMidi.LedMessage(63, 0) == 0x003F96,
                    "Wrong pad, brightness or color");
                Expect(ApcMidi.LedMessage(0, 5, true) == 0x050091 && ApcMidi.LedMessage(0, 5, false) == 0x050096,
                    "Dimming must change only the brightness channel");
                Expect(ApcMidi.LedMessage(63, 0, true) == ApcMidi.LedMessage(63, 0),
                    "Clearing a dim pad should use the normal off message");
            }
        }

        static void Outputs()
        {
            var audio = new AudioSnapshot { DefaultId = "usb" };
            audio.Outputs.Add(new AudioTarget { Id = "hdmi", Name = "Monitor" });
            audio.Outputs.Add(new AudioTarget { Id = "fx", Name = "Display" });
            audio.Outputs.Add(new AudioTarget { Id = "jack", Name = "Speakers" });
            audio.Outputs.Add(new AudioTarget { Id = "usb", Name = "Headphones (Studio USB Audio)" });
            var p = Profile.Starter(audio, new List<AppInfo>());
            var live = new Live { Audio = audio };
            Expect(audio.Outputs.All(t => p.Faders.Count(b => b.Kind == "output" && b.Id == t.Id) == 1),
                "Each active output needs its own fader");
            Expect(p.Faders[8].Kind == "master" && live.Resolve(p.Faders[8]).Id == "usb", "Master follows default");
            int slot = Array.FindIndex(p.Faders, b => b.Id == "usb");
            Expect(slot==0 && p.Faders[1].Id=="fx", "Start with the default output and sort the rest by name");
            Expect(Theme.Short(p.Faders[slot])=="Studio USB", "Use a compact generic device label");
            Expect(p.Linked(p.Pads[slot]) == p.Faders[slot], "Bottom row mute link");
            audio.DefaultId = "jack";
            Expect(live.Resolve(p.Faders[8]).Id == "jack" && live.Resolve(p.Faders[slot]).Id == "usb",
                "Changing default must preserve the dedicated endpoint");
            audio.Outputs.RemoveAll(t => t.Id == "usb");
            Expect(live.Resolve(p.Faders[slot]) == null && live.Light(p,slot) == 0, "Disconnected endpoint");
            var returned = new AudioTarget { Id = "USB", Name = "Renamed headset", Muted = true };
            audio.Outputs.Add(returned);
            Expect(live.Resolve(p.Faders[slot]) == returned && live.Light(p,slot) == 5, "Muted endpoint returns");
            returned.Muted = false;
            Expect(live.Light(p,slot) == p.Pads[slot].Color, "Unmuted color");
            p.Faders[slot] = new Binding();
            Expect(live.Light(p,slot) == 0, "Cleared linked fader");
        }

        static void OutputHold()
        {
            const long pressed = 5000000000L;
            var shortcut = new Binding { Kind = "launch", Id = "Player", Name = "Player" };
            var tap = new OutputPicker(56,shortcut,45,pressed);
            Expect(!tap.Open && tap.Due == pressed + 5000, "Five-second hold uses the press timestamp");
            Expect(!tap.Release(57,pressed + 100) && !tap.Released, "Another pad release must not cancel the hold");
            Expect(tap.Release(56,pressed + 4999) && tap.Released, "Letting go before five seconds cancels the hold");
            var delayed = new OutputPicker(56,shortcut,45,pressed);
            delayed.Show(new Profile(),new List<AudioTarget> { new AudioTarget { Id = "usb" } },"",delayed.Due+100);
            Expect(delayed.Release(56,delayed.Due-1), "A queued early release still cancels after a slow scan");
            var held = new OutputPicker(56,shortcut,45,pressed);
            shortcut.Id = "Other";
            Expect(held.Target.Id == "Player" && held.Target.Kind == "open" && shortcut.Kind == "launch",
                "Capture the original app without modifying the mapped shortcut");
            Expect(!held.Release(56,pressed + 5000) && held.Released, "A release at the threshold qualifies");
            held.Show(new Profile(),new List<AudioTarget> { new AudioTarget { Id = "usb" } },"",held.Due);
            Expect(held.Open && held.Deadline == held.Due + 15000 && !held.Release(56,held.Due + 100),
                "Releasing after the menu opens leaves fifteen seconds to choose");
        }

        static void OutputSlots()
        {
            var p = new Profile();
            var devices = Enumerable.Range(0,10).Select(i => new AudioTarget { Id = "d" + i, Name = "Device " + i }).ToList();
            p.Faders[7] = Binding.Audio("output",devices[1]);
            p.Faders[4] = Binding.Audio("output",devices[2]);
            p.Faders[6] = Binding.Audio("output",devices[2]); // duplicate assignment
            var shortcut = new Binding { Kind = "focus", Name = "Player", Id = "player" };
            var picker = new OutputPicker(56,shortcut,45,0);
            picker.Show(p,devices.Take(3).ToList(),"",5000);
            var first = picker.Guide;
            Expect(first.Pages == 1 && first.Options.Length == 4 &&
                   first.Options.Single(o => o.Id == "d0").Key == "H1" &&
                   first.Options.Single(o => o.Id == "d1").Key == "H8" &&
                   first.Options.Single(o => o.Id == "d2").Key == "H5", "Keep fader columns and list each output once");
            var current = first.Options.Single(o => o.Current);
            Expect(!first.Waiting && current.Id == "" && current.Key == "G8", "Windows default is a separate choice");
            picker.Show(p,devices,null,6000);
            Expect(picker.Guide.Waiting && !picker.Guide.Options.Any(o => o.Current),
                "Waiting for audio should not mark Windows default as the current route");

            // A source on H moves device choices to G. Either G or H moves
            // both auxiliary buttons to F, including when G7 or G8 is held.
            for (int source = 0; source < 64; ++source)
            {
                var menu = new OutputPicker(source,shortcut,45,0);
                menu.Show(p,devices,"D1",5000);
                var guide = menu.Guide;
                int controls = source < 16 ? 16 : 8;
                Expect(guide.Source == source && guide.Pages == 2 && guide.Page == 0 &&
                       guide.NextNote == controls + 6 && guide.Options.Single(o => o.Id == "").Note == controls + 7 &&
                       guide.Options.Single(o => o.Current).Note == (source < 8 ? 15 : 7),
                    "Misplaced device, default or next-page pad for " + Engine.PadName(source));
                Expect(guide.Options.Select(o => o.Note).Concat(new[] { source, guide.NextNote }).Distinct().Count() == 11,
                    "Source, output, paging and default pads must not overlap");
            }
        }

        static void OutputPagesAndLights()
        {
            var devices = Enumerable.Range(0,10).Select(i => new AudioTarget { Id = "d" + i }).ToList();
            var picker = new OutputPicker(56,new Binding { Kind = "open", Id = "player" },45,0);
            picker.Show(new Profile(),devices,"D1",5000);
            var first = picker.Guide;
            var colors = Enumerable.Repeat(53,64).ToArray();
            var levels = Enumerable.Repeat(100,64).ToArray();
            first.Lights(colors,levels,0);
            Expect(colors[56] == 45 && levels[56] == 100 && levels[1] == 100 && levels[0] == 90 &&
                   colors[14] == 109 && levels[14] == 100 && colors[15] == 3 && colors[55] == 0 && levels[55] == 0,
                "Menu replaces normal LEDs and marks the source, current output, page and default buttons");
            first.Lights(colors,levels,380);
            Expect(levels[56] == 0 && levels[1] == 100 && levels[0] == 25 && levels[15] == 25 && levels[14] == 100,
                "Source blinks, alternatives dim, current and next-page buttons stay bright");
            devices.Clear();
            picker.Next(10000);
            var last = picker.Guide;
            Expect(first.Page == 0 && last.Page == 1 && last.Options.Length == 3 && picker.Deadline == 25000 &&
                   last.Options.Single(o => o.Note == 0).Id == "d8" && last.Options.Single(o => o.Note == 1).Id == "d9" &&
                   last.Options.Single(o => o.Id == "").Note == 15, "Page keeps captured device order and renews timeout");
            last.Lights(colors,levels,760);
            Expect(levels[56] == 100 && levels[1] == 90 && Enumerable.Range(2,6).All(i => levels[i] == 0 && colors[i] == 0),
                "Partial page clears stale choices and the previous current-output indicator");
            picker.Next(11000);
            Expect(picker.Guide.Page == 0 && picker.Guide.Options.Single(o => o.Current).Id == "d1", "Wrap to first page");
        }

        static void OutputSessions()
        {
            const string image = @"C:\Apps\Player.exe";
            var target = new Binding { Kind = "open", Id = "player", Path = @"C:\Menu\Player.lnk" };
            var window = new AppInfo { Id = "Player", ProcessId = 12, Path = image };
            var audio = new AudioSnapshot();
            Expect(OutputPicker.Resolve(target,window,audio) == null, "A visible window without audio is not a session");
            var host = new PlaybackSession { Id = "player", ProcessId = 12, Path = image };
            var child = new PlaybackSession { Id = "PLAYER", ProcessId = 31, Path = @"c:\apps\player.exe", Active = true };
            var other = new PlaybackSession { Id = "Player", ProcessId = 19, Path = @"D:\Other\Player.exe", Active = true };
            audio.Sessions.Add(other);
            Expect(OutputPicker.Resolve(target,window,audio) == null, "Reject an unrelated executable with the same name");
            audio.Sessions.AddRange(new[] { host,child });
            Expect(OutputPicker.Resolve(target,window,audio) == child, "Prefer active child audio at the window's image path");
            Expect(OutputPicker.Resolve(target,null,audio) == null, "Ambiguous executable paths require a matching window or path");
            target.Path = image;
            Expect(OutputPicker.Resolve(target,null,audio) == child, "An exact executable path disambiguates background audio");
            host.Active = true;
            Expect(OutputPicker.Resolve(target,window,audio) == host, "Prefer the window's own PID when both sessions are active");

            var live = new Live();
            var front = new AppInfo { Handle=new IntPtr(1), Id="Player", Path=image };
            var back = new AppInfo { Handle=new IntPtr(2), Id="Player", Path=image };
            live.UpdateWindows(new List<DisplayInfo>(),new List<AppInfo> { front,back });
            Expect(live.Windows.Count==1 && live.HasWindow(back), "Pending output survives a sibling window gaining focus");
            live.UpdateWindows(new List<DisplayInfo>(),new List<AppInfo> { front });
            Expect(!live.HasWindow(back), "A closed window must lose its pending output");
        }

        static void Apps()
        {
            var live = new Live { Audio = new AudioSnapshot() };
            var app = new AppInfo { Id = "Example", Name = "Example", Path = Assembly.GetExecutingAssembly().Location };
            var p = new Profile();
            p.Pads[0] = Binding.App("focus",app,48);
            p.Pads[1] = Binding.App("open",app,37);
            p.Faders[2] = Binding.App("app",app,37);
            p.Pads[2] = Binding.Mute(2);
            Expect(live.Light(p,0) == 0 && live.Light(p,1) == 37, "Closed app permits open, prevents focus");
            live.Windows.Add(app);
            Expect(live.Light(p,0) == 48 && live.Light(p,2) == 0, "Window without an audio session");
            app.Foreground = true;
            Expect(live.Light(p,0) == 48 && live.Light(p,1) == 37, "Foreground preserves each assigned color");
            live.Audio.Apps.Add(new AudioTarget { Id = "EXAMPLE", Muted = true });
            Expect(live.Light(p,2) == 5, "Active audio session matched by executable ID");
            live.Audio.Apps.Clear();
            live.Windows.Clear();
            p.Pads[1].Path += ".missing";
            Expect(live.Light(p,0) == 0 && live.Light(p,1) == 0 && live.Light(p,2) == 0, "App disappeared");
        }

        static void AudioPadColors()
        {
            const int A1 = 56, H6 = 5, H7 = 6;
            var chrome = new AppInfo { Id = "Chrome", Name = "Google Chrome", Path = "chrome.exe" };
            var live = new Live { Audio = new AudioSnapshot(), Launchable = new HashSet<string> { chrome.Path } };
            var p = new Profile();
            p.Pads[A1] = Binding.App("open",chrome,45);
            p.Faders[5] = Binding.App("app",chrome,13);
            p.Pads[H6] = Binding.Mute(5);
            p.Pads[H7] = Binding.App("muteApp",chrome,48);
            Expect(live.Light(p,A1) == 45 && live.Light(p,H6) == 0 && live.Light(p,H7) == 0,
                "A launchable shortcut alone cannot activate an audio pad");

            var session = new AudioTarget { Id = "CHROME", Name = "Browser audio" };
            live.Audio.Apps.Add(session);
            Expect(live.Light(p,H6) == 45 && live.Light(p,H7) == 45,
                "H6 linked to fader 6 and direct mute both inherit A1 by executable, even without a window");
            p.Pads[A1].Color = 21;
            Expect(live.Light(p,H6) == 21 && live.Light(p,H7) == 21, "Shortcut color changes propagate immediately");
            session.Muted = true;
            Expect(live.Light(p,H6) == 5 && live.Light(p,H7) == 5 && live.Light(p,A1) == 21,
                "Mute overrides inherited color on audio pads only");
            Expect(!live.Dim(p,H6) && !live.Dim(p,H7), "Keep mute red bright for a non-red shortcut");
            p.Pads[A1].Color = 5;
            Expect(live.Light(p,H6) == 5 && live.Light(p,H7) == 5 && live.Dim(p,H6) && live.Dim(p,H7) &&
                   !live.Dim(p,A1), "Dim only muted audio pads when the shortcut itself is already red");
            session.Muted = false;
            Expect(live.Light(p,H6) == 5 && live.Light(p,H7) == 5 && !live.Dim(p,H6) && !live.Dim(p,H7),
                "Unmuting restores the inherited red at normal brightness");
            p.Pads[A1].Color = 21;
            live.Audio.Apps.Clear();
            Expect(live.Light(p,H6) == 0 && live.Light(p,H7) == 0, "Closed session clears both audio pads");
            live.Audio.Apps.Add(new AudioTarget { Id = "chrome" });
            Expect(live.Light(p,H6) == 21 && live.Light(p,H7) == 21, "New session restores the shortcut color");
            Expect(p.Pads[H6].Color == 33 && p.Pads[H7].Color == 48 && p.Faders[5].Color == 13,
                "Inheriting, muting and disconnecting must preserve saved pad and fader colors");

            // Deliberately collide both ID and display name with the app.
            var output = new AudioTarget { Id = chrome.Id, Name = chrome.Name };
            live.Audio.DefaultId = output.Id;
            live.Audio.Outputs.Add(output);
            p.Faders[3] = Binding.Audio("output",output);
            p.Faders[8] = Binding.Master();
            p.Pads[3] = Binding.Mute(3);
            p.Pads[4] = Binding.Audio("muteOutput",output);
            p.Pads[15] = Binding.Mute(8);
            p.Pads[16] = new Binding { Kind = "muteMaster", Color = 9 };
            Expect(live.Light(p,3) == 33 && live.Light(p,4) == 37 && live.Light(p,15) == 33 && live.Light(p,16) == 9,
                "Direct and linked device and master controls never inherit an app color");

            live.Windows.Add(chrome);
            p.Pads[57] = Binding.App("focus",chrome,9);
            p.Pads[48] = Binding.App("launch",chrome,53);
            Expect(live.Light(p,H6) == 21, "A1 beats a later launch pad");
            p.Pads[A1] = new Binding();
            Expect(live.Light(p,H6) == 53 && live.Light(p,H7) == 53, "A later launch beats an earlier focus pad");
            p.Rows[1] = Profile.ScreenBinding(new DisplayInfo { Id = "left", Name = "Left" },0,"screen");
            Expect(live.Light(p,H6) == 9 && live.Light(p,H7) == 9, "Hidden launch pads yield to a visible focus pad");
            p.Pads[57] = new Binding();
            Expect(live.Light(p,H6) == 33 && live.Light(p,H7) == 48 && p.Pads[48].Color == 53,
                "Removing visible app shortcuts restores each saved pad color");
        }

        static AppInfo Window(string display, string name, bool front = false)
        {
            return new AppInfo { Id = name, Name = name, DisplayId = display, Front = front, Path = "" };
        }

        static void ShortcutWindows()
        {
            foreach (string kind in new[] { "focus", "open" })
            {
                var b = new Binding { Kind = kind, Id = "editor", Path = "editor.exe" };
                var other = Window("right","Other");
                var first = Window("left","EDITOR");
                var second = Window("right","Editor");
                var third = Window("left","editor");
                first.Minimized = true;
                third.Foreground = true;
                var windows = new List<AppInfo> { other, first, second, third };
                Expect(Live.ShortcutWindow(b,windows) == third, kind + " prefers the matching foreground window");
                third.Foreground = false;
                other.Foreground = true;
                Expect(Live.ShortcutWindow(b,windows) == second, kind + " chooses the first visible match in Z order");
                second.Minimized = third.Minimized = true;
                Expect(Live.ShortcutWindow(b,windows) == first, kind + " falls back to the first minimized match");
                Expect(Live.ShortcutWindow(b,new List<AppInfo> { other }) == null, kind + " ignores unrelated windows");

                b.Path = "appx:Suite_123!Editor";
                other.Foreground = false;
                other.PackagePath = "appx:SUITE_123!EDITOR";
                first.Minimized = false;
                first.Foreground = true;
                windows = new List<AppInfo> { first, other };
                Expect(Live.ShortcutWindow(b,windows) == other,
                    kind + " prefers package identity over a foreground executable with unknown package");
                windows.Remove(other);
                Expect(Live.ShortcutWindow(b,windows) == first, kind + " allows an executable fallback without package data");
                first.PackagePath = "appx:Suite_123!Viewer";
                Expect(Live.ShortcutWindow(b,windows) == null, kind + " rejects another package app sharing the executable");
            }

            var launch = new Binding { Kind = "launch", Id = "Editor", Path = "appx:Suite_123!Editor" };
            var exact = Window("left","Editor");
            exact.PackagePath = launch.Path;
            Expect(Live.ShortcutWindow(launch,new List<AppInfo> { exact }) == null,
                "A launch-only shortcut never reuses a matching window");
        }

        static void DynamicColors()
        {
            var left = new DisplayInfo { Id = "left", Name = "Left" };
            var right = new DisplayInfo { Id = "right", Name = "Right" };
            var p = new Profile();
            p.Rows[1] = Profile.ScreenBinding(left,0,"screen");
            p.Rows[7] = Profile.ScreenBinding(right,1,"screen");
            var app = Window("left","Example",true);
            app.PackagePath = "appx:Test_123!App";
            var live = new Live { Audio = new AudioSnapshot(), Launchable = new HashSet<string>() };
            live.UpdateWindows(new List<DisplayInfo> { left, right },
                new List<AppInfo> { app, Window("right","EXAMPLE") });
            var shortcut = new AppInfo { Id = "example", Name = "Example", Path = "example.exe" };
            live.Launchable.Add(shortcut.Path);
            p.Pads[48] = Binding.App("launch",shortcut,53); // Hidden under screen B
            p.Pads[40] = Binding.App("muteApp",shortcut,13);
            Expect(live.Light(p,48) == p.Rows[1].Color && live.Light(p,0) == p.Rows[7].Color,
                "Hidden shortcuts and mute actions cannot override distinct screen row colors");
            p.Pads[56] = Binding.App("focus",shortcut,9);
            p.Pads[57] = Binding.App("focus",shortcut,21);
            Expect(live.Light(p,48) == 9 && live.Light(p,0) == 9, "Use first visible focus color as fallback");
            p.Pads[32] = Binding.App("open",shortcut,45);  // D1
            p.Pads[47] = Binding.App("open",shortcut,13);  // C8
            p.Pads[46] = Binding.App("launch",shortcut,33); // C7
            Expect(live.Light(p,48) == 33 && live.Light(p,0) == 33 && !live.Dim(p,48) && live.Dim(p,0),
                "First visible shortcut wins in reading order on both screens, independent of brightness");
            Expect(live.Light(p,56) == 9 && live.Light(p,47) == 13 && live.Light(p,32) == 45,
                "Static pads retain their own colors even for the same app");
            p.Pads[46] = new Binding();
            Expect(live.Light(p,48) == 13, "C8 wins over D1 even though D1 has a lower MIDI note");
            var packaged = new AppInfo { Id = "Launcher", Name = "Example", Path = "appx:TEST_123!APP" };
            live.Launchable.Add(packaged.Path);
            p.Pads[58] = Binding.App("launch",packaged,116);
            Expect(live.Light(p,48) == 116 && live.Light(p,0) == 13,
                "Match package paths when the launcher's executable differs from the window process");
        }

        static void LightingStyles()
        {
            var p = new Profile();
            Expect(p.RowLights.Length == 8 && p.RowLights.All(s => s != null && s.Brightness == 100 &&
                   s.Effect == "steady" && s.Period == 1400) && p.PadLights.Length == 64 && p.PadLights.All(s => s == null),
                "Default rows are steady and all pads inherit");
            p.PadLights[47] = new LedStyle { Brightness = 90 };
            p.PadLights[56] = new LedStyle { Brightness = 50 };
            for (int n = 48; n <= 55; ++n) p.PadLights[n] = new LedStyle { Brightness = 25 };
            p.SetRowStyle(1,new LedStyle { Brightness = 75, Effect = "blink", Period = 750 });
            Expect(Enumerable.Range(48,8).All(n => p.PadLights[n] == null && p.Style(n).Brightness == 75 &&
                   p.Style(n).Effect == "blink" && p.Style(n).Period == 750), "Row B clears exactly its eight overrides");
            Expect(p.Style(47).Brightness == 90 && p.Style(56).Brightness == 50 && p.Style(0).Brightness == 100,
                "Row edits preserve neighboring pad overrides and other rows");
            p.PadLights[51] = new LedStyle { Brightness = 65, Effect = "pulse", Period = 2400 };
            Expect(p.Style(51).Effect == "pulse" && p.Style(50).Effect == "blink", "Pad overrides its row");
        }

        static void LightLevels()
        {
            var colors = PadPalette.Values;
            Expect(colors.Count() == 30 && colors.Distinct().Count() == 30 && colors.All(c => c >= 1 && c <= 127) &&
                   new[] { 5,21,45,3 }.All(c => colors.Contains(c)), "Palette includes red, green, blue and white");
            Expect(PadPalette.Names.Length == colors.Length && colors.All(c => PadPalette.Hex.ContainsKey(c)) &&
                   PadPalette.Hex[5] == "FF0000" && PadPalette.Hex[21] == "00FF00" &&
                   PadPalette.Hex[45] == "0000FF" && PadPalette.Hex[3] == "FFFFFF", "Palette labels and RGB values");
            int[] levels = { 10,25,50,65,75,90,100 };
            for (int i = 0; i < levels.Length; ++i)
            {
                int level = levels[i];
                Expect(Lighting.Level(level,"steady",1400,false,9000) == level, "Steady hardware brightness " + level);
                foreach (int color in colors)
                    Expect(ApcMidi.LedLevelMessage(63,color,level) == ((color << 16) | 0x3F00 | (0x90+i)),
                        "Incorrect MIDI note, color or channel at " + level + "%");
                Expect(ApcMidi.LedLevelMessage(0,0,level) == 0x000096, "Canonical inactive pad message");
            }
            Expect(ApcMidi.LedLevelMessage(63,45,0) == 0x003F96, "Animation off phase clears the correct note");
            Expect(Lighting.Level(25,"pulse",1400,false,0) == 25 && Lighting.Level(25,"pulse",1400,false,700) == 10,
                "Even the lowest selectable peak has a visible pulse");
            foreach (string effect in new[] { "steady","blink","pulse" })
            {
                foreach (int period in new[] { 750,1400,2400 })
                {
                    var samples = new HashSet<int>();
                    int dimPeak = 0;
                    for (int t = 0; t < period; t += 10)
                    {
                        int value = Lighting.Level(75,effect,period,false,t);
                        int dim = Lighting.Level(75,effect,period,true,t);
                        Expect((value == 0 || levels.Contains(value)) && (dim == 0 || levels.Contains(dim)),
                            "Effect must emit hardware brightness steps");
                        Expect(value == 0 ? dim == 0 : dim < value, "Background apps stay dimmer throughout the effect");
                        Expect(value == Lighting.Level(75,effect,period,false,t + period), "Effect repeats on schedule");
                        samples.Add(value);
                        dimPeak = Math.Max(dimPeak,dim);
                    }
                    Expect(samples.Max() == 75 && dimPeak > 0 && dimPeak < 75, "Respect peak and dim background apps");
                    if (effect == "blink") Expect(samples.SetEquals(new[] { 0,75 }), "Blink switches off and on");
                    if (effect == "pulse") Expect(samples.Count > 2, "Pulse uses intermediate levels");
                    if (effect == "steady") Expect(samples.Count == 1, "Steady does not change over time");
                }
            }
        }

        static void ScreenRows()
        {
            var left = new DisplayInfo { Id = "left", Name = "Left screen" };
            var right = new DisplayInfo { Id = "right", Name = "Right screen" };
            var displays = new List<DisplayInfo> { left, right };
            var initial = new Profile();
            initial.Pads[48] = Binding.Mute(8);
            Expect(!initial.InitializeScreens(new List<DisplayInfo>()), "Wait for connected screens");
            Expect(initial.InitializeScreens(displays) && initial.Row(48).Empty &&
                   initial.Row(40).Id == "left" && initial.Row(32).Id == "right", "Only initialize unused rows");
            initial.Rows[2] = new Binding();
            Expect(!initial.InitializeScreens(displays) && initial.Row(40).Empty, "Do not replace a cleared row");

            var p = new Profile();
            p.Rows[0] = Profile.ScreenBinding(left,0,"screen");
            p.Rows[7] = Profile.ScreenBinding(right,1,"screen");
            var alpha = Window("LEFT","Alpha");
            var beta = Window("left","Beta",true);
            var other = Window("right","Alpha",true);
            var extra = Window("left","ALPHA");
            extra.Minimized = true;
            p.Pads[58] = Binding.App("focus",alpha,53);
            var live = new Live { Audio = new AudioSnapshot() };
            var windows = new List<AppInfo> { extra, Window("left","BETA"), beta, alpha, other };
            live.UpdateWindows(displays,windows);
            Expect(live.Screen("LEFT").Count == 2 && live.Windows.Count == 2, "Deduplicate windows by app and screen");
            Expect(live.Slot(p,56) == alpha && live.Dim(p,56) && live.Light(p,56) == p.Rows[0].Color,
                "Dim background app, preferring its non-minimized window");
            Expect(live.Slot(p,57) == beta && !live.Dim(p,57) && live.Light(p,57) == p.Rows[0].Color,
                "Bright front app on the top row");
            Expect(live.Slot(p,0) == other && !live.Dim(p,0) && live.Light(p,0) == p.Rows[7].Color,
                "Same app on another screen has independent brightness");
            Expect(live.Light(p,58) == 0 && !live.Dim(p,58), "Vacant screen slot hides the underlying action");
            live.UpdateWindows(new List<DisplayInfo> { right },new List<AppInfo> { other });
            Expect(live.Light(p,56) == 0 && live.Light(p,58) == 0, "Disconnected screen stays dark");
            p.Rows[0] = new Binding();
            Expect(live.Light(p,58) == 53, "Removing the overlay restores the original action");
        }

        static void ScreenPages()
        {
            var screen = new DisplayInfo { Id = "left", Name = "Left screen" };
            var windows = Enumerable.Range(0,10).Select(i => Window("left","App " + i,i == 0)).ToList();
            var first = ScreenState.Scan(screen,windows,null);
            var second = first.Next();
            Expect(first.Pages == 2 && first.Page == 0 && second.At(0) == windows[8] && second.At(2) == null &&
                   second.Next().At(0) == windows[0], "Page through a partial last row and wrap");
            var reordered = windows.AsEnumerable().Reverse().ToList();
            reordered.Remove(windows[1]);
            var replacement = Window("left","AAA");
            reordered.Add(replacement);
            var updated = ScreenState.Scan(screen,reordered,second);
            Expect(updated.Page == 1 && updated.Next().At(1) == replacement && updated.Next().At(2) == windows[2],
                "Keep manual page and fill the vacant slot without reshuffling");
            var newFront = Window("left","App 9",true);
            var switched = ScreenState.Scan(screen,new List<AppInfo> { windows[2], newFront },updated);
            Expect(switched.Pages == 1 && switched.Page == 0 && switched.At(0) == newFront && switched.At(2) == windows[2],
                "Collapse surplus pages while retaining existing positions");
            var changed = Enumerable.Range(0,10).Select(i => Window("left","App " + i,i == 9)).ToList();
            var revealed = ScreenState.Scan(screen,changed,first);
            Expect(revealed.Page == 1 && revealed.At(1) == changed[9], "Reveal a newly frontmost app on another page");
        }

        static void FollowAudio()
        {
            var left = new DisplayInfo { Id = "left", Name = "Left screen" };
            var right = new DisplayInfo { Id = "right", Name = "Right screen" };
            var displays = new List<DisplayInfo> { left, right };
            var live = new Live { Audio = new AudioSnapshot() };
            var p = new Profile();
            var follow = p.Faders[0] = Profile.ScreenBinding(left,0,"follow");
            p.Pads[0] = Binding.Mute(0);
            var alpha = new AudioTarget { Id = "ALPHA", Volume = 0.5f };
            var beta = new AudioTarget { Id = "beta", Volume = 0.5f, Muted = true };
            live.Audio.Apps.AddRange(new[] { alpha, beta });
            var foreground = Window("right","Beta",true);
            foreground.Foreground = true;
            live.UpdateWindows(displays,new List<AppInfo> { foreground, Window("left","Alpha",true), Window("left","Beta") });
            Expect(live.Resolve(follow) == alpha && live.Light(p,0) == p.Pads[0].Color,
                "Follow the selected screen independently of global foreground");
            p.Pads[56] = Binding.App("focus",Window("left","alpha"),45);
            p.Pads[57] = Binding.App("focus",foreground,13);
            Expect(live.Light(p,0) == 45, "Follow pad inherits the selected screen's front app color");
            var pickup = new Pickup();
            pickup.Observe(follow,live.Resolve(follow));
            Expect(pickup.Accept(63,true), "Pick up the first app");
            live.UpdateWindows(displays,new List<AppInfo> { foreground, Window("left","Beta",true), Window("left","Alpha") });
            Expect(live.Resolve(follow) == beta && live.Light(p,0) == 5, "Mute pad follows the new front app");
            beta.Muted = false;
            Expect(live.Light(p,0) == 13 && p.Pads[0].Color == 33,
                "Unmuting reveals the new front app's color without rewriting the follow pad");
            pickup.Observe(follow,live.Resolve(follow));
            Expect(!pickup.Accept(88,true) && pickup.Accept(63,true), "Reset pickup even if both apps share a level");
            live.UpdateWindows(displays,new List<AppInfo> { foreground, Window("left","Silent",true), Window("left","Alpha") });
            Expect(live.Resolve(follow) == null && live.Light(p,0) == 0, "Never fall through to a background session");
            live.UpdateWindows(new List<DisplayInfo> { right },new List<AppInfo> { foreground });
            Expect(live.Resolve(follow) == null, "Disconnected screen never controls the other display");
        }

        static void SoftTakeover()
        {
            var pickup = new Pickup();
            var master = Binding.Master();
            var endpoint = new AudioTarget { Id = "usb", Volume = 0.5f };
            pickup.Observe(master,endpoint);
            Expect(!pickup.Accept(20,true) && pickup.Accept(70,true), "Cross the target before taking control");
            Expect(pickup.Accept(100,true), "Continue after pickup");
            pickup.Observe(master,endpoint);
            Expect(!pickup.Accept(95,true), "An external volume change should rearm pickup");
            endpoint.Id = "jack";
            pickup.Observe(master,endpoint);
            Expect(!pickup.Accept(10,true) && pickup.Accept(63,true), "New default requires fresh pickup");
            pickup.Observe(master,null);
            Expect(!pickup.Accept(0,false), "Missing target stays inactive with pickup off");
            pickup.Observe(master,endpoint);
            Expect(pickup.Accept(0,false), "Pickup can be disabled");
        }

        static void Profiles()
        {
            string file = Path.Combine(Path.GetTempPath(), "apc-profile-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                Expect(Settings.Load(file) == null, "First run");
                var settings = new Settings();
                settings.Profiles.Add(new Profile());
                settings.Active.Faders[8] = Binding.Master();
                settings.Active.Pads[63] = Binding.Mute(8);
                var display = new DisplayInfo { Id = "left", Name = "First monitor" };
                settings.Active.InitializeScreens(new List<DisplayInfo> { display });
                settings.Active.Faders[4] = Profile.ScreenBinding(display,0,"follow");
                settings.Active.SetRowStyle(1,new LedStyle { Brightness = 75, Effect = "pulse", Period = 2400 });
                settings.Active.PadLights[48] = new LedStyle { Brightness = 25, Effect = "blink", Period = 750 };
                settings.Save(file);
                var copy = settings.Active.Copy();
                copy.Name = "Mix";
                copy.Pickup = false;
                copy.Faders[8].Label = "Main";
                copy.Pads[63].Color = 48;
                copy.Rows[1].Color = 13;
                copy.RowLights[1].Brightness = 65;
                copy.PadLights[48].Period = 1400;
                settings.Profiles.Add(copy);
                settings.Current = 1;
                settings.Save(file);
                var loaded = Settings.Load(file);
                Expect(loaded.Active.Name == "Mix" && !loaded.Active.Pickup, "Selected profile round trip");
                Expect(loaded.Active.Linked(loaded.Active.Pads[63]).Title == "Main" && loaded.Active.Pads[63].Color == 48,
                    "Label, pad link and color round trip");
                Expect(loaded.Profiles[0].Faders[8].Label == "" && loaded.Profiles[0].Pads[63].Color == 33,
                    "Copy must have independent bindings");
                Expect(loaded.Active.ScreensInitialized && loaded.Active.Row(48).Kind == "screen" &&
                       loaded.Active.Row(48).Id == "left" && loaded.Active.Row(48).Color == 13 &&
                       loaded.Profiles[0].Row(48).Color != 13, "Persist and deep-copy display rows");
                Expect(loaded.Active.Faders[4].Kind == "follow" && loaded.Active.Faders[4].Id == "left",
                    "Persist follow-screen fader");
                Expect(loaded.Active.Style(49).Brightness == 65 && loaded.Active.Style(49).Period == 2400 &&
                       loaded.Active.Style(49).Effect == "pulse" && loaded.Active.PadLights[49] == null &&
                       loaded.Profiles[0].Style(49).Brightness == 75, "Persist and deep-copy inherited row lighting");
                Expect(loaded.Active.Style(48).Effect == "blink" && loaded.Active.Style(48).Brightness == 25 &&
                       loaded.Active.Style(48).Period == 1400 && loaded.Profiles[0].Style(48).Period == 750,
                    "Persist and deep-copy individual pad lighting");
                Expect(Settings.Load(file + ".bak").Profiles.Count == 1, "Previous save retained");
                loaded.Active.RowLights[0] = null;
                loaded.Active.PadLights[48].Effect = "invalid";
                loaded.Active.PadLights[49] = new LedStyle { Period = 0 };
                loaded.Save(file);
                var repaired = Settings.Load(file).Active;
                Expect(repaired.Style(56).Brightness == 100 && repaired.PadLights[48] == null &&
                       repaired.PadLights[49] == null && repaired.Style(48).Brightness == 65 && repaired.Pads[63].Color == 48,
                    "Repair invalid lighting without discarding assignments or intact row settings");
                var old = new Profile();
                old.Pads[48] = Binding.Mute(8);
                var legacy = new { Version = 1, Current = 0, Profiles = new[] { new { old.Pads, old.Faders } } };
                File.WriteAllText(file,new JavaScriptSerializer().Serialize(legacy));
                var upgraded = Settings.Load(file).Active;
                Expect(upgraded.PadLights.Length == 64 && upgraded.PadLights.All(s => s == null) &&
                       upgraded.RowLights.Length == 8 && upgraded.RowLights.All(s => s.Effect == "steady" && s.Brightness == 100),
                    "Legacy profiles inherit steady full-brightness rows");
                Expect(upgraded.Rows.Length == 8 && upgraded.Rows.All(b => b.Empty) &&
                       upgraded.InitializeScreens(new List<DisplayInfo> { display }) &&
                       upgraded.Row(48).Empty && upgraded.Pads[48].Kind == "mute",
                    "Initialize missing legacy rows without hiding existing pads");
                File.WriteAllText(file, "{\"Version\":1,\"Profiles\":[{\"Faders\":[]}]}");
                try { Settings.Load(file); }
                catch (InvalidDataException) { return; }
                throw new Exception("Invalid fader list accepted");
            }
            finally
            {
                File.Delete(file);
                File.Delete(file + ".tmp");
                File.Delete(file + ".bak");
            }
        }

        public static int Main()
        {
            try
            {
                foreach (Action test in new Action[] { ConfigurationOnly, SignInCommand, Midi, Outputs, OutputHold, OutputSlots, OutputPagesAndLights, OutputSessions,
                                                       Apps, ShortcutWindows, AudioPadColors, DynamicColors, LightingStyles, LightLevels,
                                                       ScreenRows, ScreenPages, FollowAudio, SoftTakeover, Profiles })
                {
                    test();
                    Console.WriteLine("PASS  " + test.Method.Name);
                }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
