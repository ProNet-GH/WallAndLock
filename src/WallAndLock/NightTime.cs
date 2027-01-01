// WallAndLock - the night: black screens, no videos, and nothing changes by itself.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Globalization;
using System.IO;

static class NightTime
{
    public const string FirstFrom = "23:00", FirstTo = "07:00";

    public static bool IsNow(Config c) { return c.night && Has(c.nightFrom, c.nightTo, DateTime.Now.TimeOfDay); }

    // Is it night at this time of the day? A night may go past midnight; the same time twice is no night.
    public static bool Has(string from, string to, TimeSpan time)
    {
        TimeSpan a, b;
        if (!Read(from, out a) || !Read(to, out b)) return false;
        return a <= b ? time >= a && time < b : time >= a || time < b;
    }

    public static bool Read(string text, out TimeSpan time)
    {
        return TimeSpan.TryParseExact(text ?? "", @"hh\:mm", CultureInfo.InvariantCulture, out time);
    }

    // What the night did, kept in a file so the morning brings the pictures back, also when the PC was off in between.
    // "" = nothing, Dark = the screens were made black, ByHand = the user asked for another picture after that.
    public const string Dark = "black", ByHand = "hand";
    static string MarkFile { get { return Path.Combine(Program.Dir, "night.txt"); } }

    public static string Mark
    {
        get { try { return File.Exists(MarkFile) ? File.ReadAllText(MarkFile).Trim() : ""; } catch { return ""; } }
        set { if (value.Length > 0) File.WriteAllText(MarkFile, value); else File.Delete(MarkFile); }
    }

    // A mark from an earlier night, when the PC was off in the morning in between.
    public static bool MarkIsOld(Config c)
    {
        TimeSpan from;
        if (!Read(c.nightFrom, out from)) return false;
        DateTime began = DateTime.Today + from;
        if (began > DateTime.Now) began = began.AddDays(-1);
        return File.GetLastWriteTime(MarkFile) < began;
    }

    public static string BlackPicture { get { return Path.Combine(Program.Dir, "wall_black.png"); } }

    public static void MakeBlackPicture()
    {
        if (File.Exists(BlackPicture)) return;
        using (var b = new Bitmap(1920, 1080, System.Drawing.Imaging.PixelFormat.Format24bppRgb))   // a new one is black
            b.Save(BlackPicture, System.Drawing.Imaging.ImageFormat.Png);
    }
}
