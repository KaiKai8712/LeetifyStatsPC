// Module: match/match-player-stats.js (DAG rank 4)
import { PERSONAL_AU_WEIGHT, state } from "../core/dashboard-state.js";
import { extractProfileRatings, getNum, getRecent20AU, getStr, normalizeRating, normOfficialAU } from "../core/dashboard-utils.js";
import { estimateSkillRankPure, evaluateSmurfPure, scoreMatchAim, scoreMatchUtil } from "../core/rank-engine.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const getBlendedExternalData = (...args) => callHook("getBlendedExternalData", ...args);
const renderCurrentMatch = (...args) => callHook("renderCurrentMatch", ...args);

export function togglePlayerCardExpand(sid, ev) {
  if (ev && ev.stopPropagation) ev.stopPropagation();
  if (!sid) return;
  if (!state.expandedPlayerCards) state.expandedPlayerCards = {};
  if (state.expandedPlayerCards[sid]) delete state.expandedPlayerCards[sid];
  else state.expandedPlayerCards[sid] = true;
  if (state.matches && state.matches.length) renderCurrentMatch();
}


export function extractPlayerBans(prof) {
  if (!prof || typeof prof !== "object") return { banned: false, label: "" };
  const list = [];
  const pb = prof.platformBans || prof.bans;
  if (Array.isArray(pb)) {
    pb.forEach(b => {
      if (!b) return;
      if (typeof b === "string") list.push(b);
      else if (typeof b === "object") {
        const p = getStr(b, ["platform","type","source","reason"], "BAN");
        list.push(p);
      }
    });
  } else if (pb && typeof pb === "object") {
    Object.keys(pb).forEach(k => { if (pb[k]) list.push(k); });
  }
  return { banned: list.length > 0, label: list.join(", ").toUpperCase() || "VAC / GAME BAN" };
}


export function computeMatchOpScores(parsed, myTeam, mySc, enSc) {
  const map = {};
  if (!Array.isArray(parsed) || !parsed.length) return map;
  const rawList = parsed.map(p => {
    const ratPart = Math.max(0, Math.min(10, 5.2 + p.rating * 0.62));
    const adrPart = Math.max(0, Math.min(10, (p.adr / 112) * 10));
    const kdPart = Math.max(0, Math.min(10, (p.kd / 1.55) * 10));
    const auPart = Math.max(0, Math.min(10, ((p.matchAim * 0.6 + p.matchUtil * 0.4) / 88) * 10));
    const impactRaw = (p.multi5k * 3.0 + p.multi4k * 2.0 + p.multi3k * 1.1 + p.multi2k * 0.45) + (p.tradeSucc * 0.55) + (p.fHitFoe * 0.14);
    const impPart = Math.max(0, Math.min(10, 3.2 + impactRaw));
    const sc = Math.max(1.5, Math.min(10.0, ratPart * 0.36 + adrPart * 0.22 + kdPart * 0.16 + auPart * 0.14 + impPart * 0.12));
    return { sid: p.sid, name: p.name, team: p.team, score: Number(sc.toFixed(1)), exact: sc };
  }).sort((a, b) => b.exact - a.exact);

  const winTeam = mySc > enSc ? myTeam : (enSc > mySc ? (parsed.find(x => x.team !== myTeam) || {}).team : null);
  let mvpAssigned = false, aceAssigned = false;
  rawList.forEach((item, idx) => {
    let badge = "";
    if (winTeam !== null && winTeam !== undefined) {
      if (!mvpAssigned && item.team === winTeam) { badge = "MVP"; mvpAssigned = true; }
      else if (!aceAssigned && item.team !== winTeam) { badge = "ACE"; aceAssigned = true; }
    } else if (idx === 0) {
      badge = "MVP"; mvpAssigned = true;
    }
    map[item.sid || ("name:" + item.name)] = { score: item.score, rank: idx + 1, badge };
  });
  return map;
}


