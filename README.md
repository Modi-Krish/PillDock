<div align="center">

<img src="docs/images/icon.png" width="104" alt="PillDock icon">

# PillDock

**A glass dock, status pill, file manager, Start and Search for Windows 11 and 10**

Live blur, light that bends at the edges, and motion that follows your pointer.

[![Latest release](https://img.shields.io/github/v/release/Modi-Krish/PillDock?label=release&color=0067C0)](https://github.com/Modi-Krish/PillDock/releases/latest) ![Windows 11 and 10](https://img.shields.io/badge/Windows%2011%20%7C%2010-x64%20%7C%20ARM-0067C0) ![.NET 8](https://img.shields.io/badge/.NET-8-512BD4) [![MIT license](https://img.shields.io/badge/license-MIT-2DA44E)](LICENSE)

### [Download PillDock.exe](https://github.com/Modi-Krish/PillDock/releases/latest/download/PillDock.exe)

One file. Nothing else to install. For laptops with an ARM processor (Snapdragon), take [PillDock-arm64.exe](https://github.com/Modi-Krish/PillDock/releases/latest/download/PillDock-arm64.exe). There is also [a version for Chromebooks](chromebook/README.md). [Visit the website](https://modi-krish.github.io/PillDock/) to try the dock in your browser.

<br>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/start-dark.png">
  <img src="docs/images/start-light.png" alt="PillDock on a desktop: Start with a linked phone above the dock, and the status pill with a song at the top centre">
</picture>

</div>

## The dock

<p align="center">
  <img src="docs/images/dock.png" width="540" alt="Animation of dock icons growing in a smooth wave as the pointer moves across them">
</p>

It takes the place of the Windows taskbar and gives it back when you exit. If you would rather keep the Windows taskbar, PillDock can give that one the same glass: see [below](#the-windows-taskbar-in-glass).

- **Out of the way until you need it.** Push the mouse against the bottom edge and the dock is there at once; a short rest there does it too. Brushing past the edge doesn't trigger it, and it stays hidden in full-screen apps.
- **Or always there.** Turn off auto-hide and it keeps your windows above it, so it never covers their buttons. The strip beside it takes the colour of the app above. If you prefer, it floats over your windows instead.
- **Magnification** that follows the pointer exactly, if you like that. It's off by default.
- **Live pictures of open windows.** Rest on an app to see each of its windows. Click one to go there, or close it right from the picture. Marks under the icon show how many are open.
- **Pinned and running apps** with indicators. Click to open, switch or minimise; right-click to pin, move or close.

<p align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/windows-dark.png">
  <img src="docs/images/windows-light.png" width="680" alt="Three small window pictures above the browser icon in the dock">
</picture>
</p>

## A pill, or a hill

<p align="center">
  <img src="docs/images/slopes.png" width="820" alt="A made-up music player between two sloped glass bars. Its dark colours carry on behind both of them">
</p>

Both bars can grow out of the edge of the screen instead of floating in front of it. Under **Settings › Dock › Shape** and **Settings › Status pill › Shape**, choose a pill or a soft, medium or steep slope; a slider sets everything between.

- **Nothing gets covered.** Bars that stay on screen keep maximised and snapped windows between them.
- **One piece with your app.** The strips beside the bars carry on the colour at the edge of the app, and follow when you change apps or pages. A side bar keeps its own colour.
- **Your choice.** The space, the colour and the shape can each be switched off, for each bar on its own.

## Your Android phone

With the [PillDock app for Android](android/README.md) your phone becomes part of the desk:

- **Mouse and keyboard.** A touchpad with scrolling, dragging and right click, and the keyboard of your phone.
- **Lock it from the sofa.** One tap locks the PC. Music, volume and sleep are there too.
- **See the PC's screen and touch it.** The whole desktop on your phone, live. Or the phone's screen in a window on the PC.
- **Every setting at hand.** Brightness, dark mode, power, Do not disturb and all of PillDock's own, changed from the phone.
- **Share both ways.** Share photos, files, links or text from any app to the PC. Send files back from the dock.

It works in your own Wi-Fi, or by Bluetooth where there is none, without an account and without the internet. The connection is encrypted, and only phones you have paired with a code get in. It is off until you switch it on under **Settings › Phone**.

## A row of pills

<p align="center">
  <img src="docs/images/row-of-pills.png" width="820" alt="A row of glass pills along the bottom of the screen: free space, memory, processor, a song, the time, a code and the apps. Quick settings and the panel of the day are open above it">
</p>

Under **Settings › Dock › Shape**, choose **Row of pills**. The apps get a pill of their own, and others stand beside it, each of which can be switched off.

- **How the PC is doing:** free space, memory, and the processor with a line for the last minute. The numbers are only read while you can see them.
- **Wi-Fi, volume, battery and time.** The pill at the top isn't needed then and stays away, unless you want both.
- **Your day.** Click the time for the song, a timer, what you copied, things to do, notifications, and this week with its notes. Write "Lunch 13:00" and it stands at one o'clock.
- **Only when there is something:** a song, a code from a message, a timer, or files being copied.

## The Windows taskbar, in glass

Choose **Settings › Dock › Taskbar › Windows in glass** and the taskbar you already have becomes one glass pill.

- **Your apps, your order.** The app buttons are still the ones from Windows, with their previews and right-click menus.
- **The same proportions.** Height, icon size, width, distance from the edge, auto-hide and magnification follow the settings of the dock.
- **Only the middle.** The status pill already shows the clock, Wi-Fi, volume and battery, so the tray is left out. Two switches bring it and the weather back.
- **Start is PillDock's**, from its button and from the Windows key.

Microsoft offers no official way to do this, so PillDock loads a small library into Windows Explorer while it is on. Exit PillDock and the normal taskbar is back. It needs Windows 11 and was tested on 26H1, 25H2 for ARM and Windows Server 2025. On Windows 10, use PillDock's own dock, which has the same glass.

## Files

<p align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/files-dark.png">
  <img src="docs/images/files-light.png" width="820" alt="PillDock Files: a glass window with places on the left and a folder of files">
</picture>
</p>

The folder icon in the dock opens PillDock Files, a file manager in the same glass.

- **Quick.** A folder of 100,000 files opens in about 0.2 seconds, and many small files are copied at the same time instead of one after the other.
- **Look inside with Space.** Pictures, text, code, PDF, films, music and archives, without opening a program. The arrow keys go on to the next file.
- **Tabs, and two folders side by side.** Pictures as large tiles, search in all folders below, and live updates when something changes.
- **ZIP, 7z, RAR and tar open like folders.** Pack files into a ZIP with a right-click.
- **Careful.** Delete goes to the Recycle Bin, Ctrl+Z takes back moving, renaming and deleting, and a file is only replaced once its successor has arrived completely.
- **What takes the space?** One click sorts a folder by the real size of everything in it.

Copying shows as a ring in the status pill, where you can pause or stop it. If you like it better than File Explorer, let it open all folders under **Settings › Files**. One switch brings Explorer back.

## PC care

Right-click the dock and choose **PC care**, or open it from quick settings.

- **How is the PC doing?** One number from 0 to 100, with the reason for every point that is missing. Processor, memory, graphics, network and drives are shown live.
- **Clean up.** Choose what goes. Caches are deleted at once; everything else is kept for 30 days, and one click puts it back.
- **What starts with Windows.** Switch off what you don't need. Nothing is removed, and you can switch it on again.

## The settings of Windows, in glass

<p align="center">
  <img src="docs/images/windows-settings.png" width="820" alt="Settings window in glass on the page Personalisation, with two wallpapers and switches for dark mode, transparency and animations">
</p>

**Win+I** opens a lighter version of the Windows settings, in glass that turns light or dark with what is behind it.

- **Changed right there:** brightness, resolution and refresh rate, Wi-Fi, Bluetooth, sound, dark mode, wallpaper, power mode and sleep, mouse, keyboard, the clock, and uninstalling programs.
- **Safe to try.** A new resolution goes back by itself after 15 seconds unless you keep it.
- **One search for both.** It finds the pages here and all the others, which open in Windows' own settings.

Rather have the original? Switch off **Windows settings in glass** under **Settings › Keys**.

## Keys that do more

<p align="center">
<img src="docs/images/emoji.png" width="360" alt="Emoji panel in glass with a search field">
</p>

- **Alt+Tab** shows every window as a live picture in glass.
- **Win+.** opens all emoji Windows knows, with search. Enter types the first one.
- **Win+V** shows the last 25 things you copied, if you switch that on. They stay in memory and never reach the disk.
- **Win+I** opens the [settings of Windows, in glass](#the-settings-of-windows-in-glass).
- **A word at the top** when the volume changes, the charger is plugged in, a USB drive arrives or a download is done. Click it to go there.

Each of these can be switched off.

## Quick settings and notifications

The status pill at the top of the screen shows notifications, Bluetooth, Wi-Fi, volume, battery, date and time. Click it to open a panel right below.

<table>
<tr>
<td width="50%" align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/quick-dark.png">
  <img src="docs/images/quick-light.png" alt="Quick settings panel with Wi-Fi, Bluetooth, brightness and volume">
</picture>
</td>
<td width="50%" align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/notifications-dark.png">
  <img src="docs/images/notifications-light.png" alt="Notifications panel with a month calendar below">
</picture>
</td>
</tr>
<tr>
<td align="center"><b>Quick settings</b><br>Click the volume or battery</td>
<td align="center"><b>Notifications and calendar</b><br>Click the bell or the date</td>
</tr>
</table>

Wi-Fi and Bluetooth open right in the panel: see what is nearby, type a password, pair a device, connect or disconnect. No trip to Windows settings. External monitors that can be dimmed over their cable get a brightness slider too.

<table>
<tr>
<td width="50%" align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/wifi-dark.png">
  <img src="docs/images/wifi-light.png" alt="Wi-Fi page with nearby networks and a password field">
</picture>
</td>
<td width="50%" align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/bluetooth-dark.png">
  <img src="docs/images/bluetooth-light.png" alt="Bluetooth page with paired and nearby devices and a pairing code">
</picture>
</td>
</tr>
<tr>
<td align="center"><b>Wi-Fi</b><br>Click its symbol in the pill</td>
<td align="center"><b>Bluetooth</b><br>Click its symbol in the pill</td>
</tr>
</table>

<table>
<tr>
<td width="50%" align="center"><img src="docs/images/popup.png" alt="Two new notifications in glass, one of them with the buttons Answer and Decline"></td>
<td width="50%" align="center"><img src="docs/images/quiet.png" alt="Do not disturb with a choice of 30 minutes, 1 hour, 2 hours, until 8 in the morning, or no end"></td>
</tr>
<tr>
<td align="center"><b>New notifications</b><br>They drop down from the top</td>
<td align="center"><b>Do not disturb</b><br>Click the moon beside your notifications</td>
</tr>
</table>

- **New notifications in glass,** with the same buttons Windows gives them. A click opens the exact message. One you can type into stays with Windows, so nothing is lost.
- **Do not disturb with an end.** It is the switch of Windows itself, so calls and alarms you allow still come through. PillDock adds the timer.
- **Always a sound.** Some apps send notifications silently; a soft chime fills in for those. Three sounds to choose from, or none.

- **Codes in one click.** When a message brings a code, its notification has a button that copies it.
- **A timer and focus.** Click the date and choose 5 or 15 minutes, or 25 minutes without interruptions. The pill counts down.
- **Camera or microphone in use?** A sign in the pill shows it.

Pick a day in the calendar to write notes for it. Days with notes have a dot, and today's notes are open when you look.

## Now playing

<p align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/playing-dark.png">
  <img src="docs/images/playing-light.png" width="520" alt="A song in the status pill and the now-playing card below it">
</picture>
</p>

When an app plays something, its cover and title appear in the pill. Click them for the full card: a seek bar whose wave follows the sound, play, skip, shuffle, repeat, volume, and the choice of speaker. The same card sits above your notifications.

<p align="center">
  <img src="docs/images/player.png" width="760" alt="Full-screen player with the time, the cover, a seek bar, buttons and volume">
</p>

- **Full-screen player.** One click fills the screen with the clock, the cover and the controls. It can also appear by itself when you step away while music plays, if you turn that on in the settings.
- **Any app that tells Windows what it plays**, such as browsers and Spotify. Apps that only make sound are listed by name, with a mute button.

The full-screen player doesn't lock your PC. Its lock button opens the Windows lock screen, where other apps aren't allowed to draw.

## Start and Search

Press the Windows key and the glass Start opens instead of the Windows one. Shortcuts such as Win+E keep working. Start brings over the pins from your Windows Start menu, then shows recent files and every app. Start typing in either panel to find apps, Windows settings and files.

<table>
<tr>
<td width="50%" align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/search-dark.png">
  <img src="docs/images/search-light.png" alt="Search panel with top apps, recent apps and recent files">
</picture>
</td>
<td width="50%" align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/results-dark.png">
  <img src="docs/images/results-light.png" alt="Search results grouped into best match, apps and settings">
</picture>
</td>
</tr>
<tr>
<td align="center"><b>Before you type</b><br>What you use most and opened last</td>
<td align="center"><b>As you type</b><br>Best match first, then apps, settings, web and files</td>
</tr>
</table>

If a phone is linked through Phone Link, it stands beside Start: battery and connection, messages, calls, photos, sending files, and its latest items. The phone button next to the search field hides it.

## Small and quiet

Windows' own compositor draws the glass, and PillDock hands its memory back when you leave it alone.

| At rest | Memory |
| --- | --- |
| PillDock with its helper | 12 MB |
| The Windows parts it stands in for: Start, Search, notifications, quick settings, widgets | 97 MB |

Measured on one Windows 11 laptop, as Task Manager counts it. While you use PillDock it takes up to about 95 MB. Windows keeps its own parts loaded, so PillDock's memory comes on top of theirs.

It is quick as well. On a laptop with a 144 Hz screen, the dock can be seen 57 milliseconds after the mouse pushes against the edge, and it slides in at all 144 pictures a second. A click on Start shows its panel after 61 milliseconds.

## Install

1. [Download **PillDock.exe**](https://github.com/Modi-Krish/PillDock/releases/latest/download/PillDock.exe) and open it.
2. Read the [terms](TERMS.md) and choose **Accept and install**. PillDock goes into your own user folder and needs no administrator rights.
3. Push the mouse against the bottom edge of the screen.

From then on it keeps itself up to date: a new version is checked, installed while you're away, and undone if it doesn't start properly. You can switch that off under **Updates**. To remove PillDock, use **Installed apps** in Windows.

> [!NOTE]
> PillDock isn't signed by a registered publisher, so Windows may show "Windows protected your PC". Choose **More info**, then **Run anyway**. If you'd rather not, you can [build it yourself](#build-it-yourself).

You need 64-bit Windows 11, or Windows 10 version 2004 or newer.

| Your PC | File |
| --- | --- |
| Intel or AMD processor, which is most PCs | [PillDock.exe](https://github.com/Modi-Krish/PillDock/releases/latest/download/PillDock.exe) |
| ARM processor, such as Snapdragon | [PillDock-arm64.exe](https://github.com/Modi-Krish/PillDock/releases/latest/download/PillDock-arm64.exe) |
| Chromebook | [How to install it](chromebook/README.md) |

If you take the first file on an ARM laptop, it still works, and PillDock changes to the ARM version with its next update. On Windows 10, glass for the Windows taskbar itself and looking into 7z archives aren't available.

## Getting around

| To do this | Do that |
| --- | --- |
| Show the dock | Push the mouse against the bottom edge, or rest it there |
| Open or close Start | The Windows key |
| Write a note for a day | Click the date in the pill, then the day |
| Show the status pill | Rest the pointer on the very top edge, in the middle |
| Change the shape of a bar | **Settings › Dock** or **Status pill**, under Shape |
| Start a timer | Click the date in the pill |
| See how the PC is doing, or clean up | Right-click the dock, then **PC care** |
| Open the Task Manager | Right-click the dock or the status pill, then **Task Manager** |
| An hour without interruptions | Click the bell in the pill, then the moon |
| Pin, unpin, move or close an app | Right-click its icon in the dock |
| Pin an app to Start or the dock | Right-click it in Start or Search |
| Play or pause in the full-screen player | Space; Esc closes it |
| Move through search results | Up and Down, then Enter |
| Look inside a file | Select it in PillDock Files and press Space |
| Two folders side by side | Ctrl+Shift+D in PillDock Files |
| Rename many files at once | Select them and press F2 |
| Emoji; what you copied; settings of Windows | Win+., Win+V and Win+I |
| Use your Android phone as mouse and keyboard | **Settings › Phone**, then **Pair a phone** |
| Send a file to your phone | Right-click the dock, then **Send files to** |
| Close a panel | Esc, or click anywhere else |
| Open the settings | Right-click a dock icon, or start PillDock again |
| Exit | Right-click a dock icon, then **Exit PillDock** |

## Make it yours

<img src="docs/images/settings.png" width="420" align="right" alt="PillDock settings window">

Changes show live while you make them.

- **Glass:** light, dark or adaptive for the bars and for the settings windows, with transparency, blur, shadow and border
- **Dock and pill:** one pill, a hill or a row of pills; shape, height, icon size, width and distance from the edge; the pill can also sit in the top-right corner
- **Behaviour:** auto-hide for each pill, delays and animation speed
- **Displays:** the main display or all of them

<br clear="right">

## Questions

<details>
<summary><b>How do I get my normal taskbar back?</b></summary>
<br>

Right-click a dock icon and choose **Exit PillDock**. The taskbar also comes back by itself if PillDock crashes or is ended from Task Manager.

</details>

<details>
<summary><b>Can I keep the Windows taskbar and only get the glass?</b></summary>
<br>

Yes. In **Settings › Windows taskbar**, choose **Windows in glass**. The taskbar becomes one glass pill with Start and your apps, and its icons can swell under the pointer. Height, icon size, width and distance from the edge follow the same settings as the dock. The clock and the tray are left out because the status pill already shows them; two switches on the same page bring them and the weather back. The app buttons are still the ones from Windows, and Start opens PillDock's.

Microsoft offers no official way to do this, so PillDock loads a small library into Windows Explorer, which draws the taskbar. The glass leaves when you exit PillDock, and if Explorer restarts twice in a short time, PillDock switches it off by itself. A Windows update can still stop it from working, and some security programs may object to it.

</details>

<details>
<summary><b>Does it send anything about me anywhere?</b></summary>
<br>

No. PillDock has no accounts and no tracking. It asks GitHub whether there is a new version, and nothing else; you can switch that off. Your apps, files, notifications, music, calendar notes and phone details are read on your PC and stay there. So does the colour at the edge of a window, which is all PillDock looks at for the strips beside its bars. To answer the Windows key, Alt+Tab, Win+. and Win+V, PillDock has to notice which keys are pressed together; it never records what you type, and you can switch each of them off under **Keys**. What you copy is only remembered if you switch that on, and only in memory. Wi-Fi passwords go straight to Windows and are never kept by PillDock. A web search opens in your browser, and only when you choose it.

</details>

<details>
<summary><b>Why does the screen pause for a second when it starts or exits?</b></summary>
<br>

PillDock switches on the Windows setting that hides the taskbar automatically, and Windows holds up every program for about a second while that changes. If the setting is already on, there is no pause.

</details>

<details>
<summary><b>Where are my settings?</b></summary>
<br>

In `%LOCALAPPDATA%\PillDock`. To remove PillDock completely, turn off **Start with Windows**, exit it, then delete that folder and the .exe.

</details>

<details>
<summary><b>What can't it do?</b></summary>
<br>

- Airplane mode and energy saver can't be switched by apps like this one, so those tiles open Windows Settings. So do printers, VPN, the accent colour and the size of text.
- PillDock Files can't open archives that are locked with a password yet, and it doesn't replace the Open and Save windows of other programs.
- While a program with administrator rights is in front, Windows answers the Windows key and Alt+Tab itself. The dock and the pill still answer the mouse.
- The phone app can't unlock the PC, and it can't control programs with administrator rights. Windows keeps both from every ordinary program.
- Tray icons of background apps are out of sight while the dock replaces the taskbar.
- Clicking a notification in the list opens the app, not the exact message. While it is still on screen as a popup, it opens the message.
- Several displays are supported, but this hasn't been tested on real hardware yet.

</details>

## Build it yourself

With the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0):

```sh
git clone https://github.com/Modi-Krish/PillDock.git
cd PillDock
dotnet build -c Release
```

The program is then in `bin/Release`. To make the single file with .NET inside, run `./publish.sh` from Git Bash; it ends up in `dist`.

<details>
<summary><b>How it works</b></summary>
<br>

The glass is drawn by the Windows compositor through `Windows.UI.Composition`, not by painting over screenshots. The live backdrop is copied into a second surface that can be bent, which gives the rim its refraction. Magnification is one formula evaluated on the GPU for every frame, so icons, gaps and glass always move together.

| Folder | Contents |
| --- | --- |
| `Glass` | The glass material, compositor windows and animation |
| `Overlays` | The dock, status pill, panels and menus |
| `Files` | The file manager: reading folders, copying, archives, previews and its window |
| `Core` | Auto-hide, system information and controls, startup, crash recovery |
| `Phone` | The PC's side of the Android app: pairing, mouse and keyboard, files |
| `android` | The [Android app](android/README.md) |
| `Shell` | Apps, icons, search and the Windows taskbar |
| `Taskbar` | The C++ library that draws the glass on the Windows taskbar, inside Explorer; `build.sh` makes it with [llvm-mingw](https://github.com/mstorsjo/llvm-mingw) |
| `Dev` | A self-test that drives the running app |

</details>

## License

[MIT](LICENSE). You're free to use, change and share PillDock, as long as you keep the copyright notice.

<br>

<div align="center">
<sub>Built with C# and WPF on .NET 8. The names and files in the pictures are made up. Product names and icons belong to their owners.</sub>
</div>
