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


        public static bool IsAvatarCacheEntryFresh(long tsSec, long nowSec, long ttlSec)
        {
            return tsSec > 0 && ttlSec > 0 && (nowSec - tsSec) >= 0 && (nowSec - tsSec) < ttlSec;
        }

        private static void WriteAllTextAtomic(string path, string content, Encoding encoding)
        {
            string tmpPath = path + ".tmp." + Process.GetCurrentProcess().Id + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(tmpPath, content, encoding);
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(tmpPath, path, null, true);
                    }
                    catch
                    {
                        File.Delete(path);
                        File.Move(tmpPath, path);
                    }
                }
                else
                {
                    File.Move(tmpPath, path);
                }
            }
            catch
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                throw;
            }
        }

        private bool IsProfileCacheFresh(string sid)
        {
            Dictionary<string, object> cached = GetCachedProfile(sid);
            if (cached == null) return false;
            long ts = GetLong(cached, "_cachedAt", 0);
            if (ts <= 0) return false;
            long age = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - ts;
            if (ProfileHasAU(cached)) return age < PROFILE_CACHE_TTL_SEC;
            return age < PRIVATE_PROFILE_TTL_SEC;
        }

        private List<object> FindLocalSharedMatchesForPlayer(string sid)
        {
            List<object> foundFull = new List<object>();
            List<object> foundPartial = new List<object>();
            if (string.IsNullOrEmpty(sid)) return foundFull;

            List<Dictionary<string, object>> pool = new List<Dictionary<string, object>>();
            Dictionary<string, int> idToIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            Action<Dictionary<string, object>> addCandidate = delegate(Dictionary<string, object> m)
            {
                if (m == null) return;
                object[] stNew = GetMatchStatsArray(m);
                int newLen = stNew != null ? stNew.Length : 0;
                string mid = GetMatchId(m);
                if (!string.IsNullOrEmpty(mid))
                {
                    if (idToIndex.ContainsKey(mid))
                    {
                        int existingIdx = idToIndex[mid];
                        object[] stOld = GetMatchStatsArray(pool[existingIdx]);
                        int oldLen = stOld != null ? stOld.Length : 0;
                        if (newLen > oldLen)
                        {
                            pool[existingIdx] = m;
                        }
                        return;
                    }
                    idToIndex[mid] = pool.Count;
                }
                pool.Add(m);
            };

            lock (cacheLock)
            {
                foreach (Dictionary<string, object> cm in matchCache.Values)
                {
                    addCandidate(cm);
                }
            }
            if (currentMatches != null)
            {
                for (int i = 0; i < currentMatches.Count; i++)
                {
                    addCandidate(currentMatches[i] as Dictionary<string, object>);
                }
            }

            for (int i = 0; i < pool.Count; i++)
            {
                Dictionary<string, object> m = pool[i];
                object[] stats = GetMatchStatsArray(m);
                if (stats == null || stats.Length == 0) continue;
                bool matched = false;
                for (int j = 0; j < stats.Length; j++)
                {
                    Dictionary<string, object> p = stats[j] as Dictionary<string, object>;
                    if (p == null) continue;
                    string psid = GetStr(p, "steam64_id");
                    if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                    if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam_id");
                    if (string.Equals(psid, sid, StringComparison.OrdinalIgnoreCase))
                    {
                        matched = true;
                        break;
                    }
                }
                if (matched)
                {
                    if (IsFullMatchRoster(m)) foundFull.Add(m);
                    else foundPartial.Add(m);
                }
            }

            Comparison<object> sortByDateDesc = delegate(object a, object b)
            {
                Dictionary<string, object> da = a as Dictionary<string, object>;
                Dictionary<string, object> db = b as Dictionary<string, object>;
                string fa = GetStr(da, "finished_at");
                if (string.IsNullOrEmpty(fa)) fa = GetStr(da, "finishedAt");
                if (string.IsNullOrEmpty(fa)) fa = GetStr(da, "game_finished_at");
                string fb = GetStr(db, "finished_at");
                if (string.IsNullOrEmpty(fb)) fb = GetStr(db, "finishedAt");
                if (string.IsNullOrEmpty(fb)) fb = GetStr(db, "game_finished_at");
                if (string.IsNullOrEmpty(fa) && string.IsNullOrEmpty(fb)) return 0;
                if (string.IsNullOrEmpty(fa)) return 1;
                if (string.IsNullOrEmpty(fb)) return -1;
                return string.Compare(fb, fa, StringComparison.Ordinal);
            };

            if (foundFull.Count > 0)
            {
                foundFull.Sort(sortByDateDesc);
                return foundFull;
            }
            foundPartial.Sort(sortByDateDesc);
            return foundPartial;
        }

        private void MergeIntoProfileCache(string sid, Dictionary<string, object> incoming, bool markScraped)
        {
            lock (cacheLock)
            {
                Dictionary<string, object> cur = profileCache.ContainsKey(sid) ? profileCache[sid] : new Dictionary<string, object>();
                MergeDictionaries(cur, incoming);
                cur.Remove("_private");
                if (markScraped) cur["_scraped"] = true;
                cur["_cachedAt"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                profileCache[sid] = cur;
            }
        }

        private void MergeDictionaries(Dictionary<string, object> target, Dictionary<string, object> src)
        {
            if (target == null || src == null) return;
            foreach (var kv in src)
            {
                if (kv.Value == null) continue;
                Dictionary<string, object> srcSub = kv.Value as Dictionary<string, object>;
                Dictionary<string, object> tgtSub = target.ContainsKey(kv.Key) ? target[kv.Key] as Dictionary<string, object> : null;
                if (srcSub != null && tgtSub != null)
                    MergeDictionaries(tgtSub, srcSub);
                else
                    target[kv.Key] = kv.Value;
            }
        }

        private Dictionary<string, object> GetCachedProfile(string sid)
        {
            lock (cacheLock)
            {
                return profileCache.ContainsKey(sid) ? profileCache[sid] : null;
            }
        }

        private void LoadDiskCaches()
        {
            try
            {
                if (File.Exists(profileCachePath))
                {
                    Dictionary<string, object> d = jss.DeserializeObject(File.ReadAllText(profileCachePath, Encoding.UTF8)) as Dictionary<string, object>;
                    if (d != null)
                    {
                        foreach (var kv in d)
                        {
                            Dictionary<string, object> val = kv.Value as Dictionary<string, object>;
                            if (val != null)
                            {
                                SanitizeLegacyExternalProfilePollution(val);
                                profileCache[kv.Key] = val;
                            }
                        }
                    }
                }
                if (File.Exists(matchCachePath))
                {
                    Dictionary<string, object> d = jss.DeserializeObject(File.ReadAllText(matchCachePath, Encoding.UTF8)) as Dictionary<string, object>;
                    if (d != null)
                    {
                        foreach (var kv in d)
                        {
                            Dictionary<string, object> val = kv.Value as Dictionary<string, object>;
                            if (val != null) matchCache[kv.Key] = val;
                        }
                    }
                }
                if (File.Exists(matchHistoryAUCachePath))
                {
                    Dictionary<string, object> d = jss.DeserializeObject(File.ReadAllText(matchHistoryAUCachePath, Encoding.UTF8)) as Dictionary<string, object>;
                    if (d != null)
                    {
                        foreach (var kv in d)
                        {
                            Dictionary<string, object> val = kv.Value as Dictionary<string, object>;
                            if (val != null) matchHistoryAU[kv.Key] = val;
                        }
                    }
                }
                if (File.Exists(avatarCachePath))
                {
                    Dictionary<string, object> d = jss.DeserializeObject(File.ReadAllText(avatarCachePath, Encoding.UTF8)) as Dictionary<string, object>;
                    if (d != null)
                    {
                        foreach (var kv in d)
                        {
                            Dictionary<string, object> val = kv.Value as Dictionary<string, object>;
                            if (val != null) avatarCache[kv.Key] = val;
                        }
                    }
                }
            }
            catch (Exception ex) { LogError("LoadDiskCaches", ex); }
        }

        private void SaveDiskCaches()
        {
            try
            {
                lock (cacheLock)
                {
                    // G3: LRU / size caps so disk caches never grow unbounded
                    if (matchCache.Count > MAX_MATCH_CACHE)
                    {
                        List<string> keep = matchCache.OrderByDescending(kv => ParseMatchSortTime(kv.Value))
                            .Take(MAX_MATCH_CACHE).Select(kv => kv.Key).ToList();
                        HashSet<string> keepSet = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase);
                        List<string> drop = matchCache.Keys.Where(k => !keepSet.Contains(k)).ToList();
                        foreach (string dk in drop) matchCache.Remove(dk);
                    }
                    if (profileCache.Count > MAX_PROFILE_CACHE)
                    {
                        List<string> dropP = profileCache.Keys
                            .Where(k => !string.Equals(k, currentSteam64, StringComparison.OrdinalIgnoreCase))
                            .Take(profileCache.Count - MAX_PROFILE_CACHE).ToList();
                        foreach (string dk in dropP) profileCache.Remove(dk);
                    }
                    WriteAllTextAtomic(profileCachePath, jss.Serialize(profileCache), Encoding.UTF8);
                    WriteAllTextAtomic(matchCachePath, jss.Serialize(matchCache), Encoding.UTF8);
                    WriteAllTextAtomic(matchHistoryAUCachePath, jss.Serialize(matchHistoryAU), Encoding.UTF8);
                    WriteAllTextAtomic(avatarCachePath, jss.Serialize(avatarCache), Encoding.UTF8);
                }
            }
            catch (Exception ex) { LogError("SaveDiskCaches", ex); }
        }
    }
}
