<a name="top"></a>
<div align="center">

<img src="docs/images/logo.png" width="96" alt="WallAndLock logo: a blue padlock with hills and a yellow sun inside">

<h1>WallAndLock</h1>

<p><b>Your own pictures and videos on the Windows lock screen and desktop, on every screen.<br>From folders on your PC, OneDrive, or free online collections.</b></p>

<p>
  <a href="https://github.com/ProNet-GH/WallAndLock/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/ProNet-GH/WallAndLock?style=flat-square&color=004e98"></a>
  <a href="https://github.com/ProNet-GH/WallAndLock/releases"><img alt="Downloads of this version" src="https://img.shields.io/endpoint?url=https://raw.githubusercontent.com/ProNet-GH/WallAndLock/download-counts/latest.json&style=flat-square&color=004e98&label=this%20version%20downloads"></a>
  <a href="https://github.com/ProNet-GH/WallAndLock/releases"><img alt="Downloads of all versions" src="https://img.shields.io/endpoint?url=https://raw.githubusercontent.com/ProNet-GH/WallAndLock/download-counts/total.json&style=flat-square&color=004e98&label=total%20downloads"></a>
  <a href="LICENSE"><img alt="License: GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-004e98?style=flat-square"></a>
  <img alt="Platform: Windows 10 and 11" src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-004e98?style=flat-square">
</p>

<p>
  <a href="https://github.com/ProNet-GH/WallAndLock/releases/latest/download/WallAndLockSetup.exe"><b>Download</b></a> &middot;
  <a href="#quick-start">Guide</a> &middot;
  <a href="https://github.com/ProNet-GH/WallAndLock/issues/new?template=bug.yml">Report a problem</a>
</p>

<img src="docs/images/before-after.svg" width="900" alt="Illustration of a locked PC with three screens. Windows alone: one picture on the main screen, the other two are black. With WallAndLock: a picture or video on all three.">
<p><sub>Illustration, not a photo. Free and open source · no account, no ads, no tracking.</sub></p>

</div>

