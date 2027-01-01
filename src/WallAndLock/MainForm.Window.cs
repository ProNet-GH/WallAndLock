// WallAndLock - how the settings window is built: its rows, table and buttons, with room for every language.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

partial class MainForm : Form
{
    const int Edge = 12, TableHeight = 215, UnderTable = 103;

    readonly ToolTip tips = new ToolTip();
    // Everything that puts a text on the window; run again when another language is chosen.
    readonly List<MethodInvoker> texts = new List<MethodInvoker>();
    readonly FlowLayoutPanel firstRow = new FlowLayoutPanel(), otherRows = new FlowLayoutPanel();
    ComboBox language;
    Label heading, hint;
    Button[] buttons;

    NumericUpDown minutes, maxMB, videoShare, videoReady;
    CheckBox unlock, keep, syncDesk, syncLock, hideClock, battery, tray, night;
    DateTimePicker nightFrom, nightTo;
    TrackBar volume; Label volumeText;
    ComboBox lockFit;
    DataGridView screens;
    Label status;

    void Say(MethodInvoker put) { put(); texts.Add(put); }
    void Say(Control c, string key) { Say(delegate { c.Text = Texts.Get(key); }); }
    void Tip(Control c, string key) { Say(delegate { tips.SetToolTip(c, Texts.Get(key)); }); }

    void BuildWindow()
    {
        Say(delegate { Text = Texts.Get("main.title", Program.Version); });
        Say(delegate { Mirror.Apply(this); Font = UiFont.Make(9.5f); });
        ClientSize = new Size(1060, 510);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        StartPosition = FormStartPosition.CenterScreen;

        BuildSettings();
        BuildTable();
        BuildButtons();
        language = Language.Menu(delegate
        {
            screens.EndEdit();
            foreach (MethodInvoker put in texts) put();
            UpdateRows();
            SetStatus("");
            FitTexts();
        });
        language.TabIndex = 0;
        Controls.Add(language);
    }

    // ---- settings shared by all screens ----
    void BuildSettings()
    {
        Controls.Add(firstRow); Controls.Add(otherRows);
        minutes = Number(70, 1, 1440, 1, 30);
        Group(firstRow, MakeLabel("main.every"), minutes, MakeLabel("main.minutes"));
        unlock = AddCheck(firstRow, "main.unlock", null, true);
        keep = AddCheck(firstRow, "main.keep", "main.keep.tip", true);

        lockFit = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        Say(delegate
        {
            int at = Math.Max(0, lockFit.SelectedIndex);
            lockFit.Items.Clear();
            lockFit.Items.AddRange(new object[] { Texts.Get("main.lockFit.fill"), Texts.Get("main.lockFit.whole") });
            lockFit.SelectedIndex = at;
        });
        Group(otherRows, MakeLabel("main.lockFit"), lockFit);
        hideClock = AddCheck(otherRows, "main.hideClock", "main.hideClock.tip", false);
        otherRows.SetFlowBreak(hideClock, true);

        syncDesk = AddCheck(otherRows, "main.syncDesk", "main.syncDesk.tip", false);
        syncLock = AddCheck(otherRows, "main.syncLock", "main.syncLock.tip", false);
        battery = AddCheck(otherRows, "main.battery", "main.battery.tip", true);
        tray = AddCheck(otherRows, "main.tray", "main.tray.tip", true);
        otherRows.SetFlowBreak(tray, true);
        BuildNight();
        syncDesk.CheckedChanged += delegate { UpdateRows(); };
        syncLock.CheckedChanged += delegate { UpdateRows(); };
        foreach (CheckBox c in new[] { syncDesk, syncLock, hideClock, battery, tray, night }) c.CheckedChanged += delegate { SayUnsaved(); };

        // ---- videos ----
        videoShare = Number(55, 0, 100, 10, 50);
        Tip(videoShare, "main.videoShare.tip");
        Group(otherRows, MakeLabel("main.videos"), videoShare, MakeLabel("main.videoShare"));
        volume = new TrackBar { RightToLeftLayout = true, AutoSize = false, Size = new Size(165, 30), Minimum = 0, Maximum = 100, TickFrequency = 10, SmallChange = 5, LargeChange = 10, Value = 50 };
        Tip(volume, "main.sound.tip");
        volumeText = new Label { AutoSize = true, Anchor = AnchorStyles.Left, MinimumSize = new Size(30, 0) };
        MethodInvoker showVolume = delegate { volumeText.Text = volume.Value == 0 ? Texts.Get("main.sound.off") : volume.Value.ToString(); };
        Say(showVolume);
        volume.ValueChanged += delegate { showVolume(); SayUnsaved(); };
        Group(otherRows, MakeLabel("main.sound"), volume, volumeText);
        maxMB = Number(70, 10, 10000, 50, 100);
        Tip(maxMB, "main.largest.tip");
        Group(otherRows, MakeLabel("main.largest"), maxMB, MakeLabel("main.megabytes"));
        videoReady = Number(45, 1, 10, 1, 3);
        Tip(videoReady, "main.ready.tip");
        Group(otherRows, MakeLabel("main.ready"), videoReady, MakeLabel("main.ready.videos"));
    }

