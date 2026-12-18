// WallAndLock - all settings, and reading and writing settings.json.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

// One folder in a picture source list, or an online source ("online:..." as path, see Online.cs).
class FolderCfg { public string path = ""; public bool subfolders = true; }

// One screen's settings: its desktop background and what it shows while the PC is locked.
// The main screen's lock screen is Windows' own; it is kept in Config (mode, fixedPicture, folders).
class ScreenCfg
{
    public string mode = "leave"; public string ratio = "auto"; public int tolerance = 10; public string fixedPicture = ""; public string id = "";
    public List<FolderCfg> folders = new List<FolderCfg>();       // desktop pictures (Background = Rotate); empty = left as is
    // Other screens while locked: off | rotate (lockFolders) | fixed (lockFixed) | main (the main lock screen picture).
    public string lockMode = "";
    public string lockFixed = "";
    public List<FolderCfg> lockFolders = new List<FolderCfg>();
    public bool lockShow = false;                                 // lockMode is not "off" (kept for older versions)
    public List<FolderCfg> videoFolders = new List<FolderCfg>();  // 1.8.0 only; moved into lockFolders by Migrate
    // The On ticks of the screen's row. Off = Windows' own picture for now; the choices above are kept.
    // lockOn is used for screens other than the main one (the main screen's lock screen uses Config.lockOn).
    public bool deskOn = true, lockOn = true;

    // What this screen (not the main one) shows while locked, with the "same lock picture on all screens" switch.
    public string LockUse(Config c)
    {
        if (c.syncLock) return "main";
        if (!lockOn) return "off";
        if (lockMode == "rotate") return lockFolders.Count > 0 ? "rotate" : "main";
        if (lockMode == "fixed") return File.Exists(lockFixed ?? "") ? "fixed" : "main";
        return lockMode == "main" ? "main" : "off";
    }
}

// All of WallAndLock's settings. Stored as settings.json in the install folder (C:\Program Files\WallAndLock).
class Config
{
    public int interval = 30;
    public bool unlock = true;
    public string ratio = "any";          // "any" or e.g. "16:9"
    public int tolerance = 10;
    public string mode = "rotate";        // rotate | fixed | default
    public string fixedPicture = "";
    public string lockfit = "fill";       // fill | fit
    public bool keep = true;
    public bool lockview = false;         // true when any screen shows a picture while locked
    public bool syncDesktop = false;      // every screen shows the main screen's desktop picture
    public bool syncLock = false;         // every screen shows the main lock screen picture while locked
    public bool hideClock = false;        // cover Windows' lock screen (clock, date) on the main screen with the picture until a key is pressed
    public List<FolderCfg> videoFolders = new List<FolderCfg>();   // 1.8.0 only; moved into folders by Migrate
    public int videoShare = 50;           // how often (%) a video plays instead of a picture when the lock folders hold both
    public int videoVolume = 50;          // sound level videos start at, 0-100
    public int videoReady = 3;            // videos kept downloaded per screen, so the next one plays at once
    public int videoMaxMB = 100;          // larger videos are skipped (each one is downloaded before it plays)
    public bool batteryPause = true;      // no videos while the PC runs on battery; pictures show instead
    public bool tray = true;              // icon by the clock
    public bool lockOn = true;            // the On tick of Windows' lock screen (main screen); off = Windows' default picture
    public int settingsVersion = 0;       // 2 = per-screen folders (1.5.0), 3 = per-screen lock choice (1.6.0); older files are carried over by Migrate
    public List<FolderCfg> folders = new List<FolderCfg>();
    public List<ScreenCfg> screens = new List<ScreenCfg>();

    // What the background parts use: a desktop or lock screen whose On tick is off shows Windows' own picture.
    public static Config Load(string path) { return TryLoad(path) ?? new Config(); }
    public static Config TryLoad(string path) { return TryLoad(path, false); }
    // The settings window: the choices as saved, so unticking and ticking again loses nothing.
    public static Config LoadAll(string path) { return TryLoad(path, true) ?? new Config(); }

