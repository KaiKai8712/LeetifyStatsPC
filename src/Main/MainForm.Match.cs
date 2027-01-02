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


        private static bool IsValidUuid(string s)
        {
            return !string.IsNullOrEmpty(s) && UuidRegex.IsMatch(s.Trim());
        }

        private static string GetMatchId(Dictionary<string, object> m)
        {
            if (m == null) return "";
            string id = GetStr(m, "id");
            if (string.IsNullOrEmpty(id)) id = GetStr(m, "match_id");
            if (string.IsNullOrEmpty(id)) id = GetStr(m, "gameId");
            return id ?? "";
        }

        private static object[] GetMatchStatsArray(Dictionary<string, object> m)
        {
            if (m == null) return null;
            return GetArray(m, "stats") ?? GetArray(m, "player_stats") ?? GetArray(m, "playerStats");
        }

        private static bool IsFullMatchRoster(Dictionary<string, object> m)
        {
            object[] stats = GetMatchStatsArray(m);
            if (stats == null || stats.Length < 2) return false;
            HashSet<int> teams = new HashSet<int>();
            for (int i = 0; i < stats.Length; i++)
            {
                Dictionary<string, object> p = stats[i] as Dictionary<string, object>;
                if (p == null) continue;
                int t = GetInt(p, "initial_team_number", -1);
                if (t < 0) t = GetInt(p, "team_number", -1);
                if (t < 0) t = GetInt(p, "initialTeamNumber", -1);
                if (t < 0) t = GetInt(p, "teamNumber", -1);
                if (t >= 0) teams.Add(t);
            }
            return teams.Count >= 2 || stats.Length >= 6;
        }

        private async Task<bool> HasNewTopMatchAsync()
        {
            if (string.IsNullOrEmpty(currentSteam64)) return true;
            string body = await HttpGetLeetifyWebPacedAsync("https://api.cs-prod.leetify.com/api/mini-profiles/" + Uri.EscapeDataString(currentSteam64));
            if (string.IsNullOrEmpty(body)) return false;
            Dictionary<string, object> mp = NormalizeMiniProfilePayload(body);
            if (mp == null) return false;
            object[] rm = GetArray(mp, "recentMatches") ?? GetArray(mp, "recent_matches");
            if (rm == null || rm.Length == 0) return false;
            Dictionary<string, object> topObj = rm[0] as Dictionary<string, object>;
            string topId = GetStr(topObj, "id");
            if (string.IsNullOrEmpty(topId)) return false;
            if (string.Equals(topId, lastTopFingerprint, StringComparison.OrdinalIgnoreCase)) return false;
            lastTopFingerprint = topId;
            return true;
        }

        private Task SyncUserAsync(bool force)
        {
            return SyncUserAsync(force, force);
        }

        private async Task SyncUserAsync(bool force, bool isManual)
        {
            if (isSyncing) return;
            if (string.IsNullOrEmpty(currentSteam64))
            {
                PostToDash(new Dictionary<string, object> { { "type", "needLogin" } });
                return;
            }

            int cdRem;
            if (!isManual && IsRateLimited(out cdRem))
            {
                PushSyncStateToDash();
                return;
            }
            if (!isManual && !gsiAwaitingFinishedMatch && initialFullSyncDone && (DateTime.UtcNow - lastSyncCompletedUtc).TotalSeconds < 60)
            {
                PushSyncStateToDash();
                return;
            }
            if (!isManual && !gsiAwaitingFinishedMatch && initialFullSyncDone && !string.IsNullOrEmpty(lastTopFingerprint))
            {
                bool hasNew = await HasNewTopMatchAsync();
                if (!hasNew)
                {
                    lastSyncCompletedUtc = DateTime.UtcNow;
                    PushSyncStateToDash();
                    return;
                }
            }

            isSyncing = true;
            lastSyncWasManual = isManual;
            lastSyncWasBrandNewMatch = false;
            PushSyncStateToDash();
            viewingFriendSid = "";
            viewingFriendName = "";
            friendMatchesSharedOnly = false;
            PostToDash(new Dictionary<string, object> { { "type", "loading" }, { "text", "正在同步最新對局（防限流智慧模式）..." } });
            SetStatus("正在同步 " + currentSteam64 + " 的最新對局...");

            try
            {
                PlayerMatchesResult mRes = await FetchPlayerMatchesExAsync(currentSteam64, true);
                List<object> matches = mRes != null ? mRes.Matches : new List<object>();
                if (matches == null || matches.Count == 0)
                {
                    int rem;
                    string errTxt = IsRateLimited(out rem)
                        ? ("Leetify API 請求頻率受限（429），請等待約 " + rem + " 秒後再點手動重整。")
                        : ((lastPublicApiUnauthorized && string.IsNullOrEmpty(currentApiKey))
                            ? "Leetify Public API 需要授權（401）：請貼上免費 Leetify API Key，或點左上角重新登入 Leetify。"
                            : "目前查無公開對局紀錄，請確認帳號有近期對局或在下方登入 Leetify。");
                    PostToDash(new Dictionary<string, object> { { "type", "error" }, { "text", errTxt } });
                    SetStatus(errTxt);
                    return;
                }

                string newTopId = GetMatchId(matches[0] as Dictionary<string, object>);
                bool isBrandNewMatch = !string.IsNullOrEmpty(lastNotifiedTopMatchId) &&
                                       !string.IsNullOrEmpty(newTopId) &&
                                       !string.Equals(newTopId, lastNotifiedTopMatchId, StringComparison.OrdinalIgnoreCase);
                lastSyncWasBrandNewMatch = isBrandNewMatch;
                if (!string.IsNullOrEmpty(newTopId)) { lastNotifiedTopMatchId = newTopId; lastTopFingerprint = newTopId; }

                currentMatches = matches;
                currentMatchIndex = 0;

                Dictionary<string, object> myProf = await FetchProfilePacedAsync(currentSteam64, false);
                string profName = GetStr(myProf, "name");
                if (!string.IsNullOrEmpty(profName))
                {
                    currentUserName = profName;
                    SaveSession();
                    UpdateLoginButtonText();
                }

                await LoadAndDisplayMatchAsync(currentMatches, 0, false);
                initialFullSyncDone = true;
                lastSyncCompletedUtc = DateTime.UtcNow;
                lastSyncSuccessUtc = lastSyncCompletedUtc.ToString("o");

                if (gsiAwaitingFinishedMatch && MatchesGsiFinishedMatch(
                    currentMatches[0] as Dictionary<string, object>,
                    gsiPendingBaselineTopId, gsiPendingMatchMap,
                    gsiPendingCtScore, gsiPendingTScore, gsiPendingFinishedUtc))
                {
                    gsiAwaitingFinishedMatch = false;
                    gsiAutoRefreshStoppedForMatch = true;
                    string shortMap = (gsiPendingMatchMap ?? "").Replace("de_", "").ToUpperInvariant();
                    gsiSyncedMatchLabel = shortMap + " " + gsiPendingCtScore.ToString() + ":" + gsiPendingTScore.ToString();
                    try { if (gsiPostMatchCts != null) gsiPostMatchCts.Cancel(); } catch { }
                    SetStatus("✅ 已同步到上一局紀錄（" + gsiSyncedMatchLabel + "），已停止自動刷新以防限流");
                }

                if (isBrandNewMatch && matchNotifyEnabled && currentMatches.Count > 0)
                {
                    NotifyNewMatch(currentMatches[0] as Dictionary<string, object>);
                }
            }
            catch (Exception ex)
            {
                PostToDash(new Dictionary<string, object> { { "type", "error" }, { "text", "同步失敗：" + ex.Message } });
                SetStatus("同步失敗：" + ex.Message);
            }
            finally
            {
                isSyncing = false;
                PushSyncStateToDash();
            }
        }

        private async Task LoadAndDisplayMatchAsync(List<object> list, int idx, bool forceMatchReload)
        {
            if (list == null || list.Count == 0) return;
            if (idx < 0 || idx >= list.Count) idx = 0;
            activeScraperIsInspector = false;

            Dictionary<string, object> m = list[idx] as Dictionary<string, object>;
            if (m == null) return;

            string mid = GetMatchId(m);
            currentMatchId = mid;
            if (autoSweepCts != null) { try { autoSweepCts.Cancel(); } catch { } }

            bool hasFullStats = IsFullMatchRoster(m);
            bool isUuid = IsValidUuid(mid);

            if (isUuid && (!hasFullStats || forceMatchReload))
            {
                Dictionary<string, object> details = await FetchMatchDetailsAsync(mid, forceMatchReload);
                if (details != null)
                {
                    list[idx] = details;
                    m = details;
                }
            }

            if (isUuid && leetifyReady && webLeetify.CoreWebView2 != null && !isLoggingInMode && !isAppIdle &&
                (!string.Equals(mid, lastNavigatedMatchId, StringComparison.OrdinalIgnoreCase) || forceMatchReload))
            {
                lastNavigatedMatchId = mid;
                string targetUrl = LEETIFY_MATCH_BASE + mid + "/overview";
                webLeetify.CoreWebView2.Navigate(targetUrl);
                StartMatchTableDomScraper();
            }

            RebuildNameToSidMap(m);
            matchOfficialAU = new Dictionary<string, Dictionary<string, object>>();

            PushDataToDash();
            SaveDiskCaches();
            List<string> rosterSids = new List<string>();
            object[] stArrAv = GetMatchStatsArray(m);
            if (stArrAv != null)
            {
                foreach (object item in stArrAv)
                {
                    Dictionary<string, object> p = item as Dictionary<string, object>;
                    if (p == null) continue;
                    string psid = GetStr(p, "steam64_id");
                    if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                    if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam_id");
                    if (!string.IsNullOrEmpty(psid)) rosterSids.Add(psid);
                }
            }
            if (!string.IsNullOrEmpty(currentSteam64)) rosterSids.Add(currentSteam64);
            HydrateMissingAvatarsAsync(rosterSids);
            SetStatus("✅ 對局已同步（零 Profile API 爆量；將自動從下方頁面 .inner 卡片與表格擷取 A/U）");
            if (string.IsNullOrEmpty(viewingFriendSid) && !string.IsNullOrEmpty(currentSteam64))
            {
                bool scrapeDue = !initialMatchListScraped || lastSyncWasBrandNewMatch ||
                                 (lastSyncWasManual && (DateTime.UtcNow - lastMatchListScrapeUtc).TotalSeconds >= 120);
                if (scrapeDue)
                {
                    initialMatchListScraped = true;
                    lastMatchListScrapeUtc = DateTime.UtcNow;
                    Task ignoredListTask = ScrapeMatchListAUAsync();
                }
            }
        }

        private void RecordCurrentPlayerMatchHistoryAU(Dictionary<string, object> parsed)
        {
            if (activeScraperIsInspector || parsed == null || !string.IsNullOrEmpty(viewingFriendSid) || string.IsNullOrEmpty(currentMatchId) || string.IsNullOrEmpty(currentSteam64)) return;
            Dictionary<string, object> mine = null;
            if (parsed.ContainsKey(currentSteam64)) mine = parsed[currentSteam64] as Dictionary<string, object>;
            if (mine == null && !string.IsNullOrEmpty(currentUserName))
            {
                string nk = "name:" + currentUserName.Trim().ToLowerInvariant();
                if (parsed.ContainsKey(nk)) mine = parsed[nk] as Dictionary<string, object>;
            }
            if (mine != null)
            {
                lock (cacheLock)
                {
                    matchHistoryAU[currentMatchId] = mine;
                }
                SaveDiskCaches();
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "matchHistoryAUUpdated" },
                    { "matchHistoryAU", new Dictionary<string, object> { { currentMatchId, mine } } }
                });
            }
        }

        private async Task ScrapeMatchListAUAsync()
        {
            if (isScrapingMatchListAU || !scraperReady || webScraper.CoreWebView2 == null) return;
            int rem;
            if (IsRateLimited(out rem)) return;
            isScrapingMatchListAU = true;
            try
            {
                webScraper.CoreWebView2.Navigate(LEETIFY_MATCHES_URL);
                string js = @"
(function(){
  try {
    var out = {};
    var uuids = [];
    var seenU = {};
    function addUuid(u) { if (u && !seenU[u]) { seenU[u] = 1; uuids.push(u); } }
    var allLinks = document.querySelectorAll('a[href*=""/match-details/""]');
    for (var li = 0; li < allLinks.length; li++) {
      var hm = (allLinks[li].href || '').match(/match-details\/([0-9a-f\-]{30,})/i);
      if (hm) addUuid(hm[1]);
    }
    function hTxt(el) { return (el ? (el.innerText || el.textContent || '') : '').trim().toLowerCase(); }
    function pNum(el) { if (!el) return null; var m = (el.innerText || el.textContent || '').trim().match(/\d+(?:\.\d+)?/); return m ? parseFloat(m[0]) : null; }
    var tables = document.querySelectorAll('table');
    for (var t = 0; t < tables.length; t++) {
      var ths = tables[t].querySelectorAll('thead th, tr:first-child th');
      var trs = tables[t].querySelectorAll('tbody tr');
      if (!trs.length) continue;
      var iDate=-1, iMap=-1, iRat=-1, iK=-1, iD=-1, iAim=-1, iUtil=-1;
      for (var hi = 0; hi < ths.length; hi++) {
        var h = hTxt(ths[hi]);
        if (iDate < 0 && (h.indexOf('date') >= 0 || h.indexOf('time') >= 0)) iDate = hi;
        if (iMap < 0 && h.indexOf('map') >= 0) iMap = hi;
        if (iRat < 0 && h.indexOf('rating') >= 0) iRat = hi;
        if (iK < 0 && (h === 'k' || h === 'kills')) iK = hi;
        if (iD < 0 && (h === 'd' || h === 'deaths')) iD = hi;
        if (iAim < 0 && h === 'aim') iAim = hi;
        if (iUtil < 0 && (h === 'utility' || h === 'util')) iUtil = hi;
      }
      if (iAim < 0 && iUtil < 0) continue;
      for (var ri = 0; ri < trs.length; ri++) {
        var row = trs[ri];
        var tds = row.querySelectorAll('td');
        if (!tds.length) continue;
        var aimV = iAim >= 0 && tds.length > iAim ? pNum(tds[iAim]) : null;
        var utilV = iUtil >= 0 && tds.length > iUtil ? pNum(tds[iUtil]) : null;
        if (aimV === null && utilV === null) continue;
        var rec = {};
        if (aimV !== null) rec.aim = Math.round(aimV);
        if (utilV !== null) rec.utility = Math.round(utilV);
        var a = row.querySelector('a[href*=""/match-details/""]') || (row.closest ? row.closest('a[href*=""/match-details/""]') : null);
        if (a && a.href) {
          var mm = a.href.match(/match-details\/([0-9a-f\-]{30,})/i);
          if (mm) { out[mm[1]] = rec; addUuid(mm[1]); }
        }
        var mapStr = (iMap >= 0 && tds.length > iMap ? (tds[iMap].innerText || '') : '').replace(/^de_/i,'').replace(/\s+/g,'').toUpperCase();
        var kV = iK >= 0 && tds.length > iK ? pNum(tds[iK]) : null;
        var dV = iD >= 0 && tds.length > iD ? pNum(tds[iD]) : null;
        var ratTxt = iRat >= 0 && tds.length > iRat ? (tds[iRat].innerText || '').trim() : '';
        var rm = ratTxt.match(/([+-]?\d+(?:\.\d+)?)/);
        if (mapStr && kV !== null && dV !== null && rm) {
          var rNum = parseFloat(rm[1]);
          if (!isNaN(rNum)) out[mapStr + '|' + Math.round(kV) + '|' + Math.round(dV) + '|' + rNum.toFixed(2)] = rec;
        }
        var dtTxt = iDate >= 0 && tds.length > iDate ? (tds[iDate].innerText || '') : (row.innerText || '');
        var dm = dtTxt.match(/(20\d\d)[\-\/](\d{1,2})[\-\/](\d{1,2})/) || dtTxt.match(/(\d{1,2})[\-\/](\d{1,2})[\-\/](20\d\d)/);
        if (mapStr && kV !== null && dV !== null && dm) {
          var yy = dm[1].length === 4 ? dm[1] : dm[3];
          var mo = ('0' + (dm[1].length === 4 ? dm[2] : dm[1])).slice(-2);
          var da = ('0' + (dm[1].length === 4 ? dm[3] : dm[2])).slice(-2);
          out[yy + '-' + mo + '-' + da + '|' + mapStr + '|' + Math.round(kV) + '|' + Math.round(dV)] = rec;
          out[mo + '/' + da + '|' + mapStr + '|' + Math.round(kV) + '|' + Math.round(dV)] = rec;
        }
      }
    }
    if (uuids.length) out['__uuids'] = uuids;
    return JSON.stringify(out);
  } catch(e) { return '{}'; }
})();";
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    await Task.Delay(900);
                    if (IsRateLimited(out rem)) return;
                    string raw = await webScraper.CoreWebView2.ExecuteScriptAsync(js);
                    string unescaped = UnescapeWebViewString(raw);
                    if (string.IsNullOrEmpty(unescaped) || unescaped == "{}") continue;
                    Dictionary<string, object> parsed = jss.DeserializeObject(unescaped) as Dictionary<string, object>;
                    if (parsed != null && parsed.Count > 0)
                    {
                        List<string> discoveredUuids = new List<string>();
                        if (parsed.ContainsKey("__uuids"))
                        {
                            object[] uArr = parsed["__uuids"] as object[];
                            if (uArr != null)
                            {
                                foreach (object uo in uArr)
                                {
                                    string us = uo != null ? uo.ToString().Trim() : "";
                                    if (IsValidUuid(us) && !discoveredUuids.Contains(us))
                                        discoveredUuids.Add(us);
                                }
                            }
                            parsed.Remove("__uuids");
                        }

                        Dictionary<string, object> copy = new Dictionary<string, object>();
                        lock (cacheLock)
                        {
                            foreach (var kv in parsed)
                            {
                                if (IsValidUuid(kv.Key) && !discoveredUuids.Contains(kv.Key))
                                    discoveredUuids.Add(kv.Key);
                                Dictionary<string, object> rec = kv.Value as Dictionary<string, object>;
                                if (rec != null) matchHistoryAU[kv.Key] = rec;
                            }
                            foreach (var kv in matchHistoryAU) copy[kv.Key] = kv.Value;
                        }
                        SaveDiskCaches();
                        if (parsed.Count > 0)
                        {
                            PostToDash(new Dictionary<string, object>
                            {
                                { "type", "matchHistoryAUUpdated" },
                                { "matchHistoryAU", copy }
                            });
                        }

                        // Expand zero-key match history from /app/matches/list UUIDs (up to 100 total matches, progressive UI push)
                        if (string.IsNullOrEmpty(viewingFriendSid) && !string.IsNullOrEmpty(currentSteam64) && discoveredUuids.Count > 0)
                        {
                            HashSet<string> existingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            if (currentMatches != null)
                            {
                                foreach (object em in currentMatches)
                                {
                                    string eid = GetMatchId(em as Dictionary<string, object>);
                                    if (!string.IsNullOrEmpty(eid)) existingIds.Add(eid);
                                }
                            }
                            List<string> toHydrate = new List<string>();
                            foreach (string uid in discoveredUuids)
                            {
                                if (existingIds.Count + toHydrate.Count >= 100) break;
                                if (!existingIds.Contains(uid)) toHydrate.Add(uid);
                            }
                            if (toHydrate.Count > 0)
                            {
                                var _bgHydrate = Task.Run(async delegate
                                {
                                    try
                                    {
                                        List<Dictionary<string, object>> pendingBatch = new List<Dictionary<string, object>>();
                                        bool isFirstBatch = true;
                                        Action<List<Dictionary<string, object>>> flushBatch = delegate(List<Dictionary<string, object>> batch)
                                        {
                                            if (batch == null || batch.Count == 0 || this.IsDisposed) return;
                                            try
                                            {
                                                this.BeginInvoke(new Action(delegate
                                                {
                                                    if (this.IsDisposed || !string.IsNullOrEmpty(viewingFriendSid)) return;
                                                    if (currentMatches == null) currentMatches = new List<object>();
                                                    HashSet<string> curIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                                    foreach (object cm in currentMatches)
                                                    {
                                                        string cid = GetMatchId(cm as Dictionary<string, object>);
                                                        if (!string.IsNullOrEmpty(cid)) curIds.Add(cid);
                                                    }
                                                    bool changed = false;
                                                    foreach (Dictionary<string, object> item in batch)
                                                    {
                                                        string iid = GetMatchId(item);
                                                        if (!string.IsNullOrEmpty(iid) && curIds.Add(iid))
                                                        {
                                                            currentMatches.Add(item);
                                                            changed = true;
                                                        }
                                                    }
                                                    if (changed)
                                                    {
                                                        currentMatches = currentMatches
                                                            .OrderByDescending(x => ParseMatchSortTime(x as Dictionary<string, object>))
                                                            .Take(100)
                                                            .ToList();
                                                        SaveDiskCaches();
                                                        PushDataToDash();
                                                    }
                                                }));
                                            }
                                            catch (Exception invEx) { LogError("ScrapeMatchListAUAsync.Flush", invEx); }
                                        };

                                        foreach (string uid in toHydrate)
                                        {
                                            int hRem;
                                            if (IsRateLimited(out hRem)) break;
                                            if (!string.IsNullOrEmpty(viewingFriendSid) || this.IsDisposed) break;
                                            Dictionary<string, object> details = await FetchMatchDetailsAsync(uid, false);
                                            if (details != null)
                                            {
                                                pendingBatch.Add(details);
                                                if ((isFirstBatch && pendingBatch.Count >= 3) || pendingBatch.Count >= 5)
                                                {
                                                    flushBatch(new List<Dictionary<string, object>>(pendingBatch));
                                                    pendingBatch.Clear();
                                                    isFirstBatch = false;
                                                }
                                            }
                                        }
                                        if (pendingBatch.Count > 0 && string.IsNullOrEmpty(viewingFriendSid) && !this.IsDisposed)
                                        {
                                            flushBatch(pendingBatch);
                                        }
                                    }
                                    catch (Exception hyEx) { LogError("ScrapeMatchListAUAsync.Hydrate", hyEx); }
                                });
                            }
                        }
                        break;
                    }
                }
            }
            catch (Exception ex) { LogError("ScrapeMatchListAUAsync", ex); }
            finally { isScrapingMatchListAU = false; }
        }

        private static DateTime ParseMatchSortTime(Dictionary<string, object> m)
        {
            if (m == null) return DateTime.MinValue;
            string s = GetStr(m, "finished_at");
            if (string.IsNullOrEmpty(s)) s = GetStr(m, "finishedAt");
            if (string.IsNullOrEmpty(s)) s = GetStr(m, "created_at");
            DateTime dt;
            if (!string.IsNullOrEmpty(s) && DateTime.TryParse(s, out dt)) return dt.ToUniversalTime();
            return DateTime.MinValue;
        }

        private void RebuildNameToSidMap(Dictionary<string, object> m)
        {
            currentMatchNameToSid.Clear();
            if (m == null) return;
            object[] stats = GetArray(m, "stats") ?? GetArray(m, "playerStats") ?? GetArray(m, "players");
            if (stats == null) return;
            foreach (object item in stats)
            {
                Dictionary<string, object> p = item as Dictionary<string, object>;
                if (p == null) continue;
                string sid = GetStr(p, "steam64_id");
                if (string.IsNullOrEmpty(sid)) sid = GetStr(p, "steam64Id");
                string nm = GetStr(p, "name");
                if (string.IsNullOrEmpty(nm)) nm = GetStr(p, "username");
                if (!string.IsNullOrEmpty(sid) && !string.IsNullOrEmpty(nm))
                    currentMatchNameToSid[nm.Trim().ToLowerInvariant()] = sid;
            }
        }

        private async Task<List<object>> ResolveMatchIdsAsync(object[] gameIds, int maxCount)
        {
            List<object> resolved = new List<object>();
            if (gameIds == null || gameIds.Length == 0) return resolved;

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < gameIds.Length && resolved.Count < maxCount; i++)
            {
                string gid = gameIds[i] != null ? gameIds[i].ToString().Trim() : "";
                if (!IsValidUuid(gid) || !seen.Add(gid)) continue;

                Dictionary<string, object> cachedMatch = null;
                lock (cacheLock)
                {
                    if (matchCache.ContainsKey(gid)) cachedMatch = matchCache[gid];
                }
                if (cachedMatch != null)
                {
                    resolved.Add(cachedMatch);
                    continue;
                }

                Dictionary<string, object> fetched = await FetchMatchDetailsAsync(gid, false);
                if (fetched != null)
                {
                    resolved.Add(fetched);
                }
            }
            return resolved;
        }

        private List<object> FilterUsableMatches(object[] arr)
        {
            List<object> usable = new List<object>();
            if (arr == null || arr.Length == 0) return usable;
            for (int i = 0; i < arr.Length; i++)
            {
                Dictionary<string, object> m = arr[i] as Dictionary<string, object>;
                if (m == null) continue;
                if (IsFullMatchRoster(m) || IsValidUuid(GetMatchId(m)))
                {
                    usable.Add(m);
                }
            }
            return usable;
        }

        private async Task<List<object>> FetchPlayerMatchesAsync(string sid)
        {
            PlayerMatchesResult res = await FetchPlayerMatchesExAsync(sid, true);
            return res != null ? res.Matches : new List<object>();
        }

        private async Task<PlayerMatchesResult> FetchPlayerMatchesExAsync(string sid, bool allowLocalSharedFallback)
        {
            PlayerMatchesResult result = new PlayerMatchesResult();
            if (string.IsNullOrEmpty(sid)) return result;

            // 1. Public API (/v3/profile/matches)
            string body = await HttpGetPublicPacedAsync(PUBLIC_API + "/v3/profile/matches?steam64_id=" + Uri.EscapeDataString(sid));
            if (!string.IsNullOrEmpty(body))
            {
                try
                {
                    object parsed = jss.DeserializeObject(body);
                    object[] arr = parsed as object[];
                    if (arr != null && arr.Length > 0)
                    {
                        result.Matches = arr.ToList();
                        result.SharedLocalOnly = false;
                        return result;
                    }
                    Dictionary<string, object> dict = parsed as Dictionary<string, object>;
                    if (dict != null)
                    {
                        object[] mArr = GetArray(dict, "matches") ?? GetArray(dict, "games");
                        if (mArr != null && mArr.Length > 0)
                        {
                            result.Matches = mArr.ToList();
                            result.SharedLocalOnly = false;
                            return result;
                        }
                    }
                }
                catch { }
            }

            // 2. Zero-key Leetify web mini-profiles + /api/games/{uuid} (works with NO API key and NO login!)
            string miniMatchBody = await HttpGetLeetifyWebPacedAsync("https://api.cs-prod.leetify.com/api/mini-profiles/" + Uri.EscapeDataString(sid));
            if (!string.IsNullOrEmpty(miniMatchBody))
            {
                try
                {
                    Dictionary<string, object> miniProf = NormalizeMiniProfilePayload(miniMatchBody);
                    if (miniProf != null)
                    {
                        MergeIntoProfileCache(sid, miniProf, false);
                        object[] rmArr = GetArray(miniProf, "recentMatches") ?? GetArray(miniProf, "recent_matches");
                        if (rmArr != null && rmArr.Length > 0)
                        {
                            List<object> miniUuids = new List<object>();
                            for (int i = 0; i < rmArr.Length; i++)
                            {
                                Dictionary<string, object> rObj = rmArr[i] as Dictionary<string, object>;
                                if (rObj == null) continue;
                                string rMid = GetStr(rObj, "id");
                                if (IsValidUuid(rMid) && !miniUuids.Contains(rMid))
                                    miniUuids.Add(rMid);
                            }
                            if (miniUuids.Count > 0)
                            {
                                List<object> resolvedMini = await ResolveMatchIdsAsync(miniUuids.ToArray(), initialFullSyncDone ? 5 : 10);
                                HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                foreach (object em in resolvedMini)
                                {
                                    string eid = GetMatchId(em as Dictionary<string, object>);
                                    if (!string.IsNullOrEmpty(eid)) seenIds.Add(eid);
                                }

                                if (string.Equals(sid, currentSteam64, StringComparison.OrdinalIgnoreCase))
                                {
                                    List<string> uncachedAu = new List<string>();
                                    lock (cacheLock)
                                    {
                                        foreach (string k in matchHistoryAU.Keys)
                                        {
                                            if (resolvedMini.Count >= 100) break;
                                            if (!IsValidUuid(k) || seenIds.Contains(k)) continue;
                                            if (matchCache.ContainsKey(k) && matchCache[k] != null)
                                            {
                                                resolvedMini.Add(matchCache[k]);
                                                seenIds.Add(k);
                                            }
                                            else
                                            {
                                                uncachedAu.Add(k);
                                            }
                                        }
                                    }
                                    if (resolvedMini.Count < 10 && uncachedAu.Count > 0)
                                    {
                                        int syncLimit = Math.Min(5, uncachedAu.Count);
                                        for (int ui = 0; ui < syncLimit && resolvedMini.Count < 10; ui++)
                                        {
                                            int sRem;
                                            if (IsRateLimited(out sRem)) break;
                                            Dictionary<string, object> fetched = await FetchMatchDetailsAsync(uncachedAu[ui], false);
                                            if (fetched != null)
                                            {
                                                string fid = GetMatchId(fetched);
                                                if (!string.IsNullOrEmpty(fid) && seenIds.Add(fid))
                                                    resolvedMini.Add(fetched);
                                            }
                                        }
                                    }
                                }

                                if (allowLocalSharedFallback)
                                {
                                    List<object> cachedExtras = FindLocalSharedMatchesForPlayer(sid);
                                    foreach (object cm in cachedExtras)
                                    {
                                        if (resolvedMini.Count >= 100) break;
                                        string cid = GetMatchId(cm as Dictionary<string, object>);
                                        if (!string.IsNullOrEmpty(cid) && seenIds.Add(cid))
                                            resolvedMini.Add(cm);
                                    }
                                }
                                if (resolvedMini.Count > 0)
                                {
                                    resolvedMini = resolvedMini
                                        .OrderByDescending(x => ParseMatchSortTime(x as Dictionary<string, object>))
                                        .Take(100)
                                        .ToList();
                                    lastPublicApiUnauthorized = false;
                                    result.Matches = resolvedMini;
                                    result.SharedLocalOnly = false;
                                    return result;
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            // 3. Cached profile (hydrate stubs from matchCache + merge local full matches, never return raw stubs when full matches exist)
            Dictionary<string, object> prof = GetCachedProfile(sid);
            if (prof != null)
            {
                object[] rm = GetArray(prof, "recent_matches") ?? GetArray(prof, "games");
                List<object> usableCached = FilterUsableMatches(rm);
                List<object> merged = new List<object>();
                Dictionary<string, int> mergedIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                Action<Dictionary<string, object>> addMerged = delegate(Dictionary<string, object> cand)
                {
                    if (cand == null) return;
                    string cid = GetMatchId(cand);
                    if (!string.IsNullOrEmpty(cid) && mergedIdx.ContainsKey(cid))
                    {
                        int idx = mergedIdx[cid];
                        Dictionary<string, object> oldM = merged[idx] as Dictionary<string, object>;
                        if (IsFullMatchRoster(cand) && !IsFullMatchRoster(oldM))
                            merged[idx] = cand;
                        return;
                    }
                    if (!string.IsNullOrEmpty(cid)) mergedIdx[cid] = merged.Count;
                    merged.Add(cand);
                };

                for (int i = 0; i < usableCached.Count; i++)
                {
                    Dictionary<string, object> entry = usableCached[i] as Dictionary<string, object>;
                    if (entry == null) continue;
                    string eid = GetMatchId(entry);
                    Dictionary<string, object> fullFromCache = null;
                    if (!string.IsNullOrEmpty(eid))
                    {
                        lock (cacheLock)
                        {
                            if (matchCache.ContainsKey(eid) && IsFullMatchRoster(matchCache[eid]))
                                fullFromCache = matchCache[eid];
                        }
                    }
                    addMerged(fullFromCache != null ? fullFromCache : entry);
                }

                if (allowLocalSharedFallback)
                {
                    List<object> localFull = FindLocalSharedMatchesForPlayer(sid);
                    for (int i = 0; i < localFull.Count; i++)
                    {
                        addMerged(localFull[i] as Dictionary<string, object>);
                    }
                }

                List<object> fullOnly = merged.Where(x => IsFullMatchRoster(x as Dictionary<string, object>)).ToList();
                if (fullOnly.Count > 0)
                {
                    fullOnly = fullOnly
                        .OrderByDescending(x => ParseMatchSortTime(x as Dictionary<string, object>))
                        .Take(100)
                        .ToList();
                    result.Matches = fullOnly;
                    result.SharedLocalOnly = false;
                    return result;
                }

                if (merged.Count > 0)
                {
                    result.Matches = merged
                        .OrderByDescending(x => ParseMatchSortTime(x as Dictionary<string, object>))
                        .Take(100)
                        .ToList();
                    result.SharedLocalOnly = false;
                    return result;
                }

                object[] cachedGids = GetArray(prof, "gameIds");
                if (cachedGids != null && cachedGids.Length > 0)
                {
                    List<object> resolvedCached = await ResolveMatchIdsAsync(cachedGids, 8);
                    if (resolvedCached.Count > 0)
                    {
                        result.Matches = resolvedCached;
                        result.SharedLocalOnly = false;
                        return result;
                    }
                }
            }

            // 4. Local shared matches fallback (currentMatches + matchCache)
            if (allowLocalSharedFallback)
            {
                List<object> shared = FindLocalSharedMatchesForPlayer(sid);
                if (shared.Count > 0)
                {
                    result.Matches = shared;
                    result.SharedLocalOnly = true;
                    return result;
                }
            }

            return result;
        }

        private async Task<Dictionary<string, object>> FetchMatchDetailsAsync(string mid, bool force)
        {
            if (!force)
            {
                lock (cacheLock)
                {
                    if (matchCache.ContainsKey(mid) && IsFullMatchRoster(matchCache[mid]))
                        return matchCache[mid];
                }
            }

            string body = "";
            bool tryPublic = !string.IsNullOrEmpty(currentApiKey) || !lastPublicApiUnauthorized;
            if (tryPublic)
                body = await HttpGetPublicPacedAsync(PUBLIC_API + "/v2/matches/" + Uri.EscapeDataString(mid));
            bool fromInternalGame = false;
            if (string.IsNullOrEmpty(body) && IsValidUuid(mid))
            {
                body = await HttpGetLeetifyWebPacedAsync("https://api.cs-prod.leetify.com/api/games/" + Uri.EscapeDataString(mid));
                fromInternalGame = !string.IsNullOrEmpty(body);
            }
            if (!string.IsNullOrEmpty(body))
            {
                try
                {
                    Dictionary<string, object> obj = jss.DeserializeObject(body) as Dictionary<string, object>;
                    if (obj != null)
                    {
                        if (fromInternalGame) obj = NormalizeInternalGamePayload(obj);
                        lock (cacheLock)
                        {
                            if (!matchCache.ContainsKey(mid) || IsFullMatchRoster(obj) || !IsFullMatchRoster(matchCache[mid]))
                                matchCache[mid] = obj;
                        }
                        return obj;
                    }
                }
                catch { }
            }
            return null;
        }

        private void TryIngestOfficialMatchJson(string body)
        {
            try
            {
                Dictionary<string, object> obj = jss.DeserializeObject(body) as Dictionary<string, object>;
                if (obj == null) return;
                object[] ps = GetArray(obj, "playerStats") ?? GetArray(obj, "stats") ?? GetArray(obj, "players");
                if (ps == null || ps.Length == 0) return;

                Dictionary<string, object> found = new Dictionary<string, object>();
                foreach (object item in ps)
                {
                    Dictionary<string, object> p = item as Dictionary<string, object>;
                    if (p == null) continue;
                    string sid = GetStr(p, "steam64Id");
                    if (string.IsNullOrEmpty(sid)) sid = GetStr(p, "steam64_id");
                    string nm = GetStr(p, "name");
                    if (string.IsNullOrEmpty(nm)) nm = GetStr(p, "username");

                    Dictionary<string, object> r = (p.ContainsKey("ratings") ? p["ratings"] as Dictionary<string, object> : null) ??
                                                   (p.ContainsKey("rating") ? p["rating"] as Dictionary<string, object> : null);
                    double aim = GetDouble(r, "aim", GetDouble(p, "aim", GetDouble(p, "aimRating", GetDouble(p, "aim_rating", 0))));
                    double util = GetDouble(r, "utility", GetDouble(p, "utility", GetDouble(p, "utilityRating", GetDouble(p, "utility_rating", 0))));
                    if (aim > 0 || util > 0)
                    {
                        Dictionary<string, object> au = new Dictionary<string, object> { { "aim", aim }, { "utility", util } };
                        Dictionary<string, Dictionary<string, object>> targetAU = activeScraperIsInspector ? inspectorMatchAU : matchOfficialAU;
                        if (!string.IsNullOrEmpty(sid)) { targetAU[sid] = au; found[sid] = au; }
                        if (!string.IsNullOrEmpty(nm)) { string nk = "name:" + nm.Trim().ToLowerInvariant(); targetAU[nk] = au; found[nk] = au; }
                    }
                }

                if (found.Count > 0)
                {
                    PostToDash(new Dictionary<string, object>
                    {
                        { "type", "matchAUUpdated" },
                        { "forInspector", activeScraperIsInspector },
                        { "matchAU", found }
                    });
                }
            }
            catch { }
        }

        private List<string> ExtractMatchPlayerSteam64s(Dictionary<string, object> m)
        {
            HashSet<string> set = new HashSet<string>();
            if (m == null) return set.ToList();
            object[] stats = GetArray(m, "stats") ?? GetArray(m, "playerStats") ?? GetArray(m, "players");
            if (stats != null)
            {
                foreach (object item in stats)
                {
                    Dictionary<string, object> p = item as Dictionary<string, object>;
                    if (p == null) continue;
                    string sid = GetStr(p, "steam64_id");
                    if (string.IsNullOrEmpty(sid)) sid = GetStr(p, "steam64Id");
                    if (!string.IsNullOrEmpty(sid)) set.Add(sid);
                }
            }
            if (!string.IsNullOrEmpty(currentSteam64)) set.Add(currentSteam64);
            return set.ToList();
        }

        private void NotifyNewMatch(Dictionary<string, object> m)
        {
            if (m == null) return;
            try
            {
                string map = GetStr(m, "map_name");
                if (string.IsNullOrEmpty(map)) map = GetStr(m, "mapName");
                map = Regex.Replace(map, "^de_|^cs_", "", RegexOptions.IgnoreCase).ToUpperInvariant();
                if (string.IsNullOrEmpty(map)) map = "CS2";

                object[] stats = GetMatchStatsArray(m);
                int myTeam = -1;
                int kills = 0, deaths = 0, assists = 0;
                double rating = 0;
                if (stats != null)
                {
                    for (int i = 0; i < stats.Length; i++)
                    {
                        Dictionary<string, object> p = stats[i] as Dictionary<string, object>;
                        if (p == null) continue;
                        string psid = GetStr(p, "steam64_id");
                        if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                        if (string.Equals(psid, currentSteam64, StringComparison.OrdinalIgnoreCase))
                        {
                            myTeam = GetInt(p, "initial_team_number", GetInt(p, "team_number", -1));
                            kills = GetInt(p, "total_kills", GetInt(p, "kills", 0));
                            deaths = GetInt(p, "total_deaths", GetInt(p, "deaths", 0));
                            assists = GetInt(p, "total_assists", GetInt(p, "assists", 0));
                            rating = GetDouble(p, "leetify_rating", GetDouble(p, "leetifyRating", 0));
                            if (rating != 0 && Math.Abs(rating) <= 1.2) rating *= 100.0;
                            break;
                        }
                    }
                }

                int mySc = 0, enSc = 0;
                object[] ts = GetArray(m, "team_scores") ?? GetArray(m, "teamScores");
                if (ts != null)
                {
                    for (int i = 0; i < ts.Length; i++)
                    {
                        Dictionary<string, object> t = ts[i] as Dictionary<string, object>;
                        if (t == null) continue;
                        int tn = GetInt(t, "team_number", GetInt(t, "teamNumber", -1));
                        int sc = GetInt(t, "score", 0);
                        if (tn == myTeam) mySc = sc;
                        else if (tn >= 0) enSc = sc;
                    }
                }

                string res = mySc > enSc ? "WIN" : (mySc < enSc ? "LOSS" : "DRAW");
                string ratStr = (rating >= 0 ? "+" : "") + rating.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                bool en = currentLang == "en";
                string title = en ? ("New Match Synced · " + map) : ("新對局已同步 · " + map);
                string stopNote = gsiAutoRefreshStoppedForMatch ? (en ? " · Auto-refresh stopped" : " · 已停止自動刷新") : "";
                string body = map + " " + mySc.ToString() + ":" + enSc.ToString() + " " + res +
                              " · Rating " + ratStr + " · K/D/A " + kills.ToString() + "/" + deaths.ToString() + "/" + assists.ToString() + stopNote;

                ShowTrayBalloon(title, body);
                PostToDash(new Dictionary<string, object> { { "type", "newMatchToast" }, { "title", title }, { "text", body } });
            }
            catch { }
        }

        private Dictionary<string, object> BuildEncounterStatsMap()
        {
            Dictionary<string, object> result = new Dictionary<string, object>();
            string focusSid = string.IsNullOrEmpty(viewingFriendSid) ? currentSteam64 : viewingFriendSid;
            if (string.IsNullOrEmpty(focusSid)) return result;

            List<Dictionary<string, object>> cachedList = new List<Dictionary<string, object>>();
            lock (cacheLock)
            {
                foreach (Dictionary<string, object> cm in matchCache.Values)
                {
                    cachedList.Add(cm);
                }
            }

            Dictionary<string, int[]> counts = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> lastMaps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < cachedList.Count; i++)
            {
                Dictionary<string, object> m = cachedList[i];
                if (!IsFullMatchRoster(m)) continue;
                string mid = GetMatchId(m);
                if (!string.IsNullOrEmpty(currentMatchId) && string.Equals(mid, currentMatchId, StringComparison.OrdinalIgnoreCase)) continue;

                object[] stats = GetMatchStatsArray(m);
                if (stats == null) continue;

                int focusTeam = -1;
                for (int j = 0; j < stats.Length; j++)
                {
                    Dictionary<string, object> p = stats[j] as Dictionary<string, object>;
                    if (p == null) continue;
                    string psid = GetStr(p, "steam64_id");
                    if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                    if (string.Equals(psid, focusSid, StringComparison.OrdinalIgnoreCase))
                    {
                        focusTeam = GetInt(p, "initial_team_number", GetInt(p, "team_number", -1));
                        break;
                    }
                }
                if (focusTeam < 0) continue;

                int mySc = 0, enSc = 0;
                object[] ts = GetArray(m, "team_scores") ?? GetArray(m, "teamScores");
                if (ts != null)
                {
                    for (int k = 0; k < ts.Length; k++)
                    {
                        Dictionary<string, object> t = ts[k] as Dictionary<string, object>;
                        if (t == null) continue;
                        int tn = GetInt(t, "team_number", GetInt(t, "teamNumber", -1));
                        int sc = GetInt(t, "score", 0);
                        if (tn == focusTeam) mySc = sc;
                        else if (tn >= 0) enSc = sc;
                    }
                }
                bool focusWon = mySc > enSc;
                string mp = GetStr(m, "map_name");
                if (string.IsNullOrEmpty(mp)) mp = GetStr(m, "mapName");
                mp = Regex.Replace(mp, "^de_|^cs_", "", RegexOptions.IgnoreCase).ToUpperInvariant();

                for (int j = 0; j < stats.Length; j++)
                {
                    Dictionary<string, object> p = stats[j] as Dictionary<string, object>;
                    if (p == null) continue;
                    string psid = GetStr(p, "steam64_id");
                    if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                    if (string.IsNullOrEmpty(psid) || string.Equals(psid, focusSid, StringComparison.OrdinalIgnoreCase)) continue;
                    int pt = GetInt(p, "initial_team_number", GetInt(p, "team_number", -1));
                    if (pt < 0) continue;

                    if (!counts.ContainsKey(psid)) counts[psid] = new int[4]; // [allyM, allyW, enemyM, enemyW]
                    int[] arr = counts[psid];
                    if (pt == focusTeam)
                    {
                        arr[0]++;
                        if (focusWon) arr[1]++;
                    }
                    else
                    {
                        arr[2]++;
                        if (focusWon) arr[3]++;
                    }
                    if (!string.IsNullOrEmpty(mp)) lastMaps[psid] = mp;
                }
            }

            foreach (var kv in counts)
            {
                int[] arr = kv.Value;
                result[kv.Key] = new Dictionary<string, object>
                {
                    { "allyM", arr[0] },
                    { "allyW", arr[1] },
                    { "enemyM", arr[2] },
                    { "enemyW", arr[3] },
                    { "lastMap", lastMaps.ContainsKey(kv.Key) ? lastMaps[kv.Key] : "" }
                };
            }
            return result;
        }
    }
}
