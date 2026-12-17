// WallAndLock - the sound bar and the 'sound is muted' note on the lock screen.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Windows.Forms;

static partial class LockView
{
    // A small sound bar in the bottom-left corner of a screen playing a video: click or drag to change the sound.
    // The change lasts until the PC is unlocked (the next lock starts at the level in the settings).
    public class SoundBar : Form
    {
        readonly ViewForm owner;
        readonly float s;
        bool dragging;
        public int LastMove;
        public bool Dragging { get { return dragging; } }

        public SoundBar(ViewForm owner)
        {
            this.owner = owner;
            s = Math.Max(0.75f, owner.Bounds.Height / 1080f);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(28, 28, 28);
            Opacity = 0.88;
            Font = new Font("Segoe UI", 17 * s, GraphicsUnit.Pixel);
            int w = (int)(340 * s), h = (int)(56 * s);
            Bounds = new Rectangle(owner.Bounds.Left + (int)(30 * s), owner.Bounds.Bottom - h - (int)(30 * s), w, h);
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008; return cp; }   // no focus, no taskbar, on top
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0021) { m.Result = new IntPtr(3); return; }   // WM_MOUSEACTIVATE -> MA_NOACTIVATE (the click still arrives)
            base.WndProc(ref m);
        }

        Rectangle Track { get { int l = (int)(80 * s), r = ClientSize.Width - (int)(60 * s); return new Rectangle(l, ClientSize.Height / 2 - (int)(3 * s), r - l, (int)(6 * s)); } }

        void SetFrom(int x)
        {
            Rectangle t = Track;
            int v = (int)Math.Round((x - t.Left) * 100.0 / Math.Max(1, t.Width));
            owner.SetVolume(v);
            LastMove = Environment.TickCount;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e) { dragging = true; Capture = true; SetFrom(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { LastMove = Environment.TickCount; if (dragging) SetFrom(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { dragging = false; Capture = false; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int v = Math.Max(0, owner.Volume);
            Rectangle t = Track;
            TextRenderer.DrawText(g, "Sound", Font, new Rectangle(0, 0, t.Left, ClientSize.Height), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            using (var back = new SolidBrush(Color.FromArgb(90, 90, 90))) g.FillRectangle(back, t);
            int fx = t.Left + t.Width * v / 100;
            using (var fill = new SolidBrush(Color.FromArgb(0, 120, 215))) g.FillRectangle(fill, t.Left, t.Top, fx - t.Left, t.Height);
            int kr = (int)(9 * s);
            g.FillEllipse(Brushes.White, fx - kr, ClientSize.Height / 2 - kr, kr * 2, kr * 2);
            TextRenderer.DrawText(g, v == 0 ? "off" : v.ToString(), Font, new Rectangle(t.Right, 0, ClientSize.Width - t.Right, ClientSize.Height),
                Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    // "The PC's sound is muted" note on a screen playing a video: Turn sound on, or close (×); gone after 10 seconds.
    public class MuteNote : Form
    {
        readonly float s;
        public readonly int ShownAt = Environment.TickCount;
        public event EventHandler TurnOn;

        public MuteNote(Rectangle screen)
        {
            s = Math.Max(0.75f, screen.Height / 1080f);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(28, 28, 28);
            Opacity = 0.92;
            Font = new Font("Segoe UI", 17 * s, GraphicsUnit.Pixel);
            int w = (int)(520 * s), h = (int)(64 * s);
            Bounds = new Rectangle(screen.Left + (screen.Width - w) / 2, screen.Top + (int)(40 * s), w, h);
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008; return cp; }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0021) { m.Result = new IntPtr(3); return; }   // WM_MOUSEACTIVATE -> MA_NOACTIVATE
            base.WndProc(ref m);
        }

        Rectangle Button { get { int bw = (int)(160 * s); return new Rectangle(ClientSize.Width - bw - (int)(56 * s), (int)(12 * s), bw, ClientSize.Height - (int)(24 * s)); } }
        Rectangle CloseBox { get { int c = (int)(40 * s); return new Rectangle(ClientSize.Width - c - (int)(8 * s), (ClientSize.Height - c) / 2, c, c); } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (Button.Contains(e.Location)) { if (TurnOn != null) TurnOn(this, EventArgs.Empty); Hide(); }
            else if (CloseBox.Contains(e.Location)) Hide();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle b = Button, c = CloseBox;
            TextRenderer.DrawText(g, "The PC's sound is muted", Font, new Rectangle((int)(16 * s), 0, b.Left - (int)(24 * s), ClientSize.Height),
                Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            using (var bb = new SolidBrush(Color.FromArgb(0, 120, 215))) g.FillRectangle(bb, b);
            TextRenderer.DrawText(g, "Turn sound on", Font, b, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "×", Font, c, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}
