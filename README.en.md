<p align="center">
  <a href="README.md">繁體中文</a> · <strong>English</strong>
</p>

<p align="center">
  <img src="docs/icon.png" alt="CUKTECH 10 Ultra Monitor Icon" width="96" height="96" />
</p>

<h1 align="center">CUKTECH 10 Ultra — Windows 11 Taskbar BLE Monitor</h1>

<p align="center">
  A lightweight native Windows 11 BLE taskbar monitor &amp; controller built specifically for the <strong>CUKTECH 10 GaN Charger Ultra (<code>AD1204U</code> / <code>njcuk.fitting.ad1204</code>)</strong>.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Version-v1.3.0-0284C7?style=flat-square" alt="Version v1.3.0" />
  <img src="https://img.shields.io/badge/Platform-Windows%2011%20(x64)-0284C7?style=flat-square" alt="Windows 11" />
  <img src="https://img.shields.io/badge/.NET-10.0%20WinRT%20BLE-512BD4?style=flat-square" alt=".NET 10" />
  <img src="https://img.shields.io/badge/Language-繁體中文%20%7C%20English-10B981?style=flat-square" alt="Bilingual" />
  <img src="https://img.shields.io/badge/License-MIT-64748B?style=flat-square" alt="MIT License" />
</p>

> **Disclaimer**: This is an independent, unofficial open-source project not affiliated with CUKTECH or Xiaomi / Mi Home. The BLE protocol is re-implemented in native C# / .NET WinRT BLE based on the community reference [echoyang666/CUKTECH-10-Ultra](https://github.com/echoyang666/CUKTECH-10-Ultra). Use strictly with hardware you own and evaluate any power-cut or setting changes at your own discretion.

---

## Preview

### 1. Windows 11 Taskbar Widget (Zero-Overlap Collision Engine + Micro Load Bars)
Natively embedded inside the Windows 11 primary or secondary taskbar (`Shell_TrayWnd` / `Shell_SecondaryTrayWnd`) using Windows `UxTheme` ClearType typography and per-port micro load bars. Powered by a background UI Automation scanner that **guarantees zero overlap with the Start button, Search, or any app icons** — smoothly compacting down to an `~84px` ultra-compact pill when the taskbar fills up, auto-relocating to an open secondary monitor, or gracefully hiding into the system tray and auto-restoring once space clears.

![Windows 11 Taskbar Overlay Preview](docs/taskbar_preview.png)

### 2. Fluent Dashboard & Safe Controls (Dark & Light · Traditional Chinese / English)
Click the taskbar widget or system tray icon for a smooth fade-in Win11 Fluent dashboard featuring a `120W` capacity gauge bar, **interactive hover-scrubbing power sparkline**, crisp GDI+ vector icons, per-port power toggles (**with inline 4-second confirmation before cutting power on active ≥ 1W ports**), per-port **`⚡` fast-charge protocol quick menus**, auto-off timers, power allocation modes, and theme-matched Dark/Light Fluent context menus.

![Flyout Dashboard Dark & Light Preview](docs/flyout_preview.png)

### 3. Settings, Per-Port Protocol Matrix & One-Click App OTA
Appearance, taskbar, and general preferences **take effect immediately and auto-save**; includes one-time Xiaomi QR login to retrieve MAC & 24-hex Token (then runs **100% offline over local BLE**), multi-monitor & crowded-taskbar controls (with a direct shortcut to Windows Taskbar Settings), a live **C1/C2/C3/USB-A fast-charge protocol matrix**, and **GitHub Release update checks with SHA-256 verified one-click App OTA**.

![Settings Window Preview](docs/settings_preview.png)

---

## Key Features

| Category | Details |
| :--- | :--- |
| **100% Offline Local BLE** | Native Windows WinRT BLE implementing MiBLE `0xFE95` parcel framing, Standard Auth (`HKDF-SHA256` + `HMAC-SHA256` + `AES-128-CCM`), and MIoT-BLE Spec v2 — no Mi Home app required. |
| **Ultra-Lightweight** | Native .NET 10 desktop app with zero third-party crypto or UI packages; ~**18–24 MB** private memory footprint and zero idle redraws. |
| **Zero-Overlap Taskbar Engine** | Batched off-UI-thread UIA scanner detects Start, Search, Widgets, all app icons, and System Tray (supports both Left-aligned and Centered taskbars). Progressive **4-tier degradation**: Full Strip → Auto-Compact (down to `~84px`) → Auto-Evacuate to free secondary monitor → Auto-Hide to System Tray with a single non-intrusive notice, auto-restoring when space opens up. |
| **Multi-Monitor & High-DPI Tray Icon** | Hold **Alt + Left-Drag** to move across monitors with automatic safe-zone snapping, or pick displays via right-click menu / Settings. Full-bleed rounded-square system tray power badge renders pixel-centered digits across 100%–200% Windows DPI. |
| **Full Bidirectional Controls & Safety** | Per-port power toggles (**inline confirmation for ≥ 1W active loads**), per-port auto-off timers (30–240 min), **per-port fast-charge protocol toggles (C1/C2: `PD/PPS/UFCS`, C3/A: `UFCS/SCP` using safe Read-Modify-Write)**, 4 power allocation modes, USB-A trickle mode, and screen controls. |
| **Modern Fluent UX** | Razor-sharp custom vector icons, `120W` capacity load bar, interactive hover-scrubbing sparkline, unified Dark/Light Fluent context menus & dark owner-drawn tables, and instant auto-saving preferences. |
| **Version Info & One-Click App OTA** | Displays live app & charger firmware versions; silent startup or manual GitHub Releases check with **SHA-256 digest verification + script-free Windows in-place rename & seamless restart**. |
| **Global Bilingual & Resilient BLE** | Instant Traditional Chinese / English switching, exponential-backoff reconnect, sleep/wake recovery, and automatic re-attachment after `explorer.exe` restarts. |

