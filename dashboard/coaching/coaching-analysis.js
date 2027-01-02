// Module: coaching/coaching-analysis.js (DAG rank 13)
import { RANK_BENCHMARKS, state } from "../core/dashboard-state.js";
import { estimateSkillRankPure } from "../core/rank-engine.js";
import { lerpBench } from "../core/dashboard-utils.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const getBlendedExternalData = (...args) => callHook("getBlendedExternalData", ...args);
const renderDiagnosticView = (...args) => callHook("renderDiagnosticView", ...args);
const renderRecordsView = (...args) => callHook("renderRecordsView", ...args);

export function normCoachingVal(raw, min, max, allowZero) {
  if (raw === null || raw === undefined || raw === "" || typeof raw === "boolean") return null;
  const n = Number(raw);
  if (!Number.isFinite(n)) return null;
  if (!allowZero && n === 0) return null;
  if (n < min || n > max) return null;
  return n;
}


export function buildCoachingInsights(m, bench, meta) {
  const en = state.lang === "en";
  const src = (m && typeof m === "object") ? m : {};
  const b = bench || RANK_BENCHMARKS["10k"];
  const csGood = normCoachingVal(src.csGood, 0, 100, true);
  const preaim = normCoachingVal(src.preaim, 0, 45, false);
  const ttd = normCoachingVal(src.ttd, 1, 5000, false);
  const uDeath = normCoachingVal(src.uDeath, 0, 16000, true);
  const trade = normCoachingVal(src.trade, 0, 100, true);
  const spray = normCoachingVal(src.spray, 0, 100, true);
  const util = normCoachingVal(src.util, 0, 100, true);

  const defs = [
    { key: "csGood", val: csGood, ref: b.csGood, lower: false, tol: 0, weight: 1.7, critGap: 10,
      title: en ? "Counter-Strafing" : "急停精準度",
      fmt: v => `${Math.round(v)}% vs ${b.csGood}%`,
      tip: en ? "Tap opposite A/D key to fully stop before firing your first rifle bullet." : "開第一槍前先反向輕點 A/D 完全急停，避免移動開火擴散。" },
    { key: "preaim", val: preaim, ref: b.preaim, lower: true, tol: 0, weight: 4.2, critGap: 2.2,
      title: en ? "Crosshair Placement" : "預瞄角度",
      fmt: v => `${v.toFixed(1)}° vs ${b.preaim}°`,
      tip: en ? "Keep crosshair locked at head level on common peek angles instead of wide-flicking." : "過點時準心貼齊常見架槍位爆頭線，減少大幅度甩槍修正。" },
    { key: "ttd", val: ttd, ref: b.ttd, lower: true, tol: 0, weight: 1 / 7.5, critGap: 70,
      title: en ? "Time to Damage (TTD)" : "反應與首發命中",
      fmt: v => `${Math.round(v)}ms vs ${b.ttd}ms`,
      tip: en ? "Pre-fire common angles with peekers' advantage rather than holding static exposed angles." : "多利用主動拉槍優勢預開常見位，避免靜止乾架被先看到。" },
    { key: "uDeath", val: uDeath, ref: b.uDeath, lower: true, tol: 20, weight: 1 / 7.0, critGap: 95,
      title: en ? "Unused Utility on Death" : "陣亡未用道具",
      fmt: v => `$${Math.round(v)} vs $${b.uDeath}`,
      tip: en ? "Spend flashes/smokes early for map control before taking 50/50 entry duels." : "對槍前先交閃或煙搶圖控，避免帶著滿身道具直接陣亡。" },
    { key: "trade", val: trade, ref: b.trade, lower: false, tol: 0, weight: 1.3, critGap: 10,
      title: en ? "Trade Kill Conversion" : "補槍轉換率",
      fmt: v => `${Math.round(v)}% vs ${b.trade}%`,
      tip: en ? "Stay within 1-second swing distance of your entry fragger to guarantee instant trades." : "進攻時與突破手保持一步跟槍距離，隊友接敵瞬間同步拉出補槍。" },
    { key: "spray", val: spray, ref: b.sprayAcc, lower: false, tol: 0, weight: 1.6, critGap: 6,
      title: en ? "Spray Control" : "掃射壓槍命中",
      fmt: v => `${Math.round(v)}% vs ${b.sprayAcc}%`,
      tip: en ? "Reset after 5-6 bullets at medium range instead of committing to full 20-round sprays." : "中遠距離打 5~6 發沒死就拉回掩體重置後座力，避免硬壓到底。" },
    { key: "util", val: util, ref: b.util, lower: false, tol: 0, weight: 1.25, critGap: 12,
      title: en ? "Utility Impact" : "道具效益評分",
      fmt: v => `${Math.round(v)} vs ${b.util}`,
      tip: en ? "Pair pop-flashes with teammate swings and avoid dry-throwing grenades without follow-up." : "閃光盡量配合自己或隊友拉出時機，減少無後續跟進的空投道具。" }
  ];

  let validCount = 0;
  let strictBetterCount = 0;
  const trends = (meta && meta.trends && typeof meta.trends === "object") ? meta.trends : {};
  const weakItems = [];
  defs.forEach(d => {
    if (d.val === null) return;
    validCount++;
    const isWeak = d.lower ? (d.val > d.ref + d.tol) : (d.val < d.ref);
    const isStrictBetter = d.lower ? (d.val < d.ref) : (d.val > d.ref);
    if (isStrictBetter) strictBetterCount++;
    if (isWeak) {
      const gap = d.lower ? (d.val - d.ref) : (d.ref - d.val);
      const trRaw = Number(trends[d.key]);
      let trendMult = 1.0;
      let trendDir = "";
      if (Number.isFinite(trRaw) && Math.abs(trRaw) > 0) {
        if (trRaw > 0) { trendMult = 0.7; trendDir = "up"; }
        else { trendMult = 1.3; trendDir = "down"; }
      }
      weakItems.push({ key: d.key, score: gap * d.weight * trendMult, crit: gap >= d.critGap, title: d.title, gapTxt: d.fmt(d.val), tip: d.tip, target: d.ref, lower: d.lower, curVal: d.val, trendDir });
    }
  });
  weakItems.sort((a, b2) => b2.score - a.score);

  const totalMetrics = defs.length;
  const sampleSize = (meta && Number.isFinite(Number(meta.sampleSize))) ? Number(meta.sampleSize) : null;
  const lowConfidence = (sampleSize !== null && sampleSize > 0 && sampleSize < 5);
  const maxItems = (sampleSize !== null && sampleSize > 0 && sampleSize < 3) ? 1 : 3;
  let status = "on_target";
  let items = [];
  if (validCount === 0) {
    status = "insufficient";
    items = [{
      key: "insufficient", score: 0, insufficient: true,
      title: en ? "Insufficient Data" : "資料不足，無法評估",
      gapTxt: `0/${totalMetrics}`,
      tip: en ? "No valid coaching metrics were emitted for this period or match. Sync more games or try again later." : "目前區間或對局缺乏有效技術指標（無機會或未提供），同步更多對局後將自動產生建議。"
    }];
  } else if (weakItems.length > 0) {
    status = "improve";
    items = weakItems.slice(0, maxItems);
  } else if (validCount === totalMetrics && strictBetterCount === totalMetrics) {
    status = "exceeds_all";
    items = [{
      key: "exceeds_all", score: 0, good: true,
      title: en ? "Exceeds All Benchmarks!" : "全面超越目前牌位均標！",
      gapTxt: `${validCount}/${totalMetrics} · vs ${b.label}`,
      tip: en ? "All 7 evaluated gunplay & utility metrics strictly outperform your rank benchmark." : "7 項核心槍法與道具指標全數嚴格優於同段位均標，具備穩定上分實力！"
    }];
  } else {
    status = "on_target";
    items = [{
      key: "on_target", score: 0, good: true,
      title: validCount < totalMetrics
        ? (en ? "Evaluated Metrics On Target" : "已評估項目達標（部分缺漏）")
        : (en ? "Meets Rank Benchmark" : "核心指標已達標"),
      gapTxt: `${validCount}/${totalMetrics} · vs ${b.label}`,
      tip: validCount < totalMetrics
        ? (en ? `${validCount} of ${totalMetrics} metrics evaluated with no weak spots detected; missing metrics are excluded rather than treated as 0.` : `僅評分 ${validCount}/${totalMetrics} 項有效指標且暫無弱點；缺值或無機會項目不計分，不宣稱全面超越。`)
        : (en ? "Every evaluated metric meets or beats your rank tier benchmark." : "所有有效指標均已達到同段位均標，可持續維持穩定度。")
    }];
  }
  return { status, validCount, totalMetrics, sampleSize, lowConfidence, benchLabel: b.label, items };
}


