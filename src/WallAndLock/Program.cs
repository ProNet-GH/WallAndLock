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

    // The program was called Wallflow until version 1.11.1 (LockScreenRotator before that): its work files move over
    // once, after Setup has removed the old program. Our old script marks a folder as ours and goes last.
    static void MoveOldFolder()
    {
        if (OldProgram.Installed) return;
        string la = Path.GetDirectoryName(Dir);
        foreach (string name in new[] { "Wallflow", "LockScreenRotator" })
            try { MoveFolder(Path.Combine(la, name), Dir); }
            catch { }   // something is still in use: tried again at the next start
    }

    public static void MoveFolder(string old, string now)
    {
        string mark = Path.Combine(old, "Rotate-LockScreen.ps1");
        if (!File.Exists(mark)) return;
        Directory.CreateDirectory(now);
        foreach (string f in Directory.GetFiles(old))
        {
            if (string.Equals(f, mark, StringComparison.OrdinalIgnoreCase)) continue;
            string to = Path.Combine(now, Path.GetFileName(f));
            if (File.Exists(to)) File.Delete(f); else File.Move(f, to);
        }
        // The note of which picture each desktop shows names the old folder.
        string state = Path.Combine(now, "desktop-state.txt");
        if (File.Exists(state))
            File.WriteAllText(state, File.ReadAllText(state, Encoding.UTF8).Replace(old + "\\", now + "\\"), new UTF8Encoding(true));
        File.Delete(mark);
        if (Directory.GetFileSystemEntries(old).Length == 0) Directory.Delete(old);
    }

    // Settings live as settings.json inside the install folder; everything else (logs, caches,
    // temp pictures) stays in the per-user folder above.
    public static string Cfg { get { return Path.Combine(LockView.InstallDir, "settings.json"); } }
    public static string Ps1 { get { return Path.Combine(Dir, "Rotate-LockScreen.ps1"); } }
    public static string Log { get { return Path.Combine(Dir, "last-run.log"); } }
    public static string Version { get { System.Version v = typeof(Program).Assembly.GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; } }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--watch") { MoveOldFolder(); Guard.Run(); return 0; }
        if (args.Length > 0 && args[0] == "--lockhost") return LockView.Host();
        if (args.Length > 0 && args[0] == "--lockview") { LockView.View(Dir); return 0; }
        // 5 seconds of the lock screen's look, from the window or the icon by the clock.
        if (args.Length > 0 && args[0] == "--preview") { LockView.Preview(Dir); return 0; }
        // Run by Setup as the signed-in user after it replaced Wallflow: takes over its work files and background task.
        if (args.Length > 0 && args[0] == "--refresh")
        {
            MoveOldFolder();
            Directory.CreateDirectory(Dir);
            return BackgroundTask.Update(Config.Load(Cfg)) == null ? 0 : 1;
        }
        // Run by WallAndLockSetup.exe (already elevated) right after it copies the program in.
        if (args.Length > 0 && args[0] == "--postinstall") return LockView.PostInstall();
        // Run elevated by the app when the "other screens while locked" option is turned on or off.
        if (args.Length > 1 && args[0] == "--locktask") return LockView.LockTask(args[1] == "on");
        if (args.Length > 0 && args[0] == "--uninstall")
        {
            bool quiet = Array.IndexOf(args, "--quiet") > 0;
            int keepPid = 0;
            if (args.Length > 1) int.TryParse(args[args.Length - 1], out keepPid);
            // "--ask": started from the "Uninstall WallAndLock" shortcut in the install folder, so confirm first.
            // (Settings > Apps asks on its own.)
            if (Array.IndexOf(args, "--ask") > 0 &&
                MessageBox.Show("Remove WallAndLock completely?\n\nThis stops WallAndLock and removes it from " + LockView.InstallDir +
                    ", the Start menu and Installed apps. Your pictures are not touched.", "Uninstall WallAndLock",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 0;
            // Settings > Apps and the shortcut run this as a normal user; removing Program Files needs administrator rights.
            if (!LockView.IsAdmin())
            {
                bool ok = LockView.RunElevated("--uninstall" + (quiet ? " --quiet" : "") + (keepPid > 0 ? " " + keepPid : ""));
                if (ok) CleanUserFiles();
                return ok ? 0 : 1;
            }
            int rc = LockView.Uninstall(quiet, keepPid);
            CleanUserFiles();
            return rc;
        }
        if (args.Length > 0 && args[0] == "--rotate")
        {
            int rc = 0;
            if (!LockIsFixed()) rc = Rotate();
            Desktop.Apply(false);
            return rc;
        }
        MoveOldFolder();
        Application.EnableVisualStyles();
        Application.Run(new MainForm());
        return 0;
    }

    // Removes this user's WallAndLock work files (logs, picture copies, caches) when WallAndLock is uninstalled.
    public static void CleanUserFiles()
    {
        foreach (string pattern in new[] { "wall_*", "lockview*", "video*", "Rotate-LockScreen.ps1", "last-run.log", "lastrun.txt", "lastlock.txt",
                                           "history.txt", "ratios.txt", "desktop.log", "desktop-state.txt", "change-now.txt", "task.xml",
                                           "hidden.txt", "paused.txt", "shown_*", "online.log", "preview.tmp" })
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
            const string q = "OneDrive is closed, so WallAndLock can't get your pictures and videos from it.\n\nStart OneDrive now?";
            DialogResult a = owner != null
                ? MessageBox.Show(owner, q, "WallAndLock", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
                : MessageBox.Show(q, "WallAndLock", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1, MessageBoxOptions.DefaultDesktopOnly);
            if (a != DialogResult.Yes) { oneDriveDeclined = true; return false; }
            string exe = OneDriveExe();
            if (exe == null)
            {
                MessageBox.Show("OneDrive was not found on this PC. Start it from the Start menu.", "WallAndLock", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
