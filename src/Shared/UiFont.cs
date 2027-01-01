// WallAndLock - the font of the windows: Windows has one made for each kind of letters.
// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;

static class UiFont
{
    const string Usual = "Segoe UI";

    // Without its own font, Chinese or Thai is put together from whatever fonts have the letters, and looks uneven.
    static string ForLanguage(string code)
    {
        switch (code.Split('-')[0])
        {
            case "ja": return "Yu Gothic UI";
            case "zh": return "Microsoft YaHei UI";
            case "ko": return "Malgun Gothic";
            case "th": return "Leelawadee UI";
            case "hi": case "bn": return "Nirmala UI";
            default: return Usual;
        }
    }

    // The font for the language on screen now; the usual one when this PC does not have it.
    public static Font Make(float size, FontStyle style = FontStyle.Regular, GraphicsUnit unit = GraphicsUnit.Point)
    {
        string name = ForLanguage(Texts.Code);
        var f = new Font(name, size, style, unit);
        if (f.Name == name || name == Usual) return f;
        f.Dispose();
        return new Font(Usual, size, style, unit);
    }
}
