// WallAndLock - online picture sources: which ones there are, and the pictures kept ready from them.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// An online source sits in a screen's folder list like a folder: path = "online:<kind>:<topic or link>".
// Its pictures are downloaded into a folder of their own in the user's WallAndLock folder, a few at a time, and are then
// used like any other picture. Nothing is downloaded unless somebody added an online source.
static partial class Online
{
    const string Prefix = "online:";
    public const string Nasa = "nasa", Commons = "commons", Met = "met", Link = "link";
    const int KeepReady = 12;      // pictures fetched at once after a source was added
    const int KeepMost = 30;       // later a new one is added now and then, and the oldest goes

    public static bool Is(string path) { return path != null && path.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase); }

    public static string Make(string kind, string what) { return Prefix + kind + ":" + what.Trim(); }

    // True for an online source that is one of the built-in museums or archives (not an own web link, not unknown).
    public static bool IsBuiltIn(string path)
    {
        if (!Is(path)) return false;
        string kind, what; Split(path, out kind, out what);
        return kind == Nasa || kind == Commons || kind == Met;
    }

    static void Split(string path, out string kind, out string what)
    {
        string rest = path.Substring(Prefix.Length);
        int i = rest.IndexOf(':');
        kind = (i < 0 ? rest : rest.Substring(0, i)).ToLowerInvariant();
        what = i < 0 ? "" : rest.Substring(i + 1);
    }

    public static string KindName(string kind)
    {
        return kind == Nasa ? "NASA" : kind == Commons ? "Wikimedia Commons" : kind == Met ? Texts.Get("online.name.met") : Texts.Get("online.link");
    }

    // How a folder or an online source is shown in lists.
    public static string Label(string path)
    {
        if (!Is(path)) return path;
        string kind, what;
        Split(path, out kind, out what);
        if (kind == Link)
        {
            // Without what follows a "?", which can hold a personal key.
            int q = what.IndexOf('?');
            if (q >= 0) what = what.Substring(0, q);
        }
        if (Texts.Has("topic." + what)) what = Texts.Get("topic." + what);
        return Texts.Get("online.name", KindName(kind), what);
    }

    static string Root { get { return Path.Combine(Program.Dir, "online"); } }

    // Where a source's pictures are kept. Rotate-LockScreen.ps1 works out the same name.
    public static string LocalDir(string path)
    {
        string kind, what;
        Split(path, out kind, out what);
        if (kind != Nasa && kind != Commons && kind != Met) kind = Link;
        return Path.Combine(Root, kind + "_" + Desktop.Fnv(path));
    }

    public static bool IsLocal(string file) { return file != null && file.StartsWith(Root + "\\", StringComparison.OrdinalIgnoreCase); }

    // How far a picture's shape may differ. Photos are mostly 3:2, so online ones get more room than your own;
    // pictures from your own link are always used.
    public static double Tolerance(string file, double normal)
    {
        if (!IsLocal(file)) return normal;
        return file.StartsWith(Path.Combine(Root, Link + "_"), StringComparison.OrdinalIgnoreCase) ? 1000 : Math.Max(normal, 0.4);
    }

    // Title, maker, license, web page and id of a downloaded picture (kept next to it as .txt).
    public class About { public string Title = "", Maker = "", License = "", Page = "", Id = ""; }

    public static About ReadAbout(string file)
    {
        var a = new About();
        try
        {
            string[] l = File.ReadAllLines(Path.ChangeExtension(file, ".txt"), Encoding.UTF8);
            if (l.Length > 4) { a.Title = l[0]; a.Maker = l[1]; a.License = l[2]; a.Page = l[3]; a.Id = l[4]; }
        }
        catch { }
        return a;
    }

    static string OneLine(string s)
    {
        s = System.Text.RegularExpressions.Regex.Replace(s ?? "", @"\s+", " ").Trim();
        return s.Length > 300 ? s.Substring(0, 300) : s;
    }

    // ---------- keeping pictures ready (background process) ----------

    class State { public DateTime NextTry = DateTime.MinValue; public int Failed; }
    static readonly Dictionary<string, State> states = new Dictionary<string, State>(StringComparer.OrdinalIgnoreCase);

    // Every online source the settings use right now.
    static List<string> Used(Config c)
    {
        var l = new List<string>();
        Action<List<FolderCfg>> add = delegate(List<FolderCfg> fs)
        {
            foreach (FolderCfg f in fs) if (f != null && Is(f.path) && !l.Contains(f.path)) l.Add(f.path);
        };
        if (c.mode == "rotate") add(c.folders);
        foreach (ScreenCfg s in c.screens)
        {
            if (s.mode == "rotate") add(s.folders);
            if (c.lockview && s.LockUse(c) == "rotate") add(s.lockFolders);
        }
        return l;
    }

    static List<string> Pictures(string dir)
    {
        var l = new List<string>();
        if (Directory.Exists(dir)) l.AddRange(Directory.GetFiles(dir, "*.jpg"));
        l.Sort(StringComparer.OrdinalIgnoreCase);   // names start with the time, so the oldest is first
        return l;
    }

    // Called about once a minute. True when a source got its first pictures, so they can be shown at once.
    public static bool TopUp(Config c)
    {
        Texts.EnglishHere = true;   // for online.log
        try { return TopUpAll(c); }
        finally { Texts.EnglishHere = false; }
    }

    static bool TopUpAll(Config c)
    {
        List<string> used = Used(c);
        CleanUp(used);
        if (used.Count == 0 || Metered()) return false;
        bool wide = false, tall = false, first = false;
        foreach (Desktop.Mon m in Desktop.ListScreens()) if (m.W >= m.H) wide = true; else tall = true;
        var log = new StringBuilder();
        foreach (string path in used)
        {
            State st;
            if (!states.TryGetValue(path, out st)) states[path] = st = new State();
            if (DateTime.UtcNow < st.NextTry) continue;
            string dir = LocalDir(path);
            List<string> have = Pictures(dir);
            bool full = have.Count >= KeepReady;
            string why;
            int got = Fetch(path, full ? 1 : KeepReady - have.Count, wide || !tall, tall, out why);
            if (got > 0)
            {
                st.Failed = 0;
                if (have.Count == 0) first = true;
                log.AppendLine(DateTime.Now.ToString("s") + "  " + Label(path) + ": " + got + " new");
            }
            else
            {
                st.Failed++;
                log.AppendLine(DateTime.Now.ToString("s") + "  " + Label(path) + ": " + why);
            }
            // Full: a new picture about as often as they change, at most every half hour. Not full: go on soon, but wait
            // longer each time nothing came (a site that is busy or gone is not asked again and again).
            int wait = got == 0 ? Math.Min(360, 5 * (1 << Math.Min(6, st.Failed)))
                     : have.Count + got >= KeepReady ? Math.Max(30, c.interval) : 2;
            st.NextTry = DateTime.UtcNow.AddMinutes(wait);
            Trim(dir);
        }
        if (log.Length > 0)
            try { File.WriteAllText(Path.Combine(Program.Dir, "online.log"), log.ToString(), new UTF8Encoding(true)); } catch { }
        return first;
    }

    static void Trim(string dir)
    {
        List<string> l = Pictures(dir);
        string inUse = "";   // the lock screen picture is read again when it has to be put back
        try { inUse = File.ReadAllText(Path.Combine(Program.Dir, "lastlock.txt"), Encoding.UTF8).Trim(); } catch { }
        for (int i = 0; i < l.Count - KeepMost; i++)
            if (!string.Equals(l[i], inUse, StringComparison.OrdinalIgnoreCase)) Delete(l[i]);
    }

    public static void Delete(string file)
    {
        try { File.Delete(file); File.Delete(Path.ChangeExtension(file, ".txt")); } catch { }
    }

    // Removes the pictures of sources that are no longer in the settings. A source that is just being added is not
    // saved yet, so young folders stay.
    static void CleanUp(List<string> used)
    {
        try
        {
            if (!Directory.Exists(Root)) return;
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in used) keep.Add(LocalDir(p));
            foreach (string d in Directory.GetDirectories(Root))
                if (!keep.Contains(d) && (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(d)).TotalHours > 1) Directory.Delete(d, true);
        }
        catch { }
    }

    public static bool HasPictures(string path) { return Pictures(LocalDir(path)).Count > 0; }

    const string SeenFile = "seen.txt";   // the pictures a source has already given

    // For the uninstall: all downloaded pictures, and the lists of what was shown unless they are kept. False = not all could go.
    public static bool RemoveAll(bool keepSeen)
    {
        try
        {
            if (!Directory.Exists(Root)) return true;
            // A link to another folder: only the link itself goes.
            bool link = (File.GetAttributes(Root) & FileAttributes.ReparsePoint) != 0;
            if (link) { Directory.Delete(Root); return true; }
            bool all = true;
            foreach (string dir in Directory.GetDirectories(Root))
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) == 0)
                    foreach (string f in Directory.GetFiles(dir)) if (!keepSeen || Path.GetFileName(f) != SeenFile) all &= Program.DeleteFile(f);
            if (!keepSeen) Directory.Delete(Root, true);   // the empty folders, and links in it without following them
            return all;
        }
        catch { return false; }
    }

    // Gets up to count new pictures of one source. Returns how many; why = what went wrong when it is 0.
    public static int Fetch(string path, int count, bool wide, bool tall, out string why)
    {
        why = Texts.Get("why.nothingNew");
        int got = 0;
        try
        {
            string kind, what;
            Split(path, out kind, out what);
            string dir = LocalDir(path);
            Directory.CreateDirectory(dir);
            string seenFile = Path.Combine(dir, SeenFile);
            var seen = new List<string>();
            if (File.Exists(seenFile)) seen.AddRange(File.ReadAllLines(seenFile, Encoding.UTF8));
            HashSet<string> hidden = Hidden.Load();
            List<Item> items = kind == Nasa ? NasaItems(what) : kind == Commons ? CommonsItems(what) : kind == Met ? MetItems(what)
                             : kind == Link ? LinkItems(what) : new List<Item>();   // an unknown kind fetches nothing
            bool known = false;
            int tries = 0;
            foreach (Item it in items)
            {
                if (got >= count || tries >= count * 3 + 6) break;
                if (it.Id.Length == 0 || hidden.Contains(HiddenId(it.Id))) continue;
                if (seen.Contains(it.Id)) { known = true; continue; }
                tries++;
                try
                {
                    if (it.Complete != null && !it.Complete(it)) { seen.Add(it.Id); continue; }
                    byte[] data = it.Data ?? Get(it.Url, MaxPicture, null);
                    string dest = Path.Combine(dir, DateTime.UtcNow.Ticks.ToString("D19") + "_" + Desktop.Fnv(it.Id) + ".jpg");
                    SavePicture(data, dest, kind == Link, wide, tall);
                    File.WriteAllLines(Path.ChangeExtension(dest, ".txt"),
                        new[] { OneLine(it.Title), OneLine(it.Maker), OneLine(it.License), OneLine(it.Page), it.Id }, new UTF8Encoding(false));
                    seen.Add(it.Id);
                    got++;
                }
                catch (NotUsable ex) { seen.Add(it.Id); why = ex.Message; }
                if (kind != Link) Thread.Sleep(400);   // no rush: these sites are free and shared by everybody
            }
            // Everything was shown before: start over next time.
            if (got == 0 && known && tries == 0 && kind != Link) seen.Clear();
            if (seen.Count > 500) seen.RemoveRange(0, seen.Count - 500);
            File.WriteAllLines(seenFile, seen.ToArray(), new UTF8Encoding(false));
        }
        catch (Exception ex) { if (got == 0) why = ex.Message; }
        return got;
    }

    // An online picture that is never to be shown again is remembered by its id, because the file itself is deleted.
    public static string HiddenId(string id) { return "online|" + id; }

    // ---------- metered connections ----------

    [ComImport, Guid("DCB00008-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface INetworkCostManager { void GetCost(out uint cost, IntPtr address); }
    [ComImport, Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")] class NetworkListManager { }

    // True on a connection Windows calls metered (phone hotspot, mobile data): nothing is downloaded there.
    static bool Metered()
    {
        try
        {
            uint cost;
            ((INetworkCostManager)new NetworkListManager()).GetCost(out cost, IntPtr.Zero);
            return (cost & (0x2 | 0x4 | 0x10000 | 0x20000 | 0x40000 | 0x80000)) != 0;
        }
        catch { return false; }
    }
}
