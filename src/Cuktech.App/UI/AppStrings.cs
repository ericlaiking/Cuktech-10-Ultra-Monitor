using Cuktech.Core.Config;
using Cuktech.Core.Device;

namespace Cuktech.App.UI;

/// <summary>
/// Centralized bilingual (Traditional Chinese / English) string provider for instant global UI switching.
/// </summary>
public static class AppStrings
{
    public static bool IsEnglish(UiLanguage lang) => lang == UiLanguage.English;

    private static string T(UiLanguage lang, string zh, string en) => lang == UiLanguage.English ? en : zh;

    // App / Single Instance
    public static string AlreadyRunningTitle(UiLanguage l) => T(l, "已在執行中", "Already Running");
    public static string AlreadyRunningBody(UiLanguage l) => T(l,
        "CUKTECH 10 Ultra 監控程式已在背景執行中（請查看系統匣或工作列看板）。",
        "CUKTECH 10 Ultra Monitor is already running in the background (check the system tray or taskbar).");

    // Connection status
    public static string Preparing(UiLanguage l) => T(l, "準備中…", "Initializing…");
    public static string NotConfigured(UiLanguage l) => T(l, "尚未設定 MAC 與 Token", "MAC & Token not configured");
    public static string Connecting(UiLanguage l) => T(l, "連線中…", "Connecting…");
    public static string ConnectingDetail(UiLanguage l) => T(l, "正在掃描並連線至 CUKTECH 10 Ultra…", "Scanning & connecting to CUKTECH 10 Ultra…");
    public static string Reconnecting(UiLanguage l) => T(l, "重連中…", "Reconnecting…");
    public static string ConnectionLost(UiLanguage l) => T(l, "藍牙連線已中斷，準備重連…", "BLE disconnected, reconnecting…");
    public static string ReconnectingIn(UiLanguage l, int sec) => T(l, $"{sec} 秒後重連…", $"Retrying in {sec}s…");
    public static string Connected(UiLanguage l) => T(l, "已連線", "Connected");
    public static string Disconnected(UiLanguage l) => T(l, "未連線", "Offline");
    public static string NotConnectedErr(UiLanguage l) => T(l, "尚未連線至充電器。", "Not connected to charger.");
    public static string CommandFailed(UiLanguage l, string detail) => T(l, $"指令失敗：{detail}", $"Command failed: {detail}");

    // Taskbar Overlay
    public static string ClickToSetup(UiLanguage l) => T(l, "點擊設定", "Setup");
    public static string ClickToReconnect(UiLanguage l) => T(l, "點擊重連", "Reconnect");
    public static string OverlayHoverHint(UiLanguage l) => T(l, "點擊展開面板 · Alt+拖曳移動（自動避開工作列圖示）", "Click for dashboard · Alt+Drag to move (zero-overlap)");

    // Tray Menu
    public static string TrayTooltipTitle(UiLanguage l) => T(l, "CUKTECH 10 Ultra 監控", "CUKTECH 10 Ultra Monitor");
    public static string MenuOpenDashboard(UiLanguage l) => T(l, "開啟即時儀表板", "Open Dashboard");
    public static string MenuSettings(UiLanguage l) => T(l, "設定與配對…", "Settings & Pairing…");
    public static string MenuDisplayMode(UiLanguage l) => T(l, "工作列顯示模式", "Taskbar Layout");
    public static string MenuModeC(UiLanguage l) => T(l, "動態展開（推薦）", "Dynamic Compact (Default)");
    public static string MenuModeB(UiLanguage l) => T(l, "固定四口雙行", "Fixed 4-Port Grid");
    public static string MenuModeA(UiLanguage l) => T(l, "精簡瓦數條", "Compact Power Bar");
    public static string MenuTheme(UiLanguage l) => T(l, "外觀主題", "Theme");
    public static string MenuLanguage(UiLanguage l) => T(l, "介面語言 (Language)", "Language (介面語言)");
    public static string MenuShowOverlay(UiLanguage l) => T(l, "顯示工作列看板", "Show Taskbar Widget");
    public static string MenuMonitor(UiLanguage l) => T(l, "顯示螢幕", "Target Monitor");
    public static string MonitorPrimaryLabel(UiLanguage l, int idx) => T(l, $"螢幕 {idx}（主螢幕）", $"Display {idx} (Primary)");
    public static string MonitorSecondaryLabel(UiLanguage l, int idx) => T(l, $"螢幕 {idx}", $"Display {idx}");
    public static string MenuCheckUpdates(UiLanguage l) => T(l, "檢查新版本…", "Check for Updates…");
    public static string MenuReconnect(UiLanguage l) => T(l, "立即重新連線", "Reconnect Now");
    public static string MenuUpdateAvailable(UiLanguage l, string tag) => T(l, $"發現新版本 {tag}…", $"Update Available ({tag})…");
    public static string MenuExit(UiLanguage l) => T(l, "結束", "Exit");

