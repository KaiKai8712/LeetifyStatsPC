// Module: player/player-stats.js (DAG rank 18)
import { I18N, runtime, state } from "../core/dashboard-state.js";
import { escapeHtml, extractProfileRatings, extractSteam64FromAnyInput, formatShortDate, getNum, getStr, renderMapIcon, statColor, translateDomToEnglish, trimmedMean } from "../core/dashboard-utils.js";
import { extractMyRecords, filterRecordsByTf } from "../match/match-utility-analysis.js";
import { computeMapVetoAdvice, renderMapVetoHtml } from "../match/match-team-analysis.js";
import { selectMatchQuick } from "../match/match-list.js";
import { renderComparePaneDom, renderStandaloneCompareView } from "../compare/compare-init.js";
import { getActiveRankBench } from "../coaching/coaching-analysis.js";
import { drawDiagFormCanvas, renderCoachingCardHtml } from "../coaching/coaching-recommendations.js";
import { openPlayerRecords, resolveFriendDisplayName } from "../player/player-search.js";
import { drawProfilePerfChart, openPlayerInspector } from "../player/player-profile.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const applyLanguageUI = (...args) => callHook("applyLanguageUI", ...args);
const switchMainView = (...args) => callHook("switchMainView", ...args);

export function populateRecordsPlayerSelect() {
  const sel = document.getElementById("rvPlayerSelect");
  if (!sel) return;
  const activeSid = state.viewingFriendSteam64 || state.steam64;
  const btnSelf = document.getElementById("rvBtnSelf");
  if (btnSelf) {
    btnSelf.classList.toggle("btn-primary", !state.viewingFriendSteam64);
    btnSelf.classList.toggle("btn-sec", Boolean(state.viewingFriendSteam64));
  }
  const seen = new Set();
  let html = "";
  if (state.steam64) {
    seen.add(state.steam64);
    const myLabel = (state.userName || "我的帳號") + " (自己)";
    html += `<optgroup label="自己"><option value="${state.steam64}" data-name="${escapeHtml(state.userName || '')}">${escapeHtml(myLabel)}</option></optgroup>`;
  }
  const rosterOpts = [];
  (state.lastMatchRoster || []).forEach(p => {
    if (!p.sid || seen.has(p.sid)) return;
    seen.add(p.sid);
    rosterOpts.push(`<option value="${p.sid}" data-name="${escapeHtml(p.name)}">[${p.team}] ${escapeHtml(p.name)}</option>`);
  });
  if (rosterOpts.length) html += `<optgroup label="本場 / 最近對局玩家">${rosterOpts.join("")}</optgroup>`;
  const friendOpts = [];
  (state.savedFriends || []).forEach(f => {
    if (!f.sid || seen.has(f.sid)) return;
    seen.add(f.sid);
    friendOpts.push(`<option value="${f.sid}" data-name="${escapeHtml(f.name)}">${escapeHtml(f.name)} (${f.sid.slice(-4)})</option>`);
  });
  const myProf = state.steam64 ? state.profiles[state.steam64] : null;
  const tms = myProf ? (Array.isArray(myProf.recent_teammates) ? myProf.recent_teammates : (Array.isArray(myProf.teammates) ? myProf.teammates : [])) : [];
  tms.forEach(tm => {
    const sid = getStr(tm, ["steam64_id","steam64Id","id"], "");
    if (!sid || seen.has(sid)) return;
    seen.add(sid);
    const nm = getStr(tm, ["name","username"], sid.slice(-6));
    friendOpts.push(`<option value="${sid}" data-name="${escapeHtml(nm)}">${escapeHtml(nm)} (${sid.slice(-4)})</option>`);
  });
  if (activeSid && !seen.has(activeSid)) {
    seen.add(activeSid);
    const nm = state.viewingFriendName || activeSid;
    friendOpts.unshift(`<option value="${activeSid}" data-name="${escapeHtml(nm)}">${escapeHtml(nm)}</option>`);
  }
  if (friendOpts.length) html += `<optgroup label="已查詢 / 好友與近期隊友">${friendOpts.join("")}</optgroup>`;
  sel.innerHTML = html;
  if (activeSid) sel.value = activeSid;
}

export function onRecordsPlayerSelected() {
  const sel = document.getElementById("rvPlayerSelect");
  if (!sel || !sel.value) return;
  const opt = sel.options[sel.selectedIndex];
  const nm = opt ? (opt.getAttribute("data-name") || opt.textContent) : "";
  openPlayerRecords(sel.value, nm);
}

export function searchAnyPlayerRecords() {
  const inp = document.getElementById("rvSteamInput");
  if (!inp) return;
  const sid = extractSteam64FromAnyInput(inp.value || "");
  if (!sid) { inp.style.borderColor = "var(--down)"; return; }
  inp.style.borderColor = "";
  const known = (state.profiles[sid] && state.profiles[sid].name)
    || (state.lastMatchRoster.find(x => x.sid === sid) || {}).name
    || (state.savedFriends.find(x => x.sid === sid) || {}).name
    || ("Player " + sid.slice(-4));
  inp.value = "";
  openPlayerInspector(sid, known, "records");
}

