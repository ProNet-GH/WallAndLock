// WallAndLock - start of the program, folders, OneDrive and helper functions.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Program
{
    // This user's work files: logs, lists, picture copies, ready videos.
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WallAndLock");

    // Each Windows account keeps its own settings.json in its own folder above (since 2.6.0), so no other account of the
    // PC can change them. Up to 2.5.2 they were in the install folder, which every account could change.
    public static string Cfg { get { return Path.Combine(Dir, "settings.json"); } }
    public static string OldCfg { get { return Path.Combine(LockView.InstallDir, "settings.json"); } }

    // The first start after the update: this account takes over the settings from the install folder once.
    static void TakeOverOldSettings()
    {
        try
        {
            if (File.Exists(Cfg) || !File.Exists(OldCfg)) return;
            // Every account could change the old file, so own picture links and folders on other computers are left out:
            // they are added again by hand. (Only opening such a folder would already sign in to that computer.)
            Config c = Config.LoadAll(OldCfg);
            Predicate<FolderCfg> leaveOut = delegate(FolderCfg f) { return Online.Is(f.path) ? !Online.IsBuiltIn(f.path) : !OnThisPC(f.path); };
            c.folders.RemoveAll(leaveOut);
            if (!OnThisPC(c.fixedPicture)) c.fixedPicture = "";
            foreach (ScreenCfg s in c.screens)
            {
                s.folders.RemoveAll(leaveOut); s.lockFolders.RemoveAll(leaveOut);
                if (!OnThisPC(s.fixedPicture)) s.fixedPicture = "";
                if (!OnThisPC(s.lockFixed)) s.lockFixed = "";
            }
            Directory.CreateDirectory(Dir);
            c.Save(Cfg);
        }
        catch { }   // tried again at the next start
    }

    // True for a full path on one of this PC's own drives (C:\...), not on a network drive or another computer.
    static bool OnThisPC(string path)
    {
        try
        {
            return path != null && path.Length > 2 && char.IsLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/') &&
                   new DriveInfo(path.Substring(0, 1)).DriveType != DriveType.Network;
        }
        catch { return false; }
    }

    public static string Ps1 { get { return Path.Combine(Dir, "Rotate-LockScreen.ps1"); } }
    public static string Log { get { return Path.Combine(Dir, "last-run.log"); } }
    public static string Version { get { System.Version v = typeof(Program).Assembly.GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; } }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--lockhost") return LockView.Host();
        Language.Load();
        if (args.Length == 0 || Array.IndexOf(new[] { "--watch", "--preview", "--refresh", "--rotate" }, args[0]) >= 0)
            TakeOverOldSettings();   // the parts that run as the signed-in user (the lock viewer only reads)
        if (args.Length > 0 && args[0] == "--watch") { Guard.Run(); return 0; }
        if (args.Length > 0 && args[0] == "--lockview") { LockView.View(Dir); return 0; }
        if (args.Length > 0 && args[0] == "--deskvideo") return DeskPlayer.Run();   // started by the background process
        // 5 seconds of the lock screen's look, from the window or the icon by the clock.
        if (args.Length > 0 && args[0] == "--preview") { LockView.Preview(Dir); return 0; }
        // Run by Setup as the signed-in user after it moved the install folder: the background task points to the new folder.
        if (args.Length > 0 && args[0] == "--refresh")
        {
            Directory.CreateDirectory(Dir);
            return BackgroundTask.Update(Config.Load(Cfg)) == null ? 0 : 1;
        }
        // Run by WallAndLockSetup.exe (already elevated) right after it copies the program in.
        if (args.Length > 0 && args[0] == "--postinstall") return LockView.PostInstall();
        // Run elevated by the app when the "other screens while locked" option is turned on or off.
        if (args.Length > 1 && args[0] == "--locktask") return LockView.LockTask(args[1] == "on");
        // Started by the uninstaller with the signed-in user's own rights.
        if (args.Length > 0 && args[0] == "--cleanfiles") { CleanUserFiles(); return 0; }
        if (args.Length > 0 && args[0] == "--uninstall")
        {
            bool quiet = Array.IndexOf(args, "--quiet") > 0;
            int keepPid = 0;
            if (args.Length > 1) int.TryParse(args[args.Length - 1], out keepPid);
            // "--ask": started from the "Uninstall WallAndLock" shortcut in the install folder, so confirm first.
            // (Settings > Apps asks on its own.)
            if (Array.IndexOf(args, "--ask") > 0 &&
                Notice.Show(null, Texts.Get("remove.ask", LockView.InstallDir), Texts.Get("remove.title"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 0;
            // Settings > Apps and the shortcut run this as a normal user; removing Program Files needs administrator rights.
            if (!LockView.IsAdmin())
            {
                bool ok = LockView.RunElevated("--uninstall" + (quiet ? " --quiet" : "") + (keepPid > 0 ? " " + keepPid : ""));
                if (ok) CleanUserFiles();
                return ok ? 0 : 1;
            }
            return LockView.Uninstall(quiet, keepPid);
        }
        if (args.Length > 0 && args[0] == "--rotate")
        {
            Desktop.Apply(false);   // the desktop first: it is quicker
            return LockIsFixed() ? 0 : Rotate();
        }
        Application.EnableVisualStyles();
        Application.Run(new MainForm());
        return 0;
    }

    // Removes this user's WallAndLock work files (settings, logs, picture copies, caches) when WallAndLock is uninstalled.
    // Never as administrator: a program of the user could turn the folder into a link to somewhere else.
    public static void CleanUserFiles()
    {
        foreach (string pattern in new[] { "wall_*", "lockview*", "video*", "Rotate-LockScreen.ps1", "last-run.log", "lastrun.txt", "lastlock.txt",
                                           "history.txt", "ratios.txt", "desktop.log", "deskvideo.log", "desktop-state.txt", "change-now.txt", "task.xml",
                                           "hidden.txt", "paused.txt", "shown_*", "online.log", "preview.tmp", "settings.json", Language.FileName })
            try { foreach (string f in Directory.GetFiles(Dir, pattern)) File.Delete(f); } catch { }
        Online.RemoveAll();
        try { if (Directory.Exists(Dir) && Directory.GetFileSystemEntries(Dir).Length == 0) Directory.Delete(Dir); } catch { }
    }

    public static bool LockIsFixed()
    {
        string m = Config.Load(Cfg).mode;
        return m == "fixed" || m == "default";
    }

    public static void WriteScript()
    {
        Directory.CreateDirectory(Dir);
        using (Stream s = typeof(Program).Assembly.GetManifestResourceStream("Rotate.ps1"))
        using (FileStream f = File.Create(Ps1)) s.CopyTo(f);
    }

    // Runs the rotation script with no window at all.
    public static int Rotate() { return Rotate(false); }

    public static string LastRunFile { get { return Path.Combine(Dir, "lastrun.txt"); } }
    public static void MarkRun() { try { File.WriteAllText(LastRunFile, DateTime.UtcNow.ToString("o")); } catch { } }

    public static bool UnderOneDrive(string p)
    {
        if (string.IsNullOrEmpty(p)) return false;
        foreach (string v in new[] { "OneDrive", "OneDriveCommercial", "OneDriveConsumer" })
        {
            string od = Environment.GetEnvironmentVariable(v);
            if (!string.IsNullOrEmpty(od) && p.StartsWith(od.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    // Pictures in OneDrive can only be downloaded while OneDrive runs. When it is closed, ask once whether to start it.
    // After "No", WallAndLock does not ask again until OneDrive has run again (so the question does not come every minute).
    static bool oneDriveDeclined;

    public static bool UsesOneDrive(Config c)
    {
        var paths = new List<string> { c.fixedPicture };
        foreach (FolderCfg f in c.folders) paths.Add(f.path);
        foreach (ScreenCfg s in c.screens)
        {
            paths.Add(s.fixedPicture); paths.Add(s.lockFixed);
            foreach (FolderCfg f in s.folders) paths.Add(f.path);
            foreach (FolderCfg f in s.lockFolders) paths.Add(f.path);
        }
        foreach (string p in paths) if (UnderOneDrive(p)) return true;
        return false;
    }

    public static bool OneDriveRunning() { return Process.GetProcessesByName("OneDrive").Length > 0; }

    // True when the pictures can be reached (OneDrive is running, has just been started, or is not used).
    public static bool OneDriveReady(Config c, IWin32Window owner)
    {
        try
        {
            if (!UsesOneDrive(c)) return true;
            if (OneDriveRunning()) { oneDriveDeclined = false; return true; }
            if (oneDriveDeclined) return false;
            string q = Texts.Get("ask.startOneDrive");
            DialogResult a = owner != null
                ? Notice.Show(owner, q, "WallAndLock", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
                : Notice.Show(null, q, "WallAndLock", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1, MessageBoxOptions.DefaultDesktopOnly);
            if (a != DialogResult.Yes) { oneDriveDeclined = true; return false; }
            string exe = OneDriveExe();
            if (exe == null)
            {
                Notice.Show(null, Texts.Get("ask.noOneDrive"), "WallAndLock", MessageBoxButtons.OK, MessageBoxIcon.Information);
                oneDriveDeclined = true;
                return false;
            }
            Process.Start(new ProcessStartInfo(exe, "/background") { UseShellExecute = false });
            // Give OneDrive time to start before pictures are downloaded.
            for (int i = 0; i < 30 && !OneDriveRunning(); i++) Thread.Sleep(1000);
            Thread.Sleep(10000);
            return OneDriveRunning();
        }
        catch { return true; }   // the check itself failed: just try as before
    }

    static string OneDriveExe()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\OneDrive"))
            {
                string p = k == null ? null : k.GetValue("OneDriveTrigger") as string;
                if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
            }
        }
        catch { }
        foreach (string p in new[] {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\OneDrive\OneDrive.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft OneDrive\OneDrive.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft OneDrive\OneDrive.exe") })
            if (File.Exists(p)) return p;
        return null;
    }

    public static void Dehydrate(string p)
    {
        string o;
        try { if (File.Exists(p)) RunWindows("attrib.exe", "+U -P \"" + p + "\"", out o); } catch { }
    }

    public static void StopOthers() { StopOthers(0); }

    // Stops the other WallAndLock processes (background task, lock screen viewer), not this one or keepPid.
    public static void StopOthers(int keepPid)
    {
        int me = Process.GetCurrentProcess().Id;
        foreach (Process p in Process.GetProcessesByName("WallAndLock"))
            try
            {
                if (p.Id != me && p.Id != keepPid && string.Equals(p.MainModule.FileName, LockView.InstalledExe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(3000); }
            }
            catch { }
    }

    public static int Rotate(bool reapply)
    {
        try
        {
            WriteScript();   // always the one that belongs to this version
            var psi = new ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + Ps1 + "\" -Config \"" + Cfg + "\"" + (reapply ? " -Reapply" : ""));
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = Process.Start(psi))
            {
                if (!p.WaitForExit(5 * 60 * 1000)) { try { p.Kill(); } catch { } return 1; }
                return p.ExitCode;
            }
        }
        catch { return 1; }
    }

    // Runs one of Windows' own tools from the Windows folder, never a program of the same name from somewhere else.
    public static int RunWindows(string tool, string args, out string output)
    {
        return RunHidden(Path.Combine(Environment.SystemDirectory, tool), args, out output);
    }

    static int RunHidden(string file, string args, out string output)
    {
        var psi = new ProcessStartInfo(file, args);
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        using (Process p = Process.Start(psi))
        {
            output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode;
        }
    }
}
