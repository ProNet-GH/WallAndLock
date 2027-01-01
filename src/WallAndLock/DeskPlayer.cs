// WallAndLock - plays videos on the desktops, behind the icons (WallAndLock.exe --deskvideo).
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// A process of its own, started by the background process when a desktop has a video ready. So a video that crashes a
// player never stops the picture changes, and it can start afresh when screens, settings or Explorer change.
static class DeskPlayer
{
    const string RunningName = "Local\\WallAndLockDeskVideo", NextName = "Local\\WallAndLockDeskNext", NowName = "Local\\WallAndLockDeskNow";

    public static bool Running()
    {
        try { using (Mutex.OpenExisting(RunningName)) return true; }
        catch { return false; }
    }

    // The background process changed the pictures: the videos go on to the next one too. now = at once ("Next picture",
    // Change now), otherwise when the video has played to its end.
    public static void Next(bool now)
    {
        try { using (EventWaitHandle e = EventWaitHandle.OpenExisting(now ? NowName : NextName)) e.Set(); }
        catch { }   // no video is playing
    }

    // ---------- the background process: starts the player when it is needed ----------

    // Several errors in a row: desktops that show videos only get pictures again.
    public static bool Broken { get { return broken; } }
    static volatile bool broken;

    public static void KeepRunning(Func<Config> cfg)
    {
        int bad = 0;
        while (true)
        {
            Thread.Sleep(2000);
            try
            {
                Config c = cfg();
                if (c == null || Running() || !Wanted(c)) continue;
                using (Process p = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--deskvideo") { UseShellExecute = false }))
                {
                    p.WaitForExit();
                    // It ends by itself after a change (0). After an error it waits longer each time, at most 10 minutes.
                    bad = p.ExitCode == 0 ? 0 : Math.Min(bad + 1, 7);
                    broken = bad >= 3;
                }
                if (bad > 0) Thread.Sleep(Math.Min(600, 5 << bad) * 1000);
            }
            catch { Thread.Sleep(30000); }
        }
    }

    static bool Wanted(Config c)
    {
        if (c.videoShare <= 0 || NightTime.IsNow(c) || !c.screens.Exists(delegate(ScreenCfg s) { return s.mode == "rotate" && s.folders.Count > 0; })) return false;
        return !LockView.Locked() && Desktop.DeskVideos(c, Desktop.ListScreens()).Exists(HasReady);
    }

    static bool HasReady(Desktop.DeskVideo v) { return Desktop.ReadyVideos(Program.Dir, v.Key).Count > 0; }

    // ---------- the player process ----------

    static readonly StringBuilder log = new StringBuilder();

    static void Log(string text)
    {
        log.AppendLine(DateTime.Now.ToString("s") + "  " + text);
        if (log.Length > 20000) log.Remove(0, 10000);
        try { File.WriteAllText(Path.Combine(Program.Dir, "deskvideo.log"), log.ToString(), new UTF8Encoding(true)); } catch { }
    }

    static int lastTick;   // the time of the last sign of life of the window thread

    public static int Run()
    {
        bool created;
        using (new Mutex(true, RunningName, out created))
        {
            if (!created) return 0;
            LockView.UseRealPixels();
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Log("ERROR: " + e.ExceptionObject); Environment.Exit(1); };
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            using (var next = new EventWaitHandle(false, EventResetMode.AutoReset, NextName))
            using (var now = new EventWaitHandle(false, EventResetMode.AutoReset, NowName))
            {
                try { return Play(next, now); }
                catch (Exception ex) { Log("ERROR: " + ex.Message); return 1; }
            }
        }
    }

