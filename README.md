# LeetifyStatsPC

## Overview

LeetifyStatsPC is a Windows desktop utility built for Counter-Strike 2 (CS2) players to monitor matches and inspect Leetify statistics. Combining an embedded browser with automated data syncing, it displays up-to-date match stats with official CS2 map icons, fetches official Aim/Utility (A/U) and profile metrics for every player in the match, shows official Premier/Competitive and FACEIT ranks (current, all-time peak, and estimated ranks for unranked players), tracks historical performance trends for yourself and any other player, and supports optional auto-update or manual update directly from this GitHub repository. Everything runs **100% locally on your Windows PC**—there is no developer backend server, cloud sync, or telemetry.

## Key Features

- **Live Match Analytics & Official CS2 Map Icons:** Displays borderless Leetify-style match scoreboards (`D-DIN` numbers + `Euclid Circular` text), official CS2 map icons across the top HUD, match selector, and Recent Matches rail, and `WIN` / `LOSS` / `DRAW` badges on every match.
- **Official A/U & Rank Insights:** Automatically fetches official Aim/Utility ratings, Premier/Competitive and FACEIT ranks (current, all-time peak, and estimated), and smurf-detection indicators for all players in a match.
- **Historical Performance Tracking:** View line/bar trend charts, skill telemetry, map breakdowns, and per-match ledgers for yourself, match participants, friends, or any player via Steam64 ID or Leetify profile URL.
- **Deep Appearance & Splash Customization:** Includes 6 theme modes (including translucent `Glass` and `Glow Glass`), custom accent and backdrop color pickers, real-time Windows DWM title bar color sync, and customizable startup splash animations (B&W, GIF, MP4, or Off).
- **Flexible Layout & Multilingual UI:** Switch seamlessly between **Stats**, **50/50 Split**, and **Web** modes, adjust background auto-sync intervals (1–30 minutes), and switch between Traditional Chinese and English on the fly.

## Appearance & Customization

Open **Settings** from the dashboard toolbar to personalize the interface:

### Themes & Window Chrome (`Settings → Appearance`)
- **6 Theme Modes:**
  - **Dark Terminal:** Default high-contrast dark analytics theme.
  - **Glass:** Translucent frosted-glass cards with backdrop blur over a customizable dark backdrop.
  - **Glow Glass:** Frosted-glass UI enhanced with a soft, luminous ambient background glow.
  - **Pure Black:** True-black, OLED-friendly minimal theme.
  - **Light Terminal:** Clean, high-contrast light mode.
  - **System:** Automatically follows your Windows light/dark theme setting.
- **Windows DWM Title Bar Sync:** The native Windows title bar, caption text, and top/bottom bars automatically update in real time to match your active theme and Glass background color.
- **Primary Accent Color:** Pick from 5 quick presets (`#2962FF`, `#089981`, `#F23645`, `#F59E0B`, `#7C3AED`) or any custom hex color via the color picker. The **Fetch A/U** action button automatically shifts its highlight color when your chosen accent is too close to pink to keep button contrast clear.
- **Glass / Glow Glass Background Tint:** Customize the base backdrop color for Glass themes with 5 presets (`#0B1120` Deep Sea Blue, `#0F0A1F` Aurora Purple, `#071A1A` Forest Teal, `#1C0B16` Neon Berry, `#141418` Graphite) or any custom hex color via the color picker.

### Startup Splash Screen (`Settings → Startup Splash`)
- **Animation Modes:** Choose between **Black & White** (animated `Leetify Stats PC` typography and `WELCOME · username` greeting), **GIF Animation**, **MP4 Video**, or **Off**.
- **Display Duration:** Set the splash duration to **2s**, **3s**, **5s**, or **Until Video Ends**.
- **GIF & Video Sources:** Search the built-in online GIF gallery (with quick tags such as `CS2`, `Minimal Dark`, `Cyber Dark`, `Terminal`, and `Anime Dark`), pick a local `.gif` / `.mp4` / `.webm` file, or paste any direct media URL. Click **Preview Splash** to test immediately.

## Detailed Usage Guide

### 1. Download & First Launch
1. Download `aa_Download_This_LeetifyStatsPC.zip` from the latest GitHub Release.
2. Extract all files into the same folder (keep `LeetifyStatsPC.exe`, `dashboard.html`, `app.ico`, and the WebView2 `.dll` files together).
3. Double-click `LeetifyStatsPC.exe` to launch (opens in **Stats** mode by default).

