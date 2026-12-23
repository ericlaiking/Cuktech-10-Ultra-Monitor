<p align="center">
  <strong>繁體中文</strong> · <a href="README.en.md">English</a>
</p>

<p align="center">
  <img src="docs/icon.png" alt="CUKTECH 10 Ultra Monitor Icon" width="96" height="96" />
</p>

<h1 align="center">CUKTECH 10 Ultra — Windows 11 工作列藍牙監控工具</h1>

<p align="center">
  輕量級 Windows 11 原生藍牙即時監控與控制工具，專為 <strong>酷态科 10 號超級電能充 Ultra（<code>AD1204U</code> / <code>njcuk.fitting.ad1204</code>）</strong> 打造。
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Version-v1.3.0-0284C7?style=flat-square" alt="Version v1.3.0" />
  <img src="https://img.shields.io/badge/Platform-Windows%2011%20(x64)-0284C7?style=flat-square" alt="Windows 11" />
  <img src="https://img.shields.io/badge/.NET-10.0%20WinRT%20BLE-512BD4?style=flat-square" alt=".NET 10" />
  <img src="https://img.shields.io/badge/Language-繁體中文%20%7C%20English-10B981?style=flat-square" alt="Bilingual" />
  <img src="https://img.shields.io/badge/License-MIT-64748B?style=flat-square" alt="MIT License" />
</p>

