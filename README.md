# LeetifyStatsPC

**Platform:** Windows · **Runtime:** .NET WinForms + WebView2 · **Execution:** 100% Local · **Status:** Unofficial Companion App

> [!IMPORTANT]
> **Unofficial & 100% Local:** LeetifyStatsPC is an independent, non-commercial desktop companion viewer for Counter-Strike 2 (CS2) match statistics. It runs **100% locally on your Windows PC**, never touches CS2 game memory or files, and is **not affiliated with or endorsed by Leetify, Valve Corporation, Steam, or FACEIT**.

[Overview](#overview) · [Features](#key-features) · [Appearance](#appearance--customization) · [Usage Guide](#detailed-usage-guide) · [Technical Architecture](#technical-implementation) · [Legal & Disclaimer](#legal-notice--disclaimer)

## Overview

LeetifyStatsPC is a lightweight Windows desktop utility built for Counter-Strike 2 (CS2) players to inspect match analytics, FACEIT-style player cards, full-screen two-column career profiles, and personal performance trends from Leetify in a dedicated, customizable interface. By pairing an embedded WebView2 browser with rate-limited data syncing, it displays match scoreboards with official CS2 map icons, retrieves public Aim/Utility (A/U) and profile telemetry, shows Premier/Competitive and FACEIT ranks (current, all-time peak, and estimated), tracks historical trends, and checks for updates on startup without requiring Git or Administrator privileges.

Everything runs **100% locally on your Windows PC**—there is no developer backend server, cloud sync, analytics tracking, or telemetry.

## Key Features

- **Full-Screen FACEIT-Style Profile Dashboard:** Open **Profile** from the right navigation dock for a full-screen two-column dashboard—keeping the side navigation dock accessible to switch views anytime. Includes a left hero avatar sidebar (`88px` circular avatar, cover backdrop, copy Steam64, Leetify & Steam links, CS2 match & Premier/FACEIT summary cards) paired with 4 sub-tabs (`Summary`, `Aim & Util`, `Maps`, `Recent`) featuring an Aim gauge ring, gradient ELO hero banner, smooth SVG Recent Performance area chart, Leetify Rating sparkline, and a `3×2` KPI grid.
- **FACEIT-Style Match-Room Player Cards:** Each player row pairs a clickable Steam avatar (with monogram fallback) and a 5-match `W/L` form strip (hover or click to preview recent performance) with top-right Premier ELO & FACEIT level ring badges, an aligned 5-column metric grid (`RATING`, `K/D/A`, `K/D`, `ADR / HS%`, `AIM / UTIL` with dual mini progress bars), Official Profile A/U/P pill, party stack badges, and a scalable Smurf Index gauge.
- **Independent Friend Switching (Match / Profile / Records):** Every friend in the **Friends** panel features independent **Match**, **Profile**, and **Records** buttons, while pinning **My Account** right at the top—so you can jump directly into any friend's matches, full-screen profile, or trend history with zero extra banners.
- **Unified Global Geometry & Rounded-Square Controls:** Consistent corner radii across the entire desktop app (`10px` outer panels, modals, and right navigation dock; `8px` redesigned WinForms top toolbar buttons, nav items, inputs, and inner cards; rounded-square slider thumbs and toggle switches).
- **Crisp Typography, Live Size Scaling & Full English Mode:** Uses `Montserrat` ExtraBold (`tabular-nums`) for numbers and `Noto Sans TC` Bold for Chinese UI, real-time sliders for **Text Size** (`85%–130%`), **Data / Numbers Size** (`80%–135%`), and **Smurf Index Size** (`70%–220%`) persisted in `prefs.json`, and complete **Traditional Chinese / English** localization across both the dashboard and desktop toolbar.
- **Startup Update Check & Prompt:** Automatically checks GitHub Releases in the background on launch and prompts you only when a newer release is available. Update controls live cleanly inside `Settings → General & Updates`, working without Git or Administrator rights in standard folders (and requesting UAC elevation automatically only for write-protected directories).

## Appearance & Customization

Open **Settings** from the right navigation dock to personalize the interface:

### Themes, Window Chrome & Size Scaling (`Settings → Appearance`)
- **6 Theme Modes:**
  - **Dark Terminal:** Default high-contrast dark analytics theme.
  - **Glass:** Translucent frosted-glass cards with backdrop blur over a customizable dark backdrop.
  - **Glow Glass:** Frosted-glass UI enhanced with a soft, luminous ambient background glow.
  - **Pure Black:** True-black, OLED-friendly minimal theme.
  - **Light Terminal:** Clean, high-contrast light mode.
  - **System:** Automatically follows your Windows light/dark theme setting.
- **Windows DWM Title Bar Sync:** The native Windows title bar, caption text, and rounded top/bottom toolbar buttons automatically update in real time to match your active theme, accent color, and Glass backdrop.
- **Primary Accent Color:** Pick from 5 quick presets (`#2962FF`, `#089981`, `#F23645`, `#F59E0B`, `#7C3AED`) or any custom hex color via the color picker, with automatic contrast protection so ally/enemy bars and buttons remain legible.
- **Glass / Glow Glass Background Tint:** Customize the base backdrop color for Glass themes with 5 presets (`#0B1120` Deep Sea Blue, `#0F0A1F` Aurora Purple, `#071A1A` Forest Teal, `#1C0B16` Neon Berry, `#141418` Graphite) or any custom hex color.
- **Live Size Sliders & Preview Card:** Independently adjust **Text Size** (`85%–130%`), **Data / Numbers Size** (`80%–135%`), and **Smurf Index Size** (`70%–220%`) with rounded-square slider controls, an inline live preview card, one-click reset, and automatic persistence to `prefs.json`.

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

### 3. Navigating Matches, Profiles & Friends
- **Floating Right Navigation Dock:** Switch directly between **Match**, **Profile** (full-screen), **Records**, **Friends**, and **Settings** anytime.
- **Independent Friend Views:** Open **Friends** to jump independently into **Match**, **Profile**, or **Records** for any friend or teammate—or click **My Account** pinned at the top to switch back instantly. While viewing a friend, a compact account chip in the top header lets you switch again with one click.
- **Match Selector:** Use the frosted-glass match picker in the top bar (showing official CS2 map icons, timestamps, and `WIN` / `LOSS` / `DRAW` tags) or the right-rail **Recent Matches** list to switch matches.
- **View Modes (Top-Right):** Switch between **Stats** (full-width dashboard), **50/50 Split**, and **Web** (embedded Leetify browser).

### 4. Auto-Sync, Language, API Key & Updates (`Settings → General & Updates`)
- **Background Auto-Sync:** Toggle **Auto-fetch MatchStats** on or off and adjust the refresh interval slider between **1 and 30 minutes** (default: 3 minutes). Auto-sync pauses automatically in **50/50 Split** or **Web** mode and resumes when returning to **Stats** mode.
- **Language:** Switch between **繁體中文 (Traditional Chinese)** and **English** (full English across toolbar, status messages, cards, charts, profiles, and settings).
- **Leetify API Key (Optional):** Paste your personal Leetify API Key (or click **Get Free Key** to open Leetify's developer page) to improve public API reliability.
- **Git-Free & Non-Admin GitHub Updates:** The app automatically checks GitHub Releases on startup and prompts you only when a new release is detected. Enable **Auto-update from GitHub on startup** to install automatically, or use **Check for Updates** / **Update Now & Restart** / **View Release** inside Settings. Updating preserves all local files (`session.json`, `prefs.json`, `cache_*.json`, `WebView2Data`, and custom media).
- **Local Rebuilding:** After editing `src/LeetifyStatsPC.cs`, run `src/rebuild_LeetifyStatsPC.bat` to recompile `LeetifyStatsPC.exe` locally.

## What's Included

The clean release package (`aa_Download_This_LeetifyStatsPC.zip`) contains only runtime and source files (zero personal sessions, preferences, local caches, or API keys):

| File | Description |
| :--- | :--- |
| `LeetifyStatsPC.exe` | Windows desktop executable |
| `dashboard.html` | Frontend analytics dashboard and chart interface |
| `app.ico` | Application icon |
| `Microsoft.Web.WebView2.*.dll` / `WebView2Loader.dll` | Microsoft Edge WebView2 runtime dependencies |
| `src/LeetifyStatsPC.cs` | Single-file C# WinForms source code |
| `src/rebuild_LeetifyStatsPC.bat` | One-click local rebuild script |

## Technical Implementation

- **Desktop Architecture (C# WinForms + WebView2):** Single-file C# WinForms application (`LeetifyStatsPC.cs`) with custom anti-aliased rounded toolbar buttons, a `SplitContainer` sharing a single `CoreWebView2Environment` to host `dashboard.html` and the embedded Leetify view, Windows DWM (`DwmSetWindowAttribute`) title bar syncing, and a native `prefs.json` persistence bridge.
- **Public API & Client-Side Page Parsing:**
  - Queries the Leetify Public API (`api-public.cs-prod.leetify.com`) via `HttpClient` for base match and player statistics.
  - Reads publicly visible profile summary metrics (such as Aim/Utility ratings) already accessible within the user's own local browser session—without bypassing authentication, paywalls, or anti-bot protections.
- **Rate Limiting & Local Caching (Server-Friendly Design):**
  - Enforces strict concurrency limits (`SemaphoreSlim`) and minimum request spacing (`>= 650ms` for Public API requests, `>= 2.6s` for profile page reads), along with automatic cooldown backoff on rate limits.
  - Persists match and player data locally in JSON (24-hour TTL for valid profiles, 6-hour negative cache for private profiles) to avoid redundant network requests.
- **Non-Admin GitHub Updater:** Checks `releases/latest` on startup, verifies folder write permissions (running silently without Admin in standard folders and prompting UAC only in write-protected directories), extracts with `ZipFile.ExtractToDirectory`, safely handles locked executables via retry/rename, skips identical WebView2 DLLs, and preserves all local user data.

## Legal Notice & Disclaimer

> [!CAUTION]
> Please read the following notices before using or distributing this software.

1. **Non-Affiliation & Trademarks:** LeetifyStatsPC is an independent, unofficial, non-commercial hobby and educational project. It is **not affiliated with, authorized, maintained, sponsored, or endorsed by Leetify, Valve Corporation, Counter-Strike 2 (CS2), Steam, or FACEIT**. All product names, trademarks, logos, map icons, and game data remain the property of their respective owners and are used solely for identification and display purposes.
2. **No Game Process Interference (Read-Only Web Viewer):** This application operates strictly as a standalone desktop web/API viewer. It **never reads, modifies, hooks, or injects into Counter-Strike 2 game files, game memory, or Valve Anti-Cheat (VAC)**.
3. **100% Local Execution & Zero Data Collection:** All UI rendering, API requests, page parsing, login sessions (`session.json`), preferences (`prefs.json`), WebView2 browser storage (`WebView2Data`), optional API keys, and caches run and remain **entirely locally on your own Windows PC**. No data is collected, stored, or transmitted to any developer-controlled or third-party relay server—the app communicates directly with official Leetify and GitHub endpoints only.
4. **Responsible Use & Third-Party Terms of Service:** This software is intended strictly for personal, non-commercial use and includes built-in request throttling and local caching to minimize load on external services. You are solely responsible for complying with the Terms of Service of Leetify, Steam, Valve, and any other third-party platform, as well as for keeping your local credentials and API keys secure. The author assumes no responsibility or liability for account restrictions, rate limits, bans, or other consequences arising from misuse, excessive polling, or unauthorized modifications.
5. **No Warranty & Limitation of Liability:** This software is provided **"AS IS"**, without warranty of any kind, express or implied, including but not limited to warranties of merchantability, fitness for a particular purpose, accuracy, or non-infringement. Because it relies on third-party web layouts and public APIs, features may break or stop working without notice if upstream services change. In no event shall the author or contributors be liable for any direct, indirect, incidental, or consequential damages arising from the use of or inability to use this software.
6. **Rights Holder & Takedown Notice:** If you are a rights holder or service operator (such as Leetify or Valve) and believe that any part of this repository infringes your intellectual property rights or violates your policies, please open a GitHub Issue or contact the repository owner directly—the relevant content or functionality will be promptly modified or removed in good faith.
