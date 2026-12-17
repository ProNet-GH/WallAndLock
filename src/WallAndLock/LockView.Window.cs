// WallAndLock - one full-screen window with a picture or a video.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

static partial class LockView
{
    public class ViewForm : Form
    {
        Bitmap frame;
        public readonly string Img;   // picture file for this screen
        public string ShownKey = "";  // which picture (file + time) is on screen now
        // Videos: the screen whose ready videos this window plays (null = pictures only), and the player.
        public string VideoId;
        public IVideoPlayer Player;
        public int Volume = -1;            // this screen's sound level; the sound bar changes it until unlock
        public SoundBar Bar;
        public Point LastCursor;

        public void SetVolume(int v) { Volume = Math.Max(0, Math.Min(100, v)); if (Player != null) Player.SetVolume(Volume); }
        readonly List<string> played = new List<string>();

        public ViewForm(Rectangle bounds, string img) : this(bounds, img, null) { }

        public ViewForm(Rectangle bounds, string img, string videoId)
        {
            VideoId = videoId;   // set before the window is made: a video window is drawn differently (see CreateParams)
            Img = img;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            BackColor = Color.Black;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = videoId == null;
        }

        bool Playing { get { return Player != null; } }
        bool started;
        int pictureSince, lastTry;
        static readonly Random rng = new Random();

        static bool Roll(int share) { return share >= 100 || (share > 0 && rng.Next(100) < share); }

        // The oldest ready video that is not the one given (or already played).
        string NextReady(string userDir, string not)
        {
            foreach (string v in Desktop.ReadyVideos(userDir, VideoId))
                if (!string.Equals(v, not, StringComparison.OrdinalIgnoreCase) && !played.Contains(v)) return v;
            return null;
        }

        // A played video is deleted at once, so the background part can download the next one while still locked.
        void Forget(string file)
        {
            if (file == null) return;
            try { File.Delete(file); File.Delete(file + ".src"); }
            catch { if (!played.Contains(file)) played.Add(file); }   // still open: deleted when the PC is unlocked
        }

        // A video Windows can't play is written down, so it is never downloaded again.
        void MarkBad(string userDir, string file)
        {
            string player = Player != null ? Player.Name : "Windows";
            try
            {
                string src = File.ReadAllText(file + ".src").Trim();
                if (src.Length > 0) File.AppendAllText(Path.Combine(userDir, Desktop.BadVideosFile(player)), src + "\r\n", new UTF8Encoding(false));
            }
            catch { }
        }

        bool Start(string file, int volume)
        {
            try
            {
                if (Player == null) Player = VideoPlayers.Create(Handle, volume);
                Player.Play(file);
                Invalidate();
                L("viewer: playing video " + Path.GetFileName(file) + " with " + Player.Name + " at " + Bounds);
                return true;
            }
            catch (Exception ex)
            {
                L("viewer: video error " + ex.Message);
                if (Player == null) { VideoId = null; return false; }   // the video engine itself failed: pictures only
                MarkBad(Path.GetDirectoryName(file), file); Forget(file);
                return false;
            }
        }

        void StopPlayer() { if (Player != null) { Player.Dispose(); Player = null; Invalidate(); } }

        // Pictures and videos from the same folders: a picture stays for pictureMs, a video plays to its end; then the
        // next one is a video share % of the time (always, when the folders hold only videos). A video is never played
        // twice: when the next is not downloaded yet, a picture shows until it is. False = show the picture.
        public bool UpdateVideo(string userDir, int volume, int share, int pictureMs)
        {
            if (Volume < 0) Volume = Math.Max(0, Math.Min(100, volume));
            volume = Volume;
            bool hasPics = share < 100 && File.Exists(Img);   // 100 % = videos only
            int now = Environment.TickCount;
            if (Player != null)
            {
                bool failed = Player.Failed;
                if (!failed && !Player.Ended) return true;
                string cur = Player.Current;
                if (failed) { L("viewer: could not play " + Path.GetFileName(cur) + " (format not supported?), skipped from now on"); MarkBad(userDir, cur); }
                if (!hasPics || Roll(share))
                {
                    string next = NextReady(userDir, cur);
                    if (next != null && Start(next, volume) && Player != null && Player.Current == next) { Forget(cur); return true; }
                }
                StopPlayer(); Forget(cur);
                pictureSince = now; ShownKey = "";
                return false;
            }
            bool due;
            if (!started) { started = true; due = true; }
            else if (!hasPics) due = unchecked(now - lastTry) > 1000;            // waiting for a video to be ready
            else due = unchecked(now - pictureSince) >= pictureMs;
            if (!due) return false;
            lastTry = now;
            if (hasPics) pictureSince = now;
            if (hasPics && !Roll(share)) return false;
            string first = NextReady(userDir, null);
            return first != null && Start(first, volume) && Player != null;
        }

