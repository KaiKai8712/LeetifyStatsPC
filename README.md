# LeetifyStatsPC

**[繁體中文](README.md) · [English](README.en.md)**

**平台：** Windows x64 · **核心：** C# WinForms + WebView2 · **執行方式：** 100% 本機 · **目前版本：** V4 · **授權：** [MIT](LICENSE)

> **非官方開源工具 · 100% 本機執行：** 本專案與 Leetify、Valve Corporation、Steam、FACEIT、csst.at、CSTracker 或 SCOPE.GG 無關。程式不讀取或修改 CS2 遊戲記憶體與遊戲檔案（VAC-safe），沒有後端伺服器，也不收集任何遙測資料。

[簡介](#簡介) · [截圖預覽](#截圖預覽) · [核心功能](#核心功能) · [安裝與升級](#安裝與升級) · [資料與隱私](#資料與隱私) · [技術架構](#技術架構) · [法律聲明](#法律聲明與免責聲明) · [授權](#授權)

---

## 簡介

LeetifyStatsPC 是一個給 **CS2（Counter-Strike 2）玩家** 使用的 Windows 桌面戰績與數據分析工具，把 **Leetify**、**csst.at**、**CSTracker** 與 **SCOPE.GG** 的公開玩家數據整合在同一個視窗裡，不用反覆切分頁查人。

目前正式發布版本為 **V4**（C# WinForms + Microsoft Edge WebView2），所有資料與快取都只留在你自己的電腦資料夾中。程式不經手你的 Steam 密碼、不碰 CS2 遊戲記憶體、不連開發者伺服器；官方 GSI 整合只監聽本機迴環位址 `127.0.0.1:47321`，可安心搭配排位使用。

---

## 截圖預覽

<!-- 截圖 1：main.png — 對局總覽主畫面（含我方／敵方 5v5 玩家卡片、OP Score、Rating 與個人數據細項）。建議尺寸：1600×900 或 1920×1080（PNG） -->
![對局總覽主畫面](docs/screenshots/main.png)

<!-- 截圖 2：inspector.png — 全螢幕獨立檢視他人畫面（含 Inspector 頂部麵包屑、右側切換為他人模式、多來源數據混合檢視）。建議尺寸：1600×900 或 1920×1080（PNG） -->
![獨立玩家檢視畫面](docs/screenshots/inspector.png)

<!-- 截圖 3：profile.png — 個人檔案與競技分析中心畫面（含最近表現曲線、多來源段位對照或 1v1 比較分頁）。建議尺寸：1600×900 或 1920×1080（PNG） -->
![個人檔案與表現分析畫面](docs/screenshots/profile.png)

<details>
<summary><b>展開查看更多畫面（表現紀錄 / 好友中心 / 競技分析中心）</b></summary>

![表現紀錄與趨勢圖表](docs/screenshots/records.png)

![好友管理中心](docs/screenshots/friends.png)

![CS2 個人競技分析中心](docs/screenshots/diagnostic.png)

</details>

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

### 全新安裝（V4）

1. 前往本 repo 的 [GitHub Releases (`V4`)](https://github.com/KaiKai8712/LeetifyStatsPC/releases/tag/V4)。
2. 下載 **`aa_Download_This_LeetifyStatsPC.zip`**。
3. 將壓縮檔完整解壓縮到任意可寫入的資料夾（例如 `D:\Apps\LeetifyStatsPC\`，不建議放在 `Program Files`）。
4. 執行 **`LeetifyStatsPC.exe`**。

> **關於 Windows SmartScreen 警告：** `LeetifyStatsPC.exe` 為個人開源專案編譯，**未購買商業數位簽章**，首次執行時 Windows SmartScreen 可能會跳出「已保護您的電腦」提示。請確認：
> - 檔案只從本 repo 的 [Releases 頁面](https://github.com/KaiKai8712/LeetifyStatsPC/releases) 下載。
> - 可在 PowerShell 執行 `Get-FileHash LeetifyStatsPC.exe -Algorithm SHA256`，與 Release 頁面上顯示的 SHA-256 `digest` 比對一致後再執行。

### 舊版使用者升級（保留資料）

- 從 [V4 Release](https://github.com/KaiKai8712/LeetifyStatsPC/releases/tag/V4) 下載 **`Upgrade_to_V4_KeepData.bat`**，放到原本的程式資料夾中執行，會自動覆蓋執行檔與介面並保留既有登入、設定與快取。
- 後續也可直接在程式內 **「設定 → 語言、同步與更新」** 手動檢查或啟用自動更新。

### 打包內容（`aa_Download_This_LeetifyStatsPC.zip`，不含任何個人資料）

| 檔案／資料夾 | 說明 |
| :--- | :--- |
| `LeetifyStatsPC.exe` | Windows x64 桌面執行檔（C# WinForms） |
| `dashboard.html` | 前端戰績介面、圖表與個人競技分析中心 |
| `app.ico` | 應用程式圖示 |
| `Microsoft.Web.WebView2.*.dll` / `WebView2Loader.dll` | Microsoft Edge WebView2 執行階段相依函式庫 |
| `src/LeetifyStatsPC.cs` | 單檔 C# 主程式原始碼 |
| `src/rebuild_LeetifyStatsPC.bat` | 本機一鍵重新編譯腳本 |

---

## 資料與隱私

本工具**沒有任何開發者伺服器或遙測回傳**，所有資料皆儲存在程式資料夾本機：

- **本機檔案清單：** `session.json`、`prefs.json`、`cache_*.json`（對局與個人檔案快取）與 `WebView2Data/`（內嵌瀏覽器資料）。這些檔案只存在你的電腦，不會上傳到任何外部伺服器。
- **`session.json` 儲存方式提醒：** `session.json` 目前以 **明文 JSON** 格式儲存在本機，內容包含你的 `steam64` ID、介面設定，以及你自行填入的 `apiKey`（Leetify API Key，若有填寫）。**請勿將整個程式資料夾或 `session.json` 打包分享給別人。**
- **不內建任何 API Key：** 本程式不包含任何硬編碼的 Leetify API Key。無 Key 狀態下仍可透過公開網頁端點讀取基本資料與近期對局；若有需要更多歷史場次，可選擇自行填入自己的免費 API Key，該 Key 只會儲存在本機 `session.json`。
- **帳號登入與 Bearer Token 暫存：** 登入是透過內嵌的 **Microsoft Edge WebView2** 直接開啟 Leetify 官方網站進行，**本程式不經手、不讀取也不儲存你的 Steam 密碼**。登入後，程式會在本機記憶體中暫存 Leetify 網站發出的 `Authorization: Bearer` token，僅用來呼叫 `api.cs-prod.leetify.com` 同步你自己的資料；此 token **不會寫入任何檔案、不會傳送到 Leetify 以外的任何伺服器**，關閉程式或切換帳號即清除。
- **軟體更新與校驗：** 更新檔直接從 GitHub Releases API 取得；下載後會先解壓至暫存目錄，驗證 `LeetifyStatsPC.exe` 與 `dashboard.html` 的 SHA-256 與 Release `digest` 完全相符才會覆蓋，否則立即中止更新並清除暫存檔。

---

## 技術架構

- **主程式（`LeetifyStatsPC.cs`）：** 單檔 **C# .NET WinForms + 雙 WebView2** 架構，共享 `CoreWebView2Environment`、支援單一實例 `Mutex` 喚醒機制、系統匣常駐與保留資料更新。
- **API 限流與快取：** 公開 API 請求內建節流間隔與 `HTTP 429` 冷卻退避，搭配本機 `cache_*.json` 快取與 Encounter 索引。
- **CS2 官方 GSI：** 僅綁定本機迴環位址 `127.0.0.1:47321`，可自動安裝 `gamestate_integration_leetifystats.cfg`（不需系統管理員權限，不碰遊戲記憶體）。
- **前端介面（`dashboard.html`）：** 單檔 HTML / CSS / JavaScript，包含對局視圖、個人檔案、表現紀錄、好友中心與 CS2 個人競技分析中心。

<sub>註：repo 內的 `rust/` 目錄為實驗性開發中的 Rust 版本原始碼，目前尚未正式發布至 Releases。</sub>

---

## 法律聲明與免責聲明

1. **非官方專案與商標聲明：** 本專案為獨立、非商業的開源工具，與 Leetify、Valve Corporation、Steam、FACEIT、csst.at、CSTracker 或 SCOPE.GG 無關，亦未獲其背書或贊助。所有名稱、商標與圖示均屬各自權利人所有。
2. **VAC-Safe（不干預遊戲行程）：** 本程式僅透過公開 API、內嵌 WebView2 網頁與選配的 CS2 官方 **Game State Integration（GSI）**（`127.0.0.1:47321`）運作，不讀取、修改、Hook 或注入任何 CS2 遊戲檔案、記憶體或 Valve Anti-Cheat（VAC）。
3. **第三方服務條款：** 程式內建 API 請求限流與本機快取以降低外部服務負載；使用者仍須自行遵守 Leetify、Steam、Valve 及各第三方數據網站的使用條款。
4. **無保固聲明：** 本軟體以「現況（AS IS）」提供，不附帶任何明示或默示保固。因依賴第三方網頁結構與公開 API，若上游服務異動，部分功能可能無法正常運作。
5. **權利人通知：** 若您為權利人或服務營運方並認為本專案有任何不妥，請開啟 GitHub Issue 與 repo 擁有者聯繫。

---

## 授權

本專案採用 [MIT License](LICENSE) 授權（Copyright © 2026 KaiKai8712）。
