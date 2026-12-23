using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Cuktech.App.Services;
using Cuktech.App.UI;
using Cuktech.Core.Config;
using Cuktech.Core.Device;
using Cuktech.Core.Updates;

namespace Cuktech.App;

public sealed class TrayApplicationContext : ApplicationContext
{
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool DestroyIcon(IntPtr handle);

    private readonly ChargerConnectionManager _manager;
    private readonly AppUpdateService _updateService = new();
    private readonly NotifyIcon _trayIcon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly TaskbarOverlayForm _overlay;
    private readonly FlyoutDashboardForm _flyout;
    private SettingsForm? _settingsForm;
    private ReleaseUpdateInfo? _availableUpdate;
    private bool _crowdedNoticeShown;
    private int _balloonActionTab = 2;

    private readonly ToolStripMenuItem _openDashItem;
    private readonly ToolStripMenuItem _settingsItem;
    private readonly ToolStripMenuItem _updateMenuItem;
    private readonly ToolStripMenuItem _monitorMenu;
    private readonly ToolStripMenuItem _modeMenu;
    private readonly ToolStripMenuItem _modeCItem;
    private readonly ToolStripMenuItem _modeBItem;
    private readonly ToolStripMenuItem _modeAItem;
    private readonly ToolStripMenuItem _themeMenu;
    private readonly ToolStripMenuItem _themeAutoItem;
    private readonly ToolStripMenuItem _themeDarkItem;
    private readonly ToolStripMenuItem _themeLightItem;
    private readonly ToolStripMenuItem _langMenu;
    private readonly ToolStripMenuItem _langZhItem;
    private readonly ToolStripMenuItem _langEnItem;
    private readonly ToolStripMenuItem _overlayToggleItem;
    private readonly ToolStripMenuItem _reconnectItem;
    private readonly ToolStripMenuItem _exitItem;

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
        _flyout = new FlyoutDashboardForm(_manager, () => OpenSettings(0), OnQuickThemeChanged);

        _modeCItem = new ToolStripMenuItem("", null, (_, _) => SetDisplayMode(TaskbarDisplayMode.DynamicCompact));
        _modeBItem = new ToolStripMenuItem("", null, (_, _) => SetDisplayMode(TaskbarDisplayMode.FourPortGrid));
        _modeAItem = new ToolStripMenuItem("", null, (_, _) => SetDisplayMode(TaskbarDisplayMode.PowerBarOnly));
        _modeMenu = new ToolStripMenuItem("");
        _modeMenu.DropDownItems.AddRange([_modeCItem, _modeBItem, _modeAItem]);

        _themeAutoItem = new ToolStripMenuItem("", null, (_, _) => OnQuickThemeChanged(AppThemeMode.System));
        _themeDarkItem = new ToolStripMenuItem("", null, (_, _) => OnQuickThemeChanged(AppThemeMode.Dark));
        _themeLightItem = new ToolStripMenuItem("", null, (_, _) => OnQuickThemeChanged(AppThemeMode.Light));
        _themeMenu = new ToolStripMenuItem("");
        _themeMenu.DropDownItems.AddRange([_themeAutoItem, _themeDarkItem, _themeLightItem]);

        _langZhItem = new ToolStripMenuItem("繁體中文", null, (_, _) => SetLanguage(UiLanguage.TraditionalChinese));
        _langEnItem = new ToolStripMenuItem("English", null, (_, _) => SetLanguage(UiLanguage.English));
        _langMenu = new ToolStripMenuItem("");
        _langMenu.DropDownItems.AddRange([_langZhItem, _langEnItem]);

        _overlayToggleItem = new ToolStripMenuItem("", null, (_, _) =>
        {
            _manager.Config.ShowTaskbarOverlay = !_manager.Config.ShowTaskbarOverlay;
            ConfigStore.Save(_manager.Config);
            RefreshMenusAndUi();
        });

        _openDashItem = new ToolStripMenuItem("", null, (_, _) => ToggleFlyoutFromTray());
        _settingsItem = new ToolStripMenuItem("", null, (_, _) => OpenSettings(0));
        _updateMenuItem = new ToolStripMenuItem("", null, (_, _) => OpenSettings(2)) { Visible = false };
        _monitorMenu = new ToolStripMenuItem("");
        _reconnectItem = new ToolStripMenuItem("", null, (_, _) => _manager.ReconnectNow());
        _exitItem = new ToolStripMenuItem("", null, (_, _) => ExitApp());

