using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Cuktech.Core.Layout;
using Microsoft.Win32;

namespace Cuktech.App.UI;

public readonly record struct WindowsTaskbarSettings(
    bool IsCentered,
    bool MultiMonitorTaskbarEnabled,
    int MultiMonitorAppMode // 0 = All taskbars show all apps, 1 = Main + where window is open, 2 = Where window is open only
);

public readonly record struct TaskbarGeometry(
    IntPtr Handle,
    string DeviceName,
    bool IsPrimary,
    Rectangle TaskbarRect,
    Rectangle TrayRect,
    int AvailableGapWidth,
    bool IsHorizontalBottom,
    bool IsAutoHidden,
    IReadOnlyList<HorizontalInterval> FreeSlots,
    bool HasExactUiaBounds
)
{
    public int MaxFreeSlotWidth
    {
        get
        {
            if (FreeSlots is null || FreeSlots.Count == 0) return AvailableGapWidth;
            int max = 0;
            foreach (var s in FreeSlots)
                if (s.Width > max) max = s.Width;
            return max;
        }
    }

    public bool HasSameLayoutAs(TaskbarGeometry other)
    {
        if (Handle != other.Handle ||
            !string.Equals(DeviceName, other.DeviceName, StringComparison.OrdinalIgnoreCase) ||
            IsPrimary != other.IsPrimary ||
            TaskbarRect != other.TaskbarRect ||
            TrayRect != other.TrayRect ||
            IsHorizontalBottom != other.IsHorizontalBottom ||
            IsAutoHidden != other.IsAutoHidden ||
            HasExactUiaBounds != other.HasExactUiaBounds)
        {
            return false;
        }

        var a = FreeSlots ?? [];
        var b = other.FreeSlots ?? [];
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }
}

