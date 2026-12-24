// WallAndLock - puts a window behind the desktop icons, and finds out when a screen is covered by a window.
// The way to get behind the icons follows lively (GPL-3.0, github.com/rocksdanister/lively).
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// The place behind the desktop icons. Windows has no official way to it; it differs per Windows version:
//  - Windows 11 24H2 and later ("raised"): inside Progman, between the icons and the window with the wallpaper;
//  - earlier versions: inside a window of the type WorkerW that lies behind the icons.
sealed class DeskLayer
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr result);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern int MapWindowPoints(IntPtr from, IntPtr to, ref Point p, uint count);
    [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr region, uint flags);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out RECT value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out int value, int size);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    const int ExStyle = -20;
    const int NoRedirectionBitmap = 0x00200000, Transparent = 0x20, ToolWindow = 0x80, Layered = 0x80000, NoActivate = 0x08000000;
    const uint KeepPlaceNoActivate = 0x0001 | 0x0002 | 0x0010;   // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE

    readonly IntPtr icons;          // the window with the icons
    public readonly IntPtr Parent;  // the window ours go into
    public readonly bool Raised;

    DeskLayer(IntPtr parent, IntPtr icons, bool raised) { Parent = parent; this.icons = icons; Raised = raised; }

    // Null when the place was not found (e.g. Explorer is still starting).
    public static DeskLayer Find()
    {
        IntPtr progman = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null);
        if (progman == IntPtr.Zero) return null;
        SplitWallpaper(progman);
        if ((GetWindowLong(progman, ExStyle) & NoRedirectionBitmap) != 0) return Inside(progman);

        IntPtr behind = IntPtr.Zero, view = IntPtr.Zero;
        EnumWindows(delegate(IntPtr top, IntPtr l)
        {
            IntPtr v = FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (v != IntPtr.Zero) { view = v; behind = FindWindowEx(IntPtr.Zero, top, "WorkerW", null); }
            return true;
        }, IntPtr.Zero);
        return behind == IntPtr.Zero ? null : new DeskLayer(behind, view, false);
    }

    // The 24H2 place inside the given desktop window.
    public static DeskLayer Inside(IntPtr progman)
    {
        IntPtr view = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        return view == IntPtr.Zero ? null : new DeskLayer(progman, view, true);
    }

    // Asks Explorer to draw the wallpaper in a window of its own behind the icons. Does nothing when it already does.
    static void SplitWallpaper(IntPtr progman)
    {
        IntPtr r;
        SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(1), 0, 1000, out r);
    }

    public bool Alive { get { return IsWindow(Parent) && IsWindow(icons); } }

    // Where a point of the screen lies inside the parent window.
    public Point ToParent(Point screen) { MapWindowPoints(IntPtr.Zero, Parent, ref screen, 1); return screen; }

    // Keeps the order icons - our windows - wallpaper; Explorer can change it when the picture changes.
    public void KeepOrder(IntPtr ours)
    {
        if (!Raised) return;
        IntPtr wall = FindWindowEx(Parent, IntPtr.Zero, "WorkerW", null);
        if (wall == IntPtr.Zero) { SplitWallpaper(Parent); wall = FindWindowEx(Parent, IntPtr.Zero, "WorkerW", null); }
        bool seenIcons = false;
        for (IntPtr c = FindWindowEx(Parent, IntPtr.Zero, null, null); c != IntPtr.Zero; c = FindWindowEx(Parent, c, null, null))
        {
            if (c == icons) seenIcons = true;
            else if (c == wall) break;
            else if (c == ours) { if (seenIcons) return; break; }
        }
        SetWindowPos(ours, icons, 0, 0, 0, 0, KeepPlaceNoActivate);
        if (wall != IntPtr.Zero) SetWindowPos(wall, new IntPtr(1), 0, 0, 0, 0, KeepPlaceNoActivate);   // HWND_BOTTOM
    }

    // Earlier Windows versions keep the last video image on the desktop until it is drawn again.
    public void Redraw() { if (!Raised && IsWindow(Parent)) RedrawWindow(Parent, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080); }

    // ---------- is the desktop of a screen in sight? ----------

    // True when a window fills the whole part of the screen that windows can use (maximized or full screen).
    public static bool Covered(Rectangle workArea)
    {
        bool covered = false;
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            if (!IsWindowVisible(h) || IsIconic(h) || !Solid(GetWindowLong(h, ExStyle)) || IsDesktopPart(h)) return true;
            int cloaked;   // windows on another virtual desktop, and sleeping Store apps
            if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            RECT r;
            if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) return true;   // the visible edges, without the shadow
            covered = Fills(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), workArea);
            return !covered;
        }, IntPtr.Zero);
        return covered;
    }

    public static bool Fills(Rectangle window, Rectangle area)
    {
        window.Inflate(2, 2);
        return window.Contains(area);
    }

    // Not the see-through helper windows that some programs lay over the whole screen.
    public static bool Solid(int exStyle)
    {
        if ((exStyle & Transparent) != 0) return false;
        return (exStyle & Layered) == 0 || (exStyle & (ToolWindow | NoActivate)) == 0;
    }

    static bool IsDesktopPart(IntPtr h)
    {
        var s = new StringBuilder(64);
        GetClassName(h, s, s.Capacity);
        string c = s.ToString();
        return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd";
    }
}

