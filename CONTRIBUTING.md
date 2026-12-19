# Contributing

Problem reports, wishes (a new feature, option or setting) and changes are welcome.

## Report a problem or ask for something new

Use the [issue forms](https://github.com/ProNet-GH/WallAndLock/issues/new/choose). **Logs hold the names of your files and
folders.** Remove anything private before you post them; issues are public. Security problems: see [SECURITY.md](SECURITY.md).

## Build

Run `build.bat`. It uses a .NET SDK if there is one, otherwise the compiler that comes with Windows, and downloads nothing.
The result is `dist\WallAndLockSetup.exe`.

Keep the code working with the older compiler (C# 5): no `$"..."`, `?.`, `nameof` or expression-bodied members.

## What each source file does

### `src/WallAndLock` – the program

| File | What it does |
|---|---|
| `Program.cs` | Start, the command-line modes, folders, OneDrive helpers |
| `MainForm.cs` | The settings window |
| `FolderListForm.cs`, `FolderPicker.cs` | Choosing the folders of a screen |
| `Config.cs` | All settings; reads and writes `settings.json` |
| `Guard.cs` | The background process: changes pictures on time, keeps them, prepares videos |
| `BackgroundTask.cs` | The scheduled task that starts the background process at sign-in |
| `Desktop.Pictures.cs` | Picks pictures of the right shape and sets them on each desktop |
| `Desktop.Videos.cs` | Finds videos and keeps a few ready |
| `Online.cs` | Online sources: keeps a few pictures of each ready |
| `Online.Sites.cs` | Asks NASA, Wikimedia Commons, The Met or an own link for pictures that are free to use |
| `Online.Download.cs` | Downloads, and the checks every picture has to pass |
| `OnlineForm.cs` | The window that adds an online source |
| `Hidden.cs` | Pictures that are never shown again, and their list |
| `Tray.cs` | The icon by the clock and its menu |
| `Rotate-LockScreen.ps1` | Sets Windows' own lock screen picture |
| `LockView.cs` | Lock screen part: names and places |
| `LockView.Install.cs` | Adds the program to Windows, removes it; the lock screen task |
| `LockView.Host.cs` | Starts the viewer as the signed-in user when the PC locks |
| `LockView.Viewer.cs` | Shows pictures and videos while the PC is locked |
| `LockView.Preview.cs` | The 5-second preview without locking |
| `LockView.Window.cs` | One full-screen window |
| `LockView.Controls.cs` | The sound slider and the "sound is muted" note |
| `LockView.Native.cs` | Windows functions, key and mouse listener |
| `VideoPlayers.cs` | VLC, and Windows' own player |
| `SystemAudio.cs` | The PC's sound level and mute |
| `AssemblyInfo.cs` | Title and description of the program file |

### `src/Setup` and `src/Shared`

| File | What it does |
|---|---|
| `Setup/SetupForm.cs` | The installer: install, update, repair, move, remove, add-ons, `/quiet` |
| `Setup/InstallFolder.cs` | Checks a chosen install folder and locks it like Program Files |
| `Setup/setup.manifest` | Makes Windows ask for administrator permission |
| `Shared/Version.cs` | The version number of both programs |
| `Shared/OldProgram.cs` | Replaces Wallflow, the name of this program until version 1.11.1 |

## Send a change

1. One topic per pull request, with a short text about what changes for the user.
2. New online sources are welcome if the site allows wallpaper programs in its rules and needs no secret key.
3. Try it on a real PC: lock, unlock, and if you can, with a second screen.
4. Add a line to `CHANGELOG.md`.
5. No personal names, paths, pictures or other private data in code, texts or screenshots.

By sending a change you agree that it is published under the [GPL-3.0](LICENSE).