        _contextMenu = new ContextMenuStrip();
        _contextMenu.Opening += (_, _) => RebuildMonitorSubmenu();
        _contextMenu.Items.Add(_openDashItem);
        _contextMenu.Items.Add(_settingsItem);
        _contextMenu.Items.Add(_updateMenuItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(_monitorMenu);
        _contextMenu.Items.Add(_modeMenu);
        _contextMenu.Items.Add(_themeMenu);
        _contextMenu.Items.Add(_langMenu);
        _contextMenu.Items.Add(_overlayToggleItem);
        _contextMenu.Items.Add(_reconnectItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(_exitItem);

        _trayIcon = new NotifyIcon
        {
            Text = AppStrings.TrayTooltipTitle(config.Language),
            Visible = true,
            ContextMenuStrip = _contextMenu
        };
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ToggleFlyoutFromTray();
        };
        _trayIcon.BalloonTipClicked += (_, _) => OpenSettings(_balloonActionTab);

        _overlay.LeftClicked += OnOverlayLeftClicked;
        _overlay.RightClicked += pt => _contextMenu.Show(pt);
        _overlay.PlacementAdjusted += (targetMonitor, newOffset) =>
        {
            _manager.Config.TargetMonitor = targetMonitor;
            _manager.Config.OffsetX = newOffset;
            ConfigStore.Save(_manager.Config);
        };
        _overlay.CrowdedStatusChanged += OnOverlayCrowdedStatusChanged;

        _manager.StateUpdated += OnStateOrStatusUpdated;
        _manager.StatusChanged += (_, _) => OnStateOrStatusUpdated(_manager.LatestState);
        _manager.CommandError += err => _flyout.ShowErrorBanner(err);

        ApplyMenuLocalizationAndChecks();
        UpdateTrayIcon(_manager.LatestState, _manager.Phase);

        if (_manager.Config.ShowTaskbarOverlay)
            _overlay.Show();

        _manager.Start();

        if (!_manager.Config.HasCredentials)
        {
            var timer = new System.Windows.Forms.Timer { Interval = 400 };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                timer.Dispose();
                OpenSettings(0);
            };
            timer.Start();
        }

