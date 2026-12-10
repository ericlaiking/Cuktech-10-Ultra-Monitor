using Cuktech.App.Ble;
using Cuktech.Core.Client;
using Cuktech.Core.Cloud;
using Cuktech.Core.Config;
using Cuktech.Core.Device;

namespace Cuktech.App.UI;

/// <summary>
/// Clean, intuitive, zero-clipping Fluent Settings dialog with live ZH/EN language switching,
/// live Theme &amp; Accent preview, built-in Xiaomi QR Token retrieval, and native BLE scanner.
/// </summary>
public sealed class SettingsForm : Form
{
    private readonly AppConfig _config;
    private readonly Action<AppConfig> _onSave;
    private UiTheme _theme;

    private UiLanguage _selectedLang;
    private AppThemeMode _selectedThemeMode;
    private AppThemeMode _selectedTaskbarThemeMode;
    private TaskbarDisplayMode _selectedDisplayMode;
    private TaskbarAnchorSide _selectedAnchorSide;

    // Top nav pills
    private readonly FluentPillButton _tabConnBtn;
    private readonly FluentPillButton _tabUiBtn;
    private readonly Panel _pageConn;
    private readonly Panel _pageUi;

    // Page 1: BLE & Token
    private readonly Label _secCredTitle;
    private readonly Label _lblMac;
    private readonly Label _lblBleAddr;
    private readonly Label _lblToken;
    private readonly Label _lblShowPlain;
    private readonly Label _hintOffline;
    private readonly TextBox _macBox;
    private readonly TextBox _bleAddrBox;
    private readonly TextBox _tokenBox;
    private readonly FluentToggleSwitch _showTokenToggle;

    private readonly Label _secQrTitle;
    private readonly ComboBox _serverCombo;
    private readonly CheckBox _allDevicesCheck;
    private readonly FluentPillButton _qrStartBtn;
    private readonly FluentPillButton _copyUrlBtn;
    private readonly PictureBox _qrPicture;
    private readonly Label _qrStatusLabel;
    private readonly ListView _cloudList;
    private readonly FluentPillButton _applyCloudBtn;

    private readonly Label _secScanTitle;
    private readonly FluentPillButton _bleScanBtn;
    private readonly ListView _bleList;

    private CancellationTokenSource? _qrCts;
    private CancellationTokenSource? _scanCts;
    private string _currentLoginUrl = "";
    private bool _qrHasCustomStatus;

    // Page 2: Appearance, Language & Taskbar
    private readonly Label _secLookTitle;
    private readonly Label _lblLang;
    private readonly Label _lblAppTheme;
    private readonly Label _lblTbTheme;
    private readonly Dictionary<UiLanguage, FluentPillButton> _langBtns = new();
    private readonly Dictionary<AppThemeMode, FluentPillButton> _appThemeBtns = new();
    private readonly Dictionary<AppThemeMode, FluentPillButton> _tbThemeBtns = new();

    private readonly Label _secTbLayoutTitle;
    private readonly Label _lblDisplayMode;
    private readonly Label _lblAnchor;
    private readonly Label _lblOffsetX;
    private readonly Label _lblPollSec;
    private readonly Label _hintDragPoll;
    private readonly Dictionary<TaskbarDisplayMode, FluentPillButton> _modeBtns = new();
    private readonly Dictionary<TaskbarAnchorSide, FluentPillButton> _anchorBtns = new();
    private readonly NumericUpDown _offsetNum;
    private readonly NumericUpDown _pollNum;

    private readonly Label _secGeneralTitle;
    private readonly Label _lblShowOverlay;
    private readonly Label _lblHideFullscreen;
    private readonly Label _lblAutoStart;
    private readonly FluentToggleSwitch _showOverlayToggle;
    private readonly FluentToggleSwitch _hideFullscreenToggle;
    private readonly FluentToggleSwitch _autoStartToggle;

    // Footer
    private readonly FluentPillButton _saveBtn;
    private readonly FluentPillButton _cancelBtn;

    private readonly List<Label> _primaryLabels = [];
    private readonly List<Label> _mutedLabels = [];
    private readonly List<FluentCard> _cards = [];

