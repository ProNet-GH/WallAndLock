// WallAndLock Setup - the install folder: checks a folder the user chose and locks it like Program Files.
// SPDX-License-Identifier: GPL-3.0-only
//
// When the lock screen part is on, Windows starts WallAndLock.exe from the install folder with full system rights. So
// nobody but an administrator may change that folder or any folder above it (by renaming one, another program could put
// its own WallAndLock.exe in that place). Program Files is safe already; any other folder is checked and locked here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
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
            { why = Texts.Get("folder.example"); return null; }
            dir = Path.GetFullPath(chosen);
            if (dir.Length > 3) dir = dir.TrimEnd('\\');   // a drive itself (C:\) stays as it is
            // Always a folder of its own, because removing WallAndLock deletes the whole install folder.
            if (!string.Equals(Path.GetFileName(dir), Name, StringComparison.OrdinalIgnoreCase)) dir = Path.Combine(dir, Name);
        }
        catch { why = Texts.Get("folder.badName"); return null; }

        var drive = new DriveInfo(dir.Substring(0, 1));
        if (!drive.IsReady || drive.DriveType != DriveType.Fixed)
        { why = Texts.Get("folder.notFixed"); return null; }
        if (!string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
        { why = Texts.Get("folder.notNtfs"); return null; }
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (Under(dir, win)) { why = Texts.Get("folder.windows"); return null; }

        if (current != null && !Same(dir, current) && (Under(dir, current) || Under(current, dir)))
        { why = Texts.Get("folder.inside", current); return null; }
        // Only Program Files' own WallAndLock folder is trusted as it is. Any other install folder must be new (Setup makes it,
        // already locked) or the one WallAndLock is in now: a folder that is already there may hold files someone put in.
        if (IsDefault(dir)) return dir;
        if (Directory.Exists(dir) && !Same(dir, current))
        { why = Texts.Get("folder.exists", dir); return null; }
        // That folder (when it is the current one) and every folder above that exists must be safe.
        for (string p = dir; p != null; p = Path.GetDirectoryName(p))
        {
            if (!Directory.Exists(p)) continue;
            if (!FolderRights.Safe(p, Same(p, current)))
            {
                why = Texts.Get("folder.unsafe", p, dir.Substring(0, 3) + "Programs");
                return null;
            }
        }
        return dir;
    }

    // Makes the folder (and any missing folder above it), each one locked like Program Files from the moment it exists.
    // Checked again first, right before the program is copied in.
    public static void Prepare(string dir, string current)
    {
        if (IsDefault(dir)) { Directory.CreateDirectory(dir); return; }
        string why;
        if (Check(dir, current, out why) == null) throw new InvalidOperationException(why);
        var missing = new List<string>();
        for (string p = dir; p != null && !Directory.Exists(p); p = Path.GetDirectoryName(p)) missing.Add(p);
        missing.Reverse();
        if (missing.Count == 0)
        {
            // Only the folder WallAndLock is in now may already be there: it is locked again.
            if (!Same(dir, current) || !FolderRights.Safe(dir, true)) throw new InvalidOperationException(Texts.Get("folder.meanwhile", dir));   // checked before it is touched
            Directory.SetAccessControl(dir, Locked());
            if (!FolderRights.Safe(dir, true)) throw new InvalidOperationException(Texts.Get("folder.meanwhile", dir));
            return;
        }
        // Each folder is made locked in one step, and making it fails if it is already there.
        byte[] sd = Locked().GetSecurityDescriptorBinaryForm();
        foreach (string p in missing)
        {
            GCHandle pin = GCHandle.Alloc(sd, GCHandleType.Pinned);
            try
            {
                var sa = new SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf(typeof(SECURITY_ATTRIBUTES)), lpSecurityDescriptor = pin.AddrOfPinnedObject() };
                if (!CreateDirectory(p, ref sa))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err == 183) throw new InvalidOperationException(Texts.Get("folder.meanwhile", p));   // already exists
                    throw new IOException(Texts.Get("folder.notMade", p, err));
                }
            }
            finally { pin.Free(); }
            if (!FolderRights.Safe(p, Same(p, dir))) throw new InvalidOperationException(Texts.Get("folder.meanwhile", p));
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SECURITY_ATTRIBUTES { public int nLength; public IntPtr lpSecurityDescriptor; public int bInheritHandle; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateDirectory(string path, ref SECURITY_ATTRIBUTES sa);

    // Owner: administrators. Administrators and the system may do everything, everybody else may only read and start
    // programs. Nothing is taken over from the folder above.
    static DirectorySecurity Locked()
    {
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var sec = new DirectorySecurity();
        sec.SetOwner(admins);
        sec.SetAccessRuleProtection(true, false);
        const InheritanceFlags all = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        sec.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.FullControl, all, PropagationFlags.None, AccessControlType.Allow));
        sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, all, PropagationFlags.None, AccessControlType.Allow));
        sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, all, PropagationFlags.None, AccessControlType.Allow));
        return sec;
    }

    // Program Files' own WallAndLock folder: Windows protects it already.
    static bool IsDefault(string dir)
    {
        return Same(dir, Default) || Same(dir, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Name));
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