    // Themes
    public static string ThemeModeShort(UiLanguage l, AppThemeMode mode) => mode switch
    {
        AppThemeMode.System => T(l, "跟隨系統", "Auto"),
        AppThemeMode.Dark => T(l, "深色", "Dark"),
        AppThemeMode.Light => T(l, "淺色", "Light"),
        _ => T(l, "跟隨系統", "Auto")
    };

    // Flyout Dashboard
    public static string TipSwitchTheme(UiLanguage l) => T(l, "切換主題（自動 / 深色 / 淺色）", "Cycle Theme (Auto / Dark / Light)");
    public static string TipRefresh(UiLanguage l) => T(l, "立即刷新", "Refresh Now");
    public static string TipPin(UiLanguage l) => T(l, "釘選視窗", "Pin Window");
    public static string TipSettings(UiLanguage l) => T(l, "設定", "Settings");
    public static string TipSettingsUpdate(UiLanguage l, string tag) => T(l, $"設定（有新版本 {tag} 可更新）", $"Settings (Update {tag} available)");
    public static string TipPortProtocols(UiLanguage l) => T(l, "快充協議開關", "Fast-Charge Protocols");
    public static string TipPortTimer(UiLanguage l) => T(l, "定時關閉", "Auto-Off Timer");
    public static string ProtoMenuHint(UiLanguage l) => T(l, "切換時該口將短暫重新握手", "Port re-negotiates on toggle");
    public static string ProtoUnsupportedFw(UiLanguage l) => T(l, "需韌體 2.1.2_0040 以上支援分口協議", "Requires FW ≥ 2.1.2_0040");
    public static string ActivePortsSummary(UiLanguage l, int activeCount, SceneMode mode)
        => T(l, $"{activeCount} 口輸出中 · {SceneModeLabel(l, mode)}", $"{activeCount} active · {SceneModeLabel(l, mode)}");
    public static string WaitingBle(UiLanguage l) => T(l, "等待藍牙連線", "Waiting for BLE");
    public static string SparklinePlaceholder(UiLanguage l) => T(l, "即時功率曲線", "Live Power");
    public static string PortIdle(UiLanguage l) => T(l, "待機", "Idle");
    public static string PortOff(UiLanguage l) => T(l, "已斷電", "OFF");
    public static string PortActive(UiLanguage l) => T(l, "輸出中", "Active");
    public static string ConfirmPowerOffPrompt(UiLanguage l, string port, double watts) => T(l, $"確定關閉 {port}（{watts:0.0}W）？", $"Cut power to {port} ({watts:0.0}W)?");
    public static string BtnConfirmCut(UiLanguage l) => T(l, "斷電", "Cut");
    public static string BtnKeepOn(UiLanguage l) => T(l, "取消", "Cancel");
    public static string SharedC3AHint(UiLanguage l) => T(l, "C3+A 共享 5V", "C3+A 5V Shared");
    public static string LoadBudgetSummary(UiLanguage l, double watts, int maxW)
        => T(l, $"{Math.Min(100, (int)Math.Round(watts / maxW * 100))}% / {maxW}W", $"{Math.Min(100, (int)Math.Round(watts / maxW * 100))}% of {maxW}W");
    public static string SceneModeTitle(UiLanguage l) => T(l, "功率分配模式", "Power Allocation Mode");
    public static string ScreenTimeoutLbl(UiLanguage l) => T(l, "螢幕熄屏", "Screen Off");
    public static string UsbATrickleLbl(UiLanguage l) => T(l, "USB-A 小電流", "USB-A Trickle");
    public static string IdleScreenOffLbl(UiLanguage l) => T(l, "空閒熄屏", "Idle Auto-Off");
    public static string DirLockLbl(UiLanguage l) => T(l, "方向鎖定", "Rotation Lock");
    public static string ReconnectBtn(UiLanguage l) => T(l, "重新連線", "Reconnect");

