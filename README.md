# LeetifyStatsPC

**平台：** Windows x64 · **核心：** Rust + WebView2 · **執行方式：** 100% 本機 · **版本：** V4-Rust · **授權：** [MIT](LICENSE)

> **非官方開源工具 · 100% 本機執行：** 本專案與 Leetify、Valve Corporation、Steam、FACEIT、csst.at、CSTracker 或 SCOPE.GG 無關。程式不讀取或修改 CS2 遊戲記憶體與遊戲檔案（VAC-safe），沒有後端伺服器，也不收集任何遙測資料。

[簡介](#簡介) · [截圖預覽](#截圖預覽) · [核心功能](#核心功能) · [安裝與升級](#安裝與升級) · [資料與隱私](#資料與隱私) · [技術架構](#技術架構) · [English Overview](#english-overview) · [法律聲明](#legal-notice--disclaimer) · [授權](#license)

---

## 簡介

LeetifyStatsPC 是一個給 **CS2（Counter-Strike 2）玩家** 使用的 Windows 桌面戰績與數據分析工具，把 **Leetify**、**csst.at**、**CSTracker** 與 **SCOPE.GG** 的公開玩家數據整合在同一個視窗裡，不用反覆切分頁查人。

目前主力版本為 **V4-Rust**，以原生 Rust + Microsoft Edge WebView2 開發，所有資料與快取都只留在你自己的電腦資料夾中。程式不經手你的 Steam 密碼、不碰 CS2 遊戲記憶體、不連開發者伺服器；官方 GSI 整合只監聽本機迴環位址 `127.0.0.1:47321`，可安心搭配排位使用。

---

## 截圖預覽

<!-- 截圖 1：main.png — 對局總覽主畫面（含我方／敵方 5v5 玩家卡片、OP Score、Rating 與個人數據細項）。建議尺寸：1600×900 或 1920×1080（PNG） -->
![對局總覽主畫面](docs/screenshots/main.png)

<!-- 截圖 2：inspector.png — 全螢幕獨立檢視他人畫面（含 Inspector 頂部麵包屑、右側切換為他人模式、多來源數據混合檢視）。建議尺寸：1600×900 或 1920×1080（PNG） -->
![獨立玩家檢視畫面](docs/screenshots/inspector.png)

<!-- 截圖 3：profile.png — 個人檔案與競技分析中心畫面（含最近表現曲線、多來源段位對照或 1v1 比較分頁）。建議尺寸：1600×900 或 1920×1080（PNG） -->
![個人檔案與表現分析畫面](docs/screenshots/profile.png)

---

## 核心功能

最常用到的 5 項功能：

- **多來源玩家查詢與混合數據：** 貼上 `Steam64 ID` 或 Leetify / csst.at / cstracker.gg / app.scope.gg 網址，即可整合多個公開來源的段位、K/D、Win%、HS%、ADR 等資訊，也可在右側 50/50 分割視窗直接瀏覽原站。
- **VAC / 平台封鎖標記：** 在玩家卡片、對局選單與個人檔案上標記曾有 VAC、Steam 或外部平台封鎖紀錄的帳號。
- **Encounter 遇到次數追蹤：** 自動統計你在本機快取對局中與每位玩家「同隊／對戰」過幾次，並支援自訂標籤與備註。
- **1v1 正面比較（VS）：** 在個人檔案的 **1v1 Compare** 分頁（或點擊任意 **VS** 按鈕）並排比較兩位玩家的六角能力雷達圖與各項指標。
- **CS2 官方 GSI 即時比分與完賽自動同步：** 僅監聽 `127.0.0.1:47321`，偵測到完賽後自動觸發同步，支援選配系統匣與 Windows 完賽通知。

<details>
<summary><b>展開查看完整功能清單</b></summary>

- **全螢幕獨立玩家檢視（Player Inspector）：** 點擊任意玩家即可開啟完全隔離的 **對局 / 個人 / 紀錄** 子頁面，附麵包屑與多層返回，不會覆蓋你自己的資料。
- **情境感知右側導覽列：** 檢視他人時自動切換為 Inspect 模式（顯示「他人／好友」標籤、返回「我的」按鈕與 **VS** 快捷鍵）。
- **獨立好友管理中心：** 查詢陌生人不會自動加好友，必須手動按 `☆ / ★`；集中管理「我的好友」、「最近查詢」與「近期常排隊友」。
- **自動同步策略：** 僅針對你自己的帳號與手動加入的好友自動擷取 `csst.at` 補充數據（含快取機制）；陌生人維持手動查詢。
- **CS2 個人競技分析中心（右下角診斷中心按鈕）：** 依區間比較勝場 vs 敗場的六大技術環節（槍法急停、輸出影響力、T/CT 攻防偏向、補槍協同、道具經濟、連打疲勞），列出前 3 大瓶頸、掉分地圖與練習建議。
- **OP Score 與 MVP / ACE 標章：** 計算單場 `0.0–10.0` 影響力分數與全場排名。
- **表現紀錄圖表與分享圖卡：** 支援折線／棒狀圖切換、MA5 均線與一鍵複製 PNG 戰績圖卡（可直接 `Ctrl+V` 貼到 Discord）。
- **外觀與雙語介面：** 繁體中文／英文雙語切換，支援多套主題（Pure Black、Dark、Light、Glass、Glow Glass、System）、強調色與字體縮放。
- **開機啟動動畫與設定內一鍵更新：** 可在設定中自訂動畫（黑白／GIF／MP4／關閉），並直接檢查或安裝 GitHub 更新。

</details>

---

## 安裝與升級

### 全新安裝（V4-Rust）

1. 前往本 repo 的 [GitHub Releases](https://github.com/KaiKai8712/LeetifyStatsPC/releases/tag/V4-Rust)。
2. 下載 **`aa_Download_This_LeetifyStatsPC_V4_Rust.zip`**。
3. 將壓縮檔完整解壓縮到任意可寫入的資料夾（例如 `D:\Apps\LeetifyStatsPC\`，不建議放在 `Program Files`）。
4. 執行 **`LeetifyStatsPC.exe`**。

> **關於 Windows SmartScreen 警告：** `LeetifyStatsPC.exe` 為個人開源專案編譯，**未購買商業數位簽章**，首次執行時 Windows SmartScreen 可能會跳出「已保護您的電腦」提示。請確認：
> - 檔案只從本 repo 的 [Releases 頁面](https://github.com/KaiKai8712/LeetifyStatsPC/releases) 下載。
> - 可在 PowerShell 執行 `Get-FileHash LeetifyStatsPC.exe -Algorithm SHA256`，與 Release 頁面上顯示的 SHA-256 `digest` 比對一致後再執行。

### 舊版使用者升級（保留資料）

- 從 [V4-Rust Release](https://github.com/KaiKai8712/LeetifyStatsPC/releases/tag/V4-Rust) 下載 **`Upgrade_to_V4_Rust_KeepData.bat`**，放到原本的程式資料夾中執行，會自動覆蓋執行檔與介面並保留既有登入、設定與快取。
- 後續也可直接在程式內 **「設定 → 語言、同步與更新」** 手動檢查或啟用自動更新。

### 打包內容（`aa_Download_This_LeetifyStatsPC_V4_Rust.zip`，不含任何個人資料）

| 檔案／資料夾 | 說明 |
| :--- | :--- |
| `LeetifyStatsPC.exe` | 原生 Rust 編譯的 Windows x64 執行檔 |
| `dashboard.html` | 前端戰績介面、圖表與個人競技分析中心 |
| `app.ico` | 應用程式圖示 |
| `src-rust/` | 對應版本的 Rust 原始碼（`Cargo.toml`、`build.rs`、`src/*.rs`） |
| `.gitignore` | 避免個人設定與快取被誤提交的忽略規則 |

---

## 資料與隱私

本工具**沒有任何開發者伺服器或遙測回傳**，所有資料皆儲存在程式資料夾本機：

- **本機檔案清單：** `session.json`、`prefs.json`、`cache_*.json`（對局與個人檔案快取）與 `WebView2Data/`（內嵌瀏覽器資料）。這些檔案只存在你的電腦，不會上傳到任何外部伺服器。
- **`session.json` 儲存方式提醒：** `session.json` 目前以 **明文 JSON** 格式儲存在本機，內容包含你的 `steam64` ID、介面設定，以及你自行填入的 `apiKey`（Leetify API Key，若有填寫）。**請勿將整個程式資料夾或 `session.json` 打包分享給別人。**
- **帳號登入方式：** 登入是透過內嵌的 **Microsoft Edge WebView2** 直接開啟 Leetify 官方網站進行，**本程式不經手、不讀取也不儲存你的 Steam 密碼**。
- **軟體更新與校驗：** 更新檔直接從 GitHub Releases API（`releases/tags/V4-Rust`）取得，程式會比對 Release 回傳的 SHA-256 `digest` 與本機 `dashboard.html`、`LeetifyStatsPC.exe` 雜湊值，以判斷是否有新版或熱修更新。

---

## 技術架構

- **主程式（`rust/src/`）：** 原生 **Rust**（Edition 2021）搭配 **`webview2-com` 0.33**、`windows` crate 0.58、`tokio`、`reqwest`（`rustls-tls`）、`serde_json`、`sha2`、`zip`、`winreg`、`rfd`。
  - `rust/src/main.rs`：視窗生命週期、雙 WebView2 分割視圖、系統匣與訊息橋接。
  - `rust/src/api.rs`：Leetify Public API 請求與限流（每次公開 API 請求間隔 `>= 650ms`，遇到 `HTTP 429` 自動冷卻 60 秒）。
  - `rust/src/state.rs`：本機 `session.json`、`prefs.json`、`cache_*.json` 讀寫與隔離的 Inspector 狀態。
  - `rust/src/gsi.rs`：CS2 官方 GSI HTTP 監聽器，僅綁定 `127.0.0.1:47321`，並協助自動安裝 `gamestate_integration_leetifystats.cfg`。
  - `rust/src/scrapers.rs`：在使用者本機 WebView2 中針對公開頁面進行被動式資料讀取。
  - `rust/src/updater.rs`：GitHub Releases 檢查、SHA-256 雜湊比對與保留資料升級流程。
  - `rust/src/clipboard.rs`：戰績圖卡剪貼簿寫入。
- **前端介面（`rust/assets/dashboard.html`）：** 單檔 HTML / CSS / JavaScript，包含對局視圖、個人檔案、表現紀錄、好友中心與 CS2 個人競技分析中心。
- **自動建置（`.github/workflows/build-rust.yml`）：** 透過 GitHub Actions 在 `windows-latest` 環境編譯 Release 版本並封裝發布。

---

## English Overview

<details>
<summary><b>Click to expand English documentation</b></summary>

### Overview

LeetifyStatsPC is a Windows desktop companion utility for Counter-Strike 2 (CS2) players to inspect match analytics, player cards, career profiles, and multi-source stats from **Leetify**, **csst.at**, **CSTracker**, and **SCOPE.GG** in one interface.

The current flagship build (**V4-Rust**) is written in native **Rust + WebView2 (`webview2-com`)** with frontend assets in `rust/assets/dashboard.html`, built via GitHub Actions (`.github/workflows/build-rust.yml`). It runs **100% locally on your Windows PC** with no backend server, no telemetry, and no reading/modification of CS2 game memory or files (VAC-safe).

### Top Features

- **Multi-Source Player Lookup:** Paste a Steam64 ID or profile URL from Leetify, csst.at, CSTracker, or SCOPE.GG to inspect blended public stats or browse the source side-by-side in the 50/50 split pane.
- **VAC & Platform Ban Badges:** Highlights recorded VAC, Steam, or external platform bans on player cards, match pickers, and profiles.
- **Encounter Counter & Notes:** Counts how many cached matches you have played with or against each player, with custom tags and notes.
- **1v1 Head-to-Head Compare:** Compare any two players side-by-side with a 6-axis radar chart and metric comparison bars.
- **CS2 Official GSI Live Scores & Post-Match Auto-Sync:** Listens strictly on `127.0.0.1:47321` and triggers sync automatically when a match finishes.

### Installation & Updates

1. Download **`aa_Download_This_LeetifyStatsPC_V4_Rust.zip`** from [GitHub Releases (`V4-Rust`)](https://github.com/KaiKai8712/LeetifyStatsPC/releases/tag/V4-Rust).
2. Extract to a writable folder and run **`LeetifyStatsPC.exe`**.
3. Existing users can run **`Upgrade_to_V4_Rust_KeepData.bat`** to upgrade while preserving local data.
4. Note: The binary is unsigned, so Windows SmartScreen may show a warning. Only download from this repository's Releases page and verify the SHA-256 hash against the release asset digest.

### Data & Privacy

- All files (`session.json`, `prefs.json`, `cache_*.json`, `WebView2Data/`) remain strictly in your local app folder and are never uploaded to any developer server.
- `session.json` is stored in **plain-text JSON** (including `steam64` and your optional Leetify `apiKey`). Do not share your app folder publicly.
- Login runs directly against the official Leetify website inside the embedded WebView2 browser; this app never handles your Steam password.
- Updates are fetched from GitHub Releases and compared using SHA-256 `digest` values.

</details>

---

## Legal Notice & Disclaimer

1. **非官方專案與商標聲明：** 本專案為獨立、非商業的開源工具，與 Leetify、Valve Corporation、Steam、FACEIT、csst.at、CSTracker 或 SCOPE.GG 無關，亦未獲其背書或贊助。所有名稱、商標與圖示均屬各自權利人所有。
2. **VAC-Safe（不干預遊戲行程）：** 本程式僅透過公開 API、內嵌 WebView2 網頁與選配的 CS2 官方 **Game State Integration（GSI）**（`127.0.0.1:47321`）運作，不讀取、修改、Hook 或注入任何 CS2 遊戲檔案、記憶體或 Valve Anti-Cheat（VAC）。
3. **第三方服務條款：** 程式內建 API 請求限流與本機快取以降低外部服務負載；使用者仍須自行遵守 Leetify、Steam、Valve 及各第三方數據網站的使用條款。
4. **無保固聲明：** 本軟體以「現況（AS IS）」提供，不附帶任何明示或默示保固。因依賴第三方網頁結構與公開 API，若上游服務異動，部分功能可能無法正常運作。
5. **權利人通知：** 若您為權利人或服務營運方並認為本專案有任何不妥，請開啟 GitHub Issue 與 repo 擁有者聯繫。

---

## License

本專案採用 [MIT License](LICENSE) 授權（Copyright © 2026 KaiKai8712）。

<sub>註：根目錄的 `LeetifyStatsPC.cs` 為舊版 C# 遺留程式碼，已封存不再作為目前發布版本使用。</sub>
