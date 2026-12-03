using Cuktech.App.Ble;
using Cuktech.Core.Client;
using Cuktech.Core.Cloud;
using Cuktech.Core.Config;
using Cuktech.Core.Device;

namespace Cuktech.App.UI;

/// <summary>
/// Modern Fluent Settings dialog with zero-overlap DPI-safe layout,
/// built-in Xiaomi QR Token retrieval, native BLE scanner, and live Light/Dark/Accent theme customization.
/// </summary>
public sealed class SettingsForm : Form
{
    private readonly AppConfig _config;
    private readonly Action<AppConfig> _onSave;
    private UiTheme _theme;

    private AppThemeMode _selectedThemeMode;
    private AppThemeMode _selectedTaskbarThemeMode;
    private AccentPreset _selectedAccent;

    // Top custom nav tabs
    private readonly FluentPillButton _tabConnBtn;
    private readonly FluentPillButton _tabUiBtn;
    private readonly Panel _pageConn;
    private readonly Panel _pageUi;

    // Page 1: BLE & Token
    private readonly FluentCard _manualCard;
    private readonly TextBox _macBox;
    private readonly TextBox _bleAddrBox;
    private readonly TextBox _tokenBox;
    private readonly FluentToggleSwitch _showTokenToggle;

    private readonly FluentCard _qrCard;
    private readonly ComboBox _serverCombo;
    private readonly CheckBox _allDevicesCheck;
    private readonly FluentPillButton _qrStartBtn;
    private readonly FluentPillButton _copyUrlBtn;
    private readonly PictureBox _qrPicture;
    private readonly Label _qrStatusLabel;
    private readonly ListView _cloudList;
    private readonly FluentPillButton _applyCloudBtn;

    private readonly FluentCard _scanCard;
    private readonly FluentPillButton _bleScanBtn;
    private readonly ListView _bleList;

    private CancellationTokenSource? _qrCts;
    private CancellationTokenSource? _scanCts;
    private string _currentLoginUrl = "";

    // Page 2: Theme & Taskbar
    private readonly FluentCard _themeCard;
    private readonly Dictionary<AppThemeMode, FluentPillButton> _appThemeBtns = new();
    private readonly Dictionary<AppThemeMode, FluentPillButton> _tbThemeBtns = new();
    private readonly Dictionary<AccentPreset, FluentPillButton> _accentBtns = new();

    private readonly FluentCard _taskbarCard;
    private readonly ComboBox _displayModeCombo;
    private readonly ComboBox _anchorCombo;
    private readonly NumericUpDown _offsetNum;
    private readonly NumericUpDown _pollNum;