    public static string SceneModeLabel(UiLanguage l, SceneMode mode) => mode switch
    {
        SceneMode.AiSmart => T(l, "AI智能", "AI Smart"),
        SceneMode.DigitalEco => T(l, "數碼生態", "Eco"),
        SceneMode.TurboSingle => T(l, "極速單充", "Turbo"),
        SceneMode.Balanced => T(l, "均衡輸出", "Balanced"),
        _ => $"Mode {(int)mode}"
    };

    public static string ScreenTimeoutLabel(UiLanguage l, ScreenTimeout timeout) => timeout switch
    {
        ScreenTimeout.Min1 => T(l, "1 分鐘", "1 min"),
        ScreenTimeout.Min5 => T(l, "5 分鐘", "5 min"),
        ScreenTimeout.Min10 => T(l, "10 分鐘", "10 min"),
        ScreenTimeout.Min30 => T(l, "30 分鐘", "30 min"),
        ScreenTimeout.AlwaysOn => T(l, "常亮", "Always On"),
        _ => $"{(int)timeout}"
    };

    public static string TimerCancel(UiLanguage l) => T(l, "取消定時", "Cancel Timer");
    public static string TimerOffIn(UiLanguage l, int mins) => T(l, $"{mins} 分鐘後關閉", $"Off in {mins} min");

    // Settings Dialog
    public static string SettingsTitle(UiLanguage l) => T(l, "CUKTECH 10 Ultra 設定", "CUKTECH 10 Ultra Settings");
    public static string TabConnection(UiLanguage l) => T(l, "藍牙配對與 Token", "BLE & Token");
    public static string TabAppearance(UiLanguage l) => T(l, "外觀與工作列", "Appearance & Taskbar");
    public static string TabProtocolsAbout(UiLanguage l) => T(l, "協議與關於", "Protocols & About");

    public static string SecCredentials(UiLanguage l) => T(l, "裝置連線憑證", "Device Credentials");
    public static string LblMac(UiLanguage l) => T(l, "裝置 MAC", "Device MAC");
    public static string LblBleAddr(UiLanguage l) => T(l, "BLE 位址", "BLE Address");
    public static string PhAutoFill(UiLanguage l) => T(l, "選填，自動填入", "Optional, auto-filled");
    public static string LblToken(UiLanguage l) => T(l, "24 位 Token", "24-Hex Token");
    public static string PhToken(UiLanguage l) => T(l, "請輸入 24 位 StandardAuth Token（非 BeaconKey）", "24-char hex StandardAuth Token (not BeaconKey)");
    public static string LblShowPlain(UiLanguage l) => T(l, "顯示", "Show");
    public static string HintOffline(UiLanguage l) => T(l, "設定儲存後完全本地離線直連，不需米家 App。", "Runs 100% offline over local BLE once saved.");

    public static string SecQrAuth(UiLanguage l) => T(l, "小米掃碼自動取得 Token", "Fetch Token via Xiaomi QR");
    public static string ChkAllDevices(UiLanguage l) => T(l, "全部裝置", "All Devices");
    public static string BtnGenQr(UiLanguage l) => T(l, "取得登入 QR Code", "Generate QR Code");
    public static string BtnCopyUrl(UiLanguage l) => T(l, "複製連結", "Copy Link");
    public static string QrInitialTip(UiLanguage l) => T(l, "點擊產生 QR Code，用米家 App 掃描確認後即可自動帶出 MAC 與 Token。", "Generate a QR code and approve in Mi Home App to fetch MAC & Token.");
    public static string QrCopiedTip(UiLanguage l) => T(l, "已複製登入連結，可直接貼到手機瀏覽器開啟確認。", "Login URL copied. Open it on your phone to confirm.");
    public static string QrRequesting(UiLanguage l) => T(l, "正在取得小米登入 QR Code…", "Requesting Xiaomi QR code…");
    public static string QrWaitingScan(UiLanguage l) => T(l, "請使用米家 App 掃描左側 QR Code 並確認登入…", "Scan the QR code with Mi Home App and approve login…");
    public static string QrQuerying(UiLanguage l) => T(l, "登入成功，正在查詢設備與 Token…", "Signed in! Fetching device list & tokens…");
    public static string QrNotFound(UiLanguage l) => T(l, "未找到酷态科 10 Ultra，請確認區域或勾選「全部裝置」。", "No CUKTECH 10 Ultra found. Check region or enable 'All Devices'.");
    public static string QrFoundCount(UiLanguage l, int n) => T(l, $"找到 {n} 台裝置，請點「套用選取裝置」。", $"Found {n} device(s). Click 'Apply Selected'.");
    public static string QrApplied(UiLanguage l, string name, string mac) => T(l, $"已套用 {name} ({mac})，點擊「儲存並套用」即可連線。", $"Applied {name} ({mac}). Click Save & Apply to connect.");
    public static string QrCanceled(UiLanguage l) => T(l, "已取消掃碼流程。", "QR login canceled.");
    public static string QrFailed(UiLanguage l, string err) => T(l, $"取得失敗：{err}", $"Failed: {err}");
    public static string BtnApplyDevice(UiLanguage l) => T(l, "套用選取裝置", "Apply Selected");
    public static string ColName(UiLanguage l) => T(l, "名稱", "Name");
    public static string ColMac(UiLanguage l) => "MAC";
    public static string ColToken(UiLanguage l) => T(l, "Token (24位)", "Token (24-hex)");

