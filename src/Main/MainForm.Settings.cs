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


        private void EnsureDefaultPrefsFile()
        {
            try
            {
                if (!File.Exists(prefsPath))
                {
                    string defJson = "{\"themeMode\":\"dark\",\"accent1\":\"#2962ff\",\"glassBg\":\"#0b1120\",\"lang\":\"zh\",\"autoSync\":true,\"syncIntervalMin\":15,\"autoUpdate\":false,\"splash\":{\"mode\":\"bw\",\"duration\":3000,\"url\":\"\",\"fileName\":\"\"}}";
                    WriteAllTextAtomic(prefsPath, defJson, new UTF8Encoding(false));
                }
            }
            catch (Exception ex) { LogError("EnsureDefaultPrefsFile", ex); }
        }

        public static string ProtectApiKeyDpapi(string plainKey)
        {
            if (string.IsNullOrEmpty(plainKey)) return "";
            byte[] raw = Encoding.UTF8.GetBytes(plainKey);
            byte[] enc = ProtectedData.Protect(raw, DpapiEntropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(enc);
        }

        public static string UnprotectApiKeyDpapi(string protectedBase64)
        {
            if (string.IsNullOrEmpty(protectedBase64)) return "";
            byte[] enc = Convert.FromBase64String(protectedBase64);
            byte[] raw = ProtectedData.Unprotect(enc, DpapiEntropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(raw);
        }

        private void LoadSession()
        {
            bool shouldSave = false;
            try
            {
                string tagPath = Path.Combine(appDir, ".update_applied_tag");
                if (File.Exists(tagPath))
                {
                    try
                    {
                        string applied = File.ReadAllText(tagPath, Encoding.UTF8).Trim();
                        if (!string.IsNullOrEmpty(applied)) { lastUpdateSha = applied; shouldSave = true; }
                        File.Delete(tagPath);
                    }
                    catch (Exception tex) { LogError("LoadSession.UpdateTag", tex); }
                }

                if (!File.Exists(sessionPath)) return;
                Dictionary<string, object> d = jss.DeserializeObject(File.ReadAllText(sessionPath, Encoding.UTF8)) as Dictionary<string, object>;
                if (d == null) return;
                currentSteam64 = GetStr(d, "steam64");
                currentUserName = GetStr(d, "userName");
                string prot = GetStr(d, "apiKeyProtected");
                string legacyPlain = GetStr(d, "apiKey");
                if (!string.IsNullOrEmpty(prot))
                {
                    try
                    {
                        currentApiKey = UnprotectApiKeyDpapi(prot);
                        apiKeyProtectedCache = prot;
                        lastApiKeyResult = "ok";
                    }
                    catch (Exception dex)
                    {
                        LogError("LoadSession.UnprotectApiKey", dex);
                        currentApiKey = "";
                        apiKeyProtectedCache = prot;
                        lastApiKeyResult = "decrypt_failed";
                    }
                }
                else if (!string.IsNullOrEmpty(legacyPlain))
                {
                    string kHash = ComputeTextSha256Hex(legacyPlain.Trim());
                    if (LegacyDefaultKeySha256.Contains(kHash))
                    {
                        currentApiKey = "";
                        apiKeyProtectedCache = "";
                        lastApiKeyResult = "ok";
                        shouldSave = true;
                    }
                    else
                    {
                        try
                        {
                            string enc = ProtectApiKeyDpapi(legacyPlain.Trim());
                            if (UnprotectApiKeyDpapi(enc) != legacyPlain.Trim())
                                throw new CryptographicException("DPAPI migration verification mismatch");
                            currentApiKey = legacyPlain.Trim();
                            apiKeyProtectedCache = enc;
                            lastApiKeyResult = "migrated";
                            shouldSave = true;
                        }
                        catch (Exception mex)
                        {
                            LogError("LoadSession.MigrateApiKey", mex);
                            // Keep original session.json intact on migration failure!
                            currentApiKey = "";
                            apiKeyProtectedCache = "";
                            lastApiKeyResult = "migration_failed";
                            shouldSave = false;
                        }
                    }
                }
                string lg = GetStr(d, "lang");
                if (!string.IsNullOrEmpty(lg)) currentLang = lg;
                autoUpdateEnabled = BETA_DEV_DISABLE_AUTO_UPDATE ? false : GetBool(d, "autoUpdate", false);
                string savedSha = GetStr(d, "lastUpdateSha");
                if (!string.IsNullOrEmpty(savedSha) && string.IsNullOrEmpty(lastUpdateSha)) lastUpdateSha = savedSha;
                minimizeToTray = GetBool(d, "minimizeToTray", false);
                matchNotifyEnabled = GetBool(d, "matchNotifyEnabled", true);
                gsiAuthToken = GetStr(d, "gsiAuthToken");
                if (string.IsNullOrEmpty(gsiAuthToken)) { gsiAuthToken = Guid.NewGuid().ToString("N"); shouldSave = true; }
                long savedRlUnix = GetLong(d, "rateLimitUntilUnix", 0);
                DateTime restoredRl = ResolvePersistedCooldownUntilUtc(savedRlUnix, DateTime.UtcNow);
                if (restoredRl > DateTime.UtcNow)
                {
                    rateLimitUntilUtc = restoredRl;
                    consecutive429Count = Math.Max(0, Math.Min(10, GetInt(d, "consecutive429Count", 0)));
                }
            }
            catch (Exception ex) { LogError("LoadSession", ex); }
            if (string.IsNullOrEmpty(gsiAuthToken)) { gsiAuthToken = Guid.NewGuid().ToString("N"); shouldSave = true; }
            if (shouldSave && lastApiKeyResult != "migration_failed") SaveSession();
        }

        private bool SaveSession()
        {
            try
            {
                Dictionary<string, object> d = new Dictionary<string, object>
                {
                    { "steam64", currentSteam64 },
                    { "userName", currentUserName },
                    { "lang", currentLang },
                    { "autoUpdate", autoUpdateEnabled },
                    { "lastUpdateSha", lastUpdateSha },
                    { "minimizeToTray", minimizeToTray },
                    { "matchNotifyEnabled", matchNotifyEnabled },
                    { "gsiAuthToken", gsiAuthToken ?? "" },
                    { "rateLimitUntilUnix", rateLimitUntilUtc > DateTime.UtcNow ? new DateTimeOffset(rateLimitUntilUtc).ToUnixTimeSeconds() : 0L },
                    { "consecutive429Count", rateLimitUntilUtc > DateTime.UtcNow ? consecutive429Count : 0 }
                };
                if (!string.IsNullOrEmpty(apiKeyProtectedCache))
                    d["apiKeyProtected"] = apiKeyProtectedCache;
                WriteAllTextAtomic(sessionPath, jss.Serialize(d), Encoding.UTF8);
                return true;
            }
            catch (Exception ex)
            {
                LogError("SaveSession", ex);
                return false;
            }
        }
    }
}
