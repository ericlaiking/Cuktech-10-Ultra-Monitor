using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Cuktech.App.Services;
using Cuktech.App.UI;
using Cuktech.Core.Config;
using Cuktech.Core.Device;

namespace Cuktech.App;

public sealed class TrayApplicationContext : ApplicationContext
{
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool DestroyIcon(IntPtr handle);

    private readonly ChargerConnectionManager _manager;
    private readonly NotifyIcon _trayIcon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly TaskbarOverlayForm _overlay;
    private readonly FlyoutDashboardForm _flyout;
    private SettingsForm? _settingsForm;

    private readonly ToolStripMenuItem _modeCItem;
    private readonly ToolStripMenuItem _modeBItem;
    private readonly ToolStripMenuItem _modeAItem;
    private readonly ToolStripMenuItem _themeAutoItem;
    private readonly ToolStripMenuItem _themeDarkItem;
    private readonly ToolStripMenuItem _themeLightItem;
    private readonly ToolStripMenuItem _mockToggleItem;
    private readonly ToolStripMenuItem _overlayToggleItem;

    private Icon? _currentTrayIcon;
    private readonly Icon? _appIcon;

    public static Icon? LoadEmbeddedAppIcon()
    {
        try
        {
            using var stream = typeof(TrayApplicationContext).Assembly.GetManifestResourceStream("Cuktech.App.app.ico");
            if (stream is not null)
                return new Icon(stream);
        }
        catch { }
        return null;
    }

    public TrayApplicationContext(AppConfig config)
    {
        _appIcon = LoadEmbeddedAppIcon();
        _manager = new ChargerConnectionManager(config);

        _overlay = new TaskbarOverlayForm(_manager);
        _flyout = new FlyoutDashboardForm(_manager, OpenSettings, OnQuickThemeChanged);

        _modeCItem = new ToolStripMenuItem("模式 C：動態展開（推薦）", null, (_, _) => SetDisplayMode(TaskbarDisplayMode.DynamicCompact));
        _modeBItem = new ToolStripMenuItem("模式 B：固定四口雙行", null, (_, _) => SetDisplayMode(TaskbarDisplayMode.FourPortGrid));
        _modeAItem = new ToolStripMenuItem("模式 A：精簡功率條", null, (_, _) => SetDisplayMode(TaskbarDisplayMode.PowerBarOnly));

        var modeMenu = new ToolStripMenuItem("工作列顯示模式");
        modeMenu.DropDownItems.AddRange([_modeCItem, _modeBItem, _modeAItem]);

        _themeAutoItem = new ToolStripMenuItem("跟隨系統 (自動)", null, (_, _) => OnQuickThemeChanged(AppThemeMode.System));
        _themeDarkItem = new ToolStripMenuItem("深色模式 (Dark)", null, (_, _) => OnQuickThemeChanged(AppThemeMode.Dark));
        _themeLightItem = new ToolStripMenuItem("淺色模式 (Light)", null, (_, _) => OnQuickThemeChanged(AppThemeMode.Light));

        var themeMenu = new ToolStripMenuItem("外觀主題");
        themeMenu.DropDownItems.AddRange([_themeAutoItem, _themeDarkItem, _themeLightItem]);

        _overlayToggleItem = new ToolStripMenuItem("顯示工作列看板", null, (_, _) =>
        {
            _manager.Config.ShowTaskbarOverlay = !_manager.Config.ShowTaskbarOverlay;
            ConfigStore.Save(_manager.Config);
            UpdateMenuChecks();
            _overlay.ApplyConfigChanges();
        });

        _mockToggleItem = new ToolStripMenuItem("模擬器預覽模式 (Mock)", null, (_, _) =>
        {
            _manager.Config.MockMode = !_manager.Config.MockMode;
            _manager.UpdateConfig(_manager.Config, save: true);
            UpdateMenuChecks();
        });

        _contextMenu = new ContextMenuStrip();
        _contextMenu.Items.Add("開啟即時儀表板", null, (_, _) => ToggleFlyoutFromTray());
        _contextMenu.Items.Add("設定 / 小米掃碼取 Token…", null, (_, _) => OpenSettings());
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(modeMenu);
        _contextMenu.Items.Add(themeMenu);
        _contextMenu.Items.Add(_overlayToggleItem);
        _contextMenu.Items.Add(_mockToggleItem);
        _contextMenu.Items.Add("立即重新連線", null, (_, _) => _manager.ReconnectNow());
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add("結束", null, (_, _) => ExitApp());

        _trayIcon = new NotifyIcon
        {
            Text = "CUKTECH 10 Ultra 監控",
            Visible = true,
            ContextMenuStrip = _contextMenu
        };
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ToggleFlyoutFromTray();
        };

