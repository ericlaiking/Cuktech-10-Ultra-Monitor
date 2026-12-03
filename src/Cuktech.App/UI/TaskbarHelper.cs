using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Cuktech.App.UI;

public readonly record struct TaskbarGeometry(
    Rectangle TaskbarRect,
    Rectangle TrayRect,
    int AvailableGapWidth,
    bool IsHorizontalBottom,
    bool IsAutoHidden
);

public static class TaskbarHelper
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRunName = "Cuktech10UltraMonitor";

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WS_EX_TOPMOST = 0x00000008;

    public const int WM_MOUSEACTIVATE = 0x0021;
    public const int MA_NOACTIVATE = 3;

    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;

    public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    public const int DWMWA_BORDER_COLOR = 34;
    public const int DWMWCP_ROUND = 2;

    public const byte AC_SRC_OVER = 0x00;
    public const byte AC_SRC_ALPHA = 0x01;
    public const int ULW_ALPHA = 0x02;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X, Y;
        public POINT(int x, int y) { X = x; Y = y; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SIZE
    {
        public int Width, Height;
        public SIZE(int w, int h) { Width = w; Height = h; }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    private enum QUERY_USER_NOTIFICATION_STATE
    {
        QUNS_NOT_PRESENT = 1,
        QUNS_BUSY = 2,
        QUNS_RUNNING_D3D_FULL_SCREEN = 3,
        QUNS_PRESENTATION_MODE = 4,
        QUNS_ACCEPTS_NOTIFICATIONS = 5,
        QUNS_QUIET_TIME = 6,
        QUNS_APP = 7
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern bool UpdateLayeredWindow(
        IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern IntPtr CreateCompatibleDC(IntPtr hDC);

    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern bool DeleteObject(IntPtr hObject);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE pquns);

    public static void ApplyWin11RoundedCorners(IntPtr hwnd, bool darkMode, Color? borderColor = null)
    {
        try
        {
            int pref = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            int dark = darkMode ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            if (borderColor.HasValue)
            {
                var c = borderColor.Value;
                int colorRef = c.R | (c.G << 8) | (c.B << 16); // COLORREF = 0x00BBGGRR
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref colorRef, sizeof(int));
            }
        }
        catch
        {
            // Ignore on older OS
        }
    }

    public static bool IsLightTaskbar()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("SystemUsesLightTheme") is int val)
                return val == 1;
        }
        catch
        {
        }
        return false; // Default to dark
    }

    public static bool IsLightAppsTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int val)
                return val == 1;
        }
        catch
        {
        }
        return IsLightTaskbar();
    }

    public static TaskbarGeometry GetTaskbarGeometry()
    {
        var screen = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        var screenBounds = screen.Bounds;

        IntPtr taskbarHwnd = FindWindow("Shell_TrayWnd", null);
        if (taskbarHwnd == IntPtr.Zero || !GetWindowRect(taskbarHwnd, out var tbRect))
        {
            int fallbackH = 48;
            var tb = new Rectangle(screenBounds.Left, screenBounds.Bottom - fallbackH, screenBounds.Width, fallbackH);
            var tr = new Rectangle(screenBounds.Right - 220, tb.Top, 220, fallbackH);
            return new TaskbarGeometry(tb, tr, 400, true, false);
        }

        var taskbarRect = tbRect.ToRectangle();
        bool isHorizontalBottom = taskbarRect.Width > taskbarRect.Height && taskbarRect.Bottom >= screenBounds.Bottom - 4;
        bool isAutoHidden = taskbarRect.Top >= screenBounds.Bottom - 4 || taskbarRect.Height <= 4;

        IntPtr trayHwnd = FindWindowEx(taskbarHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
        Rectangle trayRect = trayHwnd != IntPtr.Zero && GetWindowRect(trayHwnd, out var trR)
            ? trR.ToRectangle()
            : new Rectangle(taskbarRect.Right - 200, taskbarRect.Top, 200, taskbarRect.Height);

        // Estimate safe free space between Win11 centered taskbar icons and the TrayNotifyWnd.
        // Win11 centers taskbar icons around taskbar midpoint, usually occupying ~25-40% of width.
        int approxIconRightEdge = taskbarRect.Left + (int)(taskbarRect.Width * 0.62);
        int gap = Math.Max(220, trayRect.Left - approxIconRightEdge);

        return new TaskbarGeometry(taskbarRect, trayRect, gap, isHorizontalBottom, isAutoHidden);
    }

    public static bool IsFullscreenAppActive()
    {
        try
        {
            if (SHQueryUserNotificationState(out var state) == 0)
            {
                if (state is QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY
                    or QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
                    or QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE)
                {
                    return true;
                }
            }

            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == GetDesktopWindow() || fg == GetShellWindow())
                return false;

            IntPtr tb = FindWindow("Shell_TrayWnd", null);
            if (fg == tb) return false;

            if (GetWindowRect(fg, out var r))
            {
                var fgRect = r.ToRectangle();
                var primary = Screen.PrimaryScreen?.Bounds ?? Rectangle.Empty;
                if (!primary.IsEmpty &&
                    fgRect.Left <= primary.Left &&
                    fgRect.Top <= primary.Top &&
                    fgRect.Right >= primary.Right &&
                    fgRect.Bottom >= primary.Bottom)
                {
                    return true;
                }
            }
        }
        catch
        {
        }
        return false;
    }

    public static bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, false);
            return key?.GetValue(AppRunName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch
        {
            return false;
        }
    }

    public static void SetAutoStart(bool enable)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true)
                        ?? Registry.CurrentUser.CreateSubKey(RunRegistryPath);
        if (enable)
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath))
                key.SetValue(AppRunName, $"\"{exePath}\"");
        }
        else
        {
            key.DeleteValue(AppRunName, false);
        }
    }
}
