// WallAndLock - finds videos and keeps a few ready for the lock screen and the desktops.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

static partial class Desktop
{
    // Videos for one desktop, for all of them ("Same desktop picture on all screens"), or for a screen while locked.
    public class DeskVideo { public string Key; public List<FolderCfg> Folders; public List<Mon> Screens; }

    // The connected desktops that change by themselves, with the folders their videos come from. The key stands in the
    // place of the screen id in the names of the ready videos, apart from the same screen's lock screen videos.
    public static List<DeskVideo> DeskVideos(Config cfg, List<Mon> mons)
    {
        var l = new List<DeskVideo>();
        foreach (ScreenCfg s in cfg.screens)
        {
            Mon m = mons.Find(x => x.Id == s.id);
            if (m == null || s.mode != "rotate" || s.folders.Count == 0 || (cfg.syncDesktop && !m.Main)) continue;
            l.Add(new DeskVideo { Key = DeskKey(s.id), Folders = s.folders, Screens = cfg.syncDesktop ? mons : new List<Mon> { m } });
        }
        return l;
    }

    static string DeskKey(string screenId) { return "desktop|" + screenId; }

    // ---------- keeping videos ready ----------
    // Videos come from the same folders as the pictures. A few are downloaded ahead, so one is ready the moment it is
    // needed. While locked, the main screen plays them only under the clock cover.
    static bool PrepAllVideos(Config cfg, List<Mon> mons, Mon mainMon)
    {
        try
        {
            long maxBytes = Math.Max(1, cfg.videoMaxMB) * 1024L * 1024L;
            List<DeskVideo> vs = DeskVideos(cfg, mons);
            if (cfg.lockview)
                foreach (ScreenCfg s in cfg.screens)
                {
                    Mon m = mons.Find(x => x.Id == s.id);
                    if (m != null && !m.Main && s.LockUse(cfg) == "rotate") vs.Add(new DeskVideo { Key = s.id, Folders = s.lockFolders, Screens = new List<Mon> { m } });
                }
            if (cfg.mode == "rotate" && cfg.hideClock && cfg.lockview && mainMon != null) vs.Add(new DeskVideo { Key = mainMon.Id, Folders = cfg.folders, Screens = new List<Mon> { mainMon } });
            var videoIds = new List<string>();
            int keep = Math.Max(1, Math.Min(10, cfg.videoReady));
            bool asked = false;
            foreach (DeskVideo v in vs)
            {
                if (cfg.videoShare <= 0) continue;
                var all = VideosIn(v.Folders);
                string mark = Path.Combine(Program.Dir, VideoListMark(v.Key));
                if (all.Count == 0) { try { File.Delete(mark); } catch { } continue; }
                try { File.WriteAllText(mark, all.Count.ToString()); } catch { }   // the viewer: this screen has videos
                videoIds.Add(v.Key);
                if (ReadyVideos(Program.Dir, v.Key).Count >= keep) continue;
                if (!asked) { ScreenPower.Ask(); asked = true; }
                if (!ScreenPower.AllOff(v.Screens)) PrepVideos(v.Key, all, maxBytes, keep);   // nothing is downloaded for a screen that is off
            }
            CleanVideoFiles(videoIds);
            return true;
        }
        catch (Exception ex) { Log("Video problem: " + ex.Message); return false; }
    }

    // The background part calls this every minute: downloads videos a screen is missing (after Save & Apply, or
    // when one was played). Writes video.log only when it did something.
    public static void TopUpVideos()
    {
        StringBuilder before = log;
        log = new StringBuilder(); hydratedByUs.Clear();
        try
        {
            if (!File.Exists(Program.Cfg)) return;
            Config cfg = Config.Load(Program.Cfg);
            if (Program.UsesOneDrive(cfg) && !Program.OneDriveRunning()) return;   // nothing can be downloaded now
            List<Mon> mons = ListScreens();
            PrepAllVideos(cfg, mons, mons.Find(x => x.Main));
            RefreshStaleLists();   // after downloading, so a long listing never holds up the next video
        }
        catch (Exception ex) { Log("Video problem: " + ex.Message); }
        finally
        {
            try { if (log.Length > 0) File.WriteAllText(Path.Combine(Program.Dir, "video.log"), log.ToString(), new UTF8Encoding(true)); } catch { }
            log = before;
        }
    }

    // Video types; one the player can't play (e.g. iPhone HEVC .mov in Windows' own player without Microsoft's
    // HEVC add-on) is written to video-bad-<player>.txt by the viewer and not downloaded again.
    public static readonly string[] VideoExts = { ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".mpg", ".mpeg",
                                                  ".3gp", ".3g2", ".ts", ".mts", ".m2ts", ".vob", ".asf" };

    // Videos a player could not play, one list per player (a video Windows' player can't play may play in VLC).
    public static string BadVideosFile(string player) { return "video-bad-" + player + ".txt"; }
    static string PreferredPlayer() { return VlcFolder.Find() != null ? "VLC" : "Windows"; }