export function drawSkillRadar(canvasId, userPts, benchPts, labels) {
  const canvas = document.getElementById(canvasId);
  if (!canvas) return;
  const rect = canvas.getBoundingClientRect();
  if (rect.width < 60 || rect.height < 60) return;
  const dpr = window.devicePixelRatio || 1;
  const W = Math.round(rect.width), H = Math.round(rect.height);
  const targetW = Math.round(W * dpr), targetH = Math.round(H * dpr);
  if (canvas.width !== targetW || canvas.height !== targetH) {
    canvas.width = targetW;
    canvas.height = targetH;
  }
  const ctx = canvas.getContext("2d");
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  const cx = W / 2, cy = H / 2, R = Math.min(W, H) * 0.34;
  const N = labels.length;
  ctx.clearRect(0, 0, W, H);
  const cs = getComputedStyle(document.documentElement);
  const colGrid = cs.getPropertyValue("--border").trim() || "#2a2e39";
  const colMuted = cs.getPropertyValue("--muted").trim() || "#8b949e";
  const colAcc = cs.getPropertyValue("--accent1").trim() || "#2962ff";
  for (let ring = 1; ring <= 4; ring++) {
    const rr = (R * ring) / 4;
    ctx.beginPath();
    for (let i = 0; i < N; i++) {
      const a = -Math.PI / 2 + (i * 2 * Math.PI) / N;
      const x = cx + rr * Math.cos(a), y = cy + rr * Math.sin(a);
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    }
    ctx.closePath();
    ctx.strokeStyle = colGrid;
    ctx.lineWidth = 1;
    ctx.stroke();
  }
  ctx.font = '10px "Euclid Circular B", "Euclid Circular A", sans-serif';
  ctx.fillStyle = colMuted;
  for (let i = 0; i < N; i++) {
    const a = -Math.PI / 2 + (i * 2 * Math.PI) / N;
    ctx.beginPath(); ctx.moveTo(cx, cy); ctx.lineTo(cx + R * Math.cos(a), cy + R * Math.sin(a)); ctx.strokeStyle = colGrid; ctx.stroke();
    const lx = cx + (R + 18) * Math.cos(a), ly = cy + (R + 14) * Math.sin(a);
    ctx.textAlign = Math.cos(a) > 0.25 ? "left" : (Math.cos(a) < -0.25 ? "right" : "center");
    ctx.textBaseline = "middle";
    ctx.fillText(labels[i], lx, ly);
  }
  const drawPoly = (pts, stroke, fill, dashed) => {
    ctx.save();
    if (dashed) ctx.setLineDash([4, 3]);
    ctx.beginPath();
    for (let i = 0; i < N; i++) {
      const a = -Math.PI / 2 + (i * 2 * Math.PI) / N;
      const v = Math.max(0.06, Math.min(1, pts[i] / 100));
      const x = cx + R * v * Math.cos(a), y = cy + R * v * Math.sin(a);
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    }
    ctx.closePath();
    if (fill) { ctx.fillStyle = fill; ctx.fill(); }
    ctx.strokeStyle = stroke; ctx.lineWidth = dashed ? 1.5 : 2; ctx.stroke();
    ctx.restore();
  };
  drawPoly(benchPts, "rgba(255,255,255,0.65)", "rgba(255,255,255,0.04)", true);
  drawPoly(userPts, colAcc, "rgba(41,98,255,0.24)", false);
}

export function toggleRecordsView(forceState) {
  const goRecords = typeof forceState === "boolean" ? forceState : (state.activeView !== "records");
  switchMainView(goRecords ? "records" : "match");
  applyLanguageUI();
  if (goRecords) renderRecordsView();
}

