// WallAndLock - starts a program with the normal rights of the signed-in user.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Setup and the uninstaller run as administrator (possibly a different account). What belongs to the signed-in user is
// done by a program of its own, started with the rights of that user's desktop (Explorer).
static class SignedInUser
{
    const int NotStarted = -1;

    // False when nobody is signed in or it could not be started.
    public static bool Start(string exe, string args) { return Run(exe, args, 0) != NotStarted; }

    // Waits up to this many milliseconds. The exit code (259 = still running), or NotStarted.
    public static int Run(string exe, string args, uint wait)
    {
        IntPtr proc = IntPtr.Zero, tok = IntPtr.Zero, dup = IntPtr.Zero;
        try
        {
            IntPtr shell = GetShellWindow();
            uint pid;
            if (shell == IntPtr.Zero || GetWindowThreadProcessId(shell, out pid) == 0) return NotStarted;
            proc = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, pid);
            if (proc == IntPtr.Zero || !OpenProcessToken(proc, 0x0002 /* DUPLICATE */, out tok)) return NotStarted;
            // TOKEN_QUERY | ASSIGN_PRIMARY | DUPLICATE | ADJUST_DEFAULT | ADJUST_SESSIONID
            if (!DuplicateTokenEx(tok, 0x0008 | 0x0001 | 0x0002 | 0x0080 | 0x0100, IntPtr.Zero, 2, 1, out dup)) return NotStarted;
            var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(si);
            PROCESS_INFORMATION pi;
            var cmd = new StringBuilder("\"" + exe + "\" " + args);
            if (!CreateProcessWithTokenW(dup, 0, exe, cmd, 0, IntPtr.Zero, Path.GetDirectoryName(exe), ref si, out pi)) return NotStarted;
            uint code;
            WaitForSingleObject(pi.hProcess, wait);
            if (!GetExitCodeProcess(pi.hProcess, out code)) code = 259;
            CloseHandle(pi.hProcess); CloseHandle(pi.hThread);
            return code == unchecked((uint)NotStarted) ? 1 : (int)code;
        }
        catch { return NotStarted; }
        finally
        {
            if (dup != IntPtr.Zero) CloseHandle(dup);
            if (tok != IntPtr.Zero) CloseHandle(tok);
            if (proc != IntPtr.Zero) CloseHandle(proc);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO
    {
        public int cb; public string lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint milliseconds);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process, out uint code);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool DuplicateTokenEx(IntPtr token, uint access, IntPtr sa, int impersonationLevel, int tokenType, out IntPtr newToken);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcessWithTokenW(IntPtr token, int logonFlags, string app, StringBuilder cmd, int flags, IntPtr env,
        string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
}
