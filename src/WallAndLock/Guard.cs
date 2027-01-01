// WallAndLock - the background process: changes pictures on time and keeps videos ready.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// The one background process (task "WallAndLock", started at sign-in). It:
//  - changes the pictures every N minutes and when you unlock (if set),
//  - keeps videos ready, and starts the player for videos on the desktops,
//  - gets pictures from online sources, when one was added,
//  - makes the screens black at night (if set),
//  - shows the icon by the clock,
//  - every 10 seconds puts your pictures back if something else changed them (Keep my pictures).
static class Guard
{
    static volatile bool unlocked;

    public static void Run()
    {
        bool created;
        var mx = new Mutex(true, "Local\\WallAndLockGuard", out created);
        if (!created) return;    // already running
        ProtectInstallFolder();
        SystemEvents.SessionSwitch += delegate(object s, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionUnlock) unlocked = true;
        };
        var worker = new Thread(Loop);
        worker.IsBackground = true;
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        // Videos are downloaded on their own thread, so they never hold up picture changes or Save & Apply.
        var videos = new Thread(VideoLoop);
        videos.IsBackground = true;
        videos.Priority = ThreadPriority.BelowNormal;
        videos.Start();
        // Videos on the desktops play in a process of their own; this thread starts it when one is ready.
        var desk = new Thread(delegate() { DeskPlayer.KeepRunning(delegate { return cfg; }); });
        desk.IsBackground = true;
        desk.Start();
        // Online sources too; this thread sleeps unless one was added.
        var online = new Thread(OnlineLoop);
        online.IsBackground = true;
        online.Priority = ThreadPriority.BelowNormal;
        online.Start();
        Tray.Start(delegate { return cfg; });
        Application.Run(new ApplicationContext());   // invisible message loop (needed for unlock events)
        GC.KeepAlive(mx);
    }

    static volatile Config cfg;
    static DateTime cfgTime;
    static readonly AutoResetEvent videoNow = new AutoResetEvent(true);

    // Every 20 seconds (or at once after Save & Apply): tops up each screen's ready videos.
    static void VideoLoop()
    {
        while (true)
        {
            videoNow.WaitOne(20000);
            try { Desktop.TopUpVideos(); } catch { }
        }
    }

    static readonly AutoResetEvent onlineNow = new AutoResetEvent(true);

    static void OnlineLoop()
    {
        while (true)
        {
            onlineNow.WaitOne(60000);
            try { if (File.Exists(Program.Cfg) && Online.TopUp(Config.Load(Program.Cfg))) RequestChange(NewOnline); } catch { }
        }
    }

    // A change that is asked for: by hand (Change now, Next picture), after Save & Apply, or because the first pictures of an
    // online source are there. The window and the icon write it in this file.
    public const string ByHand = "hand", Saved = "saved", NewOnline = "online";
    public static void RequestChange(string why) { File.WriteAllText(ChangeRequestFile, why); }
    public static string ChangeRequestFile { get { return Path.Combine(Program.Dir, "change-now.txt"); } }

    public static bool Running()
    {
        try { using (Mutex.OpenExisting("Local\\WallAndLockGuard")) return true; }
        catch { return false; }
    }

    // The lock screen picture is changed on its own thread, so a slow one never holds up the desktops.
    static volatile bool lockBusy, lockAgain, lockChanged;

    static void ChangeLock()
    {
        if (lockBusy) { lockAgain = true; return; }   // still busy with the last change: once more after it
        lockBusy = true;
        var t = new Thread(delegate()
        {
            try { do { lockAgain = false; Program.Rotate(); } while (lockAgain); }
            catch { }
            lockChanged = true; lockBusy = false;
        });
        t.IsBackground = true;
        t.Start();
    }

    // What was asked for since the last look, "" = nothing.
    static string TakeRequest()
    {
        if (!File.Exists(ChangeRequestFile)) return "";
        try { string why = File.ReadAllText(ChangeRequestFile).Trim(); File.Delete(ChangeRequestFile); return why; }
        catch { return ""; }   // still being written: a second later
    }

    // Changes everything at once, or (online) only what changes by itself.
    static void ChangeNow(bool online)
    {
        Program.MarkRun();
        onlineNow.Set();
        videoNow.Set();   // settings may have new video folders
        if (online) ScreenPower.Ask();
        if (!online || Desktop.MainLockInSight(cfg)) ChangeLock();
        Desktop.Apply(!online, false);
        DeskPlayer.Next(true);
    }

    // Makes the screens black when the night begins and brings the pictures back when it is over. True = it did that now.
    static bool NightChange(bool night, string why)
    {
        string mark = NightTime.Mark;
        if (night && (mark.Length == 0 || why == Saved || NightTime.MarkIsOld(cfg)))
        {
            NightTime.Mark = NightTime.Dark;
            Desktop.ShowBlack();
            ChangeLock();
            return true;
        }
        if (night || mark.Length == 0) return false;
        NightTime.Mark = "";
        Program.OneDriveReady(cfg, null);   // without OneDrive the other pictures still come back
        ChangeNow(false);
        return true;
    }

    static void Loop()
    {
        string sig = LockSignature();
        DateTime lastOwn = LastOwnLockChange();
        int tick = 0;
        while (true)
        {
            Thread.Sleep(1000);
            tick++;
            try
            {
                if (!File.Exists(Program.Cfg)) { Application.Exit(); return; }
                // Re-read settings.json only when it changes; a half-saved or mistyped file keeps the last good settings.
                DateTime wt = File.GetLastWriteTimeUtc(Program.Cfg);
                if (cfg == null || wt != cfgTime)
                {
                    Config fresh = Config.TryLoad(Program.Cfg);
                    if (fresh != null) cfg = fresh;
                    cfgTime = wt;
                }
                if (cfg == null) continue;
                bool keep = cfg.keep, onUnlock = cfg.unlock;
                bool lockRotates = cfg.mode == "rotate";
                // Desktops rotate only on screens with folders of their own; other screens while locked rotate
                // when they have their own lock folders.
                bool deskRotates = cfg.screens.Exists(delegate(ScreenCfg s) { return s.mode == "rotate" && s.folders.Count > 0; }) ||
                                   (cfg.lockview && cfg.screens.Exists(delegate(ScreenCfg s) { return s.LockUse(cfg) == "rotate"; }));
                // A change asked for by the window: done here, so the window never waits.
                string why = TakeRequest();
                bool night = NightTime.IsNow(cfg);
                if (NightChange(night, why) && why != ByHand) continue;
                if (why.Length > 0 && !(night && why == NewOnline))
                {
                    if (night) NightTime.Mark = NightTime.ByHand;   // this picture stays until the morning
                    if (Program.OneDriveReady(cfg, null)) ChangeNow(why == NewOnline); else Program.MarkRun();
                    continue;
                }
                if (!BackgroundTask.Needed(cfg)) { Application.Exit(); return; }

                int minutes = cfg.interval;
                DateTime last = File.Exists(Program.LastRunFile) ? File.GetLastWriteTimeUtc(Program.LastRunFile) : DateTime.MinValue;
                bool due = (lockRotates || deskRotates) &&
                           (DateTime.UtcNow - last).TotalMinutes >= Math.Max(1, minutes);
                bool unlockNow = unlocked && onUnlock && (lockRotates || deskRotates);
                if (night || Tray.Paused(cfg)) due = unlockNow = false;
                unlocked = false;

                if (due || unlockNow)
                {
                    Program.MarkRun();
                    // OneDrive closed and "No" to starting it: skip this change (nothing could be downloaded).
                    if (!Program.OneDriveReady(cfg, null)) continue;
                    ScreenPower.Ask();
                    if (lockRotates && Desktop.MainLockInSight(cfg)) ChangeLock();
                    Desktop.Apply(false);
                    DeskPlayer.Next(false);
                    continue;
                }

                if (keep && tick % 10 == 0)
                {
                    Desktop.Enforce();
                    if (lockBusy) continue;   // our own change is on its way
                    if (lockChanged) { lockChanged = false; sig = LockSignature(); lastOwn = LastOwnLockChange(); continue; }
                    string now = LockSignature();
                    DateTime own = LastOwnLockChange();
                    if (now != sig)
                    {
                        if (own == lastOwn) Program.Rotate(true);   // changed by someone else: put ours back
                        sig = LockSignature();
                    }
                    lastOwn = LastOwnLockChange();
                }
            }
            catch { }
        }
    }

    // While this background process runs, it keeps C:\Program Files\WallAndLock and the program files in
    // it open without allowing others to delete them, so the folder can't be deleted, renamed or
    // emptied. Uninstall (Settings > Apps, or "Uninstall WallAndLock" in the folder) stops this process first, then removes it.
    static readonly List<IDisposable> folderLocks = new List<IDisposable>();

    static void ProtectInstallFolder()
    {
        try
        {
            string dir = LockView.InstallDir;
            if (!Path.GetFullPath(Application.ExecutablePath).StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase)) return;
            // The folder itself: list access, others may read and write inside it but not delete or rename it.
            var h = CreateFile(dir, 0x0001, 0x00000001 | 0x00000002, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
            if (!h.IsInvalid) folderLocks.Add(h); else h.Dispose();
            // The program and its install records: readable, but not changeable or deletable.
            foreach (string f in Directory.GetFiles(dir))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext == ".log" || ext == ".old" || ext == ".xml" || ext == ".json" || ext == ".txt") continue;   // these must stay writable (settings.json is edited, lockview-on.txt is the on/off note)
                try { folderLocks.Add(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read)); } catch { }
            }
        }
        catch { }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa,
        uint disposition, uint flags, IntPtr template);

    static DateTime LastOwnLockChange()
    {
        try { return File.GetLastWriteTimeUtc(Path.Combine(Program.Dir, "lastlock.txt")); } catch { return DateTime.MinValue; }
    }

    static string LockSignature()
    {
        var sb = new StringBuilder();
        Sig(sb, Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\PersonalizationCSP", null);
        Sig(sb, Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Personalization", null);
        Sig(sb, Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Lock Screen", null);
        Sig(sb, Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "RotatingLockScreenEnabled");
        return sb.ToString();
    }

    static void Sig(StringBuilder sb, RegistryKey root, string path, string only)
    {
        try
        {
            using (RegistryKey k = root.OpenSubKey(path))
            {
                sb.Append('[').Append(path).Append(']');
                if (k == null) return;
                foreach (string n in k.GetValueNames())
                {
                    if (only != null && n != only) continue;
                    object v = k.GetValue(n);
                    var arr = v as Array;
                    sb.Append(n).Append('=');
                    if (arr != null) foreach (object o in arr) sb.Append(o).Append(',');
                    else sb.Append(v);
                    sb.Append(';');
                }
            }
        }
        catch { }
    }
}
