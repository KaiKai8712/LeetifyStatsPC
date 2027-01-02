// Module: match/match-overview.js (DAG rank 9)
import { state } from "../core/dashboard-state.js";
import { computeLobbyAvg } from "../core/rank-engine.js";
import { copySteam64, escapeHtml, extractProfileRatings, formatShortDate, getNum, getStr, parseMatchDate, ratingTier, renderDivergingBar, renderFaceitIcon, renderGauge, renderMapIcon, renderPlayerAvatarInner, renderPremierBadge, resolvePlayerAvatarUrl, statColor } from "../core/dashboard-utils.js";
import { renderGsiLiveBar, renderSessionRecapBar } from "../match/match-score.js";
import { computeMatchAwards, computeMatchOpScores, detectPartyStacks, estimateSkillRank, evaluateSmurf, extractPlayerBans, parsePlayerStats, togglePlayerCardExpand } from "../match/match-player-stats.js";
import { computePlayerMatchTelemetry, extractMyRecords } from "../match/match-utility-analysis.js";
import { renderPrevRoundCard, renderRoundAnalysisPanel } from "../match/match-round-analysis.js";
import { renderWideRail } from "../match/match-team-analysis.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const buildCoachingInsights = (...args) => callHook("buildCoachingInsights", ...args);
const closeInspector = (...args) => callHook("closeInspector", ...args);
const getActiveRankBench = (...args) => callHook("getActiveRankBench", ...args);
const isSavedFriend = (...args) => callHook("isSavedFriend", ...args);
const navSelectTab = (...args) => callHook("navSelectTab", ...args);
const openExternalSource = (...args) => callHook("openExternalSource", ...args);
const openHeadToHeadCompare = (...args) => callHook("openHeadToHeadCompare", ...args);
const openPlayerInspector = (...args) => callHook("openPlayerInspector", ...args);
const openPlayerNoteModal = (...args) => callHook("openPlayerNoteModal", ...args);
const openProfileInWeb = (...args) => callHook("openProfileInWeb", ...args);
const renderExternalSourceButtonsHtml = (...args) => callHook("renderExternalSourceButtonsHtml", ...args);
const renderMediaDock = (...args) => callHook("renderMediaDock", ...args);
const scheduleHidePlayerQuickPop = (...args) => callHook("scheduleHidePlayerQuickPop", ...args);
const showPlayerQuickPop = (...args) => callHook("showPlayerQuickPop", ...args);
const toggleSavedFriend = (...args) => callHook("toggleSavedFriend", ...args);

