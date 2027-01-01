// WallAndLock - the program's own files in the install folder. Only these are ever deleted there.
// SPDX-License-Identifier: GPL-3.0-only

static class ProgramFolder
{
    public const string Exe = "WallAndLock.exe";
    // The running program can't be deleted, only renamed. The name is one a new installation never uses.
    public const string RemovedExe = "WallAndLock.exe.removed";
    // Everything else.
    public static readonly string[] OtherFiles = { "WallAndLock.exe.old", "WallAndLock.exe.new", "Uninstall WallAndLock.lnk", "installed.txt", "lockview-on.txt",
                                                   "screen-off-before.txt", "lockview.log", "task.xml", "settings.json" };
}
