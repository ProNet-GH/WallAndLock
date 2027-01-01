// WallAndLock - starts the lock screen viewer as the signed-in user when the PC locks.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

static partial class LockView
{
    // ---------- host: runs as SYSTEM when the PC locks ----------

    public static int Host()
    {
        uint session = WTSGetActiveConsoleSessionId();
        L("host: started, console session " + session);
        if (session == 0xFFFFFFFF) return 1;
        IntPtr tok, dup = IntPtr.Zero;
        if (!OpenProcessToken(GetCurrentProcess(), 0xF01FF, out tok)) { L("host: OpenProcessToken failed " + Marshal.GetLastWin32Error()); return 2; }
        try
        {
            EnablePrivilege(tok, "SeTcbPrivilege");
            EnablePrivilege(tok, "SeAssignPrimaryTokenPrivilege");
            EnablePrivilege(tok, "SeIncreaseQuotaPrivilege");
            // The lock screen is drawn on the user's normal desktop, above ordinary windows. Only windows of a
            // process with "UI access" (like Magnifier) are drawn above it, so the viewer runs as the
            // signed-in user with UI access turned on, protected from the user's other programs.
            IntPtr userTok;
            if (!WTSQueryUserToken(session, out userTok)) { L("host: WTSQueryUserToken failed " + Marshal.GetLastWin32Error()); return 3; }
            try
            {
                if (!DuplicateTokenEx(userTok, 0x02000000, IntPtr.Zero, 2, 1, out dup)) { L("host: DuplicateTokenEx failed " + Marshal.GetLastWin32Error()); return 3; }
            }
            finally { CloseHandle(userTok); }
            uint one = 1;
            if (!SetTokenInformation(dup, 26, ref one, 4)) { L("host: set UI access failed " + Marshal.GetLastWin32Error()); return 4; }   // 26 = TokenUIAccess
            // One level higher than the user's other programs, so none of them can take the viewer over (see LockView.Protect.cs).
            if (!SetHighLevel(dup)) { L("host: set level failed " + Marshal.GetLastWin32Error()); return 4; }
            string exe = Application.ExecutablePath;
            var si = new STARTUPINFO();
            si.cb = Marshal.SizeOf(si);
            si.lpDesktop = @"winsta0\default";                             // where the lock screen is drawn
            IntPtr userEnv, env;
            if (!CreateEnvironmentBlock(out userEnv, dup, false)) userEnv = IntPtr.Zero;
            env = TrimmedEnvironment(userEnv);
            if (userEnv != IntPtr.Zero) DestroyEnvironmentBlock(userEnv);
            PROCESS_INFORMATION pi;
            const uint UNICODE_ENV = 0x400, BREAKAWAY = 0x01000000;
            bool ok = CreateProcessAsUser(dup, exe, new StringBuilder("\"" + exe + "\" --lockview"),
                IntPtr.Zero, IntPtr.Zero, false, UNICODE_ENV | BREAKAWAY, env, Path.GetDirectoryName(exe), ref si, out pi);
            if (!ok)
            {
                L("host: start with breakaway failed " + Marshal.GetLastWin32Error() + ", retrying");
                ok = CreateProcessAsUser(dup, exe, new StringBuilder("\"" + exe + "\" --lockview"),
                    IntPtr.Zero, IntPtr.Zero, false, UNICODE_ENV, env, Path.GetDirectoryName(exe), ref si, out pi);
            }
            int err = Marshal.GetLastWin32Error();
            Marshal.FreeHGlobal(env);
            if (!ok) { L("host: CreateProcessAsUser failed " + err); return 5; }
            L("host: viewer started, pid " + pi.dwProcessId);
            CloseHandle(pi.hThread);
            CloseHandle(pi.hProcess);
            return 0;
        }
        finally
        {
            if (dup != IntPtr.Zero) CloseHandle(dup);
            CloseHandle(tok);
        }
    }

    static void EnablePrivilege(IntPtr tok, string name)
    {
        var tp = new TOKEN_PRIVILEGES();
        tp.Count = 1; tp.Attr = 2;   // SE_PRIVILEGE_ENABLED
        if (LookupPrivilegeValue(null, name, out tp.Luid))
            AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
    }
}
