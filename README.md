<p align="center">
  <img src="docs/icon.png" alt="CUKTECH 10 Ultra Monitor Icon" width="96" height="96" />
</p>

<h1 align="center">CUKTECH 10 Ultra — Windows 11 Taskbar BLE Monitor</h1>

<p align="center">
  輕量級 Windows 11 原生藍牙即時監控與控制工具，專為 <strong>酷态科 10 號超級電能充 Ultra (<code>AD1204U</code> / <code>njcuk.fitting.ad1204</code>)</strong> 打造。<br/>
  A lightweight native Windows 11 BLE taskbar monitor &amp; controller for the <strong>CUKTECH 10 GaN Charger Ultra</strong>.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Platform-Windows%2011%20(x64)-0284C7?style=flat-square" alt="Windows 11" />
  <img src="https://img.shields.io/badge/.NET-10.0%20WinRT%20BLE-512BD4?style=flat-square" alt=".NET 10" />
  <img src="https://img.shields.io/badge/Language-繁體中文%20%7C%20English-10B981?style=flat-square" alt="Bilingual" />
  <img src="https://img.shields.io/badge/License-MIT-64748B?style=flat-square" alt="MIT License" />
</p>

> **免責聲明 / Disclaimer**：本專案為個人開源的第三方非官方工具，與酷态科（CUKTECH）及小米（Xiaomi / Mi Home）無任何官方關聯。通訊協議參考開源專案 [echoyang666/CUKTECH-10-Ultra](https://github.com/echoyang666/CUKTECH-10-Ultra) 並以 C# / .NET 原生 WinRT BLE 重新實作，僅供使用者對合法擁有的硬體進行本地離線監控與控制，請自行評估執行斷電或設定變更之風險。

---

## 介面預覽 / Preview

### 1. Windows 11 工作列即時看板（模式 C 動態展開）
原生內嵌於 Windows 11 工作列（`WS_CHILD | WS_EX_LAYERED`），採用系統原生 `UxTheme` ClearType 字體渲染；僅展開正在輸出中的 Port，新口啟動時以 `EaseOutCubic` 向左平滑展開，並依功率區間自動切換語意配色（`<12W` 青藍、`12–40W` 翡翠綠、`40–80W` 琥珀橘、`≥80W` 珊瑚紅）。

![Windows 11 Taskbar Overlay Preview](docs/taskbar_preview.png)

### 2. Win11 風格詳細儀表板與控制面板（深/淺色 · 繁體中文 / English）
點擊工作列看板或系統匣圖示即可彈出圓角儀表板，即時顯示總功率波形、四口電參（W / V / A / 快充協議），並直接操作單口開關、**各埠快充協議快捷開關（`⚡`）**、定時關閉、功率分配模式與螢幕設定。

![Flyout Dashboard Dark & Light Preview](docs/flyout_preview.png)

### 3. 設定、分口協議矩陣與一鍵更新（內建小米掃碼取 Token · App OTA）
免裝額外工具，直接在設定視窗內完成小米帳號 QR Code 一次性拉取 MAC 與 24 位 Token（儲存後 **100% 本地離線直連**）、外觀主題與工作列排版即時預覽、**C1/C2/C3/USB-A 分口快充協議即時控制**，以及 **GitHub Release 檢查更新與 SHA-256 校驗一鍵自動更新（App OTA）**。

![Settings Window Preview](docs/settings_preview.png)

---

## 核心特色 / Key Features

| 類別 | 說明 |
| :--- | :--- |
| **100% 本地離線 BLE** | 原生 Windows WinRT BLE，實作 MiBLE `0xFE95` 分包、Standard Auth（`HKDF-SHA256` + `HMAC-SHA256` + `AES-128-CCM`）與 MIoT-BLE Spec v2，無需背景開啟米家 App。 |
| **極致輕量** | 原生 .NET 桌面程式，零第三方加密與 UI 套件依賴；背景常駐私有記憶體僅約 **16–22 MB**，閒置時零重繪、幾乎不佔 CPU。 |
| **Win11 工作列原生融合** | 以 `Shell_TrayWnd` / `Shell_SecondaryTrayWnd` 子視窗內嵌，**點選「開始」不會消失**、**展開右下角 `^` 圖示清單不閃爍**、全螢幕遊戲/影片自然隱藏；支援 **Alt + 左鍵拖曳** 微調位置並**跨螢幕拖曳至副螢幕工作列**（自動適配 DPI 並記憶螢幕）。 |
| **高辨識系統匣功率圖示** | 滿版圓角方形系統匣功率徽章，依輸出瓦數自動切換高對比語意底色，並針對 Windows 100%–200% DPI 縮放以 1:1 像素置中繪製大字體瓦數。 |
| **3 種工作列顯示模式** | **動態展開**（預設，空間不足自動轉 2×2 緊湊格，停充保留 2.5 秒防抖）／**固定四口**／**精簡瓦數**。 |
| **完整雙向控制** | 支援 C1/C2/C3/USB-A 單口獨立開關、單口定時關閉（30–240 分鐘）、**各埠獨立快充協議開關（C1/C2：`PD/PPS/UFCS`，C3/A：`UFCS/SCP`，採位元保留寫入）**、4 種功率分配模式（AI智能 / 數碼生態 / 極速單充 / 均衡輸出）、USB-A 小電流、螢幕設定與恢復充電器預設。 |
| **版本資訊與一鍵 OTA** | 設定頁即時呈現軟體版號與充電器韌體版號；支援啟動靜默檢查或手動向 GitHub Releases 檢查更新，透過 **原生 SHA-256 校驗 + Windows 執行中無縫替換重啟** 一鍵升級（免外部腳本）。 |
| **全局中英切換與主題** | 支援 **繁體中文 / English** 一鍵切換；視窗與工作列皆可獨立設定 **跟隨系統 / 深色 / 淺色** 主題。 |
| **高可用連線管理** | 斷線指數退避自動重連、Windows 休眠喚醒自動重連、`explorer.exe` 重啟自動重新掛載工作列。 |

---

## 通訊與系統架構 / Architecture

```mermaid
flowchart TB
    subgraph Device["CUKTECH 10 Ultra (AD1204U / BLE 0xFE95)"]
        GATT["GATT Characteristics\n0004 (FW) · 0010/0019 (Auth) · 001A/001B (Spec v2)"]
    end

    subgraph Core["Cuktech.Core (.NET 10, Zero External Deps)"]
        Parcel["Layer 1: MiBLE Parcel\n20B Framing & ACK State Machine"]
        Crypto["Layer 2: Standard Auth\nHKDF-SHA256 + HMAC-SHA256 + AES-128-CCM"]
        Spec["Layer 3: MIoT-BLE Spec v2\nBinary TLV Encoder / Decoder"]
        Model["Layer 4: Charger Models\n4-Port Bitfields, Protocols & Controls"]
        Cloud["XiaomiCloudQrClient\nOne-Time QR Login (RC4 + SHA1)"]
        UpdMeta["ReleaseMetadataParser\nSemVer & GitHub SHA-256 Digest"]
    end

    subgraph App["Cuktech.App (Windows 11 Native WinForms + WinRT)"]
        BLE["WinRtBleTransport\nBluetoothLEAdvertisementWatcher & GATT"]
        Mgr["ChargerConnectionManager\nAuto-Reconnect, Wake Resume, 60s History"]
        Ota["AppUpdateService\nGitHub Release Check & In-Place App OTA"]
        Overlay["TaskbarOverlayForm\nShell_TrayWnd / SecondaryTray + ClearType"]
        Flyout["FlyoutDashboardForm\nSparkline, Port Controls & Protocol Menu"]
        Settings["SettingsForm\nQR Token, Appearance, Protocols & About"]
    end

    GATT <--> BLE
    BLE <--> Parcel <--> Crypto <--> Spec <--> Model
    Model <--> Mgr
    Mgr --> Overlay
    Mgr --> Flyout
    Mgr <--> Settings
    Cloud --> Settings
    UpdMeta --> Ota --> Settings
```

---

## 快速開始 / Quick Start

### 系統需求
- **Windows 11（64-bit）** 搭配內建藍牙（BLE）
- [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0)

### 首次配對（一次設定，永久離線）
1. 下載 Releases 中的 `Cuktech10UltraMonitor.exe` 並雙擊執行（若本機尚無設定檔，首次會自動開啟設定視窗）。
2. 在 **「藍牙配對與 Token」** 分頁中：
   - **方法 A（推薦）**：選擇帳號區域（通常為 `cn`）→ 點擊 **「取得登入 QR Code」** → 使用手機米家 App 掃碼確認 → 選取您的 `CUKTECH 10 Ultra` 並點擊 **「套用選取裝置」**。
   - **方法 B（已有 Token）**：直接手動填入裝置 `MAC` 與 **24 位十六進位 StandardAuth Token**（本程式與原專案 `~/.cuktech-ultra/config.json` 格式完全相容）。
3. 點擊右下角 **「儲存並套用」**，即可開始即時監控與控制。

### 操作小技巧
- **左鍵點擊工作列看板 / 系統匣圖示**：展開或收合詳細儀表板。
- **右鍵點擊工作列看板 / 系統匣圖示**：快速切換顯示模式、主題、中英文或立即重連。
- **按住 `Alt` + 左鍵拖曳工作列看板**：自由調整在工作列上的水平位置，或直接跨螢幕拖曳至第 2 / 第 3 副螢幕工作列（拔除副螢幕時自動退回主螢幕）。
- **點擊儀表板各埠 `⚡` 按鈕**：快速開關該埠支援的快充協議（`PD` / `PPS` / `UFCS` / `SCP`）；設定視窗「協議與關於」分頁亦提供完整四口協議矩陣與一鍵檢查/套用新版軟體更新。
- **釘選按鈕（`📌`）**：讓詳細儀表板固定顯示在桌面上，不會因點擊外部而自動收起。

---

## 從原始碼建置 / Build from Source

需求：[.NET 10 / 11 SDK](https://dotnet.microsoft.com/download)

```powershell
# 執行加密與協議單元測試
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

## 專案結構 / Project Structure

```text
.
├── CuktechTaskbar.slnx
├── LICENSE
├── README.md
├── docs/                                # README 預覽截圖與圖示
├── src/
│   ├── Cuktech.Core/                    # 純 .NET 10 協議與設備核心（零外部依賴）
│   │   ├── Client/                      # IBleTransport, CuktechUltraClient
│   │   ├── Cloud/                       # XiaomiCloudQrClient（一次性掃碼取 Token）
│   │   ├── Config/                      # ~/.cuktech-ultra/config.json 讀寫
│   │   ├── Device/                      # 屬性表、位域編解碼、分口協議 RMW、MiBeacon 解析
│   │   ├── Protocol/                    # MiBleCrypto, ParcelChannel, SpecV2
│   │   └── Updates/                     # ReleaseMetadataParser（SemVer / SHA-256 解析）
│   └── Cuktech.App/                     # Windows 11 原生 BLE 與 Fluent UI
│       ├── Assets/app.ico               # 多解析度充電主題應用程式圖示
│       ├── Ble/WinRtBleTransport.cs     # Windows WinRT BLE 掃描與 GATT 實作
│       ├── Services/                    # ChargerConnectionManager, AppUpdateService (OTA)
│       └── UI/                          # TaskbarOverlayForm, FlyoutDashboardForm,
│                                        # SettingsForm, CrispLayeredCanvas, FluentControls,
│                                        # UiTheme, AppStrings, TaskbarHelper
└── tests/
    └── Cuktech.Core.Tests/              # 加密、分包、Spec v2 與端到端模擬測試
```

---

## 常見問題 / FAQ

1. **掃描不到充電器或一直顯示重連中？**
   - CUKTECH 10 Ultra 同一時間**僅允許單一藍牙連線**。若手機米家 App 正在開啟充電器頁面，或家中連有小愛音箱／小米藍牙 Mesh 中樞，充電器會停止廣播。
   - **解法**：關閉手機米家 App；若仍未廣播，將充電器**拔掉斷電 3 秒再插回**即可立刻恢復廣播。
2. **StandardAuth 驗證失敗？**
   - 請確認填入的是 **24 位十六進位 `Token`（12 bytes）**，而非 32 位的 `BeaconKey`。
   - 若充電器曾在米家 App 中刪除並重新綁定，Token 會變更，重新執行一次 QR 掃碼取得即可。
3. **本機憑證儲存在哪裡？會上傳到哪嗎？**
   - 憑證僅存於本機 `%USERPROFILE%\.cuktech-ultra\config.json`，不會儲存在專案目錄內；QR 登入僅一次性向小米官方 API 查詢 Token，程式不儲存帳號密碼與 Cookie。

---

## 致謝與授權 / Credits & License

- 協議逆向與規範參考：[echoyang666/CUKTECH-10-Ultra](https://github.com/echoyang666/CUKTECH-10-Ultra)
- 本專案採用 [MIT License](LICENSE) 釋出。
