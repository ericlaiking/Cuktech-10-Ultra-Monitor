using System.Diagnostics;
using Cuktech.App.Ble;
using Cuktech.App.Services;
using Cuktech.Core.Client;
using Cuktech.Core.Cloud;
using Cuktech.Core.Config;
using Cuktech.Core.Device;
using Cuktech.Core.Updates;

namespace Cuktech.App.UI;

/// <summary>
/// Clean, intuitive, zero-clipping Fluent Settings dialog with live ZH/EN language switching,
/// live Theme &amp; Accent preview, built-in Xiaomi QR Token retrieval, and native BLE scanner.
/// </summary>
public sealed class SettingsForm : Form
{
    private readonly AppConfig _config;
    private readonly Action<AppConfig> _onSave;
    private readonly ChargerConnectionManager? _manager;
    private readonly AppUpdateService _updateService;
    private readonly Action? _requestAppExit;
    private UiTheme _theme;

    private UiLanguage _selectedLang;
    private AppThemeMode _selectedThemeMode;
    private AppThemeMode _selectedTaskbarThemeMode;
    private TaskbarDisplayMode _selectedDisplayMode;
    private TaskbarAnchorSide _selectedAnchorSide;
    private bool _suppressAutoSave = true;

    // Top nav pills
    private readonly FluentPillButton _tabConnBtn;
    private readonly FluentPillButton _tabUiBtn;
    private readonly FluentPillButton _tabProtoAboutBtn;
    private readonly Label _autoSavedLabel;
    private readonly System.Windows.Forms.Timer _autoSavedTimer;
    private readonly Panel _pageConn;
    private readonly Panel _pageUi;
    private readonly Panel _pageProtoAbout;

    // Page 1: BLE & Token
    private readonly Label _secCredTitle;
    private readonly Label _lblMac;
    private readonly Label _lblBleAddr;
    private readonly Label _lblToken;
    private readonly Label _lblShowPlain;
    private readonly Label _hintOffline;
    private readonly FluentPillButton _applyCredBtn;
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
    private readonly Label _lblTargetMonitor;
    private readonly Label _lblCrowdedPolicy;
    private readonly Label _lblOffsetX;
    private readonly Label _lblPollSec;
    private readonly Label _hintDragPoll;
    private readonly Label _hintMultiMonitor;
    private readonly Dictionary<TaskbarDisplayMode, FluentPillButton> _modeBtns = new();
    private readonly Dictionary<TaskbarAnchorSide, FluentPillButton> _anchorBtns = new();
    private readonly ComboBox _monitorCombo;
    private readonly List<string> _monitorDeviceKeys = [];
    private readonly ComboBox _crowdedCombo;
    private readonly FluentPillButton _winTbSettingsBtn;
    private readonly NumericUpDown _offsetNum;
    private readonly NumericUpDown _pollNum;

    private readonly Label _secGeneralTitle;
    private readonly Label _lblShowOverlay;
    private readonly Label _lblHideFullscreen;
    private readonly Label _lblConfirmPowerOff;
    private readonly Label _lblCrowdedNotify;
    private readonly Label _lblAutoStart;
    private readonly Label _lblAutoUpdateCheck;
    private readonly FluentToggleSwitch _showOverlayToggle;
    private readonly FluentToggleSwitch _hideFullscreenToggle;
    private readonly FluentToggleSwitch _confirmPowerOffToggle;
    private readonly FluentToggleSwitch _crowdedNotifyToggle;
    private readonly FluentToggleSwitch _autoStartToggle;
    private readonly FluentToggleSwitch _autoUpdateCheckToggle;

    // Page 3: Per-Port Fast-Charge Protocols & About / OTA
    private readonly Label _secProtoTitle;
    private readonly FluentPillButton _resetChargerBtn;
    private readonly Label _lblProtoStatus;
    private readonly Label _lblProtoDescC1;
    private readonly Label _lblProtoDescC2;
    private readonly Label _lblProtoDescC3;
    private readonly Label _lblProtoDescA;
    private readonly FluentPillButton _btnC1Pd;
    private readonly FluentPillButton _btnC1Pps;
    private readonly FluentPillButton _btnC1Ufcs;
    private readonly FluentPillButton _btnC2Pd;
    private readonly FluentPillButton _btnC2Pps;
    private readonly FluentPillButton _btnC2Ufcs;
    private readonly FluentPillButton _btnC3Ufcs;
    private readonly FluentPillButton _btnC3Scp;
    private readonly FluentPillButton _btnAUfcs;
    private readonly FluentPillButton _btnAScp;
    private readonly Label _hintProtoRenegotiate;

    private readonly Label _secAboutTitle;
    private readonly PictureBox _aboutIconBox;
    private readonly Label _lblAboutAppName;
    private readonly Label _lblAboutVersions;
    private readonly Label _lblAboutRuntime;
    private readonly FluentPillButton _checkUpdateBtn;
    private readonly FluentPillButton _installUpdateBtn;
    private readonly FluentPillButton _openGitHubBtn;
    private readonly FluentPillButton _openConfigBtn;
    private readonly Label _lblUpdateStatus;
    private readonly FluentProgressBar _updateProgressBar;
    private readonly TextBox _releaseNotesBox;

    private CancellationTokenSource? _updateCts;
    private ReleaseUpdateInfo? _latestUpdate;
    private bool _updateStatusIsCustom;

    // Footer
    private readonly Label _footerVersionLabel;
    private readonly FluentPillButton _closeBtn;

    private readonly List<Label> _primaryLabels = [];
    private readonly List<Label> _mutedLabels = [];
    private readonly List<FluentCard> _cards = [];