    public SettingsForm(AppConfig config, Action<AppConfig> onSave)
    {
        _config = config;
        _onSave = onSave;
        _selectedLang = config.Language;
        _selectedThemeMode = config.ThemeMode;
        _selectedTaskbarThemeMode = config.TaskbarThemeMode;
        _selectedDisplayMode = config.DisplayMode;
        _selectedAnchorSide = config.AnchorSide;
        _theme = UiTheme.Create(config, forTaskbar: false);

        AutoScaleMode = AutoScaleMode.Dpi;
        var appIcon = TrayApplicationContext.LoadEmbeddedAppIcon();
        if (appIcon is not null) Icon = appIcon;

        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(700, 748);
        Padding = new Padding(16, 14, 16, 14);
        DoubleBuffered = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // ══════════ Top Navigation Pills ══════════
        var navFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 10)
        };

        _tabConnBtn = new FluentPillButton
        {
            Size = new Size(162, 33),
            CornerRadius = 8,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            Selected = true,
            Margin = new Padding(0, 0, 8, 0)
        };
        _tabUiBtn = new FluentPillButton
        {
            Size = new Size(162, 33),
            CornerRadius = 8,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            Selected = false
        };
        _tabConnBtn.Click += (_, _) => SwitchPage(0);
        _tabUiBtn.Click += (_, _) => SwitchPage(1);
        navFlow.Controls.AddRange([_tabConnBtn, _tabUiBtn]);

        // ══════════ Page Container ══════════
        var pageHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = Padding.Empty };

        // ────────── PAGE 1: BLE & Token ──────────
        _pageConn = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.Transparent };
        var connStack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        connStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        // Card 1: Device Credentials
        var manualCard = CreateCard(10);
        var manualGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 4,
            BackColor = Color.Transparent
        };
        manualGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
        manualGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        manualGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
        manualGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        manualGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        manualGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        manualGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        manualGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _secCredTitle = CreateSectionTitle();
        manualGrid.SetColumnSpan(_secCredTitle, 4);
        manualGrid.Controls.Add(_secCredTitle, 0, 0);

        _lblMac = CreateFieldLabel();
        _macBox = CreateInput(config.Mac, "AA:BB:CC:DD:EE:FF");
        _lblBleAddr = CreateFieldLabel();
        _bleAddrBox = CreateInput(config.BleAddress, "");
        manualGrid.Controls.Add(_lblMac, 0, 1);
        manualGrid.Controls.Add(_macBox, 1, 1);
        manualGrid.Controls.Add(_lblBleAddr, 2, 1);
        manualGrid.Controls.Add(_bleAddrBox, 3, 1);

        _lblToken = CreateFieldLabel();
        _tokenBox = CreateInput(config.Token, "");
        _tokenBox.UseSystemPasswordChar = true;
        manualGrid.SetColumnSpan(_tokenBox, 2);
        manualGrid.Controls.Add(_lblToken, 0, 2);
        manualGrid.Controls.Add(_tokenBox, 1, 2);

        var showTokRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 28,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(4, 3, 0, 0)
        };
        _showTokenToggle = new FluentToggleSwitch { Size = new Size(36, 19), Margin = new Padding(6, 2, 0, 0) };
        _showTokenToggle.ToggledByUser += (_, _) => _tokenBox.UseSystemPasswordChar = !_showTokenToggle.Checked;
        _lblShowPlain = CreateMutedLabel();
        _lblShowPlain.Margin = new Padding(0, 3, 0, 0);
        showTokRow.Controls.Add(_showTokenToggle);
        showTokRow.Controls.Add(_lblShowPlain);
        manualGrid.Controls.Add(showTokRow, 3, 2);

        _hintOffline = CreateMutedLabel();
        _hintOffline.Margin = new Padding(0, 5, 0, 0);
        manualGrid.SetColumnSpan(_hintOffline, 4);
        manualGrid.Controls.Add(_hintOffline, 0, 3);
        manualCard.Controls.Add(manualGrid);

        // Card 2: Xiaomi QR Login
        var qrCard = CreateCard(10);
        var qrRoot = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        qrRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _secQrTitle = CreateSectionTitle();
        qrRoot.Controls.Add(_secQrTitle, 0, 0);

        var qrToolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 2, 0, 8),
            BackColor = Color.Transparent
        };

        _serverCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 122,
            Margin = new Padding(0, 2, 8, 0)
        };
        _serverCombo.Items.AddRange(["cn (China)", "sg (Singapore)", "de (Europe)", "us (USA)", "ru (Russia)", "i2 (India)"]);
        _serverCombo.SelectedIndex = config.CloudServer switch
        {
            "sg" => 1,
            "de" => 2,
            "us" => 3,
            "ru" => 4,
            "i2" => 5,
            _ => 0
        };

        _allDevicesCheck = new CheckBox
        {
            AutoSize = true,
            Margin = new Padding(2, 5, 10, 0)
        };

        _qrStartBtn = new FluentPillButton
        {
            Size = new Size(146, 28),
            CornerRadius = 7,
            Selected = true,
            Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
            Margin = new Padding(0, 0, 8, 0)
        };
        _qrStartBtn.Click += async (_, _) => await StartQrAuthAsync();

        _copyUrlBtn = new FluentPillButton
        {
            Size = new Size(84, 28),
            CornerRadius = 7,
            Enabled = false,
            Font = new Font("Segoe UI", 8.5f)
        };
        _copyUrlBtn.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_currentLoginUrl))
            {
                Clipboard.SetText(_currentLoginUrl);
                _qrHasCustomStatus = true;
                if (_qrStatusLabel is not null)
                    _qrStatusLabel.Text = AppStrings.QrCopiedTip(_selectedLang);
            }
        };

        qrToolbar.Controls.AddRange([_serverCombo, _allDevicesCheck, _qrStartBtn, _copyUrlBtn]);
        qrRoot.Controls.Add(qrToolbar, 0, 1);

        var qrBody = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 136,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        qrBody.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 136));
        qrBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _qrPicture = new PictureBox
        {
            Size = new Size(126, 126),
            SizeMode = PictureBoxSizeMode.Zoom,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 0, 10, 0)
        };

        var qrRight = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        qrRight.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        qrRight.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        qrRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

        _qrStatusLabel = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            MaximumSize = new Size(460, 38),
            Margin = new Padding(0, 0, 0, 5),
            Font = new Font("Segoe UI", 8.3f)
        };
        _mutedLabels.Add(_qrStatusLabel);

        _cloudList = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            BorderStyle = BorderStyle.FixedSingle
        };
        _cloudList.Columns.Add("", 110);
        _cloudList.Columns.Add("", 125);
        _cloudList.Columns.Add("", 190);
        _cloudList.DoubleClick += (_, _) => ApplySelectedCloudDevice();

        _applyCloudBtn = new FluentPillButton
        {
            Size = new Size(140, 26),
            CornerRadius = 7,
            Enabled = false,
            Anchor = AnchorStyles.Right,
            Font = new Font("Segoe UI Semibold", 8.4f, FontStyle.Bold),
            Margin = new Padding(0, 5, 0, 0)
        };
        _applyCloudBtn.Click += (_, _) => ApplySelectedCloudDevice();

        qrRight.Controls.Add(_qrStatusLabel, 0, 0);
        qrRight.Controls.Add(_cloudList, 0, 1);
        qrRight.Controls.Add(_applyCloudBtn, 0, 2);

        qrBody.Controls.Add(_qrPicture, 0, 0);
        qrBody.Controls.Add(qrRight, 1, 0);
        qrRoot.Controls.Add(qrBody, 0, 2);
        qrCard.Controls.Add(qrRoot);

        // Card 3: Local BLE Scanner
        var scanCard = CreateCard(0);
        var scanRoot = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        scanRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _secScanTitle = CreateSectionTitle();
        scanRoot.Controls.Add(_secScanTitle, 0, 0);

        _bleScanBtn = new FluentPillButton
        {
            Size = new Size(192, 28),
            CornerRadius = 7,
            Font = new Font("Segoe UI Semibold", 8.4f, FontStyle.Bold),
            Margin = new Padding(0, 2, 0, 7)
        };
        _bleScanBtn.Click += async (_, _) => await StartBleScanAsync();
        scanRoot.Controls.Add(_bleScanBtn, 0, 1);

        _bleList = new ListView
        {
            Dock = DockStyle.Fill,
            Height = 70,
            View = View.Details,
            FullRowSelect = true,
            BorderStyle = BorderStyle.FixedSingle
        };
        _bleList.Columns.Add("", 48);
        _bleList.Columns.Add("", 155);
        _bleList.Columns.Add("", 134);
        _bleList.Columns.Add("MiBeacon MAC", 134);
        _bleList.Columns.Add("RSSI", 74);
        _bleList.DoubleClick += (_, _) =>
        {
            if (_bleList.SelectedItems.Count > 0 && _bleList.SelectedItems[0].Tag is DiscoveredCharger dev)
            {
                _bleAddrBox.Text = dev.Address;
                if (!string.IsNullOrWhiteSpace(dev.Mac))
                    _macBox.Text = dev.Mac;
                else if (string.IsNullOrWhiteSpace(_macBox.Text))
                    _macBox.Text = dev.Address;
            }
        };
        scanRoot.Controls.Add(_bleList, 0, 2);
        scanCard.Controls.Add(scanRoot);

        connStack.Controls.Add(manualCard, 0, 0);
        connStack.Controls.Add(qrCard, 0, 1);
        connStack.Controls.Add(scanCard, 0, 2);
        _pageConn.Controls.Add(connStack);

        // ────────── PAGE 2: Appearance, Language & Taskbar ──────────
        _pageUi = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Visible = false, BackColor = Color.Transparent };
        var uiStack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        uiStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        // Card 1: Appearance & Language
        var lookCard = CreateCard(10);
        var lookGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 4,
            BackColor = Color.Transparent
        };
        lookGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124));
        lookGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _secLookTitle = CreateSectionTitle();
        lookGrid.SetColumnSpan(_secLookTitle, 2);
        lookGrid.Controls.Add(_secLookTitle, 0, 0);

        // Language pills
        _lblLang = CreateFieldLabel();
        var langFlow = CreatePillRow();
        foreach (var (langVal, title) in new[] { (UiLanguage.TraditionalChinese, "繁體中文"), (UiLanguage.English, "English") })
        {
            var btn = new FluentPillButton
            {
                Text = title,
                Size = new Size(106, 29),
                CornerRadius = 7,
                Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
                Selected = _selectedLang == langVal,
                Margin = new Padding(0, 0, 8, 0)
            };
            btn.Click += (_, _) =>
            {
                _selectedLang = langVal;
                foreach (var kv in _langBtns) kv.Value.Selected = kv.Key == langVal;
                ApplyLanguage();
            };
            _langBtns[langVal] = btn;
            langFlow.Controls.Add(btn);
        }
        lookGrid.Controls.Add(_lblLang, 0, 1);
        lookGrid.Controls.Add(langFlow, 1, 1);

        // App theme pills
        _lblAppTheme = CreateFieldLabel();
        var appThemeFlow = CreatePillRow();
        foreach (var mode in new[] { AppThemeMode.System, AppThemeMode.Dark, AppThemeMode.Light })
        {
            var btn = new FluentPillButton
            {
                Size = new Size(106, 29),
                CornerRadius = 7,
                Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
                Selected = _selectedThemeMode == mode,
                Margin = new Padding(0, 0, 8, 0)
            };
            btn.Click += (_, _) =>
            {
                _selectedThemeMode = mode;
                foreach (var kv in _appThemeBtns) kv.Value.Selected = kv.Key == mode;
                PreviewThemeLive();
            };
            _appThemeBtns[mode] = btn;
            appThemeFlow.Controls.Add(btn);
        }
        lookGrid.Controls.Add(_lblAppTheme, 0, 2);
        lookGrid.Controls.Add(appThemeFlow, 1, 2);

        // Taskbar theme pills
        _lblTbTheme = CreateFieldLabel();
        var tbThemeFlow = CreatePillRow(bottomMargin: 0);
        foreach (var mode in new[] { AppThemeMode.System, AppThemeMode.Dark, AppThemeMode.Light })
        {
            var btn = new FluentPillButton
            {
                Size = new Size(106, 29),
                CornerRadius = 7,
                Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
                Selected = _selectedTaskbarThemeMode == mode,
                Margin = new Padding(0, 0, 8, 0)
            };
            btn.Click += (_, _) =>
            {
                _selectedTaskbarThemeMode = mode;
                foreach (var kv in _tbThemeBtns) kv.Value.Selected = kv.Key == mode;
            };
            _tbThemeBtns[mode] = btn;
            tbThemeFlow.Controls.Add(btn);
        }
        lookGrid.Controls.Add(_lblTbTheme, 0, 3);
        lookGrid.Controls.Add(tbThemeFlow, 1, 3);
        lookCard.Controls.Add(lookGrid);

        // Card 2: Taskbar Layout (clean pill selectors + compact numeric row)
        var tbCard = CreateCard(10);
        var tbGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 5,
            BackColor = Color.Transparent
        };
        tbGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124));
        tbGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _secTbLayoutTitle = CreateSectionTitle();
        tbGrid.SetColumnSpan(_secTbLayoutTitle, 2);
        tbGrid.Controls.Add(_secTbLayoutTitle, 0, 0);

        _lblDisplayMode = CreateFieldLabel();
        var modeFlow = CreatePillRow();
        foreach (var m in new[] { TaskbarDisplayMode.DynamicCompact, TaskbarDisplayMode.FourPortGrid, TaskbarDisplayMode.PowerBarOnly })
        {
            var btn = new FluentPillButton
            {
                Size = new Size(106, 29),
                CornerRadius = 7,
                Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
                Selected = _selectedDisplayMode == m,
                Margin = new Padding(0, 0, 8, 0)
            };
            btn.Click += (_, _) =>
            {
                _selectedDisplayMode = m;
                foreach (var kv in _modeBtns) kv.Value.Selected = kv.Key == m;
            };
            _modeBtns[m] = btn;
            modeFlow.Controls.Add(btn);
        }
        tbGrid.Controls.Add(_lblDisplayMode, 0, 1);
        tbGrid.Controls.Add(modeFlow, 1, 1);

        _lblAnchor = CreateFieldLabel();
        var anchorFlow = CreatePillRow();
        foreach (var a in new[] { TaskbarAnchorSide.TrayLeft, TaskbarAnchorSide.TaskbarLeft })
        {
            var btn = new FluentPillButton
            {
                Size = new Size(124, 29),
                CornerRadius = 7,
                Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
                Selected = _selectedAnchorSide == a,
                Margin = new Padding(0, 0, 8, 0)
            };
            btn.Click += (_, _) =>
            {
                _selectedAnchorSide = a;
                foreach (var kv in _anchorBtns) kv.Value.Selected = kv.Key == a;
            };
            _anchorBtns[a] = btn;
            anchorFlow.Controls.Add(btn);
        }
        tbGrid.Controls.Add(_lblAnchor, 0, 2);
        tbGrid.Controls.Add(anchorFlow, 1, 2);

        _lblOffsetX = CreateFieldLabel();
        var numRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 3, 0, 4)
        };
        _offsetNum = new NumericUpDown
        {
            Width = 76,
            Minimum = 0,
            Maximum = 3840,
            Value = Math.Clamp(config.OffsetX, 0, 3840),
            Margin = new Padding(0, 0, 24, 0)
        };
        _lblPollSec = new Label
        {
            AutoSize = true,
            Font = new Font("Segoe UI", 8.8f),
            Margin = new Padding(0, 3, 8, 0)
        };
        _primaryLabels.Add(_lblPollSec);
        _pollNum = new NumericUpDown
        {
            Width = 76,
            Minimum = 0,
            Maximum = 60,
            Value = Math.Clamp(config.PollIntervalSeconds, 0, 60)
        };
        numRow.Controls.AddRange([_offsetNum, _lblPollSec, _pollNum]);
        tbGrid.Controls.Add(_lblOffsetX, 0, 3);
        tbGrid.Controls.Add(numRow, 1, 3);

        _hintDragPoll = CreateMutedLabel();
        _hintDragPoll.Margin = new Padding(0, 3, 0, 0);
        tbGrid.SetColumnSpan(_hintDragPoll, 2);
        tbGrid.Controls.Add(_hintDragPoll, 0, 4);
        tbCard.Controls.Add(tbGrid);

        // Card 3: General Switches (no Mock mode)
        var generalCard = CreateCard(0);
        var genGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 4,
            BackColor = Color.Transparent
        };
        genGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        genGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _secGeneralTitle = CreateSectionTitle();
        genGrid.SetColumnSpan(_secGeneralTitle, 2);
        genGrid.Controls.Add(_secGeneralTitle, 0, 0);

        (_lblShowOverlay, _showOverlayToggle) = AddToggleRow(genGrid, 1, config.ShowTaskbarOverlay);
        (_lblHideFullscreen, _hideFullscreenToggle) = AddToggleRow(genGrid, 2, config.HideInFullscreen);
        (_lblAutoStart, _autoStartToggle) = AddToggleRow(genGrid, 3, TaskbarHelper.IsAutoStartEnabled());
        generalCard.Controls.Add(genGrid);

        uiStack.Controls.Add(lookCard, 0, 0);
        uiStack.Controls.Add(tbCard, 0, 1);
        uiStack.Controls.Add(generalCard, 0, 2);
        _pageUi.Controls.Add(uiStack);

        pageHost.Controls.Add(_pageConn);
        pageHost.Controls.Add(_pageUi);

        // ══════════ Bottom Save / Cancel Bar (AutoSize -> NEVER clipped at any DPI!) ══════════
        var bottomFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 10, 0, 2),
            Margin = Padding.Empty
        };

        _cancelBtn = new FluentPillButton
        {
            Size = new Size(92, 34),
            CornerRadius = 8,
            Font = new Font("Segoe UI", 9f),
            Margin = new Padding(8, 0, 0, 0)
        };
        _cancelBtn.Click += (_, _) => Close();

        _saveBtn = new FluentPillButton
        {
            Size = new Size(118, 34),
            CornerRadius = 8,
            Selected = true,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            Margin = Padding.Empty
        };
        _saveBtn.Click += OnSaveClicked;

        bottomFlow.Controls.AddRange([_cancelBtn, _saveBtn]);

        root.Controls.Add(navFlow, 0, 0);
        root.Controls.Add(pageHost, 0, 1);
        root.Controls.Add(bottomFlow, 0, 2);
        Controls.Add(root);

        ApplyLanguage();
        ApplyTheme(_theme);
    }

    public void SelectTab(int index) => SwitchPage(index);

    private FluentCard CreateCard(int bottomMargin)
    {
        var c = new FluentCard
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            CornerRadius = 11,
            Padding = new Padding(14, 11, 14, 11),
            Margin = new Padding(0, 0, 0, bottomMargin)
        };
        _cards.Add(c);
        return c;
    }

    private Label CreateSectionTitle()
    {
        var l = new Label
        {
            Font = new Font("Segoe UI Semibold", 9.3f, FontStyle.Bold),
            AutoSize = true,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 8)
        };
        _primaryLabels.Add(l);
        return l;
    }

    private Label CreateFieldLabel()
    {
        var l = new Label
        {
            Font = new Font("Segoe UI", 8.8f),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
            Margin = new Padding(0, 2, 4, 6)
        };
        _primaryLabels.Add(l);
        return l;
    }

    private Label CreateMutedLabel()
    {
        var l = new Label
        {
            Font = new Font("Segoe UI", 8.2f),
            AutoSize = true,
            UseMnemonic = false
        };
        _mutedLabels.Add(l);
        return l;
    }

    private static FlowLayoutPanel CreatePillRow(int bottomMargin = 6) => new()
    {
        Dock = DockStyle.Fill,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        FlowDirection = FlowDirection.LeftToRight,
        WrapContents = false,
        BackColor = Color.Transparent,
        Margin = new Padding(0, 2, 0, bottomMargin)
    };

    private static TextBox CreateInput(string text, string placeholder) => new()
    {
        Text = text,
        PlaceholderText = placeholder,
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.FixedSingle,
        Margin = new Padding(0, 2, 8, 6)
    };

    private (Label Label, FluentToggleSwitch Switch) AddToggleRow(TableLayoutPanel grid, int row, bool initial)
    {
        var lbl = new Label
        {
            Font = new Font("Segoe UI", 8.8f),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Height = 30
        };
        _primaryLabels.Add(lbl);

        var sw = new FluentToggleSwitch
        {
            Size = new Size(38, 20),
            Checked = initial,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(8, 5, 0, 5)
        };

        grid.Controls.Add(lbl, 0, row);
        grid.Controls.Add(sw, 1, row);
        return (lbl, sw);
    }

    private void SwitchPage(int index)
    {
        _pageConn.Visible = index == 0;
        _pageUi.Visible = index == 1;
        _tabConnBtn.Selected = index == 0;
        _tabUiBtn.Selected = index == 1;
    }

    private void ApplyLanguage()
    {
        var l = _selectedLang;
        Text = AppStrings.SettingsTitle(l);

        _tabConnBtn.Text = AppStrings.TabConnection(l);
        _tabUiBtn.Text = AppStrings.TabAppearance(l);

        // Page 1
        _secCredTitle.Text = AppStrings.SecCredentials(l);
        _lblMac.Text = AppStrings.LblMac(l);
        _lblBleAddr.Text = AppStrings.LblBleAddr(l);
        _bleAddrBox.PlaceholderText = AppStrings.PhAutoFill(l);
        _lblToken.Text = AppStrings.LblToken(l);
        _tokenBox.PlaceholderText = AppStrings.PhToken(l);
        _lblShowPlain.Text = AppStrings.LblShowPlain(l);
        _hintOffline.Text = AppStrings.HintOffline(l);

        _secQrTitle.Text = AppStrings.SecQrAuth(l);
        _allDevicesCheck.Text = AppStrings.ChkAllDevices(l);
        _qrStartBtn.Text = AppStrings.BtnGenQr(l);
        _copyUrlBtn.Text = AppStrings.BtnCopyUrl(l);
        if (!_qrHasCustomStatus)
            _qrStatusLabel.Text = AppStrings.QrInitialTip(l);
        _applyCloudBtn.Text = AppStrings.BtnApplyDevice(l);
        _cloudList.Columns[0].Text = AppStrings.ColName(l);
        _cloudList.Columns[1].Text = AppStrings.ColMac(l);
        _cloudList.Columns[2].Text = AppStrings.ColToken(l);

        _secScanTitle.Text = AppStrings.SecBleScan(l);
        if (_bleScanBtn.Enabled)
            _bleScanBtn.Text = AppStrings.BtnBleScan(l);
        _bleList.Columns[0].Text = AppStrings.ColMatch(l);
        _bleList.Columns[1].Text = AppStrings.ColName(l);
        _bleList.Columns[2].Text = AppStrings.ColBleAddr(l);

        // Page 2
        _secLookTitle.Text = AppStrings.SecLookAndLang(l);
        _lblLang.Text = AppStrings.LblLanguage(l);
        _lblAppTheme.Text = AppStrings.LblAppTheme(l);
        _lblTbTheme.Text = AppStrings.LblTaskbarTheme(l);

        foreach (var kv in _appThemeBtns) kv.Value.Text = AppStrings.ThemeModeShort(l, kv.Key);
        foreach (var kv in _tbThemeBtns) kv.Value.Text = AppStrings.ThemeModeShort(l, kv.Key);

        _secTbLayoutTitle.Text = AppStrings.SecTaskbarLayout(l);
        _lblDisplayMode.Text = AppStrings.LblDisplayMode(l);
        _modeBtns[TaskbarDisplayMode.DynamicCompact].Text = AppStrings.ModeCShort(l);
        _modeBtns[TaskbarDisplayMode.FourPortGrid].Text = AppStrings.ModeBShort(l);
        _modeBtns[TaskbarDisplayMode.PowerBarOnly].Text = AppStrings.ModeAShort(l);

        _lblAnchor.Text = AppStrings.LblAnchor(l);
        _anchorBtns[TaskbarAnchorSide.TrayLeft].Text = AppStrings.AnchorTrayLeft(l);
        _anchorBtns[TaskbarAnchorSide.TaskbarLeft].Text = AppStrings.AnchorTaskbarLeft(l);

        _lblOffsetX.Text = AppStrings.LblOffsetX(l);
        _lblPollSec.Text = AppStrings.LblPollSec(l);
        _hintDragPoll.Text = AppStrings.HintDragAndPoll(l);

        _secGeneralTitle.Text = AppStrings.SecGeneral(l);
        _lblShowOverlay.Text = AppStrings.ToggleShowOverlay(l);
        _lblHideFullscreen.Text = AppStrings.ToggleHideFullscreen(l);
        _lblAutoStart.Text = AppStrings.ToggleAutoStart(l);

        _saveBtn.Text = AppStrings.BtnSave(l);
        _cancelBtn.Text = AppStrings.BtnCancel(l);
    }

    private void PreviewThemeLive()
    {
        bool isLight = UiTheme.ResolveIsLight(_selectedThemeMode, forTaskbar: false);
        _theme = UiTheme.Create(isLight);
        ApplyTheme(_theme);
    }

    private void ApplyTheme(UiTheme t)
    {
        BackColor = t.WindowBg;
        ForeColor = t.TextPrimary;

        if (IsHandleCreated)
            TaskbarHelper.ApplyWin11RoundedCorners(Handle, darkMode: !t.IsLight);

        foreach (var c in _cards)
        {
            c.FillColor = t.SurfaceBg;
            c.BorderColor = t.Border;
            c.Invalidate();
        }

        foreach (var l in _primaryLabels) l.ForeColor = t.TextPrimary;
        foreach (var l in _mutedLabels) l.ForeColor = t.TextMuted;

        void StylePill(FluentPillButton b, Color? customSelected = null)
        {
            b.NormalBg = t.SurfaceAltBg;
            b.HoverBg = t.SurfaceHoverBg;
            b.SelectedBg = customSelected ?? t.Accent;
            b.BorderColor = t.Border;
            b.NormalForeColor = t.TextPrimary;
            b.SelectedForeColor = Color.White;
            b.Invalidate();
        }

        StylePill(_tabConnBtn);
        StylePill(_tabUiBtn);
        StylePill(_qrStartBtn);
        StylePill(_copyUrlBtn);
        StylePill(_applyCloudBtn, t.Success);
        StylePill(_bleScanBtn);
        StylePill(_saveBtn);
        StylePill(_cancelBtn);

        foreach (var b in _langBtns.Values) StylePill(b);
        foreach (var b in _appThemeBtns.Values) StylePill(b);
        foreach (var b in _tbThemeBtns.Values) StylePill(b);
        foreach (var b in _modeBtns.Values) StylePill(b);
        foreach (var b in _anchorBtns.Values) StylePill(b);

        foreach (var sw in new[] { _showTokenToggle, _showOverlayToggle, _hideFullscreenToggle, _autoStartToggle })
        {
            sw.OnColor = t.Accent;
            sw.OffColor = t.ToggleOffTrack;
            sw.ThumbColor = t.ToggleThumb;
            sw.Invalidate();
        }

        foreach (var tb in new[] { _macBox, _bleAddrBox, _tokenBox })
        {
            tb.BackColor = t.InputBg;
            tb.ForeColor = t.TextPrimary;
        }

        _serverCombo.BackColor = t.InputBg;
        _serverCombo.ForeColor = t.TextPrimary;

        foreach (var num in new[] { _offsetNum, _pollNum })
        {
            num.BackColor = t.InputBg;
            num.ForeColor = t.TextPrimary;
        }

        foreach (var lv in new[] { _cloudList, _bleList })
        {
            lv.BackColor = t.InputBg;
            lv.ForeColor = t.TextPrimary;
        }

        _allDevicesCheck.ForeColor = t.TextPrimary;
        _qrPicture.BackColor = t.InputBg;
        Invalidate(true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TaskbarHelper.ApplyWin11RoundedCorners(Handle, darkMode: !_theme.IsLight);
    }

    private string GetSelectedServerCode() => _serverCombo.SelectedIndex switch
    {
        1 => "sg",
        2 => "de",
        3 => "us",
        4 => "ru",
        5 => "i2",
        _ => "cn"
    };

    private async Task StartQrAuthAsync()
    {
        _qrCts?.Cancel();
        _qrCts = new CancellationTokenSource();
        var ct = _qrCts.Token;

        _qrHasCustomStatus = true;
        _qrStartBtn.Enabled = false;
        _applyCloudBtn.Enabled = false;
        _cloudList.Items.Clear();
        _qrStatusLabel.ForeColor = _theme.Warning;
        _qrStatusLabel.Text = AppStrings.QrRequesting(_selectedLang);

        try
        {
            using var cloud = new XiaomiCloudQrClient(GetSelectedServerCode());
            var session = await cloud.RequestQrSessionAsync(ct);
            _currentLoginUrl = session.LoginUrl;
            _copyUrlBtn.Enabled = !string.IsNullOrWhiteSpace(_currentLoginUrl);

            if (!string.IsNullOrWhiteSpace(session.QrImageUrl))
            {
                try
                {
                    var imgBytes = await cloud.DownloadQrImageAsync(session.QrImageUrl, ct);
                    using var ms = new MemoryStream(imgBytes);
                    _qrPicture.Image?.Dispose();
                    _qrPicture.Image = Image.FromStream(ms);
                }
                catch { }
            }

            _qrStatusLabel.Text = AppStrings.QrWaitingScan(_selectedLang);
            await cloud.WaitForQrConfirmationAsync(session.LongPollUrl, TimeSpan.FromMinutes(3), ct);

            _qrStatusLabel.ForeColor = _theme.Success;
            _qrStatusLabel.Text = AppStrings.QrQuerying(_selectedLang);

            var devices = await cloud.ListDevicesAsync(onlyCuktech: !_allDevicesCheck.Checked, ct);
            _cloudList.Items.Clear();
            foreach (var d in devices)
            {
                var item = new ListViewItem(d.Name);
                item.SubItems.Add(d.Mac);
                item.SubItems.Add(d.BestBleToken);
                item.Tag = d;
                _cloudList.Items.Add(item);
            }

            if (devices.Count == 0)
            {
                _qrStatusLabel.ForeColor = _theme.Warning;
                _qrStatusLabel.Text = AppStrings.QrNotFound(_selectedLang);
            }
            else
            {
                _cloudList.Items[0].Selected = true;
                _applyCloudBtn.Enabled = true;
                _applyCloudBtn.Selected = true;
                _qrStatusLabel.ForeColor = _theme.Success;
                _qrStatusLabel.Text = AppStrings.QrFoundCount(_selectedLang, devices.Count);
            }
        }
        catch (OperationCanceledException)
        {
            _qrStatusLabel.Text = AppStrings.QrCanceled(_selectedLang);
        }
        catch (Exception ex)
        {
            _qrStatusLabel.ForeColor = _theme.Danger;
            _qrStatusLabel.Text = AppStrings.QrFailed(_selectedLang, ex.Message);
        }
        finally
        {
            if (!IsDisposed) _qrStartBtn.Enabled = true;
        }
    }

    private void ApplySelectedCloudDevice()
    {
        if (_cloudList.SelectedItems.Count == 0) return;
        if (_cloudList.SelectedItems[0].Tag is CloudDeviceInfo d)
        {
            _macBox.Text = d.Mac;
            _tokenBox.Text = d.BestBleToken;
            _config.Name = d.Name;
            _config.Did = d.Did;
            _config.Model = d.Model;
            _qrHasCustomStatus = true;
            _qrStatusLabel.ForeColor = _theme.Success;
            _qrStatusLabel.Text = AppStrings.QrApplied(_selectedLang, d.Name, d.Mac);
        }
    }

    private async Task StartBleScanAsync()
    {
        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();
        var ct = _scanCts.Token;

        _bleScanBtn.Enabled = false;
        _bleScanBtn.Text = AppStrings.BtnBleScanning(_selectedLang);
        _bleList.Items.Clear();

        try
        {
            var found = await WinRtBleTransport.ScanChargersAsync(TimeSpan.FromSeconds(6), ct);
            foreach (var d in found)
            {
                var item = new ListViewItem(d.LikelyCuktech10Ultra ? "★" : "");
                item.SubItems.Add(d.Name);
                item.SubItems.Add(d.Address);
                item.SubItems.Add(d.Mac ?? "-");
                item.SubItems.Add($"{d.Rssi} dBm");
                item.Tag = d;
                _bleList.Items.Add(item);
            }

            if (found.Count == 0)
            {
                var empty = new ListViewItem("-");
                empty.SubItems.Add(AppStrings.BleNoneFound(_selectedLang));
                _bleList.Items.Add(empty);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, AppStrings.BleScanErrorTitle(_selectedLang), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            if (!IsDisposed)
            {
                _bleScanBtn.Text = AppStrings.BtnBleScan(_selectedLang);
                _bleScanBtn.Enabled = true;
            }
        }
    }

    private void OnSaveClicked(object? sender, EventArgs e)
    {
        string mac = string.IsNullOrWhiteSpace(_macBox.Text) ? "" : ChargerCodecs.NormalizeMac(_macBox.Text);
        string bleAddr = string.IsNullOrWhiteSpace(_bleAddrBox.Text) ? "" : ChargerCodecs.NormalizeMac(_bleAddrBox.Text);
        string token = _tokenBox.Text.Trim();

        if (!string.IsNullOrEmpty(token))
        {
            try
            {
                Core.Protocol.MiBleCrypto.ParseTokenHex(token);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, AppStrings.InvalidTokenTitle(_selectedLang), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }

        _config.Mac = mac;
        _config.BleAddress = bleAddr;
        _config.Token = token;
        _config.CloudServer = GetSelectedServerCode();
        _config.Language = _selectedLang;
        _config.ThemeMode = _selectedThemeMode;
        _config.TaskbarThemeMode = _selectedTaskbarThemeMode;
        _config.DisplayMode = _selectedDisplayMode;
        _config.AnchorSide = _selectedAnchorSide;
        _config.OffsetX = (int)_offsetNum.Value;
        _config.PollIntervalSeconds = (int)_pollNum.Value;
        _config.ShowTaskbarOverlay = _showOverlayToggle.Checked;
        _config.HideInFullscreen = _hideFullscreenToggle.Checked;

        try { TaskbarHelper.SetAutoStart(_autoStartToggle.Checked); } catch { }

        _onSave(_config);
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _qrCts?.Cancel();
        _qrCts?.Dispose();
        _scanCts?.Cancel();
        _scanCts?.Dispose();
        _qrPicture.Image?.Dispose();
        base.OnFormClosing(e);
    }
}