export function renderHomeSummaryStrip() {
  const el = document.getElementById("homeSummaryStrip");
  if (!el) return;
  if (state.showHomeSummary === false) {
    el.classList.add("hidden");
    el.innerHTML = "";
    return;
  }
  const en = state.lang === "en";
  const matches = Array.isArray(state.matches) ? state.matches : [];
  el.classList.remove("hidden");
  if (!matches.length) {
    el.innerHTML = `<div class="hs-card info" style="grid-column:1/-1;"><div class="hs-lbl">${en ? "STATUS" : "狀態"}</div><div class="hs-val">${en ? "No Match Data Loaded" : "尚未載入對局資料"}</div><div class="hs-sub">${en ? "Sign in, check connection, or click Sync to load your recent matches." : "請先登入、確認網路連線或點擊重整同步近期對局。"}</div></div>`;
    return;
  }
  const recs = (typeof extractMyRecords === "function") ? extractMyRecords() : [];
  const latest = recs[0] || null;
  const last10 = recs.slice(0, 10);
  const w10 = last10.filter(r => r.res === "W").length;
  const l10 = last10.filter(r => r.res === "L").length;
  const t10 = last10.filter(r => r.res === "T").length;
  const wr10 = (w10 + l10) > 0 ? Math.round((w10 / (w10 + l10)) * 100) : 0;
  const avgRat10 = last10.length ? (last10.reduce((s, r) => s + r.rating, 0) / last10.length) : null;
  const avgAdr10 = last10.length ? Math.round(last10.reduce((s, r) => s + r.adr, 0) / last10.length) : null;

  const prev10 = recs.slice(1, 11);
  const prevAdr = prev10.length >= 2 ? (prev10.reduce((s, r) => s + r.adr, 0) / prev10.length) : null;
  const deltaAdr = (latest && prevAdr !== null) ? Math.round(latest.adr - prevAdr) : null;
  const deltaHtml = (deltaAdr !== null && Math.abs(deltaAdr) >= 1)
    ? `<span class="delta-pill ${deltaAdr > 0 ? 'up' : 'dn'}" style="margin-left:6px;">${deltaAdr > 0 ? '▲+' : '▼'}${deltaAdr} ADR</span>` : "";

  const sparkVals = last10.slice().reverse().map(r => Number(r.rating) || 0);
  let sparkSvg = "";
  if (sparkVals.length >= 2) {
    const sMin = Math.min(...sparkVals, -2), sMax = Math.max(...sparkVals, 2);
    const sSpan = Math.max(1, sMax - sMin);
    const pts = sparkVals.map((v, i) => {
      const x = Math.round((i / (sparkVals.length - 1)) * 74) + 3;
      const y = Math.round(24 - ((v - sMin) / sSpan) * 20);
      return `${x},${y}`;
    }).join(" ");
    const sCol = (avgRat10 !== null && avgRat10 >= 0) ? "var(--up-bright)" : "var(--down)";
    const lastPt = pts.split(" ").pop().split(",");
    sparkSvg = `<svg class="hs-spark" width="80" height="28" viewBox="0 0 80 28" aria-hidden="true"><polyline fill="none" stroke="${sCol}" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" points="${pts}"/><circle cx="${lastPt[0]}" cy="${lastPt[1]}" r="2.6" fill="${sCol}"/></svg>`;
  }

  const focusSid = state.viewingFriendSteam64 || state.steam64;
  const mt = (focusSid && typeof computePlayerMatchTelemetry === "function") ? computePlayerMatchTelemetry(focusSid) : null;
  const prof = focusSid ? state.profiles[focusSid] : null;
  const pr = prof ? extractProfileRatings(prof) : { util: 0 };
  const skillEst = (prof && typeof estimateSkillRank === "function") ? estimateSkillRank(null, prof) : null;
  const skillTxt = (skillEst && !skillEst.isDefaultBenchmark && skillEst.skillEstimate >= 1000)
    ? (` · ${en ? 'Perf Est ' : '純表現 '}${skillEst.skillEstimate.toLocaleString()}`)
    : "";
  const bench = getActiveRankBench();
  const evalRes = buildCoachingInsights({
    csGood: mt && mt.csGood !== null ? (mt.csGood <= 1 ? mt.csGood * 100 : mt.csGood) : null,
    preaim: mt ? mt.preaim : null,
    ttd: mt && mt.reactMs !== null ? (mt.reactMs < 10 ? mt.reactMs * 1000 : mt.reactMs) : null,
    uDeath: mt ? mt.uDeath : null,
    trade: mt ? mt.tradeKill : null,
    spray: mt && mt.sprayAcc !== null ? (mt.sprayAcc <= 1 ? mt.sprayAcc * 100 : mt.sprayAcc) : null,
    util: pr.util > 0 ? pr.util : null
  }, bench, { sampleSize: recs.length });
  const top = evalRes.items[0];
  const topCls = top.good ? "good" : (top.insufficient ? "info" : "crit");
  el.innerHTML = `
    <div class="hs-card info" style="cursor:pointer;" onclick="navSelectTab('matches', event)">
      <div class="hs-lbl"><span>${en ? "LAST MATCH (AUTO)" : "最近一場（自動載入）"}</span><span>${en ? "10M LIST ›" : "10 場清單 ›"}</span></div>
      <div class="hs-val">${latest ? `${escapeHtml(latest.map)} · ${latest.res === 'W' ? 'WIN' : (latest.res === 'L' ? 'LOSS' : 'DRAW')} ${escapeHtml(latest.score)}` : "--"}${deltaHtml}</div>
      <div class="hs-sub num">${latest ? `K/D/A ${latest.kills}/${latest.deaths}/${latest.assists} · ADR ${latest.adr} · Rating ${latest.rating >= 0 ? '+' : ''}${latest.rating.toFixed(2)}` : "--"}</div>
    </div>
    <div class="hs-card info" style="cursor:pointer;" onclick="navSelectTab('records', event)">
      <div class="hs-lbl"><span>${en ? ("LAST " + last10.length + "M TREND") : ("今日摘要 · 近 " + last10.length + " 場趨勢")}</span><span>${en ? "RECORDS ›" : "趨勢 ›"}</span></div>
      <div class="hs-trend-row"><div class="hs-val num">${last10.length ? `${w10}W-${l10}L${t10 ? '-' + t10 + 'T' : ''} · ${wr10}%` : "--"}</div>${sparkSvg}</div>
      <div class="hs-sub num">${avgRat10 !== null ? ((en ? "Avg Rating " : "均 Rating ") + (avgRat10 >= 0 ? '+' : '') + avgRat10.toFixed(2) + " · ADR " + avgAdr10 + skillTxt) : (en ? "Completed games appear automatically" : "完賽同步後自動整合趨勢")}</div>
    </div>
    <div class="hs-card ${topCls}" style="cursor:pointer;" onclick="navSelectTab('diagnostic', event)">
      <div class="hs-lbl"><span>${en ? "TOP PRIORITY FIX" : "最優先改善項目"}</span><span>${evalRes.validCount}/${evalRes.totalMetrics} · ${en ? "COACH ›" : "教練 ›"}</span></div>
      <div class="hs-val">${escapeHtml(top.title)}</div>
      <div class="hs-sub">${escapeHtml(top.gapTxt)} · ${escapeHtml(top.tip)}</div>
    </div>`;
}

