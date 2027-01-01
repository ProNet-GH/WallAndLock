// WallAndLock - a row of buttons that are as wide as their texts.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Windows.Forms;

static class ButtonRow
{
    // Puts the buttons side by side, some from the left and some from the right side of the window, each at least as wide
    // as its MinimumSize. The window gets wider when the texts of this language need it. Returns the width they need.
    public static int Place(Form f, int y, int height, Button[] left, Button[] right)
    {
        const int edge = 12, gap = 8;
        int need = 2 * edge - gap;
        foreach (Button[] side in new[] { left, right })
            foreach (Button b in side)
            {
                f.Controls.Add(b);
                b.Size = new Size(Math.Max(b.MinimumSize.Width, TextRenderer.MeasureText(b.Text, b.Font).Width + 22), height);
                need += b.Width + gap;
            }
        if (need > f.ClientSize.Width) f.ClientSize = new Size(need, f.ClientSize.Height);
        int x = edge;
        foreach (Button b in left) { b.Location = new Point(x, y); x += b.Width + gap; }
        x = f.ClientSize.Width - edge;
        for (int i = right.Length - 1; i >= 0; i--) { x -= right[i].Width; right[i].Location = new Point(x, y); x -= gap; }
        return need;
    }
}
