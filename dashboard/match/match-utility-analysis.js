// Module: match/match-utility-analysis.js (DAG rank 5)
import { state } from "../core/dashboard-state.js";
import { getNum, getStr, normOfficialAU, parseMatchDate, trimmedMean } from "../core/dashboard-utils.js";
import { parsePlayerStats } from "../match/match-player-stats.js";

export function computePlayerMatchTelemetry(sid) {
  const out = {
    cnt: 0, accSpot: null, accHead: null, accAll: null, csGood: null, sprayAcc: null,
    preaim: null, reactMs: null, tradeKill: null, hsKillPct: null, flKill: null,
    flFoe: null, flDur: null, heFoe: null, uDeath: null, tRat: null, ctRat: null, leetRat: null,
    nFl: 0, nHe: 0, nSm: 0, nMo: 0, totalUtilThrown: 0, flPerMatch: null,
    recent: []
  };
  const pool = [];
  const seen = new Set();
  const pushList = (arr) => {
    if (!Array.isArray(arr)) return;
    arr.forEach(m => {
      if (!m || typeof m !== "object") return;
      const mid = getStr(m, ["id", "gameId", "match_id"], "");
      if (mid && seen.has(mid)) return;
      const rawSt = m.stats || m.player_stats || m.playerStats || [];
      if (!Array.isArray(rawSt) || !rawSt.length) return;
      const ps = rawSt.find(s => getStr(s, ["steam64_id", "steam64Id", "steam_id"], "") === sid);
      if (!ps) return;
      if (mid) seen.add(mid);
      pool.push({ m, ps, mid, dt: parseMatchDate(m) });
    });
  };
  pushList(state.matches);
  if (state.myData && Array.isArray(state.myData.matches) && state.myData.matches !== state.matches) {
    pushList(state.myData.matches);
  }
  if (!pool.length) return out;
  pool.sort((a, b) => (b.dt ? b.dt.getTime() : 0) - (a.dt ? a.dt.getTime() : 0));

  const acc = { spot:[], head:[], all:[], cs:[], spray:[], pre:[], rt:[], flDur:[], he:[], ud:[], tR:[], ctR:[], lR:[] };
  let totKills = 0, totHs = 0, totTrOpp = 0, totTrSuc = 0, totFlKill = 0, totFlHit = 0, totFl = 0;
  const pushN = (arr, v) => { if (v !== null && v !== undefined && !isNaN(Number(v))) arr.push(Number(v)); };
  const avgN = arr => trimmedMean(arr, 0.1);

  pool.forEach(({ m, ps, mid, dt }) => {
    out.cnt++;
    pushN(acc.spot, getNum(ps, ["accuracy_enemy_spotted"], null));
    pushN(acc.head, getNum(ps, ["accuracy_head"], null));
    pushN(acc.all, getNum(ps, ["accuracy"], null));
    pushN(acc.cs, getNum(ps, ["counter_strafing_shots_good_ratio", "counter_strafing_good_shots_ratio"], null));
    pushN(acc.spray, getNum(ps, ["spray_accuracy"], null));
    pushN(acc.pre, getNum(ps, ["preaim"], null));
    pushN(acc.rt, getNum(ps, ["reaction_time", "reaction_time_ms"], null));
    pushN(acc.flDur, getNum(ps, ["flashbang_hit_foe_avg_duration"], null));
    pushN(acc.he, getNum(ps, ["he_foes_damage_avg"], null));
    pushN(acc.ud, getNum(ps, ["utility_on_death_avg"], null));
    pushN(acc.tR, getNum(ps, ["t_leetify_rating"], null));
    pushN(acc.ctR, getNum(ps, ["ct_leetify_rating"], null));
    pushN(acc.lR, getNum(ps, ["leetify_rating", "leetifyRating"], null));

    const k = getNum(ps, ["total_kills", "kills"], 0) || 0;
    const hs = getNum(ps, ["total_hs_kills", "hs_kills"], 0) || 0;
    totKills += k; totHs += hs;
    const trAtt = getNum(ps, ["trade_kill_attempts", "trade_kill_opportunities"], 0) || 0;
    const trSuc = getNum(ps, ["trade_kills_succeed"], 0) || 0;
    totTrOpp += trAtt; totTrSuc += trSuc;
    const fk = getNum(ps, ["flashbang_leading_to_kill"], 0) || 0;
    const fh = getNum(ps, ["flashbang_hit_foe"], 0) || 0;
    const fT = getNum(ps, ["flashbang_thrown"], 0) || 0;
    const hT = getNum(ps, ["he_thrown"], 0) || 0;
    const sT = getNum(ps, ["smoke_thrown"], 0) || 0;
    const mT = getNum(ps, ["molotov_thrown"], 0) || 0;
    totFlKill += fk; totFlHit += fh; totFl += fT;
    out.nFl += fT; out.nHe += hT; out.nSm += sT; out.nMo += mT;

    const myTeam = getNum(ps, ["initial_team_number", "team_number"], -1);
    let mySc = 0, enSc = 0, hasSc = false;
    const ts = m.team_scores || m.teamScores || [];
    if (Array.isArray(ts) && ts.length >= 2) {
      ts.forEach(t => {
        if (t && typeof t === "object") {
          const tn = getNum(t, ["team_number", "teamNumber"], -1);
          const sc = getNum(t, ["score"], 0);
          if (tn === myTeam) { mySc = sc; hasSc = true; }
          else if (tn >= 0) { enSc = sc; hasSc = true; }
        }
      });
    }
    const outcome = hasSc ? (mySc > enSc ? "win" : (mySc < enSc ? "loss" : "tie")) : "tie";
    const rtRaw = getNum(ps, ["reaction_time", "reaction_time_ms"], null);
    out.recent.push({
      id: mid,
      outcome: outcome,
      map_name: getStr(m, ["map_name", "mapName", "map"], ""),
      score: hasSc ? [mySc, enSc] : null,
      data_source: getStr(m, ["data_source", "dataSource"], ""),
      leetify_rating: getNum(ps, ["leetify_rating", "leetifyRating"], null),
      reaction_time_ms: rtRaw !== null ? (rtRaw > 0 && rtRaw < 10 ? rtRaw * 1000 : rtRaw) : null,
      preaim: getNum(ps, ["preaim"], null),
      finished_at: getStr(m, ["finished_at", "finishedAt", "created_at"], dt ? dt.toISOString() : "")
    });
  });

  out.accSpot = avgN(acc.spot);
  out.accHead = avgN(acc.head);
  out.accAll = avgN(acc.all);
  out.csGood = avgN(acc.cs);
  out.sprayAcc = avgN(acc.spray);
  out.preaim = avgN(acc.pre);
  out.reactMs = avgN(acc.rt);
  out.flDur = avgN(acc.flDur);
  out.heFoe = avgN(acc.he);
  out.uDeath = avgN(acc.ud);
  out.tRat = avgN(acc.tR);
  out.ctRat = avgN(acc.ctR);
  out.leetRat = avgN(acc.lR);
  if (totTrOpp > 0) out.tradeKill = (totTrSuc / totTrOpp) * 100;
  if (totKills > 0) { out.hsKillPct = (totHs / totKills) * 100; out.flKill = (totFlKill / totKills) * 100; }
  if (totFl > 0) out.flFoe = totFlHit / totFl;
  out.totalUtilThrown = out.nFl + out.nHe + out.nSm + out.nMo;
  out.flPerMatch = out.cnt > 0 ? out.nFl / out.cnt : null;
  return out;
}


