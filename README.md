<h1 align="center"><img src="assets/header.svg" width="100%" alt="MIDI Desktop Deck — Windows audio and window controls for the Akai APC mini mk2"></h1>

<p align="center">
  <a href="https://github.com/kfatseas/midi-desktop-deck/actions/workflows/windows.yml?query=branch%3Amain"><strong>Windows builds</strong></a>
  &nbsp; · &nbsp;
  <a href="https://github.com/kfatseas/midi-desktop-deck/archive/refs/heads/main.zip"><strong>Download source</strong></a>
  &nbsp; · &nbsp;
  <a href="docs/guide.md">User guide</a>
  &nbsp; · &nbsp;
  <a href="docs/development.md">Build and test</a>
  &nbsp; · &nbsp;
  <a href="LICENSE">MIT license</a>
</p>

**MIDI Desktop Deck** maps the Akai APC mini mk2 to Windows audio and window controls. The nine faders control volume. The pads launch apps, switch windows, mute audio and select playback devices.

I wanted to set up the APC once, close the editor and do the rest from the controller.

[![Deck editor with app shortcuts on row A, two monitor rows and nine volume faders](docs/screenshots/overview.png)](docs/screenshots/overview.png)

*Example profile with two displays. VS Code is in front on the primary display, VLC is in front on the left display and Teams is muted.*

## Installation

Requires an **Akai APC mini mk2**, 64-bit Windows 10 or 11 and .NET Framework 4.8.

1. Sign in to GitHub and open [Windows builds](https://github.com/kfatseas/midi-desktop-deck/actions/workflows/windows.yml?query=branch%3Amain). Select a successful run on `main` and download **Deck-Windows-x64** under **Artifacts**. You can also [build from source](docs/development.md#build-from-source) without a GitHub account.
2. Extract the ZIP, connect the APC in Session mode and run `Deck.exe`. A green dot beside the controller name indicates that both MIDI ports are open.
3. Open **Sources** and drag an app, output or screen onto a control. Deck saves the mapping locally. Click a control to edit it. Use the APC to run the assigned action.

## Change an app's audio output

<table>
  <tr>
    <td width="51%" valign="middle"><a href="docs/screenshots/output.png"><img src="docs/screenshots/output.png" width="100%" alt="Spotify output menu with Speakers selected on H2 and Headset available on H1"></a></td>
    <td valign="middle">
      <p>Press an app pad to launch or focus it. Keep holding for <strong>five seconds</strong>. Release when the pad blinks.</p>
      <p>In this example, <strong>A1</strong> opens Spotify. Press <strong>H1</strong> to move its audio from the speakers to the headset, or <strong>G8</strong> to follow the Windows default.</p>
      <p>Press <strong>A1</strong> again to cancel. The menu closes after 15 seconds.</p>
    </td>
  </tr>
</table>

The same gesture works on a screen row. Windows saves the preference for the app. Other apps keep their current outputs. See [output positions and playback behavior](docs/guide.md#app-playback-device).

## Control assignments

| Source | Pad | Fader |
| --- | --- | --- |
| **All apps** | Launch or focus an app | App volume |
| **Open apps** | Focus a window, or hold **Shift** while dropping to assign mute | App volume across its audio sessions |
| **Outputs** | Mute an output or the master | Device or master volume |
| **Screens** | Assign the row to windows on that display | Volume of the front app on that display |

<table>
  <tr>
    <th width="33%">A1 · App shortcut</th>
    <th width="33%">Row B · Primary display</th>
    <th width="33%">Fader 8 · Left display</th>
  </tr>
  <tr>
    <td valign="top"><a href="docs/screenshots/lighting.png"><img src="docs/screenshots/lighting.png" width="100%" alt="Spotify shortcut with a green pulse at 75 percent"></a></td>
    <td valign="top"><a href="docs/screenshots/screen.png"><img src="docs/screenshots/screen.png" width="100%" alt="Row B assigned to the primary display"></a></td>
    <td valign="top"><a href="docs/screenshots/follow.png"><img src="docs/screenshots/follow.png" width="100%" alt="Fader 8 following VLC on the left display"></a></td>
  </tr>
  <tr>
    <td valign="top">Spotify uses the same green on its shortcut, screen row and mute pad.</td>
    <td valign="top">The brightest pad marks the front app. Press another pad to switch windows.</td>
    <td valign="top">The fader controls VLC until another app comes to the front on that display.</td>
  </tr>
</table>

**Soft takeover** prevents volume jumps. Move the fader through the level shown in Deck to take control. **Ctrl+Z** undoes a mapping edit.

## Background operation

Closing the editor leaves Deck running in the Windows notification area. Right-click its icon for **Start with Windows** or **Exit Deck**. **Pause** releases the MIDI ports for another application.

[Profiles and settings](docs/guide.md#profiles-and-files) · [Pad lights](docs/guide.md#availability-and-lights) · [Troubleshooting](docs/guide.md#troubleshooting) · [Project layout](docs/development.md#project-layout)

---

[![Windows build](https://github.com/kfatseas/midi-desktop-deck/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/kfatseas/midi-desktop-deck/actions/workflows/windows.yml) &nbsp; [MIT License](LICENSE) · Independent project, unaffiliated with Akai Professional.
