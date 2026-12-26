# LeetifyStatsPC (V2)

## Overview

LeetifyStatsPC is a Windows desktop utility built for Counter-Strike 2 (CS2) players to monitor matches and inspect Leetify statistics. Combining an embedded browser with automated data syncing, it displays up-to-date match stats with official CS2 map icons, automatically fetches official Aim/Utility (A/U) and profile metrics for every player in the match, displays official Premier/Competitive and FACEIT ranks (current, all-time peak, and estimated ranks for unranked players), tracks historical performance trends (`1D` / `3D` / `5D` / `30D` / `All Time`, by Match count or Days), and supports one-click auto or manual updates directly from this GitHub repository.

## What's New in V2

- **Glass & Glow Glass Themes + DWM Title Bar Sync:** Translucent frosted-glass UI themes with a custom background tint picker (`glassBg`) and real-time Windows DWM title bar color matching.
- **Official CS2 Map Icons & Custom Match Picker:** Replaced the native dropdown with a frosted-glass match selector showing official CS2 map icons, match timestamps, and `WIN` / `LOSS` / `DRAW` badges (also shown in the top HUD and Recent Matches rail).
- **Typography & Scoreboard Overhaul:** Uses `D-DIN` for numeric stats and `Euclid Circular` for UI text, paired with an enlarged borderless Leetify-style colored scoreboard and larger `WIN` / `LOSS` / `DRAW` status badge.
- **Redesigned Branding & Startup Splash:** New minimalist black-and-white geometric app icon (`app.ico`) and an animated `Leetify Stats PC` startup splash with an enlarged `WELCOME · username` greeting.
- **Streamlined Toolbar & Settings:** Added a circular Steam avatar at the top-left, moved Switch Account to Settings → General, relocated Split/Stats/Web view toggles to the top-right, replaced on/off buttons with pill toggle switches, and added a 1–30 minute `Auto-fetch MatchStats` interval slider.
- **Records & Bug Fixes:** Added a `Match` / `Days` mode toggle (with `All Time` pulling official profile stats), fixed a `ReferenceError` affecting Map Breakdown and Match History Ledger, fixed friend display name resolution, and completed full English translation (including the smurf-detection banner).

## What's Included

The clean V2 release package (`aa_Download_This_LeetifyStatsPC.zip`) contains only runtime and source files (zero personal sessions, local caches, or API keys):

- `LeetifyStatsPC.exe`: Windows desktop executable (at package root)
- `dashboard.html`: Frontend analytics dashboard and historical chart interface
- `app.ico`: Application icon
- `Microsoft.Web.WebView2.Core.dll` / `Microsoft.Web.WebView2.WinForms.dll` / `WebView2Loader.dll`: WebView2 runtime dependencies
- `src/LeetifyStatsPC.cs`: Single-file C# WinForms source code
- `src/rebuild_LeetifyStatsPC.bat`: One-click local rebuild batch script

## How to Use

- **Download & Launch:** Download `aa_Download_This_LeetifyStatsPC.zip` from the latest GitHub Release, extract all files into one folder, and double-click `LeetifyStatsPC.exe` (opens in Stats mode by default).
- **Sign In & Auto-Sync:** Click Login to sign in to your Leetify account through the embedded browser. Once signed in, the app fetches your latest matches and automatically syncs in the background on your configured interval (1–30 minutes in Settings).
- **Player Inspection & Split View:**
  - Click any player's name in a match to switch to a side-by-side 50/50 split view (stats on the left, the player's Leetify profile on the right).
  - Auto-refresh pauses automatically in 50/50 or Web mode; switching back to Stats mode triggers an immediate refresh and resumes auto-sync.
- **Personal & All-Player History:** Open My History or click History on any player card to inspect trend charts and per-match breakdowns by Match count or Days for yourself, match participants, friends, or any player by Steam64 ID or Leetify profile URL.
- **Updates (Auto & Manual):** Configure Auto-Update on startup or trigger Manual Update inside Settings. Updating preserves all local personal data (`session.json`, caches, `WebView2Data`, and custom media).
- **Settings & Rebuilding:** Customize language (Traditional Chinese / English), theme (including Glass / Glow Glass and custom background tint), auto-sync interval, API key, update preferences, and startup animation in Settings. After editing `src/LeetifyStatsPC.cs`, run `src/rebuild_LeetifyStatsPC.bat` to recompile `LeetifyStatsPC.exe`.

## Technical Implementation

- **Desktop Architecture (C# WinForms + WebView2):** Implemented as a single-file C# WinForms application (`LeetifyStatsPC.cs`) using a `SplitContainer` and multiple WebView2 instances sharing a single `CoreWebView2Environment` to host `dashboard.html`, the embedded Leetify web view, and a background scraper instance, with Windows DWM (`DwmSetWindowAttribute`) caption and text color theming.
- **Hybrid Data Collection (Public API + DOM Scraping):**
  - Queries the Leetify Public API (`api-public.cs-prod.leetify.com`) via `HttpClient` for base match and player statistics while capturing session state inside the embedded browser.
  - Fills in official A/U and profile metrics unavailable from the public API by scanning `<leetify-cs-mini-profile>` elements on the match overview page, followed by low-rate background profile scraping for any remaining players.
- **Local Caching & Rate-Limit Protection:**
  - Uses `SemaphoreSlim` to throttle concurrency and enforce minimum request gaps (`>= 650ms` for Public API calls, `>= 2.6s` for background profile scrapes), alongside a rate-limit cooldown window.
  - Persists match and player caches locally in JSON (24-hour TTL for valid profiles, 6-hour negative cache for private profiles) to minimize redundant requests.
- **Sync Scheduling:** Uses a WinForms `Timer` driven by the user's configured sync interval, dynamically pausing or resuming based on the active view mode (Stats / 50-50 / Web).
- **GitHub Update Mechanism (Auto & Manual):** Queries the GitHub API for `KaiKai8712/LeetifyStatsPC` (`releases/latest` with `commits/main` fallback) without requiring a local Git installation, downloads the latest package while preserving local user data, and safely replaces program files before relaunching `LeetifyStatsPC.exe`.
