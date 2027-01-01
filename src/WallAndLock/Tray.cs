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
            icon.ContextMenuStrip.Opening += delegate(object s, System.ComponentModel.CancelEventArgs e) { Language.Load(); Build(icon.ContextMenuStrip); e.Cancel = false; };
            icon.DoubleClick += delegate { Open(""); };
        }
        if (icon == null) return;
        Language.Load();   // it may have been changed in the window
        string text = File.Exists(PauseFile) ? Texts.Get("tray.paused") : "WallAndLock";
        if (icon.Text != text) icon.Text = text;
        if (icon.Visible != want) icon.Visible = want;
    }

    static void NextPicture() { try { Guard.RequestChange(Guard.ByHand); } catch { } }   // the file is in use: click again

    static void Build(ContextMenuStrip m)
    {
        while (m.Items.Count > 0) m.Items[0].Dispose();
        m.Font = UiFont.Make(9f);
        m.RightToLeft = Texts.RightToLeft ? RightToLeft.Yes : RightToLeft.No;
        Add(m.Items, Texts.Get("tray.next"), delegate { NextPicture(); });
        bool paused = File.Exists(PauseFile);
        ToolStripMenuItem p = Add(m.Items, Texts.Get("tray.pause"), delegate
        {
            if (paused) File.Delete(PauseFile); else File.WriteAllText(PauseFile, "1");
        });
        p.Checked = paused;
        Add(m.Items, Texts.Get("tray.preview"), delegate { Open("--preview"); });
        m.Items.Add(new ToolStripSeparator());
        var now = new ToolStripMenuItem(Texts.Get("tray.now"));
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
                    Add(one.DropDownItems, Texts.Get("tray.webPage"), delegate { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); });
            }
            else
                Add(one.DropDownItems, Texts.Get("tray.inFolder"), delegate
                {
                    Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "/select,\"" + file + "\"");
                });
            Add(one.DropDownItems, Texts.Get("tray.never"), delegate { Hidden.Add(file); NextPicture(); });
            now.DropDownItems.Add(one);
        }
        if (now.DropDownItems.Count == 0) now.DropDownItems.Add(new ToolStripMenuItem(Texts.Get("tray.now.none")) { Enabled = false });
        m.Items.Add(now);
        Add(m.Items, Texts.Get("main.hidden"), delegate
        {
            if (hiddenForm == null || hiddenForm.IsDisposed) hiddenForm = new HiddenForm();
            hiddenForm.Show(); hiddenForm.Activate();
        });
        m.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem open = Add(m.Items, Texts.Get("tray.open"), delegate { Open(""); });
        open.Font = new Font(m.Font, FontStyle.Bold);
        m.Items.Add(new ToolStripSeparator());
        Add(m.Items, Texts.Get("tray.hide"), delegate
        {
            if (!Sure(Texts.Get("tray.hide.ask"))) return;
            if (!Config.Unreadable(Program.Cfg))   // never written over by itself
            {
                Config all = Config.LoadAll(Program.Cfg);   // everything as saved, only the icon setting changes
                all.tray = false;
                all.Save(Program.Cfg);
            }
            if (icon != null) icon.Visible = false;
        });
        Add(m.Items, Texts.Get("tray.close"), delegate
        {
            if (!Sure(Texts.Get("tray.close.ask"))) return;
            if (icon != null) icon.Visible = false;
            CloseWindow.Send();
            Application.Exit();   // ends the background part normally, so its task does not start it again until the next sign-in
        });
    }

    static bool Sure(string question)
    {
        return Notice.Show(null, question, "WallAndLock", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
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
            catch (Exception ex) { Notice.Show(null, ex.Message, "WallAndLock", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        };
        to.Add(i);
        return i;
    }

    static void Open(string args)
    {
        try { Process.Start(new ProcessStartInfo(LockView.InstalledExe, args) { UseShellExecute = false }); } catch { }
    }
}