export function renderRecordsView() {
  populateRecordsPlayerSelect();
  const allRows = extractMyRecords();
  const filtered = filterRecordsByTf(allRows, state.recordsTf);
  const chrono = [...filtered].reverse();
  let cum = 0;
  runtime.currentChartSeries = chrono.map(r => {
    cum += r.res === "W" ? 1 : (r.res === "L" ? -1 : 0);
    return Object.assign({}, r, { cumwl: cum });
  });

  const focusSid = state.viewingFriendSteam64 || state.steam64;
  const pName = state.viewingFriendSteam64
    ? resolveFriendDisplayName(state.viewingFriendSteam64, state.viewingFriendName)
    : (state.userName || resolveFriendDisplayName(state.steam64, "") || "PLAYER");
  if (state.viewingFriendSteam64) state.viewingFriendName = pName;
  const rvTitleEl = document.getElementById("rvPlayerTitle");
  rvTitleEl.className = "rv-title no-i18n";
  rvTitleEl.textContent = pName.toUpperCase() + " · PERFORMANCE";
  const tfLbl = { "1d": "TODAY", "m5": "5M", "m10": "10M", "m25": "25M", "m100": "100M", "3d": "3D", "5d": "5D", "30d": "30D", "all": "ALL TIME" }[state.recordsTf] || "25M";
  document.getElementById("rvWindowMeta").textContent = `${tfLbl} · ${filtered.length} MATCHES`;

  const n = filtered.length;
  const wins = filtered.filter(r => r.res === "W").length;
  const losses = filtered.filter(r => r.res === "L").length;
  const ties = n - wins - losses;
  const wr = n ? Math.round(wins / n * 100) : 0;
  const avg = fn => n ? (filtered.reduce((s, r) => s + fn(r), 0) / n) : 0;
  const avgPos = fn => { const v = filtered.map(fn).filter(x => x > 0); return v.length ? v.reduce((s,x)=>s+x,0)/v.length : 0; };
  const avgNonNull = fn => { const v = filtered.map(fn).filter(x => x !== null && x !== undefined && !isNaN(x)); return v.length ? (v.reduce((s,x)=>s+x,0)/v.length) : null; };

  const focusProf = focusSid ? state.profiles[focusSid] : null;
  const isAllTimeProfile = (state.recordsTf === "all" && focusProf && !focusProf._private);
  const profRatings = focusProf ? extractProfileRatings(focusProf) : { aim: 0, util: 0 };
  const pStats = (focusProf && focusProf.stats && typeof focusProf.stats === "object") ? focusProf.stats : {};
  const pRatObj = (focusProf && focusProf.rating && typeof focusProf.rating === "object") ? focusProf.rating : {};
  const rawAimAvg = avgNonNull(r => r.aim);
  const rawUtilAvg = avgNonNull(r => r.util);
  const aimCount = filtered.filter(r => r.aim !== null).length;
  const utilCount = filtered.filter(r => r.util !== null).length;
  const useProfFallback = (state.recordsTf === "30d" || state.recordsTf === "all");
  const aAim = (isAllTimeProfile && profRatings.aim > 0) ? profRatings.aim : (rawAimAvg !== null ? Math.round(rawAimAvg) : (useProfFallback && profRatings.aim > 0 ? profRatings.aim : null));
  const aUtil = (isAllTimeProfile && profRatings.util > 0) ? profRatings.util : (rawUtilAvg !== null ? Math.round(rawUtilAvg) : (useProfFallback && profRatings.util > 0 ? profRatings.util : null));
  const aimSub = (isAllTimeProfile && profRatings.aim > 0) ? "PROFILE OFFICIAL" : (rawAimAvg !== null ? (`OFFICIAL (${aimCount}/${n})`) : (aAim !== null ? "OFFICIAL 30M" : "SYNCING..."));
  const utilSub = (isAllTimeProfile && profRatings.util > 0) ? "PROFILE OFFICIAL" : (rawUtilAvg !== null ? (`OFFICIAL (${utilCount}/${n})`) : (aUtil !== null ? "OFFICIAL 30M" : "SYNCING..."));

  let dispN = n, dispNSub = `${wins}W - ${losses}L${ties?` - ${ties}T`:''}`;
  let dispWr = wr, dispRat = avg(r => r.rating), dispAdr = Math.round(avg(r => r.adr)), dispKd = avg(r => r.kd), dispHs = Math.round(avg(r => r.hsPct));
  if (isAllTimeProfile) {
    const pTot = getNum(focusProf, ["total_matches", "totalMatches"], 0);
    if (pTot > 0) { dispN = Math.round(pTot); dispNSub = "PROFILE TOTAL"; }
    const pWr = getNum(focusProf, ["winrate", "win_rate"], 0);
    if (pWr > 0) dispWr = Math.round(pWr <= 1 ? pWr * 100 : pWr);
    const pLr = getNum(pRatObj, ["leetify", "overall"], null);
    if (pLr !== null && pLr !== 0) dispRat = Math.abs(pLr) < 1 ? (pLr * 100) : pLr;
    const pKd = getNum(pStats, ["kd", "kd_ratio"], 0);
    if (pKd > 0) dispKd = pKd;
    const pAdr = getNum(pStats, ["adr", "dpr"], 0);
    if (pAdr > 0) dispAdr = Math.round(pAdr);
    const pHsKill = getNum(pStats, ["accuracy_head_kills", "hs_kill_pct", "hs_percentage"], 0);
    if (pHsKill > 0) dispHs = Math.round(pHsKill <= 1 ? pHsKill * 100 : pHsKill);
  }

  const qCards = [
    { l: "對局場次", v: String(dispN), s: dispNSub, c: "var(--text-bright)" },
    { l: "勝率 WIN%", v: (dispN || n) ? dispWr + "%" : "--", s: isAllTimeProfile ? "PROFILE" : (n ? (dispWr >= 50 ? "POSITIVE" : "BELOW 50%") : "NO DATA"), c: dispWr >= 50 ? "var(--up-bright)" : "var(--down)" },
    { l: "平均 RATING", v: (dispN || n) ? ((dispRat >= 0 ? "+" : "") + dispRat.toFixed(2)) : "--", s: isAllTimeProfile ? "PROFILE AVG" : "LEETIFY AVG", c: dispRat >= 0 ? "var(--up-bright)" : "var(--down)" },
    { l: "平均 AIM", v: aAim !== null ? String(aAim) : "--", s: aimSub, c: aAim !== null ? statColor(aAim, 70, 50) : "var(--muted)" },
    { l: "平均 UTILITY", v: aUtil !== null ? String(aUtil) : "--", s: utilSub, c: aUtil !== null ? statColor(aUtil, 65, 45) : "var(--muted)" },
    { l: "平均 ADR", v: (dispN || n) ? String(dispAdr) : "--", s: "DMG / ROUND", c: dispAdr >= 80 ? "var(--up-bright)" : "var(--text-bright)" },
    { l: "平均 K/D", v: (dispN || n) ? dispKd.toFixed(2) : "--", s: "KILL / DEATH", c: dispKd >= 1.0 ? "var(--up-bright)" : "var(--down)" },
    { l: "平均 HS%", v: (dispN || n) ? dispHs + "%" : "--", s: "HEADSHOT", c: "var(--text-bright)" }
  ];
  document.getElementById("rvQuoteStrip").innerHTML = qCards.map(q => `
    <div class="rv-qcard">
      <div class="rv-qlbl">${q.l}</div>
      <div class="rv-qval" style="color:${q.c}">${q.v}</div>
      <div class="rv-qsub">${q.s}</div>
    </div>`).join("");

  const totAtt = filtered.reduce((s, r) => s + (r.tradeAtt || 0), 0);
  const totOpp = filtered.reduce((s, r) => s + r.tradeOpp, 0);
  const totSuc = filtered.reduce((s, r) => s + r.tradeSucc, 0);
  const trDen = totAtt > 0 ? totAtt : totOpp;
  let trPct = trDen > 0 ? Math.round(totSuc / trDen * 100) : 0;
  let pPre = avgPos(r => r.preaim), pTtd = Math.round(avgPos(r => r.reactMs));
  let pCs = Math.round(avgPos(r => r.csGood)), pSpot = Math.round(avgPos(r => r.accSpot)), pSpr = Math.round(avgPos(r => r.sprayAcc));
  let pHead = Math.round(avgPos(r => r.accHead)), pAllAcc = Math.round(avgPos(r => r.accAll));
  const pSurv = Math.round(avgPos(r => r.survPct)), pFl = n ? (filtered.reduce((s,r)=>s+r.fHitFoe,0)/n).toFixed(1) : "0";
  if (isAllTimeProfile) {
    const nPct = (v) => (v > 0 && v <= 1) ? Math.round(v * 100) : Math.round(v);
    const vHead = getNum(pStats, ["accuracy_head"], 0); if (vHead > 0) pHead = nPct(vHead);
    const vSpot = getNum(pStats, ["accuracy_enemy_spotted"], 0); if (vSpot > 0) pSpot = nPct(vSpot);
    const vSpr = getNum(pStats, ["spray_accuracy"], 0); if (vSpr > 0) pSpr = nPct(vSpr);
    const vCs = getNum(pStats, ["counter_strafing_good_shots_ratio"], 0); if (vCs > 0) pCs = nPct(vCs);
    const vPre = getNum(pStats, ["preaim"], 0); if (vPre > 0) pPre = vPre;
    const vTtd = getNum(pStats, ["reaction_time_ms"], 0); if (vTtd > 0) pTtd = Math.round(vTtd);
    const vTr = getNum(pStats, ["trade_kills_success_percentage"], 0); if (vTr > 0) trPct = nPct(vTr);
    const vAll = getNum(pStats, ["accuracy"], 0); if (vAll > 0) pAllAcc = nPct(vAll);
  }
  const bench = getActiveRankBench(0);
  const bSel = document.getElementById("rvRankBenchSelect");
  if (bSel && bSel.value !== (state.rankBenchKey || "auto")) bSel.value = state.rankBenchKey || "auto";
  const bCol = (val, ref, lower) => {
    if (val === null || val === undefined || isNaN(val) || val === 0) return "var(--muted)";
    const ok = lower ? (val <= ref) : (val >= ref);
    const close = lower ? (val <= ref * 1.12) : (val >= ref * 0.88);
    return ok ? "var(--up-bright)" : (close ? "var(--amber)" : "var(--down)");
  };
  const prePct = v => v ? Math.max(8, Math.min(100, (18 - v) * 8.2)) : 0;
  const ttdPct = v => v ? Math.max(8, Math.min(100, (860 - v) / 4.2)) : 0;
  const enR = state.lang === "en";
  const skills = [
    { l: enR ? "Aim Rating" : "Aim 綜合", disp: aAim !== null ? String(aAim) : "--", pct: aAim || 0, refPct: bench.aim, refTxt: String(bench.aim), c: bCol(aAim, bench.aim, false) },
    { l: enR ? "Utility Rating" : "Utility 道具", disp: aUtil !== null ? String(aUtil) : "--", pct: aUtil || 0, refPct: bench.util, refTxt: String(bench.util), c: bCol(aUtil, bench.util, false) },
    { l: enR ? "Head Acc" : "爆頭準度", disp: pHead ? pHead + "%" : "--", pct: Math.min(100, pHead * 3.0), refPct: Math.min(100, bench.accHead * 3.0), refTxt: bench.accHead + "%", c: bCol(pHead, bench.accHead, false) },
    { l: enR ? "Spotted Acc" : "鎖敵命中", disp: pSpot ? pSpot + "%" : "--", pct: Math.min(100, pSpot * 2.2), refPct: Math.min(100, bench.accSpot * 2.2), refTxt: bench.accSpot + "%", c: bCol(pSpot, bench.accSpot, false) },
    { l: enR ? "Spray Acc" : "掃射控槍", disp: pSpr ? pSpr + "%" : "--", pct: Math.min(100, pSpr * 2.2), refPct: Math.min(100, bench.sprayAcc * 2.2), refTxt: bench.sprayAcc + "%", c: bCol(pSpr, bench.sprayAcc, false) },
    { l: enR ? "Counter-Strafe" : "急停命中", disp: pCs ? pCs + "%" : "--", pct: pCs, refPct: bench.csGood, refTxt: bench.csGood + "%", c: bCol(pCs, bench.csGood, false) },
    { l: enR ? "Preaim" : "預瞄角度", disp: pPre ? pPre.toFixed(2) + "°" : "--", pct: prePct(pPre), refPct: prePct(bench.preaim), refTxt: bench.preaim + "°", c: bCol(pPre, bench.preaim, true) },
    { l: enR ? "Time to Damage" : "反應時間", disp: pTtd ? pTtd + " ms" : "--", pct: ttdPct(pTtd), refPct: ttdPct(bench.ttd), refTxt: bench.ttd + "ms", c: bCol(pTtd, bench.ttd, true) },
    { l: enR ? "Trade Success" : "補槍成功率", disp: trPct ? trPct + "%" : "--", pct: trPct, refPct: bench.trade, refTxt: bench.trade + "%", c: bCol(trPct, bench.trade, false) },
    { l: enR ? "HS Kill% / All Shots" : "HS擊殺% / 總命中", disp: (dispHs ? dispHs + "%" : "--") + " / " + (pAllAcc ? pAllAcc + "%" : "--"), pct: dispHs, refPct: bench.hsKill, refTxt: bench.hsKill + "%", c: bCol(dispHs, bench.hsKill, false) },
    { l: enR ? "Survival" : "生存率", disp: pSurv ? pSurv + "%" : "--", pct: pSurv, refPct: 35, refTxt: "35%", c: "var(--accent1)" },
    { l: enR ? "Flashed Foes / Match" : "場均閃白敵人", disp: pFl + (enR ? " / match" : " / 場"), pct: Math.min(100, Number(pFl) * 10), refPct: 45, refTxt: "4.5", c: "var(--accent1)" }
  ];
  document.getElementById("rvSkillBars").innerHTML = skills.map(sk => `
    <div class="tb-row" style="grid-template-columns:118px 1fr 124px;gap:8px;font-size:11px;align-items:center;">
      <span style="color:var(--text-sub);font-family:var(--sans);white-space:nowrap;overflow:hidden;text-overflow:ellipsis;">${sk.l}</span>
      <div class="tb-track" style="height:6px;position:relative;overflow:visible;">
        <div class="tb-fill" style="width:${Math.max(0,Math.min(100,sk.pct))}%;background:${sk.c}"></div>
        <div title="均標 ${sk.refTxt}" style="position:absolute;left:${Math.max(2,Math.min(98,sk.refPct))}%;top:-2px;width:2px;height:10px;background:#ffffffcc;border-radius:1px;"></div>
      </div>
      <span class="num" style="text-align:right;font-weight:700;color:${sk.c};white-space:nowrap;">${sk.disp} <span style="font-size:9.5px;color:var(--muted);font-weight:500;">均標 ${sk.refTxt}</span></span>
    </div>`).join("");

  const radarLabels = ["Aim", "Util", "CS%", "Spotted", "Preaim", "TTD"];
  const radarUser = [aAim || 0, aUtil || 0, pCs || 0, Math.min(100, (pSpot || 0) * 2.2), prePct(pPre), ttdPct(pTtd)];
  const radarBench = [bench.aim, bench.util, bench.csGood, Math.min(100, bench.accSpot * 2.2), prePct(bench.preaim), ttdPct(bench.ttd)];
  requestAnimationFrame(() => drawSkillRadar("rvRadarCanvas", radarUser, radarBench, radarLabels));
  const tVals = filtered.map(r => r.tRating).filter(v => v !== null && !isNaN(v));
  const ctVals = filtered.map(r => r.ctRating).filter(v => v !== null && !isNaN(v));
  const avgT = tVals.length ? (tVals.reduce((s,v)=>s+v,0) / tVals.length) : null;
  const avgCT = ctVals.length ? (ctVals.reduce((s,v)=>s+v,0) / ctVals.length) : null;
  const sideEl = document.getElementById("rvSideCompare");
  if (sideEl) {
    const mkSideBar = (lbl, val, col) => {
      const pct = val !== null ? Math.max(4, Math.min(100, 50 + val * 8)) : 50;
      return `<div style="background:rgba(255,255,255,0.03);border:1px solid var(--border);border-radius:6px;padding:7px 9px;"><div style="display:flex;justify-content:space-between;font-size:11px;margin-bottom:4px;"><span style="color:${col};font-weight:700;">${lbl}</span><span class="num" style="font-weight:800;color:${val!==null?(val>=0?'var(--up-bright)':'var(--down)'):'var(--muted)'}">${val!==null?((val>=0?'+':'')+val.toFixed(2)):'--'}</span></div><div class="tb-track" style="height:5px;"><div class="tb-fill" style="width:${pct}%;background:${col};"></div></div></div>`;
    };
    sideEl.innerHTML = `<div style="font-size:10.5px;color:var(--muted);font-weight:700;">${enR ? `T / CT Rating Split · Avg ${escapeHtml(bench.label)}` : `攻守 Rating 對比 · 牌位均標 ${escapeHtml(bench.label)}`}</div>${mkSideBar(enR ? 'T SIDE' : 'T SIDE 進攻', avgT, '#f59e0b')}${mkSideBar(enR ? 'CT SIDE' : 'CT SIDE 防守', avgCT, '#38bdf8')}<div style="font-size:10px;color:var(--muted);line-height:1.4;">ADR ${dispAdr} (${enR ? 'Avg' : '均標'} ${bench.adr}) · K/D ${dispKd.toFixed(2)} (${enR ? 'Avg' : '均標'} ${bench.kd.toFixed(2)})</div>`;
  }

  const coachEl = document.getElementById("rvCoachingBox");
  if (coachEl) {
    if (n > 0) {
      const nPctCoach = v => v === null ? null : (v >= 0 && v <= 1 ? Math.round(v * 100) : Math.round(v));
      const pCsCoach = (isAllTimeProfile && getNum(pStats, ["counter_strafing_good_shots_ratio"], null) !== null)
        ? nPctCoach(getNum(pStats, ["counter_strafing_good_shots_ratio"], null))
        : avgNonNull(r => r.csGoodRaw !== undefined ? r.csGoodRaw : (r.csGood > 0 ? r.csGood : null));
      const pPreCoach = (isAllTimeProfile && getNum(pStats, ["preaim"], null) !== null)
        ? getNum(pStats, ["preaim"], null)
        : avgNonNull(r => r.preaimRaw !== undefined ? r.preaimRaw : (r.preaim > 0 ? r.preaim : null));
      const pTtdCoach = (isAllTimeProfile && getNum(pStats, ["reaction_time_ms"], null) !== null)
        ? Math.round(getNum(pStats, ["reaction_time_ms"], null))
        : avgNonNull(r => r.reactMsRaw !== undefined ? r.reactMsRaw : (r.reactMs > 0 ? r.reactMs : null));
      const pSprCoach = (isAllTimeProfile && getNum(pStats, ["spray_accuracy"], null) !== null)
        ? nPctCoach(getNum(pStats, ["spray_accuracy"], null))
        : avgNonNull(r => r.sprayAccRaw !== undefined ? r.sprayAccRaw : (r.sprayAcc > 0 ? r.sprayAcc : null));
      const pTrCoachRaw = isAllTimeProfile ? getNum(pStats, ["trade_kills_success_percentage"], null) : null;
      const pTrCoach = pTrCoachRaw !== null
        ? nPctCoach(pTrCoachRaw)
        : (trDen > 0 ? Math.round(totSuc / trDen * 100) : null);
      const uDeathRaw = getNum(pStats, ["utility_on_death_avg"], null);
      const uDeathMatch = filtered.map(r => r.uDeathRaw !== undefined ? r.uDeathRaw : null).filter(v => v !== null && Number.isFinite(Number(v)) && Number(v) >= 0);
      const uDeathVal = (isAllTimeProfile && uDeathRaw !== null) ? uDeathRaw : (uDeathMatch.length ? (uDeathMatch.reduce((s,v)=>s+Number(v),0)/uDeathMatch.length) : uDeathRaw);
      coachEl.classList.remove("hidden");
      const trends = {};
      if (filtered.length >= 10) {
        const r5 = filtered.slice(0, 5), p15 = filtered.slice(5, 20);
        const mkDiff = (fn, lower) => {
          const a = trimmedMean(r5.map(fn), 0.1), b = trimmedMean(p15.map(fn), 0.1);
          if (a === null || b === null) return 0;
          const d = lower ? (b - a) : (a - b);
          return Math.abs(d) > 0.01 ? d : 0;
        };
        trends.csGood = mkDiff(r => r.csGoodRaw, false);
        trends.preaim = mkDiff(r => r.preaimRaw, true);
        trends.ttd = mkDiff(r => r.reactMsRaw, true);
        trends.uDeath = mkDiff(r => r.uDeathRaw, true);
        trends.spray = mkDiff(r => r.sprayAccRaw, false);
      }
      coachEl.innerHTML = renderCoachingCardHtml({
        csGood: pCsCoach,
        preaim: pPreCoach,
        ttd: pTtdCoach,
        uDeath: uDeathVal,
        trade: pTrCoach,
        spray: pSprCoach,
        util: (aUtil !== null && aUtil >= 0) ? aUtil : null
      }, bench, { sampleSize: n, trends });
    } else {
      coachEl.classList.add("hidden");
    }
  }

  const byMap = {};
  filtered.forEach(r => { if (!byMap[r.map]) byMap[r.map] = []; byMap[r.map].push(r); });
  const mapRows = Object.entries(byMap).map(([mp, arr]) => {
    const mn = arr.length, mw = arr.filter(x => x.res === "W").length, ml = arr.filter(x => x.res === "L").length;
    const mwr = Math.round(mw / mn * 100);
    const mr = arr.reduce((s,x)=>s+x.rating,0)/mn, ma = Math.round(arr.reduce((s,x)=>s+x.adr,0)/mn);
    const tArr = arr.map(x => x.tRating).filter(x => x !== null && !isNaN(x));
    const ctArr = arr.map(x => x.ctRating).filter(x => x !== null && !isNaN(x));
    const mt = tArr.length ? (tArr.reduce((s,x)=>s+x,0)/tArr.length) : null;
    const mct = ctArr.length ? (ctArr.reduce((s,x)=>s+x,0)/ctArr.length) : null;
    return { mp, mn, mw, ml, mwr, mr, ma, mt, mct };
  }).sort((a, b) => b.mn - a.mn);
  const vetoBox = document.getElementById("rvMapVetoBox");
  const veto = computeMapVetoAdvice(mapRows);
  if (vetoBox) vetoBox.innerHTML = renderMapVetoHtml(mapRows);
  document.getElementById("rvMapBody").innerHTML = mapRows.length ? mapRows.map(m => {
    const role = veto.roleByMap[m.mp];
    const roleBadge = role === "pick"
      ? `<span style="color:var(--up-bright);font-weight:800;">⭐ ${enR?'BEST':'首選'}</span>`
      : (role === "comfort"
        ? `<span style="color:var(--accent1);font-weight:700;">🛡️ ${enR?'COMFORT':'副選'}</span>`
        : (role === "ban" ? `<span style="color:var(--down);font-weight:800;">🚫 ${enR?'BAN':'永Ban'}</span>` : "--"));
    const tctStr = (m.mt !== null || m.mct !== null)
      ? `<span style="color:#f59e0b">${m.mt!==null?((m.mt>=0?'+':'')+m.mt.toFixed(1)):'--'}</span> / <span style="color:#38bdf8">${m.mct!==null?((m.mct>=0?'+':'')+m.mct.toFixed(1)):'--'}</span>`
      : "--";
    return `
    <tr>
      <td class="txt"><span style="display:inline-flex;align-items:center;gap:6px;">${renderMapIcon(m.mp, 16)}<span>${escapeHtml(m.mp)}</span></span></td>
      <td class="r">${m.mn}</td>
      <td class="r">${m.mw}-${m.ml}</td>
      <td class="r" style="color:${m.mwr>=50?'var(--up-bright)':'var(--down)'}">${m.mwr}%</td>
      <td class="r" style="color:${m.mr>=0?'var(--up-bright)':'var(--down)'}">${m.mr>=0?'+':''}${m.mr.toFixed(2)}</td>
      <td class="r">${tctStr}</td>
      <td class="r">${m.ma}</td>
      <td class="r">${roleBadge}</td>
    </tr>`;
  }).join("") : `<tr><td colspan="8" style="text-align:center;color:var(--muted);padding:16px;">此時間區間尚無對局紀錄</td></tr>`;

  document.getElementById("rvLedgerBody").innerHTML = filtered.length ? filtered.map(r => `
    <tr onclick="selectMatchQuick(${r.origIdx})">
      <td style="color:var(--muted);">${formatShortDate(r.date)}</td>
      <td class="txt">${escapeHtml(r.map)}</td>
      <td><span class="res-tag ${r.res==='W'?'res-win':(r.res==='L'?'res-loss':'res-tie')}">${r.res==='W'?'WIN':(r.res==='L'?'LOSS':'DRAW')}</span></td>
      <td class="r">${r.score}</td>
      <td class="r">${r.kills}/${r.deaths}/${r.assists}</td>
      <td class="r" style="color:${r.kd>=1?'var(--up-bright)':'var(--down)'}">${r.kd.toFixed(2)}</td>
      <td class="r">${r.adr}</td>
      <td class="r">${r.hsPct}%</td>
      <td class="r" style="color:var(--text-sub);">${r.accHead ? r.accHead + '%' : '--'}</td>
      <td class="r" style="color:${r.rating>=0?'var(--up-bright)':'var(--down)'};font-weight:700;">${r.rating>=0?'+':''}${r.rating.toFixed(2)}</td>
      <td class="r">${r.aim !== null ? r.aim : '--'}</td>
      <td class="r">${r.util !== null ? r.util : '--'}</td>
    </tr>`).join("") : `<tr><td colspan="12" style="text-align:center;color:var(--muted);padding:18px;">此時間區間尚無對局紀錄</td></tr>`;

  drawTvChart();
  if (state.lang === "en") translateDomToEnglish(document.getElementById("recordsView"));
}

