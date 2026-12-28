# LeetifyStatsPC

**[繁體中文](README.md) · [English](README.en.md)**

**Platform:** Windows x64 · **Runtime:** C# WinForms + WebView2 · **Execution:** 100% Local · **Current Release:** V4 · **License:** [MIT](LICENSE)

> **Unofficial & 100% Local:** LeetifyStatsPC is an independent, non-commercial desktop companion app for Counter-Strike 2 (CS2) match statistics. It never reads or modifies CS2 game memory or files (VAC-safe), has no backend server, collects no telemetry, and is **not affiliated with or endorsed by Leetify, Valve Corporation, Steam, FACEIT, csst.at, CSTracker, or SCOPE.GG**.

[Overview](#overview) · [Screenshots](#screenshots) · [Key Features](#key-features) · [Installation & Updates](#installation--updates) · [Data & Privacy](#data--privacy) · [Technical Architecture](#technical-architecture) · [Legal Notice](#legal-notice--disclaimer) · [License](#license)

---

## Overview

LeetifyStatsPC is a Windows desktop utility built for Counter-Strike 2 (CS2) players to inspect match analytics, player cards, career profiles, and multi-source player insights from **Leetify**, **csst.at**, **CSTracker**, and **SCOPE.GG** in one dedicated window.

The current official release is **V4** (C# WinForms + Microsoft Edge WebView2). All data and caches stay strictly in your local application folder. The app never handles your Steam password, never touches CS2 game memory, and connects to no developer server. Optional CS2 Game State Integration (GSI) listens exclusively on loopback `127.0.0.1:47321`.

---

## Screenshots

<!-- Screenshot 1: main.png — Match overview dashboard (5v5 player cards, OP Score, Rating, and personal telemetry). Recommended: 1600x900 or 1920x1080 PNG -->
![Match Overview](docs/screenshots/main.png)

<!-- Screenshot 2: inspector.png — Full-screen isolated Player Inspector (breadcrumb bar, context-aware side dock, blended multi-source stats). Recommended: 1600x900 or 1920x1080 PNG -->
![Player Inspector](docs/screenshots/inspector.png)

<!-- Screenshot 3: profile.png — Career Profile & Competitive Diagnostic Center (performance chart, multi-source rank blend or 1v1 Compare). Recommended: 1600x900 or 1920x1080 PNG -->
![Profile & Analytics](docs/screenshots/profile.png)

<details>
<summary><b>Expand more screenshots (Records / Friends Hub / Diagnostic Center)</b></summary>

![Performance Records & Charts](docs/screenshots/records.png)

![Friends Hub](docs/screenshots/friends.png)

![CS2 Competitive Diagnostic Center](docs/screenshots/diagnostic.png)

</details>

---

## Key Features

Top 5 highlights:

- **Multi-Source Player Lookup & Blending:** Paste a `Steam64 ID` or profile URL from Leetify, csst.at, cstracker.gg, or app.scope.gg to combine publicly displayed rank, K/D, Win%, HS%, and ADR data, or browse the source side-by-side in the 50/50 split pane.
- **VAC & Platform Ban Badges:** Highlights players with recorded VAC, Steam, or external platform bans across player cards, match pickers, and profiles.
- **Encounter Counter & Notes:** Counts how many cached matches you have played *with* or *against* each player, paired with custom tags and notes.
- **1v1 Head-to-Head Compare (VS):** Compare any two players side-by-side in the **1v1 Compare** tab (or via any **VS** button) with a 6-axis radar chart and metric bars.
- **CS2 Official GSI Live Scores & Post-Match Auto-Sync:** Listens strictly on `127.0.0.1:47321` and triggers sync automatically when a match finishes, with optional system-tray and Windows toast notifications.

<details>
<summary><b>Expand full feature list</b></summary>

- **Full-Screen Isolated Player Inspector:** Click any player to open completely isolated **Match / Profile / Records** sub-tabs with breadcrumbs and multi-level Back navigation.
- **Context-Aware Right Navigation Dock:** Switches into **Inspect Mode** when viewing another player (Other/Friend badge, quick **My** return button, and **VS** shortcut).
- **Standalone Friends Hub:** Inspecting strangers never auto-adds them; use explicit `☆ / ★` buttons to manage **My Friends**, **Recent Lookups**, and **Suggested Teammates**.
- **Scoped Auto-Sync:** Automatically fetches supplemental `csst.at` data **only for your own profile and manually saved friends**; strangers remain on-demand.
- **CS2 Competitive Diagnostic Center (bottom-right Coach button):** Compares wins vs losses across 6 technical pillars (Aim & Mechanics, Firepower, T/CT Side Balance, Teamplay & Trading, Utility & Economy, Clutch/Fatigue/Tilt), identifying top bottlenecks, losing maps, and practice drills.
- **OP Score & MVP / ACE Badges:** Calculates `0.0–10.0` match impact scores and lobby rankings.
- **Records Charts & PNG Share Cards:** Toggle line/bar charts, MA5 moving average, and copy shareable PNG cards (`Ctrl+V` into Discord).
- **Bilingual UI & Themes:** Traditional Chinese / English toggle, 6 themes (Pure Black, Dark, Light, Glass, Glow Glass, System), custom accent colors, and text/number scaling.
- **Startup Splash & In-App Updates:** Customize splash (B&W / GIF / MP4 / Off) and check or install GitHub updates directly inside Settings.

</details>

---

## Installation & Updates

### Fresh Install (V4)

1. Go to [GitHub Releases (`V4`)](https://github.com/KaiKai8712/LeetifyStatsPC/releases/tag/V4).
2. Download **`aa_Download_This_LeetifyStatsPC.zip`**.
3. Extract to any writable folder (e.g., `D:\Apps\LeetifyStatsPC\`; avoid `Program Files`).
4. Run **`LeetifyStatsPC.exe`**.

> **Windows SmartScreen Warning:** `LeetifyStatsPC.exe` is an unsigned indie open-source binary, so Windows SmartScreen may show a warning on first launch. Only download from this repository's [Releases page](https://github.com/KaiKai8712/LeetifyStatsPC/releases), and optionally verify its SHA-256 hash in PowerShell with `Get-FileHash LeetifyStatsPC.exe -Algorithm SHA256` against the release asset `digest`.

### Upgrading Existing Installations (Keep Data)

- Download **`Upgrade_to_V4_KeepData.bat`** from the [V4 Release](https://github.com/KaiKai8712/LeetifyStatsPC/releases/tag/V4), place it in your existing app folder, and run it to update while preserving all local sessions, preferences, and caches.
- Ongoing updates can also be checked or enabled inside **Settings → General & Updates**.

### Package Contents (`aa_Download_This_LeetifyStatsPC.zip`, Zero Personal Data)

| File / Folder | Description |
| :--- | :--- |
| `LeetifyStatsPC.exe` | Windows x64 desktop executable (C# WinForms) |
| `dashboard.html` | Frontend analytics dashboard, charts, and Diagnostic Center |
| `app.ico` | Application icon |
| `Microsoft.Web.WebView2.*.dll` / `WebView2Loader.dll` | Microsoft Edge WebView2 runtime dependencies |
| `src/LeetifyStatsPC.cs` | Single-file C# WinForms host source code |
| `src/rebuild_LeetifyStatsPC.bat` | One-click local rebuild script |

---

## Data & Privacy

This app has **no developer backend server or telemetry**. All data stays locally inside your application folder:

- **Local files:** `session.json`, `prefs.json`, `cache_*.json` (match/profile caches), and `WebView2Data/` (embedded browser storage). Nothing is uploaded to any developer-controlled server.
- **Plain-text `session.json` notice:** `session.json` is stored in **plain-text JSON** on disk and includes your `steam64` ID, UI preferences, and optional Leetify `apiKey` (if entered). **Do not share your entire app folder or `session.json` with others.**
- **No Built-In API Key:** This app does not bundle any hardcoded Leetify API key. Basic profiles and recent matches work without a key via public web endpoints; you may optionally enter your own free Leetify API key for extended match history, stored only locally in `session.json`.
- **Authentication & In-Memory Bearer Token:** Login happens directly against the official Leetify website inside the embedded **Microsoft Edge WebView2** control. This app **never handles, reads, or stores your Steam password**. After sign-in, the app temporarily holds the `Authorization: Bearer` token issued by Leetify **in memory only** to call `api.cs-prod.leetify.com` and sync your own data. It is **never written to disk**, **never sent to any server other than Leetify**, and is cleared on app exit or account switch.
- **Updates & Integrity:** Updates are fetched from the GitHub Releases API, extracted to a temp folder, and SHA-256 verified (`LeetifyStatsPC.exe` and `dashboard.html`) against the release `digest` before any existing files are overwritten. Any mismatch or missing digest aborts the update and deletes temp files.

---

## Technical Architecture

- **Host (`LeetifyStatsPC.cs`):** Single-file **C# .NET WinForms + dual WebView2** host with shared `CoreWebView2Environment`, single-instance `Mutex` wake-up, optional system tray, and data-preserving updater.
- **Rate Limiting & Caching:** Built-in pacing and `HTTP 429` cooldown backoff on public API requests, backed by local `cache_*.json` files and Encounter indexing.
- **Official CS2 GSI:** Loopback-only HTTP listener on `127.0.0.1:47321` with one-click installation of `gamestate_integration_leetifystats.cfg` (no admin required, no game memory access).
- **Frontend (`dashboard.html`):** Single-file HTML / CSS / JavaScript containing Match, Profile, Records, Friends Hub, and the CS2 Competitive Diagnostic Center.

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
