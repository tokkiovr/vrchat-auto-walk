# VRChat Auto Walk

Save your index controller's thumbstick. I got tired of holding the stick forward every time I wanted to walk long distances in a VRChat world. Start walking with a quick flick or a press, then let go. It's a small Windows app that sits in the tray, and it works with VRChat through SteamVR or in desktop mode.

It never touches the game itself. It reads your controllers through SteamVR, or your keyboard and mouse in desktop mode, and tells VRChat to walk using OSC, which is built into VRChat.

## Setting it up

1. Download the zip from the [latest release](../../releases/latest) and unzip the whole thing. The exe needs the files that come with it, so keep them together.
2. In VRChat, open the round action menu and go to Options > OSC, then switch Enabled on.
3. If you play in VR, start SteamVR first. Then open `VRChat Auto Walk.exe`. There's no window. Look for the purple icon in the tray by your clock (it may be hiding behind the little ^ arrow).

If you open it before SteamVR, it starts in desktop mode and switches to your controllers once SteamVR is running. To have SteamVR open it for you from then on, right-click the tray icon while SteamVR is running and tick "Start with SteamVR".

Windows may warn you the first time, because the app isn't signed. If you don't want to run an exe from a stranger, fair enough: the source is all here and you can build it yourself with the steps below.

## Walking

Right-click the tray icon to pick how you want to start walking and which hand to use.

| Method | Forward | Backward | Works on |
| --- | --- | --- | --- |
| Double-flick the stick (default) | Flick up twice | Flick down twice | Any controller |
| Press the pad | Press the top | Press the bottom | Index |
| Slide on the pad | Slide forward | Slide back | Index |
| Double-tap the pad | Tap the top twice | Tap the bottom twice | Index |
| D-pad | Up | Down | Steam Frame, left hand only |

You'll get a little buzz on your controller when you start walking, and lighter one when you stop.

To stop, push the left stick the opposite way, or do your chosen gesture in the opposite direction. There's also a "Stop walking" option in the tray menu.

## Walking on desktop

These controls only work while SteamVR isn't running. Right-click the tray icon to pick one, both or neither.

| Method | Forward | Backward | To stop |
| --- | --- | --- | --- |
| Mouse 5 / Mouse 4 (default) | Press Mouse 5 | Press Mouse 4 | Press the same button again |
| Double-tap W / S | Tap W twice, quickly | Tap S twice, quickly | Press the opposite key |

Mouse 4 and Mouse 5 are the thumb buttons on the side of the mouse, which go back and forward in a web browser. If you're walking one way and press the button for the other, you turn around and keep walking. S also stops you when you're walking forward, and W when you're walking backward.

- You always move at running speed, as if you were holding Shift, in worlds that allow running.
- You keep walking when you switch to another window, but your keys can't stop you until you switch back. "Stop walking" in the tray menu works from anywhere.
- Auto Walk can't tell when you're typing in VRChat's chatbox. Typing the opposite letter there stops you, and with double-tap a "www" or "ss" on its own can start you walking.
- If you run VRChat as administrator, run Auto Walk as administrator too, or Windows won't let it see your keys.

## Things worth knowing

- You keep walking while the SteamVR overlay is open, but your controllers can't stop you until you close it.
- You stop if VRChat closes, or if your controller turns off.
- When SteamVR closes, Auto Walk closes too.
- If you move the folder, tick "Start with SteamVR" again so SteamVR can find it.

I've used the stick, pad press and pad slide on Index controllers. I haven't been able to try it on the Steam Frame D-pad, or Touch and Vive controllers on real hardware. If you have, [tell me how it went](../../issues).

## If it isn't working

Start walking with your chosen method and check whether you're getting a buzz from the controller. On desktop there's no buzz, so point at the tray icon and see whether it says "forward" or "backward".

- If there's a buzz, but your avatar doesn't walk: VRChat isn't getting the command. Open the action menu, go to Options > OSC, and turn Enabled off and on again.
- If there's no buzz: Auto Walk didn't pick up your input. Make sure VRChat is running, then right-click the tray icon and check that the correct method and hand are selected.

## Building it yourself

Run `build.bat`. It uses the C# compiler that already comes with Windows, so you don't have to install anything.

There's a set of built-in checks you can run from PowerShell:

```powershell
Start-Process '.\VRChat Auto Walk.exe' '--selftest' -RedirectStandardOutput test.txt -Wait; Get-Content test.txt
```

## License

[MIT](LICENSE). This is a fan project and has nothing to do with VRChat or Valve.
