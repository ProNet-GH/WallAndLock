// WallAndLock - the texts on screen, in the chosen language.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Every language is one file in src\Texts, built into the program (build.bat). A new language is one new file there:
// the language menu is made from the files that are in the program. A text that is missing shows in English.
static class Texts
{
    const string Start = "Texts.", End = ".json";
    static readonly Dictionary<string, string> english = Read("en");

    class Chosen { public string Code = "en"; public Dictionary<string, string> Texts = english; public CultureInfo Culture = CultureInfo.GetCultureInfo("en"); }
    static readonly Chosen inEnglish = new Chosen();
    static volatile Chosen now = Load(ForComputer());

    // Log files are always in English: a thread that writes one sets this.
    public static bool EnglishHere { get { return englishHere; } set { englishHere = value; } }
    [ThreadStatic] static bool englishHere;

    public static string Code { get { return now.Code; } }

    // Every language in the program: "en", "sv", "pt-BR"...
    public static List<string> Languages()
    {
        var l = new List<string>();
        foreach (string n in typeof(Texts).Assembly.GetManifestResourceNames())
            if (n.StartsWith(Start, StringComparison.Ordinal) && n.EndsWith(End, StringComparison.Ordinal))
                l.Add(n.Substring(Start.Length, n.Length - Start.Length - End.Length));
        return l;
    }

    // True while the texts are read from right to left.
    public static bool RightToLeft { get { return !englishHere && now.Culture.TextInfo.IsRightToLeft; } }

    // The name in the language menu: in English, then its own ("Swedish - Svenska").
    public static string MenuName(string code)
    {
        string english = code == "bn" ? "Bengali" : CultureInfo.GetCultureInfo(code).EnglishName, own = NameOf(code);   // Windows says "Bangla"
        return english == own ? own : english + " - " + own;
    }

    // A language's own name: "Svenska", "Deutsch".
    static string NameOf(string code)
    {
        if (code == "id") return "Bahasa Indonesia";   // Windows only says "Indonesia"
        CultureInfo c = CultureInfo.GetCultureInfo(code);
        return c.TextInfo.ToUpper(c.NativeName.Substring(0, 1)) + c.NativeName.Substring(1);
    }

    // Shows this language from now on; empty or unknown = the same as the computer.
    public static void Use(string code)
    {
        if (string.IsNullOrEmpty(code) || !Languages().Contains(code)) code = ForComputer();
        if (code != now.Code) now = Load(code);
    }

    // The language of Windows, else English. "pt-PT" gets "pt-BR" when that is the only Portuguese.
    static string ForComputer()
    {
        CultureInfo c = CultureInfo.CurrentUICulture;
        List<string> all = Languages();
        if (all.Contains(c.Name)) return c.Name;
        return all.Find(l => l == c.TwoLetterISOLanguageName || l.StartsWith(c.TwoLetterISOLanguageName + "-", StringComparison.Ordinal)) ?? "en";
    }

    static Chosen Load(string code)
    {
        try
        {
            var c = new Chosen { Code = code, Texts = Read(code), Culture = CultureInfo.GetCultureInfo(code) };
            if (c.Culture.TextInfo.IsRightToLeft)
                foreach (string key in new List<string>(c.Texts.Keys)) c.Texts[key] = Marked(c.Texts[key]);
            return c;
        }
        catch { return inEnglish; }
    }

    static Dictionary<string, string> Read(string code)
    {
        using (Stream s = typeof(Texts).Assembly.GetManifestResourceStream(Start + code + End))
        using (var r = new StreamReader(s, Encoding.UTF8))
            return new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(r.ReadToEnd());
    }

    public static bool Has(string key) { return english.ContainsKey(key); }

    // The text with this name; {0}, {1}... are filled in.
    public static string Get(string key, params object[] fill)
    {
        Chosen c = englishHere ? inEnglish : now;
        string t, e;
        if (!english.TryGetValue(key, out e)) return key;
        if (!c.Texts.TryGetValue(key, out t) || t.Length == 0) t = e;
        if (fill.Length == 0) return t;
        if (RightToLeft) fill = Array.ConvertAll(fill, f => f is string || f is int && (int)f < 0 ? InOrder(f.ToString()) : f);
        try { return string.Format(c.Culture, t, fill); }
        catch (FormatException) { return string.Format(c.Culture, e, fill); }
    }

    // An invisible sign that is read from left to right: a dot, slash or colon beside it stays with its own word.
    const string Mark = "\u200E", Slash = Mark + "\u2060\\" + Mark;   // 2060: no new line between "C:" and the slash

    // ".jpg", "https://", "C:" and "C:\Programs" keep their own order in a text that is read from right to left.
    static string Marked(string s)
    {
        s = Regex.Replace(s, @"(?<![A-Za-z0-9])\.(?=[a-z])", Mark + ".");
        s = Regex.Replace(s, @"https://|\b[A-Z]:(?!\w)", "$0" + Mark);
        return s.Replace("\\", Slash);
    }

    // A folder, file or program name, a size or a code does too.
    public static string InOrder(string s)
    {
        if (!RightToLeft || s.IndexOf('\n') >= 0) return s;
        foreach (char c in s) if (char.IsLetter(c)) if (c >= 0x0590) return s; else break;
        return "\u202A" + Mark + s.Replace("\\", Slash) + Mark + "\u202C";
    }

    // A text with a number in it ("1 folder", "3 folders"): the form this language uses for that number.
    public static string Count(string key, int n)
    {
        Chosen c = now;
        string form = key + "." + Form(c.Code, n), t;
        return c.Texts.TryGetValue(form, out t) && t.Length > 0 ? string.Format(c.Culture, t, n) : Get(key + (n == 1 ? ".one" : ".other"), n);
    }

    // The plural rules of Unicode (CLDR) for whole numbers; a language that is not named here has "one" and "other".
    static string Form(string code, int n)
    {
        int ten = n % 10, hundred = n % 100;
        bool few = ten >= 2 && ten <= 4 && (hundred < 12 || hundred > 14);
        switch (code.Split('-')[0])
        {
            case "id": case "vi": case "th": case "zh": case "ja": case "ko": return "other";
            case "fr": case "pt": case "hi": case "bn": case "fa": return n < 2 ? "one" : "other";
            case "pl": return n == 1 ? "one" : few ? "few" : "many";
            case "ru": case "uk": return ten == 1 && hundred != 11 ? "one" : few ? "few" : "many";
            case "ar": return n == 0 ? "zero" : n == 1 ? "one" : n == 2 ? "two" : hundred >= 3 && hundred <= 10 ? "few" : hundred >= 11 ? "many" : "other";
            default: return n == 1 ? "one" : "other";
        }
    }
}
