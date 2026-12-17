// WallAndLock - lock screen part: names, places and the log.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Windows.Forms;

// Shows pictures and videos on the screens while the PC is locked. Windows only draws its lock screen on the main
// screen and leaves the others black.
//  - A task (made when you turn this on, see LockTask) runs "--lockhost" as SYSTEM when the PC locks.
//  - That starts "--lockview" as the signed-in user with UI access, so its windows are drawn above the lock screen.
//    They never take the keyboard, and close as soon as the PC is unlocked.
//  - The program lives in Program Files, so only an administrator can change what runs there.
static partial class LockView
{
    public const string TaskName = "WallAndLockViewer";
    public static string InstallDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WallAndLock"); } }
    public static string InstalledExe { get { return Path.Combine(InstallDir, "WallAndLock.exe"); } }
    public static string ImageFile(string dir) { return Path.Combine(dir, "lockview.img"); }
    // The installer and the SYSTEM host write to Program Files; the viewer runs as the user and writes to the user's WallAndLock folder.
    static string viewerLogDir;
    static string LogPath { get { return Path.Combine(viewerLogDir ?? InstallDir, "lockview.log"); } }
    static string MarkerFile { get { return Path.Combine(InstallDir, "installed.txt"); } }
    static void L(string m)
    {
        try
        {
            var fi = new FileInfo(LogPath);
            if (fi.Exists && fi.Length > 256 * 1024) fi.Delete();
            File.AppendAllText(LogPath, DateTime.Now.ToString("s") + " [" + Process.GetCurrentProcess().Id + "] " + m + "\r\n");
        }
        catch { }
    }

    public static string LockMarker { get { return Path.Combine(InstallDir, "lockview-on.txt"); } }
    static string ShortcutPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "WallAndLock.lnk"); } }
    static string UninstallShortcutPath { get { return Path.Combine(InstallDir, "Uninstall WallAndLock.lnk"); } }
    const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\WallAndLock";

    public static bool IsAdmin()
    {
        try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
        catch { return false; }
    }

    // Runs this exe as administrator (Windows asks first). True when it finished without error.
    public static bool RunElevated(string args)
    {
        try
        {
            var psi = new ProcessStartInfo(Application.ExecutablePath, args);
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = Process.Start(psi)) { p.WaitForExit(); return p.ExitCode == 0; }
        }
        catch { return false; }   // permission refused
    }
}
