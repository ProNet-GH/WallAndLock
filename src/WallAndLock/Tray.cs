// WallAndLock - the icon by the clock and its menu.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// Lives in the background process (Guard), so it is there whenever pictures change. Can be turned off in the window.
static class Tray
{
    static NotifyIcon icon;
    static HiddenForm hiddenForm;

    // Pausing stops the changes by time and on unlock; "Next picture" and the window still work.
    static string PauseFile { get { return Path.Combine(Program.Dir, "paused.txt"); } }
    public static bool Paused(Config c) { return c != null && c.tray && File.Exists(PauseFile); }   // without the icon nobody could end a pause

    // Call on the thread with the message loop. The timer follows the setting in the window.
    public static void Start(Func<Config> cfg)
    {
        var t = new Timer { Interval = 2000 };
        t.Tick += delegate
        {
            try { Update(cfg()); } catch { }
        };
        t.Start();
        Application.ApplicationExit += delegate { if (icon != null) icon.Visible = false; };
    }

    static void Update(Config c)
    {
        bool want = c != null && c.tray;
        if (want && icon == null)
        {
            icon = new NotifyIcon { ContextMenuStrip = new ContextMenuStrip() };
            try { icon.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { icon.Icon = SystemIcons.Application; }
            icon.ContextMenuStrip.Opening += delegate(object s, System.ComponentModel.CancelEventArgs e) { Build(icon.ContextMenuStrip); e.Cancel = false; };
            icon.DoubleClick += delegate { Open(""); };
        }
        if (icon == null) return;
        string text = File.Exists(PauseFile) ? "WallAndLock – paused" : "WallAndLock";
        if (icon.Text != text) icon.Text = text;
        if (icon.Visible != want) icon.Visible = want;
    }

    static void Build(ContextMenuStrip m)
    {
        while (m.Items.Count > 0) m.Items[0].Dispose();
        Add(m.Items, "Next picture", delegate { Guard.RequestChange(); });
        bool paused = File.Exists(PauseFile);
        ToolStripMenuItem p = Add(m.Items, "Pause changing pictures", delegate
        {
            if (paused) File.Delete(PauseFile); else File.WriteAllText(PauseFile, "1");
        });
        p.Checked = paused;
        Add(m.Items, "Preview the lock screen (5 seconds)", delegate { Open("--preview"); });
        m.Items.Add(new ToolStripSeparator());
        var now = new ToolStripMenuItem("Pictures now");
        foreach (var kv in Desktop.ShownNow())
        {
            string file = kv.Value;
            Online.About a = Online.IsLocal(file) ? Online.ReadAbout(file) : null;
            var one = new ToolStripMenuItem(Short(kv.Key + ": " + (a != null && a.Title.Length > 0 ? a.Title : Path.GetFileName(file))));
            if (a != null)
            {
                string by = a.Maker + (a.Maker.Length > 0 && a.License.Length > 0 ? " – " : "") + a.License;
                if (by.Length > 0) one.DropDownItems.Add(new ToolStripMenuItem(Short(by)) { Enabled = false });
                Uri u;
                if (Uri.TryCreate(a.Page, UriKind.Absolute, out u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp))
                    Add(one.DropDownItems, "Open its web page", delegate { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); });
            }
            else
                Add(one.DropDownItems, "Show in folder", delegate
                {
                    Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "/select,\"" + file + "\"");
                });
            Add(one.DropDownItems, "Never show this again", delegate { Hidden.Add(file); Guard.RequestChange(); });
            now.DropDownItems.Add(one);
        }
        if (now.DropDownItems.Count == 0) now.DropDownItems.Add(new ToolStripMenuItem("No changing pictures yet") { Enabled = false });
        m.Items.Add(now);
        Add(m.Items, "Hidden pictures…", delegate
        {
            if (hiddenForm == null || hiddenForm.IsDisposed) hiddenForm = new HiddenForm();
            hiddenForm.Show(); hiddenForm.Activate();
        });
        m.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem open = Add(m.Items, "Open WallAndLock", delegate { Open(""); });
        open.Font = new Font(open.Font, FontStyle.Bold);
        m.Items.Add(new ToolStripSeparator());
        Add(m.Items, "Hide this icon", delegate
        {
            if (!Sure("The icon goes away, but pictures keep changing.\n\nTo get it back, open WallAndLock and tick \"Icon by the clock\".\n\nHide the icon?")) return;
            Config all = Config.LoadAll(Program.Cfg);   // everything as saved, only the icon setting changes
            all.tray = false;
            all.Save(Program.Cfg);
            if (icon != null) icon.Visible = false;
        });
        Add(m.Items, "Close WallAndLock", delegate
        {
            if (!Sure("Pictures stop changing until you sign in to Windows again (or click Save & Apply in WallAndLock).\n\nClose WallAndLock?")) return;
            if (icon != null) icon.Visible = false;
            Application.Exit();   // ends the background part normally, so its task does not start it again until the next sign-in
        });
    }

    static bool Sure(string question)
    {
        return MessageBox.Show(question, "WallAndLock", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    static string Short(string s)
    {
        if (s.Length > 70) s = s.Substring(0, 69) + "…";
        return s.Replace("&", "&&");
    }

    static ToolStripMenuItem Add(ToolStripItemCollection to, string text, MethodInvoker what)
    {
        var i = new ToolStripMenuItem(text);
        i.Click += delegate
        {
            try { what(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "WallAndLock", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        };
        to.Add(i);
        return i;
    }

    static void Open(string args)
    {
        try { Process.Start(new ProcessStartInfo(LockView.InstalledExe, args) { UseShellExecute = false }); } catch { }
    }
}
