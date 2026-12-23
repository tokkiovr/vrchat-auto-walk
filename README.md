# VRChat Auto Walk

Walk in VRChat without holding the stick forward. Auto Walk is a small Windows tray app that works in any world, for SteamVR users.

It reads your controllers through SteamVR and tells VRChat to walk through VRChat's own OSC input. It doesn't modify the game.

## Install

1. Download the zip from the [latest release](../../releases/latest) and unzip the whole folder. Keep the `input` folder next to the exe.
2. In VRChat, open the round action menu and turn on **Options > OSC > Enabled**.
3. Start SteamVR, then open **VRChat Auto Walk.exe**. It has no window: look for the purple icon in the system tray, by the clock.

The app isn't signed, so Windows may show a warning the first time you open it. If you'd rather not run a downloaded exe, you can build it yourself (see below).

If you open it while SteamVR isn't running, it closes again without a message.

## Controls

Right-click the tray icon to choose how to start walking, and with which hand.

| Method | Forward | Backward | Controller |
| --- | --- | --- | --- |
| Double-flick the stick (default) | Flick up twice | Flick down twice | Any |
| Press the pad | Press the top | Press the bottom | Index |
| Slide on the pad | Slide forward | Slide back | Index |
| Double-tap the pad | Tap the top twice | Tap the bottom twice | Index |
| D-pad | Up | Down | Steam Frame, left hand only |

To stop, do any of these:

- Push the left stick the opposite way.
- Signal the opposite way with your chosen method. Signal again to walk that way.
- Choose **Stop walking** in the tray menu.

You feel a buzz when walking starts and a lighter one when it stops.

## Good to know

- You keep walking while the SteamVR overlay is open. The controllers can't stop you until you close it.
- It stops walking if VRChat closes, or if your controller turns off or goes to sleep.
- It closes by itself when SteamVR closes.
- Pressing and sliding on the pad, and the stick, have been tried on Index controllers. Double-tapping the pad, the Steam Frame D-pad, and Touch and Vive controllers haven't been tried on real hardware yet. Reports are welcome in [Issues](../../issues).

## If it doesn't work

- **You feel the buzz but don't walk:** turn OSC off and on again in VRChat's action menu.
- **No buzz:** check that the tray menu has the method and hand you're using, and that VRChat is running.

## Build it yourself

Run `build.bat`. It uses the C# compiler that comes with Windows, so there's nothing to install.

To run the built-in checks from PowerShell:

```powershell
Start-Process '.\VRChat Auto Walk.exe' '--selftest' -RedirectStandardOutput test.txt -Wait; Get-Content test.txt
```

## License

[MIT](LICENSE). This is an unofficial project and isn't affiliated with VRChat or Valve.
