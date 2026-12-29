using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace osshot;

/// <summary>A monitor in physical pixels.</summary>
public sealed record MonitorArea(Rect Bounds, Rect WorkArea, double Scale);

public static class Native
{
    const int DWMWA_TRANSITIONS_FORCEDISABLED = 3, DWMWA_CLOAK = 13, DWMWA_DARK = 20, DWMWA_CORNER = 33, DWMWA_BACKDROP = 38;

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
    delegate bool MonitorEnumProc(IntPtr h, IntPtr dc, IntPtr r, IntPtr data);

    [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFO info);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr h, int type, out uint x, out uint y);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

    static void Dwm(Window w, int attr, int value) =>
        DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, attr, ref value, sizeof(int));

    /// <summary>Hides a window from the compositor until its first frame is ready, so it never flashes blank.</summary>
    public static void CloakUntilRendered(Window w)
    {
        Dwm(w, DWMWA_TRANSITIONS_FORCEDISABLED, 1);
        Dwm(w, DWMWA_CLOAK, 1);
        w.ContentRendered += (_, _) => Dwm(w, DWMWA_CLOAK, 0);
    }

    public static void DarkRounded(Window w, bool acrylic)
    {
        Dwm(w, DWMWA_DARK, 1);
        Dwm(w, DWMWA_CORNER, 2);
        if (!acrylic) return;
        HwndSource.FromHwnd(new WindowInteropHelper(w).Handle)!.CompositionTarget.BackgroundColor = System.Windows.Media.Colors.Transparent;
        Dwm(w, DWMWA_BACKDROP, 3);
    }

    /// <summary>Moves (and optionally sizes) a window in physical pixels without activating it.</summary>
    public static void Place(Window w, Rect r, bool resize = true) =>
        SetWindowPos(new WindowInteropHelper(w).Handle, IntPtr.Zero, (int)r.X, (int)r.Y, (int)r.Width, (int)r.Height,
            0x0004u | 0x0010u | (resize ? 0u : 0x0001u));

    public static void ToolWindow(Window w, bool noActivate)
    {
        var h = new WindowInteropHelper(w).Handle;
        long ex = GetWindowLongPtr(h, -20) | 0x80 | (noActivate ? 0x08000000 : 0);
        SetWindowLongPtr(h, -20, (IntPtr)ex);
    }

    public static List<MonitorArea> Monitors()
    {
        var list = new List<MonitorArea>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
        {
            var mi = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(h, ref mi)) return true;
            double scale = GetDpiForMonitor(h, 0, out var x, out _) == 0 ? x / 96.0 : 1;
            list.Add(new MonitorArea(ToRect(mi.Monitor), ToRect(mi.Work), scale));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    static Rect ToRect(RECT r) => new(r.L, r.T, r.R - r.L, r.B - r.T);

    public static Point Cursor() { GetCursorPos(out var p); return new Point(p.X, p.Y); }

    public static MonitorArea MonitorAt(Point p, IReadOnlyList<MonitorArea>? monitors = null)
    {
        monitors ??= Monitors();
        return monitors.MinBy(m =>
        {
            double dx = Math.Max(0, Math.Max(m.Bounds.Left - p.X, p.X - (m.Bounds.Right - 1)));
            double dy = Math.Max(0, Math.Max(m.Bounds.Top - p.Y, p.Y - (m.Bounds.Bottom - 1)));
            return dx * dx + dy * dy;
        })!;
    }
}