    // Start of the names of a screen's ready videos (in the user's WallAndLock folder); the rest is the time they were added.
    public static string VideoTag(string screenId) { return "video_" + Fnv(screenId ?? "") + "_"; }

    // A screen's ready videos, oldest first (not the half-copied .tmp files or the .src notes).
    public static List<string> ReadyVideos(string dir, string screenId)
    {
        var l = new List<string>();
        try
        {
            foreach (string f in Directory.GetFiles(dir, VideoTag(screenId) + "*"))
                if (!f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".src", StringComparison.OrdinalIgnoreCase)) l.Add(f);
        }
        catch { }
        l.Sort(StringComparer.OrdinalIgnoreCase);
        return l;
    }

    // File (in the user's WallAndLock folder) that tells the viewer a screen's folders hold videos.
    public static string VideoListMark(string screenId) { return "videos_" + Fnv(screenId ?? "") + ".txt"; }

    // Videos in a list of folders (path and size). Listing reads names and sizes only - nothing is downloaded, but
    // a big OneDrive folder takes minutes, so the list is kept on disk and listed again (after the downloads) when
    // older than an hour. cachedOnly: null when there is no list yet.
    static readonly Dictionary<string, KeyValuePair<DateTime, List<KeyValuePair<string, long>>>> videoLists =
        new Dictionary<string, KeyValuePair<DateTime, List<KeyValuePair<string, long>>>>();
    static readonly Dictionary<string, List<FolderCfg>> staleLists = new Dictionary<string, List<FolderCfg>>();

    static List<KeyValuePair<string, long>> VideosIn(List<FolderCfg> folders) { return VideosIn(folders, false); }

    static List<KeyValuePair<string, long>> VideosIn(List<FolderCfg> folders, bool cachedOnly)
    {
        var sb = new StringBuilder();
        foreach (FolderCfg f in folders) if (f != null) sb.Append(f.path).Append(f.subfolders ? "|1;" : "|0;");
        string key = sb.ToString();
        KeyValuePair<DateTime, List<KeyValuePair<string, long>>> hit;
        lock (videoLists)
        {
            if (!videoLists.TryGetValue(key, out hit))
            {
                string lf = ListFile(key);
                if (File.Exists(lf))
                {
                    var l = new List<KeyValuePair<string, long>>();
                    try
                    {
                        foreach (string line in File.ReadAllLines(lf, Encoding.UTF8))
                        {
                            int bar = line.IndexOf('|'); long len;
                            if (bar > 0 && long.TryParse(line.Substring(0, bar), out len)) l.Add(new KeyValuePair<string, long>(line.Substring(bar + 1), len));
                        }
                        hit = new KeyValuePair<DateTime, List<KeyValuePair<string, long>>>(File.GetLastWriteTimeUtc(lf), l);
                        videoLists[key] = hit;
                    }
                    catch { hit = default(KeyValuePair<DateTime, List<KeyValuePair<string, long>>>); }
                }
            }
            if (hit.Value != null)
            {
                if (!cachedOnly && (DateTime.UtcNow - hit.Key).TotalMinutes >= 60) staleLists[key] = folders;
                return hit.Value;
            }
        }
        if (cachedOnly) return null;
        return ListVideos(key, folders);
    }

    static string ListFile(string key) { return Path.Combine(Program.Dir, "videolist_" + Fnv(key) + ".txt"); }

    // Lists again the folders whose saved list is over an hour old.
    static void RefreshStaleLists()
    {
        List<KeyValuePair<string, List<FolderCfg>>> todo;
        lock (videoLists) { todo = new List<KeyValuePair<string, List<FolderCfg>>>(staleLists); staleLists.Clear(); }
        foreach (var kv in todo) ListVideos(kv.Key, kv.Value);
    }

    static List<KeyValuePair<string, long>> ListVideos(string key, List<FolderCfg> folders)
    {
        var l = new List<KeyValuePair<string, long>>();
        foreach (FolderCfg f in folders)
        {
            if (f == null || string.IsNullOrEmpty(f.path) || !Directory.Exists(f.path)) continue;
            try
            {
                foreach (string file in Directory.EnumerateFiles(f.path, "*.*", f.subfolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly))
                {
                    if (Array.IndexOf(VideoExts, Path.GetExtension(file).ToLowerInvariant()) < 0) continue;
                    long len = 0; try { len = new FileInfo(file).Length; } catch { }
                    if (len > 0) l.Add(new KeyValuePair<string, long>(file, len));
                }
            }
            catch (Exception ex) { Log("Video folder problem: " + ex.Message); }
        }
        lock (videoLists) videoLists[key] = new KeyValuePair<DateTime, List<KeyValuePair<string, long>>>(DateTime.UtcNow, l);
        try
        {
            var o = new StringBuilder();
            foreach (var v in l) o.Append(v.Value).Append('|').Append(v.Key).Append("\r\n");
            string lf = ListFile(key);
            File.WriteAllText(lf + ".tmp", o.ToString(), new UTF8Encoding(false));
            if (File.Exists(lf)) File.Delete(lf);
            File.Move(lf + ".tmp", lf);
        }
        catch { }
        return l;
    }

    static HashSet<string> BadVideos()
    {
        var h = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try { string f = Path.Combine(Program.Dir, BadVideosFile(PreferredPlayer())); if (File.Exists(f)) foreach (string x in File.ReadAllLines(f)) if (x.Trim().Length > 0) h.Add(x.Trim()); }
        catch { }
        h.UnionWith(Hidden.Load());
        return h;
    }

    // Tops up a screen's ready videos: picks videos up to the size limit from its folders and copies them here
    // (that downloads them from OneDrive), then returns the OneDrive originals to online-only.
    static void PrepVideos(string id, List<KeyValuePair<string, long>> all, long maxBytes, int keep)
    {
        int need = keep - ReadyVideos(Program.Dir, id).Count;
        if (need <= 0) return;
        HashSet<string> bad = BadVideos();
        var files = new List<string>();
        foreach (var v in all) if (v.Value <= maxBytes && !bad.Contains(v.Key)) files.Add(v.Key);
        if (files.Count == 0) { Log("No playable videos up to " + (maxBytes / (1024 * 1024)) + " MB in the chosen folders."); return; }
        var vr = new Random(Guid.NewGuid().GetHashCode());   // own picker: this runs beside the picture thread
        for (int i = files.Count - 1; i > 0; i--) { int j = vr.Next(i + 1); string t = files[i]; files[i] = files[j]; files[j] = t; }
        int tries = 0;
        foreach (string src in files)
        {
            if (need <= 0 || tries >= need + 3) break;   // a video OneDrive can't deliver is skipped, a few times at most
            tries++;
            string dest = Path.Combine(Program.Dir, VideoTag(id) + DateTime.UtcNow.Ticks.ToString("D19") + Path.GetExtension(src).ToLowerInvariant());
            string tmp = dest + ".tmp";
            bool wasOff = IsOnlineOnly(src);
            try
            {
                File.Copy(src, tmp, true);
                File.WriteAllText(dest + ".src", src, new UTF8Encoding(true));   // so a video that won't play can be skipped next time
                File.Move(tmp, dest);
                Log("Video ready: " + src);
                need--;
            }
            catch (Exception ex) { Log("Could not get the video " + src + ": " + ex.Message); try { File.Delete(tmp); File.Delete(dest + ".src"); } catch { } }
            finally { if (wasOff) Dehydrate(src); }
        }
    }

    // ---------- after playing ----------
    // A played video is deleted, so another one is made ready. False when it is still open.
    public static bool DeleteVideo(string file)
    {
        try { File.Delete(file); File.Delete(file + ".src"); return true; }
        catch { return false; }
    }

    // A video the player can't play is written down, so it is never downloaded again.
    public static void MarkBadVideo(string file, string player)
    {
        try
        {
            string src = File.ReadAllText(file + ".src").Trim();
            if (src.Length > 0) File.AppendAllText(Path.Combine(Path.GetDirectoryName(file), BadVideosFile(player)), src + "\r\n", new UTF8Encoding(false));
        }
        catch { }
    }

    // Which video a desktop shows now (null = its picture), for the menu of the icon by the clock.
    static string DeskNote(string key) { return Path.Combine(Program.Dir, "shown_video_" + Fnv(key) + ".txt"); }

    public static void NoteDeskVideo(string key, string file)
    {
        try
        {
            if (file == null) File.Delete(DeskNote(key));
            else File.Copy(file + ".src", DeskNote(key), true);
        }
        catch { }
    }

    // At 100 % a desktop whose folders hold usable videos shows videos only, so no picture is fetched for it.
    static bool OnlyVideos(Config cfg, ScreenCfg s)
    {
        if (cfg.videoShare < 100 || DeskPlayer.Broken || NightTime.IsNow(cfg)) return false;
        var known = VideosIn(s.folders, true);   // never lists here (can take minutes)
        if (known == null) return false;
        HashSet<string> bad = BadVideos();
        return known.Exists(v => v.Value <= Math.Max(1, cfg.videoMaxMB) * 1024L * 1024L && !bad.Contains(v.Key));
    }

    // Removes the ready videos of screens that no longer play videos.
    static void CleanVideoFiles(List<string> keepIds)
    {
        var keep = new List<string>();
        foreach (string id in keepIds) { keep.Add(VideoTag(id)); keep.Add(VideoListMark(id)); }
        var files = new List<string>(Directory.GetFiles(Program.Dir, "video_*"));
        files.AddRange(Directory.GetFiles(Program.Dir, "videos_*"));
        foreach (string f in files)
        {
            string n = Path.GetFileName(f);
            if (!keep.Exists(k => n.StartsWith(k, StringComparison.OrdinalIgnoreCase))) { try { File.Delete(f); } catch { } }
        }
    }
}
