// Module: compare/compare-data.js (DAG rank 10)
import { state } from "../core/dashboard-state.js";
import { estimateSkillRankPure } from "../core/rank-engine.js";
import { extractProfileRatings, getNum, getStr } from "../core/dashboard-utils.js";
import { parsePlayerStats } from "../match/match-player-stats.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const getBlendedExternalData = (...args) => callHook("getBlendedExternalData", ...args);
const getPlayerMatchAggregates = (...args) => callHook("getPlayerMatchAggregates", ...args);
const resolveFriendDisplayName = (...args) => callHook("resolveFriendDisplayName", ...args);

export function getCompareCandidatePool() {
  const seen = new Set();
  const list = [];
  const push = (sid, nm) => {
    if (!sid || seen.has(sid)) return;
    seen.add(sid);
    list.push({ sid, name: resolveFriendDisplayName(sid, nm || sid.slice(-6)) });
  };
  if (state.steam64) push(state.steam64, state.userName || "Me");
  if (state.overallTargetSid) push(state.overallTargetSid, "");
  if (state.viewingFriendSteam64) push(state.viewingFriendSteam64, state.viewingFriendName);
  (state.lastMatchRoster || []).forEach(p => push(p.sid, p.name));
  (state.savedFriends || []).forEach(f => push(f.sid, f.name));
  Object.keys(state.profiles || {}).slice(0, 30).forEach(sid => {
    const pr = state.profiles[sid];
    if (pr && !pr._private) push(sid, pr.name);
  });
  return list;
}

export function extractCompareVector(sid) {
  const prof = (sid && state.profiles[sid]) || null;
  const name = resolveFriendDisplayName(sid, prof ? getStr(prof, ["name","username"], "") : "");
  const pr = extractProfileRatings(prof || {});
  const ratObj = (prof && (prof.ratings || prof.rating)) || {};
  const st = (prof && prof.stats) || {};
  const agg = getPlayerMatchAggregates(sid);
  let mPs = null;
  const curM = state.matches[state.currentMatchIndex];
  if (curM) {
    const raw = (curM.stats || curM.player_stats || curM.playerStats || []).find(s => getStr(s, ["steam64_id","steam64Id","steam_id"], "") === sid);
    if (raw) mPs = parsePlayerStats(raw, true);
  }
  const blend = getBlendedExternalData(prof, sid);
  const curPrem = blend.blendedPremier;
  const estObj = estimateSkillRankPure(mPs, prof || { _private: true }, { blend });
  const elo = curPrem || (estObj ? estObj.estPremier : 0);
  const rating = blend.leetifyRating !== null ? blend.leetifyRating : (mPs ? mPs.rating : null);
  const aim = pr.aim > 0 ? pr.aim : (mPs ? mPs.matchAim : 0);
  const util = pr.util > 0 ? pr.util : (mPs ? mPs.matchUtil : 0);
  const pos = pr.pos > 0 ? pr.pos : 50;
  const wr = blend.winRate;
  const kd = blend.kd !== null ? blend.kd : (agg ? agg.kd : (mPs ? mPs.kd : null));
  const adr = blend.adr !== null ? blend.adr : (agg ? agg.adr : (mPs ? mPs.adr : null));
  const csRaw = getNum(st, ["counter_strafing_good_shots_ratio"], getNum(prof || {}, ["counterStrafingShotsGoodRatio"], null));
  const cs = csRaw !== null ? (csRaw <= 1 ? Math.round(csRaw * 100) : Math.round(csRaw)) : (mPs ? mPs.csGood : null);
  const pre = getNum(st, ["preaim"], getNum(prof || {}, ["preaim"], mPs && mPs.preaim > 0 ? mPs.preaim : null));
  const ttdRaw = getNum(st, ["reaction_time_ms"], getNum(prof || {}, ["reactionTime"], null));
  const ttd = ttdRaw !== null ? Math.round(ttdRaw <= 5 ? ttdRaw * 1000 : ttdRaw) : (mPs && mPs.reactMs > 0 ? mPs.reactMs : null);
  return { sid, name, elo, rating, aim, util, pos, wr, kd, adr, cs, pre, ttd };
}
