using System.Drawing.Drawing2D;
using Cuktech.App.Services;
using Cuktech.Core.Config;
using Cuktech.Core.Device;

namespace Cuktech.App.UI;

/// <summary>
/// Frameless per-pixel alpha Win11 taskbar overlay using native UxTheme DrawThemeTextEx
/// for razor-sharp ClearType typography, larger high-contrast Voltage/Current readouts,
/// hysteresis, smooth width easing, and Light/Dark/Accent themes.
/// </summary>
public sealed class TaskbarOverlayForm : Form
{
    private static readonly TimeSpan PortCollapseGrace = TimeSpan.FromMilliseconds(2500);

    private readonly ChargerConnectionManager _manager;
    private readonly System.Windows.Forms.Timer _syncTimer;
    private readonly System.Windows.Forms.Timer _animTimer;

    private ChargerStateSnapshot _state;
    private ConnectionPhase _phase;
    private string _statusMessage = "";
    private bool _osLightTaskbar;
    private bool _isHovered;

    private readonly Dictionary<string, DateTime> _lastActiveUtc = new(StringComparer.OrdinalIgnoreCase);

    private float _currentWidth = 124f;
    private float _targetWidth = 124f;
    private int _currentHeight = 44;
    private TaskbarGeometry _lastGeom;
    private bool _hiddenByFullscreen;

    private bool _isDraggingOffset;
    private int _dragStartScreenX;
    private int _dragStartOffsetX;

    // Cached GDI HFONT handles per rounded scale bucket
    private int _cachedFontKey = -1;
    private IntPtr _hFontMain;
    private IntPtr _hFontVa;
    private IntPtr _hFontCompact;
    private IntPtr _hFontTiny;

    public event Action<Rectangle>? LeftClicked;
    public event Action<Point>? RightClicked;
    public event Action<int>? OffsetAdjusted;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= TaskbarHelper.WS_EX_LAYERED
                        | TaskbarHelper.WS_EX_TOOLWINDOW
                        | TaskbarHelper.WS_EX_NOACTIVATE
                        | TaskbarHelper.WS_EX_TOPMOST;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation => true;

    public TaskbarOverlayForm(ChargerConnectionManager manager)
    {
        _manager = manager;
        _state = manager.LatestState;
        _phase = manager.Phase;
        _statusMessage = manager.StatusMessage;
        _osLightTaskbar = TaskbarHelper.IsLightTaskbar();
        _lastGeom = TaskbarHelper.GetTaskbarGeometry();

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(124, 44);

        MouseEnter += (_, _) => { _isHovered = true; RenderNow(); };
        MouseLeave += (_, _) => { _isHovered = false; RenderNow(); };
        MouseDown += OnOverlayMouseDown;
        MouseMove += OnOverlayMouseMove;
        MouseUp += OnOverlayMouseUp;

        _syncTimer = new System.Windows.Forms.Timer { Interval = 250 };
        _syncTimer.Tick += (_, _) => SyncWithTaskbar();
        _syncTimer.Start();

        _animTimer = new System.Windows.Forms.Timer { Interval = 16 };
        _animTimer.Tick += (_, _) => StepAnimation();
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
            _dragStartScreenX = Cursor.Position.X;
            _dragStartOffsetX = _manager.Config.OffsetX;
            Capture = true;
            return;
        }