    public static string SecBleScan(UiLanguage l) => T(l, "本地藍牙掃描（雙擊帶入 MAC）", "Local BLE Scan (Double-click to fill)");
    public static string BtnBleScan(UiLanguage l) => T(l, "掃描附近充電器 (6 秒)", "Scan Nearby Chargers (6s)");
    public static string BtnBleScanning(UiLanguage l) => T(l, "掃描中 (6 秒)…", "Scanning (6s)…");
    public static string ColMatch(UiLanguage l) => T(l, "匹配", "Match");
    public static string ColBleAddr(UiLanguage l) => T(l, "BLE 位址", "BLE Address");
    public static string BleNoneFound(UiLanguage l) => T(l, "未掃描到 0xFE95 裝置（可能正被米家 App 佔用）", "No 0xFE95 device found (ensure Mi Home is closed)");
    public static string BleScanErrorTitle(UiLanguage l) => T(l, "掃描失敗", "Scan Error");

    public static string SecLookAndLang(UiLanguage l) => T(l, "外觀與語言（即時預覽）", "Appearance & Language (Live Preview)");
    public static string LblLanguage(UiLanguage l) => T(l, "介面語言", "Language");
    public static string LblAppTheme(UiLanguage l) => T(l, "視窗主題", "App Theme");
    public static string LblTaskbarTheme(UiLanguage l) => T(l, "工作列色系", "Taskbar Theme");

    public static string SecTaskbarLayout(UiLanguage l) => T(l, "工作列看板配置", "Taskbar Widget Layout");
    public static string LblDisplayMode(UiLanguage l) => T(l, "顯示模式", "Layout Mode");
    public static string ModeCShort(UiLanguage l) => T(l, "動態展開", "Dynamic");
    public static string ModeBShort(UiLanguage l) => T(l, "固定四口", "4-Port Grid");
    public static string ModeAShort(UiLanguage l) => T(l, "精簡瓦數", "Power Bar");
    public static string LblAnchor(UiLanguage l) => T(l, "停靠位置", "Anchor");
    public static string AnchorTrayLeft(UiLanguage l) => T(l, "系統匣左側", "Left of Tray");
    public static string AnchorTaskbarLeft(UiLanguage l) => T(l, "工作列左側", "Left of Taskbar");
    public static string LblOffsetX(UiLanguage l) => T(l, "水平偏移 (px)", "Offset X (px)");
    public static string LblPollSec(UiLanguage l) => T(l, "輪詢週期 (秒)", "Poll Interval (s)");
    public static string HintDragAndPoll(UiLanguage l) => T(l, "按住 Alt + 拖曳看板可調整位置或移至副螢幕；系統會自動避開開始與程式圖示。", "Alt + Drag widget to reposition or move monitors; automatically avoids Start & app icons.");
    public static string LblTargetMonitor(UiLanguage l) => T(l, "顯示螢幕", "Display");
    public static string LblCrowdedPolicy(UiLanguage l) => T(l, "工作列滿時", "When Crowded");
    public static string CrowdedEvacuateThenHide(UiLanguage l) => T(l, "移至空閒副螢幕，仍滿則隱藏", "Move to free monitor, else hide");
    public static string CrowdedHideOnly(UiLanguage l) => T(l, "自動精簡，仍滿則隱藏至系統匣", "Compact, else hide to tray");
    public static string BtnWinTaskbarSettings(UiLanguage l) => T(l, "Windows 工作列設定", "Win Taskbar Settings");
    public static string MultiMonitorTipAllApps(UiLanguage l) => T(l, "提示：目前 Windows 在所有工作列顯示全部圖示。建議開啟工作列設定改為「僅在開啟視窗的工作列顯示」，副螢幕即可清爽常駐充電看板。", "Tip: Windows is mirroring all app icons on secondary taskbars. Open Taskbar Settings to keep secondary taskbars clean for the monitor widget.");

