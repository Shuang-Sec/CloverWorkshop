<div align="center">

<p>
  <a href="README.md"><b>🌐 简体中文</b></a> &nbsp;|&nbsp; <b>English</b>
</p>

<img src="docs/images/banner-hero.en.jpg" alt="Clover Workshop — Cute Cartoon Clover K9 Companion Banner" width="100%" />

<br />

<img src="docs/images/logo-mascot.png" alt="Clover Workshop Cute Chibi K9 Clover Emblem" width="88" />

# Clover Workshop · 四叶工坊

**24/7 Local Offline Black Site Crafting Companion for *Delta Force* (Operations Mode)**  
3h Tekniq Alloy Profit Advisor · Safe Auction House Auto-Sell (Zero Vendor Sell) · Built-in PP-OCRv5 ONNX · Cute Clover WinUI 3

[![Latest Release](https://img.shields.io/badge/Release-v0.6.0-D97706?style=flat-square)](https://github.com/Shuang-Sec/CloverWorkshop/releases/latest)
[![Installer](https://img.shields.io/badge/Package-Windows%20Setup%20%26%20Portable-10B981?style=flat-square)](#download--install)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078D6?style=flat-square)](#download--install)
[![Framework](https://img.shields.io/badge/.NET%208.0-WinUI%203%20Fluent-512BD4?style=flat-square&logo=dotnet)](#build--package-from-source)
[![OCR](https://img.shields.io/badge/OCR-PP--OCRv5%20ONNX%20Offline-059669?style=flat-square)](#key-features)
[![Tests](https://img.shields.io/badge/Unit%20Tests-1177%20Passed-2EA043?style=flat-square)](#build--package-from-source)
[![License](https://img.shields.io/badge/License-MIT-3B82F6?style=flat-square)](LICENSE)

<p>
  <a href="#download--install"><b>⬇ Download &amp; Install</b></a> •
  <a href="#why-clover-workshop-standout-highlights">Highlights</a> •
  <a href="#live-desktop-ui-showcase">UI Showcase</a> •
  <a href="#two-flagship-automations-auto-profit-discovery--safe-auto-sell">Auto Profit &amp; Sell</a> •
  <a href="#verified-benchmarks">Benchmarks</a> •
  <a href="#end-to-end-closed-loop-architecture">Architecture</a> •
  <a href="#key-features">All Features</a> •
  <a href="#build--package-from-source">Build &amp; Package</a>
</p>

</div>

> **Project Identity & Attribution**: **Clover Workshop** (formerly `DeltaCrafter-Fixed`, now renamed to [`Shuang-Sec/CloverWorkshop`](https://github.com/Shuang-Sec/CloverWorkshop)) is an unofficial, community-maintained fork evolving from [ixekico/DeltaCrafting](https://github.com/ixekico/DeltaCrafting) `v0.4.0` (pinned upstream baseline `04b19179fb629bf6803dde1b17fd8857ba516d45`), preserving the upstream MIT License, copyright notices, and third-party license disclosures. This project is **not** an official game tool and **not** an official upstream release. All OCR inference, scheduling, and UI input automation run **100% locally offline** — zero account credentials, configs, or screenshots are ever uploaded. *(Note: Current UI anchors & recipe catalog target the Simplified Chinese *Delta Force* client.)*

---

## Download & Install

Grab the latest release from [**GitHub Releases (`v0.6.0`)**](https://github.com/Shuang-Sec/CloverWorkshop/releases/latest). Both distributions bundle the `.NET 8` runtime, WinUI 3 runtime, and **offline PP-OCRv5 ONNX Chinese models** — zero extra runtime or OS OCR language packs required:

| Distribution | Asset | Best For |
| --- | --- | --- |
| **🍀 Windows Setup Installer (Recommended)** | [`CloverWorkshop-0.6.0-win-x64-Setup.exe`](https://github.com/Shuang-Sec/CloverWorkshop/releases/latest) | **One-click wizard**: Bilingual (ZH/EN) Inno Setup installer with Desktop & Start Menu shortcuts, frictionless per-user install (supports `/ALLUSERS`), smooth in-place upgrades, and uninstall that preserves your personal data. |
| **📦 Portable Archive** | [`CloverWorkshop-0.6.0-win-x64-Portable.zip`](https://github.com/Shuang-Sec/CloverWorkshop/releases/latest) | **Extract & run**: Verify `.sha256`, extract completely into a dedicated folder, and launch `DeltaCrafter.Fixed.exe`. |

> **Seamless Upgrade for Earlier `DeltaCrafter-Fixed` Users**:
> - GitHub automatically redirects all legacy `Shuang-Sec/DeltaCrafter-Fixed` links to `Shuang-Sec/CloverWorkshop`.
> - Your personal data stays in `%LocalAppData%\DeltaCrafterFixed` (isolated from upstream `%LocalAppData%\DeltaCrafter`). Exit any older instance from the system tray before installing — all game paths, crafting plans, 3×3 Safe Box pending sales, and market caches carry over automatically with **zero data loss**.
> - If you previously enabled **Auto-Start**, toggle Auto-Start off and back on once in **Settings** so the scheduled task points to the new install path.

---

## Why Clover Workshop? Standout Highlights

In *Delta Force* **Operations**, your four Black Site stations (Tech Center, Workbench, Pharmacy, Armory) are the steadiest passive source of **Tekniq Alloys** — yet manual upkeep means constantly checking profit spreadsheets, waking up to collect, and digging through stash boxes to undercut and list items one by one.

Inspired by **Clover (四叶)** — the Saarloos Wolfdog K9 rescue partner of Support Operator **Rover (旅人)** — **Clover Workshop `v0.6.0`** turns the entire loop of **auto-finding top-profit recipes → 24/7 collecting & re-crafting → safe Auction House auto-selling** into a cozy, 100% local offline desktop companion:

- 📈 **Automatic High-Profit Recipe Discovery (3h Live Profit Feed)**: Silently queries public server crafting profit rankings every 3 hours (no API key, primary/backup failover, cross-restart local cache), displays Hourly vs Total Tekniq profit side by side right inside the app, and lets each of the 4 stations independently track **Max Hourly Profit**, **Max Total Profit**, or a **Custom** recipe.
- 🛒 **Safe Post-Collection Auction House Auto-Sell (Zero Vendor Sell + 3×3 Safe Box Queue)**: After collecting and re-crafting, navigates directly to **Auction House → Sell**, scans your main stash and all equipped expansion boxes in 4 neural strips, skips dimmed/bound items with `0/160` bright false skips, auto-learns exact batch yields (`×150` AP ammo, `×4` lasers, `×1` pristine armor), adjusts quantity sliders & `0–3` undercut steps, and persists an atomic **3×3 Safe Box pending-sales queue** so crashes or disconnects never leave finished items unsold.
- 🧠 **Built-in Offline PP-OCRv5 ONNX Vision**: Bundles ~21.5 MB CPU ONNX models (zero Python, zero cloud upload, works even on stripped Windows without Chinese OCR packs), lifting real-screenshot accuracy from `46.7%` (Windows OCR) to **`100% (15/15)`** with full-chain Traditional/Shinjitai → Simplified Chinese normalization and zero-width cleanup.
- 🛡️ **24/7 Unattended Recovery & Zero Raid Intrusion**: Randomized `1–5 min` FNV-1a collection jitter, 2h auto-pause on unknown screens/raids, near-zero (`00:00:01`) completion catch-up, 4-resolution red-channel `(Sold Out)` dialog escape with per-station fault isolation, and Lobby ESC drawer self-recovery.
- 🍀 **Cute Cartoon “Clover” Dual-Theme WinUI 3 UI + Native Setup Wizard**: One-click switching between **Sunny Clover (Light)** and **Starry Clover (Dark)** with reactive 3-pose chibi Clover stickers, uncluttered controls, responsive layouts verified down to `520px` width, and a polished bilingual Windows installer.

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