/* ================= CS2 COMPETITIVE DIAGNOSTIC CENTER ================= */

export function getMetricVal(item, m) {
  if (m === "rating") return item.rating;
  if (m === "aim") return item.aim;
  if (m === "util") return item.util;
  if (m === "adr") return item.adr;
  if (m === "kd") return item.kd;
  return item.cumwl;
}

export function fmtMetricVal(v, m) {
  if (v === null || v === undefined || isNaN(v)) return "--";
  if (m === "rating") return (v >= 0 ? "+" : "") + v.toFixed(2);
  if (m === "kd") return v.toFixed(2);
  if (m === "cumwl") return (v >= 0 ? "+" : "") + Math.round(v);
  return String(Math.round(v));
}

export function updateOhlcBar(item) {
  const bar = document.getElementById("tvOhlcBar");
  if (!bar) return;
  if (!item) { bar.textContent = state.lang === "en" ? "No match data in this timeframe" : "此區間暫無對局資料"; return; }
  const rc = item.res === "W" ? "var(--up-bright)" : (item.res === "L" ? "var(--down)" : "var(--amber)");
  bar.innerHTML = `
    <span><b>${escapeHtml(item.map)}</b> · ${formatShortDate(item.date)}</span>
    <span style="color:${rc};font-weight:700;">${item.res==='W'?'WIN':(item.res==='L'?'LOSS':'DRAW')} ${item.score}</span>
    <span>Rating <b style="color:${item.rating>=0?'var(--up-bright)':'var(--down)'}">${item.rating>=0?'+':''}${item.rating.toFixed(2)}</b></span>
    <span>Aim <b>${item.aim !== null ? item.aim : '--'}</b></span>
    <span>Util <b>${item.util !== null ? item.util : '--'}</b></span>
    <span>ADR <b>${item.adr}</b></span>
    <span>K/D <b>${item.kd.toFixed(2)}</b> (${item.kills}/${item.deaths}/${item.assists})</span>`;
}


