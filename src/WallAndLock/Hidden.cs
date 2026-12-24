// WallAndLock - pictures and videos that are never shown again, and the window with their list.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

// The list is hidden.txt in the user's WallAndLock folder: one file path per line. The files themselves are not touched.
// An online picture is deleted; its line is "online|<id>" so it is not downloaded again.
static class Hidden
{
    static string ListPath { get { return Path.Combine(Program.Dir, "hidden.txt"); } }

    public static HashSet<string> Load()
    {
        var h = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try { if (File.Exists(ListPath)) foreach (string l in File.ReadAllLines(ListPath, Encoding.UTF8)) if (l.Trim().Length > 0) h.Add(l.Trim()); }
        catch { }
        return h;
    }

    static void Save(HashSet<string> h)
    {
        var l = new List<string>(h);
        Directory.CreateDirectory(Program.Dir);
        File.WriteAllLines(ListPath, l.ToArray(), new UTF8Encoding(true));   // with BOM: the script reads it too
    }

    public static void Add(string file)
    {
        HashSet<string> h = Load();
        if (Online.IsLocal(file))
        {
            string id = Online.ReadAbout(file).Id;
            if (id.Length > 0) h.Add(Online.HiddenId(id));
            Online.Delete(file);
        }
        else h.Add(file);
        Save(h);
    }

    public static void Remove(IEnumerable<string> entries)
    {
        HashSet<string> h = Load();
        foreach (string e in entries) h.Remove(e);
        Save(h);
    }
}

class HiddenForm : Form
{
    public HiddenForm()
    {
        Text = Texts.Get("hidden.title");
        Font = UiFont.Make(9.5f);
        Mirror.Apply(this);
        ClientSize = new Size(640, 340);
        MinimumSize = new Size(480, 280);
        MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        var hint = new Label { Text = Texts.Get("hidden.hint"), ForeColor = Color.DimGray, UseMnemonic = false };
        hint.SetBounds(12, 8, 616, 38);
        hint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        var list = new ListBox { SelectionMode = SelectionMode.MultiExtended, HorizontalScrollbar = true, IntegralHeight = false, RightToLeft = RightToLeft.No };   // file names
        list.SetBounds(12, 48, 616, 236);
        list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        MethodInvoker fill = delegate
        {
            list.Items.Clear();
            var l = new List<string>(Hidden.Load());
            l.Sort(StringComparer.OrdinalIgnoreCase);
            list.Items.AddRange(l.ToArray());
        };
        fill();
        var show = new Button { Text = Texts.Get("hidden.again"), MinimumSize = new Size(120, 0), Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        show.Click += delegate
        {
            var sel = new List<string>();
            foreach (object o in list.SelectedItems) sel.Add((string)o);
            if (sel.Count == 0) return;
            try { Hidden.Remove(sel); } catch (Exception ex) { Notice.Show(this, ex.Message, Text); }
            fill();
        };
        var close = new Button { Text = Texts.Get("common.close"), MinimumSize = new Size(87, 0), Anchor = AnchorStyles.Bottom | AnchorStyles.Right, DialogResult = DialogResult.Cancel };
        close.Click += delegate { Close(); };
        Controls.AddRange(new Control[] { hint, list });
        ButtonRow.Place(this, 296, 32, new[] { show }, new[] { close });
        CancelButton = close;
    }
}