> **免責聲明**：本專案為個人開源的第三方非官方工具，與酷态科（CUKTECH）及小米（Xiaomi / Mi Home）無任何官方關聯。通訊協議參考開源專案 [echoyang666/CUKTECH-10-Ultra](https://github.com/echoyang666/CUKTECH-10-Ultra) 並以 C# / .NET 原生 WinRT BLE 重新實作，僅供使用者對合法擁有的硬體進行本地離線監控與控制，請自行評估執行斷電或設定變更之風險。

---

## 介面預覽

### 1. Windows 11 工作列即時看板（零重疊智慧空間引擎 + 微功率負載條）
原生內嵌於 Windows 11 主／副螢幕工作列（`Shell_TrayWnd` / `Shell_SecondaryTrayWnd`），採用系統原生 `UxTheme` ClearType 字體與自適應微功率底條。內建原生 UIA 碰撞偵測，**絕不遮擋「開始」鍵、搜尋列或任何程式圖示**；視窗變多時自動逐級壓縮（最窄約 `84px` 極簡膠囊），空間全滿時自動暫移至空閒副螢幕或優雅隱藏至系統匣，空出空間後自動恢復。

![Windows 11 Taskbar Overlay Preview](docs/taskbar_preview.png)

### 2. Win11 風格詳細儀表板與安全控制（深/淺色 · 繁體中文 / English）
點擊工作列看板或系統匣圖示以滑順淡入動效展開儀表板，提供 `120W` 總功率負載進度條、**滑鼠懸停游標即時讀值波形圖**、全套抗鋸齒向量圖示、各埠獨立開關（**高負載 `≥ 1W` 斷電內嵌 4 秒防誤觸確認**）、各埠 **`⚡` 快充協議快捷選單**、定時關閉、功率分配模式與深/淺色一致的 Fluent 右鍵／下拉選單。

![Flyout Dashboard Dark & Light Preview](docs/flyout_preview.png)

### 3. 設定、分口協議矩陣與一鍵 App OTA
外觀、工作列與一般偏好設定**點選即生效並自動儲存**；內建小米帳號掃碼一次性拉取 MAC 與 24 位 Token（儲存後 **100% 本地離線直連**）、多螢幕與工作列避讓策略管理（附一鍵開啟 Windows 工作列設定）、**C1/C2/C3/USB-A 分口快充協議即時矩陣**，以及 **GitHub Release 檢查更新 + SHA-256 校驗一鍵無縫重啟更新（App OTA）**。

![Settings Window Preview](docs/settings_preview.png)

---

## 核心特色

| 類別 | 說明 |
| :--- | :--- |
| **100% 本地離線 BLE** | 原生 Windows WinRT BLE，實作 MiBLE `0xFE95` 分包、Standard Auth（`HKDF-SHA256` + `HMAC-SHA256` + `AES-128-CCM`）與 MIoT-BLE Spec v2，無需背景開啟米家 App。 |
| **極致輕量** | 原生 .NET 桌面程式，零第三方加密與 UI 套件依賴；背景常駐私有記憶體約 **18–24 MB**，閒置時零重繪、幾乎不佔 CPU。 |
| **工作列零重疊智慧引擎** | 透過背景批次 UIA 掃描精確避開「開始」與所有程式圖示（同時支援靠左／置中工作列）；支援 **4 階段漸進退讓**：完整顯示 → 自動壓縮（最窄 `84px`）→ 多螢幕自動移至空閒副螢幕 → 優雅隱藏至系統匣並發送單次通知，空出後自動恢復。 |
| **跨螢幕操作與高辨識系統匣** | 支援 **Alt + 左鍵拖曳** 跨螢幕切換並貼齊安全空白區，亦可於右鍵選單／設定頁一鍵切換螢幕；系統匣採用滿版圓角方形 1:1 像素置中瓦數圖示（支援 100%–200% 高 DPI）。 |
| **完整雙向控制與防誤觸** | 支援 C1/C2/C3/USB-A 單口開關（**輸出 `≥ 1W` 內嵌二次確認防誤斷電**）、定時關閉（30–240 分鐘）、**各埠獨立快充協議開關（C1/C2：`PD/PPS/UFCS`，C3/A：`UFCS/SCP`，採位元保留寫入）**、4 種功率分配模式、USB-A 小電流與螢幕設定。 |
| **現代 Fluent 互動體驗** | 全套抗鋸齒向量圖示、`120W` 總負載條、互動式波形游標讀值、全域深/淺色 Fluent 選單與深色表格標頭、設定即時自動儲存。 |
| **版本資訊與一鍵 App OTA** | 設定頁呈現軟體與充電器韌體版本；支援啟動靜默檢查或手動向 GitHub Releases 檢查更新，透過 **原生 SHA-256 校驗 + Windows 執行中無縫替換重啟** 一鍵升級（免外部腳本）。 |
| **全局中英切換與高可用重連** | 繁體中文 / English 一鍵切換；支援斷線指數退避重連、休眠喚醒重連與 `explorer.exe` 重啟自動掛載。 |

---

## 通訊與系統架構

```mermaid
flowchart TB
    subgraph Device["CUKTECH 10 Ultra (AD1204U / BLE 0xFE95)"]
        GATT["GATT Characteristics\n0004 (FW) · 0010/0019 (Auth) · 001A/001B (Spec v2)"]
    end

    subgraph Core["Cuktech.Core (.NET 10, Zero External Deps)"]
        Parcel["Layer 1: MiBLE Parcel\n20B Framing & ACK State Machine"]
        Crypto["Layer 2: Standard Auth\nHKDF-SHA256 + HMAC-SHA256 + AES-128-CCM"]
        Spec["Layer 3: MIoT-BLE Spec v2\nBinary TLV Encoder / Decoder"]
        Model["Layer 4: Charger Models\n4-Port Bitfields, RMW Protocols & Controls"]
        Solver["TaskbarIntervalSolver\nZero-Overlap Free Slots & 4-Tier Degradation"]
        Cloud["XiaomiCloudQrClient\nOne-Time QR Login (RC4 + SHA1)"]
        UpdMeta["ReleaseMetadataParser\nSemVer & GitHub SHA-256 Digest"]
    end

    subgraph App["Cuktech.App (Windows 11 Native WinForms + WinRT)"]
        BLE["WinRtBleTransport\nBluetoothLEAdvertisementWatcher & GATT"]
        Mgr["ChargerConnectionManager\nAuto-Reconnect, Wake Resume, 60s History"]
        Ota["AppUpdateService\nGitHub Release Check & In-Place App OTA"]
        UIA["TaskbarUiaScanner\nBatched UIA Taskbar Occupancy Scanner"]
        Overlay["TaskbarOverlayForm\nShell_TrayWnd / SecondaryTray + ClearType"]
        Flyout["FlyoutDashboardForm\nVector Icons, 120W Bar, Interactive Sparkline & Safe Controls"]
        Settings["SettingsForm\nQR Token, Auto-Save Preferences, Protocols & About"]
    end

    GATT <--> BLE
    BLE <--> Parcel <--> Crypto <--> Spec <--> Model
    Model <--> Mgr
    UIA --> Solver --> Overlay
    Mgr --> Overlay
    Mgr --> Flyout
    Mgr <--> Settings
    Cloud --> Settings
    UpdMeta --> Ota --> Settings
```

---

## 快速開始

### 系統需求
- **Windows 11（64-bit）** 搭配內建藍牙（BLE）
- [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0)

### 首次配對（一次設定，永久離線）
1. 下載 [Releases](https://github.com/ericlaiking/Cuktech-10-Ultra-Monitor/releases) 中的 `Cuktech10UltraMonitor.exe` 並雙擊執行（若本機尚無設定檔，首次會自動開啟設定視窗）。
2. 在 **「藍牙配對與 Token」** 分頁中：
   - **方法 A（推薦）**：選擇帳號區域（通常為 `cn`）→ 點擊 **「取得登入 QR Code」** → 使用手機米家 App 掃碼確認 → 選取 `CUKTECH 10 Ultra` 並點擊 **「套用選取裝置」**。
   - **方法 B（已有 Token）**：直接手動填入裝置 `MAC` 與 **24 位十六進位 StandardAuth Token**（與原專案 `~/.cuktech-ultra/config.json` 格式完全相容）。
3. 點擊 **「套用憑證並重新連線」**，即可開始即時監控與控制。

### 操作小技巧
- **左鍵點擊工作列看板 / 系統匣圖示**：展開或收合詳細儀表板（附防反彈保護）。
- **右鍵點擊工作列看板 / 系統匣圖示**：快速切換顯示螢幕、顯示模式、主題、中英文或立即重連。
- **按住 `Alt` + 左鍵拖曳工作列看板**：自由調整水平位置或跨螢幕移動，自動避開開始鍵與程式圖示。
- **多螢幕清爽建議**：若希望主螢幕專放程式圖示、副螢幕專放充電看板，可於設定頁點擊 **「Windows 工作列設定」**，將多螢幕工作列圖示改為「僅在開啟視窗的工作列顯示」。
- **點擊儀表板各埠 `⚡` 按鈕**：快速開關該埠支援的快充協議（`PD` / `PPS` / `UFCS` / `SCP`）；高負載輸出中關閉供電時會於卡片內顯示 4 秒確認條防誤觸。
- **滑鼠移至功率波形圖**：即時檢視任意歷史時間點的輸出瓦數。

---

## 從原始碼建置

需求：[.NET 10 / 11 SDK](https://dotnet.microsoft.com/download)

```powershell
# 執行加密、協議與工作列碰撞演算法單元測試
dotnet test CuktechTaskbar.slnx -c Release

# 建置 Release 單檔執行檔（輸出至 dist\Cuktech10UltraMonitor.exe）
dotnet publish src/Cuktech.App/Cuktech.App.csproj -c Release -r win-x64 `
  --self-contained false `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false `
  -o dist
```

---

## 專案結構

```text
.
├── CuktechTaskbar.slnx
├── LICENSE
├── README.md                            # 繁體中文說明文件
├── README.en.md                         # English Documentation
├── docs/                                # README 預覽截圖與圖示
├── src/
│   ├── Cuktech.Core/                    # 純 .NET 10 核心（零外部依賴）
│   │   ├── Client/                      # IBleTransport, CuktechUltraClient
│   │   ├── Cloud/                       # XiaomiCloudQrClient（一次性掃碼取 Token）
│   │   ├── Config/                      # ~/.cuktech-ultra/config.json 讀寫
│   │   ├── Device/                      # 屬性表、位域編解碼、分口協議 RMW、MiBeacon 解析
│   │   ├── Layout/                      # TaskbarIntervalSolver（零重疊空間與四階退讓演算法）
│   │   ├── Protocol/                    # MiBleCrypto, ParcelChannel, SpecV2
│   │   └── Updates/                     # ReleaseMetadataParser（SemVer / SHA-256 解析）
│   └── Cuktech.App/                     # Windows 11 原生 BLE 與 Fluent UI
│       ├── Assets/app.ico               # 多解析度充電主題應用程式圖示
│       ├── Ble/WinRtBleTransport.cs     # Windows WinRT BLE 掃描與 GATT 實作
│       ├── Services/                    # ChargerConnectionManager, AppUpdateService (OTA)
│       └── UI/                          # TaskbarOverlayForm, TaskbarUiaScanner,
│                                        # FlyoutDashboardForm, SettingsForm,
│                                        # CrispLayeredCanvas, FluentControls,
│                                        # FluentMenuRenderer, UiTheme, AppStrings, TaskbarHelper
└── tests/
    └── Cuktech.Core.Tests/              # 加密、分包、Spec v2、OTA 與零重疊排版測試
```

---

## 常見問題

1. **掃描不到充電器或一直顯示重連中？**
   - CUKTECH 10 Ultra 同一時間**僅允許單一藍牙連線**。若手機米家 App 正在開啟充電器頁面，或家中連有小愛音箱／小米藍牙 Mesh 中樞，充電器會停止廣播。
   - **解法**：關閉手機米家 App；若仍未廣播，將充電器**拔掉斷電 3 秒再插回**即可立刻恢復廣播。
2. **StandardAuth 驗證失敗？**
   - 請確認填入的是 **24 位十六進位 `Token`（12 bytes）**，而非 32 位的 `BeaconKey`。
   - 若充電器曾在米家 App 中刪除並重新綁定，Token 會變更，重新執行一次 QR 掃碼取得即可。
3. **本機憑證儲存在哪裡？會上傳到任何地方嗎？**
   - 憑證僅存於本機 `%USERPROFILE%\.cuktech-ultra\config.json`，不會儲存在專案目錄內；QR 登入僅一次性向小米官方 API 查詢 Token，程式不儲存帳號密碼與 Cookie。

---

## 致謝與授權

- 協議逆向與規範參考：[echoyang666/CUKTECH-10-Ultra](https://github.com/echoyang666/CUKTECH-10-Ultra)
- 本專案採用 [MIT License](LICENSE) 釋出。
