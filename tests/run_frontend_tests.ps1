$ErrorActionPreference = "Stop"

$betaRoot = Split-Path -Parent $PSScriptRoot
$edgeExe = "C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if (-not (Test-Path $edgeExe)) {
  throw "Microsoft Edge not found at $edgeExe"
}

$tmpDir = Join-Path $env:TEMP ("leetify_v52_fe_test_" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null

# Pick a free TCP port for local HTTP ES-module serving
$tcp = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
$tcp.Start()
$port = $tcp.LocalEndpoint.Port
$tcp.Stop()
$prefix = "http://localhost:$port/"

$testHarnessJs = @'
<script type="module">
function waitReady(timeoutMs = 8000) {
  if (window.__DASHBOARD_READY__) return Promise.resolve();
  return new Promise((resolve, reject) => {
    const t = setTimeout(() => reject(new Error("Dashboard module did not finish initializing within " + timeoutMs + "ms")), timeoutMs);
    window.addEventListener("dashboard:ready", () => { clearTimeout(t); resolve(); }, { once: true });
  });
}

(async () => {
  const results = [];
  const assert = (name, cond, detail) => {
    results.push({ name, ok: Boolean(cond), detail: detail || "" });
  };
  try {
    await waitReady();
    const {
      RANK_BENCHMARKS, state, buildCoachingInsights, renderCoachingCardHtml,
      parsePlayerStats, renderOverallModalContent, renderRecordsView, renderHomeSummaryStrip,
      openSettingsModal, closeSettingsModal, toggleClearKeyConfirm, submitSettingsApiKey,
      handleHostMessage, renderGsiLiveBar, setLanguage, trimmedMean, lerpBench,
      filterSettingsSearch, toggleWeeklyGoal, bindGlobalEventsOnce, renderMatchListPanel,
      renderStandaloneCompareView, renderDiagnosticView, setMatchDetailTab
    } = window;

    const b10 = RANK_BENCHMARKS["10k"];
    const base10 = () => ({ csGood: b10.csGood, preaim: b10.preaim, ttd: b10.ttd, uDeath: b10.uDeath, trade: b10.trade, spray: b10.sprayAcc, util: b10.util });

    const r0 = buildCoachingInsights(Object.assign(base10(), { trade: 0 }), b10, { sampleSize: 10 });
    assert("trade_0_is_weakness", r0.status === "improve" && r0.validCount === 7 && r0.items.some(x => x.key === "trade"), JSON.stringify(r0));

    const r1 = buildCoachingInsights(Object.assign(base10(), { trade: 1 }), b10, { sampleSize: 10 });
    assert("trade_1_is_weakness", r1.status === "improve" && r1.validCount === 7 && r1.items.some(x => x.key === "trade"), JSON.stringify(r1));

    const r45 = buildCoachingInsights(Object.assign(base10(), { trade: 45 }), b10, { sampleSize: 10 });
    assert("trade_45_on_target", r45.status === "on_target" && r45.validCount === 7, JSON.stringify(r45));

    const rNull = buildCoachingInsights(Object.assign(base10(), { trade: null }), b10, { sampleSize: 10 });
    assert("trade_null_excluded_not_exceeds", rNull.status === "on_target" && rNull.validCount === 6 && !rNull.items.some(x => x.key === "trade"), JSON.stringify(rNull));

    const rAllNull = buildCoachingInsights({ csGood: null, preaim: null, ttd: null, uDeath: null, trade: null, spray: null, util: null }, b10, { sampleSize: 0 });
    assert("all_null_insufficient", rAllNull.status === "insufficient" && rAllNull.validCount === 0, JSON.stringify(rAllNull));

    const rPartBetter = buildCoachingInsights({ csGood: b10.csGood + 10, preaim: b10.preaim - 2, ttd: b10.ttd - 50, uDeath: b10.uDeath - 80, trade: null, spray: b10.sprayAcc + 5, util: b10.util + 10 }, b10, { sampleSize: 12 });
    assert("partial_null_never_exceeds_all", rPartBetter.status === "on_target" && rPartBetter.validCount === 6, JSON.stringify(rPartBetter));

    const rPartWeak = buildCoachingInsights({ csGood: 60, preaim: null, ttd: null, uDeath: null, trade: null, spray: null, util: null }, b10, { sampleSize: 5 });
    assert("partial_null_reports_weakness", rPartWeak.status === "improve" && rPartWeak.validCount === 1 && rPartWeak.items[0].key === "csGood", JSON.stringify(rPartWeak));

    const rInvPre = buildCoachingInsights(Object.assign(base10(), { preaim: b10.preaim + 2 }), b10);
    const rInvTtd = buildCoachingInsights(Object.assign(base10(), { ttd: b10.ttd + 40 }), b10);
    const rInvUdOk = buildCoachingInsights(Object.assign(base10(), { uDeath: b10.uDeath + 20 }), b10);
    const rInvUdBad = buildCoachingInsights(Object.assign(base10(), { uDeath: b10.uDeath + 21 }), b10);
    const rInvPreZero = buildCoachingInsights(Object.assign(base10(), { preaim: 0 }), b10);
    assert("inverse_metrics_direction", rInvPre.status === "improve" && rInvPre.items[0].key === "preaim" && rInvTtd.status === "improve" && rInvTtd.items[0].key === "ttd" && rInvUdOk.status === "on_target" && rInvUdBad.status === "improve" && rInvUdBad.items[0].key === "uDeath" && rInvPreZero.validCount === 6, JSON.stringify({ pre: rInvPre.status, ttd: rInvTtd.status, udOk: rInvUdOk.status, udBad: rInvUdBad.status, preZero: rInvPreZero.validCount }));

    const rExc = buildCoachingInsights({ csGood: b10.csGood + 5, preaim: b10.preaim - 1.5, ttd: b10.ttd - 40, uDeath: b10.uDeath - 50, trade: b10.trade + 5, spray: b10.sprayAcc + 4, util: b10.util + 6 }, b10, { sampleSize: 20 });
    assert("all_7_strictly_better_exceeds", rExc.status === "exceeds_all" && rExc.validCount === 7, JSON.stringify(rExc));

    const rMany = buildCoachingInsights({ csGood: 30, preaim: 18, ttd: 900, uDeath: 700, trade: 10, spray: 10, util: 20 }, b10);
    assert("top3_limit_and_order", rMany.items.length === 3 && rMany.items[0].score >= rMany.items[1].score && rMany.items[1].score >= rMany.items[2].score, JSON.stringify(rMany.items.map(i => i.key)));

    const synthSid = "76561198000000001";
    const mkMatch = (id, ts, tradeAtt, tradeSuc, preaimVal, reactVal, udVal, csVal, sprVal) => ({
      id, map_name: "de_mirage", finished_at: ts, data_source: "matchmaking",
      team_scores: [{ team_number: 2, score: 13 }, { team_number: 3, score: 9 }],
      stats: [{
        steam64_id: synthSid, name: "DemoPlayer", initial_team_number: 2,
        total_kills: 20, total_deaths: 14, total_assists: 4, total_hs_kills: 10,
        dpr: 82, leetify_rating: 0.02, t_leetify_rating: 0.03, ct_leetify_rating: 0.01,
        accuracy_enemy_spotted: 0.32, accuracy_head: 0.18, accuracy: 0.20,
        counter_strafing_shots_good_ratio: csVal, spray_accuracy: sprVal, preaim: preaimVal,
        reaction_time: reactVal, utility_on_death_avg: udVal,
        trade_kill_attempts: tradeAtt, trade_kills_succeed: tradeSuc,
        aim_rating: 55, utility_rating: 56
      }]
    });
    const parsedMissing = parsePlayerStats({ steam64_id: synthSid, name: "DemoPlayer", initial_team_number: 2, total_kills: 10, total_deaths: 10 }, false);
    assert("parsePlayerStats_missing_raw_null", parsedMissing.uDeathRaw === null && parsedMissing.reactMsRaw === null && parsedMissing.preaimRaw === null && parsedMissing.csGoodRaw === null && parsedMissing.sprayAccRaw === null, JSON.stringify({ u: parsedMissing.uDeathRaw, r: parsedMissing.reactMsRaw }));

    state.steam64 = synthSid; state.userName = "DemoPlayer"; state.rankBenchKey = "10k";
    state.profiles[synthSid] = { steam64_id: synthSid, name: "DemoPlayer", winrate: 0.5, total_matches: 1, ranks: { premier: 12000 }, rating: { aim: 55, utility: 56, leetify: 0.02 }, stats: {} };

    state.matches = [mkMatch("m-zero", "2026-12-28T10:00:00Z", 5, 0, 9.15, 0.61, 261, 0.75, 0.32)];
    state.myData.matches = state.matches; state.recordsTf = "m25";
    renderOverallModalContent({ steam64: synthSid, userName: "DemoPlayer", profile: state.profiles[synthSid] });
    renderRecordsView();
    const profCoachHtmlA = (document.getElementById("ovBody") || {}).innerHTML || "";
    const recCoachHtmlA = (document.getElementById("rvCoachingBox") || {}).innerHTML || "";
    assert("parity_0_of_5_trade_both_pages", profCoachHtmlA.includes("補槍轉換率") && recCoachHtmlA.includes("補槍轉換率") && profCoachHtmlA.includes("7/7") && recCoachHtmlA.includes("7/7"), "");

    state.matches = [mkMatch("m-none", "2026-12-28T10:00:00Z", 0, 0, 9.15, 0.61, 261, 0.75, 0.32)];
    state.myData.matches = state.matches;
    renderOverallModalContent({ steam64: synthSid, userName: "DemoPlayer", profile: state.profiles[synthSid] });
    renderRecordsView();
    const profCoachHtmlB = (document.getElementById("ovBody") || {}).innerHTML || "";
    const recCoachHtmlB = (document.getElementById("rvCoachingBox") || {}).innerHTML || "";
    assert("parity_0_of_0_trade_excluded_both", !profCoachHtmlB.includes("補槍轉換率") && !recCoachHtmlB.includes("補槍轉換率") && profCoachHtmlB.includes("6/7") && recCoachHtmlB.includes("6/7"), "");

    renderHomeSummaryStrip();
    const hsHtml = (document.getElementById("homeSummaryStrip") || {}).innerHTML || "";
    assert("home_summary_strip_3_cards", hsHtml.includes("最近一場") && hsHtml.includes("今日摘要") && hsHtml.includes("最優先改善項目"), "");

    assert("no_legacy_apiKeySetIn", !document.getElementById("apiKeySetIn"), "");
    openSettingsModal();
    const tabGenVisible = !document.getElementById("setTabGeneral").classList.contains("hidden");
    const tabAppHidden = document.getElementById("setTabAppear").classList.contains("hidden");
    const splashInsideAppear = Boolean(document.getElementById("setTabAppear").querySelector("#spModeBw"));
    toggleClearKeyConfirm(true);
    document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape" }));
    const modalClosed = document.getElementById("settingsModal").classList.contains("hidden");
    const confirmClosed = document.getElementById("clearKeyConfirmBar").classList.contains("hidden");
    assert("settings_default_general_splash_and_escape", tabGenVisible && tabAppHidden && splashInsideAppear && modalClosed && confirmClosed, JSON.stringify({ tabGenVisible, tabAppHidden, splashInsideAppear, modalClosed, confirmClosed }));

    state.apiKeyStatus = { hasKey: false, result: "ok", pending: false };
    document.getElementById("settingsApiKeyIn").value = "synthetic-dummy-key-value";
    submitSettingsApiKey();
    const pillAfterSubmit = document.getElementById("apiKeyStatusPill").textContent;
    const msgAfterSubmit = document.getElementById("apiKeyMsgText").textContent;
    const inputCleared = document.getElementById("settingsApiKeyIn").value === "";
    handleHostMessage({ type: "apiKeyStatus", hasKey: true, result: "saved" });
    const pillSaved = document.getElementById("apiKeyStatusPill").textContent;
    handleHostMessage({ type: "apiKeyStatus", hasKey: false, result: "decrypt_failed" });
    const pillErr = document.getElementById("apiKeyStatusPill").textContent;
    handleHostMessage({ type: "apiKeyStatus", hasKey: false, result: "cleared" });
    const pillCleared = document.getElementById("apiKeyStatusPill").textContent;
    assert("apiKeyStatus_lifecycle", !msgAfterSubmit.includes("已以 DPAPI 加密儲存") && inputCleared && pillAfterSubmit.includes("尚未設定") && pillSaved.includes("已加密設定") && pillErr.includes("金鑰異常") && pillCleared.includes("尚未設定"), "");

    handleHostMessage({ type: "syncState", status: "disabled", autoSyncEnabled: false, autoSyncRunning: false, mode: 1, intervalMin: 3, cooldownSec: 0, lastSuccessUtc: "" });
    const sDis = document.getElementById("syncRealBadge").textContent;
    handleHostMessage({ type: "syncState", status: "paused", autoSyncEnabled: true, autoSyncRunning: false, mode: 0, intervalMin: 3, cooldownSec: 0, lastSuccessUtc: "" });
    const sPau = document.getElementById("syncRealBadge").textContent;
    handleHostMessage({ type: "syncState", status: "cooldown", autoSyncEnabled: true, autoSyncRunning: true, mode: 1, intervalMin: 3, cooldownSec: 45, lastSuccessUtc: "" });
    const sCld = document.getElementById("syncRealBadge").textContent;
    handleHostMessage({ type: "syncState", status: "idle", autoSyncEnabled: true, autoSyncRunning: true, mode: 1, intervalMin: 5, cooldownSec: 0, lastSuccessUtc: "2026-12-29T12:00:00Z" });
    const sIdl = document.getElementById("syncRealBadge").textContent;
    assert("syncState_distinguishes_modes", sDis.includes("關閉") && sPau.includes("50/50") && sCld.includes("45") && sIdl.includes("運作中"), "");

    setLanguage("en");
    const coachEn = renderCoachingCardHtml(Object.assign(base10(), { trade: 0 }), b10, { sampleSize: 10 });
    const settingsTxtEn = document.getElementById("settingsModal").textContent.replace(/繁體中文/g, "");
    const hasCjkCoachEn = /[\u4e00-\u9fff]/.test(coachEn);
    const hasCjkSettingsEn = /[\u4e00-\u9fff]/.test(settingsTxtEn);
    setLanguage("zh");
    const coachZh = renderCoachingCardHtml(Object.assign(base10(), { trade: 0 }), b10, { sampleSize: 10 });
    assert("lang_round_trip_en_clean", !hasCjkCoachEn && !hasCjkSettingsEn && coachZh.includes("補槍轉換率"), JSON.stringify({ hasCjkCoachEn, hasCjkSettingsEn }));

    renderGsiLiveBar({
      active: true, map: "de_mirage", phase: "live", roundPhase: "freezetime", bombState: "planted",
      round: 5, ctScore: 3, tScore: 2, ctConsecLosses: 2, tConsecLosses: 0, ctTimeouts: 1, tTimeouts: 1,
      roundWins: [{ round: 1, team: "CT" }, { round: 2, team: "T" }],
      playerName: "DemoPlayer", playerTeam: "CT", isSpectating: true, spectatingName: "TeammateX",
      kills: 9, deaths: 4, assists: 2, mvps: 1, liveKd: 2.25, liveAdr: 102,
      health: 0, armor: 100, helmet: true, defuseKit: true, money: 5200, equipValue: 4950,
      weapons: { primary: "M4A1-S", primaryAmmo: 20, primaryAmmoReserve: 80, secondary: "USP-S", grenades: ["Smoke", "Flash", "Flash"], hasC4: false },
      buyAdvice: { callType: "FULL_BUY", callLabelZh: "全起 FULL BUY", callLabelEn: "FULL BUY", recommendedPrimary: "M4A1-S ($2900) / M4A4 ($3000)", recommendedSecondary: "USP-S", recommendedGear: "已有防具", recommendedUtility: "Smoke · Flash×2 · Incendiary", estimatedCost: 4100, nextRoundMinMoney: 3550, reasonZh: "經濟充足。", reasonEn: "Healthy economy." },
      gsiSyncState: "synced", gsiSyncedMatchLabel: "MIRAGE 13:9"
    });
    const gsiZhTxt = (document.getElementById("gsiLiveBar") || {}).textContent || "";
    setLanguage("en");
    const gsiEnTxt = (document.getElementById("gsiLiveBar") || {}).textContent || "";
    const gsiEnHasCjk = /[\u4e00-\u9fff]/.test(gsiEnTxt);
    setLanguage("zh");
    assert("gsi_bar_spectate_weapons_buy_advice", gsiZhTxt.includes("TeammateX") && gsiZhTxt.includes("已鎖定本人數據") && gsiZhTxt.includes("M4A1-S") && gsiZhTxt.includes("全起 FULL BUY") && gsiZhTxt.includes("已停止刷新") && !gsiEnHasCjk, "");

    handleHostMessage({ type: "syncState", status: "gsi_awaiting", autoSyncEnabled: true, autoSyncRunning: true, mode: 1, intervalMin: 3, cooldownSec: 0, lastSuccessUtc: "", gsiSyncedMatchLabel: "" });
    const stAwaitZh = document.getElementById("syncRealBadge").textContent;
    handleHostMessage({ type: "syncState", status: "gsi_synced", autoSyncEnabled: true, autoSyncRunning: false, mode: 1, intervalMin: 3, cooldownSec: 0, lastSuccessUtc: "", gsiSyncedMatchLabel: "MIRAGE 13:9" });
    const stSyncZh = document.getElementById("syncRealBadge").textContent;
    setLanguage("en");
    const stSyncEn = document.getElementById("syncRealBadge").textContent;
    setLanguage("zh");
    assert("syncState_gsi_lifecycle", stAwaitZh.includes("等待上一局") && stSyncZh.includes("已停止刷新") && stSyncZh.includes("MIRAGE 13:9") && stSyncEn.includes("Stopped") && !/[\u4e00-\u9fff]/.test(stSyncEn), "");

    assert("trimmedMean_drops_outliers", trimmedMean([1,50,50,50,50,50,50,50,50,999], 0.1) === 50 && trimmedMean([10,20,30], 0.1) === 20, "");
    const lb9999 = lerpBench(9999), lb10000 = lerpBench(10000), lb12500 = lerpBench(12500);
    assert("lerpBench_interpolates_continuously", Math.abs(lb9999.aim - lb10000.aim) < 0.05 && lb12500.aim > lb10000.aim && lb12500.aim < RANK_BENCHMARKS["15k"].aim, "");

    const rLow = buildCoachingInsights({ csGood: 40, preaim: 14, ttd: 750, uDeath: 500, trade: 10, spray: 15, util: 20 }, b10, { sampleSize: 2 });
    const rHigh = buildCoachingInsights({ csGood: 40, preaim: 14, ttd: 750, uDeath: 500, trade: 10, spray: 15, util: 20 }, b10, { sampleSize: 10 });
    assert("coaching_low_confidence_sample_gate", rLow.lowConfidence === true && rLow.items.length === 1 && rHigh.lowConfidence === false && rHigh.items.length === 3, "");

    const rTrend = buildCoachingInsights(Object.assign(base10(), { csGood: 65, trade: 35 }), b10, { sampleSize: 12, trends: { csGood: 5, trade: -5 } });
    assert("coaching_trend_reweights_weakness", rTrend.items[0].key === "trade" && rTrend.items[0].trendDir === "down" && rTrend.items[1].trendDir === "up", "");

    handleHostMessage({ type: "media", active: true, app: "Chrome.YT", title: "<img src=x onerror=alert(1)> Song", artist: "Demo Artist", art: "", playing: true, ytMusicOpen: false });
    const dockZh = document.getElementById("mediaDock").innerHTML;
    const dockTxtZh = document.getElementById("mdTitle").textContent;
    setLanguage("en");
    const dockEnTxt = document.getElementById("mediaDock").textContent;
    setLanguage("zh");
    assert("media_dock_renders_and_escapes_xss_bilingual", !dockZh.includes("<img src=x") && dockTxtZh.includes("<img src=x") && !/[\u4e00-\u9fff]/.test(dockEnTxt), "");

    openSettingsModal();
    filterSettingsSearch("gsi");
    const syncVisSearch = !document.getElementById("setTabSync").classList.contains("hidden");
    const genHidSearch = document.getElementById("setTabGeneral").classList.contains("hidden");
    filterSettingsSearch("");
    const genRestored = !document.getElementById("setTabGeneral").classList.contains("hidden");
    closeSettingsModal();
    state.weeklyGoals = [];
    toggleWeeklyGoal("trade", "補槍轉換率", 45);
    const cardGoalHtml = renderCoachingCardHtml(Object.assign(base10(), { trade: 0 }), b10, { sampleSize: 10 });
    assert("settings_search_and_weekly_goal_pin", syncVisSearch && genHidSearch && genRestored && state.weeklyGoals.length === 1 && cardGoalHtml.includes("coach-goal-pill"), "");

    // NEW Modularization Tests (28-30)
    assert("es_modules_loaded_and_manifest_complete", window.__DASHBOARD_READY__ === true && Array.isArray(window.__DASHBOARD_MODULES__) && window.__DASHBOARD_MODULES__.length >= 26, JSON.stringify({ ready: window.__DASHBOARD_READY__, modCount: (window.__DASHBOARD_MODULES__ || []).length }));

    const secondBind = bindGlobalEventsOnce();
    assert("no_duplicate_event_binding_on_reinit", secondBind === false, JSON.stringify({ secondBind }));

    renderMatchListPanel();
    setMatchDetailTab("rounds");
    renderStandaloneCompareView();
    renderDiagnosticView();
    assert("end_to_end_match_compare_diagnostic_views_render", Boolean(document.getElementById("mlTableBody")) && Boolean(document.getElementById("cmpViewBody") || document.getElementById("compareView")) && Boolean(document.getElementById("diagBody")), "");
  } catch (err) {
    assert("runtime_exception", false, String(err && err.stack ? err.stack : err));
  }
  const passed = results.filter(r => r.ok).length;
  document.title = "TEST_RESULT:" + JSON.stringify({ passed, total: results.length, results });
})();
</script>
'@

# Start lightweight background HTTP server runspace serving beta v2/
$rs = [System.Management.Automation.Runspaces.RunspaceFactory]::CreateRunspace()
$rs.Open()
$ps = [System.Management.Automation.PowerShell]::Create()
$ps.Runspace = $rs
[void]$ps.AddScript({
  param($rootDir, $urlPrefix, $harnessScript)
  $listener = New-Object System.Net.HttpListener
  $listener.Prefixes.Add($urlPrefix)
  $listener.Start()
  $mimeMap = @{ ".html" = "text/html; charset=utf-8"; ".js" = "application/javascript; charset=utf-8"; ".css" = "text/css; charset=utf-8"; ".png" = "image/png"; ".svg" = "image/svg+xml"; ".json" = "application/json; charset=utf-8" }
  try {
    while ($listener.IsListening) {
      $ctx = $listener.GetContext()
      $rel = $ctx.Request.Url.AbsolutePath.TrimStart('/')
      if ($rel -eq "__test_harness__.html") {
        $html = [System.IO.File]::ReadAllText((Join-Path $rootDir "dashboard.html"), [System.Text.Encoding]::UTF8)
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($html.Replace("</body>", $harnessScript + "`r`n</body>"))
        $ctx.Response.ContentType = "text/html; charset=utf-8"
        $ctx.Response.ContentLength64 = $bytes.Length
        $ctx.Response.OutputStream.Write($bytes, 0, $bytes.Length)
        $ctx.Response.Close()
        continue
      }
      if ($rel -eq "__stop__") {
        $ctx.Response.StatusCode = 200
        $ctx.Response.Close()
        break
      }
      $full = [System.IO.Path]::GetFullPath((Join-Path $rootDir ($rel.Replace('/', '\'))))
      if (-not $full.StartsWith($rootDir, [System.StringComparison]::OrdinalIgnoreCase) -or -not (Test-Path $full -PathType Leaf)) {
        $ctx.Response.StatusCode = 404
        $ctx.Response.Close()
        continue
      }
      $ext = [System.IO.Path]::GetExtension($full).ToLowerInvariant()
      $ctx.Response.ContentType = if ($mimeMap.ContainsKey($ext)) { $mimeMap[$ext] } else { "application/octet-stream" }
      $b = [System.IO.File]::ReadAllBytes($full)
      $ctx.Response.ContentLength64 = $b.Length
      $ctx.Response.OutputStream.Write($b, 0, $b.Length)
      $ctx.Response.Close()
    }
  } catch { } finally {
    try { $listener.Stop(); $listener.Close() } catch { }
  }
}).AddArgument($betaRoot).AddArgument($prefix).AddArgument($testHarnessJs)
$asyncHandle = $ps.BeginInvoke()

try {
  Start-Sleep -Milliseconds 300
  $udDir = Join-Path $tmpDir "edge_ud"
  $outFile = Join-Path $tmpDir "edge_out.html"
  $errFile = Join-Path $tmpDir "edge_err.txt"
  $testUrl = $prefix + "__test_harness__.html"
  $proc = Start-Process -FilePath $edgeExe -ArgumentList @(
    "--headless=new", "--disable-gpu", "--no-sandbox",
    "--user-data-dir=`"$udDir`"",
    "--virtual-time-budget=8000",
    "--dump-dom",
    "`"$testUrl`""
  ) -RedirectStandardOutput $outFile -RedirectStandardError $errFile -Wait -PassThru -NoNewWindow

  $dom = if (Test-Path $outFile) { [System.IO.File]::ReadAllText($outFile, [System.Text.Encoding]::UTF8) } else { "" }
  $tm = [regex]::Match($dom, '(?s)<title>TEST_RESULT:(.*?)</title>')
  if (-not $tm.Success) {
    $errTxt = if (Test-Path $errFile) { [System.IO.File]::ReadAllText($errFile, [System.Text.Encoding]::UTF8) } else { "" }
    Write-Host ("ExitCode=" + $proc.ExitCode + " DOMLen=" + $dom.Length + " Err=" + $errTxt.Substring(0, [Math]::Min(1200, $errTxt.Length)))
    throw "Did not receive TEST_RESULT from headless Edge."
  }
  $jsonText = [System.Net.WebUtility]::HtmlDecode($tm.Groups[1].Value)
  $res = $jsonText | ConvertFrom-Json
  foreach ($r in $res.results) {
    if ($r.ok) { Write-Host ("PASS: " + $r.name) }
    else { Write-Host ("FAIL: " + $r.name + " -> " + $r.detail) }
  }
  if ($res.passed -ne $res.total) {
    throw ("Frontend tests failed: " + $res.passed + "/" + $res.total)
  }
  Write-Host ("ALL_FRONTEND_TESTS_PASSED=" + $res.passed + "/" + $res.total)
} finally {
  try { (New-Object System.Net.WebClient).DownloadString($prefix + "__stop__") | Out-Null } catch { }
  try { $ps.EndInvoke($asyncHandle) | Out-Null } catch { }
  try { $ps.Dispose(); $rs.Close(); $rs.Dispose() } catch { }
  Remove-Item -Path $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
}
