// WallAndLock - "Close WallAndLock" in the menu by the clock also closes the open window, which is a program of its own.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;

static class CloseWindow
{
    // A message only WallAndLock's own window knows; every other program ignores it.
    public static readonly int Message = (int)RegisterWindowMessage("WallAndLock.CloseWindow");
    static readonly IntPtr EveryWindow = new IntPtr(0xFFFF);

    public static void Send() { PostMessage(EveryWindow, Message, IntPtr.Zero, IntPtr.Zero); }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);
}