        if (e.Button == MouseButtons.Left)
            LeftClicked?.Invoke(Bounds);
        else if (e.Button == MouseButtons.Right)
            RightClicked?.Invoke(Cursor.Position);
    }

    private void OnOverlayMouseMove(object? sender, MouseEventArgs e)
    {
        if (!_isDraggingOffset) return;
        int dx = Cursor.Position.X - _dragStartScreenX;
        int sign = _manager.Config.AnchorSide == TaskbarAnchorSide.TrayLeft ? -1 : 1;
        int newOffset = Math.Clamp(_dragStartOffsetX + dx * sign, 0, 800);
        if (newOffset != _manager.Config.OffsetX)
        {
            _manager.Config.OffsetX = newOffset;
            RenderNow();
        }
    }

    private void OnOverlayMouseUp(object? sender, MouseEventArgs e)
    {
        if (_isDraggingOffset)
        {
            _isDraggingOffset = false;
            Capture = false;
            OffsetAdjusted?.Invoke(_manager.Config.OffsetX);
        }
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

        RenderNow();
    }

    public void ApplyConfigChanges()
    {
        if (InvokeRequired)
        {
            BeginInvoke(ApplyConfigChanges);
            return;
        }

        SyncWithTaskbar();
        RenderNow();
    }

    private void SyncWithTaskbar()
    {
        if (IsDisposed) return;

        bool shouldShow = _manager.Config.ShowTaskbarOverlay;
        _lastGeom = TaskbarHelper.GetTaskbarGeometry();
        _osLightTaskbar = TaskbarHelper.IsLightTaskbar();

        bool fullscreenHidden = _manager.Config.HideInFullscreen && TaskbarHelper.IsFullscreenAppActive();
        _hiddenByFullscreen = fullscreenHidden;

        if (!shouldShow || fullscreenHidden || _lastGeom.IsAutoHidden)
        {
            if (Visible) Hide();
            return;
        }

        if (!Visible)
            Show();

        RenderNow();

        TaskbarHelper.SetWindowPos(
            Handle,
            TaskbarHelper.HWND_TOPMOST,
            0, 0, 0, 0,
            TaskbarHelper.SWP_NOMOVE | TaskbarHelper.SWP_NOSIZE | TaskbarHelper.SWP_NOACTIVATE);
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

        // Matched to native Windows 11 taskbar clock (~9pt = 12px @100% / 15px @125%)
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
            }
        }

        return list;
    }

    private (int Width, int Height, bool UseCompactGrid, List<(PortTelemetry Port, bool IsHolding)> ActivePorts) ComputeLayout()
    {
        float scale = GetScale();
        int h = Math.Max(34, _lastGeom.TaskbarRect.Height - (int)Math.Round(6 * scale));
        var activePorts = GetVisibleActivePortsForModeC();

        if (!_state.Connected)
            return ((int)Math.Round(104 * scale), h, false, activePorts);

        switch (_manager.Config.DisplayMode)
        {
            case TaskbarDisplayMode.PowerBarOnly:
            {
                int count = activePorts.Count;
                int w = count == 0
                    ? (int)Math.Round(102 * scale)
                    : (int)Math.Round((64 + count * 54) * scale);
                return (w, h, false, activePorts);
            }

            case TaskbarDisplayMode.FourPortGrid:
                return ((int)Math.Round(292 * scale), h, true, activePorts);

            case TaskbarDisplayMode.DynamicCompact:
            default:
            {
                if (activePorts.Count == 0)
                    return ((int)Math.Round(102 * scale), h, false, activePorts);

                int summaryW = (int)Math.Round(62 * scale);
                int slotW = (int)Math.Round(84 * scale);
                int desiredStripW = summaryW + activePorts.Count * slotW + (int)Math.Round(2 * scale);

                bool useCompactGrid = activePorts.Count >= 3 && desiredStripW > _lastGeom.AvailableGapWidth;
                if (useCompactGrid)
                    return (summaryW + (int)Math.Round(228 * scale), h, true, activePorts);

                return (desiredStripW, h, false, activePorts);
            }
        }
    }

    private void StepAnimation()
    {
        float diff = _targetWidth - _currentWidth;
        if (Math.Abs(diff) < 0.75f)
        {
            _currentWidth = _targetWidth;
            _animTimer.Stop();
        }
        else
        {
            _currentWidth += diff * 0.28f;
        }
        PaintLayeredFrame();
    }

    private void RenderNow()
    {
        if (IsDisposed || !IsHandleCreated || !Visible || _hiddenByFullscreen)
            return;

        var layout = ComputeLayout();
        _targetWidth = layout.Width;
        _currentHeight = layout.Height;

        if (Math.Abs(_targetWidth - _currentWidth) > 1.0f)
        {
            if (!_animTimer.Enabled)
                _animTimer.Start();
        }
        else
        {
            _currentWidth = _targetWidth;
        }

        PaintLayeredFrame();
    }

    private void PaintLayeredFrame()
    {
        if (IsDisposed || !IsHandleCreated) return;

        var layout = ComputeLayout();
        int width = Math.Max(80, (int)Math.Round(_currentWidth));
        int height = Math.Max(34, _currentHeight);
        float scale = GetScale();

        var tb = _lastGeom.TaskbarRect;
        var tray = _lastGeom.TrayRect;
        int y = tb.Top + (tb.Height - height) / 2;
        int x = _manager.Config.AnchorSide == TaskbarAnchorSide.TrayLeft
            ? tray.Left - _manager.Config.OffsetX - width
            : tb.Left + _manager.Config.OffsetX;

        x = Math.Clamp(x, tb.Left + 2, Math.Max(tb.Left + 2, tb.Right - width - 2));

        using var canvas = RenderToCanvas(width, height, scale, layout.UseCompactGrid, layout.ActivePorts);
        canvas.CommitToLayeredWindow(Handle, x, y);
    }

    /// <summary>
    /// Diagnostic helper to render the exact layered taskbar surface onto a simulated taskbar color.
    /// </summary>
    public Bitmap RenderPreviewOnBackdrop(Color taskbarBackdrop, bool simulatedOsLightTaskbar, int taskbarHeight = 60)
    {
        _osLightTaskbar = simulatedOsLightTaskbar;
        _lastGeom = new TaskbarGeometry(
            new Rectangle(0, 0, 2560, taskbarHeight),
            new Rectangle(2300, 0, 260, taskbarHeight),
            700,
            true,
            false);

        var layout = ComputeLayout();
        using var canvas = RenderToCanvas(layout.Width, layout.Height, GetScale(), layout.UseCompactGrid, layout.ActivePorts);
        return canvas.CompositePreviewOn(taskbarBackdrop);
    }

    private CrispLayeredCanvas RenderToCanvas(
        int width,
        int height,
        float scale,
        bool useCompactGrid,
        List<(PortTelemetry Port, bool IsHolding)> activePorts)
    {
        EnsureFonts(scale);

        var theme = UiTheme.Create(_manager.Config, forTaskbar: true);
        bool light = theme.IsLight;
        bool oppositeOfOs = light != _osLightTaskbar;

        Color bgColor;
        Color borderColor;
        if (oppositeOfOs)
        {
            bgColor = light
                ? Color.FromArgb(_isHovered ? 245 : 230, 250, 252, 255)
                : Color.FromArgb(_isHovered ? 245 : 230, 24, 27, 35);
            borderColor = light
                ? Color.FromArgb(150, 195, 206, 222)
                : Color.FromArgb(150, 62, 70, 88);
        }
        else
        {
            bgColor = _isHovered
                ? (light ? Color.FromArgb(46, 0, 0, 0) : Color.FromArgb(38, 255, 255, 255))
                : (light ? Color.FromArgb(16, 0, 0, 0) : Color.FromArgb(16, 255, 255, 255));
            borderColor = _isHovered
                ? (light ? Color.FromArgb(52, 0, 0, 0) : Color.FromArgb(54, 255, 255, 255))
                : (light ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(24, 255, 255, 255));
        }

        // High-contrast crisp foreground colors (matches Win11 native taskbar clock readability)
        Color primaryText = light ? Color.FromArgb(11, 18, 32) : Color.FromArgb(255, 255, 255);
        Color vaText = light ? Color.FromArgb(30, 41, 59) : Color.FromArgb(226, 232, 240);
        Color mutedText = light ? Color.FromArgb(90, 104, 124) : Color.FromArgb(156, 168, 188);
        Color dividerColor = light ? Color.FromArgb(46, 15, 23, 42) : Color.FromArgb(42, 255, 255, 255);

        int padX = (int)Math.Round(7 * scale);
        int summaryW = (int)Math.Round(62 * scale);
        int slotW = (int)Math.Round(84 * scale);
        int topH = height / 2;
        int botH = height - topH;

        var canvas = new CrispLayeredCanvas(width, height, IsHandleCreated ? Handle : IntPtr.Zero);

        // Pass 1: Draw smooth vector pill, dividers, and status dots with GDI+
        canvas.DrawShapes(g =>
        {
            float radius = 7f * scale;
            var pillRect = new RectangleF(0.5f, 0.5f, width - 1.5f, height - 1.5f);
            using (var path = FluentGraphics.CreateRoundedRect(pillRect, radius))
            using (var bgBrush = new SolidBrush(bgColor))
            using (var borderPen = new Pen(borderColor, 1f))
            {
                g.FillPath(bgBrush, path);
                g.DrawPath(borderPen, path);
            }

            if (!_state.Connected)
            {
                Color dotColor = _phase switch
                {
                    ConnectionPhase.Connecting or ConnectionPhase.Reconnecting => theme.Warning,
                    ConnectionPhase.NotConfigured => theme.Accent,
                    _ => theme.Danger
                };
                float dotSz = 7f * scale;
                using var db = new SolidBrush(dotColor);
                g.FillEllipse(db, padX, (height - dotSz) / 2f, dotSz, dotSz);
                return;
            }

            if (_manager.Config.DisplayMode == TaskbarDisplayMode.DynamicCompact && activePorts.Count == 0 ||
                _manager.Config.DisplayMode == TaskbarDisplayMode.PowerBarOnly && activePorts.Count == 0)
            {
                Color dotColor = _state.MockMode ? Color.FromArgb(168, 85, 247) : theme.Success;
                float dotSz = 6.5f * scale;
                using (var db = new SolidBrush(dotColor))
                    g.FillEllipse(db, padX, (topH - dotSz) / 2f + 1f, dotSz, dotSz);

                DrawMiniPortDots(g, padX, topH, botH, scale, withLabelGap: true, theme);
                return;
            }

            // Summary block dot + 4 mini status dots
            Color totalColor = _state.TotalPowerW > 0.05 ? theme.GetPowerColor(_state.TotalPowerW) : theme.Accent;
            float sDot = 5f * scale;
            using (var db = new SolidBrush(_state.MockMode ? Color.FromArgb(168, 85, 247) : totalColor))
                g.FillEllipse(db, padX, (topH - sDot) / 2f + 1f, sDot, sDot);

            DrawMiniPortDots(g, padX, topH, botH, scale, withLabelGap: false, theme);

            using var divPen = new Pen(dividerColor, 1f);
            if (_manager.Config.DisplayMode == TaskbarDisplayMode.FourPortGrid || useCompactGrid)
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
                        : (p.IsActive ? (p.PowerW > 0.05 ? theme.GetPowerColor(p.PowerW, holding) : theme.Accent) : mutedText);
                    using var barBr = new SolidBrush(barC);
                    g.FillRectangle(barBr, cx, cy + 4f * scale, 2f * scale, rowH - 8f * scale);
                }
            }
            else if (_manager.Config.DisplayMode == TaskbarDisplayMode.PowerBarOnly)
            {
                int step = (int)Math.Round(54 * scale);
                int x = summaryW;
                foreach (var _ in activePorts)
                {
                    g.DrawLine(divPen, x, 6f * scale, x, height - 6f * scale);
                    x += step;
                }
            }
            else
            {
                int x = summaryW;
                foreach (var _ in activePorts)
                {
                    g.DrawLine(divPen, x, 6f * scale, x, height - 6f * scale);
                    x += slotW;
                }
            }
        });

        // Pass 2: Draw razor-sharp native ClearType text via UxTheme DrawThemeTextEx
        const int LeftFlags = CrispLayeredCanvas.DT_LEFT | CrispLayeredCanvas.DT_VCENTER | CrispLayeredCanvas.DT_SINGLELINE | CrispLayeredCanvas.DT_NOPREFIX;
        const int RightFlags = CrispLayeredCanvas.DT_RIGHT | CrispLayeredCanvas.DT_VCENTER | CrispLayeredCanvas.DT_SINGLELINE | CrispLayeredCanvas.DT_NOPREFIX;

        if (!_state.Connected)
        {
            string topText = _phase switch
            {
                ConnectionPhase.NotConfigured => "CUKTECH",
                ConnectionPhase.Connecting => "連線中…",
                ConnectionPhase.Reconnecting => "重連中…",
                _ => "未連線"
            };
            string subText = _phase switch
            {
                ConnectionPhase.NotConfigured => "點擊設定",
                ConnectionPhase.Connecting or ConnectionPhase.Reconnecting => "10 Ultra",
                _ => "點擊重連"
            };
            int tx = padX + (int)Math.Round(12 * scale);
            canvas.DrawText(topText, _hFontMain, new Rectangle(tx, 1, width - tx - 4, topH), primaryText, LeftFlags);
            canvas.DrawText(subText, _hFontCompact, new Rectangle(tx, topH - 1, width - tx - 4, botH), mutedText, LeftFlags);
            return canvas;
        }

        // Idle (0 active ports)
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

        // Summary total power readout
        Color totalClr = _state.TotalPowerW > 0.05 ? theme.GetPowerColor(_state.TotalPowerW) : theme.Accent;
        string wattSummary = _state.TotalPowerW >= 100
            ? $"{_state.TotalPowerW:0}W"
            : $"{_state.TotalPowerW:0.0}W";
        int sumTextX = padX + (int)Math.Round(8 * scale);
        canvas.DrawText(wattSummary, _hFontMain, new Rectangle(sumTextX, 1, summaryW - sumTextX - 2, topH), totalClr, LeftFlags);

        if (_manager.Config.DisplayMode == TaskbarDisplayMode.FourPortGrid || useCompactGrid)
        {
            int gridX = summaryW + (int)Math.Round(6 * scale);
            int colW = (width - gridX - (int)Math.Round(4 * scale)) / 2;
            int rowH = height / 2;
            var items = _manager.Config.DisplayMode == TaskbarDisplayMode.FourPortGrid
                ? _state.AllPorts.Select(p => (Port: p, IsHolding: false)).ToList()
                : activePorts.Take(4).ToList();

            for (int i = 0; i < items.Count; i++)
            {
                var (p, holding) = items[i];
                int cx = gridX + (i % 2) * colW + (int)Math.Round(6 * scale);
                int cy = (i / 2) * rowH;
                int cw = colW - (int)Math.Round(8 * scale);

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

        if (_manager.Config.DisplayMode == TaskbarDisplayMode.PowerBarOnly)
        {
            int step = (int)Math.Round(54 * scale);
            int x = summaryW;
            foreach (var (p, holding) in activePorts)
            {
                Color accent = p.PowerW > 0.05 ? theme.GetPowerColor(p.PowerW, holding) : theme.Accent;
                Color valC = holding || p.PowerW <= 0.05 ? mutedText : primaryText;
                int innerX = x + (int)Math.Round(6 * scale);
                int innerW = step - (int)Math.Round(10 * scale);
                canvas.DrawText(p.DisplayName, _hFontCompact, new Rectangle(innerX, 1, innerW, topH), accent, LeftFlags);
                canvas.DrawText($"{p.PowerW:0.0}W", _hFontMain, new Rectangle(innerX, topH - 1, innerW, botH), valC, LeftFlags);
                x += step;
            }
            return canvas;
        }

        // Mode C Detail Strip: compact crisp 2-line slot per active port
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
            ReleaseFonts();
        }
        base.Dispose(disposing);
    }
}
