<div align="center">

<p>
  <a href="README.md"><b>🌐 简体中文</b></a> &nbsp;|&nbsp; <b>English</b>
</p>

<img src="docs/images/banner-hero.en.jpg" alt="DeltaRat Forge (DeltaCrafter-Fixed) — G.T.I. Black Site 24/7 Autonomous Logistics Terminal Banner" width="100%" />

<br />

<img src="docs/images/logo-mascot.png" alt="DeltaRat Forge G.T.I. Quad-NVG Stealth-Rat Tactical Morale Patch Emblem" width="88" />

# DeltaRat Forge · 洲鼠工坊

**DeltaCrafter-Fixed** — 24/7 Local Offline Black Site Crafting, 3h Tekniq Alloy Profit Advisor & Safe Auction House Listing Assistant for *Delta Force* (Operations Mode)

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078D6?style=flat-square)](#requirements--quick-start)
[![Framework](https://img.shields.io/badge/.NET%208.0-WinUI%203%20Fluent-512BD4?style=flat-square&logo=dotnet)](#build--test-from-source)
[![OCR](https://img.shields.io/badge/OCR-PP--OCRv5%20ONNX%20Offline-059669?style=flat-square)](#key-features)
[![Tests](https://img.shields.io/badge/Unit%20Tests-1163%20Passed-2EA043?style=flat-square)](#build--test-from-source)
[![Version](https://img.shields.io/badge/Version-v0.5.0--fix.1-D97706?style=flat-square)](CHANGELOG.md)
[![License](https://img.shields.io/badge/License-MIT-3B82F6?style=flat-square)](LICENSE)

<p>
  <a href="#delta-force-rat-culture--engineering-philosophy">Rat Culture Philosophy</a> •
  <a href="#live-desktop-ui-showcase">UI Showcase</a> •
  <a href="#verified-benchmarks">Benchmarks</a> •
  <a href="#end-to-end-closed-loop-architecture">Architecture</a> •
  <a href="#key-features">Features</a> •
  <a href="#in-game-verification-captures">In-Game Proofs</a> •
  <a href="#requirements--quick-start">Quick Start</a> •
  <a href="#build--test-from-source">Build &amp; Test</a>
</p>

</div>

> **Project Attribution & Privacy Notice**: **DeltaRat Forge** (repository slug `DeltaCrafter-Fixed`) is an unofficial, community-maintained fork evolving from [ixekico/DeltaCrafting](https://github.com/ixekico/DeltaCrafting) `v0.4.0` (pinned upstream baseline `04b19179fb629bf6803dde1b17fd8857ba516d45`), preserving the upstream MIT License, copyright notices, and third-party license disclosures. This project is **not** an official game tool and **not** an official upstream release. All OCR inference, scheduling, and UI input automation run **100% locally offline** — zero account credentials, configs, or screenshots are ever uploaded. *(Note: Current UI anchors & recipe catalog target the Simplified Chinese *Delta Force* client.)*

---

## *Delta Force* “Rat Culture” × Engineering Philosophy

In *Delta Force* **Operations (烽火地带)**, **“Rat Culture” (鼠鼠文化)** is far more than a cute rodent mascot — it is an iconic extraction-shooter survival & economy ethos: skip the reckless full-Tier-6 Chad firefights at Space City bridge, trade the **1·1·3 peace signal** (`tap · tap · tap-tap-tap`) when crossing paths with fellow scavengers, tuck every red/gold rare straight into your **3×3 Safe Box**, and run your four **Black Site** crafting benches 24/7 as a steady **Tekniq Alloy (哈夫币)** printing press.

**DeltaRat Forge `v0.5.0-fix.1`** channels authentic Ahsarah rat culture directly into concrete engineering safeguards and a sleek G.T.I. tactical terminal aesthetic:

| Community Culture Motif | Extraction Context | Engineering Reality Inside DeltaRat Forge |
| --- | --- | --- |
| **Signal `1·1·3` (`哒·哒·哒哒哒`)** | Universal single-fire rhythm signaling “friendly rat, don't shoot” | Titlebar & morale-patch LED pulse bar; under the hood backed by **same-frame probe verification, dual-vote consensus & 2h auto-pause on unknown screens** — zero raid interruptions, zero blind clicks |
| **3×3 Safe Box Vault** | High-value loot locked safely in your container even if a raid goes sideways | Live **3×3 Safe Box Pending-Sales Shelf** with 9-cell visual occupancy grid; backed by atomic `ScheduleState.PendingSales` disk checkpoints with per-item acknowledgment — crash/disconnect resilient, never double-sells |
| **Hoarding Rat / Stinger Balanced / Fast-Extract / Self-Supply** | Different player doctrines: pure profit printing, sell ammo & keep medkits, rapid undercut liquidation, or budget-kit self-supply | Live **Rat Doctrine Badge** automatically derived from your real 4-station loadout (`囤囤鼠 · 印钞流` / `哈基蜂 · 均衡流` / `跑刀鼠 · 速出回血` / `卡战备 · 自给流`), with per-station **Auto-Sell vs Keep-in-Stash** switches |
| **Tekniq Alloy Arbitrage** | Tracking market swings across optics, AP ammo, meds, and Tier-5 armor | Built-in **3h Tekniq Alloy Profit Board** (reads local cached feed, zero extra requests) + Overview **Estimated Hourly Yield** telemetry tile & per-station profit hints |
| **“Time to Feast” (`得吃`) Ready Highlight** | The rush of pulling finished high-tier crafts out of the Black Site | Completed stations light up with a warm gold highlight frame, quad-tube GPNVG-18 morale-patch glow, and ruby rare-loot diamond indicator |
| **Zero Vendor Quick-Sell Red Line** | Never accidentally dumping fresh AP ammo or Tier-5 vests to the Quartermaster for pennies | Direct navigation to **Auction House → Sell**, **gamma-independent dimmed-slot filtering**, and hard modal rejection of any vendor / recycle / bound text |

---

## Live Desktop UI Showcase

> All five screenshots below are real WinUI 3 renders captured directly from the self-contained **DeltaRat Forge `v0.5.0-fix.1`** desktop app running inside an isolated `--data-dir` sandbox with anonymized market cache. The UI supports Windows 11 Mica material, unified G.T.I. tactical emerald/cyan control styling, one-click **Tactical Dark / Daylight Light** theme switching from the sidebar, and switchable **Rat Radio / Concise Tactical** copy tones.

### 1. Black Site Command Overview — Dual Theme Preview

<table>
  <tr>
    <td width="50%" valign="top">
      <b>Tactical Dark Theme (Overview Console)</b><br />
      Quad-NVG stealth-rat morale patch, interactive <code>1·1·3</code> dispatch radio, 4-tile G.T.I. telemetry strip, 3×3 Safe Box pending-sales shelf, and 2×2 mirrored Black Site station cards.<br /><br />
      <img src="docs/images/ui-overview-dark.png" alt="DeltaRat Forge v0.5.0-fix.1 Tactical Dark Overview UI" width="100%" />
    </td>
    <td width="50%" valign="top">
      <b>Daylight Briefing Theme (Overview Console)</b><br />
      AA+ high-contrast light palette with 100% 102-key token parity across Dark, Light, and High-Contrast dictionaries — instant live switching via the sidebar footer.<br /><br />
      <img src="docs/images/ui-overview-light.png" alt="DeltaRat Forge v0.5.0-fix.1 Daylight Light Overview UI" width="100%" />
    </td>
  </tr>
</table>

### 2. Crafting Loadout & 3h Profit Board · Telemetry Logs

<table>
  <tr>
    <td width="50%" valign="top">
      <b>Crafting Plan &amp; Auction Rules (Dual-Column Rules + 3h Profit Board + 2×2 Stations)</b><br />
      Side-by-side Hourly vs Total Tekniq profit feed with active-mode badges, searchable recipe picker, and independent per-station <b>Auto-Sell / Keep-in-Stash</b> emerald toggles.<br /><br />
      <img src="docs/images/ui-plan-dark.png" alt="DeltaRat Forge Crafting Plan and 3h Profit Board UI" width="100%" />
    </td>
    <td width="50%" valign="top">
      <b>Live Telemetry Logs (Multi-Token AND Search + Active Toggle Pills)</b><br />
      Stateful one-click topic filters (Auction / OCR / Profit Feed / Plan / Warnings+), live theme-aware severity pills, visible-to-total counter badge, and diagnostic shortcuts.<br /><br />
      <img src="docs/images/ui-logs-dark.png" alt="DeltaRat Forge Telemetry Log Page UI" width="100%" />
    </td>
  </tr>
</table>

### 3. System Settings · Copy Tone Switch & Culture-to-Safety Reference

<div align="center">
  <img src="docs/images/ui-settings-dark.png" alt="DeltaRat Forge Settings Page with Copy Tone Switch and Rat Culture Safety Reference" width="86%" />
</div>

---

## Verified Benchmarks

| Verification Dimension | Measured Result | Evidence Source |
| --- | --- | --- |
| **Offline PP-OCRv5 ONNX E2E Benchmark** | **15 / 15 (100.0%)** *(vs Windows OCR baseline 7 / 15 · 46.7%)* | 15 real 1440p full-scene game captures |
| **Historical Fault Slot Countdown Recovery** | **123 / 124 (99.2%)** *(only 1 truly empty slot remaining)* | Offline replay on 44 historical fault frames |
| **Auction House Dimmed / Bound Slot Filter** | **0 / 160 bright false skips** · **39 / 39 (100%) dimmed skipped** | 6 real Auction House Sell screens (199 tiles) |
| **Price-Change `(Sold Out)` Modal Detection** | **100% zero-misclick across 1440p / 1080p / 900p / 720p** | Dual-engine PP-OCRv5 & Windows OCR replay |
| **Lobby ESC Drawer & Pharmacy Recipe Replay** | **13 / 13 ESC drawer hits** · **8 / 8 Pharmacy recipe hits** | Real failure captures + raid/friends negative frames |
| **Automated Regression Test Suite** | **1163 Passed · 0 Failed · 0 Skipped** *(Release x64, 0 warnings)* | `DeltaCrafter.Core.Tests` + real ONNX integration tests |

---

## End-to-End Closed-Loop Architecture

<div align="center">
  <img src="docs/images/architecture-pipeline.en.svg" alt="DeltaRat Forge End-to-End Closed-Loop Architecture Diagram" width="100%" />
</div>

---

## Key Features

### 1. 🎖️ G.T.I. Black Site WinUI 3 Fluent Desktop UI (`v0.5.0-fix.1`)

- **Original Tactical Stealth-Rat Morale Patch**: Custom quad-tube GPNVG-18 stealth-rat unit patch icon (256px PNG + 7-size `16–256px` ICO) and reactive vector badge `RatMascotView` that transitions across `CozyIdle / Watching / Working / HappyLoot / Alert` with dynamic NVG optics, ruby loot diamond, and `1·1·3` signal LED bar. Unified G.T.I. tactical emerald/cyan control styling across toggles, navigation indicators, status badges, and links; full 102-key triple-theme parity (`Dark` / `Light` / `HighContrast`), one-click sidebar theme switcher, DPI-aware initial window scaling clamped to monitor `WorkArea`, and responsive layouts verified down to `520px` width.
- **Mirrored 2×2 Black Site Dashboard & 3×3 Safe Box Shelf**: Mirrors the exact in-game 2×2 station order (`TECH-01` Tech Center, `WORK-02` Workbench, `PHARM-03` Pharmacy, `ARMOR-04` Armory) with per-station color accent bars, item-matched batch yield badges (`×150`, `×4`), runtime-accurate cached Tekniq profit hints, percentage progress bars, ready-to-collect warm gold borders, responsive 4→2×2 telemetry KPIs (dimmed when zero), and an interactive `1·1·3` radio dispatch bar (switchable to `Concise Tactical` mode in Settings).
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

- **OS**: Windows 10 2004+ or Windows 11 (`x64`), run as **Administrator** (matching elevated game privileges so `SendInput` is not blocked by UIPI).
- **OCR**: Built-in **PP-OCRv5 ONNX** works out of the box (no OS language pack required); Windows Chinese OCR serves as automatic fallback when installed.
- **Display**: **16:9 borderless windowed** game mode (`1920×1080` and `2560×1440` verified).

### 4-Step Setup

1. **Build or Download**: Build `v0.5.0-fix.1` from source below (or download a package from [Releases](https://github.com/Shuang-Sec/DeltaCrafter-Fixed/releases) and verify its `.sha256`), extract completely into a dedicated folder, and launch `DeltaCrafter.Fixed.exe`.
2. **Bind Game**: Set the game/launcher executable path and bind the game window in **Settings**.
3. **Sync First, Plan Second**: Automation and auto-sell are OFF by default. Click **Identify Current Tasks** on the Overview page to verify 4-station recognition, then configure each station on **Crafting Plan**.
4. **Enable Automation Selectively**:
   - Auto-replenishing missing materials spends in-game Tekniq Alloys — keep OFF if you prefer manual buying.
   - Before enabling **Auto-Sell to Auction House**, enable Developer Mode and run **Inspect Auction House (Dry-Run)** at least once.
   - Pause or exit the assistant before manually playing.

### Profile Isolation

- Uses `%LocalAppData%\DeltaCrafterFixed` exclusively — never touches upstream `%LocalAppData%\DeltaCrafter`.
- Isolated binary (`DeltaCrafter.Fixed.exe`), single-instance mutex (`DeltaCrafterFixed-Main`), and scheduled task name; automatic upstream self-update is disabled.

---

## Build & Test From Source

Requires **.NET 8 SDK (`8.0.4xx`)** matching [global.json](global.json) and **PowerShell 7 (`pwsh`)**.

```powershell
# 1. Restore, Release x64 build & full 1163-test suite
dotnet restore DeltaCrafter.sln --configfile nuget.config
dotnet build DeltaCrafter.sln -c Release -p:Platform=x64 --no-restore
dotnet test tests/DeltaCrafter.Core.Tests/DeltaCrafter.Core.Tests.csproj -c Release -p:Platform=x64 --no-build --no-restore

# 2. One-command self-contained win-x64 release package + SHA-256 + privacy audit
pwsh -File scripts/build-release.ps1

# 3. Manual Source & Package privacy scans
pwsh -File scripts/Test-ReleasePrivacy.ps1 -Mode Source
pwsh -File scripts/Test-ReleasePrivacy.ps1 -Mode Package -Path artifacts/DeltaCrafter-Fixed-win-x64
```

Architecture strictly follows **`UI (DeltaCrafter.App) → L3 → L2 → L1 → L0`** with zero WinUI dependencies in `DeltaCrafter.Core`.

---

## Documentation Index

| Document | Description |
| --- | --- |
| [README.md](README.md) | 简体中文主文档（完整中文介绍、双主题截图与架构图） |
| [CHANGELOG.md](CHANGELOG.md) | Full changelog (Chinese) covering `v0.5.0-fix.1` and all historical engineering fixes |
| [docs/验证记录.md](docs/验证记录.md) | Detailed unit test, offline replay, UI sandbox & overnight soak verification records |
| [docs/构建与校准指南.md](docs/构建与校准指南.md) | Local self-contained build, default anchor/catalog tables & ROI calibration guide |
| [CONTRIBUTING.md](CONTRIBUTING.md) | Layered architecture constraints, OCR rule standards & UI design rules |
| [SECURITY.md](SECURITY.md) | Security scope and private vulnerability reporting |
| [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) | Third-party licenses (`RapidOCR`, `ONNX Runtime`, `SkiaSharp`, `WinAppSDK`, etc.) |

---

## Scope, Safety Disclaimer & License

- **Verification Boundaries**: All **1163** public tests use synthetic data, default templates, and redacted samples with zero personal accounts or private captures. Compatibility is not guaranteed across every DPI/resolution combination, future game UI changes, or third-party market feed changes.
- **Unsigned Binary Notice**: Self-contained packages are not commercially code-signed; Windows SmartScreen may warn about an unknown publisher. SHA-256 verifies file integrity only — inspect the source code and do not disable system security protections.
- **Usage Risk**: Game UI automation may violate a game's Terms of Service and carries anti-cheat / account-action / virtual-item risk. This project contains zero anti-cheat bypass mechanisms and makes no guarantees of safety or profit.
- **License**: Released under the [MIT License](LICENSE). See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) and `licenses/` for third-party attributions.
