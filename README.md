# MIDI Desktop Deck

[![Windows build](https://github.com/kfatseas/midi-desktop-deck/actions/workflows/windows.yml/badge.svg)](https://github.com/kfatseas/midi-desktop-deck/actions/workflows/windows.yml)

Turn an Akai APC mini mk2 into a Windows audio mixer, app launcher and per-monitor window switcher. Map the nine faders to apps or playback devices. Use the 64 pads for shortcuts, mute controls and live screen rows. Colors follow each app across the controller and the editor.

Deck is an independent Windows desktop tool. It uses Windows MIDI and Core Audio, and stores your profiles locally. It is not affiliated with Akai Professional.

## Get started

Use 64-bit Windows 10 or 11 with .NET Framework 4.8 and an APC mini mk2. Deck runs locally without additional packages or an account.

- **Windows build** — When signed in to GitHub, open the [Windows build history](https://github.com/kfatseas/midi-desktop-deck/actions/workflows/windows.yml?query=branch%3Amain), select a successful run on `main` and download **Deck-Windows-x64** under **Artifacts**. Extract the ZIP to a permanent folder and open **Deck.exe**.
- **From source** — Download the [source ZIP](https://github.com/kfatseas/midi-desktop-deck/archive/refs/heads/main.zip), extract it and run `.\build.ps1` in PowerShell from the project folder. Open **Deck.exe**.

**The window is for configuration and monitoring.** Click any on-screen pad or fader to edit its mapping. Only the APC triggers mapped actions, changes volume, toggles mute and pages through live screen rows.

## First use

1. Use the APC mini mk2 in its normal Session / clip launch mode. A green dot by its name means both MIDI ports are open.
2. Open **Sources** and drag an item onto a control. You can also click a source and then a destination. **Esc** cancels selection. **Ctrl+Z** undoes a mapping edit outside a text field.
3. Click a pad or fader, or click **Select by MIDI** and move one physical control. Deck selects it for editing without running the action.
4. Choose an action and target. Changes save automatically. **Browse** accepts a local application or a Windows shortcut pointing to one. You can change the label or the pad color.
5. Move a physical fader to the percentage shown in Deck. **Soft takeover** waits for the physical position to meet the Windows volume. Watch the orange marker and the instruction along the bottom. The speaker icon shows the current mute state.
6. Press the assigned pad on the APC to run its action. Clicking or double-clicking the same pad in Deck opens its settings.

## Background operation

- **Close** the editor with **×**, **Alt+F4** or **Hide to tray**. The APC stays active. Click Deck in the Windows notification area, or open Deck.exe again, to show the same editor. The icon may be under the hidden icons arrow.
- **Start with Windows** in the tray icon's right-click menu starts Deck quietly at sign-in for your Windows account. This is optional on new installations. If moving Deck.exe, turn this off before moving it and turn it on again from its new location.
- **Pause** in the editor releases both MIDI ports and clears the lights for a DAW. Resume when the other app releases the controller. Deck retries automatically when a controller is unavailable.
- **Exit Deck** in the tray menu shuts down Deck and releases the controller. This leaves your sign-in choice intact. To remove Deck, turn off startup, exit, then delete the executable. Your profile stays in your local app data until you remove it.

The sign-in option registers the quoted path to Deck.exe with `--tray` in the current user's [Windows Run key](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys) as `APC Deck`. Signing in and then opening Deck manually uses a single instance. Deck runs during your Windows session and does not install a system service.

## Drag and drop

| Source | Drop on a pad | Drop on a fader |
| --- | --- | --- |
| All apps | Launch or focus | Control the app when it has audio |
| Open apps | Focus the open app. Shift-drop assigns mute instead. Audio-only apps default to mute. | Control all audio sessions for the app |
| Outputs | Toggle device mute | Set device volume |
| Screen | Use the whole row as an app switcher | Follow the front app's volume on that display |

**Ctrl+F** opens search. All apps combines Windows Start Menu shortcuts, registered packaged apps and running windows. To assign a portable app, browse for a local executable or shortcut, or drop it directly from Explorer. If you drop a source on a used manual control, the new mapping replaces the old one. Undo restores the previous mapping.

## Live screen rows

Drag a screen from **Sources** onto a pad row. Each live row represents apps on its assigned display only. The front app uses its selected brightness. Other open apps are dimmed, and unused pads are off. Deck ignores its own window. Minimized windows stay available. An app with windows on both screens has a separate pad on each. Multiple windows of the same app on one display share a slot.

Press an app pad on the APC to bring its window forward. Pads keep their positions as you switch focus. Vacated slots can be reused by new apps. If more than eight apps are open, press the scene button immediately to the right of that row to cycle pages. A newly frontmost app brings its page into view.

Click the row letter to choose another screen, set lighting and a fallback color, or **Restore manual pads**. Assigning a screen temporarily covers all eight manual pads underneath it. Their original bindings return when you unlink the screen. A disconnected screen leaves a dark row until it returns.

Try dragging the left display onto an unused fader. Press pads on the APC row assigned to the left display to change which app that fader controls. If the front app has no audio session, the fader waits. Soft takeover resets on a change of target. The volume is per application across all screens.

## Starter profile

The first run uses the apps, shortcuts, monitors and playback devices Deck detects. You can change any of these assignments.

| Controls | Initial assignment |
| --- | --- |
| A1–A8 | Shortcuts for detected apps |
| First available rows, usually B and C | Live switchers for up to two monitors, primary first |
| Faders 1–8 | Playback devices, starting with the default, then available app controls in spare slots |
| Fader 9 | Master volume, following the Windows default playback device |
| H1–H8 | Mute for the corresponding assigned faders |
| G8 | Mute for fader 9 |

A dedicated output fader stays with that device when the Windows default changes. A headset and a jack can be controlled separately if Windows exposes them as separate playback devices. Change a control's custom label to distinguish similar devices.

## Availability and lights

Choose from **30 colors**. Screen rows, app audio pads, active app faders and the Sources lists share the app's shortcut color. Deck looks for the app's first visible **Launch or focus app** or **Launch shortcut** binding anywhere on the grid, scanning A through H and left to right. If none exists, it uses the first matching **Focus open app** binding. Apps with no matching shortcut use the screen row's fallback color. Changing an app's shortcut color updates all of these views. The original shortcut keeps its color when the app gains focus.

When a mapped app opens an audio session, its linked bottom-row pad lights in the app color. Direct app mute pads and faders that follow the front app use the same rule. Click the audio pad or fader and choose **Edit color** to go to its shortcut. If the shortcut is removed, the audio pad returns to its own saved color. Master and device mappings keep their own colors.

### Pad and row effects

- For one pad, click it in Deck. You can also use **Select by MIDI**. Open **Mapping**, then choose the pad under **Lighting**.
- For a whole row, click the letter to its left or choose the row in the **Lighting** selector. Changing a row's lighting replaces all eight individual overrides on that row. **Ctrl+Z** restores the previous settings.
- Choose a peak brightness of 25, 50, 65, 75, 90 or 100 percent. **Steady** keeps a fixed level. **Blink** alternates between that level and off. **Pulse** rises and falls between 10 percent and the chosen peak. Choose Slow, Normal or Fast for a cycle of 2.4, 1.4 or 0.75 seconds. No external clock is needed.
- **Use row settings** removes an individual override. **Reset overrides** clears all eight overrides for a row without changing its defaults.
- A pad's brightness and effect apply to its physical position even as apps move on and off a live row. Its color follows the app. Row effects keep the app colors intact. An inactive mapping stays dark regardless of its effect.
- Existing profiles start with steady lighting. At 100 percent, the front app on a live screen row is fully lit and other apps use 25 percent. The editor previews effects and keeps labels available while a light blinks off.

| Indication | Meaning |
| --- | --- |
| Chosen pad color | Action is available. A launch shortcut can be ready even when the app is closed. |
| Green dot in Deck | A focus-capable shortcut points at the foreground window. Its LED keeps its original color. |
| Red mute indicator | Muted audio pads turn red. If the app or pad already uses red, it dims on mute. The speaker icon shows the mute state in Deck. |
| Dark | Unassigned, disconnected, missing window, missing shortcut, no audio session or the off phase of an effect. Inactive mappings keep their labels on screen. |

App volume follows Windows audio sessions by executable name across playback outputs. Start playback in the app to create a session. Background sessions can remain available after closing a window. With multiple sessions, Deck displays the highest level, writes to all of them and shows muted when all are muted. Browser tabs usually share the same app control.

**Focus open app** requires a visible or minimized window on the current desktop. **Launch or focus app** starts a local executable or shortcut when no matching window is available. **Launch shortcut** launches on every press. Some packaged apps and launchers can have a different process name. Pick their running window for focus, or their Start Menu shortcut for launch. Standalone app pads prefer the active matching window, then a visible window, then a minimized one. A screen row always targets the window on its assigned display. If a switch fails, Deck shows the pad, the app and the error. A failed switch never starts a duplicate instance.

When Windows declines a background switch from the APC, Deck retries using a single release of an [unassigned virtual key](https://learn.microsoft.com/en-us/windows/win32/inputdev/virtual-key-codes) (0xE8). This sends no text or Alt shortcut and changes no Windows settings. Deck checks that the requested window has actually come forward and is no longer minimized before reporting success. [Windows can still decline a foreground request](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setforegroundwindow).

## Profiles and files

Use the **…** button next to the profile picker to rename, copy, create or delete profiles. A new copy or empty profile needs a unique name. Deck restores the last selected profile on startup. A disconnected target retains its assignment and reactivates when its ID returns. A device reinstalled by Windows may need to be selected again.

The mappings are stored at `%LOCALAPPDATA%\APC Deck\profiles.json` with the previous save at `profiles.json.bak`. They contain app paths and endpoint identifiers. Volume levels remain under Windows control. Deck leaves levels alone at startup. Keep your profiles and preview images private when sharing a build.

## Build and verification

From a source checkout, run these commands in PowerShell on 64-bit Windows with .NET Framework 4.8. The build uses the framework's C# compiler and WPF assemblies. If this copy is running, choose **Exit Deck** from its tray menu before rebuilding.

```powershell
.\build.ps1
.\tests\run.ps1
```

Open **Deck.exe** to use the controller. The GitHub Actions workflow builds the executable and runs the offline tests on Windows. The downloadable build artifact contains Deck.exe and this README.

### Optional desktop checks

```powershell
.\tests\tray.ps1
.\tests\focus.ps1
.\tests\session.ps1
.\Deck.exe --preview
```

- The offline suite checks the configuration-only interface, MIDI events, palette and effect encoding, shortcut color inheritance, lighting overrides, linked mute pads, device changes, per-display switching, paging, follow faders, pickup and saved profiles.
- The tray check creates a temporary tray icon and verifies hidden startup, restore, close and exit without opening MIDI ports or changing startup settings.
- The optional focus check briefly switches between temporary windows with simulated MIDI notes, including minimized windows and the same app on two screens. Its own windows simulate recent input with an unassigned virtual key. It leaves the real controller, audio and profile alone.
- The optional live session check changes volume and mute only on a temporary silent test process and restores them.
- Preview mode renders the layout to PNG files in the working directory using current device and app names and a read-only copy of the active profile. It exercises repeated pad and fader clicks and the mapping editor without sending MIDI, launching apps, saving profiles or changing audio.
- Hardware checks use the actual controller. Select a control with **Select by MIDI**, then compare its position with the selected tile. Press a linked mute pad twice to check that it turns red and returns to its original color.

The MIDI implementation follows the [Akai APC mini mk2 communications protocol](https://cdn.inmusicbrands.com/akai/attachments/APC%20mini%20mk2%20-%20Communication%20Protocol%20-%20v1.0.pdf). It uses the primary port, CC 48–56, pad notes 0–63 and scene notes 112–119 for paging. It sends changes in color and brightness using the seven solid LED levels. The secondary Note port and Drum Mode channel are outside these mappings.