export function lookupHistoryAU(m, dt, map, kills, deaths, rating) {
  if (!state.matchHistoryAU || state.viewingFriendSteam64) return null;
  const mid = getStr(m, ["id","match_id","gameId"], "");
  if (mid && state.matchHistoryAU[mid]) return state.matchHistoryAU[mid];
  if (typeof rating === "number" && !isNaN(rating)) {
    const rk0 = `${map}|${kills}|${deaths}|${rating.toFixed(2)}`;
    if (state.matchHistoryAU[rk0]) return state.matchHistoryAU[rk0];
    const rk1 = `${map}|${kills}|${deaths}|${(rating + 0.01).toFixed(2)}`;
    if (state.matchHistoryAU[rk1]) return state.matchHistoryAU[rk1];
    const rk2 = `${map}|${kills}|${deaths}|${(rating - 0.01).toFixed(2)}`;
    if (state.matchHistoryAU[rk2]) return state.matchHistoryAU[rk2];
  }
  if (dt) {
    const y = dt.getFullYear(), mo = String(dt.getMonth()+1).padStart(2,"0"), da = String(dt.getDate()).padStart(2,"0");
    const k1 = `${y}-${mo}-${da}|${map}|${kills}|${deaths}`;
    if (state.matchHistoryAU[k1]) return state.matchHistoryAU[k1];
    const k2 = `${mo}/${da}|${map}|${kills}|${deaths}`;
    if (state.matchHistoryAU[k2]) return state.matchHistoryAU[k2];
  }
  return null;
}

