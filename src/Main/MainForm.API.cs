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


        public static int ComputeBackoffSeconds(int consecutive429, int retryAfterSec)
        {
            int[] ladder = new int[] { 60, 120, 300, 600 };
            int idx = Math.Max(0, Math.Min(ladder.Length - 1, consecutive429 - 1));
            int b = ladder[idx];
            if (retryAfterSec > b) b = Math.Min(900, retryAfterSec);
            return b;
        }

        public static bool IsNegativeCachedUrl(DateTime cachedUntilUtc, DateTime nowUtc)
        {
            return cachedUntilUtc > nowUtc;
        }

        public static DateTime ResolvePersistedCooldownUntilUtc(long savedUntilUnixSec, DateTime nowUtc)
        {
            if (savedUntilUnixSec <= 0) return DateTime.MinValue;
            try
            {
                DateTime saved = DateTimeOffset.FromUnixTimeSeconds(savedUntilUnixSec).UtcDateTime;
                if (saved <= nowUtc) return DateTime.MinValue;
                DateTime maxCap = nowUtc.AddMinutes(15);
                return saved > maxCap ? maxCap : saved;
            }
            catch { return DateTime.MinValue; }
        }

        private bool IsUrlNegativelyCached(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            lock (inFlightLock)
            {
                DateTime until;
                if (negativeUrlCacheUtc.TryGetValue(url, out until))
                {
                    if (IsNegativeCachedUrl(until, DateTime.UtcNow)) return true;
                    negativeUrlCacheUtc.Remove(url);
                }
            }
            return false;
        }

        private void MarkUrlNegativeCache(string url, int seconds)
        {
            if (string.IsNullOrEmpty(url)) return;
            lock (inFlightLock)
            {
                negativeUrlCacheUtc[url] = DateTime.UtcNow.AddSeconds(Math.Max(30, seconds));
                if (negativeUrlCacheUtc.Count > 256)
                {
                    DateTime now = DateTime.UtcNow;
                    List<string> expired = negativeUrlCacheUtc.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList();
                    foreach (string k in expired) negativeUrlCacheUtc.Remove(k);
                }
            }
        }

        private Task<string> RunDeduplicatedHttpGetAsync(string keyUrl, Func<Task<string>> factory)
        {
            if (IsUrlNegativelyCached(keyUrl)) return Task.FromResult("");
            Task<string> existing;
            lock (inFlightLock)
            {
                if (inFlightHttpGets.TryGetValue(keyUrl, out existing))
                    return existing;
                Task<string> created = factory();
                inFlightHttpGets[keyUrl] = created;
                created.ContinueWith(_ =>
                {
                    lock (inFlightLock) { inFlightHttpGets.Remove(keyUrl); }
                }, TaskScheduler.Default);
                return created;
            }
        }

        private async Task AcquireRequestBudgetAsync(string source, string label)
        {
            while (true)
            {
                int waitMs = 0;
                lock (budgetLock)
                {
                    DateTime now = DateTime.UtcNow;
                    while (reqWindow.Count > 0 && (now - reqWindow.Peek()).TotalSeconds > 60)
                        reqWindow.Dequeue();
                    if (reqWindow.Count < MAX_REQ_PER_MIN)
                    {
                        reqWindow.Enqueue(now);
                        recentRequestLog.Enqueue(new Dictionary<string, object>
                        {
                            { "ts", DateTime.Now.ToString("HH:mm:ss") },
                            { "source", source ?? "api" },
                            { "label", label ?? "" }
                        });
                        while (recentRequestLog.Count > 10) recentRequestLog.Dequeue();
                        return;
                    }
                    double ageSec = (now - reqWindow.Peek()).TotalSeconds;
                    waitMs = Math.Max(800, Math.Min(5000, (int)((60 - ageSec) * 1000) + 150));
                }
                await Task.Delay(waitMs);
            }
        }

        private int GetRecentRequestCount1m()
        {
            lock (budgetLock)
            {
                DateTime now = DateTime.UtcNow;
                while (reqWindow.Count > 0 && (now - reqWindow.Peek()).TotalSeconds > 60)
                    reqWindow.Dequeue();
                return reqWindow.Count;
            }
        }

        private object[] GetRecentRequestLogSnapshot()
        {
            lock (budgetLock)
            {
                return recentRequestLog.Reverse().Cast<object>().ToArray();
            }
        }

        private bool IsRateLimited(out int remainSec)
        {
            TimeSpan rem = rateLimitUntilUtc - DateTime.UtcNow;
            if (rem.TotalSeconds > 0)
            {
                remainSec = (int)Math.Ceiling(rem.TotalSeconds);
                return true;
            }
            remainSec = 0;
            return false;
        }

        private void TriggerRateLimit(int seconds)
        {
            consecutive429Count = Math.Min(10, consecutive429Count + 1);
            int sec = ComputeBackoffSeconds(consecutive429Count, seconds);
            DateTime until = DateTime.UtcNow.AddSeconds(sec);
            if (until > rateLimitUntilUtc) rateLimitUntilUtc = until;
            SaveSession();
            string msg = "⚠️ Leetify 限流冷卻中（約 " + sec + " 秒，第 " + consecutive429Count + " 次退避），已暫停 API 請求";
            SetStatus(msg);
            PushSyncStateToDash();
            PostToDash(new Dictionary<string, object> { { "type", "scrapeStatus" }, { "text", msg } });
        }

        private static string ComputeFileSha256Hex(string filePath)
        {
            try
            {
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return "";
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] hash = sha.ComputeHash(fs);
                    StringBuilder sb = new StringBuilder(hash.Length * 2);
                    for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }

        private static string ComputeTextSha256Hex(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static bool IsDirectoryWritable(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            string testPath = Path.Combine(dir, ".update_perm_test_" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (FileStream fs = new FileStream(testPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.WriteByte(0);
                }
                File.Delete(testPath);
                return true;
            }
            catch
            {
                try { if (File.Exists(testPath)) File.Delete(testPath); } catch { }
                return false;
            }
        }

        private static string GetLatestReleaseApiUrl()
        {
            return GITHUB_REPO_URL.Replace("github.com/", "api.github.com/repos/") + "/releases/latest";
        }

        private static string GetLatestReleaseZipFallbackUrl()
        {
            return GITHUB_REPO_URL + "/releases/latest/download/aa_Download_This_LeetifyStatsPC.zip";
        }

        private async Task CheckForUpdatesAsync(bool isAuto)
        {
            if (BETA_DEV_DISABLE_AUTO_UPDATE && isAuto)
            {
                PushUpdateStateToDash("beta 3 開發版已停用啟動更新檢查（避免覆蓋本機修改）");
                return;
            }
            if (isCheckingUpdate || isApplyingUpdate) return;
            isCheckingUpdate = true;
            PushUpdateStateToDash("正在檢查 GitHub 最新 Release...");
            if (!isAuto) SetStatus("正在檢查 GitHub 更新...");

            try
            {
                string remoteTag = "";
                string zipUrl = GetLatestReleaseZipFallbackUrl();
                string remoteDashSha = "";
                string remoteExeSha = "";
                string remoteZipSha = "";
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, GetLatestReleaseApiUrl()))
                {
                    req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                    using (HttpResponseMessage resp = await http.SendAsync(req))
                    {
                        if (resp.IsSuccessStatusCode)
                        {
                            string body = await resp.Content.ReadAsStringAsync();
                            Dictionary<string, object> obj = jss.DeserializeObject(body) as Dictionary<string, object>;
                            if (obj != null)
                            {
                                remoteTag = GetStr(obj, "tag_name").Trim();
                                object assetsObj;
                                if (obj.TryGetValue("assets", out assetsObj) && assetsObj is object[])
                                {
                                    foreach (object a in (object[])assetsObj)
                                    {
                                        Dictionary<string, object> am = a as Dictionary<string, object>;
                                        if (am == null) continue;
                                        string aname = GetStr(am, "name");
                                        string aurl = GetStr(am, "browser_download_url");
                                        string adigest = GetStr(am, "digest").Trim();
                                        if (adigest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                                            adigest = adigest.Substring(7).Trim();

                                        if (string.Equals(aname, "dashboard.html", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(adigest))
                                            remoteDashSha = adigest;
                                        else if (string.Equals(aname, "LeetifyStatsPC.exe", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(adigest))
                                            remoteExeSha = adigest;

                                        if (!string.IsNullOrEmpty(aurl) && aname.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                                        {
                                            if (aname.IndexOf("Download_This", StringComparison.OrdinalIgnoreCase) >= 0 || zipUrl == GetLatestReleaseZipFallbackUrl())
                                            {
                                                zipUrl = aurl;
                                                if (!string.IsNullOrEmpty(adigest)) remoteZipSha = adigest;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                isCheckingUpdate = false;
                if (string.IsNullOrEmpty(remoteTag))
                {
                    PushUpdateStateToDash("無法連線至 GitHub 檢查更新（請確認網路狀態）");
                    if (!isAuto) SetStatus("檢查更新失敗");
                    return;
                }

                string localDashSha = ComputeFileSha256Hex(Path.Combine(ResolveWebRootDir(), "dashboard.html"));
                string localExeSha = ComputeFileSha256Hex(Application.ExecutablePath);
                string normRemoteTag = Regex.Replace((remoteTag ?? "").Trim(), @"\.0$", "", RegexOptions.IgnoreCase);
                string normLocalTag = Regex.Replace((APP_VERSION ?? "").Trim(), @"\.0$", "", RegexOptions.IgnoreCase);
                bool tagDiff = !string.Equals(normRemoteTag, normLocalTag, StringComparison.OrdinalIgnoreCase);
                bool dashDiff = !string.IsNullOrEmpty(remoteDashSha) && !string.IsNullOrEmpty(localDashSha) && !string.Equals(remoteDashSha, localDashSha, StringComparison.OrdinalIgnoreCase);
                bool exeDiff = !string.IsNullOrEmpty(remoteExeSha) && !string.IsNullOrEmpty(localExeSha) && !string.Equals(remoteExeSha, localExeSha, StringComparison.OrdinalIgnoreCase);
                bool foundNew = tagDiff || dashDiff || exeDiff;

                string shortHash = !string.IsNullOrEmpty(remoteDashSha) && remoteDashSha.Length >= 7
                    ? remoteDashSha.Substring(0, 7)
                    : (!string.IsNullOrEmpty(remoteExeSha) && remoteExeSha.Length >= 7 ? remoteExeSha.Substring(0, 7) : "");

                pendingRemoteSha = remoteTag;
                pendingBuildId = string.IsNullOrEmpty(shortHash) ? remoteTag : (remoteTag + "-" + shortHash);
                pendingIsHotfix = !tagDiff && foundNew;
                pendingDownloadUrl = zipUrl;
                pendingExpectedDashSha = remoteDashSha;
                pendingExpectedExeSha = remoteExeSha;
                pendingExpectedZipSha = remoteZipSha;
                pendingHasUpdate = foundNew;

                if (foundNew)
                {
                    string lbl = pendingIsHotfix ? (remoteTag + " 熱修更新") : remoteTag;
                    PushUpdateStateToDash("發現 GitHub 新版本（" + lbl + "），點擊即可保留本機資料一鍵升級");
                    SetStatus("發現 GitHub 新版本 " + lbl);
                    if (!BETA_DEV_DISABLE_AUTO_UPDATE && isAuto && autoUpdateEnabled)
                    {
                        await ApplyGitUpdateAsync();
                    }
                }
                else
                {
                    PushUpdateStateToDash("目前已是最新版本（" + remoteTag + "），仍可手動重新同步程式檔");
                    if (!isAuto) SetStatus("檢查完成：目前已是最新版本（" + remoteTag + "）");
                }
            }
            catch (Exception ex)
            {
                isCheckingUpdate = false;
                PushUpdateStateToDash("檢查更新失敗：" + ex.Message);
                if (!isAuto) SetStatus("檢查更新失敗");
            }
        }

        public static bool VerifyUpdatePackage(string zipPath, string verifyDir, string expectedZipSha, string expectedExeSha, string expectedDashSha, out string errorCode)
        {
            errorCode = "";
            if (string.IsNullOrEmpty(expectedZipSha) || string.IsNullOrEmpty(expectedExeSha) || string.IsNullOrEmpty(expectedDashSha))
            {
                errorCode = "missing_digest";
                return false;
            }
            if (!File.Exists(zipPath))
            {
                errorCode = "zip_digest_mismatch";
                return false;
            }
            string actualZipSha = ComputeFileSha256Hex(zipPath);
            if (!string.Equals(actualZipSha, expectedZipSha, StringComparison.OrdinalIgnoreCase))
            {
                errorCode = "zip_digest_mismatch";
                return false;
            }
            try
            {
                if (Directory.Exists(verifyDir)) Directory.Delete(verifyDir, true);
                ZipFile.ExtractToDirectory(zipPath, verifyDir);
                string[] exeMatches = Directory.GetFiles(verifyDir, "LeetifyStatsPC.exe", SearchOption.AllDirectories);
                string[] dashMatches = Directory.GetFiles(verifyDir, "dashboard.html", SearchOption.AllDirectories);
                if (exeMatches.Length == 0 || dashMatches.Length == 0)
                {
                    try { if (Directory.Exists(verifyDir)) Directory.Delete(verifyDir, true); } catch { }
                    errorCode = "file_digest_mismatch";
                    return false;
                }
                string actualExeSha = ComputeFileSha256Hex(exeMatches[0]);
                string actualDashSha = ComputeFileSha256Hex(dashMatches[0]);
                if (!string.Equals(actualExeSha, expectedExeSha, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(actualDashSha, expectedDashSha, StringComparison.OrdinalIgnoreCase))
                {
                    try { if (Directory.Exists(verifyDir)) Directory.Delete(verifyDir, true); } catch { }
                    errorCode = "file_digest_mismatch";
                    return false;
                }
                return true;
            }
            catch
            {
                try { if (Directory.Exists(verifyDir)) Directory.Delete(verifyDir, true); } catch { }
                errorCode = "file_digest_mismatch";
                return false;
            }
        }

        public static string BuildAtomicUpdateScript(int pidToWait, string appDir, string stageDir, string backupDir, string zipPath, string errLogPath, string appliedTag)
        {
            string safeAppDir = (appDir ?? "").TrimEnd('\\').Replace("'", "''");
            string safeStage = (stageDir ?? "").Replace("'", "''");
            string safeBackup = (backupDir ?? "").Replace("'", "''");
            string safeZip = (zipPath ?? "").Replace("'", "''");
            string safeLog = (errLogPath ?? "").Replace("'", "''");
            string safeTag = (appliedTag ?? "").Replace("'", "''");
            string exePath = Path.Combine((appDir ?? "").TrimEnd('\\'), "LeetifyStatsPC.exe").Replace("'", "''");
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Stop'");
            sb.AppendLine("$ProgressPreference = 'SilentlyContinue'");
            sb.AppendLine("$pidToWait = " + pidToWait.ToString());
            sb.AppendLine("$appDir = '" + safeAppDir + "'");
            sb.AppendLine("$stage = '" + safeStage + "'");
            sb.AppendLine("$backup = '" + safeBackup + "'");
            sb.AppendLine("$zipPath = '" + safeZip + "'");
            sb.AppendLine("$errLog = '" + safeLog + "'");
            sb.AppendLine("$appliedTag = '" + safeTag + "'");
            sb.AppendLine("$exePath = '" + exePath + "'");
            sb.AppendLine("$backedUp = New-Object System.Collections.Generic.List[string]");
            sb.AppendLine("try {");
            sb.AppendLine("  if ($pidToWait -gt 0) { Wait-Process -Id $pidToWait -Timeout 20 -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 600 }");
            sb.AppendLine("  if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction SilentlyContinue }");
            sb.AppendLine("  New-Item -ItemType Directory -Force -Path $backup | Out-Null");
            sb.AppendLine("  $allowed = @('LeetifyStatsPC.exe','dashboard.html','app.ico','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll')");
            sb.AppendLine("  foreach ($f in $allowed) {");
            sb.AppendLine("    $dst = Join-Path $appDir $f");
            sb.AppendLine("    if (Test-Path -LiteralPath $dst) {");
            sb.AppendLine("      Copy-Item -LiteralPath $dst -Destination (Join-Path $backup $f) -Force");
            sb.AppendLine("      $backedUp.Add($f)");
            sb.AppendLine("    }");
            sb.AppendLine("  }");
            sb.AppendLine("  foreach ($f in $allowed) {");
            sb.AppendLine("    $found = Get-ChildItem -LiteralPath $stage -Filter $f -Recurse -File | Select-Object -First 1");
            sb.AppendLine("    if ($found) {");
            sb.AppendLine("      Copy-Item -LiteralPath $found.FullName -Destination (Join-Path $appDir $f) -Force");
            sb.AppendLine("    }");
            sb.AppendLine("  }");
            sb.AppendLine("  $srcStage = Join-Path $stage 'src'");
            sb.AppendLine("  if (Test-Path -LiteralPath $srcStage) {");
            sb.AppendLine("    $srcDst = Join-Path $appDir 'src'");
            sb.AppendLine("    New-Item -ItemType Directory -Force -Path $srcDst | Out-Null");
            sb.AppendLine("    Copy-Item -Path (Join-Path $srcStage '*') -Destination $srcDst -Recurse -Force");
            sb.AppendLine("  }");
            sb.AppendLine("  $dashStage = Get-ChildItem -LiteralPath $stage -Filter 'dashboard' -Directory -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1");
            sb.AppendLine("  if ($dashStage) {");
            sb.AppendLine("    $internalUi = Join-Path $appDir '_internal\\ui'");
            sb.AppendLine("    $webRoot = if (Test-Path -LiteralPath $internalUi) { $internalUi } else { $appDir }");
            sb.AppendLine("    $dashDst = Join-Path $webRoot 'dashboard'");
            sb.AppendLine("    $dashBak = Join-Path $backup 'dashboard'");
            sb.AppendLine("    if (Test-Path -LiteralPath $dashDst) { Copy-Item -LiteralPath $dashDst -Destination $dashBak -Recurse -Force -ErrorAction SilentlyContinue }");
            sb.AppendLine("    if (Test-Path -LiteralPath $dashDst) { Remove-Item -LiteralPath $dashDst -Recurse -Force -ErrorAction Stop }");
            sb.AppendLine("    Copy-Item -LiteralPath $dashStage.FullName -Destination $dashDst -Recurse -Force -ErrorAction Stop");
            sb.AppendLine("  }");
            sb.AppendLine("  if ($appliedTag) { [System.IO.File]::WriteAllText((Join-Path $appDir '.update_applied_tag'), $appliedTag, [System.Text.Encoding]::UTF8) }");
            sb.AppendLine("  if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue }");
            sb.AppendLine("  if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction SilentlyContinue }");
            sb.AppendLine("  if ($zipPath -and (Test-Path -LiteralPath $zipPath)) { Remove-Item -LiteralPath $zipPath -Force -ErrorAction SilentlyContinue }");
            sb.AppendLine("  Start-Process -FilePath $exePath -WorkingDirectory $appDir");
            sb.AppendLine("  if ($MyInvocation.MyCommand.Path) { Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue }");
            sb.AppendLine("} catch {");
            sb.AppendLine("  $msg = $_.Exception.Message");
            sb.AppendLine("  foreach ($f in $backedUp) {");
            sb.AppendLine("    try {");
            sb.AppendLine("      $bf = Join-Path $backup $f");
            sb.AppendLine("      if (Test-Path -LiteralPath $bf) { Copy-Item -LiteralPath $bf -Destination (Join-Path $appDir $f) -Force }");
            sb.AppendLine("    } catch {}");
            sb.AppendLine("  }");
            sb.AppendLine("  try {");
            sb.AppendLine("    $dashBak = Join-Path $backup 'dashboard'");
            sb.AppendLine("    if (Test-Path -LiteralPath $dashBak) {");
            sb.AppendLine("      $dashDst = Join-Path $appDir 'dashboard'");
            sb.AppendLine("      if (Test-Path -LiteralPath $dashDst) { Remove-Item -LiteralPath $dashDst -Recurse -Force -ErrorAction SilentlyContinue }");
            sb.AppendLine("      Copy-Item -LiteralPath $dashBak -Destination $dashDst -Recurse -Force -ErrorAction SilentlyContinue");
            sb.AppendLine("    }");
            sb.AppendLine("  } catch {}");
            sb.AppendLine("  try { Remove-Item -LiteralPath (Join-Path $appDir '.update_applied_tag') -Force -ErrorAction SilentlyContinue } catch {}");
            sb.AppendLine("  try { Set-Content -LiteralPath $errLog -Value ('[' + (Get-Date -Format 's') + '] ' + $msg) -Encoding UTF8 } catch {}");
            sb.AppendLine("  try { if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue } } catch {}");
            sb.AppendLine("  try { if ($zipPath -and (Test-Path -LiteralPath $zipPath)) { Remove-Item -LiteralPath $zipPath -Force -ErrorAction SilentlyContinue } } catch {}");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private async Task ApplyGitUpdateAsync()
        {
            if (BETA_DEV_DISABLE_AUTO_UPDATE)
            {
                PushUpdateStateToDash("beta 3 開發期間已停用更新覆寫，以避免 GitHub 版本蓋掉本機修改");
                SetStatus("beta 3 開發期間已停用更新覆寫");
                return;
            }
            if (isApplyingUpdate) return;
            isApplyingUpdate = true;
            PushUpdateStateToDash("正在從 GitHub Release 解析並下載最新套件（無需系統管理員或 Git）...");
            SetStatus("正在從 GitHub 下載更新套件...");

            try
            {
                string dlUrl = pendingDownloadUrl;
                if (string.IsNullOrEmpty(dlUrl) || string.IsNullOrEmpty(pendingExpectedDashSha) || string.IsNullOrEmpty(pendingExpectedExeSha) || string.IsNullOrEmpty(pendingExpectedZipSha))
                {
                    try
                    {
                        using (HttpRequestMessage metaReq = new HttpRequestMessage(HttpMethod.Get, GetLatestReleaseApiUrl()))
                        {
                            metaReq.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                            using (HttpResponseMessage metaResp = await http.SendAsync(metaReq))
                            {
                                if (metaResp.IsSuccessStatusCode)
                                {
                                    string metaBody = await metaResp.Content.ReadAsStringAsync();
                                    Dictionary<string, object> metaObj = jss.DeserializeObject(metaBody) as Dictionary<string, object>;
                                    if (metaObj != null)
                                    {
                                        string tag = GetStr(metaObj, "tag_name").Trim();
                                        if (!string.IsNullOrEmpty(tag)) pendingRemoteSha = tag;
                                        object assetsObj;
                                        if (metaObj.TryGetValue("assets", out assetsObj) && assetsObj is object[])
                                        {
                                            foreach (object a in (object[])assetsObj)
                                            {
                                                Dictionary<string, object> am = a as Dictionary<string, object>;
                                                if (am == null) continue;
                                                string aname = GetStr(am, "name");
                                                string aurl = GetStr(am, "browser_download_url");
                                                string adigest = GetStr(am, "digest").Trim();
                                                if (adigest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                                                    adigest = adigest.Substring(7).Trim();

                                                if (string.Equals(aname, "dashboard.html", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(adigest))
                                                    pendingExpectedDashSha = adigest;
                                                else if (string.Equals(aname, "LeetifyStatsPC.exe", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(adigest))
                                                    pendingExpectedExeSha = adigest;

                                                if (!string.IsNullOrEmpty(aurl) && aname.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                                                {
                                                    if (string.IsNullOrEmpty(dlUrl) || aname.IndexOf("Download_This", StringComparison.OrdinalIgnoreCase) >= 0)
                                                    {
                                                        dlUrl = aurl;
                                                        if (!string.IsNullOrEmpty(adigest)) pendingExpectedZipSha = adigest;
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    catch (Exception metaEx) { LogError("ApplyGitUpdateAsync.Meta", metaEx); }
                }
                if (string.IsNullOrEmpty(dlUrl)) dlUrl = GetLatestReleaseZipFallbackUrl();
                pendingDownloadUrl = dlUrl;

                string tick = DateTime.UtcNow.Ticks.ToString();
                string zipPath = Path.Combine(Path.GetTempPath(), "LeetifyStatsPC_Update_" + tick + ".zip");
                string verifyDir = Path.Combine(Path.GetTempPath(), "LeetifyStatsPC_Verify_" + tick);
                string backupDir = Path.Combine(Path.GetTempPath(), "LeetifyStatsPC_Backup_" + tick);

                using (HttpClient dlHttp = new HttpClient())
                {
                    dlHttp.Timeout = TimeSpan.FromSeconds(90);
                    dlHttp.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "LeetifyStatsPC/5.1");
                    using (HttpResponseMessage resp = await dlHttp.GetAsync(dlUrl))
                    {
                        resp.EnsureSuccessStatusCode();
                        byte[] bytes = await resp.Content.ReadAsByteArrayAsync();
                        if (bytes == null || bytes.Length < 10000 || bytes[0] != 0x50 || bytes[1] != 0x4B)
                        {
                            throw new Exception("Downloaded update package is invalid or incomplete.");
                        }
                        File.WriteAllBytes(zipPath, bytes);
                    }
                }

                string verifyCode;
                bool verifyOk = VerifyUpdatePackage(zipPath, verifyDir, pendingExpectedZipSha, pendingExpectedExeSha, pendingExpectedDashSha, out verifyCode);
                if (!verifyOk)
                {
                    LogError("ApplyGitUpdateAsync.Verify", new InvalidDataException("Verification aborted: " + verifyCode));
                    try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
                    try { if (Directory.Exists(verifyDir)) Directory.Delete(verifyDir, true); } catch { }
                    isApplyingUpdate = false;
                    string msgZh = verifyCode == "missing_digest"
                        ? "缺少預期的 SHA-256 雜湊值（ZIP / EXE / HTML），已中止更新並清除暫存檔。"
                        : (verifyCode == "zip_digest_mismatch"
                            ? "更新 ZIP 完整雜湊驗證失敗（解壓前已中止），未覆蓋任何程式檔案。"
                            : "更新檔內部 SHA-256 驗證失敗，已中止更新並清除暫存檔。");
                    string msgEn = verifyCode == "missing_digest"
                        ? "Missing expected SHA-256 digest (ZIP / EXE / HTML). Update aborted and temp files removed."
                        : (verifyCode == "zip_digest_mismatch"
                            ? "Update ZIP SHA-256 mismatch (aborted before extraction). No files were overwritten."
                            : "Extracted update file SHA-256 mismatch. Update aborted and temp files removed.");
                    PushUpdateStateToDash(currentLang == "en" ? msgEn : msgZh);
                    SetStatus(currentLang == "en" ? "Update aborted (SHA-256 verification failed)" : "更新已中止（SHA-256 驗證失敗）");
                    return;
                }

                SaveSession();
                SaveDiskCaches();

                bool needsElevation = !IsDirectoryWritable(appDir);
                string psPath = Path.Combine(Path.GetTempPath(), "LeetifyStatsPC_ApplyUpdate_" + tick + ".ps1");
                string errLogPath = Path.Combine(Path.GetTempPath(), "LeetifyStatsPC_update_error.log");
                int myPid = Process.GetCurrentProcess().Id;
                string psScript = BuildAtomicUpdateScript(myPid, appDir, verifyDir, backupDir, zipPath, errLogPath, pendingRemoteSha ?? "");
                File.WriteAllText(psPath, psScript, new UTF8Encoding(false));

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + psPath + "\"";
                if (needsElevation)
                {
                    PushUpdateStateToDash("此資料夾受系統保護，請在授權視窗點擊「是」完成更新...");
                    SetStatus("等待系統管理員授權以套用更新...");
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                }
                else
                {
                    PushUpdateStateToDash("更新套件下載完成，正在保留本機資料並重新啟動...");
                    SetStatus("正在套用更新並重新啟動...");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                }

                try
                {
                    Process.Start(psi);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    try { if (File.Exists(psPath)) File.Delete(psPath); } catch { }
                    try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
                    isApplyingUpdate = false;
                    PushUpdateStateToDash("已取消系統管理員授權，未套用更新");
                    SetStatus("已取消系統管理員授權");
                    return;
                }

                allowRealExit = true;
                Application.Exit();
            }
            catch (Exception ex)
            {
                isApplyingUpdate = false;
                PushUpdateStateToDash("更新失敗：" + ex.Message);
                SetStatus("更新失敗：" + ex.Message);
            }
        }

        private Task<string> HttpGetLeetifyWebPacedAsync(string url)
        {
            return RunDeduplicatedHttpGetAsync("web:" + url, async delegate
            {
                int rem;
                if (IsRateLimited(out rem)) return "";
                await AcquireRequestBudgetAsync("leetify-web", "mini-or-game");
                await apiGate.WaitAsync();
                try
                {
                    if (IsRateLimited(out rem)) return "";

                    double sinceMs = (DateTime.UtcNow - lastApiCallUtc).TotalMilliseconds;
                    if (sinceMs < API_MIN_GAP_MS)
                    {
                        await Task.Delay((int)(API_MIN_GAP_MS - sinceMs));
                    }
                    lastApiCallUtc = DateTime.UtcNow;

                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        req.Headers.TryAddWithoutValidation("Origin", "https://leetify.com");
                        req.Headers.TryAddWithoutValidation("Referer", "https://leetify.com/");
                        if (!string.IsNullOrEmpty(capturedBearerToken))
                        {
                            string tok = capturedBearerToken.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                                ? capturedBearerToken
                                : ("Bearer " + capturedBearerToken);
                            req.Headers.TryAddWithoutValidation("Authorization", tok);
                        }
                        using (HttpResponseMessage resp = await http.SendAsync(req))
                        {
                            int code = (int)resp.StatusCode;
                            if (code == 429)
                            {
                                int retrySec = 60;
                                try
                                {
                                    IEnumerable<string> vals;
                                    if (resp.Headers.TryGetValues("Retry-After", out vals))
                                    {
                                        int parsed;
                                        if (int.TryParse(vals.FirstOrDefault(), out parsed)) retrySec = parsed;
                                    }
                                }
                                catch { }
                                TriggerRateLimit(retrySec);
                                return "";
                            }
                            if (code == 403 || code == 404)
                            {
                                MarkUrlNegativeCache("web:" + url, 300);
                                return "";
                            }
                            if (!resp.IsSuccessStatusCode) return "";
                            consecutive429Count = 0;
                            return await resp.Content.ReadAsStringAsync();
                        }
                    }
                }
                catch (Exception ex) { LogError("HttpGetLeetifyWebPacedAsync", ex); return ""; }
                finally { apiGate.Release(); }
            });
        }

        private Task<string> HttpGetPublicPacedAsync(string url)
        {
            return RunDeduplicatedHttpGetAsync("pub:" + url, async delegate
            {
                int rem;
                if (IsRateLimited(out rem)) return "";
                await AcquireRequestBudgetAsync("leetify-web", "mini-or-game");
                await apiGate.WaitAsync();
                try
                {
                    if (IsRateLimited(out rem)) return "";

                    double sinceMs = (DateTime.UtcNow - lastApiCallUtc).TotalMilliseconds;
                    if (sinceMs < API_MIN_GAP_MS)
                    {
                        await Task.Delay((int)(API_MIN_GAP_MS - sinceMs));
                    }
                    lastApiCallUtc = DateTime.UtcNow;

                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        if (!string.IsNullOrEmpty(currentApiKey))
                            req.Headers.TryAddWithoutValidation("_leetify_key", currentApiKey);
                        using (HttpResponseMessage resp = await http.SendAsync(req))
                        {
                            int code = (int)resp.StatusCode;
                            if (code == 429)
                            {
                                int retrySec = 60;
                                try
                                {
                                    IEnumerable<string> vals;
                                    if (resp.Headers.TryGetValues("Retry-After", out vals))
                                    {
                                        int parsed;
                                        if (int.TryParse(vals.FirstOrDefault(), out parsed)) retrySec = parsed;
                                    }
                                }
                                catch { }
                                TriggerRateLimit(retrySec);
                                return "";
                            }
                            if (code == 401)
                            {
                                lastPublicApiUnauthorized = true;
                                return "";
                            }
                            if (code == 403 || code == 404)
                            {
                                MarkUrlNegativeCache("pub:" + url, 300);
                                return "";
                            }
                            if (!resp.IsSuccessStatusCode) return "";
                            lastPublicApiUnauthorized = false;
                            consecutive429Count = 0;
                            return await resp.Content.ReadAsStringAsync();
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogError("HttpGetPublicPacedAsync", ex);
                    return "";
                }
                finally
                {
                    apiGate.Release();
                }
            });
        }

        private async Task<string> HttpGetInternalAuthedAsync(string url)
        {
            if (string.IsNullOrEmpty(capturedBearerToken)) return "";
            int rem;
            if (IsRateLimited(out rem)) return "";
            await AcquireRequestBudgetAsync("leetify-web", "mini-or-game");
            await apiGate.WaitAsync();
            try
            {
                if (IsRateLimited(out rem)) return "";

                double sinceMs = (DateTime.UtcNow - lastApiCallUtc).TotalMilliseconds;
                if (sinceMs < API_MIN_GAP_MS)
                {
                    await Task.Delay((int)(API_MIN_GAP_MS - sinceMs));
                }
                lastApiCallUtc = DateTime.UtcNow;

                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    string tok = capturedBearerToken.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                        ? capturedBearerToken
                        : ("Bearer " + capturedBearerToken);
                    req.Headers.TryAddWithoutValidation("Authorization", tok);
                    using (HttpResponseMessage resp = await http.SendAsync(req))
                    {
                        if ((int)resp.StatusCode == 429)
                        {
                            int retrySec = 60;
                            try
                            {
                                IEnumerable<string> vals;
                                if (resp.Headers.TryGetValues("Retry-After", out vals))
                                {
                                    int parsed;
                                    if (int.TryParse(vals.FirstOrDefault(), out parsed)) retrySec = parsed;
                                }
                            }
                            catch { }
                            TriggerRateLimit(retrySec);
                            return "";
                        }
                        if ((int)resp.StatusCode == 401)
                        {
                            lastPublicApiUnauthorized = true;
                            return "";
                        }
                        if (!resp.IsSuccessStatusCode) return "";
                        lastPublicApiUnauthorized = false;
                        return await resp.Content.ReadAsStringAsync();
                    }
                }
            }
            catch (Exception ex)
            {
                LogError("HttpGetPublicPacedAsync", ex);
                return "";
            }
            finally
            {
                apiGate.Release();
            }
        }
    }
}
