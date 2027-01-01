# Changelog

Newest first. Versions are numbered major.minor.patch: big changes, new features, fixes.

## 2.12.1 – 2027-01-01

### Fixed
- When Setup moves WallAndLock to another folder, only WallAndLock's own files in the old folder are deleted. Files of yours in it stay, and Setup says so

### Security
- Setup loads Windows' own parts only from the Windows folder. Before, a harmful file with the right name beside the setup file, for example in Downloads, would have been started as administrator
- The last step of uninstalling no longer uses PowerShell commands, which Windows looks for in your Documents folder first. Before, another program in your account could have put its own there and have it started as administrator

## 2.12.0 – 2026-12-29

### Added
- Black screens at night: choose from when to when. Desktops and lock screens turn black, videos close and nothing changes by itself, not even when you unlock. In the morning the pictures and videos come back. "Change now" and "Next picture" still show a picture at night
- A screen that is switched off keeps its picture: nothing is changed or downloaded for it, and its video waits. When it is on again, it changes together with the others at the next change. This works by itself; a screen that does not tell whether it is on, like that of most laptops, counts as on

### Fixed
- With the **On** tick of the main screen's lock screen off, a change could still put one of your own pictures there instead of Windows' own

## 2.11.0 – 2026-12-29

### Added
- Uninstalling asks what should happen to your settings and data: keep them (chosen at first) or remove them as well. Kept settings are used when you install WallAndLock again. The last message says what was kept or removed. The same question comes from Installed apps, from the shortcut in the program folder and from "Remove" in Setup
- Uninstalling without a window (`WallAndLock.exe --uninstall --quiet`) keeps the settings; add `--removedata` to remove them

### Changed
- Settings that are damaged or come from a newer version are no longer passed over in silence: the main window says so, starts fresh, and writes over them only when you click Save & Apply

### Security
- Uninstalling deletes only WallAndLock's own files and does not follow links to other folders. Before, everything in the program folder was deleted, also files that someone else had put there

## 2.10.1 – 2026-12-24

### Security
- The part that shows pictures on the lock screen takes values about the PC, such as where "Program Files" is, only from Windows. Before, another program in your account could change them

## 2.10.0 – 2026-12-24

### Added
- Two more languages: Arabic and Persian, with every window, Setup and the menu by the clock mirrored from right to left. That makes 20 besides English

### Changed
- The language menu goes from A to Z by the English names and shows both names, for example "Swedish - Svenska"

### Fixed
- "Close WallAndLock" in the menu by the clock also closes the open WallAndLock window
- After an update that changes the logo, Setup tells Windows to show the new one, so the taskbar does not keep the old picture

## 2.9.1 – 2026-12-23

### Changed
- New logo: a blue padlock with a landscape inside. The program, Setup, the icon by the clock and the GitHub page now all show the same one

## 2.9.0 – 2026-12-23

### Added
- Eight more languages: Russian, Ukrainian, Hindi, Bengali, Thai, Chinese (simplified), Japanese and Korean. That makes 18 besides English

### Changed
- Chinese, Japanese, Korean, Thai, Hindi and Bengali are shown in the font Windows has for them
- The rows in a screen's folder list are a little higher

## 2.8.1 – 2026-12-23

### Fixed
- Better words in all ten added languages: a second look corrected 99 texts that were wrong, unclear or stiff
- Swedish and Italian: the last word of a heading in the table of screens was hidden

## 2.8.0 – 2026-12-23

### Added
- Ten more languages: Swedish, German, French, Spanish, Portuguese (Brazil), Italian, Polish, Turkish, Indonesian and Vietnamese. WallAndLock follows the language of Windows; the menu at the top right of the main window changes it at once. Setup follows Windows too. Folder names, picture titles and log files are not translated
- The Delete key removes the chosen row in a screen's folder list

### Changed
- The main window makes room for longer words, and its table rows are a little higher

## 2.7.1 – 2026-12-23

### Security
- Videos with VLC: VLC's extra scripts and its own settings file, both in your user folder, are no longer used by WallAndLock. A VLC in a folder that other programs can change is not used; Windows' own player plays the videos then
- Setup starts Windows' own winget straight from its protected folder, no longer through a link in your user folder
- Removing WallAndLock deletes your settings and work files with your own rights, no longer as administrator
- Updating from 2.5.2 or older: folders and pictures on other computers or network drives are not taken over; add them again if you had any

## 2.7.0 – 2026-12-23

### Added
- Videos on the desktop: they play behind the icons, on each screen by itself and always without sound. Add a folder with videos to a screen's desktop folders. "Videos … % of the time", "Largest video" and "Keep ready" count for the desktop too
- Desktop videos pause while a window covers that screen, while the laptop runs on battery and while the PC is locked. Until the first video is ready, the desktop stays as it is

### Changed
- When no desktop picture of the right shape is found quickly, one of another shape is shown with its edges cut, instead of nothing

### Fixed
- The desktop picture no longer waits for the lock screen picture
- Choosing a lock screen picture is faster with very big folders

## 2.6.0 – 2026-12-20

### Changed
- Each Windows account now keeps its own settings in its own folder. Your current settings move over by themselves. Own web links for online pictures are not taken over; add them again

### Security
- The lock screen viewer is protected from other programs on the PC
- Online pictures: a web address that can't be checked is skipped, and more kinds of local network addresses are refused

## 2.5.2 – 2026-12-20

### Removed
- Old code that replaced *Wallflow* (this program's former name) and converted settings from versions 1.5 to 1.8. Nothing changes for you; Setup no longer looks for Wallflow

## 2.5.1 – 2026-12-18

### Fixed
- After **Close WallAndLock**, opening WallAndLock starts it again. Save & Apply is only needed when you change something

## 2.5.0 – 2026-12-18

### Added
- The icon's menu has **Hide this icon** and **Close WallAndLock**. Both ask first. Closing stops the picture changes until you sign in again or click Save & Apply

## 2.4.0 – 2026-12-18

First public version. The program was called *Wallflow* before; Setup replaces it and keeps the settings.

### Added
- Two **On** ticks for each screen, one for the desktop and one for the lock screen. Untick one to show Windows' own picture for now; your folders and choices are kept
- Online pictures for desktop and lock screen: NASA, Wikimedia Commons, The Met museum, or your own link. Off until added
- Icon by the clock: next picture, pause, preview, who made a picture, never show it again
- Preview of the lock screen for 5 seconds, without locking the PC
- List of hidden pictures, to show them again
- Videos pause on battery (can be turned off)
- Choose where to install it, and move it later by running Setup again. A folder outside Program Files is locked the same way
- Setup can install without questions (`/quiet`, optionally `/dir=<folder>`)

### Changed
- New name: WallAndLock
- The window is wider, so all texts fit
- The lock screen viewer uses the work folder of whoever is signed in

### Fixed
- Opening an iPhone photo could change the size of the settings window
- The screen-off time from before is put back when pictures on other screens are turned off or the program is removed
- OneDrive pictures set to "Always keep on this device" stay on the device

### Security
- Setup only uses winget when its link leads to Windows' protected app folder
- The lock screen task is prepared in a folder only administrators can change
- Windows' own tools are always started from the Windows folder

## Before 2.4.0 (not published)

- 1.11 – clock cover stays until a key or click, videos kept ready, no waiting on Save & Apply
- 1.10 – VLC as video player, add-ons in Setup, sound slider on the lock screen, update/repair/remove in Setup
- 1.8 and 1.9 – videos on the lock screen
- 1.7 – hide the clock on the main screen
- 1.5 and 1.6 – own folders and lock screen choice for each screen
