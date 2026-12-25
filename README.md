# LeetifyStatsPC (V1)

## Overview
LeetifyStatsPC is a Windows desktop utility built for Counter-Strike 2 (CS2) players to monitor matches and inspect Leetify statistics. By combining an embedded browser with automated data syncing, it displays up-to-date match stats, automatically fetches official Aim/Utility (A/U) and profile metrics for every player in the match, shows official and FACEIT ranks (current, all-time peak, and estimated ranks for unranked players), tracks historical performance trends (`1D` / `3D` / `5D` / `30D` / `All Time`) for both yourself and any other player, and supports optional auto-update or manual update directly from this GitHub repository.

## What's Included
This V1 release is structured around the following core files (excluding personal session files, local caches, and custom media; repository documentation is published first, with binaries and source files to be uploaded next):

- `LeetifyStatsPC.exe`: Windows desktop executable
- `LeetifyStatsPC.cs`: Single-file C# WinForms source code
- `dashboard.html`: Frontend analytics dashboard and historical chart interface
- `app.ico`: Application icon
- `Microsoft.Web.WebView2.Core.dll` / `Microsoft.Web.WebView2.WinForms.dll` / `WebView2Loader.dll`: WebView2 runtime dependencies
- `重新編譯_LeetifyStatsPC.bat`: One-click local rebuild batch script

## How to Use
1. **Launch**: Extract all files into the same folder and double-click `LeetifyStatsPC.exe` (opens in Stats mode by default).
2. **Sign In & Auto-Sync**: Click **Login** to sign in to your Leetify account through the embedded browser. Once signed in, the app fetches your latest matches and automatically syncs in the background every 3 minutes.
3. **Player Inspection & Split View**:
   - Click any player's name in a match to automatically switch to a side-by-side 50/50 split view (stats on the left, the player's Leetify profile on the right).
   - Auto-refresh automatically pauses in 50/50 or Web mode; switching back to Stats mode triggers an immediate refresh and resumes the 3-minute sync interval.
4. **Personal & All-Player History**: Open **My History** (top right) or click **History** on any player card to view line/bar trend charts and per-match breakdowns for yourself, match participants, friends, or any player by Steam64 ID or Leetify profile URL.
5. **Updates (Auto & Manual)**: Open **Settings** to choose whether to enable **Auto-Update** (automatically checks GitHub on startup and updates when a newer version is available) or use **Manual Update** (check and install updates only when you click the button). Updating preserves all local personal data (`session.json`, caches, `WebView2Data`, and custom `media`).
6. **Settings & Rebuilding**: Configure language (Traditional Chinese / English), auto-sync toggle, API key, update preferences, and startup animation inside **Settings**. After editing `LeetifyStatsPC.cs`, run `重新編譯_LeetifyStatsPC.bat` to recompile the executable.

## Technical Implementation
- **Desktop Architecture (C# WinForms + WebView2)**: Implemented as a single-file C# WinForms application (`LeetifyStatsPC.cs`) using a `SplitContainer` and multiple `WebView2` instances sharing a single `CoreWebView2Environment` to host the frontend dashboard (`dashboard.html`), the embedded Leetify web view, and a background scraper instance.
- **Hybrid Data Collection (Public API + DOM Scraping)**:
  - Queries the Leetify Public API (`api-public.cs-prod.leetify.com`) via `HttpClient` for base match and player statistics while capturing session state inside the embedded browser.
  - Fills in official A/U and profile metrics unavailable from the public API through a two-stage process: scanning `<leetify-cs-mini-profile>` elements on the match overview page, followed by low-rate background profile scraping for any remaining players.
- **Local Caching & Rate-Limit Protection**:
  - Uses `SemaphoreSlim` to throttle concurrency and enforce minimum request gaps (`>= 650ms` for Public API calls, `>= 2.6s` for background profile scrapes), alongside a rate-limit cooldown window.
  - Persists match and player caches locally in JSON (24-hour TTL for valid profiles, 6-hour negative cache for private profiles) to minimize redundant requests.
- **Sync Scheduling**: Uses a WinForms `Timer` to drive the 3-minute background polling cycle, dynamically pausing or resuming based on the active view mode (Stats / 50-50 / Web).
- **GitHub Update Mechanism (Auto & Manual)**: Queries the GitHub API for `Sunkevin111/LeetifyStatsPC` (`releases/latest` with `commits/main` fallback) without requiring a local Git installation. Users can toggle auto-update on/off or trigger manual updates in Settings; updates download the latest package, exclude local user data files, and run a temporary updater script to safely replace program files after exit and relaunch `LeetifyStatsPC.exe`.
