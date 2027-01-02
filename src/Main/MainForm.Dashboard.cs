using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace LeetifyStatsPC
{
    public partial class MainForm
    {


        private void SetSplitMode(int mode)
        {
            int prevMode = currentSplitMode;
            currentSplitMode = mode;
            if (split.Width >= 200)
            {
                if (mode == 0)
                {
                    split.Panel1Collapsed = false;
                    split.Panel2Collapsed = false;
                    split.SplitterDistance = Math.Max(360, split.Width / 2);
                }
                else if (mode == 1)
                {
                    split.Panel1Collapsed = false;
                    split.Panel2Collapsed = true;
                }
                else
                {
                    split.Panel1Collapsed = true;
                    split.Panel2Collapsed = false;
                }
            }
            Color activeBg = ParseHexColorOrDefault(userAccentHex, Color.FromArgb(41, 98, 255));
            Color activeFg = ((activeBg.R * 299 + activeBg.G * 587 + activeBg.B * 114) / 1000) > 160 ? Color.FromArgb(15, 23, 42) : Color.White;
            bool lightMode = topBar != null && ((topBar.BackColor.R * 299 + topBar.BackColor.G * 587 + topBar.BackColor.B * 114) / 1000) > 165;
            Color idleBg = lightMode ? Color.FromArgb(228, 232, 240) : Color.FromArgb(36, 42, 56);
            Color idleFg = lightMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(215, 222, 236);
            if (btnViewSplit != null) { btnViewSplit.BackColor = mode == 0 ? activeBg : idleBg; btnViewSplit.ForeColor = mode == 0 ? activeFg : idleFg; }
            if (btnViewTop != null) { btnViewTop.BackColor = mode == 1 ? activeBg : idleBg; btnViewTop.ForeColor = mode == 1 ? activeFg : idleFg; }
            if (btnViewBottom != null) { btnViewBottom.BackColor = mode == 2 ? activeBg : idleBg; btnViewBottom.ForeColor = mode == 2 ? activeFg : idleFg; }

            // Auto-sync policy: 50/50 & Web modes stop 3m timer; returning to Data mode (or Web->50/50) refreshes once then resumes 3m in Data mode.
            if (autoSyncTimer != null)
            {
                if (mode == 1 && autoSyncEnabled)
                {
                    autoSyncTimer.Stop();
                    autoSyncTimer.Start();
                }
                else
                {
                    autoSyncTimer.Stop();
                }
            }
            if (dashReady)
            {
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "modeChanged" },
                    { "mode", mode },
                    { "autoSyncRunning", autoSyncEnabled && mode == 1 }
                });
                PushSyncStateToDash();
            }
            if (splashFinished && !isLoggingInMode && !string.IsNullOrEmpty(currentSteam64))
            {
                if ((mode == 1 && prevMode != 1) || (mode == 0 && prevMode == 2))
                {
                    var _ = RefreshOnModeReturnAsync();
                }
            }
        }

        private async Task RefreshOnModeReturnAsync()
        {
            if (isSyncing || isLoggingInMode || string.IsNullOrEmpty(currentSteam64)) return;
            if (!string.IsNullOrEmpty(viewingFriendSid)) return;
            int rem;
            if (IsRateLimited(out rem)) return;
            try
            {
                SetStatus("切回模式，立即同步最新對局...");
                await SyncUserAsync(true);
            }
            catch (Exception ex) { LogError("RefreshOnModeReturnAsync", ex); }
        }

        private void UpdateFetchAUButtonColor(string accentHex)
        {
            if (btnScrapeAU == null) return;
            userAccentHex = string.IsNullOrEmpty(accentHex) ? "#2962ff" : accentHex.Trim();
            Color pink = Color.FromArgb(236, 72, 153);
            Color target = pink;
            Color fg = Color.White;
            try
            {
                string h = userAccentHex.TrimStart('#');
                if (h.Length == 6)
                {
                    int r = Convert.ToInt32(h.Substring(0, 2), 16);
                    int g = Convert.ToInt32(h.Substring(2, 2), 16);
                    int b = Convert.ToInt32(h.Substring(4, 2), 16);
                    double dist = Math.Sqrt((r - pink.R) * (r - pink.R) + (g - pink.G) * (g - pink.G) + (b - pink.B) * (b - pink.B));
                    if (dist < 105.0)
                    {
                        target = Color.FromArgb(245, 158, 11);
                        fg = Color.FromArgb(15, 18, 28);
                    }
                }
            }
            catch { }
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(delegate { btnScrapeAU.BackColor = target; btnScrapeAU.ForeColor = fg; }));
            }
            else
            {
                btnScrapeAU.BackColor = target;
                btnScrapeAU.ForeColor = fg;
            }
        }

        private async Task HandleDashMessageAsync(Dictionary<string, object> msg)
        {
            string action = GetStr(msg, "action");
            if (action == "ready")
            {
                PushApiKeyStatusToDash(lastApiKeyResult);
                PushSyncStateToDash();
                if (!string.IsNullOrEmpty(currentSteam64))
                {
                    if (currentMatches.Count > 0) PushDataToDash();
                    else await SyncUserAsync(false);
                }
                else
                {
                    PostToDash(new Dictionary<string, object> { { "type", "needLogin" } });
                }
            }
            else if (action == "splashDone")
            {
                FinishSplashAndShowMainUI();
            }
            else if (action == "forceSync")
            {
                await SyncUserAsync(true);
            }
            else if (action == "openLogin")
            {
                FinishSplashAndShowMainUI();
                EnterLoginMode();
            }
            else if (action == "setManualSteam64")
            {
                string raw = GetStr(msg, "steam64");
                string sid = ExtractSteam64FromText(raw);
                if (!string.IsNullOrEmpty(sid))
                {
                    await OnLoggedInDetectedAsync(sid, "");
                }
                else
                {
                    PostToDash(new Dictionary<string, object> { { "type", "error" }, { "text", "請輸入正確的 17 碼 Steam64 ID 或 Leetify 個人檔案網址" } });
                }
            }
            else if (action == "setApiKey")
            {
                string k = GetStr(msg, "apiKey").Trim();
                if (string.IsNullOrEmpty(k))
                {
                    lastApiKeyResult = "empty_key";
                    PushApiKeyStatusToDash("empty_key");
                }
                else
                {
                    string prevPlain = currentApiKey;
                    string prevProt = apiKeyProtectedCache;
                    try
                    {
                        string enc = ProtectApiKeyDpapi(k);
                        if (UnprotectApiKeyDpapi(enc) != k) throw new CryptographicException("DPAPI verification mismatch");
                        currentApiKey = k;
                        apiKeyProtectedCache = enc;
                        if (SaveSession())
                        {
                            lastApiKeyResult = "saved";
                            PushApiKeyStatusToDash("saved");
                            await SyncUserAsync(true);
                        }
                        else
                        {
                            currentApiKey = prevPlain;
                            apiKeyProtectedCache = prevProt;
                            lastApiKeyResult = "save_failed";
                            PushApiKeyStatusToDash("save_failed");
                        }
                    }
                    catch (Exception ex)
                    {
                        currentApiKey = prevPlain;
                        apiKeyProtectedCache = prevProt;
                        LogError("setApiKey", ex);
                        lastApiKeyResult = "save_failed";
                        PushApiKeyStatusToDash("save_failed");
                    }
                }
            }
            else if (action == "clearApiKey")
            {
                string prevPlain = currentApiKey;
                string prevProt = apiKeyProtectedCache;
                currentApiKey = "";
                apiKeyProtectedCache = "";
                if (SaveSession())
                {
                    lastApiKeyResult = "cleared";
                    PushApiKeyStatusToDash("cleared");
                }
                else
                {
                    currentApiKey = prevPlain;
                    apiKeyProtectedCache = prevProt;
                    lastApiKeyResult = "save_failed";
                    PushApiKeyStatusToDash("save_failed");
                }
            }
            else if (action == "getApiKeyStatus")
            {
                PushApiKeyStatusToDash(lastApiKeyResult);
            }
            else if (action == "openWeb")
            {
                string url = GetStr(msg, "url");
                if (!IsAllowedExternalWebUrl(url))
                {
                    LogError("OpenWebBlocked", new Exception("Blocked URL: " + (url ?? "")));
                    return;
                }
                bool split5050 = GetBool(msg, "split5050", false);
                if (split5050)
                {
                    SetSplitMode(0);
                }
                if (!string.IsNullOrEmpty(url) && leetifyReady && webLeetify.CoreWebView2 != null)
                {
                    webLeetify.CoreWebView2.Navigate(url);
                }
            }
            else if (action == "mediaCmd")
            {
                await HandleMediaCommandAsync(GetStr(msg, "cmd"));
            }
            else if (action == "getMediaState" || action == "refreshMedia" || action == "openYtMusic" || action == "toggleYtMusicPanel")
            {
                await PushNowPlayingAsync();
            }
            else if (action == "loadMatchDetails")
            {
                int idx = GetInt(msg, "matchIndex", 0);
                bool isFriend = GetBool(msg, "isFriend", false);
                currentMatchIndex = idx;
                await LoadAndDisplayMatchAsync(isFriend ? friendMatches : currentMatches, idx, false);
            }
            else if (action == "inspectPlayer" || action == "loadFriendMatches")
            {
                string fSid = ExtractSteam64FromText(GetStr(msg, "steam64"));
                string fName = GetStr(msg, "name");
                bool force = GetBool(msg, "force", false);
                bool silent = GetBool(msg, "silent", false);
                if (!string.IsNullOrEmpty(fSid))
                {
                    await InspectPlayerAsync(fSid, fName, force, silent);
                }
            }
            else if (action == "loadInspectorMatchDetails")
            {
                int idx = GetInt(msg, "matchIndex", 0);
                if (inspectorMatches != null && inspectorMatches.Count > 0)
                {
                    inspectorMatchIndex = idx;
                    await LoadInspectorMatchAsync(idx, false);
                }
            }
            else if (action == "closeInspector")
            {
                inspectorSid = "";
                inspectorName = "";
                inspectorSharedOnly = false;
                activeScraperIsInspector = false;
                viewingFriendSid = "";
                viewingFriendName = "";
                friendMatchesSharedOnly = false;
            }
            else if (action == "exitFriendView")
            {
                inspectorSid = "";
                inspectorName = "";
                inspectorSharedOnly = false;
                activeScraperIsInspector = false;
                viewingFriendSid = "";
                viewingFriendName = "";
                friendMatchesSharedOnly = false;
                currentMatchIndex = 0;
                PushDataToDash();
            }
            else if (action == "loadFriendsSummary")
            {
                object rawArr;
                List<string> sids = new List<string>();
                if (msg.TryGetValue("steam64s", out rawArr) && rawArr is object[])
                {
                    foreach (object o in (object[])rawArr)
                    {
                        string s = ExtractSteam64FromText(o == null ? "" : o.ToString());
                        if (!string.IsNullOrEmpty(s) && !sids.Contains(s)) sids.Add(s);
                    }
                }
                Dictionary<string, object> cachedMap = new Dictionary<string, object>();
                List<string> missing = new List<string>();
                foreach (string s in sids)
                {
                    Dictionary<string, object> cp = GetCachedProfile(s);
                    if (cp != null) cachedMap[s] = cp;
                    if (cp == null || !ProfileHasAU(cp)) missing.Add(s);
                }
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "friendsSummaryLoaded" },
                    { "profiles", cachedMap }
                });
                HydrateMissingAvatarsAsync(sids);
                if (missing.Count > 0)
                {
                    int limit = missing.Count > 12 ? 12 : missing.Count;
                    List<string> toFetch = missing.GetRange(0, limit);
                    var _bgFriends = Task.Run(async delegate
                    {
                        foreach (string targetSid in toFetch)
                        {
                            try
                            {
                                int rem;
                                if (IsRateLimited(out rem)) break;
                                Dictionary<string, object> p = await FetchProfilePacedAsync(targetSid, false);
                                if (p != null)
                                {
                                    PostToDash(new Dictionary<string, object>
                                    {
                                        { "type", "profileUpdated" },
                                        { "steam64", targetSid },
                                        { "profile", p }
                                    });
                                }
                            }
                            catch { }
                        }
                    });
                }
            }
            else if (action == "loadOverallProfile")
            {
                string sid = GetStr(msg, "steam64");
                if (string.IsNullOrEmpty(sid)) sid = currentSteam64;
                bool force = GetBool(msg, "force", false);
                if (!string.IsNullOrEmpty(sid))
                {
                    Dictionary<string, object> cached = GetCachedProfile(sid);
                    if (!force && cached != null)
                    {
                        PostToDash(new Dictionary<string, object>
                        {
                            { "type", "overallProfileLoaded" },
                            { "steam64", sid },
                            { "profile", cached }
                        });
                    }

                    bool needsFetch = force || cached == null || !ProfileHasAU(cached) || !ProfileHasRichWebStats(cached);
                    if (needsFetch)
                    {
                        string targetSid = sid;
                        bool forceFetch = force;
                        var _bgProf = Task.Run(async delegate
                        {
                            try
                            {
                                Dictionary<string, object> prof = await FetchProfilePacedAsync(targetSid, forceFetch);
                                if (forceFetch || !ProfileHasAU(prof) || !ProfileHasRichWebStats(prof))
                                {
                                    int rem;
                                    if (!IsRateLimited(out rem))
                                    {
                                        Dictionary<string, object> scraped = await ScrapeSingleOfficialProfileAsync(targetSid, CancellationToken.None);
                                        if (scraped != null) prof = GetCachedProfile(targetSid) ?? scraped;
                                    }
                                }
                                if (prof != null)
                                {
                                    PostToDash(new Dictionary<string, object>
                                    {
                                        { "type", "overallProfileLoaded" },
                                        { "steam64", targetSid },
                                        { "profile", prof }
                                    });
                                }
                            }
                            catch { }
                        });
                    }
                }
            }
            else if (action == "setLang" || action == "setLanguage")
            {
                currentLang = GetStr(msg, "lang") == "en" ? "en" : "zh";
                ApplyToolbarLanguage();
                SaveSession();
            }
            else if (action == "setTrayPrefs")
            {
                minimizeToTray = GetBool(msg, "minimizeToTray", minimizeToTray);
                matchNotifyEnabled = GetBool(msg, "matchNotifyEnabled", matchNotifyEnabled);
                SaveSession();
            }
            else if (action == "copySharePng")
            {
                HandleCopySharePng(GetStr(msg, "dataUrl"));
            }
            else if (action == "saveSharePng")
            {
                HandleSaveSharePng(GetStr(msg, "dataUrl"), GetStr(msg, "fileName"));
            }
            else if (action == "getGsiStatus")
            {
                PushGsiStatusToDash("");
            }
            else if (action == "installGsiCfg")
            {
                bool pickFolder = GetBool(msg, "pickFolder", false);
                InstallCs2GsiConfig(pickFolder);
            }
            else if (action == "autoSyncExternalProfile")
            {
                string sid = ExtractSteam64FromText(GetStr(msg, "steam64"));
                bool force = GetBool(msg, "force", false);
                if (!string.IsNullOrEmpty(sid))
                {
                    Task ignoredExtAuto = AutoSyncExternalProfileAsync(sid, force);
                }
            }
            else if (action == "openGithubRepo")
            {
                if (leetifyReady && webLeetify.CoreWebView2 != null)
                {
                    SetSplitMode(2);
                    webLeetify.CoreWebView2.Navigate(GITHUB_REPO_URL);
                }
            }
            else if (action == "openGithubReleases")
            {
                if (leetifyReady && webLeetify.CoreWebView2 != null)
                {
                    SetSplitMode(2);
                    webLeetify.CoreWebView2.Navigate(GITHUB_REPO_URL + "/releases/latest");
                }
            }
            else if (action == "switchAccount")
            {
                await SwitchAccountAsync();
                PushApiKeyStatusToDash(lastApiKeyResult);
                PushSyncStateToDash();
            }
            else if (action == "accentColorChanged")
            {
                UpdateFetchAUButtonColor(GetStr(msg, "hex"));
                bool lightMode = topBar != null && ((topBar.BackColor.R * 299 + topBar.BackColor.G * 587 + topBar.BackColor.B * 114) / 1000) > 165;
                Color idleNavBg = lightMode ? Color.FromArgb(228, 232, 240) : Color.FromArgb(36, 42, 56);
                Color idleNavFg = lightMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(215, 222, 236);
                Color activeNavBg = ParseHexColorOrDefault(userAccentHex, Color.FromArgb(41, 98, 255));
                Color activeNavFg = ((activeNavBg.R * 299 + activeNavBg.G * 587 + activeNavBg.B * 114) / 1000) > 160 ? Color.FromArgb(15, 23, 42) : Color.White;
                if (btnViewSplit != null) { btnViewSplit.BackColor = currentSplitMode == 0 ? activeNavBg : idleNavBg; btnViewSplit.ForeColor = currentSplitMode == 0 ? activeNavFg : idleNavFg; }
                if (btnViewTop != null) { btnViewTop.BackColor = currentSplitMode == 1 ? activeNavBg : idleNavBg; btnViewTop.ForeColor = currentSplitMode == 1 ? activeNavFg : idleNavFg; }
                if (btnViewBottom != null) { btnViewBottom.BackColor = currentSplitMode == 2 ? activeNavBg : idleNavBg; btnViewBottom.ForeColor = currentSplitMode == 2 ? activeNavFg : idleNavFg; }
            }
            else if (action == "setSyncInterval")
            {
                int mins = (int)Math.Round(GetDouble(msg, "minutes", 3));
                if (mins < 1) mins = 1;
                if (mins > 30) mins = 30;
                autoSyncMinutes = mins;
                if (autoSyncTimer != null)
                {
                    autoSyncTimer.Interval = autoSyncMinutes * 60 * 1000;
                    if (autoSyncEnabled && currentSplitMode == 1) { autoSyncTimer.Stop(); autoSyncTimer.Start(); }
                }
                PushSyncStateToDash();
                SetStatus("自動同步間隔已更新為每 " + autoSyncMinutes + " 分鐘");
            }
            else if (action == "setAutoSync")
            {
                autoSyncEnabled = GetBool(msg, "enabled", true);
                if (autoSyncTimer != null)
                {
                    autoSyncTimer.Interval = autoSyncMinutes * 60 * 1000;
                    if (autoSyncEnabled && currentSplitMode == 1) { autoSyncTimer.Stop(); autoSyncTimer.Start(); }
                    else autoSyncTimer.Stop();
                }
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "modeChanged" },
                    { "mode", currentSplitMode },
                    { "autoSyncRunning", autoSyncEnabled && currentSplitMode == 1 }
                });
                PushSyncStateToDash();
                SetStatus(autoSyncEnabled ? (currentSplitMode == 1 ? ("已開啟每 " + autoSyncMinutes + " 分鐘自動同步最新對局") : "已開啟自動同步（目前模式暫停，切回數據模式自動恢復）") : "已關閉自動同步");
            }
            else if (action == "setTheme")
            {
                string t = GetStr(msg, "theme");
                string gbg = GetStr(msg, "glassBg");
                ApplyWindowTheme(t, gbg);
            }
            else if (action == "previewSplashStart")
            {
                topBar.Visible = false;
                split.Panel1Collapsed = false;
                split.Panel2Collapsed = true;
            }
            else if (action == "previewSplashEnd")
            {
                topBar.Visible = true;
                SetSplitMode(currentSplitMode);
            }
            else if (action == "pickSplashMedia")
            {
                string kind = GetStr(msg, "kind");
                PickSplashMediaFile(kind);
            }
            else if (action == "searchGifs")
            {
                string q = GetStr(msg, "query");
                await SearchTenorGifsAsync(q);
            }
            else if (action == "resolveTenorUrl")
            {
                string u = GetStr(msg, "url");
                string kind = GetStr(msg, "kind");
                await ResolveTenorUrlAsync(u, kind);
            }
            else if (action == "splashMediaMeta")
            {
                int durMs = 0;
                if (msg.ContainsKey("durationMs")) int.TryParse(Convert.ToString(msg["durationMs"]), out durMs);
                ExtendSplashFallbackTimer(durMs);
            }
            else if (action == "savePrefs")
            {
                try
                {
                    string json = GetStr(msg, "json");
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        WriteAllTextAtomic(prefsPath, json, new UTF8Encoding(false));
                    }
                }
                catch (Exception ex) { LogError("savePrefs", ex); }
            }
            else if (action == "loadPrefs")
            {
                try
                {
                    string json = File.Exists(prefsPath) ? File.ReadAllText(prefsPath, Encoding.UTF8) : "";
                    PostToDash(new Dictionary<string, object>
                    {
                        { "type", "prefsLoaded" },
                        { "json", json ?? "" }
                    });
                }
                catch (Exception ex) { LogError("loadPrefs", ex); }
            }
            else if (action == "setAutoUpdate")
            {
                if (BETA_DEV_DISABLE_AUTO_UPDATE)
                {
                    autoUpdateEnabled = false;
                    SaveSession();
                    PushUpdateStateToDash("beta 3 開發期間已停用自動更新，以避免 GitHub 版本蓋掉本機修改");
                    SetStatus("beta 3 開發期間已停用自動更新");
                }
                else
                {
                    autoUpdateEnabled = GetBool(msg, "enabled", false);
                    SaveSession();
                    PushUpdateStateToDash(autoUpdateEnabled ? "已開啟啟動時自動更新" : "已切換為僅手動更新模式");
                    SetStatus(autoUpdateEnabled ? "已開啟啟動時自動更新" : "已關閉自動更新（可隨時手動更新）");
                }
            }
            else if (action == "getUpdateState")
            {
                PushUpdateStateToDash("");
            }
            else if (action == "checkUpdates")
            {
                await CheckForUpdatesAsync(false);
            }
            else if (action == "applyUpdate")
            {
                await ApplyGitUpdateAsync();
            }
        }

        private void ApplyToolbarLanguage()
        {
            bool en = currentLang == "en";
            if (btnLogin != null && string.IsNullOrEmpty(currentSteam64)) btnLogin.Text = en ? "Login Leetify" : "登入 Leetify";
            if (btnSwitchAccount != null) btnSwitchAccount.Text = en ? "Switch Account" : "切換帳號";
            if (btnManualSync != null) btnManualSync.Text = en ? "↻ Sync" : "↻ 同步";
            if (btnScrapeAU != null) btnScrapeAU.Text = en ? "Fetch A/U" : "補抓官方 A/U";
            if (btnViewTop != null) btnViewTop.Text = en ? "Stats" : "數據";
            if (btnViewSplit != null) btnViewSplit.Text = en ? "Split" : "分割";
            if (btnViewBottom != null) btnViewBottom.Text = en ? "Web" : "網頁";
            if (btnOpenMatches != null) btnOpenMatches.Text = en ? "Matches" : "對局列表";
            if (syncMenuFetchAU != null) syncMenuFetchAU.Text = en ? "Fetch Official A/U" : "補抓官方 A/U";
            if (syncMenuSwitchAcct != null) syncMenuSwitchAcct.Text = en ? "Switch Account" : "切換帳號";
            if (syncMenuOpenSync != null) syncMenuOpenSync.Text = en ? "Sync & GSI Settings" : "同步與 GSI 設定";
            if (navTip != null)
            {
                if (btnManualSync != null) navTip.SetToolTip(btnManualSync, en ? "Manual Sync (Ctrl+R)" : "手動同步 (Ctrl+R)");
                if (btnSyncMenu != null) navTip.SetToolTip(btnSyncMenu, en ? "More sync actions" : "更多同步操作");
                if (btnViewTop != null) navTip.SetToolTip(btnViewTop, en ? "Stats Mode (Alt+1)" : "數據模式 (Alt+1)");
                if (btnViewSplit != null) navTip.SetToolTip(btnViewSplit, en ? "Split 50/50 (Alt+2)" : "分割 50/50 (Alt+2)");
                if (btnViewBottom != null) navTip.SetToolTip(btnViewBottom, en ? "Web Mode (Alt+3)" : "網頁模式 (Alt+3)");
                if (btnReloadWeb != null) navTip.SetToolTip(btnReloadWeb, en ? "Reload" : "重整網頁");
            }
            if (lblStatus != null && !string.IsNullOrEmpty(lastStatusRaw))
            {
                string stTxt = en ? TranslateStatusToEn(lastStatusRaw) : lastStatusRaw;
                lblStatus.Text = stTxt;
                if (navTip != null) navTip.SetToolTip(lblStatus, stTxt);
            }
            UpdateTrayLanguage();
        }

        private void HandleCopySharePng(string dataUrl)
        {
            try
            {
                if (string.IsNullOrEmpty(dataUrl))
                {
                    PostToDash(new Dictionary<string, object> { { "type", "sharePngResult" }, { "ok", false }, { "text", "圖片資料為空" } });
                    return;
                }
                int idx = dataUrl.IndexOf("base64,", StringComparison.OrdinalIgnoreCase);
                string b64 = idx >= 0 ? dataUrl.Substring(idx + 7) : dataUrl;
                byte[] bytes = Convert.FromBase64String(b64);
                Action copyAct = delegate
                {
                    using (MemoryStream ms = new MemoryStream(bytes))
                    using (Image img = Image.FromStream(ms))
                    using (Bitmap bmp = new Bitmap(img))
                    {
                        Clipboard.SetImage(bmp);
                    }
                };
                if (this.InvokeRequired) this.Invoke(copyAct);
                else copyAct();

                PostToDash(new Dictionary<string, object> { { "type", "sharePngResult" }, { "ok", true } });
                SetStatus("已複製戰績分享圖卡 PNG 至剪貼簿");
            }
            catch (Exception ex)
            {
                PostToDash(new Dictionary<string, object> { { "type", "sharePngResult" }, { "ok", false }, { "text", "複製圖卡失敗：" + ex.Message } });
            }
        }

        private void HandleSaveSharePng(string dataUrl, string fileName)
        {
            try
            {
                if (string.IsNullOrEmpty(dataUrl))
                {
                    PostToDash(new Dictionary<string, object> { { "type", "sharePngResult" }, { "ok", false }, { "text", "圖片資料為空" } });
                    return;
                }
                int idx = dataUrl.IndexOf("base64,", StringComparison.OrdinalIgnoreCase);
                string b64 = idx >= 0 ? dataUrl.Substring(idx + 7) : dataUrl;
                byte[] bytes = Convert.FromBase64String(b64);

                string safeName = string.IsNullOrWhiteSpace(fileName) ? "LeetifyStats_Match.png" : fileName.Trim();
                foreach (char bad in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(bad, '_');
                if (!safeName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) safeName += ".png";

                string savedPath = "";
                Action saveAct = delegate
                {
                    using (SaveFileDialog sfd = new SaveFileDialog())
                    {
                        sfd.Title = currentLang == "en" ? "Export Match Share Card (PNG)" : "匯出戰績分享圖卡（PNG）";
                        sfd.Filter = "PNG Image (*.png)|*.png";
                        sfd.FileName = safeName;
                        if (sfd.ShowDialog(this) == DialogResult.OK)
                        {
                            File.WriteAllBytes(sfd.FileName, bytes);
                            savedPath = sfd.FileName;
                        }
                    }
                };
                if (this.InvokeRequired) this.Invoke(saveAct);
                else saveAct();

                if (!string.IsNullOrEmpty(savedPath))
                {
                    PostToDash(new Dictionary<string, object> { { "type", "sharePngResult" }, { "ok", true }, { "savedPath", savedPath } });
                    SetStatus(currentLang == "en" ? ("Exported PNG: " + Path.GetFileName(savedPath)) : ("已匯出戰績圖卡：" + Path.GetFileName(savedPath)));
                }
            }
            catch (Exception ex)
            {
                PostToDash(new Dictionary<string, object> { { "type", "sharePngResult" }, { "ok", false }, { "text", "匯出圖卡失敗：" + ex.Message } });
            }
        }

        private void PushUpdateStateToDash(string statusText)
        {
            bool writable = IsDirectoryWritable(appDir);
            string relUrl = string.IsNullOrEmpty(pendingRemoteSha)
                ? (GITHUB_REPO_URL + "/releases/latest")
                : (GITHUB_REPO_URL + "/releases/tag/" + pendingRemoteSha);
            PostToDash(new Dictionary<string, object>
            {
                { "type", "updateStatus" },
                { "currentVersion", APP_VERSION },
                { "autoUpdateEnabled", autoUpdateEnabled },
                { "hasUpdate", pendingHasUpdate },
                { "latestTag", pendingRemoteSha ?? "" },
                { "latestBuildId", pendingBuildId ?? "" },
                { "isHotfix", pendingIsHotfix },
                { "checking", isCheckingUpdate },
                { "applying", isApplyingUpdate },
                { "needsElevation", !writable },
                { "releaseUrl", relUrl },
                { "statusText", currentLang == "en" ? TranslateStatusToEn(statusText) : (statusText ?? "") },
                { "repoUrl", GITHUB_REPO_URL }
            });
        }

        private void PickSplashMediaFile(string kind)
        {
            try
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = kind == "mp4" ? "選擇開啟動畫影片 (MP4 / WebM / MOV / MKV)" : "選擇開啟動畫 GIF";
                    ofd.Filter = kind == "mp4"
                        ? "影片檔案 (*.mp4;*.webm;*.mov;*.mkv;*.m4v)|*.mp4;*.webm;*.mov;*.mkv;*.m4v|所有檔案 (*.*)|*.*"
                        : "GIF 動畫 (*.gif)|*.gif|所有檔案 (*.*)|*.*";
                    if (ofd.ShowDialog(this) == DialogResult.OK && File.Exists(ofd.FileName))
                    {
                        Directory.CreateDirectory(mediaDir);
                        string ext = Path.GetExtension(ofd.FileName).ToLowerInvariant();
                        if (string.IsNullOrEmpty(ext)) ext = kind == "mp4" ? ".mp4" : ".gif";
                        string destName = "splash_" + DateTime.UtcNow.Ticks.ToString() + ext;
                        string destPath = Path.Combine(mediaDir, destName);
                        File.Copy(ofd.FileName, destPath, true);
                        PostToDash(new Dictionary<string, object>
                        {
                            { "type", "splashMediaPicked" },
                            { "kind", kind },
                            { "url", "https://appassets.local/" + destName },
                            { "fileName", Path.GetFileName(ofd.FileName) }
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                PostToDash(new Dictionary<string, object> { { "type", "error" }, { "text", "讀取媒體檔案失敗：" + ex.Message } });
            }
        }

        private static string UnescapeTenorHtml(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            return html
                .Replace("\\/", "/")
                .Replace("\\u002F", "/")
                .Replace("\\u002f", "/")
                .Replace("&amp;", "&");
        }

        private async Task SearchTenorGifsAsync(string query)
        {
            string q = string.IsNullOrWhiteSpace(query) ? "counter strike 2" : query.Trim();
            List<Dictionary<string, object>> items = new List<Dictionary<string, object>>();

            // Layer 1: Tenor public search API
            try
            {
                string url = "https://g.tenor.com/v1/search?q=" + Uri.EscapeDataString(q) + "&key=LIVDSRZULELA&limit=16&media_filter=minimal";
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    req.Headers.TryAddWithoutValidation("Accept", "application/json");
                    req.Headers.UserAgent.Clear();
                    req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/126.0.0.0 Safari/537.36");
                    using (HttpResponseMessage resp = await http.SendAsync(req))
                    {
                        if (resp.IsSuccessStatusCode)
                        {
                            string body = await resp.Content.ReadAsStringAsync();
                            Dictionary<string, object> root = jss.DeserializeObject(body) as Dictionary<string, object>;
                            object[] results = root != null && root.ContainsKey("results") ? root["results"] as object[] : null;
                            if (results != null)
                            {
                                foreach (object obj in results)
                                {
                                    Dictionary<string, object> r = obj as Dictionary<string, object>;
                                    if (r == null) continue;
                                    object[] mediaArr = r.ContainsKey("media") ? r["media"] as object[] : null;
                                    if (mediaArr == null || mediaArr.Length == 0) continue;
                                    Dictionary<string, object> m0 = mediaArr[0] as Dictionary<string, object>;
                                    if (m0 == null) continue;
                                    Dictionary<string, object> gifObj = m0.ContainsKey("gif") ? m0["gif"] as Dictionary<string, object> : (m0.ContainsKey("mediumgif") ? m0["mediumgif"] as Dictionary<string, object> : null);
                                    Dictionary<string, object> tinyObj = m0.ContainsKey("tinygif") ? m0["tinygif"] as Dictionary<string, object> : (m0.ContainsKey("nanogif") ? m0["nanogif"] as Dictionary<string, object> : gifObj);
                                    string fullUrl = gifObj != null ? GetStr(gifObj, "url") : "";
                                    string prevUrl = tinyObj != null ? GetStr(tinyObj, "url") : fullUrl;
                                    if (!string.IsNullOrEmpty(fullUrl))
                                    {
                                        items.Add(new Dictionary<string, object>
                                        {
                                            { "title", GetStr(r, "content_description") },
                                            { "preview", prevUrl },
                                            { "url", fullUrl }
                                        });
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            // Layer 2: HTML fallback (supports redirects, escaped slashes, media/media1/c.tenor.com)
            if (items.Count == 0)
            {
                try
                {
                    string slug = Regex.Replace(q.ToLowerInvariant(), "[^a-z0-9\u4e00-\u9fff]+", "-").Trim('-');
                    if (string.IsNullOrEmpty(slug)) slug = "counter-strike";
                    string webUrl = "https://tenor.com/search/" + Uri.EscapeDataString(slug) + "-gifs";
                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, webUrl))
                    {
                        req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml");
                        req.Headers.TryAddWithoutValidation("Accept-Language", "zh-TW,zh;q=0.9,en;q=0.8");
                        req.Headers.UserAgent.Clear();
                        req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/126.0.0.0 Safari/537.36");
                        using (HttpResponseMessage resp = await http.SendAsync(req))
                        {
                            if (resp.IsSuccessStatusCode)
                            {
                                string html = UnescapeTenorHtml(await resp.Content.ReadAsStringAsync());
                                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                MatchCollection ms = Regex.Matches(
                                    html,
                                    @"https://(?:media1?|c)\.tenor\.com/[A-Za-z0-9_\-/]+\.gif",
                                    RegexOptions.IgnoreCase
                                );
                                foreach (Match m in ms)
                                {
                                    string u = m.Value;
                                    if (u.IndexOf("tenor-logo", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                    if (seen.Add(u))
                                    {
                                        items.Add(new Dictionary<string, object>
                                        {
                                            { "title", q + " (Tenor)" },
                                            { "preview", u },
                                            { "url", u }
                                        });
                                        if (items.Count >= 16) break;
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            PostToDash(new Dictionary<string, object>
            {
                { "type", "gifSearchResults" },
                { "query", q },
                { "items", items }
            });
        }

        private async Task ResolveTenorUrlAsync(string rawUrl, string preferredKind)
        {
            string target = (rawUrl ?? "").Trim();
            if (string.IsNullOrEmpty(target))
            {
                PostToDash(new Dictionary<string, object> { { "type", "tenorUrlError" }, { "text", "網址不可為空" } });
                return;
            }

            try
            {
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, target))
                {
                    req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml");
                    req.Headers.UserAgent.Clear();
                    req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/126.0.0.0 Safari/537.36");
                    using (HttpResponseMessage resp = await http.SendAsync(req))
                    {
                        if (!resp.IsSuccessStatusCode)
                        {
                            PostToDash(new Dictionary<string, object> { { "type", "tenorUrlError" }, { "text", "無法讀取 Tenor 頁面 (HTTP " + ((int)resp.StatusCode).ToString() + ")" } });
                            return;
                        }

                        string html = UnescapeTenorHtml(await resp.Content.ReadAsStringAsync());
                        string gifUrl = "";
                        string mp4Url = "";

                        Match mGif = Regex.Match(html, @"https://(?:media1?|c)\.tenor\.com/[A-Za-z0-9_\-/]+\.gif", RegexOptions.IgnoreCase);
                        if (mGif.Success) gifUrl = mGif.Value;

                        Match mMp4 = Regex.Match(html, @"https://(?:media1?|c)\.tenor\.com/[A-Za-z0-9_\-/]+\.mp4", RegexOptions.IgnoreCase);
                        if (mMp4.Success) mp4Url = mMp4.Value;

                        string chosenKind = preferredKind == "mp4" ? "mp4" : "gif";
                        string chosenUrl = "";

                        if (chosenKind == "mp4")
                        {
                            if (!string.IsNullOrEmpty(mp4Url)) chosenUrl = mp4Url;
                            else if (!string.IsNullOrEmpty(gifUrl)) { chosenUrl = gifUrl; chosenKind = "gif"; }
                        }
                        else
                        {
                            if (!string.IsNullOrEmpty(gifUrl)) chosenUrl = gifUrl;
                            else if (!string.IsNullOrEmpty(mp4Url)) { chosenUrl = mp4Url; chosenKind = "mp4"; }
                        }

                        if (string.IsNullOrEmpty(chosenUrl))
                        {
                            PostToDash(new Dictionary<string, object> { { "type", "tenorUrlError" }, { "text", "在此 Tenor 連結中找不到可播放的 GIF 或 MP4 直連網址" } });
                            return;
                        }

                        string title = "Tenor Media";
                        Match mTitle = Regex.Match(html, @"<meta[^>]+property=[""']og:title[""'][^>]+content=[""']([^""']+)[""']", RegexOptions.IgnoreCase);
                        if (mTitle.Success) title = WebUtility.HtmlDecode(mTitle.Groups[1].Value).Trim();

                        PostToDash(new Dictionary<string, object>
                        {
                            { "type", "tenorUrlResolved" },
                            { "kind", chosenKind },
                            { "url", chosenUrl },
                            { "fileName", title.Length > 40 ? title.Substring(0, 40) : title }
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                PostToDash(new Dictionary<string, object> { { "type", "tenorUrlError" }, { "text", "解析 Tenor 連結失敗：" + ex.Message } });
            }
        }

        private void PushDataToDash()
        {
            if (this.InvokeRequired)
            {
                if (!this.IsDisposed)
                {
                    try { this.BeginInvoke(new Action(PushDataToDash)); } catch { }
                }
                return;
            }
            Dictionary<string, object> profsCopy = new Dictionary<string, object>();
            lock (cacheLock)
            {
                foreach (var kv in profileCache) profsCopy[kv.Key] = kv.Value;
            }

            Dictionary<string, object> auCopy = new Dictionary<string, object>();
            foreach (var kv in matchOfficialAU) auCopy[kv.Key] = kv.Value;
            Dictionary<string, object> histAuCopy = new Dictionary<string, object>();
            lock (cacheLock)
            {
                foreach (var kv in matchHistoryAU) histAuCopy[kv.Key] = kv.Value;
            }

            List<object> srcList = string.IsNullOrEmpty(viewingFriendSid) ? currentMatches : friendMatches;
            List<object> activeMatches = srcList != null ? new List<object>(srcList) : new List<object>();
            PostToDash(new Dictionary<string, object>
            {
                { "type", "dataLoaded" },
                { "steam64", currentSteam64 },
                { "userName", currentUserName },
                { "lang", currentLang },
                { "viewingFriendSteam64", viewingFriendSid },
                { "viewingFriendName", viewingFriendName },
                { "friendMatchesSharedOnly", !string.IsNullOrEmpty(viewingFriendSid) && friendMatchesSharedOnly },
                { "matches", activeMatches },
                { "profiles", profsCopy },
                { "matchAU", auCopy },
                { "matchHistoryAU", histAuCopy },
                { "encounters", BuildEncounterStatsMap() },
                { "currentMatchIndex", currentMatchIndex }
            });
        }

        private void PostToDash(Dictionary<string, object> payload)
        {
            if (!dashReady || this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke(new Action(delegate { PostToDash(payload); })); } catch { }
                return;
            }
            if (webDash == null || webDash.CoreWebView2 == null) return;
            try
            {
                Dictionary<string, object> outPayload = payload;
                if (currentLang == "en" && payload != null && payload.ContainsKey("type") && payload.ContainsKey("text"))
                {
                    string tp = payload["type"] as string;
                    string tx = payload["text"] as string;
                    if (!string.IsNullOrEmpty(tx) &&
                        (tp == "error" || tp == "loading" || tp == "status" || tp == "scrapeStatus" || tp == "tenorUrlError"))
                    {
                        outPayload = new Dictionary<string, object>(payload);
                        outPayload["text"] = TranslateStatusToEn(tx);
                    }
                }
                string json = jss.Serialize(outPayload);
                webDash.CoreWebView2.PostWebMessageAsJson(json);
            }
            catch { }
        }

        private static string TranslateStatusToEn(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = text;
            string[,] map = new string[,] {
                { "正在載入玩家子頁面資料...", "Loading player inspector data..." },
                { "已載入玩家子頁面：", "Loaded player inspector: " },
                { "讀取玩家對局失敗：", "Failed to load player matches: " },
                { "已從 csst.at 匯入玩家補充資訊", "Imported extra player info from csst.at" },
                { "已從 CSTracker 匯入玩家補充資訊", "Imported extra player info from CSTracker" },
                { "已從 SCOPE.GG 匯入玩家補充資訊", "Imported extra player info from SCOPE.GG" },
                { "已成功安裝 CS2 GSI 設定檔！重開 CS2 後即自動啟用即時比分與完賽同步。", "CS2 GSI config installed! Restart CS2 to enable live scores & auto post-match sync." },
                { "安裝 CS2 GSI 設定檔失敗：", "Failed to install CS2 GSI config: " },
                { "已取消選擇 CS2 cfg 資料夾", "CS2 cfg folder selection cancelled." },
                { "已安裝 CS2 GSI 設定檔：", "CS2 GSI config installed: " },
                { "已複製戰績分享圖卡 PNG 至剪貼簿", "Copied share PNG card to clipboard" },
                { "複製圖卡失敗：", "Failed to copy share PNG: " },
                { "圖片資料為空", "Empty image data" },
                { " 熱修更新", " Hotfix" },
                { "網址不可為空", "URL cannot be empty." },
                { "無法讀取 Tenor 頁面 ", "Failed to fetch Tenor page " },
                { "在此 Tenor 連結中找不到可播放的 GIF 或 MP4 直連網址", "No playable GIF or MP4 direct URL found in this Tenor link." },
                { "解析 Tenor 連結失敗：", "Failed to resolve Tenor URL: " },
                { "查無此玩家的公開對局紀錄（該玩家未註冊 Leetify 或設為私人，且本機無共同對局快取）。", "No public matches found for this player (private/unregistered on Leetify, and no shared matches in local cache)." },
                { "此好友目前無可讀取的近期對局（或暫時受限流影響）。", "No public recent matches available for this player (private/unregistered or rate-limited)." },
                { "正在讀取好友最近對局...", "Loading player's recent matches..." },
                { "讀取好友對局失敗：", "Failed to load player matches: " },
                { "正在同步最新對局（零爆量防限流模式）...", "Syncing latest matches (rate-limit safe mode)..." },
                { "目前查無公開對局紀錄，請確認帳號有近期對局或在下方登入 Leetify。", "No public matches found. Confirm your account has recent matches or sign in to Leetify below." },
                { "Leetify API 請求頻率受限（429），請等待約 ", "Leetify API rate-limited (429). Please wait ~" },
                { " 秒後再點手動重整。", "s and click Refresh." },
                { "請輸入正確的 17 碼 Steam64 ID 或 Leetify 個人檔案網址", "Please enter a valid 17-digit Steam64 ID or Leetify profile URL." },
                { "讀取媒體檔案失敗：", "Failed to read media file: " },
                { "同步失敗：", "Sync failed: " },
                { "正在同步 ", "Syncing " },
                { " 的最新對局...", " latest matches..." },
                { "對局已同步（零 Profile API 爆量；將自動從下方頁面 .inner 卡片與表格擷取 A/U）", "Match synced (auto-extracting official A/U & stats from Leetify)" },
                { "已從 Overview 頁面同步 ", "Synced match A/U for " },
                { " 位玩家當場 A/U，正在背景自動同步官方 stats...", " players from Overview, syncing official stats..." },
                { " 位玩家當場 A/U，正在自動補抓官方 A/U...", " players from Overview, fetching official A/U..." },
                { "已從 Overview mini-profile 擷取 ", "Fetched official stats for " },
                { " 位玩家官方 stats", " players from Overview mini-profile" },
                { "目前在 Leetify 限流冷卻中（剩 ", "Leetify rate-limit cooldown (" },
                { " 秒），請稍候再試", "s remaining), please wait" },
                { "請點擊左上角「登入 Leetify」直接於 App 內登入並自動同步", "Click 'Login Leetify' at top-left to sign in and auto-sync" },
                { "請在下方 Leetify 官方頁面完成登入，完成後將自動同步數據", "Sign in on the Leetify page below to auto-sync" },
                { "初始化 WebView2 共用登入環境...", "Initializing WebView2 environment..." },
                { "準備初始化...", "Initializing..." },
                { "切回模式，立即同步最新對局...", "Switched view — syncing latest match..." },
                { "自動同步最新對局紀錄中...", "Auto-syncing latest matches..." },
                { "自動同步間隔已更新為每 ", "Auto-sync interval updated to every " },
                { " 分鐘", " min" },
                { "正在檢查 GitHub 最新 Release...", "Checking GitHub latest release..." },
                { "正在檢查 GitHub 更新...", "Checking GitHub for updates..." },
                { "無法連線至 GitHub 檢查更新（請確認網路狀態）", "Unable to reach GitHub (check internet connection)" },
                { "檢查更新失敗：", "Update check failed: " },
                { "檢查更新失敗", "Update check failed" },
                { "發現 GitHub 新版本（", "New GitHub release available (" },
                { "），點擊即可保留本機資料一鍵升級", ") — click to upgrade and keep local data" },
                { "發現 GitHub 新版本 ", "New GitHub release " },
                { "目前已是最新版本（", "Already up to date (" },
                { "），仍可手動重新同步程式檔", ") — you can still reinstall program files manually" },
                { "檢查完成：目前已是最新版本（", "Check complete: up to date (" },
                { "正在從 GitHub Release 解析並下載最新套件（無需系統管理員或 Git）...", "Downloading latest package from GitHub Releases (no Admin or Git required)..." },
                { "正在從 GitHub 下載更新套件...", "Downloading update from GitHub..." },
                { "此資料夾受系統保護，請在授權視窗點擊「是」完成更新...", "Protected folder — click Yes in the UAC prompt to update..." },
                { "等待系統管理員授權以套用更新...", "Waiting for administrator approval..." },
                { "更新套件下載完成，正在保留本機資料並重新啟動...", "Update downloaded — preserving local data and restarting..." },
                { "正在套用更新並重新啟動...", "Applying update and restarting..." },
                { "已取消系統管理員授權，未套用更新", "Administrator approval cancelled — update aborted" },
                { "已取消系統管理員授權", "Administrator approval cancelled" },
                { "更新失敗：", "Update failed: " },
                { "已開啟啟動時自動更新", "Startup auto-update enabled" },
                { "已關閉自動更新（可隨時手動更新）", "Auto-update disabled (manual updates only)" },
                { "已切換為僅手動更新模式", "Switched to manual update mode" },
                { "正在同步對局資料...", "Syncing match data..." },
                { "正在載入對局詳細數據...", "Loading match details..." },
                { "已偵測到登入帳號", "Signed-in account detected" },
                { "請登入 Leetify 帳號", "Please sign in to Leetify" },
                { "已完成官方 A/U 補抓", "Official A/U fetch complete" },
                { "正在補抓官方 A/U", "Fetching official A/U" },
                { "同步完成", "Sync complete" },
                { "讀取失敗", "Load failed" },
                { "已更新至最新版本", "Updated to latest version" },
                { "已是最新版本", "Already up to date" }
            };
            for (int i = 0; i < map.GetLength(0); i++)
            {
                if (s.IndexOf(map[i, 0], StringComparison.Ordinal) >= 0)
                    s = s.Replace(map[i, 0], map[i, 1]);
            }
            if (Regex.IsMatch(s, @"[\u4e00-\u9fff]"))
            {
                s = Regex.Replace(s, @"[\u4e00-\u9fff\u3000-\u303f\uff00-\uffef]+", " ").Trim();
                if (string.IsNullOrEmpty(s)) s = "Ready";
            }
            return s;
        }

        private void SetStatus(string text)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(delegate { SetStatus(text); }));
                return;
            }
            lastStatusRaw = text ?? "";
            if (lblStatus != null && !lblStatus.IsDisposed)
            {
                string stTxt = currentLang == "en" ? TranslateStatusToEn(lastStatusRaw) : lastStatusRaw;
                lblStatus.Text = stTxt;
                if (navTip != null) navTip.SetToolTip(lblStatus, stTxt);
            }
        }

        private void PushApiKeyStatusToDash(string result)
        {
            PostToDash(new Dictionary<string, object>
            {
                { "type", "apiKeyStatus" },
                { "hasKey", !string.IsNullOrEmpty(currentApiKey) },
                { "result", string.IsNullOrEmpty(result) ? "ok" : result }
            });
        }

        private void PushSyncStateToDash()
        {
            int cdRem = 0;
            bool inCooldown = IsRateLimited(out cdRem);
            string st = !autoSyncEnabled ? "disabled"
                : (isSyncing ? "running"
                    : (inCooldown ? "cooldown"
                        : (isAppIdle ? "idle_suspended"
                            : (currentSplitMode != 1 ? "paused"
                                : (gsiAwaitingFinishedMatch ? "gsi_awaiting"
                                    : (gsiAutoRefreshStoppedForMatch ? "gsi_synced"
                                        : (gsiMatchActive ? "gsi_live" : "idle")))))));
            PostToDash(new Dictionary<string, object>
            {
                { "type", "syncState" },
                { "status", st },
                { "autoSyncEnabled", autoSyncEnabled },
                { "autoSyncRunning", autoSyncEnabled && currentSplitMode == 1 && !gsiAutoRefreshStoppedForMatch && !gsiMatchActive && !isAppIdle },
                { "mode", currentSplitMode },
                { "intervalMin", autoSyncMinutes },
                { "cooldownSec", inCooldown ? cdRem : 0 },
                { "lastSuccessUtc", lastSyncSuccessUtc ?? "" },
                { "gsiSyncedMatchLabel", gsiSyncedMatchLabel ?? "" },
                { "isIdle", isAppIdle },
                { "reqCount1m", GetRecentRequestCount1m() },
                { "reqBudget1m", MAX_REQ_PER_MIN },
                { "recentReqs", GetRecentRequestLogSnapshot() }
            });
        }
    }
}