        // On battery: the video stops and stays ready for later; a picture shows until the PC is plugged in again.
        public void PauseForBattery()
        {
            if (Player == null) return;
            StopPlayer();
            pictureSince = Environment.TickCount; ShownKey = "";
        }

        // Preview: plays a ready video without using it up.
        public bool PreviewVideo(string file, int volume) { return Start(file, Math.Max(0, Math.Min(100, volume))) && Player != null; }
        public void EndPreview() { StopPlayer(); }

        // Preview of the main screen: about where Windows puts its clock and date.
        public void DrawClock()
        {
            if (frame == null) return;
            using (Graphics g = Graphics.FromImage(frame))
            using (var big = new Font("Segoe UI", Math.Max(10, frame.Height / 11f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var small = new Font("Segoe UI", Math.Max(6, frame.Height / 40f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var mid = new StringFormat { Alignment = StringAlignment.Center })
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.DrawString(DateTime.Now.ToString("t"), big, Brushes.White, new RectangleF(0, frame.Height * 0.10f, frame.Width, frame.Height * 0.16f), mid);
                g.DrawString(DateTime.Now.ToString("D"), small, Brushes.White, new RectangleF(0, frame.Height * 0.24f, frame.Width, frame.Height * 0.06f), mid);
            }
            Invalidate();
        }

        // Stops the video and deletes the videos that were played (the background part downloads new ones).
        public void StopVideo()
        {
            string cur = Player != null ? Player.Current : null;
            StopPlayer();
            Forget(cur);
            foreach (string f in played.ToArray()) { try { File.Delete(f); File.Delete(f + ".src"); } catch { } }
            played.Clear();
        }
        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // never takes focus, no taskbar button, always on top; picture windows also let clicks pass through.
                // A video window is not layered: Windows' video engine can't draw into a layered window.
                cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008;
                if (VideoId == null) cp.ExStyle |= 0x00000020 | 0x00080000;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (VideoId == null) SetLayeredWindowAttributes(Handle, 0, 255, 2);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0021) { m.Result = new IntPtr(3); return; }   // WM_MOUSEACTIVATE -> MA_NOACTIVATE
            base.WndProc(ref m);
        }

        public void ShowBlack()
        {
            if (ShownKey == "black") return;
            Bitmap old = frame; frame = null;
            if (old != null) old.Dispose();
            ShownKey = "black";
            Invalidate();
        }

        public void SetPicture(Image img, bool fit)
        {
            int w = Math.Max(1, ClientSize.Width), h = Math.Max(1, ClientSize.Height);
            var bmp = new Bitmap(w, h);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Black);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                double sx = (double)w / img.Width, sy = (double)h / img.Height;
                double sc = fit ? Math.Min(sx, sy) : Math.Max(sx, sy);
                int dw = (int)Math.Round(img.Width * sc), dh = (int)Math.Round(img.Height * sc);
                g.DrawImage(img, (w - dw) / 2, (h - dh) / 2, dw, dh);
            }
            Bitmap old = frame; frame = bmp;
            if (old != null) old.Dispose();
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Playing) base.OnPaintBackground(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Playing) return;   // the video engine draws this window
            if (frame != null) e.Graphics.DrawImageUnscaled(frame, 0, 0);
            else e.Graphics.Clear(Color.Black);
        }
    }
}