### 2. Sign In & Account Management
- Click **Login** to sign in to your Leetify account inside the embedded browser. Once signed in, your circular Steam avatar appears at the top-left of the toolbar and your latest matches load automatically.
- To switch accounts or re-authenticate later, open `Settings → General & Updates → Account` and click **Switch Account** or **Re-login Leetify**.

### 3. Navigating Matches & View Modes
- **Match Selector:** Use the custom frosted-glass match picker in the top bar (showing official CS2 map icons, match date/time, and `WIN` / `LOSS` / `DRAW` tags) or the right-rail **Recent Matches** list to jump between matches.
- **View Modes (Top-Right):**
  - **Stats:** Full-width analytics dashboard.
  - **50/50 Split:** Analytics dashboard on the left, live Leetify web view on the right.
  - **Web:** Full-width embedded Leetify browser.
- **Toolbar Actions:** Click **Fetch A/U** to trigger an on-demand Aim/Utility & profile scrape for players in the current match, or use the icon buttons to sync match data or reload the view.

### 4. Inspecting Players & Historical Records
- **Instant Profile Split:** Click any player's name on the scoreboard to automatically open **50/50 Split** mode with that player's Leetify profile loaded on the right.
- **My Records & All-Player History:** Click **My Records** (or **History** on any player card, or look up any saved Friend, Steam64 ID, or Leetify profile URL) to inspect trend charts, **Period Skill Telemetry**, **Map Breakdown**, and **Match Ledger**.
- **Match vs. Days Mode:** Switch between **Match** count mode and **Days** mode (`1D` / `3D` / `5D` / `30D` / `All Time`, where `All Time` pulls official lifetime profile statistics).

### 5. Auto-Sync, Language, API Key & Updates (`Settings → General & Updates`)
- **Background Auto-Sync:** Toggle **Auto-fetch MatchStats** on or off and adjust the refresh interval slider between **1 and 30 minutes** (default: 3 minutes). Auto-sync automatically pauses while you are in **50/50 Split** or **Web** mode, and resumes with an immediate sync when returning to **Stats** mode.
- **Language:** Switch between **繁體中文 (Traditional Chinese)** and **English** instantly without restarting.
- **Leetify API Key (Optional):** Paste your personal Leetify API Key (or click **Get Free Key** to open Leetify's developer page) to improve public API stability.
- **GitHub Updates:** Toggle **Auto-update on startup** to check GitHub automatically on launch, or leave it off and use **Check for Updates** / **Update Now & Restart** manually. Updating preserves all local personal data (`session.json`, `cache_*.json`, `WebView2Data`, and custom media).
- **Local Rebuilding:** After editing `src/LeetifyStatsPC.cs`, run `src/rebuild_LeetifyStatsPC.bat` to recompile `LeetifyStatsPC.exe` locally.

## What's Included

The clean release package (`aa_Download_This_LeetifyStatsPC.zip`) contains only runtime and source files (no personal sessions, local caches, or API keys):

- `LeetifyStatsPC.exe`: Windows desktop executable
- `dashboard.html`: Frontend analytics dashboard and historical chart interface
- `app.ico`: Application icon
- `Microsoft.Web.WebView2.Core.dll` / `Microsoft.Web.WebView2.WinForms.dll` / `WebView2Loader.dll`: WebView2 runtime dependencies
- `src/LeetifyStatsPC.cs`: Single-file C# WinForms source code
- `src/rebuild_LeetifyStatsPC.bat`: One-click local rebuild batch script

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

## Disclaimer

- **Unofficial Third-Party Tool:** LeetifyStatsPC is an independent, unofficial desktop utility and is **not affiliated with, endorsed by, or officially connected to Leetify, Valve Corporation, Counter-Strike 2 (CS2), Steam, or FACEIT**. All product names, logos, map icons, and statistics belong to their respective owners.
- **No Warranty:** This software is provided **"as is"**, without warranty of any kind. Because it relies on third-party web interfaces and public APIs, certain features may break or require updates if upstream services change.
- **100% Local Execution & Privacy:** LeetifyStatsPC runs **entirely locally on your Windows PC**. All UI rendering, API requests, page parsing, login sessions (`session.json`), WebView2 browser data (`WebView2Data`), optional API keys, and match/player caches stay on your own computer and are never transmitted to any developer-controlled or third-party relay server (only direct requests to official Leetify and GitHub endpoints are made). You are responsible for keeping your local files and credentials secure and for using this tool in accordance with Leetify's Terms of Service.