export function computeMatchAwards(parsed) {
  const out = {};
  if (!Array.isArray(parsed) || parsed.length < 2) return out;
  const en = state.lang === "en";
  const add = (p, text, warn) => {
    if (!p) return;
    const k = p.sid || ("name:" + p.name);
    if (!out[k]) out[k] = [];
    if (out[k].length < 2) out[k].push({ text, warn: Boolean(warn) });
  };
  const topWhere = (pred, valFn, asc) => {
    const c = parsed.filter(pred);
    if (!c.length) return null;
    c.sort((a, b) => asc ? (valFn(a) - valFn(b)) : (valFn(b) - valFn(a)));
    return c[0];
  };
  add(topWhere(x => x.reactMs > 150 && x.reactMs <= 565 && x.kills >= 10, x => x.reactMs, true), en ? "⚡ Fast Trigger" : "⚡ 神經刀", false);
  add(topWhere(x => x.preaim > 1 && x.preaim <= 8.6 && x.kills >= 8, x => x.preaim, true), en ? "🎯 Crosshair God" : "🎯 預瞄機器", false);
  add(topWhere(x => x.csGood >= 80 && x.kills >= 8, x => x.csGood, false), en ? "🧱 Strafe Master" : "🧱 急停大師", false);
  add(topWhere(x => x.fHitFoe >= 9, x => x.fHitFoe, false), en ? "🔦 Flash Master" : "🔦 閃光之神", false);
  add(topWhere(x => x.heDmg >= 13, x => x.heDmg, false), en ? "💣 Nade Menace" : "💣 炸彈客", false);
  add(topWhere(x => x.tradeSucc >= 4, x => x.tradeSucc, false), en ? "🔄 Trade King" : "🔄 補槍王", false);
  const mkScore = x => x.multi5k * 5 + x.multi4k * 4 + x.multi3k * 3 + x.multi2k * 1.5;
  add(topWhere(x => mkScore(x) >= 6, mkScore, false), en ? "🔥 Multi-Killer" : "🔥 多殺收割", false);
  parsed.forEach(p => {
    if (p.uDeath >= 440 && p.deaths >= 11) add(p, en ? ("💸 Unused $" + Math.round(p.uDeath)) : ("💸 留道具 $" + Math.round(p.uDeath)), true);
  });
  return out;
}


export function detectPartyStacks(parsed) {
  const res = {}, byT = {}, cols = ["#2962ff","#b388ff","#f59e0b","#26a69a"];
  parsed.forEach(p => { if (!byT[p.team]) byT[p.team] = []; byT[p.team].push(p); });
  Object.values(byT).forEach(tp => {
    const n = tp.length; if (n < 2) return;
    const par = tp.map((_, i) => i), find = i => par[i]===i?i:(par[i]=find(par[i])), unite = (a,b) => { const ra=find(a),rb=find(b); if(ra!==rb) par[ra]=rb; };
    const sidToIdx = {};
    tp.forEach((p, idx) => { if (p.sid) sidToIdx[p.sid] = idx; });
    const dg = {};
    tp.forEach((p, idx) => { if (p.partyId) { if (!dg[p.partyId]) dg[p.partyId] = []; dg[p.partyId].push(idx); } });
    Object.values(dg).forEach(ix => { for (let i = 1; i < ix.length; i++) unite(ix[0], ix[i]); });
    const rSets = tp.map(p => {
      const s = new Set(), pr = state.profiles[p.sid];
      const arr = pr ? (Array.isArray(pr.recent_matches) ? pr.recent_matches : (Array.isArray(pr.games) ? pr.games : [])) : [];
      arr.forEach(rm => { const id = getStr(rm, ["id","match_id","gameId"], ""); if (id) s.add(id); });
      return s;
    });
    for (let i = 0; i < n; i++) for (let j = i + 1; j < n; j++) {
      let sh = 0; rSets[i].forEach(id => { if (rSets[j].has(id)) sh++; });
      if (sh >= 2) unite(i, j);
    }
    tp.forEach((p, i) => {
      const pr = state.profiles[p.sid];
      const tms = pr ? (Array.isArray(pr.recent_teammates) ? pr.recent_teammates : (Array.isArray(pr.teammates) ? pr.teammates : [])) : [];
      tms.forEach(tm => {
        const tSid = getStr(tm, ["steam64_id","steam64Id","id"], "");
        const cnt = getNum(tm, ["recent_matches_count","recentMatchesCount","matches","count"], 0);
        if (tSid && sidToIdx[tSid] !== undefined && sidToIdx[tSid] !== i && (cnt >= 2 || cnt === 0)) unite(i, sidToIdx[tSid]);
      });
    });
    const comps = {};
    for (let i = 0; i < n; i++) { const r = find(i); if (!comps[r]) comps[r] = []; comps[r].push(tp[i]); }
    let gi = 0; const lts = ["A","B","C"];
    Object.values(comps).forEach(ms => {
      if (ms.length >= 2) {
        const col = cols[gi % cols.length], lt = ms.length >= 5 ? "" : (" " + lts[gi % lts.length]);
        const allNames = ms.map(x => x.name);
        ms.forEach(m => {
          const others = ms.filter(x => x.sid !== m.sid).map(x => x.name);
          res[m.sid] = { size: ms.length, letter: lt, color: col, partners: others, allNames };
        });
        gi++;
      }
    });
  });
  return res;
}