export function drawTvChart() {
  const canvas = document.getElementById("tvChartCanvas");
  if (!canvas) return;
  const rect = canvas.getBoundingClientRect();
  if (rect.width < 40 || rect.height < 40) return;
  const dpr = window.devicePixelRatio || 1;
  const W = Math.round(rect.width), H = Math.round(rect.height);
  const targetW = Math.round(W * dpr), targetH = Math.round(H * dpr);
  if (canvas.width !== targetW || canvas.height !== targetH) {
    canvas.width = targetW;
    canvas.height = targetH;
  }
  const ctx = canvas.getContext("2d");
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  ctx.clearRect(0, 0, W, H);

  const cs = getComputedStyle(document.documentElement);
  const colBg = cs.getPropertyValue("--bg").trim() || "#131722";
  const colGrid = cs.getPropertyValue("--border").trim() || "#2a2e39";
  const colMuted = cs.getPropertyValue("--muted").trim() || "#787b86";
  const colAccent = cs.getPropertyValue("--accent1").trim() || "#2962ff";
  const colUp = "#26a69a", colDown = "#f23645", colMA = "#f59e0b";

  ctx.fillStyle = colBg;
  ctx.fillRect(0, 0, W, H);

  const m = state.chartMetric;
  const data = runtime.currentChartSeries.filter(d => { const v = getMetricVal(d, m); return v !== null && v !== undefined && !isNaN(v); });
  if (!data.length) {
    updateOhlcBar(runtime.currentChartSeries[runtime.currentChartSeries.length - 1] || null);
    ctx.fillStyle = colMuted;
    ctx.font = '12px "Euclid Circular B", "Euclid Circular A", sans-serif';
    ctx.textAlign = "center";
    const emptyTxt = (m === "aim" || m === "util")
      ? (state.lang === "en" ? "Official per-match Aim/Util syncing from Leetify..." : "正在從 Leetify 同步每場官方 Aim/Util...")
      : (state.lang === "en" ? "No matches available to chart in this timeframe" : "此時間區間尚無可繪製的對局紀錄");
    ctx.fillText(emptyTxt, W / 2, H / 2);
    return;
  }

  const vals = data.map(d => getMetricVal(d, m));
  const padL = 16, padR = 58, padT = 18, padB = 28;
  const cw = W - padL - padR, ch = H - padT - padB;

  let minV = Math.min(...vals), maxV = Math.max(...vals);
  if (m === "rating" || m === "cumwl") { minV = Math.min(minV, 0); maxV = Math.max(maxV, 0); }
  else if (state.chartType === "bar") { minV = Math.min(minV, 0); }
  if (minV === maxV) { minV -= 1; maxV += 1; }
  const span = maxV - minV;
  minV -= span * 0.12; maxV += span * 0.12;
  if (state.chartType === "bar" && m !== "rating" && m !== "cumwl") minV = Math.max(0, minV);

  const xAt = i => data.length === 1 ? (padL + cw / 2) : (padL + (i / (data.length - 1)) * cw);
  const yAt = v => padT + ((maxV - v) / (maxV - minV)) * ch;

  const ticks = 5;
  ctx.font = '10.5px "Euclid Circular B", "Euclid Circular A", sans-serif';
  ctx.textAlign = "left";
  for (let t = 0; t <= ticks; t++) {
    const v = maxV - (t / ticks) * (maxV - minV);
    const y = padT + (t / ticks) * ch;
    ctx.strokeStyle = colGrid;
    ctx.lineWidth = 1;
    ctx.beginPath(); ctx.moveTo(padL, Math.round(y) + 0.5); ctx.lineTo(W - padR, Math.round(y) + 0.5); ctx.stroke();
    ctx.fillStyle = colMuted;
    ctx.fillText(fmtMetricVal(v, m), W - padR + 7, y + 3.5);
  }

  ctx.strokeStyle = colGrid;
  ctx.beginPath(); ctx.moveTo(W - padR + 0.5, 0); ctx.lineTo(W - padR + 0.5, H - padB); ctx.stroke();

  const baseVal = (m === "rating" || m === "cumwl") ? 0 : (vals.reduce((s,v)=>s+v,0) / vals.length);
  const baseY = yAt(baseVal);
  ctx.save();
  ctx.setLineDash([4, 4]);
  ctx.strokeStyle = colMuted;
  ctx.globalAlpha = 0.55;
  ctx.beginPath(); ctx.moveTo(padL, baseY); ctx.lineTo(W - padR, baseY); ctx.stroke();
  const bench = getActiveRankBench(0);
  const bRef = m === "aim" ? bench.aim : (m === "util" ? bench.util : (m === "adr" ? bench.adr : (m === "kd" ? bench.kd : null)));
  if (bRef !== null && bRef >= minV && bRef <= maxV) {
    const by = yAt(bRef);
    ctx.setLineDash([6, 3]);
    ctx.strokeStyle = "#f59e0b";
    ctx.globalAlpha = 0.85;
    ctx.beginPath(); ctx.moveTo(padL, by); ctx.lineTo(W - padR, by); ctx.stroke();
    ctx.fillStyle = "#f59e0b";
    ctx.font = 'bold 10px "Euclid Circular B", "Euclid Circular A", sans-serif';
    ctx.textAlign = "left";
    ctx.fillText((state.lang === "en" ? "Rank Avg " : "牌位均標 ") + fmtMetricVal(bRef, m), padL + 6, Math.max(padT + 10, by - 4));
  }
  ctx.restore();

  const xStep = Math.max(1, Math.ceil(data.length / 7));
  ctx.fillStyle = colMuted;
  ctx.textAlign = "center";
  for (let i = 0; i < data.length; i += xStep) {
    const x = xAt(i);
    const lbl = data[i].date ? `${data[i].date.getMonth()+1}/${data[i].date.getDate()}` : `#${i+1}`;
    ctx.fillText(lbl, x, H - 9);
  }

  const lastV = vals[vals.length - 1];
  const lineCol = (m === "rating" || m === "cumwl") ? (lastV >= 0 ? colUp : colDown) : colAccent;
  if (state.chartType === "bar") {
    const barW = Math.max(4, Math.min(28, (cw / Math.max(1, data.length)) * 0.62));
    const zeroY = (m === "rating" || m === "cumwl") ? yAt(0) : (padT + ch);
    data.forEach((d, i) => {
      const x = xAt(i) - barW / 2;
      const y = yAt(vals[i]);
      const top = Math.min(y, zeroY);
      const h = Math.max(2, Math.abs(zeroY - y));
      let c = colAccent;
      if (m === "rating" || m === "cumwl") c = vals[i] >= 0 ? colUp : colDown;
      else c = d.res === "W" ? colUp : (d.res === "L" ? colDown : colMA);
      ctx.fillStyle = i === state.chartHoverIdx ? c : (c + "cc");
      ctx.fillRect(x, top, barW, h);
    });
  } else {
    const grad = ctx.createLinearGradient(0, padT, 0, padT + ch);
    grad.addColorStop(0, lineCol + "38");
    grad.addColorStop(1, lineCol + "00");

    ctx.beginPath();
    data.forEach((d, i) => { const x = xAt(i), y = yAt(vals[i]); if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y); });
    ctx.lineTo(xAt(data.length - 1), padT + ch);
    ctx.lineTo(xAt(0), padT + ch);
    ctx.closePath();
    ctx.fillStyle = grad;
    ctx.fill();

    ctx.beginPath();
    data.forEach((d, i) => { const x = xAt(i), y = yAt(vals[i]); if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y); });
    ctx.strokeStyle = lineCol;
    ctx.lineWidth = 2;
    ctx.stroke();
  }

  if (state.chartShowMA && data.length >= 3) {
    ctx.beginPath();
    for (let i = 0; i < data.length; i++) {
      const start = Math.max(0, i - 4);
      let s = 0; for (let j = start; j <= i; j++) s += vals[j];
      const mv = s / (i - start + 1);
      const x = xAt(i), y = yAt(mv);
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    }
    ctx.strokeStyle = colMA;
    ctx.lineWidth = 1.4;
    ctx.stroke();
  }

  if (state.chartType !== "bar" && data.length <= 45) {
    data.forEach((d, i) => {
      ctx.beginPath();
      ctx.arc(xAt(i), yAt(vals[i]), 3, 0, Math.PI * 2);
      ctx.fillStyle = d.res === "W" ? colUp : (d.res === "L" ? colDown : colMA);
      ctx.fill();
    });
  }

  const hi = (state.chartHoverIdx >= 0 && state.chartHoverIdx < data.length) ? state.chartHoverIdx : (data.length - 1);
  updateOhlcBar(data[hi]);
  if (state.chartHoverIdx >= 0 && state.chartHoverIdx < data.length) {
    const hx = xAt(hi), hy = yAt(vals[hi]);
    ctx.save();
    ctx.setLineDash([3, 3]);
    ctx.strokeStyle = colMuted;
    ctx.lineWidth = 1;
    ctx.beginPath(); ctx.moveTo(hx, padT); ctx.lineTo(hx, padT + ch); ctx.stroke();
    ctx.beginPath(); ctx.moveTo(padL, hy); ctx.lineTo(W - padR, hy); ctx.stroke();
    ctx.restore();

    ctx.beginPath(); ctx.arc(hx, hy, 4.5, 0, Math.PI * 2);
    ctx.fillStyle = lineCol; ctx.fill();
    ctx.strokeStyle = "#ffffff"; ctx.lineWidth = 1.5; ctx.stroke();

    const tagTxt = fmtMetricVal(vals[hi], m);
    ctx.fillStyle = lineCol;
    ctx.fillRect(W - padR + 1, hy - 9, padR - 3, 18);
    ctx.fillStyle = "#ffffff";
    ctx.font = 'bold 10.5px Consolas, monospace';
    ctx.textAlign = "left";
    ctx.fillText(tagTxt, W - padR + 7, hy + 3.5);
  }
}


