using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Cuktech.App.Services;
using Cuktech.Core.Config;
using Cuktech.Core.Device;

namespace Cuktech.App.UI;

/// <summary>
/// Modern Windows 11 Fluent Flyout dashboard with DPI-safe zero-overlap layout,
/// live Light/Dark/Accent theme support, rounded cards, and custom Fluent toggle switches.
/// </summary>
public sealed class FlyoutDashboardForm : Form
{
    private readonly ChargerConnectionManager _manager;
    private readonly Action _openSettings;
    private readonly Action<AppThemeMode> _onQuickThemeChanged;

    private UiTheme _theme;
    private bool _pinned;
    private bool _suppressControlEvents;
    private ChargerStateSnapshot _state;
    private ConnectionPhase _phase;
    private string _statusMessage;

    private readonly TableLayoutPanel _root;
    private readonly Label _titleLabel;
    private readonly Label _statusBadge;
    private readonly FluentPillButton _themeBtn;
    private readonly FluentPillButton _refreshBtn;
    private readonly FluentPillButton _pinBtn;
    private readonly FluentPillButton _settingsBtn;

    private readonly FluentCard _heroCard;
    private readonly Label _totalPowerLabel;
    private readonly Label _totalMetaLabel;
    private readonly SparklinePanel _sparkline;

    private readonly Dictionary<string, PortCardPanel> _portCards = new(StringComparer.OrdinalIgnoreCase);

    private readonly FluentCard _sceneCard;
    private readonly Label _sceneTitle;
    private readonly Dictionary<SceneMode, FluentPillButton> _sceneButtons = new();

    private readonly FluentCard _auxCard;
    private readonly Label _screenLbl;
    private readonly FluentPillButton _screenTimeoutBtn;
    private readonly ContextMenuStrip _screenTimeoutMenu;
    private readonly Label _usbALbl;
    private readonly FluentToggleSwitch _usbATrickleToggle;
    private readonly Label _idleOffLbl;
    private readonly FluentToggleSwitch _idleScreenOffToggle;
    private readonly Label _dirLockLbl;
    private readonly FluentToggleSwitch _dirLockToggle;