    public static string SecGeneral(UiLanguage l) => T(l, "一般選項", "General");
    public static string ToggleShowOverlay(UiLanguage l) => T(l, "顯示工作列即時看板", "Show taskbar real-time widget");
    public static string ToggleHideFullscreen(UiLanguage l) => T(l, "全螢幕應用程式時自動隱藏", "Auto-hide during fullscreen apps");
    public static string ToggleConfirmPowerOff(UiLanguage l) => T(l, "高負載（≥ 1W）關閉輸出埠前二次確認", "Confirm before cutting power on active ports (≥ 1W)");
    public static string ToggleCrowdedNotify(UiLanguage l) => T(l, "工作列空間已滿自動避讓時提醒通知", "Notify once when taskbar is full & widget hides");
    public static string ToggleAutoStart(UiLanguage l) => T(l, "Windows 開機自動啟動", "Start automatically with Windows");
    public static string ToggleAutoUpdateCheck(UiLanguage l) => T(l, "啟動時自動檢查 GitHub 新版本", "Check GitHub for updates on startup");

    public static string CrowdedHiddenBalloonTitle(UiLanguage l) => T(l, "工作列空間已滿，看板已自動隱藏", "Taskbar Full — Widget Auto-Hidden");
    public static string CrowdedHiddenBalloonBody(UiLanguage l, bool suggestMultiMonitor) => suggestMultiMonitor
        ? T(l, "已避免遮擋工作列程式圖示，系統匣仍即時顯示瓦數。建議調整多螢幕工作列圖示設定以空出副螢幕空間。", "Hidden to avoid overlapping taskbar icons (live wattage remains in tray). Tip: adjust multi-monitor taskbar settings to free secondary displays.")
        : T(l, "為避免遮擋開始或程式圖示已暫時隱藏看板，系統匣仍顯示即時瓦數；工作列空出空間後將自動恢復。", "Hidden to avoid overlapping Start or app icons (live wattage remains in tray). It will reappear automatically once space opens up.");
    public static string CrowdedEvacuatedBalloonTitle(UiLanguage l) => T(l, "主工作列已滿，已移至副螢幕", "Primary Taskbar Full — Moved to Secondary");
    public static string CrowdedEvacuatedBalloonBody(UiLanguage l) => T(l, "為避免遮擋程式圖示，充電看板已自動暫移至空閒的副螢幕工作列。", "Relocated to an open secondary taskbar to avoid overlapping app icons.");

    public static string BtnApplyCredentials(UiLanguage l) => T(l, "套用憑證並重新連線", "Save & Reconnect");
    public static string AutoSavedBadge(UiLanguage l) => T(l, "✓ 設定已自動儲存", "✓ Auto-saved");
    public static string BtnClose(UiLanguage l) => T(l, "關閉", "Close");

    // Protocols & About Tab
    public static string SecPortProtocols(UiLanguage l) => T(l, "各埠快充協議控制（即時生效）", "Per-Port Fast-Charge Protocols (Instant)");
    public static string ProtoConnectedStatus(UiLanguage l, string fw) => T(l, $"● 已連線 · FW {fw}（點擊按鈕即時切換）", $"● Connected · FW {fw} (click to toggle)");
    public static string ProtoDisconnectedStatus(UiLanguage l) => T(l, "○ 尚未連線至充電器，連線後即可即時切換各口協議", "○ Charger offline — connect via BLE to toggle protocols");
    public static string ProtoPortDescC1C2(UiLanguage l) => T(l, "支援 PD / PPS / UFCS", "Supports PD / PPS / UFCS");
    public static string ProtoPortDescC3A(UiLanguage l) => T(l, "支援 UFCS / SCP", "Supports UFCS / SCP");
    public static string HintProtoRenegotiate(UiLanguage l) => T(l, "切換協議時該輸出埠將短暫重新握手（支援韌體 ≥ 2.1.2_0040）；未定義位元將自動保留。", "Toggling a protocol briefly re-negotiates that port (FW ≥ 2.1.2_0040); unknown firmware bits are preserved.");
    public static string BtnResetCharger(UiLanguage l) => T(l, "恢復充電器預設", "Reset Charger Defaults");
    public static string ConfirmResetTitle(UiLanguage l) => T(l, "確認恢復預設", "Reset Charger Settings");
    public static string ConfirmResetBody(UiLanguage l) => T(l, "確定要將充電器所有協議與螢幕設定恢復為出廠預設值嗎？", "Reset all charger protocol and screen settings to factory defaults?");

