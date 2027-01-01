// WallAndLock - finds out which screens are switched off.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

// A screen that is switched off gets no new pictures or videos. The screen itself is asked (DDC/CI, the way its own menu can
// be reached from the PC); Windows tells when it has turned all screens off. A screen that gives no answer, like that of most
// laptops, counts as on. A screen goes by its id in the settings or by Windows' name for it (\\.\DISPLAY1).
static class ScreenPower
{
    const int AskEvery = 15000;             // each question takes a screen about 70 ms
    const byte PowerMode = 0xD6;            // the DDC/CI number of "power": 1 = on, 2 and 3 = sleeping, 4 and 5 = off
    const uint Sleeping = 2, OffByButton = 5;

    static readonly object asking = new object();
    static volatile HashSet<string> off = new HashSet<string>();
    static volatile bool allOff;            // turned off by Windows
    static bool listening, watching;

    // As it was when last asked.
    public static bool IsOff(string screen) { return allOff || off.Contains(screen ?? ""); }

    public static bool AllOff(List<Desktop.Mon> screens) { return screens.TrueForAll(m => IsOff(m.Id)); }

    // Asks every screen now. Not for a thread that has windows: a screen may be slow to answer.
    public static void Ask()
    {
        lock (asking)
        {
            if (!listening) { listening = true; Listen(); }
            if (allOff) return;
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr monitor, IntPtr dc, IntPtr place, IntPtr data)
                {
                    if (SaysOff(monitor)) found.UnionWith(Names(monitor));
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            off = found;
        }
    }

    // Keeps asking on a thread of its own, for the parts that show windows.
    public static void Watch()
    {
        if (watching) return;
        watching = true;
        var t = new Thread(delegate() { while (true) { Ask(); Thread.Sleep(AskEvery); } });
        t.IsBackground = true;
        t.Start();
    }

    // Two screens that show the same count as off only when both are.
    static bool SaysOff(IntPtr monitor)
    {
        uint n;
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out n) || n == 0) return false;
        var real = new PhysicalMonitor[n];
        if (!GetPhysicalMonitorsFromHMONITOR(monitor, n, real)) return false;
        try
        {
            return Array.TrueForAll(real, delegate(PhysicalMonitor p)
            {
                uint type, now, max;
                return GetVCPFeatureAndVCPFeatureReply(p.Handle, PowerMode, out type, out now, out max) && now >= Sleeping && now <= OffByButton;
            });
        }
        finally { DestroyPhysicalMonitors(n, real); }
    }

    static List<string> Names(IntPtr monitor)
    {
        var l = new List<string>();
        var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
        if (!GetMonitorInfo(monitor, ref info)) return l;
        l.Add(info.Device);
        for (uint i = 0; ; i++)
        {
            var d = new DisplayDevice { Size = Marshal.SizeOf(typeof(DisplayDevice)) };
            if (!EnumDisplayDevices(info.Device, i, ref d, 1)) return l;   // 1 = the id that the settings use too
            l.Add(d.Id);
        }
    }

    // ---------- Windows turned the screens off or on ----------

    static readonly PowerNotice onNotice = delegate(IntPtr context, uint type, IntPtr setting)
    {
        if (type == 0x8013 && setting != IntPtr.Zero) allOff = Marshal.ReadInt32(setting, 20) == 0;   // 0 = off, 1 = on, 2 = dimmed
        return 0;
    };

    static void Listen()
    {
        try
        {
            var display = new Guid("2B84C20E-AD23-4DDF-93DB-05FFBD7EFCA5");   // the screens of this session
            var to = new PowerReceiver { Notice = onNotice };
            IntPtr handle;
            PowerSettingRegisterNotification(ref display, 2, ref to, out handle);   // 2 = call a function
        }
        catch { }
    }

    delegate bool MonitorFound(IntPtr monitor, IntPtr dc, IntPtr place, IntPtr data);
    delegate uint PowerNotice(IntPtr context, uint type, IntPtr setting);

    [StructLayout(LayoutKind.Sequential)] struct PowerReceiver { public PowerNotice Notice; public IntPtr Context; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    struct PhysicalMonitor { public IntPtr Handle; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo
    {
        public int Size, Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom, Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorFound found, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplayDevicesW")]
    static extern bool EnumDisplayDevices(string device, uint no, ref DisplayDevice found, uint flags);
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint n);
    [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint n, [Out] PhysicalMonitor[] real);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint n, PhysicalMonitor[] real);
    [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr real, byte code, out uint type, out uint now, out uint max);
    [DllImport("powrprof.dll")] static extern uint PowerSettingRegisterNotification(ref Guid setting, uint flags, ref PowerReceiver to, out IntPtr handle);
}