    public SettingsForm(
        AppConfig config,
        Action<AppConfig> onSave,
        ChargerConnectionManager? manager = null,
        AppUpdateService? updateService = null,
        Action? requestAppExit = null,
        int initialTab = 0)
    {
        _config = config;
        _onSave = onSave;
        _manager = manager;
        _updateService = updateService ?? new AppUpdateService();
        _requestAppExit = requestAppExit;
        _latestUpdate = _updateService.LastCheckedResult;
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
        ClientSize = new Size(712, 768);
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

        // ══════════ Top Navigation Bar (Pills Left + Auto-Saved Pill Right) ══════════
        var navBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 10)
        };
        navBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        navBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var navFlow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };

        _tabConnBtn = new FluentPillButton
        {
            Size = new Size(156, 33),
            CornerRadius = 8,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            Selected = true,
            Margin = new Padding(0, 0, 8, 0)
        };
        _tabUiBtn = new FluentPillButton
        {
            Size = new Size(156, 33),
            CornerRadius = 8,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            Selected = false,
            Margin = new Padding(0, 0, 8, 0)
        };
        _tabProtoAboutBtn = new FluentPillButton
        {
            Size = new Size(156, 33),
            CornerRadius = 8,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            Selected = false,
            Margin = Padding.Empty
        };
        _tabConnBtn.Click += (_, _) => SwitchPage(0);
        _tabUiBtn.Click += (_, _) => SwitchPage(1);
        _tabProtoAboutBtn.Click += (_, _) => SwitchPage(2);
        navFlow.Controls.AddRange([_tabConnBtn, _tabUiBtn, _tabProtoAboutBtn]);

        _autoSavedLabel = new Label
        {
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 8.4f, FontStyle.Bold),
            Anchor = AnchorStyles.Right,
            Visible = false,
            Margin = new Padding(8, 8, 2, 0)
        };
        _autoSavedTimer = new System.Windows.Forms.Timer { Interval = 2200 };
        _autoSavedTimer.Tick += (_, _) => { _autoSavedTimer.Stop(); _autoSavedLabel.Visible = false; };

        navBar.Controls.Add(navFlow, 0, 0);
        navBar.Controls.Add(_autoSavedLabel, 1, 0);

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

        var credFooter = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 4, 0, 0)
        };
        credFooter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        credFooter.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _hintOffline = CreateMutedLabel();
        _hintOffline.Anchor = AnchorStyles.Left;
        _hintOffline.Margin = new Padding(0, 6, 8, 0);

        _applyCredBtn = new FluentPillButton
        {
            Size = new Size(154, 29),
            CornerRadius = 7,
            Selected = true,
            Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
            Margin = Padding.Empty
        };
        _applyCredBtn.Click += OnApplyCredentialsClicked;

        credFooter.Controls.Add(_hintOffline, 0, 0);
        credFooter.Controls.Add(_applyCredBtn, 1, 0);
        manualGrid.SetColumnSpan(credFooter, 4);
        manualGrid.Controls.Add(credFooter, 0, 3);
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
            Font = new Font("Segoe UI", 8.5f),
            Margin = Padding.Empty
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
                AutoSavePreferences();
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
                AutoSavePreferences();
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
                AutoSavePreferences();
            };
            _tbThemeBtns[mode] = btn;
            tbThemeFlow.Controls.Add(btn);
        }
        lookGrid.Controls.Add(_lblTbTheme, 0, 3);
        lookGrid.Controls.Add(tbThemeFlow, 1, 3);
        lookCard.Controls.Add(lookGrid);

        // Card 2: Taskbar Layout & Zero-Overlap Multi-Monitor Controls
        var tbCard = CreateCard(10);
        var tbGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 8,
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
                Size = new Size(106, 28),
                CornerRadius = 7,
                Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
                Selected = _selectedDisplayMode == m,
                Margin = new Padding(0, 0, 8, 0)
            };
            btn.Click += (_, _) =>
            {
                _selectedDisplayMode = m;
                foreach (var kv in _modeBtns) kv.Value.Selected = kv.Key == m;
                AutoSavePreferences();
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
                Size = new Size(124, 28),
                CornerRadius = 7,
                Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
                Selected = _selectedAnchorSide == a,
                Margin = new Padding(0, 0, 8, 0)
            };
            btn.Click += (_, _) =>
            {
                _selectedAnchorSide = a;
                foreach (var kv in _anchorBtns) kv.Value.Selected = kv.Key == a;
                AutoSavePreferences();
            };
            _anchorBtns[a] = btn;
            anchorFlow.Controls.Add(btn);
        }
        tbGrid.Controls.Add(_lblAnchor, 0, 2);
        tbGrid.Controls.Add(anchorFlow, 1, 2);

        // Target Monitor selector
        _lblTargetMonitor = CreateFieldLabel();
        _monitorCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 220,
            Margin = new Padding(0, 2, 8, 6)
        };
        _monitorCombo.SelectedIndexChanged += (_, _) => AutoSavePreferences();
        tbGrid.Controls.Add(_lblTargetMonitor, 0, 3);
        tbGrid.Controls.Add(_monitorCombo, 1, 3);

        // Crowded Taskbar Behavior + Windows Taskbar Settings shortcut
        _lblCrowdedPolicy = CreateFieldLabel();
        var crowdedRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 2, 0, 5)
        };
        _crowdedCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 248,
            Margin = new Padding(0, 1, 8, 0)
        };
        _crowdedCombo.SelectedIndexChanged += (_, _) => AutoSavePreferences();
        _winTbSettingsBtn = new FluentPillButton
        {
            Size = new Size(140, 26),
            CornerRadius = 7,
            Font = new Font("Segoe UI", 8.2f),
            Margin = Padding.Empty
        };
        _winTbSettingsBtn.Click += (_, _) => TaskbarHelper.OpenWindowsTaskbarSettings();
        crowdedRow.Controls.AddRange([_crowdedCombo, _winTbSettingsBtn]);
        tbGrid.Controls.Add(_lblCrowdedPolicy, 0, 4);
        tbGrid.Controls.Add(crowdedRow, 1, 4);

        _lblOffsetX = CreateFieldLabel();
        var numRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 2, 0, 4)
        };
        _offsetNum = new NumericUpDown
        {
            Width = 76,
            Minimum = 0,
            Maximum = 3840,
            Value = Math.Clamp(config.OffsetX, 0, 3840),
            Margin = new Padding(0, 0, 24, 0)
        };
        _offsetNum.ValueChanged += (_, _) => AutoSavePreferences();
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
        _pollNum.ValueChanged += (_, _) => AutoSavePreferences();
        numRow.Controls.AddRange([_offsetNum, _lblPollSec, _pollNum]);
        tbGrid.Controls.Add(_lblOffsetX, 0, 5);
        tbGrid.Controls.Add(numRow, 1, 5);

        _hintDragPoll = CreateMutedLabel();
        _hintDragPoll.Margin = new Padding(0, 2, 0, 0);
        tbGrid.SetColumnSpan(_hintDragPoll, 2);
        tbGrid.Controls.Add(_hintDragPoll, 0, 6);

        _hintMultiMonitor = CreateMutedLabel();
        _hintMultiMonitor.MaximumSize = new Size(630, 0);
        _hintMultiMonitor.Margin = new Padding(0, 4, 0, 0);
        _hintMultiMonitor.Visible = Screen.AllScreens.Length > 1 && TaskbarHelper.GetWindowsTaskbarSettings().MultiMonitorAppMode == 0;
        tbGrid.SetColumnSpan(_hintMultiMonitor, 2);
        tbGrid.Controls.Add(_hintMultiMonitor, 0, 7);
        tbCard.Controls.Add(tbGrid);

        // Card 3: General Switches (auto-saved immediately)
        var generalCard = CreateCard(0);
        var genGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 7,
            BackColor = Color.Transparent
        };
        genGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        genGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _secGeneralTitle = CreateSectionTitle();
        genGrid.SetColumnSpan(_secGeneralTitle, 2);
        genGrid.Controls.Add(_secGeneralTitle, 0, 0);

        (_lblShowOverlay, _showOverlayToggle) = AddToggleRow(genGrid, 1, config.ShowTaskbarOverlay);
        (_lblHideFullscreen, _hideFullscreenToggle) = AddToggleRow(genGrid, 2, config.HideInFullscreen);
        (_lblConfirmPowerOff, _confirmPowerOffToggle) = AddToggleRow(genGrid, 3, config.ConfirmHighLoadPowerOff);
        (_lblCrowdedNotify, _crowdedNotifyToggle) = AddToggleRow(genGrid, 4, config.ShowCrowdedNotification);
        (_lblAutoStart, _autoStartToggle) = AddToggleRow(genGrid, 5, TaskbarHelper.IsAutoStartEnabled());
        (_lblAutoUpdateCheck, _autoUpdateCheckToggle) = AddToggleRow(genGrid, 6, config.CheckUpdatesOnStartup);

        _showOverlayToggle.ToggledByUser += (_, _) => AutoSavePreferences();
        _hideFullscreenToggle.ToggledByUser += (_, _) => AutoSavePreferences();
        _confirmPowerOffToggle.ToggledByUser += (_, _) => AutoSavePreferences();
        _crowdedNotifyToggle.ToggledByUser += (_, _) => AutoSavePreferences();
        _autoStartToggle.ToggledByUser += (_, _) => AutoSavePreferences();
        _autoUpdateCheckToggle.ToggledByUser += (_, _) => AutoSavePreferences();
        generalCard.Controls.Add(genGrid);

        uiStack.Controls.Add(lookCard, 0, 0);
        uiStack.Controls.Add(tbCard, 0, 1);
        uiStack.Controls.Add(generalCard, 0, 2);
        _pageUi.Controls.Add(uiStack);

        // ────────── PAGE 3: Per-Port Protocols & About / OTA ──────────
        _pageProtoAbout = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.Transparent, Visible = false };
        var paStack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        paStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        // Card 1: Per-Port Fast-Charge Protocols
        var protoCard = CreateCard(10);
        var protoRoot = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Color.Transparent
        };
        protoRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var protoHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 2)
        };
        protoHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        protoHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _secProtoTitle = CreateSectionTitle();
        _secProtoTitle.Margin = new Padding(0, 3, 0, 4);
        _resetChargerBtn = new FluentPillButton
        {
            Size = new Size(134, 26),
            CornerRadius = 7,
            Font = new Font("Segoe UI", 8.2f),
            Margin = new Padding(8, 0, 0, 4)
        };
        _resetChargerBtn.Click += async (_, _) => await ResetChargerDefaultsAsync();
        protoHeader.Controls.Add(_secProtoTitle, 0, 0);
        protoHeader.Controls.Add(_resetChargerBtn, 1, 0);
        protoRoot.Controls.Add(protoHeader, 0, 0);

        _lblProtoStatus = new Label
        {
            Font = new Font("Segoe UI", 8.4f),
            AutoSize = true,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 8)
        };
        protoRoot.Controls.Add(_lblProtoStatus, 0, 1);

        var protoMatrix = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 3,
            RowCount = 4,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 6)
        };
        protoMatrix.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        protoMatrix.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        protoMatrix.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        FluentPillButton CreateProtoChip(string text, Func<ExtendedProtocolSwitches, ExtendedProtocolSwitches> toggler)
        {
            var b = new FluentPillButton
            {
                Text = text,
                Size = new Size(74, 28),
                CornerRadius = 7,
                Font = new Font("Segoe UI Semibold", 8.4f, FontStyle.Bold),
                Margin = new Padding(6, 2, 0, 2)
            };
            b.Click += async (_, _) =>
            {
                if (_manager is null || !_manager.LatestState.Connected || !_manager.LatestState.SpecV2Supported)
                    return;
                var next = toggler(_manager.LatestState.ProtocolV2);
                b.Selected = !b.Selected;
                await _manager.SetProtocolSwitchesV2Async(next);
            };
            return b;
        }

        Label AddPortRow(int rowIdx, string portTitle, FluentPillButton[] chips)
        {
            var pLbl = new Label
            {
                Text = portTitle,
                Font = new Font("Segoe UI Semibold", 9.2f, FontStyle.Bold),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Height = 36
            };
            _primaryLabels.Add(pLbl);

            var dLbl = new Label
            {
                Font = new Font("Segoe UI", 8.3f),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };
            _mutedLabels.Add(dLbl);

            var chipFlow = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.Transparent,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, 2, 0, 2)
            };
            chipFlow.Controls.AddRange(chips);

            protoMatrix.Controls.Add(pLbl, 0, rowIdx);
            protoMatrix.Controls.Add(dLbl, 1, rowIdx);
            protoMatrix.Controls.Add(chipFlow, 2, rowIdx);
            return dLbl;
        }

        _btnC1Pd = CreateProtoChip("PD", s => s with { C1Pd = !s.C1Pd });
        _btnC1Pps = CreateProtoChip("PPS", s => s with { C1Pps = !s.C1Pps });
        _btnC1Ufcs = CreateProtoChip("UFCS", s => s with { C1Ufcs = !s.C1Ufcs });
        _lblProtoDescC1 = AddPortRow(0, "C1", [_btnC1Pd, _btnC1Pps, _btnC1Ufcs]);

        _btnC2Pd = CreateProtoChip("PD", s => s with { C2Pd = !s.C2Pd });
        _btnC2Pps = CreateProtoChip("PPS", s => s with { C2Pps = !s.C2Pps });
        _btnC2Ufcs = CreateProtoChip("UFCS", s => s with { C2Ufcs = !s.C2Ufcs });
        _lblProtoDescC2 = AddPortRow(1, "C2", [_btnC2Pd, _btnC2Pps, _btnC2Ufcs]);

        _btnC3Ufcs = CreateProtoChip("UFCS", s => s with { C3Ufcs = !s.C3Ufcs });
        _btnC3Scp = CreateProtoChip("SCP", s => s with { C3Scp = !s.C3Scp });
        _lblProtoDescC3 = AddPortRow(2, "C3", [_btnC3Ufcs, _btnC3Scp]);

        _btnAUfcs = CreateProtoChip("UFCS", s => s with { AUfcs = !s.AUfcs });
        _btnAScp = CreateProtoChip("SCP", s => s with { AScp = !s.AScp });
        _lblProtoDescA = AddPortRow(3, "USB-A", [_btnAUfcs, _btnAScp]);

        protoRoot.Controls.Add(protoMatrix, 0, 2);

        _hintProtoRenegotiate = CreateMutedLabel();
        _hintProtoRenegotiate.Margin = new Padding(0, 2, 0, 0);
        protoRoot.Controls.Add(_hintProtoRenegotiate, 0, 3);
        protoCard.Controls.Add(protoRoot);

        // Card 2: About & Software Updates (App OTA)
        var aboutCard = CreateCard(0);
        var aboutRoot = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 6,
            BackColor = Color.Transparent
        };
        aboutRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _secAboutTitle = CreateSectionTitle();
        aboutRoot.Controls.Add(_secAboutTitle, 0, 0);

        var idRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 10)
        };
        idRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
        idRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _aboutIconBox = new PictureBox
        {
            Size = new Size(44, 44),
            SizeMode = PictureBoxSizeMode.Zoom,
            Margin = new Padding(0, 2, 10, 0)
        };
        if (appIcon is not null)
        {
            try { _aboutIconBox.Image = new Icon(appIcon, 48, 48).ToBitmap(); } catch { }
        }

        var idInfoStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        _lblAboutAppName = new Label
        {
            Text = "CUKTECH 10 Ultra Monitor",
            Font = new Font("Segoe UI Semibold", 10.2f, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 2)
        };
        _primaryLabels.Add(_lblAboutAppName);

        _lblAboutVersions = new Label
        {
            Font = new Font("Segoe UI", 8.6f),
            AutoSize = true,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 2)
        };
        _primaryLabels.Add(_lblAboutVersions);

        _lblAboutRuntime = CreateMutedLabel();
        _lblAboutRuntime.Margin = Padding.Empty;

        idInfoStack.Controls.Add(_lblAboutAppName, 0, 0);
        idInfoStack.Controls.Add(_lblAboutVersions, 0, 1);
        idInfoStack.Controls.Add(_lblAboutRuntime, 0, 2);

        idRow.Controls.Add(_aboutIconBox, 0, 0);
        idRow.Controls.Add(idInfoStack, 1, 0);
        aboutRoot.Controls.Add(idRow, 0, 1);

        var aboutBtns = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 8)
        };

        _checkUpdateBtn = new FluentPillButton
        {
            Size = new Size(122, 30),
            CornerRadius = 7,
            Selected = true,
            Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
            Margin = new Padding(0, 0, 8, 0)
        };
        _checkUpdateBtn.Click += async (_, _) => await CheckForUpdatesAsync();

        _installUpdateBtn = new FluentPillButton
        {
            Size = new Size(168, 30),
            CornerRadius = 7,
            Selected = true,
            Visible = false,
            Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
            Margin = new Padding(0, 0, 8, 0)
        };
        _installUpdateBtn.Click += async (_, _) => await InstallLatestUpdateAsync();

        _openGitHubBtn = new FluentPillButton
        {
            Size = new Size(116, 30),
            CornerRadius = 7,
            Font = new Font("Segoe UI", 8.5f),
            Margin = new Padding(0, 0, 8, 0)
        };
        _openGitHubBtn.Click += (_, _) => AppUpdateService.OpenUrlInBrowser(AppUpdateService.RepoUrl);

        _openConfigBtn = new FluentPillButton
        {
            Size = new Size(106, 30),
            CornerRadius = 7,
            Font = new Font("Segoe UI", 8.5f),
            Margin = Padding.Empty
        };
        _openConfigBtn.Click += (_, _) => OpenConfigDirectory();

        aboutBtns.Controls.AddRange([_checkUpdateBtn, _installUpdateBtn, _openGitHubBtn, _openConfigBtn]);
        aboutRoot.Controls.Add(aboutBtns, 0, 2);

        _lblUpdateStatus = CreateMutedLabel();
        _lblUpdateStatus.Margin = new Padding(0, 0, 0, 6);
        aboutRoot.Controls.Add(_lblUpdateStatus, 0, 3);

        _updateProgressBar = new FluentProgressBar
        {
            Dock = DockStyle.Fill,
            Height = 8,
            Visible = false,
            Margin = new Padding(0, 0, 0, 8)
        };
        aboutRoot.Controls.Add(_updateProgressBar, 0, 4);

        _releaseNotesBox = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.FixedSingle,
            Dock = DockStyle.Fill,
            Height = 112,
            Font = new Font("Segoe UI", 8.4f),
            Visible = false,
            Margin = Padding.Empty
        };
        aboutRoot.Controls.Add(_releaseNotesBox, 0, 5);
        aboutCard.Controls.Add(aboutRoot);

        paStack.Controls.Add(protoCard, 0, 0);
        paStack.Controls.Add(aboutCard, 0, 1);
        _pageProtoAbout.Controls.Add(paStack);

        pageHost.Controls.Add(_pageConn);
        pageHost.Controls.Add(_pageUi);
        pageHost.Controls.Add(_pageProtoAbout);

        // ══════════ Bottom Footer: Version Info (Left) + Close Button (Right) ══════════
        var bottomBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 10, 0, 2),
            Margin = Padding.Empty
        };
        bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _footerVersionLabel = new Label
        {
            Text = $"CUKTECH 10 Ultra Monitor · {AppUpdateService.CurrentVersionText}",
            Font = new Font("Segoe UI", 8.3f),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };
        _mutedLabels.Add(_footerVersionLabel);

        _closeBtn = new FluentPillButton
        {
            Size = new Size(96, 33),
            CornerRadius = 8,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            Margin = Padding.Empty
        };
        _closeBtn.Click += (_, _) => Close();

        bottomBar.Controls.Add(_footerVersionLabel, 0, 0);
        bottomBar.Controls.Add(_closeBtn, 1, 0);

        root.Controls.Add(navBar, 0, 0);
        root.Controls.Add(pageHost, 0, 1);
        root.Controls.Add(bottomBar, 0, 2);
        Controls.Add(root);

        ConfigureFluentListView(_cloudList);
        ConfigureFluentListView(_bleList);
        ConfigureFluentComboBox(_serverCombo);
        ConfigureFluentComboBox(_monitorCombo);
        ConfigureFluentComboBox(_crowdedCombo);

        if (_manager is not null)
            _manager.StateUpdated += OnChargerStateUpdated;

        ApplyLanguage();
        ApplyTheme(_theme);
        SyncChargerStateToProtocolsAndAbout();
        SyncUpdateInfoToUi();
        SwitchPage(Math.Clamp(initialTab, 0, 2));
        _suppressAutoSave = false;
    }

    private void ConfigureFluentComboBox(ComboBox cb)
    {
        cb.FlatStyle = FlatStyle.Flat;
        cb.DrawMode = DrawMode.OwnerDrawFixed;
        cb.DrawItem += (_, e) =>
        {
            if (e.Index < 0 || e.Index >= cb.Items.Count) return;
            bool selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            Color bgClr = selected ? _theme.AccentButtonBg : _theme.InputBg;
            Color fgClr = selected ? Color.White : _theme.TextPrimary;
            using (var br = new SolidBrush(bgClr))
                e.Graphics.FillRectangle(br, e.Bounds);
            string txt = cb.Items[e.Index]?.ToString() ?? "";
            var textRect = new Rectangle(e.Bounds.Left + 5, e.Bounds.Top, Math.Max(0, e.Bounds.Width - 8), e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                txt,
                cb.Font,
                textRect,
                fgClr,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
    }

    private void ConfigureFluentListView(ListView lv)
    {
        lv.OwnerDraw = true;
        lv.Resize += (_, _) => StretchLastColumnToFill(lv);
        lv.HandleCreated += (_, _) => StretchLastColumnToFill(lv);
        lv.DrawColumnHeader += (_, e) =>
        {
            using (var bg = new SolidBrush(_theme.SurfaceAltBg))
                e.Graphics.FillRectangle(bg, e.Bounds);
            using (var border = new Pen(_theme.BorderSubtle, 1f))
            {
                e.Graphics.DrawLine(border, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                e.Graphics.DrawLine(border, e.Bounds.Right - 1, e.Bounds.Top + 3, e.Bounds.Right - 1, e.Bounds.Bottom - 4);
            }
            var textRect = new Rectangle(e.Bounds.Left + 6, e.Bounds.Top, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                e.Header?.Text ?? "",
                lv.Font,
                textRect,
                _theme.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        lv.DrawItem += (_, e) =>
        {
            if (e.Item is null) return;
            Color bgClr = e.Item.Selected ? _theme.AccentButtonBg : _theme.InputBg;
            using var bg = new SolidBrush(bgClr);
            e.Graphics.FillRectangle(bg, e.Bounds);
        };
        lv.DrawSubItem += (_, e) =>
        {
            if (e.Item is null || e.SubItem is null) return;
            bool selected = e.Item.Selected;
            Color bgClr = selected ? _theme.AccentButtonBg : _theme.InputBg;
            Color fgClr = selected ? Color.White : _theme.TextPrimary;
            using (var bg = new SolidBrush(bgClr))
                e.Graphics.FillRectangle(bg, e.Bounds);
            var textRect = new Rectangle(e.Bounds.Left + 6, e.Bounds.Top, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                e.SubItem.Text,
                lv.Font,
                textRect,
                fgClr,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
    }

    private static void StretchLastColumnToFill(ListView lv)
    {
        if (lv.Columns.Count == 0 || lv.ClientSize.Width <= 40) return;
        int used = 0;
        for (int i = 0; i < lv.Columns.Count - 1; i++)
            used += lv.Columns[i].Width;
        int rem = lv.ClientSize.Width - used;
        if (rem > 40)
            lv.Columns[^1].Width = rem;
    }

    private void RebuildMonitorAndCrowdedCombos()
    {
        bool prevSuppress = _suppressAutoSave;
        _suppressAutoSave = true;
        try
        {
            var l = _selectedLang;
            _monitorCombo.Items.Clear();
            _monitorDeviceKeys.Clear();

            var taskbars = TaskbarHelper.GetAllTaskbars();
            if (taskbars.Count == 0)
            {
                _monitorCombo.Items.Add(AppStrings.MonitorPrimaryLabel(l, 1));
                _monitorDeviceKeys.Add("");
            }
            else
            {
                for (int i = 0; i < taskbars.Count; i++)
                {
                    var tb = taskbars[i];
                    _monitorCombo.Items.Add(tb.IsPrimary
                        ? AppStrings.MonitorPrimaryLabel(l, i + 1)
                        : AppStrings.MonitorSecondaryLabel(l, i + 1));
                    _monitorDeviceKeys.Add(tb.IsPrimary ? "" : tb.DeviceName);
                }
            }

            int selMon = 0;
            for (int i = 0; i < _monitorDeviceKeys.Count; i++)
            {
                if (string.Equals(_monitorDeviceKeys[i], _config.TargetMonitor, StringComparison.OrdinalIgnoreCase))
                {
                    selMon = i;
                    break;
                }
            }
            if (_monitorCombo.Items.Count > 0)
                _monitorCombo.SelectedIndex = selMon;

            _crowdedCombo.Items.Clear();
            _crowdedCombo.Items.Add(AppStrings.CrowdedEvacuateThenHide(l));
            _crowdedCombo.Items.Add(AppStrings.CrowdedHideOnly(l));
            _crowdedCombo.SelectedIndex = _config.CrowdedBehavior == TaskbarCrowdedBehavior.HideToTrayOnly ? 1 : 0;
        }
        finally
        {
            _suppressAutoSave = prevSuppress;
        }
    }

    private void AutoSavePreferences()
    {
        if (_suppressAutoSave) return;

        _config.CloudServer = GetSelectedServerCode();
        _config.Language = _selectedLang;
        _config.ThemeMode = _selectedThemeMode;
        _config.TaskbarThemeMode = _selectedTaskbarThemeMode;
        _config.DisplayMode = _selectedDisplayMode;
        _config.AnchorSide = _selectedAnchorSide;
        if (_monitorCombo.SelectedIndex >= 0 && _monitorCombo.SelectedIndex < _monitorDeviceKeys.Count)
            _config.TargetMonitor = _monitorDeviceKeys[_monitorCombo.SelectedIndex];
        _config.CrowdedBehavior = _crowdedCombo.SelectedIndex == 1
            ? TaskbarCrowdedBehavior.HideToTrayOnly
            : TaskbarCrowdedBehavior.AutoEvacuateThenHide;
        _config.OffsetX = (int)_offsetNum.Value;
        _config.PollIntervalSeconds = (int)_pollNum.Value;
        _config.ShowTaskbarOverlay = _showOverlayToggle.Checked;
        _config.HideInFullscreen = _hideFullscreenToggle.Checked;
        _config.ConfirmHighLoadPowerOff = _confirmPowerOffToggle.Checked;
        _config.ShowCrowdedNotification = _crowdedNotifyToggle.Checked;
        _config.CheckUpdatesOnStartup = _autoUpdateCheckToggle.Checked;

        try { TaskbarHelper.SetAutoStart(_autoStartToggle.Checked); } catch { }

        _onSave(_config);
        FlashAutoSavedBadge();
    }

    private void FlashAutoSavedBadge()
    {
        _autoSavedLabel.Text = AppStrings.AutoSavedBadge(_selectedLang);
        _autoSavedLabel.ForeColor = _theme.Success;
        _autoSavedLabel.Visible = true;
        _autoSavedTimer.Stop();
        _autoSavedTimer.Start();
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
            Font = new Font("Segoe UI", 8.7f),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
            Height = 26
        };
        _primaryLabels.Add(lbl);

        var sw = new FluentToggleSwitch
        {
            Size = new Size(38, 19),
            Checked = initial,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(8, 3, 0, 3)
        };

        grid.Controls.Add(lbl, 0, row);
        grid.Controls.Add(sw, 1, row);
        return (lbl, sw);
    }

    private void SwitchPage(int index)
    {
        _pageConn.Visible = index == 0;
        _pageUi.Visible = index == 1;
        _pageProtoAbout.Visible = index == 2;
        _tabConnBtn.Selected = index == 0;
        _tabUiBtn.Selected = index == 1;
        _tabProtoAboutBtn.Selected = index == 2;
    }

    private void OnChargerStateUpdated(ChargerStateSnapshot _)
    {
        if (IsDisposed || !IsHandleCreated) return;
        BeginInvoke(SyncChargerStateToProtocolsAndAbout);
    }

    private void SyncChargerStateToProtocolsAndAbout()
    {
        var l = _selectedLang;
        var snap = _manager?.LatestState;
        bool connected = snap?.Connected == true;
        bool v2Ok = connected && snap!.SpecV2Supported;
        var p = snap?.ProtocolV2 ?? new ExtendedProtocolSwitches();

        if (connected)
        {
            _lblProtoStatus.Text = AppStrings.ProtoConnectedStatus(l, snap!.FirmwareRevision);
            _lblProtoStatus.ForeColor = _theme.Success;
        }
        else
        {
            _lblProtoStatus.Text = AppStrings.ProtoDisconnectedStatus(l);
            _lblProtoStatus.ForeColor = _theme.TextMuted;
        }

        _btnC1Pd.Selected = p.C1Pd;
        _btnC1Pps.Selected = p.C1Pps;
        _btnC1Ufcs.Selected = p.C1Ufcs;
        _btnC2Pd.Selected = p.C2Pd;
        _btnC2Pps.Selected = p.C2Pps;
        _btnC2Ufcs.Selected = p.C2Ufcs;
        _btnC3Ufcs.Selected = p.C3Ufcs;
        _btnC3Scp.Selected = p.C3Scp;
        _btnAUfcs.Selected = p.AUfcs;
        _btnAScp.Selected = p.AScp;

        foreach (var b in new[] { _btnC1Pd, _btnC1Pps, _btnC1Ufcs, _btnC2Pd, _btnC2Pps, _btnC2Ufcs, _btnC3Ufcs, _btnC3Scp, _btnAUfcs, _btnAScp })
            b.Enabled = v2Ok;

        _resetChargerBtn.Enabled = connected;

        string fwText = connected ? snap!.FirmwareRevision : "";
        _lblAboutVersions.Text = $"{AppStrings.AboutSoftwareVer(l, AppUpdateService.CurrentVersionText)}   ·   {AppStrings.AboutChargerFw(l, fwText)}";
    }

    private void SyncUpdateInfoToUi()
    {
        var l = _selectedLang;
        var info = _latestUpdate;
        if (info is null)
        {
            _installUpdateBtn.Visible = false;
            _releaseNotesBox.Visible = false;
            _tabProtoAboutBtn.NotificationDotColor = null;
            if (!_updateStatusIsCustom)
            {
                _lblUpdateStatus.ForeColor = _theme.TextMuted;
                _lblUpdateStatus.Text = AppStrings.UpdateIdleTip(l);
            }
            return;
        }

        if (info.IsUpdateAvailable)
        {
            string sizeMb = info.AssetSizeBytes > 0 ? (info.AssetSizeBytes / 1048576.0).ToString("0.0") : "--";
            _lblUpdateStatus.ForeColor = _theme.Success;
            _lblUpdateStatus.Text = AppStrings.UpdateAvailableMsg(l, info.TagName, sizeMb);
            _installUpdateBtn.Text = AppStrings.BtnInstallUpdate(l, info.TagName);
            _installUpdateBtn.Visible = true;
            _installUpdateBtn.Enabled = true;
            _tabProtoAboutBtn.NotificationDotColor = _theme.Success;

            if (!string.IsNullOrWhiteSpace(info.ReleaseNotes))
            {
                _releaseNotesBox.Text = info.ReleaseNotes.Replace("\r\n", "\n").Replace("\n", Environment.NewLine).Trim();
                _releaseNotesBox.Visible = true;
            }
            else
            {
                _releaseNotesBox.Visible = false;
            }
        }
        else
        {
            _lblUpdateStatus.ForeColor = _theme.TextSecondary;
            _lblUpdateStatus.Text = AppStrings.UpdateUpToDate(l, AppUpdateService.CurrentVersionText);
            _installUpdateBtn.Visible = false;
            _releaseNotesBox.Visible = false;
            _tabProtoAboutBtn.NotificationDotColor = null;
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        _updateCts?.Cancel();
        _updateCts = new CancellationTokenSource();
        var ct = _updateCts.Token;

        _updateStatusIsCustom = true;
        _checkUpdateBtn.Enabled = false;
        _checkUpdateBtn.Text = AppStrings.BtnCheckingUpdate(_selectedLang);
        _lblUpdateStatus.ForeColor = _theme.TextSecondary;
        _lblUpdateStatus.Text = AppStrings.BtnCheckingUpdate(_selectedLang);

        try
        {
            _latestUpdate = await _updateService.CheckForUpdateAsync(ct);
            SyncUpdateInfoToUi();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _lblUpdateStatus.ForeColor = _theme.Danger;
            _lblUpdateStatus.Text = AppStrings.UpdateFailed(_selectedLang, ex.Message);
        }
        finally
        {
            if (!IsDisposed)
            {
                _checkUpdateBtn.Text = AppStrings.BtnCheckUpdate(_selectedLang);
                _checkUpdateBtn.Enabled = true;
            }
        }
    }

    private async Task InstallLatestUpdateAsync()
    {
        if (_latestUpdate is null || !_latestUpdate.IsUpdateAvailable)
            return;

        if (!AppUpdateService.CanSelfUpdateInPlace(out _, out string denyReason))
        {
            _lblUpdateStatus.ForeColor = _theme.Warning;
            _lblUpdateStatus.Text = AppStrings.UpdateManualFallback(_selectedLang, denyReason);
            AppUpdateService.OpenUrlInBrowser(string.IsNullOrWhiteSpace(_latestUpdate.ReleasePageUrl)
                ? AppUpdateService.ReleasesUrl
                : _latestUpdate.ReleasePageUrl);
            return;
        }

        _updateCts?.Cancel();
        _updateCts = new CancellationTokenSource();
        var ct = _updateCts.Token;

        _checkUpdateBtn.Enabled = false;
        _installUpdateBtn.Enabled = false;
        _updateProgressBar.Value = 0;
        _updateProgressBar.Visible = true;

        var progress = new Progress<UpdateDownloadProgress>(p =>
        {
            if (IsDisposed) return;
            _updateProgressBar.Value = p.Percent;
            _lblUpdateStatus.ForeColor = _theme.Accent;
            _lblUpdateStatus.Text = p.Stage switch
            {
                UpdateStage.Downloading => AppStrings.UpdateDownloading(
                    _selectedLang,
                    p.Percent,
                    (p.BytesReceived / 1048576.0).ToString("0.0"),
                    (Math.Max(p.TotalBytes, p.BytesReceived) / 1048576.0).ToString("0.0")),
                UpdateStage.Verifying => AppStrings.UpdateVerifying(_selectedLang),
                _ => AppStrings.UpdateApplying(_selectedLang)
            };
        });

        try
        {
            await _updateService.DownloadAndApplyUpdateAsync(
                _latestUpdate,
                progress,
                () =>
                {
                    if (!IsDisposed)
                        BeginInvoke(() => { Close(); _requestAppExit?.Invoke(); });
                },
                ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _lblUpdateStatus.ForeColor = _theme.Danger;
                _lblUpdateStatus.Text = AppStrings.UpdateFailed(_selectedLang, ex.Message);
                _updateProgressBar.Visible = false;
                _checkUpdateBtn.Enabled = true;
                _installUpdateBtn.Enabled = true;
            }
        }
    }

    private async Task ResetChargerDefaultsAsync()
    {
        if (_manager is null || !_manager.LatestState.Connected) return;
        var res = MessageBox.Show(
            this,
            AppStrings.ConfirmResetBody(_selectedLang),
            AppStrings.ConfirmResetTitle(_selectedLang),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (res != DialogResult.Yes) return;

        _resetChargerBtn.Enabled = false;
        try
        {
            await _manager.ResetSettingsAsync();
        }
        finally
        {
            if (!IsDisposed)
                SyncChargerStateToProtocolsAndAbout();
        }
    }

    private static void OpenConfigDirectory()
    {
        try
        {
            string? dir = Path.GetDirectoryName(ConfigStore.DefaultConfigPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
            }
        }
        catch { }
    }

    private void ApplyLanguage()
    {
        var l = _selectedLang;
        Text = AppStrings.SettingsTitle(l);

        _tabConnBtn.Text = AppStrings.TabConnection(l);
        _tabUiBtn.Text = AppStrings.TabAppearance(l);
        _tabProtoAboutBtn.Text = AppStrings.TabProtocolsAbout(l);

        // Page 1
        _secCredTitle.Text = AppStrings.SecCredentials(l);
        _lblMac.Text = AppStrings.LblMac(l);
        _lblBleAddr.Text = AppStrings.LblBleAddr(l);
        _bleAddrBox.PlaceholderText = AppStrings.PhAutoFill(l);
        _lblToken.Text = AppStrings.LblToken(l);
        _tokenBox.PlaceholderText = AppStrings.PhToken(l);
        _lblShowPlain.Text = AppStrings.LblShowPlain(l);
        _hintOffline.Text = AppStrings.HintOffline(l);
        _applyCredBtn.Text = AppStrings.BtnApplyCredentials(l);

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

        _lblTargetMonitor.Text = AppStrings.LblTargetMonitor(l);
        _lblCrowdedPolicy.Text = AppStrings.LblCrowdedPolicy(l);
        _winTbSettingsBtn.Text = AppStrings.BtnWinTaskbarSettings(l);
        RebuildMonitorAndCrowdedCombos();

        _lblOffsetX.Text = AppStrings.LblOffsetX(l);
        _lblPollSec.Text = AppStrings.LblPollSec(l);
        _hintDragPoll.Text = AppStrings.HintDragAndPoll(l);
        _hintMultiMonitor.Text = AppStrings.MultiMonitorTipAllApps(l);

        _secGeneralTitle.Text = AppStrings.SecGeneral(l);
        _lblShowOverlay.Text = AppStrings.ToggleShowOverlay(l);
        _lblHideFullscreen.Text = AppStrings.ToggleHideFullscreen(l);
        _lblConfirmPowerOff.Text = AppStrings.ToggleConfirmPowerOff(l);
        _lblCrowdedNotify.Text = AppStrings.ToggleCrowdedNotify(l);
        _lblAutoStart.Text = AppStrings.ToggleAutoStart(l);
        _lblAutoUpdateCheck.Text = AppStrings.ToggleAutoUpdateCheck(l);

        // Page 3
        _secProtoTitle.Text = AppStrings.SecPortProtocols(l);
        _resetChargerBtn.Text = AppStrings.BtnResetCharger(l);
        _lblProtoDescC1.Text = AppStrings.ProtoPortDescC1C2(l);
        _lblProtoDescC2.Text = AppStrings.ProtoPortDescC1C2(l);
        _lblProtoDescC3.Text = AppStrings.ProtoPortDescC3A(l);
        _lblProtoDescA.Text = AppStrings.ProtoPortDescC3A(l);
        _hintProtoRenegotiate.Text = AppStrings.HintProtoRenegotiate(l);

        _secAboutTitle.Text = AppStrings.SecAboutUpdate(l);
        _lblAboutRuntime.Text = AppStrings.AboutRuntime(l);
        if (_checkUpdateBtn.Enabled)
            _checkUpdateBtn.Text = AppStrings.BtnCheckUpdate(l);
        _openGitHubBtn.Text = AppStrings.BtnOpenGitHub(l);
        _openConfigBtn.Text = AppStrings.BtnOpenConfigDir(l);

        SyncChargerStateToProtocolsAndAbout();
        SyncUpdateInfoToUi();

        _autoSavedLabel.Text = AppStrings.AutoSavedBadge(l);
        _closeBtn.Text = AppStrings.BtnClose(l);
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
            b.SelectedBg = customSelected ?? t.AccentButtonBg;
            b.BorderColor = t.Border;
            b.NormalForeColor = t.TextPrimary;
            b.SelectedForeColor = Color.White;
            b.Invalidate();
        }

        StylePill(_tabConnBtn);
        StylePill(_tabUiBtn);
        StylePill(_tabProtoAboutBtn);
        StylePill(_applyCredBtn);
        StylePill(_qrStartBtn);
        StylePill(_copyUrlBtn);
        StylePill(_applyCloudBtn, t.SuccessButtonBg);
        StylePill(_bleScanBtn);
        StylePill(_winTbSettingsBtn);
        StylePill(_resetChargerBtn);
        StylePill(_checkUpdateBtn);
        StylePill(_installUpdateBtn, t.SuccessButtonBg);
        StylePill(_openGitHubBtn);
        StylePill(_openConfigBtn);
        StylePill(_closeBtn);

        foreach (var b in new[] { _btnC1Pd, _btnC1Pps, _btnC1Ufcs, _btnC2Pd, _btnC2Pps, _btnC2Ufcs, _btnC3Ufcs, _btnC3Scp, _btnAUfcs, _btnAScp })
            StylePill(b);

        foreach (var b in _langBtns.Values) StylePill(b);
        foreach (var b in _appThemeBtns.Values) StylePill(b);
        foreach (var b in _tbThemeBtns.Values) StylePill(b);
        foreach (var b in _modeBtns.Values) StylePill(b);
        foreach (var b in _anchorBtns.Values) StylePill(b);

        foreach (var sw in new[] { _showTokenToggle, _showOverlayToggle, _hideFullscreenToggle, _confirmPowerOffToggle, _crowdedNotifyToggle, _autoStartToggle, _autoUpdateCheckToggle })
        {
            sw.OnColor = t.Accent;
            sw.OffColor = t.ToggleOffTrack;
            sw.ThumbColor = t.ToggleThumb;
            sw.Invalidate();
        }

        _aboutIconBox.BackColor = t.SurfaceBg;
        _updateProgressBar.TrackColor = t.SurfaceHoverBg;
        _updateProgressBar.FillColor = t.Accent;
        _releaseNotesBox.BackColor = t.InputBg;
        _releaseNotesBox.ForeColor = t.TextSecondary;
        _autoSavedLabel.ForeColor = t.Success;
        SyncChargerStateToProtocolsAndAbout();
        SyncUpdateInfoToUi();

        foreach (var tb in new[] { _macBox, _bleAddrBox, _tokenBox })
        {
            tb.BackColor = t.InputBg;
            tb.ForeColor = t.TextPrimary;
        }

        foreach (var cb in new[] { _serverCombo, _monitorCombo, _crowdedCombo })
        {
            cb.BackColor = t.InputBg;
            cb.ForeColor = t.TextPrimary;
        }

        foreach (var num in new[] { _offsetNum, _pollNum })
        {
            num.BackColor = t.InputBg;
            num.ForeColor = t.TextPrimary;
        }

        foreach (var lv in new[] { _cloudList, _bleList })
        {
            lv.BackColor = t.InputBg;
            lv.ForeColor = t.TextPrimary;
            lv.Invalidate(true);
        }

        ApplyNativeDarkThemeToChildren(!t.IsLight);

        _allDevicesCheck.ForeColor = t.TextPrimary;
        _qrPicture.BackColor = t.InputBg;
        Invalidate(true);
    }

    private void ApplyNativeDarkThemeToChildren(bool darkMode)
    {
        if (!IsHandleCreated) return;
        foreach (Control c in new Control[] { _pageConn, _pageUi, _pageProtoAbout, _cloudList, _bleList, _releaseNotesBox, _serverCombo, _monitorCombo, _crowdedCombo })
        {
            if (c.IsHandleCreated)
                TaskbarHelper.ApplyDarkExplorerTheme(c.Handle, darkMode);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TaskbarHelper.ApplyWin11RoundedCorners(Handle, darkMode: !_theme.IsLight);
        ApplyNativeDarkThemeToChildren(!_theme.IsLight);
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

    private void OnApplyCredentialsClicked(object? sender, EventArgs e)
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

        _onSave(_config);
        FlashAutoSavedBadge();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_manager is not null)
            _manager.StateUpdated -= OnChargerStateUpdated;
        _autoSavedTimer.Stop();
        _autoSavedTimer.Dispose();
        _qrCts?.Cancel();
        _qrCts?.Dispose();
        _scanCts?.Cancel();
        _scanCts?.Dispose();
        _updateCts?.Cancel();
        _updateCts?.Dispose();
        _qrPicture.Image?.Dispose();
        _aboutIconBox.Image?.Dispose();
        base.OnFormClosing(e);
    }
}