        _overlay.LeftClicked += OnOverlayLeftClicked;
        _overlay.RightClicked += pt => _contextMenu.Show(pt);
        _overlay.OffsetAdjusted += newOffset =>
        {
            _manager.Config.OffsetX = newOffset;
            ConfigStore.Save(_manager.Config);
        };

        _manager.StateUpdated += OnStateOrStatusUpdated;
        _manager.StatusChanged += (_, _) => OnStateOrStatusUpdated(_manager.LatestState);
        _manager.CommandError += err => _flyout.ShowErrorBanner(err);

        UpdateMenuChecks();
        UpdateTrayIcon(_manager.LatestState, _manager.Phase);

        if (_manager.Config.ShowTaskbarOverlay)
            _overlay.Show();

        _manager.Start();

        if (!_manager.Config.MockMode && !_manager.Config.HasCredentials)
        {
            var timer = new System.Windows.Forms.Timer { Interval = 400 };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                timer.Dispose();
                OpenSettings();
            };
            timer.Start();
        }
    }

    private void OnQuickThemeChanged(AppThemeMode mode)
    {
        _manager.Config.ThemeMode = mode;
        ConfigStore.Save(_manager.Config);
        UpdateMenuChecks();
        _flyout.RefreshTheme();
        _overlay.ApplyConfigChanges();
    }

    private void OnOverlayLeftClicked(Rectangle overlayBounds)
    {
        if (_manager.Phase == ConnectionPhase.NotConfigured && !_manager.Config.MockMode)
        {
            OpenSettings();
            return;
        }

        if (_flyout.Visible)
        {
            _flyout.Hide();
        }
        else
        {
            _flyout.ShowAnchoredAbove(overlayBounds);
        }
    }

    private void ToggleFlyoutFromTray()
    {
        if (_flyout.Visible)
        {
            _flyout.Hide();
            return;
        }

        var geom = TaskbarHelper.GetTaskbarGeometry();
        var anchor = _overlay.Visible
            ? _overlay.Bounds
            : new Rectangle(geom.TrayRect.Left, geom.TaskbarRect.Top, 120, geom.TaskbarRect.Height);
        _flyout.ShowAnchoredAbove(anchor);
    }

    private void OpenSettings()
    {
        if (_settingsForm is not null && !_settingsForm.IsDisposed)
        {
            _settingsForm.BringToFront();
            _settingsForm.Activate();
            return;
        }

        string prevMac = _manager.Config.Mac;
        string prevBle = _manager.Config.BleAddress;
        string prevTok = _manager.Config.Token;
        bool prevMock = _manager.Config.MockMode;
        int prevPoll = _manager.Config.PollIntervalSeconds;

        _settingsForm = new SettingsForm(_manager.Config, updatedCfg =>
        {
            bool connectionChanged =
                !string.Equals(prevMac, updatedCfg.Mac, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(prevBle, updatedCfg.BleAddress, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(prevTok, updatedCfg.Token, StringComparison.Ordinal) ||
                prevMock != updatedCfg.MockMode ||
                prevPoll != updatedCfg.PollIntervalSeconds;

            if (connectionChanged)
                _manager.UpdateConfig(updatedCfg, save: true);
            else
                ConfigStore.Save(updatedCfg);

            UpdateMenuChecks();
            _flyout.RefreshTheme();
            _overlay.ApplyConfigChanges();
        });
        _settingsForm.Show();
    }

    private void SetDisplayMode(TaskbarDisplayMode mode)
    {
        _manager.Config.DisplayMode = mode;
        ConfigStore.Save(_manager.Config);
        UpdateMenuChecks();
        _overlay.ApplyConfigChanges();
    }

    private void UpdateMenuChecks()
    {
        _modeCItem.Checked = _manager.Config.DisplayMode == TaskbarDisplayMode.DynamicCompact;
        _modeBItem.Checked = _manager.Config.DisplayMode == TaskbarDisplayMode.FourPortGrid;
        _modeAItem.Checked = _manager.Config.DisplayMode == TaskbarDisplayMode.PowerBarOnly;

        _themeAutoItem.Checked = _manager.Config.ThemeMode == AppThemeMode.System;
        _themeDarkItem.Checked = _manager.Config.ThemeMode == AppThemeMode.Dark;
        _themeLightItem.Checked = _manager.Config.ThemeMode == AppThemeMode.Light;

        _overlayToggleItem.Checked = _manager.Config.ShowTaskbarOverlay;
        _mockToggleItem.Checked = _manager.Config.MockMode;
    }

    private void OnStateOrStatusUpdated(ChargerStateSnapshot snap)
    {
        _overlay.UpdateState(snap, _manager.Phase, _manager.StatusMessage);
        _flyout.UpdateState(snap, _manager.Phase, _manager.StatusMessage);

        if (_overlay.IsHandleCreated)
        {
            _overlay.BeginInvoke(() => UpdateTrayIcon(snap, _manager.Phase));
        }
    }

    private void UpdateTrayIcon(ChargerStateSnapshot snap, ConnectionPhase phase)
    {
        string tooltip = snap.Connected
            ? $"CUKTECH 10 Ultra · {snap.TotalPowerW:0.0}W\n" +
              $"C1:{snap.C1.PowerW:0.0}W C2:{snap.C2.PowerW:0.0}W C3:{snap.C3.PowerW:0.0}W A:{snap.A.PowerW:0.0}W"
            : $"CUKTECH 10 Ultra\n{_manager.StatusMessage}";
        _trayIcon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;

        var newIcon = snap.Connected ? RenderTrayIcon(snap, phase) : (_appIcon is not null ? (Icon)_appIcon.Clone() : RenderTrayIcon(snap, phase));
        var oldIcon = _currentTrayIcon;
        _currentTrayIcon = newIcon;
        _trayIcon.Icon = newIcon;
        oldIcon?.Dispose();
    }

    private static Icon RenderTrayIcon(ChargerStateSnapshot snap, ConnectionPhase phase)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            Color bg = !snap.Connected
                ? (phase is ConnectionPhase.Connecting or ConnectionPhase.Reconnecting
                    ? Color.FromArgb(202, 138, 4)
                    : Color.FromArgb(100, 116, 139))
                : snap.TotalPowerW switch
                {
                    >= 80 => Color.FromArgb(234, 88, 12),
                    >= 40 => Color.FromArgb(217, 119, 6),
                    >= 12 => Color.FromArgb(16, 185, 129),
                    > 0.05 => Color.FromArgb(14, 165, 233),
                    _ => Color.FromArgb(51, 65, 85)
                };

            using var bgBrush = new SolidBrush(bg);
            g.FillEllipse(bgBrush, 1, 1, 30, 30);

            string text = snap.Connected
                ? (snap.TotalPowerW >= 100 ? $"{(int)Math.Round(snap.TotalPowerW)}" : $"{Math.Round(snap.TotalPowerW):0}")
                : "⚡";

            float fontSize = text.Length >= 3 ? 9.5f : (text.Length == 2 ? 11.5f : 13f);
            using var f = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(Color.White);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(text, f, tb, new RectangleF(0, 1, 32, 31), sf);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private async void ExitApp()
    {
        _trayIcon.Visible = false;
        _overlay.Hide();
        _flyout.Hide();
        try { await _manager.DisposeAsync(); } catch { }
        _currentTrayIcon?.Dispose();
        _appIcon?.Dispose();
        _trayIcon.Dispose();
        _overlay.Dispose();
        _flyout.Dispose();
        ExitThread();
    }
}
