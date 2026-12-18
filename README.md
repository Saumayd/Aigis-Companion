# Aigis Companion

A small, unofficial Persona 3-inspired desktop companion for Windows 10/11 x64. Aigis stays on your desktop, reacts to clicks and drags, and can keep a focus timer in view. Runs offline with no account, telemetry, or administrator access.

## Quick start

Build with the steps below, or extract a packaged Windows ZIP and open `Aigis.exe`. The executable is unsigned, so Windows may show a reputation warning for a downloaded copy.

| Action | Control |
| --- | --- |
| Wave / jump | Click / double-click Aigis |
| Move her | Drag Aigis |
| Show / hide, change size, or reduce motion | Right-click Aigis or her tray icon |
| Make her bigger | **Size → Giant, Colossal, or Titan** (up to 5×; fits the current display) |
| Focus or break | Right-click → **Focus timer** for a 25-minute focus block or a 5-minute break |
| Hide the countdown without stopping the timer | **Focus timer → Show countdown on desktop** |
| Show / hide with the keyboard | Opt in with **Enable keyboard shortcuts**, then use **Ctrl+Alt+A** |
| Start, pause, or resume focus with the keyboard | With shortcuts enabled, press **Ctrl+Alt+F** |

| Let clicks go through Aigis | Enable **Click-through**. Turn it off from the **Aigis tray icon** to drag or click her again |
| Move her to another monitor | Open **Move to display** from the tray. Aigis remembers a spot on each display |
| Turn off little walks and greetings | Uncheck **Companion routines** |
| Keep Aigis visible over fullscreen windows | Uncheck **Hide during fullscreen** in the tray |

By default, Aigis occasionally takes a few steps near the bottom of the screen, rests after two minutes without input, and waves once when you return. She stays still while a focus block is active and waves when it ends. Reduced motion turns off autonomous animations. The app reads only Windows' elapsed time since the last input event for this routine. It does not record keys, mouse events, or activity.

By default, Aigis temporarily hides when a fullscreen window covers her monitor. The focus countdown keeps running and timer notifications wait until you leave fullscreen. Aigis uses window placement only, not the app name, content, or a screenshot. Regular maximized windows normally leave her visible. If you manually hide her, she stays hidden after fullscreen ends.

The app does not register keys unless you turn shortcuts on. If either shortcut is already taken, neither is enabled. A hidden Aigis still keeps time and shows a Windows notification when a block ends. **Exit** closes the app and stops the current timer. Aigis uses crisp nearest-neighbor scaling, keeps her feet in place when resized where possible, and fits large sizes to the available screen. Appearance, position, and shortcut preferences stay in `%LOCALAPPDATA%\AigisDesktop\settings.txt`.

## Build from source

Open Windows PowerShell in this folder and run:

```powershell
.\build.ps1
```

The build uses Windows' .NET Framework 4.x compiler and embeds the sprite and icon; it downloads nothing. If your PowerShell policy prevents scripts, see your machine's script policy rather than changing it globally.

To run the quick self-test:

```powershell
$p = Start-Process .\Aigis.exe -ArgumentList '--self-test result.txt' -Wait -PassThru
Get-Content .\result.txt
$p.ExitCode
```

Add `--desktop` after the report filename to also test a short desktop launch, the timer badge, the shortcut actions, oversized display fitting, click-through recovery, roaming, fullscreen visibility recovery, and close cancellation in an interactive Windows session. Tests don’t write settings or register global keys.

The `assets/` art was made for this project. Aigis and Persona 3 belong to their respective rights holders. This is a fan project, not affiliated with or endorsed by ATLUS or SEGA.
