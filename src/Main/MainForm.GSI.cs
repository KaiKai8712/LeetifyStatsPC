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


        public static bool IsValidGsiAuthToken(Dictionary<string, object> root, string expectedToken)
        {
            if (root == null) return false;
            if (!root.ContainsKey("auth")) return true; // legacy cfg compatibility
            if (string.IsNullOrEmpty(expectedToken)) return true;
            Dictionary<string, object> auth = root["auth"] as Dictionary<string, object>;
            if (auth == null) return false;
            string got = GetStr(auth, "token");
            return string.Equals(got, expectedToken, StringComparison.Ordinal);
        }

        private string DetectCs2CfgDirectory()
        {
            List<string> roots = new List<string>();
            try
            {
                object r1 = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
                if (r1 != null) roots.Add(r1.ToString().Replace('/', '\\'));
            }
            catch { }
            try
            {
                object r2 = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null);
                if (r2 != null) roots.Add(r2.ToString().Replace('/', '\\'));
            }
            catch { }
            try
            {
                object r3 = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath", null);
                if (r3 != null) roots.Add(r3.ToString().Replace('/', '\\'));
            }
            catch { }

            string[] commonDrives = new string[] { "C:", "D:", "E:", "F:", "G:" };
            for (int d = 0; d < commonDrives.Length; d++)
            {
                roots.Add(commonDrives[d] + @"\Program Files (x86)\Steam");
                roots.Add(commonDrives[d] + @"\Steam");
                roots.Add(commonDrives[d] + @"\SteamLibrary");
            }

            HashSet<string> libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < roots.Count; i++)
            {
                string st = (roots[i] ?? "").Trim().TrimEnd('\\');
                if (string.IsNullOrEmpty(st)) continue;
                libraries.Add(st);
                try
                {
                    string vdf = Path.Combine(st, @"steamapps\libraryfolders.vdf");
                    if (File.Exists(vdf))
                    {
                        string content = File.ReadAllText(vdf, Encoding.UTF8);
                        MatchCollection ms = Regex.Matches(content, "\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
                        foreach (Match m in ms)
                        {
                            string lp = m.Groups[1].Value.Replace("\\\\", "\\").Trim().TrimEnd('\\');
                            if (!string.IsNullOrEmpty(lp)) libraries.Add(lp);
                        }
                    }
                }
                catch { }
            }

            foreach (string lib in libraries)
            {
                string cfgDir = Path.Combine(lib, @"steamapps\common\Counter-Strike Global Offensive\game\csgo\cfg");
                if (Directory.Exists(cfgDir)) return cfgDir;
            }
            return "";
        }

        private void PushGsiStatusToDash(string message)
        {
            string cfgDir = DetectCs2CfgDirectory();
            string cfgFile = string.IsNullOrEmpty(cfgDir) ? "" : Path.Combine(cfgDir, "gamestate_integration_leetifystats.cfg");
            bool installed = !string.IsNullOrEmpty(cfgFile) && File.Exists(cfgFile);
            PostToDash(new Dictionary<string, object>
            {
                { "type", "gsiStatus" },
                { "listening", gsiRunning },
                { "port", GSI_PORT },
                { "cfgInstalled", installed },
                { "cfgPath", installed ? cfgFile : cfgDir },
                { "text", currentLang == "en" ? TranslateStatusToEn(message ?? "") : (message ?? "") }
            });
        }

        private void InstallCs2GsiConfig(bool forcePickFolder)
        {
            try
            {
                string cfgDir = forcePickFolder ? "" : DetectCs2CfgDirectory();
                if (string.IsNullOrEmpty(cfgDir))
                {
                    using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                    {
                        fbd.Description = currentLang == "en"
                            ? "Select CS2 cfg folder (...\\Counter-Strike Global Offensive\\game\\csgo\\cfg)"
                            : "請選擇 CS2 的 cfg 資料夾（...\\Counter-Strike Global Offensive\\game\\csgo\\cfg）";
                        if (fbd.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(fbd.SelectedPath))
                        {
                            PushGsiStatusToDash("已取消選擇 CS2 cfg 資料夾");
                            return;
                        }
                        cfgDir = fbd.SelectedPath;
                    }
                }

                string cfgPath = Path.Combine(cfgDir, "gamestate_integration_leetifystats.cfg");
                string cfgContent = BuildGsiConfigContent(GSI_PORT, gsiAuthToken);
                WriteGsiConfigAtomic(cfgPath, cfgContent);
                PushGsiStatusToDash("已成功安裝 CS2 GSI 設定檔（含武器/經濟/炸彈/回合勝敗/驗證 Token）！重開 CS2 後即自動啟用。");
                SetStatus("已安裝 CS2 GSI 設定檔：" + cfgPath);
            }
            catch (Exception ex)
            {
                PushGsiStatusToDash("安裝 CS2 GSI 設定檔失敗：" + ex.Message);
            }
        }

        private static string BuildGsiConfigContent(int port, string authToken)
        {
            string authBlock = !string.IsNullOrEmpty(authToken)
                ? ("  \"auth\"\r\n  {\r\n    \"token\" \"" + authToken + "\"\r\n  }\r\n")
                : "";
            return
                "\"LeetifyStatsPC Official GSI\"\r\n" +
                "{\r\n" +
                "  \"uri\" \"http://127.0.0.1:" + port.ToString() + "/\"\r\n" +
                "  \"timeout\" \"5.0\"\r\n" +
                "  \"buffer\" \"0.1\"\r\n" +
                "  \"throttle\" \"0.4\"\r\n" +
                "  \"heartbeat\" \"20.0\"\r\n" +
                authBlock +
                "  \"data\"\r\n" +
                "  {\r\n" +
                "    \"provider\" \"1\"\r\n" +
                "    \"map\" \"1\"\r\n" +
                "    \"map_round_wins\" \"1\"\r\n" +
                "    \"round\" \"1\"\r\n" +
                "    \"player_id\" \"1\"\r\n" +
                "    \"player_state\" \"1\"\r\n" +
                "    \"player_weapons\" \"1\"\r\n" +
                "    \"player_match_stats\" \"1\"\r\n" +
                "    \"bomb\" \"1\"\r\n" +
                "    \"phase_countdowns\" \"1\"\r\n" +
                "  }\r\n" +
                "}\r\n";
        }

        private static void WriteGsiConfigAtomic(string cfgPath, string content)
        {
            string tmp = cfgPath + ".tmp";
            try
            {
                File.WriteAllText(tmp, content, new UTF8Encoding(false));
                if (File.Exists(cfgPath))
                    File.Replace(tmp, cfgPath, null);
                else
                    File.Move(tmp, cfgPath);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        private void UpgradeExistingGsiConfigIfNeeded()
        {
            try
            {
                string cfgDir = DetectCs2CfgDirectory();
                if (string.IsNullOrEmpty(cfgDir)) return;
                string cfgPath = Path.Combine(cfgDir, "gamestate_integration_leetifystats.cfg");
                if (!File.Exists(cfgPath)) return;
                string cur = File.ReadAllText(cfgPath, Encoding.UTF8);
                Match tm = Regex.Match(cur, "\"token\"\\s+\"([A-Za-z0-9_\\-]{8,128})\"", RegexOptions.IgnoreCase);
                if (tm.Success)
                {
                    string cfgToken = tm.Groups[1].Value;
                    if (!string.Equals(gsiAuthToken, cfgToken, StringComparison.Ordinal))
                    {
                        gsiAuthToken = cfgToken;
                        SaveSession();
                    }
                }
                if (cur.IndexOf("\"player_weapons\"", StringComparison.OrdinalIgnoreCase) < 0 ||
                    cur.IndexOf("\"map_round_wins\"", StringComparison.OrdinalIgnoreCase) < 0 ||
                    cur.IndexOf("\"bomb\"", StringComparison.OrdinalIgnoreCase) < 0 ||
                    cur.IndexOf("\"auth\"", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    WriteGsiConfigAtomic(cfgPath, BuildGsiConfigContent(GSI_PORT, gsiAuthToken));
                    LogError("UpgradeExistingGsiConfigIfNeeded", new Exception("Upgraded CS2 GSI config to include weapons, bomb, round_wins, and auth token."));
                }
            }
            catch (Exception ex) { LogError("UpgradeExistingGsiConfigIfNeeded", ex); }
        }

        private void StartGsiListener()
        {
            if (gsiRunning) return;
            try
            {
                UpgradeExistingGsiConfigIfNeeded();
                gsiCts = new CancellationTokenSource();
                gsiListener = new TcpListener(IPAddress.Loopback, GSI_PORT);
                gsiListener.Start();
                gsiRunning = true;
                CancellationToken ct = gsiCts.Token;
                Task.Run(async delegate { await GsiAcceptLoopAsync(ct); });
            }
            catch
            {
                gsiRunning = false;
            }
        }

        private void StopGsiListener()
        {
            gsiRunning = false;
            try { if (gsiPostMatchCts != null) gsiPostMatchCts.Cancel(); } catch { }
            try { if (gsiCts != null) gsiCts.Cancel(); } catch { }
            try { if (gsiListener != null) gsiListener.Stop(); } catch { }
        }

        private async Task GsiAcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && gsiRunning)
            {
                bool failed = false;
                try
                {
                    TcpClient client = await gsiListener.AcceptTcpClientAsync();
                    var _ = Task.Run(async delegate { await HandleGsiClientAsync(client); });
                }
                catch
                {
                    if (ct.IsCancellationRequested || !gsiRunning) break;
                    failed = true;
                }
                if (failed)
                {
                    try { await Task.Delay(300, ct); } catch { break; }
                }
            }
        }

        private static string ReadAsciiLine(NetworkStream stream)
        {
            MemoryStream ms = new MemoryStream();
            while (true)
            {
                int b = stream.ReadByte();
                if (b < 0) break;
                if (b == '\n') break;
                if (b != '\r') ms.WriteByte((byte)b);
                if (ms.Length > 8192) break;
            }
            return Encoding.ASCII.GetString(ms.ToArray());
        }

        private async Task HandleGsiClientAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 4000;
                    client.SendTimeout = 4000;
                    using (NetworkStream ns = client.GetStream())
                    {
                        string reqLine = ReadAsciiLine(ns);
                        if (string.IsNullOrEmpty(reqLine)) return;

                        int contentLength = 0;
                        bool expectContinue = false;
                        while (true)
                        {
                            string hdr = ReadAsciiLine(ns);
                            if (string.IsNullOrEmpty(hdr)) break;
                            int colon = hdr.IndexOf(':');
                            if (colon > 0)
                            {
                                string k = hdr.Substring(0, colon).Trim();
                                string v = hdr.Substring(colon + 1).Trim();
                                if (string.Equals(k, "Content-Length", StringComparison.OrdinalIgnoreCase))
                                {
                                    int.TryParse(v, out contentLength);
                                }
                                else if (string.Equals(k, "Expect", StringComparison.OrdinalIgnoreCase) &&
                                         v.IndexOf("100-continue", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    expectContinue = true;
                                }
                            }
                        }

                        if (expectContinue)
                        {
                            byte[] cont = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                            await ns.WriteAsync(cont, 0, cont.Length);
                            await ns.FlushAsync();
                        }

                        string body = "";
                        if (contentLength > 0 && contentLength < 1024 * 1024)
                        {
                            byte[] buf = new byte[contentLength];
                            int got = 0;
                            while (got < contentLength)
                            {
                                int n = await ns.ReadAsync(buf, got, contentLength - got);
                                if (n <= 0) break;
                                got += n;
                            }
                            body = Encoding.UTF8.GetString(buf, 0, got);
                        }

                        byte[] respBytes = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: 2\r\nConnection: close\r\n\r\nOK");
                        await ns.WriteAsync(respBytes, 0, respBytes.Length);
                        await ns.FlushAsync();

                        if (!string.IsNullOrEmpty(body))
                        {
                            ProcessGsiPayload(body);
                        }
                    }
                }
                catch (Exception ex) { LogError("HandleGsiClientAsync", ex); }
            }
        }

        public static bool IsGsiSelfPlayer(string providerSid, string playerSid, string fallbackSelfSid)
        {
            string selfSid = !string.IsNullOrEmpty(providerSid) ? providerSid.Trim() : (fallbackSelfSid ?? "").Trim();
            string pSid = (playerSid ?? "").Trim();
            // Strict spectator guard: never treat an unidentified player block as self.
            if (string.IsNullOrEmpty(pSid)) return false;
            if (string.IsNullOrEmpty(selfSid)) return true;
            return string.Equals(selfSid, pSid, StringComparison.OrdinalIgnoreCase);
        }

        private static string FormatGsiWeaponName(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return "";
            string k = rawName.Trim().ToLowerInvariant();
            if (k.StartsWith("weapon_")) k = k.Substring(7);
            switch (k)
            {
                case "ak47": return "AK-47";
                case "m4a1_silencer": return "M4A1-S";
                case "m4a1": return "M4A4";
                case "awp": return "AWP";
                case "ssg08": return "SSG 08";
                case "sg556": return "SG 553";
                case "aug": return "AUG";
                case "famas": return "FAMAS";
                case "galilar": return "Galil AR";
                case "mp9": return "MP9";
                case "mac10": return "MAC-10";
                case "mp7": return "MP7";
                case "mp5sd": return "MP5-SD";
                case "ump45": return "UMP-45";
                case "p90": return "P90";
                case "bizon": return "PP-Bizon";
                case "nova": return "Nova";
                case "xm1014": return "XM1014";
                case "mag7": return "MAG-7";
                case "sawedoff": return "Sawed-Off";
                case "m249": return "M249";
                case "negev": return "Negev";
                case "g3sg1": return "G3SG1";
                case "scar20": return "SCAR-20";
                case "usp_silencer": return "USP-S";
                case "hkp2000": return "P2000";
                case "glock": return "Glock-18";
                case "deagle": return "Desert Eagle";
                case "p250": return "P250";
                case "fiveseven": return "Five-SeveN";
                case "tec9": return "Tec-9";
                case "cz75a": return "CZ75-Auto";
                case "elite": return "Dual Berettas";
                case "revolver": return "R8 Revolver";
                case "smokegrenade": return "Smoke";
                case "flashbang": return "Flash";
                case "hegrenade": return "HE";
                case "molotov": return "Molotov";
                case "incgrenade": return "Incendiary";
                case "decoy": return "Decoy";
                case "c4": return "C4";
                default: return rawName.Replace("weapon_", "").ToUpperInvariant();
            }
        }

        public static Dictionary<string, object> ParseGsiPlayerWeapons(Dictionary<string, object> player)
        {
            string primary = "";
            int primaryAmmo = -1;
            int primaryAmmoReserve = -1;
            string secondary = "";
            string activeWeapon = "";
            List<string> grenades = new List<string>();
            int flashCount = 0;
            bool hasSmoke = false, hasHe = false, hasMolly = false, hasC4 = false;

            Dictionary<string, object> weapons = player != null && player.ContainsKey("weapons") ? player["weapons"] as Dictionary<string, object> : null;
            if (weapons != null)
            {
                foreach (KeyValuePair<string, object> kv in weapons)
                {
                    Dictionary<string, object> w = kv.Value as Dictionary<string, object>;
                    if (w == null) continue;
                    string rawName = GetStr(w, "name");
                    string wType = GetStr(w, "type").ToLowerInvariant();
                    string wState = GetStr(w, "state").ToLowerInvariant();
                    string clean = FormatGsiWeaponName(rawName);
                    if (wState == "active" && !string.IsNullOrEmpty(clean)) activeWeapon = clean;

                    if (wType == "rifle" || wType == "sniperrifle" || wType == "submachine gun" || wType == "shotgun" || wType == "machine gun")
                    {
                        primary = clean;
                        primaryAmmo = GetInt(w, "ammo_clip", -1);
                        primaryAmmoReserve = GetInt(w, "ammo_reserve", -1);
                    }
                    else if (wType == "pistol")
                    {
                        secondary = clean;
                    }
                    else if (wType == "grenade")
                    {
                        int reserve = Math.Max(1, GetInt(w, "ammo_reserve", 1));
                        string lk = rawName.ToLowerInvariant();
                        if (lk.Contains("flashbang"))
                        {
                            flashCount += reserve;
                            for (int fi = 0; fi < reserve; fi++) grenades.Add("Flash");
                        }
                        else if (lk.Contains("smoke")) { hasSmoke = true; grenades.Add("Smoke"); }
                        else if (lk.Contains("hegrenade")) { hasHe = true; grenades.Add("HE"); }
                        else if (lk.Contains("molotov") || lk.Contains("incgrenade")) { hasMolly = true; grenades.Add(clean); }
                        else if (lk.Contains("decoy")) { grenades.Add("Decoy"); }
                    }
                    else if (wType == "c4" || rawName.ToLowerInvariant().Contains("c4"))
                    {
                        hasC4 = true;
                    }
                }
            }

            return new Dictionary<string, object>
            {
                { "primary", primary },
                { "primaryAmmo", primaryAmmo },
                { "primaryAmmoReserve", primaryAmmoReserve },
                { "secondary", secondary },
                { "activeWeapon", activeWeapon },
                { "grenades", grenades.ToArray() },
                { "flashCount", flashCount },
                { "hasSmoke", hasSmoke },
                { "hasHe", hasHe },
                { "hasMolly", hasMolly },
                { "hasC4", hasC4 }
            };
        }

        public static Dictionary<string, object> ComputeGsiBuyAdvice(
            string side, int money, int armor, bool helmet, bool defuseKit,
            int roundNum, int myLossStreak, int enemyLossStreak,
            string ownedPrimary, string ownedSecondary,
            int ownedFlashes, bool ownedSmoke, bool ownedHe, bool ownedMolly)
        {
            string s = (side ?? "").Trim().ToUpperInvariant();
            bool isCt = (s == "CT");
            int clampedLoss = Math.Min(4, Math.Max(0, myLossStreak));
            int clampedEnLoss = Math.Min(4, Math.Max(0, enemyLossStreak));
            int lossBonus = 1400 + clampedLoss * 500;
            int enemyLossBonus = 1400 + clampedEnLoss * 500;
            int fullTarget = isCt ? 4700 : 4100;
            int awpTarget = isCt ? 6200 : 5750;
            int pistolRound = (roundNum == 0 || roundNum == 12) ? 1 : 0;
            bool isHalfEnd = (roundNum == 11 || roundNum == 23);

            string callType = "FULL_ECO";
            string callZh = "純存 ECO";
            string callEn = "FULL ECO";
            string recPrimary = "無（省錢）";
            string recSecondary = isCt ? "USP-S / P2000" : "Glock-18";
            string recGear = "保留經濟";
            List<string> utilList = new List<string>();
            int estCost = 0;
            string reasonZh = "";
            string reasonEn = "";

            if (pistolRound == 1)
            {
                callType = "PISTOL";
                callZh = "手槍局 PISTOL";
                callEn = "PISTOL ROUND";
                recPrimary = isCt ? "無（手槍局）" : "無（手槍局）";
                if (money >= 800)
                {
                    if (isCt)
                    {
                        recSecondary = "USP-S / P2000";
                        recGear = "Kevlar ($650) 或 拆彈器 ($400)";
                        utilList.Add("Smoke ($300) + Flash ($200)");
                        estCost = 650;
                        reasonZh = "手槍局標準配置：防彈衣容錯率高，或由 1 位隊友帶拆彈器＋煙閃守點。";
                        reasonEn = "Standard pistol buy: Kevlar for duel resilience, or 1 anchor picks Defuse Kit + Smoke/Flash.";
                    }
                    else
                    {
                        recSecondary = "Glock-18 / P250 ($300)";
                        recGear = "Kevlar ($650)";
                        utilList.Add("P250 + Smoke + Flash（輔助位）");
                        estCost = 650;
                        reasonZh = "手槍局進攻：多數人選 Kevlar 衝點，1–2 位輔助買煙閃破點。";
                        reasonEn = "Pistol T-side: Kevlar for entry packs, 1-2 supports grab Smoke + Flash for execs.";
                    }
                }
            }
            else if (!string.IsNullOrEmpty(ownedPrimary))
            {
                callType = "SAVED_UPGRADE";
                callZh = "保槍補道具";
                callEn = "SAVE & UTILITY";
                recPrimary = "保留 " + ownedPrimary;
                recSecondary = string.IsNullOrEmpty(ownedSecondary) ? (isCt ? "USP-S" : "Glock-18") : ("保留 " + ownedSecondary);
                List<string> gearNeeds = new List<string>();
                if (armor < 70) { gearNeeds.Add("防彈衣 ($650)"); estCost += 650; }
                else if (!helmet && (!isCt || money >= 4200)) { gearNeeds.Add("頭盔 ($350)"); estCost += 350; }
                if (isCt && !defuseKit && money - estCost >= 400) { gearNeeds.Add("拆彈器 ($400)"); estCost += 400; }
                recGear = gearNeeds.Count > 0 ? string.Join(" + ", gearNeeds.ToArray()) : "裝備齊全";
                if (!ownedSmoke && money - estCost >= 300) { utilList.Add("Smoke ($300)"); estCost += 300; }
                if (ownedFlashes < 2 && money - estCost >= 200)
                {
                    int addFl = Math.Min(2 - ownedFlashes, (money - estCost) >= 400 ? 2 : 1);
                    utilList.Add(addFl + "× Flash ($" + (addFl * 200) + ")");
                    estCost += addFl * 200;
                }
                if (!ownedMolly && money - estCost >= (isCt ? 500 : 400))
                {
                    utilList.Add(isCt ? "Incendiary ($500)" : "Molotov ($400)");
                    estCost += isCt ? 500 : 400;
                }
                if (!ownedHe && money - estCost >= 300) { utilList.Add("HE ($300)"); estCost += 300; }
                reasonZh = "已持有主戰槍械，僅補齊防具／拆彈器與關鍵道具即可維持滿裝備優勢。";
                reasonEn = "Primary retained — top up armor, kit, and missing utility to maximize value.";
            }
            else if (money >= fullTarget)
            {
                callType = "FULL_BUY";
                callZh = "全起 FULL BUY";
                callEn = "FULL BUY";
                if (money >= awpTarget)
                {
                    recPrimary = isCt ? "AWP ($4750) 或 M4A1-S ($2900)" : "AWP ($4750) 或 AK-47 ($2700)";
                    estCost = isCt ? 3900 : 3700;
                }
                else
                {
                    recPrimary = isCt ? "M4A1-S ($2900) / M4A4 ($3000)" : "AK-47 ($2700)";
                    estCost = isCt ? 2900 : 2700;
                }
                List<string> gearNeeds = new List<string>();
                if (armor < 70 || (!helmet && !isCt))
                {
                    int gc = (!isCt || money >= 5000) ? 1000 : 650;
                    gearNeeds.Add(gc == 1000 ? "全套甲 ($1000)" : "防彈衣 ($650)");
                    estCost += gc;
                }
                else if (!helmet && !isCt)
                {
                    gearNeeds.Add("頭盔 ($350)");
                    estCost += 350;
                }
                if (isCt && !defuseKit && money >= 4300) { gearNeeds.Add("拆彈器 ($400)"); estCost += 400; }
                recGear = gearNeeds.Count > 0 ? string.Join(" + ", gearNeeds.ToArray()) : "已有防具";
                if (!ownedSmoke && money - estCost >= 300) { utilList.Add("Smoke"); estCost += 300; }
                if (ownedFlashes < 2 && money - estCost >= 200) { utilList.Add("Flash×2"); estCost += 400; }
                if (!ownedMolly && money - estCost >= (isCt ? 500 : 400)) { utilList.Add(isCt ? "Incendiary" : "Molotov"); estCost += isCt ? 500 : 400; }
                else if (!ownedHe && money - estCost >= 300) { utilList.Add("HE"); estCost += 300; }
                reasonZh = "經濟充足（$" + money + "），可完整配置步槍／狙擊與標準道具組（敵方敗補 $" + enemyLossBonus + "）。";
                reasonEn = "Healthy economy ($" + money + ") — full rifle/AWP + utility buy (enemy loss bonus $" + enemyLossBonus + ").";
            }
            else if (isHalfEnd || (money >= 2400 && (money + lossBonus) < fullTarget))
            {
                callType = "FORCE_BUY";
                callZh = isHalfEnd ? "半場最後一局全壓" : "強起 FORCE BUY";
                callEn = isHalfEnd ? "ALL-IN FORCE" : "FORCE BUY";
                if (isCt)
                {
                    if (money >= 3250) { recPrimary = "FAMAS ($1950) / MP9 ($1250)"; estCost = 1950; }
                    else { recPrimary = "MP9 ($1250) / Nova ($1050)"; estCost = 1250; }
                    recSecondary = money < 2000 ? "Five-SeveN / Deagle" : "USP-S";
                    recGear = "Kevlar ($650)";
                    estCost += 650;
                }
                else
                {
                    if (money >= 2900) { recPrimary = "Galil AR ($1800) / MAC-10 ($1050)"; estCost = 1800; }
                    else { recPrimary = "MAC-10 ($1050) / Tec-9 ($500)"; estCost = 1050; }
                    recSecondary = "Glock-18 / Tec-9";
                    recGear = money >= 2800 ? "全套甲 ($1000)" : "Kevlar ($650)";
                    estCost += money >= 2800 ? 1000 : 650;
                }
                if (money - estCost >= 300) { utilList.Add("Smoke"); estCost += 300; }
                if (money - estCost >= 200) { utilList.Add("Flash"); estCost += 200; }
                reasonZh = isHalfEnd
                    ? "半場最後一回合不留錢，全部投入提升勝率。"
                    : ("即使存錢下回合仍不足 $" + fullTarget + "（含敗補 $" + lossBonus + "），建議強起拼經濟翻盤。");
                reasonEn = isHalfEnd
                    ? "Final round of half — spend everything."
                    : ("Even saving falls short of $" + fullTarget + " next round (+$" + lossBonus + " bonus); force to contest.");
            }
            else if ((money + lossBonus) >= fullTarget && (money + lossBonus - fullTarget) >= 900)
            {
                int maxSpend = money + lossBonus - fullTarget;
                callType = "HALF_BUY";
                callZh = "半起 HALF BUY";
                callEn = "HALF BUY";
                if (maxSpend >= 2000)
                {
                    recPrimary = isCt ? "MP9 ($1250)" : "MAC-10 ($1050)";
                    estCost = isCt ? 1250 : 1050;
                    recGear = "Kevlar ($650)";
                    estCost += 650;
                }
                else
                {
                    recPrimary = "無（控管花費）";
                    recSecondary = isCt ? "Five-SeveN ($500) / Deagle ($700)" : "Tec-9 ($500) / Deagle ($700)";
                    estCost = Math.Min(maxSpend, 700);
                    if (maxSpend - estCost >= 200) { utilList.Add("Flash ($200)"); estCost += 200; }
                }
                if (estCost > maxSpend) estCost = maxSpend;
                int remain = Math.Max(0, money - estCost);
                reasonZh = "控管花費 ≤ $" + maxSpend + "（保留 $" + remain + "），下回合加上敗補 $" + lossBonus + " 穩達 $" + (remain + lossBonus) + " 全起。";
                reasonEn = "Cap spend at $" + maxSpend + " (keep $" + remain + ") so next round hits $" + (remain + lossBonus) + " with loss bonus.";
            }
            else
            {
                callType = "FULL_ECO";
                callZh = "純存 FULL ECO";
                callEn = "FULL ECO";
                recPrimary = "無（省錢）";
                recSecondary = money >= 2600 ? "P250 ($300)" : (isCt ? "USP-S / P2000" : "Glock-18");
                recGear = "不買防具，保留現金";
                estCost = 0;
                reasonZh = "保留 $" + money + "，下回合領敗補 $" + lossBonus + " 後至少 $" + (money + lossBonus) + " 可全起。";
                reasonEn = "Save $" + money + " to reach at least $" + (money + lossBonus) + " next round (+$" + lossBonus + " loss bonus).";
            }

            if (estCost > money) estCost = money;
            int minRemaining = Math.Max(0, money - estCost);
            int nextRoundMinMoney = minRemaining + lossBonus;

            return new Dictionary<string, object>
            {
                { "callType", callType },
                { "callLabelZh", callZh },
                { "callLabelEn", callEn },
                { "recommendedPrimary", recPrimary },
                { "recommendedSecondary", recSecondary },
                { "recommendedGear", recGear },
                { "recommendedUtility", utilList.Count > 0 ? string.Join(" · ", utilList.ToArray()) : "無 / 保留" },
                { "estimatedCost", estCost },
                { "minRemaining", minRemaining },
                { "lossBonus", lossBonus },
                { "enemyLossBonus", enemyLossBonus },
                { "nextRoundMinMoney", nextRoundMinMoney },
                { "reasonZh", reasonZh },
                { "reasonEn", reasonEn }
            };
        }

        public static bool MatchesGsiFinishedMatch(
            Dictionary<string, object> topMatch,
            string baselineTopId,
            string gsiMap,
            int gsiCtScore,
            int gsiTScore,
            DateTime gsiFinishedUtc)
        {
            if (topMatch == null) return false;
            string topId = GetMatchId(topMatch);
            if (!string.IsNullOrEmpty(baselineTopId) && string.Equals(topId, baselineTopId, StringComparison.OrdinalIgnoreCase))
                return false;

            string normGsiMap = (gsiMap ?? "").Trim().ToLowerInvariant();
            if (normGsiMap.StartsWith("de_")) normGsiMap = normGsiMap.Substring(3);
            string topMap = GetStr(topMatch, "map_name").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(topMap)) topMap = GetStr(topMatch, "mapName").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(topMap)) topMap = GetStr(topMatch, "map").Trim().ToLowerInvariant();
            if (topMap.StartsWith("de_")) topMap = topMap.Substring(3);
            bool mapMatches = !string.IsNullOrEmpty(normGsiMap) && !string.IsNullOrEmpty(topMap) && string.Equals(normGsiMap, topMap, StringComparison.OrdinalIgnoreCase);

            bool scoreMatches = false;
            object[] ts = GetArray(topMatch, "team_scores") ?? GetArray(topMatch, "teamScores");
            if (ts != null && ts.Length >= 2)
            {
                Dictionary<string, object> t0 = ts[0] as Dictionary<string, object>;
                Dictionary<string, object> t1 = ts[1] as Dictionary<string, object>;
                if (t0 != null && t1 != null)
                {
                    int s0 = GetInt(t0, "score", -1);
                    int s1 = GetInt(t1, "score", -1);
                    if ((s0 == gsiCtScore && s1 == gsiTScore) || (s0 == gsiTScore && s1 == gsiCtScore))
                        scoreMatches = true;
                }
            }

            DateTime topDt = ParseMatchSortTime(topMatch);
            bool timeRecent = topDt > DateTime.MinValue && gsiFinishedUtc > DateTime.MinValue &&
                              topDt >= gsiFinishedUtc.AddMinutes(-35) && topDt <= gsiFinishedUtc.AddMinutes(30);

            return (!string.IsNullOrEmpty(topId) && (mapMatches || scoreMatches || timeRecent));
        }

        private void ResetGsiSelfSnapshot()
        {
            gsiSelfName = "";
            gsiSelfTeam = "";
            gsiSelfKills = 0;
            gsiSelfDeaths = 0;
            gsiSelfAssists = 0;
            gsiSelfMvps = 0;
            gsiSelfScore = 0;
            gsiSelfHp = 0;
            gsiSelfArmor = 0;
            gsiSelfHelmet = false;
            gsiSelfDefuseKit = false;
            gsiSelfMoney = 0;
            gsiSelfEquip = 0;
            gsiSelfRoundKills = 0;
            gsiSelfRoundKillHs = 0;
            gsiSelfRoundTotalDmg = -1;
            gsiSelfTotalMatchDmg = 0;
            gsiSelfRoundsTracked = 0;
            gsiSelfWeapons = null;
            gsiIsSpectating = false;
            gsiSpectatingName = "";
            gsiRoundDmgRecorded = false;
        }

        private void ProcessGsiPayload(string json)
        {
            Dictionary<string, object> root;
            try
            {
                root = jss.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null) return;
                if (!IsValidGsiAuthToken(root, gsiAuthToken))
                {
                    LogError("GsiAuthRejected", new Exception("Rejected GSI payload with invalid auth token."));
                    return;
                }
                if (!root.ContainsKey("auth") && !gsiLegacyNoAuthWarned)
                {
                    gsiLegacyNoAuthWarned = true;
                    LogError("GsiLegacyNoAuth", new Exception("GSI payload missing auth token (legacy cfg). Restart CS2 after auto-upgrade."));
                }
            }
            catch (Exception ex) { LogError("ProcessGsiPayload.Parse", ex); return; }

            if (this.IsDisposed || !this.IsHandleCreated) return;
            try
            {
                this.BeginInvoke(new Action(delegate { ProcessGsiPayloadOnUiThread(root); }));
            }
            catch (Exception ex) { LogError("ProcessGsiPayload.Dispatch", ex); }
        }

        private void ProcessGsiPayloadOnUiThread(Dictionary<string, object> root)
        {
            try
            {
                if (root == null || this.IsDisposed) return;

                Dictionary<string, object> provider = root.ContainsKey("provider") ? root["provider"] as Dictionary<string, object> : null;
                Dictionary<string, object> map = root.ContainsKey("map") ? root["map"] as Dictionary<string, object> : null;
                Dictionary<string, object> round = root.ContainsKey("round") ? root["round"] as Dictionary<string, object> : null;
                Dictionary<string, object> player = root.ContainsKey("player") ? root["player"] as Dictionary<string, object> : null;

                if (map == null)
                {
                    gsiCurRoundNum = -1;
                    gsiRoundStartDeaths = 0;
                    gsiRoundStartAssists = 0;
                    gsiLastRoundPhase = "";
                    gsiLastMapName = "";
                    gsiLastCompletedRound = null;
                    gsiMatchActive = false;
                    ResetGsiSelfSnapshot();
                    if (!string.IsNullOrEmpty(lastGsiSig))
                    {
                        lastGsiSig = "";
                        lastGsiMapPhase = "";
                        PushSyncStateToDash();
                        PostToDash(new Dictionary<string, object> { { "type", "gsiState" }, { "active", false } });
                    }
                    return;
                }

                string mapName = GetStr(map, "name");
                string mapMode = GetStr(map, "mode");
                string mapPhase = GetStr(map, "phase").ToLowerInvariant();
                int roundNum = GetInt(map, "round", 0);
                Dictionary<string, object> ctObj = map.ContainsKey("team_ct") ? map["team_ct"] as Dictionary<string, object> : null;
                Dictionary<string, object> tObj = map.ContainsKey("team_t") ? map["team_t"] as Dictionary<string, object> : null;
                int ctScore = GetInt(ctObj, "score", 0);
                int tScore = GetInt(tObj, "score", 0);
                int ctConsecLosses = GetInt(ctObj, "consecutive_round_losses", 0);
                int tConsecLosses = GetInt(tObj, "consecutive_round_losses", 0);
                int ctTimeouts = GetInt(ctObj, "timeouts_remaining", 0);
                int tTimeouts = GetInt(tObj, "timeouts_remaining", 0);
                string roundPhase = GetStr(round, "phase").ToLowerInvariant();
                string roundWinTeam = GetStr(round, "win_team").ToUpperInvariant();
                string bombState = GetStr(round, "bomb").ToLowerInvariant();

                // Reset round tracking & self snapshot on map change or warmup
                if (!string.Equals(mapName, gsiLastMapName, StringComparison.OrdinalIgnoreCase) || mapPhase == "warmup")
                {
                    gsiCurRoundNum = -1;
                    gsiRoundStartDeaths = 0;
                    gsiRoundStartAssists = 0;
                    gsiLastRoundPhase = "";
                    gsiLastCompletedRound = null;
                    ResetGsiSelfSnapshot();
                }

                // Spectating guard: ONLY update self stats when player.steamid matches provider.steamid (or currentSteam64)
                string providerSid = GetStr(provider, "steamid");
                string playerSid = GetStr(player, "steamid");
                bool isSelf = IsGsiSelfPlayer(providerSid, playerSid, currentSteam64);

                if (player != null)
                {
                    if (isSelf)
                    {
                        Dictionary<string, object> pStats = player.ContainsKey("match_stats") ? player["match_stats"] as Dictionary<string, object> : null;
                        Dictionary<string, object> pState = player.ContainsKey("state") ? player["state"] as Dictionary<string, object> : null;
                        string nm = GetStr(player, "name");
                        string tm = GetStr(player, "team").ToUpperInvariant();
                        if (!string.IsNullOrEmpty(nm)) gsiSelfName = nm;
                        if (!string.IsNullOrEmpty(tm)) gsiSelfTeam = tm;
                        if (pStats != null)
                        {
                            gsiSelfKills = GetInt(pStats, "kills", gsiSelfKills);
                            gsiSelfDeaths = GetInt(pStats, "deaths", gsiSelfDeaths);
                            gsiSelfAssists = GetInt(pStats, "assists", gsiSelfAssists);
                            gsiSelfMvps = GetInt(pStats, "mvps", gsiSelfMvps);
                            gsiSelfScore = GetInt(pStats, "score", gsiSelfScore);
                        }
                        if (pState != null)
                        {
                            gsiSelfHp = GetInt(pState, "health", gsiSelfHp);
                            gsiSelfArmor = GetInt(pState, "armor", gsiSelfArmor);
                            gsiSelfHelmet = GetBool(pState, "helmet", gsiSelfHelmet);
                            gsiSelfDefuseKit = GetBool(pState, "defusekit", gsiSelfDefuseKit);
                            gsiSelfMoney = GetInt(pState, "money", gsiSelfMoney);
                            gsiSelfEquip = GetInt(pState, "equip_value", gsiSelfEquip);
                            gsiSelfRoundKills = GetInt(pState, "round_kills", gsiSelfRoundKills);
                            gsiSelfRoundKillHs = GetInt(pState, "round_killhs", gsiSelfRoundKillHs);
                            int rtd = GetInt(pState, "round_totaldmg", -1);
                            if (rtd >= 0) gsiSelfRoundTotalDmg = rtd;
                        }
                        if (player.ContainsKey("weapons"))
                            gsiSelfWeapons = ParseGsiPlayerWeapons(player);
                        gsiIsSpectating = false;
                        gsiSpectatingName = "";
                    }
                    else
                    {
                        gsiIsSpectating = true;
                        gsiSpectatingName = GetStr(player, "name");
                    }
                }

                // Track completed rounds strictly from locked self snapshot
                if (mapPhase != "warmup")
                {
                    if ((roundPhase == "freezetime" || roundNum != gsiCurRoundNum) && roundPhase != "over")
                    {
                        gsiRoundStartDeaths = gsiSelfDeaths;
                        gsiRoundStartAssists = gsiSelfAssists;
                        gsiSelfRoundKills = 0;
                        gsiSelfRoundKillHs = 0;
                        gsiSelfRoundTotalDmg = -1;
                        gsiCurRoundNum = roundNum;
                        gsiRoundDmgRecorded = false;
                    }
                    else if (roundPhase == "over" && gsiLastRoundPhase != "over")
                    {
                        int completedRoundNum = Math.Max(1, roundNum > 0 ? roundNum : (ctScore + tScore));
                        string roundRes = (!string.IsNullOrEmpty(roundWinTeam) && !string.IsNullOrEmpty(gsiSelfTeam))
                            ? (roundWinTeam == gsiSelfTeam ? "WIN" : "LOSS")
                            : "N/A";
                        int rDeaths = Math.Max(0, gsiSelfDeaths - gsiRoundStartDeaths);
                        int rAssists = Math.Max(0, gsiSelfAssists - gsiRoundStartAssists);
                        if (!gsiRoundDmgRecorded && gsiSelfRoundTotalDmg >= 0)
                        {
                            gsiSelfTotalMatchDmg += gsiSelfRoundTotalDmg;
                            gsiSelfRoundsTracked++;
                            gsiRoundDmgRecorded = true;
                        }
                        gsiLastCompletedRound = new Dictionary<string, object>
                        {
                            { "round", completedRoundNum },
                            { "result", roundRes },
                            { "winTeam", roundWinTeam },
                            { "ctScore", ctScore },
                            { "tScore", tScore },
                            { "kills", gsiSelfRoundKills },
                            { "deaths", rDeaths },
                            { "assists", rAssists },
                            { "damage", gsiSelfRoundTotalDmg >= 0 ? (object)gsiSelfRoundTotalDmg : null },
                            { "headshots", gsiSelfRoundKillHs },
                            { "utilityDamage", null }
                        };
                    }
                }
                gsiLastRoundPhase = roundPhase;
                gsiLastMapName = mapName;

                // Track live match & schedule polite GSI-linked post-match sync (stops once previous match arrives!)
                if (mapPhase == "live" || mapPhase == "intermission")
                {
                    bool freshStart = (lastGsiMapPhase == "gameover" || lastGsiMapPhase == "warmup") || (ctScore == 0 && tScore == 0);
                    if (!gsiMatchActive || freshStart)
                    {
                        gsiMatchActive = true;
                        if (freshStart)
                        {
                            gsiPostMatchSyncScheduled = false;
                            gsiAwaitingFinishedMatch = false;
                            gsiAutoRefreshStoppedForMatch = false;
                            gsiSyncedMatchLabel = "";
                            try { if (gsiPostMatchCts != null) gsiPostMatchCts.Cancel(); } catch { }
                            PushSyncStateToDash();
                        }
                    }
                }
                else if (mapPhase == "gameover" && lastGsiMapPhase != "gameover" && !gsiPostMatchSyncScheduled)
                {
                    gsiMatchActive = false;
                    gsiPostMatchSyncScheduled = true;
                    gsiAwaitingFinishedMatch = true;
                    gsiAutoRefreshStoppedForMatch = false;
                    gsiPendingMatchMap = mapName;
                    gsiPendingCtScore = ctScore;
                    gsiPendingTScore = tScore;
                    gsiPendingFinishedUtc = DateTime.UtcNow;
                    gsiPendingBaselineTopId = lastNotifiedTopMatchId;
                    gsiSyncedMatchLabel = "";
                    PushSyncStateToDash();
                    SetStatus("⏳ 對局結束，正在等待 Leetify 入帳後自動停止刷新...");

                    try { if (gsiPostMatchCts != null) gsiPostMatchCts.Cancel(); } catch { }
                    gsiPostMatchCts = new CancellationTokenSource();
                    CancellationToken pmCt = gsiPostMatchCts.Token;
                    Task.Run(async delegate
                    {
                        int[] delaysSec = new int[] { 25, 45, 75, 120, 180 };
                        try
                        {
                            for (int i = 0; i < delaysSec.Length; i++)
                            {
                                await Task.Delay(delaysSec[i] * 1000, pmCt);
                                if (pmCt.IsCancellationRequested || !gsiAwaitingFinishedMatch || gsiAutoRefreshStoppedForMatch) break;
                                int cdRem;
                                if (IsRateLimited(out cdRem))
                                {
                                    await Task.Delay(Math.Min(120, Math.Max(10, cdRem + 5)) * 1000, pmCt);
                                    if (pmCt.IsCancellationRequested || !gsiAwaitingFinishedMatch) break;
                                }
                                if (!string.IsNullOrEmpty(currentSteam64))
                                {
                                    SafeFireAndForget(delegate { return SyncUserAsync(false, false); }, "GsiPostMatch");
                                }
                            }
                        }
                        catch (TaskCanceledException) { }
                        catch (Exception ex) { LogError("GsiPostMatchBackoff", ex); }
                    });
                }
                else if (mapPhase == "warmup")
                {
                    gsiMatchActive = false;
                    gsiPostMatchSyncScheduled = false;
                }
                lastGsiMapPhase = mapPhase;

                // Build compact recent round wins list (last 12 rounds)
                List<object> roundWinsList = new List<object>();
                Dictionary<string, object> rwObj = map.ContainsKey("round_wins") ? map["round_wins"] as Dictionary<string, object> : null;
                if (rwObj != null && rwObj.Count > 0)
                {
                    List<KeyValuePair<int, string>> parsedRw = new List<KeyValuePair<int, string>>();
                    foreach (KeyValuePair<string, object> kv in rwObj)
                    {
                        int rn;
                        if (int.TryParse(kv.Key, out rn) && kv.Value != null)
                            parsedRw.Add(new KeyValuePair<int, string>(rn, kv.Value.ToString()));
                    }
                    parsedRw.Sort((a, b) => a.Key.CompareTo(b.Key));
                    int startIdx = Math.Max(0, parsedRw.Count - 12);
                    for (int ri = startIdx; ri < parsedRw.Count; ri++)
                    {
                        string rv = parsedRw[ri].Value.ToLowerInvariant();
                        string wt = rv.StartsWith("ct") ? "CT" : (rv.StartsWith("t") ? "T" : "");
                        roundWinsList.Add(new Dictionary<string, object> { { "round", parsedRw[ri].Key }, { "team", wt }, { "reason", parsedRw[ri].Value } });
                    }
                }

                // Weapon & Buy Advice strictly from locked self snapshot
                Dictionary<string, object> wp = gsiSelfWeapons ?? new Dictionary<string, object>();
                int myLoss = gsiSelfTeam == "CT" ? ctConsecLosses : (gsiSelfTeam == "T" ? tConsecLosses : 0);
                int enLoss = gsiSelfTeam == "CT" ? tConsecLosses : (gsiSelfTeam == "T" ? ctConsecLosses : 0);
                Dictionary<string, object> buyAdvice = ComputeGsiBuyAdvice(
                    gsiSelfTeam, gsiSelfMoney, gsiSelfArmor, gsiSelfHelmet, gsiSelfDefuseKit,
                    roundNum, myLoss, enLoss,
                    GetStr(wp, "primary"), GetStr(wp, "secondary"),
                    GetInt(wp, "flashCount", 0), GetBool(wp, "hasSmoke", false), GetBool(wp, "hasHe", false), GetBool(wp, "hasMolly", false));

                double liveKd = gsiSelfDeaths > 0 ? Math.Round((double)gsiSelfKills / gsiSelfDeaths, 2) : gsiSelfKills;
                object liveAdr = gsiSelfRoundsTracked > 0 ? (object)Math.Round((double)gsiSelfTotalMatchDmg / gsiSelfRoundsTracked) : null;
                int dispHp = (gsiIsSpectating && roundPhase == "live") ? 0 : gsiSelfHp;
                string gsiSyncState = gsiAutoRefreshStoppedForMatch ? "synced" : (gsiAwaitingFinishedMatch ? "awaiting" : (gsiMatchActive ? "live" : "idle"));

                string sig = mapName + "|" + mapPhase + "|" + roundPhase + "|" + roundWinTeam + "|" + bombState + "|" + roundNum.ToString() + "|" +
                             ctScore.ToString() + ":" + tScore.ToString() + "|" + gsiSelfKills.ToString() + "/" + gsiSelfDeaths.ToString() + "/" + gsiSelfAssists.ToString() + "|" +
                             dispHp.ToString() + "|" + gsiSelfMoney.ToString() + "|" + (gsiIsSpectating ? gsiSpectatingName : "SELF") + "|" + gsiSyncState;
                if (sig == lastGsiSig && (DateTime.UtcNow - lastGsiPushUtc).TotalMilliseconds < 1100) return;
                lastGsiSig = sig;
                lastGsiPushUtc = DateTime.UtcNow;

                PostToDash(new Dictionary<string, object>
                {
                    { "type", "gsiState" },
                    { "active", true },
                    { "map", mapName },
                    { "mode", mapMode },
                    { "phase", mapPhase },
                    { "roundPhase", roundPhase },
                    { "roundWinTeam", roundWinTeam },
                    { "bombState", bombState },
                    { "round", roundNum },
                    { "ctScore", ctScore },
                    { "tScore", tScore },
                    { "ctConsecLosses", ctConsecLosses },
                    { "tConsecLosses", tConsecLosses },
                    { "ctTimeouts", ctTimeouts },
                    { "tTimeouts", tTimeouts },
                    { "roundWins", roundWinsList.ToArray() },
                    { "playerName", gsiSelfName },
                    { "playerTeam", gsiSelfTeam },
                    { "isSpectating", gsiIsSpectating },
                    { "spectatingName", gsiSpectatingName },
                    { "kills", gsiSelfKills },
                    { "deaths", gsiSelfDeaths },
                    { "assists", gsiSelfAssists },
                    { "mvps", gsiSelfMvps },
                    { "score", gsiSelfScore },
                    { "liveKd", liveKd },
                    { "liveAdr", liveAdr },
                    { "health", dispHp },
                    { "armor", gsiSelfArmor },
                    { "helmet", gsiSelfHelmet },
                    { "defuseKit", gsiSelfDefuseKit },
                    { "money", gsiSelfMoney },
                    { "equipValue", gsiSelfEquip },
                    { "weapons", wp },
                    { "buyAdvice", buyAdvice },
                    { "roundKills", gsiSelfRoundKills },
                    { "roundKillHs", gsiSelfRoundKillHs },
                    { "roundTotalDmg", gsiSelfRoundTotalDmg >= 0 ? (object)gsiSelfRoundTotalDmg : null },
                    { "prevRound", gsiLastCompletedRound },
                    { "gsiSyncState", gsiSyncState },
                    { "gsiSyncedMatchLabel", gsiSyncedMatchLabel }
                });
            }
            catch (Exception ex) { LogError("ProcessGsiPayload", ex); }
        }
    }
}
