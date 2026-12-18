# Changelog

Newest first. Versions are numbered major.minor.patch: big changes, new features, fixes.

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
