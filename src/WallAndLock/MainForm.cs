// WallAndLock - the settings window: what its choices do (how it is built: MainForm.Window.cs).
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class MainForm : Form
{
    bool loading;
    Config loaded = new Config();

    // Column numbers of the screens table.
    const int ColName = 0, ColDeskOn = 1, ColDesk = 2, ColDeskPics = 3, ColLockOn = 4, ColLock = 5, ColLockPics = 6, ColRatio = 7, ColTol = 8;
    // The choices in the table, as they are saved in settings.json. Shown by their texts "choice.…".
    const string LeaveAsIs = "leave", Rotate = "rotate", Fixed = "fixed", WinDefault = "default", Off = "off", SameMain = "main",
                 Auto = "auto", AnyShape = "any";

    // What each row of the screens table holds besides its cells.
    class RowInfo
    {
        public string Id = ""; public bool Main; public int No, W, H;
        public string Name { get { return Texts.Get("main.screen", No); } }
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
        BuildWindow();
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
                SayChanged(Info(screens.Rows[e.RowIndex]));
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
            else SayChanged(i);
        };
        screens.CellContentClick += delegate(object s, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            DataGridViewRow row = screens.Rows[e.RowIndex];
            if (e.ColumnIndex == ColDeskPics && !DeskSynced(row)) Choose(row, true);
            else if (e.ColumnIndex == ColLockPics && !LockSynced(row)) Choose(row, false);
        };
        // Enter on a pictures button opens it, like a click or the space bar.
        screens.KeyDown += delegate(object s, KeyEventArgs e)
        {
            DataGridViewCell cell = screens.CurrentCell;
            if (e.KeyCode != Keys.Enter || cell == null) return;
            bool desk = cell.ColumnIndex == ColDeskPics;
            if (!desk && cell.ColumnIndex != ColLockPics) return;
            e.Handled = true;
            if (!(desk ? DeskSynced(cell.OwningRow) : LockSynced(cell.OwningRow))) Choose(cell.OwningRow, desk);
        };
        try
        {
            int no = 1;
            foreach (Desktop.Mon m in Desktop.ListScreens())
            {
                var info = new RowInfo { Id = m.Id, Main = m.Main, W = m.W, H = m.H, No = no++ };
                int r = screens.Rows.Add("", true, null, null, true, null, null, null, null);
                DataGridViewRow row = screens.Rows[r];
                row.Tag = info;
                // The main screen shows Windows' own lock screen; the others show WallAndLock's picture or stay black.
                var lc = (DataGridViewComboBoxCell)row.Cells[ColLock];
                lc.Items.Clear();
                lc.Items.AddRange(m.Main ? Choice.List(Rotate, Fixed, WinDefault) : Choice.List(Off, Rotate, Fixed, SameMain));
                loading = true;
                row.Cells[ColDesk].Value = LeaveAsIs;
                row.Cells[ColLock].Value = m.Main ? WinDefault : Off;
                row.Cells[ColRatio].Value = Auto;
                row.Cells[ColTol].Value = "10";
                loading = false;
            }
        }
        catch (Exception ex) { loading = false; string why = ex.Message; Say(delegate { heading.Text = Texts.Get("main.screens.error", why); }); }
        if (screens.Rows.Count < 2) { syncDesk.Enabled = false; syncLock.Enabled = false; }

        LoadConfig();
        FitTexts();
        Resize += delegate { if (WindowState != FormWindowState.Minimized) PlaceAll(); };
        StartBackground();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == CloseWindow.Message) Application.Exit();   // also closes a list or question that is open on top of this window
        else base.WndProc(ref m);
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

    void SaveAndApply()
    {
        if (!Apply()) return;
        Config c = Config.Load(Program.Cfg);
        bool rotates = c.mode == "rotate" || c.screens.Exists(delegate(ScreenCfg s) { return s.mode == "rotate" && s.folders.Count > 0; });
        RunWork(Guard.Saved, Texts.Get(rotates ? "status.savedRotates" : "status.savedFixed"));
    }

    void ShowLog()
    {
        string dl = Path.Combine(Program.Dir, "desktop.log"), txt = "";
        if (File.Exists(Program.Log)) txt += "LOCK SCREEN\n" + File.ReadAllText(Program.Log, Encoding.UTF8) + "\n";
        if (File.Exists(dl)) txt += "DESKTOP AND OTHER SCREENS\n" + File.ReadAllText(dl, Encoding.UTF8) + "\n";
        string vl = Path.Combine(Program.Dir, "deskvideo.log");
        if (File.Exists(vl)) txt += "VIDEOS ON THE DESKTOP\n" + LastLines(vl, 10) + "\n";
        string ol = Path.Combine(Program.Dir, "online.log");
        if (File.Exists(ol)) txt += "ONLINE PICTURES\n" + File.ReadAllText(ol, Encoding.UTF8);
        if (txt.Length > 0) Notice.Show(this, txt, Texts.Get("main.log.title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        else SetStatus(Texts.Get("status.noLog"));
    }

    void ShowPreview()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(LockView.InstalledExe, "--preview") { UseShellExecute = false }); }
        catch (Exception ex) { SetStatus(Texts.Get("status.previewFailed", ex.Message)); }
    }

    void SayChanged(RowInfo i) { SetStatus(Texts.Get("status.screenChanged", i.Name)); }
    void SetStatus(string s) { status.Text = s; }

    // With "Same … on all screens" ticked, the other screens follow the main screen's row.
    bool DeskSynced(DataGridViewRow r) { return !Info(r).Main && syncDesk.Checked; }
    bool LockSynced(DataGridViewRow r) { return !Info(r).Main && syncLock.Checked; }

    // Text of a pictures button: the folders or the picture of the choice next to it.
    static string PicsText(string mode, List<FolderCfg> folders, string pic)
    {
        if (mode == Rotate)
            return folders.Count == 0 ? Texts.Get("table.chooseFolders")
                 : Texts.Count(folders.Exists(f => Online.Is(f.path)) ? "table.online" : "table.folders", folders.Count);
        if (mode == Fixed) return File.Exists(pic ?? "") ? Path.GetFileName(pic) : Texts.Get("table.choosePicture");
        return "—";
    }

    static string LastLines(string file, int count)
    {
        string[] all = File.ReadAllLines(file, Encoding.UTF8);
        int from = Math.Max(0, all.Length - count);
        return string.Join("\n", all, from, all.Length - from) + "\n";
    }

    static string PicsTip(string mode, List<FolderCfg> folders, string pic)
    {
        if (mode == Rotate)
        {
            var l = new List<string>();
            foreach (FolderCfg f in folders) l.Add(Online.Label(f.path));
            return l.Count == 0 ? Texts.Get("table.chooseFolders.tip") : string.Join("\n", l.ToArray());
        }
        if (mode == Fixed) return File.Exists(pic ?? "") ? pic : Texts.Get("table.choosePicture.tip");
        return "";
    }

    void UpdateRow(DataGridViewRow r)
    {
        RowInfo i = Info(r);
        r.Cells[ColName].Value = Texts.Get(i.Main ? "main.screen.main" : "main.screen", i.No) + "  " + Texts.InOrder(i.W + "×" + i.H);
        r.Cells[ColLock].ToolTipText = Texts.Get(i.Main ? "table.lock.main.tip" : "table.lock.other.tip");
        bool ds = DeskSynced(r), ls = LockSynced(r);
        bool don = On(r, ColDeskOn), lon = On(r, ColLockOn);
        r.Cells[ColDeskOn].ReadOnly = ds; r.Cells[ColLockOn].ReadOnly = ls;
        r.Cells[ColDesk].ReadOnly = ds;
        r.Cells[ColDesk].Style.ForeColor = ds || !don ? SystemColors.GrayText : Color.Empty;
        r.Cells[ColDeskPics].Style.ForeColor = ds || !don ? SystemColors.GrayText : Color.Empty;
        r.Cells[ColLockPics].Style.ForeColor = ls || !lon ? SystemColors.GrayText : Color.Empty;
        r.Cells[ColDeskPics].Value = PicsCell(ds, don, PicsText(Val(r, ColDesk), i.Desk, i.DeskPic));
        r.Cells[ColDeskPics].ToolTipText = ds ? Texts.Get("table.syncDesk.tip") : PicsTip(Val(r, ColDesk), i.Desk, i.DeskPic);
        r.Cells[ColLock].ReadOnly = ls;
        r.Cells[ColLock].Style.ForeColor = ls || !lon ? SystemColors.GrayText : Color.Empty;
        r.Cells[ColLockPics].Value = PicsCell(ls, lon, PicsText(Val(r, ColLock), i.Lock, i.LockPic));
        r.Cells[ColLockPics].ToolTipText = ls ? Texts.Get("table.syncLock.tip") : PicsTip(Val(r, ColLock), i.Lock, i.LockPic);
    }

    static string PicsCell(bool synced, bool on, string text)
    {
        return synced ? Texts.Get("choice.main") : on ? text : Texts.Get("table.off", text);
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
            string side = desk ? "ask.deskFolders" : "ask.lockFolders";
            string title = Texts.Get(side, i.Name);
            string hint = Texts.Get(desk || !i.Main ? side + ".hint" : "ask.mainLockFolders.hint", i.Name, maxMB.Value);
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
                d.Title = Texts.Get(desk ? "ask.deskPicture" : "ask.lockPicture", i.Name);
                d.Filter = Texts.Get("ask.pictures") + "|*.jpg;*.jpeg;*.png;*.bmp" + (Desktop.WicCanOpen(".heic") ? ";*.heic;*.heif" : "") + (Desktop.WicCanOpen(".webp") ? ";*.webp" : "") + (Desktop.WicCanOpen(".avif") ? ";*.avif" : "");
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
        SayChanged(i);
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
                SetStatus(Texts.Get("status.notInstalled"));
                return;
            }
            if (!exists) { SetStatus(Texts.Get("status.choose")); return; }
            if (Config.Unreadable(Program.Cfg)) { SetStatus(Texts.Get("status.unreadable")); return; }

            minutes.Value = Math.Max(1, Math.Min(1440, c.interval));
            unlock.Checked = c.unlock;
            keep.Checked = c.keep;
            lockFit.SelectedIndex = c.lockfit == "fit" ? 1 : 0;
            syncDesk.Checked = c.syncDesktop && syncDesk.Enabled;
            syncLock.Checked = c.syncLock && syncLock.Enabled;
            hideClock.Checked = c.hideClock;
            battery.Checked = c.batteryPause;
            night.Checked = c.night;
            nightFrom.Text = c.nightFrom; nightTo.Text = c.nightTo;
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
                    r.Cells[ColRatio].Value = s.ratio;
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
            savedLockView = File.Exists(LockView.LockMarker) && LockView.TaskExists(LockView.TaskName);
            // Kept settings after installing again: Windows does not run the background parts yet.
            bool off = c.lockview && !savedLockView || BackgroundTask.Needed(c) && !LockView.TaskExists(BackgroundTask.TaskName);
            SetStatus(Texts.Get(c.IsEmpty() ? "status.choose" : off ? "status.back" : "status.loaded"));
        }
        finally { loading = false; UpdateRows(); }
    }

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
                Notice.Show(this, Texts.Get("ask.noPicture", i.Name),
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            if (deskUsed && d == Rotate && i.Desk.Count == 0) warn.Add(Texts.Get("ask.noFolders.desk", i.Name));
            if (lockUsed && l == Rotate && i.Lock.Count == 0)
                warn.Add(Texts.Get(i.Main ? "ask.noFolders.mainLock" : "ask.noFolders.lock", i.Name));
        }
        if (warn.Count > 0 &&
            Notice.Show(this, Texts.Get("ask.noFolders", "• " + string.Join("\n• ", warn.ToArray())), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return false;
        try
        {
            if (!File.Exists(LockView.InstalledExe))
            {
                Notice.Show(this, Texts.Get("ask.notInstalled"),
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
            c.night = night.Checked;
            c.nightFrom = nightFrom.Text; c.nightTo = nightTo.Text;
            c.tray = tray.Checked;
            c.videoVolume = volume.Value;
            c.videoMaxMB = (int)maxMB.Value;
            c.videoShare = (int)videoShare.Value;
            c.videoReady = (int)videoReady.Value;
            c.lockview = c.hideClock;   // the clock cover also needs the lock screen viewer (more screens are added below)
            c.settingsVersion = Config.Newest;
            // Windows' own lock screen (main screen): from the main screen's row.
            c.mode = loaded.mode; c.fixedPicture = loaded.fixedPicture; c.folders = Copy(loaded.folders);
            c.ratio = loaded.ratio; c.tolerance = loaded.tolerance; c.lockOn = loaded.lockOn;
            foreach (DataGridViewRow r in screens.Rows)
            {
                RowInfo info = Info(r);
                string ratio = Val(r, ColRatio);
                if (ratio.Length == 0) ratio = Auto;
                int t; if (!int.TryParse(Val(r, ColTol), out t)) t = 10;
                t = Math.Max(1, Math.Min(50, t));
                var sc = new ScreenCfg
                {
                    mode = Val(r, ColDesk),
                    ratio = ratio,
                    tolerance = t,
                    fixedPicture = info.DeskPic ?? "",
                    id = info.Id,
                    folders = Copy(info.Desk),
                    lockMode = info.Main ? info.OwnLockMode : Val(r, ColLock),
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
                    c.ratio = ratio == Auto ? info.W + ":" + info.H : ratio;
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
            try { Directory.CreateDirectory(Program.Dir); c.Save(Program.Cfg); }
            catch (UnauthorizedAccessException)
            {
                Notice.Show(this, Texts.Get("ask.notSaved", Program.Cfg),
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
                    Notice.Show(this, Texts.Get("ask.noPermission"),
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return false;
                }
                savedLockView = lv;
            }
            string error = BackgroundTask.Update(c);
            if (error != null)
            {
                Notice.Show(this, Texts.Get("ask.noTask", error), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            Notice.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    void TestNow()
    {
        if (!Apply()) return;
        RunWork(Guard.ByHand, Texts.Get("status.done"));
    }

    // Save & Apply / Change now: the background part does the change (picking, downloading), so the window never
    // waits. Only when no background part runs (nothing set to change by itself) is it done here - still without
    // blocking the window.
    void RunWork(string why, string doneMsg)
    {
        SetStatus(Texts.Get("status.starting"));
        var t = new Thread(delegate()
        {
            if (!Program.OneDriveReady(Config.Load(Program.Cfg), null))
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    SetStatus(Texts.Get("status.oneDriveClosed"));
                });
                return;
            }
            bool guard = false;
            for (int i = 0; i < 25 && !(guard = Guard.Running()); i++) Thread.Sleep(200);   // it may just be starting
            if (guard)
            {
                try { Guard.RequestChange(why); }
                catch { guard = false; }
            }
            if (guard)
            {
                BeginInvoke((MethodInvoker)delegate { SetStatus(Texts.Get("status.arriving", doneMsg)); });
                return;
            }
            BeginInvoke((MethodInvoker)delegate { SetStatus(Texts.Get("status.changing")); });
            NightTime.Mark = "";   // no background part, so no night time
            int rc = Program.Rotate();
            Program.MarkRun();
            if (!Desktop.Apply(true, false)) rc = 1;
            BeginInvoke((MethodInvoker)delegate { SetStatus(rc == 0 ? doneMsg : Texts.Get("status.wrong")); });
        });
        t.IsBackground = true;
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

}
