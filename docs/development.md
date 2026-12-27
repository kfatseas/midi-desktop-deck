# Development and testing

[README](../README.md) · [User guide](guide.md) · [Windows build workflow](https://github.com/kfatseas/midi-desktop-deck/blob/main/.github/workflows/windows.yml)

## Build from source

The build targets 64-bit Windows 10 and 11. It uses the C# compiler, WPF and Windows Forms included with .NET Framework 4.8. No IDE or package restore is required.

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
| [src/Audio](https://github.com/kfatseas/midi-desktop-deck/tree/main/src/Audio) | Core Audio devices, app sessions and per-app output preferences |
| [src/Midi](https://github.com/kfatseas/midi-desktop-deck/tree/main/src/Midi) | WinMM ports, controller messages, pad colors and lighting |
| [src/Windows](https://github.com/kfatseas/midi-desktop-deck/tree/main/src/Windows) | Windows, displays, app discovery, launch and sign-in |
| [src/UI](https://github.com/kfatseas/midi-desktop-deck/tree/main/src/UI) | WPF editor, pad and fader rendering, sources, lighting and output menu |
| [src/Configuration](https://github.com/kfatseas/midi-desktop-deck/tree/main/src/Configuration) | Bindings, profiles, persistence and per-pad settings |
| [src/Build](https://github.com/kfatseas/midi-desktop-deck/tree/main/src/Build) | Shared compiler references, source discovery and resource paths |
| [assets](https://github.com/kfatseas/midi-desktop-deck/tree/main/assets) | App icon and README header |
| [tests](https://github.com/kfatseas/midi-desktop-deck/tree/main/tests) | Offline checks, opt-in desktop tests and demo screenshots |

Only C# files under `src/` go into the app. Each test script adds its own entry point separately. The app expects the [editor markup](https://github.com/kfatseas/midi-desktop-deck/blob/main/src/UI/Main.xaml) under the embedded name `Main.xaml`.

## Per-app audio routing

The WinMM callback timestamps each pad press and release. The mixer thread handles launch or focus immediately. After a five-second hold, `OutputPicker` takes a snapshot of the device list and maps connected devices to pads. `OutputOverlay` displays the same mapping without activating the editor.

`OutputControl` keeps the original app identity even if a screen row changes. It matches playback sessions by executable path and prefers an active session. A browser's audio process can differ from its window process. If Windows has no preference or session available for a new app, Deck holds the choice in memory while the original window and device remain available.

`AppRouting` uses the internal Windows `AudioPolicyConfig` interface on the mixer thread. Support depends on the Windows build. The adapter checks the playback device, writes the multimedia and console preferences, then reads both back. If a write or verification fails, it attempts to restore the previous values. An empty preference follows the Windows default. These operations leave the system default, communications role and capture devices unchanged.

A successful readback confirms the saved preference. It does not establish that an existing stream has moved. The routing test opens a fresh stream and checks its actual endpoint.

## Verification

GitHub Actions builds the executable and runs the offline checks on Windows. The **Deck-Windows-x64** artifact includes the executable, license, README and documentation. Run the remaining checks locally as needed.

| Command | Coverage |
| --- | --- |
| `.\tests\run.ps1` | Offline tests for MIDI press and release timing, output selection, session matching, mappings, screen rows, lighting, soft takeover, profiles and startup |
| `.\tests\tray.ps1` | A temporary tray icon and transparent editor. Checks hidden startup, restore, closing and explicit exit without opening MIDI ports or changing sign-in |
| `.\tests\focus.ps1` | Two temporary windows with simulated MIDI messages. Switches foreground windows on the desktop and simulates recent input with an unassigned virtual key |
| `.\tests\session.ps1` | Volume and mute of a temporary silent audio session. Requires a usable playback device |
| `.\tests\routing.ps1` | Requires two active playback devices. A temporary silent player verifies both output selection and reset with fresh WASAPI streams, then restores its own preference. A second process checks the system default. |
| `.\tests\screenshots.ps1` | Renders the five public screenshots from the sample profile using Deck's WPF controls |

### Controller checks

1. Use **Select by MIDI** and move a fader or press a pad. Verify that the editor selects the corresponding position.
2. Press a mute pad twice and confirm its original color returns. Switch apps on a screen row and check the front app's brightness and shortcut color.
3. With a test app playing, note its current output. Tap its app pad and verify immediate focus. Hold it for five seconds and check the [output menu](guide.md#app-playback-device). Cancel with the same pad and verify that the output and mute state are unchanged.
4. Repeat on a screen row with the editor hidden. Choose another device, restart playback if required and verify the actual output. Restore the original app preference afterward.

## Screenshots and privacy

The [screenshot fixture](https://github.com/kfatseas/midi-desktop-deck/blob/main/tests/Screenshots.cs) renders [the public images](screenshots/) with a sample profile and simulated apps, screens and audio. It does not scan your desktop, load your profiles or open MIDI ports.

The separate `.\Deck.exe --preview` mode is for **private** troubleshooting. It renders preview files in the working directory using local app names, real devices and a read-only copy of the active profile. It also checks editor interactions without sending MIDI, launching apps, saving profiles or changing audio. Keep those files out of commits.

## Controller protocol

Deck uses the primary port, CC 48–56 for faders, grid notes 0–63 for pads and scene notes 112–119 for paging. Both Note Off and a zero-velocity Note On release a pad. It sends pad colors and brightness using the seven solid LED levels. The secondary Note port and Drum Mode channel are outside these mappings. See the [Akai APC mini mk2 communications protocol](https://cdn.inmusicbrands.com/akai/attachments/APC%20mini%20mk2%20-%20Communication%20Protocol%20-%20v1.0.pdf).