export function bindChartInteractions() {
  const canvas = document.getElementById("tvChartCanvas");
  if (!canvas) return;
  canvas.addEventListener("mousemove", ev => {
    if (!runtime.currentChartSeries.length) return;
    const rect = canvas.getBoundingClientRect();
    const padL = 16, padR = 58;
    const cw = rect.width - padL - padR;
    const relX = Math.max(0, Math.min(cw, ev.clientX - rect.left - padL));
    const idx = runtime.currentChartSeries.length === 1 ? 0 : Math.round((relX / cw) * (runtime.currentChartSeries.length - 1));
    if (idx !== state.chartHoverIdx) {
      state.chartHoverIdx = idx;
      drawTvChart();
    }
  });
  canvas.addEventListener("mouseleave", () => {
    if (state.chartHoverIdx !== -1) { state.chartHoverIdx = -1; drawTvChart(); }
  });
  window.addEventListener("resize", () => {
    if (state.activeView === "records") drawTvChart();
    else if (state.activeView === "diagnostic") drawDiagFormCanvas(runtime.currentDiagChartRows);
    else if (state.activeView === "compare") renderStandaloneCompareView();
    else if (state.activeView === "profile") {
      if (state.overallTab === "compare") renderComparePaneDom();
      else if (Array.isArray(state.profilePerfSeries)) drawProfilePerfChart(state.profilePerfSeries, state.profilePerfHoverIdx);
    }
  });
}

