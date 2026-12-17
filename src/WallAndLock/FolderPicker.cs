// WallAndLock - Windows' own folder chooser.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Modern Windows folder picker (same as File Explorer), works with OneDrive folders.
static class FolderPicker
{
    [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialogRCW { }

    [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr parent);
        void SetFileTypes(uint c, IntPtr f);
        void SetFileTypeIndex(uint i);
        void GetFileTypeIndex(out uint i);
        void Advise(IntPtr p, out uint c);
        void Unadvise(uint c);
        void SetOptions(uint fos);
        void GetOptions(out uint fos);
        void SetDefaultFolder(IShellItem psi);
        void SetFolder(IShellItem psi);
        void GetFolder(out IShellItem psi);
        void GetCurrentSelection(out IShellItem psi);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string n);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string n);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string t);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string t);
        void GetResult(out IShellItem psi);
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem psi);
        void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        void GetAttributes(uint mask, out uint attribs);
        void Compare(IShellItem psi, uint hint, out int order);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, out IShellItem item);

    public static string Pick(IntPtr owner, string startFolder)
    {
        try
        {
            var dlg = (IFileDialog)new FileOpenDialogRCW();
            uint o; dlg.GetOptions(out o);
            dlg.SetOptions(o | 0x20 | 0x40 | 0x800);   // pick folders, file system only, must exist
            dlg.SetTitle("Choose a picture folder");
            if (!string.IsNullOrEmpty(startFolder) && Directory.Exists(startFolder))
            {
                try
                {
                    Guid iid = typeof(IShellItem).GUID; IShellItem start;
                    SHCreateItemFromParsingName(startFolder, IntPtr.Zero, ref iid, out start);
                    dlg.SetFolder(start);
                }
                catch { }
            }
            if (dlg.Show(owner) != 0) return null;      // cancelled
            IShellItem item; dlg.GetResult(out item);
            string path; item.GetDisplayName(0x80058000, out path); // SIGDN_FILESYSPATH
            return path;
        }
        catch
        {
            using (var d = new FolderBrowserDialog())
            {
                d.Description = "Choose a picture folder";
                return d.ShowDialog() == DialogResult.OK ? d.SelectedPath : null;
            }
        }
    }
}