    // "Black screens at night [23:00] - [07:00]"
    void BuildNight()
    {
        night = AddCheck(otherRows, "main.night", "main.night.tip", false);
        nightFrom = TimeBox(NightTime.FirstFrom); nightTo = TimeBox(NightTime.FirstTo);
        Group(otherRows, night, nightFrom, new Label { Text = "\u2013", AutoSize = true, Anchor = AnchorStyles.Left }, nightTo);
        otherRows.SetFlowBreak(night.Parent, true);
        night.CheckedChanged += delegate { nightFrom.Enabled = nightTo.Enabled = night.Checked; };
    }

    DateTimePicker TimeBox(string time)
    {
        var p = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true, Width = 70, Enabled = false, RightToLeft = RightToLeft.No };
        p.Text = time;
        Tip(p, "main.night.tip");
        p.ValueChanged += delegate { SayUnsaved(); };
        return p;
    }

    void SayUnsaved() { if (!loading) SetStatus(Texts.Get("status.useChange")); }

    // ---- one row per screen ----
    void BuildTable()
    {
        heading = new Label { UseMnemonic = false };
        Say(delegate { heading.Font = new Font(Font, FontStyle.Bold); });
        Say(heading, "main.screens");
        hint = new Label { UseMnemonic = false, ForeColor = Color.DimGray };
        Say(hint, "main.screens.hint");

        screens = new DataGridView();
        screens.AllowUserToAddRows = false; screens.AllowUserToDeleteRows = false; screens.AllowUserToResizeRows = false;
        screens.RowHeadersVisible = false; screens.BackgroundColor = SystemColors.Window;
        screens.EditMode = DataGridViewEditMode.EditOnEnter;
        screens.ScrollBars = ScrollBars.Both;
        screens.RowTemplate.Height = Font.Height + 9;   // high enough for "g" and the dots under Vietnamese letters
        screens.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        AddColumn(new DataGridViewTextBoxColumn { ReadOnly = true, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill }, 120, "table.screen", null);
        AddColumn(new DataGridViewCheckBoxColumn(), 36, "table.on", "table.deskOn.tip");
        AddColumn(new DataGridViewComboBoxColumn(), 115, "table.desk", "table.desk.tip", LeaveAsIs, Rotate, Fixed);
        AddColumn(new DataGridViewButtonColumn(), 185, "table.deskPics", null);
        AddColumn(new DataGridViewCheckBoxColumn(), 36, "table.on", "table.lockOn.tip");
        AddColumn(new DataGridViewComboBoxColumn(), 165, "table.lock", "table.lock.tip", Rotate, Fixed, WinDefault, Off, SameMain);
        AddColumn(new DataGridViewButtonColumn(), 170, "table.lockPics", null);
        AddColumn(new DataGridViewComboBoxColumn(), 105, "table.ratio", "table.ratio.tip", Auto, AnyShape, "16:9", "16:10", "21:9", "4:3", "3:2", "9:16");
        AddColumn(new DataGridViewTextBoxColumn { HeaderText = "±\u00A0%" }, 45, null, "table.tolerance.tip");
        Controls.AddRange(new Control[] { heading, hint, screens });
    }

    // A column of the table; choices: the keys of what can be chosen in it (shown in the chosen language).
    void AddColumn(DataGridViewColumn c, int width, string header, string tip, params string[] choices)
    {
        c.MinimumWidth = width; c.Width = width;
        if (header != null) Say(delegate { c.HeaderText = Texts.Get(header); });
        if (tip != null) Say(delegate { c.ToolTipText = Texts.Get(tip); });
        var list = c as DataGridViewComboBoxColumn;
        if (list != null) { list.ValueMember = "Key"; list.DisplayMember = "Text"; list.Items.AddRange(Choice.List(choices)); }
        screens.Columns.Add(c);
    }

    // ---- buttons and status ----
    void BuildButtons()
    {
        Button save = MakeButton("main.save", 130, SaveAndApply), hidden = MakeButton("main.hidden", 150, delegate { using (var f = new HiddenForm()) f.ShowDialog(this); });
        Say(delegate { save.Font = new Font(Font, FontStyle.Bold); });
        Button preview = MakeButton("main.preview", 160, ShowPreview);
        Tip(preview, "main.preview.tip");
        buttons = new[] { save, MakeButton("main.change", 120, TestNow), MakeButton("main.log", 100, ShowLog), preview, hidden };
        status = new Label { UseMnemonic = false, ForeColor = Color.DimGray };
        Controls.Add(status);
    }

    // Makes room for the texts of the chosen language, then places everything.
    void FitTexts()
    {
        language.Width = Widest(language.Items) + 30;
        lockFit.Width = Math.Max(280, Widest(lockFit.Items) + 30);
        lockFit.Parent.MinimumSize = new Size(0, lockFit.PreferredHeight + lockFit.Margin.Vertical);   // its line does not notice the real height by itself
        int table = 24;
        foreach (DataGridViewColumn c in screens.Columns)
        {
            int need = c.Index == ColName ? 120 : c.MinimumWidth;
            foreach (string word in c.HeaderText.Split(' ')) need = Math.Max(need, TextWidth(word) + 12);
            int oneLine = TextWidth(c.HeaderText) + 16;
            if (oneLine <= need + 24) need = Math.Max(need, oneLine);   // almost one line: the table would hide its last word
            var list = c as DataGridViewComboBoxColumn;
            if (list != null) need = Math.Max(need, Widest(list.Items) + 28);
            foreach (DataGridViewRow r in screens.Rows)
                if (c.Index == ColName) need = Math.Max(need, TextWidth(Val(r, ColName)) + 12);
            if (c.Index != ColName) c.Width = need; else c.MinimumWidth = need;
            table += need;
        }
        int wide = Math.Max(Math.Max(1060, table + 2 * Edge), ButtonRow.Place(this, 0, 32, buttons, new Button[0]));
        wide = Math.Min(wide, Screen.FromControl(this).WorkingArea.Width - 16);
        MinimumSize = Size.Empty;
        if (ClientSize.Width < wide) ClientSize = new Size(wide, ClientSize.Height);
        PlaceAll();
        MinimumSize = SizeFromClientSize(new Size(wide, screens.Top + TableHeight + UnderTable));
        PlaceAll();
    }

    int TextWidth(string s) { return TextRenderer.MeasureText(s, Font).Width; }
    int Widest(IEnumerable items)
    {
        int w = 0;
        foreach (object o in items) w = Math.Max(w, TextWidth(o.ToString()));
        return w;
    }

    void PlaceAll()
    {
        int w = ClientSize.Width - 2 * Edge, y = 9;
        language.Location = new Point(Edge + w - language.Width, Edge);
        y = Place(firstRow, y, w - language.Width - Edge);
        y = Place(otherRows, y, w);
        heading.SetBounds(Edge, y + 8, w, 20);
        hint.SetBounds(Edge, y + 29, w, TextRenderer.MeasureText(hint.Text, Font, new Size(w - 8, 0), TextFormatFlags.WordBreak).Height + 3);
        int bottom = ClientSize.Height;
        screens.SetBounds(Edge, hint.Bottom + 3, w, Math.Max(60, bottom - UnderTable - hint.Bottom - 3));
        foreach (Button b in buttons) b.Top = bottom - 88;
        status.SetBounds(Edge, bottom - 46, w, 40);
    }

    static int Place(FlowLayoutPanel p, int y, int w)
    {
        p.SetBounds(Edge, y, w, p.GetPreferredSize(new Size(w, 0)).Height);
        return p.Bottom;
    }

    // Things that belong together (a number and its words) stay on one line.
    static void Group(FlowLayoutPanel to, params Control[] parts)
    {
        var g = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 1, 14, 1), Anchor = AnchorStyles.Left };
        g.Controls.AddRange(parts);
        to.Controls.Add(g);
    }

    Label MakeLabel(string key)
    {
        var l = new Label { AutoSize = true, UseMnemonic = false, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 2, 0) };
        Say(l, key);
        return l;
    }

    static NumericUpDown Number(int width, int min, int max, int step, int value)
    {
        return new NumericUpDown { Width = width, Minimum = min, Maximum = max, Increment = step, Value = value };
    }

    CheckBox AddCheck(FlowLayoutPanel to, string key, string tip, bool ticked)
    {
        var c = new CheckBox { AutoSize = true, UseMnemonic = false, Checked = ticked, Anchor = AnchorStyles.Left, Margin = new Padding(2, 5, 18, 5) };
        Say(c, key);
        if (tip != null) Tip(c, tip);
        to.Controls.Add(c);
        return c;
    }

    Button MakeButton(string key, int width, MethodInvoker click)
    {
        var b = new Button { UseMnemonic = false, MinimumSize = new Size(width, 0) };
        Say(b, key);
        b.Click += delegate { click(); };
        return b;
    }
}
