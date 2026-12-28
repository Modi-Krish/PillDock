# PillDock for Chromebook

Every new tab becomes a glass desk: a dock with your websites, a status pill, search, music, and a calendar with notes. It is a Chrome extension, so it also runs in Chrome and Edge on other computers.

![PillDock on a new tab, with the calendar open](https://raw.githubusercontent.com/Modi-Krish/PillDock/main/docs/images/chromebook-evening.jpg)

## What it can and can't do

Google lets no app replace the bar at the bottom of a Chromebook (the shelf), so PillDock lives on the new tab page. Set the shelf to hide by itself (right-click it, then **Autohide shelf**) and the dock has the bottom edge to itself while a new tab is in front.

- **Dock:** your pinned websites and whatever else is open. Icons swell under the pointer. Drag to sort, right-click for more, rest on an icon to see its open tabs.
- **Search:** start typing. It finds open tabs, your pinned sites, sums, addresses, and bookmarks if you allow it. Everything else goes to the search engine you chose in Chrome.
- **Pill:** network, battery, date and time. The date opens a calendar where each day can have a note.
- **Music:** shows which tab is playing. If you allow it, also the song, its picture, play, pause and seeking.
- **Alt+Shift+P** opens Start over any page.

It can't show apps from the Play Store, because Chrome doesn't tell extensions about them.

## Install

1. Download **PillDock-Chromebook.zip** and open it in the Files app.
2. Copy the folder **PillDock-Chromebook** from it to **Downloads**.
3. Open `chrome://extensions`, switch on **Developer mode** at the top right, choose **Load unpacked** and pick that folder.
4. Open a new tab. Chrome asks once whether to keep the changed page: choose **Keep it**.

Keep the folder, because Chrome reads the extension from it. This way it doesn't update by itself. Chromebooks from a school or company often don't allow extensions like this.

## Privacy

Your pins, notes and settings stay in this browser. PillDock sends nothing anywhere and has no server. It needs to know which tabs are open to show them in the dock. Access to the pages that play music, and to your bookmarks, is asked for only when you switch those on, and can be taken back in the settings.

MIT license, like the rest of PillDock.
