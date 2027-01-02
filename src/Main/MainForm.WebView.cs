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


        private bool dashboardBundleChecked = false;

        private void EnsureDashboardModulesPresent(string webRoot)
        {
            if (dashboardBundleChecked || string.IsNullOrEmpty(webRoot)) return;
            dashboardBundleChecked = true;
            try
            {
                string dashEntry = Path.Combine(webRoot, "dashboard", "dashboard.js");
                string stampPath = Path.Combine(webRoot, "dashboard", ".bundle_ver");
                bool missing = !File.Exists(dashEntry);
                bool staleFlat = !missing && string.Equals(webRoot, appDir, StringComparison.OrdinalIgnoreCase)
                    && (!File.Exists(stampPath) || (File.ReadAllText(stampPath).Trim() != APP_VERSION));
                if (!missing && !staleFlat) return;

                using (Stream res = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("LeetifyStatsPC.dashboard_bundle.zip"))
                {
                    if (res == null) return;
                    string rootFull = Path.GetFullPath(webRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    using (ZipArchive za = new ZipArchive(res, ZipArchiveMode.Read))
                    {
                        foreach (ZipArchiveEntry entry in za.Entries)
                        {
                            if (string.IsNullOrEmpty(entry.Name)) continue;
                            string rel = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                            string destPath = Path.GetFullPath(Path.Combine(webRoot, rel));
                            if (!destPath.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) continue;
                            string dir = Path.GetDirectoryName(destPath);
                            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                            using (Stream es = entry.Open())
                            using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                es.CopyTo(fs);
                            }
                        }
                    }
                    string dashDir = Path.Combine(webRoot, "dashboard");
                    if (!Directory.Exists(dashDir)) Directory.CreateDirectory(dashDir);
                    File.WriteAllText(stampPath, APP_VERSION, Encoding.UTF8);
                }
            }
            catch (Exception ex) { LogError("EnsureDashboardModulesPresent", ex); }
        }

        private string ResolveWebRootDir()
        {
            string internalUi = Path.Combine(appDir, "_internal", "ui");
            if (File.Exists(Path.Combine(internalUi, "dashboard.html")))
            {
                EnsureDashboardModulesPresent(internalUi);
                return internalUi;
            }
            string uiDir = Path.Combine(appDir, "ui");
            if (File.Exists(Path.Combine(uiDir, "dashboard.html")))
            {
                EnsureDashboardModulesPresent(uiDir);
                return uiDir;
            }
            EnsureDashboardModulesPresent(appDir);
            return appDir;
        }

        private string _UnusedResolveWebRootDir()
        {
            string internalUi = Path.Combine(appDir, "_internal", "ui");
            if (File.Exists(Path.Combine(internalUi, "dashboard.html"))) return internalUi;
            string uiDir = Path.Combine(appDir, "ui");
            if (File.Exists(Path.Combine(uiDir, "dashboard.html"))) return uiDir;
            return appDir;
        }

        private async void SetWebViewsSuspended(bool suspend)
        {
            // NEVER suspend webDash!
            WebView2[] targets = new WebView2[] { webLeetify, webScraper };
            for (int i = 0; i < targets.Length; i++)
            {
                WebView2 wv = targets[i];
                if (wv == null || wv.CoreWebView2 == null) continue;
                try
                {
                    if (suspend)
                    {
                        if (wv == webLeetify && !isLoggingInMode) wv.Visible = false;
                        await wv.CoreWebView2.TrySuspendAsync();
                    }
                    else
                    {
                        wv.CoreWebView2.Resume();
                        if (wv == webLeetify) wv.Visible = (currentSplitMode != 1);
                    }
                }
                catch (Exception ex) { LogError("SetWebViewsSuspended", ex); }
            }
        }

        public static bool IsTrustedLeetifyApiUrl(string url)
        {
            Uri ru;
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out ru)) return false;
            return string.Equals(ru.Scheme, "https", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(ru.Host, "api.cs-prod.leetify.com", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsTrustedDashMessageSource(string source, string dashPath)
        {
            if (string.IsNullOrEmpty(source)) return false;
            string s = source.Trim();
            if (string.Equals(s, "about:blank", StringComparison.OrdinalIgnoreCase)) return true;
            if (s.StartsWith("https://app.local/", StringComparison.OrdinalIgnoreCase)) return true;
            if (s.StartsWith("https://appassets.local/", StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(dashPath))
            {
                try
                {
                    string expected = new Uri(dashPath).AbsoluteUri;
                    if (s.StartsWith(expected, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch { }
            }
            return false;
        }

        public static bool IsAllowedExternalWebUrl(string url)
        {
            Uri ru;
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out ru)) return false;
            if (!string.Equals(ru.Scheme, "https", StringComparison.OrdinalIgnoreCase)) return false;
            string h = (ru.Host ?? "").ToLowerInvariant();
            if (h == "leetify.com" || h.EndsWith(".leetify.com")) return true;
            if (h == "steamcommunity.com" || h.EndsWith(".steamcommunity.com")) return true;
            if (h == "csst.at" || h == "cstracker.gg" || h == "scope.gg" || h == "app.scope.gg") return true;
            if (h == "github.com" || h == "music.youtube.com" || h == "accounts.google.com") return true;
            return false;
        }

        private void SetupDashWebView()
        {
            dashReady = true;
            webDash.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            try
            {
                Directory.CreateDirectory(mediaDir);
                webDash.CoreWebView2.SetVirtualHostNameToFolderMapping("app.local", ResolveWebRootDir(), CoreWebView2HostResourceAccessKind.Allow);
                webDash.CoreWebView2.SetVirtualHostNameToFolderMapping("appassets.local", mediaDir, CoreWebView2HostResourceAccessKind.Allow);
            }
            catch { }
            webDash.CoreWebView2.WebMessageReceived += async delegate(object s, CoreWebView2WebMessageReceivedEventArgs args)
            {
                try
                {
                    if (!IsTrustedDashMessageSource(args.Source, Path.Combine(ResolveWebRootDir(), "dashboard.html")))
                    {
                        LogError("DashMsgSourceRejected", new Exception("Rejected source: " + (args.Source ?? "")));
                        return;
                    }
                    string raw = args.TryGetWebMessageAsString();
                    if (string.IsNullOrEmpty(raw)) return;
                    Dictionary<string, object> msg = jss.DeserializeObject(raw) as Dictionary<string, object>;
                    if (msg == null) return;
                    await HandleDashMessageAsync(msg);
                }
                catch (Exception ex) { LogError("DashWebMessageReceived", ex); }
            };
        }

        private void SetupLeetifyWebView()
        {
            leetifyReady = true;
            webLeetify.CoreWebView2.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs args)
            {
                if (!string.IsNullOrEmpty(args.Uri))
                {
                    args.Handled = true;
                    webLeetify.CoreWebView2.Navigate(args.Uri);
                }
            };

            // Receive live .inner/.stats player card extractions from the official Leetify page (ZERO extra API requests!)
            webLeetify.CoreWebView2.WebMessageReceived += delegate(object s, CoreWebView2WebMessageReceivedEventArgs args)
            {
                try
                {
                    string raw = args.TryGetWebMessageAsString();
                    if (string.IsNullOrEmpty(raw)) return;
                    Dictionary<string, object> msg = jss.DeserializeObject(raw) as Dictionary<string, object>;
                    if (msg == null) return;
                    string msgType = GetStr(msg, "type");
                    if (msgType == "innerStatsCaptured")
                    {
                        HandleCapturedInnerStats(msg);
                    }
                    else if (msgType == "overviewAUCaptured")
                    {
                        HandleCapturedOverviewAU(msg);
                    }
                }
                catch { }
            };

            webLeetify.CoreWebView2.SourceChanged += delegate
            {
                try
                {
                    string u = webLeetify.CoreWebView2.Source ?? "";
                    lblWebUrl.Text = u;
                    TryExtractSteamFromUrl(u);
                    if (u.IndexOf("match-details/", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        StartMatchTableDomScraper();
                    }
                }
                catch { }
            };

            webLeetify.CoreWebView2.NavigationCompleted += async delegate
            {
                try
                {
                    await InstallInnerStatsObserverAsync();
                    string u = webLeetify.CoreWebView2.Source ?? "";
                    if (u.IndexOf("match-details/", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        StartMatchTableDomScraper();
                    }
                    else if (u.IndexOf("csst.at/profile/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             u.IndexOf("cstracker.gg/players/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             u.IndexOf("app.scope.gg/profile/", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Task ignoredExt = TryIngestVisibleExternalProfileAsync(u);
                    }
                }
                catch { }
            };

            webLeetify.CoreWebView2.WebResourceResponseReceived += async delegate(object s, CoreWebView2WebResourceResponseReceivedEventArgs args)
            {
                try
                {
                    string reqUrl = args.Request.Uri ?? "";
                    if (!IsTrustedLeetifyApiUrl(reqUrl)) return;

                    if (args.Response != null && args.Response.StatusCode == 429)
                    {
                        TriggerRateLimit(60);
                        return;
                    }

                    try
                    {
                        foreach (var hdr in args.Request.Headers)
                        {
                            if (string.Equals(hdr.Key, "Authorization", StringComparison.OrdinalIgnoreCase) &&
                                !string.IsNullOrEmpty(hdr.Value) && hdr.Value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                            {
                                bool wasEmpty = string.IsNullOrEmpty(capturedBearerToken);
                                capturedBearerToken = hdr.Value.Trim();
                                TryExtractSteamFromJwt(capturedBearerToken);
                                if (wasEmpty && !string.IsNullOrEmpty(currentSteam64) && currentMatches.Count == 0 && !isSyncing && !retriedSyncAfterToken)
                                {
                                    retriedSyncAfterToken = true;
                                    this.BeginInvoke(new Action(async delegate { await SyncUserAsync(true); }));
                                }
                            }
                        }
                    }
                    catch { }

                    if (args.Response == null || args.Response.StatusCode < 200 || args.Response.StatusCode >= 300) return;

                    Stream contentStream = null;
                    try { contentStream = await args.Response.GetContentAsync(); } catch { return; }
                    if (contentStream == null) return;

                    string body = "";
                    using (StreamReader sr = new StreamReader(contentStream, Encoding.UTF8))
                    {
                        body = await sr.ReadToEndAsync();
                    }
                    if (string.IsNullOrEmpty(body) || body.Length < 10) return;

                    if (reqUrl.IndexOf("/myself", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        reqUrl.IndexOf("/user", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        TryHandleLoginJson(body);
                    }

                    if (reqUrl.IndexOf("/api/profile", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        reqUrl.IndexOf("mini-profile", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        TryIngestOfficialProfileJson(reqUrl, body);
                    }

                    if (reqUrl.IndexOf("/api/games/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        reqUrl.IndexOf("/matches/", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        TryIngestOfficialMatchJson(body);
                    }
                }
                catch { }
            };
        }

        private void HandleCapturedInnerStats(Dictionary<string, object> msg)
        {
            object[] items = GetArray(msg, "items");
            if (items == null || items.Length == 0) return;

            int updated = 0;
            foreach (object o in items)
            {
                Dictionary<string, object> rec = o as Dictionary<string, object>;
                if (rec == null) continue;

                string sid = GetStr(rec, "sid");
                string nm = GetStr(rec, "name");
                if (string.IsNullOrEmpty(sid) && !string.IsNullOrEmpty(nm))
                {
                    string nk = nm.Trim().ToLowerInvariant();
                    if (currentMatchNameToSid.ContainsKey(nk))
                        sid = currentMatchNameToSid[nk];
                }
                if (string.IsNullOrEmpty(sid)) continue;

                double aim = GetDouble(rec, "aim", 0);
                double util = GetDouble(rec, "utility", 0);
                double pos = GetDouble(rec, "positioning", 0);
                double clutch = GetDouble(rec, "clutch", 0);
                double opening = GetDouble(rec, "opening", 0);
                if (aim <= 0 && util <= 0 && pos <= 0) continue;

                Dictionary<string, object> ratings = new Dictionary<string, object>
                {
                    { "aim", aim },
                    { "utility", util },
                    { "positioning", pos },
                    { "clutch", clutch },
                    { "opening", opening }
                };
                Dictionary<string, object> profPatch = new Dictionary<string, object>
                {
                    { "rating", ratings },
                    { "scrapedRatings", ratings },
                    { "_fromWebProfile", true },
                    { "_scraped", true }
                };
                if (!string.IsNullOrEmpty(nm)) profPatch["name"] = nm;

                int wins = GetInt(rec, "wins", 0);
                int tot = GetInt(rec, "totalRecent", 0);
                if (tot >= 3)
                    profPatch["winrate"] = Math.Round((double)wins / tot, 3);

                int prem = GetInt(rec, "premier", 0);
                int fc = GetInt(rec, "faceit", 0);
                if (prem >= 1000 || (fc >= 1 && fc <= 10))
                {
                    Dictionary<string, object> ranks = new Dictionary<string, object>();
                    if (prem >= 1000) ranks["premier"] = prem;
                    if (fc >= 1 && fc <= 10) ranks["faceit"] = fc;
                    profPatch["ranks"] = ranks;
                }

                MergeIntoProfileCache(sid, profPatch, true);
                Dictionary<string, object> merged = GetCachedProfile(sid);
                if (merged != null)
                {
                    updated++;
                    PostToDash(new Dictionary<string, object>
                    {
                        { "type", "profileUpdated" },
                        { "steam64", sid },
                        { "profile", merged }
                    });
                }
            }

            if (updated > 0)
            {
                SaveDiskCaches();
                SetStatus("✅ 已從 Overview mini-profile 擷取 " + updated + " 位玩家官方 stats");
            }
        }

        private void HandleCapturedOverviewAU(Dictionary<string, object> msg)
        {
            Dictionary<string, object> parsed = msg.ContainsKey("matchAU") ? msg["matchAU"] as Dictionary<string, object> : null;
            if (parsed == null || parsed.Count == 0) return;

            int sidCount = 0;
            Dictionary<string, Dictionary<string, object>> targetAU = activeScraperIsInspector ? inspectorMatchAU : matchOfficialAU;
            foreach (var kv in parsed)
            {
                Dictionary<string, object> rec = kv.Value as Dictionary<string, object>;
                if (rec != null)
                {
                    targetAU[kv.Key] = rec;
                    if (!kv.Key.StartsWith("name:", StringComparison.OrdinalIgnoreCase)) sidCount++;
                }
            }
            RecordCurrentPlayerMatchHistoryAU(parsed);
            PostToDash(new Dictionary<string, object>
            {
                { "type", "matchAUUpdated" },
                { "forInspector", activeScraperIsInspector },
                { "matchAU", parsed }
            });
            int playerCount = sidCount > 0 ? sidCount : parsed.Count;
            SetStatus("✅ 已從 Overview 頁面同步 " + playerCount + " 位玩家當場 A/U，正在背景自動同步官方 stats...");
            TriggerAutoOverviewMiniProfileSweepIfNeeded();
        }

        private void StartMatchTableDomScraper()
        {
            if (matchDomCts != null)
            {
                try { matchDomCts.Cancel(); } catch { }
            }
            matchDomCts = new CancellationTokenSource();
            CancellationToken ct = matchDomCts.Token;
            Task ignoredDomTask = ScrapeMatchTableFromBottomWebAsync(ct);
        }

        private async Task ScrapeMatchTableFromBottomWebAsync(CancellationToken ct)
        {
            if (!leetifyReady || webLeetify.CoreWebView2 == null) return;
            await InstallInnerStatsObserverAsync();

            int bestCount = 0;
            for (int attempt = 0; attempt < 20; attempt++)
            {
                if (ct.IsCancellationRequested) return;
                try { await Task.Delay(750, ct); } catch { return; }
                if (ct.IsCancellationRequested) return;

                try
                {
                    await webLeetify.CoreWebView2.ExecuteScriptAsync("if (window.__leetifyScanOverviewNow) window.__leetifyScanOverviewNow();");
                    string js = @"
(function(){
  try {
    var out = {};
    function headerLabel(el) {
      if (!el) return '';
      var parts = [
        el.innerText || '',
        el.textContent || '',
        el.getAttribute ? (el.getAttribute('aria-label') || '') : '',
        el.getAttribute ? (el.getAttribute('title') || '') : '',
        el.getAttribute ? (el.getAttribute('mattooltip') || '') : '',
        el.className && typeof el.className === 'string' ? el.className : ''
      ];
      return parts.join(' ').trim().toLowerCase();
    }
    function parseNum(el) {
      if (!el) return null;
      var m = (el.innerText || el.textContent || '').trim().match(/\d+(?:\.\d+)?/);
      return m ? parseFloat(m[0]) : null;
    }
    function processRows(headers, rows) {
      var aimIdx = -1, utilIdx = -1;
      for (var hi = 0; hi < headers.length; hi++) {
        var ht = headerLabel(headers[hi]);
        if (aimIdx < 0 && (ht === 'aim' || /\baim\b/.test(ht) || ht.indexOf('aim-rating') >= 0 || ht.indexOf('aim_rating') >= 0)) aimIdx = hi;
        if (utilIdx < 0 && (/\butil(ity)?\b/.test(ht) || ht.indexOf('utility') >= 0 || ht.indexOf('util-rating') >= 0)) utilIdx = hi;
      }
      for (var ri = 0; ri < rows.length; ri++) {
        var row = rows[ri];
        var cells = row.querySelectorAll('td, [role=""cell""]');
        if (!cells || !cells.length) continue;
        var aTag = row.querySelector('a[href*=""/profile/""]');
        var sid = '';
        if (aTag && aTag.href) {
          var sm = aTag.href.match(/7656119\d{10}/);
          if (sm) sid = sm[0];
        }
        var rawName = '';
        if (aTag && aTag.innerText) rawName = aTag.innerText.trim().split('\n')[0].trim();
        else if (cells[0]) rawName = (cells[0].innerText || '').trim().split('\n')[0].trim();
        var aimCell = (aimIdx >= 0 && cells.length > aimIdx) ? cells[aimIdx] : row.querySelector('td[class*=""aim""], [role=""cell""][class*=""aim""]');
        var utilCell = (utilIdx >= 0 && cells.length > utilIdx) ? cells[utilIdx] : row.querySelector('td[class*=""util""], [role=""cell""][class*=""util""]');
        var aimVal = parseNum(aimCell);
        var utilVal = parseNum(utilCell);
        if (aimVal !== null || utilVal !== null) {
          var rec = {};
          if (aimVal !== null) rec.aim = aimVal;
          if (utilVal !== null) rec.utility = utilVal;
          if (sid) out[sid] = rec;
          if (rawName) out['name:' + rawName.toLowerCase()] = rec;
        }
      }
    }
    var tables = document.querySelectorAll('table');
    for (var ti = 0; ti < tables.length; ti++) {
      var ths = tables[ti].querySelectorAll('thead th, tr:first-child th');
      var trs = tables[ti].querySelectorAll('tbody tr');
      if (trs.length) processRows(ths, trs);
    }
    var ariaTables = document.querySelectorAll('[role=""table""], mat-table, cdk-table');
    for (var ai = 0; ai < ariaTables.length; ai++) {
      var aths = ariaTables[ai].querySelectorAll('[role=""columnheader""]');
      var atrs = ariaTables[ai].querySelectorAll('[role=""row""]');
      if (atrs.length) processRows(aths, atrs);
    }
    return JSON.stringify(out);
  } catch(e) { return '{}'; }
})();";
                    string raw = await webLeetify.CoreWebView2.ExecuteScriptAsync(js);
                    string unescaped = UnescapeWebViewString(raw);
                    if (string.IsNullOrEmpty(unescaped) || unescaped == "{}") continue;

                    Dictionary<string, object> parsed = jss.DeserializeObject(unescaped) as Dictionary<string, object>;
                    if (parsed != null && parsed.Count >= 2 && parsed.Count > bestCount)
                    {
                        bestCount = parsed.Count;
                        int sidCount = 0;
                        Dictionary<string, Dictionary<string, object>> targetAU = activeScraperIsInspector ? inspectorMatchAU : matchOfficialAU;
                        foreach (var kv in parsed)
                        {
                            Dictionary<string, object> rec = kv.Value as Dictionary<string, object>;
                            if (rec != null)
                            {
                                targetAU[kv.Key] = rec;
                                if (!kv.Key.StartsWith("name:", StringComparison.OrdinalIgnoreCase)) sidCount++;
                            }
                        }
                        RecordCurrentPlayerMatchHistoryAU(parsed);
                        PostToDash(new Dictionary<string, object>
                        {
                            { "type", "matchAUUpdated" },
                            { "forInspector", activeScraperIsInspector },
                            { "matchAU", parsed }
                        });
                        int playerCount = sidCount > 0 ? sidCount : parsed.Count;
                        SetStatus("✅ 已從 Overview 頁面同步 " + playerCount + " 位玩家當場 A/U，正在自動補抓官方 A/U...");
                        TriggerAutoOverviewMiniProfileSweepIfNeeded();
                        if (playerCount >= 10) return;
                    }
                }
                catch { }
            }
        }

        private void SetupScraperWebView()
        {
            scraperReady = true;
            webScraper.CoreWebView2.Settings.AreDefaultScriptDialogsEnabled = false;
            webScraper.CoreWebView2.Settings.IsStatusBarEnabled = false;
            webScraper.CoreWebView2.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs args)
            {
                args.Handled = true;
            };

            webScraper.CoreWebView2.WebResourceResponseReceived += async delegate(object s, CoreWebView2WebResourceResponseReceivedEventArgs args)
            {
                try
                {
                    string reqUrl = args.Request.Uri ?? "";
                    if (!IsTrustedLeetifyApiUrl(reqUrl)) return;
                    if (args.Response != null && args.Response.StatusCode == 429)
                    {
                        TriggerRateLimit(60);
                        return;
                    }
                    if (args.Response == null || args.Response.StatusCode < 200 || args.Response.StatusCode >= 300) return;
                    if (reqUrl.IndexOf("profile", StringComparison.OrdinalIgnoreCase) < 0 &&
                        reqUrl.IndexOf("player", StringComparison.OrdinalIgnoreCase) < 0) return;

                    Stream contentStream = null;
                    try { contentStream = await args.Response.GetContentAsync(); } catch { return; }
                    if (contentStream == null) return;

                    string body = "";
                    using (StreamReader sr = new StreamReader(contentStream, Encoding.UTF8))
                    {
                        body = await sr.ReadToEndAsync();
                    }
                    if (string.IsNullOrEmpty(body) || body.Length < 20) return;

                    Dictionary<string, object> parsed = TryParseOfficialProfilePayload(body);
                    if (parsed != null && ProfileHasAU(parsed))
                    {
                        string sid = activeScrapeSid;
                        if (string.IsNullOrEmpty(sid)) sid = ExtractSteam64FromText(reqUrl) ?? ExtractSteam64FromText(body) ?? "";
                        if (!string.IsNullOrEmpty(sid))
                        {
                            MergeIntoProfileCache(sid, parsed, true);
                            var tcs = activeScrapeApiTcs;
                            if (tcs != null && sid == activeScrapeSid)
                                tcs.TrySetResult(parsed);
                        }
                    }
                }
                catch { }
            };
        }

        private void EnterLoginMode()
        {
            isLoggingInMode = true;
            SetSplitMode(2);
            SetStatus("請在下方 Leetify 官方頁面完成登入，完成後將自動同步數據");
            if (leetifyReady && webLeetify.CoreWebView2 != null)
            {
                webLeetify.CoreWebView2.Navigate(LEETIFY_APP_URL);
            }
            if (!loginPollTimer.Enabled) loginPollTimer.Start();
        }

        private async Task SwitchAccountAsync()
        {
            currentSteam64 = "";
            currentUserName = "";
            capturedBearerToken = "";
            viewingFriendSid = "";
            viewingFriendName = "";
            SaveSession();
            UpdateLoginButtonText();

            try
            {
                if (leetifyReady && webLeetify.CoreWebView2 != null)
                {
                    await webLeetify.CoreWebView2.Profile.ClearBrowsingDataAsync(
                        CoreWebView2BrowsingDataKinds.Cookies |
                        CoreWebView2BrowsingDataKinds.LocalStorage |
                        CoreWebView2BrowsingDataKinds.AllSite);
                }
            }
            catch { }

            EnterLoginMode();
        }

        private async Task PollLoginStateAsync()
        {
            if (loginPollBusy) return;
            if (!leetifyReady || webLeetify.CoreWebView2 == null) return;
            if (!string.IsNullOrEmpty(currentSteam64) && !isLoggingInMode)
            {
                loginPollTimer.Stop();
                return;
            }

            loginPollBusy = true;
            try
            {
                // Synchronous JS only — avoids WebView2 ExecuteScriptAsync Promise serialization error (ArgumentException)
                string js = @"
(function(){
  try {
    var out = { sid: '', name: '', token: '' };
    var mUrl = (location.href || '').match(/7656119\d{10}/);
    if (mUrl) out.sid = mUrl[0];
    try {
      for (var i = 0; i < localStorage.length; i++) {
        var k = localStorage.key(i), v = localStorage.getItem(k) || '';
        if (!out.token && v.split('.').length === 3 && v.length > 60) out.token = v.replace(/^""|""$/g,'');
        var m = v.match(/7656119\d{10}/);
        if (!out.sid && m) out.sid = m[0];
      }
    } catch(e){}
    if (!out.sid) {
      var a = document.querySelector('a[href*=""/app/profile/7656119""]');
      if (a && a.href) { var ma = a.href.match(/7656119\d{10}/); if (ma) out.sid = ma[0]; }
    }
    return JSON.stringify(out);
  } catch(e){ return '{}'; }
})();";
                string resRaw = await webLeetify.CoreWebView2.ExecuteScriptAsync(js);
                string unescaped = UnescapeWebViewString(resRaw);
                if (string.IsNullOrEmpty(unescaped) || unescaped == "{}") return;

                Dictionary<string, object> obj = jss.DeserializeObject(unescaped) as Dictionary<string, object>;
                if (obj == null) return;

                string tok = GetStr(obj, "token");
                if (!string.IsNullOrEmpty(tok) && string.IsNullOrEmpty(capturedBearerToken))
                    capturedBearerToken = tok.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? tok : ("Bearer " + tok);

                string sid = GetStr(obj, "sid");
                string name = GetStr(obj, "name");

                // Throttled authoritative lookup via C# (>= 15s cooldown) only when token exists without steam64
                if (string.IsNullOrEmpty(sid) && !string.IsNullOrEmpty(capturedBearerToken) &&
                    (DateTime.UtcNow - lastMyselfApiAttemptUtc).TotalSeconds >= 15)
                {
                    lastMyselfApiAttemptUtc = DateTime.UtcNow;
                    string myselfJson = await HttpGetInternalAuthedAsync("https://api.cs-prod.leetify.com/api/myself");
                    if (!string.IsNullOrEmpty(myselfJson))
                    {
                        Dictionary<string, object> mj = jss.DeserializeObject(myselfJson) as Dictionary<string, object>;
                        if (mj != null)
                        {
                            string msid = GetStr(mj, "steam64Id");
                            if (string.IsNullOrEmpty(msid)) msid = GetStr(mj, "steam64_id");
                            if (string.IsNullOrEmpty(msid) && mj.ContainsKey("steam") && mj["steam"] is Dictionary<string, object>)
                                msid = GetStr((Dictionary<string, object>)mj["steam"], "id");
                            if (Regex.IsMatch(msid ?? "", @"^7656119\d{10}$")) sid = msid;
                            if (string.IsNullOrEmpty(name))
                            {
                                name = GetStr(mj, "nickname");
                                if (string.IsNullOrEmpty(name)) name = GetStr(mj, "name");
                                if (string.IsNullOrEmpty(name)) name = GetStr(mj, "steamNickname");
                            }
                        }
                    }
                }

                if (!string.IsNullOrEmpty(sid) && Regex.IsMatch(sid, @"^7656119\d{10}$"))
                {
                    await OnLoggedInDetectedAsync(sid, name);
                }
            }
            catch (Exception ex) { LogError("PollLoginStateAsync", ex); }
            finally { loginPollBusy = false; }
        }

        private async Task OnLoggedInDetectedAsync(string sid, string name)
        {
            bool changed = (sid != currentSteam64) || isLoggingInMode;
            currentSteam64 = sid;
            if (!string.IsNullOrEmpty(name)) currentUserName = name;
            isLoggingInMode = false;
            loginPollTimer.Stop();
            SaveSession();
            UpdateLoginButtonText();

            if (changed)
            {
                retriedSyncAfterToken = false;
                if (string.IsNullOrEmpty(capturedBearerToken))
                {
                    await Task.Delay(600);
                }
                SetSplitMode(1);
                await SyncUserAsync(true);
            }
        }

        private void UpdateLoginButtonText()
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(UpdateLoginButtonText));
                return;
            }
            if (!string.IsNullOrEmpty(currentSteam64))
            {
                string label = string.IsNullOrEmpty(currentUserName) ? currentSteam64.Substring(Math.Max(0, currentSteam64.Length - 6)) : currentUserName;
                if (label.Length > 12) label = label.Substring(0, 12) + "…";
                btnLogin.Text = label;
                btnLogin.BackColor = Color.FromArgb(32, 46, 40);
                btnLogin.ForeColor = Color.FromArgb(120, 240, 180);
                if (picAvatar != null) picAvatar.Visible = false;
            }
            else
            {
                btnLogin.Text = currentLang == "en" ? "Login Leetify" : "登入 Leetify";
                btnLogin.BackColor = Color.FromArgb(248, 73, 130);
                btnLogin.ForeColor = Color.White;
                if (picAvatar != null) picAvatar.Visible = false;
            }
        }

        private void TryExtractSteamFromUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            if (url.IndexOf("/app/profile/", StringComparison.OrdinalIgnoreCase) >= 0 && isLoggingInMode)
            {
                string sid = ExtractSteam64FromText(url);
                if (!string.IsNullOrEmpty(sid))
                {
                    Task ignoredLoginTask = OnLoggedInDetectedAsync(sid, "");
                }
            }
        }

        private void TryExtractSteamFromJwt(string bearer)
        {
            try
            {
                string tok = bearer.Replace("Bearer ", "").Trim();
                string[] parts = tok.Split('.');
                if (parts.Length < 2) return;
                string payload = parts[1].Replace('-', '+').Replace('_', '/');
                while (payload.Length % 4 != 0) payload += "=";
                string json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
                TryHandleLoginJson(json);
            }
            catch (Exception ex) { LogError("TryExtractSteamFromJwt", ex); }
        }

        private void TryHandleLoginJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            string sid = ExtractSteam64FromText(json);
            if (string.IsNullOrEmpty(sid)) return;

            string nm = "";
            try
            {
                Dictionary<string, object> d = jss.DeserializeObject(json) as Dictionary<string, object>;
                if (d != null)
                {
                    nm = GetStr(d, "name");
                    if (string.IsNullOrEmpty(nm)) nm = GetStr(d, "username");
                }
            }
            catch (Exception ex) { LogError("TryHandleLoginJson", ex); }

            if (string.IsNullOrEmpty(currentSteam64) || isLoggingInMode)
            {
                this.BeginInvoke(new Action(async delegate { await OnLoggedInDetectedAsync(sid, nm); }));
            }
        }

        private string UnescapeWebViewString(string raw)
        {
            if (string.IsNullOrEmpty(raw) || raw == "null") return "";
            try
            {
                object o = jss.DeserializeObject(raw);
                return o != null ? o.ToString() : "";
            }
            catch { return raw.Trim('"'); }
        }
    }
}
