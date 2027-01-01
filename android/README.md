# PillDock for Android

Your phone as touchpad, keyboard and remote control for a PC with PillDock, and a way to share files between them. For Android 10 and newer.

## Set it up

1. Install the app (`.apk`) on the phone. Android asks whether you allow apps from this source.
2. On the PC, open **PillDock settings › Phone**, switch it on, and choose **Pair a phone**. If Windows asks whether PillDock may use the network, allow it.
3. Open the app, pick your PC and type in the code.

Both have to be in the same Wi-Fi, or the PC in the phone's hotspot. Or use Bluetooth, see below. If the PC isn't found, type in the address that stands below the code. Some guest networks keep devices apart; there it can't work.

## By Bluetooth

Without a Wi-Fi to share, Bluetooth does the same. Pair the phone and the PC once in the Bluetooth settings of Windows and Android. Then:

- **New phone:** choose **Bluetooth** in the app, pick the PC and type in the code.
- **Already paired by Wi-Fi:** choose **⋯ › Use Bluetooth too**. From then on the app takes Wi-Fi when it is there, and Bluetooth when it isn't.

Mouse, keyboard and music feel the same. Files take much longer than by Wi-Fi.

## What it does

| | |
| --- | --- |
| Move, click | One finger; tap |
| Right click, scroll | Two fingers: tap, or move |
| Drag | Tap, then touch again at once and move; or hold **Left** |
| Shortcuts | Tap **Ctrl**, **Alt** or **Shift**, then the other key |
| See the PC's screen | **Screen**. Tap to click, move a finger to scroll, hold and move to drag, hold and let go for a right click, two fingers to zoom |
| Change settings | **Settings**, for Windows and for PillDock |
| Show the phone on the PC | **⋯ › Show this phone on the PC**. Only to look at; the PC can't control the phone |
| Lock the PC | The lock at the top |
| Send to the PC | **Send files**, or **Share › PillDock** in any app. Files land in the PC's Downloads folder |
| Get from the PC | Right-click the dock, then **Send files to**. They land in the phone's Downloads folder, as soon as the app is open |

Screens are shared by Wi-Fi only. It can't unlock the PC, and it can't control programs with administrator rights.

## How it is kept safe

- The PC only listens while the switch is on, and only to devices in the same network or near enough for Bluetooth.
- Everything is encrypted (TLS). The app remembers the certificate of your PC and talks to no other.
- The code is never sent. Both sides prove that they know it, for exactly the connection they have, so nobody in between can take part. It works once, for three minutes and five tries.
- Afterwards the phone has a key of its own. The PC keeps only a hash of it. **Remove** in the settings ends it at once.
- Whoever holds the unlocked phone can use the PC while that is unlocked. If you lose the phone, remove it in the settings.

## Build it

With JDK 17, the Android SDK and Gradle 8.9 or newer: `gradle assembleRelease` in this folder. The app uses no libraries. Without a signing key in the environment (see `app/build.gradle`) it is signed with the debug key of your computer.