export function parsePlayerStats(s, useMatchOfficialAU) {
  const kills = getNum(s, ["total_kills","kills"], 0), deaths = getNum(s, ["total_deaths","deaths"], 0), assists = getNum(s, ["total_assists","assists"], 0);
  const hsKills = getNum(s, ["total_hs_kills","hs_kills"], 0), hsPct = kills > 0 ? Math.round(hsKills / kills * 100) : Math.round(getNum(s, ["hs_pct"], 0));
  const adr = Math.round(getNum(s, ["dpr","adr","damage_per_round"], 0)), rating = normalizeRating(getNum(s, ["leetify_rating","leetifyRating"], 0));
  const rawT = getNum(s, ["t_leetify_rating","tLeetifyRating"], null), rawCT = getNum(s, ["ct_leetify_rating","ctLeetifyRating"], null);
  const kd = deaths > 0 ? kills / deaths : kills;
  const accSpot = getNum(s, ["accuracy_enemy_spotted"], 0);
  const accHead = getNum(s, ["accuracy_head"], 0);
  const sprayAccRaw = getNum(s, ["spray_accuracy"], null);
  const csGoodRaw = getNum(s, ["counter_strafing_shots_good_ratio", "counter_strafing_good_shots_ratio"], null);
  const preaimRaw = getNum(s, ["preaim"], null);
  const reactRaw = getNum(s, ["reaction_time", "reaction_time_ms"], null);
  const sprayAcc = sprayAccRaw !== null ? sprayAccRaw : 0;
  const csGood = csGoodRaw !== null ? csGoodRaw : 0;
  const reactRawNorm = reactRaw !== null ? (reactRaw > 2 ? reactRaw / 1000 : reactRaw) : null;
  const aimRes = scoreMatchAim({
    ...s,
    hsPct,
    adr,
    kd,
    rating
  });
  const calcMatchAim = aimRes.score;
  const pSid = getStr(s, ["steam64_id","steam64Id","steam_id"], "");
  const pName = getStr(s, ["name","username"], "Player");
  const offAU = (useMatchOfficialAU !== false && state.matchOfficialAU) ? (state.matchOfficialAU[pSid] || state.matchOfficialAU["name:" + pName.trim().toLowerCase()]) : null;
  const sr = s.rating || s.ratings || {};
  let offAim = normOfficialAU(getNum(offAU || {}, ["aim"], null));
  if (offAim === null) offAim = normOfficialAU(getNum(sr, ["aim","aim_rating","aimRating"], null));
  if (offAim === null) offAim = normOfficialAU(getNum(s, ["aim","aim_rating","aimRating"], null));
  const matchAim = offAim !== null ? offAim : calcMatchAim;

  const fThrown = getNum(s, ["flashbang_thrown","flashbangThrown"], 0);
  const fHitFoe = getNum(s, ["flashbang_hit_foe","flashbangHitFoe"], 0);
  const heDmg = getNum(s, ["he_foes_damage_avg","heFoesDamageAvg"], 0);
  const uDeathRaw = getNum(s, ["utility_on_death_avg","utilityOnDeathAvg"], null);
  const uDeath = uDeathRaw !== null ? uDeathRaw : 0;
  const utilRes = scoreMatchUtil({
    ...s,
    total_assists: assists,
    rating
  });
  const calcMatchUtil = utilRes.score;
  let offUtil = normOfficialAU(getNum(offAU || {}, ["utility","util"], null));
  if (offUtil === null) offUtil = normOfficialAU(getNum(sr, ["utility","utility_rating","utilityRating"], null));
  if (offUtil === null) offUtil = normOfficialAU(getNum(s, ["utility","utility_rating","utilityRating"], null));
  const matchUtil = offUtil !== null ? offUtil : calcMatchUtil;

  return {
    sid: pSid, name: pName,
    team: getNum(s, ["initial_team_number","team_number","initialTeamNumber","teamNumber"], 2), partyId: getStr(s, ["party_id","partyId","lobby_id"], ""),
    kills, deaths, assists, kd, adr, hsPct, rating,
    tRating: rawT !== null ? normalizeRating(rawT) : null, ctRating: rawCT !== null ? normalizeRating(rawCT) : null,
    matchAim, matchUtil, hasOfficialAim: offAim !== null, hasOfficialUtil: offUtil !== null, matchAUOfficial: (offAim !== null || offUtil !== null),
    aimCoverage: aimRes.coverage, utilCoverage: utilRes.coverage, aimMethod: offAim !== null ? "official" : aimRes.method, utilMethod: offUtil !== null ? "official" : utilRes.method,
    preaim: preaimRaw !== null ? preaimRaw : 0,
    preaimRaw: preaimRaw,
    reactMs: (reactRawNorm !== null && reactRawNorm > 0) ? Math.round(reactRawNorm * 1000) : 0,
    reactMsRaw: (reactRawNorm !== null && reactRawNorm > 0) ? Math.round(reactRawNorm * 1000) : null,
    accSpot: Math.round(accSpot * 100), accHead: Math.round(accHead * 100), accAll: Math.round(getNum(s, ["accuracy"], 0) * 100),
    sprayAcc: Math.round(sprayAcc * 100), csGood: Math.round(csGood * 100),
    sprayAccRaw: sprayAccRaw !== null ? (sprayAccRaw >= 0 && sprayAccRaw <= 1 ? Math.round(sprayAccRaw * 100) : Math.round(sprayAccRaw)) : null,
    csGoodRaw: csGoodRaw !== null ? (csGoodRaw >= 0 && csGoodRaw <= 1 ? Math.round(csGoodRaw * 100) : Math.round(csGoodRaw)) : null,
    fHitFoe, fThrown, heDmg, uDeath, uDeathRaw,
    tradeSucc: getNum(s, ["trade_kills_succeed","tradeKillsSucceed"], 0),
    tradeAtt: getNum(s, ["trade_kill_attempts","tradeKillAttempts"], 0),
    tradeOpp: getNum(s, ["trade_kill_opportunities","tradeKillOpportunities"], 0),
    survPct: Math.round(getNum(s, ["rounds_survived_percentage","roundsSurvivedPercentage"], 0) * 100),
    multi2k: getNum(s, ["multi2k"], 0), multi3k: getNum(s, ["multi3k"], 0), multi4k: getNum(s, ["multi4k"], 0), multi5k: getNum(s, ["multi5k"], 0)
  };
}

export function estimateSkillRank(ps, prof) {
  const blend = getBlendedExternalData(prof, ps && ps.sid);
  const r20 = getRecent20AU(ps && ps.sid, extractProfileRatings(prof));
  return estimateSkillRankPure(ps, prof, { blend, r20, personalAuWeight: PERSONAL_AU_WEIGHT });
}

export function evaluateSmurf(ps, prof, est, lobbyAvg) {
  return evaluateSmurfPure(ps, prof, est, lobbyAvg);
}

/* HOME MATCH VIEW RENDERING */
