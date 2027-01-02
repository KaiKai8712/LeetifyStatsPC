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


        private static string NormalizeAvatarUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            string u = url.Trim();
            if (u.StartsWith("//")) u = "https:" + u;
            else if (u.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) u = "https://" + u.Substring(7);
            u = u.Replace("steamcdn-a.akamaihd.net/steamcommunity/public/images/avatars/", "avatars.fastly.steamstatic.com/");
            return u;
        }

        private async Task LoadUserAvatarAsync(string url)
        {
            try
            {
                string norm = NormalizeAvatarUrl(url);
                if (string.IsNullOrEmpty(norm)) return;
                avatarLoadedUrl = norm;
                byte[] data = await http.GetByteArrayAsync(norm);
                if (data == null || data.Length < 64) return;
                MemoryStream ms = new MemoryStream(data);
                Image img = Image.FromStream(ms);
                this.BeginInvoke(new Action(delegate
                {
                    if (picAvatar != null)
                    {
                        picAvatar.Image = img;
                        picAvatar.Visible = true;
                    }
                }));
            }
            catch (Exception ex) { LogError("LoadUserAvatarAsync", ex); }
        }

        private async Task FetchSteamAvatarFallbackAsync(string sid)
        {
            if (string.IsNullOrEmpty(sid) || !Regex.IsMatch(sid, @"^7656119\d{10}$")) return;
            lock (steamAvatarAttempted)
            {
                if (steamAvatarAttempted.Contains(sid)) return;
                steamAvatarAttempted.Add(sid);
            }
            Dictionary<string, object> existing = GetCachedProfile(sid);
            if (existing != null)
            {
                string exAv = NormalizeAvatarUrl(GetStr(existing, "steamAvatarUrl"));
                if (string.IsNullOrEmpty(exAv)) exAv = NormalizeAvatarUrl(GetStr(existing, "avatar"));
                if (!string.IsNullOrEmpty(exAv)) return;
            }
            long nowEpoch = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            lock (cacheLock)
            {
                Dictionary<string, object> avEntry;
                if (avatarCache.TryGetValue(sid, out avEntry) && avEntry != null)
                {
                    string cachedAv = NormalizeAvatarUrl(GetStr(avEntry, "url"));
                    long cachedTs = GetLong(avEntry, "ts", 0);
                    if (!string.IsNullOrEmpty(cachedAv) && IsAvatarCacheEntryFresh(cachedTs, nowEpoch, AVATAR_TTL_SEC))
                    {
                        if (!profileCache.ContainsKey(sid) || profileCache[sid] == null) profileCache[sid] = new Dictionary<string, object>();
                        profileCache[sid]["steamAvatarUrl"] = cachedAv;
                        profileCache[sid]["avatar"] = cachedAv;
                        PostToDash(new Dictionary<string, object> { { "type", "profileUpdated" }, { "steam64", sid }, { "profile", profileCache[sid] } });
                        return;
                    }
                }
            }
            try
            {
                await AcquireRequestBudgetAsync("steam", "avatar:" + sid);
                string xml = await http.GetStringAsync("https://steamcommunity.com/profiles/" + Uri.EscapeDataString(sid) + "/?xml=1");
                if (string.IsNullOrEmpty(xml)) return;
                Match mAv = Regex.Match(xml, @"<avatarFull><!\[CDATA\[([^\]]+)\]\]></avatarFull>", RegexOptions.IgnoreCase);
                if (!mAv.Success) mAv = Regex.Match(xml, @"<avatarMedium><!\[CDATA\[([^\]]+)\]\]></avatarMedium>", RegexOptions.IgnoreCase);
                if (!mAv.Success) return;
                string av = NormalizeAvatarUrl(mAv.Groups[1].Value);
                if (string.IsNullOrEmpty(av)) return;

                string steamName = "";
                Match mNm = Regex.Match(xml, @"<steamID><!\[CDATA\[([^\]]+)\]\]></steamID>", RegexOptions.IgnoreCase);
                if (mNm.Success) steamName = mNm.Groups[1].Value.Trim();

                Dictionary<string, object> updated;
                lock (cacheLock)
                {
                    if (!profileCache.ContainsKey(sid) || profileCache[sid] == null)
                        profileCache[sid] = new Dictionary<string, object>();
                    updated = profileCache[sid];
                    updated["steamAvatarUrl"] = av;
                    updated["avatar"] = av;
                    if (string.IsNullOrEmpty(GetStr(updated, "name")) && !string.IsNullOrEmpty(steamName))
                        updated["name"] = steamName;
                    avatarCache[sid] = new Dictionary<string, object> { { "url", av }, { "ts", nowEpoch } };
                }
                SaveDiskCaches();
                if (string.Equals(sid, currentSteam64, StringComparison.OrdinalIgnoreCase))
                {
                    UpdateLoginButtonText();
                }
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "profileUpdated" },
                    { "steam64", sid },
                    { "profile", updated }
                });
            }
            catch (Exception ex) { LogError("FetchSteamAvatarFallbackAsync", ex); }
        }

        private void HydrateMissingAvatarsAsync(IEnumerable<string> sids)
        {
            if (sids == null) return;
            List<string> list = new List<string>();
            foreach (string raw in sids)
            {
                if (string.IsNullOrEmpty(raw) || !Regex.IsMatch(raw, @"^7656119\d{10}$")) continue;
                Dictionary<string, object> cp = GetCachedProfile(raw);
                string exAv = cp != null ? NormalizeAvatarUrl(GetStr(cp, "steamAvatarUrl")) : "";
                if (string.IsNullOrEmpty(exAv) && cp != null) exAv = NormalizeAvatarUrl(GetStr(cp, "avatar"));
                if (!string.IsNullOrEmpty(exAv)) continue;
                lock (steamAvatarAttempted)
                {
                    if (steamAvatarAttempted.Contains(raw)) continue;
                }
                if (!list.Contains(raw)) list.Add(raw);
            }
            if (list.Count == 0) return;
            var _bgAv = Task.Run(async delegate
            {
                foreach (string sid in list)
                {
                    await FetchSteamAvatarFallbackAsync(sid);
                    await Task.Delay(250);
                }
            });
        }

        private static bool ProfileHasRichWebStats(Dictionary<string, object> p)
        {
            if (p == null) return false;
            return p.ContainsKey("kdRatio") || p.ContainsKey("flashbangThrown") || p.ContainsKey("leetifyRatingCategories");
        }

        private async Task SyncFriendAsync(string friendSid, string friendName, bool force, bool silent)
        {
            string prevSid = viewingFriendSid;
            string prevName = viewingFriendName;
            if (!silent)
            {
                PostToDash(new Dictionary<string, object> { { "type", "loading" }, { "text", "正在讀取好友最近對局..." } });
            }
            try
            {
                PlayerMatchesResult res = await FetchPlayerMatchesExAsync(friendSid, true);
                if (res == null || res.Matches == null || res.Matches.Count == 0)
                {
                    if (!silent)
                    {
                        PostToDash(new Dictionary<string, object>
                        {
                            { "type", "error" },
                            { "text", "查無此玩家的公開對局紀錄（該玩家未註冊 Leetify 或設為私人，且本機無共同對局快取）。" },
                            { "revertFriend", true },
                            { "prevFriendSteam64", prevSid },
                            { "prevFriendName", prevName }
                        });
                    }
                    return;
                }

                string resolvedName = friendName;
                if (string.IsNullOrEmpty(resolvedName))
                {
                    Dictionary<string, object> cachedProf = GetCachedProfile(friendSid);
                    resolvedName = GetStr(cachedProf, "name");
                }
                if (string.IsNullOrEmpty(resolvedName))
                {
                    Dictionary<string, object> firstM = res.Matches[0] as Dictionary<string, object>;
                    object[] stArr = GetMatchStatsArray(firstM);
                    if (stArr != null)
                    {
                        foreach (object item in stArr)
                        {
                            Dictionary<string, object> p = item as Dictionary<string, object>;
                            if (p == null) continue;
                            string psid = GetStr(p, "steam64_id");
                            if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                            if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam_id");
                            if (string.Equals(psid, friendSid, StringComparison.OrdinalIgnoreCase))
                            {
                                resolvedName = GetStr(p, "name");
                                if (string.IsNullOrEmpty(resolvedName)) resolvedName = GetStr(p, "username");
                                break;
                            }
                        }
                    }
                }
                if (string.IsNullOrEmpty(resolvedName))
                {
                    Dictionary<string, object> fProf = await FetchProfilePacedAsync(friendSid, false);
                    resolvedName = GetStr(fProf, "name");
                }

                viewingFriendSid = friendSid;
                viewingFriendName = resolvedName ?? "";
                friendMatches = res.Matches;
                friendMatchesSharedOnly = res.SharedLocalOnly;
                currentMatchIndex = 0;
                await LoadAndDisplayMatchAsync(friendMatches, 0, false);
            }
            catch (Exception ex)
            {
                if (!silent)
                {
                    PostToDash(new Dictionary<string, object>
                    {
                        { "type", "error" },
                        { "text", "讀取好友對局失敗：" + ex.Message },
                        { "revertFriend", true },
                        { "prevFriendSteam64", prevSid },
                        { "prevFriendName", prevName }
                    });
                }
            }
        }

        private async Task InspectPlayerAsync(string sid, string name, bool force, bool silent)
        {
            if (string.IsNullOrEmpty(sid)) return;
            inspectorSid = sid;
            inspectorName = name ?? "";
            inspectorMatchIndex = 0;
            inspectorSharedOnly = false;
            inspectorMatchAU = new Dictionary<string, Dictionary<string, object>>();

            // Immediately push cached profile so the Inspector Profile tab renders instantaneously
            Dictionary<string, object> cachedProf = GetCachedProfile(sid);
            if (!force && cachedProf != null)
            {
                if (string.IsNullOrEmpty(inspectorName)) inspectorName = GetStr(cachedProf, "name");
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "overallProfileLoaded" },
                    { "steam64", sid },
                    { "profile", cachedProf }
                });
            }

            // Refresh profile in background if missing A/U or rich stats
            if (force || cachedProf == null || !ProfileHasAU(cachedProf) || !ProfileHasRichWebStats(cachedProf))
            {
                string targetSid = sid;
                bool forceFetch = force;
                var _bgProf = Task.Run(async delegate
                {
                    try
                    {
                        Dictionary<string, object> prof = await FetchProfilePacedAsync(targetSid, forceFetch);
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

            if (!silent)
            {
                PostToDash(new Dictionary<string, object> { { "type", "loading" }, { "text", "正在載入玩家子頁面資料..." } });
            }

            try
            {
                PlayerMatchesResult res = await FetchPlayerMatchesExAsync(sid, true);
                if (!string.Equals(inspectorSid, sid, StringComparison.OrdinalIgnoreCase)) return;

                List<object> matches = (res != null && res.Matches != null) ? res.Matches : new List<object>();
                bool sharedOnly = (res != null && res.SharedLocalOnly);

                string resolvedName = name;
                if (string.IsNullOrEmpty(resolvedName))
                {
                    Dictionary<string, object> cp = GetCachedProfile(sid);
                    resolvedName = GetStr(cp, "name");
                }
                if (string.IsNullOrEmpty(resolvedName) && matches.Count > 0)
                {
                    Dictionary<string, object> firstM = matches[0] as Dictionary<string, object>;
                    object[] stArr = GetMatchStatsArray(firstM);
                    if (stArr != null)
                    {
                        foreach (object item in stArr)
                        {
                            Dictionary<string, object> p = item as Dictionary<string, object>;
                            if (p == null) continue;
                            string psid = GetStr(p, "steam64_id");
                            if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                            if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam_id");
                            if (string.Equals(psid, sid, StringComparison.OrdinalIgnoreCase))
                            {
                                resolvedName = GetStr(p, "name");
                                if (string.IsNullOrEmpty(resolvedName)) resolvedName = GetStr(p, "username");
                                break;
                            }
                        }
                    }
                }
                if (string.IsNullOrEmpty(resolvedName))
                {
                    Dictionary<string, object> fProf = await FetchProfilePacedAsync(sid, false);
                    resolvedName = GetStr(fProf, "name");
                }

                if (!string.Equals(inspectorSid, sid, StringComparison.OrdinalIgnoreCase)) return;
                inspectorName = resolvedName ?? "";
                inspectorMatches = matches;
                inspectorSharedOnly = sharedOnly;
                inspectorMatchIndex = 0;

                if (inspectorMatches.Count > 0)
                {
                    await LoadInspectorMatchAsync(0, force);
                }
                else
                {
                    PushInspectorDataToDash(true, "查無此玩家的公開對局紀錄（該玩家未註冊 Leetify 或設為私人，且本機無共同對局快取）。");
                }
            }
            catch (Exception ex)
            {
                if (!string.Equals(inspectorSid, sid, StringComparison.OrdinalIgnoreCase)) return;
                PushInspectorDataToDash(true, "讀取玩家對局失敗：" + ex.Message);
            }
        }

        private async Task LoadInspectorMatchAsync(int idx, bool forceMatchReload)
        {
            if (inspectorMatches == null || inspectorMatches.Count == 0) return;
            if (idx < 0 || idx >= inspectorMatches.Count) idx = 0;
            inspectorMatchIndex = idx;

            Dictionary<string, object> m = inspectorMatches[idx] as Dictionary<string, object>;
            if (m == null) return;

            string mid = GetMatchId(m);
            currentMatchId = mid;
            activeScraperIsInspector = true;
            if (autoSweepCts != null) { try { autoSweepCts.Cancel(); } catch { } }

            bool hasFullStats = IsFullMatchRoster(m);
            bool isUuid = IsValidUuid(mid);

            if (isUuid && (!hasFullStats || forceMatchReload))
            {
                Dictionary<string, object> details = await FetchMatchDetailsAsync(mid, forceMatchReload);
                if (details != null)
                {
                    inspectorMatches[idx] = details;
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
            inspectorMatchAU = new Dictionary<string, Dictionary<string, object>>();

            PushInspectorDataToDash(false, "");
            SaveDiskCaches();
            SetStatus("✅ 已載入玩家子頁面：" + (string.IsNullOrEmpty(inspectorName) ? inspectorSid : inspectorName));
        }

        private void PushInspectorDataToDash(bool noMatches, string noticeText)
        {
            Dictionary<string, object> profsCopy = new Dictionary<string, object>();
            HashSet<string> neededSids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(currentSteam64)) neededSids.Add(currentSteam64);
            if (!string.IsNullOrEmpty(inspectorSid)) neededSids.Add(inspectorSid);
            if (inspectorMatches != null)
            {
                for (int i = 0; i < inspectorMatches.Count && i < 20; i++)
                {
                    Dictionary<string, object> mm = inspectorMatches[i] as Dictionary<string, object>;
                    if (mm == null) continue;
                    foreach (string ps in ExtractMatchPlayerSteam64s(mm))
                    {
                        if (!string.IsNullOrEmpty(ps)) neededSids.Add(ps);
                    }
                }
            }
            lock (cacheLock)
            {
                foreach (string s in neededSids)
                {
                    if (profileCache.ContainsKey(s)) profsCopy[s] = profileCache[s];
                }
            }
            Dictionary<string, object> auCopy = new Dictionary<string, object>();
            foreach (var kv in inspectorMatchAU) auCopy[kv.Key] = kv.Value;
            Dictionary<string, object> histAuCopy = new Dictionary<string, object>();
            lock (cacheLock)
            {
                foreach (var kv in matchHistoryAU) histAuCopy[kv.Key] = kv.Value;
            }
            PostToDash(new Dictionary<string, object>
            {
                { "type", "inspectorLoaded" },
                { "steam64", inspectorSid },
                { "userName", inspectorName },
                { "matches", inspectorMatches },
                { "profiles", profsCopy },
                { "matchAU", auCopy },
                { "matchHistoryAU", histAuCopy },
                { "sharedOnly", inspectorSharedOnly },
                { "noMatches", noMatches },
                { "noticeText", noticeText ?? "" },
                { "currentMatchIndex", inspectorMatchIndex }
            });
        }

        private async Task ForceScrapeMissingMatchProfilesAsync()
        {
            StartMatchTableDomScraper();
            int rem;
            if (IsRateLimited(out rem))
            {
                SetStatus("⚠️ 目前在 Leetify 限流冷卻中（剩 " + rem + " 秒），請稍候再試");
                return;
            }

            List<object> list = activeScraperIsInspector ? inspectorMatches : (string.IsNullOrEmpty(viewingFriendSid) ? currentMatches : friendMatches);
            int mIdx = activeScraperIsInspector ? inspectorMatchIndex : currentMatchIndex;
            if (list == null || mIdx < 0 || mIdx >= list.Count) return;
            Dictionary<string, object> m = list[mIdx] as Dictionary<string, object>;
            if (m == null) return;

            List<string> sids = new List<string>();
            foreach (string psid in ExtractMatchPlayerSteam64s(m))
            {
                if (!ProfileHasAU(GetCachedProfile(psid)))
                    sids.Add(psid);
            }

            if (sids.Count == 0)
            {
                SetStatus("✅ 本場所有玩家都已有官方 Profile A/U，無需額外抓取");
                return;
            }

            // First try triggering <leetify-cs-mini-profile> right inside Overview (zero profile page navigations!)
            if (leetifyReady && webLeetify.CoreWebView2 != null)
            {
                string curUrl = webLeetify.CoreWebView2.Source ?? "";
                if (curUrl.IndexOf("match-details/", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (autoSweepCts != null) { try { autoSweepCts.Cancel(); } catch { } }
                    autoSweepCts = new CancellationTokenSource();
                    await SweepOverviewMiniProfilesAsync(sids, autoSweepCts.Token);
                    List<string> stillMissing = new List<string>();
                    foreach (string psid in sids)
                    {
                        if (!ProfileHasAU(GetCachedProfile(psid)))
                            stillMissing.Add(psid);
                    }
                    sids = stillMissing;
                    if (sids.Count == 0)
                    {
                        SetStatus("✅ 已從 Overview mini-profile 補齊全部玩家官方 A/U");
                        return;
                    }
                }
            }

            await ScrapeMissingProfilesSequentiallyAsync(sids);
        }

        private void TriggerAutoOverviewMiniProfileSweepIfNeeded()
        {
            if (isLoggingInMode || !leetifyReady || webLeetify.CoreWebView2 == null) return;
            if (string.IsNullOrEmpty(currentMatchId) || lastAutoSweptMatchId == currentMatchId) return;
            int rem;
            if (IsRateLimited(out rem)) return;

            List<object> list = activeScraperIsInspector ? inspectorMatches : (string.IsNullOrEmpty(viewingFriendSid) ? currentMatches : friendMatches);
            int mIdx = activeScraperIsInspector ? inspectorMatchIndex : currentMatchIndex;
            if (list == null || mIdx < 0 || mIdx >= list.Count) return;
            Dictionary<string, object> m = list[mIdx] as Dictionary<string, object>;
            if (m == null) return;

            List<string> missing = new List<string>();
            foreach (string psid in ExtractMatchPlayerSteam64s(m))
            {
                if (!ProfileHasAU(GetCachedProfile(psid)))
                    missing.Add(psid);
            }

            lastAutoSweptMatchId = currentMatchId;
            if (missing.Count == 0) return;

            if (autoSweepCts != null)
            {
                try { autoSweepCts.Cancel(); } catch { }
            }
            autoSweepCts = new CancellationTokenSource();
            CancellationToken ct = autoSweepCts.Token;
            Task ignoredAuto = RunAutoOverviewSweepAsync(missing, ct);
        }

        private async Task RunAutoOverviewSweepAsync(List<string> missing, CancellationToken ct)
        {
            try
            {
                await Task.Delay(600, ct);
                if (ct.IsCancellationRequested) return;
                await SweepOverviewMiniProfilesAsync(missing, ct);
                if (ct.IsCancellationRequested) return;

                List<string> stillMissing = new List<string>();
                int filled = 0;
                foreach (string psid in missing)
                {
                    if (ProfileHasAU(GetCachedProfile(psid))) filled++;
                    else stillMissing.Add(psid);
                }

                if (stillMissing.Count == 0)
                {
                    SetStatus("✅ 已自動補齊全部玩家官方 A/U");
                    return;
                }

                int rem;
                if (!ct.IsCancellationRequested && !IsRateLimited(out rem))
                {
                    SetStatus("🔍 Overview 已補 " + filled + " 位，自動低速補抓剩餘 " + stillMissing.Count + " 位官方 A/U...");
                    await ScrapeMissingProfilesSequentiallyAsync(stillMissing);
                }
            }
            catch { }
        }

        private async Task SweepOverviewMiniProfilesAsync(List<string> sids, CancellationToken ct)
        {
            if (!leetifyReady || webLeetify.CoreWebView2 == null || sids == null || sids.Count == 0) return;
            await InstallInnerStatsObserverAsync();

            for (int pass = 1; pass <= 2; pass++)
            {
                if (ct.IsCancellationRequested) break;
                List<string> pending = new List<string>();
                foreach (string psid in sids)
                {
                    if (!ProfileHasAU(GetCachedProfile(psid)))
                        pending.Add(psid);
                }
                if (pending.Count == 0) break;

                int done = 0;
                foreach (string sid in pending)
                {
                    if (ct.IsCancellationRequested) return;
                    int rem;
                    if (IsRateLimited(out rem)) return;
                    if (ProfileHasAU(GetCachedProfile(sid))) continue;
                    done++;
                    string passTag = pass > 1 ? "（重試）" : "";
                    SetStatus("🔄 正在自動同步 Overview 玩家官方 stats" + passTag + " (" + done + "/" + pending.Count + ")...");
                    try
                    {
                        string jsScroll = "(function(sid){ try {" +
                            "var links = document.querySelectorAll('a[href*=\"/profile/' + sid + '\"]');" +
                            "for (var i = 0; i < links.length; i++) {" +
                            "  if (!links[i].closest('leetify-cs-mini-profile')) {" +
                            "    links[i].scrollIntoView({ behavior: 'instant', block: 'center' });" +
                            "    return true;" +
                            "  }" +
                            "}" +
                            "return false;" +
                            "} catch(e){ return false; } })('" + sid + "');";
                        await webLeetify.CoreWebView2.ExecuteScriptAsync(jsScroll);
                        await Task.Delay(140, ct);

                        string jsHover = "(function(sid){ try {" +
                            "var links = document.querySelectorAll('a[href*=\"/profile/' + sid + '\"]');" +
                            "var a = null;" +
                            "for (var i = 0; i < links.length; i++) { if (!links[i].closest('leetify-cs-mini-profile')) { a = links[i]; break; } }" +
                            "if (!a) return false;" +
                            "var rect = a.getBoundingClientRect();" +
                            "var cx = Math.round(rect.left + Math.max(4, rect.width / 2));" +
                            "var cy = Math.round(rect.top + Math.max(4, rect.height / 2));" +
                            "var targets = [a];" +
                            "if (a.parentElement) targets.push(a.parentElement);" +
                            "var row = a.closest('tr, [role=\"row\"]');" +
                            "var av = row ? row.querySelector('leetify-common-avatar, img') : null;" +
                            "if (av) targets.push(av);" +
                            "for (var t = 0; t < targets.length; t++) {" +
                            "  targets[t].dispatchEvent(new PointerEvent('pointerenter', { bubbles: false, cancelable: true, clientX: cx, clientY: cy, view: window }));" +
                            "  targets[t].dispatchEvent(new MouseEvent('mouseenter', { bubbles: false, cancelable: true, clientX: cx, clientY: cy, view: window }));" +
                            "  targets[t].dispatchEvent(new MouseEvent('mouseover', { bubbles: true, cancelable: true, clientX: cx, clientY: cy, view: window }));" +
                            "}" +
                            "return true;" +
                            "} catch(e){ return false; } })('" + sid + "');";
                        await webLeetify.CoreWebView2.ExecuteScriptAsync(jsHover);

                        for (int tick = 0; tick < 13; tick++)
                        {
                            if (ct.IsCancellationRequested) break;
                            await Task.Delay(200, ct);
                            if (IsRateLimited(out rem)) break;
                            await webLeetify.CoreWebView2.ExecuteScriptAsync("if (window.__leetifyScanOverviewNow) window.__leetifyScanOverviewNow();");
                            if (ProfileHasAU(GetCachedProfile(sid))) break;
                        }

                        string jsLeave = "(function(sid){ try {" +
                            "var links = document.querySelectorAll('a[href*=\"/profile/' + sid + '\"]');" +
                            "for (var i = 0; i < links.length; i++) {" +
                            "  if (links[i].closest('leetify-cs-mini-profile')) continue;" +
                            "  links[i].dispatchEvent(new MouseEvent('mouseout', { bubbles: true, cancelable: true, view: window }));" +
                            "  links[i].dispatchEvent(new MouseEvent('mouseleave', { bubbles: false, cancelable: true, view: window }));" +
                            "  if (links[i].parentElement) links[i].parentElement.dispatchEvent(new MouseEvent('mouseleave', { bubbles: false, cancelable: true, view: window }));" +
                            "}" +
                            "} catch(e){} })('" + sid + "');";
                        await webLeetify.CoreWebView2.ExecuteScriptAsync(jsLeave);
                        await Task.Delay(450, ct);
                    }
                    catch { }
                }

                if (pass == 1 && !ct.IsCancellationRequested)
                {
                    try { await Task.Delay(600, ct); } catch { break; }
                }
            }

            try
            {
                if (leetifyReady && webLeetify.CoreWebView2 != null)
                    await webLeetify.CoreWebView2.ExecuteScriptAsync("window.scrollTo(0, 0);");
            }
            catch { }
        }

        private async Task ScrapeMissingProfilesSequentiallyAsync(List<string> sids)
        {
            if (scrapeCts != null)
            {
                try { scrapeCts.Cancel(); } catch { }
            }
            scrapeCts = new CancellationTokenSource();
            CancellationToken ct = scrapeCts.Token;

            int done = 0;
            int foundCount = 0;
            int total = sids.Count;

            foreach (string sid in sids)
            {
                if (ct.IsCancellationRequested) break;
                int rem;
                if (IsRateLimited(out rem))
                {
                    SetStatus("⚠️ Leetify 限流冷卻中（剩 " + rem + " 秒），已自動停止補抓");
                    break;
                }

                done++;
                string statusMsg = "🔍 低速補抓官方 Profile .inner 數值 (" + done + "/" + total + ")...";
                SetStatus(statusMsg);
                PostToDash(new Dictionary<string, object> { { "type", "scrapeStatus" }, { "text", statusMsg } });

                try
                {
                    Dictionary<string, object> scraped = await ScrapeSingleOfficialProfileAsync(sid, ct);
                    Dictionary<string, object> merged = GetCachedProfile(sid) ?? scraped ?? new Dictionary<string, object>();
                    merged["_scraping"] = false;
                    merged["_scraped"] = true;
                    merged["_cachedAt"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    if (ProfileHasAU(merged)) foundCount++;

                    PostToDash(new Dictionary<string, object>
                    {
                        { "type", "profileUpdated" },
                        { "steam64", sid },
                        { "profile", merged }
                    });
                }
                catch { }

                if (done < total && !ct.IsCancellationRequested)
                {
                    try { await Task.Delay(SCRAPE_GAP_MS, ct); } catch { break; }
                }
            }

            SaveDiskCaches();
            int remEnd;
            if (!ct.IsCancellationRequested && !IsRateLimited(out remEnd))
            {
                string finalMsg = "✅ 官方 Profile 補抓完成（新增 " + foundCount + "/" + total + " 位）";
                SetStatus(finalMsg);
                PostToDash(new Dictionary<string, object> { { "type", "scrapeStatus" }, { "text", finalMsg } });
            }
        }

        private async Task<Dictionary<string, object>> ScrapeSingleOfficialProfileAsync(string sid, CancellationToken ct)
        {
            if (!scraperReady || webScraper.CoreWebView2 == null) return null;
            int rem;
            if (IsRateLimited(out rem)) return null;

            activeScrapeSid = sid;
            activeScrapeApiTcs = new TaskCompletionSource<Dictionary<string, object>>();

            try
            {
                webScraper.CoreWebView2.Navigate(LEETIFY_PROFILE_BASE + sid);
            }
            catch
            {
                return null;
            }

            for (int step = 0; step < 14; step++)
            {
                if (ct.IsCancellationRequested || IsRateLimited(out rem)) return null;
                if (activeScrapeApiTcs.Task.IsCompleted && activeScrapeApiTcs.Task.Result != null)
                    return GetCachedProfile(sid);

                try { await Task.Delay(450, ct); } catch { return null; }

                if (activeScrapeApiTcs.Task.IsCompleted && activeScrapeApiTcs.Task.Result != null)
                    return GetCachedProfile(sid);

                if (step >= 2)
                {
                    Dictionary<string, object> domData = await ExtractProfileFromScraperDomAsync();
                    if (domData != null && ProfileHasAU(domData))
                    {
                        MergeIntoProfileCache(sid, domData, true);
                        return GetCachedProfile(sid);
                    }
                }
            }

            return GetCachedProfile(sid);
        }

        // Exact parser for Leetify's <div class="inner"><div class="stats"><div class="stat"><h3>Aim</h3><div class="value">8</div>...
        private async Task<Dictionary<string, object>> ExtractProfileFromScraperDomAsync()
        {
            try
            {
                string js = @"
(function(){
  try {
    var res = { aim: 0, utility: 0, positioning: 0, clutch: 0, opening: 0, premier: 0, wins: 0, totalRecent: 0, name: '' };
    var statEls = document.querySelectorAll('.inner .stats .stat, .stats .stat');
    for (var i = 0; i < statEls.length; i++) {
      var h3 = statEls[i].querySelector('h3');
      var valEl = statEls[i].querySelector('.value');
      if (!h3 || !valEl) continue;
      var k = (h3.textContent || '').trim().toLowerCase();
      var v = parseFloat((valEl.textContent || '').trim().replace('+', ''));
      if (isNaN(v)) continue;
      if (k === 'aim') res.aim = v;
      else if (k === 'utility') res.utility = v;
      else if (k === 'positioning') res.positioning = v;
      else if (k.indexOf('clutch') >= 0) res.clutch = v;
      else if (k.indexOf('opening') >= 0) res.opening = v;
    }
    var resEls = document.querySelectorAll('.inner .recent-results .result');
    if (resEls && resEls.length) {
      res.totalRecent = resEls.length;
      for (var r = 0; r < resEls.length; r++) {
        if ((resEls[r].textContent || '').trim().toUpperCase() === 'W') res.wins++;
      }
    }
    var h1 = document.querySelector('h1');
    if (h1 && h1.innerText) res.name = h1.innerText.trim().split('\n')[0];
    var rankSelectors = [
      '.premier-rank', '[class*=""premier""]', '[class*=""cs-rating""]',
      '[class*=""rank-rating""]', '[data-testid*=""premier""]', '[aria-label*=""Premier"" i]'
    ];
    for (var ri = 0; ri < rankSelectors.length && res.premier === 0; ri++) {
      var rEls = document.querySelectorAll(rankSelectors[ri]);
      for (var rj = 0; rj < rEls.length; rj++) {
        var rTxt = (rEls[rj].innerText || rEls[rj].textContent || '').trim();
        var pm = rTxt.match(/\b(\d{1,2},\d{3})\b/);
        if (pm) {
          var pv = parseInt(pm[1].replace(/,/g, ''), 10);
          if (pv >= 1000 && pv <= 45000 && !(pv >= 2020 && pv <= 2029)) { res.premier = pv; break; }
        }
      }
    }
    return JSON.stringify(res);
  } catch(e) { return '{}'; }
})();";
                string raw = await webScraper.CoreWebView2.ExecuteScriptAsync(js);
                string unescaped = UnescapeWebViewString(raw);
                if (string.IsNullOrEmpty(unescaped)) return null;

                Dictionary<string, object> d = jss.DeserializeObject(unescaped) as Dictionary<string, object>;
                if (d == null) return null;

                double aim = GetDouble(d, "aim", 0);
                double util = GetDouble(d, "utility", 0);
                double pos = GetDouble(d, "positioning", 0);
                double clutch = GetDouble(d, "clutch", 0);
                double opening = GetDouble(d, "opening", 0);
                if (aim <= 0 && util <= 0 && pos <= 0) return null;

                Dictionary<string, object> ratings = new Dictionary<string, object>
                {
                    { "aim", aim },
                    { "utility", util },
                    { "positioning", pos },
                    { "clutch", clutch },
                    { "opening", opening }
                };
                Dictionary<string, object> prof = new Dictionary<string, object>
                {
                    { "rating", ratings },
                    { "scrapedRatings", ratings },
                    { "_fromWebProfile", true },
                    { "_scraped", true }
                };
                string nm = GetStr(d, "name");
                if (!string.IsNullOrEmpty(nm)) prof["name"] = nm;
                int prem = GetInt(d, "premier", 0);
                if (prem >= 1000) prof["ranks"] = new Dictionary<string, object> { { "premier", prem }, { "premier_source", "dom_rank_overlay" } };
                int tot = GetInt(d, "totalRecent", 0);
                if (tot >= 3) prof["winrate"] = Math.Round((double)GetInt(d, "wins", 0) / tot, 3);
                return prof;
            }
            catch { return null; }
        }

        private async Task<Dictionary<string, object>> FetchProfilePacedAsync(string sid, bool force)
        {
            if (string.IsNullOrEmpty(sid)) return new Dictionary<string, object> { { "_private", true } };

            if (!force && IsProfileCacheFresh(sid))
                return GetCachedProfile(sid);

            int rem;
            if (IsRateLimited(out rem))
                return GetCachedProfile(sid) ?? new Dictionary<string, object> { { "_private", true } };

            Dictionary<string, object> merged = GetCachedProfile(sid) ?? new Dictionary<string, object>();

            string pubBody = await HttpGetPublicPacedAsync(PUBLIC_API + "/v3/profile?steam64_id=" + Uri.EscapeDataString(sid));
            if (!string.IsNullOrEmpty(pubBody))
            {
                try
                {
                    Dictionary<string, object> pubObj = jss.DeserializeObject(pubBody) as Dictionary<string, object>;
                    if (pubObj != null)
                    {
                        MergeDictionaries(merged, pubObj);
                        merged.Remove("_private");
                    }
                }
                catch { }
            }
            else if (!IsRateLimited(out rem))
            {
                string miniBody = await HttpGetLeetifyWebPacedAsync("https://api.cs-prod.leetify.com/api/mini-profiles/" + Uri.EscapeDataString(sid));
                if (!string.IsNullOrEmpty(miniBody))
                {
                    Dictionary<string, object> miniProf = NormalizeMiniProfilePayload(miniBody);
                    if (miniProf != null)
                    {
                        MergeDictionaries(merged, miniProf);
                        merged.Remove("_private");
                    }
                }
            }
            if (merged.Count == 0 && !IsRateLimited(out rem))
            {
                merged["_private"] = true;
            }

            if (!IsRateLimited(out rem))
            {
                merged["_cachedAt"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                lock (cacheLock) { profileCache[sid] = merged; }
            }
            if (string.IsNullOrEmpty(NormalizeAvatarUrl(GetStr(merged, "steamAvatarUrl"))) &&
                string.IsNullOrEmpty(NormalizeAvatarUrl(GetStr(merged, "avatar"))))
            {
                HydrateMissingAvatarsAsync(new[] { sid });
            }
            return merged;
        }

        private Dictionary<string, object> NormalizeMiniProfilePayload(string body)
        {
            try
            {
                Dictionary<string, object> d = jss.DeserializeObject(body) as Dictionary<string, object>;
                if (d == null) return null;

                string av = NormalizeAvatarUrl(GetStr(d, "steamAvatarUrl"));
                if (!string.IsNullOrEmpty(av))
                {
                    d["steamAvatarUrl"] = av;
                    d["avatar"] = av;
                }

                Dictionary<string, object> rObj = d.ContainsKey("ratings") ? d["ratings"] as Dictionary<string, object> : null;
                if (rObj != null)
                {
                    Dictionary<string, object> rat = new Dictionary<string, object>();
                    rat["aim"] = GetDouble(rObj, "aim", 0);
                    rat["utility"] = GetDouble(rObj, "utility", 0);
                    rat["positioning"] = GetDouble(rObj, "positioning", 0);
                    rat["clutch"] = GetDouble(rObj, "clutch", 0);
                    rat["opening"] = GetDouble(rObj, "opening", 0);
                    rat["ct_leetify"] = GetDouble(rObj, "ctLeetify", 0);
                    rat["t_leetify"] = GetDouble(rObj, "tLeetify", 0);
                    rat["leetify"] = GetDouble(rObj, "leetify", 0);
                    d["rating"] = rat;
                }

                object[] rm = GetArray(d, "recentMatches");
                if (rm != null && rm.Length > 0)
                {
                    d["recent_matches"] = rm;
                    int w = 0, dec = 0;
                    foreach (object item in rm)
                    {
                        Dictionary<string, object> m = item as Dictionary<string, object>;
                        if (m == null) continue;
                        string res = GetStr(m, "result").ToLowerInvariant();
                        if (res == "win" || res == "w") { w++; dec++; }
                        else if (res == "loss" || res == "lose" || res == "l") { dec++; }
                    }
                    if (dec > 0 && !d.ContainsKey("winrate"))
                        d["winrate"] = Math.Round((double)w / dec, 3);
                }

                return d;
            }
            catch { return null; }
        }

        private Dictionary<string, object> NormalizeInternalGamePayload(Dictionary<string, object> obj)
        {
            if (obj == null) return null;
            try
            {
                string id = GetStr(obj, "id");
                if (!string.IsNullOrEmpty(id)) obj["id"] = id;
                string mapName = GetStr(obj, "mapName");
                if (!string.IsNullOrEmpty(mapName) && !obj.ContainsKey("map_name")) obj["map_name"] = mapName;
                string fin = GetStr(obj, "finishedAt");
                if (!string.IsNullOrEmpty(fin) && !obj.ContainsKey("finished_at")) obj["finished_at"] = fin;
                string ds = GetStr(obj, "dataSource");
                if (!string.IsNullOrEmpty(ds) && !obj.ContainsKey("data_source")) obj["data_source"] = ds;

                object[] ps = GetArray(obj, "playerStats");
                int t2Score = -1, t3Score = -1;
                if (ps != null && ps.Length > 0)
                {
                    List<object> normStats = new List<object>();
                    foreach (object item in ps)
                    {
                        Dictionary<string, object> p = item as Dictionary<string, object>;
                        if (p == null) continue;
                        int initTeam = GetInt(p, "initialTeamNumber", 2);
                        int kills = GetInt(p, "totalKills", 0);
                        double hsp = GetDouble(p, "hsp", 0);
                        int hsKills = (int)Math.Round(kills * (hsp > 1.0 ? hsp / 100.0 : hsp));
                        if (t2Score < 0 && initTeam == 2)
                        {
                            int w = GetInt(p, "ctRoundsWon", 0) + GetInt(p, "tRoundsWon", 0);
                            int l = GetInt(p, "ctRoundsLost", 0) + GetInt(p, "tRoundsLost", 0);
                            if (w + l > 0) { t2Score = w; t3Score = l; }
                        }
                        Dictionary<string, object> np = new Dictionary<string, object>
                        {
                            { "steam64_id", GetStr(p, "steam64Id") },
                            { "name", GetStr(p, "name") },
                            { "initial_team_number", initTeam },
                            { "total_kills", kills },
                            { "total_deaths", GetInt(p, "totalDeaths", 0) },
                            { "total_assists", GetInt(p, "totalAssists", 0) },
                            { "total_hs_kills", hsKills },
                            { "dpr", GetDouble(p, "dpr", 0) },
                            { "leetify_rating", GetDouble(p, "leetifyRating", 0) },
                            { "flashbang_thrown", GetInt(p, "flashbangThrown", 0) },
                            { "flashbang_hit_foe", GetInt(p, "flashbangHitFoe", 0) },
                            { "flashbang_leading_to_kill", GetInt(p, "flashbangLeadingToKill", 0) },
                            { "flash_assist", GetInt(p, "flashAssist", 0) },
                            { "molotov_thrown", GetInt(p, "molotovThrown", 0) },
                            { "smoke_thrown", GetInt(p, "smokeThrown", 0) },
                            { "he_thrown", GetInt(p, "heThrown", 0) },
                            { "trade_kills_succeed", GetInt(p, "tradeKillsSucceeded", 0) },
                            { "trade_kill_attempts", GetInt(p, "tradeKillAttempts", 0) },
                            { "trade_kill_opportunities", GetInt(p, "tradeKillOpportunities", 0) },
                            { "multi2k", GetInt(p, "multi2k", 0) },
                            { "multi3k", GetInt(p, "multi3k", 0) },
                            { "multi4k", GetInt(p, "multi4k", 0) },
                            { "multi5k", GetInt(p, "multi5k", 0) }
                        };
                        CopyDoubleIfPresent(p, "tLeetifyRating", np, "t_leetify_rating");
                        CopyDoubleIfPresent(p, "ctLeetifyRating", np, "ct_leetify_rating");
                        CopyDoubleIfPresent(p, "aimRating", np, "aim_rating");
                        CopyDoubleIfPresent(p, "preaim", np, "preaim");
                        CopyDoubleIfPresent(p, "reactionTime", np, "reaction_time");
                        CopyDoubleIfPresent(p, "accuracy", np, "accuracy");
                        CopyDoubleIfPresent(p, "accuracyEnemySpotted", np, "accuracy_enemy_spotted");
                        CopyDoubleIfPresent(p, "accuracyHead", np, "accuracy_head");
                        CopyDoubleIfPresent(p, "sprayAccuracy", np, "spray_accuracy");
                        CopyDoubleIfPresent(p, "counterStrafingShotsGoodRatio", np, "counter_strafing_shots_good_ratio");
                        CopyDoubleIfPresent(p, "flashbangHitFoeAvgDuration", np, "flashbang_hit_foe_avg_duration");
                        CopyDoubleIfPresent(p, "heFoesDamageAvg", np, "he_foes_damage_avg");
                        CopyDoubleIfPresent(p, "utilityOnDeathAvg", np, "utility_on_death_avg");
                        CopyDoubleIfPresent(p, "roundsSurvivedPercentage", np, "rounds_survived_percentage");
                        normStats.Add(np);
                    }
                    obj["stats"] = normStats.ToArray();
                }

                if (t2Score < 0)
                {
                    object[] tsRaw = GetArray(obj, "teamScores");
                    if (tsRaw != null && tsRaw.Length >= 2)
                    {
                        try { t2Score = Convert.ToInt32(tsRaw[0]); t3Score = Convert.ToInt32(tsRaw[1]); } catch { }
                    }
                }
                if (t2Score >= 0 && t3Score >= 0)
                {
                    obj["team_scores"] = new object[]
                    {
                        new Dictionary<string, object> { { "team_number", 2 }, { "score", t2Score } },
                        new Dictionary<string, object> { { "team_number", 3 }, { "score", t3Score } }
                    };
                }
            }
            catch { }
            return obj;
        }

        private void TryIngestOfficialProfileJson(string reqUrl, string body)
        {
            Dictionary<string, object> parsed = TryParseOfficialProfilePayload(body);
            if (parsed == null) return;

            string sid = ExtractSteam64FromText(reqUrl);
            if (string.IsNullOrEmpty(sid)) sid = ExtractSteam64FromText(body);
            if (string.IsNullOrEmpty(sid)) return;

            MergeIntoProfileCache(sid, parsed, true);
            Dictionary<string, object> merged = GetCachedProfile(sid);
            if (merged != null)
            {
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "profileUpdated" },
                    { "steam64", sid },
                    { "profile", merged }
                });
            }
        }

        private Dictionary<string, object> TryParseOfficialProfilePayload(string body)
        {
            try
            {
                Dictionary<string, object> obj = jss.DeserializeObject(body) as Dictionary<string, object>;
                if (obj == null) return null;

                Dictionary<string, object> rgr = obj.ContainsKey("recentGameRatings") ? obj["recentGameRatings"] as Dictionary<string, object> : null;
                Dictionary<string, object> rat = obj.ContainsKey("rating") ? obj["rating"] as Dictionary<string, object> : null;

                if (rgr != null && rat == null)
                {
                    obj["rating"] = new Dictionary<string, object>
                    {
                        { "aim", GetDouble(rgr, "aim", 0) },
                        { "utility", GetDouble(rgr, "utility", 0) },
                        { "positioning", GetDouble(rgr, "positioning", 0) },
                        { "clutch", GetDouble(rgr, "clutch", 0) },
                        { "opening", GetDouble(rgr, "opening", 0) }
                    };
                }

                Dictionary<string, object> meta = obj.ContainsKey("meta") ? obj["meta"] as Dictionary<string, object> : null;
                if (meta != null)
                {
                    string nm = GetStr(meta, "name");
                    if (!string.IsNullOrEmpty(nm) && string.IsNullOrEmpty(GetStr(obj, "name")))
                        obj["name"] = nm;
                    string s64 = GetStr(meta, "steam64Id");
                    if (!string.IsNullOrEmpty(s64) && string.IsNullOrEmpty(GetStr(obj, "steam64_id")))
                        obj["steam64_id"] = s64;
                }

                return obj;
            }
            catch { return null; }
        }

        private bool ProfileHasAU(Dictionary<string, object> prof)
        {
            if (prof == null) return false;
            string[] buckets = new string[] { "scrapedRatings", "recentGameRatings", "rating", "ratings", "stats" };
            foreach (string b in buckets)
            {
                if (prof.ContainsKey(b))
                {
                    Dictionary<string, object> d = prof[b] as Dictionary<string, object>;
                    if (d != null)
                    {
                        double a = GetDouble(d, "aim", GetDouble(d, "aim_rating", GetDouble(d, "aimRating", 0)));
                        double u = GetDouble(d, "utility", GetDouble(d, "utility_rating", GetDouble(d, "utilityRating", 0)));
                        if (a > 0 || u > 0) return true;
                    }
                }
            }
            return GetDouble(prof, "aim", 0) > 0 || GetDouble(prof, "utility", 0) > 0;
        }

        private static void SanitizeLegacyExternalProfilePollution(Dictionary<string, object> prof)
        {
            if (prof == null) return;
            bool hadLegacyExt = false;
            if (prof.ContainsKey("extSources") && prof["extSources"] is Dictionary<string, object>)
            {
                Dictionary<string, object> extMap = (Dictionary<string, object>)prof["extSources"];
                List<string> staleKeys = new List<string>();
                foreach (var kv in extMap)
                {
                    Dictionary<string, object> entry = kv.Value as Dictionary<string, object>;
                    if (entry == null || GetInt(entry, "v", 0) < EXT_SCHEMA_VERSION)
                    {
                        staleKeys.Add(kv.Key);
                        hadLegacyExt = true;
                    }
                }
                foreach (string sk in staleKeys) extMap.Remove(sk);
                if (extMap.Count == 0) prof.Remove("extSources");
            }

            // Clean old poisoned FACEIT Lv10 written when faceit_elo was 0 and no recent FACEIT match confirms Lv10
            if (hadLegacyExt && prof.ContainsKey("ranks") && prof["ranks"] is Dictionary<string, object>)
            {
                Dictionary<string, object> ranks = (Dictionary<string, object>)prof["ranks"];
                double fc = GetDouble(ranks, "faceit", 0);
                double elo = GetDouble(ranks, "faceit_elo", 0);
                if (fc == 10 && elo <= 0)
                {
                    bool confirmed = false;
                    object[] rec = prof.ContainsKey("recent_matches") ? prof["recent_matches"] as object[] : null;
                    if (rec != null)
                    {
                        foreach (object rmObj in rec)
                        {
                            Dictionary<string, object> rm = rmObj as Dictionary<string, object>;
                            if (rm == null) continue;
                            string ds = GetStr(rm, "data_source").ToLowerInvariant();
                            if (ds.IndexOf("faceit", StringComparison.OrdinalIgnoreCase) >= 0 && GetDouble(rm, "skill_level", 0) == 10)
                            { confirmed = true; break; }
                        }
                    }
                    if (!confirmed) ranks.Remove("faceit");
                }
            }
        }

        private static string BuildExternalExtractorJs(string sourceKey)
        {
            string modeLit = (sourceKey ?? "").Replace("'", "");
            return @"(function(){
  try {
    var mode = '" + modeLit + @"';
    var title = (document.title || '').toString();
    if (/Just a moment|Attention Required|Cloudflare|Verify you are human/i.test(title)) return JSON.stringify({_challenge:true});
    if (document.querySelector('#challenge-running, .cf-turnstile, iframe[src*=""challenges.cloudflare""]')) return JSON.stringify({_challenge:true});

    function cleanNoise(s) {
      return String(s || '')
        .replace(/Beats\s+\d+(?:\.\d+)?\s*%/gi, ' ')
        .replace(/Top\s+\d+(?:\.\d+)?\s*%/gi, ' ')
        .replace(/Lvl\s*\d+\s*\/\s*40/gi, ' ')
        .replace(/Level\s*\d+\s*\/\s*40/gi, ' ')
        .replace(/Last\s+\d+\s+matches/gi, ' ')
        .replace(/Latest\s+\d+\s+matches/gi, ' ')
        .replace(/Next\s+sweep[^,.\n]*/gi, ' ')
        .replace(/\s+/g, ' ').trim();
    }
    function eloToFcLv(elo) {
      var e = Number(elo) || 0;
      if (e <= 0) return 0;
      if (e < 501) return 1; if (e < 751) return 2; if (e < 901) return 3; if (e < 1051) return 4;
      if (e < 1201) return 5; if (e < 1351) return 6; if (e < 1531) return 7; if (e < 1751) return 8;
      if (e < 2001) return 9; return 10;
    }
    function validPrem(v) { return v >= 1000 && v <= 45000 && !(v >= 2020 && v <= 2029); }
    function readCardMetric(reLabel, reVal, minV, maxV, isInt) {
      var nodes = document.querySelectorAll('div, section, article, li, tr');
      for (var i = 0; i < nodes.length; i++) {
        var el = nodes[i];
        var raw = (el.innerText || '').trim();
        if (!raw || raw.length > 140) continue;
        if (!reLabel.test(raw)) continue;
        if (el.children.length > 8) continue;
        var cl = cleanNoise(raw);
        var m = cl.match(reVal);
        if (m) {
          var v = parseFloat(String(m[1]).replace(/[,\s]/g, ''));
          if (!isNaN(v) && v >= minV && v <= maxV) return isInt ? Math.round(v) : v;
        }
      }
      return null;
    }

    var out = {};
    var h1 = document.querySelector('h1');
    var name = '';
    if (h1 && h1.innerText) name = h1.innerText.trim().split('\n')[0].trim();
    if (!name) {
      var og = document.querySelector('meta[property=""og:title""]');
      if (og && og.content) name = og.content.replace(/\s*[-|·•].*(csst\.at|cstracker|scope\.gg|cs2).*$/i, '').trim();
    }
    if (name && name.length >= 2 && name.length <= 48) out.name = name;
    var imgs = document.querySelectorAll('img[src*=""steamstatic""], img[src*=""steamcdn""], img[src*=""avatars""]');
    for (var i = 0; i < imgs.length; i++) {
      var src = imgs[i].getAttribute('src') || '';
      if (src && src.indexOf('http') === 0) { out.avatar = src; break; }
    }

    var bodyClean = cleanNoise(document.body ? (document.body.innerText || '') : '');

    // Card-scoped extraction (prevents matching XP Lvl 23/40, Beats 16%, or Top 10% as stats!)
    var hltv = readCardMetric(/^\s*(?:HLTV(?:\s*rating)?|Rating\s*2(?:\.0|\.1)?)\b/i, /(?:HLTV(?:\s*rating)?|Rating\s*2(?:\.0|\.1)?)\s*[:\-]?\s*(\d\.\d{2})/i, 0.30, 2.50, false);
    if (hltv !== null) out.hltvRating = hltv;

    var kd = readCardMetric(/^\s*K\s*\/\s*D(?:\s*ratio)?\b/i, /K\s*\/\s*D(?:\s*ratio)?\s*[:\-]?\s*(\d\.\d{1,2})/i, 0.15, 4.00, false);
    if (kd !== null) out.kd = kd;

    var adr = readCardMetric(/^\s*(?:ADR|Damage\s*\/\s*Round|DPR)\b/i, /(?:ADR|Damage\s*\/\s*Round|DPR)\s*[:\-]?\s*(\d{2,3}(?:\.\d)?)/i, 20, 165, true);
    if (adr !== null) out.adr = adr;

    var hs = readCardMetric(/^\s*(?:HS\s*%?|Headshot\s*(?:%|rate|ratio)?)\b/i, /(?:HS\s*%?|Headshot\s*(?:%|rate|ratio)?)\s*[:\-]?\s*(\d{1,3}(?:\.\d)?)\s*%/i, 1, 100, false);
    if (hs !== null) out.hsPct = Math.round(hs);

    // Win Rate (CSTracker puts '26.7% Lifetime win rate' before the label)
    var wrHead = bodyClean.match(/(\d{1,3}(?:\.\d)?)\s*%\s*(?:Lifetime\s*)?win\s*rate/i);
    if (wrHead) { var wvh = parseFloat(wrHead[1]); if (wvh >= 1 && wvh <= 100) out.winRate = Number(wvh.toFixed(1)); }
    if (out.winRate === undefined) {
      var wr = readCardMetric(/\b(?:Win\s*Rate|WR)\b/i, /(?:Win\s*Rate|WR)\s*[:\-]?\s*(\d{1,3}(?:\.\d)?)\s*%/i, 1, 100, false);
      if (wr !== null) out.winRate = Number(wr.toFixed(1));
    }

    // Matches count
    var mHead = bodyClean.match(/(\d{1,2}[,\s]\d{3}|\d{1,5})\s*(?:Total\s*)?Matches\b/i);
    if (mHead) { var mvh = parseInt(mHead[1].replace(/[,\s]/g, ''), 10); if (mvh >= 1 && mvh <= 25000) out.matches = mvh; }
    if (out.matches === undefined) {
      var mm = readCardMetric(/^\s*(?:Total\s*)?(?:Matches|Games)\b/i, /(?:Matches|Games)\s*[:\-]?\s*(\d{1,2}[,\s]\d{3}|\d{1,5})/i, 1, 25000, true);
      if (mm !== null) out.matches = mm;
    }

    // Premier (card-scoped only)
    var prem = readCardMetric(/\b(?:Premier|CS\s*Rating)\b/i, /(?:Premier|CS\s*Rating)[^0-9]{0,18}(\d{1,2}[,\s]\d{3}|\d{4,5})/i, 1000, 45000, true);
    if (prem !== null && validPrem(prem)) out.premier = prem;
    var pPrem = readCardMetric(/\b(?:Peak|Highest|Max)\s*(?:Premier|CS\s*Rating)\b/i, /(\d{1,2}[,\s]\d{3}|\d{4,5})/, 1000, 45000, true);
    if (pPrem !== null && validPrem(pPrem)) out.peakPremier = pPrem;

    // FACEIT ELO & Level (NEVER parse CS2 XP Lvl X/40 or Top 10%!)
    var fElo = readCardMetric(/\bFACEIT\b/i, /\bELO[^0-9]{0,10}(\d{3,4})\b/i, 300, 5500, true);
    if (fElo === null) {
      var feMatch = bodyClean.match(/FACEIT[^0-9]{0,20}(\d{3,4})\s*ELO/i) || bodyClean.match(/FACEIT\s*ELO[^0-9]{0,10}(\d{3,4})\b/i);
      if (feMatch) { var fev = parseInt(feMatch[1], 10); if (fev >= 300 && fev <= 5500) fElo = fev; }
    }
    if (fElo !== null) {
      out.faceitElo = fElo;
      out.faceitLevel = eloToFcLv(fElo);
    } else {
      var fLv = readCardMetric(/\bFACEIT\b/i, /FACEIT\s*(?:LVL|Level)\s*[:\-]?\s*(10|[1-9])\b/i, 1, 10, true);
      if (fLv !== null) out.faceitLevel = fLv;
    }

    // Leetify Rating (only if explicitly labeled)
    var lr = readCardMetric(/\bLeetify(?:\s*Rating)?\b/i, /Leetify(?:\s*Rating)?[^0-9+\-]{0,12}([+\-]?\d{1,2}(?:\.\d{1,2})?)/i, -15, 15, false);
    if (lr !== null) out.leetifyRating = lr;

    var hasNoBan = /\b(?:0|no)\s+(?:vac|game|faceit)?\s*bans?\b/i.test(bodyClean);
    if (!hasNoBan && /\b(?:VAC\s*BANNED|VAC\s*BAN|GAME\s*BAN|FACEIT\s*BAN(?:NED)?)\b/i.test(bodyClean)) out.banned = true;

    // When reading csst.at (aggregator), also parse embedded sub-cards for CSTracker & SCOPE.GG
    if (mode === 'csstat') {
      function parseSubSite(labelRe) {
        var nodes = document.querySelectorAll('section, article, div');
        for (var i = 0; i < nodes.length; i++) {
          var el = nodes[i];
          var raw = (el.innerText || '').trim();
          if (!raw || raw.length < 18 || raw.length > 520) continue;
          if (!labelRe.test(raw)) continue;
          if (el.querySelectorAll('div').length > 18) continue;
          var cl = cleanNoise(raw);
          var sub = {};
          var skd = cl.match(/K\s*\/\s*D(?:\s*ratio)?[^0-9]{0,10}(\d\.\d{1,2})/i);
          if (skd) { var v1 = parseFloat(skd[1]); if (v1 >= 0.15 && v1 <= 4.0) sub.kd = v1; }
          var swr = cl.match(/(?:Win\s*Rate|WR)[^0-9]{0,10}(\d{1,3}(?:\.\d)?)\s*%/i);
          if (swr) { var v2 = parseFloat(swr[1]); if (v2 >= 1 && v2 <= 100) sub.winRate = Number(v2.toFixed(1)); }
          var shs = cl.match(/(?:HS|Headshot)[^0-9]{0,10}(\d{1,3}(?:\.\d)?)\s*%/i);
          if (shs) { var v3 = parseFloat(shs[1]); if (v3 >= 1 && v3 <= 100) sub.hsPct = Math.round(v3); }
          var sadr = cl.match(/(?:\bADR\b|DPR)[^0-9]{0,10}(\d{2,3}(?:\.\d)?)/i);
          if (sadr) { var v4 = Math.round(parseFloat(sadr[1])); if (v4 >= 20 && v4 <= 165) sub.adr = v4; }
          var shltv = cl.match(/(?:HLTV(?:\s*rating)?|Rating)[^0-9]{0,10}(\d\.\d{2})/i);
          if (shltv) { var v5 = parseFloat(shltv[1]); if (v5 >= 0.30 && v5 <= 2.50) sub.hltvRating = v5; }
          var sp = cl.match(/(?:Premier|CS\s*Rating)[^0-9]{0,14}(\d{1,2}[,\s]\d{3}|\d{4,5})/i);
          if (sp) { var v6 = parseInt(sp[1].replace(/[,\s]/g, ''), 10); if (validPrem(v6)) sub.premier = v6; }
          var sfe = cl.match(/\bELO[^0-9]{0,10}(\d{3,4})\b/i);
          if (sfe) { var v7 = parseInt(sfe[1], 10); if (v7 >= 300 && v7 <= 5500) { sub.faceitElo = v7; sub.faceitLevel = eloToFcLv(v7); } }
          if (Object.keys(sub).length >= 1) return sub;
        }
        return null;
      }
      var subCt = parseSubSite(/cstracker/i);
      if (subCt) out.sub_cstracker = subCt;
      var subSc = parseSubSite(/scope\.gg|\bscope\b/i);
      if (subSc) out.sub_scope = subSc;
    }

    return JSON.stringify(out);
  } catch (e) { return '{}'; }
})();";
        }

        private void MergeExternalProfileData(string sid, string sourceKey, string sourceLabel, string curUrl, Dictionary<string, object> ext)
        {
            if (string.IsNullOrEmpty(sid) || ext == null || ext.Count == 0) return;

            Dictionary<string, object> subCt = ext.ContainsKey("sub_cstracker") ? ext["sub_cstracker"] as Dictionary<string, object> : null;
            Dictionary<string, object> subSc = ext.ContainsKey("sub_scope") ? ext["sub_scope"] as Dictionary<string, object> : null;
            ext.Remove("sub_cstracker");
            ext.Remove("sub_scope");

            string nowIso = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            ext["v"] = EXT_SCHEMA_VERSION;
            ext["source"] = sourceLabel;
            ext["url"] = curUrl;
            ext["fetchedAt"] = nowIso;

            Dictionary<string, object> merged = null;
            lock (cacheLock)
            {
                if (profileCache.ContainsKey(sid) && profileCache[sid] is Dictionary<string, object>)
                    merged = new Dictionary<string, object>((Dictionary<string, object>)profileCache[sid]);
                else
                    merged = new Dictionary<string, object> { { "steam64_id", sid } };

                Dictionary<string, object> extMap = (merged.ContainsKey("extSources") && merged["extSources"] is Dictionary<string, object>)
                    ? new Dictionary<string, object>((Dictionary<string, object>)merged["extSources"])
                    : new Dictionary<string, object>();

                extMap[sourceKey] = ext;

                // If csst.at included sub-source summaries, populate them without overwriting direct fresher reads
                if (subCt != null && subCt.Count > 0)
                {
                    Dictionary<string, object> prevCt = extMap.ContainsKey("cstracker") ? extMap["cstracker"] as Dictionary<string, object> : null;
                    if (prevCt == null || GetInt(prevCt, "v", 0) < EXT_SCHEMA_VERSION || GetStr(prevCt, "via") == "csst.at")
                    {
                        subCt["v"] = EXT_SCHEMA_VERSION;
                        subCt["source"] = "CSTracker";
                        subCt["via"] = "csst.at";
                        subCt["fetchedAt"] = nowIso;
                        extMap["cstracker"] = subCt;
                    }
                }
                if (subSc != null && subSc.Count > 0)
                {
                    Dictionary<string, object> prevSc = extMap.ContainsKey("scope") ? extMap["scope"] as Dictionary<string, object> : null;
                    if (prevSc == null || GetInt(prevSc, "v", 0) < EXT_SCHEMA_VERSION || GetStr(prevSc, "via") == "csst.at")
                    {
                        subSc["v"] = EXT_SCHEMA_VERSION;
                        subSc["source"] = "SCOPE.GG";
                        subSc["via"] = "csst.at";
                        subSc["fetchedAt"] = nowIso;
                        extMap["scope"] = subSc;
                    }
                }
                merged["extSources"] = extMap;

                // Only fill missing display identity & bans; NEVER pollute merged["ranks"] (keeps Leetify row pure!)
                if (string.IsNullOrEmpty(GetStr(merged, "name")) && ext.ContainsKey("name"))
                    merged["name"] = ext["name"];
                if (ext.ContainsKey("avatar"))
                {
                    string normAv = NormalizeAvatarUrl(GetStr(ext, "avatar"));
                    if (!string.IsNullOrEmpty(normAv))
                    {
                        if (string.IsNullOrEmpty(GetStr(merged, "avatar"))) merged["avatar"] = normAv;
                        if (string.IsNullOrEmpty(GetStr(merged, "steamAvatarUrl"))) merged["steamAvatarUrl"] = normAv;
                    }
                }
                if (GetBool(ext, "banned", false))
                {
                    List<object> bans = new List<object>();
                    if (merged.ContainsKey("bans") && merged["bans"] is object[])
                        bans.AddRange((object[])merged["bans"]);
                    bool already = false;
                    foreach (object b in bans)
                    {
                        Dictionary<string, object> bd = b as Dictionary<string, object>;
                        if (bd != null && string.Equals(GetStr(bd, "platform"), sourceLabel, StringComparison.OrdinalIgnoreCase))
                        { already = true; break; }
                    }
                    if (!already)
                    {
                        bans.Add(new Dictionary<string, object> { { "platform", sourceLabel }, { "ban_type", "Ban" } });
                        merged["bans"] = bans.ToArray();
                    }
                }

                merged.Remove("_private");
                profileCache[sid] = merged;
            }

            SaveDiskCaches();
            PostToDash(new Dictionary<string, object> { { "type", "profileUpdated" }, { "steam64", sid }, { "profile", merged } });
            PostToDash(new Dictionary<string, object> { { "type", "overallProfileLoaded" }, { "steam64", sid }, { "profile", merged } });
            SetStatus("✅ 已從 " + sourceLabel + " 匯入玩家補充資訊");
        }

        private async Task AutoSyncExternalProfileAsync(string sid, bool force)
        {
            if (string.IsNullOrEmpty(sid) || !scraperReady || webScraper == null || webScraper.CoreWebView2 == null) return;
            if (!force)
            {
                DateTime lastTry;
                if (extSyncLastAttemptUtc.TryGetValue(sid, out lastTry) && (DateTime.UtcNow - lastTry).TotalHours < 6)
                    return;
            }
            if (isAutoSyncingExternal) return;
            isAutoSyncingExternal = true;
            extSyncLastAttemptUtc[sid] = DateTime.UtcNow;

            PostToDash(new Dictionary<string, object>
            {
                { "type", "externalSyncStatus" },
                { "steam64", sid },
                { "status", "syncing" },
                { "source", "csst.at" }
            });

            try
            {
                // Wait briefly if Leetify match list scraper is currently active
                int waitLoops = 0;
                while (isScrapingMatchListAU && waitLoops < 6) { await Task.Delay(500); waitLoops++; }
                if (isScrapingMatchListAU)
                {
                    PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "busy" }, { "source", "csst.at" } });
                    return;
                }

                string targetUrl = "https://csst.at/profile/" + sid;
                TaskCompletionSource<bool> navTcs = new TaskCompletionSource<bool>();
                EventHandler<CoreWebView2NavigationCompletedEventArgs> onNav = null;
                onNav = delegate(object s, CoreWebView2NavigationCompletedEventArgs e)
                {
                    navTcs.TrySetResult(e != null && e.IsSuccess);
                };
                webScraper.CoreWebView2.NavigationCompleted += onNav;
                try
                {
                    webScraper.CoreWebView2.Navigate(targetUrl);
                    Task completed = await Task.WhenAny(navTcs.Task, Task.Delay(9000));
                }
                finally
                {
                    try { webScraper.CoreWebView2.NavigationCompleted -= onNav; } catch { }
                }

                await Task.Delay(2200);
                string curUrl = webScraper.CoreWebView2.Source ?? "";
                if (curUrl.IndexOf("csst.at", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "manual_required" }, { "source", "csst.at" } });
                    return;
                }

                string js = BuildExternalExtractorJs("csstat");
                string raw = await webScraper.CoreWebView2.ExecuteScriptAsync(js);
                string unescaped = UnescapeWebViewString(raw);
                Dictionary<string, object> ext = string.IsNullOrEmpty(unescaped) ? null : (jss.DeserializeObject(unescaped) as Dictionary<string, object>);
                if (ext == null || GetBool(ext, "_challenge", false))
                {
                    PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "manual_required" }, { "source", "csst.at" } });
                    return;
                }

                bool hasUseful = ext.ContainsKey("premier") || ext.ContainsKey("faceitElo") || ext.ContainsKey("faceitLevel") ||
                                 ext.ContainsKey("kd") || ext.ContainsKey("winRate") || ext.ContainsKey("hsPct") ||
                                 ext.ContainsKey("adr") || ext.ContainsKey("hltvRating") || ext.ContainsKey("leetifyRating") ||
                                 ext.ContainsKey("matches") || ext.ContainsKey("sub_cstracker") || ext.ContainsKey("sub_scope");
                if (!hasUseful)
                {
                    PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "manual_required" }, { "source", "csst.at" } });
                    return;
                }

                MergeExternalProfileData(sid, "csstat", "csst.at", curUrl, ext);
                PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "synced" }, { "source", "csst.at" } });
            }
            catch
            {
                PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "manual_required" }, { "source", "csst.at" } });
            }
            finally
            {
                isAutoSyncingExternal = false;
            }
        }

        private async Task TryIngestVisibleExternalProfileAsync(string url)
        {
            try
            {
                if (string.IsNullOrEmpty(url) || webLeetify == null || webLeetify.CoreWebView2 == null) return;
                string sourceKey = "";
                string sourceLabel = "";
                string domain = "";
                if (url.IndexOf("csst.at/profile/", StringComparison.OrdinalIgnoreCase) >= 0)
                { sourceKey = "csstat"; sourceLabel = "csst.at"; domain = "csst.at"; }
                else if (url.IndexOf("cstracker.gg/players/", StringComparison.OrdinalIgnoreCase) >= 0)
                { sourceKey = "cstracker"; sourceLabel = "CSTracker"; domain = "cstracker.gg"; }
                else if (url.IndexOf("app.scope.gg/profile/", StringComparison.OrdinalIgnoreCase) >= 0)
                { sourceKey = "scope"; sourceLabel = "SCOPE.GG"; domain = "scope.gg"; }
                else return;

                string sid = ExtractSteam64FromText(url);
                if (string.IsNullOrEmpty(sid)) return;

                await Task.Delay(1200);
                if (webLeetify == null || webLeetify.CoreWebView2 == null) return;
                string curUrl = webLeetify.CoreWebView2.Source ?? "";
                if (curUrl.IndexOf(domain, StringComparison.OrdinalIgnoreCase) < 0) return;

                string js = BuildExternalExtractorJs(sourceKey);
                string raw = await webLeetify.CoreWebView2.ExecuteScriptAsync(js);
                string unescaped = UnescapeWebViewString(raw);
                Dictionary<string, object> ext = string.IsNullOrEmpty(unescaped) ? null : (jss.DeserializeObject(unescaped) as Dictionary<string, object>);
                if (ext != null && GetBool(ext, "_challenge", false)) return;

                string[] numKeys = new string[] { "premier", "peakPremier", "faceitLevel", "faceitElo", "kd", "winRate", "hsPct", "adr", "hltvRating", "leetifyRating", "matches" };
                int numCnt = 0;
                if (ext != null)
                {
                    foreach (string nk in numKeys) if (ext.ContainsKey(nk)) numCnt++;
                }

                if (numCnt < 2)
                {
                    await Task.Delay(1800);
                    if (webLeetify == null || webLeetify.CoreWebView2 == null) return;
                    curUrl = webLeetify.CoreWebView2.Source ?? "";
                    if (curUrl.IndexOf(domain, StringComparison.OrdinalIgnoreCase) < 0) return;
                    raw = await webLeetify.CoreWebView2.ExecuteScriptAsync(js);
                    unescaped = UnescapeWebViewString(raw);
                    Dictionary<string, object> ext2 = string.IsNullOrEmpty(unescaped) ? null : (jss.DeserializeObject(unescaped) as Dictionary<string, object>);
                    if (ext2 != null && GetBool(ext2, "_challenge", false)) return;
                    if (ext2 != null && ext2.Count >= (ext == null ? 0 : ext.Count)) ext = ext2;
                }

                if (ext == null || ext.Count == 0) return;
                bool hasUseful = ext.ContainsKey("name") || ext.ContainsKey("avatar") || ext.ContainsKey("premier") ||
                                 ext.ContainsKey("peakPremier") || ext.ContainsKey("faceitLevel") || ext.ContainsKey("faceitElo") ||
                                 ext.ContainsKey("kd") || ext.ContainsKey("winRate") || ext.ContainsKey("hsPct") ||
                                 ext.ContainsKey("adr") || ext.ContainsKey("hltvRating") || ext.ContainsKey("leetifyRating") ||
                                 ext.ContainsKey("matches") || ext.ContainsKey("banned") ||
                                 ext.ContainsKey("sub_cstracker") || ext.ContainsKey("sub_scope");
                if (!hasUseful) return;

                MergeExternalProfileData(sid, sourceKey, sourceLabel, curUrl, ext);
                PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "synced" }, { "source", sourceLabel } });
            }
            catch { }
        }

        private static string ExtractSteam64FromText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            Match m = Regex.Match(text, @"7656119\d{10}");
            if (m.Success) return m.Value;
            Match mScope = Regex.Match(text, @"app\.scope\.gg/profile/(\d{5,10})", RegexOptions.IgnoreCase);
            if (mScope.Success)
            {
                long accId;
                if (long.TryParse(mScope.Groups[1].Value, out accId) && accId > 0)
                    return (76561197960265728L + accId).ToString();
            }
            return "";
        }
    }
}