    private readonly TableLayoutPanel _footerPanel;
    private readonly Label _footerLabel;
    private readonly FluentPillButton _reconnectBtn;
    private readonly ToolTip _toolTip = new();
    private string? _activeError;
    private string? _availableUpdateTag;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // WS_EX_COMPOSITED double-buffers the entire window tree atomically -> zero text flicker
            cp.ExStyle |= 0x02000000;
            return cp;
        }
    }

    public FlyoutDashboardForm(
        ChargerConnectionManager manager,
        Action openSettings,
        Action<AppThemeMode> onQuickThemeChanged)
    {
        _manager = manager;
        _openSettings = openSettings;
        _onQuickThemeChanged = onQuickThemeChanged;
        _state = manager.LatestState;
        _phase = manager.Phase;
        _statusMessage = manager.StatusMessage;
        _theme = UiTheme.Create(manager.Config, forTaskbar: false);

        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Font = new Font("Segoe UI", 9f);
        DoubleBuffered = true;
        Padding = new Padding(14);

        Deactivate += (_, _) =>
        {
            if (!_pinned && Visible)
                Hide();
        };

        _root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 6,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        // ══════════ Row 0: Header ══════════
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
            BackColor = Color.Transparent
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var titleStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            BackColor = Color.Transparent
        };
        _titleLabel = new Label
        {
            Text = "CUKTECH 10 Ultra",
            Font = new Font("Segoe UI Semibold", 11.5f, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 2)
        };
        _statusBadge = new Label
        {
            Text = "準備中…",
            Font = new Font("Segoe UI", 8.2f),
            AutoSize = true,
            Margin = Padding.Empty
        };
        titleStack.Controls.Add(_titleLabel, 0, 0);
        titleStack.Controls.Add(_statusBadge, 0, 1);

        var actionFlow = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(4, 2, 0, 0),
            BackColor = Color.Transparent
        };

        _themeBtn = CreateIconPill("◐");
        _themeBtn.Click += (_, _) => CycleTheme();

        _refreshBtn = CreateIconPill("↻");
        _refreshBtn.Click += async (_, _) => await _manager.RefreshNowAsync();

        _pinBtn = CreateIconPill("📌");
        _pinBtn.Click += (_, _) =>
        {
            _pinned = !_pinned;
            _pinBtn.Selected = _pinned;
        };

        _settingsBtn = CreateIconPill("⚙");
        _settingsBtn.Click += (_, _) => { Hide(); _openSettings(); };

        actionFlow.Controls.AddRange([_themeBtn, _refreshBtn, _pinBtn, _settingsBtn]);
        header.Controls.Add(titleStack, 0, 0);
        header.Controls.Add(actionFlow, 1, 0);

        // ══════════ Row 1: Hero Total Power + Sparkline Card ══════════
        _heroCard = new FluentCard
        {
            Dock = DockStyle.Fill,
            Height = 104,
            CornerRadius = 12,
            Padding = new Padding(14, 10, 12, 10),
            Margin = new Padding(0, 0, 0, 10)
        };

        var heroGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            BackColor = Color.Transparent
        };
        heroGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48f));
        heroGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52f));
        heroGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var totalStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            BackColor = Color.Transparent
        };
        totalStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        totalStack.RowStyles.Add(new RowStyle(SizeType.Percent, 64f));
        totalStack.RowStyles.Add(new RowStyle(SizeType.Percent, 36f));

        _totalPowerLabel = new Label
        {
            Text = "0.0 W",
            Font = new Font("Consolas", 21f, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.BottomLeft,
            AutoEllipsis = true,
            Margin = Padding.Empty
        };
        _totalMetaLabel = new Label
        {
            Text = "待機中 · 0 口輸出",
            Font = new Font("Segoe UI", 8.4f),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.TopLeft,
            AutoEllipsis = true,
            Margin = new Padding(2, 4, 0, 0)
        };
        totalStack.Controls.Add(_totalPowerLabel, 0, 0);
        totalStack.Controls.Add(_totalMetaLabel, 0, 1);

        _sparkline = new SparklinePanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(6, 2, 2, 2)
        };

        heroGrid.Controls.Add(totalStack, 0, 0);
        heroGrid.Controls.Add(_sparkline, 1, 0);
        _heroCard.Controls.Add(heroGrid);

        // ══════════ Row 2: 4 Port Cards (2x2 Grid) ══════════
        var portsGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 2,
            Margin = new Padding(0, 0, 0, 10),
            BackColor = Color.Transparent
        };
        portsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        portsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        portsGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        portsGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        string[] portOrder = ["c1", "c2", "c3", "a"];
        for (int i = 0; i < 4; i++)
        {
            string portKey = portOrder[i];
            var card = new PortCardPanel(portKey, _toolTip);
            card.Margin = new Padding(i % 2 == 0 ? 0 : 5, i < 2 ? 0 : 5, i % 2 == 0 ? 5 : 0, i < 2 ? 5 : 0);
            card.PowerToggled += async (p, newState) => await _manager.SetPortEnabledAsync(p, newState);
            card.TimerSelected += async (p, minutes) => await _manager.SetPortTimerAsync(p, minutes);
            card.ProtocolsUpdated += async next => await _manager.SetProtocolSwitchesV2Async(next);
            _portCards[portKey] = card;
            portsGrid.Controls.Add(card, i % 2, i / 2);
        }

        // ══════════ Row 3: Scene Mode Segmented Card ══════════
        _sceneCard = new FluentCard
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            CornerRadius = 11,
            Padding = new Padding(12, 9, 12, 11),
            Margin = new Padding(0, 0, 0, 10)
        };

        var sceneStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };

        _sceneTitle = new Label
        {
            Text = "功率分配模式",
            Font = new Font("Segoe UI Semibold", 8.3f, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 7)
        };

        var sceneBtnsGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 31,
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty,
            BackColor = Color.Transparent
        };
        for (int i = 0; i < 4; i++)
            sceneBtnsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

        SceneMode[] modes = [SceneMode.AiSmart, SceneMode.DigitalEco, SceneMode.TurboSingle, SceneMode.Balanced];
        for (int i = 0; i < modes.Length; i++)
        {
            var m = modes[i];
            var btn = new FluentPillButton
            {
                Text = ChargerCodecs.SceneModeLabel(m),
                Dock = DockStyle.Fill,
                CornerRadius = 7,
                Font = new Font("Segoe UI Semibold", 8.3f, FontStyle.Bold),
                Margin = new Padding(i == 0 ? 0 : 3, 0, i == 3 ? 0 : 3, 0)
            };
            btn.Click += async (_, _) => await _manager.SetSceneModeAsync(m);
            _sceneButtons[m] = btn;
            sceneBtnsGrid.Controls.Add(btn, i, 0);
        }

        sceneStack.Controls.Add(_sceneTitle, 0, 0);
        sceneStack.Controls.Add(sceneBtnsGrid, 0, 1);
        _sceneCard.Controls.Add(sceneStack);

        // ══════════ Row 4: Auxiliary & Screen Controls Card (Zero Overlap 2x2 Table) ══════════
        _auxCard = new FluentCard
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            CornerRadius = 11,
            Padding = new Padding(12, 8, 12, 8),
            Margin = Padding.Empty
        };

        var auxGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        auxGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        auxGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        auxGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        auxGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));

        // Cell (0,0): Screen Timeout modern pill dropdown
        _screenTimeoutMenu = new ContextMenuStrip();
        RebuildScreenTimeoutMenu();

        _screenLbl = new Label
        {
            Text = "螢幕熄屏",
            Font = new Font("Segoe UI", 8.6f),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _screenTimeoutBtn = new FluentPillButton
        {
            Text = "5 分鐘 ▾",
            Size = new Size(86, 26),
            CornerRadius = 7,
            Font = new Font("Segoe UI Semibold", 8.2f, FontStyle.Bold),
            Anchor = AnchorStyles.Right
        };
        _screenTimeoutBtn.Click += (_, _) => _screenTimeoutMenu.Show(_screenTimeoutBtn, new Point(0, _screenTimeoutBtn.Height + 2));

        var cellScreen = CreateRowPair(_screenLbl, _screenTimeoutBtn, rightPad: 10);

        // Cell (0,1): USB-A Trickle
        _usbALbl = new Label
        {
            Text = "USB-A 小電流",
            Font = new Font("Segoe UI", 8.6f),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _usbATrickleToggle = new FluentToggleSwitch { Size = new Size(38, 20), Anchor = AnchorStyles.Right };
        _usbATrickleToggle.ToggledByUser += async (_, _) =>
        {
            if (!_suppressControlEvents)
                await _manager.SetUsbAAlwaysOnAsync(_usbATrickleToggle.Checked);
        };
        var cellUsbA = CreateRowPair(_usbALbl, _usbATrickleToggle, leftPad: 10);

        // Cell (1,0): Idle Screen Off
        _idleOffLbl = new Label
        {
            Text = "空閒熄屏",
            Font = new Font("Segoe UI", 8.6f),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _idleScreenOffToggle = new FluentToggleSwitch { Size = new Size(38, 20), Anchor = AnchorStyles.Right };
        _idleScreenOffToggle.ToggledByUser += async (_, _) =>
        {
            if (!_suppressControlEvents)
                await _manager.SetScreenOffWhileIdleAsync(_idleScreenOffToggle.Checked);
        };
        var cellIdle = CreateRowPair(_idleOffLbl, _idleScreenOffToggle, rightPad: 10);

        // Cell (1,1): Direction Lock
        _dirLockLbl = new Label
        {
            Text = "方向鎖定",
            Font = new Font("Segoe UI", 8.6f),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _dirLockToggle = new FluentToggleSwitch { Size = new Size(38, 20), Anchor = AnchorStyles.Right };
        _dirLockToggle.ToggledByUser += async (_, _) =>
        {
            if (!_suppressControlEvents)
                await _manager.SetScreenDirectionLockAsync(_dirLockToggle.Checked);
        };
        var cellDir = CreateRowPair(_dirLockLbl, _dirLockToggle, leftPad: 10);

        auxGrid.Controls.Add(cellScreen, 0, 0);
        auxGrid.Controls.Add(cellUsbA, 1, 0);
        auxGrid.Controls.Add(cellIdle, 0, 1);
        auxGrid.Controls.Add(cellDir, 1, 1);
        _auxCard.Controls.Add(auxGrid);

        // ══════════ Row 5: Conditional Footer (only shown on disconnect or error) ══════════
        _footerPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 34,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 8, 0, 0),
            BackColor = Color.Transparent,
            Visible = false
        };
        _footerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _footerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _footerLabel = new Label
        {
            Text = "",
            Font = new Font("Segoe UI", 8.2f),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        _reconnectBtn = new FluentPillButton
        {
            Text = "重新連線",
            Size = new Size(76, 26),
            CornerRadius = 7,
            Font = new Font("Segoe UI Semibold", 8.1f, FontStyle.Bold),
            Margin = new Padding(8, 3, 0, 0)
        };
        _reconnectBtn.Click += (_, _) =>
        {
            _activeError = null;
            _manager.ReconnectNow();
        };

        _footerPanel.Controls.Add(_footerLabel, 0, 0);
        _footerPanel.Controls.Add(_reconnectBtn, 1, 0);

        _root.Controls.Add(header, 0, 0);
        _root.Controls.Add(_heroCard, 0, 1);
        _root.Controls.Add(portsGrid, 0, 2);
        _root.Controls.Add(_sceneCard, 0, 3);
        _root.Controls.Add(_auxCard, 0, 4);
        _root.Controls.Add(_footerPanel, 0, 5);

        Controls.Add(_root);
        ClientSize = new Size(444, 600);

        ApplyLanguage();
        ApplyTheme(_theme);
        ApplyStateToUi();
        SyncAutoHeight();
    }

    private void RebuildScreenTimeoutMenu()
    {
        var l = _manager.Config.Language;
        _screenTimeoutMenu.Items.Clear();
        ScreenTimeout[] timeouts = [ScreenTimeout.Min1, ScreenTimeout.Min5, ScreenTimeout.Min10, ScreenTimeout.Min30, ScreenTimeout.AlwaysOn];
        foreach (var val in timeouts)
        {
            var mi = new ToolStripMenuItem(AppStrings.ScreenTimeoutLabel(l, val));
            mi.Click += async (_, _) => await _manager.SetScreenTimeoutAsync(val);
            _screenTimeoutMenu.Items.Add(mi);
        }
    }

    private void ApplyLanguage()
    {
        var l = _manager.Config.Language;
        _toolTip.SetToolTip(_themeBtn, AppStrings.TipSwitchTheme(l));
        _toolTip.SetToolTip(_refreshBtn, AppStrings.TipRefresh(l));
        _toolTip.SetToolTip(_pinBtn, AppStrings.TipPin(l));
        _toolTip.SetToolTip(_settingsBtn, string.IsNullOrWhiteSpace(_availableUpdateTag)
            ? AppStrings.TipSettings(l)
            : AppStrings.TipSettingsUpdate(l, _availableUpdateTag));

        _sceneTitle.Text = AppStrings.SceneModeTitle(l);
        foreach (var kv in _sceneButtons)
            kv.Value.Text = AppStrings.SceneModeLabel(l, kv.Key);

        _screenLbl.Text = AppStrings.ScreenTimeoutLbl(l);
        _usbALbl.Text = AppStrings.UsbATrickleLbl(l);
        _idleOffLbl.Text = AppStrings.IdleScreenOffLbl(l);
        _dirLockLbl.Text = AppStrings.DirLockLbl(l);
        _reconnectBtn.Text = AppStrings.ReconnectBtn(l);
        _sparkline.SetLanguage(l);
        RebuildScreenTimeoutMenu();

        foreach (var card in _portCards.Values)
            card.SetLanguage(l);
    }

    private static TableLayoutPanel CreateRowPair(Control left, Control right, int leftPad = 0, int rightPad = 0)
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(leftPad, 0, rightPad, 0),
            BackColor = Color.Transparent
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(left, 0, 0);
        row.Controls.Add(right, 1, 0);
        return row;
    }

    private FluentPillButton CreateIconPill(string glyph)
    {
        return new FluentPillButton
        {
            Text = glyph,
            Size = new Size(31, 31),
            CornerRadius = 8,
            Font = new Font("Segoe UI Symbol", 10f),
            Margin = new Padding(4, 0, 0, 0)
        };
    }

    private void CycleTheme()
    {
        var next = _manager.Config.ThemeMode switch
        {
            AppThemeMode.System => AppThemeMode.Dark,
            AppThemeMode.Dark => AppThemeMode.Light,
            _ => AppThemeMode.System
        };
        _onQuickThemeChanged(next);
    }

    public void RefreshThemeAndLanguage()
    {
        if (InvokeRequired)
        {
            BeginInvoke(RefreshThemeAndLanguage);
            return;
        }
        _theme = UiTheme.Create(_manager.Config, forTaskbar: false);
        ApplyLanguage();
        ApplyTheme(_theme);
        ApplyStateToUi();
        SyncAutoHeight();
    }

    private void ApplyTheme(UiTheme t)
    {
        BackColor = t.WindowBg;
        ForeColor = t.TextPrimary;

        if (IsHandleCreated)
            TaskbarHelper.ApplyWin11RoundedCorners(Handle, darkMode: !t.IsLight, borderColor: t.Border);

        _titleLabel.ForeColor = t.TextPrimary;

        _themeBtn.Text = _manager.Config.ThemeMode switch
        {
            AppThemeMode.Dark => "🌙",
            AppThemeMode.Light => "☀",
            _ => "◐"
        };

        foreach (var iconBtn in new[] { _themeBtn, _refreshBtn, _pinBtn, _settingsBtn })
        {
            iconBtn.NormalBg = t.SurfaceBg;
            iconBtn.HoverBg = t.SurfaceHoverBg;
            iconBtn.SelectedBg = t.AccentButtonBg;
            iconBtn.BorderColor = t.Border;
            iconBtn.NormalForeColor = t.TextPrimary;
            iconBtn.SelectedForeColor = Color.White;
            iconBtn.Invalidate();
        }
        _pinBtn.Selected = _pinned;
        _settingsBtn.NotificationDotColor = string.IsNullOrWhiteSpace(_availableUpdateTag) ? null : t.Success;

        _heroCard.FillColor = t.SurfaceBg;
        _heroCard.BorderColor = t.Border;
        _heroCard.Invalidate();

        _totalMetaLabel.ForeColor = t.TextSecondary;
        _sparkline.ApplyTheme(t);

        foreach (var card in _portCards.Values)
            card.ApplyTheme(t);

        _sceneCard.FillColor = t.SurfaceBg;
        _sceneCard.BorderColor = t.Border;
        _sceneCard.Invalidate();
        _sceneTitle.ForeColor = t.TextSecondary;

        foreach (var btn in _sceneButtons.Values)
        {
            btn.NormalBg = t.SurfaceAltBg;
            btn.HoverBg = t.SurfaceHoverBg;
            btn.SelectedBg = t.AccentButtonBg;
            btn.BorderColor = t.BorderSubtle;
            btn.NormalForeColor = t.TextPrimary;
            btn.SelectedForeColor = Color.White;
            btn.Invalidate();
        }

        _auxCard.FillColor = t.SurfaceBg;
        _auxCard.BorderColor = t.Border;
        _auxCard.Invalidate();

        _screenLbl.ForeColor = t.TextPrimary;
        _usbALbl.ForeColor = t.TextPrimary;
        _idleOffLbl.ForeColor = t.TextPrimary;
        _dirLockLbl.ForeColor = t.TextPrimary;

        _screenTimeoutBtn.NormalBg = t.SurfaceAltBg;
        _screenTimeoutBtn.HoverBg = t.SurfaceHoverBg;
        _screenTimeoutBtn.BorderColor = t.Border;
        _screenTimeoutBtn.NormalForeColor = t.TextPrimary;
        _screenTimeoutBtn.Invalidate();

        foreach (var sw in new[] { _usbATrickleToggle, _idleScreenOffToggle, _dirLockToggle })
        {
            sw.OnColor = t.Accent;
            sw.OffColor = t.ToggleOffTrack;
            sw.ThumbColor = t.ToggleThumb;
            sw.Invalidate();
        }

        _footerLabel.ForeColor = t.TextMuted;
        _reconnectBtn.NormalBg = t.SurfaceBg;
        _reconnectBtn.HoverBg = t.SurfaceHoverBg;
        _reconnectBtn.BorderColor = t.Border;
        _reconnectBtn.NormalForeColor = t.Accent;
        _reconnectBtn.Invalidate();

        Invalidate(true);
    }

    private void SyncAutoHeight()
    {
        _root.PerformLayout();
        int targetH = _root.PreferredSize.Height + Padding.Vertical + 4;
        if (Math.Abs(ClientSize.Height - targetH) > 2)
        {
            ClientSize = new Size(ClientSize.Width, targetH);
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible)
        {
            ApplyStateToUi(immediateToggles: true);
            SyncAutoHeight();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TaskbarHelper.ApplyWin11RoundedCorners(Handle, darkMode: !_theme.IsLight, borderColor: _theme.Border);
    }

    private void PositionAbove(Rectangle anchorRect)
    {
        var screen = Screen.FromRectangle(anchorRect).WorkingArea;
        int x = anchorRect.Right - Width;
        int y = anchorRect.Top - Height - 8;

        x = Math.Clamp(x, screen.Left + 8, screen.Right - Width - 8);
        if (y < screen.Top + 8)
            y = screen.Bottom - Height - 8;

        Location = new Point(x, y);
    }

    public void ShowAnchoredAbove(Rectangle anchorRect)
    {
        if (!IsHandleCreated)
            CreateHandle();

        RefreshThemeAndLanguage();
        PositionAbove(anchorRect);

        Show();
        SyncAutoHeight();
        PositionAbove(anchorRect);
        Activate();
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
        if (Visible)
            ApplyStateToUi();
    }

    public void ShowErrorBanner(string msg)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => ShowErrorBanner(msg));
            return;
        }

        _activeError = msg;
        if (Visible)
            ApplyStateToUi();
    }

    public void SetUpdateAvailable(string? tagName)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => SetUpdateAvailable(tagName));
            return;
        }

        _availableUpdateTag = tagName;
        var l = _manager.Config.Language;
        _toolTip.SetToolTip(_settingsBtn, string.IsNullOrWhiteSpace(tagName)
            ? AppStrings.TipSettings(l)
            : AppStrings.TipSettingsUpdate(l, tagName));
        _settingsBtn.NotificationDotColor = string.IsNullOrWhiteSpace(tagName) ? null : _theme.Success;
    }

    private static void SetTextIfChanged(Control c, string text)
    {
        if (!string.Equals(c.Text, text, StringComparison.Ordinal))
            c.Text = text;
    }

    private static void SetForeColorIfChanged(Control c, Color color)
    {
        if (c.ForeColor != color)
            c.ForeColor = color;
    }

    private void ApplyStateToUi(bool immediateToggles = false)
    {
        _suppressControlEvents = true;
        try
        {
            var l = _manager.Config.Language;
            string fw = string.IsNullOrWhiteSpace(_state.FirmwareRevision) ? "" : $"  ·  FW {_state.FirmwareRevision}";
            SetTextIfChanged(_titleLabel, "CUKTECH 10 Ultra");

            string badgeText = _state.Connected ? $"● {AppStrings.Connected(l)}{fw}" : $"○ {_statusMessage}";
            Color badgeColor = _state.Connected ? _theme.Success : _theme.Warning;
            SetTextIfChanged(_statusBadge, badgeText);
            SetForeColorIfChanged(_statusBadge, badgeColor);

            SetTextIfChanged(_totalPowerLabel, $"{_state.TotalPowerW:0.0} W");
            SetForeColorIfChanged(_totalPowerLabel, _state.TotalPowerW > 0.05
                ? _theme.GetPowerColor(_state.TotalPowerW)
                : _theme.Accent);

            int activeCount = _state.AllPorts.Count(p => p.IsActive);
            string metaText = _state.Connected
                ? AppStrings.ActivePortsSummary(l, activeCount, _state.SceneMode)
                : AppStrings.WaitingBle(l);
            SetTextIfChanged(_totalMetaLabel, metaText);

            _sparkline.SetSamples(_manager.GetPowerHistory());

            foreach (var p in _state.AllPorts)
            {
                if (_portCards.TryGetValue(p.Port, out var card))
                    card.UpdatePort(p, _state.ProtocolV2, _state.SpecV2Supported, _state.Connected, immediateToggles);
            }

            foreach (var kv in _sceneButtons)
            {
                kv.Value.Selected = _state.Connected && _state.SceneMode == kv.Key;
                kv.Value.Enabled = _state.Connected;
            }

            SetTextIfChanged(_screenTimeoutBtn, $"{AppStrings.ScreenTimeoutLabel(l, _state.ScreenSaveTime)} ▾");
            _screenTimeoutBtn.Enabled = _state.Connected;

            if (immediateToggles)
            {
                _usbATrickleToggle.SetCheckedImmediate(_state.UsbAAlwaysOn);
                _idleScreenOffToggle.SetCheckedImmediate(_state.ScreenOffWhileIdle);
                _dirLockToggle.SetCheckedImmediate(_state.ScreenDirectionLock);
            }
            else
            {
                _usbATrickleToggle.Checked = _state.UsbAAlwaysOn;
                _idleScreenOffToggle.Checked = _state.ScreenOffWhileIdle;
                _dirLockToggle.Checked = _state.ScreenDirectionLock;
            }
            _usbATrickleToggle.Enabled = _state.Connected;
            _idleScreenOffToggle.Enabled = _state.Connected && _state.SpecV2Supported;
            _dirLockToggle.Enabled = _state.Connected && _state.SpecV2Supported;

            bool showFooter = !_state.Connected || !string.IsNullOrWhiteSpace(_activeError);
            if (_footerPanel.Visible != showFooter)
            {
                _footerPanel.Visible = showFooter;
                SyncAutoHeight();
            }

            if (showFooter)
            {
                bool isErr = !string.IsNullOrWhiteSpace(_activeError);
                SetForeColorIfChanged(_footerLabel, isErr ? _theme.Danger : _theme.TextMuted);
                SetTextIfChanged(_footerLabel, isErr ? _activeError! : _statusMessage);
            }
        }
        finally
        {
            _suppressControlEvents = false;
        }
    }

    private sealed class SparklinePanel : Panel
    {
        private double[] _samples = [];
        private UiTheme _theme = UiTheme.Create(false);
        private UiLanguage _lang = UiLanguage.TraditionalChinese;

        public SparklinePanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void SetLanguage(UiLanguage lang)
        {
            _lang = lang;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using var b = new SolidBrush(FluentGraphics.ResolveOpaqueBackdrop(this));
            e.Graphics.FillRectangle(b, ClientRectangle);
        }

        public void ApplyTheme(UiTheme theme)
        {
            _theme = theme;
            Invalidate();
        }

        public void SetSamples(double[] samples)
        {
            if (_samples.Length == samples.Length && _samples.SequenceEqual(samples))
                return;
            _samples = samples;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using var path = FluentGraphics.CreateRoundedRect(rect, 8f);
            using (var bgBrush = new SolidBrush(_theme.SurfaceAltBg))
                g.FillPath(bgBrush, path);

            // Subtle horizontal reference gridlines
            using (var gridPen = new Pen(_theme.BorderSubtle, 1f) { DashStyle = DashStyle.Dot })
            {
                g.DrawLine(gridPen, rect.Left + 6, rect.Top + rect.Height * 0.35f, rect.Right - 6, rect.Top + rect.Height * 0.35f);
                g.DrawLine(gridPen, rect.Left + 6, rect.Top + rect.Height * 0.68f, rect.Right - 6, rect.Top + rect.Height * 0.68f);
            }

            if (_samples.Length >= 2)
            {
                double peak = _samples.Max();
                double maxVal = Math.Max(15.0, peak * 1.2);
                var pts = new PointF[_samples.Length];
                for (int i = 0; i < _samples.Length; i++)
                {
                    float px = rect.Left + 6 + (rect.Width - 12) * i / (_samples.Length - 1);
                    float py = rect.Bottom - 6 - (float)((_samples[i] / maxVal) * (rect.Height - 20));
                    pts[i] = new PointF(px, py);
                }

                var oldClip = g.Clip;
                g.SetClip(path);
                using var areaPath = new GraphicsPath();
                areaPath.AddLines(pts);
                areaPath.AddLine(pts[^1].X, rect.Bottom, pts[0].X, rect.Bottom);
                areaPath.CloseFigure();

                using (var grad = new LinearGradientBrush(rect, Color.FromArgb(_theme.IsLight ? 65 : 85, _theme.Accent), Color.FromArgb(4, _theme.Accent), 90f))
                    g.FillPath(grad, areaPath);

                using (var linePen = new Pen(_theme.Accent, 2f) { LineJoin = LineJoin.Round })
                    g.DrawLines(linePen, pts);

                // Glowing live tip dot
                var last = pts[^1];
                using (var glow = new SolidBrush(Color.FromArgb(70, _theme.Accent)))
                    g.FillEllipse(glow, last.X - 4.5f, last.Y - 4.5f, 9f, 9f);
                using (var dot = new SolidBrush(_theme.Accent))
                    g.FillEllipse(dot, last.X - 2.3f, last.Y - 2.3f, 4.6f, 4.6f);

                g.Clip = oldClip;

                using var peakFont = new Font("Consolas", 7.4f);
                using var peakBrush = new SolidBrush(_theme.TextMuted);
                g.DrawString($"Peak {peak:0.0}W", peakFont, peakBrush, rect.Left + 7, rect.Top + 4);
            }
            else
            {
                using var f = new Font("Segoe UI", 8f);
                using var b = new SolidBrush(_theme.TextMuted);
                using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(AppStrings.SparklinePlaceholder(_lang), f, b, rect, sf);
            }

            using (var borderPen = new Pen(_theme.BorderSubtle, 1f))
                g.DrawPath(borderPen, path);
        }
    }

    private sealed class PortCardPanel : FluentCard
    {
        private readonly string _portKey;
        private readonly ToolTip _toolTip;
        private PortTelemetry? _lastRenderedPort;
        private ExtendedProtocolSwitches? _lastRenderedProto;
        private bool _lastRenderedConnected;
        private bool _lastSpecV2Supported;
        private UiTheme _theme = UiTheme.Create(false);
        private UiLanguage _lang = UiLanguage.TraditionalChinese;

        private readonly Label _nameLabel;
        private readonly FluentBadge _protoBadge;
        private readonly FluentToggleSwitch _powerSwitch;
        private readonly Label _powerLabel;
        private readonly Label _vaLabel;
        private readonly FluentPillButton _protoBtn;
        private readonly ContextMenuStrip _protoMenu;
        private readonly FluentPillButton _timerBtn;
        private readonly ContextMenuStrip _timerMenu;

        public event Action<string, bool>? PowerToggled;
        public event Action<string, int>? TimerSelected;
        public event Action<ExtendedProtocolSwitches>? ProtocolsUpdated;

        public PortCardPanel(string portKey, ToolTip toolTip)
        {
            _portKey = portKey;
            _toolTip = toolTip;
            CornerRadius = 11;
            Dock = DockStyle.Fill;
            Padding = new Padding(12, 9, 10, 9);
            Height = 112;

            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Color.Transparent,
                Margin = Padding.Empty
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));

            // Top row: Name + Badge (FlowLayout) | Power Toggle Switch
            var topRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty,
                BackColor = Color.Transparent
            };
            topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
            topRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var leftFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = Padding.Empty,
                BackColor = Color.Transparent
            };

            _nameLabel = new Label
            {
                Text = portKey == "a" ? "USB-A" : portKey.ToUpperInvariant(),
                Font = new Font("Segoe UI Semibold", 9.6f, FontStyle.Bold),
                AutoSize = true,
                Margin = new Padding(0, 2, 5, 0)
            };

            _protoBadge = new FluentBadge
            {
                Margin = new Padding(0, 2, 0, 0)
            };

            leftFlow.Controls.Add(_nameLabel);
            leftFlow.Controls.Add(_protoBadge);

            _powerSwitch = new FluentToggleSwitch
            {
                Size = new Size(36, 19),
                Anchor = AnchorStyles.Right,
                Margin = new Padding(2, 3, 0, 0)
            };
            _powerSwitch.ToggledByUser += (_, _) => PowerToggled?.Invoke(_portKey, _powerSwitch.Checked);

            topRow.Controls.Add(leftFlow, 0, 0);
            topRow.Controls.Add(_powerSwitch, 1, 0);

            // Middle row: Large Power readout
            _powerLabel = new Label
            {
                Text = "0.0 W",
                Font = new Font("Consolas", 16.5f, FontStyle.Bold),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = Padding.Empty
            };

            // Bottom row: V · A readout | Protocol quick menu | Timer pill button
            var bottomRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Margin = Padding.Empty,
                BackColor = Color.Transparent
            };
            bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30));
            bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 46));
            bottomRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            _vaLabel = new Label
            {
                Text = "0.0 V · 0.0 A",
                Font = new Font("Consolas", 8.5f),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Margin = Padding.Empty
            };

            _protoMenu = new ContextMenuStrip();
            _protoBtn = new FluentPillButton
            {
                Text = "⚡",
                Size = new Size(26, 22),
                CornerRadius = 6,
                Font = new Font("Segoe UI Symbol", 8.0f),
                Margin = new Padding(2, 2, 2, 0)
            };
            _protoBtn.Click += (_, _) => ShowProtocolMenu();

            _timerMenu = new ContextMenuStrip();
            RebuildTimerMenu();

            _timerBtn = new FluentPillButton
            {
                Text = "⏱",
                Size = new Size(42, 22),
                CornerRadius = 6,
                Font = new Font("Segoe UI", 7.8f),
                Margin = new Padding(4, 2, 0, 0)
            };
            _timerBtn.Click += (_, _) => _timerMenu.Show(_timerBtn, new Point(0, _timerBtn.Height + 2));

            bottomRow.Controls.Add(_vaLabel, 0, 0);
            bottomRow.Controls.Add(_protoBtn, 1, 0);
            bottomRow.Controls.Add(_timerBtn, 2, 0);

            grid.Controls.Add(topRow, 0, 0);
            grid.Controls.Add(_powerLabel, 0, 1);
            grid.Controls.Add(bottomRow, 0, 2);
            Controls.Add(grid);
        }

        private void ShowProtocolMenu()
        {
            var cur = _lastRenderedProto ?? new ExtendedProtocolSwitches();
            _protoMenu.Items.Clear();

            if (!_lastSpecV2Supported)
            {
                var un = new ToolStripMenuItem(AppStrings.ProtoUnsupportedFw(_lang)) { Enabled = false };
                _protoMenu.Items.Add(un);
                _protoMenu.Show(_protoBtn, new Point(0, _protoBtn.Height + 2));
                return;
            }

            void AddProtoToggle(string label, bool isOn, Func<ExtendedProtocolSwitches, bool, ExtendedProtocolSwitches> updater)
            {
                var item = new ToolStripMenuItem(label) { Checked = isOn };
                item.Click += (_, _) => ProtocolsUpdated?.Invoke(updater(cur, !isOn));
                _protoMenu.Items.Add(item);
            }

            switch (_portKey)
            {
                case "c1":
                    AddProtoToggle("PD", cur.C1Pd, (s, v) => s with { C1Pd = v });
                    AddProtoToggle("PPS", cur.C1Pps, (s, v) => s with { C1Pps = v });
                    AddProtoToggle("UFCS", cur.C1Ufcs, (s, v) => s with { C1Ufcs = v });
                    break;
                case "c2":
                    AddProtoToggle("PD", cur.C2Pd, (s, v) => s with { C2Pd = v });
                    AddProtoToggle("PPS", cur.C2Pps, (s, v) => s with { C2Pps = v });
                    AddProtoToggle("UFCS", cur.C2Ufcs, (s, v) => s with { C2Ufcs = v });
                    break;
                case "c3":
                    AddProtoToggle("UFCS", cur.C3Ufcs, (s, v) => s with { C3Ufcs = v });
                    AddProtoToggle("SCP", cur.C3Scp, (s, v) => s with { C3Scp = v });
                    break;
                case "a":
                    AddProtoToggle("UFCS", cur.AUfcs, (s, v) => s with { AUfcs = v });
                    AddProtoToggle("SCP", cur.AScp, (s, v) => s with { AScp = v });
                    break;
            }

            _protoMenu.Items.Add(new ToolStripSeparator());
            _protoMenu.Items.Add(new ToolStripMenuItem(AppStrings.ProtoMenuHint(_lang)) { Enabled = false });
            _protoMenu.Show(_protoBtn, new Point(0, _protoBtn.Height + 2));
        }

        private bool HasDisabledProtocol(ExtendedProtocolSwitches s) => _portKey switch
        {
            "c1" => !s.C1Pd || !s.C1Pps || !s.C1Ufcs,
            "c2" => !s.C2Pd || !s.C2Pps || !s.C2Ufcs,
            "c3" => !s.C3Ufcs || !s.C3Scp,
            "a" => !s.AUfcs || !s.AScp,
            _ => false
        };

        public void SetLanguage(UiLanguage lang)
        {
            _lang = lang;
            _lastRenderedPort = null;
            _toolTip.SetToolTip(_protoBtn, AppStrings.TipPortProtocols(lang));
            _toolTip.SetToolTip(_timerBtn, AppStrings.TipPortTimer(lang));
            RebuildTimerMenu();
        }

        private void RebuildTimerMenu()
        {
            _timerMenu.Items.Clear();
            int[] minutesList = [0, 30, 60, 120, 180, 240];
            foreach (int mins in minutesList)
            {
                string lbl = mins == 0 ? AppStrings.TimerCancel(_lang) : AppStrings.TimerOffIn(_lang, mins);
                var item = new ToolStripMenuItem(lbl);
                item.Click += (_, _) => TimerSelected?.Invoke(_portKey, mins);
                _timerMenu.Items.Add(item);
            }
        }

        public void ApplyTheme(UiTheme t)
        {
            _theme = t;
            _lastRenderedPort = null;
            FillColor = t.SurfaceBg;
            _nameLabel.ForeColor = t.TextPrimary;
            _vaLabel.ForeColor = t.TextSecondary;

            _powerSwitch.OnColor = t.Success;
            _powerSwitch.OffColor = t.ToggleOffTrack;
            _powerSwitch.ThumbColor = t.ToggleThumb;

            foreach (var btn in new[] { _protoBtn, _timerBtn })
            {
                btn.NormalBg = t.SurfaceAltBg;
                btn.HoverBg = t.SurfaceHoverBg;
                btn.BorderColor = t.BorderSubtle;
                btn.NormalForeColor = t.TextSecondary;
            }
            Invalidate(true);
        }

        public void UpdatePort(PortTelemetry port, ExtendedProtocolSwitches protoV2, bool specV2Supported, bool connected, bool immediateToggle = false)
        {
            if (!immediateToggle &&
                _lastRenderedPort == port &&
                _lastRenderedProto == protoV2 &&
                _lastSpecV2Supported == specV2Supported &&
                _lastRenderedConnected == connected)
            {
                return;
            }

            _lastRenderedPort = port;
            _lastRenderedProto = protoV2;
            _lastSpecV2Supported = specV2Supported;
            _lastRenderedConnected = connected;

            _powerSwitch.Enabled = connected;
            if (immediateToggle)
                _powerSwitch.SetCheckedImmediate(port.Enabled);
            else
                _powerSwitch.Checked = port.Enabled;
            _protoBtn.Enabled = connected && specV2Supported;
            _timerBtn.Enabled = connected;

            Color nextBorder;
            Color? nextStripe;
            Color nextPowerColor;

            if (!port.Enabled)
            {
                _protoBadge.SetBadge(AppStrings.PortOff(_lang), _theme.Danger, _theme.DangerSoftBg);
                nextBorder = Color.FromArgb(120, _theme.Danger);
                nextStripe = _theme.Danger;
                nextPowerColor = _theme.TextMuted;
            }
            else if (port.SharedC3A)
            {
                _protoBadge.SetBadge("C3+A 5V", _theme.Warning, _theme.WarningSoftBg);
                Color acc = _theme.GetPowerColor(port.PowerW);
                nextBorder = Color.FromArgb(120, acc);
                nextStripe = acc;
                nextPowerColor = acc;
            }
            else if (port.IsActive)
            {
                string badgeText = port.ProtocolName != "NONE"
                    ? (port.ProtocolPowerW > 0 ? $"{port.ProtocolName} {port.ProtocolPowerW}W" : port.ProtocolName)
                    : AppStrings.PortActive(_lang);
                Color acc = port.PowerW > 0.05 ? _theme.GetPowerColor(port.PowerW) : _theme.Accent;
                _protoBadge.SetBadge(badgeText, acc, Color.FromArgb(_theme.IsLight ? 26 : 36, acc));
                nextBorder = Color.FromArgb(_theme.IsLight ? 110 : 120, acc);
                nextStripe = acc;
                nextPowerColor = port.PowerW > 0.05 ? acc : _theme.TextSecondary;
            }
            else
            {
                _protoBadge.SetBadge(AppStrings.PortIdle(_lang), _theme.TextMuted, _theme.SurfaceAltBg);
                nextBorder = _theme.Border;
                nextStripe = null;
                nextPowerColor = _theme.TextMuted;
            }

            SetTextIfChanged(_powerLabel, $"{port.PowerW:0.0} W");
            SetForeColorIfChanged(_powerLabel, nextPowerColor);
            SetTextIfChanged(_vaLabel, $"{port.VoltageV:0.0} V · {port.CurrentA:0.0} A");

            if (connected && specV2Supported && HasDisabledProtocol(protoV2))
            {
                _protoBtn.NormalForeColor = _theme.Accent;
                _protoBtn.BorderColor = Color.FromArgb(120, _theme.Accent);
            }
            else
            {
                _protoBtn.NormalForeColor = _theme.TextMuted;
                _protoBtn.BorderColor = _theme.BorderSubtle;
            }

            if (port.DelayEnabled && port.DelayMinutes > 0)
            {
                SetTextIfChanged(_timerBtn, $"{port.DelayMinutes}m");
                _timerBtn.NormalForeColor = _theme.Warning;
                _timerBtn.BorderColor = Color.FromArgb(110, _theme.Warning);
            }
            else
            {
                SetTextIfChanged(_timerBtn, "⏱");
                _timerBtn.NormalForeColor = _theme.TextMuted;
                _timerBtn.BorderColor = _theme.BorderSubtle;
            }

            bool cardFrameChanged = BorderColor != nextBorder || AccentStripeColor != nextStripe;
            BorderColor = nextBorder;
            AccentStripeColor = nextStripe;

            _protoBtn.Invalidate();
            _timerBtn.Invalidate();
            if (cardFrameChanged)
                Invalidate();
        }
    }
}
