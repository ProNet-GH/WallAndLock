// WallAndLock - the settings window.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

class MainForm : Form
{
    NumericUpDown minutes;
    CheckBox unlock, keep, syncDesk, syncLock, hideClock, battery, tray;
    TrackBar volume; Label volumeText; NumericUpDown maxMB, videoShare, videoReady;
    ComboBox lockFit;
    DataGridView screens;
    Label status;
    bool loading;
    Config loaded = new Config();

    // Column numbers of the screens table.
    const int ColName = 0, ColDeskOn = 1, ColDesk = 2, ColDeskPics = 3, ColLockOn = 4, ColLock = 5, ColLockPics = 6, ColRatio = 7, ColTol = 8;
    // The choices in the Desktop and Lock screen columns.
    const string LeaveAsIs = "Leave as is", Rotate = "Rotate", Fixed = "Fixed picture", WinDefault = "Windows default",
                 Off = "Off", SameMain = "Same as main screen";

    // What each row of the screens table holds besides its cells.
    class RowInfo
    {
        public string Id = "", Name = ""; public bool Main; public int W, H;
        public List<FolderCfg> Desk = new List<FolderCfg>(), Lock = new List<FolderCfg>();
        public string DeskPic = "", LockPic = "";
        // The main screen's row shows Windows' lock screen. Its own "while locked" settings (used when another
        // screen is made the main one) are kept here unchanged, so switching the main screen loses nothing.
        public string OwnLockMode = "off", OwnLockFixed = ""; public bool OwnLockOn = true;
        public List<FolderCfg> OwnLock = new List<FolderCfg>();
    }
    static RowInfo Info(DataGridViewRow r) { return (RowInfo)r.Tag; }
    static string Val(DataGridViewRow r, int col) { return Convert.ToString(r.Cells[col].Value); }

