# Deck user guide

[README](../README.md) · [Build and test](development.md) · [Example profile](screenshots/overview.png)

## First use

1. Connect the APC mini mk2 in Session mode and open `Deck.exe`. The green dot beside its name means both MIDI ports are open.
2. Open **Sources**. Drag an app onto a pad and a playback device onto a fader. You can also click a source and then its destination.
3. Press the physical pad to run the action. Move the fader through the volume shown in Deck. With **Soft takeover** enabled, the volume stays at its current level until the fader reaches it.

Click a control in the editor to change its assignment, label or lighting. **Select by MIDI** lets you select a control from the APC. Deck uses the next press or movement for selection and skips the assigned action.

Deck saves edits automatically. **Ctrl+F** opens search, **Esc** cancels a source selection and **Ctrl+Z** undoes a mapping edit when the cursor is outside a text field.

## App playback device

Use a pad assigned to **Launch or focus app**, **Launch shortcut** or **Focus open app**. App pads on [screen rows](#live-screen-rows) support the same gesture.

1. Press the pad. Deck launches or focuses the app immediately.
2. Keep holding for **five seconds**. Release when the pad blinks. A list of connected outputs appears on the app's display. The app keeps keyboard focus.
3. Press the pad beside the required device. The current preference stays lit and the other choices blink. To cancel, press the original app pad again or wait 15 seconds.

<img src="screenshots/output.png" width="434" alt="Example for Spotify on A1. H2 is the current output. H1 selects the headset, H3 the display and G8 the Windows default.">

In this example, **H1** sends Spotify to the headset. **G8** clears Spotify's device preference so it follows the Windows default. The system default stays unchanged.

### Pad positions during selection

| Function | App pad on A–F | App pad on G | App pad on H |
| --- | --- | --- | --- |
| Connected outputs | H1–H8 | H1–H8 | G1–G8 |
| Use Windows default | G8 | F8 | F8 |
| Next page, if needed | G7 | F7 | F7 |

A connected device assigned to faders 1–8 keeps its column. Deck fills free positions with the remaining devices in alphabetical order. Each page allows 15 seconds to choose. The list keeps its order until it closes. If a device disconnects, Deck rejects that selection.

The menu temporarily replaces normal pad actions, including mute. Pressing a pad with no menu function cancels the selection. The original mappings and lighting return when the menu closes. The menu works with the editor hidden in the tray.

### When the change takes effect

Windows stores the playback preference for the app. It applies across the app's windows and usually across browser tabs. Switching Deck profiles leaves saved Windows preferences in place. Recording devices and the separate communications role are unaffected.

- **Output saved** means Windows confirmed the preference. Some apps keep an existing stream on the old device. Restart playback or reopen the app. If the app has its own output selector, set it to the system default.
- If Windows cannot identify an audio session yet, the menu indicates that the choice will apply when playback starts. Deck holds the choice until the app opens one. Keep the original window open and the device connected. Editing or switching profiles, selecting by MIDI, pausing, disconnecting the controller or exiting Deck clears a pending choice.
- If Windows cannot provide per-app routing, Deck reports the error. The other controller functions remain available.

## Drag and drop

| Source | Drop on a pad | Drop on a fader |
| --- | --- | --- |
| **All apps** | Launch or focus the app | App volume |
| **Open apps** | Focus the window. An app with audio only gets a mute pad. | App volume across its sessions |
| **Outputs** | Mute the selected device or master | Device or master volume |
| **Screens** | Assign the row to windows on that display | Follow the front app on that display |

Hold **Shift** while dropping an app onto a pad to assign mute. **All apps** includes Start menu shortcuts, registered Windows apps and open windows. For a portable app, use **Browse** or drop its executable or shortcut from Explorer. Dropping a source onto an assigned manual control replaces its mapping.

## Live screen rows

Drag a screen onto a pad row. The row lists apps on that display, including minimized windows. The front app uses the configured brightness. Other apps are dim and vacant pads are off. Deck excludes its own windows.

Press a pad to bring the corresponding window forward. Pads retain their positions as focus changes. Multiple windows of the same app on one display share a slot. An app on two displays has a separate slot on each row.

For more than eight apps, press the scene button to the right of the row to change pages. When a different app comes to the front, Deck displays its page.

Click the row letter to change the display, lighting or fallback color. **Restore manual pads** uncovers the eight original assignments. A disconnected screen leaves its row dark until it returns.

A screen assigned to a fader follows the front app on that display. For example, assign the left display to row C and fader 8. Pressing a pad on row C changes which app fader 8 controls. The fader waits for an audio session and resets soft takeover when its target changes. Volume applies to the app across all displays.

## Starter profile

Deck builds the first profile from the apps, shortcuts, monitors and playback devices it detects. Rows run from A at the top to H at the bottom. Columns run from 1 to 8, left to right.

| Controls | Initial assignment |
| --- | --- |
| A1–A8 | Shortcuts for detected apps |
| First available rows, usually B and C | Up to two displays, primary first |
| Faders 1–8 | Playback devices, starting with the default, then available apps |
| Fader 9 | Master volume for the Windows default playback device |
| H1–H8 | Mute for the corresponding assigned faders |
| G8 | Master mute |

A dedicated output fader stays with that device when the Windows default changes. Headphones and a jack can have separate faders if Windows lists them as separate playback devices. Use custom labels to distinguish similar devices.

## Availability and lights

| Indication | Meaning |
| --- | --- |
| Assigned pad color | The action is available. A launch shortcut can be ready while the app is closed. |
| Green dot on an app tile | The app has keyboard focus. Its shortcut keeps its color. |
| Red audio pad | The target is muted. A pad already assigned red dims instead. The editor shows a mute icon. |
| Dark pad | The mapping is empty or unavailable, or a blink effect is in its off phase. The editor retains the label. |

Deck offers 30 colors. An app's shortcut supplies the color for its screen rows, active faders, mute pads and entries in **Sources**. When the app starts playing audio, its linked mute pad lights up in the same color. Choose **Edit color** on the audio control to open the corresponding shortcut.

Deck scans visible shortcuts from A1 to H8, left to right on each row. It uses the first matching **Launch or focus app** or **Launch shortcut**. If neither exists, it uses the first **Focus open app** mapping. Without a matching shortcut, a screen row uses its fallback color and a manual audio pad uses its saved color. Device and master controls retain their own colors.

### Pad and row effects

Select a pad or row letter, then open **Mapping** and choose the scope under **Lighting**. Row edits replace all eight individual overrides. **Ctrl+Z** restores the previous settings.

| Setting | Values |
| --- | --- |
| Peak brightness | 25, 50, 65, 75, 90 or 100% |
| Steady | Fixed brightness |
| Blink | Alternates between the selected peak and off |
| Pulse | Varies between 10% and the selected peak |
| Cycle duration | Slow 2.4 s, Normal 1.4 s, Fast 0.75 s |

**Use row settings** removes one pad override. **Reset overrides** removes all eight overrides while keeping the row defaults. Brightness and effects stay with the physical pad as apps move between slots. Color follows the app. Unavailable controls remain dark.

## App volume and window focus

Deck groups audio sessions by executable name across playback devices. The editor shows the highest session volume. A fader adjusts all matching sessions. The mute indicator appears when all matching sessions are muted. A background session can remain active after its window closes.

| Action | Behavior |
| --- | --- |
| **Launch or focus app** | Focuses a matching window or launches the target if no window is available |
| **Focus open app** | Requires a visible or minimized window on the current desktop |
| **Launch shortcut** | Launches the shortcut on every press |

A standalone pad prefers the active matching window, then a visible window, then a minimized one. A screen row limits the search to its display. If a launcher uses a different process name, assign its running window for focus and its Start menu shortcut for launch.

Deck checks whether the requested window came forward. If Windows blocks the first attempt, Deck retries with one release of an [unassigned virtual key](https://learn.microsoft.com/en-us/windows/win32/inputdev/virtual-key-codes) (`0xE8`). [Windows may still decline the request](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setforegroundwindow). A failed focus attempt displays an error and leaves the existing instance running.

## Background operation

| Action | Result |
| --- | --- |
| Close the editor with **×**, **Alt+F4** or **Hide to tray** | Deck stays active in the notification area. Click its icon or run `Deck.exe` again to reopen the editor. |
| **Start with Windows** in the tray menu | Starts Deck in the tray at sign-in for the current Windows account. Turn it off before moving the executable and enable it again from the new location. |
| **Pause** in the editor | Releases both MIDI ports and clears the lights. Resume after the other application releases the APC. |
| **Exit Deck** in the tray menu | Stops Deck and releases the controller. The startup setting stays in place. |

Startup registers the quoted path to `Deck.exe` with `--tray` as `APC Deck` in the current user's [Windows Run key](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys). Deck runs as a single instance in the signed-in session. To remove it, turn off startup, choose **Exit Deck** and delete the executable.

## Profiles and files

Use **…** beside the profile selector to create, copy, rename or delete profiles. Each profile needs a unique name. Deck restores the last selected profile at startup. Disconnected devices retain their assignments. Reinstalling a device can change its identifier and require reassignment.

Deck stores mappings in `%LOCALAPPDATA%\APC Deck\profiles.json` and the previous save in `profiles.json.bak`. Both files contain local app paths and device identifiers. Keep them private when sharing a build. Removing the executable leaves these files in place. Windows retains volume levels and saved app outputs.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| The controller is dark | Check the connection indicator, resume Deck and use Session mode. Close other apps using the MIDI ports. Deck retries automatically. |
| A fader is inactive | Start playback. With soft takeover enabled, move through the displayed volume. |
| Holding a pad opens no menu | Use a launch or focus pad. Confirm both MIDI ports are open and the app launched or came forward. Mute pads have no output menu. |
| Audio stays on the previous device | Check the app's own output setting and [when the change takes effect](#when-the-change-takes-effect). |
| A row shows the wrong display | Click its letter and select the intended screen. |
| A pad press selects a mapping | **Select by MIDI** consumes the next input. Cancel selection or press the pad again. |
| A window stays behind another app | Check the status message, dismiss active menus and retry. A screen row can only focus windows on its assigned display. |
| Deck is missing after sign-in | Check hidden tray icons. Open `Deck.exe` and verify **Start with Windows**, especially after moving the executable. |
