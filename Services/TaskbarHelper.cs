using System.Runtime.InteropServices;
using System.Text;

namespace TaskbarMediaWidget.Services;

public record TaskbarBounds(
    double LeftDip,
    double TopDip,
    double WidthDip,
    double HeightDip,
    bool IsVertical,
    double? TrayTopDip,
    bool IsCoveredByFullscreen);

public static class TaskbarHelper
{
    private const int GWL_EXSTYLE = -20;
    private const int GWLP_HWNDPARENT = -8;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_APPWINDOW = 0x00040000;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_NOOWNERZORDER = 0x0200;
    private const uint SWP_NOSENDCHANGING = 0x0400;
    private const uint GW_HWNDPREV = 3;

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string? lpszWindow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    private static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong) =>
        IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    public static IntPtr GetTaskbarHandle() => FindWindow("Shell_TrayWnd", null);

    public static void ApplyNoActivateStyle(IntPtr hwnd)
    {
        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, (exStyle | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW);
    }

    public static void SetOwnerToTaskbar(IntPtr hwnd)
    {
        IntPtr taskbarHwnd = GetTaskbarHandle();
        if (taskbarHwnd != IntPtr.Zero)
        {
            SetWindowLongPtr(hwnd, GWLP_HWNDPARENT, taskbarHwnd);
        }
    }

    public static void EnsureTopMostNoActivate(IntPtr hwnd)
    {
        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_NOSENDCHANGING);
    }

    public static bool IsTaskbarAboveWindow(IntPtr hwnd)
    {
        IntPtr taskbarHwnd = FindWindow("Shell_TrayWnd", null);
        if (taskbarHwnd == IntPtr.Zero) return false;

        IntPtr prev = GetWindow(hwnd, GW_HWNDPREV);
        while (prev != IntPtr.Zero)
        {
            if (prev == taskbarHwnd)
                return true;
            prev = GetWindow(prev, GW_HWNDPREV);
        }

        return false;
    }

    public static TaskbarBounds? GetTaskbarBounds()
    {
        IntPtr taskbarHwnd = FindWindow("Shell_TrayWnd", null);
        if (taskbarHwnd == IntPtr.Zero || !IsWindowVisible(taskbarHwnd))
            return null;

        if (!GetWindowRect(taskbarHwnd, out RECT rect))
            return null;

        uint dpi = GetDpiForWindow(taskbarHwnd);
        if (dpi == 0) dpi = 96;
        double scale = 96.0 / dpi;

        double left = rect.Left * scale;
        double top = rect.Top * scale;
        double width = (rect.Right - rect.Left) * scale;
        double height = (rect.Bottom - rect.Top) * scale;
        bool isVertical = height > width;

        double? trayTopDip = null;
        IntPtr trayHwnd = FindWindowEx(taskbarHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
        if (trayHwnd != IntPtr.Zero && IsWindowVisible(trayHwnd) && GetWindowRect(trayHwnd, out RECT trayRect))
        {
            double candidate = trayRect.Top * scale;
            if (candidate > top && candidate < (top + height))
            {
                trayTopDip = candidate;
            }
        }

        bool isFullscreen = IsMonitorCoveredByFullscreen(taskbarHwnd);

        return new TaskbarBounds(left, top, width, height, isVertical, trayTopDip, isFullscreen);
    }

    private static bool IsMonitorCoveredByFullscreen(IntPtr taskbarHwnd)
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == taskbarHwnd || !IsWindowVisible(fg))
            return false;

        var className = new StringBuilder(64);
        GetClassName(fg, className, className.Capacity);
        string cls = className.ToString();
        if (cls is "Progman"
            or "WorkerW"
            or "Shell_TrayWnd"
            or "Shell_SecondaryTrayWnd"
            or "XamlExplorerHostIslandWindow"
            or "MultitaskingViewFrame"
            or "ForegroundStaging"
            or "Windows.UI.Core.CoreWindow"
            or "ApplicationManager_DesktopShellWindow")
            return false;

        IntPtr taskbarMon = MonitorFromWindow(taskbarHwnd, MONITOR_DEFAULTTONEAREST);
        IntPtr fgMon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
        if (taskbarMon != fgMon)
            return false;

        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(taskbarMon, ref mi))
            return false;

        if (!GetWindowRect(fg, out RECT fgRect))
            return false;

        return fgRect.Left <= mi.rcMonitor.Left &&
               fgRect.Top <= mi.rcMonitor.Top &&
               fgRect.Right >= mi.rcMonitor.Right &&
               fgRect.Bottom >= mi.rcMonitor.Bottom;
    }
}
