// WallAndLock - keeps the lock screen viewer out of reach of other programs.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

// The viewer runs with "UI access" so its windows are drawn above the lock screen. Ordinary programs of the same user
// must not be able to take it over and use that right:
//  - it runs one level higher (High instead of Medium), so Windows stops ordinary programs from opening it,
//    sending it input or hooking into it;
//  - it starts with a short, known list of settings (environment), so nothing the user's programs put there
//    (for example a .NET profiler) is loaded into it.
static partial class LockView
{
    const int TokenIntegrityLevel = 25;
    const uint SE_GROUP_INTEGRITY = 0x20;

    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(IntPtr tok, int cls, IntPtr info, int len);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ConvertStringSidToSid(string sid, out IntPtr psid);
    [DllImport("advapi32.dll")] static extern int GetLengthSid(IntPtr sid);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

    // Puts the token at the High level (S-1-16-12288).
    static bool SetHighLevel(IntPtr tok)
    {
        IntPtr sid;
        if (!ConvertStringSidToSid("S-1-16-12288", out sid)) return false;
        int head = IntPtr.Size * 2;                       // TOKEN_MANDATORY_LABEL: pointer to the SID + attributes (padded)
        int len = head + GetLengthSid(sid);
        IntPtr buf = Marshal.AllocHGlobal(len);
        try
        {
            Marshal.WriteIntPtr(buf, sid);
            Marshal.WriteInt32(buf, IntPtr.Size, (int)SE_GROUP_INTEGRITY);
            return SetTokenInformation(tok, TokenIntegrityLevel, buf, len);
        }
        finally { Marshal.FreeHGlobal(buf); LocalFree(sid); }
    }

    // The only settings the viewer gets from the user's environment, all about the user; everything else is left out.
    static readonly string[] UserVariables = { "USERPROFILE", "USERNAME", "USERDOMAIN", "HOMEDRIVE", "HOMEPATH", "APPDATA",
        "LOCALAPPDATA", "TEMP", "TMP", "OneDrive", "OneDriveConsumer", "OneDriveCommercial" };

    // Settings about the PC. A user setting could point them elsewhere, so they come from the SYSTEM host's own
    // environment; SystemRoot, windir, ComSpec and PATH are set from where Windows really is.
    static readonly string[] ComputerVariables = { "SystemDrive", "ProgramData", "ProgramFiles", "ProgramFiles(x86)",
        "ProgramW6432", "CommonProgramFiles", "CommonProgramFiles(x86)", "CommonProgramW6432", "ALLUSERSPROFILE", "PUBLIC",
        "COMPUTERNAME", "NUMBER_OF_PROCESSORS", "PROCESSOR_ARCHITECTURE", "OS" };

    // Builds a new environment block (Unicode): the user's variables from the user's block, the computer's from this
    // process (the SYSTEM host) and a PATH of Windows' own folders. Free it with Marshal.FreeHGlobal.
    static IntPtr TrimmedEnvironment(IntPtr userEnv)
    {
        var keep = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string n in UserVariables) keep[n] = null;
        var sb = new StringBuilder();
        string root = Environment.GetFolderPath(Environment.SpecialFolder.Windows);   // from Windows itself, not the environment
        if (userEnv != IntPtr.Zero)
            for (IntPtr p = userEnv; ; )
            {
                string entry = Marshal.PtrToStringUni(p);
                if (string.IsNullOrEmpty(entry)) break;
                int eq = entry.IndexOf('=', 1);
                string name = eq > 0 ? entry.Substring(0, eq) : "";
                if (eq > 0 && keep.ContainsKey(name)) sb.Append(entry).Append('\0');
                p = new IntPtr(p.ToInt64() + (entry.Length + 1) * 2);
            }
        foreach (string n in ComputerVariables)
        {
            string value = Environment.GetEnvironmentVariable(n);
            if (!string.IsNullOrEmpty(value)) sb.Append(n).Append('=').Append(value).Append('\0');
        }
        sb.Append("SystemRoot=").Append(root).Append('\0').Append("windir=").Append(root).Append('\0');
        sb.Append("ComSpec=").Append(root).Append("\\System32\\cmd.exe").Append('\0');
        sb.Append("PATH=").Append(root).Append("\\System32;").Append(root).Append('\0');
        sb.Append('\0');
        return Marshal.StringToHGlobalUni(sb.ToString());
    }
}