    public MainForm()
    {
        Text = "WallAndLock " + Program.Version + " – lock screen & desktop backgrounds";
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(1060, 510);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        StartPosition = FormStartPosition.CenterScreen;
        var tips = new ToolTip();

        // ---- settings shared by all screens ----
        AddLabel("Change pictures every", 12, 15, 150);
        minutes = new NumericUpDown(); minutes.SetBounds(165, 12, 70, 24);
        minutes.Minimum = 1; minutes.Maximum = 1440; minutes.Value = 30; Controls.Add(minutes);
        AddLabel("minutes", 240, 15, 60);
        unlock = AddCheck("Also change when I unlock", 320, 13); unlock.Checked = true;
        keep = AddCheck("Keep my pictures (undo changes by others)", 560, 13); keep.Checked = true;
        tips.SetToolTip(keep, "Checks every 10 seconds and puts your pictures back if something else changed them");

        AddLabel("Lock screen picture:", 12, 51, 150);
        lockFit = new ComboBox(); lockFit.DropDownStyle = ComboBoxStyle.DropDownList; lockFit.SetBounds(165, 48, 280, 24);
        lockFit.Items.AddRange(new object[] { "Fill screen (may cut edges)", "Show whole picture (adds black bars)" });
        lockFit.SelectedIndex = 0; Controls.Add(lockFit);

        syncDesk = AddCheck("Same desktop picture on all screens", 12, 85);
        syncLock = AddCheck("Same lock screen picture on all screens", 320, 85);
        tips.SetToolTip(syncDesk, "Every screen shows the same desktop picture, chosen by the main screen's row");
        tips.SetToolTip(syncLock, "While the PC is locked, every screen shows the main lock screen picture");
        syncDesk.CheckedChanged += delegate { UpdateRows(); if (!loading) SetStatus("Click Save & Apply to use the change."); };
        syncLock.CheckedChanged += delegate { UpdateRows(); if (!loading) SetStatus("Click Save & Apply to use the change."); };
        hideClock = AddCheck("Hide the clock on the main screen while locked", 470, 50);
        tips.SetToolTip(hideClock, "Covers the lock screen's clock and date with the picture. Press a key or click to see the PIN box; " +
                                   "the cover comes back after a minute without use. Needed for videos on the main screen.");
        hideClock.CheckedChanged += delegate { if (!loading) SetStatus("Click Save & Apply to use the change."); };

        battery = AddCheck("Pause videos on battery", 620, 85); battery.Checked = true;
        tips.SetToolTip(battery, "While the PC runs on battery, the lock screen shows pictures instead of videos");
        battery.CheckedChanged += delegate { if (!loading) SetStatus("Click Save & Apply to use the change."); };
        tray = AddCheck("Icon by the clock", 820, 85); tray.Checked = true;
        tips.SetToolTip(tray, "Next picture, pause, preview, and \"never show this again\" from an icon next to Windows' clock");
        tray.CheckedChanged += delegate { if (!loading) SetStatus("Click Save & Apply to use the change."); };

        // ---- videos while locked ----
        AddLabel("Videos:", 12, 125, 55);
        videoShare = new NumericUpDown(); videoShare.SetBounds(70, 122, 55, 24); videoShare.Minimum = 0; videoShare.Maximum = 100; videoShare.Increment = 10; videoShare.Value = 50;
        Controls.Add(videoShare);
        AddLabel("% of the time", 130, 125, 100);
        tips.SetToolTip(videoShare, "When a screen's lock screen folders hold both pictures and videos: how often a video plays instead of a picture " +
                                    "(0 = pictures only, 100 = videos only). A picture stays for the minutes set above; a video plays to its end.");
        AddLabel("Sound:", 245, 125, 50);
        volume = new TrackBar(); volume.SetBounds(295, 118, 165, 30); volume.Minimum = 0; volume.Maximum = 100;
        volume.TickFrequency = 10; volume.SmallChange = 5; volume.LargeChange = 10; volume.Value = 50; Controls.Add(volume);
        volumeText = AddLabel("50", 462, 125, 35);
        volume.ValueChanged += delegate { volumeText.Text = volume.Value == 0 ? "off" : volume.Value.ToString(); if (!loading) SetStatus("Click Save & Apply to use the change."); };
        tips.SetToolTip(volume, "The sound level videos play at while the PC is locked (0 = no sound)");
        AddLabel("Largest video:", 510, 125, 95);
        maxMB = new NumericUpDown(); maxMB.SetBounds(605, 122, 70, 24); maxMB.Minimum = 10; maxMB.Maximum = 10000; maxMB.Increment = 50; maxMB.Value = 100;
        Controls.Add(maxMB);
        AddLabel("MB", 680, 125, 30);
        AddLabel("Keep ready:", 718, 125, 82);
        videoReady = new NumericUpDown(); videoReady.SetBounds(800, 122, 45, 24); videoReady.Minimum = 1; videoReady.Maximum = 10; videoReady.Value = 3;
        Controls.Add(videoReady);
        AddLabel("videos", 848, 125, 50);
        tips.SetToolTip(videoReady, "Videos kept downloaded for each screen, so when one ends the next plays at once");
        tips.SetToolTip(maxMB, "Each video is copied to this PC (from OneDrive: downloaded) before it plays, so bigger videos are skipped");

        // ---- one row per screen ----
        var hdr = AddLabel("Screens", 12, 162, 1036);
        hdr.Font = new Font(Font, FontStyle.Bold);
        var hint = AddLabel("Each row is one screen. The buttons pick the folders " +
                            "(pictures and videos) or the picture. Untick On to show Windows' own picture for now (your choices are kept).", 12, 183, 1036);
        hint.ForeColor = Color.DimGray;
        hint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        screens = new DataGridView();
        screens.SetBounds(12, 207, 1036, 200);
        screens.AllowUserToAddRows = false; screens.AllowUserToDeleteRows = false; screens.AllowUserToResizeRows = false;
        screens.RowHeadersVisible = false; screens.BackgroundColor = SystemColors.Window;
        screens.EditMode = DataGridViewEditMode.EditOnEnter;
        screens.ScrollBars = ScrollBars.Both;
        screens.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        var sName = new DataGridViewTextBoxColumn(); sName.HeaderText = "Screen"; sName.ReadOnly = true;
        sName.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; sName.MinimumWidth = 120;
        var sDeskOn = new DataGridViewCheckBoxColumn(); sDeskOn.HeaderText = "On"; sDeskOn.Width = 36;
        sDeskOn.ToolTipText = "Untick: this screen's desktop shows Windows' own picture. Your choices are kept.";
        var sLockOn = new DataGridViewCheckBoxColumn(); sLockOn.HeaderText = "On"; sLockOn.Width = 36;
        sLockOn.ToolTipText = "Untick: this screen's lock screen is Windows' own. Your choices are kept.";
        var sDesk = new DataGridViewComboBoxColumn(); sDesk.HeaderText = "Desktop"; sDesk.Width = 115;
        sDesk.Items.AddRange(new object[] { LeaveAsIs, Rotate, Fixed });
        sDesk.ToolTipText = "The desktop background of this screen";
        var sDeskPics = new DataGridViewButtonColumn(); sDeskPics.HeaderText = "Desktop pictures"; sDeskPics.Width = 145;
        var sLock = new DataGridViewComboBoxColumn(); sLock.HeaderText = "Lock screen"; sLock.Width = 165;
        sLock.Items.AddRange(new object[] { Rotate, Fixed, WinDefault, Off, SameMain });
        sLock.ToolTipText = "What this screen shows while the PC is locked";
        var sLockPics = new DataGridViewButtonColumn(); sLockPics.HeaderText = "Lock pictures and videos"; sLockPics.Width = 170;
        var sRatio = new DataGridViewComboBoxColumn(); sRatio.HeaderText = "Aspect ratio"; sRatio.Width = 105;
        sRatio.Items.AddRange(new object[] { "Auto (screen)", "Any", "16:9", "16:10", "21:9", "4:3", "3:2", "9:16" });
        sRatio.ToolTipText = "Only use pictures of this shape (Auto = the shape of the screen)";
        var sTol = new DataGridViewTextBoxColumn(); sTol.HeaderText = "± %"; sTol.Width = 45;
        sTol.ToolTipText = "How far a picture's shape may differ, in percent";
        screens.Columns.AddRange(sName, sDeskOn, sDesk, sDeskPics, sLockOn, sLock, sLockPics, sRatio, sTol);
        screens.DataError += delegate(object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; };
        screens.CurrentCellDirtyStateChanged += delegate
        {
            if (screens.IsCurrentCellDirty) screens.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        // Choosing Rotate or Fixed picture opens the folder or picture choice right away, when none is set yet.
        screens.CellValueChanged += delegate(object s, DataGridViewCellEventArgs e)
        {
            if (loading || e.RowIndex < 0) return;
            if (e.ColumnIndex == ColDeskOn || e.ColumnIndex == ColLockOn)
            {
                UpdateRow(screens.Rows[e.RowIndex]);
                SetStatus(Info(screens.Rows[e.RowIndex]).Name + " changed. Click Save & Apply.");
                return;
            }
            if (e.ColumnIndex != ColDesk && e.ColumnIndex != ColLock) return;
            DataGridViewRow row = screens.Rows[e.RowIndex];
            bool desk = e.ColumnIndex == ColDesk;
            RowInfo i = Info(row);
            UpdateRow(row);
            string v = Val(row, e.ColumnIndex);
            bool none = v == Rotate ? (desk ? i.Desk : i.Lock).Count == 0 : v == Fixed && !File.Exists(desk ? i.DeskPic : i.LockPic);
            if (none) BeginInvoke((MethodInvoker)delegate { Choose(row, desk); });
            else SetStatus(i.Name + " changed. Click Save & Apply.");
        };
        screens.CellContentClick += delegate(object s, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            DataGridViewRow row = screens.Rows[e.RowIndex];
            if (e.ColumnIndex == ColDeskPics && !DeskSynced(row)) Choose(row, true);
            else if (e.ColumnIndex == ColLockPics && !LockSynced(row)) Choose(row, false);
        };
        Controls.Add(screens);
        try
        {
            int no = 1;
            foreach (Desktop.Mon m in Desktop.ListScreens())
            {
                var info = new RowInfo { Id = m.Id, Main = m.Main, W = m.W, H = m.H, Name = "Screen " + no++ };
                int r = screens.Rows.Add(info.Name + (m.Main ? " (main)" : "") + "  " + m.W + "×" + m.H, true, null, null, true, null, null, null, null);
                DataGridViewRow row = screens.Rows[r];
                row.Tag = info;
                // The main screen shows Windows' own lock screen; the others show WallAndLock's picture or stay black.
                var lc = (DataGridViewComboBoxCell)row.Cells[ColLock];
                lc.Items.Clear();
                if (m.Main) lc.Items.AddRange(Rotate, Fixed, WinDefault);
                else lc.Items.AddRange(Off, Rotate, Fixed, SameMain);
                loading = true;
                row.Cells[ColDesk].Value = LeaveAsIs;
                row.Cells[ColLock].Value = m.Main ? WinDefault : Off;
                row.Cells[ColRatio].Value = "Auto (screen)";
                row.Cells[ColTol].Value = "10";
                loading = false;
                if (m.Main) row.Cells[ColLock].ToolTipText = "Windows' own lock screen on the main screen";
                else row.Cells[ColLock].ToolTipText = "Windows leaves this screen black while locked. WallAndLock can show a picture on it (asks for administrator permission once).";
            }
        }
        catch (Exception ex) { loading = false; hdr.Text = "Screens: could not detect screens (" + ex.Message + ")"; }
        if (screens.Rows.Count < 2) { syncDesk.Enabled = false; syncLock.Enabled = false; }

        // ---- buttons and status ----
        var save = MakeButton("Save && Apply", 12, 422, 130);
        save.Font = new Font(Font, FontStyle.Bold);
        save.Click += delegate
        {
            if (!Apply()) return;
            Config c = Config.Load(Program.Cfg);
            bool rotates = c.mode == "rotate" || c.screens.Exists(delegate(ScreenCfg s) { return s.mode == "rotate" && s.folders.Count > 0; });
            RunWork(true, rotates ? "Saved. It now runs in the background, also after restarts."
                                  : "Saved. Your fixed pictures are set and stay after restarts.");
        };
        var test = MakeButton("Change now", 152, 422, 120);
        test.Click += delegate { TestNow(); };
        var log = MakeButton("Open log", 282, 422, 100);
        log.Click += delegate
        {
            string dl = Path.Combine(Program.Dir, "desktop.log"), txt = "";
            if (File.Exists(Program.Log)) txt += "LOCK SCREEN\n" + File.ReadAllText(Program.Log, Encoding.UTF8) + "\n";
            if (File.Exists(dl)) txt += "DESKTOP AND OTHER SCREENS\n" + File.ReadAllText(dl, Encoding.UTF8) + "\n";
            string ol = Path.Combine(Program.Dir, "online.log");
            if (File.Exists(ol)) txt += "ONLINE PICTURES\n" + File.ReadAllText(ol, Encoding.UTF8);
            if (txt.Length > 0) MessageBox.Show(this, txt, "Last run", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else SetStatus("No log yet. Click Change now first.");
        };
        var preview = MakeButton("Preview lock screen", 392, 422, 160);
        tips.SetToolTip(preview, "Shows for 5 seconds what your screens look like while the PC is locked (as last saved)");
        preview.Click += delegate
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(LockView.InstalledExe, "--preview") { UseShellExecute = false }); }
            catch (Exception ex) { SetStatus("The preview did not start: " + ex.Message); }
        };
        var hidden = MakeButton("Hidden pictures…", 562, 422, 150);
        hidden.Click += delegate { using (var f = new HiddenForm()) f.ShowDialog(this); };
        foreach (Button b in new[] { save, test, log, preview, hidden }) b.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        status = new Label(); status.UseMnemonic = false; status.SetBounds(12, 464, 1036, 40); status.ForeColor = Color.DimGray;
        status.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        Controls.Add(status);
        MinimumSize = Size;

