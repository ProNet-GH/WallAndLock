// WallAndLock Setup - the install folder: checks a folder the user chose and locks it like Program Files.
// SPDX-License-Identifier: GPL-3.0-only
//
// When the lock screen part is on, Windows starts WallAndLock.exe from the install folder with full system rights. So
// nobody but an administrator may change that folder or any folder above it (by renaming one, another program could put
// its own WallAndLock.exe in that place). Program Files is safe already; any other folder is checked and locked here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

static class InstallFolder
{
    public const string Name = "WallAndLock";
    public static string Default { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Name); } }

    // The folder a WallAndLock folder is made in. Returns the full install folder, or null with the reason in "why".
    public static string Check(string chosen, string current, out string why)
    {
        why = null;
        string dir;
        try
        {
            chosen = (chosen ?? "").Trim().Trim('"');
            if (chosen.Length < 3 || chosen.StartsWith(@"\\") || !Path.IsPathRooted(chosen) || chosen[1] != ':')
            { why = "Choose a folder on a drive of this PC, for example C:\\Programs."; return null; }
            dir = Path.GetFullPath(chosen);
            if (dir.Length > 3) dir = dir.TrimEnd('\\');   // a drive itself (C:\) stays as it is
            // Always a folder of its own, because removing WallAndLock deletes the whole install folder.
            if (!string.Equals(Path.GetFileName(dir), Name, StringComparison.OrdinalIgnoreCase)) dir = Path.Combine(dir, Name);
        }
        catch { why = "This is not a folder name Windows can use."; return null; }

        var drive = new DriveInfo(dir.Substring(0, 1));
        if (!drive.IsReady || drive.DriveType != DriveType.Fixed)
        { why = "Choose a folder on a drive that is always in this PC (not a USB stick or a network drive): the lock screen part starts before you sign in."; return null; }
        if (!string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
        { why = "This drive can't protect a folder (it is not NTFS). Choose a folder on drive C: or another NTFS drive."; return null; }
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (Under(dir, win)) { why = "Windows' own folder can't be used. Choose another folder."; return null; }

        if (current != null && !Same(dir, current) && (Under(dir, current) || Under(current, dir)))
        { why = "Choose a folder outside the one WallAndLock is in now (" + current + ")."; return null; }
        if (Directory.Exists(dir) && !Same(dir, current))
            foreach (string f in Directory.GetFileSystemEntries(dir))
                if (!Ours(Path.GetFileName(f)))
                { why = dir + " already holds other files. Choose another folder, or empty that one first."; return null; }

        if (InProgramFiles(dir)) return dir;
        // Every folder above that already exists must be safe; folders Setup makes are locked when they are made.
        for (string p = Path.GetDirectoryName(dir); p != null; p = Path.GetDirectoryName(p))
        {
            if (!Directory.Exists(p)) continue;
            if (!Safe(p))
            {
                why = p + " can be changed by programs without administrator rights. WallAndLock's lock screen part runs with full " +
                      "rights, so it can't be installed there. Choose Program Files, or a new folder such as " + dir.Substring(0, 3) + "Programs.";
                return null;
            }
        }
        return dir;
    }

    // Makes the folder (and any missing folder above it) and locks each new one, and the install folder, like Program Files.
    public static void Prepare(string dir)
    {
        if (InProgramFiles(dir)) { Directory.CreateDirectory(dir); return; }
        var missing = new List<string>();
        for (string p = dir; p != null && !Directory.Exists(p); p = Path.GetDirectoryName(p)) missing.Add(p);
        missing.Reverse();
        foreach (string p in missing) { Directory.CreateDirectory(p); Lock(p); }
        Lock(dir);
    }

    // Owner: administrators. Administrators and the system may do everything, everybody else may only read and start
    // programs. Nothing is taken over from the folder above.
    static void Lock(string dir)
    {
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var sec = new DirectorySecurity();
        sec.SetOwner(admins);
        sec.SetAccessRuleProtection(true, false);
        const InheritanceFlags all = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        sec.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.FullControl, all, PropagationFlags.None, AccessControlType.Allow));
        sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, all, PropagationFlags.None, AccessControlType.Allow));
        sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, all, PropagationFlags.None, AccessControlType.Allow));
        Directory.SetAccessControl(dir, sec);
    }

    // True when only administrators, the system and Windows' installer may rename, delete or change this folder, or
    // delete what is in it.
    static bool Safe(string dir)
    {
        try
        {
            DirectorySecurity sec = Directory.GetAccessControl(dir, AccessControlSections.Access | AccessControlSections.Owner);
            if (!Trusted(sec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier)) return false;
            FileSystemRights bad = FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership | FileSystemRights.DeleteSubdirectoriesAndFiles;
            if (Path.GetDirectoryName(dir) != null) bad |= FileSystemRights.Delete;   // a drive itself can't be deleted
            foreach (FileSystemAccessRule r in sec.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (r.AccessControlType != AccessControlType.Allow) continue;
                if ((r.PropagationFlags & PropagationFlags.InheritOnly) != 0) continue;   // only for what is inside
                if (Trusted(r.IdentityReference as SecurityIdentifier)) continue;
                if ((r.FileSystemRights & bad) != 0) return false;
            }
            return true;
        }
        catch { return false; }
    }

    static bool Trusted(SecurityIdentifier s)
    {
        if (s == null) return false;
        string v = s.Value;
        return v == "S-1-5-18" || v == "S-1-5-32-544" || v == "S-1-3-0" ||                         // system, administrators, the creator
               v == "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";              // Windows' installer
    }

    // Files WallAndLock itself puts in its folder.
    static bool Ours(string name)
    {
        string n = name.ToLowerInvariant();
        return n.StartsWith("wallandlock.exe") || n == "settings.json" || n.EndsWith(".log") || n.EndsWith(".txt") ||
               n == "task.xml" || n == "uninstall wallandlock.lnk" || n == "lockview.img";
    }

    static bool InProgramFiles(string dir)
    {
        return Under(dir, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)) ||
               Under(dir, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
    }

    public static bool Under(string dir, string root)
    {
        return !string.IsNullOrEmpty(root) && dir.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }

    public static bool Same(string a, string b)
    {
        return a != null && b != null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }
}
