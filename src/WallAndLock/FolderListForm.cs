// WallAndLock - the window with the folder list of one screen.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

// The folder list of one side of a screen's row (desktop, or lock screen): Add folder…, Remove, subfolders,
// and an On tick to stop using a folder for a while without removing it.
class FolderListForm : Form
{
    readonly DataGridView g;
    public List<FolderCfg> Result = new List<FolderCfg>();

    public FolderListForm(string title, string hint, List<FolderCfg> folders)
    {
        Text = title;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(640, 340);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var h = new Label(); h.Text = hint; h.ForeColor = Color.DimGray; h.UseMnemonic = false; h.SetBounds(12, 12, 616, 20);
        Controls.Add(h);

        g = new DataGridView();
        g.SetBounds(12, 38, 616, 240);
        g.AllowUserToAddRows = false; g.AllowUserToDeleteRows = false; g.AllowUserToResizeRows = false;
        g.RowHeadersVisible = false; g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        g.BackgroundColor = SystemColors.Window;
        var cOn = new DataGridViewCheckBoxColumn(); cOn.HeaderText = "On"; cOn.Width = 44;
        cOn.ToolTipText = "Untick to stop using this folder for now. It stays in the list.";
        var cFolder = new DataGridViewTextBoxColumn(); cFolder.HeaderText = "Folder or online source"; cFolder.ReadOnly = true;
        cFolder.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        var cSub = new DataGridViewCheckBoxColumn(); cSub.HeaderText = "Include subfolders"; cSub.Width = 130;
        var cDel = new DataGridViewButtonColumn(); cDel.HeaderText = ""; cDel.Text = "Remove"; cDel.UseColumnTextForButtonValue = true; cDel.Width = 80;
        g.Columns.Add(cOn); g.Columns.Add(cFolder); g.Columns.Add(cSub); g.Columns.Add(cDel);
        g.CellContentClick += delegate(object s, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == ColDel) g.Rows.RemoveAt(e.RowIndex);
        };
        // A tick takes effect at once (not only when the cell is left), so the row turns grey right away.
        g.CurrentCellDirtyStateChanged += delegate { if (g.IsCurrentCellDirty && g.CurrentCell is DataGridViewCheckBoxCell) g.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        g.CellValueChanged += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0 && e.ColumnIndex == ColOn) Shade(g.Rows[e.RowIndex]); };
        if (folders != null) foreach (FolderCfg f in folders) if (f != null && !string.IsNullOrEmpty(f.path)) AddRow(f.path, f.subfolders, f.on);
        Controls.Add(g);

        var add = new Button(); add.Text = "Add folder…"; add.SetBounds(12, 294, 130, 32);
        add.Click += delegate
        {
            string path = FolderPicker.Pick(Handle, Environment.GetEnvironmentVariable("OneDrive"));
            if (path == null) return;
            AddNew(path, true);
        };
        Controls.Add(add);
        var online = new Button(); online.Text = "Add online pictures…"; online.SetBounds(150, 294, 170, 32);
        online.Click += delegate
        {
            using (var d = new OnlineForm()) if (d.ShowDialog(this) == DialogResult.OK) AddNew(d.Result, false);
        };
        Controls.Add(online);

        var ok = new Button(); ok.Text = "OK"; ok.SetBounds(ClientSize.Width - 194, 294, 85, 32); ok.DialogResult = DialogResult.OK;
        var cancel = new Button(); cancel.Text = "Cancel"; cancel.SetBounds(ClientSize.Width - 100, 294, 85, 32); cancel.DialogResult = DialogResult.Cancel;
        Controls.Add(ok); Controls.Add(cancel);
        AcceptButton = ok; CancelButton = cancel;

        FormClosing += delegate(object s, FormClosingEventArgs e)
        {
            if (DialogResult != DialogResult.OK) return;
            g.EndEdit();
            Result = new List<FolderCfg>();
            foreach (DataGridViewRow r in g.Rows)
                Result.Add(new FolderCfg { path = (string)r.Tag, subfolders = r.Cells[ColSub].Value is bool && (bool)r.Cells[ColSub].Value, on = IsOn(r) });
        };
    }

    const int ColOn = 0, ColName = 1, ColSub = 2, ColDel = 3;

    static bool IsOn(DataGridViewRow r) { return !(r.Cells[ColOn].Value is bool) || (bool)r.Cells[ColOn].Value; }

    // A folder that is switched off is shown in grey.
    static void Shade(DataGridViewRow r) { r.Cells[ColName].Style.ForeColor = IsOn(r) ? SystemColors.WindowText : SystemColors.GrayText; }

    // The row shows a readable name; the path itself is kept in Tag.
    void AddRow(string path, bool subfolders, bool on)
    {
        DataGridViewRow r = g.Rows[g.Rows.Add(on, Online.Label(path), subfolders)];
        r.Tag = path;
        r.Cells[ColName].ToolTipText = Online.Label(path);
        if (Online.Is(path)) { r.Cells[ColSub] = new DataGridViewTextBoxCell { Value = "" }; r.Cells[ColSub].ReadOnly = true; }   // has no subfolders
        Shade(r);
    }

    void AddNew(string path, bool subfolders)
    {
        foreach (DataGridViewRow r in g.Rows) if (string.Equals((string)r.Tag, path, StringComparison.OrdinalIgnoreCase)) return;
        AddRow(path, subfolders, true);
    }
}
