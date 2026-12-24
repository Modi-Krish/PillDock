# PillDock

A glass dock, status pill, Start and Search for Windows 11, drawn with live blur, edge refraction and smooth motion.

## What it does

- **Dock** at the bottom: Start, Search, pinned and running apps, with optional magnification. It replaces the Windows taskbar while it runs and puts it back when it exits.
- **Status pill** at the top right: notifications, Bluetooth, Wi-Fi, volume, battery, date and time.
- **Glass panels**: quick settings, notifications with a calendar, Start with your pins and all apps, and Search for apps, settings and files.
- Both pills can hide themselves and appear when the pointer rests at the screen edge. They stay away in full-screen apps.
- Light, dark or adaptive glass, with sizes, transparency, blur, shadow and timing in the settings window.

## Requirements

64-bit Windows 11. The standalone build needs nothing else installed.

The program is not signed, so Windows may show "Windows protected your PC" the first time. Choose **More info**, then **Run anyway**, if you trust where you got it.

## Using it

- Rest the pointer on the bottom edge for the dock, or in the top-right corner for the status pill.
- Right-click a dock icon to pin, unpin, move or close it, to open settings, or to exit PillDock.
- Start PillDock a second time to open its settings.

Settings are kept in `%LOCALAPPDATA%\PillDock`, or next to the program if a `settings.json` is already there.

## Building

With the .NET 8 SDK installed:

```
dotnet build -c Release
```

`publish.sh` (run from Git Bash) makes a single `dist/PillDock.exe` with .NET included.

## How it is organised

| Folder | Contents |
| --- | --- |
| `Glass` | The glass material, compositor windows and animation |
| `Overlays` | The dock, status pill, panels and menus |
| `Core` | Auto-hide, system information and controls, startup, crash recovery |
| `Shell` | Apps, icons, search and the Windows taskbar |
| `Dev` | A self-test that drives the running app |

## Known limits

- Windows gives apps an already blurred background, so the glass edge bends a blurred picture.
- Airplane mode and energy saver can be shown but not switched, so those tiles open Windows Settings.
- Tray icons of background apps are out of sight while the dock replaces the taskbar.
- The Windows key still opens the Windows Start menu.
- Multiple displays are supported in code but have not been tested on real hardware.
