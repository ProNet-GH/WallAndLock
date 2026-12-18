// WallAndLock Setup - installs, updates, repairs, moves or removes WallAndLock (in C:\Program Files\WallAndLock or a folder you choose).
// SPDX-License-Identifier: GPL-3.0-only
//
// WallAndLock.exe is embedded in this file at build time (see build.bat). Setup runs as administrator
// (setup.manifest), copies the program, then lets WallAndLock register itself (--postinstall): Start menu shortcut,
// Settings > Apps entry, settings.json. A Wallflow (the old name) that is found is replaced; its settings are kept.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

[assembly: AssemblyTitle("WallAndLock Setup")]
[assembly: AssemblyDescription("Installs WallAndLock - changing pictures and videos for the Windows lock screen and desktop")]

static class SetupProgram
{
    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try { SetProcessDPIAware(); } catch { }
        // "/quiet": installs or updates without a window (for winget and other installers). No add-ons. 0 = installed.
        // "/dir=D:\Programs" puts it in D:\Programs\WallAndLock (also moves an installed one); without it the folder stays.
        if (Array.Exists(args, a => a.TrimStart('/', '-').Equals("quiet", StringComparison.OrdinalIgnoreCase)))
        {
            string dir = null;
            foreach (string a in args)
                if (a.TrimStart('/', '-').StartsWith("dir=", StringComparison.OrdinalIgnoreCase)) dir = a.Substring(a.IndexOf('=') + 1);
            return new SetupForm().InstallQuiet(dir);
        }
        Application.Run(new SetupForm());
        return 0;
    }
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
}

class SetupForm : Form
{
    // Where WallAndLock is now (null: not installed), and where it goes.
    readonly string currentDir = Registered();
    string targetDir;
    string InstallDir { get { return targetDir; } }
    string InstalledExe { get { return Exe(targetDir); } }
    static string Exe(string dir) { return dir == null ? null : Path.Combine(dir, "WallAndLock.exe"); }
    bool Moving { get { return currentDir != null && !InstallFolder.Same(currentDir, targetDir); } }

