// WallAndLock - picks pictures and sets them on the desktops; copies lock screen pictures.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

static partial class Desktop
{
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint monitorIndex);
        uint GetMonitorDevicePathCount();
        RECT GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorID);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
        int GetPosition();
    }
    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] class DesktopWallpaperClass { }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    public class Mon { public string Id; public int X, Y, W, H; public bool Main; }

    // Picture types: the usual ones, plus .heic/.heif/.webp/.avif when Windows can open them (an add-on such as
    // WIC for HEIC teaches Windows' picture system the type). Those are turned into a JPG copy when used.
    static string[] exts;
    static string[] Exts
    {
        get
        {
            if (exts == null)
            {
                var l = new List<string> { ".jpg", ".jpeg", ".png", ".bmp" };
                foreach (string x in ConvertExts) if (WicCanOpen(x)) l.Add(x);
                exts = l.ToArray();
            }
            return exts;
        }
    }
    static readonly string[] ConvertExts = { ".heic", ".heif", ".webp", ".avif" };
    static bool NeedsJpeg(string p) { return Array.IndexOf(ConvertExts, Path.GetExtension(p).ToLowerInvariant()) >= 0; }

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
                        string e = c == null ? null : c.GetValue("FileExtensions") as string;
                        if (e != null && Array.Exists(e.Split(','), x => string.Equals(x.Trim(), ext, StringComparison.OrdinalIgnoreCase))) return true;
                    }
            }
        }
        catch { }
        return false;
    }

    // Opens a picture with Windows' picture system (WIC) - works for every type an add-on taught it.
    static System.Windows.Media.Imaging.BitmapFrame WicOpen(string p)
    {
        using (FileStream fs = File.OpenRead(p))
        {
            var d = System.Windows.Media.Imaging.BitmapDecoder.Create(fs, System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile,
                                                                     System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            return d.Frames[0];
        }
    }

    // Writes a JPG copy of a picture (for .heic and the like, which the rest of Windows and WallAndLock can't read).
    public static void ToJpeg(string src, string dest)
    {
        var enc = new System.Windows.Media.Imaging.JpegBitmapEncoder();
        enc.QualityLevel = 92;
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(WicOpen(src)));
        using (FileStream fs = File.Create(dest)) enc.Save(fs);
    }
    static readonly Random Rng = new Random();
    // Each thread has its own log and list (pictures and videos are prepared on separate threads).
    [ThreadStatic] static StringBuilder logTs;
    [ThreadStatic] static HashSet<string> hydratedTs;
    static StringBuilder log { get { return logTs ?? (logTs = new StringBuilder()); } set { logTs = value; } }
    static HashSet<string> hydratedByUs { get { return hydratedTs ?? (hydratedTs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)); } }
    static void Log(string m) { log.AppendLine(DateTime.Now.ToString("s") + "  " + m); }

    public static List<Mon> ListScreens()
    {
        var list = new List<Mon>();
        var dw = (IDesktopWallpaper)new DesktopWallpaperClass();
        uint n = dw.GetMonitorDevicePathCount();
        for (uint i = 0; i < n; i++)
        {
            try
            {
                string id = dw.GetMonitorDevicePathAt(i);
                RECT r = dw.GetMonitorRECT(id);
                int w = r.Right - r.Left, h = r.Bottom - r.Top;
                if (w <= 0 || h <= 0) continue;
                var m = new Mon(); m.Id = id; m.X = r.Left; m.Y = r.Top; m.W = w; m.H = h; m.Main = r.Left == 0 && r.Top == 0;
                list.Add(m);
            }
            catch { }   // screen remembered but not connected
        }
        return list;
    }

    public static bool Apply(bool includeFixed) { return Apply(includeFixed, false); }   // videos: TopUpVideos, on their own thread

    // includeFixed = the user asked for it: every screen. Otherwise only what changes by itself, on the screens that are on
    // (ScreenPower.Ask first).
    // videos = false (the window's Save & Apply / Change now): pictures only, so the window answers quickly;
    // the background part downloads the videos (TopUpVideos, every minute).
    public static bool Apply(bool includeFixed, bool videos)
    {
        log = new StringBuilder(); hydratedByUs.Clear();
        bool ok = true;
        try
        {
            if (!File.Exists(Program.Cfg)) return true;
            Config cfg = Config.Load(Program.Cfg);
            List<Mon> mons = ListScreens();
            Mon mainMon = mons.Find(x => x.Main);
            ScreenCfg mainCfg = mainMon == null ? null : cfg.screens.Find(x => x.id == mainMon.Id);

            List<KeyValuePair<ScreenCfg, Mon>> lockScreens = OwnLockPictures(cfg, mons);
            bool anyDesk = cfg.syncDesktop
                ? mainCfg != null && (mainCfg.mode == "rotate" || (includeFixed && mainCfg.mode == "fixed"))
                : cfg.screens.Exists(s => s.mode == "rotate" || (includeFixed && s.mode == "fixed"));
            bool anyLock = lockScreens.Count > 0;
            if (!anyLock) CleanLockFiles(lockScreens);

            if (videos && !PrepAllVideos(cfg, mons, mainMon)) ok = false;
            if (!anyDesk && !anyLock) return ok;

            Dictionary<string, double> cache = LoadCache();
            bool dirty = false;

            if (anyDesk)
            {
                var dw = (IDesktopWallpaper)new DesktopWallpaperClass();
                dw.SetPosition(4);   // Fill (crops to the screen, like the lock screen)
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (cfg.syncDesktop && !includeFixed && ScreenPower.AllOff(mons)) Log("All screens are off, left as they are.");
                else if (cfg.syncDesktop)
                {
                    // "Same desktop picture on all screens": the main screen's choice, copied once, shown on every screen.
                    string dest = SetDesk(dw, cfg, mainCfg, mainMon, includeFixed, cache, used, ref dirty, ref ok);
                    if (dest != null)
                        foreach (Mon m in mons)
                        {
                            if (m.Id == mainMon.Id) continue;
                            try { SetFrom(dw, m.Id, dest); Log("Screen " + m.W + "x" + m.H + ": same picture as the main screen"); }
                            catch (Exception ex) { Log("Screen " + m.W + "x" + m.H + ": " + ex.Message); ok = false; }
                        }
                }
                else
                    foreach (ScreenCfg s in cfg.screens)
                    {
                        Mon m = mons.Find(x => x.Id == s.id);
                        if (m == null) { if (s.mode != "leave") Log("A screen is not connected, skipped."); continue; }
                        if (!includeFixed && ScreenPower.IsOff(m.Id)) { Log("Screen " + m.W + "x" + m.H + " is off, left as it is."); continue; }
                        SetDesk(dw, cfg, s, m, includeFixed, cache, used, ref dirty, ref ok);
                    }
            }

            // Pictures for the other screens while locked, from each screen's own lock folders or fixed picture.
            // The lock screen viewer shows them; the other ticked screens show the main lock screen picture.
            if (anyLock)
            {
                var usedLock = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in lockScreens)
                {
                    ScreenCfg s = kv.Key; Mon m = kv.Value;
                    string dest = Path.Combine(Program.Dir, LockFileName(s.id));
                    if (s.LockUse(cfg) == "fixed")
                    {
                        // A fixed picture is copied when it is new or changed, not on every run.
                        if (includeFixed || !File.Exists(dest) || !string.Equals(SourceOf(dest), s.lockFixed, StringComparison.OrdinalIgnoreCase))
                        {
                            if (FreeAfterUse(s.lockFixed)) hydratedByUs.Add(s.lockFixed);
                            if (CopyForLock(s.lockFixed, dest)) Log("Screen " + m.W + "x" + m.H + " while locked: " + s.lockFixed);
                            else ok = false;
                        }
                        continue;
                    }
                    if (!includeFixed && ScreenPower.IsOff(m.Id)) continue;
                    List<string> files = ListFiles(s.lockFolders);
                    var known = files.Count == 0 ? VideosIn(s.lockFolders, true) : null;   // never lists here (can take minutes)
                    if (files.Count == 0 && known != null && known.Count > 0)
                    {
                        // Only videos in this screen's folders: no picture of its own (the viewer then plays videos only).
                        try { File.Delete(dest); File.Delete(dest + ".src"); } catch { }
                        Log("Screen " + m.W + "x" + m.H + " while locked: only videos in its folders");
                        continue;
                    }
                    bool done = false;
                    // A picture OneDrive can't deliver is skipped and another one is tried, up to 3 in all.
                    for (int attempt = 0; attempt < 3 && !done; attempt++)
                    {
                        string src = PickFor(s, m, files, cache, usedLock, ref dirty, cfg.lockfit == "fit", false);
                        if (src == null) break;
                        usedLock.Add(src);
                        if (CopyForLock(src, dest)) { Log("Screen " + m.W + "x" + m.H + " while locked: " + src); done = true; }
                    }
                    if (!done) { Log("No usable lock picture found yet for screen " + m.W + "x" + m.H); ok = false; }
                }
                CleanLockFiles(lockScreens);
            }
            if (dirty) SaveCache(cache);
        }
        catch (Exception ex) { Log("ERROR: " + ex.Message); ok = false; }
        finally
        {
            try { if (log.Length > 0) File.WriteAllText(Path.Combine(Program.Dir, "desktop.log"), log.ToString(), new UTF8Encoding(true)); } catch { }
        }
        return ok;
    }

    // Other screens with a picture of their own while locked (own folders or own fixed picture).
    static List<KeyValuePair<ScreenCfg, Mon>> OwnLockPictures(Config cfg, List<Mon> mons)
    {
        var l = new List<KeyValuePair<ScreenCfg, Mon>>();
        if (!cfg.lockview) return l;
        foreach (ScreenCfg s in cfg.screens)
        {
            Mon m = mons.Find(x => x.Id == s.id);
            if (m == null || m.Main) continue;
            string use = s.LockUse(cfg);
            if (use == "rotate" || use == "fixed") l.Add(new KeyValuePair<ScreenCfg, Mon>(s, m));
        }
        return l;
    }

    // Is a screen on that shows the main lock screen picture?
    public static bool MainLockInSight(Config cfg)
    {
        return ListScreens().Exists(delegate(Mon m)
        {
            if (ScreenPower.IsOff(m.Id)) return false;
            ScreenCfg s = cfg.screens.Find(x => x.id == m.Id);
            return m.Main || (cfg.lockview && s != null && s.LockUse(cfg) == "main");
        });
    }

    // The night begins: black on every desktop and lock screen that WallAndLock takes care of. Screens set to
    // "Leave as is" or switched off in the window stay as they are. (Windows' own lock screen: Program.Rotate.)
    public static void ShowBlack()
    {
        NightTime.MakeBlackPicture();
        Config cfg = Config.Load(Program.Cfg);
        List<Mon> mons = ListScreens();
        var dw = (IDesktopWallpaper)new DesktopWallpaperClass();
        foreach (Mon m in mons)
        {
            ScreenCfg s = DeskChoice(cfg, mons, m);
            if (s == null || !s.deskOn || !(s.mode == "fixed" ? File.Exists(s.fixedPicture ?? "") : s.mode == "rotate" && s.folders.Count > 0)) continue;
            try { SetFrom(dw, m.Id, NightTime.BlackPicture); } catch { }   // e.g. the screen was just unplugged
        }
        foreach (var kv in OwnLockPictures(cfg, mons)) CopyForLock(NightTime.BlackPicture, Path.Combine(Program.Dir, LockFileName(kv.Key.id)));
    }

    // The settings a desktop follows: its own, or the main screen's with "Same desktop picture on all screens".
    static ScreenCfg DeskChoice(Config cfg, List<Mon> mons, Mon m)
    {
        Mon from = cfg.syncDesktop ? mons.Find(x => x.Main) : m;
        return from == null ? null : cfg.screens.Find(x => x.id == from.Id);
    }

    static double ParseRatio(string r)
    {
        string[] p = r.Split(':');
        double a, b;
        if (p.Length == 2 && double.TryParse(p[0], out a) && double.TryParse(p[1], out b) && b > 0) return a / b;
        return 0;
    }

    // A picture for one screen from the given files, in the shape set in its row (Auto = the screen's own shape).
    static string PickFor(ScreenCfg s, Mon m, List<string> files, Dictionary<string, double> cache, HashSet<string> used, ref bool dirty)
    {
        return PickFor(s, m, files, cache, used, ref dirty, false, false);
    }

    // anyShape: for lock pictures shown whole ("Show whole picture"), where black bars fill the rest.
    // quick: only a few new pictures are looked at, then the closest shape found is used.
    static string PickFor(ScreenCfg s, Mon m, List<string> files, Dictionary<string, double> cache, HashSet<string> used, ref bool dirty, bool anyShape, bool quick)
    {
        string ratio = anyShape ? "any" : s.ratio ?? "auto";
        double want = ratio == "any" ? 0 : ratio == "auto" ? (double)m.W / m.H : ParseRatio(ratio);
        return Pick(files, want, Math.Max(1, Math.Min(50, s.tolerance)) / 100.0, cache, used, ref dirty, quick);
    }

    // Sets one screen's desktop from its own choice (Fixed picture or Rotate). A picture OneDrive can't
    // deliver is skipped and another one is tried, up to 3 in all. Returns the local copy that was set, or null.
    static string SetDesk(IDesktopWallpaper dw, Config cfg, ScreenCfg s, Mon m, bool includeFixed, Dictionary<string, double> cache,
                          HashSet<string> used, ref bool dirty, ref bool ok)
    {
        if (s == null || m == null) return null;
        string mode = s.mode ?? "leave", fixedPath = s.fixedPicture ?? "";
        if (mode == "fixed" && includeFixed)
        {
            if (!File.Exists(fixedPath)) { Log("Fixed picture not found: " + fixedPath); ok = false; return null; }
            if (FreeAfterUse(fixedPath)) hydratedByUs.Add(fixedPath);
            string dest = TrySet(dw, s.id, fixedPath);
            if (dest == null) ok = false; else Log("Screen " + m.W + "x" + m.H + ": " + fixedPath);
            return dest;
        }
        if (mode != "rotate") return null;
        if (s.folders.Count == 0) { Log("Screen " + m.W + "x" + m.H + ": no folders of its own, left as is."); return null; }
        if (OnlyVideos(cfg, s)) { Log("Screen " + m.W + "x" + m.H + ": videos only"); return null; }
        List<string> files = ListFiles(s.folders);
        if (files.Count == 0)
        {
            var known = VideosIn(s.folders, true);
            if (known == null || known.Count > 0) { Log("Screen " + m.W + "x" + m.H + ": no pictures in its folders" + (known == null ? "" : ", only videos")); return null; }
        }
        for (int attempt = 0; attempt < 3; attempt++)
        {
            // A desktop never waits for the right shape: after a few tries a picture of another shape is shown, edges cut.
            string src = PickFor(s, m, files, cache, used, ref dirty, false, true);
            if (src == null) break;
            used.Add(src);
            string dest = TrySet(dw, s.id, src);
            if (dest != null) { Log("Screen " + m.W + "x" + m.H + ": " + src); return dest; }
        }
        Log("No usable picture found yet for screen " + m.W + "x" + m.H); ok = false;
        return null;
    }

    static string TrySet(IDesktopWallpaper dw, string id, string src)
    {
        try { return SetFrom(dw, id, src); }
        catch (Exception ex) { Log("Could not use " + src + ": " + ex.Message); return null; }
    }

    // File (in the user's WallAndLock folder) with the picture a screen shows while locked.
    public static string LockFileName(string screenId) { return "lockview_" + Fnv(screenId ?? "") + ".img"; }

    // Which picture a lock picture file was copied from (kept next to it as .src).
    static string SourceOf(string dest)
    {
        try { return File.Exists(dest + ".src") ? File.ReadAllText(dest + ".src", Encoding.UTF8).Trim() : ""; } catch { return ""; }
    }

    // Copies the picture for the lock screen viewer (written next to it, then swapped in), then returns the
    // OneDrive original to online-only. False when the picture could not be copied.
    static bool CopyForLock(string src, string dest)
    {
        bool wasOff = IsOnlineOnly(src) || hydratedByUs.Contains(src);
        string tmp = dest + ".tmp";
        try
        {
            if (NeedsJpeg(src)) ToJpeg(src, tmp); else File.Copy(src, tmp, true);
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(tmp, dest);
            File.SetLastWriteTimeUtc(dest, DateTime.UtcNow);   // so the viewer sees every change
            File.WriteAllText(dest + ".src", src, new UTF8Encoding(false));
            return true;
        }
        catch (Exception ex) { Log("Could not copy the lock picture " + src + ": " + ex.Message); try { File.Delete(tmp); } catch { } return false; }
        finally { if (wasOff) Dehydrate(src); }
    }

    // Removes the lock pictures of screens that no longer have a picture of their own while locked.
    static void CleanLockFiles(List<KeyValuePair<ScreenCfg, Mon>> lockScreens)
    {
        try
        {
            if (!Directory.Exists(Program.Dir)) return;
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in lockScreens) keep.Add(LockFileName(kv.Key.id));
            foreach (string f in Directory.GetFiles(Program.Dir, "lockview_*"))
            {
                string n = Path.GetFileName(f);
                if (n.EndsWith(".src", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                if (!keep.Contains(n)) { try { File.Delete(f); } catch { } }
            }
        }
        catch { }
    }

    static List<string> ListFiles(List<FolderCfg> folders)
    {
        var l = new List<KeyValuePair<bool, string>>();
        foreach (FolderCfg f in folders) if (f != null && !string.IsNullOrEmpty(f.path)) l.Add(new KeyValuePair<bool, string>(f.subfolders, f.path));
        return ListFiles(l);
    }

    static List<string> ListFiles(List<KeyValuePair<bool, string>> folders)
    {
        var l = new List<string>();
        HashSet<string> hidden = Hidden.Load();
        foreach (var f in folders)
        {
            string dir = Online.Is(f.Value) ? Online.LocalDir(f.Value) : f.Value;
            if (!Directory.Exists(dir)) continue;
            try
            {
                // Listing reads names only - nothing is downloaded.
                foreach (string file in Directory.EnumerateFiles(dir, "*.*",
                         f.Key ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly))
                    if (Array.IndexOf(Exts, Path.GetExtension(file).ToLowerInvariant()) >= 0 && !hidden.Contains(file)) l.Add(file);
            }
            catch (Exception ex) { Log("Folder problem: " + ex.Message); }
        }
        return l;
    }

    static bool IsOnlineOnly(string p)
    {
        try { int a = (int)File.GetAttributes(p); return (a & (0x400000 | 0x1000)) != 0 && (a & 0x80000) == 0; }
        catch { return false; }
    }

    static void Dehydrate(string p) { Program.Dehydrate(p); }

    // A fixed picture from OneDrive goes back to online-only after use, unless you chose "Always keep on this device".
    static bool FreeAfterUse(string p)
    {
        try { return Program.UnderOneDrive(p) && ((int)File.GetAttributes(p) & 0x80000) == 0; }
        catch { return false; }
    }

    static double GetRatio(string p)
    {
        if (NeedsJpeg(p))
        {
            try { var f = WicOpen(p); return f.PixelHeight > 0 ? (double)f.PixelWidth / f.PixelHeight : 0; }
            catch { return 0; }
        }
        try
        {
            using (FileStream fs = File.OpenRead(p))
            using (Image img = Image.FromStream(fs, false, false))
            {
                int w = img.Width, h = img.Height;
                if (Array.IndexOf(img.PropertyIdList, 0x0112) >= 0)
                {
                    int o = BitConverter.ToUInt16(img.GetPropertyItem(0x0112).Value, 0);
                    if (o >= 5 && o <= 8) { int t = w; w = h; h = t; }   // photo taken sideways
                }
                return h > 0 ? (double)w / h : 0;
            }
        }
        catch { return 0; }
    }

    const int QuickTries = 3, AllTries = 15;   // new pictures looked at per change (each one may be a download)

    // A random picture with the wanted shape (want = width / height, 0 = any), not one that is in use already.
    // quick: when a few tries find none, the picture closest in shape of those seen; otherwise null.
    static string Pick(List<string> files, double want, double tol, Dictionary<string, double> cache,
                       HashSet<string> used, ref bool dirty, bool quick)
    {
        var order = new List<string>(files);
        for (int i = order.Count - 1; i > 0; i--) { int j = Rng.Next(i + 1); string t = order[i]; order[i] = order[j]; order[j] = t; }
        int tries = 0, known = 0;
        string closest = null; double closestOff = 0;
        foreach (string f in order)
        {
            if (used.Contains(f)) continue;     // different picture on each screen
            if (want <= 0) return f;
            double r, tolF = Online.Tolerance(f, tol);
            if (!cache.TryGetValue(f, out r))
            {
                if (tries >= (quick ? QuickTries : AllTries)) continue;
                tries++;
                bool off = IsOnlineOnly(f);
                r = GetRatio(f);
                if (r > 0) { cache[f] = r; dirty = true; }   // a picture that could not be read (e.g. OneDrive closed) is tried again later
                bool good = r > 0 && Math.Abs(r - want) / want <= tolF;
                if (good) { if (off) hydratedByUs.Add(f); return f; }
                if (off) Dehydrate(f);          // wrong shape: free it again
            }
            else if (Math.Abs(r - want) / want <= tolF) return f;
            else if (++known > QuickTries) continue;   // a few known ones are enough to choose from, so it is not always the same
            double diff = r > 0 ? Math.Abs(Math.Log(r / want)) : 0;
            if (r > 0 && (closest == null || diff < closestOff)) { closest = f; closestOff = diff; }
        }
        return quick ? closest : null;
    }

    // Copies the picture into the WallAndLock folder and sets it on one screen. Returns the copy.
    static string SetFrom(IDesktopWallpaper dw, string id, string src)
    {
        bool wasOff = IsOnlineOnly(src) || hydratedByUs.Contains(src);
        string tag = "wall_" + Fnv(id) + "_";
        Directory.CreateDirectory(Program.Dir);
        string dest = Path.Combine(Program.Dir, tag + DateTime.Now.Ticks + (NeedsJpeg(src) ? ".jpg" : Path.GetExtension(src).ToLowerInvariant()));
        try { if (NeedsJpeg(src)) ToJpeg(src, dest); else File.Copy(src, dest, true); }
        finally { if (wasOff) Dehydrate(src); }   // back to online-only
        dw.SetWallpaper(id, dest);
        var st = LoadState(); st[id] = dest; SaveState(st);
        try { File.WriteAllText(ShownFile(id), src, new UTF8Encoding(false)); } catch { }
        foreach (string old in Directory.GetFiles(Program.Dir, tag + "*"))
            if (!string.Equals(old, dest, StringComparison.OrdinalIgnoreCase)) { try { File.Delete(old); } catch { } }
        return dest;
    }

    // Which picture a screen's desktop shows (the original, not the copy).
    static string ShownFile(string id) { return Path.Combine(Program.Dir, "shown_" + Fnv(id) + ".txt"); }

    // The changing pictures on the screens right now, for the menu of the icon by the clock: where, and which file.
    public static List<KeyValuePair<string, string>> ShownNow()
    {
        var l = new List<KeyValuePair<string, string>>();
        Config c = Config.Load(Program.Cfg);
        Action<string, string> add = delegate(string where, string note)
        {
            try
            {
                string src = File.ReadAllText(note, Encoding.UTF8).Trim();
                if (src.Length > 0 && src != NightTime.BlackPicture && File.Exists(src)) l.Add(new KeyValuePair<string, string>(where, src));
            }
            catch { }
        };
        int no = 0;
        foreach (Mon m in ListScreens())
        {
            no++;
            ScreenCfg s = c.screens.Find(x => x.id == m.Id);
            if (s == null) continue;
            if (s.mode == "rotate" && (m.Main || !c.syncDesktop))
            {
                string video = DeskNote(DeskKey(m.Id));
                add(Texts.Get("tray.now.desk", no), File.Exists(video) && DeskPlayer.Running() ? video : ShownFile(m.Id));
            }
            if (m.Main) { if (c.mode == "rotate") add(Texts.Get("tray.now.lock", no), Path.Combine(Program.Dir, "lastlock.txt")); }
            else if (c.lockview && s.LockUse(c) == "rotate") add(Texts.Get("tray.now.lock", no), Path.Combine(Program.Dir, LockFileName(m.Id) + ".src"));
        }
        return l;
    }

    // A copy of a picture that can't be read as it is (online-only in OneDrive, or a type like .heic), else null.
    public static string ReadableCopy(string src)
    {
        bool off = IsOnlineOnly(src);
        if (!off && !NeedsJpeg(src)) return null;
        string tmp = Path.Combine(Program.Dir, "preview.tmp");
        try { if (NeedsJpeg(src)) ToJpeg(src, tmp); else File.Copy(src, tmp, true); return tmp; }
        finally { if (off) Dehydrate(src); }
    }

    static string StatePath { get { return Path.Combine(Program.Dir, "desktop-state.txt"); } }

    static Dictionary<string, string> LoadState()
    {
        var d = new Dictionary<string, string>();
        try
        {
            if (File.Exists(StatePath))
                foreach (string l in File.ReadAllLines(StatePath, Encoding.UTF8))
                {
                    int i = l.IndexOf('\t');
                    if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1);
                }
        }
        catch { }
        return d;
    }

    static void SaveState(Dictionary<string, string> d)
    {
        var sb = new StringBuilder();
        foreach (var kv in d) sb.AppendLine(kv.Key + "\t" + kv.Value);
        try { File.WriteAllText(StatePath, sb.ToString(), new UTF8Encoding(true)); } catch { }
    }

    // Guard: put our picture back on any screen where something else changed it. Cheap: no downloads.
    public static void Enforce()
    {
        var managed = new HashSet<string>();
        Config c = Config.Load(Program.Cfg);
        List<Mon> mons = ListScreens();
        foreach (Mon m in mons)
        {
            ScreenCfg s = DeskChoice(c, mons, m);
            if (s != null && s.mode != "leave") managed.Add(m.Id);
        }
        if (managed.Count == 0) return;
        var st = LoadState();
        if (st.Count == 0) return;
        var dw = (IDesktopWallpaper)new DesktopWallpaperClass();
        foreach (var kv in st)
        {
            if (!managed.Contains(kv.Key) || !File.Exists(kv.Value)) continue;
            string cur;
            try { cur = dw.GetWallpaper(kv.Key); } catch { continue; }
            if (!string.Equals(cur, kv.Value, StringComparison.OrdinalIgnoreCase))
            {
                try { dw.SetPosition(4); dw.SetWallpaper(kv.Key, kv.Value); } catch { }
            }
        }
    }

    public static string Fnv(string s)
    {
        uint h = 2166136261;
        foreach (char c in s) { h ^= c; h *= 16777619; }
        return h.ToString("x8");
    }

    static string CachePath { get { return Path.Combine(Program.Dir, "ratios.txt"); } }

    static Dictionary<string, double> LoadCache()
    {
        var d = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(CachePath))
                foreach (string l in File.ReadAllLines(CachePath, Encoding.UTF8))
                {
                    int i = l.IndexOf('|'); double v;
                    if (i > 0 && double.TryParse(l.Substring(0, i), System.Globalization.NumberStyles.Float,
                                                 System.Globalization.CultureInfo.InvariantCulture, out v))
                        if (v > 0) d[l.Substring(i + 1)] = v;   // 0 = could not be read (older versions saved it); tried again
                }
        }
        catch { }
        return d;
    }

    static void SaveCache(Dictionary<string, double> d)
    {
        var sb = new StringBuilder();
        foreach (var kv in d) sb.AppendLine(kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + kv.Key);
        try { File.WriteAllText(CachePath, sb.ToString(), new UTF8Encoding(true)); } catch { }
    }
}
