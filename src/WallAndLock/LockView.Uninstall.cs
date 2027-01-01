// WallAndLock - removes the program from Windows; the settings and data stay or go, as the user chose.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

static partial class LockView
{
    // Settings > Apps, the shortcut in the install folder, and Setup ("--quiet", it has asked already).
    public static int Uninstall(string[] args)
    {
        bool quiet = Array.IndexOf(args, "--quiet") > 0, removeData = UninstallChoice.RemovesData(args);
        int caller;   // the process that started this one as administrator and deletes the user's files itself
        int.TryParse(args[args.Length - 1], out caller);
        if (!quiet)
        {
            Application.EnableVisualStyles();
            bool? choice = UninstallChoice.Ask(null, InstallDir);
            if (choice == null) return 0;
            removeData = choice.Value;
        }
        int rc = IsAdmin() ? RemoveProgram(caller, removeData) : RemoveAsUser(removeData);
        if (quiet || rc == NoPermission) return rc;
        bool removed = rc == 0 || rc == UninstallChoice.DataLeft;
        Notice.Show(null, removed ? Texts.Get("remove.done") + "\n\n" + UninstallChoice.ResultText(removeData, rc != 0)
                                  : Texts.Get("setup.end.notRemoved", Texts.Get("setup.error.remove", rc)),
            "WallAndLock", MessageBoxButtons.OK, removed ? MessageBoxIcon.Information : MessageBoxIcon.Error);
        return rc;
    }

    // Only the program itself needs administrator rights; this account's files are deleted with its own rights.
    static int RemoveAsUser(bool removeData)
    {
        if (!removeData) Program.TakeOverOldSettings();   // before the install folder goes
        int rc = RunAsAdmin("--uninstall --quiet " + Process.GetCurrentProcess().Id);
        return rc == 0 && !Program.CleanUserFiles(removeData) && removeData ? UninstallChoice.DataLeft : rc;
    }

    // Removes everything that Setup put on the PC (as administrator). Pictures and videos are not touched.
    static int RemoveProgram(int caller, bool removeData)
    {
        string output, dir = InstallDir;   // read before the Installed apps entry (which names the folder) is gone
        foreach (string tn in new[] { TaskName, BackgroundTask.TaskName })
            Program.RunWindows("schtasks.exe", "/Delete /TN " + tn + " /F", out output);
        Program.StopOthers(caller);   // stops the background copy, which also ends the folder protection
        bool cleaned = caller != 0 || SignedInUser.Run(InstalledExe, "--cleanfiles" + (removeData ? " " + UninstallChoice.RemoveDataOption : ""), 30000) == 0;
        KeepScreensOnWhenLocked(false);
        try
        {
            File.Delete(Path.Combine(dir, ProgramFolder.RemovedExe));
            File.Move(InstalledExe, Path.Combine(dir, ProgramFolder.RemovedExe));
        }
        catch { return 1; }   // still in Installed apps, so it can be tried again
        foreach (string f in ProgramFolder.OtherFiles) try { File.Delete(Path.Combine(dir, f)); } catch { }
        try { File.Delete(ShortcutPath); } catch { }
        try { Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, false); } catch { }
        DeleteAfterExit(dir, caller);
        return cleaned || !removeData ? 0 : UninstallChoice.DataLeft;
    }

    // The renamed program goes when it has ended, and then the folder, if nothing else is in it.
    // No PowerShell commands such as Remove-Item, only .NET: PowerShell looks for its commands in the user's Documents folder
    // first, where any program could put its own, and this runs as administrator.
    static void DeleteAfterExit(string dir, int caller)
    {
        string script = "foreach($p in " + Process.GetCurrentProcess().Id + (caller != 0 ? "," + caller : "") + "){try{[Diagnostics.Process]::GetProcessById($p).WaitForExit()}catch{}};" +
                        "$d='" + dir.Replace("'", "''") + "';$f=$d+'\\" + ProgramFolder.RemovedExe + "';" +
                        "for($i=0;$i -lt 60;$i++){try{[IO.File]::Delete($f)}catch{};" +
                        "if(-not [IO.File]::Exists($f)){break};[Threading.Thread]::Sleep(1000)};" +
                        "try{[IO.Directory]::Delete($d)}catch{}";
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"" + script + "\"")
                { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory });   // not the folder that has to go
        }
        catch { }
    }
}