// One screen's video window behind the icons. It stays hidden until the first image is there, so nothing flashes black.
sealed class DeskWindow : Control
{
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);

    readonly DeskLayer layer;
    readonly Rectangle place;             // on the screen, in real pixels
    IVideoPlayer player;
    bool shown, paused, seen;   // seen: this video has had an image
    int startedAt;

    public DeskWindow(DeskLayer layer, Rectangle place)
    {
        this.layer = layer; this.place = place;
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Black;
        Visible = false;
        CreateHandle();
        layer.KeepOrder(Handle);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            if (layer == null) return cp;   // asked by the base class before the window is made
            Point p = layer.ToParent(place.Location);
            cp.Parent = layer.Parent;
            cp.X = p.X; cp.Y = p.Y; cp.Width = place.Width; cp.Height = place.Height;
            cp.Style = 0x40000000 | 0x04000000 | 0x02000000;   // WS_CHILD | WS_CLIPSIBLINGS | WS_CLIPCHILDREN, not visible yet
            cp.ExStyle = 0x08000000 | 0x00000004;              // never takes focus, tells its parent nothing
            if (layer.Raised) cp.ExStyle |= 0x00080000;        // 24H2: only layered windows are mixed in behind the icons
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (layer.Raised) SetLayeredWindowAttributes(Handle, 0, 255, 2);
    }

    public string PlayerName { get { return player != null ? player.Name : "Windows"; } }
    public bool Paused { get { return paused; } }
    // Also a video that ends, or is still busy after 20 seconds, without a single image (a damaged file).
    public bool Failed
    {
        get { return player != null && (player.Failed || (!seen && (player.Ended || unchecked(Environment.TickCount - startedAt) > 20000))); }
    }
    public bool Ended { get { return player != null && player.Ended; } }
    public Rectangle Place { get { return place; } }

    public void Play(string file)
    {
        if (player == null) player = VideoPlayers.CreateSilent(Handle);
        paused = false; seen = false; startedAt = Environment.TickCount;
        player.Play(file);
    }

    public void PlayAgain() { paused = false; if (player != null) player.Restart(); }

    // Called a few times per second: shows the window at the first image, pauses and goes on.
    public void Update(bool wantPause)
    {
        if (player == null || !player.Showing) return;   // a video that is still opening can't be paused yet
        seen = true;
        if (!shown) { ShowWindow(Handle, 8); shown = true; }
        if (wantPause == paused) return;
        paused = wantPause;
        if (paused) player.Pause(); else player.Resume();
    }

    public void KeepOrder() { layer.KeepOrder(Handle); }

    // The video goes away; the desktop picture is in sight again.
    public void Stop()
    {
        if (shown) { ShowWindow(Handle, 0); shown = false; layer.Redraw(); }
        if (player != null) { player.Dispose(); player = null; }
        paused = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && layer != null) Stop();
        base.Dispose(disposing);
    }
}