export function getActiveRankBench(premHint) {
  const manual = state.rankBenchKey || "auto";
  if (manual !== "auto" && RANK_BENCHMARKS[manual]) return RANK_BENCHMARKS[manual];
  let p = premHint || 0;
  let isDefaultBenchmark = false;
  if (!p) {
    const focusSid = state.viewingFriendSteam64 || state.steam64;
    const prof = focusSid ? state.profiles[focusSid] : null;
    if (prof) {
      const blend = getBlendedExternalData(prof, focusSid);
      const est = estimateSkillRankPure(null, prof, { blend });
      p = blend.blendedPremier || (est.isDefaultBenchmark ? 0 : est.estPremier);
      if (!p) isDefaultBenchmark = true;
    } else {
      isDefaultBenchmark = true;
    }
  }
  const res = lerpBench(p || 10000);
  if (isDefaultBenchmark) res.isDefaultBenchmark = true;
  return res;
}

export function onRankBenchChanged(val) {
  state.rankBenchKey = val || "auto";
  const s1 = document.getElementById("rvRankBenchSelect");
  const s2 = document.getElementById("diagRankBenchSel");
  if (s1 && s1.value !== state.rankBenchKey) s1.value = state.rankBenchKey;
  if (s2 && s2.value !== state.rankBenchKey) s2.value = state.rankBenchKey;
  renderRecordsView();
  if (state.activeView === "diagnostic") renderDiagnosticView();
}

export function diagAvgPos(arr, fn) {
  let sum = 0, cnt = 0;
  for (let i = 0; i < arr.length; i++) {
    const v = fn(arr[i]);
    if (typeof v === "number" && !isNaN(v) && v > 0) { sum += v; cnt++; }
  }
  return cnt ? (sum / cnt) : null;
}

export function diagAvgNum(arr, fn) {
  let sum = 0, cnt = 0;
  for (let i = 0; i < arr.length; i++) {
    const v = fn(arr[i]);
    if (typeof v === "number" && !isNaN(v)) { sum += v; cnt++; }
  }
  return cnt ? (sum / cnt) : null;
}

export function diagClamp(v, lo, hi) { return Math.max(lo, Math.min(hi, v)); }

export function diagStatusFromScore(s) {
  if (s < 46) return "critical";
  if (s < 64) return "warning";
  if (s < 80) return "ok";
  return "strong";
}

export function diagStatusLabel(st, en) {
  if (st === "critical") return en ? "CRITICAL" : "嚴重短板";
  if (st === "warning") return en ? "NEEDS WORK" : "待加強";
  if (st === "strong") return en ? "STRENGTH" : "穩定優勢";
  return en ? "SOLID" : "尚可";
}

export function diagFmtSigned(v, dec) {
  if (v === null || v === undefined || isNaN(v)) return "--";
  const d = dec !== undefined ? dec : 2;
  return (v >= 0 ? "+" : "") + v.toFixed(d);
}