    static int Play(EventWaitHandle next, EventWaitHandle now)
    {
        Config cfg = Config.Load(Program.Cfg);
        List<Desktop.DeskVideo> videos = Desktop.DeskVideos(cfg, Desktop.ListScreens());
        if (videos.Count == 0 || NightTime.IsNow(cfg)) return 0;
        ScreenPower.Ask();   // before there are windows
        ScreenPower.Watch();
        DeskLayer layer = DeskLayer.Find();
        if (layer == null) { Log("The place behind the desktop icons was not found; trying again later."); return 1; }
        Log("Started" + (layer.Raised ? " (Windows 11 24H2 desktop)" : ""));

        var desks = new List<VideoDesk>();
        foreach (Desktop.DeskVideo v in videos) desks.Add(new VideoDesk(v, layer));
        string setup = Setup(cfg);
        DateTime saved = File.GetLastWriteTimeUtc(Program.Cfg);
        int tick = 0, result = 0;
        WatchForHang();
        using (var timer = new System.Windows.Forms.Timer { Interval = 250 })
        {
            timer.Tick += delegate
            {
                lastTick = Environment.TickCount;
                try
                {
                    // Explorer started again, or below: something else to show. The background process starts the player afresh.
                    if (!layer.Alive) { Application.ExitThread(); return; }
                    if (++tick % 4 == 0)   // every second
                    {
                        DateTime t = File.GetLastWriteTimeUtc(Program.Cfg);
                        if (t != saved)
                        {
                            Config fresh = Config.TryLoad(Program.Cfg);
                            if (fresh != null) { cfg = fresh; saved = t; }
                        }
                        if (cfg.videoShare <= 0 || NightTime.IsNow(cfg) || (tick % 20 == 0 && (!Guard.Running() || Setup(cfg) != setup))) { Application.ExitThread(); return; }
                        bool still = LockView.Locked(), battery = LockView.OnBattery();
                        foreach (VideoDesk d in desks) d.CheckSight(still || battery, battery);
                    }
                    bool atOnce = now.WaitOne(0), soon = next.WaitOne(0);
                    foreach (VideoDesk d in desks) d.Tick(cfg.videoShare, soon, atOnce);
                }
                catch (Exception ex) { Log("ERROR: " + ex.Message); result = 1; Application.ExitThread(); }
            };
            timer.Start();
            Application.Run();
        }
        foreach (VideoDesk d in desks) d.Close(layer.Alive);
        Log("Stopped");
        return result;
    }

    // What the windows depend on: the screens and which folders each one plays from.
    static string Setup(Config cfg)
    {
        var sb = new StringBuilder();
        foreach (Desktop.DeskVideo v in Desktop.DeskVideos(cfg, Desktop.ListScreens()))
        {
            sb.Append(v.Key).Append('|');
            foreach (FolderCfg f in v.Folders) sb.Append(f.path).Append(f.subfolders ? "+|" : "|");
            foreach (Desktop.Mon m in v.Screens) sb.Append(m.X).Append(',').Append(m.Y).Append(',').Append(m.W).Append('x').Append(m.H).Append('|');
        }
        return sb.ToString();
    }

    // The windows lie inside Explorer's, so a player that hangs could hold up the desktop: then this process ends itself.
    static void WatchForHang()
    {
        lastTick = Environment.TickCount;
        var t = new Thread(delegate()
        {
            while (true)
            {
                Thread.Sleep(2000);
                if (unchecked(Environment.TickCount - Thread.VolatileRead(ref lastTick)) < 15000) continue;
                Log("The player did not answer; stopped.");
                Process.GetCurrentProcess().Kill();
            }
        });
        t.IsBackground = true;
        t.Start();
    }

    // Videos from one set of folders on one screen, or on all of them ("Same desktop picture on all screens").
    // A video repeats until the pictures change; then the next one is a video (share % of the time) or the desktop picture.
    sealed class VideoDesk
    {
        static readonly Random rng = new Random();
        readonly Desktop.DeskVideo what;
        readonly List<DeskWindow> windows = new List<DeskWindow>();
        readonly bool[] hold;                               // per window: must be paused now
        readonly List<string> unusable = new List<string>();  // could not be deleted yet
        string current;                                     // the video that plays, null = the desktop picture shows
        bool wantNext = true, waiting, battery;             // waiting: a video is due, but none is ready yet
        bool allOff;                                        // every screen it plays on is switched off