    // Returns null when the file is missing or can't be read as settings (e.g. a typo while hand-editing).
    static Config TryLoad(string path, bool all)
    {
        try
        {
            if (File.Exists(path))
            {
                string text;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(fs, Encoding.UTF8)) text = r.ReadToEnd();
                var c = (Config)new JavaScriptSerializer().Deserialize(text, typeof(Config));
                if (c != null)
                {
                    if (c.folders == null) c.folders = new List<FolderCfg>();
                    if (c.screens == null) c.screens = new List<ScreenCfg>();
                    c.folders.RemoveAll(delegate(FolderCfg f) { return f == null; });
                    c.screens.RemoveAll(delegate(ScreenCfg s) { return s == null; });
                    c.Migrate();
                    if (!all) c.UseOnTicks();
                    return c;
                }
            }
        }
        catch { }
        return null;
    }

    // Writes settings.json in place (truncating), so the file keeps the permission that lets a
    // standard user edit it inside Program Files.
    public void Save(string path)
    {
        string json = Pretty(new JavaScriptSerializer().Serialize(this));
        // OpenOrCreate + SetLength keeps the same file (and its permission) instead of replacing it.
        using (var fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read))
        {
            fs.SetLength(0);
            using (var w = new StreamWriter(fs, new UTF8Encoding(false))) w.Write(json);
        }
    }

    // Cleans up lists and carries settings from before 1.5.0 over, so nothing stops changing after an update:
    // a screen set to Rotate used the main folder list, so it gets a copy of it as its own folders;
    // "show on my other screens while locked" was one option for all screens, so every screen gets it ticked.
    static void MergeFolders(List<FolderCfg> into, List<FolderCfg> add)
    {
        if (into == null || add == null) return;
        foreach (FolderCfg f in add)
            if (f != null && !string.IsNullOrEmpty(f.path) && !into.Exists(x => string.Equals(x.path, f.path, StringComparison.OrdinalIgnoreCase))) into.Add(f);
    }

    public void Migrate()
    {
        // 1.8.0 had a separate "Videos" choice; videos now come from the same folders as the pictures.
        if (videoFolders == null) videoFolders = new List<FolderCfg>();
        if (mode == "video") { mode = "rotate"; MergeFolders(folders, videoFolders); }
        videoFolders.Clear();
        foreach (ScreenCfg s in screens)
        {
            if (s.folders == null) s.folders = new List<FolderCfg>();
            if (s.lockFolders == null) s.lockFolders = new List<FolderCfg>();
            if (s.videoFolders == null) s.videoFolders = new List<FolderCfg>();
            s.videoFolders.RemoveAll(delegate(FolderCfg f) { return f == null || string.IsNullOrEmpty(f.path); });
            if (s.lockMode == "video") { s.lockMode = "rotate"; MergeFolders(s.lockFolders, s.videoFolders); }
            s.videoFolders.Clear();
            s.folders.RemoveAll(delegate(FolderCfg f) { return f == null || string.IsNullOrEmpty(f.path); });
            s.lockFolders.RemoveAll(delegate(FolderCfg f) { return f == null || string.IsNullOrEmpty(f.path); });
        }
        if (settingsVersion < 2)
        {
            foreach (ScreenCfg s in screens)
            {
                if (s.mode == "rotate" && s.folders.Count == 0)
                    foreach (FolderCfg f in folders) s.folders.Add(new FolderCfg { path = f.path, subfolders = f.subfolders });
                if (lockview) s.lockShow = true;
            }
        }
        // 1.6.0: "While locked" + lock folders became one choice per screen.
        foreach (ScreenCfg s in screens)
        {
            if (s.lockFixed == null) s.lockFixed = "";
            if (string.IsNullOrEmpty(s.lockMode)) s.lockMode = s.lockShow ? (s.lockFolders.Count > 0 ? "rotate" : "main") : "off";
        }
        if (settingsVersion < 3) settingsVersion = 3;
    }

    // Windows' own desktop picture.
    static string WindowsWallpaper { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Web\Wallpaper\Windows\img0.jpg"); } }

    void UseOnTicks()
    {
        foreach (ScreenCfg s in screens)
            if (!s.deskOn)
            {
                string w = WindowsWallpaper;
                s.mode = File.Exists(w) ? "fixed" : "leave"; s.fixedPicture = w;
            }
        // Windows' lock screen as it comes: its default picture, with the clock.
        if (!lockOn) { mode = "default"; hideClock = false; }
    }

    public bool IsEmpty() { return folders.Count == 0 && string.IsNullOrEmpty(fixedPicture) && screens.TrueForAll(delegate(ScreenCfg s) { return s.mode == "leave"; }); }

    // Minimal indenter so the saved JSON is easy to read and hand-edit.
    static string Pretty(string s)
    {
        var sb = new StringBuilder();
        int indent = 0; bool inStr = false, esc = false;
        foreach (char c in s)
        {
            if (inStr) { sb.Append(c); if (esc) esc = false; else if (c == '\\') esc = true; else if (c == '"') inStr = false; continue; }
            switch (c)
            {
                case '"': inStr = true; sb.Append(c); break;
                case '{': case '[': sb.Append(c); indent++; sb.Append('\n').Append(new string(' ', indent * 2)); break;
                case '}': case ']': indent--; sb.Append('\n').Append(new string(' ', indent * 2)).Append(c); break;
                case ',': sb.Append(c); sb.Append('\n').Append(new string(' ', indent * 2)); break;
                case ':': sb.Append(": "); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }
}
