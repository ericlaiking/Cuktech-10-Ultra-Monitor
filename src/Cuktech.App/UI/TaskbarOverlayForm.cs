using System.Diagnostics;
using System.Drawing.Drawing2D;
using Cuktech.App.Services;
using Cuktech.Core.Config;
using Cuktech.Core.Device;
using Cuktech.Core.Layout;

namespace Cuktech.App.UI;

public enum TaskbarCrowdedStatus
{
    Normal = 0,
    Compacted = 1,
    EvacuatedToSecondary = 2,
    HiddenToTray = 3
}

/// <summary>
/// Frameless per-pixel alpha Win11 taskbar overlay using native UxTheme DrawThemeTextEx
/// for razor-sharp ClearType typography, zero-overlap UIA collision avoidance,
/// 4-tier progressive compaction / multi-monitor evacuation, and EaseOutCubic animations.
/// </summary>
public sealed class TaskbarOverlayForm : Form
{
    private static readonly TimeSpan PortCollapseGrace = TimeSpan.FromMilliseconds(2500);
    private const float WidthAnimDurationSec = 0.22f;
    private const float HoverFadeInSpeed = 8.5f;   // ~118ms
    private const float HoverFadeOutSpeed = 6.0f;  // ~167ms

    private readonly ChargerConnectionManager _manager;
    private readonly System.Windows.Forms.Timer _syncTimer;
    private readonly System.Windows.Forms.Timer _animTimer;

    private ChargerStateSnapshot _state;
    private ConnectionPhase _phase;
    private string _statusMessage = "";
    private bool _osLightTaskbar;
    private bool _isHovered;

    private readonly Dictionary<string, DateTime> _lastActiveUtc = new(StringComparer.OrdinalIgnoreCase);
    private bool _hasHoldingPorts;

    // Time-based EaseOutCubic width animation + smooth hover alpha
    private float _currentWidth = 104f;
    private float _animStartWidth = 104f;
    private float _targetWidth = 104f;
    private float _widthAnimElapsed = WidthAnimDurationSec;
    private float _hoverAlpha;
    private long _lastAnimTicks;

    private int _currentHeight = 42;
    private TaskbarGeometry _lastGeom;
    private bool _hiddenByFullscreen;
    private bool _hiddenByCrowding;
    private TaskbarCrowdedStatus _crowdedStatus = TaskbarCrowdedStatus.Normal;
    private TaskbarFitTier _currentTier = TaskbarFitTier.Full;
    private int _resolvedScreenX;
    private bool _hasResolvedScreenX;
    private bool _isFirstLayout = true;
    private IntPtr _attachedTaskbarHwnd = IntPtr.Zero;
    private Rectangle _lastScreenBounds = Rectangle.Empty;

    private bool _isDraggingOffset;
    private float _dragGrabRatio = 0.5f;
    private readonly ToolTip _hoverTip = new() { InitialDelay = 420, ReshowDelay = 200, AutoPopDelay = 7000 };
    private string _lastTooltipText = "";

    // Persistent UxTheme + GDI HFONT cache (zero per-frame handle churn during animation)
    private IntPtr _sharedTheme;
    private int _cachedFontKey = -1;
    private IntPtr _hFontMain;
    private IntPtr _hFontVa;
    private IntPtr _hFontCompact;
    private IntPtr _hFontTiny;

    public event Action<Rectangle>? LeftClicked;
    public event Action<Point>? RightClicked;
    public event Action<string, int>? PlacementAdjusted;
    public event Action<TaskbarCrowdedStatus, string>? CrowdedStatusChanged;

    public bool IsOnPrimaryMonitor => _lastGeom.IsPrimary;
    public TaskbarCrowdedStatus CrowdedStatus => _crowdedStatus;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= TaskbarHelper.WS_EX_LAYERED
                        | TaskbarHelper.WS_EX_TOOLWINDOW
                        | TaskbarHelper.WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation => true;

    public Rectangle GetAnchorScreenBounds()
    {
        if (!_lastScreenBounds.IsEmpty)
            return _lastScreenBounds;

        var geom = TaskbarHelper.GetTaskbarGeometry(_manager.Config.TargetMonitor);
        int w = Math.Max(80, (int)Math.Round(_currentWidth));
        int h = Math.Max(34, _currentHeight);
        int y = geom.TaskbarRect.Top + (geom.TaskbarRect.Height - h) / 2;
        int x = _manager.Config.AnchorSide == TaskbarAnchorSide.TrayLeft
            ? geom.TrayRect.Left - _manager.Config.OffsetX - w
            : geom.TaskbarRect.Left + _manager.Config.OffsetX;
        x = Math.Clamp(x, geom.TaskbarRect.Left + 2, Math.Max(geom.TaskbarRect.Left + 2, geom.TaskbarRect.Right - w - 2));
        return new Rectangle(x, y, w, h);
    }

