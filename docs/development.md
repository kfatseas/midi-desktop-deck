# Build and test MIDI Desktop Deck

[README](../README.md) · [User guide](guide.md) · [Windows build workflow](https://github.com/kfatseas/midi-desktop-deck/blob/main/.github/workflows/windows.yml)

## Build from source

Use 64-bit Windows 10 or 11 with .NET Framework 4.8. The build uses the framework's C# compiler, WPF and Windows Forms. No package restore or IDE is required.

1. Extract the [source ZIP](https://github.com/kfatseas/midi-desktop-deck/archive/refs/heads/main.zip) or clone the repository.
2. Open PowerShell in the folder containing `build.ps1`.
3. If this copy of Deck is running, choose **Exit Deck** from its tray menu before replacing the executable. Closing the window keeps the program running.

```powershell
.\build.ps1
.\tests\run.ps1
```

Open `Deck.exe` from the repository root. The build embeds the editor, icon and manifest in the executable. If you have enabled **Start with Windows**, leave the executable in place. To test a build without replacing a running copy, use `.\build.ps1 -Output Deck-Check.exe`. Launching a second copy brings the existing editor forward.

## Project layout

| Path | Responsibility |
| --- | --- |
| [src/Deck.cs](https://github.com/kfatseas/midi-desktop-deck/blob/main/src/Deck.cs) | WPF startup, single-instance handling, tray and profiles |
| [src/Engine.cs](https://github.com/kfatseas/midi-desktop-deck/blob/main/src/Engine.cs) | MIDI action routing, serialized mixer work and state updates |
| [src/Audio](https://github.com/kfatseas/midi-desktop-deck/tree/main/src/Audio) | Windows Core Audio devices and app sessions |
| [src/Midi](https://github.com/kfatseas/midi-desktop-deck/tree/main/src/Midi) | WinMM ports, controller messages, pad colors and lighting |
| [src/Windows](https://github.com/kfatseas/midi-desktop-deck/tree/main/src/Windows) | Windows, displays, app discovery, launch and sign-in |
| [src/UI](https://github.com/kfatseas/midi-desktop-deck/tree/main/src/UI) | XAML, pad and fader rendering, mapping, sources and lighting editors |
| [src/Configuration](https://github.com/kfatseas/midi-desktop-deck/tree/main/src/Configuration) | Bindings, profiles, persistence and per-pad settings |
| [src/Build](https://github.com/kfatseas/midi-desktop-deck/tree/main/src/Build) | Shared compiler references, source discovery and resource paths |
| [assets](https://github.com/kfatseas/midi-desktop-deck/tree/main/assets) | App icon and README header |
| [tests](https://github.com/kfatseas/midi-desktop-deck/tree/main/tests) | Offline checks, opt-in desktop tests and demo screenshots |

Only C# files under `src/` go into the app. Each test script adds its own entry point separately. The app expects the [editor markup](https://github.com/kfatseas/midi-desktop-deck/blob/main/src/UI/Main.xaml) under the embedded name `Main.xaml`.

## Verification

Run the following checks separately. The first is also run by GitHub Actions on Windows. The workflow packages the executable, license and supporting documentation as **Deck-Windows-x64**.

| Command | What it exercises |
| --- | --- |
| `.\tests\run.ps1` | Offline checks for MIDI, mappings, color inheritance, screen rows, lighting, takeover, profiles and the startup command |
| `.\tests\tray.ps1` | A temporary tray icon and transparent editor. Checks hidden startup, restore, closing and explicit exit without opening MIDI ports or changing sign-in |
| `.\tests\focus.ps1` | Two temporary windows with simulated MIDI messages. Switches foreground windows on the desktop and simulates recent input with an unassigned virtual key |
| `.\tests\session.ps1` | Volume and mute of a temporary silent audio session. Requires a usable playback device |
| `.\tests\screenshots.ps1` | Renders the four public screenshots from the in-memory Studio demo using production WPF controls |

For hardware checks, use **Select by MIDI** and move a fader or press a pad. Confirm selection matches its physical position. Press an assigned mute pad twice to check that the original color returns. Confirm switching to another app on a live row moves the bright pad and keeps the shortcut color.

## Screenshots and privacy

Rebuild [the published screenshots](screenshots/) with `.\tests\screenshots.ps1`. Its [test fixture](https://github.com/kfatseas/midi-desktop-deck/blob/main/tests/Screenshots.cs) uses a sample profile and simulated apps, screens and audio. It does not scan your desktop, load your profiles or open MIDI ports.

The separate `.\Deck.exe --preview` mode is for **private** troubleshooting. It renders preview files in the working directory using local app names, real devices and a read-only copy of the active profile. It also checks editor interactions without sending MIDI, launching apps, saving profiles or changing audio. Keep those files out of commits.

## Controller protocol

Deck uses the primary port, CC 48–56, grid notes 0–63 and scene notes 112–119 for paging. It sends pad colors and brightness using the seven solid LED levels. The secondary Note port and Drum Mode channel are outside these mappings. See the [Akai APC mini mk2 communications protocol](https://cdn.inmusicbrands.com/akai/attachments/APC%20mini%20mk2%20-%20Communication%20Protocol%20-%20v1.0.pdf).