    public static string SecAboutUpdate(UiLanguage l) => T(l, "版本資訊與自動更新", "About & Software Updates");
    public static string AboutSoftwareVer(UiLanguage l, string ver) => T(l, $"軟體版本：{ver}", $"App Version: {ver}");
    public static string AboutChargerFw(UiLanguage l, string fw) => T(l, $"充電器韌體：{(string.IsNullOrWhiteSpace(fw) ? "未連線" : fw)}", $"Charger FW: {(string.IsNullOrWhiteSpace(fw) ? "Offline" : fw)}");
    public static string AboutRuntime(UiLanguage l) => T(l, "執行環境：Windows 11 · .NET 10 (x64)", "Runtime: Windows 11 · .NET 10 (x64)");
    public static string BtnCheckUpdate(UiLanguage l) => T(l, "檢查新版本", "Check for Updates");
    public static string BtnCheckingUpdate(UiLanguage l) => T(l, "檢查中…", "Checking…");
    public static string BtnInstallUpdate(UiLanguage l, string tag) => T(l, $"下載並更新至 {tag}", $"Update & Restart ({tag})");
    public static string BtnOpenGitHub(UiLanguage l) => T(l, "GitHub 專案頁", "GitHub Repo");
    public static string BtnOpenConfigDir(UiLanguage l) => T(l, "設定資料夾", "Config Folder");
    public static string UpdateIdleTip(UiLanguage l) => T(l, "點擊「檢查新版本」可從 GitHub Releases 檢查並一鍵更新。", "Check GitHub Releases for the latest version and one-click OTA update.");
    public static string UpdateUpToDate(UiLanguage l, string tag) => T(l, $"目前已是最新版本（{tag}）。", $"You are up to date ({tag}).");
    public static string UpdateAvailableMsg(UiLanguage l, string tag, string sizeMb) => T(l, $"發現新版本 {tag}（{sizeMb} MB）！點擊上方更新按鈕即可自動下載、SHA-256 校驗並重啟。", $"New version {tag} ({sizeMb} MB) available! Click 'Update & Restart' above to download, verify SHA-256, and restart.");
    public static string UpdateDownloading(UiLanguage l, int pct, string mbDone, string mbTotal) => T(l, $"正在下載更新… {pct}%（{mbDone} / {mbTotal} MB）", $"Downloading update… {pct}% ({mbDone} / {mbTotal} MB)");
    public static string UpdateVerifying(UiLanguage l) => T(l, "正在驗證 SHA-256 數位雜湊…", "Verifying SHA-256 checksum…");
    public static string UpdateApplying(UiLanguage l) => T(l, "校驗通過，正在套用更新並重新啟動…", "Verified! Applying update and restarting…");
    public static string UpdateFailed(UiLanguage l, string err) => T(l, $"更新失敗：{err}", $"Update failed: {err}");
    public static string UpdateManualFallback(UiLanguage l, string err) => T(l, $"目前目錄無寫入權限（{err}），已為您開啟瀏覽器下載頁面。", $"Directory not writable ({err}). Opened release page in browser.");
    public static string UpdateBalloonTitle(UiLanguage l, string tag) => T(l, $"發現新版本 {tag}", $"Update Available: {tag}");
    public static string UpdateBalloonBody(UiLanguage l) => T(l, "點擊此通知或開啟設定即可一鍵下載校驗並自動更新。", "Click here or open Settings to download, verify, and restart.");

    public static string BtnSave(UiLanguage l) => T(l, "儲存並套用", "Save & Apply");
    public static string BtnCancel(UiLanguage l) => T(l, "取消", "Cancel");
    public static string InvalidTokenTitle(UiLanguage l) => T(l, "Token 格式錯誤", "Invalid Token");
}
