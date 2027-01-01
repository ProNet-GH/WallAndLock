// WallAndLock - the scheduled task that starts the background process at sign-in.
// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;

// Made by the signed-in user, for that user only, without administrator rights.
static class BackgroundTask
{
    public const string TaskName = "WallAndLock";

    // False when nothing has to happen in the background (only fixed pictures, not guarded, no night time).
    public static bool Needed(Config c)
    {
        return c.keep || c.mode == "rotate" || (c.night && !c.IsEmpty()) ||
               c.screens.Exists(s => s.mode == "rotate" && s.folders.Count > 0) ||
               (c.lockview && c.screens.Exists(s => s.LockUse(c) == "rotate"));
    }

    // Creates or removes the task, as the settings need it, and starts it. Returns an error text, or null.
    public static string Update(Config c)
    {
        string output;
        if (!Needed(c))
        {
            Program.RunWindows("schtasks.exe", "/Delete /TN " + TaskName + " /F", out output);
            return null;
        }
        string xml = Path.Combine(Program.Dir, "task.xml");
        File.WriteAllText(xml, Xml(), Encoding.Unicode);
        int rc = Program.RunWindows("schtasks.exe", "/Create /TN " + TaskName + " /XML \"" + xml + "\" /F", out output);
        File.Delete(xml);
        if (rc != 0) return output;
        Program.RunWindows("schtasks.exe", "/Run /TN " + TaskName, out output);
        return null;
    }

    static string Xml()
    {
        string user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        return
"<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
"<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
"<RegistrationInfo><Author>ProNet</Author><Description>WallAndLock: changes and keeps your lock screen and desktop pictures</Description></RegistrationInfo>" +
"<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + user + "</UserId><Delay>PT30S</Delay></LogonTrigger></Triggers>" +
"<Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>" +
"<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>" +
"<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
"<StartWhenAvailable>true</StartWhenAvailable>" +
"<IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>" +
"<Enabled>true</Enabled><ExecutionTimeLimit>PT0S</ExecutionTimeLimit>" +
"<RestartOnFailure><Interval>PT1M</Interval><Count>999</Count></RestartOnFailure></Settings>" +
"<Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(LockView.InstalledExe) + "</Command><Arguments>--watch</Arguments></Exec></Actions>" +
"</Task>";
    }
}
