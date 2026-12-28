<div align="center">

# Abu Cleaner

**English** · [Deutsch](README.de.md)

**Finds what’s taking up space on your computer for no good reason, and cleans it up. Only after you say OK.**

For Mac and Windows. Free, no ads, no account.

### [⬇ Download for Windows](https://github.com/belalabu08/abu-cleaner/releases/latest/download/Abu-Cleaner-Windows.exe) &nbsp;·&nbsp; [⬇ Download for Mac](https://github.com/belalabu08/abu-cleaner/releases/latest/download/Abu-Cleaner-Mac.pkg)

<img src="Bilder/mac-uebersicht.png" width="820" alt="Overview: free space and suggestions for what to clean up">

</div>

**Jump to:** [What it does](#what-it-does) · [Requirements](#requirements) · [Install on Windows](#windows-install-and-open) · [Install on Mac](#mac-install-and-open) · [Network test](#network-test) · [Troubleshooting](#troubleshooting) · [Roadmap](ROADMAP.md)

## What it does

| | |
|---|---|
| **Clean Up** | Finds caches, old logs and unfinished downloads. Quick or deep. |
| **Storage** | Shows which folders and files take up the most space. |
| **Duplicates** | Finds identical files and similar photos. One copy always stays. |
| **iCloud** (Mac) | Finds photo and video copies in your Photos library and lets you filter and sort all photos and videos, for example by size. What you delete there is gone on all your devices. Also lists files in iCloud Drive from 1 MB: take them off this Mac only, or delete them everywhere. |
| **Apps** | Removes apps and shows what starts up with your computer. |
| **Maintenance** | Empties the Trash and offers small fixes when something is stuck. |
| **Icon in the menu bar or next to the clock** | RAM, processor, free space and the [network test](#network-test). |

**Your files are safe:** before anything is deleted, you see a list and confirm it yourself. Whatever you clean up goes to the Trash, and you can bring it back. Photos from the iCloud section go to “Recently Deleted” in Photos for 30 days, but are gone right away if your iCloud storage is over its limit. Files from iCloud Drive stay in the Trash for 30 days. Something is only gone for good if the app clearly tells you so first. Two cases to know about: emptying the Trash and, on Windows, uninstalling an app.

Abu Cleaner is **not antivirus software**.

### Language

The app starts in English. To switch to German, open **Settings** at the bottom left and choose **Deutsch** next to **Language**. The whole app switches right away and remembers your choice.

Questions that Windows or macOS ask appear in your computer’s language.

## Requirements

| | Windows | Mac |
|---|---|---|
| **System** | Windows 10 or 11, 64-bit | macOS 14 (Sonoma) or later |
| **Computer** | PC or laptop with an Intel or AMD processor | any Mac that runs macOS 14, Apple silicon or Intel |
| **Permissions** | no administrator rights needed | your Mac password during installation |

You don’t need to install anything else.

> [!NOTE]
> Your computer will show a warning the first time. That’s because this is a personal project and isn’t registered with Apple or Microsoft, which costs money. The steps below show how to open it anyway. Only download it from this page, so you know where it comes from.

## Windows: install and open

1. **Download [Abu-Cleaner-Windows.exe](https://github.com/belalabu08/abu-cleaner/releases/latest/download/Abu-Cleaner-Windows.exe).** If your browser holds the file back, click “…” next to it in the download list, then “Keep”.
2. **Double-click the file.** If you see “Windows protected your PC”, click **More info**, then **Run anyway**.
3. **Follow the installer.**
4. **Open it:** open the Start menu, type “Abu Cleaner” and press Enter.

To open the small panel with the network test, click the icon **next to the clock**. If you can’t see it, click the small **^** arrow there.

**To uninstall:** Settings > Apps > Abu Cleaner > Uninstall.

<img src="Bilder/windows-speicher.png" width="720" alt="Windows: which folders take up the most space">

## Mac: install and open

1. **Download [Abu-Cleaner-Mac.pkg](https://github.com/belalabu08/abu-cleaner/releases/latest/download/Abu-Cleaner-Mac.pkg)** and double-click it.
2. **Close the warning with “Done”.** Don’t click “Move to Trash”.
3. **Allow it:** Apple menu  > System Settings > **Privacy & Security**. Scroll all the way down and click **Open Anyway** next to “Abu-Cleaner-Mac.pkg”.
4. **Follow the installer** and enter your Mac password.
5. **Open it:** double-click “Abu Cleaner” in your Applications folder. If the warning comes up again, repeat step 3 for the app.

To open the small panel with the network test, click the icon **in the menu bar at the top right**.

**Allow access (recommended):** the app asks for Full Disk Access so that it can measure every folder.

1. In the app, click “Allow access” at the bottom left, then “Open”. This takes you to the right page in System Settings.
2. Turn on “Abu Cleaner” there. If it isn’t in the list, add it from Applications with **+**.
3. Restart the app. It then says “Access allowed”.

It works without this too, but Mail, Photos and the Trash are left out.

**To uninstall:** drag “Abu Cleaner” from your Applications folder to the Trash.

<img src="Bilder/mac-speicher.png" width="720" alt="Mac: which folders take up the most space">

## Network test

In about 10 to 15 seconds, it shows you how good your internet connection is right now. It works the same on both systems:

1. Click the Abu Cleaner icon (Windows: next to the clock, Mac: top right).
2. Click **Network test**. It starts right away.
3. Wait a moment. The test keeps running even if you close the panel.

<p>
<img src="Bilder/mac-netzwerktest.png" width="300" alt="Result on a Mac: Excellent">
&nbsp;&nbsp;
<img src="Bilder/windows-netzwerktest.png" width="300" alt="Result on Windows: Excellent">
</p>

### What the result means

| Bars | Rating | Good enough for | Download at least | Upload at least |
|---|---|---|---|---|
| ▮▮▮▮ | **Excellent** | anything, even several people at once | 100 Mbit/s | 10 Mbit/s |
| ▮▮▮▯ | **Good** | 4K movies, video calls | 25 Mbit/s | 3 Mbit/s |
| ▮▮▯▯ | **Fair** | HD movies | 6 Mbit/s | 1 Mbit/s |
| ▮▯▯▯ | **Weak** | browsing and messages | below that | below that |

**Both** values have to be high enough for a rating. If it says “Upload is holding you back”, your download alone would have earned a better one.

| Value | Meaning |
|---|---|
| **Download** | How fast things get to you: movies, websites, games. Higher is better. |
| **Upload** | How fast you send things: photos, video calls, cloud storage. Higher is better. |
| **Response** | How long the test server takes to answer, in milliseconds. Lower is better. The server may be far away, so this doesn’t count towards the rating. |
| **Wi-Fi** or **Connection** | How strong your Wi-Fi signal is, or “Cable”. |

**Good to know**

- Depending on your connection, the test transfers a few hundred MB, or more if your internet is very fast. That’s why the app asks first when you’re on a hotspot.
- Results vary. Test two or three times before you complain to your provider, ideally with a cable.
- Only test data is sent, nothing from your computer. The test servers belong to Apple. Windows 10 uses Cloudflare, because Apple’s servers need newer encryption. Like any website, these servers see your IP address.

### If you don’t get a result

| Message | What you can do |
|---|---|
| **Not connected** | Turn on Wi-Fi or check the cable. |
| **No internet** | You’re connected, but nothing gets through. Restart your router. In a hotel or café, sign in through the browser first. |
| **Test server is busy** | Windows only: the server isn’t accepting more tests from you right now. Wait up to an hour. |
| **Test failed** | Try again. If it keeps failing, turn off your VPN for a moment. |

## Troubleshooting

<details>
<summary><b>Mac: I can’t delete an app</b></summary>

Up to version 2.1 this failed for many apps, even with “App Management” turned on. Download the new version. Apps from the App Store or from an installer belong to macOS. Removing them needs an administrator password, which Finder asks for:

1. The first time, macOS asks whether Abu Cleaner may control Finder. Click “Allow”.
2. Finder asks for your password or Touch ID. Abu Cleaner never sees the password.

If it still doesn’t work, the app tells you why and gives you a button to the right setting.
</details>

<details>
<summary><b>Mac: “Open Anyway” isn’t there</b></summary>

The button only shows up after you’ve tried to open the file and it was blocked, and it disappears again after a while. Double-click the file once more, close the warning and go straight to System Settings.
</details>

<details>
<summary><b>Mac: the app keeps asking for access even though the switch is on</b></summary>

This mostly happens if you had version 2.0 before. Go to System Settings > Privacy & Security > Full Disk Access, select “Abu Cleaner”, remove it with **–**, add it again with **+** and restart the app. You only need to do this once.
</details>

<details>
<summary><b>Windows: “Run anyway” is missing, or Windows blocks the app completely</b></summary>

Click “More info” first, the button only appears after that. Some new Windows 11 PCs have “Smart App Control” turned on. It doesn’t allow unregistered apps at all. Please don’t turn this protection off just for Abu Cleaner. Unfortunately, the app won’t run on that PC.
</details>

<details>
<summary><b>Windows: the window stays blank or stutters</b></summary>

It’s usually the graphics driver. Right-click the shortcut > Properties, add ` --grafik software` at the very end of the “Target” field (with the space in front) and restart the app.
</details>

<details>
<summary><b>Windows: the icon next to the clock is missing</b></summary>

Click the **^** arrow next to the clock. You can drag the icon from there to the taskbar. If it isn’t there either, turn on “Icon next to the clock” in Abu Cleaner > Settings.
</details>

<details>
<summary><b>I cleaned up too much</b></summary>

In the app, go to “History” and click “Restore”. That works until you empty the Trash.
</details>

<details>
<summary><b>“Free up RAM” doesn’t do much</b></summary>

Then there wasn’t much to tidy up. The app only shows what it really measured. The only lasting help is to quit some apps.
</details>

<details>
<summary><b>How do I get a new version?</b></summary>

Download it here again and open it. The app doesn’t look for updates by itself.

- **Mac:** the installer replaces the old version. If Abu Cleaner is still running, it asks you to close it. Other old copies in your Applications folders are deleted too. Your settings and history stay. It never replaces a newer version with an older one.
- **Windows:** quit Abu Cleaner first, then install it over the old version.
</details>

Something else isn’t working? Describe it under [Issues](https://github.com/belalabu08/abu-cleaner/issues). You need a free GitHub account for that. Tell us your system and its version, and make sure your screenshots don’t show anything private.

## What’s in this project

What’s done and what’s still open is in the [roadmap](ROADMAP.md).

| Folder | Contents |
|---|---|
| [`Mac/`](Mac/README.md) | Mac version: source code, tests, how to build it (Swift, SwiftUI). In German. |
| [`Windows/`](Windows/README.md) | Windows version: source code, tests, how to build it (C#, .NET 10, Avalonia). In German. |
| [`Bilder/`](Bilder) | Pictures for this page, all with made-up sample data |
| [`Scripts/`](Scripts) | Checks that every text exists in both languages |

The two versions are independent and have their own version numbers. Finished downloads are under [Releases](https://github.com/belalabu08/abu-cleaner/releases/latest). The Windows version uses free software made by others. Their licenses are in [`Windows/Lizenzen`](Windows/Lizenzen/README.md).