export function computeDiagnosticReport(rows, bench, prof) {
  const n = rows.length;
  if (n < 3) return { lowData: true, count: n };

  const wins = rows.filter(r => r.res === "W");
  const losses = rows.filter(r => r.res === "L");
  const ties = rows.filter(r => r.res === "T");
  const decided = wins.length + losses.length;
  const wr = decided ? Math.round((wins.length / decided) * 100) : 0;

  let streakType = "", streakCount = 0;
  for (let i = 0; i < rows.length; i++) {
    if (rows[i].res === "W" || rows[i].res === "L") {
      if (!streakType) { streakType = rows[i].res; streakCount = 1; }
      else if (rows[i].res === streakType) streakCount++;
      else break;
    }
  }

  const avgRating = diagAvgNum(rows, r => r.rating) || 0;
  const avgAdr = diagAvgPos(rows, r => r.adr) || 0;
  const avgKd = diagAvgNum(rows, r => r.kd) || 0;
  const avgHs = diagAvgPos(rows, r => r.hsPct) || 0;
  const avgT = diagAvgNum(rows, r => r.tRating);
  const avgCT = diagAvgNum(rows, r => r.ctRating);
  const avgPreaim = diagAvgPos(rows, r => r.preaim);
  const avgTtd = diagAvgPos(rows, r => r.reactMs);
  const avgCs = diagAvgPos(rows, r => r.csGood);
  const avgSpot = diagAvgPos(rows, r => r.accSpot);
  const avgHead = diagAvgPos(rows, r => r.accHead);
  const avgSpray = diagAvgPos(rows, r => r.sprayAcc);
  const avgSurv = diagAvgPos(rows, r => r.survPct);
  const avgUtil = diagAvgPos(rows, r => r.util);
  const avgHe = diagAvgPos(rows, r => r.heDmg);
  const avgUDeath = diagAvgPos(rows, r => r.uDeath);
  const avgAssists = diagAvgNum(rows, r => r.assists) || 0;

  const tradeSumSucc = rows.reduce((a, r) => a + (r.tradeSucc || 0), 0);
  const tradeSumAtt = rows.reduce((a, r) => a + (r.tradeAtt || 0), 0);
  const tradePct = tradeSumAtt > 0 ? (tradeSumSucc / tradeSumAtt) * 100 : null;

  const fHitSum = rows.reduce((a, r) => a + (r.fHitFoe || 0), 0);
  const fThrSum = rows.reduce((a, r) => a + (r.fThrown || 0), 0);
  const flashPer = fThrSum > 0 ? (fHitSum / fThrSum) : null;

  // Win vs Loss metrics
  const wRate = diagAvgNum(wins, r => r.rating), lRate = diagAvgNum(losses, r => r.rating);
  const wT = diagAvgNum(wins, r => r.tRating), lT = diagAvgNum(losses, r => r.tRating);
  const wCT = diagAvgNum(wins, r => r.ctRating), lCT = diagAvgNum(losses, r => r.ctRating);
  const wAdr = diagAvgPos(wins, r => r.adr), lAdr = diagAvgPos(losses, r => r.adr);
  const wKd = diagAvgNum(wins, r => r.kd), lKd = diagAvgNum(losses, r => r.kd);
  const wPre = diagAvgPos(wins, r => r.preaim), lPre = diagAvgPos(losses, r => r.preaim);
  const wTtd = diagAvgPos(wins, r => r.reactMs), lTtd = diagAvgPos(losses, r => r.reactMs);
  const wCs = diagAvgPos(wins, r => r.csGood), lCs = diagAvgPos(losses, r => r.csGood);
  const wSpot = diagAvgPos(wins, r => r.accSpot), lSpot = diagAvgPos(losses, r => r.accSpot);
  const wUDeath = diagAvgPos(wins, r => r.uDeath), lUDeath = diagAvgPos(losses, r => r.uDeath);
  const wTrA = wins.reduce((a, r) => a + (r.tradeAtt || 0), 0), wTrS = wins.reduce((a, r) => a + (r.tradeSucc || 0), 0);
  const lTrA = losses.reduce((a, r) => a + (r.tradeAtt || 0), 0), lTrS = losses.reduce((a, r) => a + (r.tradeSucc || 0), 0);
  const wTrade = wTrA > 0 ? (wTrS / wTrA) * 100 : null;
  const lTrade = lTrA > 0 ? (lTrS / lTrA) * 100 : null;

  // Loss Anatomy
  const closeLosses = losses.filter(r => r.isCloseGame).length;
  const carryLosses = losses.filter(r =>
    r.rating >= 0.3 &&
    ((r.allyAvgRating !== null && r.allyAvgRating <= -0.5) ||
     (r.enemyAvgAdr !== null && r.allyAvgAdr !== null && r.enemyAvgAdr - r.allyAvgAdr >= 10))
  ).length;
  const underperformLosses = losses.filter(r => r.rating <= -1.0).length;
  const underperformLossPct = losses.length ? (underperformLosses / losses.length) * 100 : 0;
  const closeLossPct = losses.length ? (closeLosses / losses.length) * 100 : 0;

  // Recent 5M vs Earlier trend
  const rec5 = rows.slice(0, Math.min(5, rows.length));
  const earlier = rows.slice(5);
  const rec5Rat = diagAvgNum(rec5, r => r.rating) || 0;
  const earlRat = earlier.length >= 2 ? (diagAvgNum(earlier, r => r.rating) || 0) : avgRating;
  const trendDrop = rec5Rat - earlRat;

  // Session Fatigue & Post-Loss Tilt Detection (chronological)
  const chrono = rows.slice().sort((a, b) => a.ts - b.ts);
  const sessBuckets = { g12: [], g34: [], g5p: [] };
  const tiltGames = [], freshGames = [];
  const GAP_MS = 90 * 60 * 1000;
  let gameInSess = 0;
  let prevRow = null;
  chrono.forEach(r => {
    if (!prevRow || (r.ts - prevRow.ts) > GAP_MS) {
      gameInSess = 1;
      freshGames.push(r);
    } else {
      gameInSess++;
      if (prevRow.res === "L") tiltGames.push(r);
      else freshGames.push(r);
    }
    r._sessGameIdx = gameInSess;
    if (gameInSess <= 2) sessBuckets.g12.push(r);
    else if (gameInSess <= 4) sessBuckets.g34.push(r);
    else sessBuckets.g5p.push(r);
    prevRow = r;
  });
  const bucketStat = (arr) => {
    const dec = arr.filter(x => x.res === "W" || x.res === "L");
    return {
      n: arr.length,
      wr: dec.length ? Math.round((dec.filter(x => x.res === "W").length / dec.length) * 100) : null,
      rat: diagAvgNum(arr, x => x.rating)
    };
  };
  const b12 = bucketStat(sessBuckets.g12);
  const b34 = bucketStat(sessBuckets.g34);
  const b5p = bucketStat(sessBuckets.g5p);
  const tiltStat = bucketStat(tiltGames);
  const freshStat = bucketStat(freshGames);
  const fatigueDrop = (b12.rat !== null && (b34.rat !== null || b5p.rat !== null))
    ? ((b5p.n >= 2 && b5p.rat !== null ? b5p.rat : b34.rat) - b12.rat) : 0;
  const tiltDrop = (tiltStat.n >= 2 && freshStat.n >= 2 && tiltStat.rat !== null && freshStat.rat !== null)
    ? (tiltStat.rat - freshStat.rat) : 0;

  // 6 Technical Pillars
  const pillars = [];

  // 1. Aim & Mechanics
  const aimParts = [];
  if (avgPreaim !== null) aimParts.push(diagClamp(72 + (bench.preaim - avgPreaim) * 9, 10, 100));
  if (avgTtd !== null) aimParts.push(diagClamp(72 + (bench.ttd - avgTtd) * 0.22, 10, 100));
  if (avgCs !== null) aimParts.push(diagClamp(72 + (avgCs - bench.csGood) * 1.9, 10, 100));
  if (avgSpot !== null) aimParts.push(diagClamp(72 + (avgSpot - bench.accSpot) * 2.4, 10, 100));
  if (avgHead !== null) aimParts.push(diagClamp(72 + (avgHead - bench.accHead) * 2.8, 10, 100));
  if (avgSpray !== null) aimParts.push(diagClamp(72 + (avgSpray - bench.sprayAcc) * 2.2, 10, 100));
  let aimScore = aimParts.length ? Math.round(aimParts.reduce((a, b) => a + b, 0) / aimParts.length) : 65;
  const csDrop = (wCs !== null && lCs !== null) ? (lCs - wCs) : 0;
  const preWorse = (wPre !== null && lPre !== null) ? (lPre - wPre) : 0;
  const ttdWorse = (wTtd !== null && lTtd !== null) ? (lTtd - wTtd) : 0;
  let aimCollapse = 0;
  if (csDrop <= -5) aimCollapse += 10;
  if (preWorse >= 1.0) aimCollapse += 8;
  if (ttdWorse >= 40) aimCollapse += 8;
  aimScore = Math.round(diagClamp(aimScore - aimCollapse * 0.65, 8, 99));
  const aimSt = diagStatusFromScore(aimScore);
  const aimSev = Math.round(diagClamp((100 - aimScore) + aimCollapse * 0.8 + (avgPreaim !== null && avgPreaim > bench.preaim + 1.2 ? 10 : 0), 0, 100));
  pillars.push({
    id: "aim",
    titleZh: "槍法與急停基礎", titleEn: "Aim & Mechanics",
    score: aimScore, severity: aimSev, status: aimSt,
    mainValStr: avgPreaim !== null ? `${avgPreaim.toFixed(1)}° / ${avgCs !== null ? Math.round(avgCs) + "%" : "--"}` : (avgCs !== null ? `${Math.round(avgCs)}% CS` : "--"),
    benchStr: `${bench.preaim.toFixed(1)}° / ${bench.csGood}%`,
    wlDeltaStr: csDrop !== 0 ? `CS ${diagFmtSigned(csDrop, 0)}%` : (ttdWorse !== 0 ? `TTD ${diagFmtSigned(ttdWorse, 0)}ms` : "--"),
    evidenceZh: `預瞄 ${avgPreaim !== null ? avgPreaim.toFixed(1) + "°" : "--"}（均標 ${bench.preaim.toFixed(1)}°）· 急停 ${avgCs !== null ? Math.round(avgCs) + "%" : "--"}（均標 ${bench.csGood}%）· 反應 ${avgTtd !== null ? Math.round(avgTtd) + "ms" : "--"}${csDrop <= -5 ? ` · 敗場急停掉 ${Math.abs(Math.round(csDrop))}%` : ""}`,
    evidenceEn: `Preaim ${avgPreaim !== null ? avgPreaim.toFixed(1) + "°" : "--"} (avg ${bench.preaim.toFixed(1)}°) · CS ${avgCs !== null ? Math.round(avgCs) + "%" : "--"} (avg ${bench.csGood}%) · TTD ${avgTtd !== null ? Math.round(avgTtd) + "ms" : "--"}${csDrop <= -5 ? ` · CS drops ${Math.abs(Math.round(csDrop))}% in losses` : ""}`,
    drillTitleZh: "急停與預瞄校準訓練", drillTitleEn: "Counter-Strafe & Preaim Routine",
    drillBodyZh: avgPreaim !== null && avgPreaim > bench.preaim + 0.8
      ? `先用 Yprac / Refrag 練習常用地圖（優先練掉分地圖）的 Prefire 預瞄點位，把準星保持在爆頭線與牆角 1 個身位；接著打 5 分鐘 DM 只練 A/D 急停點射 2 發。`
      : `進場前做 10 分鐘 Aim Botz / DM，專注移動後「按反向鍵完全停穩再開槍」，敗場時先放慢半拍確認急停再壓槍，避免慌張走射。`,
    drillBodyEn: avgPreaim !== null && avgPreaim > bench.preaim + 0.8
      ? `Run Yprac / Refrag Prefire angles on your weakest map first, holding head-level crosshair placement close to corners. Follow with 5 min DM focusing strictly on A/D counter-strafe 2-bullet bursts.`
      : `Warm up 10 min in Aim Botz / DM focusing on coming to a complete stop before shooting. When behind in matches, slow down by a beat instead of panic-spraying while moving.`,
    drillMinutes: "15m"
  });

  // 2. Firepower & Impact
  const fpParts = [
    diagClamp(70 + avgRating * 8.5, 10, 100),
    diagClamp(72 + (avgAdr - bench.adr) * 1.4, 10, 100),
    diagClamp(72 + (avgKd - bench.kd) * 60, 10, 100)
  ];
  let fpScore = Math.round(fpParts.reduce((a, b) => a + b, 0) / fpParts.length);
  const adrDrop = (wAdr !== null && lAdr !== null) ? (lAdr - wAdr) : 0;
  const ratDrop = (wRate !== null && lRate !== null) ? (lRate - wRate) : 0;
  const fpPen = (underperformLossPct >= 45 ? 10 : 0) + (adrDrop <= -18 ? 7 : 0);
  fpScore = Math.round(diagClamp(fpScore - fpPen * 0.5, 8, 99));
  const fpSt = diagStatusFromScore(fpScore);
  const fpSev = Math.round(diagClamp((100 - fpScore) + fpPen * 0.9 + (trendDrop <= -1.2 ? 8 : 0), 0, 100));
  pillars.push({
    id: "firepower",
    titleZh: "對槍輸出與影響力", titleEn: "Firepower & Impact",
    score: fpScore, severity: fpSev, status: fpSt,
    mainValStr: `ADR ${Math.round(avgAdr)} · KD ${avgKd.toFixed(2)}`,
    benchStr: `ADR ${bench.adr} · KD ${bench.kd.toFixed(2)}`,
    wlDeltaStr: ratDrop !== 0 ? `R ${diagFmtSigned(ratDrop, 2)}` : "--",
    evidenceZh: `場均 Rating ${diagFmtSigned(avgRating, 2)} · ADR ${Math.round(avgAdr)}（均標 ${bench.adr}）· 敗場中有 ${Math.round(underperformLossPct)}% 個人表現明顯低迷（Rating ≤ -1.0）`,
    evidenceEn: `Avg Rating ${diagFmtSigned(avgRating, 2)} · ADR ${Math.round(avgAdr)} (avg ${bench.adr}) · ${Math.round(underperformLossPct)}% of losses had low personal impact (Rating <= -1.0)`,
    drillTitleZh: "優勢對槍與殘局輸出節奏", drillTitleEn: "High-Impact Duel Selection",
    drillBodyZh: `這段時間敗場輸出掉幅明顯（${diagFmtSigned(adrDrop, 0)} ADR）。開局盡量打有退路的架槍位或跟隨隊友形成 2v1 交叉火力，減少孤身乾拉長距離低勝率對槍；經濟不足時改打近點伏擊換傷害。`,
    drillBodyEn: `Your ADR drops ${diagFmtSigned(adrDrop, 0)} in losses. Favor positions with fallback cover or double-peek with a teammate to create 2v1 crossfires. Avoid solo dry-peeks at long range and play close angles on force buys.`,
    drillMinutes: "10m"
  });

  // 3. T vs CT Side Balance
  const tVal = avgT !== null ? avgT : 0;
  const ctVal = avgCT !== null ? avgCT : 0;
  const hasSide = avgT !== null && avgCT !== null;
  const weakSide = hasSide ? (ctVal < tVal ? "CT" : "T") : "BOTH";
  const weakVal = hasSide ? Math.min(tVal, ctVal) : avgRating;
  const sideGap = hasSide ? Math.abs(tVal - ctVal) : 0;
  const sideBase = hasSide ? (70 + (weakVal * 9) + ((tVal + ctVal) / 2) * 3.5) : (70 + avgRating * 8);
  let sideScore = Math.round(diagClamp(sideBase - (sideGap >= 2.2 ? 9 : 0), 8, 99));
  const sideSt = diagStatusFromScore(sideScore);
  const sideSev = Math.round(diagClamp((100 - sideScore) + (sideGap >= 2.2 ? 12 : 0) + (lCT !== null && lCT <= -2.0 ? 8 : 0) + (lT !== null && lT <= -2.0 ? 8 : 0), 0, 100));
  const weakLossSideStr = hasSide
    ? (weakSide === "CT"
      ? (en => en ? `CT side collapses (${diagFmtSigned(ctVal, 2)} overall, ${diagFmtSigned(lCT, 2)} in losses)` : `CT 防守偏弱（均 ${diagFmtSigned(ctVal, 2)}，敗場 ${diagFmtSigned(lCT, 2)}）`)
      : (en => en ? `T side stalls (${diagFmtSigned(tVal, 2)} overall, ${diagFmtSigned(lT, 2)} in losses)` : `T 進攻受阻（均 ${diagFmtSigned(tVal, 2)}，敗場 ${diagFmtSigned(lT, 2)}）`))
    : (en => en ? "Insufficient T/CT split data" : "半場數據樣本較少");
  pillars.push({
    id: "sides",
    titleZh: hasSide ? (weakSide === "CT" ? "CT 防守端穩定度" : "T 進攻端突破力") : "攻防半場均衡度",
    titleEn: hasSide ? (weakSide === "CT" ? "CT-Side Hold Stability" : "T-Side Entry Impact") : "T / CT Side Balance",
    score: sideScore, severity: sideSev, status: sideSt,
    mainValStr: hasSide ? `T ${diagFmtSigned(tVal, 2)} · CT ${diagFmtSigned(ctVal, 2)}` : diagFmtSigned(avgRating, 2),
    benchStr: "0.00 / 0.00",
    wlDeltaStr: hasSide ? `Δ ${sideGap.toFixed(2)}` : "--",
    evidenceZh: weakLossSideStr(false) + (hasSide ? `；攻防落差達 ${sideGap.toFixed(2)}` : ""),
    evidenceEn: weakLossSideStr(true) + (hasSide ? `; side gap ${sideGap.toFixed(2)}` : ""),
    drillTitleZh: weakSide === "CT" ? "CT 防守換點與延遲道具" : "T 進攻默契爆彈與補槍",
    drillTitleEn: weakSide === "CT" ? "CT Off-Angles & Delay Utility" : "T-Side Entry Timing & Defaulting",
    drillBodyZh: weakSide === "CT"
      ? `你目前最大的失分半場在 CT 防守：每次拿完首殺立即退位換點，別原地死架第二次；開局前 25 秒留一顆煙或火拖延對手快攻，等隊友回防再打交叉火力。`
      : `你目前最大的失分半場在 T 進攻：避免在沒有閃光或隊友跟隨的情況下第一個乾拉破點。改打預設架槍騙道具，確定對方人數後再集中一波同步進點。`,
    drillBodyEn: weakSide === "CT"
      ? `Your CT side bleeds the most rounds: reposition after every opening duel instead of re-peeking the same angle, and save a smoke/molotov to delay rushes until rotating teammates arrive.`
      : `Your T side struggles to break sites: stop dry-peeking alone without a flash or trade partner. Default for info first, bait defender utility, then execute together with synced flashes.`,
    drillMinutes: "10m"
  });

  // 4. Teamplay & Trading
  const tpParts = [];
  if (tradePct !== null) tpParts.push(diagClamp(72 + (tradePct - bench.trade) * 1.4, 10, 100));
  tpParts.push(diagClamp(68 + (avgAssists - 4.2) * 5.5, 20, 98));
  let tpScore = Math.round(tpParts.reduce((a, b) => a + b, 0) / tpParts.length);
  const tradeDrop = (wTrade !== null && lTrade !== null) ? (lTrade - wTrade) : 0;
  if (tradeDrop <= -10) tpScore = Math.round(diagClamp(tpScore - 8, 8, 99));
  const tpSt = diagStatusFromScore(tpScore);
  const tpSev = Math.round(diagClamp((100 - tpScore) + (tradeDrop <= -10 ? 10 : 0), 0, 100));
  pillars.push({
    id: "teamplay",
    titleZh: "團隊協同與補槍", titleEn: "Teamplay & Trading",
    score: tpScore, severity: tpSev, status: tpSt,
    mainValStr: tradePct !== null ? `${Math.round(tradePct)}% Trade` : `${avgAssists.toFixed(1)} A/M`,
    benchStr: `${bench.trade}%`,
    wlDeltaStr: tradeDrop !== 0 ? `Δ ${diagFmtSigned(tradeDrop, 0)}%` : "--",
    evidenceZh: `補槍成功率 ${tradePct !== null ? Math.round(tradePct) + "%" : "--"}（均標 ${bench.trade}%）· 場均助攻 ${avgAssists.toFixed(1)}${tradeDrop <= -8 ? ` · 敗場補槍掉 ${Math.abs(Math.round(tradeDrop))}%` : ""}`,
    evidenceEn: `Trade success ${tradePct !== null ? Math.round(tradePct) + "%" : "--"} (avg ${bench.trade}%) · ${avgAssists.toFixed(1)} Assists/M${tradeDrop <= -8 ? ` · drops ${Math.abs(Math.round(tradeDrop))}% in losses` : ""}`,
    drillTitleZh: "雙人跟槍間距訓練", drillTitleEn: "Buddy Spacing & Instant Trade",
    drillBodyZh: `與隊友保持 1～2 個身位的補槍間距（看得到隊友槍線但不會被同一顆掃射雙殺）。隊友倒下 1.5 秒內必須立刻補槍，別躲在後面等人死完再打 1vX。`,
    drillBodyEn: `Keep 1-2 player lengths behind your entry so you can swing within 1.5s of their death without lining up for a spray transfer. Stop baiting into unwinnable 1vX clutches.`,
    drillMinutes: "In-Game"
  });

  // 5. Utility & Economy
  const utParts = [];
  if (avgUtil !== null) utParts.push(diagClamp(72 + (avgUtil - bench.util) * 1.1, 10, 100));
  if (flashPer !== null) utParts.push(diagClamp(72 + (flashPer - bench.flFoe) * 45, 10, 100));
  if (avgHe !== null) utParts.push(diagClamp(72 + (avgHe - bench.heFoe) * 3.0, 10, 100));
  if (avgUDeath !== null) utParts.push(diagClamp(72 + (bench.uDeath - avgUDeath) * 0.14, 10, 100));
  let utScore = utParts.length ? Math.round(utParts.reduce((a, b) => a + b, 0) / utParts.length) : 65;
  const utSt = diagStatusFromScore(utScore);
  const highUDeath = avgUDeath !== null && avgUDeath > bench.uDeath + 65;
  const utSev = Math.round(diagClamp((100 - utScore) + (highUDeath ? 12 : 0), 0, 100));
  pillars.push({
    id: "utility",
    titleZh: "道具效率與經濟控管", titleEn: "Utility & Economy",
    score: utScore, severity: utSev, status: utSt,
    mainValStr: avgUDeath !== null ? `$${Math.round(avgUDeath)}` : (avgUtil !== null ? `Util ${Math.round(avgUtil)}` : "--"),
    benchStr: `$${bench.uDeath} / Util ${bench.util}`,
    wlDeltaStr: (wUDeath !== null && lUDeath !== null) ? `$${diagFmtSigned(lUDeath - wUDeath, 0)}` : "--",
    evidenceZh: `道具評分 ${avgUtil !== null ? Math.round(avgUtil) : "--"}（均標 ${bench.util}）· 閃光命中 ${flashPer !== null ? flashPer.toFixed(2) : "--"}/顆 · 死亡遺留道具 $${avgUDeath !== null ? Math.round(avgUDeath) : "--"}（均標 $${bench.uDeath}）`,
    evidenceEn: `Util rating ${avgUtil !== null ? Math.round(avgUtil) : "--"} (avg ${bench.util}) · ${flashPer !== null ? flashPer.toFixed(2) : "--"} foe/flash · $${avgUDeath !== null ? Math.round(avgUDeath) : "--"} lost on death (avg $${bench.uDeath})`,
    drillTitleZh: "每張主力圖必背 4 顆實用道具", drillTitleEn: "4 Essential Lineups Per Main Map",
    drillBodyZh: highUDeath
      ? `你平均死前身上還留著 $${Math.round(avgUDeath)} 的道具沒丟！在進點或接戰前先用掉 1 顆閃光／煙霧幫自己創造優勢，別把錢白白送給對手。`
      : `每天花 8 分鐘在練習房背熟主力地圖的 2 顆關鍵煙霧 + 2 顆彈牆瞬爆閃，把閃光致盲效率拉升到 ${bench.flFoe.toFixed(2)} 人/顆以上。`,
    drillBodyEn: highUDeath
      ? `You die holding an average of $${Math.round(avgUDeath)} in unused utility! Commit to throwing one flash or smoke BEFORE swinging high-risk duels so your investment converts to rounds.`
      : `Spend 8 min learning 2 staple smokes and 2 bounce pop-flashes for your main map to push your enemy-flash efficiency above ${bench.flFoe.toFixed(2)} foes/flash.`,
    drillMinutes: "8m"
  });

  // 6. Mental, Close Games & Session Fatigue
  let mScore = 72;
  if (closeLossPct >= 50) mScore -= 10;
  if (fatigueDrop <= -1.2) mScore -= 16;
  else if (fatigueDrop <= -0.6) mScore -= 8;
  if (tiltDrop <= -1.2) mScore -= 14;
  else if (tiltDrop <= -0.6) mScore -= 7;
  if (avgSurv !== null && avgSurv < 26) mScore -= 8;
  mScore = Math.round(diagClamp(mScore, 12, 96));
  const mSt = diagStatusFromScore(mScore);
  const mSev = Math.round(diagClamp((100 - mScore) + (streakType === "L" && streakCount >= 3 ? 14 : 0), 0, 100));
  pillars.push({
    id: "mental",
    titleZh: "關鍵局與連打疲勞控管", titleEn: "Clutch, Fatigue & Tilt",
    score: mScore, severity: mSev, status: mSt,
    mainValStr: `${closeLosses}/${losses.length} Close`,
    benchStr: fatigueDrop <= -0.8 ? `Fatigue ${diagFmtSigned(fatigueDrop, 2)}` : (tiltDrop <= -0.8 ? `Tilt ${diagFmtSigned(tiltDrop, 2)}` : "OK"),
    wlDeltaStr: avgSurv !== null ? `Surv ${Math.round(avgSurv)}%` : "--",
    evidenceZh: `敗場中有 ${closeLosses} 場為 3 分內惜敗（${Math.round(closeLossPct)}%）${fatigueDrop <= -0.6 ? ` · 同日連打後表現下滑 ${Math.abs(fatigueDrop).toFixed(2)}` : ""}${tiltDrop <= -0.6 ? ` · 輸後秒排下滑 ${Math.abs(tiltDrop).toFixed(2)}` : ""}`,
    evidenceEn: `${closeLosses} of ${losses.length} losses within 3 rounds (${Math.round(closeLossPct)}%)${fatigueDrop <= -0.6 ? ` · session fatigue drop ${Math.abs(fatigueDrop).toFixed(2)}` : ""}${tiltDrop <= -0.6 ? ` · post-loss requeue drop ${Math.abs(tiltDrop).toFixed(2)}` : ""}`,
    drillTitleZh: "防上頭排位守則（2 連敗停排）", drillTitleEn: "Anti-Tilt Queue Rule (Stop at 2L)",
    drillBodyZh: `遇到連敗 2 場立刻離座休息 15 分鐘或改打 DM 保持手感，切勿帶著急躁情緒立刻按下一場。關鍵局（10 分後）優先保槍留經濟與執行最穩的戰術，不盲目單人賭博。`,
    drillBodyEn: `Take a 15-minute break or play calm DM after any 2-game loss streak — never rage-queue. In late rounds (10+), play high-percentage setups and disciplined saves instead of hero peeks.`,
    drillMinutes: "Rule"
  });

  const sortedPillars = pillars.slice().sort((a, b) => b.severity - a.severity);
  const top3 = sortedPillars.slice(0, 3);
  const p1 = top3[0], p2 = top3[1];

  // Core Verdict
  let verdictLevel = "ok";
  if (wr < 44 || (streakType === "L" && streakCount >= 3)) verdictLevel = "critical";
  else if (wr < 52 || p1.severity >= 58) verdictLevel = "warning";
  else if (wr >= 58 && avgRating >= 0.4) verdictLevel = "strong";

  let headlineZh = "", headlineEn = "", summaryZh = "", summaryEn = "";
  if (verdictLevel === "critical") {
    headlineZh = `核心敗因：「${p1.titleZh}」拖垮勝率，加上「${p2.titleZh}」失衡`;
    headlineEn = `Main Loss Driver: "${p1.titleEn}" paired with "${p2.titleEn}"`;
  } else if (verdictLevel === "warning") {
    headlineZh = `勝率卡關關鍵：優先修正「${p1.titleZh}」`;
    headlineEn = `Plateau Bottleneck: Fix "${p1.titleEn}" first`;
  } else if (verdictLevel === "strong") {
    headlineZh = `近期狀態火熱（${wr}% 勝率），仍可打磨「${p1.titleZh}」再衝高分`;
    headlineEn = `Strong form (${wr}% WR) — polish "${p1.titleEn}" to climb further`;
  } else {
    headlineZh = `整體表現穩健，最值得優先投資的是「${p1.titleZh}」`;
    headlineEn = `Balanced form — highest upside lies in "${p1.titleEn}"`;
  }

  const anatomyZh = losses.length
    ? `在 ${losses.length} 場敗場中，有 ${underperformLosses} 場屬於個人失常（Rating ≤ -1.0）、${closeLosses} 場是 3 分內惜敗、${carryLosses} 場屬於高輸出盡力局。`
    : `此區間暫無敗場紀錄。`;
  const anatomyEn = losses.length
    ? `Across ${losses.length} losses: ${underperformLosses} were low-impact games (Rating <= -1.0), ${closeLosses} were close (<= 3 rounds), and ${carryLosses} were high-effort carry losses.`
    : `No losses recorded in this timeframe.`;

  summaryZh = `${anatomyZh}${p1.evidenceZh}。`;
  summaryEn = `${anatomyEn} ${p1.evidenceEn}.`;

  // Win vs Loss Table Rows
  const wlRows = [
    { lblZh: "Leetify Rating", lblEn: "Leetify Rating", w: wRate !== null ? diagFmtSigned(wRate, 2) : "--", l: lRate !== null ? diagFmtSigned(lRate, 2) : "--", d: (wRate !== null && lRate !== null) ? diagFmtSigned(lRate - wRate, 2) : "--", b: "0.00", bad: ratDrop <= -1.8, good: ratDrop > -0.4 && wRate !== null && lRate !== null },
    { lblZh: "T 進攻 Rating", lblEn: "T-Side Rating", w: wT !== null ? diagFmtSigned(wT, 2) : "--", l: lT !== null ? diagFmtSigned(lT, 2) : "--", d: (wT !== null && lT !== null) ? diagFmtSigned(lT - wT, 2) : "--", b: "0.00", bad: (wT !== null && lT !== null && lT - wT <= -2.0), good: false },
    { lblZh: "CT 防守 Rating", lblEn: "CT-Side Rating", w: wCT !== null ? diagFmtSigned(wCT, 2) : "--", l: lCT !== null ? diagFmtSigned(lCT, 2) : "--", d: (wCT !== null && lCT !== null) ? diagFmtSigned(lCT - wCT, 2) : "--", b: "0.00", bad: (wCT !== null && lCT !== null && lCT - wCT <= -2.0), good: false },
    { lblZh: "場均傷害 ADR", lblEn: "ADR", w: wAdr !== null ? Math.round(wAdr) : "--", l: lAdr !== null ? Math.round(lAdr) : "--", d: (wAdr !== null && lAdr !== null) ? diagFmtSigned(lAdr - wAdr, 0) : "--", b: bench.adr, bad: adrDrop <= -14, good: adrDrop >= 0 && wAdr !== null && lAdr !== null },
    { lblZh: "K/D 比值", lblEn: "K/D Ratio", w: wKd !== null ? wKd.toFixed(2) : "--", l: lKd !== null ? lKd.toFixed(2) : "--", d: (wKd !== null && lKd !== null) ? diagFmtSigned(lKd - wKd, 2) : "--", b: bench.kd.toFixed(2), bad: (wKd !== null && lKd !== null && lKd - wKd <= -0.25), good: false },
    { lblZh: "預瞄誤差 Preaim", lblEn: "Preaim Angle", w: wPre !== null ? wPre.toFixed(1) + "°" : "--", l: lPre !== null ? lPre.toFixed(1) + "°" : "--", d: (wPre !== null && lPre !== null) ? diagFmtSigned(lPre - wPre, 1) + "°" : "--", b: bench.preaim.toFixed(1) + "°", bad: preWorse >= 1.0, good: preWorse <= -0.5 },
    { lblZh: "反應時間 TTD", lblEn: "Time to Damage", w: wTtd !== null ? Math.round(wTtd) + "ms" : "--", l: lTtd !== null ? Math.round(lTtd) + "ms" : "--", d: (wTtd !== null && lTtd !== null) ? diagFmtSigned(lTtd - wTtd, 0) + "ms" : "--", b: bench.ttd + "ms", bad: ttdWorse >= 35, good: ttdWorse <= -20 },
    { lblZh: "急停好球 CS%", lblEn: "Counter-Strafe %", w: wCs !== null ? Math.round(wCs) + "%" : "--", l: lCs !== null ? Math.round(lCs) + "%" : "--", d: (wCs !== null && lCs !== null) ? diagFmtSigned(lCs - wCs, 0) + "%" : "--", b: bench.csGood + "%", bad: csDrop <= -5, good: csDrop >= 2 },
    { lblZh: "見敵命中 Spotted", lblEn: "Spotted Acc %", w: wSpot !== null ? Math.round(wSpot) + "%" : "--", l: lSpot !== null ? Math.round(lSpot) + "%" : "--", d: (wSpot !== null && lSpot !== null) ? diagFmtSigned(lSpot - wSpot, 0) + "%" : "--", b: bench.accSpot + "%", bad: (wSpot !== null && lSpot !== null && lSpot - wSpot <= -4), good: false },
    { lblZh: "補槍率 Trade%", lblEn: "Trade Success %", w: wTrade !== null ? Math.round(wTrade) + "%" : "--", l: lTrade !== null ? Math.round(lTrade) + "%" : "--", d: (wTrade !== null && lTrade !== null) ? diagFmtSigned(lTrade - wTrade, 0) + "%" : "--", b: bench.trade + "%", bad: tradeDrop <= -10, good: tradeDrop >= 3 },
    { lblZh: "死亡遺留道具 $", lblEn: "Util Lost on Death", w: wUDeath !== null ? "$" + Math.round(wUDeath) : "--", l: lUDeath !== null ? "$" + Math.round(lUDeath) : "--", d: (wUDeath !== null && lUDeath !== null) ? "$" + diagFmtSigned(lUDeath - wUDeath, 0) : "--", b: "$" + bench.uDeath, bad: (wUDeath !== null && lUDeath !== null && lUDeath - wUDeath >= 60), good: false }
  ];

  // Map Bleed Breakdown
  const mapAgg = {};
  rows.forEach(r => {
    if (!mapAgg[r.map]) mapAgg[r.map] = { map: r.map, rows: [], w: 0, l: 0, t: 0 };
    mapAgg[r.map].rows.push(r);
    if (r.res === "W") mapAgg[r.map].w++;
    else if (r.res === "L") mapAgg[r.map].l++;
    else mapAgg[r.map].t++;
  });
  const mapBleed = Object.keys(mapAgg).map(k => {
    const m = mapAgg[k];
    const dec = m.w + m.l;
    return {
      map: m.map, n: m.rows.length, w: m.w, l: m.l, t: m.t,
      wr: dec ? Math.round((m.w / dec) * 100) : 0,
      net: m.w - m.l,
      avgRat: diagAvgNum(m.rows, x => x.rating) || 0,
      tRat: diagAvgNum(m.rows, x => x.tRating),
      ctRat: diagAvgNum(m.rows, x => x.ctRating)
    };
  }).sort((a, b) => (a.net - b.net) || (a.wr - b.wr) || (b.n - a.n));

  // Recent Loss Match Tags (up to 8 most recent losses)
  const lossList = losses.slice(0, 8).map(r => {
    const tags = [];
    if (r.tRating !== null && r.ctRating !== null) {
      if (r.ctRating <= -2.0 && r.ctRating < r.tRating - 0.8) tags.push({ txtZh: "CT 崩盤", txtEn: "CT Collapse", cls: "" });
      else if (r.tRating <= -2.0 && r.tRating < r.ctRating - 0.8) tags.push({ txtZh: "T 進攻卡死", txtEn: "T Stall", cls: "" });
    }
    if (r.csGood > 0 && r.csGood < bench.csGood - 8) tags.push({ txtZh: "急停失準", txtEn: "Poor CS%", cls: "warn" });
    if (r.preaim > 0 && r.preaim > bench.preaim + 2.0) tags.push({ txtZh: "預瞄偏寬", txtEn: "Wide Preaim", cls: "warn" });
    if (r.uDeath > bench.uDeath + 90) tags.push({ txtZh: "道具帶死", txtEn: "Util Wasted", cls: "warn" });
    if (r.rating <= -1.5) tags.push({ txtZh: "低輸出局", txtEn: "Low Impact", cls: "" });
    if (r.isCloseGame) tags.push({ txtZh: "惜敗關鍵局", txtEn: "Close Loss", cls: "info" });
    if (r.rating >= 0.3 && r.allyAvgRating !== null && r.allyAvgRating <= -0.5) tags.push({ txtZh: "盡力局", txtEn: "Carry Loss", cls: "info" });
    if (!tags.length) tags.push({ txtZh: "對局失利", txtEn: "Match Loss", cls: "info" });
    return { row: r, tags: tags.slice(0, 3) };
  });

  return {
    lowData: false, count: n, wins: wins.length, losses: losses.length, ties: ties.length,
    wr, avgRating, avgAdr, avgKd, avgHs, streakType, streakCount, trendDrop,
    closeLosses, carryLosses, underperformLosses,
    verdictLevel, headlineZh, headlineEn, summaryZh, summaryEn,
    pillars: sortedPillars, top3, wlRows, mapBleed, lossList,
    fatigue: { b12, b34, b5p, tiltStat, freshStat, fatigueDrop, tiltDrop }
  };
}

