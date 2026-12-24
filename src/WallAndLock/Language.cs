// WallAndLock - the language chosen in the window.
// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

// Kept in a small file of its own, so the window, the icon by the clock and the lock screen part all follow it at once.
static class Language
{
    public const string FileName = "language.txt";
    static string ChoiceFile { get { return Path.Combine(Program.Dir, FileName); } }

    // The chosen language, or "" for the same as the computer.
    static string Chosen()
    {
        try { return File.Exists(ChoiceFile) ? File.ReadAllText(ChoiceFile).Trim() : ""; } catch { return ""; }
    }

    public static void Load() { Texts.Use(Chosen()); }

    static void Save(string code)
    {
        if (code.Length == 0) File.Delete(ChoiceFile);
        else { Directory.CreateDirectory(Program.Dir); File.WriteAllText(ChoiceFile, code); }
    }

    // The menu: "Same as the computer", then every language from A to Z by its English name. changed runs after another choice.
    public static ComboBox Menu(MethodInvoker changed)
    {
        var codes = new List<string>(Texts.Languages());
        codes.Sort((a, b) => string.Compare(Texts.MenuName(a), Texts.MenuName(b), System.StringComparison.InvariantCulture));
        codes.Insert(0, "");
        var menu = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, MaxDropDownItems = 25 };
        menu.Items.Add(Texts.Get("language.computer"));
        for (int i = 1; i < codes.Count; i++) menu.Items.Add(Texts.MenuName(codes[i]));
        menu.SelectedIndex = System.Math.Max(0, codes.IndexOf(Chosen()));
        menu.SelectionChangeCommitted += delegate
        {
            string code = codes[menu.SelectedIndex];
            try { Save(code); } catch (System.Exception ex) { Notice.Show(null, ex.Message, "WallAndLock", MessageBoxButtons.OK, MessageBoxIcon.Information); }
            Texts.Use(code);
            int at = menu.SelectedIndex;
            menu.Items[0] = Texts.Get("language.computer");
            menu.SelectedIndex = at;
            changed();
        };
        return menu;
    }
}

// One choice in a list: what is saved (Key) and what is shown (Text, in the chosen language).
class Choice
{
    readonly string name;
    public Choice(string key, string name) { Key = key; this.name = name; }
    public Choice(string key) : this(key, "choice." + key) { }
    public string Key { get; private set; }
    public string Text { get { return Texts.Has(name) ? Texts.Get(name) : Key; } }
    public override string ToString() { return Text; }

    public static object[] List(params string[] keys) { return System.Array.ConvertAll(keys, k => (object)new Choice(k)); }
}
