// WallAndLock - finds and removes Wallflow, the name of this program until version 1.11.1.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

// Other programs are called Wallflow too, so only the one made by ProNet in its own folder is ever touched.
static class OldProgram
{
    public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WallFlow"); } }
    static string Exe { get { return Path.Combine(Dir, "Wallflow.exe"); } }
    public static string Settings { get { return Path.Combine(Dir, "settings.json"); } }
    public static bool LockViewOn { get { return File.Exists(Path.Combine(Dir, "lockview-on.txt")); } }

    public static bool Installed
    {
        get
        {
            try { return File.Exists(Exe) && FileVersionInfo.GetVersionInfo(Exe).CompanyName == "ProNet"; }
            catch { return false; }
        }
    }

    public static string Version
    {
        get
        {
            try { FileVersionInfo v = FileVersionInfo.GetVersionInfo(Exe); return v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart; }
            catch { return ""; }
        }
    }

    static string Schtasks { get { return Path.Combine(Environment.SystemDirectory, "schtasks.exe"); } }

    public static bool HasBackgroundTask { get { return Run(Schtasks, "/Query /TN Wallflow") == 0; } }

    // Removes Wallflow from the PC (as administrator), after its settings were copied. Only files it made itself are
    // deleted; its folder goes when nothing else is left in it.
    public static void Remove()
    {
        if (!Installed) return;
        foreach (string task in new[] { "WallflowLockView", "Wallflow", "WallflowGuard", "LockScreenRotator" })
            Run(Schtasks, "/Delete /TN " + task + " /F");
        foreach (Process p in Process.GetProcessesByName("Wallflow"))
            try
            {
                if (string.Equals(p.MainModule.FileName, Exe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(5000); }
            }
            catch { }
        Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Wallflow.lnk"));
        try { Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Wallflow", false); } catch { }
        foreach (string f in new[] { "Wallflow.exe.old", "Wallflow.exe.new", "settings.json", "installed.txt", "lockview-on.txt",
                                     "lockview.log", "task.xml", "Uninstall Wallflow.lnk", "Wallflow.exe" })
            Delete(Path.Combine(Dir, f));
        try { if (Directory.GetFileSystemEntries(Dir).Length == 0) Directory.Delete(Dir); } catch { }
    }

    static void Delete(string file) { try { File.Delete(file); } catch { } }

    static int Run(string file, string args)
    {
        var psi = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true };
        using (Process p = Process.Start(psi)) { p.WaitForExit(); return p.ExitCode; }
    }
}