**Contents:** [What it is](#what-it-is) · [Features](#features) · [Screenshots](#screenshots) · [Install](#install) · [Quick start](#quick-start) · [How it works](#how-it-works) · [Settings](#settings) · [Privacy](#privacy-and-security) · [Requirements](#requirements) · [Questions](#questions) · [Feedback](#feedback) · [Project layout](#project-layout) · [Build](#build-and-publish) · [Changelog](#changelog) · [License](#license)

<a name="what-it-is"></a>

## 💡 What it is

WallAndLock is a free, open-source program for Windows 10 and 11. It shows your own pictures and videos on the lock screen
and the desktop, on every screen, and changes them by itself. They come from folders on your PC, a USB drive, OneDrive or
free online collections.

<a name="why-wallandlock"></a>

### Why WallAndLock?

Lock a PC with two or three screens and Windows shows its lock screen on the main one. The others stay black.
WallAndLock puts your own pictures and videos on **all** of them, locked or not, and lets you set each screen separately.

| | Windows 10 / 11 by itself | With WallAndLock |
|---|---|---|
| Lock screen picture that changes | Yes, slideshow on the main screen | Yes, on every screen |
| Pictures on the **other screens** while locked | Not built in, they stay black | Yes |
| A different lock screen picture per screen | Not built in | Yes |
| **Videos** on the lock screen | Not built in | Yes, with sound level |
| **Videos** on the desktop, behind the icons | Not built in | Yes, without sound |
| Hide the clock and date on the lock screen | Not built in | Yes, until you press a key or click |
| Different desktop pictures per screen | Yes | Yes |
| A different set of **folders** per screen | Not built in | Yes |
| Only pictures that fit the shape of the screen | Not built in | Yes, per screen |
| Free pictures from NASA, Wikimedia Commons and The Met | Not built in | Yes, if you turn it on |
| OneDrive pictures go back to "online-only" after use | Not built in | Yes |
| Puts your pictures back when another program changes them | Not built in | Yes |

<p align="right"><a href="#top">Back to top ↑</a></p>

<a name="features"></a>

## ✨ Features

### 🖼️ Pictures
- A new picture every few minutes, and each time you unlock if you like
- Own folders for each screen, for the desktop and for the lock screen, with or without subfolders. Each screen's desktop and lock screen has an **On** tick: untick it to go back to Windows' own picture for a while, without losing your choices
- Or one fixed picture, or the same picture on all screens
- Shape filter per screen (16:9, 21:9, 9:16 …), so wide pictures go to wide screens
- Fill the screen, or show the whole picture with black bars
- Black screens at night, between the times you choose; in the morning your pictures and videos come back
- A screen that is switched off is left alone: nothing is changed, played or downloaded for it
- "Never show this again" for pictures and videos you do not like

### 📁 Your own pictures and videos: from this PC, a USB drive or OneDrive
- Pick any folder: on this PC, on an external drive, or in OneDrive. Mix them as you like, per screen
- Folders on your PC are used as they are: nothing is downloaded or removed
- OneDrive folders: only the picture or video shown next is downloaded, then it goes back to online-only, so your disk does not fill up
- WallAndLock sees by itself which kind of folder it is; there is nothing to set

### 🎬 Videos on the lock screen and the desktop
- Pictures and videos from the same folders; you choose how often a video plays (0 to 100 %)
- Sound level in the settings, and a small sound slider on the lock screen itself
- A few videos are kept ready, so the next one starts at once
- On the desktop, videos play behind the icons, on each screen by itself and always without sound. They pause while a window covers the screen
- Pauses on battery, so a laptop lasts longer
- Plays with [VLC](https://www.videolan.org/) when it is installed, otherwise with Windows' own player

### 🌍 Online pictures, if you want them
*Off until you add a source.*

- [NASA's library](https://images.nasa.gov): space and Earth (now and then a science chart slips in; hide it with one click)
- [Wikimedia Commons](https://commons.wikimedia.org): its best photos, only with a free license
- [The Met museum](https://www.metmuseum.org): paintings that belong to everybody. Nudes are filtered out as well as possible
- Your own link: a picture, or an RSS feed with pictures
- Every downloaded picture is checked and saved as a new JPG. Nothing is downloaded on a metered connection

### 📌 Icon by the clock
- Next picture, pause, and a 5-second preview of the lock screen without locking the PC
- See who made an online picture, open its web page, or never show it again
- Hide the icon, or close WallAndLock until you sign in again or open it

### 🗣️ In your language
- English, Svenska, Deutsch, Français, Español, Português (Brasil), Italiano, Polski, Türkçe, Indonesia, Tiếng Việt, Русский, Українська, हिन्दी, বাংলা, ไทย, 简体中文, 日本語, 한국어, العربية and فارسی
- Arabic and Persian windows are mirrored: they read from right to left
- Follows the language of Windows; change it at the top right of the main window

<p align="right"><a href="#top">Back to top ↑</a></p>

<a name="screenshots"></a>

## 📸 Screenshots

<p align="center"><a href="docs/images/settings-window.png"><img src="docs/images/settings-window.png" width="900" alt="The WallAndLock window: how often pictures change, video settings, and one row per screen with its desktop and lock screen choice, each with an On tick"></a><br><sub>The main window: one row per screen, for its desktop and its lock screen.</sub></p>

<table>
<tr>
<td align="center" width="50%"><a href="docs/images/folder-list-window.png"><img src="docs/images/folder-list-window.png" alt="The folder list of a lock screen, with two folders on this PC, Add folder and Add online pictures buttons"></a><br><sub>Folders for one screen: on this PC, a USB drive or OneDrive.</sub></td>
<td align="center" width="50%"><a href="docs/images/online-window.png"><img src="docs/images/online-window.png" alt="The Add online pictures window with a source and a topic to choose"></a><br><sub>Free online pictures: pick a source and a topic.</sub></td>
</tr>
<tr>
<td align="center"><a href="docs/images/tray-menu.png"><img src="docs/images/tray-menu.png" alt="The menu of the icon by the clock: next picture, pause, preview the lock screen, pictures now, hidden pictures, open, hide this icon, close"></a><br><sub>The icon by the clock: next picture, pause, preview.</sub></td>
<td align="center"><a href="docs/images/setup-install-location.png"><img src="docs/images/setup-install-location.png" alt="The setup window where you choose the install folder"></a><br><sub>Setup: you choose where it is installed.</sub></td>
</tr>
</table>

<a name="install"></a>

## ⬇️ Install

### Setup (the easiest)

1. Download **WallAndLockSetup.exe** from the [latest release](https://github.com/ProNet-GH/WallAndLock/releases/latest).
2. Open it. Windows may say *"Windows protected your PC"*, because this free program has no paid signature. You can
   compare the file with the SHA-256 code on the release page first, then choose **More info → Run anyway**.
3. Follow the steps. You can keep `C:\Program Files\WallAndLock` or choose another folder. Setup shows which picture and video types work, and offers free open-source add-ons for the rest.
4. Then follow the [quick start](#quick-start).

To update, open a newer setup; your settings are kept. The same file can also repair, move or remove WallAndLock.

### PowerShell

Downloads the newest setup, checks that the file is complete and unchanged, and opens it:

```powershell
$a = (Invoke-RestMethod https://api.github.com/repos/ProNet-GH/WallAndLock/releases/latest).assets | Where-Object name -eq 'WallAndLockSetup.exe'
$f = "$env:TEMP\WallAndLockSetup.exe"
Invoke-WebRequest $a.browser_download_url -OutFile $f -UseBasicParsing
if ("sha256:$((Get-FileHash $f).Hash)" -eq $a.digest) { Start-Process $f } else { 'The file is not complete. Please try again.' }
```

### Without questions

For IT people and scripts, in a terminal opened as administrator. Installs or updates without a window or add-ons; exit code 0 means it worked:

```powershell
Start-Process .\WallAndLockSetup.exe -ArgumentList /quiet -Wait
```

Add `/dir=D:\Programs` to install it in `D:\Programs\WallAndLock` (exit code 2: that folder can't be used).

You can also [build it yourself](#build-and-publish) from the source.

<a name="quick-start"></a>

## 🚀 Quick start

1. Install WallAndLock (see above) and open it from the Start menu.
2. Each screen has one row. Click its **desktop** or **lock screen** folder button and add folders, from this PC, a USB drive or OneDrive.
3. Make sure the **On** tick of that desktop or lock screen is set.
4. Click **Save & Apply**. Press <kbd>Windows</kbd> + <kbd>L</kbd> to see the lock screen on every screen.

<p align="right"><a href="#top">Back to top ↑</a></p>

<a name="how-it-works"></a>

## 🧩 How it works

<img alt="How it works: the settings window and online sources, if you add them, tell WallAndLock in the background what to show. It sets the main picture of the Windows lock screen, gives each desktop a new picture every few minutes, and copies the next pictures and videos to a work folder. From there the desktop video player shows videos on the desktops. When you lock the PC, the lock screen viewer shows pictures and videos on every screen." src="docs/images/how-it-works.svg">

Windows has no setting for pictures on the other screens, so the viewer opens its own window on each screen above the
lock screen. It never takes the keyboard and closes the moment you unlock. The lock itself is not touched: Windows
still asks for your PIN or password.

<details>
<summary><b>Where everything is on your PC</b></summary>

| What | Where |
|---|---|
| Program | `C:\Program Files\WallAndLock`, or the folder you chose in Setup |
| Settings | `%LOCALAPPDATA%\WallAndLock\settings.json` (each Windows account has its own) |
| Logs, lists, prepared pictures and videos | `%LOCALAPPDATA%\WallAndLock` |
| Scheduled tasks | `WallAndLock` (background process, as you) and `WallAndLockViewer` (starts the viewer when the PC locks) |
| Uninstall | Settings → Apps → Installed apps, or the shortcut in the program folder; it asks whether to keep the settings |

</details>

<a name="settings"></a>

## ⚙️ Settings

Open **WallAndLock** from the Start menu. The main window has these settings:

| Setting | What it does |
|---|---|
| Change pictures every … minutes | How long a picture stays |
| Also change when I unlock | A new picture each time you come back |
| Keep my pictures | Checks every 10 seconds and undoes changes by other programs |
| Hide the clock on the main screen | Covers Windows' clock and date. A key or a click shows the PIN box; needed for videos on the main screen |
| Pause videos on battery | The lock screen shows pictures instead of videos while the PC is not plugged in. Desktop videos always pause then |
| Black screens at night | From and to when all screens turn black, on the desktop and the lock screen. Videos close and nothing changes by itself until the morning |
| Icon by the clock | The small WallAndLock icon next to Windows' clock |
| Videos … % of the time | How often a video plays when a folder holds both, on the desktop and the lock screen. 0 = pictures only, 100 = videos only |
| Largest video | Bigger videos are skipped, because each one is copied to the PC first |
| Keep ready | How many videos are prepared for each desktop and each lock screen |
| The table | One row per screen: what its desktop and its lock screen show, and from which folders or online sources |

<details>
<summary><b>Adding online pictures</b></summary>

Click the folder button of a screen, then **Add online pictures…**, and pick a source and a topic. WallAndLock tries it first and only adds it when it works.

<p align="center"><img src="docs/images/online-window.png" width="566" alt="The Add online pictures window with a source and a topic to choose"></p>

</details>

<p align="right"><a href="#top">Back to top ↑</a></p>

<a name="privacy-and-security"></a>

## 🔒 Privacy and security

- **No account, no statistics, no update check.** As long as you only use your own folders, WallAndLock makes no internet
  connection itself. OneDrive downloads your files as it always does.
- **Online pictures are off until you add a source.** WallAndLock then asks that website for pictures. The website sees
  your internet address and the topic or link you chose, like when you open it in a browser, and the name and version of
  this program. Nothing about you, your PC or your files is sent.
- Setup goes online only for add-ons you tick, through Windows' own *winget*.
- Your settings and logs stay on your PC. The logs hold file names, so look through a log before you share it.
- While the clock is hidden, WallAndLock notices *that* a key was pressed, never *which* one. Your PIN or password goes
  straight to Windows.

- **Check a download:** each release page shows the SHA-256 code of the setup. The PowerShell way above compares it for you.

More in [SECURITY.md](SECURITY.md).

<a name="requirements"></a>

## 💻 Requirements

- Windows 11 or Windows 10 (version 1903 or newer), 64-bit. Nothing else has to be installed.
- Optional, offered by Setup: **VLC** for all video types, **WIC for HEIC** for iPhone photos.

| Type | Works with |
|---|---|
| .jpg .png .bmp | Windows alone |
| .mp4 .wmv and other common videos | Windows alone, as far as Windows can play them |
| All video types, also iPhone .mov | VLC |
| .heic .heif | WIC for HEIC |
| .webp .avif | If a WIC add-on for them is installed |

**Tested on** Windows 11 (24H2), 64-bit, on a laptop with more than one screen. Other set-ups should work but were not
tried; please [report a problem](https://github.com/ProNet-GH/WallAndLock/issues) if yours does not.

<details>
<summary><b>Known limits</b></summary>

- Each Windows account on the PC has its own WallAndLock settings.
- It shows on the PC's own screens, not in a Remote Desktop session.
- Screens may stay on longer while the PC is locked: your normal screen-off time is used instead of Windows' one minute.
  Windows' time is put back when you turn the option off or remove the program.
- If your company manages the lock screen, its rules win.
- In a language WallAndLock does not have yet, it is in English. Yes and No in small question boxes follow Windows.

</details>

<p align="right"><a href="#top">Back to top ↑</a></p>

<a name="questions"></a>

## ❓ Questions

<details>
<summary><b>Can Windows 11 play a video on the lock screen?</b></summary>

Not by itself. WallAndLock does it by showing the video in its own
window above the lock screen.

</details>

<details>
<summary><b>Why is my second monitor black when the PC is locked?</b></summary>

Windows shows its lock screen on the main screen only.
Choose *Rotate*, *Fixed picture* or *Same as main screen* for that screen and click Save & Apply.

</details>

<details>
<summary><b>Is my PC still locked?</b></summary>

Yes. Press a key or click, and Windows asks for your PIN or password as always.

</details>

<details>
<summary><b>Why does it ask for administrator permission?</b></summary>

Once for the installation, and once when you turn pictures on other
screens or the hidden clock on or off, because that needs a scheduled task.

</details>

<details>
<summary><b>A video is skipped. Why?</b></summary>

It is larger than *Largest video*, or the player cannot play it. With VLC, nearly all play.

</details>

<details>
<summary><b>Who owns the online pictures?</b></summary>

Their makers, or nobody. NASA's own pictures are not copyrighted, The Met's are in the
public domain, and those from Wikimedia Commons have a free license that asks to name the maker. The icon by the clock
shows maker and license under *Pictures now*. That covers your own screens; check the license before you share a picture.
With your own link, please only use pictures you are allowed to use.

</details>

<details>
<summary><b>Can an online picture be bad for my PC?</b></summary>

The program only accepts real .jpg and .png pictures, over a secure
connection, and never keeps the downloaded file: it saves a new picture made from it. No program can promise zero risk.

</details>

<details>
<summary><b>Why is there no Unsplash, Pexels, Reddit or Bing?</b></summary>

Unsplash and Pexels do not allow wallpaper programs, and with the
others it is not clear that the pictures may be used.

</details>

<details>
<summary><b>Do I need OneDrive?</b></summary>

No. Any folder works: on this PC, on a USB drive, or in OneDrive. WallAndLock sees by itself which kind it is. Only for OneDrive folders does it download the next picture and set it back to online-only afterwards.

</details>

<details>
<summary><b>How do I remove it?</b></summary>

Settings → Apps → Installed apps → WallAndLock. It asks whether to keep your settings and data or to remove them as well; kept settings are used when you install WallAndLock again. Your own pictures and videos are not touched, and other Windows accounts on the PC keep their settings.

Without a window: `WallAndLock.exe --uninstall --quiet` keeps the settings, and with `--removedata` added they are removed too.

</details>


<p align="right"><a href="#top">Back to top ↑</a></p>

<a name="feedback"></a><a name="problems-and-wishes"></a>

## 💬 Feedback

Something does not work, or you miss a feature, an option or a setting? Use the forms, they take a minute:

- [**Report a problem**](https://github.com/ProNet-GH/WallAndLock/issues/new?template=bug.yml)
- [**Ask for something new**](https://github.com/ProNet-GH/WallAndLock/issues/new?template=idea.yml) (a new feature, a new option, or a change to a setting)

Issues are public, so leave out private names. Security problems: please report them [privately](https://github.com/ProNet-GH/WallAndLock/security/advisories/new).

<a name="project-layout"></a>

## 🗂️ Project layout

| Path | What is in it |
|---|---|
| [`src/WallAndLock`](src/WallAndLock) | The program |
| [`src/Setup`](src/Setup) | The installer |
| [`src/Shared`](src/Shared) | Used by both: the version number, finding VLC, checking who may change a folder |
| [`docs/images`](docs/images) | Pictures for this page |
| [`.github`](.github) | The feedback forms, and the job that counts the downloads |
| [`build.bat`](build.bat) | Builds everything |
| [`CHANGELOG.md`](CHANGELOG.md) | What changed in each version |
| [`CONTRIBUTING.md`](CONTRIBUTING.md) | What each source file does, how to report bugs and send changes |
| [`SECURITY.md`](SECURITY.md) | What the program may do on your PC, and how to report a security problem |

<p align="right"><a href="#top">Back to top ↑</a></p>

<a name="build-and-publish"></a><a name="from-source"></a>

## 🛠️ Build and publish

Windows already has the compiler that is needed, and nothing is downloaded:

```bat
git clone https://github.com/ProNet-GH/WallAndLock.git
cd WallAndLock
build.bat
```

The result is `dist\WallAndLockSetup.exe`.

Finished versions are on the [releases page](https://github.com/ProNet-GH/WallAndLock/releases), each with what changed. The newest one has the setup, its SHA-256 code and the source code.
To send a change, read [CONTRIBUTING.md](CONTRIBUTING.md) first.

<a name="changelog"></a>

## 📝 Changelog

What changed in each version is in the [changelog](CHANGELOG.md).

<a name="license"></a>

## 📄 License

[GPL-3.0](LICENSE). You may use, change and share it; shared changes must stay open source too.
VLC (VideoLAN) and WIC for HEIC are separate programs with their own licenses and are not part of this download.
Windows and OneDrive are trademarks of Microsoft. This project is not connected to
Microsoft, VideoLAN, NASA, the Wikimedia Foundation or The Metropolitan Museum of Art.

---

<p align="center"><sub>Made by <a href="https://github.com/ProNet-GH">ProNet</a> &middot; <a href="#top">Back to top</a></sub></p>