        if (_manager.Config.CheckUpdatesOnStartup)
        {
            ScheduleStartupUpdateCheck();
        }
    }

    private void ScheduleStartupUpdateCheck()
    {
        var timer = new System.Windows.Forms.Timer { Interval = 6500 };
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            timer.Dispose();
            try
            {
                var info = await _updateService.CheckForUpdateAsync();
                if (info.IsUpdateAvailable)
                {
                    _availableUpdate = info;
                    _flyout.SetUpdateAvailable(info.TagName);
                    ApplyMenuLocalizationAndChecks();

                    var l = _manager.Config.Language;
                    _balloonActionTab = 2;
                    _trayIcon.ShowBalloonTip(
                        5000,
                        AppStrings.UpdateBalloonTitle(l, info.TagName),
                        AppStrings.UpdateBalloonBody(l),
                        ToolTipIcon.Info);
                }
            }
            catch
            {
                // Silent background check — never disturb user if offline or rate-limited
            }
        };
        timer.Start();
    }

    private void OnQuickThemeChanged(AppThemeMode mode)
    {
        _manager.Config.ThemeMode = mode;
        ConfigStore.Save(_manager.Config);
        RefreshMenusAndUi();
    }

    private void SetLanguage(UiLanguage lang)
    {
        _manager.Config.Language = lang;
        ConfigStore.Save(_manager.Config);
        _manager.RefreshLocalizedStatus();
        RefreshMenusAndUi();
    }

    private void SetDisplayMode(TaskbarDisplayMode mode)
    {
        _manager.Config.DisplayMode = mode;
        ConfigStore.Save(_manager.Config);
        RefreshMenusAndUi();
    }

    private void RefreshMenusAndUi()
    {
        ApplyMenuLocalizationAndChecks();
        _flyout.RefreshThemeAndLanguage();
        _overlay.ApplyConfigChanges();
        UpdateTrayIcon(_manager.LatestState, _manager.Phase);
    }

    private void OnOverlayCrowdedStatusChanged(TaskbarCrowdedStatus status, string activeDevice)
    {
        if (!_manager.Config.ShowCrowdedNotification || _crowdedNoticeShown)
            return;
        if (TaskbarHelper.IsFullscreenAppActive(activeDevice))
            return;

        var l = _manager.Config.Language;
        if (status == TaskbarCrowdedStatus.HiddenToTray)
        {
            _crowdedNoticeShown = true;
            _balloonActionTab = 1;
            bool suggestMm = Screen.AllScreens.Length > 1 && TaskbarHelper.GetWindowsTaskbarSettings().MultiMonitorAppMode == 0;
            _trayIcon.ShowBalloonTip(
                6000,
                AppStrings.CrowdedHiddenBalloonTitle(l),
                AppStrings.CrowdedHiddenBalloonBody(l, suggestMm),
                ToolTipIcon.Info);
        }
        else if (status == TaskbarCrowdedStatus.EvacuatedToSecondary)
        {
            _crowdedNoticeShown = true;
            _balloonActionTab = 1;
            _trayIcon.ShowBalloonTip(
                4500,
                AppStrings.CrowdedEvacuatedBalloonTitle(l),
                AppStrings.CrowdedEvacuatedBalloonBody(l),
                ToolTipIcon.Info);
        }
    }

    private void RebuildMonitorSubmenu()
    {
        var l = _manager.Config.Language;
        var taskbars = TaskbarHelper.GetAllTaskbars();
        _monitorMenu.DropDownItems.Clear();

        if (taskbars.Count <= 1)
        {
            _monitorMenu.Visible = false;
            return;
        }

        _monitorMenu.Visible = true;
        string saved = _manager.Config.TargetMonitor;
        for (int i = 0; i < taskbars.Count; i++)
        {
            var tb = taskbars[i];
            string label = tb.IsPrimary
                ? AppStrings.MonitorPrimaryLabel(l, i + 1)
                : AppStrings.MonitorSecondaryLabel(l, i + 1);
            bool isSelected = string.IsNullOrWhiteSpace(saved)
                ? tb.IsPrimary
                : string.Equals(saved, tb.DeviceName, StringComparison.OrdinalIgnoreCase);

            var mi = new ToolStripMenuItem(label) { Checked = isSelected };
            string targetDev = tb.IsPrimary ? "" : tb.DeviceName;
            mi.Click += (_, _) =>
            {
                _manager.Config.TargetMonitor = targetDev;
                _manager.Config.OffsetX = 6;
                ConfigStore.Save(_manager.Config);
                _overlay.ApplyConfigChanges();
            };
            _monitorMenu.DropDownItems.Add(mi);
        }

        FluentMenuRenderer.Apply(_contextMenu, UiTheme.Create(_manager.Config, forTaskbar: false));
    }

    private void OnOverlayLeftClicked(Rectangle overlayBounds)
    {
        if (_manager.Phase == ConnectionPhase.NotConfigured)
        {
            OpenSettings(0);
            return;
        }

        if (_flyout.Visible)
            _flyout.Hide();
        else if (!_flyout.WasRecentlyAutoHidden())
            _flyout.ShowAnchoredAbove(overlayBounds);
    }

    private void ToggleFlyoutFromTray()
    {
        if (_flyout.Visible)
        {
            _flyout.Hide();
            return;
        }
        if (_flyout.WasRecentlyAutoHidden())
            return;

        // If the overlay is visible on the primary monitor, anchor above it;
        // if it's hidden or parked on a secondary monitor, anchor near the primary tray icon that was clicked.
        var primaryGeom = TaskbarHelper.GetTaskbarGeometry();
        var anchor = _overlay.Visible && _overlay.IsOnPrimaryMonitor
            ? _overlay.GetAnchorScreenBounds()
            : new Rectangle(primaryGeom.TrayRect.Left, primaryGeom.TaskbarRect.Top, 120, primaryGeom.TaskbarRect.Height);
        _flyout.ShowAnchoredAbove(anchor);
    }

    private void OpenSettings(int initialTab = 0)
    {
        if (_settingsForm is not null && !_settingsForm.IsDisposed)
        {
            _settingsForm.SelectTab(initialTab);
            _settingsForm.BringToFront();
            _settingsForm.Activate();
            return;
        }

        string prevMac = _manager.Config.Mac;
        string prevBle = _manager.Config.BleAddress;
        string prevTok = _manager.Config.Token;
        int prevPoll = _manager.Config.PollIntervalSeconds;

        _settingsForm = new SettingsForm(
            _manager.Config,
            updatedCfg =>
            {
                bool connectionChanged =
                    !string.Equals(prevMac, updatedCfg.Mac, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(prevBle, updatedCfg.BleAddress, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(prevTok, updatedCfg.Token, StringComparison.Ordinal) ||
                    prevPoll != updatedCfg.PollIntervalSeconds;

                if (connectionChanged)
                {
                    prevMac = updatedCfg.Mac;
                    prevBle = updatedCfg.BleAddress;
                    prevTok = updatedCfg.Token;
                    prevPoll = updatedCfg.PollIntervalSeconds;
                    _manager.UpdateConfig(updatedCfg, save: true);
                }
                else
                {
                    ConfigStore.Save(updatedCfg);
                    _manager.RefreshLocalizedStatus();
                }

                RefreshMenusAndUi();
            },
            manager: _manager,
            updateService: _updateService,
            requestAppExit: ExitApp,
            initialTab: initialTab);
        _settingsForm.Show();
    }

    private void ApplyMenuLocalizationAndChecks()
    {
        var l = _manager.Config.Language;

        _openDashItem.Text = AppStrings.MenuOpenDashboard(l);
        _settingsItem.Text = AppStrings.MenuSettings(l);
        if (_availableUpdate?.IsUpdateAvailable == true)
        {
            _updateMenuItem.Text = AppStrings.MenuUpdateAvailable(l, _availableUpdate.TagName);
            _updateMenuItem.Visible = true;
        }
        else
        {
            _updateMenuItem.Visible = false;
        }
        _monitorMenu.Text = AppStrings.MenuMonitor(l);
        _modeMenu.Text = AppStrings.MenuDisplayMode(l);
        _modeCItem.Text = AppStrings.MenuModeC(l);
        _modeBItem.Text = AppStrings.MenuModeB(l);
        _modeAItem.Text = AppStrings.MenuModeA(l);
        _themeMenu.Text = AppStrings.MenuTheme(l);
        _themeAutoItem.Text = AppStrings.ThemeModeShort(l, AppThemeMode.System);
        _themeDarkItem.Text = AppStrings.ThemeModeShort(l, AppThemeMode.Dark);
        _themeLightItem.Text = AppStrings.ThemeModeShort(l, AppThemeMode.Light);
        _langMenu.Text = AppStrings.MenuLanguage(l);
        _overlayToggleItem.Text = AppStrings.MenuShowOverlay(l);
        _reconnectItem.Text = AppStrings.MenuReconnect(l);
        _exitItem.Text = AppStrings.MenuExit(l);

        _modeCItem.Checked = _manager.Config.DisplayMode == TaskbarDisplayMode.DynamicCompact;
        _modeBItem.Checked = _manager.Config.DisplayMode == TaskbarDisplayMode.FourPortGrid;
        _modeAItem.Checked = _manager.Config.DisplayMode == TaskbarDisplayMode.PowerBarOnly;

        _themeAutoItem.Checked = _manager.Config.ThemeMode == AppThemeMode.System;
        _themeDarkItem.Checked = _manager.Config.ThemeMode == AppThemeMode.Dark;
        _themeLightItem.Checked = _manager.Config.ThemeMode == AppThemeMode.Light;

        _langZhItem.Checked = _manager.Config.Language == UiLanguage.TraditionalChinese;
        _langEnItem.Checked = _manager.Config.Language == UiLanguage.English;

        _overlayToggleItem.Checked = _manager.Config.ShowTaskbarOverlay;
        FluentMenuRenderer.Apply(_contextMenu, UiTheme.Create(_manager.Config, forTaskbar: false));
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

        var newIcon = snap.Connected
            ? RenderTrayIcon(snap)
            : (_appIcon is not null ? (Icon)_appIcon.Clone() : RenderTrayIcon(snap));

        var oldIcon = _currentTrayIcon;
        _currentTrayIcon = newIcon;
        _trayIcon.Icon = newIcon;
        oldIcon?.Dispose();
    }

    public static Color GetTrayBadgeColor(double watts, bool connected)
    {
        if (!connected || watts <= 0.05)
            return Color.FromArgb(51, 65, 85);      // Deep slate (#334155) — crisp on both light & dark taskbars

        return watts switch
        {
            >= 80.0 => Color.FromArgb(220, 38, 38), // Vibrant coral-red (#DC2626)
            >= 40.0 => Color.FromArgb(217, 119, 6), // Deep amber-orange (#D97706)
            >= 12.0 => Color.FromArgb(5, 150, 105), // Deep emerald (#059669)
            _ => Color.FromArgb(2, 132, 199)        // CUKTECH blue (#0284C7)
        };
    }

    public static Bitmap RenderTrayBadgeBitmap(double totalPowerW, bool connected, int size)
    {
        int sz = Math.Clamp(size, 16, 64);
        var bmp = new Bitmap(sz, sz, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        bmp.SetResolution(96f, 96f);

        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        // Full-bleed rounded square (squircle) maximizing digit area inside system tray cell
        float radius = Math.Max(2.8f, sz * 0.22f);
        var rect = new RectangleF(0.25f, 0.25f, sz - 0.5f, sz - 0.5f);
        using var bgPath = FluentGraphics.CreateRoundedRect(rect, radius);
        using (var bgBrush = new SolidBrush(GetTrayBadgeColor(totalPowerW, connected)))
        {
            g.FillPath(bgBrush, bgPath);
        }

        // Subtle inner rim for crisp edge separation on matching dark/light taskbars
        using (var rimPath = FluentGraphics.CreateRoundedRect(new RectangleF(0.5f, 0.5f, sz - 1f, sz - 1f), Math.Max(2.2f, radius - 0.4f)))
        using (var rimPen = new Pen(Color.FromArgb(46, 255, 255, 255), 1f))
        {
            g.DrawPath(rimPen, rimPath);
        }

        string text = connected
            ? $"{Math.Clamp((int)Math.Round(totalPowerW), 0, 999)}"
            : "⚡";

        float fontPx = text.Length switch
        {
            >= 3 => sz * 0.64f,
            2 => sz * 0.70f,
            _ => sz * 0.78f
        };

        string fontFamily = text.Length >= 3 ? "Bahnschrift Condensed" : "Segoe UI";

        // Render text onto an isolated 96-DPI scratch bitmap and measure its EXACT ink pixel bounds.
        // This guarantees pixel-perfect horizontal & vertical centering on any Windows DPI (100%/125%/150%/200%).
        int scratchSz = sz * 2;
        using var textBmp = new Bitmap(scratchSz, scratchSz, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        textBmp.SetResolution(96f, 96f);

        using (var tg = Graphics.FromImage(textBmp))
        {
            tg.Clear(Color.Transparent);
            tg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var font = new Font(fontFamily, fontPx, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new StringFormat(StringFormat.GenericTypographic)
            {
                FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip
            };
            using var textBrush = new SolidBrush(Color.White);
            tg.DrawString(text, font, textBrush, 4f, 4f, sf);
        }

        var inkRect = FindOpaqueInkBounds(textBmp, alphaThreshold: 28);
        if (!inkRect.IsEmpty)
        {
            int maxW = sz - Math.Max(2, (int)Math.Round(sz * 0.12));
            int maxH = sz - Math.Max(2, (int)Math.Round(sz * 0.14));

            float scaleX = inkRect.Width > maxW ? maxW / (float)inkRect.Width : 1f;
            float scaleY = inkRect.Height > maxH ? maxH / (float)inkRect.Height : 1f;

            if (scaleX >= 0.999f && scaleY >= 0.999f)
            {
                // Exact 1:1 integer pixel copy — zero resampling blur and dead-center alignment
                int dstX = (sz - inkRect.Width) / 2;
                int dstY = (sz - inkRect.Height) / 2;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(
                    textBmp,
                    new Rectangle(dstX, dstY, inkRect.Width, inkRect.Height),
                    inkRect,
                    GraphicsUnit.Pixel);
            }
            else
            {
                float dstW = inkRect.Width * scaleX;
                float dstH = inkRect.Height * scaleY;
                float dstX = (sz - dstW) / 2f;
                float dstY = (sz - dstH) / 2f;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(
                    textBmp,
                    new RectangleF(dstX, dstY, dstW, dstH),
                    inkRect,
                    GraphicsUnit.Pixel);
            }
        }

        return bmp;
    }

    private static Rectangle FindOpaqueInkBounds(Bitmap bmp, byte alphaThreshold)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        int minX = w, minY = h, maxX = -1, maxY = -1;

        var data = bmp.LockBits(
            new Rectangle(0, 0, w, h),
            System.Drawing.Imaging.ImageLockMode.ReadOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            int stride = data.Stride;
            byte[] buf = new byte[stride * h];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);

            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    if (buf[row + x * 4 + 3] >= alphaThreshold)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
        }
        finally
        {
            bmp.UnlockBits(data);
        }

        return maxX < minX || maxY < minY
            ? Rectangle.Empty
            : Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
    }

    private static Icon RenderTrayIcon(ChargerStateSnapshot snap)
    {
        var smallSz = SystemInformation.SmallIconSize;
        int sz = Math.Clamp(Math.Max(smallSz.Width, smallSz.Height), 16, 48);
        using var bmp = RenderTrayBadgeBitmap(snap.TotalPowerW, snap.Connected, sz);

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
