using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Cuktech.App.Services;
using Cuktech.Core.Config;
using Cuktech.Core.Device;

namespace Cuktech.App.UI;

/// <summary>
/// Frameless per-pixel alpha Win11 taskbar overlay supporting Mode C (Dynamic Compact),
/// Mode B (4-Port 2x2 Grid), and Mode A (Power Bar Only), with hysteresis, smooth width easing,
/// and user-customizable Light/Dark/System themes + Accent color presets.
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

    private float _currentWidth = 116f;
    private float _targetWidth = 116f;
    private int _currentHeight = 40;
    private TaskbarGeometry _lastGeom;
    private bool _hiddenByFullscreen;

    private bool _isDraggingOffset;
    private int _dragStartScreenX;
    private int _dragStartOffsetX;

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
        Size = new Size(120, 40);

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
        int tbH = Math.Max(36, _lastGeom.TaskbarRect.Height);
        return Math.Clamp(tbH / 48.0f, 0.85f, 2.0f);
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
        int h = Math.Max(32, _lastGeom.TaskbarRect.Height - (int)(8 * scale));
        var activePorts = GetVisibleActivePortsForModeC();

        if (!_state.Connected)
            return ((int)(120 * scale), h, false, activePorts);

        switch (_manager.Config.DisplayMode)
        {
            case TaskbarDisplayMode.PowerBarOnly:
            {
                int count = activePorts.Count;
                int w = count == 0
                    ? (int)(110 * scale)
                    : (int)((76 + count * 64) * scale);
                return (w, h, false, activePorts);
            }

            case TaskbarDisplayMode.FourPortGrid:
                return ((int)(324 * scale), h, true, activePorts);

            case TaskbarDisplayMode.DynamicCompact:
            default:
            {
                if (activePorts.Count == 0)
                    return ((int)(112 * scale), h, false, activePorts);

                int summaryW = (int)(74 * scale);
                int slotW = (int)(92 * scale);
                int desiredStripW = summaryW + activePorts.Count * slotW + (int)(8 * scale);

                bool useCompactGrid = activePorts.Count >= 3 && desiredStripW > _lastGeom.AvailableGapWidth;
                if (useCompactGrid)
                    return (summaryW + (int)(228 * scale), h, true, activePorts);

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
        int height = Math.Max(30, _currentHeight);
        float scale = GetScale();

        var tb = _lastGeom.TaskbarRect;
        var tray = _lastGeom.TrayRect;
        int y = tb.Top + (tb.Height - height) / 2;
        int x = _manager.Config.AnchorSide == TaskbarAnchorSide.TrayLeft
            ? tray.Left - _manager.Config.OffsetX - width
            : tb.Left + _manager.Config.OffsetX;

        x = Math.Clamp(x, tb.Left + 2, Math.Max(tb.Left + 2, tb.Right - width - 2));

        using var bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            DrawContent(g, width, height, scale, layout.UseCompactGrid, layout.ActivePorts);
        }

        ApplyBitmapToLayeredWindow(bmp, x, y);
    }

    private void DrawContent(
        Graphics g,
        int width,
        int height,
        float scale,
        bool useCompactGrid,
        List<(PortTelemetry Port, bool IsHolding)> activePorts)
    {
        var theme = UiTheme.Create(_manager.Config, forTaskbar: true);
        bool light = theme.IsLight;
        bool oppositeOfOs = light != _osLightTaskbar;

        // If user explicitly chose Dark on a Light taskbar (or vice versa), use a frosted solid pill for high contrast.
        // If matching the taskbar, blend seamlessly like a native Windows 11 taskbar widget.
        Color bgColor;
        Color borderColor;
        if (oppositeOfOs)
        {
            bgColor = light
                ? Color.FromArgb(_isHovered ? 242 : 225, 250, 252, 255)
                : Color.FromArgb(_isHovered ? 242 : 225, 24, 27, 35);
            borderColor = light
                ? Color.FromArgb(140, 200, 210, 224)
                : Color.FromArgb(140, 62, 70, 88);
        }
        else
        {
            bgColor = _isHovered
                ? (light ? Color.FromArgb(44, 0, 0, 0) : Color.FromArgb(36, 255, 255, 255))
                : (light ? Color.FromArgb(14, 0, 0, 0) : Color.FromArgb(14, 255, 255, 255));
            borderColor = _isHovered
                ? (light ? Color.FromArgb(48, 0, 0, 0) : Color.FromArgb(50, 255, 255, 255))
                : (light ? Color.FromArgb(24, 0, 0, 0) : Color.FromArgb(22, 255, 255, 255));
        }

        Color primaryText = light ? Color.FromArgb(248, 15, 23, 42) : Color.FromArgb(248, 243, 247, 255);
        Color secondaryText = light ? Color.FromArgb(205, 71, 85, 105) : Color.FromArgb(200, 174, 186, 206);
        Color dividerColor = light ? Color.FromArgb(42, 15, 23, 42) : Color.FromArgb(38, 255, 255, 255);

        float radius = 7f * scale;
        var pillRect = new RectangleF(0.5f, 0.5f, width - 1f, height - 1f);
        using (var path = FluentGraphics.CreateRoundedRect(pillRect, radius))
        using (var bgBrush = new SolidBrush(bgColor))
        using (var borderPen = new Pen(borderColor, 1f))
        {
            g.FillPath(bgBrush, path);
            g.DrawPath(borderPen, path);
        }

        using var clipPath = FluentGraphics.CreateRoundedRect(new RectangleF(1f, 1f, width - 2f, height - 2f), radius);
        g.SetClip(clipPath);

        using var boldUi = new Font("Segoe UI Semibold", 8.6f * scale, FontStyle.Bold, GraphicsUnit.Point);
        using var monoBold = new Font("Consolas", 8.7f * scale, FontStyle.Bold, GraphicsUnit.Point);
        using var monoSub = new Font("Consolas", 7.6f * scale, FontStyle.Regular, GraphicsUnit.Point);
        using var smallUi = new Font("Segoe UI", 7.4f * scale, FontStyle.Regular, GraphicsUnit.Point);

        if (!_state.Connected)
        {
            DrawDisconnectedPill(g, width, height, scale, boldUi, smallUi, primaryText, secondaryText, theme);
            return;
        }

        if (_manager.Config.DisplayMode == TaskbarDisplayMode.FourPortGrid)
        {
            DrawFourPortGridMode(g, width, height, scale, monoBold, monoSub, primaryText, secondaryText, dividerColor, theme);
            return;
        }

        if (_manager.Config.DisplayMode == TaskbarDisplayMode.PowerBarOnly)
        {
            DrawPowerBarOnlyMode(g, width, height, scale, monoBold, smallUi, primaryText, secondaryText, dividerColor, activePorts, theme);
            return;
        }

        // Mode C: Dynamic Compact
        if (activePorts.Count == 0)
        {
            DrawIdlePill(g, width, height, scale, monoBold, primaryText, secondaryText, theme);
            return;
        }

        float padX = 8f * scale;
        float summaryW = 72f * scale;
        DrawSummaryBlock(g, padX, 0, summaryW - padX, height, scale, monoBold, secondaryText, theme);

        float x = summaryW;
        using var divPen = new Pen(dividerColor, 1f);

        if (useCompactGrid)
        {
            g.DrawLine(divPen, x, 7f * scale, x, height - 7f * scale);
            x += 5f * scale;

            float colW = (width - x - 4f * scale) / 2f;
            float rowH = height / 2f;

            for (int i = 0; i < Math.Min(4, activePorts.Count); i++)
            {
                var (port, holding) = activePorts[i];
                int col = i % 2;
                int row = i / 2;
                float cellX = x + col * colW;
                float cellY = row * rowH;

                Color accent = port.PowerW > 0.05 ? theme.GetPowerColor(port.PowerW, holding) : theme.Accent;
                using var valBrush = new SolidBrush(holding || port.PowerW <= 0.05 ? secondaryText : primaryText);
                string label = port.SharedC3A ? "3A" : port.DisplayName;
                string line = $"{label,-2} {port.PowerW,4:0.0}W {port.VoltageV,4:0.0}V";
                var cellRect = new RectangleF(cellX + 3f * scale, cellY, colW - 4f * scale, rowH);
                using var sf = new StringFormat { LineAlignment = StringAlignment.Center };
                g.DrawString(line, monoSub, valBrush, cellRect, sf);

                using var tickBrush = new SolidBrush(accent);
                g.FillRectangle(tickBrush, cellX, cellY + 4f * scale, 2f * scale, rowH - 8f * scale);
            }
            return;
        }

        float slotW = 92f * scale;
        foreach (var (port, holding) in activePorts)
        {
            g.DrawLine(divPen, x, 7f * scale, x, height - 7f * scale);
            DrawPortDetailSlot(g, x + 6f * scale, 0, slotW - 11f * scale, height, scale, port, holding, monoBold, monoSub, primaryText, secondaryText, theme);
            x += slotW;
        }
    }

    private void DrawDisconnectedPill(
        Graphics g, int width, int height, float scale,
        Font boldFont, Font smallFont, Color primaryText, Color secondaryText, UiTheme theme)
    {
        Color dotColor = _phase switch
        {
            ConnectionPhase.Connecting or ConnectionPhase.Reconnecting => theme.Warning,
            ConnectionPhase.NotConfigured => theme.Accent,
            _ => theme.Danger
        };

        float dotSize = 7f * scale;
        using (var dotBrush = new SolidBrush(dotColor))
            g.FillEllipse(dotBrush, 10f * scale, (height - dotSize) / 2f, dotSize, dotSize);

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

        float topH = height * 0.52f;
        using var b1 = new SolidBrush(primaryText);
        using var b2 = new SolidBrush(secondaryText);
        using var sf = new StringFormat { LineAlignment = StringAlignment.Center };
        g.DrawString(topText, boldFont, b1, new RectangleF(22f * scale, 1f * scale, width - 26f * scale, topH), sf);
        g.DrawString(subText, smallFont, b2, new RectangleF(22f * scale, topH - 2f * scale, width - 26f * scale, height - topH), sf);
    }

    private void DrawIdlePill(
        Graphics g, int width, int height, float scale,
        Font monoBold, Color primaryText, Color secondaryText, UiTheme theme)
    {
        float topH = height * 0.52f;
        float dotSize = 6f * scale;
        Color dotColor = _state.MockMode ? Color.FromArgb(168, 85, 247) : theme.Success;
        using (var dotBrush = new SolidBrush(dotColor))
            g.FillEllipse(dotBrush, 9f * scale, (topH - dotSize) / 2f + 1f * scale, dotSize, dotSize);

        using var pBrush = new SolidBrush(primaryText);
        using var sf = new StringFormat { LineAlignment = StringAlignment.Center };
        g.DrawString("0.0W", monoBold, pBrush, new RectangleF(19f * scale, 1f * scale, width - 24f * scale, topH), sf);

        DrawMiniPortPips(g, 9f * scale, topH + 1f * scale, height - topH - 2f * scale, scale, showLabels: true, secondaryText, theme);
    }

    private void DrawSummaryBlock(
        Graphics g, float x, float y, float w, float h, float scale,
        Font monoBold, Color secondaryText, UiTheme theme)
    {
        float topH = h * 0.52f;
        Color totalColor = _state.TotalPowerW > 0.05 ? theme.GetPowerColor(_state.TotalPowerW) : theme.Accent;
        using var totalBrush = new SolidBrush(totalColor);

        string wattStr = _state.TotalPowerW >= 100
            ? $"{_state.TotalPowerW:0}W"
            : $"{_state.TotalPowerW:0.0}W";

        float dot = 5.5f * scale;
        using (var db = new SolidBrush(_state.MockMode ? Color.FromArgb(168, 85, 247) : totalColor))
            g.FillEllipse(db, x, y + (topH - dot) / 2f + 1f * scale, dot, dot);

        using var sf = new StringFormat { LineAlignment = StringAlignment.Center };
        g.DrawString(wattStr, monoBold, totalBrush, new RectangleF(x + 8.5f * scale, y + 1f * scale, w - 8.5f * scale, topH), sf);

        DrawMiniPortPips(g, x, y + topH + 1f * scale, h - topH - 2f * scale, scale, showLabels: false, secondaryText, theme);
    }

    private void DrawMiniPortPips(Graphics g, float x, float y, float rowH, float scale, bool showLabels, Color secondaryText, UiTheme theme)
    {
        var ports = _state.AllPorts;
        float curX = x;
        using var tinyFont = new Font("Segoe UI", 6.6f * scale, FontStyle.Regular, GraphicsUnit.Point);
        using var sf = new StringFormat { LineAlignment = StringAlignment.Center };

        foreach (var p in ports)
        {
            Color pipColor;
            if (!p.Enabled)
                pipColor = theme.Danger;
            else if (p.IsActive)
                pipColor = p.PowerW > 0.05 ? theme.GetPowerColor(p.PowerW) : theme.Accent;
            else
                pipColor = theme.IsLight ? Color.FromArgb(90, 100, 116, 139) : Color.FromArgb(95, 148, 163, 184);

            float sz = 5.5f * scale;
            using var b = new SolidBrush(pipColor);
            g.FillEllipse(b, curX, y + (rowH - sz) / 2f, sz, sz);
            curX += sz + (showLabels ? 2f * scale : 6.8f * scale);

            if (showLabels)
            {
                using var tb = new SolidBrush(!p.Enabled ? theme.Danger : secondaryText);
                float lw = (p.Port.Length == 2 ? 15f : 11f) * scale;
                g.DrawString(p.DisplayName, tinyFont, tb, new RectangleF(curX - 1f * scale, y, lw, rowH), sf);
                curX += lw;
            }
        }
    }

    private void DrawPortDetailSlot(
        Graphics g, float x, float y, float w, float h, float scale,
        PortTelemetry port, bool isHolding,
        Font monoBold, Font monoSub, Color primaryText, Color secondaryText, UiTheme theme)
    {
        bool lowZeroDraw = port.PowerW <= 0.05;
        Color accent = lowZeroDraw ? theme.Accent : theme.GetPowerColor(port.PowerW, isHolding);
        int alpha = isHolding ? 130 : (lowZeroDraw ? 185 : 255);

        float topH = h * 0.52f;
        float botH = h - topH;

        string tag = port.SharedC3A ? "3+A" : port.DisplayName;
        string watt = $"{port.PowerW:0.0}W";
        string va = $"{port.VoltageV:0.0}V {port.CurrentA:0.0}A";

        using var tagBrush = new SolidBrush(Color.FromArgb(alpha, accent));
        using var wattBrush = new SolidBrush(Color.FromArgb(alpha, lowZeroDraw ? secondaryText : primaryText));
        using var vaBrush = new SolidBrush(Color.FromArgb(isHolding ? 130 : 215, secondaryText));

        using var sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
        using var sfRight = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };

        var topRect = new RectangleF(x, y + 1f * scale, w, topH);
        var botRect = new RectangleF(x, y + topH - 1f * scale, w, botH);

        g.DrawString(tag, monoBold, tagBrush, topRect, sfLeft);
        g.DrawString(watt, monoBold, wattBrush, topRect, sfRight);
        g.DrawString(va, monoSub, vaBrush, botRect, sfLeft);
    }

    private void DrawFourPortGridMode(
        Graphics g, int width, int height, float scale,
        Font monoBold, Font monoSub, Color primaryText, Color secondaryText, Color dividerColor, UiTheme theme)
    {
        float summaryW = 68f * scale;
        DrawSummaryBlock(g, 8f * scale, 0, summaryW - 8f * scale, height, scale, monoBold, secondaryText, theme);

        using var divPen = new Pen(dividerColor, 1f);
        g.DrawLine(divPen, summaryW, 7f * scale, summaryW, height - 7f * scale);

        float x = summaryW + 5f * scale;
        float colW = (width - x - 4f * scale) / 2f;
        float rowH = height / 2f;

        var ports = _state.AllPorts;
        for (int i = 0; i < 4; i++)
        {
            var p = ports[i];
            int col = i % 2;
            int row = i / 2;
            float cx = x + col * colW;
            float cy = row * rowH;

            Color c = !p.Enabled
                ? theme.Danger
                : (p.IsActive ? (p.PowerW > 0.05 ? theme.GetPowerColor(p.PowerW) : theme.Accent) : secondaryText);

            string text = !p.Enabled
                ? $"{p.DisplayName,-2} OFF"
                : (p.IsActive ? $"{p.DisplayName,-2} {p.PowerW,4:0.0}W {p.VoltageV,4:0.0}V" : $"{p.DisplayName,-2}  --");

            using var br = new SolidBrush(p.IsActive && p.PowerW > 0.05 ? primaryText : c);
            using var sf = new StringFormat { LineAlignment = StringAlignment.Center };
            g.DrawString(text, monoSub, br, new RectangleF(cx + 3f * scale, cy, colW - 3f * scale, rowH), sf);

            using var barBr = new SolidBrush(c);
            g.FillRectangle(barBr, cx, cy + 4f * scale, 2f * scale, rowH - 8f * scale);
        }
    }

    private void DrawPowerBarOnlyMode(
        Graphics g, int width, int height, float scale,
        Font monoBold, Font smallFont, Color primaryText, Color secondaryText, Color dividerColor,
        List<(PortTelemetry Port, bool IsHolding)> activePorts, UiTheme theme)
    {
        if (activePorts.Count == 0)
        {
            DrawIdlePill(g, width, height, scale, monoBold, primaryText, secondaryText, theme);
            return;
        }

        float summaryW = 70f * scale;
        DrawSummaryBlock(g, 8f * scale, 0, summaryW - 8f * scale, height, scale, monoBold, secondaryText, theme);

        float x = summaryW;
        float topH = height * 0.48f;
        using var divPen = new Pen(dividerColor, 1f);
        using var sf = new StringFormat { LineAlignment = StringAlignment.Center };

        foreach (var (p, holding) in activePorts)
        {
            g.DrawLine(divPen, x, 7f * scale, x, height - 7f * scale);
            Color accent = p.PowerW > 0.05 ? theme.GetPowerColor(p.PowerW, holding) : theme.Accent;
            int alpha = holding ? 135 : 255;
            using var tb = new SolidBrush(Color.FromArgb(alpha, accent));
            using var wb = new SolidBrush(Color.FromArgb(alpha, primaryText));
            g.DrawString(p.DisplayName, smallFont, tb, new RectangleF(x + 6f * scale, 1f * scale, 54f * scale, topH), sf);
            g.DrawString($"{p.PowerW:0.0}W", monoBold, wb, new RectangleF(x + 6f * scale, topH - 1f * scale, 56f * scale, height - topH), sf);
            x += 62f * scale;
        }
    }

    private void ApplyBitmapToLayeredWindow(Bitmap bitmap, int x, int y)
    {
        IntPtr screenDc = TaskbarHelper.GetDC(IntPtr.Zero);
        IntPtr memDc = TaskbarHelper.CreateCompatibleDC(screenDc);
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;

        try
        {
            hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
            oldBitmap = TaskbarHelper.SelectObject(memDc, hBitmap);

            var size = new TaskbarHelper.SIZE(bitmap.Width, bitmap.Height);
            var pointSource = new TaskbarHelper.POINT(0, 0);
            var topPos = new TaskbarHelper.POINT(x, y);
            var blend = new TaskbarHelper.BLENDFUNCTION
            {
                BlendOp = TaskbarHelper.AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = TaskbarHelper.AC_SRC_ALPHA
            };

            TaskbarHelper.UpdateLayeredWindow(
                Handle,
                screenDc,
                ref topPos,
                ref size,
                memDc,
                ref pointSource,
                0,
                ref blend,
                TaskbarHelper.ULW_ALPHA);
        }
        finally
        {
            if (oldBitmap != IntPtr.Zero)
                TaskbarHelper.SelectObject(memDc, oldBitmap);
            if (hBitmap != IntPtr.Zero)
                TaskbarHelper.DeleteObject(hBitmap);
            TaskbarHelper.DeleteDC(memDc);
            TaskbarHelper.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _syncTimer.Dispose();
            _animTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