---

## Architecture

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

## Quick Start

### Requirements
- **Windows 11 (64-bit)** with Bluetooth LE
- [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0)

### First-Time Setup (One-Time Pairing, 100% Offline Afterwards)
1. Download `Cuktech10UltraMonitor.exe` from [Releases](https://github.com/ericlaiking/Cuktech-10-Ultra-Monitor/releases) and launch it (Settings opens automatically if no local credentials exist).
2. In the **BLE & Token** tab:
   - **Option A (Recommended)**: Choose your Xiaomi cloud region (usually `cn`) → click **Generate QR Code** → scan & approve in the Mi Home mobile app → select your `CUKTECH 10 Ultra` and click **Apply Selected**.
   - **Option B (Existing Token)**: Enter your device `MAC` and **24-character hex StandardAuth Token** directly (fully compatible with `~/.cuktech-ultra/config.json`).
3. Click **Save & Reconnect** to begin live monitoring and control.

### Usage Tips
- **Left-click taskbar widget / system tray icon**: Toggle the Flyout dashboard cleanly (with anti-bounce protection).
- **Right-click taskbar widget / system tray icon**: Quickly switch display monitor, layout mode, theme, language, or reconnect.
- **Hold `Alt` + Left-Drag on taskbar widget**: Reposition horizontally or drag onto a 2nd/3rd monitor's taskbar; automatically snaps away from Start & app icons.
- **Multi-Monitor Pro Tip**: For a dedicated clean secondary taskbar for your charger monitor, click **Win Taskbar Settings** in Settings and set *"Show my taskbar apps on"* to *"Main taskbar and taskbar where window is open"*.
- **Click `⚡` on any port card**: Instantly toggle supported fast-charge protocols (`PD` / `PPS` / `UFCS` / `SCP`); active ports (`≥ 1W`) show a 4-second inline confirmation bar before cutting power.
- **Hover over the power sparkline**: Scrub back in time to inspect historical wattage readouts.

---

## Build from Source

Requires [.NET 10 / 11 SDK](https://dotnet.microsoft.com/download):

```powershell
# Run crypto, protocol, OTA, and taskbar collision unit tests
dotnet test CuktechTaskbar.slnx -c Release

# Publish Release single-file EXE (outputs to dist\Cuktech10UltraMonitor.exe)
dotnet publish src/Cuktech.App/Cuktech.App.csproj -c Release -r win-x64 `
  --self-contained false `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false `
  -o dist
```

---

## Project Structure

```text
.
├── CuktechTaskbar.slnx
├── LICENSE
├── README.md                            # Traditional Chinese Documentation
├── README.en.md                         # English Documentation
├── docs/                                # README screenshots and app icon
├── src/
│   ├── Cuktech.Core/                    # Pure .NET 10 core (zero external deps)
│   │   ├── Client/                      # IBleTransport, CuktechUltraClient
│   │   ├── Cloud/                       # XiaomiCloudQrClient (one-time QR login)
│   │   ├── Config/                      # ~/.cuktech-ultra/config.json storage
│   │   ├── Device/                      # Properties, bitfields, RMW protocols, MiBeacon
│   │   ├── Layout/                      # TaskbarIntervalSolver (zero-overlap 4-tier layout)
│   │   ├── Protocol/                    # MiBleCrypto, ParcelChannel, SpecV2
│   │   └── Updates/                     # ReleaseMetadataParser (SemVer / SHA-256)
│   └── Cuktech.App/                     # Windows 11 native BLE & Fluent UI
│       ├── Assets/app.ico               # Multi-resolution charging app icon
│       ├── Ble/WinRtBleTransport.cs     # Windows WinRT BLE scan & GATT client
│       ├── Services/                    # ChargerConnectionManager, AppUpdateService (OTA)
│       └── UI/                          # TaskbarOverlayForm, TaskbarUiaScanner,
│                                        # FlyoutDashboardForm, SettingsForm,
│                                        # CrispLayeredCanvas, FluentControls,
│                                        # FluentMenuRenderer, UiTheme, AppStrings, TaskbarHelper
└── tests/
    └── Cuktech.Core.Tests/              # Crypto, parcel, Spec v2, OTA & layout unit tests
```

---

## FAQ

1. **Cannot find the charger or stuck reconnecting?**
   - The CUKTECH 10 Ultra only accepts **one active BLE connection at a time**. If the Mi Home app is open on the charger page, or a Xiaomi BLE Mesh hub is holding the connection, it stops advertising.
   - **Fix**: Close the Mi Home app; if still not advertising, **unplug the charger for 3 seconds and plug it back in**.
2. **StandardAuth handshake failed?**
   - Make sure you entered the **24-character hex `Token` (12 bytes)**, not the 32-character `BeaconKey`.
   - Re-pairing the charger in Mi Home regenerates its token — simply re-run the built-in QR fetcher.
3. **Where are credentials stored? Is anything uploaded?**
   - Credentials are saved locally in `%USERPROFILE%\.cuktech-ultra\config.json` (never inside the repo). Xiaomi QR login is strictly a one-time query to Xiaomi's API; no passwords or cookies are persisted.

---

## Credits & License

- Protocol reverse-engineering & specification reference: [echoyang666/CUKTECH-10-Ultra](https://github.com/echoyang666/CUKTECH-10-Ultra)
- Released under the [MIT License](LICENSE).
