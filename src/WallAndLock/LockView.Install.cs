// WallAndLock - adds the program to Windows and removes it again; the lock screen task.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

static partial class LockView
{
    // ---------- install / uninstall (run as administrator) ----------

    // Run by WallAndLockSetup.exe after it has copied WallAndLock.exe into the install folder:
    // adds the Start menu shortcut and the entry in Settings > Apps > Installed apps, and creates
    // settings.json (if it isn't there yet) so the signed-in user can save settings without
    // administrator permission. Existing settings are kept on upgrade.
    public static int PostInstall()
    {
        try
        {
            if (!IsAdmin()) return 5;
            InstallDir = Path.GetDirectoryName(Path.GetFullPath(Application.ExecutablePath));   // Setup copied it here
            try { File.Delete(InstalledExe + ".old"); } catch { }
            string version = FileVersionInfo.GetVersionInfo(InstalledExe).FileVersion;
            L("postinstall: version " + version);
            CreateShortcut(ShortcutPath, "", "Lock screen and desktop pictures and videos");
            // The real uninstall, next to the program (the same as Settings > Apps > Installed apps).
            CreateShortcut(UninstallShortcutPath, "--uninstall --ask", "Removes WallAndLock from this PC");
            RegisterUninstall(version);
            bool replacing = OldProgram.Installed;   // Wallflow, the old name: its settings carry over
            if (replacing && !File.Exists(Program.Cfg) && File.Exists(OldProgram.Settings)) File.Copy(OldProgram.Settings, Program.Cfg);
            if (!File.Exists(Program.Cfg)) new Config().Save(Program.Cfg);
            // Standard users may change (not delete) this one file; the rest of the folder stays read-only.
            FileSecurity sec = File.GetAccessControl(Program.Cfg);
            sec.SetAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
                FileSystemRights.Read | FileSystemRights.Write, AccessControlType.Allow));
            File.SetAccessControl(Program.Cfg, sec);
            File.WriteAllText(MarkerFile, version);
            if (replacing && OldProgram.LockViewOn)
            {
                // Wallflow did not note the screen-off time it found, so Windows' usual minute is what gets put back later.
                if (!File.Exists(ScreenOffFile)) File.WriteAllText(ScreenOffFile, "60|60");
                LockTask(true);
            }
            else if (File.Exists(LockMarker)) LockTask(true);   // the task as this version needs it
            if (replacing) { OldProgram.Remove(); L("postinstall: replaced Wallflow"); }
            L("postinstall: done");
            return 0;
        }
        catch (Exception ex) { L("postinstall: error " + ex.Message); return 1; }
    }

    // True when the task that starts the viewer is really there. Only a clear "not found" counts as missing,
    // so a refused look never causes a needless permission prompt. A missing task is put back on Save & Apply.
    public static bool TaskExists()
    {
        try
        {
            Type t = Type.GetTypeFromProgID("Schedule.Service");
            object svc = Activator.CreateInstance(t);
            t.InvokeMember("Connect", BindingFlags.InvokeMethod, null, svc, new object[] { Type.Missing, Type.Missing, Type.Missing, Type.Missing });
            object folder = t.InvokeMember("GetFolder", BindingFlags.InvokeMethod, null, svc, new object[] { "\\" });
            folder.GetType().InvokeMember("GetTask", BindingFlags.InvokeMethod, null, folder, new object[] { TaskName });
            return true;
        }
        catch (Exception ex)
        {
            Exception e = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
            if (e is FileNotFoundException || (uint)e.HResult == 0x80070002) return false;
            return true;
        }
    }

    // Turns "show pictures on the other screens while locked" on or off: the SYSTEM task that starts
    // the viewer when the PC locks, and the screen-off time while locked.
    public static int LockTask(bool on)
    {
        try
        {
            if (!IsAdmin()) return 5;
            string output;
            if (on)
            {
                string xml = Path.Combine(InstallDir, "task.xml");   // where only administrators can write
                File.WriteAllText(xml, TaskXml(), Encoding.Unicode);
                int rc = Program.RunWindows("schtasks.exe", "/Create /TN " + TaskName + " /XML \"" + xml + "\" /F", out output);
                L("locktask: create rc " + rc + ": " + output.Trim());
                try { File.Delete(xml); } catch { }
                if (rc != 0) return 3;
                KeepScreensOnWhenLocked(true);
                // Only a note that the task is on; the task itself is what matters, so a failed write is not an error.
                try { File.WriteAllText(LockMarker, "1"); } catch (Exception ex) { L("locktask: could not write the note: " + ex.Message); }
            }
            else
            {
                Program.RunWindows("schtasks.exe", "/Delete /TN " + TaskName + " /F", out output);
                KeepScreensOnWhenLocked(false);
                try { File.Delete(LockMarker); } catch { }
                L("locktask: removed");
            }
            return 0;
        }
        catch (Exception ex) { L("locktask: error " + ex.Message); return 1; }
    }

    static void CreateShortcut(string path, string args, string description)
    {
        try
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
            Type lt = lnk.GetType();
            lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { InstalledExe });
            if (args.Length > 0) lt.InvokeMember("Arguments", BindingFlags.SetProperty, null, lnk, new object[] { args });
            lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { InstallDir });
            lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { InstalledExe + ",0" });
            lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { description });
            lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
        }
        catch (Exception ex) { L("install: shortcut error " + ex.Message); }
    }

    static void RegisterUninstall(string version)
    {
        try
        {
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "WallAndLock");
                k.SetValue("DisplayVersion", version);
                k.SetValue("Publisher", "ProNet");
                k.SetValue("DisplayIcon", InstalledExe + ",0");
                k.SetValue("InstallLocation", InstallDir);
                k.SetValue("UninstallString", "\"" + InstalledExe + "\" --uninstall");
                k.SetValue("QuietUninstallString", "\"" + InstalledExe + "\" --uninstall --quiet");
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("EstimatedSize", (int)Math.Max(1, new FileInfo(InstalledExe).Length / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }
        catch (Exception ex) { L("install: registry error " + ex.Message); }
    }

    // Removes everything that Install put on the PC. Used by Settings > Apps > Installed apps and by the
    // "Uninstall WallAndLock" shortcut in the install folder. Your pictures are not touched.
    public static int Uninstall(bool quiet, int keepPid)
    {
        string output, installed = InstallDir;   // read before the Installed apps entry (which names the folder) is gone
        foreach (string tn in new[] { TaskName, BackgroundTask.TaskName })
            Program.RunWindows("schtasks.exe", "/Delete /TN " + tn + " /F", out output);
        Program.StopOthers(keepPid);   // stops the background copy, which also ends the folder protection
        KeepScreensOnWhenLocked(false);
        try { File.Delete(ShortcutPath); } catch { }
        try { Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, false); } catch { }
        try
        {
            // The program folder holds this running exe, so it is deleted a moment after this exits.
            string dir = installed.Replace("'", "''");
            string ps = "for($i=0;$i -lt 60;$i++){Start-Sleep -Seconds 1;" +
                        "Remove-Item -LiteralPath '" + dir + "' -Recurse -Force -ErrorAction SilentlyContinue;" +
                        "if(-not(Test-Path -LiteralPath '" + dir + "')){break}}";
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"" + ps + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            Process.Start(psi);
        }
        catch { }
        if (!quiet)
            MessageBox.Show("WallAndLock is removed.\n\nYour current lock screen and desktop pictures stay until you change them in Settings.",
                "WallAndLock", MessageBoxButtons.OK, MessageBoxIcon.Information);
        return 0;
    }
    static string TaskXml()
    {
        return
"<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
"<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
"<RegistrationInfo><Author>ProNet</Author><Description>WallAndLock: shows the lock screen picture on the other screens while the PC is locked</Description></RegistrationInfo>" +
"<Triggers><SessionStateChangeTrigger><Enabled>true</Enabled><StateChange>SessionLock</StateChange></SessionStateChangeTrigger></Triggers>" +
"<Principals><Principal id=\"Author\"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
"<Settings><MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>" +
"<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
"<IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>" +
"<Enabled>true</Enabled><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>" +
"<Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(InstalledExe) + "</Command>" +
"<Arguments>--lockhost</Arguments></Exec></Actions>" +
"</Task>";
    }

    // Windows turns the screens off 1 minute after locking. While this is on, the normal "turn off my screen after" time
    // is used instead, so the pictures stay visible as long as usual. What was set before is noted and put back.
    static string ScreenOffFile { get { return Path.Combine(InstallDir, "screen-off-before.txt"); } }

    static void KeepScreensOnWhenLocked(bool on)
    {
        try
        {
            uint ac, dc;
            if (on)
            {
                if (!File.Exists(ScreenOffFile) && ReadPower("VIDEOCONLOCK", out ac, out dc)) File.WriteAllText(ScreenOffFile, ac + "|" + dc);
                if (!ReadPower("VIDEOIDLE", out ac, out dc)) return;
            }
            else
            {
                if (!File.Exists(ScreenOffFile)) return;   // never changed
                string[] was = File.ReadAllText(ScreenOffFile).Split('|');
                ac = dc = 60;
                if (was.Length == 2 && (!uint.TryParse(was[0], out ac) || !uint.TryParse(was[1], out dc))) ac = dc = 60;
                File.Delete(ScreenOffFile);
            }
            string output;
            Program.RunWindows("powercfg.exe", "/setacvalueindex SCHEME_CURRENT SUB_VIDEO VIDEOCONLOCK " + ac, out output);
            Program.RunWindows("powercfg.exe", "/setdcvalueindex SCHEME_CURRENT SUB_VIDEO VIDEOCONLOCK " + dc, out output);
            Program.RunWindows("powercfg.exe", "/setactive SCHEME_CURRENT", out output);
        }
        catch { }
    }

    // A screen time in seconds, plugged in and on battery: the last two numbers powercfg shows, in any language.
    public static bool ReadPower(string setting, out uint ac, out uint dc)
    {
        ac = dc = 0;
        string output;
        Program.RunWindows("powercfg.exe", "/qh SCHEME_CURRENT SUB_VIDEO " + setting, out output);
        var hex = System.Text.RegularExpressions.Regex.Matches(output, "0x[0-9a-fA-F]{8}");
        if (hex.Count < 2) return false;
        ac = Convert.ToUInt32(hex[hex.Count - 2].Value, 16);
        dc = Convert.ToUInt32(hex[hex.Count - 1].Value, 16);
        return true;
    }
}
