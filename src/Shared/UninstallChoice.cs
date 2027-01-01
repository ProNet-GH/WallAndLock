// WallAndLock - the question of the uninstall: keep the settings and data, or remove them as well.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Windows.Forms;

// The same window from Installed apps, from the shortcut and from Setup.
class UninstallChoice : Form
{
    public const string RemoveDataOption = "--removedata";
    // Exit code of the uninstall: the program is gone, but the settings and data could not be deleted.
    public const int DataLeft = 4;
    // Written like this so it is right for every account, also when an administrator of another account helps.
    const string DataFolder = @"%LOCALAPPDATA%\WallAndLock";

    readonly RadioButton keep = new RadioButton(), remove = new RadioButton();

    // True: remove the data as well. False: keep it. Null: cancelled, nothing may be uninstalled.
    public static bool? Ask(IWin32Window owner, string installDir)
    {
        using (var f = new UninstallChoice(installDir, owner == null))
            return f.ShowDialog(owner) == DialogResult.OK ? f.remove.Checked : (bool?)null;
    }

    // "--removedata" or "/removedata": for uninstalling without a window, which keeps the data otherwise.
    public static bool RemovesData(string[] args)
    {
        return Array.Exists(args, a => a.TrimStart('/', '-').Equals(RemoveDataOption.TrimStart('-'), StringComparison.OrdinalIgnoreCase));
    }

    // What the last message says about the settings and data.
    public static string ResultText(bool removeData, bool dataLeft)
    {
        return Texts.Get(!removeData ? "remove.end.kept" : dataLeft ? "remove.end.left" : "remove.end.deleted", DataFolder);
    }

    UninstallChoice(string installDir, bool alone)
    {
        Text = Texts.Get("remove.title");
        Font = UiFont.Make(9.5f);
        Mirror.Apply(this);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = alone;
        StartPosition = alone ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        float scale = 1f;
        try { using (Graphics g = CreateGraphics()) scale = Math.Max(1f, g.DpiX / 96f); } catch { }
        Func<int, int> px = n => (int)Math.Round(n * scale);

        var rows = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(px(16)) };
        Action<string, int, int, Color> text = delegate(string key, int left, int below, Color color)
        {
            rows.Controls.Add(new Label { Text = Texts.Get(key, installDir), AutoSize = true, MaximumSize = new Size(px(480 - left), 0), ForeColor = color, UseMnemonic = false,
                                          Margin = Texts.RightToLeft ? new Padding(0, 0, px(left), px(below)) : new Padding(px(left), 0, 0, px(below)) });
        };
        Action<RadioButton, string> choice = delegate(RadioButton b, string key)
        {
            b.Text = Texts.Get(key); b.AutoSize = true; b.Margin = new Padding(0, 0, 0, px(2)); b.UseMnemonic = false;
            rows.Controls.Add(b);
        };
        text("remove.ask", 0, 16, SystemColors.ControlText);
        choice(keep, "remove.keep"); text("remove.keep.about", 18, 12, Color.DimGray);
        choice(remove, "remove.data"); text("remove.data.about", 18, 18, Color.DimGray);
        keep.Checked = true;

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                                            Anchor = AnchorStyles.Right, Margin = Padding.Empty, WrapContents = false };
        Func<string, DialogResult, Button> button = delegate(string key, DialogResult result)
        {
            var b = new Button { Text = Texts.Get(key), DialogResult = result, AutoSize = true, MinimumSize = new Size(px(90), px(30)), Margin = new Padding(px(4), 0, px(4), 0) };
            buttons.Controls.Add(b);
            return b;
        };
        CancelButton = button("common.cancel", DialogResult.Cancel);
        AcceptButton = button("setup.button.remove", DialogResult.OK);
        rows.Controls.Add(buttons);
        Controls.Add(rows);
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        ActiveControl = keep;
        Shown += delegate { Activate(); };
    }
}
