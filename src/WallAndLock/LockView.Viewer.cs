// WallAndLock - shows pictures and videos on the screens while the PC is locked.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static partial class LockView
{
    // ---------- viewer: a full-screen window on each screen that shows something ----------

    // A screen plays videos: one is ready, or (at 100 % = videos only) its folders hold videos and one is on its way.
    static bool HasVideos(string userDir, string id, int share)
    {
        return Desktop.ReadyVideos(userDir, id).Count > 0 ||
               (share >= 100 && File.Exists(Path.Combine(userDir, Desktop.VideoListMark(id))));
    }

    public static void UseRealPixels()
    {
        try { if (!SetProcessDpiAwarenessContext(new IntPtr(-4))) SetProcessDPIAware(); }   // real pixels on every screen
        catch { try { SetProcessDPIAware(); } catch { } }
    }

    public static bool OnBattery() { return SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline; }

    static bool NoVideos(Config c) { return (c.batteryPause && OnBattery()) || NightTime.IsNow(c); }

    public static void View(string userDir)
    {
        viewerLogDir = userDir;
        UseRealPixels();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += delegate { Environment.Exit(0); };
        AppDomain.CurrentDomain.UnhandledException += delegate { Environment.Exit(0); };
        bool created;
        using (var mx = new Mutex(true, "Local\\WallAndLockViewer", out created))
        {
            if (!created) { L("viewer: another viewer is already running"); return; }
            L("viewer: started, desktop \"" + InputDesktop() + "\", locked=" + Locked());
            for (int i = 0; i < 30 && !Locked(); i++) Thread.Sleep(500);
            if (!Locked()) { L("viewer: not locked, exit"); return; }

            string img = ImageFile(userDir);   // the main lock screen picture
            Config vc = null;
            try { vc = Config.Load(Program.Cfg); } catch { }
            List<Desktop.Mon> mons = null;
            try { mons = Desktop.ListScreens(); } catch (Exception ex) { L("viewer: could not list screens " + ex.Message); }

            var forms = new List<ViewForm>();
            ViewForm cover = null;   // the clock cover on the main screen, if that option is on
            foreach (Screen s in Screen.AllScreens)
            {
                L("viewer: screen " + s.DeviceName + " " + s.Bounds + (s.Primary ? " main" : ""));
                if (s.Primary)
                {
                    // "Hide the clock on the main screen": the main lock picture covers Windows' lock screen (clock and date).
                    if (vc != null && vc.hideClock)
                    {
                        // Videos in the main lock screen folders play on the cover.
                        Desktop.Mon mm = mons == null ? null : mons.Find(x => x.Main);
                        string vid = vc.mode == "rotate" && vc.videoShare > 0 && mm != null && HasVideos(userDir, mm.Id, vc.videoShare) ? mm.Id : null;
                        cover = new ViewForm(s.Bounds, img, vid) { ScreenName = s.DeviceName }; forms.Add(cover);
                        L("viewer: covering the clock on " + s.DeviceName + (vid != null ? " (videos)" : ""));
                    }
                    continue;
                }
                // Each screen: Off = left as is; own folders or own fixed picture = its own picture; else the main picture.
                string pic = img, videoId = null;
                ScreenCfg sc = FindScreen(vc, mons, s.Bounds);
                if (sc != null)
                {
                    string use = sc.LockUse(vc);
                    if (use == "off") { L("viewer: " + s.DeviceName + " is set to Off, left as is"); continue; }
                    if (use == "rotate" || use == "fixed") pic = Path.Combine(userDir, Desktop.LockFileName(sc.id));
                    // Videos in its lock folders (only a window with ready videos plays them; others stay as before).
                    if (use == "rotate" && vc.videoShare > 0 && HasVideos(userDir, sc.id, vc.videoShare)) videoId = sc.id;
                }
                else L("viewer: " + s.DeviceName + " not found in the settings, showing the main picture");
                forms.Add(new ViewForm(s.Bounds, pic, videoId) { ScreenName = s.DeviceName });
            }
            if (forms.Count == 0) { L("viewer: no screens to show, exit"); return; }
            ScreenPower.Watch();

            int tick = 0;
            bool closing = false, saving = false;   // saving: on battery or at night, so no videos
            // The clock cover goes away at the first key press or click, so the PIN box can be seen and typed in,
            // and comes back after a minute without input. Input in the first 1.5 seconds (the Windows+L keys) is ignored.
            int startTick = Environment.TickCount;
            uint seenInput = LastInput();
            Point coverCursor = Cursor.Position;   // fallback: input with the pointer standing still = a key or a click
            // Keys and mouse buttons are heard directly, so a picture change (which Windows counts as input) or a
            // click on another screen does not take the cover away. If Windows does not pass them on, the fallback is used.
            bool hooks = cover != null && StartInputHooks();
            int seenPress = pressTick, lastPress = Environment.TickCount;
            if (cover != null) L(hooks ? "viewer: listening to keys and clicks for the clock cover" : "viewer: could not listen to keys and clicks, using the fallback");
            var ctx = new ApplicationContext();
            // The PC's sound: checked when the first video plays; put back as it was on unlock if the note turned it on.
            bool audioChecked = false, audioChanged = false, wasMuted = false;
            float wasLevel = 1f;
            MuteNote note = null;
            var timer = new System.Windows.Forms.Timer();
            timer.Interval = 200;   // quick enough that changes and unlocking feel instant
            MethodInvoker close = delegate
            {
                if (closing) return;
                closing = true;
                timer.Stop();
                foreach (ViewForm f in forms) { f.Hide(); if (f.Bar != null) f.Bar.Hide(); }   // gone at once, before anything else
                if (note != null) note.Hide();
                if (audioChanged) { SystemAudio.Set(wasMuted, wasLevel); L("viewer: PC sound put back as it was (muted=" + wasMuted + ")"); }
                foreach (ViewForm f in forms) f.StopVideo();
                StopInputHooks();
                L("viewer: unlocked, exit");
                ctx.ExitThread();
            };
            // Windows tells us the moment the PC is unlocked; the timer below is the backup.
            SessionSwitchEventHandler onSwitch = delegate(object s, SessionSwitchEventArgs e)
            {
                if (e.Reason == SessionSwitchReason.SessionUnlock || e.Reason == SessionSwitchReason.SessionLogoff) close();
            };
            SystemEvents.SessionSwitch += onSwitch;
            EventHandler update = delegate
            {
                if (closing) return;
                if (!Locked()) { close(); return; }
                if (tick % 5 == 0)
                {
                    foreach (ViewForm f in forms) SetWindowPos(f.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
                    foreach (ViewForm f in forms) if (f.Bar != null && f.Bar.Visible) SetWindowPos(f.Bar.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
                }
                // A video plays while the PC's sound is muted (or at 0): say so, with a button to turn it on.
                if (!audioChecked)
                {
                    ViewForm playing = forms.Find(x => x.Player != null && x.Visible);
                    if (playing != null)
                    {
                        audioChecked = true;
                        bool m; float lv;
                        if (SystemAudio.Get(out m, out lv) && (m || lv < 0.02f))
                        {
                            wasMuted = m; wasLevel = lv;
                            note = new MuteNote(playing.Bounds);
                            int start = vc != null ? Math.Max(1, vc.videoVolume) : 50;
                            note.TurnOn += delegate
                            {
                                audioChanged = true;
                                SystemAudio.Set(false, lv < 0.02f ? start / 100f : lv);
                                L("viewer: PC sound turned on from the lock screen");
                            };
                            note.Show();
                            SetWindowPos(note.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
                            L("viewer: the PC's sound is muted - note shown");
                        }
                    }
                }
                if (note != null && note.Visible)
                {
                    if (unchecked(Environment.TickCount - note.ShownAt) > 10000) note.Hide();
                    else if (tick % 5 == 0) SetWindowPos(note.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
                }
                // Sound bar: on a screen playing a video (not the clock cover), shown when the mouse moves there.
                Point cur = Cursor.Position;
                foreach (ViewForm f in forms)
                {
                    if (f == cover) continue;
                    if (f.Player == null) { if (f.Bar != null && f.Bar.Visible) f.Bar.Hide(); f.LastCursor = cur; continue; }
                    if (f.Bounds.Contains(cur) && cur != f.LastCursor)
                    {
                        if (f.Bar == null) f.Bar = new SoundBar(f);
                        f.Bar.LastMove = Environment.TickCount;
                        if (!f.Bar.Visible) { f.Bar.Show(); SetWindowPos(f.Bar.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }
                    }
                    else if (f.Bar != null && f.Bar.Visible && !f.Bar.Dragging && unchecked(Environment.TickCount - f.Bar.LastMove) > 4000) f.Bar.Hide();
                    f.LastCursor = cur;
                }
                if (tick % 5 == 0 && vc != null && NoVideos(vc) != saving)
                {
                    saving = !saving;
                    L(saving ? "viewer: on battery or night time, no videos" : "viewer: videos on");
                    if (saving) foreach (ViewForm f in forms) f.PutVideoAside();
                }
                tick++;
                if (cover != null && hooks)
                {
                    uint li = LastInput();
                    if (li != seenInput)
                    {
                        seenInput = li;
                        Point cp = Cursor.Position;
                        // The pointer moved, but the listener heard nothing: Windows doesn't pass input on here.
                        if (cp != coverCursor && unchecked(Environment.TickCount - moveTick) > 2000 && unchecked(Environment.TickCount - startTick) > 1500)
                        {
                            hooks = false; StopInputHooks();
                            L("viewer: keys and clicks are not passed on, using the fallback");
                        }
                        coverCursor = cp;
                    }
                    if (hooks && pressTick != seenPress)
                    {
                        seenPress = pressTick; lastPress = pressTick;
                        bool onMain = pressWasKey || cover.Bounds.Contains(pressPoint);
                        if (onMain && unchecked(Environment.TickCount - startTick) > 1500 && cover.Visible)
                        {
                            cover.Hide();
                            if (cover.Player != null) cover.Player.Pause();
                            L("viewer: " + (pressWasKey ? "key" : "click on the main screen") + ", clock cover hidden");
                        }
                    }
                    else if (hooks && !cover.Visible && unchecked(Environment.TickCount - lastPress) > 60000)
                    {
                        cover.Show();
                        if (cover.Player != null && !cover.Held) cover.Player.Resume();
                        SetWindowPos(cover.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
                        L("viewer: no key or click for a minute, clock cover shown again");
                    }
                }
                if (cover != null && !hooks)
                {
                    uint li = LastInput();
                    if (li != seenInput)
                    {
                        seenInput = li;
                        // Only a key or a click takes the cover away (as on Windows' own lock screen); moving the mouse,
                        // e.g. to the sound bar on another screen, does not.
                        Point cp = Cursor.Position;
                        bool moved = cp != coverCursor;
                        coverCursor = cp;
                        if (!moved && unchecked(Environment.TickCount - startTick) > 1500 && cover.Visible)
                        {
                            cover.Hide();
                            if (cover.Player != null) cover.Player.Pause();
                            L("viewer: key or click, clock cover hidden");
                        }
                    }
                    else if (!cover.Visible && unchecked((uint)Environment.TickCount - li) > 60000)
                    {
                        cover.Show();
                        if (cover.Player != null && !cover.Held) cover.Player.Resume();
                        SetWindowPos(cover.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
                        L("viewer: no input for a minute, clock cover shown again");
                    }
                }
                int volume = vc != null ? vc.videoVolume : 50, share = vc != null ? vc.videoShare : 50;
                int pictureMs = Math.Max(1, vc != null ? vc.interval : 15) * 60000;
                bool night = vc != null && NightTime.IsNow(vc);
                foreach (ViewForm f in forms)
                {
                    try
                    {
                        // A screen that is off keeps what it has; only the black of the night reaches it.
                        bool off = !night && ScreenPower.IsOff(f.ScreenName);
                        if (off != f.Held) f.Hold(off);
                        if (off && (f.Player != null || f.ShownKey.Length > 0)) continue;
                        if (f.VideoId != null && !saving && !off)
                        {
                            if (!f.Visible) { if (f.Player != null) continue; }   // the hidden clock cover: its video waits, paused
                            else if (f.UpdateVideo(userDir, volume, share, pictureMs)) continue;   // a video is playing
                            if (share >= 100) { f.ShowBlack(); continue; }   // videos only: black until the next is ready
                        }
                        // A screen's own picture until it exists falls back to the main picture.
                        string path = File.Exists(f.Img) ? f.Img : img;
                        if (!File.Exists(path)) continue;
                        string key = path + "|" + File.GetLastWriteTimeUtc(path).Ticks;
                        if (key == f.ShownKey) continue;
                        bool fit = false;
                        try { fit = Config.Load(Program.Cfg).lockfit == "fit"; }
                        catch { }
                        using (Image pic = LoadPicture(path))
                        {
                            f.SetPicture(pic, fit);
                            L("viewer: showing picture " + pic.Width + "x" + pic.Height + (fit ? " (whole picture)" : " (fill)") + " at " + f.Bounds);
                        }
                        f.ShownKey = key;
                    }
                    catch (Exception ex) { L("viewer: picture error " + ex.Message); }
                }
            };
            timer.Tick += update;
            foreach (ViewForm f in forms) { f.Show(); L("viewer: window " + f.Handle + " at " + f.Bounds + " visible=" + f.Visible); }
            update(null, EventArgs.Empty);
            timer.Start();
            Application.Run(ctx);
            SystemEvents.SessionSwitch -= onSwitch;
        }
    }

    // Windows' own lock state for this session (WTSSessionInfoEx: SessionFlags 0 = locked, 1 = unlocked).
    public static bool Locked()
    {
        IntPtr buf; int bytes;
        if (!WTSQuerySessionInformation(IntPtr.Zero, -1, 25, out buf, out bytes)) return false;
        try { return bytes >= 20 && Marshal.ReadInt32(buf, 0) == 1 && Marshal.ReadInt32(buf, 16) == 0; }
        finally { WTSFreeMemory(buf); }
    }

    static string InputDesktop()
    {
        IntPtr d = OpenInputDesktop(0, false, 0x0001);
        if (d == IntPtr.Zero) return "";
        try
        {
            byte[] b = new byte[512]; uint need;
            if (!GetUserObjectInformation(d, 2, b, (uint)b.Length, out need)) return "";
            return Encoding.Unicode.GetString(b, 0, (int)Math.Min(need, (uint)b.Length)).TrimEnd('\0');
        }
        finally { CloseDesktop(d); }
    }

    static Image LoadPicture(string path)
    {
        using (var ms = new MemoryStream(File.ReadAllBytes(path)))
        using (Image src = Image.FromStream(ms))
        {
            var bmp = new Bitmap(src);
            if (Array.IndexOf(src.PropertyIdList, 0x0112) >= 0)
            {
                switch (BitConverter.ToUInt16(src.GetPropertyItem(0x0112).Value, 0))
                {
                    case 2: bmp.RotateFlip(RotateFlipType.RotateNoneFlipX); break;
                    case 3: bmp.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                    case 4: bmp.RotateFlip(RotateFlipType.Rotate180FlipX); break;
                    case 5: bmp.RotateFlip(RotateFlipType.Rotate90FlipX); break;
                    case 6: bmp.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                    case 7: bmp.RotateFlip(RotateFlipType.Rotate270FlipX); break;
                    case 8: bmp.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                }
            }
            return bmp;
        }
    }

    // Finds the settings of the screen at these bounds (matched by position, else by a unique size).
    static ScreenCfg FindScreen(Config cfg, List<Desktop.Mon> mons, Rectangle b)
    {
        if (cfg == null || mons == null) return null;
        Desktop.Mon m = mons.Find(x => x.X == b.Left && x.Y == b.Top);
        if (m == null)
        {
            List<Desktop.Mon> same = mons.FindAll(x => !x.Main && x.W == b.Width && x.H == b.Height);
            if (same.Count == 1) m = same[0];
        }
        if (m == null) return null;
        return cfg.screens.Find(x => x.id == m.Id);
    }
}
