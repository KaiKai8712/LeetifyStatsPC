# LeetifyStatsPC

**[繁體中文](README.md) · [English](README.en.md)**

**平台：** Windows x64 · **核心：** C# WinForms + WebView2 · **執行方式：** 100% 本機 · **目前版本：** V6 · **授權：** [MIT](LICENSE)

> **非官方開源工具 · 100% 本機執行：** 本專案與 Leetify、Valve Corporation、Steam、FACEIT、csst.at、CSTracker 或 SCOPE.GG 無關。程式不讀取或修改 CS2 遊戲記憶體與遊戲檔案（VAC-safe），沒有後端伺服器，也不收集任何遙測資料。

[簡介](#簡介) · [V6 新增功能](#v6-新增功能) · [截圖預覽（Glass 主主題）](#截圖預覽glass-主主題) · [多主題演示](#多主題演示) · [核心功能](#核心功能) · [安裝與升級](#安裝與升級) · [資料與隱私](#資料與隱私) · [技術架構](#技術架構) · [法律聲明](#法律聲明與免責聲明) · [授權](#授權)

---

## 簡介

LeetifyStatsPC 是一個給 **CS2（Counter-Strike 2）玩家** 使用的 Windows 桌面戰績與競技分析工具，把 **Leetify**、**csst.at**、**CSTracker** 與 **SCOPE.GG** 的公開玩家數據整合在同一個視窗裡，不用反覆切分頁查人。

目前正式發布版本為 **V6**（C# WinForms + Microsoft Edge WebView2），所有資料與快取都只留在你自己的電腦資料夾中。程式不經手你的 Steam 密碼、不碰 CS2 遊戲記憶體、不連開發者伺服器；官方 GSI 整合只監聽本機迴環位址 `127.0.0.1:47321`，可安心搭配排位使用。

---

## V6 新增功能

- **頂部工具列方案 A 與快捷鍵：** 改為三欄置中配置（左帳號／中 `數據 ｜ 分割 ｜ 網頁`／右精簡狀態＋`↻ 同步 ▾` 收納補抓官方 A/U、切換帳號、同步與 GSI 設定），支援 `Alt+1 / 2 / 3`、`Ctrl+R`；修正下拉選單點擊收合、超出視窗與白邊問題。
- **去方框化視覺重設計與細拉條：** 預設採用 **Sharp 直角主結構＋微圓角控制項＋細線分區**（浮動選單保留 `8px`、左下 Profile 與設定保留 `10px` 圓角）；重設計全站深／淺細捲動條；修復淺色主題右側比分與標籤白字隱形。
- **Medal.tv 風格全螢幕設定頁＋8 項新自訂：** 左側分組搜尋導覽＋右側置中 Hero 標題；**一般設定**新增預設啟動頁、預設玩家排序、日期時間格式、快捷鍵開關與首頁摘要列開關；**外觀設定**新增圓角風格（`Sharp / Minimal / Soft`）、版面密度（`Compact / Balanced / Spacious`）與炸魚標籤顯示模式。
- **4 款滿版去邊戰績圖卡＋即時預覽與 PNG 匯出：** 支援 **電競戰報／極簡海報／純白簡報／霓虹黑金**，修正 OP 與 Rating 重疊及 emoji 截斷，支援複製剪貼簿與另存 PNG。
- **F1–F5 零額外 API 競技洞察：** 新增狀態熱度分析、雙排默契排行榜、最佳排位時段、連敗疲勞提醒與本機 GSI 經濟復盤。
- **Rank & FACEIT 算法硬化與架構模組化：** 改為 13 個 C# partial class 與 29 個原生 ES Modules（0 循環依賴）；FACEIT `level`/`elo` 改由單一候選勝出；支援 DPAPI 加密儲存 API Key、防 429 限流與冷卻持久化、GSI 觀戰鎖定保護與純 Windows SMTC 免登入音樂控制。
- **極簡 `_internal\` 攜帶版打包：** 解壓縮後根目錄僅有 `LeetifyStatsPC.exe`、`Setup_LeetifyStatsPC.bat` 與 `_internal\`，乾淨無雜檔。

### V5 重點回顧

相較於 V4，**V5** 完成全面性的介面工作流程重構與穩定性修復：

- **左下角懸停彈出選單與獨立 Profile 卡片：** 移除左上角冗餘 LOGO 與重複頭像，側欄平時收合為 `64px` 極簡圖示列，滑鼠移入平滑浮出展開至 `252px`（離開自動收回、無跳動）；底部配置獨立邊框放大型 Profile 卡片（圓形頭像、完整玩家名稱、Steam64 ID）與右側設定齒輪鈕，並統一全線條圖示風格。
- **首頁整合完整對局分析（Full MATCH Analysis）：** **`總覽`** 首頁直接呈現完整 5v5 對局與 **5 大分析分頁**（總覽、玩家數據、團隊分析、**新增回合分析**、道具與細節）；無即時對局時自動隱藏過期狀態列與「今日戰報」保持版面俐落。
- **獨立 `比賽分析` 頁面（保留最新 10 場）：** 左側選單獨立收容最新 10 場對局表格（含地圖、勝敗、日期、關鍵字篩選與 `上一場 / 下一場` 切換），點擊即在下方同步更新完整分析。
- **獨立 `搜尋` 分頁（`Ctrl+K`）：** 移除原本佔據每頁上方的搜尋條，改為獨立搜尋頁並將結果清單內嵌顯示（徹底消除圖層遮擋），支援方向鍵選取、直接 `VS` 比較與加好友。
- **獨立 `1v1 玩家比較` 工作區：** 提供 Player A/B 槽位卡片、一鍵 `交換 A/B`、標準化六角能力雷達圖、11 項指標水平長條對比與 `Δ` 差值判斷（`Preaim°` / `TTD` 自動採低者更優）。
- **證據導向 `AI 競技教練`：** 支援區間切換（10 / 20 / 30 場 / 全部）、資料信心度標示、Top 3 瓶頸可展開相關對局證據抽屜、明確區分「觀察事實」與「訓練建議」，以及近 10 場 vs 前 10 場歷史進步追蹤。
- **免 API Key 完整資料修復（突破 5 場限制）：** 修復跨執行緒 `PostToDash` 崩潰與 Step 3 空殼回傳問題，背景漸進補抓完整 10 人對局至最多 **100 場**；個人檔案的 **槍法快覽、瞄準與道具、道具投擲總量、地圖 Ban/Pick 與近期對局** 也會自動由實際快取對局回推補齊。
- **CS2 GSI 上一已完成回合追蹤：** 複用既有單一 GSI 監聽器，僅於回合結算（`round.phase === "over"`）瞬間鎖定上一回合結果、比分、K/D/A、傷害與爆頭數，新回合開始時持續保留（道具傷害誠實標示 `N/A`）。
- **100% 英文版與關閉修復：** 全面補齊英文翻譯，切換英文後零中文字元殘留；並修復 WinForms `ShowInTaskbar` 造成的關閉視窗變空白灰畫面問題。

---

## 截圖預覽（Glass 主主題）

> 以下所有畫面皆以 **虛構展示資料（`DemoPlayer`）** 擷取，不含任何真實玩家個資。

<!-- 主畫面：Glass 主題首頁（總覽）完整對局分析 + 懸停展開左下選單 + 即時 GSI 上一回合列 -->
![總覽首頁 — Glass 主題完整對局分析](docs/screenshots/main.png)

<!-- 比賽分析：獨立 10 場近期對局清單 + 篩選器 + 下方完整對局分析 -->
![比賽分析 — 10 場近期對局清單與篩選](docs/screenshots/matches.png)

<!-- 個人檔案：免 Key 完整槍法/道具/地圖 Ban-Pick 與多來源數據混合 -->
![個人檔案 — 多來源混合與表現曲線](docs/screenshots/profile.png)

<details>
<summary><b>展開查看其他功能畫面（搜尋 / 1v1 比較 / AI 競技教練 / 獨立檢視 / 玩家資料庫 / 好友管理）</b></summary>

#### 獨立搜尋頁（`Ctrl+K`）
![搜尋玩家分頁](docs/screenshots/search.png)

#### 1v1 玩家比較
![1v1 玩家正面對比](docs/screenshots/compare.png)

#### AI 競技教練
![CS2 個人競技分析中心](docs/screenshots/diagnostic.png)

#### 全螢幕獨立玩家檢視（Player Inspector）
![獨立玩家檢視畫面](docs/screenshots/inspector.png)

#### 玩家資料庫（趨勢圖表與紀錄）
![玩家資料庫與表現紀錄](docs/screenshots/records.png)

#### 好友管理中心
![好友管理中心](docs/screenshots/friends.png)

</details>

---

## 多主題演示

內建 **5 套視覺主題 + 系統跟隨模式**，可於右下設定齒輪 **「設定 → 外觀」** 即時切換並自訂強調色與字體／數字縮放：

| Glow Glass（發光玻璃） | Dark（深色終端） |
| :---: | :---: |
| ![Glow Glass 主題](docs/screenshots/theme_glow_glass.png) | ![Dark 主題](docs/screenshots/theme_dark.png) |

| Pure Black（純黑 OLED） | Light（淺色終端） |
| :---: | :---: |
| ![Pure Black 主題](docs/screenshots/theme_black.png) | ![Light 主題](docs/screenshots/theme_light.png) |

---

## 核心功能

最常用到的 5 項功能：

- **多來源玩家查詢與混合數據：** 貼上 `Steam64 ID` 或 Leetify / csst.at / cstracker.gg / app.scope.gg 網址，整合多個公開來源的段位、K/D、Win%、HS%、ADR，也可在右側 50/50 分割視窗直接瀏覽原站。
- **VAC / 平台封鎖標記：** 在玩家卡片、對局選單與個人檔案標記曾有 VAC、Steam 或外部平台封鎖紀錄的帳號。
- **Encounter 遇到次數追蹤：** 自動統計本機快取對局中與每位玩家「同隊／對戰」次數，並支援自訂標籤與備註。
- **1v1 正面比較（VS）：** 獨立 `1v1 玩家比較` 頁面或任意 **VS** 按鈕，提供六角雷達圖、水平對比條與 `Δ` 數值差。
- **CS2 官方 GSI 即時比分、上一回合鎖定與完賽自動同步：** 僅監聽 `127.0.0.1:47321`，即時顯示當前比分與上一已完成回合數據，完賽自動同步並支援系統匣與 Windows 通知。

<details>
<summary><b>展開查看完整功能清單</b></summary>

- **全螢幕獨立玩家檢視（Player Inspector）：** 點擊任意玩家即可開啟完全隔離的 **對局 / 個人 / 紀錄** 子頁面，附麵包屑與多層返回，不覆蓋自己資料。
- **獨立好友管理中心：** 查詢陌生人不會自動加好友，需手動按 `☆ / ★`；集中管理「我的好友」、「最近查詢」與「近期常排隊友」。
- **自動同步策略：** 僅針對自己帳號與手動加入的好友自動擷取 `csst.at` 補充數據（含快取機制）；陌生人維持手動查詢。
- **OP Score 與 MVP / ACE 標章：** 計算單場 `0.0–10.0` 影響力分數與全場排名。
- **表現紀錄圖表與分享圖卡：** 支援折線／棒狀圖切換、MA5 均線與一鍵複製 PNG 戰績圖卡（可直接 `Ctrl+V` 貼到 Discord）。
- **全域快捷鍵：** `Ctrl+K` 開啟搜尋、`Alt+←` 返回上一層、`Escape` 關閉彈層。
- **開機啟動動畫與設定內一鍵更新：** 可自訂動畫（黑白／GIF／MP4／關閉），並直接檢查或安裝 GitHub Releases 更新。

</details>

---

## 安裝與升級

### 全新安裝（V6）

1. 前往本 repo 的 [GitHub Releases (`V6`)](https://github.com/KaiKai8712/LeetifyStatsPC/releases/tag/V6)。
2. 下載 **`aa_Download_This_LeetifyStatsPC.zip`**（內含無資料、無內建 API Key 的乾淨攜帶版）。
3. 將壓縮檔完整解壓縮到任意可寫入的資料夾（例如 `D:\Apps\LeetifyStatsPC\`，不建議放在 `Program Files`），根目錄僅包含 `LeetifyStatsPC.exe`、`Setup_LeetifyStatsPC.bat` 與 `_internal\`。
4. 執行 **`LeetifyStatsPC.exe`**。

> **關於 Windows SmartScreen 警告：** `LeetifyStatsPC.exe` 為個人開源專案編譯，**未購買商業數位簽章**，首次執行時 Windows SmartScreen 可能會跳出「已保護您的電腦」提示。請確認：
> - 檔案只從本 repo 的 [Releases 頁面](https://github.com/KaiKai8712/LeetifyStatsPC/releases) 下載。
> - 可在 PowerShell 執行 `Get-FileHash LeetifyStatsPC.exe -Algorithm SHA256`，與 Release 頁面上顯示的 SHA-256 `digest` 比對一致後再執行。

### 舊版使用者升級（保留資料）

- **程式內更新：** 若已使用 V3/V4，可直接開啟 **設定齒輪 → 一般與更新** 點擊檢查更新並自動安裝（會自動驗證 SHA-256 並保留 `session.json`、`prefs.json`、`cache_*.json`）。
- **手動覆蓋：** 亦可下載 `V5` 的 **`aa_Download_This_LeetifyStatsPC.zip`**，解壓後直接覆蓋原資料夾同名檔案即可（壓縮包內**不含**任何使用者資料檔，既有登入與快取都會完整保留）。

### 打包內容（`aa_Download_This_LeetifyStatsPC.zip`，不含任何個人資料）

| 檔案／資料夾 | 說明 |
| :--- | :--- |
| `LeetifyStatsPC.exe` | Windows x64 桌面執行檔（C# WinForms） |
| `dashboard.html` | 前端戰績介面、圖表、1v1 對比、搜尋頁與 AI 競技教練 |
| `app.ico` | 應用程式圖示 |
| `Microsoft.Web.WebView2.*.dll` / `WebView2Loader.dll` | Microsoft Edge WebView2 執行階段相依函式庫 |
| `src/LeetifyStatsPC.cs` | 單檔 C# 主程式原始碼 |
| `src/rebuild_LeetifyStatsPC.bat` | 本機一鍵重新編譯腳本 |

---

## 資料與隱私

本工具**沒有任何開發者伺服器或遙測回傳**，所有資料皆儲存在程式資料夾本機：

- **本機檔案清單：** `session.json`、`prefs.json`、`cache_*.json`（對局與個人檔案快取）、`leetify_error.log`（自動 1MB 輪替且排除敏感值）與 `WebView2Data/`（內嵌瀏覽器資料）。這些檔案只存在你的電腦，不會上傳到任何外部伺服器。
- **`session.json` 儲存方式提醒：** `session.json` 目前以 **明文 JSON** 格式儲存在本機，內容包含你的 `steam64` ID、介面設定，以及你自行填入的 `apiKey`（Leetify API Key，若有填寫）。**請勿將整個程式資料夾或 `session.json` 打包分享給別人。**
- **不內建任何 API Key：** 本程式不包含任何硬編碼的 Leetify API Key。無 Key 狀態下仍可透過公開網頁端點讀取基本資料與最多 100 場近期對局（搭配 `/app/matches/list` 背景補抓）；亦可選擇自行填入免費 API Key，僅存於本機 `session.json`。
- **帳號登入與 Bearer Token 暫存：** 登入透過內嵌 **Microsoft Edge WebView2** 直接開啟 Leetify 官方網站進行，**本程式不經手、不讀取也不儲存你的 Steam 密碼**。登入後，程式會在本機記憶體中暫存 Leetify 網站發出的 `Authorization: Bearer` token，僅用來呼叫 `api.cs-prod.leetify.com` 同步你自己的資料；此 token **不會寫入任何檔案、不會傳送到 Leetify 以外的任何伺服器**，關閉程式或切換帳號即清除。
- **軟體更新與校驗：** 更新檔直接從 GitHub Releases API 取得；下載後先解壓至暫存目錄，驗證 `LeetifyStatsPC.exe` 與 `dashboard.html` 的 SHA-256 與 Release `digest` 完全相符才會覆蓋，否則立即中止更新並清除暫存檔。

---

## 技術架構

- **主程式（`LeetifyStatsPC.cs`）：** 單檔 **C# .NET WinForms + 雙 WebView2** 架構，共享 `CoreWebView2Environment`、支援單一實例 `Mutex` 喚醒、原子寫入、1MB 錯誤日誌輪替與系統匣常駐。
- **API 限流與快取：** 公開 API 請求內建節流間隔與 `HTTP 429` 冷卻退避，搭配本機 `cache_*.json` 快取、漸進式 UI 推送與 Encounter 索引。
- **CS2 官方 GSI：** 僅綁定本機迴環位址 `127.0.0.1:47321`，內建上一已完成回合狀態機並可自動安裝 `gamestate_integration_leetifystats.cfg`（不需系統管理員權限，不碰遊戲記憶體）。
- **前端介面（`dashboard.html`）：** 單檔 HTML / CSS / JavaScript，包含懸停側欄、首頁完整對局分析（5 分頁）、10 場 `比賽分析`、獨立 `搜尋`、`1v1 玩家比較`、`AI 競技教練`、個人檔案、玩家資料庫與好友管理。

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