    // The folder named in Installed apps (only administrators can change that), else Program Files if it is there.
    static string Registered()
    {
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\WallAndLock"))
            {
                string d = k == null ? null : k.GetValue("InstallLocation") as string;
                if (!string.IsNullOrEmpty(d) && Path.IsPathRooted(d) && !d.StartsWith(@"\\") && File.Exists(Exe(d.TrimEnd('\\')))) return d.TrimEnd('\\');
            }
        }
        catch { }
        return File.Exists(Exe(InstallFolder.Default)) ? InstallFolder.Default : null;
    }
    static string Version
    {
        get { System.Version v = typeof(SetupForm).Assembly.GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; }
    }

    readonly Label title = new Label(), subtitle = new Label();
    readonly Panel header = new Panel(), body = new Panel();
    readonly Button back = new Button(), next = new Button(), cancel = new Button();
    readonly Panel[] pages = new Panel[5];   // 0 welcome, 1 install folder, 2 picture and video types, 3 working, 4 finished
    readonly ProgressBar bar = new ProgressBar(), dlBar = new ProgressBar();   // dlBar: an add-on's download
    readonly Label progress = new Label(), finishText = new Label(), dlText = new Label();
    readonly CheckBox openNow = new CheckBox();
    readonly TextBox dirBox = new TextBox();
    readonly RadioButton optInstall = new RadioButton(), optRemove = new RadioButton();
    readonly List<Addon> addons = new List<Addon>();
    readonly StringBuilder addonResults = new StringBuilder();
    string current = "";
    int page;
    bool installing, done, failed, upgrade, removing;
    readonly bool replacing = OldProgram.Installed;   // Wallflow, the old name of this program

    // A free, open-source add-on that lets WallAndLock show more picture or video types; installed with winget.
    class Addon
    {
        public string Types, Name, WingetId, Site;
        public bool Ready;
        public CheckBox Box;
    }

    public SetupForm()
    {
        Text = "WallAndLock " + Version + " Setup";
        // Sizes below are for 100 % screen scaling; at the end every box is grown by Windows' text size (125 %, 150 %...),
        // so no text is cut off. (Text sizes in points already follow it.)
        SuspendLayout();
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(560, 380);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        header.SetBounds(0, 0, 560, 70); header.BackColor = Color.White;
        title.SetBounds(20, 10, 520, 28); title.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
        subtitle.SetBounds(22, 42, 520, 22);
        header.Controls.Add(title); header.Controls.Add(subtitle);
        var line = new Label(); line.SetBounds(0, 70, 560, 1); line.BorderStyle = BorderStyle.Fixed3D;
        body.SetBounds(20, 85, 520, 235);
        var line2 = new Label(); line2.SetBounds(0, 330, 560, 1); line2.BorderStyle = BorderStyle.Fixed3D;
        back.SetBounds(282, 342, 85, 28); back.Text = "< Back";
        next.SetBounds(370, 342, 85, 28); next.Text = "Next >";
        cancel.SetBounds(465, 342, 85, 28); cancel.Text = "Cancel";
        Controls.AddRange(new Control[] { header, line, body, line2, back, next, cancel });
        AcceptButton = next;

        for (int i = 0; i < pages.Length; i++)
        {
            pages[i] = new Panel(); pages[i].Dock = DockStyle.Fill; pages[i].Visible = false; body.Controls.Add(pages[i]);
        }
        targetDir = currentDir ?? InstallFolder.Default;
        upgrade = currentDir != null;
        if (upgrade) { try { current = FileVersionInfo.GetVersionInfo(Exe(currentDir)).FileVersion; } catch { } }

        // 0: welcome; when WallAndLock is already installed: update (or repair) or remove
        const string about = "WallAndLock changes your Windows lock screen and desktop backgrounds using pictures and videos " +
                             "from your OneDrive or any other folder.";
        if (!upgrade)
            AddText(pages[0], 0, about +
                (replacing ? "\r\n\r\nWallAndLock is the new name of Wallflow. Wallflow " + OldProgram.Version + " is installed on this PC: Setup replaces it and keeps your settings." : "") +
                "\r\n\r\nClick Next to continue, or Cancel to exit Setup.");
        else
        {
            int cmp = CompareVersion(current, Version);
            AddText(pages[0], 0, about + "\r\n\r\nWallAndLock " + (current.Length > 0 ? current + " " : "") + "is already installed. What do you want to do?", 80);
            optInstall.Text = cmp < 0 ? "Update to " + Version + " (your settings are kept)"
                            : cmp == 0 ? "Repair WallAndLock (install " + Version + " again; your settings are kept)"
                            : "Install " + Version + " instead of the newer " + current + " (your settings are kept)";
            optRemove.Text = "Remove WallAndLock from this PC";
            optInstall.SetBounds(10, 88, 510, 26); optRemove.SetBounds(10, 118, 510, 26);
            optInstall.Checked = true;
            optInstall.CheckedChanged += delegate { ShowPage(0); };
            pages[0].Controls.Add(optInstall); pages[0].Controls.Add(optRemove);
        }

        // 1: folder; on an update the folder it is in now, which can be changed to move it
        AddText(pages[1], 0, upgrade ? "WallAndLock is in this folder. To move it, choose another one; your settings move with it."
                                     : "WallAndLock will be installed in this folder. To use another one, click Browse.", 24);
        dirBox.SetBounds(0, 26, 420, 24); dirBox.Text = targetDir; pages[1].Controls.Add(dirBox);
        var browse = new Button(); browse.SetBounds(428, 25, 92, 26); browse.Text = "Browse…"; pages[1].Controls.Add(browse);
        browse.Click += delegate
        {
            using (var d = new FolderBrowserDialog())
            {
                d.Description = "Choose a folder. Setup makes a WallAndLock folder in it.";
                string up = Path.GetDirectoryName(dirBox.Text.Trim().TrimEnd('\\'));
                if (up != null && Directory.Exists(up)) d.SelectedPath = up;
                if (d.ShowDialog(this) == DialogResult.OK)
                    dirBox.Text = string.Equals(Path.GetFileName(d.SelectedPath.TrimEnd('\\')), InstallFolder.Name, StringComparison.OrdinalIgnoreCase)
                        ? d.SelectedPath.TrimEnd('\\') : Path.Combine(d.SelectedPath, InstallFolder.Name);
            }
        };
        AddText(pages[1], 64,
            "Setup also adds:\r\n" +
            "  •  a WallAndLock shortcut in the Start menu\r\n" +
            "  •  an entry in Settings > Apps > Installed apps, to uninstall it later\r\n" +
            "  •  an \"Uninstall WallAndLock\" shortcut in the folder above\r\n" +
            "  •  settings.json in the folder above, where your settings are saved\r\n\r\n" +
            "Space required: less than 1 MB. A folder other than Program Files is locked the same way: only an " +
            "administrator can change it.");

        // 2: picture and video types
        BuildTypesPage(pages[2]);

        // 3: working
        progress.SetBounds(0, 0, 520, 60); pages[3].Controls.Add(progress);
        bar.SetBounds(0, 66, 520, 22); bar.Minimum = 0; pages[3].Controls.Add(bar);
        dlText.SetBounds(0, 104, 520, 22); dlText.AutoSize = false; dlText.Visible = false; pages[3].Controls.Add(dlText);
        dlBar.SetBounds(0, 128, 520, 18); dlBar.Minimum = 0; dlBar.Maximum = 100; dlBar.Visible = false; pages[3].Controls.Add(dlBar);

        // 4: finished
        finishText.SetBounds(0, 0, 520, 195); pages[4].Controls.Add(finishText);
        openNow.SetBounds(0, 205, 520, 24); openNow.Text = "Open WallAndLock now"; openNow.Checked = true; pages[4].Controls.Add(openNow);

        back.Click += delegate { if (page == 1) ShowPage(0); else if (page == 2) ShowPage(1); };
        next.Click += delegate { Next(); };
        cancel.Click += delegate { Close(); };
        FormClosing += delegate(object s, FormClosingEventArgs e)
        {
            if (installing) { e.Cancel = true; return; }
            if (!done && page < 3 && e.CloseReason == CloseReason.UserClosing &&
                MessageBox.Show(this, "Are you sure you want to cancel WallAndLock Setup?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) e.Cancel = true;
        };
        title.AutoSize = false; subtitle.AutoSize = false; progress.AutoSize = false; finishText.AutoSize = false;
        subtitle.BringToFront();
        float k = 1f;
        try { using (Graphics g = CreateGraphics()) k = Math.Max(1f, g.DpiX / 96f); } catch { }
        if (k > 1.01f)
        {
            ClientSize = new Size(Grow(ClientSize.Width, k), Grow(ClientSize.Height, k));
            GrowAll(this, k);
        }
        ShowPage(0);
        ResumeLayout(true);
    }

    static int CompareVersion(string a, string b)
    {
        Version va, vb;
        if (!System.Version.TryParse(a, out va) || !System.Version.TryParse(b, out vb)) return -1;
        va = new Version(va.Major, va.Minor, Math.Max(0, va.Build)); vb = new Version(vb.Major, vb.Minor, Math.Max(0, vb.Build));
        return va.CompareTo(vb);
    }

    static int Grow(int v, float k) { return (int)Math.Round(v * k); }

    // Every box (not the ones that fill their parent) grows by the screen's text size.
    static void GrowAll(Control parent, float k)
    {
        foreach (Control c in parent.Controls)
        {
            if (c.Dock == DockStyle.None)
                c.Bounds = new Rectangle(Grow(c.Left, k), Grow(c.Top, k), Grow(c.Width, k), Math.Max(1, Grow(c.Height, k)));
            GrowAll(c, k);
        }
    }

    static Label AddText(Panel p, int y, string text) { return AddText(p, y, text, 235 - y); }

    static Label AddText(Panel p, int y, string text, int height)
    {
        var l = new Label(); l.AutoSize = false; l.SetBounds(0, y, 520, height); l.Text = text; p.Controls.Add(l);
        return l;
    }

    // ---- picture and video types ----
    void BuildTypesPage(Panel p)
    {
        string winget = Winget();
        AddText(p, 0, "Some picture and video types need a free, open-source add-on. Ticked add-ons are installed together with " +
                      "WallAndLock by winget (Windows' own installer), straight from the maker's site; installing them accepts their " +
                      "license (VLC: GPL, WIC for HEIC: MIT).", 64);
        addons.Add(new Addon { Types = "Videos (all types, iPhone videos too)", Name = "VLC media player", WingetId = "VideoLAN.VLC",
                               Site = "videolan.org", Ready = VlcReady() });
        addons.Add(new Addon { Types = "iPhone photos (.heic, .heif)", Name = "WIC for HEIC", WingetId = "prsyahmi.WicHeic",
                               Site = "github.com/prsyahmi/wic_heic", Ready = WicCanOpen(".heic") });
        int y = 72;
        foreach (Addon a in addons)
        {
            a.Box = new CheckBox(); a.Box.AutoSize = false; a.Box.SetBounds(0, y, 250, 24); a.Box.Text = a.Types;
            a.Box.Checked = !a.Ready && winget != null; a.Box.Enabled = !a.Ready && winget != null;
            var st = new Label(); st.AutoSize = false; st.SetBounds(255, y + 4, 265, 20);
            st.Text = a.Ready ? "Ready" : "Missing – installs " + a.Name;
            st.ForeColor = a.Ready ? Color.ForestGreen : Color.DarkOrange;
            p.Controls.Add(a.Box); p.Controls.Add(st);
            y += 28;
        }
        bool webp = WicCanOpen(".webp"), avif = WicCanOpen(".avif");
        var other = new Label(); other.AutoSize = false; other.SetBounds(0, y + 4, 250, 20); other.Text = ".webp and .avif photos";
        var ost = new Label(); ost.AutoSize = false; ost.SetBounds(255, y + 4, 265, 20);
        ost.Text = webp && avif ? "Ready" : webp ? ".webp ready; .avif skipped" : avif ? ".avif ready; .webp skipped" : "Skipped (no open-source add-on)";
        ost.ForeColor = webp && avif ? Color.ForestGreen : Color.DimGray;
        p.Controls.Add(other); p.Controls.Add(ost);
        y += 34;
        AddText(p, y, winget == null
            ? "winget was not found, so add-ons can't be installed here. Get VLC from videolan.org and WIC for HEIC from github.com/prsyahmi/wic_heic."
            : "Other types (.jpg, .png, .bmp photos) work without add-ons.", 235 - y).ForeColor = Color.DimGray;
    }

    static bool VlcReady()
    {
        var dirs = new List<string>();
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\VideoLAN\VLC"))
                if (k != null && k.GetValue("InstallDir") is string) dirs.Add((string)k.GetValue("InstallDir"));
        }
        catch { }
        dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"VideoLAN\VLC"));
        foreach (string d in dirs) if (!string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "libvlc.dll"))) return true;
        return false;
    }

    // True when Windows has a picture decoder (WIC) for this file type.
    public static bool WicCanOpen(string ext)
    {
        try
        {
            using (RegistryKey inst = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\CLSID\{7ED96837-96F0-4812-B211-F13C24117ED3}\Instance"))
            {
                if (inst == null) return false;
                foreach (string clsid in inst.GetSubKeyNames())
                    using (RegistryKey c = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\CLSID\" + clsid))
                    {
                        string exts = c == null ? null : c.GetValue("FileExtensions") as string;
                        if (exts != null && Array.Exists(exts.Split(','), x => string.Equals(x.Trim(), ext, StringComparison.OrdinalIgnoreCase))) return true;
                    }
            }
        }
        catch { }
        return false;
    }

    // winget is started through a link in the user's own folder, which any program of that user could swap. Setup runs as
    // administrator, so it only uses the link when it leads to winget in Windows' protected app folder.
    static string Winget()
    {
        string link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
        using (SafeFileHandle h = HoldLink(link)) return h != null ? link : null;
    }

    // Opens the link so nobody can change it while it is held. Null when it is missing or leads somewhere else.
    public static SafeFileHandle HoldLink(string link)
    {
        // Read access, others may only read, open existing, the link itself (not what it points to).
        SafeFileHandle h = CreateFile(link, 0x80000000, 1, IntPtr.Zero, 3, 0x00200000 | 0x02000000, IntPtr.Zero);
        if (h.IsInvalid) { h.Dispose(); return null; }
        var data = new byte[16384];
        int got;
        if (DeviceIoControl(h, 0x000900A8 /* FSCTL_GET_REPARSE_POINT */, IntPtr.Zero, 0, data, data.Length, out got, IntPtr.Zero) &&
            got > 12 && BitConverter.ToUInt32(data, 0) == 0x8000001B /* app link */)
        {
            // After a 12-byte start: app family, app id, target, each ended by a zero character.
            string[] part = Encoding.Unicode.GetString(data, 12, got - 12).Split('\0');
            string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"WindowsApps\Microsoft.DesktopAppInstaller_");
            if (part.Length > 2 && part[2].StartsWith(home, StringComparison.OrdinalIgnoreCase) &&
                part[2].EndsWith(@"__8wekyb3d8bbwe\winget.exe", StringComparison.OrdinalIgnoreCase) && !part[2].Contains("..")) return h;
        }
        h.Dispose();
        return null;
    }

    void ShowPage(int n)
    {
        page = n;
        for (int i = 0; i < pages.Length; i++) pages[i].Visible = i == n;
        bool remove = upgrade && optRemove.Checked;
        string[] titles = { "Welcome to WallAndLock " + Version + " Setup", "Install location", "Picture and video types",
                            removing ? "Removing WallAndLock" : "Installing",
                            failed ? "Setup did not finish" : removing ? "WallAndLock is removed" : "WallAndLock is installed" };
        string[] subs = { "Lock screen and desktop backgrounds", upgrade ? "Where WallAndLock is installed" : "Where WallAndLock will be installed", "Add-ons that let WallAndLock show more types",
                          removing ? "Please wait while WallAndLock is removed" : "Please wait while WallAndLock is installed",
                          failed ? "Nothing on your PC was harmed" : "Setup has finished" };
        title.Text = titles[n]; subtitle.Text = subs[n];
        back.Enabled = n == 1 || n == 2;
        back.Visible = n < 3;
        next.Text = n == 0 && remove ? "Remove"
                  : n == 2 ? (!upgrade ? "Install" : Moving ? "Move" : CompareVersion(current, Version) == 0 ? "Repair" : "Update")
                  : n == 4 ? "Finish" : "Next >";
        next.Enabled = n != 3;
        cancel.Enabled = n < 3;
        cancel.Visible = n != 4;
        openNow.Visible = n == 4 && !failed && !removing;
    }

    void Next()
    {
        if (page == 0)
        {
            if (upgrade && optRemove.Checked)
            {
                if (MessageBox.Show(this, "Remove WallAndLock completely?\n\nThis stops WallAndLock and removes it from " + currentDir +
                        ", the Start menu and Installed apps. Your pictures and videos are not touched.", Text,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) StartWork(true);
            }
            else ShowPage(1);
        }
        else if (page == 1)
        {
            string why, dir = InstallFolder.Check(dirBox.Text, currentDir, out why);
            if (dir == null) { MessageBox.Show(this, why, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            targetDir = dir; dirBox.Text = dir;
            ShowPage(2);
        }
        else if (page == 2) StartWork(false);
        else if (page == 4)
        {
            if (!failed && !removing && openNow.Checked) OpenAsUser();
            done = true;
            Close();
        }
    }

    void StartWork(bool remove)
    {
        removing = remove;
        var chosen = addons.FindAll(a => a.Box != null && a.Box.Checked && a.Box.Enabled);
        bar.Maximum = remove ? 3 : 4 + chosen.Count;
        ShowPage(3);
        installing = true;
        var t = new Thread(delegate()
        {
            string error = null;
            try { if (remove) Remove(); else Install(chosen); }
            catch (Exception ex) { error = ex.Message; }
            BeginInvoke((MethodInvoker)delegate
            {
                installing = false;
                failed = error != null;
                done = !failed;
                if (remove)
                    finishText.Text = failed
                        ? "WallAndLock could not be removed:\r\n\r\n" + error + "\r\n\r\nClose any open WallAndLock window and run Setup again."
                        : "WallAndLock is removed from this PC.\r\n\r\nYour current lock screen and desktop pictures stay until you change them in Settings.\r\n\r\n" +
                          "Add-ons such as VLC or WIC for HEIC stay installed; remove them in Settings > Apps > Installed apps if you no longer want them.";
                else
                    finishText.Text = failed
                        ? "WallAndLock could not be installed:\r\n\r\n" + error + "\r\n\r\nClose any open WallAndLock window and run Setup again."
                        : "WallAndLock " + Version + " is installed" + (moved ? " in " + targetDir + ". The old folder " + (oldLeft ? "is removed at the next restart" : "is removed") : "") + ".\r\n\r\n" +
                          (replacing ? "It replaced Wallflow; your settings are kept.\r\n\r\n" : upgrade ? "" : "Open it from the Start menu, choose your folders, then click Save & Apply.\r\n\r\n") +
                          (addonResults.Length > 0 ? "Add-ons:\r\n" + addonResults + "\r\n" : "") +
                          "To remove it later, run this Setup again, or use Settings > Apps > Installed apps.";
                ShowPage(4);
            });
        });
        t.IsBackground = true;
        t.Start();
    }

    bool quiet, moved, oldLeft;

    // 0 = installed, 1 = failed, 2 = the folder given with /dir can't be used.
    public int InstallQuiet(string dir)
    {
        quiet = true;
        if (dir != null)
        {
            string why;
            targetDir = InstallFolder.Check(dir, currentDir, out why);
            if (targetDir == null) return 2;
        }
        try { Install(new List<Addon>()); return 0; }
        catch { return 1; }
    }

    void Step(int n, string text)
    {
        if (quiet) return;
        BeginInvoke((MethodInvoker)delegate { bar.Value = Math.Min(n, bar.Maximum); progress.Text = text; });
    }

    void CloseWallAndLock()
    {
        foreach (Process p in Process.GetProcessesByName("WallAndLock"))
            try
            {
                string f = p.MainModule.FileName;
                if (string.Equals(f, InstalledExe, StringComparison.OrdinalIgnoreCase) || string.Equals(f, Exe(currentDir), StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(5000); }
            }
            catch { }
    }

    void Remove()
    {
        Step(0, "Closing WallAndLock if it is running…");
        CloseWallAndLock();
        Step(1, "Removing WallAndLock…");
        int rc = Run(Exe(currentDir), "--uninstall --quiet");
        if (rc != 0) throw new InvalidOperationException("WallAndLock could not remove itself (code " + rc + ").");
        Step(3, "Done.");
    }

    void Install(List<Addon> chosen)
    {
        Step(0, "Closing WallAndLock if it is running…");
        bool takeOver = replacing && OldProgram.HasBackgroundTask;
        CloseWallAndLock();

        Step(1, "Copying files to " + InstallDir + "…");
        // Made and locked before the program goes in, so nothing can be swapped in between.
        InstallFolder.Prepare(InstallDir, currentDir);
        byte[] exe;
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("WallAndLock.exe"))
        {
            if (s == null) throw new InvalidOperationException("This Setup file is damaged (the program is missing). Download it again.");
            exe = new byte[s.Length];
            int read = 0;
            while (read < exe.Length) { int r = s.Read(exe, read, exe.Length - read); if (r <= 0) break; read += r; }
        }
        string tmp = InstalledExe + ".new";
        File.WriteAllBytes(tmp, exe);
        if (File.Exists(InstalledExe))
        {
            string old = InstalledExe + ".old";
            try { File.Delete(old); } catch { }
            try { File.Delete(InstalledExe); }
            catch (IOException) { File.Move(InstalledExe, old); }   // still in use: replace it, it is removed later
            catch (UnauthorizedAccessException) { File.Move(InstalledExe, old); }
        }
        File.Move(tmp, InstalledExe);
        if (Moving)
            // Settings and the notes of what is turned on (the lock screen part, the screen-off time) move along.
            foreach (string f in new[] { "settings.json", "lockview-on.txt", "screen-off-before.txt", "installed.txt" })
            {
                string from = Path.Combine(currentDir, f), to = Path.Combine(InstallDir, f);
                if (File.Exists(from) && !File.Exists(to)) File.Copy(from, to);
            }

        Step(2, replacing ? "Adding WallAndLock to Windows and replacing Wallflow…" : "Adding WallAndLock to the Start menu and Installed apps…");
        int rc = Run(InstalledExe, "--postinstall");
        if (rc != 0) throw new InvalidOperationException("WallAndLock could not finish installing (code " + rc + ").");

        // Add-ons: a failed one does not stop Setup; the finish page says what to do.
        int n = 3;
        string winget = Winget();
        foreach (Addon a in chosen)
        {
            Step(n++, "Installing " + a.Name + " with winget (from " + a.Site + ")…");
            int arc = -1;
            try
            {
                Download(a.Name, -1, null);
                using (SafeFileHandle held = HoldLink(winget))
                    if (held != null)
                        arc = RunLive(winget, "install --id " + a.WingetId + " --exact --source winget --silent " +
                                              "--accept-package-agreements --accept-source-agreements --disable-interactivity", a.Name);
            }
            catch { }
            Download(null, 0, null);
            bool ok = a.WingetId == "VideoLAN.VLC" ? VlcReady() : WicCanOpen(".heic");
            addonResults.Append("  •  " + a.Name + (ok ? ": installed" : ": could not be installed (code " + arc + ") – get it from " + a.Site) + "\r\n");
        }

        Step(n, "Restarting the background task…");
        // Picks up the new version at once if the signed-in user had already set WallAndLock up. Work files and task of a
        // replaced Wallflow belong to that user, so WallAndLock takes them over as that user.
        // After a move the background task must point to the new folder; the user's own task is made again as that user.
        if (takeOver || Moving) StartAsUser(InstalledExe, "--refresh");
        else Run(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), "/Run /TN WallAndLock");
        if (Moving) { moved = true; oldLeft = !RemoveOldFolder(currentDir); }

        Step(n + 1, "Done.");
    }
    // The old install folder after a move. Its files are WallAndLock's own (Setup only installs into a folder of its own).
    static bool RemoveOldFolder(string dir)
    {
        for (int i = 0; i < 10; i++)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); return true; }
            catch { Thread.Sleep(1000); }
        }
        try
        {
            foreach (string f in Directory.GetFiles(dir)) MoveFileEx(f, null, 4);   // still in use: removed at the next restart
            MoveFileEx(dir, null, 4);
        }
        catch { }
        return false;
    }

    // The download bar: name = what downloads (null hides the bar), percent -1 = not known yet (moving bar).
    void Download(string name, int percent, string detail)
    {
        BeginInvoke((MethodInvoker)delegate
        {
            dlText.Visible = dlBar.Visible = name != null;
            if (name == null) return;
            if (percent < 0) { dlBar.Style = ProgressBarStyle.Marquee; dlText.Text = "Downloading " + name + "…" + (detail != null ? "  " + detail : ""); }
            else
            {
                dlBar.Style = ProgressBarStyle.Continuous;
                dlBar.Value = Math.Max(0, Math.Min(100, percent));
                dlText.Text = "Downloading " + name + " – " + (detail ?? percent + " %");
            }
        });
    }

    // Runs winget and shows its download progress ("12.0 MB / 40.0 MB" or "45%") on the download bar.
    int RunLive(string file, string args, string name)
    {
        var psi = new ProcessStartInfo(file, args);
        psi.UseShellExecute = false; psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = Encoding.UTF8;
        var size = new System.Text.RegularExpressions.Regex(@"([\d.,]+)\s*(KB|MB|GB)\s*/\s*([\d.,]+)\s*(KB|MB|GB)");
        var pct = new System.Text.RegularExpressions.Regex(@"(\d{1,3})\s*%");
        var watch = Stopwatch.StartNew();
        bool known = false;
        using (Process p = Process.Start(psi))
        {
            p.ErrorDataReceived += delegate { };
            p.BeginErrorReadLine();
            var line = new StringBuilder();
            int c;
            while ((c = p.StandardOutput.Read()) >= 0)
            {
                if (c != '\r' && c != '\n') { line.Append((char)c); if (line.Length < 400) continue; }
                string l = line.ToString(); line.Length = 0;
                var m = size.Match(l);
                if (m.Success)
                {
                    double done = Mb(m.Groups[1].Value, m.Groups[2].Value), all = Mb(m.Groups[3].Value, m.Groups[4].Value);
                    if (all > 0) { known = true; Download(name, (int)(done * 100 / all), string.Format("{0:0.0} MB of {1:0.0} MB", done, all)); }
                    continue;
                }
                var q = pct.Match(l);
                if (q.Success) { known = true; Download(name, int.Parse(q.Groups[1].Value), null); continue; }
                if (!known) Download(name, -1, "(" + (int)watch.Elapsed.TotalSeconds + " s)");
                if (l.IndexOf("Starting package install", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    l.IndexOf("Installing", StringComparison.OrdinalIgnoreCase) >= 0)
                    BeginInvoke((MethodInvoker)delegate { dlText.Text = "Installing " + name + "…"; dlBar.Style = ProgressBarStyle.Marquee; });
            }
            p.WaitForExit();
            return p.ExitCode;
        }
    }

    static double Mb(string v, string unit)
    {
        double d;
        if (!double.TryParse(v.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) return 0;
        return unit == "KB" ? d / 1024 : unit == "GB" ? d * 1024 : d;
    }

    static int Run(string file, string args)
    {
        var psi = new ProcessStartInfo(file, args);
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        using (Process p = Process.Start(psi))
        {
            p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode;
        }
    }

    void OpenAsUser()
    {
        if (!StartAsUser(InstalledExe, "")) MessageBox.Show(this, "Open WallAndLock from the Start menu.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // Setup runs as administrator (possibly a different account); WallAndLock must run as the signed-in user, so it is
    // started with the rights of that user's desktop (Explorer).
    static bool StartAsUser(string exe, string args)
    {
        IntPtr proc = IntPtr.Zero, tok = IntPtr.Zero, dup = IntPtr.Zero;
        try
        {
            IntPtr shell = GetShellWindow();
            uint pid;
            if (shell == IntPtr.Zero || GetWindowThreadProcessId(shell, out pid) == 0) return false;
            proc = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, pid);
            if (proc == IntPtr.Zero || !OpenProcessToken(proc, 0x0002 /* DUPLICATE */, out tok)) return false;
            // TOKEN_QUERY | ASSIGN_PRIMARY | DUPLICATE | ADJUST_DEFAULT | ADJUST_SESSIONID
            if (!DuplicateTokenEx(tok, 0x0008 | 0x0001 | 0x0002 | 0x0080 | 0x0100, IntPtr.Zero, 2, 1, out dup)) return false;
            var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(si);
            PROCESS_INFORMATION pi;
            var cmd = new StringBuilder("\"" + exe + "\" " + args);
            if (!CreateProcessWithTokenW(dup, 0, exe, cmd, 0, IntPtr.Zero, Path.GetDirectoryName(exe), ref si, out pi)) return false;
            CloseHandle(pi.hProcess); CloseHandle(pi.hThread);
            return true;
        }
        catch { return false; }
        finally
        {
            if (dup != IntPtr.Zero) CloseHandle(dup);
            if (tok != IntPtr.Zero) CloseHandle(tok);
            if (proc != IntPtr.Zero) CloseHandle(proc);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO
    {
        public int cb; public string lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr input, int inputSize, byte[] output, int outputSize, out int returned, IntPtr overlapped);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool MoveFileEx(string from, string to, int flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool DuplicateTokenEx(IntPtr token, uint access, IntPtr sa, int impersonationLevel, int tokenType, out IntPtr newToken);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcessWithTokenW(IntPtr token, int logonFlags, string app, StringBuilder cmd, int flags, IntPtr env,
        string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
}
