# LeetifyStatsPC

**[繁體中文](README.md) · [English](README.en.md)**

**Platform:** Windows x64 · **Runtime:** C# WinForms + WebView2 · **Execution:** 100% Local · **Current Release:** V6 · **License:** [MIT](LICENSE)

> **Unofficial & 100% Local:** LeetifyStatsPC is an independent, non-commercial desktop companion app for Counter-Strike 2 (CS2) match statistics. It never reads or modifies CS2 game memory or files (VAC-safe), has no backend server, collects no telemetry, and is **not affiliated with or endorsed by Leetify, Valve Corporation, Steam, FACEIT, csst.at, CSTracker, or SCOPE.GG**.

[Overview](#overview) · [What's New in V6](#whats-new-in-v6) · [Screenshots (Glass Primary)](#screenshots-glass-primary) · [Theme Showcase](#theme-showcase) · [Key Features](#key-features) · [Installation & Updates](#installation--updates) · [Data & Privacy](#data--privacy) · [Technical Architecture](#technical-architecture) · [Legal Notice](#legal-notice--disclaimer) · [License](#license)

---

## Overview

LeetifyStatsPC is a Windows desktop utility built for Counter-Strike 2 (CS2) players to inspect match analytics, player cards, career profiles, and multi-source player insights from **Leetify**, **csst.at**, **CSTracker**, and **SCOPE.GG** in one dedicated window.

The current official release is **V6** (C# WinForms + Microsoft Edge WebView2). All data and caches stay strictly in your local application folder. The app never handles your Steam password, never touches CS2 game memory, and connects to no developer server. Optional CS2 Game State Integration (GSI) listens exclusively on loopback `127.0.0.1:47321`.

---

## What's New in V6

- **Top Bar Option A & Shortcuts:** Centered 3-column layout (Account left / `Stats | Split | Web` segmented control center / compact status + `↻ Sync ▾` dropdown right housing Fetch Official A/U, Switch Account, and Sync & GSI Settings), with `Alt+1/2/3` and `Ctrl+R`. Fixed dropdown toggle, window overflow, and white gutter issues.
- **De-boxed Sharp UI & Custom Scrollbars:** Default **Sharp** structural surfaces (`0px` outer radius, selective micro-radius for controls; floating popovers keep `8px`, bottom-left Profile & Settings keep `10px`), sleek dark/light scrollbars, and fixed Light Theme score contrast.
- **Medal.tv-Style Full-Screen Settings + 8 New Options:** Grouped searchable sidebar and centered hero header; **General** adds Default Start Page, Default Sort, Date/Time Format, Shortcuts toggle, and Home Summary toggle; **Appearance** adds Corner Radius Style (`Sharp / Minimal / Soft`), Layout Density (`Compact / Balanced / Spacious`), and Smurf Badge Display.
- **4 Borderless Share Card Styles + Live Preview & PNG Export:** `Esports Dark`, `Minimal Poster`, `Clean Light`, and `Obsidian` full-bleed `1200×630` cards with non-overlapping OP/Rating columns, emoji-safe truncation, clipboard copy, and Save PNG dialog.
- **F1–F5 Zero-Extra-API Competitive Insights:** Form Heat, Duo Synergy, Best Queue Hours, Fatigue Alert, and Local GSI Economy Review.
- **Rank/FACEIT Hardening & Modular Architecture:** 13 C# partial classes and 29 native ES Modules (0 circular deps), coherent single-candidate FACEIT normalization, DPAPI-encrypted optional API Key storage, anti-429 persisted cooldown, strict GSI spectator guard, and zero-login Windows SMTC media controls.
- **Ultra-Clean `_internal\` Portable Package:** Root folder contains only `LeetifyStatsPC.exe`, `Setup_LeetifyStatsPC.bat`, and `_internal\`.

### V5 Highlights

**V5** introduces a full UI/UX workflow redesign alongside reliability and zero-key data fixes:

- **Hover-Expand Bottom-Left Sidebar & Standalone Profile Card:** Removed redundant top-left logo and duplicate toolbar avatar. The sidebar stays collapsed (`64px` icon strip) and smoothly expands on hover (`252px`) without shifting page content or bouncing vertically. Anchored at the bottom is an enlarged bordered Profile card (avatar, full wrapped name, Steam64 ID) paired with a matching outline Settings gear button.
- **Full MATCH Analysis Homepage (`Overview`):** Displays the complete 5v5 match workspace directly on the homepage with **5 analysis tabs** (`Overview`, `Player Stats`, `Team Analysis`, **new `Round Analysis`**, and `Utility & Details`). Automatically hides non-live banners and session recap bars on the homepage when no live match is running.
- **Dedicated `Match Analysis` Page (Last 10 Matches Preserved):** Independent sidebar entry housing the full 10-match table with map, win/loss/draw, date, and keyword filters plus `Prev / Next` controls synchronized with full analysis below.
- **Dedicated `Search` Page (`Ctrl+K`):** Moved global player search out of every page header into its own inline page with zero z-index layering conflicts, supporting arrow-key navigation, instant `VS`, and friend actions.
- **Standalone `1v1 Compare` Workspace:** Player A/B slot cards, `Swap A/B`, normalized 6-axis radar chart, 11 horizontal comparison bars with `Δ` diffs (lower-is-better polarity for `Preaim°` and `TTD`).
- **Evidence-Based `AI Coaching`:** Period selector (`10 / 20 / 30 / All`), confidence badges, clickable Top 3 bottleneck evidence drawers linking directly to matching games, separated Observed Facts vs Training Advice, and Recent 10M vs Prior 10M improvement tracking.
- **Zero-Key Full Data Hydration (Beyond 5 Matches):** Fixed cross-thread `PostToDash` crashes and raw stub returns so background hydration progressively pushes up to **100 full matches**. Career profiles (`Quick Telemetry`, `Aim & Util`, grenade totals, Map Ban/Pick, and `Recent`) automatically backfill from cached matches when public mini-profiles omit stats.
- **Previous Completed Round GSI Tracking:** Reuses the existing single loopback GSI listener (`127.0.0.1:47321`), locking previous round stats (`WIN/LOSS`, score, K/D/A, damage, headshots) on `round.phase === "over"` and retaining them throughout the next round (`Utility Damage` honestly displays `N/A`).
- **100% English Localization & Tray Fix:** Completed English translation coverage (`0` CJK characters in English mode) and removed `ShowInTaskbar` handle recreation that caused a blank gray window on close.

---

## Screenshots (Glass Primary)

> All screenshots were captured using purely synthetic **`DemoPlayer`** demo data with zero real player identifiers.

<!-- Main homepage: Glass theme with Full MATCH Analysis, hover-expanded bottom-left sidebar, and live GSI previous-round bar -->
![Overview Homepage — Glass Theme Full MATCH Analysis](docs/screenshots/main.png)

<!-- Match Analysis: Dedicated 10-match recent list + filters + full analysis below -->
![Match Analysis — 10-Match Recent List & Filters](docs/screenshots/matches.png)

<!-- Profile: Zero-key hydrated telemetry, Map Ban/Pick, and multi-source blend -->
![Profile — Multi-Source Blend & Performance Curve](docs/screenshots/profile.png)

<details>
<summary><b>Expand more feature screenshots (Search / 1v1 Compare / AI Coaching / Inspector / Player Database / Friends)</b></summary>

#### Dedicated Search Page (`Ctrl+K`)
![Player Search Page](docs/screenshots/search.png)

#### 1v1 Compare Workspace
![1v1 Player Comparison](docs/screenshots/compare.png)

#### AI Coaching Center
![CS2 Competitive Diagnostic Center](docs/screenshots/diagnostic.png)

#### Full-Screen Isolated Player Inspector
![Player Inspector](docs/screenshots/inspector.png)

#### Player Database (Trends & Match Ledger)
![Player Database & Records](docs/screenshots/records.png)

#### Friends Hub
![Friends Hub](docs/screenshots/friends.png)

</details>

---

## Theme Showcase

Includes **5 built-in visual themes + System sync**, switchable anytime under **Settings (gear icon) → Appearance** with custom accent colors and text/number scaling:

| Glow Glass | Dark Terminal |
| :---: | :---: |
| ![Glow Glass Theme](docs/screenshots/theme_glow_glass.png) | ![Dark Theme](docs/screenshots/theme_dark.png) |

| Pure Black (OLED) | Light Terminal |
| :---: | :---: |
| ![Pure Black Theme](docs/screenshots/theme_black.png) | ![Light Theme](docs/screenshots/theme_light.png) |

---

## Key Features

Top 5 highlights:

- **Multi-Source Player Lookup & Blending:** Paste a `Steam64 ID` or profile URL from Leetify, csst.at, cstracker.gg, or app.scope.gg to combine publicly displayed rank, K/D, Win%, HS%, and ADR data, or browse side-by-side in the 50/50 split pane.
- **VAC & Platform Ban Badges:** Highlights players with recorded VAC, Steam, or external platform bans across player cards, match pickers, and profiles.
- **Encounter Counter & Notes:** Counts how many cached matches you have played *with* or *against* each player, paired with custom tags and notes.
- **1v1 Head-to-Head Compare (VS):** Standalone `1v1 Compare` page or any **VS** button with a normalized 6-axis radar chart and 11 metric bars.
- **CS2 Official GSI Live Scores, Previous Round & Auto-Sync:** Listens strictly on `127.0.0.1:47321`, displaying live score and locked previous-round stats, and auto-syncs post-match with optional system-tray and Windows toast notifications.

<details>
<summary><b>Expand full feature list</b></summary>

- **Full-Screen Isolated Player Inspector:** Click any player to open isolated **Match / Profile / Records** sub-tabs with breadcrumbs and multi-level Back navigation.
- **Standalone Friends Hub:** Inspecting strangers never auto-adds them; use explicit `☆ / ★` buttons to manage **My Friends**, **Recent Lookups**, and **Suggested Teammates**.
- **Scoped Auto-Sync:** Automatically fetches supplemental `csst.at` data **only for your own profile and manually saved friends**; strangers remain on-demand.
- **OP Score & MVP / ACE Badges:** Calculates `0.0–10.0` match impact scores and lobby rankings.
- **Records Charts & PNG Share Cards:** Toggle line/bar charts, MA5 moving average, and copy shareable PNG cards (`Ctrl+V` into Discord).
- **Global Shortcuts:** `Ctrl+K` opens Search, `Alt+←` navigates back, `Escape` closes popovers/modals.
- **Startup Splash & In-App Updates:** Customize splash (B&W / GIF / MP4 / Off) and check or install GitHub Releases updates directly inside Settings.

</details>

---

## Installation & Updates

### Fresh Install (V6)

1. Go to [GitHub Releases (`V6`)](https://github.com/KaiKai8712/LeetifyStatsPC/releases/tag/V6).
2. Download **`aa_Download_This_LeetifyStatsPC.zip`** (clean zero-data, zero-API-key portable release).
3. Extract to any writable folder (e.g., `D:\Apps\LeetifyStatsPC\`; avoid `Program Files`). Root contains only `LeetifyStatsPC.exe`, `Setup_LeetifyStatsPC.bat`, and `_internal\`.
4. Run **`LeetifyStatsPC.exe`**.

> **Windows SmartScreen Warning:** `LeetifyStatsPC.exe` is an unsigned indie open-source binary, so Windows SmartScreen may show a warning on first launch. Only download from this repository's [Releases page](https://github.com/KaiKai8712/LeetifyStatsPC/releases), and optionally verify its SHA-256 hash in PowerShell with `Get-FileHash LeetifyStatsPC.exe -Algorithm SHA256` against the release asset `digest`.

### Upgrading Existing Installations (Keep Data)

- **In-App Update:** From V3/V4, open **Settings (gear icon) → General & Updates** to check and install automatically with SHA-256 verification while preserving `session.json`, `prefs.json`, and `cache_*.json`.
- **Manual Overwrite:** Download `aa_Download_This_LeetifyStatsPC.zip` from `V5` and extract over your existing folder — the ZIP contains **no user data files**, so your login, settings, and caches remain untouched.

### Package Contents (`aa_Download_This_LeetifyStatsPC.zip`, Zero Personal Data)

| File / Folder | Description |
| :--- | :--- |
| `LeetifyStatsPC.exe` | Windows x64 desktop executable (C# WinForms) |
| `dashboard.html` | Frontend dashboard, charts, 1v1 Compare, Search, and AI Coaching |
| `app.ico` | Application icon |
| `Microsoft.Web.WebView2.*.dll` / `WebView2Loader.dll` | Microsoft Edge WebView2 runtime dependencies |
| `src/LeetifyStatsPC.cs` | Single-file C# WinForms host source code |
| `src/rebuild_LeetifyStatsPC.bat` | One-click local rebuild script |

---

## Data & Privacy

This app has **no developer backend server or telemetry**. All data stays locally inside your application folder:

- **Local files:** `session.json`, `prefs.json`, `cache_*.json` (match/profile caches), `leetify_error.log` (1 MB rotating, redacted), and `WebView2Data/` (embedded browser storage). Nothing is uploaded to any developer-controlled server.
- **Plain-text `session.json` notice:** `session.json` is stored in **plain-text JSON** on disk and includes your `steam64` ID, UI preferences, and optional Leetify `apiKey` (if entered). **Do not share your entire app folder or `session.json` with others.**
- **No Built-In API Key:** This app does not bundle any hardcoded Leetify API key. Basic profiles and up to 100 recent matches work without a key via public web endpoints and `/app/matches/list` background hydration; you may optionally enter your own free Leetify API key, stored only locally in `session.json`.
- **Authentication & In-Memory Bearer Token:** Login happens directly against the official Leetify website inside the embedded **Microsoft Edge WebView2** control. This app **never handles, reads, or stores your Steam password**. After sign-in, the app temporarily holds the `Authorization: Bearer` token issued by Leetify **in memory only** to call `api.cs-prod.leetify.com` and sync your own data. It is **never written to disk**, **never sent to any server other than Leetify**, and is cleared on app exit or account switch.
- **Updates & Integrity:** Updates are fetched from the GitHub Releases API, extracted to a temp folder, and SHA-256 verified (`LeetifyStatsPC.exe` and `dashboard.html`) against the release `digest` before any existing files are overwritten. Any mismatch or missing digest aborts the update and deletes temp files.

---

## Technical Architecture

- **Host (`LeetifyStatsPC.cs`):** Single-file **C# .NET WinForms + dual WebView2** host with shared `CoreWebView2Environment`, single-instance `Mutex` wake-up, atomic file writes, 1 MB rotating error log, and optional system tray.
- **Rate Limiting & Caching:** Built-in pacing and `HTTP 429` cooldown backoff on public API requests, backed by local `cache_*.json` files, progressive UI pushes, and Encounter indexing.
- **Official CS2 GSI:** Loopback-only HTTP listener on `127.0.0.1:47321` with previous-completed-round tracking and one-click installation of `gamestate_integration_leetifystats.cfg` (no admin required, no game memory access).
- **Frontend (`dashboard.html`):** Single-file HTML / CSS / JavaScript containing the hover sidebar, Full MATCH homepage (5 tabs), 10-match `Match Analysis`, dedicated `Search`, `1v1 Compare`, `AI Coaching`, Profile, Player Database, and Friends Hub.

<sub>Note: The `rust/` directory in this repository holds an experimental Rust port currently in development and not published in Releases.</sub>

---

## Legal Notice & Disclaimer

1. **Non-Affiliation & Trademarks:** LeetifyStatsPC is an independent, unofficial, non-commercial open-source project. It is **not affiliated with, endorsed by, or sponsored by Leetify, Valve Corporation, Steam, FACEIT, csst.at, CSTracker, or SCOPE.GG**. All trademarks, logos, and product names belong to their respective owners.
2. **VAC-Safe (No Game Process Interference):** This app operates solely through public APIs, an embedded WebView2 browser, and optional official CS2 **Game State Integration (GSI)** (`127.0.0.1:47321`). It never reads, modifies, hooks, or injects into CS2 game files, memory, or Valve Anti-Cheat (VAC).
3. **Third-Party Terms of Service:** Built-in request pacing and local caching reduce load on external services. Users remain solely responsible for complying with the Terms of Service of Leetify, Steam, Valve, and any third-party stat sites browsed.
4. **No Warranty:** Provided **"AS IS"**, without warranty of any kind. Because it depends on third-party web layouts and public APIs, features may break without notice if upstream services change.
5. **Rights Holder Notice:** If you are a rights holder or service operator with concerns about this repository, please open a GitHub Issue to contact the owner.

---

## License

Released under the [MIT License](LICENSE) (Copyright © 2026 KaiKai8712).
