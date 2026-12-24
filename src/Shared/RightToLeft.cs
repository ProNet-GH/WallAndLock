// WallAndLock - windows and messages for languages that are read from right to left (Arabic, Persian).
// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Windows.Forms;

static class Mirror
{
    // Windows mirrors what stands directly in the window; tables, menus and flowing rows mirror themselves.
    public static void Apply(Form f)
    {
        f.RightToLeftLayout = Texts.RightToLeft;
        f.RightToLeft = Texts.RightToLeft ? RightToLeft.Yes : RightToLeft.No;
    }

    // Windows does not mirror what stands inside a plain panel: this does.
    public static void Inside(Control panel, int width)
    {
        if (!Texts.RightToLeft) return;
        foreach (Control c in panel.Controls) if (c.Dock == DockStyle.None) c.Left = width - c.Right;
    }

    // The same for a part that is drawn by the program itself.
    public static Rectangle Flip(Rectangle r, int width)
    {
        return Texts.RightToLeft ? new Rectangle(width - r.Right, r.Top, r.Width, r.Height) : r;
    }
}

// Every message box of the program, in the reading direction of the chosen language.
static class Notice
{
    public static DialogResult Show(IWin32Window owner, string text, string title, MessageBoxButtons buttons = MessageBoxButtons.OK,
        MessageBoxIcon icon = MessageBoxIcon.None, MessageBoxDefaultButton first = MessageBoxDefaultButton.Button1, MessageBoxOptions options = 0)
    {
        if (Texts.RightToLeft) options |= MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign;
        return MessageBox.Show(owner, text, title, buttons, icon, first, options);
    }
}
