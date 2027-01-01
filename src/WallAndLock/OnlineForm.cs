// WallAndLock - the window that adds an online picture source.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

// Choose a site and a topic, or paste a link. The source is tried first; only one that gave a picture is added.
class OnlineForm : Form
{
    public string Result;   // the new entry for the folder list

    static readonly string[] Kinds = { Online.Nasa, Online.Commons, Online.Met, Online.Link };
    // What the site is asked for (in English); shown by the texts "topic.…".
    static readonly string[][] Topics =
    {
        new[] { "Nebula", "Galaxy", "Aurora", "Earth limb", "Earth at night", "City lights space station", "Sunrise space station", "Milky Way", "Star cluster" },
        new[] { "Mountains", "Landscape", "Forest", "Lake", "Beach", "Waterfall", "City night", "Birds", "Animals", "Flowers", "Architecture" },
        new[] { "Landscape", "Sea", "Mountains", "River", "Flowers", "Garden", "Winter", "Ships", "Venice" }
    };
    // The texts of each kind: its name in the list, and with ".hint" what it is.
    static readonly string[] Names = { "online.nasa", "online.commons", "online.met", "online.link" };

    readonly ComboBox site = new ComboBox(), topic = new ComboBox();
    readonly Label topicLabel = new Label(), hint = new Label(), status = new Label();
    readonly Button add = new Button(), cancel = new Button();
    bool busy;

    public OnlineForm()
    {
        Text = Texts.Get("online.title");
        Font = UiFont.Make(9.5f);
        Mirror.Apply(this);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(600, 336);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        Put(new Label { Text = Texts.Get("online.from") }, 12, 18, 148, 22);
        site.DropDownStyle = ComboBoxStyle.DropDownList;
        site.Items.AddRange(Array.ConvertAll(Names, n => (object)Texts.Get(n)));
        Put(site, 163, 14, 425, 26);
        Put(topicLabel, 12, 54, 148, 22);
        Put(topic, 163, 50, 425, 26);
        hint.UseMnemonic = false; Put(hint, 12, 88, 576, 76);
        var privacy = new Label { ForeColor = Color.DimGray, UseMnemonic = false };
        privacy.Text = Texts.Get("online.privacy");
        Put(privacy, 12, 168, 576, 76);
        status.UseMnemonic = false; Put(status, 12, 248, 576, 40);
        add.Text = Texts.Get("online.add"); add.MinimumSize = new Size(115, 0);
        cancel.Text = Texts.Get("common.cancel"); cancel.MinimumSize = new Size(87, 0); cancel.DialogResult = DialogResult.Cancel;
        ButtonRow.Place(this, 294, 30, new Button[0], new[] { add, cancel });
        AcceptButton = add; CancelButton = cancel;

        site.SelectedIndexChanged += delegate
        {
            int k = site.SelectedIndex;
            topicLabel.Text = Texts.Get(k == 3 ? "online.linkLabel" : "online.topicLabel");
            topic.Items.Clear();
            topic.RightToLeft = k == 3 ? RightToLeft.No : RightToLeft.Inherit;   // a link is always read from left to right
            topic.DropDownStyle = k == 3 ? ComboBoxStyle.Simple : ComboBoxStyle.DropDown;
            if (k < 3) { topic.Items.AddRange(Array.ConvertAll(Topics[k], w => (object)new Choice(w, "topic." + w))); topic.SelectedIndex = 0; }
            else topic.Text = "https://";
            hint.Text = Texts.Get(Names[k] + ".hint");
            status.Text = k < 3 ? Texts.Get("online.chooseTopic") : "";
            status.ForeColor = Color.DimGray;
        };
        site.SelectedIndex = 0;
        add.Click += delegate { TryIt(); };
        FormClosing += delegate(object s, FormClosingEventArgs e) { if (busy && DialogResult != DialogResult.OK) busy = false; };
    }

    void Put(Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); Controls.Add(c); }

    void TryIt()
    {
        if (busy) return;
        string what = topic.Text.Trim();
        // A topic from the list is asked for in English, whatever language it is shown in.
        foreach (object o in topic.Items)
            if (o.ToString().Equals(what, StringComparison.CurrentCultureIgnoreCase)) { what = ((Choice)o).Key; break; }
        if (what.Length == 0 || what == "https://") { Say(Texts.Get(site.SelectedIndex == 3 ? "online.noLink" : "online.noTopic"), true); return; }
        string path = Online.Make(Kinds[site.SelectedIndex], what);
        busy = true; add.Enabled = site.Enabled = topic.Enabled = false;
        Say(Texts.Get("online.trying"), false);
        var t = new Thread(delegate()
        {
            string why;
            bool wide = true, tall = false;
            try { wide = false; foreach (Desktop.Mon m in Desktop.ListScreens()) if (m.W >= m.H) wide = true; else tall = true; } catch { wide = true; }
            bool ok = Online.Fetch(path, 1, wide, tall, out why) > 0 || Online.HasPictures(path);
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (!busy) return;   // cancelled meanwhile
                    busy = false; add.Enabled = site.Enabled = topic.Enabled = true;
                    if (ok) { Result = path; DialogResult = DialogResult.OK; Close(); }
                    else Say(Texts.Get("online.failed", why), true);
                });
            }
            catch (InvalidOperationException) { }   // the window is closed
        });
        t.IsBackground = true;
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    void Say(string s, bool bad) { status.Text = s; status.ForeColor = bad ? Color.Firebrick : Color.DimGray; }
}
