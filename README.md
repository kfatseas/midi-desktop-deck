<h1 align="center"><img src="assets/header.svg" width="100%" alt="MIDI Desktop Deck — a Windows mixer and app switcher for the Akai APC mini mk2"></h1>

<p align="center">
  <a href="https://github.com/kfatseas/midi-desktop-deck/actions/workflows/windows.yml?query=branch%3Amain"><strong>Windows builds</strong></a>
  &nbsp; · &nbsp;
  <a href="https://github.com/kfatseas/midi-desktop-deck/archive/refs/heads/main.zip"><strong>Download source</strong></a>
  &nbsp; · &nbsp;
  <a href="docs/guide.md">User guide</a>
  &nbsp; · &nbsp;
  <a href="docs/development.md">Build &amp; test</a>
  &nbsp; · &nbsp;
  <a href="LICENSE">MIT license</a>
</p>

Turn down your browser without touching your call. Bring a window forward on your second monitor. Mute your speakers with a tap. **Deck lets you do all three from your APC mini mk2.**

[![Deck editor showing color-matched launch pads, two live screen rows and nine audio faders](docs/screenshots/overview.png)](docs/screenshots/overview.png)

*Studio demo · VS Code is in front on screen 1, VLC is in front on screen 2, and Teams is muted. The screenshots use sample data in the real Deck editor.*

## Get started

You need an **Akai APC mini mk2**, 64-bit Windows 10 or 11 and .NET Framework 4.8.

1. **Get Deck.** Sign in to GitHub, open [Windows builds](https://github.com/kfatseas/midi-desktop-deck/actions/workflows/windows.yml?query=branch%3Amain) and select a successful run on `main`. Download **Deck-Windows-x64** under **Artifacts** and extract the ZIP to a permanent folder. You can also [build from source](docs/development.md#build-from-source) without a GitHub account.
2. **Connect the APC.** Use Session mode and open **Deck.exe**. A green dot means both MIDI ports are connected.
3. **Drag a source onto a control.** Try an open app on a fader, a shortcut on a pad, or a screen on a whole row. Deck saves your changes locally.

Click any control in the editor to change its mapping. **Only the physical APC triggers actions** such as launching an app, switching windows or changing volume.

## How the controls work together

<table>
  <tr>
    <th width="33%">A shortcut on A1</th>
    <th width="33%">A screen on row B</th>
    <th width="33%">A screen on fader 8</th>
  </tr>
  <tr>
    <td valign="top"><a href="docs/screenshots/lighting.png"><img src="docs/screenshots/lighting.png" width="100%" alt="Spotify on A1 with a green pulse at 75 percent"></a></td>
    <td valign="top"><a href="docs/screenshots/screen.png"><img src="docs/screenshots/screen.png" width="100%" alt="Row B set to switch apps on the primary display"></a></td>
    <td valign="top"><a href="docs/screenshots/follow.png"><img src="docs/screenshots/follow.png" width="100%" alt="Fader 8 following VLC on the left screen"></a></td>
  </tr>
  <tr>
    <td valign="top">Pick one of 30 colors. Set brightness, blink or pulse for one pad or an entire row.</td>
    <td valign="top">The brightest pad shows the front app. Press a dim pad to bring that app forward on the same display.</td>
    <td valign="top">The fader follows the front app on the chosen screen. Switch from VLC to Spotify and it turns green.</td>
  </tr>
</table>

In the demo, **A1** opens Spotify, **C2** brings it forward on the left screen, and **H3** mutes it. All three follow the same green shortcut color. When an audio session ends, its mute pad goes dark until the app has audio again.

## Make it yours

| Drag from Sources | Onto a pad | Onto a fader |
| --- | --- | --- |
| **All apps** | Launch or focus | Control the app when it has audio |
| **Open apps** | Focus, or hold **Shift** to assign mute | Mix the app's audio sessions |
| **Outputs** | Toggle mute | Control a device or Windows master volume |
| **Screens** | Turn the whole row into a window switcher | Follow the front app on that display |

**Soft takeover** prevents sudden volume jumps. Move the physical fader to the on-screen level to take control. **Ctrl+Z** undoes a mapping edit.

## Keep Deck running

Close the editor to keep the APC active in the Windows tray. Right-click the tray icon for **Start with Windows** or **Exit Deck**. Use **Pause** to hand the MIDI ports to a DAW.

[Profiles and settings](docs/guide.md#profiles-and-files) · [Pad lights](docs/guide.md#availability-and-lights) · [Troubleshooting](docs/guide.md#troubleshooting) · [Project layout](docs/development.md#project-layout)

---

[![Windows build](https://github.com/kfatseas/midi-desktop-deck/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/kfatseas/midi-desktop-deck/actions/workflows/windows.yml) &nbsp; [MIT License](LICENSE) · Independent project, unaffiliated with Akai Professional.
