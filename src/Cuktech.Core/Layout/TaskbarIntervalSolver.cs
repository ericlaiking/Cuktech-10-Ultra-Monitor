using Cuktech.Core.Config;

namespace Cuktech.Core.Layout;

public readonly record struct HorizontalInterval(int Left, int Right)
{
    public int Width => Math.Max(0, Right - Left);
    public bool IsEmpty => Right <= Left;
}

public enum TaskbarFitTier
{
    Full = 0,         // User's preferred full layout fits comfortably
    CompactGrid = 1,  // 2x2 compact grid (when 3+ ports active)
    PowerBar = 2,     // Port watts only (no V/A line)
    UltraCompact = 3, // Minimal total wattage + 4 status dots (~84px)
    NoFit = 4         // Even ultra-compact cannot fit without overlapping icons/Start
}

public readonly record struct TaskbarSlotPlacement(
    bool CanFit,
    TaskbarFitTier Tier,
    HorizontalInterval Slot,
    int ScreenX,
    int Width
);

/// <summary>
/// Pure mathematical solver for zero-overlap Windows 11 taskbar placement.
/// Merges all occupied regions (Start, Search, Widgets, App Icons, System Tray/Clock),
/// extracts exact free horizontal slots, and guarantees the overlay NEVER overlaps any taskbar item.
/// </summary>
public static class TaskbarIntervalSolver
{
    public static IReadOnlyList<HorizontalInterval> ComputeFreeSlots(
        int taskbarLeft,
        int taskbarRight,
        IReadOnlyList<HorizontalInterval> occupied,
        int safetyPaddingPx = 6,
        int edgeInsetPx = 4)
    {
        int boundL = taskbarLeft + edgeInsetPx;
        int boundR = taskbarRight - edgeInsetPx;
        if (boundR <= boundL)
            return [];

        if (occupied.Count == 0)
            return [new HorizontalInterval(boundL, boundR)];

        var expanded = new List<HorizontalInterval>(occupied.Count);
        foreach (var raw in occupied)
        {
            if (raw.Width <= 0) continue;
            int l = Math.Max(boundL, raw.Left - safetyPaddingPx);
            int r = Math.Min(boundR, raw.Right + safetyPaddingPx);
            if (r > l)
                expanded.Add(new HorizontalInterval(l, r));
        }

        if (expanded.Count == 0)
            return [new HorizontalInterval(boundL, boundR)];

        expanded.Sort((a, b) => a.Left != b.Left ? a.Left.CompareTo(b.Left) : a.Right.CompareTo(b.Right));

        // Merge overlapping / touching occupied intervals
        var merged = new List<HorizontalInterval>(expanded.Count);
        var cur = expanded[0];
        for (int i = 1; i < expanded.Count; i++)
        {
            var next = expanded[i];
            if (next.Left <= cur.Right)
            {
                cur = new HorizontalInterval(cur.Left, Math.Max(cur.Right, next.Right));
            }
            else
            {
                merged.Add(cur);
                cur = next;
            }
        }
        merged.Add(cur);

        // Complement of merged occupied intervals within [boundL, boundR]
        var free = new List<HorizontalInterval>(merged.Count + 1);
        int cursor = boundL;
        foreach (var occ in merged)
        {
            if (occ.Left > cursor)
                free.Add(new HorizontalInterval(cursor, occ.Left));
            cursor = Math.Max(cursor, occ.Right);
        }
        if (boundR > cursor)
            free.Add(new HorizontalInterval(cursor, boundR));

        return free;
    }

    public static HorizontalInterval GetWidestSlot(IReadOnlyList<HorizontalInterval> freeSlots)
    {
        HorizontalInterval best = default;
        foreach (var s in freeSlots)
        {
            if (s.Width > best.Width)
                best = s;
        }
        return best;
    }

