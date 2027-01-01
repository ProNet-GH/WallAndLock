# Security

## Report a problem

Please do **not** open a public issue for a security problem. Use
[**Report a vulnerability**](https://github.com/ProNet-GH/WallAndLock/security/advisories/new) instead; only the
maintainer sees it. Say which version you use, what happens, and how to repeat it. Only the latest version gets fixes.

## What the program may do on your PC

| Part | Runs as | Why |
|---|---|---|
| Setup | Administrator, after you agree | Copies the program to Program Files (or the folder you choose) and adds it to Windows |
| Settings window and background process | You, without extra rights | Changes pictures, prepares videos, gets online pictures if you added a source |
| `--deskvideo` | You, without extra rights | Plays videos behind the desktop icons; started by the background process |
| `--lockhost` (task `WallAndLockViewer`) | SYSTEM, for a moment, when the PC locks | Starts the viewer and ends |
| Lock screen viewer | You, with "UI access" | Windows only draws windows with this right above the lock screen |
| `--locktask` | Administrator, after you agree | Adds or removes the task above |

- The lock is never changed or bypassed. Windows asks for the PIN or password on its own protected screen, which this
  program cannot see.
- To hide the clock cover in time, the viewer notes **that** a key or mouse button was pressed and when, never which key.
- The program folder can only be changed by an administrator. Since 2.6.0 each Windows account keeps its own `settings.json`
  in its own `%LOCALAPPDATA%\WallAndLock` folder, so no other account can change them.
- The lock screen viewer has Windows' "UI access" right so it can draw above the lock screen. It runs one level higher than
  your other programs and starts with a short, fixed set of environment values (everything about the PC comes from Windows,
  not from your account), so no other program can take it over. It has no administrator rights. It still reads your
  settings and pictures, so it opens only pictures and videos, never programs or scripts.
- Videos are played by VLC when it is installed, also on the lock screen. WallAndLock uses it only from a folder that only
  administrators can change, and without VLC's scripts and settings from your user folder. A video that attacks a mistake
  inside VLC itself remains possible (without administrator rights), so keep VLC up to date. Without VLC, Windows' own
  player is used.
- When you update from 2.5.2 or older, your account takes over the old shared settings once, without any own web links
  for online pictures and without folders or pictures on other computers and network drives (any account could have changed
  that file). Add your own again if you had any.
- Online pictures come only from public internet addresses; a name that can't be looked up is skipped.
- The SYSTEM part reads no settings and no files of a user.
- Setup installs add-ons only through Windows' own winget, started straight from Windows' protected app folder.
- Uninstalling removes the program as administrator, but your settings and work files with your own rights. It deletes only
  WallAndLock's own files and follows no links to other folders. The same goes for the old folder when Setup moves the program.
- Setup loads Windows' own parts (.dll files) only from the Windows folder, never from the folder the setup file is in.
- Tools of Windows are always started from the Windows folder.

## Data

No statistics, no account, no update check. Without an online source the program makes no internet connection. Work files are in `%LOCALAPPDATA%\WallAndLock`: copies of the
pictures and videos shown next, and logs with file names. Uninstalling always deletes these. Your settings, picture links,
hidden pictures and the lists of pictures already shown stay if you choose to keep them, and are deleted if you do not.

## Install folder

The lock screen part runs `WallAndLock.exe` from the install folder with full rights, so only administrators may change
that folder. Program Files is protected by Windows. Any other folder Setup checks first: the folder and every folder above
it must not be changeable by programs without administrator rights (otherwise one could be renamed and a different
program put in its place). Network drives, USB sticks and drives without NTFS are refused. Setup gives the new folders
the same rights as Program Files before the program is copied in.

## Online pictures

Only used after you add a source to a screen. The part that downloads runs as you, never as administrator or SYSTEM.

- Only `https` links, also after a redirect, and only to public internet addresses, never to devices in your own network
- Limits for size (40 MB), time, and number of pixels; no cookies, no sign-in
- The file type is taken from the content, not from the name. Only JPG and PNG are opened, with Windows' own readers
- The downloaded file is never saved: a new JPG is made from the picture, without hidden data such as a place
- Feeds (RSS) are read without loading anything they refer to
- Sites used: `images-api.nasa.gov`, `images-assets.nasa.gov`, `commons.wikimedia.org`, `upload.wikimedia.org`,
  `collectionapi.metmuseum.org`, `images.metmuseum.org`, and the link you add yourself

The setup file is not digitally signed. The SHA-256 code of each setup is on its release page:

```powershell
Get-FileHash .\WallAndLockSetup.exe
```
