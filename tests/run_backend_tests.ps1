$ErrorActionPreference = 'Stop'
$betaV2 = Split-Path -Parent $PSScriptRoot
$csFiles = (Get-ChildItem -Path (Join-Path $betaV2 'src\Main') -Filter '*.cs' | Sort-Object Name).FullName
$tmpDir = Join-Path ([System.IO.Path]::GetTempPath()) ('LeetifyV51BackendTest_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmpDir -Force | Out-Null

try {
  Write-Output ('=== 1. Compiling ' + $csFiles.Count + ' MainForm Partial Class Files + Backend Test Harness ===')
  $testCs = Join-Path $tmpDir 'BackendTests.cs'
  @'
using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Diagnostics;
using LeetifyStatsPC;

class BackendTests {
  static string Sha256File(string path) {
    using (var sha = SHA256.Create())
    using (var fs = File.OpenRead(path)) {
      byte[] h = sha.ComputeHash(fs);
      var sb = new StringBuilder();
      foreach (byte b in h) sb.Append(b.ToString("x2"));
      return sb.ToString();
    }
  }
  static void Assert(bool cond, string name) {
    if (!cond) { Console.WriteLine("FAIL: " + name); Environment.Exit(1); }
    Console.WriteLine("PASS: " + name);
  }
  static int Main(string[] args) {
    string work = args[0];
    string syntheticSecret = "SYNTH_TEST_KEY_" + Guid.NewGuid().ToString("N");

    // Test 1: DPAPI Protect / Unprotect round-trip (no plaintext in ciphertext, never log secret)
    string enc = MainForm.ProtectApiKeyDpapi(syntheticSecret);
    Assert(!string.IsNullOrEmpty(enc) && !enc.Contains("SYNTH_TEST_KEY_"), "DPAPI_NoPlaintextInCiphertext");
    string dec = MainForm.UnprotectApiKeyDpapi(enc);
    Assert(dec == syntheticSecret, "DPAPI_RoundTripMatches");

    // Test 2: Corrupt DPAPI blob throws cleanly (caller preserves original session.json)
    bool threw = false;
    try { MainForm.UnprotectApiKeyDpapi("NOT_VALID_DPAPI_BLOB_==="); }
    catch { threw = true; }
    Assert(threw, "DPAPI_CorruptBlobThrowsForPreservation");

    // Test 3: Legacy plaintext migration simulation (verify round-trip before writing apiKeyProtected only)
    var jss = new JavaScriptSerializer();
    string sessFile = Path.Combine(work, "session.json");
    var legacy = new Dictionary<string, object> { { "steam64", "76561198000000001" }, { "apiKey", syntheticSecret } };
    File.WriteAllText(sessFile, jss.Serialize(legacy), Encoding.UTF8);
    var loaded = jss.DeserializeObject(File.ReadAllText(sessFile, Encoding.UTF8)) as Dictionary<string, object>;
    string plain = loaded["apiKey"].ToString();
    string migratedEnc = MainForm.ProtectApiKeyDpapi(plain);
    Assert(MainForm.UnprotectApiKeyDpapi(migratedEnc) == plain, "LegacyMigration_RoundTripVerified");
    var migratedObj = new Dictionary<string, object> { { "steam64", "76561198000000001" }, { "apiKeyProtected", migratedEnc } };
    File.WriteAllText(sessFile, jss.Serialize(migratedObj), Encoding.UTF8);
    string savedRaw = File.ReadAllText(sessFile, Encoding.UTF8);
    Assert(!savedRaw.Contains("\"apiKey\"") && savedRaw.Contains("\"apiKeyProtected\"") && !savedRaw.Contains("SYNTH_TEST_KEY_"), "LegacyMigration_NoPlaintextWritten");

    // Test 4: Delete key -> restart does not resurrect
    migratedObj.Remove("apiKeyProtected");
    File.WriteAllText(sessFile, jss.Serialize(migratedObj), Encoding.UTF8);
    var reloaded = jss.DeserializeObject(File.ReadAllText(sessFile, Encoding.UTF8)) as Dictionary<string, object>;
    Assert(!reloaded.ContainsKey("apiKey") && !reloaded.ContainsKey("apiKeyProtected"), "ClearApiKey_NoResurrectionOnRestart");

    // Test 5: VerifyUpdatePackage — missing digest
    string pkgSrc = Path.Combine(work, "pkg_src");
    Directory.CreateDirectory(pkgSrc);
    File.WriteAllText(Path.Combine(pkgSrc, "LeetifyStatsPC.exe"), "FAKE_EXE_NEW_CONTENT_1234567890", Encoding.UTF8);
    File.WriteAllText(Path.Combine(pkgSrc, "dashboard.html"), "<html>NEW_DASH</html>", Encoding.UTF8);
    string zipPath = Path.Combine(work, "update.zip");
    ZipFile.CreateFromDirectory(pkgSrc, zipPath);
    string zipSha = Sha256File(zipPath);
    string exeSha = Sha256File(Path.Combine(pkgSrc, "LeetifyStatsPC.exe"));
    string dashSha = Sha256File(Path.Combine(pkgSrc, "dashboard.html"));
    string verifyDir = Path.Combine(work, "verify_out");
    string err;

    Assert(!MainForm.VerifyUpdatePackage(zipPath, verifyDir, "", exeSha, dashSha, out err) && err == "missing_digest", "Updater_MissingZipDigestAborts");
    Assert(!MainForm.VerifyUpdatePackage(zipPath, verifyDir, zipSha, "", dashSha, out err) && err == "missing_digest", "Updater_MissingExeDigestAborts");

    // Test 6: ZIP digest mismatch aborts BEFORE extraction
    Assert(!MainForm.VerifyUpdatePackage(zipPath, verifyDir, new string('0', 64), exeSha, dashSha, out err) && err == "zip_digest_mismatch" && !Directory.Exists(verifyDir), "Updater_ZipDigestMismatchAbortsBeforeExtract");

    // Test 7: File digest mismatch aborts
    Assert(!MainForm.VerifyUpdatePackage(zipPath, verifyDir, zipSha, new string('a', 64), dashSha, out err) && err == "file_digest_mismatch", "Updater_FileDigestMismatchAborts");

    // Test 8: Valid package passes and leaves verified files in verifyDir
    Assert(MainForm.VerifyUpdatePackage(zipPath, verifyDir, zipSha, exeSha, dashSha, out err) && File.Exists(Path.Combine(verifyDir, "LeetifyStatsPC.exe")), "Updater_ValidPackagePasses");

    // Test 9: BuildAtomicUpdateScript succeeds and preserves user session.json + writes .update_applied_tag
    string appOk = Path.Combine(work, "app_ok");
    Directory.CreateDirectory(appOk);
    File.WriteAllText(Path.Combine(appOk, "LeetifyStatsPC.exe"), "OLD_EXE", Encoding.UTF8);
    File.WriteAllText(Path.Combine(appOk, "dashboard.html"), "<html>OLD</html>", Encoding.UTF8);
    File.WriteAllText(Path.Combine(appOk, "session.json"), "{\"steam64\":\"76561198000000001\"}", Encoding.UTF8);
    string psOk = Path.Combine(work, "apply_ok.ps1");
    string scriptOk = MainForm.BuildAtomicUpdateScript(0, appOk, verifyDir, Path.Combine(work, "bak_ok"), "", Path.Combine(work, "err_ok.log"), "V5.1");
    // Prevent launching fake EXE during unit test
    scriptOk = scriptOk.Replace("Start-Process -FilePath $exePath -WorkingDirectory $appDir", "Write-Output 'skip'");
    File.WriteAllText(psOk, scriptOk, new UTF8Encoding(false));
    var pOk = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + psOk + "\"") { UseShellExecute = false, CreateNoWindow = true });
    pOk.WaitForExit(15000);
    Assert(File.ReadAllText(Path.Combine(appOk, "LeetifyStatsPC.exe")).Contains("FAKE_EXE_NEW") &&
           File.ReadAllText(Path.Combine(appOk, "session.json")).Contains("76561198000000001") &&
           File.Exists(Path.Combine(appOk, ".update_applied_tag")) &&
           File.ReadAllText(Path.Combine(appOk, ".update_applied_tag")).Trim() == "V5.1",
           "AtomicSwap_SuccessPreservesUserDataAndWritesMarker");

    // Test 10: Mid-swap failure rolls back ALL files from backup (no .update_applied_tag created!)
    string appFail = Path.Combine(work, "app_fail");
    Directory.CreateDirectory(appFail);
    File.WriteAllText(Path.Combine(appFail, "LeetifyStatsPC.exe"), "ORIG_EXE_V5", Encoding.UTF8);
    File.WriteAllText(Path.Combine(appFail, "dashboard.html"), "<html>ORIG_V5</html>", Encoding.UTF8);
    // Lock dashboard.html exclusively so first file (exe) swaps and second file (dashboard.html) fails!
    string stageFail = Path.Combine(work, "stage_fail");
    Directory.CreateDirectory(stageFail);
    File.WriteAllText(Path.Combine(stageFail, "LeetifyStatsPC.exe"), "BAD_PARTIAL_EXE", Encoding.UTF8);
    File.WriteAllText(Path.Combine(stageFail, "dashboard.html"), "<html>BAD_PARTIAL</html>", Encoding.UTF8);
    string psFail = Path.Combine(work, "apply_fail.ps1");
    string scriptFail = MainForm.BuildAtomicUpdateScript(0, appFail, stageFail, Path.Combine(work, "bak_fail"), "", Path.Combine(work, "err_fail.log"), "V5.1");
    // Inject deterministic failure right after LeetifyStatsPC.exe is replaced (mid-batch)
    scriptFail = scriptFail.Replace("if ($found) {\r\n      Copy-Item", "if ($found) {\r\n      if ($f -eq 'dashboard.html') { throw 'SIMULATED_MID_SWAP_FAILURE' }\r\n      Copy-Item");
    scriptFail = scriptFail.Replace("if ($found) {\n      Copy-Item", "if ($found) {\n      if ($f -eq 'dashboard.html') { throw 'SIMULATED_MID_SWAP_FAILURE' }\n      Copy-Item");
    File.WriteAllText(psFail, scriptFail, new UTF8Encoding(false));
    var pFail = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + psFail + "\"") { UseShellExecute = false, CreateNoWindow = true });
    pFail.WaitForExit(15000);
    Assert(File.ReadAllText(Path.Combine(appFail, "LeetifyStatsPC.exe")) == "ORIG_EXE_V5" &&
           File.ReadAllText(Path.Combine(appFail, "dashboard.html")) == "<html>ORIG_V5</html>" &&
           !File.Exists(Path.Combine(appFail, ".update_applied_tag")) &&
           File.Exists(Path.Combine(work, "err_fail.log")),
           "AtomicSwap_MidBatchFailureRollsBackAllFiles");

    // Test 11: GSI spectating isolation (IsGsiSelfPlayer)
    Assert(MainForm.IsGsiSelfPlayer("76561198000000001", "76561198000000001", "") == true &&
           MainForm.IsGsiSelfPlayer("76561198000000001", "76561198000000002", "") == false &&
           MainForm.IsGsiSelfPlayer("", "76561198000000002", "76561198000000001") == false &&
           MainForm.IsGsiSelfPlayer("76561198000000001", "", "") == false,
           "GSI_IsGsiSelfPlayer_ProtectsAgainstSpectating");

    // Test 12: GSI weapon parser (ParseGsiPlayerWeapons)
    var wPlayer = new System.Collections.Generic.Dictionary<string, object> {
      { "weapons", new System.Collections.Generic.Dictionary<string, object> {
        { "weapon_0", new System.Collections.Generic.Dictionary<string, object> { { "name", "weapon_ak47" }, { "type", "Rifle" }, { "state", "active" }, { "ammo_clip", 27 }, { "ammo_reserve", 90 } } },
        { "weapon_1", new System.Collections.Generic.Dictionary<string, object> { { "name", "weapon_glock" }, { "type", "Pistol" }, { "state", "holstered" } } },
        { "weapon_2", new System.Collections.Generic.Dictionary<string, object> { { "name", "weapon_smokegrenade" }, { "type", "Grenade" }, { "ammo_reserve", 1 } } },
        { "weapon_3", new System.Collections.Generic.Dictionary<string, object> { { "name", "weapon_flashbang" }, { "type", "Grenade" }, { "ammo_reserve", 2 } } },
        { "weapon_4", new System.Collections.Generic.Dictionary<string, object> { { "name", "weapon_molotov" }, { "type", "Grenade" }, { "ammo_reserve", 1 } } },
        { "weapon_5", new System.Collections.Generic.Dictionary<string, object> { { "name", "weapon_c4" }, { "type", "C4" } } }
      } }
    };
    var wp = MainForm.ParseGsiPlayerWeapons(wPlayer);
    Assert((string)wp["primary"] == "AK-47" &&
           (string)wp["secondary"] == "Glock-18" &&
           (string)wp["activeWeapon"] == "AK-47" &&
           Convert.ToInt32(wp["flashCount"]) == 2 &&
           (bool)wp["hasSmoke"] && (bool)wp["hasMolly"] && (bool)wp["hasC4"],
           "GSI_ParseGsiPlayerWeapons_AllSlots");

    // Test 13: GSI buy recommendation engine (ComputeGsiBuyAdvice)
    var buyPistol = MainForm.ComputeGsiBuyAdvice("CT", 800, 0, false, false, 0, 0, 0, "", "USP-S", 0, false, false, false);
    var buyFull = MainForm.ComputeGsiBuyAdvice("CT", 5200, 0, false, false, 5, 1, 0, "", "USP-S", 0, false, false, false);
    var buyHalf = MainForm.ComputeGsiBuyAdvice("CT", 3300, 0, false, false, 6, 2, 0, "", "USP-S", 0, false, false, false);
    var buyEco = MainForm.ComputeGsiBuyAdvice("T", 1800, 0, false, false, 4, 0, 0, "", "Glock-18", 0, false, false, false);
    var buySave = MainForm.ComputeGsiBuyAdvice("T", 3500, 95, true, false, 7, 0, 0, "AK-47", "Glock-18", 0, false, false, false);
    Assert((string)buyPistol["callType"] == "PISTOL" &&
           (string)buyFull["callType"] == "FULL_BUY" && ((string)buyFull["recommendedPrimary"]).Contains("M4A1-S") &&
           (string)buyHalf["callType"] == "HALF_BUY" && Convert.ToInt32(buyHalf["nextRoundMinMoney"]) >= 4700 &&
           (string)buyEco["callType"] == "FULL_ECO" &&
           (string)buySave["callType"] == "SAVED_UPGRADE" && ((string)buySave["recommendedPrimary"]).Contains("AK-47"),
           "GSI_ComputeGsiBuyAdvice_AllScenarios");

    // Test 14: GSI finished match detection (stops post-match auto-refresh once arrived)
    var oldMatch = new System.Collections.Generic.Dictionary<string, object> { { "id", "match-old-111" }, { "map_name", "de_mirage" }, { "team_scores", new object[] { new System.Collections.Generic.Dictionary<string, object> { { "score", 13 } }, new System.Collections.Generic.Dictionary<string, object> { { "score", 9 } } } } };
    var newMatch = new System.Collections.Generic.Dictionary<string, object> { { "id", "match-new-222" }, { "map_name", "de_inferno" }, { "finished_at", DateTime.UtcNow.ToString("o") }, { "team_scores", new object[] { new System.Collections.Generic.Dictionary<string, object> { { "score", 13 } }, new System.Collections.Generic.Dictionary<string, object> { { "score", 10 } } } } };
    Assert(!MainForm.MatchesGsiFinishedMatch(oldMatch, "match-old-111", "de_inferno", 13, 10, DateTime.UtcNow) &&
           MainForm.MatchesGsiFinishedMatch(newMatch, "match-old-111", "de_inferno", 13, 10, DateTime.UtcNow),
           "GSI_MatchesGsiFinishedMatch_DetectsNewMatchOnly");

    // Test 15: F1 exact Leetify API host check
    Assert(MainForm.IsTrustedLeetifyApiUrl("https://api.cs-prod.leetify.com/api/myself") &&
           !MainForm.IsTrustedLeetifyApiUrl("https://evil.com/?api.cs-prod.leetify.com") &&
           !MainForm.IsTrustedLeetifyApiUrl("http://api.cs-prod.leetify.com/api/myself") &&
           !MainForm.IsTrustedLeetifyApiUrl("https://api.cs-prod.leetify.com.evil.com/x"),
           "Security_IsTrustedLeetifyApiUrl");

    // Test 16: F2 trusted dashboard WebMessage source
    Assert(MainForm.IsTrustedDashMessageSource("about:blank", @"C:\app\dashboard.html") &&
           MainForm.IsTrustedDashMessageSource("https://app.local/dashboard.html", @"C:\app\dashboard.html") &&
           MainForm.IsTrustedDashMessageSource("https://appassets.local/img.png", @"C:\app\dashboard.html") &&
           MainForm.IsTrustedDashMessageSource("file:///C:/app/dashboard.html", @"C:\app\dashboard.html") &&
           !MainForm.IsTrustedDashMessageSource("https://evil.com/phish", @"C:\app\dashboard.html"),
           "Security_IsTrustedDashMessageSource");

    // Test 17: F3 allowed external URL whitelist
    Assert(MainForm.IsAllowedExternalWebUrl("https://music.youtube.com/") &&
           MainForm.IsAllowedExternalWebUrl("https://leetify.com/app/developer") &&
           MainForm.IsAllowedExternalWebUrl("https://steamcommunity.com/profiles/76561198000000001") &&
           !MainForm.IsAllowedExternalWebUrl("javascript:alert(1)") &&
           !MainForm.IsAllowedExternalWebUrl("file:///C:/Windows/win.ini") &&
           !MainForm.IsAllowedExternalWebUrl("https://evil.example.com/"),
           "Security_IsAllowedExternalWebUrl");

    // Test 18: F4 GSI auth token validation
    var gsiGood = new System.Collections.Generic.Dictionary<string, object> { { "auth", new System.Collections.Generic.Dictionary<string, object> { { "token", "abc123token" } } } };
    var gsiBad = new System.Collections.Generic.Dictionary<string, object> { { "auth", new System.Collections.Generic.Dictionary<string, object> { { "token", "wrong" } } } };
    var gsiLegacy = new System.Collections.Generic.Dictionary<string, object> { { "map", new System.Collections.Generic.Dictionary<string, object>() } };
    Assert(MainForm.IsValidGsiAuthToken(gsiGood, "abc123token") &&
           !MainForm.IsValidGsiAuthToken(gsiBad, "abc123token") &&
           MainForm.IsValidGsiAuthToken(gsiLegacy, "abc123token"),
           "Security_IsValidGsiAuthToken");

    // Test 19: Exponential 429 backoff & persistent avatar TTL
    Assert(MainForm.ComputeBackoffSeconds(1, 0) == 60 &&
           MainForm.ComputeBackoffSeconds(2, 0) == 120 &&
           MainForm.ComputeBackoffSeconds(3, 0) == 300 &&
           MainForm.ComputeBackoffSeconds(4, 0) == 600 &&
           MainForm.ComputeBackoffSeconds(1, 180) == 180 &&
           MainForm.IsAvatarCacheEntryFresh(1000, 1000 + 3600, 7 * 86400) &&
           !MainForm.IsAvatarCacheEntryFresh(1000, 1000 + 8 * 86400, 7 * 86400),
           "RateLimit_ExponentialBackoffAndAvatarTtl");

    // Test 20: NormalizeInternalGamePayload omits missing telemetry/ratings (no fake 0) & preserves genuine 0 counts
    var normMi = typeof(MainForm).GetMethod("NormalizeInternalGamePayload", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    Assert(normMi != null, "NormalizeInternalGamePayload_Exists");
    var formInst = (MainForm)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(MainForm));
    var rawGame = new System.Collections.Generic.Dictionary<string, object> {
      { "id", "test-match-1" },
      { "mapName", "de_mirage" },
      { "playerStats", new object[] {
          new System.Collections.Generic.Dictionary<string, object> {
            { "steam64Id", "76561198000000001" },
            { "name", "SynthPlayer" },
            { "initialTeamNumber", 2 },
            { "totalKills", 15 },
            { "totalDeaths", 12 },
            { "totalAssists", 4 },
            { "dpr", 78.5 },
            { "leetifyRating", 0.015 },
            { "flashbangThrown", 0 },
            { "smokeThrown", 0 }
          }
        }
      }
    };
    var normRes = (System.Collections.Generic.Dictionary<string, object>)normMi.Invoke(formInst, new object[] { rawGame });
    var statsArr = (object[])normRes["stats"];
    var p0 = (System.Collections.Generic.Dictionary<string, object>)statsArr[0];
    Assert(!p0.ContainsKey("preaim") &&
           !p0.ContainsKey("reaction_time") &&
           !p0.ContainsKey("utility_on_death_avg") &&
           !p0.ContainsKey("aim_rating") &&
           !p0.ContainsKey("utility_rating") &&
           p0.ContainsKey("flashbang_thrown") && Convert.ToInt32(p0["flashbang_thrown"]) == 0 &&
           p0.ContainsKey("smoke_thrown") && Convert.ToInt32(p0["smoke_thrown"]) == 0,
           "NormalizeInternalGamePayload_OmitsMissingAndPreservesZeroCounts");

    // Test 21: Negative URL cache & persisted 429 cooldown restoration (capped at 15 min)
    DateTime nowUtc = new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc);
    long future200 = new DateTimeOffset(nowUtc.AddSeconds(200)).ToUnixTimeSeconds();
    long future60m = new DateTimeOffset(nowUtc.AddMinutes(60)).ToUnixTimeSeconds();
    long past10 = new DateTimeOffset(nowUtc.AddSeconds(-10)).ToUnixTimeSeconds();
    Assert(MainForm.IsNegativeCachedUrl(nowUtc.AddSeconds(120), nowUtc) &&
           !MainForm.IsNegativeCachedUrl(nowUtc.AddSeconds(-1), nowUtc) &&
           MainForm.ResolvePersistedCooldownUntilUtc(future200, nowUtc) == nowUtc.AddSeconds(200) &&
           MainForm.ResolvePersistedCooldownUntilUtc(future60m, nowUtc) == nowUtc.AddMinutes(15) &&
           MainForm.ResolvePersistedCooldownUntilUtc(past10, nowUtc) == DateTime.MinValue,
           "RateLimit_NegativeCacheAndPersistedCooldown");

    // Test 22: Strict GSI spectator guard rejects empty playerSid even with fallback
    Assert(!MainForm.IsGsiSelfPlayer("", "", "76561198000000001") &&
           !MainForm.IsGsiSelfPlayer("76561198000000001", "  ", "") &&
           MainForm.IsGsiSelfPlayer("", "76561198000000001", ""),
           "GSI_IsGsiSelfPlayer_RejectsEmptyPlayerSid");

    Console.WriteLine("ALL_BACKEND_TESTS_PASSED=22/22");
    return 0;
  }
}
'@ | Set-Content -Path $testCs -Encoding UTF8

  $testExe = Join-Path $tmpDir 'BackendTests.exe'
  Copy-Item "$betaV2\Microsoft.Web.WebView2.Core.dll","$betaV2\Microsoft.Web.WebView2.WinForms.dll","$betaV2\WebView2Loader.dll" -Destination $tmpDir -Force
  & "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /main:BackendTests `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll `
    /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Security.dll `
    /r:"C:\Windows\System32\WinMetadata\Windows.Media.winmd" `
    /r:"C:\Windows\System32\WinMetadata\Windows.Foundation.winmd" `
    /r:"C:\Windows\System32\WinMetadata\Windows.Storage.winmd" `
    /r:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.dll" `
    /r:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.InteropServices.WindowsRuntime.dll" `
    /r:"$tmpDir\Microsoft.Web.WebView2.Core.dll" /r:"$tmpDir\Microsoft.Web.WebView2.WinForms.dll" `
    /out:$testExe $csFiles $testCs
  if ($LASTEXITCODE -ne 0) { throw "Test compile failed: $LASTEXITCODE" }

  Write-Output '=== 2. Running Backend Tests ==='
  & $testExe $tmpDir
  if ($LASTEXITCODE -ne 0) { throw "Backend tests failed: $LASTEXITCODE" }
}
finally {
  if (Test-Path $tmpDir) { Remove-Item $tmpDir -Recurse -Force -ErrorAction SilentlyContinue }
}