    private readonly FluentCard _behaviorCard;
    private readonly FluentToggleSwitch _showOverlayToggle;
    private readonly FluentToggleSwitch _hideFullscreenToggle;
    private readonly FluentToggleSwitch _autoStartToggle;
    private readonly FluentToggleSwitch _mockModeToggle;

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
        _selectedThemeMode = config.ThemeMode;
        _selectedTaskbarThemeMode = config.TaskbarThemeMode;
        _selectedAccent = config.AccentPreset;
        _theme = UiTheme.Create(config, forTaskbar: false);

        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "CUKTECH 10 Ultra 設定";
        var appIcon = TrayApplicationContext.LoadEmbeddedAppIcon();
        if (appIcon is not null) Icon = appIcon;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(710, 730);
        Padding = new Padding(16);
        DoubleBuffered = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        // ══════════ Top Navigation Pills ══════════
        var navFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 8)
        };

        _tabConnBtn = new FluentPillButton
        {
            Text = "藍牙配對與 Token 取得",
            Size = new Size(176, 32),
            CornerRadius = 8,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            Selected = true,
            Margin = new Padding(0, 0, 8, 0)
        };
        _tabUiBtn = new FluentPillButton
        {
            Text = "外觀主題與工作列看板",
            Size = new Size(176, 32),
            CornerRadius = 8,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            Selected = false
        };

        _tabConnBtn.Click += (_, _) => SwitchPage(0);
        _tabUiBtn.Click += (_, _) => SwitchPage(1);
        navFlow.Controls.AddRange([_tabConnBtn, _tabUiBtn]);

        // ══════════ Page Container ══════════
        var pageHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };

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

        // Card 1: Credentials
        _manualCard = CreateCard(10);
        var manualGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 4,
            BackColor = Color.Transparent
        };
        manualGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        manualGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        manualGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
        manualGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        manualGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        manualGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        manualGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        manualGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var credTitle = CreateSectionTitle($"裝置憑證（儲存於 {ConfigStore.DefaultConfigPath}）");
        manualGrid.SetColumnSpan(credTitle, 4);
        manualGrid.Controls.Add(credTitle, 0, 0);

        manualGrid.Controls.Add(CreateFieldLabel("裝置 MAC"), 0, 1);
        _macBox = CreateInput(config.Mac, "AA:BB:CC:DD:EE:FF");
        manualGrid.Controls.Add(_macBox, 1, 1);

        manualGrid.Controls.Add(CreateFieldLabel("BLE 位址(選填)"), 2, 1);
        _bleAddrBox = CreateInput(config.BleAddress, "連線後自動填入");
        manualGrid.Controls.Add(_bleAddrBox, 3, 1);

        manualGrid.Controls.Add(CreateFieldLabel("24 位 Token"), 0, 2);
        _tokenBox = CreateInput(config.Token, "12-byte (24位十六進位 StandardAuth Token)");
        _tokenBox.UseSystemPasswordChar = true;
        manualGrid.SetColumnSpan(_tokenBox, 2);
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
        var showTokLbl = CreateMutedLabel("顯示明文");
        showTokLbl.Margin = new Padding(0, 3, 0, 0);
        showTokRow.Controls.Add(_showTokenToggle);
        showTokRow.Controls.Add(showTokLbl);
        manualGrid.Controls.Add(showTokRow, 3, 2);

        var credHint = CreateMutedLabel("設定完成後 100% 本地離線 BLE 直連，不需米家 App。注意：請填入 24 位 Token，非 32 位 BeaconKey。");
        credHint.Margin = new Padding(0, 6, 0, 0);
        manualGrid.SetColumnSpan(credHint, 4);
        manualGrid.Controls.Add(credHint, 0, 3);
        _manualCard.Controls.Add(manualGrid);

        // Card 2: Xiaomi QR Auth
        _qrCard = CreateCard(10);
        var qrRoot = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        qrRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        qrRoot.Controls.Add(CreateSectionTitle("方法 A：一次性小米帳號掃碼自動抓取 MAC 與 Token"), 0, 0);

        var qrToolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 4, 0, 8),
            BackColor = Color.Transparent
        };

        _serverCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 128,
            Margin = new Padding(0, 2, 10, 0)
        };
        _serverCombo.Items.AddRange(["cn (中國大陸)", "sg (新加坡)", "de (歐洲)", "us (美洲)", "ru (俄羅斯)", "i2 (印度)"]);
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
            Text = "含全部裝置",
            AutoSize = true,
            Margin = new Padding(0, 5, 10, 0)
        };

        _qrStartBtn = new FluentPillButton
        {
            Text = "產生登入 QR Code",
            Size = new Size(146, 28),
            CornerRadius = 7,
            Selected = true,
            Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
            Margin = new Padding(0, 0, 8, 0)
        };
        _qrStartBtn.Click += async (_, _) => await StartQrAuthAsync();

        _copyUrlBtn = new FluentPillButton
        {
            Text = "複製連結",
            Size = new Size(80, 28),
            CornerRadius = 7,
            Enabled = false,
            Font = new Font("Segoe UI", 8.5f)
        };
        _copyUrlBtn.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_currentLoginUrl))
            {
                Clipboard.SetText(_currentLoginUrl);
                if (_qrStatusLabel is not null)
                    _qrStatusLabel.Text = "已複製登入連結，可直接貼到手機瀏覽器確認！";
            }
        };

        qrToolbar.Controls.AddRange([_serverCombo, _allDevicesCheck, _qrStartBtn, _copyUrlBtn]);
        qrRoot.Controls.Add(qrToolbar, 0, 1);

        var qrBody = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 158,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        qrBody.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 152));
        qrBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _qrPicture = new PictureBox
        {
            Size = new Size(142, 142),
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
            Text = "點「產生登入 QR Code」後用米家 App 掃描確認，即可自動帶出 Token。",
            Dock = DockStyle.Fill,
            AutoSize = true,
            MaximumSize = new Size(460, 40),
            Margin = new Padding(0, 0, 0, 6),
            Font = new Font("Segoe UI", 8.4f)
        };
        _mutedLabels.Add(_qrStatusLabel);

        _cloudList = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            BorderStyle = BorderStyle.FixedSingle
        };
        _cloudList.Columns.Add("名稱", 110);
        _cloudList.Columns.Add("MAC", 125);
        _cloudList.Columns.Add("Token (24位)", 190);
        _cloudList.DoubleClick += (_, _) => ApplySelectedCloudDevice();

        _applyCloudBtn = new FluentPillButton
        {
            Text = "套用選取的雲端裝置到上方欄位",
            Size = new Size(216, 26),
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
        _qrCard.Controls.Add(qrRoot);

        // Card 3: Local BLE Scanner
        _scanCard = CreateCard(0);
        var scanRoot = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        scanRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        scanRoot.Controls.Add(CreateSectionTitle("方法 B：本地藍牙掃描（確認裝置廣播中，雙擊可帶入 MAC）"), 0, 0);

        _bleScanBtn = new FluentPillButton
        {
            Text = "掃描附近 0xFE95 充電器 (6 秒)",
            Size = new Size(205, 28),
            CornerRadius = 7,
            Font = new Font("Segoe UI Semibold", 8.4f, FontStyle.Bold),
            Margin = new Padding(0, 4, 0, 8)
        };
        _bleScanBtn.Click += async (_, _) => await StartBleScanAsync();
        scanRoot.Controls.Add(_bleScanBtn, 0, 1);

        _bleList = new ListView
        {
            Dock = DockStyle.Fill,
            Height = 72,
            View = View.Details,
            FullRowSelect = true,
            BorderStyle = BorderStyle.FixedSingle
        };
        _bleList.Columns.Add("匹配", 46);
        _bleList.Columns.Add("名稱", 160);
        _bleList.Columns.Add("BLE 位址", 136);
        _bleList.Columns.Add("MiBeacon MAC", 136);
        _bleList.Columns.Add("RSSI", 76);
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
        _scanCard.Controls.Add(scanRoot);

        connStack.Controls.Add(_manualCard, 0, 0);
        connStack.Controls.Add(_qrCard, 0, 1);
        connStack.Controls.Add(_scanCard, 0, 2);
        _pageConn.Controls.Add(connStack);

        // ────────── PAGE 2: Theme & Taskbar ──────────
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

        // Theme & Accent Card
        _themeCard = CreateCard(10);
        var themeGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 4,
            BackColor = Color.Transparent
        };
        themeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148));
        themeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var themeTitle = CreateSectionTitle("外觀色系與強調色（即時預覽）");
        themeGrid.SetColumnSpan(themeTitle, 2);
        themeGrid.Controls.Add(themeTitle, 0, 0);

        // App Theme row
        themeGrid.Controls.Add(CreateFieldLabel("儀表板與視窗主題"), 0, 1);
        var appThemeFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(0, 2, 0, 6) };
        foreach (var mode in new[] { AppThemeMode.System, AppThemeMode.Dark, AppThemeMode.Light })
        {
            var btn = new FluentPillButton
            {
                Text = UiTheme.ThemeModeLabel(mode),
                Size = new Size(134, 29),
                CornerRadius = 7,
                Font = new Font("Segoe UI Semibold", 8.4f, FontStyle.Bold),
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
        themeGrid.Controls.Add(appThemeFlow, 1, 1);

        // Taskbar Theme row
        themeGrid.Controls.Add(CreateFieldLabel("工作列看板色系"), 0, 2);
        var tbThemeFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(0, 2, 0, 6) };
        foreach (var mode in new[] { AppThemeMode.System, AppThemeMode.Dark, AppThemeMode.Light })
        {
            var btn = new FluentPillButton
            {
                Text = UiTheme.ThemeModeLabel(mode),
                Size = new Size(134, 29),
                CornerRadius = 7,
                Font = new Font("Segoe UI Semibold", 8.4f, FontStyle.Bold),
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
        themeGrid.Controls.Add(tbThemeFlow, 1, 2);

        // Accent color presets row
        themeGrid.Controls.Add(CreateFieldLabel("強調色系 (Accent)"), 0, 3);
        var accentFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, BackColor = Color.Transparent, Margin = new Padding(0, 2, 0, 2) };
        (AccentPreset Preset, string ShortName)[] accents =
        [
            (AccentPreset.Cyan, "● 青藍"),
            (AccentPreset.Blue, "● 蔚藍"),
            (AccentPreset.Emerald, "● 翡翠綠"),
            (AccentPreset.Violet, "● 極光紫"),
            (AccentPreset.Amber, "● 琥珀橘")
        ];
        foreach (var (preset, shortName) in accents)
        {
            var btn = new FluentPillButton
            {
                Text = shortName,
                Size = new Size(84, 29),
                CornerRadius = 7,
                Font = new Font("Segoe UI Semibold", 8.4f, FontStyle.Bold),
                Selected = _selectedAccent == preset,
                Margin = new Padding(0, 0, 6, 4)
            };
            btn.Click += (_, _) =>
            {
                _selectedAccent = preset;
                foreach (var kv in _accentBtns) kv.Value.Selected = kv.Key == preset;
                PreviewThemeLive();
            };
            _accentBtns[preset] = btn;
            accentFlow.Controls.Add(btn);
        }
        themeGrid.Controls.Add(accentFlow, 1, 3);
        _themeCard.Controls.Add(themeGrid);

        // Taskbar Layout Card
        _taskbarCard = CreateCard(10);
        var tbGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 5,
            BackColor = Color.Transparent
        };
        tbGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148));
        tbGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var tbTitle = CreateSectionTitle("工作列看板排版與位置");
        tbGrid.SetColumnSpan(tbTitle, 2);
        tbGrid.Controls.Add(tbTitle, 0, 0);

        tbGrid.Controls.Add(CreateFieldLabel("顯示模式"), 0, 1);
        _displayModeCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 6)
        };
        _displayModeCombo.Items.AddRange([
            "模式 C：動態展開（僅展開輸出中 Port，空間緊湊自動轉 2×2）",
            "模式 B：固定四口雙行（永遠顯示 C1 / C2 / C3 / A）",
            "模式 A：精簡功率條（僅顯示總瓦數與活躍口瓦數）"
        ]);
        _displayModeCombo.SelectedIndex = (int)config.DisplayMode;
        tbGrid.Controls.Add(_displayModeCombo, 1, 1);

        tbGrid.Controls.Add(CreateFieldLabel("停靠位置"), 0, 2);
        _anchorCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 6)
        };
        _anchorCombo.Items.AddRange([
            "系統匣左側（右邊界固定，新口啟動時向左平滑展開）",
            "工作列左側（左邊界固定，新口啟動時向右平滑展開）"
        ]);
        _anchorCombo.SelectedIndex = (int)config.AnchorSide;
        tbGrid.Controls.Add(_anchorCombo, 1, 2);

        tbGrid.Controls.Add(CreateFieldLabel("水平距離微調 (px)"), 0, 3);
        var offsetRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(0, 2, 0, 6) };
        _offsetNum = new NumericUpDown { Width = 86, Minimum = 0, Maximum = 800, Value = Math.Clamp(config.OffsetX, 0, 800) };
        var offsetHint = CreateMutedLabel("亦可直接按住 Alt + 滑鼠左鍵拖曳工作列看板微調");
        offsetHint.Margin = new Padding(10, 4, 0, 0);
        offsetRow.Controls.AddRange([_offsetNum, offsetHint]);
        tbGrid.Controls.Add(offsetRow, 1, 3);

        tbGrid.Controls.Add(CreateFieldLabel("保底輪詢週期 (秒)"), 0, 4);
        var pollRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(0, 2, 0, 2) };
        _pollNum = new NumericUpDown { Width = 86, Minimum = 0, Maximum = 60, Value = Math.Clamp(config.PollIntervalSeconds, 0, 60) };
        var pollHint = CreateMutedLabel("預設 3 秒；設為 0 則純依賴裝置 001B 主動推送");
        pollHint.Margin = new Padding(10, 4, 0, 0);
        pollRow.Controls.AddRange([_pollNum, pollHint]);
        tbGrid.Controls.Add(pollRow, 1, 4);
        _taskbarCard.Controls.Add(tbGrid);

        // Behavior Card with sleek Fluent Toggle Switches
        _behaviorCard = CreateCard(0);
        var behGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 5,
            BackColor = Color.Transparent
        };
        behGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        behGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var behTitle = CreateSectionTitle("系統行為與測試模式");
        behGrid.SetColumnSpan(behTitle, 2);
        behGrid.Controls.Add(behTitle, 0, 0);

        _showOverlayToggle = AddToggleRow(behGrid, 1, "在 Windows 工作列顯示即時資訊看板", config.ShowTaskbarOverlay);
        _hideFullscreenToggle = AddToggleRow(behGrid, 2, "偵測到全螢幕應用程式（影片 / 遊戲）時自動隱藏看板", config.HideInFullscreen);
        _autoStartToggle = AddToggleRow(behGrid, 3, "Windows 開機時自動啟動", TaskbarHelper.IsAutoStartEnabled());
        _mockModeToggle = AddToggleRow(behGrid, 4, "啟用內建模擬充電器模式（免連實機循環預覽 0→4 口展開）", config.MockMode);
        _behaviorCard.Controls.Add(behGrid);

        uiStack.Controls.Add(_themeCard, 0, 0);
        uiStack.Controls.Add(_taskbarCard, 0, 1);
        uiStack.Controls.Add(_behaviorCard, 0, 2);
        _pageUi.Controls.Add(uiStack);

        pageHost.Controls.Add(_pageConn);
        pageHost.Controls.Add(_pageUi);

        // ══════════ Bottom Save / Cancel Bar ══════════
        var bottomFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 8, 0, 0)
        };

        _cancelBtn = new FluentPillButton
        {
            Text = "取消",
            Size = new Size(88, 32),
            CornerRadius = 8,
            Font = new Font("Segoe UI", 9f),
            Margin = new Padding(8, 0, 0, 0)
        };
        _cancelBtn.Click += (_, _) => Close();

        _saveBtn = new FluentPillButton
        {
            Text = "儲存並套用",
            Size = new Size(116, 32),
            CornerRadius = 8,
            Selected = true,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
        };
        _saveBtn.Click += OnSaveClicked;

        bottomFlow.Controls.AddRange([_cancelBtn, _saveBtn]);

        root.Controls.Add(navFlow, 0, 0);
        root.Controls.Add(pageHost, 0, 1);
        root.Controls.Add(bottomFlow, 0, 2);
        Controls.Add(root);

        ApplyTheme(_theme);
    }

    private FluentCard CreateCard(int bottomMargin)
    {
        var c = new FluentCard
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            CornerRadius = 11,
            Padding = new Padding(14, 11, 14, 12),
            Margin = new Padding(0, 0, 0, bottomMargin)
        };
        _cards.Add(c);
        return c;
    }

    private Label CreateSectionTitle(string text)
    {
        var l = new Label
        {
            Text = text,
            Font = new Font("Segoe UI Semibold", 9.2f, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 8)
        };
        _primaryLabels.Add(l);
        return l;
    }

    private Label CreateFieldLabel(string text)
    {
        var l = new Label
        {
            Text = text,
            Font = new Font("Segoe UI", 8.8f),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 2, 4, 6)
        };
        _primaryLabels.Add(l);
        return l;
    }

    private Label CreateMutedLabel(string text)
    {
        var l = new Label
        {
            Text = text,
            Font = new Font("Segoe UI", 8.2f),
            AutoSize = true
        };
        _mutedLabels.Add(l);
        return l;
    }

    private static TextBox CreateInput(string text, string placeholder) => new()
    {
        Text = text,
        PlaceholderText = placeholder,
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.FixedSingle,
        Margin = new Padding(0, 2, 8, 6)
    };

    private FluentToggleSwitch AddToggleRow(TableLayoutPanel grid, int row, string labelText, bool initial)
    {
        var lbl = new Label
        {
            Text = labelText,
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
        return sw;
    }

    public void SelectTab(int index) => SwitchPage(index);

    private void SwitchPage(int index)
    {
        _pageConn.Visible = index == 0;
        _pageUi.Visible = index == 1;
        _tabConnBtn.Selected = index == 0;
        _tabUiBtn.Selected = index == 1;
    }

    private void PreviewThemeLive()
    {
        bool isLight = UiTheme.ResolveIsLight(_selectedThemeMode, forTaskbar: false);
        _theme = UiTheme.Create(isLight, _selectedAccent);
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

        foreach (var b in _appThemeBtns.Values) StylePill(b);
        foreach (var b in _tbThemeBtns.Values) StylePill(b);

        foreach (var kv in _accentBtns)
        {
            var swatch = UiTheme.Create(t.IsLight, kv.Key).Accent;
            StylePill(kv.Value, swatch);
            kv.Value.NormalForeColor = swatch;
            kv.Value.Invalidate();
        }

        foreach (var sw in new[] { _showTokenToggle, _showOverlayToggle, _hideFullscreenToggle, _autoStartToggle, _mockModeToggle })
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

        foreach (var cb in new[] { _serverCombo, _displayModeCombo, _anchorCombo })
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

        _qrStartBtn.Enabled = false;
        _applyCloudBtn.Enabled = false;
        _cloudList.Items.Clear();
        _qrStatusLabel.ForeColor = _theme.Warning;
        _qrStatusLabel.Text = "正在向小米伺服器請求登入 QR Code…";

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

            _qrStatusLabel.Text = "請用手機米家 App / 小米帳號掃描左側 QR Code 並確認登入…";
            await cloud.WaitForQrConfirmationAsync(session.LongPollUrl, TimeSpan.FromMinutes(3), ct);

            _qrStatusLabel.ForeColor = _theme.Success;
            _qrStatusLabel.Text = "登入成功！正在查詢帳號下的酷态科設備與 BLE Token…";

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
                _qrStatusLabel.Text = "未找到酷态科 10 Ultra。請確認區域（通常為 cn）或勾選「含全部裝置」。";
            }
            else
            {
                _cloudList.Items[0].Selected = true;
                _applyCloudBtn.Enabled = true;
                _applyCloudBtn.Selected = true;
                _qrStatusLabel.ForeColor = _theme.Success;
                _qrStatusLabel.Text = $"找到 {devices.Count} 台裝置！請點「套用選取的雲端裝置」。";
            }
        }
        catch (OperationCanceledException)
        {
            _qrStatusLabel.Text = "已取消掃碼流程。";
        }
        catch (Exception ex)
        {
            _qrStatusLabel.ForeColor = _theme.Danger;
            _qrStatusLabel.Text = $"取 Token 失敗：{ex.Message}";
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
            _qrStatusLabel.ForeColor = _theme.Success;
            _qrStatusLabel.Text = $"已帶入 {d.Name} ({d.Mac})！請點擊右下角「儲存並套用」立即連線。";
        }
    }

    private async Task StartBleScanAsync()
    {
        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();
        var ct = _scanCts.Token;

        _bleScanBtn.Enabled = false;
        _bleScanBtn.Text = "掃描中 (6 秒)…";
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
                empty.SubItems.Add("未掃描到 0xFE95 裝置（可能正被米家 App 佔用）");
                _bleList.Items.Add(empty);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"藍牙掃描失敗：{ex.Message}", "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            if (!IsDisposed)
            {
                _bleScanBtn.Text = "掃描附近 0xFE95 充電器 (6 秒)";
                _bleScanBtn.Enabled = true;
            }
        }
    }

    private void OnSaveClicked(object? sender, EventArgs e)
    {
        string mac = string.IsNullOrWhiteSpace(_macBox.Text) ? "" : ChargerCodecs.NormalizeMac(_macBox.Text);
        string bleAddr = string.IsNullOrWhiteSpace(_bleAddrBox.Text) ? "" : ChargerCodecs.NormalizeMac(_bleAddrBox.Text);
        string token = _tokenBox.Text.Trim();

        if (!_mockModeToggle.Checked && !string.IsNullOrEmpty(token))
        {
            try
            {
                Core.Protocol.MiBleCrypto.ParseTokenHex(token);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Token 格式不正確：{ex.Message}", "格式錯誤", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }

        _config.Mac = mac;
        _config.BleAddress = bleAddr;
        _config.Token = token;
        _config.CloudServer = GetSelectedServerCode();
        _config.ThemeMode = _selectedThemeMode;
        _config.TaskbarThemeMode = _selectedTaskbarThemeMode;
        _config.AccentPreset = _selectedAccent;
        _config.DisplayMode = (TaskbarDisplayMode)_displayModeCombo.SelectedIndex;
        _config.AnchorSide = (TaskbarAnchorSide)_anchorCombo.SelectedIndex;
        _config.OffsetX = (int)_offsetNum.Value;
        _config.PollIntervalSeconds = (int)_pollNum.Value;
        _config.ShowTaskbarOverlay = _showOverlayToggle.Checked;
        _config.HideInFullscreen = _hideFullscreenToggle.Checked;
        _config.MockMode = _mockModeToggle.Checked;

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