        LoadConfig();
        StartBackground();
    }

    // Opening the window starts the background part again when it is not running (after "Close WallAndLock" in the
    // icon's menu, or a crash), so Save & Apply is only needed for changes. Only the installed copy does this.
    static void StartBackground()
    {
        var t = new Thread(delegate()
        {
            try
            {
                if (!File.Exists(Program.Cfg) || Guard.Running()) return;
                if (!string.Equals(Path.GetFullPath(Application.ExecutablePath), Path.GetFullPath(LockView.InstalledExe), StringComparison.OrdinalIgnoreCase)) return;
                if (!BackgroundTask.Needed(Config.Load(Program.Cfg))) return;
                string output;
                Program.RunWindows("schtasks.exe", "/Run /TN " + BackgroundTask.TaskName, out output);
            }
            catch { }
        });
        t.IsBackground = true;
        t.Start();
    }

    Label AddLabel(string text, int x, int y, int w)
    {
        var l = new Label(); l.Text = text; l.UseMnemonic = false; l.SetBounds(x, y, w, 20); Controls.Add(l); return l;
    }

    CheckBox AddCheck(string text, int x, int y)
    {
        var c = new CheckBox(); c.Text = text; c.AutoSize = true; c.Location = new Point(x, y); Controls.Add(c); return c;
    }

    Button MakeButton(string text, int x, int y, int w)
    {
        var b = new Button(); b.Text = text; b.SetBounds(x, y, w, 32); Controls.Add(b); return b;
    }

    void SetStatus(string s) { status.Text = s; }

    // With "Same … on all screens" ticked, the other screens follow the main screen's row.
    bool DeskSynced(DataGridViewRow r) { return !Info(r).Main && syncDesk.Checked; }
    bool LockSynced(DataGridViewRow r) { return !Info(r).Main && syncLock.Checked; }

    // Text of a pictures button: the folders or the picture of the choice next to it.
    static string PicsText(string mode, List<FolderCfg> folders, string pic)
    {
        if (mode == Rotate) return folders.Count == 0 ? "Choose folders…" : (folders.Exists(f => Online.Is(f.path)) ? (folders.Count == 1 ? "1 online source" : folders.Count + " sources") : folders.Count == 1 ? "1 folder" : folders.Count + " folders");
        if (mode == Fixed) return File.Exists(pic ?? "") ? Path.GetFileName(pic) : "Choose picture…";
        return "—";
    }

    static string PicsTip(string mode, List<FolderCfg> folders, string pic)
    {
        if (mode == Rotate)
        {
            var l = new List<string>();
            foreach (FolderCfg f in folders) l.Add(Online.Label(f.path));
            return l.Count == 0 ? "Click to choose the folders" : string.Join("\n", l.ToArray());
        }
        if (mode == Fixed) return File.Exists(pic ?? "") ? pic : "Click to choose the picture";
        return "";
    }

    void UpdateRow(DataGridViewRow r)
    {
        RowInfo i = Info(r);
        bool ds = DeskSynced(r), ls = LockSynced(r);
        bool don = On(r, ColDeskOn), lon = On(r, ColLockOn);
        r.Cells[ColDeskOn].ReadOnly = ds; r.Cells[ColLockOn].ReadOnly = ls;
        r.Cells[ColDesk].ReadOnly = ds;
        r.Cells[ColDesk].Style.ForeColor = ds || !don ? SystemColors.GrayText : Color.Empty;
        r.Cells[ColDeskPics].Style.ForeColor = ds || !don ? SystemColors.GrayText : Color.Empty;
        r.Cells[ColLockPics].Style.ForeColor = ls || !lon ? SystemColors.GrayText : Color.Empty;
        r.Cells[ColDeskPics].Value = ds ? "Same as main screen" : (don ? "" : "Off – ") + PicsText(Val(r, ColDesk), i.Desk, i.DeskPic);
        r.Cells[ColDeskPics].ToolTipText = ds ? "\"Same desktop picture on all screens\" is ticked" : PicsTip(Val(r, ColDesk), i.Desk, i.DeskPic);
        r.Cells[ColLock].ReadOnly = ls;
        r.Cells[ColLock].Style.ForeColor = ls || !lon ? SystemColors.GrayText : Color.Empty;
        r.Cells[ColLockPics].Value = ls ? "Same as main screen" : (lon ? "" : "Off – ") + PicsText(Val(r, ColLock), i.Lock, i.LockPic);
        r.Cells[ColLockPics].ToolTipText = ls ? "\"Same lock screen picture on all screens\" is ticked" : PicsTip(Val(r, ColLock), i.Lock, i.LockPic);
    }

    static bool On(DataGridViewRow r, int col) { return !(r.Cells[col].Value is bool) || (bool)r.Cells[col].Value; }

    void UpdateRows() { foreach (DataGridViewRow r in screens.Rows) UpdateRow(r); }

    // Opens the folder list (Rotate) or the picture choice (Fixed picture) for one side of a row.
    void Choose(DataGridViewRow row, bool desk)
    {
        RowInfo i = Info(row);
        string v = Val(row, desk ? ColDesk : ColLock);
        if (v == Rotate)
        {
            string title = (desk ? "Desktop folders – " : "Lock screen folders – ") + i.Name;
            string hint = desk ? "Pictures for the desktop background of " + i.Name + "."
                        : i.Main ? "Pictures for Windows' lock screen on " + i.Name + " (the main screen). Videos in these folders play too while " +
                                   "\"Hide the clock\" is ticked (up to " + maxMB.Value + " MB)."
                        : "Pictures and videos " + i.Name + " shows while the PC is locked (videos up to " + maxMB.Value + " MB).";
            using (var dlg = new FolderListForm(title, hint, desk ? i.Desk : i.Lock))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (desk) i.Desk = dlg.Result; else i.Lock = dlg.Result;
            }
        }
        else if (v == Fixed)
        {
            using (var d = new OpenFileDialog())
            {
                d.Title = (desk ? "Choose the desktop picture for " : "Choose the lock screen picture for ") + i.Name;
                d.Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp" + (Desktop.WicCanOpen(".heic") ? ";*.heic;*.heif" : "") + (Desktop.WicCanOpen(".webp") ? ";*.webp" : "") + (Desktop.WicCanOpen(".avif") ? ";*.avif" : "");
                string cur = desk ? i.DeskPic : i.LockPic;
                string od = Environment.GetEnvironmentVariable("OneDrive");
                if (File.Exists(cur ?? "")) d.InitialDirectory = Path.GetDirectoryName(cur);
                else if (!string.IsNullOrEmpty(od) && Directory.Exists(od)) d.InitialDirectory = od;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (desk) i.DeskPic = d.FileName; else i.LockPic = d.FileName;
            }
        }
        else return;
        UpdateRow(row);
        SetStatus(i.Name + " changed. Click Save & Apply.");
    }

    static List<FolderCfg> Copy(List<FolderCfg> l)
    {
        var c = new List<FolderCfg>();
        if (l != null) foreach (FolderCfg f in l) if (f != null && !string.IsNullOrEmpty(f.path)) c.Add(new FolderCfg { path = f.path, subfolders = f.subfolders });
        return c;
    }

    bool savedLockView;

    void LoadConfig()
    {
        loading = true;
        try
        {
            bool exists = File.Exists(Program.Cfg);
            Config c = Config.LoadAll(Program.Cfg);   // the choices as saved, also of a side that is switched off
            loaded = c;
            if (!File.Exists(LockView.InstalledExe))
            {
                SetStatus("WallAndLock is not installed. Run WallAndLockSetup.exe first.");
                return;
            }
            if (!exists) { SetStatus("Choose what each screen shows, set the time, then click Save & Apply."); return; }

            minutes.Value = Math.Max(1, Math.Min(1440, c.interval));
            unlock.Checked = c.unlock;
            keep.Checked = c.keep;
            lockFit.SelectedIndex = c.lockfit == "fit" ? 1 : 0;
            syncDesk.Checked = c.syncDesktop && syncDesk.Enabled;
            syncLock.Checked = c.syncLock && syncLock.Enabled;
            hideClock.Checked = c.hideClock;
            battery.Checked = c.batteryPause;
            tray.Checked = c.tray;
            volume.Value = Math.Max(0, Math.Min(100, c.videoVolume));
            maxMB.Value = Math.Max(maxMB.Minimum, Math.Min(maxMB.Maximum, c.videoMaxMB));
            videoShare.Value = Math.Max(0, Math.Min(100, c.videoShare));
            videoReady.Value = Math.Max(1, Math.Min(10, c.videoReady));
            foreach (DataGridViewRow r in screens.Rows)
            {
                RowInfo info = Info(r);
                ScreenCfg s = c.screens.Find(delegate(ScreenCfg x) { return x.id == info.Id; });
                if (s != null)
                {
                    r.Cells[ColDesk].Value = s.mode == "fixed" ? Fixed : s.mode == "rotate" ? Rotate : LeaveAsIs;
                    r.Cells[ColRatio].Value = s.ratio == "auto" ? "Auto (screen)" : s.ratio == "any" ? "Any" : s.ratio;
                    r.Cells[ColTol].Value = s.tolerance.ToString();
                    info.DeskPic = s.fixedPicture ?? "";
                    info.Desk = Copy(s.folders);
                    r.Cells[ColDeskOn].Value = s.deskOn;
                    if (!info.Main)
                    {
                        r.Cells[ColLockOn].Value = s.lockOn;
                        r.Cells[ColLock].Value = s.lockMode == "rotate" ? Rotate : s.lockMode == "fixed" ? Fixed : s.lockMode == "main" ? SameMain : Off;
                        info.Lock = Copy(s.lockFolders);
                        info.LockPic = s.lockFixed ?? "";
                    }
                    else
                    {
                        info.OwnLockMode = string.IsNullOrEmpty(s.lockMode) ? "off" : s.lockMode;
                        info.OwnLockOn = s.lockOn;
                        info.OwnLock = Copy(s.lockFolders);
                        info.OwnLockFixed = s.lockFixed ?? "";
                    }
                }
                if (info.Main)
                {
                    // The main screen's lock screen is Windows' own (kept in the top of settings.json).
                    r.Cells[ColLock].Value = c.mode == "fixed" ? Fixed : c.mode == "default" ? WinDefault : Rotate;
                    info.Lock = Copy(c.folders);
                    info.LockPic = c.fixedPicture ?? "";
                    r.Cells[ColLockOn].Value = c.lockOn;
                }
            }
            UpdateRows();
            // The task for the other screens while locked: also check that it is really there (a reinstall may have removed it).
            savedLockView = File.Exists(LockView.LockMarker) && LockView.TaskExists();
            SetStatus(c.IsEmpty() ? "Choose what each screen shows, set the time, then click Save & Apply." : "Current settings loaded.");
        }
        finally { loading = false; UpdateRows(); }
    }

    static string ModeOf(string v) { return v == Fixed ? "fixed" : v == Rotate ? "rotate" : "leave"; }
    static string LockModeOf(string v) { return v == Rotate ? "rotate" : v == Fixed ? "fixed" : v == SameMain ? "main" : "off"; }

    bool Apply()
    {
        screens.EndEdit();
        // Check every choice that is used; a Rotate without folders is allowed, but said once.
        var warn = new List<string>();
        foreach (DataGridViewRow r in screens.Rows)
        {
            RowInfo i = Info(r);
            string d = Val(r, ColDesk), l = Val(r, ColLock);
            bool deskUsed = !DeskSynced(r), lockUsed = !LockSynced(r);
            if ((deskUsed && d == Fixed && !File.Exists(i.DeskPic)) || (lockUsed && l == Fixed && !File.Exists(i.LockPic)))
            {
                MessageBox.Show(this, i.Name + " is set to \"Fixed picture\" without a picture.\n\nClick Choose picture… in its row first.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            if (deskUsed && d == Rotate && i.Desk.Count == 0) warn.Add(i.Name + ": the desktop stays as it is");
            if (lockUsed && l == Rotate && i.Lock.Count == 0)
                warn.Add(i.Name + (i.Main ? ": the lock screen shows the Windows default picture" : ": shows the main lock screen picture while locked"));
        }
        if (warn.Count > 0 &&
            MessageBox.Show(this, "Some screens are set to Rotate but have no folders yet:\n\n• " + string.Join("\n• ", warn.ToArray()) +
                "\n\nClick Choose folders… in the screen's row to add folders. Save anyway?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return false;
        try
        {
            if (!File.Exists(LockView.InstalledExe))
            {
                MessageBox.Show(this, "WallAndLock is not installed yet.\n\nRun WallAndLockSetup.exe first, then open WallAndLock from the Start menu.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            Directory.CreateDirectory(Program.Dir);
            var c = new Config();
            c.interval = (int)minutes.Value;
            c.unlock = unlock.Checked;
            c.lockfit = lockFit.SelectedIndex == 1 ? "fit" : "fill";
            c.keep = keep.Checked;
            c.syncDesktop = syncDesk.Checked;
            c.syncLock = syncLock.Checked;
            c.hideClock = hideClock.Checked;
            c.batteryPause = battery.Checked;
            c.tray = tray.Checked;
            c.videoVolume = volume.Value;
            c.videoMaxMB = (int)maxMB.Value;
            c.videoShare = (int)videoShare.Value;
            c.videoReady = (int)videoReady.Value;
            c.lockview = c.hideClock;   // the clock cover also needs the lock screen viewer (more screens are added below)
            c.settingsVersion = 3;
            // Windows' own lock screen (main screen): from the main screen's row.
            c.mode = loaded.mode; c.fixedPicture = loaded.fixedPicture; c.folders = Copy(loaded.folders);
            c.ratio = loaded.ratio; c.tolerance = loaded.tolerance; c.lockOn = loaded.lockOn;
            foreach (DataGridViewRow r in screens.Rows)
            {
                RowInfo info = Info(r);
                string ra = Val(r, ColRatio);
                if (ra.Length == 0) ra = "Auto (screen)";
                int t; if (!int.TryParse(Val(r, ColTol), out t)) t = 10;
                t = Math.Max(1, Math.Min(50, t));
                string ratio = ra.StartsWith("Auto") ? "auto" : ra == "Any" ? "any" : ra;
                var sc = new ScreenCfg
                {
                    mode = ModeOf(Val(r, ColDesk)),
                    ratio = ratio,
                    tolerance = t,
                    fixedPicture = info.DeskPic ?? "",
                    id = info.Id,
                    folders = Copy(info.Desk),
                    lockMode = info.Main ? info.OwnLockMode : LockModeOf(Val(r, ColLock)),
                    lockFixed = info.Main ? info.OwnLockFixed : info.LockPic ?? "",
                    lockFolders = info.Main ? Copy(info.OwnLock) : Copy(info.Lock),
                    deskOn = On(r, ColDeskOn),
                    lockOn = info.Main ? info.OwnLockOn : On(r, ColLockOn)
                };
                sc.lockShow = sc.lockMode != "off";
                c.screens.Add(sc);
                if (info.Main)
                {
                    string l = Val(r, ColLock);
                    c.mode = l == Fixed ? "fixed" : l == Rotate && info.Lock.Count > 0 ? "rotate" : "default";
                    c.fixedPicture = info.LockPic ?? "";
                    c.folders = Copy(info.Lock);
                    c.lockOn = On(r, ColLockOn);
                    // The lock screen uses the main screen's aspect ratio; Auto = the screen's own shape.
                    c.ratio = ratio == "auto" ? info.W + ":" + info.H : ratio;
                    c.tolerance = t;
                }
            }
            // Screens that are not connected right now keep their settings.
            foreach (ScreenCfg s in loaded.screens)
                if (!c.screens.Exists(delegate(ScreenCfg x) { return x.id == s.id; })) c.screens.Add(s);
            foreach (DataGridViewRow r in screens.Rows)
            {
                if (Info(r).Main) continue;
                ScreenCfg sc = c.screens.Find(delegate(ScreenCfg x) { return x.id == Info(r).Id; });
                if (sc.LockUse(c) != "off") c.lockview = true;
            }
            try { c.Save(Program.Cfg); }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show(this, "Windows did not allow saving " + Program.Cfg + ".\n\nRun WallAndLockSetup.exe again to repair the installation.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            loaded = c;
            Program.WriteScript();

            // "Show pictures and videos on other screens while locked" needs a task that runs as SYSTEM,
            // so Windows asks for administrator permission only when this changes (or the task went missing).
            bool lv = c.lockview;
            if (!lv) { try { File.Delete(LockView.ImageFile(Program.Dir)); } catch { } }
            if (lv != savedLockView)
            {
                if (!LockView.RunElevated("--locktask " + (lv ? "on" : "off")))
                {
                    MessageBox.Show(this, "The setting for the other screens while locked was not changed.\n\nClick Save & Apply again and choose Yes when Windows asks for permission.",
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return false;
                }
                savedLockView = lv;
            }
            string error = BackgroundTask.Update(c);
            if (error != null)
            {
                MessageBox.Show(this, "Could not create the scheduled task:\n\n" + error, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    void TestNow()
    {
        if (!Apply()) return;
        RunWork(true, "Done. Press Windows key + L to see the lock screen.");
    }

    // Save & Apply / Change now: the background part does the change (picking, downloading), so the window never
    // waits. Only when no background part runs (nothing set to change by itself) is it done here - still without
    // blocking the window.
    void RunWork(bool lockToo, string doneMsg)
    {
        SetStatus("Saved. Starting the change…");
        var t = new Thread(delegate()
        {
            if (!Program.OneDriveReady(Config.Load(Program.Cfg), null))
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    SetStatus("Saved, but OneDrive is closed, so the pictures and videos were not changed. Start OneDrive, then click Change now.");
                });
                return;
            }
            bool guard = false;
            for (int i = 0; i < 25 && !(guard = Guard.Running()); i++) Thread.Sleep(200);   // it may just be starting
            if (guard)
            {
                try { File.WriteAllText(Guard.ChangeRequestFile, lockToo ? "lock" : "desk"); }
                catch { guard = false; }
            }
            if (guard)
            {
                BeginInvoke((MethodInvoker)delegate { SetStatus(doneMsg + "  (The new pictures and videos arrive in the background in a moment.)"); });
                return;
            }
            BeginInvoke((MethodInvoker)delegate { SetStatus("Changing pictures… (downloading from OneDrive)"); });
            int rc = lockToo ? Program.Rotate() : 0;
            Program.MarkRun();
            if (!Desktop.Apply(true, false)) rc = 1;
            BeginInvoke((MethodInvoker)delegate { SetStatus(rc == 0 ? doneMsg : "Something went wrong. Click Open log."); });
        });
        t.IsBackground = true;
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

}
