// WallAndLock - who may change a folder: used for the install folder (Setup) and for VLC's folder (both programs).
// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

static class FolderRights
{
    // True when only administrators can change what is in this folder, and no folder above it can be swapped by others.
    // Folders on other computers never count as safe.
    public static bool SafeForPrograms(string dir)
    {
        try
        {
            dir = Path.GetFullPath(dir).TrimEnd('\\');
            if (dir.Length < 4 || dir[1] != ':' || new DriveInfo(dir.Substring(0, 1)).DriveType != DriveType.Fixed) return false;
            if (!Safe(dir, true)) return false;
            for (string p = Path.GetDirectoryName(dir); p != null; p = Path.GetDirectoryName(p))
                if (!Safe(p, false)) return false;
            return true;
        }
        catch { return false; }
    }

    // True when only administrators, the system and Windows' installer may rename, delete or change this folder, or
    // delete what is in it.
    // nothingAdded: nobody else may even add files (a folder programs are started from).
    public static bool Safe(string dir, bool nothingAdded)
    {
        try
        {
            // A link to somewhere else (junction) is never trusted.
            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return false;
            DirectorySecurity sec = Directory.GetAccessControl(dir, AccessControlSections.Access | AccessControlSections.Owner);
            if (!Trusted(sec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier)) return false;
            FileSystemRights bad = FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership | FileSystemRights.DeleteSubdirectoriesAndFiles;
            if (Path.GetDirectoryName(dir) != null) bad |= FileSystemRights.Delete;   // a drive itself can't be deleted
            if (nothingAdded) bad |= FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.WriteAttributes |
                                      FileSystemRights.WriteExtendedAttributes;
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
}