    /// <summary>
    /// Selects the preferred free slot for the anchor side that can hold at least <paramref name="minWidth"/>,
    /// falling back to the widest free slot if the preferred edge is blocked (e.g. Left-aligned Start button).
    /// </summary>
    public static HorizontalInterval SelectSlotForAnchor(
        IReadOnlyList<HorizontalInterval> freeSlots,
        TaskbarAnchorSide anchorSide,
        int minWidth)
    {
        if (freeSlots.Count == 0)
            return default;

        if (anchorSide == TaskbarAnchorSide.TrayLeft)
        {
            // Prefer rightmost free slot that fits minWidth
            for (int i = freeSlots.Count - 1; i >= 0; i--)
            {
                if (freeSlots[i].Width >= minWidth)
                    return freeSlots[i];
            }
        }
        else
        {
            // Prefer leftmost free slot that fits minWidth
            for (int i = 0; i < freeSlots.Count; i++)
            {
                if (freeSlots[i].Width >= minWidth)
                    return freeSlots[i];
            }
        }

        // Otherwise return widest available slot (may still be < minWidth -> caller triggers compact/evacuate/hide)
        return GetWidestSlot(freeSlots);
    }

    /// <summary>
    /// Finds the nearest free slot that can fit <paramref name="widgetWidth"/> when dragging to <paramref name="desiredLeft"/>,
    /// snapping cleanly inside the slot bounds so dragging can NEVER drop on top of Start or app icons.
    /// </summary>
    public static (bool Found, HorizontalInterval Slot, int SnappedLeft) SnapDragToFreeSlot(
        IReadOnlyList<HorizontalInterval> freeSlots,
        int desiredLeft,
        int widgetWidth)
    {
        int bestDist = int.MaxValue;
        HorizontalInterval bestSlot = default;
        int bestLeft = desiredLeft;
        bool found = false;

        foreach (var slot in freeSlots)
        {
            if (slot.Width < widgetWidth)
                continue;

            int clamped = Math.Clamp(desiredLeft, slot.Left, slot.Right - widgetWidth);
            int dist = Math.Abs(clamped - desiredLeft);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestSlot = slot;
                bestLeft = clamped;
                found = true;
            }
        }

        return (found, bestSlot, bestLeft);
    }

    /// <summary>
    /// Resolves progressive degradation tier + exact non-overlapping X coordinate inside the best free slot.
    /// </summary>
    public static TaskbarSlotPlacement ResolvePlacement(
        IReadOnlyList<HorizontalInterval> freeSlots,
        TaskbarAnchorSide anchorSide,
        int offsetX,
        int trayLeft,
        int taskbarLeft,
        IReadOnlyList<(TaskbarFitTier Tier, int Width)> candidatesInPriorityOrder)
    {
        if (freeSlots.Count == 0 || candidatesInPriorityOrder.Count == 0)
            return new TaskbarSlotPlacement(false, TaskbarFitTier.NoFit, default, 0, 0);

        foreach (var (tier, width) in candidatesInPriorityOrder)
        {
            if (width <= 0) continue;

            var slot = SelectSlotForAnchor(freeSlots, anchorSide, width);
            if (slot.Width < width)
                continue;

            int desiredX = anchorSide == TaskbarAnchorSide.TrayLeft
                ? trayLeft - offsetX - width
                : taskbarLeft + offsetX;

            // If user anchored inside another slot via OffsetX, prefer the slot nearest desiredX if it fits!
            var (_, chosenSlot, snappedX) = SnapDragToFreeSlot(freeSlots, desiredX, width);
            if (chosenSlot.Width >= width)
                return new TaskbarSlotPlacement(true, tier, chosenSlot, snappedX, width);

            int fallbackX = Math.Clamp(desiredX, slot.Left, slot.Right - width);
            return new TaskbarSlotPlacement(true, tier, slot, fallbackX, width);
        }

        return new TaskbarSlotPlacement(false, TaskbarFitTier.NoFit, GetWidestSlot(freeSlots), 0, 0);
    }
}
