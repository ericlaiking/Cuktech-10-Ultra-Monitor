using System.Collections.Concurrent;
using System.Windows.Automation;
using Cuktech.Core.Layout;

namespace Cuktech.App.UI;

/// <summary>
/// Lightweight, off-UI-thread Windows 11 UI Automation scanner that discovers exact screen-space
/// occupied horizontal intervals on Shell_TrayWnd and Shell_SecondaryTrayWnd (Start, Search, Widgets,
/// every pinned/running app button, System Tray, Clock) using a single batched CacheRequest IPC call.
/// Never blocks the UI thread and always excludes our own embedded overlay process.
/// </summary>
public static class TaskbarUiaScanner
{
    private sealed record CachedScan(
        IReadOnlyList<HorizontalInterval> Occupied,
        bool HasExactData,
        long TimestampTicks
    );

    private static readonly int SelfProcessId = Environment.ProcessId;
    private static readonly ConcurrentDictionary<IntPtr, CachedScan> Cache = new();
    private static int _scanInFlight;
    private static long _lastGlobalTriggerTicks;

    private static readonly Condition InteractiveItemCondition = new OrCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.SplitButton),
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem),
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox)
    );

    /// <summary>
    /// Returns cached occupied intervals immediately (zero UI-thread latency) and triggers a throttled
    /// background refresh when stale.
    /// </summary>
    public static (IReadOnlyList<HorizontalInterval> Occupied, bool HasExactData) GetOccupiedIntervals(
        IntPtr taskbarHwnd,
        Rectangle taskbarRect,
        int staleMs = 450)
    {
        if (taskbarHwnd == IntPtr.Zero || taskbarRect.Width <= 0)
            return ([], false);

        long now = Environment.TickCount64;
        bool needRefresh = true;
        IReadOnlyList<HorizontalInterval> result = [];
        bool hasExact = false;

        if (Cache.TryGetValue(taskbarHwnd, out var entry))
        {
            result = entry.Occupied;
            hasExact = entry.HasExactData;
            needRefresh = (now - entry.TimestampTicks) >= staleMs;
        }

        if (needRefresh && (now - Interlocked.Read(ref _lastGlobalTriggerTicks)) >= Math.Min(250, staleMs))
        {
            TriggerBackgroundRefresh(taskbarHwnd, taskbarRect);
        }

        return (result, hasExact);
    }

    public static void RefreshAllInBackground(IReadOnlyList<(IntPtr Handle, Rectangle Rect)> taskbars)
    {
        if (taskbars.Count == 0) return;
        if (Interlocked.CompareExchange(ref _scanInFlight, 1, 0) != 0)
            return;

        Interlocked.Exchange(ref _lastGlobalTriggerTicks, Environment.TickCount64);
        var snapshot = taskbars.ToArray();

        _ = Task.Run(() =>
        {
            try
            {
                foreach (var (hwnd, rect) in snapshot)
                {
                    ScanSingleTaskbar(hwnd, rect);
                }

                // Prune handles that no longer exist
                var activeSet = snapshot.Select(x => x.Handle).ToHashSet();
                foreach (var key in Cache.Keys)
                {
                    if (!activeSet.Contains(key))
                        Cache.TryRemove(key, out _);
                }
            }
            catch
            {
            }
            finally
            {
                Interlocked.Exchange(ref _scanInFlight, 0);
            }
        });
    }

    private static void TriggerBackgroundRefresh(IntPtr taskbarHwnd, Rectangle taskbarRect)
    {
        RefreshAllInBackground([(taskbarHwnd, taskbarRect)]);
    }

    private static void ScanSingleTaskbar(IntPtr taskbarHwnd, Rectangle taskbarRect)
    {
        if (taskbarHwnd == IntPtr.Zero || taskbarRect.Width <= 0)
            return;

        try
        {
            var root = AutomationElement.FromHandle(taskbarHwnd);
            if (root is null)
                return;

            var cacheReq = new CacheRequest
            {
                TreeScope = TreeScope.Element,
                AutomationElementMode = AutomationElementMode.None
            };
            cacheReq.Add(AutomationElement.BoundingRectangleProperty);
            cacheReq.Add(AutomationElement.ProcessIdProperty);
            cacheReq.Add(AutomationElement.IsOffscreenProperty);
            cacheReq.Add(AutomationElement.ClassNameProperty);
            cacheReq.Add(AutomationElement.AutomationIdProperty);

            var intervals = new List<HorizontalInterval>(32);
            int maxSingleItemWidth = (int)(taskbarRect.Width * 0.72);

            using (cacheReq.Activate())
            {
                var found = root.FindAll(TreeScope.Descendants, InteractiveItemCondition);
                if (found is not null)
                {
                    for (int i = 0; i < found.Count; i++)
                    {
                        try
                        {
                            var el = found[i];
                            if (el.Cached.ProcessId == SelfProcessId)
                                continue;
                            if (el.Cached.IsOffscreen)
                                continue;

                            var r = el.Cached.BoundingRectangle;
                            if (r.IsEmpty || double.IsInfinity(r.Left) || double.IsInfinity(r.Width))
                                continue;

                            int w = (int)Math.Round(r.Width);
                            int h = (int)Math.Round(r.Height);
                            if (w <= 2 || h <= 2 || w > maxSingleItemWidth)
                                continue;

                            int left = (int)Math.Floor(r.Left);
                            int right = (int)Math.Ceiling(r.Right);
                            int top = (int)Math.Floor(r.Top);
                            int bottom = (int)Math.Ceiling(r.Bottom);

                            // Must vertically overlap the taskbar strip (excludes popup menus / flyouts above taskbar)
                            if (bottom <= taskbarRect.Top || top >= taskbarRect.Bottom)
                                continue;
                            if (right <= taskbarRect.Left || left >= taskbarRect.Right)
                                continue;

                            intervals.Add(new HorizontalInterval(
                                Math.Max(taskbarRect.Left, left),
                                Math.Min(taskbarRect.Right, right)));
                        }
                        catch
                        {
                        }
                    }
                }
            }

            Cache[taskbarHwnd] = new CachedScan(
                intervals,
                HasExactData: intervals.Count > 0,
                TimestampTicks: Environment.TickCount64);
        }
        catch
        {
            // Keep previous cached value if Explorer momentarily resets UIA tree
        }
    }
}
