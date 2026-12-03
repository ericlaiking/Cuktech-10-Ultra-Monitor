# CUKTECH 10 Ultra Windows 工作列即時監控看板

輕量級 Windows 11 原生 BLE 監控與控制工具，專為 **酷态科 10 號超級電能充 Ultra (`AD1204U` / `njcuk.fitting.ad1204`)** 設計，參考 [echoyang666/CUKTECH-10-Ultra](https://github.com/echoyang666/CUKTECH-10-Ultra) 協議實作。

## 功能特色

- **原生 WinRT BLE + 100% 本地離線直連**：完整實作 MiBLE `0xFE95` 分包、Standard Auth (`HKDF-SHA256 + HMAC-SHA256 + AES-128-CCM`) 與 MIoT-BLE Spec v2，不依賴米家 App。
- **內建一次性小米掃碼取 Token**：設定視窗直接內建小米 QR Code 登入與本地藍牙掃描，自動拉取 MAC 與 24 位 StandardAuth Token，並與 `~/.cuktech-ultra/config.json` 格式相容。
- **Windows 11 工作列即時看板（模式 C 動態展開）**：
  - 採用 Per-Pixel Alpha 透明分層視窗，原生融合 Win11 深/淺色與磨砂工作列、零閃爍、不搶焦點、全螢幕自動隱藏。
  - **動態展開防抖設計**：右邊界（系統匣左側）固定，新口開始輸出時向左平滑展開，停充保留 2.5 秒防抖緩衝；3–4 口同時輸出且工作列空間緊湊時，自動切換為 2×2 緊湊格避免撞到工作列圖示。
  - 內建 4 顆微型 Port 狀態燈（閒置灰 / 輸出彩 / 手動斷電紅）與 `C3+A 共享 5V` 標記。
  - 支援 **Alt + 滑鼠左鍵拖曳** 微調水平位置，亦可於右鍵選單切換模式 A/B/C。
- **點擊展開 Win11 風格詳細面板（Flyout）與完整控制**：
  - 總功率 + 60 秒即時功率波形曲線
  - C1 / C2 / C3 / USB-A 四口即時 **W / V / A** 與快充協議（PD / PPS / UFCS / SCP 等）
  - 單口獨立開關、單口定時關閉（30~240 分鐘）、功率分配模式切換、USB-A 小電流模式、螢幕熄屏/空閒熄屏/方向鎖定控制。

## 快速使用

1. **直接執行單檔 `.exe`**：
   - 實機模式：雙擊 `dist\Cuktech10UltraMonitor.exe`（首次啟動會自動開啟設定視窗，點「產生小米登入 QR Code」掃碼取得 Token，或手動填入 MAC 與 24 位 Token）。
   - 模擬預覽模式（免連實機即可看模式 C 0→1→2→3→4 口動態變化）：
     ```powershell
     .\dist\Cuktech10UltraMonitor.exe --mock
     ```
2. **從原始碼建置與測試**：
   ```powershell
   dotnet test CuktechTaskbar.slnx -c Release
   dotnet publish src/Cuktech.App/Cuktech.App.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o dist
   ```

## 常見提醒

- 充電器同一時間只允許**單一 BLE 連線**；若掃描不到或連不上，請先關閉手機米家 App（或確認未被小米中樞閘道佔用），必要時將充電器斷電 3 秒再插上即可恢復廣播。
- 認證需要 **24 位十六進位 Token（12 bytes）**，非 32 位 BeaconKey。
