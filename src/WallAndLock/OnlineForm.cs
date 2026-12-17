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
    static readonly string[][] Topics =
    {
        new[] { "Nebula", "Galaxy", "Aurora", "Earth limb", "Earth at night", "City lights space station", "Sunrise space station", "Milky Way", "Star cluster" },
        new[] { "Mountains", "Landscape", "Forest", "Lake", "Beach", "Waterfall", "City night", "Birds", "Animals", "Flowers", "Architecture" },
        new[] { "Landscape", "Sea", "Mountains", "River", "Flowers", "Garden", "Winter", "Ships", "Venice" }
    };
    static readonly string[] Hints =
    {
        "NASA's photo library. Its own pictures are free to use; pictures of others in it are skipped.",
        "The best photos on Wikimedia Commons, by people from all over the world. Only pictures with a free license are used. " +
            "The icon by the clock shows who made the picture.",
        "Paintings from the Metropolitan Museum of Art in New York that belong to everybody (public domain).",
        "The link of a picture (.jpg or .png), also one that shows a new picture every day, or of an RSS feed with pictures. " +
            "It has to start with https://. Please only use pictures you are allowed to use."
    };

    readonly ComboBox site = new ComboBox(), topic = new ComboBox();
    readonly Label topicLabel = new Label(), hint = new Label(), status = new Label();
    readonly Button add = new Button(), cancel = new Button();
    bool busy;

    public OnlineForm()
    {
        Text = "Add online pictures";
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(560, 300);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        Put(new Label { Text = "Pictures from:" }, 12, 18, 110, 22);
        site.DropDownStyle = ComboBoxStyle.DropDownList;
        site.Items.AddRange(new object[] { "NASA – space and Earth", "Wikimedia Commons – photos", "The Met museum – paintings", "Own link" });
        Put(site, 125, 14, 423, 26);
        Put(topicLabel, 12, 54, 110, 22);
        Put(topic, 125, 50, 423, 26);
        hint.UseMnemonic = false; Put(hint, 12, 88, 536, 62);
        var privacy = new Label { ForeColor = Color.DimGray, UseMnemonic = false };
        privacy.Text = "WallAndLock then goes online to get pictures. The website sees your internet address and the topic or link, as when you " +
                       "open it in a browser. Nothing else is sent. On a mobile or metered connection nothing is downloaded.";
        Put(privacy, 12, 152, 536, 62);
        status.UseMnemonic = false; Put(status, 12, 216, 536, 40);
        add.Text = "Try and add"; Put(add, 338, 260, 115, 30);
        cancel.Text = "Cancel"; cancel.DialogResult = DialogResult.Cancel; Put(cancel, 461, 260, 87, 30);
        AcceptButton = add; CancelButton = cancel;

        site.SelectedIndexChanged += delegate
        {
            int k = site.SelectedIndex;
            topicLabel.Text = k == 3 ? "Link:" : "Topic:";
            topic.Items.Clear();
            topic.DropDownStyle = k == 3 ? ComboBoxStyle.Simple : ComboBoxStyle.DropDown;
            if (k < 3) topic.Items.AddRange(Topics[k]);
            topic.Text = k < 3 ? Topics[k][0] : "https://";
            hint.Text = Hints[k];
            status.Text = k < 3 ? "Choose a topic, or type your own (in English)." : "";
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
        if (what.Length == 0 || what == "https://") { Say(site.SelectedIndex == 3 ? "Paste the link first." : "Choose a topic first.", true); return; }
        string path = Online.Make(Kinds[site.SelectedIndex], what);
        busy = true; add.Enabled = site.Enabled = topic.Enabled = false;
        Say("Trying it: getting one picture…", false);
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
                    else Say("It did not work: " + why + ".", true);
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
