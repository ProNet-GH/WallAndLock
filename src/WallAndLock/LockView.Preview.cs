// WallAndLock - shows for 5 seconds what the screens look like while the PC is locked, without locking it.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static partial class LockView
{
    public static void Preview(string userDir)
    {
        viewerLogDir = userDir;
        UseRealPixels();
        bool created;
        using (var mx = new Mutex(true, "Local\\WallAndLockPreview", out created))
        {
            if (!created) return;
            Config c = Config.Load(Program.Cfg);
            List<Desktop.Mon> mons = null;
            try { mons = Desktop.ListScreens(); } catch { }
            string main = MainPicture(c, userDir);
            var forms = new List<ViewForm>();
            foreach (Screen s in Screen.AllScreens)
            {
                string pic = main, videoId = null;
                bool clock = false;
                if (s.Primary)
                {
                    clock = !c.hideClock;
                    Desktop.Mon mm = mons == null ? null : mons.Find(x => x.Main);
                    if (c.hideClock && c.mode == "rotate" && mm != null) videoId = mm.Id;
                }
                else
                {
                    ScreenCfg sc = FindScreen(c, mons, s.Bounds);
                    string use = sc == null || !c.lockview ? "off" : sc.LockUse(c);
                    if (use == "off") pic = null;   // Windows leaves it black
                    else if (use != "main")
                    {
                        string own = Path.Combine(userDir, Desktop.LockFileName(sc.id));
                        if (File.Exists(own)) pic = own;
                        if (use == "rotate") videoId = sc.id;
                    }
                }
                string video = null;
                if (videoId != null && !(c.batteryPause && OnBattery()))
                {
                    List<string> ready = Desktop.ReadyVideos(userDir, videoId);
                    if (ready.Count > 0 && (c.videoShare >= 50 || pic == null)) video = ready[0];
                }
                var f = new ViewForm(s.Bounds, pic ?? "", video == null ? null : videoId);
                forms.Add(f);
                f.Show();
                if (video != null && f.PreviewVideo(video, c.videoVolume)) continue;
                try { if (pic != null && File.Exists(pic)) ShowPicture(f, pic, c.lockfit == "fit", clock); }
                catch (Exception ex) { L("preview: " + ex.Message); }
            }
            var ctx = new ApplicationContext();
            var t = new System.Windows.Forms.Timer { Interval = 5000 };
            t.Tick += delegate
            {
                t.Stop();
                foreach (ViewForm f in forms) { f.Hide(); f.EndPreview(); }
                ctx.ExitThread();
            };
            t.Start();
            Application.Run(ctx);
        }
    }

    // The main lock screen picture: the copy for the viewer, else the picture that was set last.
    static string MainPicture(Config c, string userDir)
    {
        if (c.lockview && File.Exists(ImageFile(userDir))) return ImageFile(userDir);
        try
        {
            string p = File.ReadAllText(Path.Combine(userDir, "lastlock.txt"), Encoding.UTF8).Trim();
            if (File.Exists(p)) return p;
        }
        catch { }
        return c.mode == "fixed" && File.Exists(c.fixedPicture ?? "") ? c.fixedPicture : null;
    }

    static void ShowPicture(ViewForm f, string file, bool fit, bool clock)
    {
        string copy = Desktop.ReadableCopy(file);   // an original from OneDrive or a .heic photo
        try
        {
            using (Image pic = LoadPicture(copy ?? file)) f.SetPicture(pic, fit);
            if (clock) f.DrawClock();
        }
        finally { if (copy != null) try { File.Delete(copy); } catch { } }
    }
}
