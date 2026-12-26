# LeetifyStatsPC

**Platform:** Windows · **Runtime:** .NET WinForms + WebView2 · **Execution:** 100% Local · **Status:** Unofficial Companion App

> [!IMPORTANT]
> **Unofficial & 100% Local:** LeetifyStatsPC is an independent, non-commercial desktop companion viewer for Counter-Strike 2 (CS2) match statistics. It runs **100% locally on your Windows PC**, never touches CS2 game memory or files, and is **not affiliated with or endorsed by Leetify, Valve Corporation, Steam, or FACEIT**.

[Overview](#overview) · [Features](#key-features) · [Appearance](#appearance--customization) · [Usage Guide](#detailed-usage-guide) · [Technical Architecture](#technical-implementation) · [Legal & Disclaimer](#legal-notice--disclaimer)

## Overview

LeetifyStatsPC is a lightweight Windows desktop utility built for Counter-Strike 2 (CS2) players to view match analytics and personal performance trends from Leetify in a dedicated, customizable interface. By pairing an embedded WebView2 browser with rate-limited data syncing, it displays match scoreboards with official CS2 map icons, retrieves public Aim/Utility (A/U) and profile metrics, shows Premier/Competitive and FACEIT ranks (current, all-time peak, and estimated), tracks historical trends, and supports optional auto or manual updates from this repository.

Everything runs **100% locally on your Windows PC**—there is no developer backend server, cloud sync, analytics tracking, or telemetry.

## Key Features

- **Live Match Analytics & Official CS2 Map Icons:** Borderless Leetify-style scoreboards (`D-DIN` numbers + `Euclid Circular` UI text), official CS2 map icons across the top HUD, match selector, and Recent Matches rail, plus `WIN` / `LOSS` / `DRAW` badges on every match.
- **Public A/U & Rank Insights:** Displays Aim/Utility ratings, Premier/Competitive and FACEIT ranks (current, all-time peak, and estimated), and smurf-detection indicators for players in your matches.
- **Historical Performance Tracking:** Line/bar trend charts, Period Skill Telemetry, Map Breakdown, and Match Ledger for yourself, teammates/opponents, friends, or any player via Steam64 ID or Leetify profile URL.
- **Deep Appearance & Splash Customization:** 6 theme modes (including translucent `Glass` and `Glow Glass`), custom accent and backdrop color pickers, real-time Windows DWM title bar color sync, and customizable startup splash animations.
- **Flexible Layout & Multilingual UI:** Switch seamlessly between **Stats**, **50/50 Split**, and **Web** modes, configure background auto-sync intervals (1–30 minutes), and switch between Traditional Chinese and English on the fly.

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
- **Windows DWM Title Bar Sync:** The native Windows title bar, caption text, and top/bottom toolbars automatically update in real time to match your active theme and Glass background color.
- **Primary Accent Color:** Pick from 5 quick presets (`#2962FF`, `#089981`, `#F23645`, `#F59E0B`, `#7C3AED`) or any custom hex color via the color picker. The **Fetch A/U** button automatically shifts its highlight color when your chosen accent is too close to pink to keep contrast legible.
- **Glass / Glow Glass Background Tint:** Customize the base backdrop color for Glass themes with 5 presets (`#0B1120` Deep Sea Blue, `#0F0A1F` Aurora Purple, `#071A1A` Forest Teal, `#1C0B16` Neon Berry, `#141418` Graphite) or any custom hex color.

### Startup Splash Screen (`Settings → Startup Splash`)
- **Animation Modes:** Choose between **Black & White** (animated `Leetify Stats PC` typography and `WELCOME · username` greeting), **GIF Animation**, **MP4 Video**, or **Off**.
- **Display Duration:** Set the splash duration to **2s**, **3s**, **5s**, or **Until Video Ends**.
- **GIF & Video Sources:** Search the built-in online GIF gallery (quick tags: `CS2`, `Minimal Dark`, `Cyber Dark`, `Terminal`, `Anime Dark`), pick a local `.gif` / `.mp4` / `.webm` file, or paste any direct media URL. Click **Preview Splash** to test immediately.

## Detailed Usage Guide

### 1. Download & First Launch
1. Download `aa_Download_This_LeetifyStatsPC.zip` from the latest GitHub Release.
2. Extract all files into the same folder (keep `LeetifyStatsPC.exe`, `dashboard.html`, `app.ico`, and the WebView2 `.dll` files together).
3. Double-click `LeetifyStatsPC.exe` to launch (opens in **Stats** mode by default).

### 2. Sign In & Account Management
- Click **Login** to sign in to your own Leetify account inside the embedded browser. Once signed in, your circular Steam avatar appears at the top-left of the toolbar and your latest matches load automatically.
- To switch accounts or re-authenticate later, open `Settings → General & Updates → Account` and click **Switch Account** or **Re-login Leetify**.

### 3. Navigating Matches & View Modes
- **Match Selector:** Use the frosted-glass match picker in the top bar (showing official CS2 map icons, timestamps, and `WIN` / `LOSS` / `DRAW` tags) or the right-rail **Recent Matches** list to switch matches.
- **View Modes (Top-Right):**
  - **Stats:** Full-width analytics dashboard.
  - **50/50 Split:** Analytics dashboard on the left, live Leetify web view on the right.
  - **Web:** Full-width embedded Leetify browser.
- **Toolbar Actions:** Click **Fetch A/U** to trigger an on-demand Aim/Utility & profile lookup for players in the current match, or use the icon buttons to sync match data or reload the view.

### 4. Inspecting Players & Historical Records
- **Instant Profile Split:** Click any player's name on the scoreboard to open **50/50 Split** mode with that player's Leetify profile on the right.
- **My Records & All-Player History:** Click **My Records** (or **History** on any player card, or search any saved Friend, Steam64 ID, or Leetify profile URL) to inspect trend charts, **Period Skill Telemetry**, **Map Breakdown**, and **Match Ledger**.
- **Match vs. Days Mode:** Switch between **Match** count mode and **Days** mode (`1D` / `3D` / `5D` / `30D` / `All Time`, where `All Time` pulls lifetime profile statistics).

### 5. Auto-Sync, Language, API Key & Updates (`Settings → General & Updates`)
- **Background Auto-Sync:** Toggle **Auto-fetch MatchStats** on or off and adjust the refresh interval slider between **1 and 30 minutes** (default: 3 minutes). Auto-sync pauses automatically in **50/50 Split** or **Web** mode and resumes when returning to **Stats** mode.
- **Language:** Switch between **繁體中文 (Traditional Chinese)** and **English** instantly without restarting.
- **Leetify API Key (Optional):** Paste your personal Leetify API Key (or click **Get Free Key** to open Leetify's developer page) to improve public API reliability.
- **GitHub Updates:** Toggle **Auto-update on startup** to check GitHub automatically on launch, or use **Check for Updates** / **Update Now & Restart** manually. Updating preserves all local personal files (`session.json`, `cache_*.json`, `WebView2Data`, and custom media).
- **Local Rebuilding:** After editing `src/LeetifyStatsPC.cs`, run `src/rebuild_LeetifyStatsPC.bat` to recompile `LeetifyStatsPC.exe` locally.

## What's Included

The clean release package (`aa_Download_This_LeetifyStatsPC.zip`) contains only runtime and source files (zero personal sessions, local caches, or API keys):

| File | Description |
| :--- | :--- |
| `LeetifyStatsPC.exe` | Windows desktop executable |
| `dashboard.html` | Frontend analytics dashboard and chart interface |
| `app.ico` | Application icon |
| `Microsoft.Web.WebView2.*.dll` / `WebView2Loader.dll` | Microsoft Edge WebView2 runtime dependencies |
| `src/LeetifyStatsPC.cs` | Single-file C# WinForms source code |
| `src/rebuild_LeetifyStatsPC.bat` | One-click local rebuild script |

## Technical Implementation

- **Desktop Architecture (C# WinForms + WebView2):** Built as a single-file C# WinForms application (`LeetifyStatsPC.cs`) using a `SplitContainer` and WebView2 instances sharing a single `CoreWebView2Environment` to host `dashboard.html` and the embedded Leetify view, with Windows DWM (`DwmSetWindowAttribute`) title bar and caption color syncing.
- **Public API & Client-Side Page Parsing:**
  - Queries the Leetify Public API (`api-public.cs-prod.leetify.com`) via `HttpClient` for base match and player statistics.
  - Reads publicly visible profile summary metrics (such as Aim/Utility ratings) already accessible within the user's own local browser session—without bypassing authentication, paywalls, or anti-bot protections.
- **Rate Limiting & Local Caching (Server-Friendly Design):**
  - Enforces strict concurrency limits (`SemaphoreSlim`) and minimum request spacing (`>= 650ms` for Public API requests, `>= 2.6s` for profile page reads), along with automatic cooldown backoff on rate limits.
  - Persists match and player data locally in JSON (24-hour TTL for valid profiles, 6-hour negative cache for private profiles) to avoid redundant network requests.
- **Sync Scheduling:** Uses a WinForms `Timer` driven by the user's configured sync interval, automatically pausing in Split/Web views and resuming in Stats view.
- **GitHub Update Mechanism:** Queries the GitHub API for `KaiKai8712/LeetifyStatsPC` (`releases/latest` with `commits/main` fallback) without requiring a local Git installation, safely replacing program files while preserving all local user data.

## Legal Notice & Disclaimer

> [!CAUTION]
> Please read the following notices before using or distributing this software.

1. **Non-Affiliation & Trademarks:** LeetifyStatsPC is an independent, unofficial, non-commercial hobby and educational project. It is **not affiliated with, authorized, maintained, sponsored, or endorsed by Leetify, Valve Corporation, Counter-Strike 2 (CS2), Steam, or FACEIT**. All product names, trademarks, logos, map icons, and game data remain the property of their respective owners and are used solely for identification and display purposes.
2. **No Game Process Interference (Read-Only Web Viewer):** This application operates strictly as a standalone desktop web/API viewer. It **never reads, modifies, hooks, or injects into Counter-Strike 2 game files, game memory, or Valve Anti-Cheat (VAC)**.
3. **100% Local Execution & Zero Data Collection:** All UI rendering, API requests, page parsing, login sessions (`session.json`), WebView2 browser storage (`WebView2Data`), optional API keys, and caches run and remain **entirely locally on your own Windows PC**. No data is collected, stored, or transmitted to any developer-controlled or third-party relay server—the app communicates directly with official Leetify and GitHub endpoints only.
4. **Responsible Use & Third-Party Terms of Service:** This software is intended strictly for personal, non-commercial use and includes built-in request throttling and local caching to minimize load on external services. You are solely responsible for complying with the Terms of Service of Leetify, Steam, Valve, and any other third-party platform, as well as for keeping your local credentials and API keys secure. The author assumes no responsibility or liability for account restrictions, rate limits, bans, or other consequences arising from misuse, excessive polling, or unauthorized modifications.
5. **No Warranty & Limitation of Liability:** This software is provided **"AS IS"**, without warranty of any kind, express or implied, including but not limited to warranties of merchantability, fitness for a particular purpose, accuracy, or non-infringement. Because it relies on third-party web layouts and public APIs, features may break or stop working without notice if upstream services change. In no event shall the author or contributors be liable for any direct, indirect, incidental, or consequential damages arising from the use of or inability to use this software.
6. **Rights Holder & Takedown Notice:** If you are a rights holder or service operator (such as Leetify or Valve) and believe that any part of this repository infringes your intellectual property rights or violates your policies, please open a GitHub Issue or contact the repository owner directly—the relevant content or functionality will be promptly modified or removed in good faith.
