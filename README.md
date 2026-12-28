# LeetifyStatsPC

**Platform:** Windows · **Runtime:** .NET WinForms + WebView2 · **Execution:** 100% Local · **Status:** Unofficial Companion App

> [!IMPORTANT]
> **Unofficial & 100% Local:** LeetifyStatsPC is an independent, non-commercial desktop companion viewer for Counter-Strike 2 (CS2) match statistics. It runs **100% locally on your Windows PC**, never reads or modifies CS2 game memory or files, and is **not affiliated with or endorsed by Leetify, Valve Corporation, Steam, or FACEIT**.

[Overview](#overview) · [Features](#key-features) · [Appearance](#appearance--customization) · [Usage Guide](#detailed-usage-guide) · [Technical Architecture](#technical-implementation) · [Legal & Disclaimer](#legal-notice--disclaimer)

## Overview

LeetifyStatsPC is a lightweight Windows desktop utility built for Counter-Strike 2 (CS2) players to inspect match analytics, FACEIT-style player cards, full-screen two-column career profiles, and multi-source player insights from **Leetify**, **csst.at**, **CSTracker**, and **SCOPE.GG** in one dedicated, customizable interface.

By pairing an embedded WebView2 browser with rate-limited API syncing, non-admin CS2 Game State Integration (GSI), and a SHA-256 aware GitHub updater, it delivers rich match and career analytics, an isolated full-screen Player Inspector, standalone Friends management, and optional system-tray notifications — all running **100% locally on your Windows PC** with no developer backend server, cloud sync, or telemetry.

## Key Features

### Player Inspector, Standalone Friends & Multi-Source Lookup
- **Full-Screen Player Inspector Subpage:** Click any player's avatar, name, or search result to open a completely isolated full-screen view with **Matches**, **Profile**, and **Records** sub-tabs, a **Recent Match Ledger**, and **Breadcrumb Navigation** with multi-level **Back** — never overwriting or reloading your own match, profile, or records state.
- **Context-Aware Right Navigation Dock:** While inspecting another player, the right navigation dock automatically switches into **Inspect Mode** (showing an **Other** / **Friend** status pill, a quick **My** return button, player-scoped **Match / Profile / Records** tabs, and a **VS** 1v1 shortcut).
- **Standalone Friends & Full-Screen Friends Hub:** Inspecting a player **never** auto-adds them as a friend. Use explicit **`☆ / ★`** buttons to add or remove friends. The dedicated **Friends Hub** separates **My Friends**, **Recent Lookups**, and **Suggested Teammates**, with keyword/tag filtering and cached summary cards.
- **Global Multi-Source Search Bar:** Paste a **Steam64 ID** or profile link from **Leetify**, **csst.at**, **cstracker.gg**, or **app.scope.gg** (including SCOPE.GG Steam32 URLs, automatically converted to Steam64) from any view to either **Inspect Only** or **+ Friend**.
- **Multi-Source Rank & Stats Blending (`Leetify` + `csst.at` + `cstracker.gg` + `app.scope.gg`):**
  - Open any external source side-by-side in the **50/50 Split View** from the Inspector header, player cards, Friends Hub, or Profile sidebar.
  - Card-scoped passive ingestion extracts publicly displayed Premier, FACEIT Level/ELO, Peak ranks, K/D, Win%, HS%, ADR, HLTV Rating, and ban badges without bypassing anti-bot protections or polluting raw Leetify ranks.
  - Automatically syncs supplemental multi-source stats via `csst.at` **only for your own profile and manually saved friends** (6-hour cache TTL); strangers remain manual on-demand lookup only.
  - Profile Summary features a **Multi-Source Rank & Stats Blend** matrix card showing each platform alongside the weighted **Blended Result**.

### Match & Career Analytics
- **Match Impact Score (OP Score) & MVP / ACE Badges:** Calculates `0.0–10.0` **OP Score** and `#1–#10` lobby ranking with winning-team **MVP** (gold) and losing-team **ACE** (purple) badges, plus an **OP Score** sort button.
- **VAC & Platform Ban Tracker:** Highlights players with recorded VAC, Steam, FACEIT, or external platform bans across player cards, match verdicts, match picker items, and Profile views.
- **Encounter Counter & Custom Player Tags / Notes:** Automatically counts how many cached matches you have played *with* or *against* each player, paired with a customizable **Tag & Note** modal (persisted in `prefs.json`).
- **Compact Player Cards with Expandable Telemetry Drawer:** Click any player card's **`▾`** button to reveal detailed match telemetry (`Preaim`, `TTD`, `Spotted%`, `Spray%`, `CS%`, `Flash`, `HE Avg`, `Trade%`) and quick action links.
- **1v1 Head-to-Head Compare:** Compare any two players side-by-side in Profile's **1v1 Compare** tab (or via any **`VS`** button) with a fixed-height dual-overlay 6-axis radar chart and 10-metric comparison bars.
- **AI Coaching Focus Card & Last-10 Delta Badges:** Identifies your top 3 stat gaps against your rank bracket benchmark with actionable drills, plus `▲` / `▼` trend deltas vs. your last 10 matches on the match hero card.
- **Match Awards & Mistake Chips:** Highlights notable performances (`Fast Trigger`, `Crosshair God`, `Strafe Master`, `Flash Master`, `Nade Menace`, `Trade King`, `Multi-Killer`) and unused utility economy hints.
- **Daily / Live Session Recap Strip:** Toggle between **Today** and **Live Session** at the top of Match view to track streaks, average Rating/ADR, jump straight to your best match, or reset the session window.
- **Map Pool Veto Advisor:** Marks maps as **Best Pick**, **Comfort Pick**, or **Permaban** alongside T/CT rating splits in Records and Profile Maps tabs.
- **1-Click Shareable Esports PNG Card:** Generates a `1200×630` offscreen summary card for either Match or Profile and copies it directly to the Windows clipboard for instant pasting into Discord or chat apps.

### Live Integration, Desktop Ergonomics & Updates
- **Official Non-Admin CS2 Game State Integration (GSI):** Listens locally on `127.0.0.1:47321` via `TcpListener` (no Administrator privileges required, VAC-safe) to display a live match status bar and automatically trigger post-match sync waves after `gameover`. Includes a **1-click Steam Registry/VDF `.cfg` installer** (with manual `cfg` folder picker fallback) in `Settings → General & Updates`.
- **Single-Instance Guard, Optional System Tray & New Match Toasts:** A named `Mutex` + wake-up event prevents duplicate windows or tray icons when relaunching the app. Closing the window exits cleanly by default, with an optional **Hide to System Tray on Minimize / Close** toggle and Windows Balloon / in-app toast notifications when a new CS2 match syncs.
- **SHA-256 Hotfix Auto-Updater:** Checks GitHub Releases on startup and compares asset SHA-256 digests (`dashboard.html` and `LeetifyStatsPC.exe`) to detect same-tag hotfixes with zero false positives. Runs silently without Administrator rights in normal folders (prompting UAC elevation only in write-protected directories like `Program Files`) and preserves all local data.

## Appearance & Customization

Open **Settings** from the right navigation dock to personalize the interface:

- **6 Theme Modes:** **Dark Terminal**, **Glass** (frosted blur), **Glow Glass** (ambient glow), **Pure Black** (OLED-friendly), **Light Terminal**, and **System** (follows Windows theme).
- **Windows DWM Title Bar & Rounded Chrome Sync:** Native Windows title bar, caption text, and custom anti-aliased `8px` rounded toolbar buttons sync seamlessly with your active theme and accent color.
- **Unified Global Corner Radius & Live Size Sliders:** Consistent rounded geometry (`10px` outer panels, `8px` controls, `6px` badges) plus persistent **Text Size** (`85%–130%`), **Data / Numbers Size** (`80%–135%`), and **Smurf Index Size** (`70%–220%`) sliders stored in `prefs.json`.
- **Dynamic Startup Splash (`Settings → Startup Splash`):** Choose **Black & White**, **GIF Animation** (Tenor search/URL/local file), **MP4 / WebM Video** (dynamic duration until video ends), or **Off**. Preferences are injected synchronously before page load so startup always honors your saved choice.
- **Complete Bilingual UI:** Instant **Traditional Chinese / English** localization across both the web dashboard and native WinForms toolbar, dialogs, and system tray menu.

## Detailed Usage Guide

1. **First Launch & Login:** Download **`aa_Download_This_LeetifyStatsPC.zip`** from **Releases**, extract all files into one folder, and launch **`LeetifyStatsPC.exe`**. Click **Login Leetify** in the top toolbar or paste your Steam64 ID / profile URL to sync.
2. **Global Search & Player Inspector:** Use the top search bar to inspect any player from **Leetify**, **csst.at**, **CSTracker**, or **SCOPE.GG**. Click **`☆`** only when you explicitly want to add them to **Friends Hub**.
3. **Multi-Source Blending:** Open your own Profile or any saved friend's Profile to trigger automatic `csst.at` enrichment. You can also click any source pill (`csst.at`, `CSTracker`, `SCOPE.GG`) to open it in the right 50/50 split pane and import additional stats.
4. **Enable CS2 Live GSI (Optional):** Open `Settings → General & Updates → CS2 Official Game State Integration (GSI)`, click **Auto-Install CS2 GSI Config**, and restart CS2.
5. **Share Esports PNG Cards:** Click **Share PNG** on the Match or Profile header, then press `Ctrl+V` in Discord or any messenger.
6. **In-App Updates (`Settings → General & Updates`):** You can check for updates, click **Update Now & Restart**, or enable **Auto-update from GitHub on startup** directly inside **Settings** — no Git or Administrator privileges required in standard folders (UAC prompt appears automatically only in write-protected folders), and all local logins, preferences, caches, and custom splash media are preserved.

### Clean Package Contents (Zero Personal Data)

| File | Description |
| :--- | :--- |
| `LeetifyStatsPC.exe` | Windows x64 portable desktop executable |
| `dashboard.html` | Frontend analytics dashboard, charts, and multi-source UI |
| `app.ico` | Application icon |
| `Microsoft.Web.WebView2.*.dll` / `WebView2Loader.dll` | Microsoft Edge WebView2 runtime dependencies |
| `src/LeetifyStatsPC.cs` | Single-file C# WinForms host source code |
| `src/rebuild_LeetifyStatsPC.bat` | One-click local rebuild script |

## Technical Implementation

- **Single-File C# WinForms + Dual WebView2 Host (`LeetifyStatsPC.cs`):** Shares a single `CoreWebView2Environment` inside a `SplitContainer`, applies DWM styling, enforces single-instance lifecycle via `Mutex` + `EventWaitHandle`, and synchronously injects `prefs.json` before `NavigateToString`.
- **Rate-Limited Syncing & Local JSON Caches:** Uses `SemaphoreSlim` pacing (`>= 650ms` Public API, `>= 2.6s` profile reads), automatic `429` cooldown backoff, full-roster match hydration (`/v2/matches/{id}`), local `matchCache` encounter indexing, and TTL-based JSON caching (`session.json`, `prefs.json`, `cache_*.json`).
- **Passive Multi-Source Extraction:** Uses card-scoped DOM parsing exclusively on publicly visible pages loaded in the user's own WebView2 browser session. Immediately aborts on any anti-bot/Cloudflare challenge page without interacting with or bypassing it.
- **Official Loopback CS2 GSI:** Non-admin `TcpListener(IPAddress.Loopback, 47321)` handling `Expect: 100-continue` and exact `Content-Length` JSON payloads emitted by Valve's official `gamestate_integration_leetifystats.cfg`.
- **Deterministic Build & SHA-256 Hotfix Detection:** Compares GitHub Release `assets[].digest` against local SHA-256 hashes of `dashboard.html` and `LeetifyStatsPC.exe` to detect same-tag hotfixes cleanly.

## Legal Notice & Disclaimer

> [!CAUTION]
> Please read the following notices before using or distributing this software.

1. **Non-Affiliation & Trademarks:** LeetifyStatsPC is an independent, unofficial, non-commercial hobby and educational project. It is **not affiliated with, authorized, maintained, sponsored, or endorsed by Leetify, Valve Corporation, Steam, FACEIT, csst.at, CSTracker, or SCOPE.GG**. All product names, trademarks, logos, map icons, and game data remain the property of their respective owners and are used solely for identification and display purposes.
2. **No Game Process Interference (VAC-Safe):** This application operates strictly as a standalone desktop web/API viewer and optional official CS2 **Game State Integration (GSI)** HTTP listener (`127.0.0.1`). It **never reads, modifies, hooks, or injects into CS2 game files, game memory, or Valve Anti-Cheat (VAC)**.
3. **100% Local Execution & Zero Data Collection:** All UI rendering, API requests, page parsing, login sessions (`session.json`), preferences (`prefs.json`), WebView2 browser storage (`WebView2Data`), optional API keys, and caches remain **entirely locally on your own Windows PC**. No data is collected, stored, or transmitted to any developer-controlled or third-party relay server.
4. **Responsible Use & Third-Party Terms of Service:** Built-in request throttling, local caching, and immediate anti-bot challenge aborts minimize load on external services. You are solely responsible for complying with the Terms of Service of Leetify, Steam, Valve, and any external stat sites you browse.
5. **No Warranty & Limitation of Liability:** Provided **"AS IS"**, without warranty of any kind. Because it relies on third-party web layouts and public APIs, features may break or stop working without notice if upstream services change.
6. **Rights Holder & Takedown Notice:** If you are a rights holder or service operator and believe any part of this repository infringes your rights or violates your policies, please open a GitHub Issue or contact the repository owner directly.
