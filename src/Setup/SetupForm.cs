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
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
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
        OnlyWindowsParts();
        return Start(args);
    }

    // First of all: Windows' own parts (.dll files) come only from the Windows folder. Otherwise a file with such a name beside
    // this Setup, for example in Downloads, would be started as administrator.
    public static void OnlyWindowsParts() { SetDefaultDllDirectories(0x800 /* SYSTEM32 */); }

    // On its own, so nothing of the windows is loaded before the line above.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Start(string[] args)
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
    [DllImport("kernel32.dll")] static extern bool SetDefaultDllDirectories(uint folders);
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

    readonly Label title = new Label(), subtitle = new Label(), line2 = new Label();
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

    // A free, open-source add-on that lets WallAndLock show more picture or video types; installed with winget.
    class Addon
    {
        public string Types, Name, WingetId, Site;
        public bool Ready;
        public CheckBox Box;
    }

    public SetupForm()
    {
        Text = Texts.Get("setup.title", Version);
        // Sizes below are for 100 % screen scaling; at the end every box is grown by Windows' text size (125 %, 150 %...),
        // so no text is cut off. (Text sizes in points already follow it.)
        SuspendLayout();
        AutoScaleMode = AutoScaleMode.None;
        Font = UiFont.Make(9f);
        Mirror.Apply(this);
        ClientSize = new Size(560, 380);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        header.SetBounds(0, 0, 560, 70); header.BackColor = Color.White;
        title.SetBounds(20, 10, 520, 28); title.Font = UiFont.Make(12f, FontStyle.Bold);
        subtitle.SetBounds(22, 42, 520, 22);
        header.Controls.Add(title); header.Controls.Add(subtitle);
        var line = new Label(); line.SetBounds(0, 70, 560, 1); line.BorderStyle = BorderStyle.Fixed3D;
        body.SetBounds(20, 85, 520, 235);
        line2.SetBounds(0, 330, 560, 1); line2.BorderStyle = BorderStyle.Fixed3D;
        back.SetBounds(282, 342, 85, 28); back.Text = Texts.Get("setup.back");
        next.SetBounds(370, 342, 85, 28); next.Text = Texts.Get("setup.next");
        cancel.SetBounds(465, 342, 85, 28); cancel.Text = Texts.Get("common.cancel");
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
        string about = Texts.Get("setup.about") + "\n\n";
        if (!upgrade)
            AddText(pages[0], 0, about + Texts.Get("setup.continue"));
        else
        {
            int cmp = CompareVersion(current, Version);
            AddText(pages[0], 0, about + Texts.Get("setup.already", current), 84);
            optInstall.Text = cmp < 0 ? Texts.Get("setup.update", Version)
                            : cmp == 0 ? Texts.Get("setup.repair", Version)
                            : Texts.Get("setup.older", Version, current);
            optRemove.Text = Texts.Get("setup.remove");
            optInstall.SetBounds(10, 88, 510, 26); optRemove.SetBounds(10, 118, 510, 26);
            optInstall.Checked = true;
            optInstall.CheckedChanged += delegate { ShowPage(0); };
            pages[0].Controls.Add(optInstall); pages[0].Controls.Add(optRemove);
        }

        // 1: folder; on an update the folder it is in now, which can be changed to move it
        AddText(pages[1], 0, Texts.Get(upgrade ? "setup.folder.now" : "setup.folder.new"), 34);
        dirBox.SetBounds(0, 36, 400, 24); dirBox.Text = targetDir; dirBox.RightToLeft = RightToLeft.No; pages[1].Controls.Add(dirBox);
        var browse = new Button(); browse.SetBounds(408, 35, 112, 26); browse.Text = Texts.Get("setup.browse"); pages[1].Controls.Add(browse);
        browse.Click += delegate
        {
            using (var d = new FolderBrowserDialog())
            {
                d.Description = Texts.Get("setup.browse.hint");
                string up = Path.GetDirectoryName(dirBox.Text.Trim().TrimEnd('\\'));
                if (up != null && Directory.Exists(up)) d.SelectedPath = up;
                if (d.ShowDialog(this) == DialogResult.OK)
                    dirBox.Text = string.Equals(Path.GetFileName(d.SelectedPath.TrimEnd('\\')), InstallFolder.Name, StringComparison.OrdinalIgnoreCase)
                        ? d.SelectedPath.TrimEnd('\\') : Path.Combine(d.SelectedPath, InstallFolder.Name);
            }
        };
        AddText(pages[1], 72, Texts.Get("setup.adds"));

        // 2: picture and video types
        BuildTypesPage(pages[2]);

        // 3: working
        progress.SetBounds(0, 0, 520, 60); pages[3].Controls.Add(progress);
        bar.SetBounds(0, 66, 520, 22); bar.Minimum = 0; pages[3].Controls.Add(bar);
        dlText.SetBounds(0, 104, 520, 22); dlText.AutoSize = false; dlText.Visible = false; pages[3].Controls.Add(dlText);
        dlBar.SetBounds(0, 128, 520, 18); dlBar.Minimum = 0; dlBar.Maximum = 100; dlBar.Visible = false; pages[3].Controls.Add(dlBar);

        // 4: finished
        finishText.SetBounds(0, 0, 520, 195); pages[4].Controls.Add(finishText);
        openNow.SetBounds(0, 205, 520, 24); openNow.Text = Texts.Get("setup.openNow"); openNow.Checked = true; pages[4].Controls.Add(openNow);

        back.Click += delegate { if (page == 1) ShowPage(0); else if (page == 2) ShowPage(1); };
        next.Click += delegate { Next(); };
        cancel.Click += delegate { Close(); };
        FormClosing += delegate(object s, FormClosingEventArgs e)
        {
            if (installing) { e.Cancel = true; return; }
            if (!done && page < 3 && e.CloseReason == CloseReason.UserClosing &&
                Notice.Show(this, Texts.Get("setup.cancel.ask"), Text,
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
        Mirror.Inside(header, header.Width);
        foreach (Panel p in pages) Mirror.Inside(p, body.Width);
        bar.RightToLeftLayout = dlBar.RightToLeftLayout = true;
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
        AddText(p, 0, Texts.Get("setup.types.about"), 80);
        addons.Add(new Addon { Types = Texts.Get("setup.types.videos"), Name = "VLC media player", WingetId = "VideoLAN.VLC",
                               Site = "videolan.org", Ready = VlcReady() });
        addons.Add(new Addon { Types = Texts.Get("setup.types.heic"), Name = "WIC for HEIC", WingetId = "prsyahmi.WicHeic",
                               Site = "github.com/prsyahmi/wic_heic", Ready = WicCanOpen(".heic") });
        int y = 84;
        foreach (Addon a in addons)
        {
            a.Box = new CheckBox(); a.Box.AutoSize = false; a.Box.SetBounds(0, y, 250, 24); a.Box.Text = a.Types;
            a.Box.Checked = !a.Ready && winget != null; a.Box.Enabled = !a.Ready && winget != null;
            var st = new Label(); st.AutoSize = false; st.SetBounds(255, y + 4, 265, 20);
            st.Text = a.Ready ? Texts.Get("setup.types.ready") : Texts.Get("setup.types.missing", a.Name);
            st.ForeColor = a.Ready ? Color.ForestGreen : Color.DarkOrange;
            p.Controls.Add(a.Box); p.Controls.Add(st);
            y += 28;
        }
        bool webp = WicCanOpen(".webp"), avif = WicCanOpen(".avif");
        var other = new Label(); other.AutoSize = false; other.SetBounds(0, y + 4, 250, 20); other.Text = Texts.Get("setup.types.web");
        var ost = new Label(); ost.AutoSize = false; ost.SetBounds(255, y + 4, 265, 20);
        ost.Text = webp && avif ? Texts.Get("setup.types.ready") : webp || avif ? Texts.Get("setup.types.halfReady", webp ? ".webp" : ".avif", webp ? ".avif" : ".webp") : Texts.Get("setup.types.skipped");
        ost.ForeColor = webp && avif ? Color.ForestGreen : Color.DimGray;
        p.Controls.Add(other); p.Controls.Add(ost);
        y += 34;
        AddText(p, y, Texts.Get(winget == null ? "setup.types.noWinget" : "setup.types.others"), 235 - y).ForeColor = Color.DimGray;
    }

    static bool VlcReady() { return VlcFolder.Find() != null; }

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

    // The link to winget is in the user's own folder, where any program of that user could swap it. Setup runs as
    // administrator, so the link is only read: what is started is the real winget in Windows' protected app folder.
    static string Winget()
    {
        return WingetTarget(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe"));
    }

    // Where the link leads. Null when it is missing or leads to anything but winget in the protected folder.
    public static string WingetTarget(string link)
    {
        // Read access, others may only read, open existing, the link itself (not what it points to).
        using (SafeFileHandle h = CreateFile(link, 0x80000000, 1, IntPtr.Zero, 3, 0x00200000 | 0x02000000, IntPtr.Zero))
        {
            if (h.IsInvalid) return null;
            var data = new byte[16384];
            int got;
            if (!DeviceIoControl(h, 0x000900A8 /* FSCTL_GET_REPARSE_POINT */, IntPtr.Zero, 0, data, data.Length, out got, IntPtr.Zero) ||
                got <= 12 || BitConverter.ToUInt32(data, 0) != 0x8000001B /* app link */) return null;
            // After a 12-byte start: app family, app id, target, each ended by a zero character.
            string[] part = Encoding.Unicode.GetString(data, 12, got - 12).Split('\0');
            return part.Length > 2 && IsRealWinget(part[2]) && File.Exists(part[2]) ? part[2] : null;
        }
    }

    // Exactly <Program Files>\WindowsApps\Microsoft.DesktopAppInstaller_<version>__8wekyb3d8bbwe\winget.exe
    // (the ending is Microsoft's own mark; only Windows can make folders there).
    public static bool IsRealWinget(string file)
    {
        string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"WindowsApps\Microsoft.DesktopAppInstaller_");
        const string end = @"__8wekyb3d8bbwe\winget.exe";
        if (file.Length <= home.Length + end.Length || !file.StartsWith(home, StringComparison.OrdinalIgnoreCase) ||
            !file.EndsWith(end, StringComparison.OrdinalIgnoreCase)) return false;
        return file.IndexOfAny(new[] { '\\', '/', ':' }, home.Length, file.Length - home.Length - end.Length) < 0;
    }

    void ShowPage(int n)
    {
        page = n;
        for (int i = 0; i < pages.Length; i++) pages[i].Visible = i == n;
        bool remove = upgrade && optRemove.Checked;
        string[] titles = { "welcome", "folder", "types", removing ? "removing" : "installing", failed ? "failed" : removing ? "removed" : "installed" };
        string[] subs = { "welcome.sub", upgrade ? "folder.now" : "folder.new", "types.sub", titles[3] + ".sub", failed ? "failed.sub" : "done.sub" };
        title.Text = Texts.Get("setup.page." + titles[n], Version); subtitle.Text = Texts.Get("setup.page." + subs[n]);
        back.Enabled = n == 1 || n == 2;
        back.Visible = n < 3;
        next.Text = Texts.Get(n == 0 && remove ? "setup.button.remove"
                  : n == 2 ? (!upgrade ? "setup.button.install" : Moving ? "setup.button.move" : CompareVersion(current, Version) == 0 ? "setup.button.repair" : "setup.button.update")
                  : n == 4 ? "setup.finish" : "setup.next");
        PlaceButtons();
        next.Enabled = n != 3;
        cancel.Enabled = n < 3;
        cancel.Visible = n != 4;
        openNow.Visible = n == 4 && !failed && !removing;
    }

    // From the right side, each as wide as its text needs.
    void PlaceButtons()
    {
        int x = line2.Width - next.Height * 10 / 28;
        foreach (Button b in new[] { cancel, next, back })
        {
            b.Width = Math.Max(next.Height * 85 / 28, TextRenderer.MeasureText(b.Text, Font).Width + next.Height * 2 / 3);
            x -= b.Width;
            b.Left = x;
            x -= next.Height * (b == cancel ? 10 : 3) / 28;
        }
    }

    void Next()
    {
        if (page == 0)
        {
            if (upgrade && optRemove.Checked)
            {
                bool? choice = UninstallChoice.Ask(this, currentDir);
                if (choice == null) return;
                removeData = choice.Value;
                StartWork(true);
            }
            else ShowPage(1);
        }
        else if (page == 1)
        {
            string why, dir = InstallFolder.Check(dirBox.Text, currentDir, out why);
            if (dir == null) { Notice.Show(this, why, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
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
                finishText.Text = failed ? Texts.Get(remove ? "setup.end.notRemoved" : "setup.end.notInstalled", error)
                                : remove ? RemovedText() : InstalledText();
                ShowPage(4);
            });
        });
        t.IsBackground = true;
        t.Start();
    }

    bool quiet;
    string installedText = "setup.end.installed";   // or what became of the old folder after a move

    bool removeData, dataLeft;

    string RemovedText() { return Texts.Get("setup.end.removed") + "\n\n" + UninstallChoice.ResultText(removeData, dataLeft); }

    // What the last page says after installing.
    string InstalledText()
    {
        string s = Texts.Get(installedText, Version, targetDir) + "\n\n";
        if (!upgrade) s += Texts.Get("setup.end.first") + "\n\n";
        if (addonResults.Length > 0) s += Texts.Get("setup.end.addons") + "\n" + addonResults + "\n";
        return s + Texts.Get("setup.end.later");
    }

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
        Step(0, Texts.Get("setup.step.closing"));
        CloseWallAndLock();
        Step(1, Texts.Get("setup.step.removing"));
        // The uninstall of an older version does not know the choice, and would delete the settings.
        if (CompareVersion(current, Version) < 0) CopyProgram(Exe(currentDir));
        int rc = Run(Exe(currentDir), "--uninstall --quiet" + (removeData ? " " + UninstallChoice.RemoveDataOption : ""));
        dataLeft = rc == UninstallChoice.DataLeft;
        if (rc != 0 && !dataLeft) throw new InvalidOperationException(Texts.Get("setup.error.remove", rc));
        Step(3, Texts.Get("setup.step.done"));
    }

    // Puts the program that is inside this Setup in place, over the old one.
    static void CopyProgram(string target)
    {
        byte[] exe;
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("WallAndLock.exe"))
        {
            if (s == null) throw new InvalidOperationException(Texts.Get("setup.error.damaged"));
            exe = new byte[s.Length];
            int read = 0;
            while (read < exe.Length) { int r = s.Read(exe, read, exe.Length - read); if (r <= 0) break; read += r; }
        }
        string tmp = target + ".new";
        File.WriteAllBytes(tmp, exe);
        if (File.Exists(target))
        {
            string old = target + ".old";
            try { File.Delete(old); } catch { }
            try { File.Delete(target); }
            catch (IOException) { File.Move(target, old); }   // still in use: replace it, it is removed later
            catch (UnauthorizedAccessException) { File.Move(target, old); }
        }
        File.Move(tmp, target);
    }

    void Install(List<Addon> chosen)
    {
        Step(0, Texts.Get("setup.step.closing"));
        CloseWallAndLock();

        Step(1, Texts.Get("setup.step.copying", InstallDir));
        // Made and locked before the program goes in, so nothing can be swapped in between.
        InstallFolder.Prepare(InstallDir, currentDir);
        CopyProgram(InstalledExe);
        if (Moving)
            // Settings and the notes of what is turned on (the lock screen part, the screen-off time) move along.
            foreach (string f in new[] { "settings.json", "lockview-on.txt", "screen-off-before.txt", "installed.txt" })
            {
                string from = Path.Combine(currentDir, f), to = Path.Combine(InstallDir, f);
                if (File.Exists(from) && !File.Exists(to)) File.Copy(from, to);
            }

        Step(2, Texts.Get("setup.step.adding"));
        int rc = Run(InstalledExe, "--postinstall");
        if (rc != 0) throw new InvalidOperationException(Texts.Get("setup.error.install", rc));

        // Add-ons: a failed one does not stop Setup; the finish page says what to do.
        int n = 3;
        string winget = Winget();
        foreach (Addon a in chosen)
        {
            Step(n++, Texts.Get("setup.step.addon", a.Name, a.Site));
            int arc = -1;
            try
            {
                Download(a.Name, -1, null);
                if (winget != null)
                    arc = RunLive(winget, "install --id " + a.WingetId + " --exact --source winget --silent " +
                                          "--accept-package-agreements --accept-source-agreements --disable-interactivity", a.Name);
            }
            catch { }
            Download(null, 0, null);
            bool ok = a.WingetId == "VideoLAN.VLC" ? VlcReady() : WicCanOpen(".heic");
            addonResults.Append("  •  " + Texts.Get(ok ? "setup.end.addon" : "setup.end.addonFailed", a.Name, arc, a.Site) + "\n");
        }

        Step(n, Texts.Get("setup.step.restarting"));
        // Picks up the new version at once if the signed-in user had already set WallAndLock up.
        // After a move the background task must point to the new folder; the user's own task is made again as that user.
        if (Moving) SignedInUser.Start(InstalledExe, "--refresh");
        else Run(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), "/Run /TN WallAndLock");
        if (Moving) installedText = RemoveOldFolder(currentDir);

        Step(n + 1, Texts.Get("setup.step.done"));
    }

    // The old install folder after a move: WallAndLock's own files go, and the folder when nothing else is in it.
    // Returns the text that says what became of it.
    static string RemoveOldFolder(string dir)
    {
        if (!Directory.Exists(dir)) return "setup.end.moved";
        var left = new List<string>(ProgramFolder.OtherFiles) { ProgramFolder.Exe, ProgramFolder.RemovedExe };
        for (int i = 0; i < left.Count; i++) left[i] = Path.Combine(dir, left[i]);
        for (int i = 0; i < 10; i++)
        {
            left.RemoveAll(Deleted);
            if (left.Count == 0) break;
            Thread.Sleep(1000);
        }
        if (!Directory.Exists(dir)) return "setup.end.moved";   // someone else removed it meanwhile
        bool others = Array.Exists(Directory.GetFileSystemEntries(dir), f => !left.Contains(f, StringComparer.OrdinalIgnoreCase));
        foreach (string f in left) MoveFileEx(f, null, 4);   // still in use: removed at the next restart
        if (others) return "setup.end.movedKept";
        if (left.Count == 0) try { Directory.Delete(dir); return "setup.end.moved"; } catch { }
        MoveFileEx(dir, null, 4);   // only when it is empty then
        return "setup.end.movedLater";
    }

    static bool Deleted(string file)
    {
        try { File.Delete(file); return true; } catch { return false; }
    }

    // The download bar: name = what downloads (null hides the bar), percent -1 = not known yet (moving bar).
    void Download(string name, int percent, string detail)
    {
        BeginInvoke((MethodInvoker)delegate
        {
            dlText.Visible = dlBar.Visible = name != null;
            if (name == null) return;
            if (percent < 0) { dlBar.Style = ProgressBarStyle.Marquee; dlText.Text = Texts.Get("setup.download", name) + (detail != null ? "  " + detail : ""); }
            else
            {
                dlBar.Style = ProgressBarStyle.Continuous;
                dlBar.Value = Math.Max(0, Math.Min(100, percent));
                dlText.Text = Texts.Get("setup.download.part", name, detail ?? percent + " %");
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
                    if (all > 0) { known = true; Download(name, (int)(done * 100 / all), Texts.Get("setup.download.size", done, all)); }
                    continue;
                }
                var q = pct.Match(l);
                if (q.Success) { known = true; Download(name, int.Parse(q.Groups[1].Value), null); continue; }
                if (!known) Download(name, -1, "(" + (int)watch.Elapsed.TotalSeconds + " s)");
                if (l.IndexOf("Starting package install", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    l.IndexOf("Installing", StringComparison.OrdinalIgnoreCase) >= 0)
                    BeginInvoke((MethodInvoker)delegate { dlText.Text = Texts.Get("setup.download.installing", name); dlBar.Style = ProgressBarStyle.Marquee; });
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
        if (!SignedInUser.Start(InstalledExe, "")) Notice.Show(this, Texts.Get("setup.openLater"), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr input, int inputSize, byte[] output, int outputSize, out int returned, IntPtr overlapped);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool MoveFileEx(string from, string to, int flags);
}