public static class TaskbarHelper
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRunName = "Cuktech10UltraMonitor";

    public const int GWL_STYLE = -16;
    public const int GWL_EXSTYLE = -20;
    public const int WS_CHILD = 0x40000000;
    public const int WS_POPUP = unchecked((int)0x80000000);
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WS_EX_TOPMOST = 0x00000008;

    public const int WM_MOUSEACTIVATE = 0x0021;
    public const int MA_NOACTIVATE = 3;

    public static readonly IntPtr HWND_TOP = IntPtr.Zero;
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_FRAMECHANGED = 0x0020;
    public const uint SWP_SHOWWINDOW = 0x0040;

    private const uint GW_HWNDPREV = 3;

    public const int DWMWA_CLOAKED = 14;
    public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    public const int DWMWA_BORDER_COLOR = 34;
    public const int DWMWCP_ROUND = 2;

    public const byte AC_SRC_OVER = 0x00;
    public const byte AC_SRC_ALPHA = 0x01;
    public const int ULW_ALPHA = 0x02;

    private static readonly HashSet<string> ShellWindowClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "WorkerW",
        "Progman",
        "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "XamlExplorerHostIslandWindow",
        "MultitaskingViewFrame",
        "ForegroundStaging",
        "TaskListThumbnailWnd",
        "Shell_InputSwitchTopLevelWindow"
    };

    private static readonly HashSet<string> ShellProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer",
        "StartMenuExperienceHost",
        "SearchHost",
        "SearchApp",
        "ShellExperienceHost",
        "TextInputHost",
        "Widgets",
        "ApplicationFrameHost",
        "Cuktech10UltraMonitor"
    };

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

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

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

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr GetParent(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern bool UpdateLayeredWindow(
        IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern IntPtr CreateCompatibleDC(IntPtr hDC);

    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern bool DeleteObject(IntPtr hObject);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int attrValue, int attrSize);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE pquns);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string? pszSubAppName, string? pszSubIdList);

    public static void ApplyDarkExplorerTheme(IntPtr hwnd, bool darkMode)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            SetWindowTheme(hwnd, darkMode ? "DarkMode_Explorer" : "Explorer", null);
        }
        catch { }
    }

    public static WindowsTaskbarSettings GetWindowsTaskbarSettings()
    {
        bool centered = true;
        bool mmEnabled = true;
        int mmMode = 0;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
            if (key is not null)
            {
                if (key.GetValue("TaskbarAl") is int al)
                    centered = al != 0;
                if (key.GetValue("MMTaskbarEnabled") is int mme)
                    mmEnabled = mme != 0;
                if (key.GetValue("MMTaskbarMode") is int mmm)
                    mmMode = mmm;
            }
        }
        catch { }
        return new WindowsTaskbarSettings(centered, mmEnabled, mmMode);
    }

    public static void OpenWindowsTaskbarSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:taskbar") { UseShellExecute = true });
        }
        catch { }
    }

    public static IntPtr GetTaskbarHandle() => FindWindow("Shell_TrayWnd", null);

    public static IReadOnlyList<TaskbarGeometry> GetAllTaskbars()
    {
        var results = new List<TaskbarGeometry>(4);
        var clsBuf = new StringBuilder(64);

        EnumWindows((hwnd, _) =>
        {
            clsBuf.Clear();
            int len = GetClassName(hwnd, clsBuf, clsBuf.Capacity);
            if (len <= 0) return true;

            string cls = clsBuf.ToString();
            bool isPrimary = cls.Equals("Shell_TrayWnd", StringComparison.OrdinalIgnoreCase);
            bool isSecondary = !isPrimary && cls.Equals("Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase);
            if (!isPrimary && !isSecondary)
                return true;

            if (!GetWindowRect(hwnd, out var tbR))
                return true;

            var taskbarRect = tbR.ToRectangle();
            if (taskbarRect.Width <= 0 || taskbarRect.Height <= 0)
                return true;

            results.Add(BuildTaskbarGeometry(hwnd, isPrimary, taskbarRect));
            return true;
        }, IntPtr.Zero);

        // Sort primary first, then left-to-right for deterministic fallback ordering
        results.Sort((a, b) =>
        {
            int p = b.IsPrimary.CompareTo(a.IsPrimary);
            return p != 0 ? p : a.TaskbarRect.Left.CompareTo(b.TaskbarRect.Left);
        });

        // Kick off throttled multi-monitor background UIA refresh so secondary taskbars stay fresh too
        if (results.Count > 0)
        {
            var targets = new (IntPtr Handle, Rectangle Rect)[results.Count];
            for (int i = 0; i < results.Count; i++)
                targets[i] = (results[i].Handle, results[i].TaskbarRect);
            TaskbarUiaScanner.RefreshAllInBackground(targets);
        }

        return results;
    }

    private static TaskbarGeometry BuildTaskbarGeometry(IntPtr taskbarHwnd, bool isPrimary, Rectangle taskbarRect)
    {
        Screen screen;
        try
        {
            screen = Screen.FromHandle(taskbarHwnd);
        }
        catch
        {
            screen = Screen.FromPoint(new Point(
                taskbarRect.Left + taskbarRect.Width / 2,
                taskbarRect.Top + taskbarRect.Height / 2));
        }

        var screenBounds = screen.Bounds;
        bool isHorizontalBottom = taskbarRect.Width > taskbarRect.Height && taskbarRect.Bottom >= screenBounds.Bottom - 4;
        bool isAutoHidden = taskbarRect.Top >= screenBounds.Bottom - 4 || taskbarRect.Height <= 4;
        float scale = Math.Clamp(Math.Max(40, taskbarRect.Height) / 48.0f, 0.9f, 2.0f);

        Rectangle trayRect;
        if (isPrimary)
        {
            IntPtr trayHwnd = FindWindowEx(taskbarHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
            trayRect = trayHwnd != IntPtr.Zero && GetWindowRect(trayHwnd, out var trR)
                ? trR.ToRectangle()
                : new Rectangle(taskbarRect.Right - (int)Math.Round(200 * scale), taskbarRect.Top, (int)Math.Round(200 * scale), taskbarRect.Height);
        }
        else
        {
            // Secondary monitor taskbars on Windows 11 have no TrayNotifyWnd;
            // probe for a child clock window, or reserve the standard Win11 secondary clock width on the right edge.
            IntPtr clockHwnd = FindWindowEx(taskbarHwnd, IntPtr.Zero, "ClockButton", null);
            if (clockHwnd == IntPtr.Zero)
                clockHwnd = FindWindowEx(taskbarHwnd, IntPtr.Zero, "TrayClockWClass", null);

            if (clockHwnd != IntPtr.Zero && GetWindowRect(clockHwnd, out var clkR) && clkR.Right > clkR.Left)
            {
                trayRect = clkR.ToRectangle();
            }
            else
            {
                int clockReserve = (int)Math.Round(86 * scale);
                trayRect = new Rectangle(
                    Math.Max(taskbarRect.Left, taskbarRect.Right - clockReserve),
                    taskbarRect.Top,
                    Math.Min(clockReserve, taskbarRect.Width),
                    taskbarRect.Height);
            }
        }

        // Exact UI Automation occupied bounds (Start, Search, Widgets, App icons, System Tray)
        var (uiaOccupied, hasExact) = TaskbarUiaScanner.GetOccupiedIntervals(taskbarHwnd, taskbarRect);
        int safetyPad = (int)Math.Round(6 * scale);

        var occupied = new List<HorizontalInterval>(uiaOccupied.Count + 2);
        if (hasExact)
        {
            occupied.AddRange(uiaOccupied);
        }
        else
        {
            // Conservative fallback before first UIA scan completes so Start button is never overlapped
            var tbSettings = GetWindowsTaskbarSettings();
            if (!tbSettings.IsCentered)
            {
                int leftReserve = (int)Math.Round(240 * scale);
                occupied.Add(new HorizontalInterval(taskbarRect.Left, Math.Min(taskbarRect.Right, taskbarRect.Left + leftReserve)));
            }
            else
            {
                int centerHalf = (int)Math.Round(220 * scale);
                int mid = taskbarRect.Left + taskbarRect.Width / 2;
                occupied.Add(new HorizontalInterval(Math.Max(taskbarRect.Left, mid - centerHalf), Math.Min(taskbarRect.Right, mid + centerHalf)));
            }
        }

        // Always keep tray/clock reserved as an occupied floor
        if (trayRect.Width > 0)
            occupied.Add(new HorizontalInterval(trayRect.Left, taskbarRect.Right));

        var freeSlots = TaskbarIntervalSolver.ComputeFreeSlots(
            taskbarRect.Left,
            taskbarRect.Right,
            occupied,
            safetyPaddingPx: safetyPad,
            edgeInsetPx: (int)Math.Round(4 * scale));

        int maxGap = TaskbarIntervalSolver.GetWidestSlot(freeSlots).Width;

        return new TaskbarGeometry(
            taskbarHwnd,
            screen.DeviceName,
            isPrimary,
            taskbarRect,
            trayRect,
            maxGap,
            isHorizontalBottom,
            isAutoHidden,
            freeSlots,
            hasExact);
    }

    public static TaskbarGeometry? FindTaskbarForPoint(Point screenPoint)
    {
        var all = GetAllTaskbars();
        if (all.Count == 0)
            return null;

        var screen = Screen.FromPoint(screenPoint);
        foreach (var tb in all)
        {
            if (string.Equals(tb.DeviceName, screen.DeviceName, StringComparison.OrdinalIgnoreCase))
                return tb;
        }

        // Fallback: check if any taskbar's own screen bounds contain the point
        foreach (var tb in all)
        {
            if (tb.TaskbarRect.Contains(screenPoint))
                return tb;
        }

        return null;
    }

    /// <summary>
    /// Embeds <paramref name="overlayHwnd"/> as a native WS_CHILD | WS_EX_LAYERED child of Shell_TrayWnd.
    /// Because it lives inside Shell_TrayWnd:
    ///   1. Clicking Start / Search keeps it visible (moves with Shell_TrayWnd's exact Z-order band).
    ///   2. Expanding the bottom-right Tray Overflow (^) never flickers (overflow is a separate popup above Shell_TrayWnd).
    ///   3. Fullscreen apps naturally cover Shell_TrayWnd and its children with zero false positives.
    /// </summary>
    public static bool IsAttachedChildOf(IntPtr overlayHwnd, IntPtr taskbarHwnd)
    {
        if (overlayHwnd == IntPtr.Zero || taskbarHwnd == IntPtr.Zero)
            return false;
        return GetParent(overlayHwnd) == taskbarHwnd &&
               (GetWindowLong(overlayHwnd, GWL_STYLE) & WS_CHILD) != 0;
    }

    public static bool AttachAsTaskbarChild(IntPtr overlayHwnd, IntPtr taskbarHwnd)
    {
        if (overlayHwnd == IntPtr.Zero || taskbarHwnd == IntPtr.Zero)
            return false;

        int style = GetWindowLong(overlayHwnd, GWL_STYLE);
        style = (style & ~WS_POPUP) | WS_CHILD;
        SetWindowLong(overlayHwnd, GWL_STYLE, style);

        int exStyle = GetWindowLong(overlayHwnd, GWL_EXSTYLE);
        exStyle = (exStyle & ~WS_EX_TOPMOST) | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        SetWindowLong(overlayHwnd, GWL_EXSTYLE, exStyle);

        IntPtr prevParent = SetParent(overlayHwnd, taskbarHwnd);
        if (prevParent == IntPtr.Zero && Marshal.GetLastWin32Error() != 0)
            return false;

        SetWindowPos(
            overlayHwnd,
            HWND_TOP,
            0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_FRAMECHANGED | SWP_SHOWWINDOW);
        return true;
    }

    public static void DetachFromTaskbar(IntPtr overlayHwnd)
    {
        if (overlayHwnd == IntPtr.Zero) return;
        try { SetParent(overlayHwnd, IntPtr.Zero); } catch { }
    }

    /// <summary>
    /// Ensures our child overlay stays at the top of Shell_TrayWnd's internal child list
    /// (above DesktopWindowContentBridge) without ever touching top-level desktop Z-order.
    /// </summary>
    public static void EnsureTopChildOfTaskbar(IntPtr overlayHwnd)
    {
        if (overlayHwnd == IntPtr.Zero) return;
        // GW_HWNDPREV == 0 means overlayHwnd is already the #1 top child of its parent -> do nothing!
        if (GetWindow(overlayHwnd, GW_HWNDPREV) == IntPtr.Zero)
            return;

        SetWindowPos(
            overlayHwnd,
            HWND_TOP,
            0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public static Point ScreenToTaskbarClient(IntPtr taskbarHwnd, int screenX, int screenY)
    {
        var pt = new POINT(screenX, screenY);
        if (taskbarHwnd != IntPtr.Zero && ScreenToClient(taskbarHwnd, ref pt))
            return new Point(pt.X, pt.Y);
        return new Point(screenX, screenY);
    }

    /// <summary>
    /// Returns true if <paramref name="targetHwnd"/> is currently above <paramref name="belowHwnd"/> in Z-order.
    /// </summary>
    public static bool IsWindowAbove(IntPtr targetHwnd, IntPtr belowHwnd)
    {
        if (targetHwnd == IntPtr.Zero || belowHwnd == IntPtr.Zero)
            return true;

        // Walk upward (towards top of Z-order) starting from belowHwnd
        IntPtr cur = GetWindow(belowHwnd, GW_HWNDPREV);
        int guard = 0;
        while (cur != IntPtr.Zero && guard++ < 256)
        {
            if (cur == targetHwnd)
                return true;
            cur = GetWindow(cur, GW_HWNDPREV);
        }
        return false;
    }

    /// <summary>
    /// Ensures our taskbar overlay stays strictly above Shell_TrayWnd WITHOUT fighting
    /// Windows 11 Tray Overflow (^), Start Menu, Quick Settings, or Flyout popups.
    /// Does NOTHING when already above Shell_TrayWnd (zero Z-order flicker).
    /// </summary>
    public static void EnsureAboveTaskbarOnly(IntPtr overlayHwnd, IntPtr targetTaskbarHwnd = default)
    {
        if (overlayHwnd == IntPtr.Zero) return;

        IntPtr taskbarHwnd = targetTaskbarHwnd != IntPtr.Zero ? targetTaskbarHwnd : GetTaskbarHandle();
        if (taskbarHwnd == IntPtr.Zero) return;

        // Already above Shell_TrayWnd -> don't touch Z-order at all so tray overflow/menus never flicker!
        if (IsWindowAbove(overlayHwnd, taskbarHwnd))
            return;

        // Try placing immediately above Shell_TrayWnd (below whatever popup/overflow is above the taskbar)
        IntPtr aboveTaskbar = GetWindow(taskbarHwnd, GW_HWNDPREV);
        if (aboveTaskbar != IntPtr.Zero && aboveTaskbar != overlayHwnd)
        {
            SetWindowPos(
                overlayHwnd,
                aboveTaskbar,
                0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

            if (IsWindowAbove(overlayHwnd, taskbarHwnd))
                return;
        }

        // Fallback if Shell_TrayWnd is currently the topmost window in its band
        SetWindowPos(
            overlayHwnd,
            HWND_TOPMOST,
            0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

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
                int colorRef = c.R | (c.G << 8) | (c.B << 16);
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref colorRef, sizeof(int));
            }
        }
        catch
        {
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
        return false;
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

    public static TaskbarGeometry GetTaskbarGeometry(string? preferredDeviceName = null)
    {
        var all = GetAllTaskbars();
        if (all.Count > 0)
        {
            if (!string.IsNullOrWhiteSpace(preferredDeviceName))
            {
                foreach (var tb in all)
                {
                    if (string.Equals(tb.DeviceName, preferredDeviceName, StringComparison.OrdinalIgnoreCase))
                        return tb;
                }
            }

            foreach (var tb in all)
            {
                if (tb.IsPrimary)
                    return tb;
            }

            return all[0];
        }

        // Fallback when running in a headless/sandbox session without Explorer taskbar
        var screen = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        var screenBounds = screen.Bounds;
        int fallbackH = 48;
        var fallbackTb = new Rectangle(screenBounds.Left, screenBounds.Bottom - fallbackH, screenBounds.Width, fallbackH);
        var fallbackTr = new Rectangle(screenBounds.Right - 220, fallbackTb.Top, 220, fallbackH);
        IReadOnlyList<HorizontalInterval> fallbackSlots = [new HorizontalInterval(fallbackTb.Left + 260, fallbackTr.Left - 6)];
        return new TaskbarGeometry(IntPtr.Zero, screen.DeviceName, true, fallbackTb, fallbackTr, fallbackSlots[0].Width, true, false, fallbackSlots, false);
    }

    private static bool IsWindowsShellWindow(IntPtr hwnd)
    {
        var sb = new StringBuilder(128);
        if (GetClassName(hwnd, sb, sb.Capacity) > 0)
        {
            string cls = sb.ToString();
            if (ShellWindowClasses.Contains(cls))
                return true;
        }

        try
        {
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid != 0)
            {
                using var proc = Process.GetProcessById((int)pid);
                if (ShellProcessNames.Contains(proc.ProcessName))
                    return true;
            }
        }
        catch
        {
        }

        return false;
    }

    public static bool IsFullscreenAppActive(string? targetDeviceName = null)
    {
        try
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == GetDesktopWindow() || fg == GetShellWindow())
                return false;

            if (!IsWindowVisible(fg))
                return false;

            // Never treat Windows 11 Start Menu, Search, Tray Overflow, Widgets, or Explorer as fullscreen!
            if (IsWindowsShellWindow(fg))
                return false;

            // Skip cloaked UWP/Shell windows
            if (DwmGetWindowAttribute(fg, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                return false;

            if (SHQueryUserNotificationState(out var state) == 0)
            {
                if (state is QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
                    or QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE)
                {
                    return true;
                }
            }

            if (GetWindowRect(fg, out var r))
            {
                var fgRect = r.ToRectangle();
                Screen? targetScreen = null;
                if (!string.IsNullOrWhiteSpace(targetDeviceName))
                {
                    targetScreen = Screen.AllScreens.FirstOrDefault(s =>
                        string.Equals(s.DeviceName, targetDeviceName, StringComparison.OrdinalIgnoreCase));
                }
                var monitorBounds = (targetScreen ?? Screen.PrimaryScreen)?.Bounds ?? Rectangle.Empty;
                if (!monitorBounds.IsEmpty &&
                    fgRect.Left <= monitorBounds.Left &&
                    fgRect.Top <= monitorBounds.Top &&
                    fgRect.Right >= monitorBounds.Right &&
                    fgRect.Bottom >= monitorBounds.Bottom)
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