export function renderCurrentMatch() {
  renderSessionRecapBar();
  const match = state.matches[state.currentMatchIndex];
  if (!match) return;
  const rawStats = match.stats || match.player_stats || match.playerStats || [];
  if (!rawStats.length) {
    const mapRawFallback = getStr(match, ["map_name","mapName","map"], "MATCH");
    const mapWrapF = document.getElementById("mapIconWrap");
    if (mapWrapF) mapWrapF.innerHTML = renderMapIcon(mapRawFallback);
    const mapNameF = document.getElementById("mapName");
    if (mapNameF) mapNameF.textContent = mapRawFallback.replace(/^de_/i,"").toUpperCase();
    const sbF = document.getElementById("scoreBig");
    if (sbF) sbF.textContent = "-- : --";
    const vbF = document.getElementById("verdictBanner");
    if (vbF) vbF.className = "verdict-strip v-low";
    const vtF = document.getElementById("verdictText");
    const emptyMsg = state.lang === "en"
      ? "Full 10-player match details are unavailable (private or rate-limited). Try another match or click Refresh."
      : "此場次暫無完整 10 人詳細數據（可能為私人或暫時受限流影響），請切換其他對局或點擊重整。";
    if (vtF) vtF.textContent = emptyMsg;
    const vsF = document.getElementById("verdictSub");
    if (vsF) vsF.textContent = "";
    const emptyHtml = `<div style="padding:18px 12px;text-align:center;color:var(--muted);font-size:11.5px;border:1px dashed var(--border);border-radius:var(--r-ctrl);">${escapeHtml(emptyMsg)}</div>`;
    const aEl = document.getElementById("allyList"), eEl = document.getElementById("enemyList");
    if (aEl) aEl.innerHTML = emptyHtml;
    if (eEl) eEl.innerHTML = emptyHtml;
    if (typeof renderPrevRoundCard === "function") renderPrevRoundCard();
    if (typeof renderRoundAnalysisPanel === "function") renderRoundAnalysisPanel(match, [], null, [], [], 0, 0, -1);
    return;
  }
  const parsed = rawStats.map(s => parsePlayerStats(s, true));
  const focusSid = state.viewingFriendSteam64 || state.steam64;
  const me = parsed.find(x => focusSid && x.sid === focusSid) || parsed[0];
  const myTeam = me.team;
  if (parsed.length >= 2) {
    state.lastMatchRoster = parsed.filter(p => p.sid).map(p => ({ sid: p.sid, name: p.name, team: p.team === myTeam ? "我方" : "敵方" }));
  }
  const allies = parsed.filter(x => x.team === myTeam), enemies = parsed.filter(x => x.team !== myTeam);
  const partyMap = detectPartyStacks(parsed);

  let mySc = 0, enSc = 0, hasSc = false;
  const ts = match.team_scores || match.teamScores || [];
  if (Array.isArray(ts) && ts.length >= 2) {
    ts.forEach(t => { if (t && typeof t === "object") { const tn = getNum(t,["team_number","teamNumber"],-1), s = getNum(t,["score"],0); if (tn === myTeam) { mySc = s; hasSc = true; } else if (tn >= 0) { enSc = s; hasSc = true; } } });
  }
  const rb = document.getElementById("resBadge");
  let myCol = "var(--amber)";
  if (mySc > enSc) { rb.textContent = "WIN"; rb.className = "res-tag res-win"; myCol = "var(--up-bright)"; }
  else if (mySc < enSc) { rb.textContent = "LOSS"; rb.className = "res-tag res-loss"; myCol = "var(--down)"; }
  else { rb.textContent = "DRAW"; rb.className = "res-tag res-tie"; }
  const sb = document.getElementById("scoreBig");
  if (hasSc) {
    sb.innerHTML = `<span style="color:${myCol}">${mySc}</span><span class="score-sep">:</span><span style="color:var(--text-bright)">${enSc}</span>`;
  } else {
    sb.textContent = "-- : --";
  }
  const mapRaw = getStr(match, ["map_name","mapName","map"], "MAP");
  const mapWrap = document.getElementById("mapIconWrap");
  if (mapWrap) mapWrap.innerHTML = renderMapIcon(mapRaw);
  document.getElementById("mapName").textContent = mapRaw.replace(/^de_/i,"").toUpperCase();
  const dt = parseMatchDate(match);
  const dtStr = dt ? formatShortDate(dt) : "";
  document.getElementById("matchSub").textContent = getStr(match, ["data_source","dataSource"], "MATCH").toUpperCase() + (dtStr ? (" · " + dtStr) : "");

  const avgAdr = a => a.length ? Math.round(a.reduce((s,x)=>s+x.adr,0)/a.length) : 0;
  const aAdr = avgAdr(allies), eAdr = avgAdr(enemies), pct = (aAdr+eAdr)>0 ? Math.round(aAdr/(aAdr+eAdr)*100) : 50;
  document.getElementById("tugAllyLbl").textContent = "ALLY ADR " + aAdr;
  document.getElementById("tugEnemyLbl").textContent = "ENEMY ADR " + eAdr;
  document.getElementById("tugAllyBar").style.width = pct + "%";
  document.getElementById("tugEnemyBar").style.width = (100 - pct) + "%";

  const lobbyInfo = computeLobbyAvg(parsed, state.profiles);
  const lobbyAvg = lobbyInfo.avg;

  const myProf = state.profiles[me.sid] || { _private: true }, myEst = estimateSkillRank(me, myProf), myTier = ratingTier(me.rating);
  const prev10 = (typeof extractMyRecords === "function" ? extractMyRecords() : []).filter((_, idx) => idx !== state.currentMatchIndex).slice(0, 10);
  const mkDelta = (curVal, arrFn, dec) => {
    const vals = prev10.map(arrFn).filter(v => v !== null && v !== undefined && !isNaN(v) && v !== 0);
    if (vals.length < 2) return "";
    const avg10 = vals.reduce((s, v) => s + v, 0) / vals.length;
    const diff = curVal - avg10;
    if (Math.abs(diff) < (dec ? 0.05 : 1)) return "";
    const up = diff > 0;
    const txt = (up ? "▲+" : "▼") + (dec ? diff.toFixed(dec) : Math.round(diff));
    return `<span class="delta-pill ${up?'up':'dn'}" title="${state.lang==='en'?'vs Last 10M Avg':'對比近 10 場均值'}">${txt}</span>`;
  };
  document.getElementById("myHero").innerHTML = `
    <div>
      <div class="mh-eyebrow"><span>LEETIFY RATING</span><span class="mh-tier" style="background:${myTier.bg};color:${myTier.col}">${myTier.lbl}</span>${mkDelta(me.rating, r => r.rating, 2)}</div>
      <div class="mh-rat-num" style="color:${myTier.col}">${me.rating>=0?"+":""}${me.rating.toFixed(2)}</div>
      ${renderDivergingBar(me.rating, myTier.col)}
      <div class="mh-name-row"><span class="mh-name" onclick="openProfileInWeb('${me.sid}')">${escapeHtml(me.name)}</span>${myEst.peak.label?`<span class="peak-pill">PEAK ${escapeHtml(myEst.peak.label)}</span>`:""}</div>
    </div>
    <div class="mh-mid">
      <div class="mh-kpi"><div class="mh-kpi-v">${me.kills}/${me.deaths}/${me.assists}${mkDelta(me.kd, r => r.kd, 2)}</div><div class="mh-kpi-l">K/D/A (${me.kd.toFixed(2)})</div></div>
      <div class="mh-kpi"><div class="mh-kpi-v">${me.adr}${mkDelta(me.adr, r => r.adr, 0)}</div><div class="mh-kpi-l">ADR · HS ${me.hsPct}%</div></div>
      <div class="mh-kpi"><div class="mh-kpi-v" style="color:${statColor(me.matchAim,70,50)}">${me.matchAim}<span style="font-size:11px;color:var(--muted);"> / ${myEst.aim>0?myEst.aim:'--'}</span>${mkDelta(me.matchAim, r => r.aim, 0)}</div><div class="mh-kpi-l">當場 / 官方 Aim</div></div>
      <div class="mh-kpi"><div class="mh-kpi-v" style="color:${statColor(me.matchUtil,65,45)}">${me.matchUtil}<span style="font-size:11px;color:var(--muted);"> / ${myEst.util>0?myEst.util:'--'}</span>${mkDelta(me.matchUtil, r => r.util, 0)}</div><div class="mh-kpi-l">當場 / 官方 Util</div></div>
    </div>
    <div>
      <div style="display:flex;justify-content:space-between;align-items:center;"><span style="font-size:10px;color:var(--muted);font-weight:700;">${(myEst.curPrem>0||myEst.curFc>0)?'目前官牌 / FACEIT':'預測官牌 / FACEIT'}</span>${myEst.rankCalibTag?`<span class="val-pill">${myEst.rankCalibTag}</span>`:""}</div>
      <div class="mh-rank-row">${renderPremierBadge(myEst.curPrem||myEst.estPremier)}${renderFaceitIcon(myEst.curFc||myEst.faceitNum)}</div>
      ${(myEst.peak.premier>0||myEst.peak.faceit>0)?`<div style="display:flex;align-items:center;gap:6px;margin-top:4px;"><span style="font-size:10px;color:var(--amber);font-weight:700;">歷史最高</span>${myEst.peak.premier>0?renderPremierBadge(myEst.peak.premier):''}${myEst.peak.faceit>0?renderFaceitIcon(myEst.peak.faceit):''}</div>`:""}
      <div style="display:flex;align-items:center;gap:6px;margin-top:5px;"><span style="font-size:10px;color:var(--accent1);font-weight:700;">當場發揮</span>${renderPremierBadge(myEst.matchEstPremier)}${renderFaceitIcon(myEst.matchFaceitNum)}</div>
      ${(me.tRating!==null||me.ctRating!==null)?`<div class="mh-tct"><div class="tct-row"><span style="color:var(--amber)">T</span>${renderDivergingBar(me.tRating||0,"#f59e0b")}<span>${(me.tRating||0)>=0?"+":""}${(me.tRating||0).toFixed(2)}</span></div><div class="tct-row"><span style="color:var(--accent1)">CT</span>${renderDivergingBar(me.ctRating||0,"#2962ff")}<span>${(me.ctRating||0)>=0?"+":""}${(me.ctRating||0).toFixed(2)}</span></div></div>`:""}
    </div>`;

  const opMap = computeMatchOpScores(parsed, myTeam, mySc, enSc);
  const awardMap = computeMatchAwards(parsed);
  const evalArr = a => a.map(ps => {
    const prof = state.profiles[ps.sid] || { _private: true };
    const est = estimateSkillRank(ps, prof);
    const looLobby = computeLobbyAvg(parsed, state.profiles, ps.sid);
    const smurf = evaluateSmurf(ps, prof, est, looLobby);
    const op = opMap[ps.sid || ("name:" + ps.name)] || { score: 5.0, rank: 10, badge: "" };
    const ban = extractPlayerBans(prof);
    const awards = awardMap[ps.sid || ("name:" + ps.name)] || [];
    return { ps, est, smurf, op, ban, awards };
  });
  const sortBy = m => (a, b) => {
    const va = m==="op"?a.op.score:(m==="rating"?a.ps.rating:(m==="elo"?(a.smurf.shownPrem||a.est.estPremier):a.smurf.score));
    const vb = m==="op"?b.op.score:(m==="rating"?b.ps.rating:(m==="elo"?(b.smurf.shownPrem||b.est.estPremier):b.smurf.score));
    return state.sortDesc ? (vb - va) : (va - vb);
  };
  const aList = evalArr(allies).sort(sortBy(state.sortMode==="default"?"op":state.sortMode));
  const eList = evalArr(enemies).sort(sortBy(state.sortMode==="default"?"smurf":state.sortMode));

  const avgVal = (arr, fn) => arr.length ? Math.round(arr.reduce((s, x) => s + fn(x), 0) / arr.length) : 0;
  document.getElementById("allyHdrStats").textContent = "ADR " + aAdr + " · AIM " + avgVal(allies, x => x.matchAim) + " · UTIL " + avgVal(allies, x => x.matchUtil);
  document.getElementById("enemyHdrStats").textContent = "ADR " + eAdr + " · AIM " + avgVal(enemies, x => x.matchAim) + " · UTIL " + avgVal(enemies, x => x.matchUtil);

  const bannedPlayers = [...aList, ...eList].filter(x => x.ban.banned);
  const hasMatchBanFlag = Boolean(match.has_banned_player || match.hasBannedPlayer || bannedPlayers.length);
  const hi = eList.filter(x => x.smurf.level === "high");
  const vb = document.getElementById("verdictBanner");
  if (hasMatchBanFlag && bannedPlayers.length) {
    vb.className = "verdict-strip v-high";
    const sep = state.lang === "en" ? ", " : "、";
    document.getElementById("verdictText").textContent = (state.lang === "en" ? "🚫 Banned Player Detected: " : "🚫 本場偵測到封鎖紀錄玩家：") +
      bannedPlayers.map(x => `${x.ps.name} (${x.ban.label})`).join(sep);
  } else if (hi.length) {
    vb.className = "verdict-strip v-high";
    const sep = state.lang === "en" ? ", " : "、";
    const comma = state.lang === "en" ? ", " : "，";
    const prefix = state.lang === "en" ? "High Smurf Alert: " : "高疑炸魚警示：";
    document.getElementById("verdictText").textContent = prefix + hi.map(x => x.ps.name + " (" + x.smurf.baseRankPrem.toLocaleString() + " → " + x.est.matchEstPremier.toLocaleString() + " / Lv" + x.est.matchFaceitNum + comma + x.smurf.reason + ")").join(sep);
  } else {
    vb.className = "verdict-strip v-low";
    const banHint = hasMatchBanFlag ? (state.lang === "en" ? " · 🚫 Match flagged with banned player" : " · 🚫 官方標記此場含封鎖玩家") : "";
    document.getElementById("verdictText").textContent = (state.lang === "en"
      ? "Enemy ranks align with match stats — no obvious smurfs detected"
      : "敵方個人段位與當場數值大抵相符，暫無明顯炸魚") + banHint;
  }
  document.getElementById("verdictSub").textContent = lobbyAvg ? ("LOBBY AVG " + lobbyAvg.toLocaleString() + " (" + lobbyInfo.count + "/" + lobbyInfo.totalPlayers + ")") : "";

  const renderCard = (x, isMe) => {
    const { ps, est, smurf, op, ban, awards } = x, tr = ratingTier(ps.rating), pt = partyMap[ps.sid];
    const en = state.lang === "en";
    const enc = (!isMe && ps.sid && state.encounters) ? state.encounters[ps.sid] : null;
    const pNote = (ps.sid && state.playerNotes) ? state.playerNotes[ps.sid] : null;
    const prof = state.profiles[ps.sid] || null;
    const avatarUrl = resolvePlayerAvatarUrl(prof);
    const recent5 = prof && !prof._private
      ? (Array.isArray(prof.recent_matches) ? prof.recent_matches : (Array.isArray(prof.recentMatches) ? prof.recentMatches : [])).slice(0, 5)
      : [];
    const formDotsHtml = recent5.length
      ? recent5.map(rm => {
          const oc = getStr(rm, ["outcome","result"], "").toLowerCase();
          const c = oc === "win" || oc === "w" ? "w" : (oc === "loss" || oc === "lose" || oc === "l" ? "l" : "t");
          return `<span class="pc-fdot ${c}">${c.toUpperCase()}</span>`;
        }).join("")
      : `<span class="pc-fdot n"></span><span class="pc-fdot n"></span><span class="pc-fdot n"></span><span class="pc-fdot n"></span><span class="pc-fdot n"></span>`;
    const partnerTxt = pt && pt.partners && pt.partners.length ? pt.partners.slice(0, 2).join("、") + (pt.partners.length > 2 ? "…" : "") : "";
    const partyTooltip = pt ? ("一起排位成員：" + pt.allNames.join("、")) : "";
    const cardStyle = pt ? ` style="border-left:3px solid ${pt.color};"` : "";
    const mkParts = [];
    if (ps.multi5k) mkParts.push("5K×" + ps.multi5k);
    if (ps.multi4k) mkParts.push("4K×" + ps.multi4k);
    if (ps.multi3k) mkParts.push("3K×" + ps.multi3k);
    if (ps.multi2k) mkParts.push("2K×" + ps.multi2k);
    const mkStr = mkParts.slice(0, 2).join(" ");
    const ratBarW = Math.min(100, Math.max(12, Math.round(50 + ps.rating * 6.5)));
    const kdCol = ps.kd >= 1.0 ? "var(--up-bright)" : "var(--down)";
    const safeName = escapeHtml(ps.name).replace(/\\/g, "\\\\").replace(/'/g, "\\'").replace(/"/g, "&quot;");
    const hasCachedProf = Boolean(prof && !prof._private);
    const popAttrs = (ps.sid && hasCachedProf)
      ? `onmouseenter="showPlayerQuickPop('${ps.sid}', this, event)" onmouseleave="scheduleHidePlayerQuickPop()" onclick="showPlayerQuickPop('${ps.sid}', this, event)" title="查看近期表現"`
      : (ps.sid ? `onclick="openPlayerInspector('${ps.sid}','${safeName}','profile')" title="開啟全螢幕子頁面"` : "");
    const isF = Boolean(ps.sid && isSavedFriend(ps.sid));
    const isExp = Boolean(ps.sid && state.expandedPlayerCards && state.expandedPlayerCards[ps.sid]);
    const isSelfAcct = Boolean(ps.sid && ps.sid === state.steam64);

    return `<div class="p-card fc-pcard ${isMe?'is-me':(smurf.level==='high'?'is-high':'')}"${cardStyle}>
      <div class="pc-avatar-col">
        <button type="button" class="pc-avatar-btn" title="${escapeHtml(ps.name)}" onclick="${ps.sid ? (isSelfAcct ? `closeInspector('profile')` : `openPlayerInspector('${ps.sid}','${safeName}','profile')`) : ''}">
          ${renderPlayerAvatarInner(avatarUrl, ps.name, ps.sid, 15)}
        </button>
        <div class="pc-form-strip" ${popAttrs}>${formDotsHtml}</div>
      </div>

      <div class="pc-body">
        <div class="pc-head">
          <div class="pc-id-wrap">
            <div class="pc-name-row">
              <span class="p-name" onclick="${ps.sid ? (isSelfAcct ? `closeInspector('profile')` : `openPlayerInspector('${ps.sid}','${safeName}','profile')`) : ''}">${escapeHtml(ps.name)}</span>
              ${isMe ? `<span class="badge-me">${state.viewingFriendSteam64?'TARGET':'YOU'}</span>` : ""}
              ${op.badge === "MVP" ? `<span class="mvp-pill">★ MVP</span>` : (op.badge === "ACE" ? `<span class="ace-pill">★ ACE</span>` : "")}
              ${ban.banned ? `<span class="ban-pill" title="${escapeHtml(ban.label)}">🚫 BANNED</span>` : ""}
              ${pt ? `<span class="party-badge" title="${escapeHtml(partyTooltip)}" style="color:${pt.color};background:${pt.color}1e;border:1px solid ${pt.color}55;">${pt.size}排${pt.letter}${partnerTxt ? ' · ' + escapeHtml(partnerTxt) : ''}</span>` : ""}
              ${enc && (enc.allyM > 0 || enc.enemyM > 0) ? `<span class="enc-pill" title="${en?'Encountered in previous cached matches':'曾於其他快取對局遇過'}">${enc.allyM > 0 ? (en ? `🤝 With ${enc.allyM}` : `🤝 同隊${enc.allyM}`) : ''}${enc.allyM > 0 && enc.enemyM > 0 ? ' · ' : ''}${enc.enemyM > 0 ? (en ? `⚔️ Vs ${enc.enemyM}` : `⚔️ 對手${enc.enemyM}`) : ''}</span>` : ""}
              ${pNote && (pNote.tag || pNote.note) ? `<span class="note-pill" title="${escapeHtml(pNote.note || pNote.tag)}" onclick="openPlayerNoteModal('${ps.sid}','${safeName}')">🏷️ ${escapeHtml(pNote.tag || (en?'Note':'備註'))}</span>` : ""}
              ${(!isSelfAcct && ps.sid) ? `<button type="button" class="p-inspect-btn pc-star-btn${isF?' is-friend':''}" title="${isF?(en?'Remove Friend':'移除好友'):(en?'Add Friend':'加好友')}" onclick="toggleSavedFriend('${ps.sid}','${safeName}',event)">${isF?'★':'☆'}</button>` : ""}
              ${(!isMe && ps.sid) ? `<button type="button" class="p-inspect-btn" title="1v1 Compare" onclick="openHeadToHeadCompare('${ps.sid}')">VS</button>` : ""}
              ${ps.sid ? `<button type="button" class="p-inspect-btn" title="${en?'Tag / Note':'貼標籤備註'}" onclick="openPlayerNoteModal('${ps.sid}','${safeName}')">🏷️</button>` : ""}
              ${ps.sid ? `<button type="button" class="p-inspect-btn pc-expand-btn" title="${en?'More stats & actions':'展開詳細數據與操作'}" onclick="togglePlayerCardExpand('${ps.sid}',event)">${isExp?'▴':'▾'}</button>` : ""}
            </div>
            <div class="pc-rank-sub" style="justify-content:flex-start;">
              <span>${(est.curPrem>0||est.curFc>0)?'目前':'預測'}</span>
              ${est.extCount>0?`<span class="mix-pill" title="${escapeHtml((est.extNames||[]).join(' + '))}">${est.blendSourcesCount}${en?'x Mix':'源混合'}</span>`:""}
              ${(est.peak.premier>0||est.peak.faceit>0)?`<span class="peak-pill">最高 ${escapeHtml(est.peak.label)}</span>`:""}
              <span style="color:var(--accent1);">當場</span>${renderPremierBadge(est.matchEstPremier)}
              ${smurf.matchRankGap !== null && smurf.matchRankGap>=3000?`<span class="num" style="color:var(--down);font-weight:800;">+${Math.round(smurf.matchRankGap/1000)}k</span>`:""}
            </div>
          </div>
          <div class="pc-rank-cluster">
            <div class="pc-rank-main">
              ${renderPremierBadge(est.curPrem||est.estPremier)}
              ${renderFaceitIcon(est.curFc||est.faceitNum)}
            </div>
            <span class="op-pill" title="OP.GG Style Match Score">OP ${op.score.toFixed(1)} · #${op.rank}</span>
          </div>
        </div>

        <div class="pc-stat-strip">
          <div class="pc-stat-cell">
            <div class="pc-stat-val pc-rating-val num" style="color:${tr.col};">${ps.rating>=0?"+":""}${ps.rating.toFixed(2)}</div>
            <div class="pc-rat-bar"><div class="pc-rat-bar-fill" style="width:${ratBarW}%;background:${tr.col};"></div></div>
            <div class="pc-stat-lbl" style="color:${tr.col};">RATING · ${tr.lbl}</div>
          </div>
          <div class="pc-stat-cell">
            <div class="pc-stat-val num">${ps.kills}/${ps.deaths}/${ps.assists}</div>
            <div class="pc-stat-lbl">K/D/A</div>
          </div>
          <div class="pc-stat-cell">
            <div class="pc-stat-val num" style="color:${kdCol};">${ps.kd.toFixed(2)}</div>
            <div class="pc-stat-lbl">K/D</div>
          </div>
          <div class="pc-stat-cell">
            <div class="pc-stat-val num">${ps.adr}</div>
            <div class="pc-stat-lbl">ADR · HS ${ps.hsPct}%</div>
          </div>
          <div class="pc-stat-cell">
            <div class="pc-stat-val num" style="font-size:calc(12.5px * var(--num-scale, 1));"><span style="color:${statColor(ps.matchAim,70,50)}">${ps.matchAim}</span><span style="color:var(--muted);margin:0 2px;">/</span><span style="color:${statColor(ps.matchUtil,65,45)}">${ps.matchUtil}</span></div>
            <div class="pc-au-mini">
              <div class="pc-au-bars">
                <div class="pc-au-track"><div class="pc-au-fill" style="width:${ps.matchAim}%;background:${statColor(ps.matchAim,70,50)};"></div></div>
                <div class="pc-au-track"><div class="pc-au-fill" style="width:${ps.matchUtil}%;background:${statColor(ps.matchUtil,65,45)};"></div></div>
              </div>
            </div>
            <div class="pc-stat-lbl">${ps.matchAUOfficial?'<span style="color:var(--up-bright);">官方當場</span>':'當場 A/U'}</div>
          </div>
        </div>

        <div class="pc-foot">
          <div class="pc-prof-strip">
            <div class="pc-prof-au">
              <span class="pc-prof-tag">${est.hasAUP?'官方 Profile':(est.scraping?'<span style="color:var(--amber);">抓取中…</span>':'Profile')}</span>
              <span class="pc-prof-num" style="color:${est.aim>0?statColor(est.aim,70,50):'var(--muted)'};">A ${est.aim>0?est.aim:(est.scraping?'…':'--')}</span>
              <span class="pc-prof-num" style="color:${est.util>0?statColor(est.util,65,45):'var(--muted)'};">U ${est.util>0?est.util:(est.scraping?'…':'--')}</span>
              ${est.pos>0?`<span class="pc-prof-num" style="color:${statColor(est.pos,65,45)};">P ${est.pos}</span>`:''}
            </div>
            <span class="pc-wide-tel">${ps.reactMs>0?`TTD ${ps.reactMs}ms`:''}${ps.preaim>0?` · ${ps.preaim.toFixed(1)}°`:''}${ps.csGood>0?` · CS ${ps.csGood}%`:''}${mkStr?` · ${mkStr}`:''}</span>
            ${awards.length ? `<span class="award-row">${awards.map(aw => `<span class="award-pill${aw.warn?' warn':''}">${escapeHtml(aw.text)}</span>`).join("")}</span>` : ""}
          </div>
          <div class="smurf-box"${smurf.cappedBySingleMatchGuard?` title="原始分數 ${smurf.rawScore}，單場證據上限保護（cap=59）"`:""}>
            ${renderGauge(smurf.score, smurf.col)}
            <div class="smurf-meta">
              <span class="smurf-lbl" style="color:${smurf.col}">${smurf.label}</span>
              <span class="smurf-reason" title="${escapeHtml(smurf.reason)}${smurf.cappedBySingleMatchGuard?(' (raw '+smurf.rawScore+')'):''}">${escapeHtml(smurf.reason)}</span>
            </div>
          </div>
        </div>
        ${isExp && ps.sid ? `<div class="pc-expand-drawer">
          <div class="pc-exp-grid">
            <div class="pc-exp-kv"><b>${ps.preaim>0?ps.preaim.toFixed(1)+'°':'--'}</b><span>PREAIM</span></div>
            <div class="pc-exp-kv"><b>${ps.reactMs>0?ps.reactMs+'ms':'--'}</b><span>TTD</span></div>
            <div class="pc-exp-kv"><b>${ps.accSpot>0?ps.accSpot+'%':'--'}</b><span>SPOTTED</span></div>
            <div class="pc-exp-kv"><b>${ps.sprayAcc>0?ps.sprayAcc+'%':'--'}</b><span>SPRAY</span></div>
            <div class="pc-exp-kv"><b>${ps.csGood>0?ps.csGood+'%':'--'}</b><span>CS%</span></div>
            <div class="pc-exp-kv"><b>${ps.fHitFoe}/${ps.fThrown}</b><span>FLASH</span></div>
            <div class="pc-exp-kv"><b>${ps.heDmg>0?ps.heDmg.toFixed(1):'0'}</b><span>HE AVG</span></div>
            <div class="pc-exp-kv"><b>${ps.tradeOpp>0?Math.round(ps.tradeSucc/ps.tradeOpp*100)+'%':'--'}</b><span>TRADE%</span></div>
          </div>
          <div class="pc-exp-actions">
            <button type="button" class="p-inspect-btn" onclick="${isSelfAcct?`closeInspector('match')`:`openPlayerInspector('${ps.sid}','${safeName}','match')`}">${en?'Matches':'對局'}</button>
            <button type="button" class="p-inspect-btn" onclick="${isSelfAcct?`closeInspector('profile')`:`openPlayerInspector('${ps.sid}','${safeName}','profile')`}">${en?'Profile':'個人檔案'}</button>
            <button type="button" class="p-inspect-btn" onclick="${isSelfAcct?`closeInspector('records')`:`openPlayerInspector('${ps.sid}','${safeName}','records')`}">${en?'Records':'表現紀錄'}</button>
            ${renderExternalSourceButtonsHtml(ps.sid, true)}
            <button type="button" class="p-inspect-btn" onclick="openExternalSource('steam','${ps.sid}')">Steam</button>
            <button type="button" class="p-inspect-btn" onclick="copySteam64('${ps.sid}',this)"><span>${en?'Copy ID':'複製 ID'}</span></button>
          </div>
        </div>` : ''}
      </div>
    </div>`;
  };
  const noPlayersHtml = `<div style="padding:14px 10px;text-align:center;color:var(--muted);font-size:11px;border:1px dashed var(--border);border-radius:var(--r-ctrl);">${state.lang === 'en' ? 'No player rows available for this team.' : '此隊伍暫無可顯示的玩家資料。'}</div>`;
  document.getElementById("allyList").innerHTML = aList.length ? aList.map(x => renderCard(x, x.ps.sid === me.sid)).join("") : noPlayersHtml;
  document.getElementById("enemyList").innerHTML = eList.length ? eList.map(x => renderCard(x, false)).join("") : noPlayersHtml;
  renderWideRail(allies, enemies, parsed, me);
  if (typeof renderPrevRoundCard === "function") renderPrevRoundCard();
  if (state.gsi && state.gsi.active && typeof renderGsiLiveBar === "function") renderGsiLiveBar(state.gsi);
  if (typeof renderMediaDock === "function") renderMediaDock();
  if (typeof renderHomeSummaryStrip === "function") renderHomeSummaryStrip();
  if (typeof renderRoundAnalysisPanel === "function") renderRoundAnalysisPanel(match, parsed, me, allies, enemies, mySc, enSc, myTeam);
}


export function initializeMatch() {
  if (typeof document !== "undefined") {
    const ml = document.getElementById("matchListPanel");
    if (ml && !state.matches.length) {
      ml.classList.add("is-empty");
    }
  }
}
