// WallAndLock - the window with the folder list of one screen.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

// The folder list of one side of a screen's row (desktop, or lock screen): Add folder…, Remove, subfolders.
class FolderListForm : Form
{
    readonly DataGridView g;
    public List<FolderCfg> Result = new List<FolderCfg>();

    public FolderListForm(string title, string hint, List<FolderCfg> folders)
    {
        Text = title;
        Font = UiFont.Make(9.5f);
        Mirror.Apply(this);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(640, 340);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var h = new Label(); h.Text = hint; h.ForeColor = Color.DimGray; h.UseMnemonic = false; Controls.Add(h);

        g = new DataGridView();
        g.AllowUserToAddRows = false; g.AllowUserToDeleteRows = false; g.AllowUserToResizeRows = false;
        g.RowHeadersVisible = false; g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        g.BackgroundColor = SystemColors.Window;
        g.RowTemplate.Height = Font.Height + 9;   // like the table in the main window
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        var cFolder = new DataGridViewTextBoxColumn(); cFolder.HeaderText = Texts.Get("folders.column"); cFolder.ReadOnly = true;
        cFolder.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        var cSub = new DataGridViewCheckBoxColumn(); cSub.HeaderText = Texts.Get("folders.sub"); cSub.Width = Math.Max(130, Wide(cSub.HeaderText));
        var cDel = new DataGridViewButtonColumn(); cDel.HeaderText = ""; cDel.Text = Texts.Get("folders.remove"); cDel.UseColumnTextForButtonValue = true; cDel.Width = Math.Max(80, Wide(cDel.Text));
        g.Columns.Add(cFolder); g.Columns.Add(cSub); g.Columns.Add(cDel);
        g.CellContentClick += delegate(object s, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == 2) g.Rows.RemoveAt(e.RowIndex);
        };
        g.KeyDown += delegate(object s, KeyEventArgs e)   // the Del key removes the chosen row
        {
            if (e.KeyCode == Keys.Delete && g.CurrentRow != null) { e.Handled = true; g.Rows.Remove(g.CurrentRow); }
        };
        if (folders != null) foreach (FolderCfg f in folders) if (f != null && !string.IsNullOrEmpty(f.path)) AddRow(f.path, f.subfolders);
        Controls.Add(g);

        var add = new Button { Text = Texts.Get("folders.add"), MinimumSize = new Size(130, 0) };
        add.Click += delegate
        {
            string path = FolderPicker.Pick(Handle, Environment.GetEnvironmentVariable("OneDrive"));
            if (path == null) return;
            AddNew(path, true);
        };
        var online = new Button { Text = Texts.Get("folders.addOnline"), MinimumSize = new Size(170, 0) };
        online.Click += delegate
        {
            using (var d = new OnlineForm()) if (d.ShowDialog(this) == DialogResult.OK) AddNew(d.Result, false);
        };

        var ok = new Button { Text = Texts.Get("common.ok"), MinimumSize = new Size(85, 0), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = Texts.Get("common.cancel"), MinimumSize = new Size(85, 0), DialogResult = DialogResult.Cancel };
        ButtonRow.Place(this, 294, 32, new[] { add, online }, new[] { ok, cancel });
        // The hint takes the lines it needs; the table gets the rest.
        int w = ClientSize.Width - 24;
        h.SetBounds(12, 12, w, TextRenderer.MeasureText(hint, Font, new Size(w - 8, 0), TextFormatFlags.WordBreak).Height + 3);
        g.SetBounds(12, h.Bottom + 5, w, 278 - h.Bottom);
        AcceptButton = ok; CancelButton = cancel;

        FormClosing += delegate(object s, FormClosingEventArgs e)
        {
            if (DialogResult != DialogResult.OK) return;
            g.EndEdit();
            Result = new List<FolderCfg>();
            foreach (DataGridViewRow r in g.Rows)
                Result.Add(new FolderCfg { path = (string)r.Tag, subfolders = r.Cells[1].Value is bool && (bool)r.Cells[1].Value });
        };
    }

    int Wide(string s) { return TextRenderer.MeasureText(s, Font).Width + 16; }

    // The row shows a readable name; the path itself is kept in Tag.
    void AddRow(string path, bool subfolders)
    {
        DataGridViewRow r = g.Rows[g.Rows.Add(Texts.InOrder(Online.Label(path)), subfolders)];
        r.Tag = path;
        r.Cells[0].ToolTipText = Online.Label(path);
        if (Online.Is(path)) { r.Cells[1] = new DataGridViewTextBoxCell { Value = "" }; r.Cells[1].ReadOnly = true; }   // has no subfolders
    }

    void AddNew(string path, bool subfolders)
    {
        foreach (DataGridViewRow r in g.Rows) if (string.Equals((string)r.Tag, path, StringComparison.OrdinalIgnoreCase)) return;
        AddRow(path, subfolders);
    }
}
