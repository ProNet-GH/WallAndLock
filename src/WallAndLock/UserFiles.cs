// WallAndLock - deletes this account's own WallAndLock files when the program is uninstalled.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Threading;

static partial class Program
{
    // The user's choices: they stay when the user keeps them. "history.txt" = the pictures already shown.
    static readonly string[] KeptFiles = { "settings.json", "hidden.txt", "history.txt", Language.FileName };
    // Logs, lists and prepared pictures and videos: they always go.
    static readonly string[] WorkFiles = { "wall_*", "lockview*", "video*", "Rotate-LockScreen.ps1", "last-run.log", "lastrun.txt", "lastlock.txt", "ratios.txt",
                                           "desktop.log", "deskvideo.log", "desktop-state.txt", "change-now.txt", "task.xml", "paused.txt", "night.txt", "shown_*",
                                           "online.log", "preview.tmp" };

    // Never as administrator: a program of the user could turn the folder into a link to somewhere else.
    // False when something could not be deleted.
    public static bool CleanUserFiles(bool removeData)
    {
        if (!Directory.Exists(Dir)) return true;
        if ((File.GetAttributes(Dir) & FileAttributes.ReparsePoint) != 0) return false;   // a link to another folder is not followed
        bool all = Delete(WorkFiles) & Online.RemoveAll(!removeData);
        if (removeData) all &= Delete(KeptFiles);
        try { if (Directory.GetFileSystemEntries(Dir).Length == 0) Directory.Delete(Dir); } catch { }
        return all;
    }

    static bool Delete(string[] patterns)
    {
        bool all = true;
        foreach (string pattern in patterns)
            try { foreach (string f in Directory.GetFiles(Dir, pattern)) all &= DeleteFile(f); } catch { all = false; }
        return all;
    }

    // A part of the program that was just stopped can hold a file for a moment longer.
    public static bool DeleteFile(string file)
    {
        for (int i = 0; i < 5; i++)
            try { File.SetAttributes(file, FileAttributes.Normal); File.Delete(file); return true; }   // a copy of a read-only picture is read-only too
            catch { Thread.Sleep(200); }
        return false;
    }
}
