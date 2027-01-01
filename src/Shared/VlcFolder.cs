// WallAndLock - finds an installed VLC (free and open source, videolan.org).
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

static class VlcFolder
{
    // VLC's folder, or null. Only a VLC that nobody but an administrator can change is used: the lock screen viewer loads
    // its files with more rights than ordinary programs have.
    public static string Find()
    {
        var dirs = new List<string>();
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\VideoLAN\VLC"))
                if (k != null && k.GetValue("InstallDir") is string) dirs.Add((string)k.GetValue("InstallDir"));
        }
        catch { }
        dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"VideoLAN\VLC"));
        foreach (string d in dirs) if (Usable(d)) return d;
        return null;
    }

    public static bool Usable(string dir)
    {
        try
        {
            return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "libvlc.dll")) && File.Exists(Path.Combine(dir, "libvlccore.dll")) &&
                   FolderRights.SafeForPrograms(dir) && FolderRights.Safe(Path.Combine(dir, "plugins"), true);
        }
        catch { return false; }   // not a folder name Windows can use
    }
}