export function extractMyRecords() {
  const focusSid = state.viewingFriendSteam64 || state.steam64;
  const rows = [];
  state.matches.forEach((m, origIdx) => {
    const rawStats = m.stats || m.player_stats || [];
    const dt = parseMatchDate(m);
    const map = getStr(m, ["map_name","mapName","map"], "MAP").replace(/^de_/i, "").toUpperCase();
    if (rawStats.length) {
      const parsed = rawStats.map(s => parsePlayerStats(s, origIdx === state.currentMatchIndex));
      const me = parsed.find(x => focusSid && x.sid === focusSid) || parsed[0];
      if (!me) return;
      let mySc = 0, enSc = 0;
      const ts = m.team_scores || m.teamScores || [];
      if (Array.isArray(ts) && ts.length >= 2) {
        ts.forEach(t => { if (t && typeof t === "object") { const tn = getNum(t,["team_number","teamNumber"],-1), s = getNum(t,["score"],0); if (tn === me.team) mySc = s; else if (tn >= 0) enSc = s; } });
      }
      const res = mySc > enSc ? "W" : (mySc < enSc ? "L" : "T");
      const histAU = lookupHistoryAU(m, dt, map, me.kills, me.deaths, me.rating);
      let realAim = me.hasOfficialAim ? me.matchAim : (histAU ? normOfficialAU(getNum(histAU, ["aim"], null)) : null);
      let realUtil = me.hasOfficialUtil ? me.matchUtil : (histAU ? normOfficialAU(getNum(histAU, ["utility","util"], null)) : null);
      const allies = parsed.filter(p => p.team === me.team);
      const otherAllies = allies.filter(p => p.sid !== me.sid);
      const enemies = parsed.filter(p => p.team !== me.team);
      const allyAvgRating = otherAllies.length ? otherAllies.reduce((a, p) => a + p.rating, 0) / otherAllies.length : null;
      const allyAvgAdr = otherAllies.length ? otherAllies.reduce((a, p) => a + p.adr, 0) / otherAllies.length : null;
      const enemyAvgAdr = enemies.length ? enemies.reduce((a, p) => a + p.adr, 0) / enemies.length : null;
      let myRankInTeam = null;
      if (allies.length >= 2) {
        const sortedAllies = allies.slice().sort((a, b) => b.rating - a.rating);
        const posIdx = sortedAllies.findIndex(p => p.sid === me.sid);
        if (posIdx >= 0) myRankInTeam = posIdx + 1;
      }
      rows.push({
        origIdx, date: dt, ts: dt ? dt.getTime() : (Date.now() - origIdx * 3600 * 1000),
        map, res, mySc, enSc, score: `${mySc}:${enSc}`,
        kills: me.kills, deaths: me.deaths, assists: me.assists, kd: me.kd,
        adr: me.adr, hsPct: me.hsPct, accHead: me.accHead, accAll: me.accAll, rating: me.rating,
        tRating: me.tRating, ctRating: me.ctRating,
        aim: realAim, util: realUtil,
        preaim: me.preaim, reactMs: me.reactMs, accSpot: me.accSpot, sprayAcc: me.sprayAcc,
        csGood: me.csGood, survPct: me.survPct, fHitFoe: me.fHitFoe, fThrown: me.fThrown,
        heDmg: me.heDmg || 0, uDeath: me.uDeath || 0,
        preaimRaw: me.preaimRaw !== undefined ? me.preaimRaw : null,
        reactMsRaw: me.reactMsRaw !== undefined ? me.reactMsRaw : null,
        sprayAccRaw: me.sprayAccRaw !== undefined ? me.sprayAccRaw : null,
        csGoodRaw: me.csGoodRaw !== undefined ? me.csGoodRaw : null,
        uDeathRaw: me.uDeathRaw !== undefined ? me.uDeathRaw : null,
        multi2k: me.multi2k || 0, multi3k: me.multi3k || 0, multi4k: me.multi4k || 0, multi5k: me.multi5k || 0,
        tradeSucc: me.tradeSucc, tradeAtt: me.tradeAtt, tradeOpp: me.tradeOpp,
        allyAvgRating, allyAvgAdr, enemyAvgAdr, myRankInTeam,
        isCloseGame: Math.abs(mySc - enSc) <= 3
      });
    } else {
      let mySc = 0, enSc = 0;
      if (Array.isArray(m.score) && m.score.length >= 2) { mySc = Number(m.score[0]) || 0; enSc = Number(m.score[1]) || 0; }
      const out = getStr(m, ["outcome","result"], "").toLowerCase();
      const res = out === "win" ? "W" : (out === "loss" ? "L" : (mySc > enSc ? "W" : (mySc < enSc ? "L" : "T")));
      let rat = getNum(m, ["leetify_rating","leetifyRating","rating"], 0);
      if (rat !== 0 && Math.abs(rat) <= 1.2) rat = rat * 100;
      const k = getNum(m, ["kills","total_kills"], 0), d = getNum(m, ["deaths","total_deaths"], 0), a = getNum(m, ["assists","total_assists"], 0);
      const kd = d > 0 ? (k / d) : k;
      const histAU = lookupHistoryAU(m, dt, map, k, d, rat);
      let realAim = normOfficialAU(getNum(m, ["aim","aim_rating"], null));
      if (realAim === null && histAU) realAim = normOfficialAU(getNum(histAU, ["aim"], null));
      let realUtil = normOfficialAU(getNum(m, ["utility","utility_rating"], null));
      if (realUtil === null && histAU) realUtil = normOfficialAU(getNum(histAU, ["utility","util"], null));
      rows.push({
        origIdx, date: dt, ts: dt ? dt.getTime() : (Date.now() - origIdx * 3600 * 1000),
        map, res, mySc, enSc, score: `${mySc}:${enSc}`,
        kills: k, deaths: d, assists: a, kd,
        adr: Math.round(getNum(m, ["adr","dpr"], 0)), hsPct: Math.round(getNum(m, ["hs_pct","hsPct"], 0)),
        accHead: 0, accAll: 0, rating: rat, tRating: null, ctRating: null, aim: realAim, util: realUtil,
        preaim: 0, reactMs: 0, accSpot: 0, sprayAcc: 0, csGood: 0, survPct: 0, fHitFoe: 0, fThrown: 0,
        heDmg: 0, uDeath: 0, multi2k: 0, multi3k: 0, multi4k: 0, multi5k: 0,
        preaimRaw: null, reactMsRaw: null, sprayAccRaw: null, csGoodRaw: null, uDeathRaw: null,
        tradeSucc: 0, tradeAtt: 0, tradeOpp: 0,
        allyAvgRating: null, allyAvgAdr: null, enemyAvgAdr: null, myRankInTeam: null,
        isCloseGame: Math.abs(mySc - enSc) <= 3
      });
    }
  });
  return rows;
}

export function filterRecordsByTf(rows, tf) {
  if (tf === "all") return rows;
  if (tf === "m5") return rows.slice(0, 5);
  if (tf === "m10") return rows.slice(0, 10);
  if (tf === "m25") return rows.slice(0, 25);
  if (tf === "m100") return rows.slice(0, 100);
  const now = new Date();
  let cutoff;
  if (tf === "1d") {
    cutoff = new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime();
  } else {
    const days = tf === "3d" ? 3 : (tf === "5d" ? 5 : 30);
    cutoff = now.getTime() - days * 86400 * 1000;
  }
  return rows.filter(r => r.ts >= cutoff);
}

