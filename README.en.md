<div align="center">

<p>
  <a href="README.md"><b>🌐 简体中文</b></a> &nbsp;|&nbsp; <b>English</b>
</p>

<img src="docs/images/logo-mascot.png" alt="Clover Workshop icon" width="64" />

# Clover Workshop · 四叶工坊

**A Windows crafting assistant for the Black Site in *Delta Force* Operations, built for the Simplified Chinese client.**

It reads recipes, countdowns, and station status from the game screen, then collects finished items and starts the next batch according to your plan. Choose a fixed recipe or use the profit rankings for each station. Auction House auto-listing is off by default.

[![Latest Release](https://img.shields.io/badge/Release-v0.6.0-D97706?style=flat-square)](https://github.com/Shuang-Sec/CloverWorkshop/releases/latest)
[![Installer](https://img.shields.io/badge/Package-Windows%20Setup%20%26%20Portable-10B981?style=flat-square)](#download--install)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078D6?style=flat-square)](#download--install)
[![Framework](https://img.shields.io/badge/.NET%208.0-WinUI%203%20Fluent-512BD4?style=flat-square&logo=dotnet)](#build--package-from-source)
[![OCR](https://img.shields.io/badge/OCR-PP--OCRv5%20ONNX%20Offline-059669?style=flat-square)](#key-features)
[![Tests](https://img.shields.io/badge/Unit%20Tests-1177%20Passed-2EA043?style=flat-square)](#build--package-from-source)
[![License](https://img.shields.io/badge/License-MIT-3B82F6?style=flat-square)](LICENSE)

<p>
  <a href="https://github.com/Shuang-Sec/CloverWorkshop/releases/download/v0.6.0/CloverWorkshop-0.6.0-win-x64-Setup.exe"><b>⬇ Download Windows Setup</b></a> •
  <a href="#accounts-and-local-screen-recognition"><b>Accounts and Local OCR</b></a> •
  <a href="#download--install">Install Guide</a> •
  <a href="#why-clover-workshop-standout-highlights">Highlights</a> •
  <a href="#live-desktop-ui-showcase">UI Showcase</a> •
  <a href="#two-flagship-automations-auto-profit-discovery--safe-auto-sell">Auto Profit &amp; Sell</a> •
  <a href="#verified-benchmarks">Benchmarks</a> •
  <a href="#end-to-end-closed-loop-architecture">Architecture</a> •
  <a href="#key-features">All Features</a> •
  <a href="#build--package-from-source">Build &amp; Package</a>
</p>

</div>

> **Clover Workshop has no sign-in and never asks for your game username, password, verification code, or login token.** You still sign in through the official game client or launcher. Screen capture, OCR, scheduling, and keyboard and mouse actions run on your PC. The app does not upload screenshots, logs, or settings. Refreshing the public profit rankings requires an internet connection.

<p align="center"><img src="docs/images/banner-hero.en.jpg" alt="Clover Workshop Black Site crafting companion" width="100%" /></p>

---

## Accounts and Local Screen Recognition

| Question | How Clover Workshop works |
| --- | --- |
| **Do I give the assistant my game credentials?** | No Clover Workshop account is needed. Sign in yourself, including any QR sign-in, in the official game client or launcher. The assistant does not fill in credentials. |
| **How does it read and operate the game?** | Windows captures the screen area occupied by the game window. The bundled PP-OCRv5 ONNX model reads recipe names, countdowns, and button states on your CPU. The assistant uses those results and your crafting plan to send keyboard and mouse input to the visible game UI. |
| **When does it connect to the internet?** | The app attempts to refresh the public third-party profit rankings every three hours. The requests require no API key and carry no game account details, login cookies, screenshots, or settings. If the refresh fails, the app keeps the last valid rankings and current recipes. The game connects normally on its own. |
| **Where are screenshots and logs stored?** | Settings, logs, and diagnostic captures stay on your PC, under `%LocalAppData%\DeltaCrafterFixed` by default. The app does not upload them. If you choose to share a report, follow the [security policy](SECURITY.md) and redact personal details. |

Inspect the relevant source: [screen capture](src/DeltaCrafter.Core/L1/ScreenCaptureBrick.cs), [local OCR](src/DeltaCrafter.Core/L1/OcrBrick.cs), [keyboard and mouse input](src/DeltaCrafter.Core/L1/InputBrick.cs), and [public market requests](src/DeltaCrafter.Core/L1/ProfitAdvisorBrick.cs).

Clover Workshop (formerly `DeltaCrafter-Fixed`) is an unofficial community project based on [ixekico/DeltaCrafting v0.4.0](https://github.com/ixekico/DeltaCrafting/tree/04b19179fb629bf6803dde1b17fd8857ba516d45) under the [MIT License](LICENSE). You do not share credentials with the assistant; the game's rules still apply to automation. See [usage limitations](#scope-safety-disclaimer--license).

---

## Download & Install

Grab the latest release from [**GitHub Releases (`v0.6.0`)**](https://github.com/Shuang-Sec/CloverWorkshop/releases/latest). Both distributions bundle the `.NET 8` runtime, WinUI 3 runtime, and **offline PP-OCRv5 ONNX Chinese models** — zero extra runtime or OS OCR language packs required:

| Distribution | Asset | Best For |
| --- | --- | --- |
| **🍀 Windows Setup (recommended)** | [Download Setup.exe](https://github.com/Shuang-Sec/CloverWorkshop/releases/download/v0.6.0/CloverWorkshop-0.6.0-win-x64-Setup.exe) | Open the bilingual setup wizard and launch Clover Workshop from the Start menu. A desktop shortcut is optional. |
| **📦 Portable ZIP** | [Download Portable.zip](https://github.com/Shuang-Sec/CloverWorkshop/releases/download/v0.6.0/CloverWorkshop-0.6.0-win-x64-Portable.zip) | Verify `.sha256`, extract the ZIP into its own folder, and open `DeltaCrafter.Fixed.exe`. |

**First run:** Sign in to the game and enter the lobby. In Settings, select the game or launcher path and locate the game window. Then choose your stations and recipes in Crafting Plan. Check the recognition results before enabling automatic cycles or listings.

> **Upgrading from `DeltaCrafter-Fixed`**:
> - GitHub automatically redirects all legacy `Shuang-Sec/DeltaCrafter-Fixed` links to `Shuang-Sec/CloverWorkshop`.
> - Exit the old version from the system tray. The new version uses the same default data directory, `%LocalAppData%\DeltaCrafterFixed`, so you do not need to copy settings, plans, or pending listings. If you previously set `--data-dir`, keep using that directory.
> - If you previously enabled **Auto-Start**, toggle Auto-Start off and back on once in **Settings** so the scheduled task points to the new install path.

---

## Why Clover Workshop? Standout Highlights

See the Tech Center, Workbench, Pharmacy, and Armory at a glance. One plan covers choosing recipes, collecting finished items, starting the next batch, and optional listings, so there are fewer timers and game screens to keep checking.

- 📈 **Choose recipes per station.** Pick the highest profit per hour, the highest total profit per batch, or your own recipe. The app attempts to refresh rankings every three hours and can show the last valid local results.
- 🛒 **List finished items if you choose.** When auto-listing is enabled, the assistant uses the Auction House Sell page and skips items recognized as bound. Unfinished listings stay in a local queue that can resume after restart.
- 🧠 **OCR runs on your PC.** Setup includes PP-OCRv5 ONNX. In the published benchmark, it passed 15 of 15 game captures compared with 7 of 15 for Windows OCR. See the [benchmark conditions](#verified-benchmarks).
- 🛡️ **Pause on unfamiliar screens.** The assistant pauses input when it cannot identify a screen and can isolate individual station failures. Logs and diagnostic captures are available locally.
- 🍀 **A desktop workspace for daily use.** Overview, crafting plans, profit rankings, and logs stay in one window, with Sunny Clover and Starry Clover themes.

<details>
<summary>Expand comparison: Key upgrades over upstream <code>ixekico/DeltaCrafting v0.4.0</code></summary>

| Capability | Upstream `v0.4.0` | Clover Workshop `v0.6.0` |
| --- | --- | --- |
| **Auto High-Profit Selection** | Manual static item per station | **3h auto profit-feed query** + built-in 4-station Profit Board + independent `Hourly / Total / Custom` modes + live hourly Tekniq yield KPI |
| **Auto Auction House Selling** | Collect-only; manual listing | **Direct Auction House → Sell auto-listing** (4-strip multi-box scan + gamma-independent dimmed filter + `*N` batch yield slider + `0–3` undercut + Dry-Run check + **3×3 Safe Box persistent queue**) |
| **OCR Engine** | Windows built-in OCR only | **Bundled offline PP-OCRv5 ONNX** (`15/15` benchmark) + CJK variant normalization + zero-width cleanup + Windows OCR fallback |
| **Resilience & Self-Recovery** | Easily stalled on sold-out / 00:00:01 / ESC drawer | Near-zero catch-up + 4-res `(Sold Out)` red-channel escape + **per-station craft failure isolation** + Lobby ESC drawer & Error-29 recovery |
| **Desktop UI & Packaging** | Basic panel, shared profile dir | **Cute cartoon Clover dual-theme Fluent UI** (97-key triple-theme parity, `520px` zero-clip) + **bilingual Inno Setup installer** + isolated `%LocalAppData%\DeltaCrafterFixed` |

</details>

---

## Live Desktop UI Showcase

> All five screenshots below are real WinUI 3 renders captured directly from the self-contained **Clover Workshop `v0.6.0`** desktop app running inside an isolated `--data-dir` sandbox with anonymized market cache. The UI supports Windows 11 Mica material, one-click **Sunny Clover (Light) / Starry Clover (Dark)** theme switching from the sidebar, and switchable **Clover Cute / Concise** companion copy.

### 1. Workshop Overview — Cute Cartoon Dual Theme Preview

<table>
  <tr>
    <td width="50%" valign="top">
      <b>Sunny Clover Light Theme (Overview)</b><br />
      Pastel clover-meadow hero card, reactive chibi Clover sticker, honey-butter CTA button, 4-tile telemetry strip (including live estimated hourly Tekniq yield), 3×3 Safe Box pending-sales shelf, and 2×2 mirrored station cards.<br /><br />
      <img src="docs/images/ui-overview-light.png" alt="Clover Workshop v0.6.0 Sunny Clover Light Overview UI" width="100%" />
    </td>
    <td width="50%" valign="top">
      <b>Starry Clover Dark Theme (Overview)</b><br />
      Cozy twilight-indigo &amp; pastel mint-honey cartoon palette with 97-key triple-theme parity — instant live switching via the accessible sidebar button.<br /><br />
      <img src="docs/images/ui-overview-dark.png" alt="Clover Workshop v0.6.0 Starry Clover Dark Overview UI" width="100%" />
    </td>
  </tr>
</table>

### 2. Auto High-Profit Planning & Auction Telemetry Logs

<table>
  <tr>
    <td width="50%" valign="top">
      <b>Crafting Plan &amp; Auction Rules (Dual-Column Rules + 3h Profit Board + 2×2 Stations)</b><br />
      Side-by-side Hourly vs Total Tekniq profit feed with active-mode badges, searchable recipe picker, and independent per-station <b>Auto-Sell / Keep-in-Stash</b> mint toggles.<br /><br />
      <img src="docs/images/ui-plan-dark.png" alt="Clover Workshop v0.6.0 Crafting Plan and 3h Profit Board UI" width="100%" />
    </td>
    <td width="50%" valign="top">
      <b>Live Telemetry Logs (Multi-Token AND Search + Active Toggle Pills)</b><br />
      Stateful one-click topic filters (Auction / OCR / Profit Feed / Plan / Warnings+), live theme-aware severity pills, visible-to-total counter badge, and diagnostic shortcuts.<br /><br />
      <img src="docs/images/ui-logs-dark.png" alt="Clover Workshop v0.6.0 Telemetry Log Page UI" width="100%" />
    </td>
  </tr>
</table>

### 3. System Settings · Cute Icon Badges & Safety Reference

<div align="center">
  <img src="docs/images/ui-settings-dark.png" alt="Clover Workshop v0.6.0 Settings Page with Cute Icon Tiles and Clover Safety Reference" width="86%" />
</div>

---

## Two Flagship Automations: Auto Profit Discovery & Safe Auto-Sell

### 📈 Flagship #1: Automatic High-Profit Item Discovery (3-Hour Dynamic Tracking)

> No more manually checking spreadsheets or guessing which ammo/armor yields the best Tekniq Alloys — Clover tracks market profitability automatically while you play or rest.

1. **Zero-Config 3-Hour Profit Polling**: Connects to public read-only CN crafting profit endpoints every 3 hours (no API key required, primary/backup domain failover, persisted local cache across restarts) and preserves the last valid plan if the network is temporarily unreachable.
2. **Built-In 4-Station Profit Board & Live Hourly Yield KPI**: The **Crafting Plan** page displays Hourly vs Total Tekniq Alloy leaders for Tech Center, Workbench, Pharmacy, and Armory directly from local cache with active-mode indicators; the **Overview** KPI aggregates estimated hourly yield strictly matching each station's currently running item.
3. **Independent Per-Station Strategy**: Mix and match **Max Hourly Profit**, **Max Total Profit**, and **Custom Item** independently across the 4 benches (switching back to Custom immediately restores your prior hand-picked recipe).
4. **Seamless Cross-Rotation Whitelisting**: Remembers the last **5 recommended items** plus the **exact item started by the assistant**, so even if profit rankings rotate mid-craft, your finished product is still safely recognized for auto-listing while hand-crafted personal items remain locked in stash.

### 🛒 Flagship #2: Safe Post-Collection Auto-Sell (Direct Auction House · Zero Vendor Sell)

> Once finished items are collected and new crafts are queued, Clover heads straight to the Auction House Sell tab and lists eligible non-bound outputs cleanly and safely.

1. **Granular Safety Switches + Dry-Run Verification**: Global Auto-Sell toggle (**OFF by default**), configurable **`0–3` price-undercut steps**, independent per-station **Auto-Sell / Keep-in-Stash** switches (e.g., sell AP ammo & pristine vests, keep medkits), plus a read-only **Dry-Run Market Inspection** tool under Developer Mode so you can verify detection before selling a single item.
2. **Four Hard Safety Guardrails**:
   - **Direct Auction Sell Entry**: Clicks `Auction House → Sell` via word-level OCR — never opening storage quick-sell menus — and hard-rejects any dialog containing vendor/recycle/bound wording.
   - **Gamma-Independent Dimmed-Tile Filter**: Calibrates tile luminance against same-frame pure white (`0/160` bright false skips, `39/39` dimmed/bound tiles skipped across 6 real captures) and parks the cursor outside the grid before scrolling to avoid tooltip occlusion.
   - **Full-Batch Yield Learning & Pristine Armor Guard**: Learns exact single-craft yields (`×150`, `×4`, `×1`) from production screens, adjusts quantity sliders via click/drag with listing-slot overshoot protection, accepts pristine `（全新）` armor suffixes, and rejects damaged gear.
   - **Crash-Resilient 3×3 Safe Box Pending Queue**: Atomically writes eligible collected items to `ScheduleState.PendingSales` at collection checkpoints and acknowledges each item immediately upon completion — even if a later station fails, sells out, or the app restarts, already-collected items are automatically listed on the next run and never double-sold.

---

## Cute “Clover” K9 Aesthetic × Engineering Safeguards

Inspired by **Clover (四叶)** — the beloved Saarloos Wolfdog K9 rescue partner of Support Operator **Rover (旅人)** in *Delta Force* — **Clover Workshop** embraces a warm, clean, cute-cartoon visual identity while keeping every engineering safeguard rock-solid.

| Visual Motif & Gameplay Feature | What You See in the UI | Engineering Reality Under the Hood |
| --- | --- | --- |
| **Chibi K9 “Clover” (四叶) Companion** | Three-pose chibi wolfdog sticker wearing her signature sage-mint rescue vest & lucky four-leaf clover tag (Cozy Idle / Watching / Goggles Working) with reactive mood corner badges | `Controls/RatMascotView` transitions across 5 engine moods with selectable **Clover Cute / Concise** bubble copy in Settings |
| **Sunny Clover Light & Starry Clover Dark** | Rounded pastel mint, honey-butter gold, strawberry coral, and sky-blue cards (with cozy twilight-indigo dark surfaces) plus one-click live sidebar switching | `Design/Tokens.xaml` enforces **97-key zero-dead-token triple-theme parity** (`Dark` / `Light` / `HighContrast`), vector four-leaf clover headers, and zero clipping down to `520px` width |
| **3×3 Safe Box Pending-Sales Shelf** | Live 9-cell occupancy badge + per-item pill chips showing collected items queued for listing | Backed by atomic `ScheduleState.PendingSales` disk checkpoints with per-item acknowledgment — crash/disconnect resilient, never double-sells |
| **Doctrine Badge & 3h Profit Board** | Live playstyle badge derived from your real 4-station setup plus local 3h Hourly vs Total Tekniq profit board | Per-station **Auto-Sell vs Keep-in-Stash** switches and runtime-matched hourly yield estimation |
| **Ready-to-Collect Warm Gold Highlight** | Completed stations light up with a sunny gold frame while Clover's badge sparkles with a ruby-gold loot gem | Near-expiry catch-up (`00:00:01 → ReadyToCollect`) prevents false failures and 30-minute backoff delays |
| **Same-Frame Guards & Zero Vendor Sell** | Clean, focused action toolbar without distracting ticker text | Same-frame probe verification, dual-vote consensus, 2h auto-pause on unknown screens, direct Auction Sell entry, and hard vendor/bound rejection |

---

## Verified Benchmarks

| Verification Dimension | Measured Result | Evidence Source |
| --- | --- | --- |
| **Offline PP-OCRv5 ONNX E2E Benchmark** | **15 / 15 (100.0%)** *(vs Windows OCR baseline 7 / 15 · 46.7%)* | 15 real 1440p full-scene game captures |
| **Historical Fault Slot Countdown Recovery** | **123 / 124 (99.2%)** *(only 1 truly empty slot remaining)* | Offline replay on 44 historical fault frames |
| **Auction House Dimmed / Bound Slot Filter** | **0 / 160 bright false skips** · **39 / 39 (100%) dimmed skipped** | 6 real Auction House Sell screens (199 tiles) |
| **Price-Change `(Sold Out)` Modal Detection** | **100% zero-misclick across 1440p / 1080p / 900p / 720p** | Dual-engine PP-OCRv5 & Windows OCR replay |
| **Lobby ESC Drawer & Pharmacy Recipe Replay** | **13 / 13 ESC drawer hits** · **8 / 8 Pharmacy recipe hits** | Real failure captures + raid/friends negative frames |
| **Regression Suite & Installer E2E** | **1177 Passed · 0 Failed · 0 Skipped** + install/run/uninstall pass | `DeltaCrafter.Core.Tests` + `Setup.exe` E2E test |

---

## End-to-End Closed-Loop Architecture

<div align="center">
  <img src="docs/images/architecture-pipeline.en.svg" alt="Clover Workshop End-to-End Closed-Loop Architecture Diagram" width="100%" />
</div>

---

## Key Features

### 1. 🍀 Cute Cartoon “Clover” WinUI 3 Fluent Desktop UI

- **Chibi K9 “Clover” (四叶) Companion & Icon**: Custom chibi illustration of *Delta Force*'s Saarloos Wolfdog rescue dog Clover wearing her K9 vest and lucky four-leaf clover collar charm (256px PNG + 7-size `16–256px` ICO + three-pose reactive companion `RatMascotView`). Soft rounded pastel cartoon styling (`18px`/`22px` cards, plump honey-butter CTA, mint toggles, crisp vector clover headers) with 97-key zero-dead-token triple-theme parity (`Light` / `Dark` / `HighContrast`), accessible one-click sidebar theme switcher, path-isolated deterministic tray GUIDs, DPI-aware initial window sizing clamped to monitor `WorkArea`, and responsive layouts verified down to `520px` width.
- **Uncluttered 2×2 Workshop Dashboard & 3×3 Safe Box Shelf**: Mirrored in-game 2×2 station order (`TECH-01` Tech Center, `WORK-02` Workbench, `PHARM-03` Pharmacy, `ARMOR-04` Armory), per-station pastel accent bars, item-matched batch yield badges (`×150`, `×4`), runtime-accurate cached Tekniq profit hints, percentage progress bars, ready-to-collect warm gold borders, responsive 4→2×2 telemetry KPIs, and single-line safe live activity feed.
- **3h Profit Board & Stateful Log Filtering**: Crafting Plan adapts to a 2-column rules header on wide windows, highlights active Hourly vs Total modes on the 4-station Profit Board straight from local cache, and offers per-station **Auto-Sell / Keep-in-Stash** switches; Log Page provides multi-token AND search, active-highlighted toggle filter pills, live theme-aware `LogLevelBadge` pills, visible-to-total counter badges, and empty-state reset.

### 2. 🧠 Dual-Engine Offline Deep-Learning OCR (`PP-OCRv5 ONNX` + Full-Chain CJK Normalization)

- **100% Local CPU Inference — Zero Python, Zero Cloud**: Bundles verified `RapidAI/RapidOCR v3.10.0` PP-OCRv5 mobile ONNX models (~21.5 MB via `RapidOcrNet 4.2.0` + `SkiaSharp` + `ONNX Runtime 1.29.0`). Works out of the box even on stripped Windows builds missing Chinese OCR packs, with automatic fallback to Windows built-in OCR.
- **Traditional / Japanese Shinjitai → Simplified Chinese & Zero-Width Cleanup**: `CjkSimplifiedNormalizer` combines targeted `FormKC`, `LCMapStringEx`, and Shinjitai mapping (`強→强`, `護→护`, `薬→药`, `弾→弹`) while stripping invisible `U+200B`/`U+FEFF` format characters across OCR and profit feeds.

### 3. 🛒 Safe Post-Collection Auction House Auto-Sell (OFF by Default · Zero Vendor Sell · Crash-Resilient Queue)

- **Granular Safety Controls**: Global toggle (**OFF by default**), price-undercut steps `0–3` (clicks `-` from default lowest listing price), per-station **Auto-Sell / Keep-in-Stash** switches, and a read-only **Dry-Run Market Inspection** tool under Developer Mode.
- **Direct Auction Sell Entry & Gamma-Independent Dimmed Filter**: Enters `Auction House → Sell` directly — completely bypassing storage quick-sell dialogs — and hard-rejects any modal containing vendor/recycle/bound wording. Calibrates dimmed/bound tiles against same-frame reference white (`0/160` bright false skips, `39/39` dimmed skipped) and parks the mouse cursor outside the grid before scrolling to prevent hover-tooltip occlusion.
- **Atomic 3×3 Safe Box Queue & Full-Batch Yield Control**: Persists `ScheduleState.PendingSales` atomically alongside collection checkpoints, acknowledges each item immediately on completion (never double-sells), learns recipe batch yields (`*150`, `*4`, `*1`), adjusts quantity sliders with listing-slot guardrails, and enforces a 5-round whitelist + pristine-durability armor check.

### 4. 📈 3-Hour Public Profit Feed & Multi-Modal Recovery Engine

- Fetches read-only server crafting profit rankings every 3 hours (no API key, primary/backup host failover, cross-restart local cache) with independent per-station `Custom` / `Max Hourly Profit` / `Max Total Profit` modes.
- Handles near-completion countdowns (`00:00:01 → ReadyToCollect`) via bounded single-round catch-up, exits `(Sold Out)` price-change dialogs gracefully via red-channel OCR enhancement with per-station fault isolation, detects and escapes the Lobby ESC system drawer safely, and schedules randomized `1–5 min` FNV-1a jittered collection windows without disturbing active raids.

---

## In-Game Verification Captures

> Real local game captures with account UIDs and world chat redacted, unedited otherwise.

<table>
  <tr>
    <td width="50%" valign="top">
      <b>Slot Countdown Confusable-Char Normalization</b><br />
      Game displays <code>00:57:57</code> (previously misread as <code>0J58：09</code>); dedicated timer ROI + monotonic dual-pass verification restores exact readout.<br /><br />
      <img src="docs/images/pharmacy-timer.jpg" alt="Pharmacy timer OCR capture" width="100%" />
    </td>
    <td width="50%" valign="top">
      <b>Same-Frame 4-Station Overview Guard</b><br />
      Every observation pass and click verifies the Black Site overview anchor with zero disconnect overlay on the exact same frame.<br /><br />
      <img src="docs/images/specops-overview.jpg" alt="Black Site 4-station overview capture" width="100%" />
    </td>
  </tr>
  <tr>
    <td colspan="2" valign="top">
      <b>Price-Change Confirmation &amp; Right-Column Red-Channel <code>(Sold Out)</code> Detection</b><br />
      Expanded confirmation ROI covers both the green total button (<code>125,230</code>) and right-side status column; exits cleanly via bounded ESC on <code>(已售罄)</code> while isolating only the blocked station.<br /><br />
      <img src="docs/images/purchase-confirm.jpg" alt="Price change confirmation modal capture" width="100%" />
    </td>
  </tr>
</table>

---

## Requirements & Quick Start

- **OS**: Windows 10 2004+ or Windows 11 (`x64`); launching the app requests **Administrator** privileges (matching elevated game privileges so `SendInput` is not blocked by UIPI).
- **OCR**: Built-in **PP-OCRv5 ONNX** works out of the box (no OS language pack required); Windows Chinese OCR serves as automatic fallback when installed.
- **Display**: **16:9 borderless windowed** game mode (`1920×1080` and `2560×1440` verified).

### 4-Step Setup

1. **Install or Extract**: Download `CloverWorkshop-0.6.0-win-x64-Setup.exe` from [Releases](https://github.com/Shuang-Sec/CloverWorkshop/releases/latest) and run the guided wizard (or extract `Portable.zip` and run `DeltaCrafter.Fixed.exe`), verifying the matching `.sha256` checksum.
2. **Bind Game**: Set the game/launcher executable path and bind the game window in **Settings**.
3. **Sync First, Plan Second**: Automation and auto-sell are OFF by default. Click **Identify Current Tasks** on the Overview page to verify 4-station recognition, then configure each station on **Crafting Plan**.
4. **Enable Automation Selectively**:
   - Auto-replenishing missing materials spends in-game Tekniq Alloys — keep OFF if you prefer manual buying.
   - Before enabling **Auto-Sell to Auction House**, enable Developer Mode and run **Inspect Auction House (Dry-Run)** at least once.
   - Pause or exit the assistant before manually playing.

### Profile Isolation & Clean Upgrades

- Uses `%LocalAppData%\DeltaCrafterFixed` exclusively — never touches upstream `%LocalAppData%\DeltaCrafter`.
- Preserves compatibility with the single-instance mutex (`DeltaCrafterFixed-Main`) and scheduled task name (`DeltaCrafterFixed-AutoStart`); automatic upstream self-update is disabled.
- Running a newer `Setup.exe` upgrades cleanly in place; uninstalling removes program files and shortcuts while **leaving `%LocalAppData%\DeltaCrafterFixed` untouched**.

---

## Build & Package From Source

Requires **.NET 8 SDK (`8.0.4xx`)** matching [global.json](global.json) and **PowerShell 7 (`pwsh`)**; building the Windows installer (`Setup.exe`) also requires **Inno Setup 6**.

```powershell
# 1. Restore, Release x64 build & full 1177-test suite
dotnet restore DeltaCrafter.sln --configfile nuget.config
dotnet build DeltaCrafter.sln -c Release -p:Platform=x64 --no-restore
dotnet test tests/DeltaCrafter.Core.Tests/DeltaCrafter.Core.Tests.csproj -c Release -p:Platform=x64 --no-build --no-restore

# 2. One-command Setup.exe + Portable.zip + SHA-256 + privacy audit
pwsh -File scripts/build-release.ps1

# (Optional) Build Portable.zip only without Inno Setup
pwsh -File scripts/build-release.ps1 -SkipInstaller

# 3. Manual Source & Package privacy scans
pwsh -File scripts/Test-ReleasePrivacy.ps1 -Mode Source
pwsh -File scripts/Test-ReleasePrivacy.ps1 -Mode Package -Path artifacts/v0.6.0/CloverWorkshop-win-x64
pwsh -File scripts/Test-ReleasePrivacy.ps1 -Mode Package -Path artifacts/v0.6.0/CloverWorkshop-0.6.0-win-x64-Setup.exe
```

Architecture strictly follows **`UI (DeltaCrafter.App) → L3 → L2 → L1 → L0`** with zero WinUI dependencies in `DeltaCrafter.Core`.

---

## Documentation Index

| Document | Description |
| --- | --- |
| [README.md](README.md) | 简体中文主文档（完整中文介绍、一键安装指引、双主题截图与架构图） |
| [CHANGELOG.md](CHANGELOG.md) | Full changelog (Chinese) covering `v0.6.0` brand sync, Windows installer, and historical fixes |
| [docs/验证记录.md](docs/验证记录.md) | Detailed unit test, installer E2E, offline replay, UI sandbox & overnight soak verification records |
| [docs/构建与校准指南.md](docs/构建与校准指南.md) | Local self-contained & installer build, default anchor/catalog tables & ROI calibration guide |
| [CONTRIBUTING.md](CONTRIBUTING.md) | Layered architecture constraints, OCR rule standards & UI design rules |
| [SECURITY.md](SECURITY.md) | Security scope and private vulnerability reporting |
| [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) | Third-party licenses (`RapidOCR`, `ONNX Runtime`, `SkiaSharp`, `WinAppSDK`, `Inno Setup`, etc.) |

---

## Scope, Safety Disclaimer & License

- **Verification Boundaries**: All **1177** public tests use synthetic data, default templates, and redacted samples with zero personal accounts or private captures. Compatibility is not guaranteed across every DPI/resolution combination, future game UI changes, or third-party market feed changes.
- **Unsigned Binary Notice**: Both the Windows Setup installer and Portable ZIP are not commercially code-signed; Windows SmartScreen may warn about an unknown publisher. SHA-256 verifies file integrity only — inspect the source code and do not disable system security protections.
- **Usage Risk**: Game UI automation may violate a game's Terms of Service and carries anti-cheat / account-action / virtual-item risk. This project contains zero anti-cheat bypass mechanisms and makes no guarantees of safety or profit.
- **License**: Released under the [MIT License](LICENSE). See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) and `licenses/` for third-party attributions.