        public VideoDesk(Desktop.DeskVideo what, DeskLayer layer)
        {
            this.what = what;
            foreach (Desktop.Mon m in what.Screens) windows.Add(new DeskWindow(layer, new Rectangle(m.X, m.Y, m.W, m.H)));
            hold = new bool[windows.Count];
            CheckSight(LockView.Locked() || LockView.OnBattery(), LockView.OnBattery());
        }

        public void CheckSight(bool pauseAll, bool onBattery)
        {
            battery = onBattery; allOff = ScreenPower.AllOff(what.Screens);
            for (int i = 0; i < windows.Count; i++)
            {
                hold[i] = pauseAll || ScreenPower.IsOff(what.Screens[i].Id) || DeskLayer.Covered(Screen.FromRectangle(windows[i].Place).WorkingArea);
                windows[i].KeepOrder();
            }
        }

        public void Tick(int share, bool soon, bool atOnce)
        {
            for (int i = 0; i < windows.Count; i++) windows[i].Update(hold[i]);
            if ((soon && !allOff) || atOnce) wantNext = true;   // a screen that is off waits for the change after it is on again
            bool failed = current != null && windows.Exists(delegate(DeskWindow w) { return w.Failed; });
            if (failed)
            {
                Log("Could not play " + Path.GetFileName(current) + " (format not supported?), skipped from now on");
                Desktop.MarkBadVideo(current, windows[0].PlayerName);
                ShowPicture(); waiting = true;
            }
            bool allHeld = Array.TrueForAll(hold, delegate(bool b) { return b; });
            if (atOnce) { Choose(share, true); return; }
            if (allHeld) return;                            // nobody sees it: nothing changes, nothing is downloaded
            if (current == null)
            {
                if (waiting) StartNext(); else if (wantNext) Choose(share, false);
                return;
            }
            DeskWindow lead = windows.Find(delegate(DeskWindow w) { return !w.Paused; });
            if (lead == null || !lead.Ended) return;
            if (wantNext) Choose(share, false); else Again();
        }

        void Choose(int share, bool atOnce)
        {
            wantNext = false; waiting = false;
            bool video = !battery && (share >= 100 || rng.Next(100) < share);
            if (!video) { ShowPicture(); return; }
            if (StartNext()) return;
            if (current == null || atOnce) { ShowPicture(); waiting = true; }   // shown as soon as it is ready
            else { wantNext = true; Again(); }                                  // the next one is not there yet
        }

        bool StartNext()
        {
            string file = Desktop.ReadyVideos(Program.Dir, what.Key).Find(delegate(string f)
            {
                return !unusable.Contains(f) && !string.Equals(f, current, StringComparison.OrdinalIgnoreCase);
            });
            if (file == null) return false;
            string before = current;
            foreach (DeskWindow w in windows) w.Play(file);
            current = file; waiting = false;
            Forget(before);
            Desktop.NoteDeskVideo(what.Key, file);
            Log("Playing " + Path.GetFileName(file) + " with " + windows[0].PlayerName + " on " + windows.Count + " screen(s)");
            return true;
        }

        void Again() { foreach (DeskWindow w in windows) w.PlayAgain(); }

        void ShowPicture()
        {
            foreach (DeskWindow w in windows) w.Stop();
            Forget(current); current = null;
            Desktop.NoteDeskVideo(what.Key, null);
        }

        // A video that has had its turn is deleted, so the background process gets another one ready.
        void Forget(string file) { if (file != null && !Desktop.DeleteVideo(file) && !unusable.Contains(file)) unusable.Add(file); }

        // The video that was playing stays ready for the next start. Explorer closed (alive = false) = our windows are gone
        // with it, and a player would wait for them forever; then the end of this process cleans up.
        public void Close(bool alive)
        {
            if (alive) foreach (DeskWindow w in windows) w.Dispose();
            Desktop.NoteDeskVideo(what.Key, null);
        }
    }
}