    public TaskbarOverlayForm(ChargerConnectionManager manager)
    {
        _manager = manager;
        _state = manager.LatestState;
        _phase = manager.Phase;
        _statusMessage = manager.StatusMessage;
        _osLightTaskbar = TaskbarHelper.IsLightTaskbar();
        _lastGeom = TaskbarHelper.GetTaskbarGeometry(_manager.Config.TargetMonitor);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = false;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(104, 42);

        MouseEnter += (_, _) => { _isHovered = true; StartAnimationLoop(); };
        MouseLeave += (_, _) => { _isHovered = false; StartAnimationLoop(); };
        MouseDown += OnOverlayMouseDown;
        MouseMove += OnOverlayMouseMove;
        MouseUp += OnOverlayMouseUp;
        MouseCaptureChanged += OnOverlayMouseCaptureChanged;

        _syncTimer = new System.Windows.Forms.Timer { Interval = 150 };
        _syncTimer.Tick += (_, _) => SyncWithTaskbar();
        _syncTimer.Start();

        _animTimer = new System.Windows.Forms.Timer { Interval = 10 };
        _animTimer.Tick += (_, _) => StepAnimation();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_sharedTheme != IntPtr.Zero)
            CrispLayeredCanvas.CloseSharedTheme(_sharedTheme);
        _sharedTheme = CrispLayeredCanvas.OpenSharedTheme(Handle);
        TryAttachToTaskbar(_lastGeom.Handle);
    }

    private bool TryAttachToTaskbar(IntPtr targetTaskbarHwnd)
    {
        IntPtr tb = targetTaskbarHwnd != IntPtr.Zero ? targetTaskbarHwnd : TaskbarHelper.GetTaskbarHandle();
        if (tb == IntPtr.Zero)
            return false;

        if (tb == _attachedTaskbarHwnd && TaskbarHelper.IsAttachedChildOf(Handle, tb))
            return true;

        if (TaskbarHelper.AttachAsTaskbarChild(Handle, tb))
        {
            _attachedTaskbarHwnd = tb;
            return true;
        }
        return false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == TaskbarHelper.WM_MOUSEACTIVATE)
        {
            m.Result = (IntPtr)TaskbarHelper.MA_NOACTIVATE;
            return;
        }
        base.WndProc(ref m);
    }

    private void OnOverlayMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && (ModifierKeys & Keys.Alt) == Keys.Alt)
        {
            _isDraggingOffset = true;
            var bounds = GetAnchorScreenBounds();
            _dragGrabRatio = Math.Clamp((Cursor.Position.X - bounds.Left) / (float)Math.Max(1, bounds.Width), 0.05f, 0.95f);
            Capture = true;
            Cursor = Cursors.SizeAll;
            PaintLayeredFrame(); // Show glowing drag-mode border immediately
            return;
        }

        if (e.Button == MouseButtons.Left)
            LeftClicked?.Invoke(GetAnchorScreenBounds());
        else if (e.Button == MouseButtons.Right)
            RightClicked?.Invoke(Cursor.Position);
    }

    private void OnOverlayMouseMove(object? sender, MouseEventArgs e)
    {
        if (!_isDraggingOffset) return;

        if ((MouseButtons & MouseButtons.Left) == 0)
        {
            FinishDrag();
            return;
        }

        Point cursorPt = Cursor.Position;
        var targetGeomOpt = TaskbarHelper.FindTaskbarForPoint(cursorPt);
        if (!targetGeomOpt.HasValue)
            return;

        var geom = targetGeomOpt.Value;
        float targetScale = Math.Clamp(Math.Max(40, geom.TaskbarRect.Height) / 48.0f, 0.9f, 2.0f);
        int minUltraW = (int)Math.Round(84 * targetScale);

        // Do not switch onto a monitor whose taskbar has zero free room even for ultra-compact mode
        if (geom.MaxFreeSlotWidth < minUltraW)
            return;

        bool switchedMonitor = geom.Handle != _attachedTaskbarHwnd ||
                               !string.Equals(_lastGeom.DeviceName, geom.DeviceName, StringComparison.OrdinalIgnoreCase);

        if (switchedMonitor)
        {
            _lastGeom = geom;
            _manager.Config.TargetMonitor = geom.IsPrimary ? "" : geom.DeviceName;
            TryAttachToTaskbar(geom.Handle);
            if (!Capture)
                Capture = true;

            // Immediately adapt height & width to target monitor's DPI scaling and safe gap
            var layout = ComputeLayout(_lastGeom);
            _currentHeight = layout.Height;
            _currentTier = layout.Tier;
            _currentWidth = layout.Width;
            _animStartWidth = layout.Width;
            _targetWidth = layout.Width;
            _widthAnimElapsed = WidthAnimDurationSec;
        }

        int w = Math.Max(78, (int)Math.Round(_currentWidth));
        int grabOffsetX = (int)Math.Round(_dragGrabRatio * w);
        int desiredLeft = cursorPt.X - grabOffsetX;

        // Zero-overlap drag snap: clamp strictly inside valid free slots on the target taskbar!
        int snappedLeft;
        var snap = TaskbarIntervalSolver.SnapDragToFreeSlot(_lastGeom.FreeSlots, desiredLeft, w);
        if (snap.Found)
        {
            snappedLeft = snap.SnappedLeft;
        }
        else
        {
            int minLeft = _lastGeom.TaskbarRect.Left + 2;
            int maxLeft = Math.Max(minLeft, _lastGeom.TaskbarRect.Right - w - 2);
            snappedLeft = Math.Clamp(desiredLeft, minLeft, maxLeft);
        }

        int newOffset = _manager.Config.AnchorSide == TaskbarAnchorSide.TrayLeft
            ? Math.Max(0, _lastGeom.TrayRect.Left - snappedLeft - w)
            : Math.Max(0, snappedLeft - _lastGeom.TaskbarRect.Left);

        _resolvedScreenX = snappedLeft;
        _hasResolvedScreenX = true;

        if (switchedMonitor || newOffset != _manager.Config.OffsetX)
        {
            _manager.Config.OffsetX = newOffset;
            PaintLayeredFrame();
        }
    }

    private void OnOverlayMouseUp(object? sender, MouseEventArgs e)
    {
        if (_isDraggingOffset)
            FinishDrag();
    }

    private void OnOverlayMouseCaptureChanged(object? sender, EventArgs e)
    {
        if (_isDraggingOffset && (MouseButtons & MouseButtons.Left) == 0)
            FinishDrag();
    }

    private void FinishDrag()
    {
        if (!_isDraggingOffset) return;
        _isDraggingOffset = false;
        Capture = false;
        Cursor = Cursors.Default;
        PaintLayeredFrame(); // Remove drag-mode border
        PlacementAdjusted?.Invoke(_manager.Config.TargetMonitor, _manager.Config.OffsetX);
    }

    public void UpdateState(ChargerStateSnapshot state, ConnectionPhase phase, string statusMessage)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => UpdateState(state, phase, statusMessage));
            return;
        }

        _state = state;
        _phase = phase;
        _statusMessage = statusMessage;

        var now = DateTime.UtcNow;
        if (state.Connected)
        {
            foreach (var p in state.AllPorts)
            {
                if (p.IsActive)
                    _lastActiveUtc[p.Port] = now;
            }
        }

        UpdateHoverTooltip();
        RenderNow();
    }

    private void UpdateHoverTooltip()
    {
        if (IsDisposed) return;
        var l = _manager.Config.Language;
        string tip;
        if (!_state.Connected)
        {
            tip = $"CUKTECH 10 Ultra · {_statusMessage}";
        }
        else
        {
            var parts = new List<string>(4);
            foreach (var p in _state.AllPorts)
            {
                if (!p.Enabled)
                    parts.Add($"{p.DisplayName}: OFF");
                else if (p.IsActive)
                {
                    string proto = p.ProtocolName != "NONE" ? $" {p.ProtocolName}" : "";
                    parts.Add($"{p.DisplayName}: {p.PowerW:0.0}W ({p.VoltageV:0.0}V/{p.CurrentA:0.0}A{proto})");
                }
            }
            string detail = parts.Count > 0 ? string.Join("  ·  ", parts) : AppStrings.PortIdle(l);
            tip = $"CUKTECH 10 Ultra · {_state.TotalPowerW:0.0}W\n{detail}\n{AppStrings.OverlayHoverHint(l)}";
        }

        if (!string.Equals(tip, _lastTooltipText, StringComparison.Ordinal))
        {
            _lastTooltipText = tip;
            _hoverTip.SetToolTip(this, tip);
        }
    }

    public void ApplyConfigChanges()
    {
        if (InvokeRequired)
        {
            BeginInvoke(ApplyConfigChanges);
            return;
        }

        SyncWithTaskbar(forceRedraw: true);
    }

    private void SyncWithTaskbar(bool forceRedraw = false)
    {
        if (IsDisposed || _isDraggingOffset) return;

        bool shouldShow = _manager.Config.ShowTaskbarOverlay;
        var preferredGeom = TaskbarHelper.GetTaskbarGeometry(_manager.Config.TargetMonitor);
        var activeGeom = preferredGeom;

        // 4-Tier Zero-Overlap Responsive Check:
        // 1. Try preferred monitor (Full -> CompactGrid -> PowerBar -> UltraCompact)
        // 2. If NoFit on preferred monitor and AutoEvacuateThenHide is enabled, try a free secondary monitor!
        // 3. If still NoFit everywhere, gracefully hide to system tray (NEVER overlap Start or app icons!).
        float prefScale = Math.Clamp(Math.Max(40, preferredGeom.TaskbarRect.Height) / 48.0f, 0.9f, 2.0f);
        int restoreHysteresis = _hiddenByCrowding ? (int)Math.Round(16 * prefScale) : 0;
        var prefLayout = ComputeLayout(preferredGeom, extraRequiredWidth: restoreHysteresis);

        TaskbarCrowdedStatus nextCrowdedStatus;
        bool crowdedHidden = false;

        if (prefLayout.CanFit)
        {
            nextCrowdedStatus = prefLayout.Tier == TaskbarFitTier.Full
                ? TaskbarCrowdedStatus.Normal
                : TaskbarCrowdedStatus.Compacted;
        }
        else if (_manager.Config.CrowdedBehavior == TaskbarCrowdedBehavior.AutoEvacuateThenHide)
        {
            TaskbarGeometry? freeAlt = null;
            int bestFreeW = 0;
            foreach (var cand in TaskbarHelper.GetAllTaskbars())
            {
                if (cand.Handle == preferredGeom.Handle || cand.IsAutoHidden)
                    continue;
                var altLayout = ComputeLayout(cand, extraRequiredWidth: restoreHysteresis);
                if (altLayout.CanFit && cand.MaxFreeSlotWidth > bestFreeW)
                {
                    bestFreeW = cand.MaxFreeSlotWidth;
                    freeAlt = cand;
                }
            }

            if (freeAlt.HasValue)
            {
                activeGeom = freeAlt.Value;
                nextCrowdedStatus = TaskbarCrowdedStatus.EvacuatedToSecondary;
            }
            else
            {
                crowdedHidden = true;
                nextCrowdedStatus = TaskbarCrowdedStatus.HiddenToTray;
            }
        }
        else
        {
            crowdedHidden = true;
            nextCrowdedStatus = TaskbarCrowdedStatus.HiddenToTray;
        }

        bool lightTb = TaskbarHelper.IsLightTaskbar();
        bool isEmbedded = TryAttachToTaskbar(activeGeom.Handle);
        bool fullscreenHidden = !isEmbedded && _manager.Config.HideInFullscreen && TaskbarHelper.IsFullscreenAppActive(activeGeom.DeviceName);

        bool geomChanged = !activeGeom.HasSameLayoutAs(_lastGeom);
        bool themeChanged = lightTb != _osLightTaskbar;
        bool crowdedChanged = nextCrowdedStatus != _crowdedStatus;
        _lastGeom = activeGeom;
        _osLightTaskbar = lightTb;
        _hiddenByFullscreen = fullscreenHidden;
        _hiddenByCrowding = crowdedHidden;
        _crowdedStatus = nextCrowdedStatus;

        if (crowdedChanged)
        {
            CrowdedStatusChanged?.Invoke(nextCrowdedStatus, activeGeom.DeviceName);
        }

        if (!shouldShow || fullscreenHidden || crowdedHidden || activeGeom.IsAutoHidden)
        {
            if (Visible) Hide();
            return;
        }

        bool justShown = false;
        if (!Visible)
        {
            Show();
            justShown = true;
            if (isEmbedded)
                TaskbarHelper.AttachAsTaskbarChild(Handle, _attachedTaskbarHwnd);
        }

        if (isEmbedded)
        {
            // Keep at top of the taskbar's internal child list only (never touches top-level popups/overflow!)
            TaskbarHelper.EnsureTopChildOfTaskbar(Handle);
        }
        else
        {
            TaskbarHelper.EnsureAboveTaskbarOnly(Handle, activeGeom.Handle);
        }

        // Check if any port's 2.5s collapse grace timer has expired
        bool holdExpired = false;
        if (_hasHoldingPorts)
        {
            var now = DateTime.UtcNow;
            bool stillHolding = false;
            foreach (var p in _state.AllPorts)
            {
                if (!p.IsActive && _lastActiveUtc.TryGetValue(p.Port, out var last) && (now - last) < PortCollapseGrace)
                    stillHolding = true;
            }
            if (!stillHolding)
            {
                _hasHoldingPorts = false;
                holdExpired = true;
            }
        }

        // Zero-redraw idle fast path: only repaint when something actually changed
        if (forceRedraw || justShown || geomChanged || themeChanged || holdExpired)
        {
            RenderNow();
        }
    }

    private float GetScale()
    {
        int tbH = Math.Max(40, _lastGeom.TaskbarRect.Height);
        return Math.Clamp(tbH / 48.0f, 0.9f, 2.0f);
    }

    private void EnsureFonts(float scale)
    {
        int key = (int)Math.Round(scale * 100);
        if (key == _cachedFontKey && _hFontMain != IntPtr.Zero)
            return;

        ReleaseFonts();
        _cachedFontKey = key;

        int mainPx = (int)Math.Round(12.5f * scale);
        int vaPx = (int)Math.Round(11.8f * scale);
        int compactPx = (int)Math.Round(11.2f * scale);
        int tinyPx = (int)Math.Round(9.8f * scale);

        _hFontMain = CrispLayeredCanvas.CreateCrispFont("Segoe UI", mainPx, weight: 600);
        _hFontVa = CrispLayeredCanvas.CreateCrispFont("Segoe UI", vaPx, weight: 500);
        _hFontCompact = CrispLayeredCanvas.CreateCrispFont("Segoe UI", compactPx, weight: 500);
        _hFontTiny = CrispLayeredCanvas.CreateCrispFont("Segoe UI", tinyPx, weight: 500);
    }

    private void ReleaseFonts()
    {
        if (_hFontMain != IntPtr.Zero) { TaskbarHelper.DeleteObject(_hFontMain); _hFontMain = IntPtr.Zero; }
        if (_hFontVa != IntPtr.Zero) { TaskbarHelper.DeleteObject(_hFontVa); _hFontVa = IntPtr.Zero; }
        if (_hFontCompact != IntPtr.Zero) { TaskbarHelper.DeleteObject(_hFontCompact); _hFontCompact = IntPtr.Zero; }
        if (_hFontTiny != IntPtr.Zero) { TaskbarHelper.DeleteObject(_hFontTiny); _hFontTiny = IntPtr.Zero; }
    }

    private List<(PortTelemetry Port, bool IsHolding)> GetVisibleActivePortsForModeC()
    {
        var now = DateTime.UtcNow;
        var list = new List<(PortTelemetry, bool)>(4);
        bool anyHolding = false;

        foreach (var p in _state.AllPorts)
        {
            if (p.IsActive)
            {
                list.Add((p, false));
            }
            else if (_lastActiveUtc.TryGetValue(p.Port, out var last) &&
                     (now - last) < PortCollapseGrace)
            {
                list.Add((p, true));
                anyHolding = true;
            }
        }

        _hasHoldingPorts = anyHolding;
        return list;
    }

    private readonly record struct ResolvedOverlayLayout(
        bool CanFit,
        TaskbarFitTier Tier,
        int Width,
        int Height,
        int ScreenX,
        List<(PortTelemetry Port, bool IsHolding)> ActivePorts
    );

    private ResolvedOverlayLayout ComputeLayout(TaskbarGeometry geom, int extraRequiredWidth = 0)
    {
        float scale = Math.Clamp(Math.Max(40, geom.TaskbarRect.Height) / 48.0f, 0.9f, 2.0f);
        int h = Math.Max(34, geom.TaskbarRect.Height - (int)Math.Round(6 * scale));
        var activePorts = GetVisibleActivePortsForModeC();

        int ultraCompactW = (int)Math.Round(84 * scale);
        var candidates = new List<(TaskbarFitTier Tier, int Width)>(4);

        if (!_state.Connected)
        {
            candidates.Add((TaskbarFitTier.Full, (int)Math.Round(104 * scale)));
            candidates.Add((TaskbarFitTier.UltraCompact, ultraCompactW));
        }
        else if (activePorts.Count == 0 && _manager.Config.DisplayMode != TaskbarDisplayMode.FourPortGrid)
        {
            candidates.Add((TaskbarFitTier.Full, (int)Math.Round(102 * scale)));
            candidates.Add((TaskbarFitTier.UltraCompact, ultraCompactW));
        }
        else
        {
            int summaryW = (int)Math.Round(62 * scale);
            int slotW = (int)Math.Round(84 * scale);
            int powerBarW = activePorts.Count == 0
                ? (int)Math.Round(102 * scale)
                : (int)Math.Round((64 + activePorts.Count * 54) * scale);
            int compactGridW = summaryW + (int)Math.Round(228 * scale);

            switch (_manager.Config.DisplayMode)
            {
                case TaskbarDisplayMode.PowerBarOnly:
                    candidates.Add((TaskbarFitTier.PowerBar, powerBarW));
                    if (ultraCompactW < powerBarW)
                        candidates.Add((TaskbarFitTier.UltraCompact, ultraCompactW));
                    break;

                case TaskbarDisplayMode.FourPortGrid:
                    candidates.Add((TaskbarFitTier.CompactGrid, (int)Math.Round(292 * scale)));
                    if (powerBarW < (int)Math.Round(292 * scale))
                        candidates.Add((TaskbarFitTier.PowerBar, powerBarW));
                    candidates.Add((TaskbarFitTier.UltraCompact, ultraCompactW));
                    break;

                case TaskbarDisplayMode.DynamicCompact:
                default:
                    int fullStripW = summaryW + activePorts.Count * slotW + (int)Math.Round(2 * scale);
                    candidates.Add((TaskbarFitTier.Full, fullStripW));
                    if (activePorts.Count >= 3 && compactGridW < fullStripW)
                        candidates.Add((TaskbarFitTier.CompactGrid, compactGridW));
                    if (powerBarW < fullStripW)
                        candidates.Add((TaskbarFitTier.PowerBar, powerBarW));
                    candidates.Add((TaskbarFitTier.UltraCompact, ultraCompactW));
                    break;
            }
        }

        // Apply restore hysteresis if requested (prevents rapid hide/show flicker at exact threshold)
        var effectiveCandidates = extraRequiredWidth > 0
            ? candidates.Select(c => (c.Tier, Width: c.Width + extraRequiredWidth)).ToList()
            : candidates;

        var placement = TaskbarIntervalSolver.ResolvePlacement(
            geom.FreeSlots ?? [],
            _manager.Config.AnchorSide,
            _manager.Config.OffsetX,
            geom.TrayRect.Left,
            geom.TaskbarRect.Left,
            effectiveCandidates);

        if (!placement.CanFit)
            return new ResolvedOverlayLayout(false, TaskbarFitTier.NoFit, ultraCompactW, h, 0, activePorts);

        int actualWidth = Math.Max(78, placement.Width - extraRequiredWidth);
        int clampedX = Math.Clamp(placement.ScreenX, placement.Slot.Left, Math.Max(placement.Slot.Left, placement.Slot.Right - actualWidth));
        return new ResolvedOverlayLayout(true, placement.Tier, actualWidth, h, clampedX, activePorts);
    }

    private void StartAnimationLoop()
    {
        if (!_animTimer.Enabled)
        {
            _lastAnimTicks = Stopwatch.GetTimestamp();
            _animTimer.Start();
        }
    }

    private void StepAnimation()
    {
        long now = Stopwatch.GetTimestamp();
        float dt = (float)(now - _lastAnimTicks) / Stopwatch.Frequency;
        _lastAnimTicks = now;
        dt = Math.Clamp(dt, 0.001f, 0.05f);

        bool stillAnimating = false;

        // 1. Time-based EaseOutCubic width interpolation (frame-rate independent, zero jitter)
        if (_widthAnimElapsed < WidthAnimDurationSec)
        {
            _widthAnimElapsed = Math.Min(WidthAnimDurationSec, _widthAnimElapsed + dt);
            float t = _widthAnimElapsed / WidthAnimDurationSec;
            float inv = 1f - t;
            float eased = 1f - inv * inv * inv; // EaseOutCubic
            _currentWidth = _animStartWidth + (_targetWidth - _animStartWidth) * eased;

            if (_widthAnimElapsed < WidthAnimDurationSec)
                stillAnimating = true;
            else
                _currentWidth = _targetWidth;
        }
        else
        {
            _currentWidth = _targetWidth;
        }

        // 2. Smooth hover background alpha transition
        float targetHover = _isHovered ? 1f : 0f;
        if (Math.Abs(_hoverAlpha - targetHover) > 0.01f)
        {
            float speed = _isHovered ? HoverFadeInSpeed : HoverFadeOutSpeed;
            float step = dt * speed;
            _hoverAlpha = targetHover > _hoverAlpha
                ? Math.Min(1f, _hoverAlpha + step)
                : Math.Max(0f, _hoverAlpha - step);
            stillAnimating = true;
        }
        else
        {
            _hoverAlpha = targetHover;
        }

        PaintLayeredFrame();

        if (!stillAnimating)
            _animTimer.Stop();
    }

    private void RenderNow()
    {
        if (IsDisposed || !IsHandleCreated || !Visible || _hiddenByFullscreen || _hiddenByCrowding)
            return;

        var layout = ComputeLayout(_lastGeom);
        if (!layout.CanFit)
            return;

        _currentHeight = layout.Height;
        _currentTier = layout.Tier;
        _resolvedScreenX = layout.ScreenX;
        _hasResolvedScreenX = true;

        if (_isFirstLayout)
        {
            _isFirstLayout = false;
            _currentWidth = layout.Width;
            _animStartWidth = layout.Width;
            _targetWidth = layout.Width;
            _widthAnimElapsed = WidthAnimDurationSec;
        }
        else if (Math.Abs(layout.Width - _targetWidth) > 0.5f)
        {
            _animStartWidth = _currentWidth;
            _targetWidth = layout.Width;
            _widthAnimElapsed = 0f;
            StartAnimationLoop();
        }

        PaintLayeredFrame();
    }

    private void PaintLayeredFrame()
    {
        if (IsDisposed || !IsHandleCreated) return;

        var layout = ComputeLayout(_lastGeom);
        if (!layout.CanFit && !_isDraggingOffset)
            return;

        int width = Math.Max(78, (int)Math.Round(_currentWidth));
        int height = Math.Max(34, _currentHeight);
        float scale = GetScale();

        var tb = _lastGeom.TaskbarRect;
        var tray = _lastGeom.TrayRect;
        int screenY = tb.Top + (tb.Height - height) / 2;

        int screenX;
        if (_isDraggingOffset && _hasResolvedScreenX)
        {
            screenX = _resolvedScreenX;
        }
        else
        {
            int desiredX = _manager.Config.AnchorSide == TaskbarAnchorSide.TrayLeft
                ? tray.Left - _manager.Config.OffsetX - width
                : tb.Left + _manager.Config.OffsetX;
            var snap = TaskbarIntervalSolver.SnapDragToFreeSlot(_lastGeom.FreeSlots ?? [], desiredX, width);
            screenX = snap.Found
                ? snap.SnappedLeft
                : Math.Clamp(desiredX, tb.Left + 2, Math.Max(tb.Left + 2, tb.Right - width - 2));
        }

        _lastScreenBounds = new Rectangle(screenX, screenY, width, height);

        int drawX = screenX;
        int drawY = screenY;
        if (_attachedTaskbarHwnd != IntPtr.Zero)
        {
            var rel = TaskbarHelper.ScreenToTaskbarClient(_attachedTaskbarHwnd, screenX, screenY);
            drawX = rel.X;
            drawY = rel.Y;
        }

        using var canvas = RenderToCanvas(width, height, scale, layout.Tier, layout.ActivePorts);
        canvas.CommitToLayeredWindow(Handle, drawX, drawY);
    }

    public Bitmap RenderPreviewOnBackdrop(Color taskbarBackdrop, bool simulatedOsLightTaskbar, int taskbarHeight = 60, int? simulatedMaxGapWidth = null)
    {
        _osLightTaskbar = simulatedOsLightTaskbar;
        int gapW = simulatedMaxGapWidth ?? 700;
        IReadOnlyList<HorizontalInterval> slots = [new HorizontalInterval(2300 - gapW, 2294)];
        _lastGeom = new TaskbarGeometry(
            IntPtr.Zero,
            "",
            true,
            new Rectangle(0, 0, 2560, taskbarHeight),
            new Rectangle(2300, 0, 260, taskbarHeight),
            gapW,
            true,
            false,
            slots,
            true);

        var layout = ComputeLayout(_lastGeom);
        using var canvas = RenderToCanvas(layout.Width, layout.Height, GetScale(), layout.Tier, layout.ActivePorts);
        return canvas.CompositePreviewOn(taskbarBackdrop);
    }

    private static int LerpInt(int a, int b, float t) => (int)Math.Round(a + (b - a) * t);

    private CrispLayeredCanvas RenderToCanvas(
        int width,
        int height,
        float scale,
        TaskbarFitTier tier,
        List<(PortTelemetry Port, bool IsHolding)> activePorts)
    {
        EnsureFonts(scale);

        var theme = UiTheme.Create(_manager.Config, forTaskbar: true);
        bool light = theme.IsLight;
        bool oppositeOfOs = light != _osLightTaskbar;

        Color bgColor;
        Color borderColor;
        if (_isDraggingOffset)
        {
            bgColor = light ? Color.FromArgb(236, 240, 249, 255) : Color.FromArgb(236, 22, 34, 52);
            borderColor = theme.Accent;
        }
        else if (oppositeOfOs)
        {
            int bgA = LerpInt(230, 246, _hoverAlpha);
            bgColor = light
                ? Color.FromArgb(bgA, 250, 252, 255)
                : Color.FromArgb(bgA, 24, 27, 35);
            borderColor = light
                ? Color.FromArgb(150, 195, 206, 222)
                : Color.FromArgb(150, 62, 70, 88);
        }
        else
        {
            int bgA = light ? LerpInt(16, 46, _hoverAlpha) : LerpInt(16, 38, _hoverAlpha);
            int brA = light ? LerpInt(26, 54, _hoverAlpha) : LerpInt(24, 54, _hoverAlpha);
            bgColor = light ? Color.FromArgb(bgA, 0, 0, 0) : Color.FromArgb(bgA, 255, 255, 255);
            borderColor = light ? Color.FromArgb(brA, 0, 0, 0) : Color.FromArgb(brA, 255, 255, 255);
        }

        Color primaryText = light ? Color.FromArgb(11, 18, 32) : Color.FromArgb(255, 255, 255);
        Color vaText = light ? Color.FromArgb(30, 41, 59) : Color.FromArgb(226, 232, 240);
        Color mutedText = light ? Color.FromArgb(90, 104, 124) : Color.FromArgb(156, 168, 188);
        Color dividerColor = light ? Color.FromArgb(46, 15, 23, 42) : Color.FromArgb(42, 255, 255, 255);

        int padX = (int)Math.Round(7 * scale);
        int summaryW = (int)Math.Round(62 * scale);
        int slotW = (int)Math.Round(84 * scale);
        int topH = height / 2;
        int botH = height - topH;

        var canvas = new CrispLayeredCanvas(width, height, IsHandleCreated ? Handle : IntPtr.Zero, _sharedTheme);

        // Pass 1: Smooth vector pill, dividers, micro load bars, and status dots
        canvas.DrawShapes(g =>
        {
            float radius = 7f * scale;
            var pillRect = new RectangleF(0.5f, 0.5f, width - 1.5f, height - 1.5f);
            using var pillPath = FluentGraphics.CreateRoundedRect(pillRect, radius);
            using (var bgBrush = new SolidBrush(bgColor))
            using (var borderPen = new Pen(borderColor, _isDraggingOffset ? 1.6f : 1f))
            {
                g.FillPath(bgBrush, pillPath);
                g.DrawPath(borderPen, pillPath);
            }

            g.SetClip(pillPath);

            if (!_state.Connected)
            {
                Color dotColor = _phase switch
                {
                    ConnectionPhase.Connecting or ConnectionPhase.Reconnecting => theme.Warning,
                    ConnectionPhase.NotConfigured => theme.Accent,
                    _ => theme.Danger
                };
                float dotSz = 6.5f * scale;
                using var db = new SolidBrush(dotColor);
                g.FillEllipse(db, padX, (height - dotSz) / 2f, dotSz, dotSz);
                return;
            }

            if (tier == TaskbarFitTier.UltraCompact)
            {
                Color totalC = _state.TotalPowerW > 0.05 ? theme.GetPowerColor(_state.TotalPowerW) : theme.Success;
                float dotSz = 5.5f * scale;
                using (var db = new SolidBrush(totalC))
                    g.FillEllipse(db, padX, (topH - dotSz) / 2f + 1f, dotSz, dotSz);
                DrawMiniPortDots(g, padX + 2f * scale, topH, botH, scale, withLabelGap: false, theme);
                return;
            }

            if ((_manager.Config.DisplayMode == TaskbarDisplayMode.DynamicCompact ||
                 _manager.Config.DisplayMode == TaskbarDisplayMode.PowerBarOnly) &&
                activePorts.Count == 0)
            {
                Color dotColor = theme.Success;
                float dotSz = 5.5f * scale;
                using (var db = new SolidBrush(dotColor))
                    g.FillEllipse(db, padX, (topH - dotSz) / 2f + 1f, dotSz, dotSz);

                DrawMiniPortDots(g, padX, topH, botH, scale, withLabelGap: true, theme);
                return;
            }

            Color totalColor = _state.TotalPowerW > 0.05 ? theme.GetPowerColor(_state.TotalPowerW) : theme.Accent;
            float sDot = 5f * scale;
            using (var db = new SolidBrush(totalColor))
                g.FillEllipse(db, padX, (topH - sDot) / 2f + 1f, sDot, sDot);

            DrawMiniPortDots(g, padX, topH, botH, scale, withLabelGap: false, theme);

            using var divPen = new Pen(dividerColor, 1f);
            if (tier == TaskbarFitTier.CompactGrid)
            {
                g.DrawLine(divPen, summaryW, 6f * scale, summaryW, height - 6f * scale);

                int gridX = summaryW + (int)Math.Round(5 * scale);
                int colW = (width - gridX - (int)Math.Round(4 * scale)) / 2;
                int rowH = height / 2;
                var items = _manager.Config.DisplayMode == TaskbarDisplayMode.FourPortGrid
                    ? _state.AllPorts.Select(p => (Port: p, IsHolding: false)).ToList()
                    : activePorts.Take(4).ToList();

                for (int i = 0; i < items.Count; i++)
                {
                    var (p, holding) = items[i];
                    int cx = gridX + (i % 2) * colW;
                    int cy = (i / 2) * rowH;
                    Color barC = !p.Enabled
                        ? theme.Danger
                        : (p.IsActive ? theme.GetPowerColor(p.PowerW, holding) : mutedText);
                    using var barBr = new SolidBrush(barC);
                    g.FillRectangle(barBr, cx, cy + 4f * scale, 2f * scale, rowH - 8f * scale);
                }
            }
            else if (tier == TaskbarFitTier.PowerBar)
            {
                int step = (int)Math.Round(54 * scale);
                int x = summaryW;
                foreach (var (p, holding) in activePorts)
                {
                    if (x < width - 4)
                        g.DrawLine(divPen, x, 6f * scale, x, height - 6f * scale);
                    if (p.PowerW > 0.05)
                    {
                        float barMaxW = step - 12f * scale;
                        float barW = barMaxW * (float)Math.Clamp(p.PowerW / 100.0, 0.14, 1.0);
                        using var lb = new SolidBrush(Color.FromArgb(180, theme.GetPowerColor(p.PowerW, holding)));
                        g.FillRectangle(lb, x + 6f * scale, height - 2.5f * scale, barW, 2f * scale);
                    }
                    x += step;
                }
            }
            else
            {
                int x = summaryW;
                foreach (var (p, holding) in activePorts)
                {
                    if (x < width - 4)
                        g.DrawLine(divPen, x, 6f * scale, x, height - 6f * scale);
                    if (p.PowerW > 0.05)
                    {
                        float barMaxW = slotW - 12f * scale;
                        float barW = barMaxW * (float)Math.Clamp(p.PowerW / 100.0, 0.12, 1.0);
                        using var lb = new SolidBrush(Color.FromArgb(175, theme.GetPowerColor(p.PowerW, holding)));
                        g.FillRectangle(lb, x + 6f * scale, height - 2.5f * scale, barW, 2f * scale);
                    }
                    x += slotW;
                }
            }
        });

        // Pass 2: Razor-sharp native ClearType text
        const int LeftFlags = CrispLayeredCanvas.DT_LEFT | CrispLayeredCanvas.DT_VCENTER | CrispLayeredCanvas.DT_SINGLELINE | CrispLayeredCanvas.DT_NOPREFIX;
        const int RightFlags = CrispLayeredCanvas.DT_RIGHT | CrispLayeredCanvas.DT_VCENTER | CrispLayeredCanvas.DT_SINGLELINE | CrispLayeredCanvas.DT_NOPREFIX;

        var lang = _manager.Config.Language;
        if (!_state.Connected)
        {
            string topText = _phase switch
            {
                ConnectionPhase.NotConfigured => "CUKTECH",
                ConnectionPhase.Connecting => AppStrings.Connecting(lang),
                ConnectionPhase.Reconnecting => AppStrings.Reconnecting(lang),
                _ => AppStrings.Disconnected(lang)
            };
            string subText = _phase switch
            {
                ConnectionPhase.NotConfigured => AppStrings.ClickToSetup(lang),
                ConnectionPhase.Connecting or ConnectionPhase.Reconnecting => "10 Ultra",
                _ => AppStrings.ClickToReconnect(lang)
            };
            int tx = padX + (int)Math.Round(11 * scale);
            canvas.DrawText(topText, _hFontMain, new Rectangle(tx, 1, width - tx - 4, topH), primaryText, LeftFlags);
            canvas.DrawText(subText, _hFontCompact, new Rectangle(tx, topH - 1, width - tx - 4, botH), mutedText, LeftFlags);
            return canvas;
        }

        if (tier == TaskbarFitTier.UltraCompact)
        {
            Color ultraClr = _state.TotalPowerW > 0.05 ? theme.GetPowerColor(_state.TotalPowerW) : primaryText;
            string ultraWatt = _state.TotalPowerW >= 100 ? $"{_state.TotalPowerW:0}W" : $"{_state.TotalPowerW:0.0}W";
            int tx = padX + (int)Math.Round(9 * scale);
            canvas.DrawText(ultraWatt, _hFontMain, new Rectangle(tx, 1, width - tx - 4, topH), ultraClr, LeftFlags);
            return canvas;
        }

        if ((_manager.Config.DisplayMode == TaskbarDisplayMode.DynamicCompact ||
             _manager.Config.DisplayMode == TaskbarDisplayMode.PowerBarOnly) &&
            activePorts.Count == 0)
        {
            int tx = padX + (int)Math.Round(9 * scale);
            canvas.DrawText("0.0W", _hFontMain, new Rectangle(tx, 1, width - tx - 4, topH), primaryText, LeftFlags);

            int curX = padX;
            int dotSz = (int)Math.Round(5 * scale);
            foreach (var p in _state.AllPorts)
            {
                curX += dotSz + (int)Math.Round(1.5f * scale);
                int lw = (int)Math.Round((p.Port.Length == 2 ? 15 : 10) * scale);
                canvas.DrawText(p.DisplayName, _hFontTiny, new Rectangle(curX, topH - 1, lw, botH), !p.Enabled ? theme.Danger : mutedText, LeftFlags);
                curX += lw + (int)Math.Round(2 * scale);
            }
            return canvas;
        }

        Color totalClr = _state.TotalPowerW > 0.05 ? theme.GetPowerColor(_state.TotalPowerW) : theme.Accent;
        string wattSummary = _state.TotalPowerW >= 100
            ? $"{_state.TotalPowerW:0}W"
            : $"{_state.TotalPowerW:0.0}W";
        int sumTextX = padX + (int)Math.Round(8 * scale);
        canvas.DrawText(wattSummary, _hFontMain, new Rectangle(sumTextX, 1, summaryW - sumTextX - 2, topH), totalClr, LeftFlags);

        if (tier == TaskbarFitTier.CompactGrid)
        {
            int gridX = summaryW + (int)Math.Round(5 * scale);
            int colW = (width - gridX - (int)Math.Round(4 * scale)) / 2;
            int rowH = height / 2;
            var items = _manager.Config.DisplayMode == TaskbarDisplayMode.FourPortGrid
                ? _state.AllPorts.Select(p => (Port: p, IsHolding: false)).ToList()
                : activePorts.Take(4).ToList();

            for (int i = 0; i < items.Count; i++)
            {
                var (p, holding) = items[i];
                int cx = gridX + (i % 2) * colW + (int)Math.Round(5 * scale);
                int cy = (i / 2) * rowH;
                int cw = colW - (int)Math.Round(7 * scale);

                string label = p.SharedC3A ? "3+A" : p.DisplayName;
                if (!p.Enabled)
                {
                    canvas.DrawText($"{label}  OFF", _hFontCompact, new Rectangle(cx, cy, cw, rowH), theme.Danger, LeftFlags);
                }
                else if (p.IsActive)
                {
                    string text = $"{label} {p.PowerW:0.0}W {p.VoltageV:0.0}V";
                    Color c = holding || p.PowerW <= 0.05 ? mutedText : primaryText;
                    canvas.DrawText(text, _hFontCompact, new Rectangle(cx, cy, cw, rowH), c, LeftFlags);
                }
                else
                {
                    canvas.DrawText($"{label}  --", _hFontCompact, new Rectangle(cx, cy, cw, rowH), mutedText, LeftFlags);
                }
            }
            return canvas;
        }

        if (tier == TaskbarFitTier.PowerBar)
        {
            int step = (int)Math.Round(54 * scale);
            int x = summaryW;
            foreach (var (p, holding) in activePorts)
            {
                Color accent = theme.GetPowerColor(p.PowerW, holding);
                Color valC = holding || p.PowerW <= 0.05 ? mutedText : primaryText;
                int innerX = x + (int)Math.Round(6 * scale);
                int innerW = step - (int)Math.Round(10 * scale);
                canvas.DrawText(p.DisplayName, _hFontCompact, new Rectangle(innerX, 1, innerW, topH), accent, LeftFlags);
                canvas.DrawText($"{p.PowerW:0.0}W", _hFontMain, new Rectangle(innerX, topH - 1, innerW, botH), valC, LeftFlags);
                x += step;
            }
            return canvas;
        }

        int slotX = summaryW;
        foreach (var (p, holding) in activePorts)
        {
            bool zeroDraw = p.PowerW <= 0.05;
            Color accent = zeroDraw ? theme.Accent : theme.GetPowerColor(p.PowerW, holding);
            Color wattClr = holding || zeroDraw ? mutedText : primaryText;
            Color vaClr = holding ? mutedText : (zeroDraw ? mutedText : vaText);

            int innerX = slotX + (int)Math.Round(6 * scale);
            int innerW = slotW - (int)Math.Round(12 * scale);

            string tag = p.SharedC3A ? "3+A" : p.DisplayName;
            string watt = $"{p.PowerW:0.0}W";
            string volt = $"{p.VoltageV:0.0}V";
            string amp = $"{p.CurrentA:0.0}A";

            var topRect = new Rectangle(innerX, 1, innerW, topH);
            var botRect = new Rectangle(innerX, topH - 1, innerW, botH);

            canvas.DrawText(tag, _hFontMain, topRect, accent, LeftFlags);
            canvas.DrawText(watt, _hFontMain, topRect, wattClr, RightFlags);
            canvas.DrawText(volt, _hFontVa, botRect, vaClr, LeftFlags);
            canvas.DrawText(amp, _hFontVa, botRect, vaClr, RightFlags);

            slotX += slotW;
        }

        return canvas;
    }

    private void DrawMiniPortDots(Graphics g, float x, float y, float rowH, float scale, bool withLabelGap, UiTheme theme)
    {
        float curX = x;
        float sz = 5f * scale;
        foreach (var p in _state.AllPorts)
        {
            Color pipColor;
            if (!p.Enabled)
                pipColor = theme.Danger;
            else if (p.IsActive)
                pipColor = p.PowerW > 0.05 ? theme.GetPowerColor(p.PowerW) : theme.Accent;
            else
                pipColor = theme.IsLight ? Color.FromArgb(95, 100, 116, 139) : Color.FromArgb(100, 148, 163, 184);

            using var b = new SolidBrush(pipColor);
            g.FillEllipse(b, curX, y + (rowH - sz) / 2f, sz, sz);

            if (withLabelGap)
            {
                float lw = (p.Port.Length == 2 ? 15f : 10f) * scale;
                curX += sz + 1.5f * scale + lw + 2f * scale;
            }
            else
            {
                curX += sz + 6f * scale;
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _syncTimer.Dispose();
            _animTimer.Dispose();
            _hoverTip.Dispose();
            ReleaseFonts();
            if (_attachedTaskbarHwnd != IntPtr.Zero && IsHandleCreated)
            {
                TaskbarHelper.DetachFromTaskbar(Handle);
                _attachedTaskbarHwnd = IntPtr.Zero;
            }
            if (_sharedTheme != IntPtr.Zero)
            {
                CrispLayeredCanvas.CloseSharedTheme(_sharedTheme);
                _sharedTheme = IntPtr.Zero;
            }
        }
        base.Dispose(disposing);
    }
}
