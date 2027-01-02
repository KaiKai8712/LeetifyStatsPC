// Module: core/rank-engine.js (DAG rank 0 — zero imports, zero DOM references)
// Single source of truth for rank normalization, conversions, telemetry scoring,
// lobby average, unified skill estimator, and smurf risk evaluation (Phase 1).

export const PERSONAL_AU_WEIGHT_DEFAULT = 1.65;

export const FACEIT_TO_PREMIER_RANGES = {
  1: { min: 1000, mid: 3250, max: 5499 },
  2: { min: 5500, mid: 6500, max: 7499 },
  3: { min: 7500, mid: 8500, max: 9499 },
  4: { min: 9500, mid: 10500, max: 11499 },
  5: { min: 11500, mid: 12500, max: 13499 },
  6: { min: 13500, mid: 14500, max: 15499 },
  7: { min: 15500, mid: 16750, max: 17999 },
  8: { min: 18000, mid: 19250, max: 20499 },
  9: { min: 20500, mid: 22000, max: 23499 },
  10: { min: 23500, mid: 27000, max: 35000 }
};

function _getNum(obj, keys, def) {
  if (!obj || typeof obj !== "object") return def;
  for (let i = 0; i < keys.length; i++) {
    const v = obj[keys[i]];
    if (v !== undefined && v !== null && v !== "" && typeof v !== "boolean" && !isNaN(Number(v))) {
      return Number(v);
    }
  }
  return def;
}

function _getStr(obj, keys, def) {
  if (!obj || typeof obj !== "object") return def;
  for (let i = 0; i < keys.length; i++) {
    const v = obj[keys[i]];
    if (v !== undefined && v !== null && String(v).trim() !== "") return String(v);
  }
  return def;
}

function _pctNorm(v) {
  if (v === null || v === undefined || v === "" || typeof v === "boolean" || isNaN(Number(v))) return null;
  const n = Number(v);
  return (n > 0 && n <= 1) ? n * 100 : n;
}

function _normRating(r) {
  if (r === null || r === undefined || isNaN(Number(r))) return 0;
  const n = Number(r);
  return Math.abs(n) <= 0.5 ? n * 100 : n;
}

function _pickRatingVal(srcs, keys) {
  for (let i = 0; i < srcs.length; i++) {
    const src = srcs[i];
    if (!src || typeof src !== "object") continue;
    for (let j = 0; j < keys.length; j++) {
      const raw = src[keys[j]];
      if (raw !== undefined && raw !== null && raw !== "" && typeof raw !== "boolean") {
        const n = Number(raw);
        if (!isNaN(n) && n > 0) return n < 1.0 ? Math.round(n * 100) : Math.round(n);
      }
    }
  }
  return 0;
}

export function eloToFaceitLevel(elo) {
  const e = Number(elo) || 0;
  if (e <= 0) return 0;
  if (e < 501) return 1;
  if (e < 751) return 2;
  if (e < 901) return 3;
  if (e < 1051) return 4;
  if (e < 1201) return 5;
  if (e < 1351) return 6;
  if (e < 1531) return 7;
  if (e < 1751) return 8;
  if (e < 2001) return 9;
  return 10;
}

export function faceitLevelToPremierRange(lv) {
  const l = Math.max(1, Math.min(10, Math.round(Number(lv) || 0)));
  if (!lv || Number(lv) <= 0) return null;
  return { ...FACEIT_TO_PREMIER_RANGES[l] };
}

export function premToComp(e) {
  const v = Number(e) || 0;
  if (v >= 25000) return Math.min(99, 86 + (v - 25000) / 500);
  if (v >= 20000) return 76 + ((v - 20000) * 10) / 5000;
  if (v >= 10000) return 52 + ((v - 10000) * 12) / 5000;
  if (v >= 5000) return 38 + ((v - 5000) * 14) / 5000;
  return Math.max(8, (v * 38) / 5000);
}

export function compToPremExact(comp) {
  const c = Number(comp) || 0;
  if (c >= 86) return 25000 + (c - 86) * 500;
  if (c >= 76) return 20000 + ((c - 76) * 5000) / 10;
  if (c >= 52) return 10000 + ((c - 52) * 5000) / 12;
  if (c >= 38) return 5000 + ((c - 38) * 5000) / 14;
  return (c * 5000) / 38;
}

export function compToPrem(comp) {
  const e = compToPremExact(comp);
  return Math.min(35000, Math.max(1000, Math.round(e / 500) * 500));
}

export function premToFaceit(prem) {
  const p = Number(prem) || 0;
  if (p >= 23500) return 10;
  if (p >= 20500) return 9;
  if (p >= 18000) return 8;
  if (p >= 15500) return 7;
  if (p >= 13500) return 6;
  if (p >= 11500) return 5;
  if (p >= 9500) return 4;
  if (p >= 7500) return 3;
  if (p >= 5500) return 2;
  return 1;
}

export function fcToComp(lv) {
  const l = Math.max(1, Math.min(10, Math.round(Number(lv) || 1)));
  return premToComp(FACEIT_TO_PREMIER_RANGES[l].mid);
}

export function parseReliableTimestamp(ts) {
  if (ts === null || ts === undefined || ts === "" || typeof ts === "boolean") return null;
  let ms = NaN;
  if (typeof ts === "number") {
    ms = ts < 1e11 ? ts * 1000 : ts;
  } else {
    const s = String(ts).trim();
    if (/^\d{10,13}$/.test(s)) {
      const n = Number(s);
      ms = s.length === 10 ? n * 1000 : n;
    } else {
      ms = Date.parse(s);
    }
  }
  if (!Number.isFinite(ms)) return null;
  const yr = new Date(ms).getUTCFullYear();
  if (yr < 2023) return null;
  return ms;
}

function _isValidPremier(v) {
  const n = Number(v);
  return Number.isFinite(n) && n >= 1000 && n <= 45000;
}

function _isExplicitZeroPremier(v) {
  if (v === null || v === undefined || v === "" || typeof v === "boolean") return false;
  const n = Number(v);
  return Number.isFinite(n) && n === 0;
}

export function normalizeRanks(prof) {
  const out = {
    premier: 0,
    premierSource: "none",
    premierStatus: "missing",
    premierConfidence: "none",
    officialPremier: 0,
    peakPremier: 0,
    faceit: 0,
    peakFaceit: 0,
    faceitElo: 0,
    corroborated: false,
    conflicts: []
  };
  if (!prof || typeof prof !== "object") return out;

  const candidates = []; // { priority, value, source, status, ts }
  let explicitZeroStructured = false;
  let primaryRankPremier = 0;

  const addCand = (priority, rawVal, source, status, rawTs) => {
    if (_isValidPremier(rawVal)) {
      candidates.push({
        priority,
        value: Math.round(Number(rawVal)),
        source,
        status,
        ts: parseReliableTimestamp(rawTs)
      });
    }
  };

  // Helper to update FACEIT / peak from structured objects
  const updatePeakPrem = v => {
    if (_isValidPremier(v) && Math.round(Number(v)) > out.peakPremier) out.peakPremier = Math.round(Number(v));
  };
  const faceitCandidates = []; // { priority, level, elo, ts }
  const updateFaceit = (priority, lv, elo, rawTs) => {
    const e = Number(elo) > 0 ? Math.round(Number(elo)) : 0;
    let l = Number(lv) > 0 ? Math.round(Number(lv)) : 0;
    if (l < 1 || l > 10) l = e > 0 ? eloToFaceitLevel(e) : 0;
    if (l >= 1 && l <= 10) {
      faceitCandidates.push({
        priority,
        level: l,
        elo: e,
        ts: parseReliableTimestamp(rawTs)
      });
    }
  };
  const updatePeakFaceit = lv => {
    const l = Number(lv) || 0;
    if (l >= 1 && l <= 10 && l > out.peakFaceit) out.peakFaceit = Math.round(l);
  };

  // Check highest_ranks / peak_ranks
  const hr = prof.highest_ranks || prof.highestRanks || prof.peak_ranks || {};
  if (hr && typeof hr === "object") {
    updatePeakPrem(_getNum(hr, ["premier"], 0));
    updatePeakFaceit(_getNum(hr, ["faceit"], 0));
  }

  // P1 & P3: ranks[] array (official internal / v3 array format)
  if (Array.isArray(prof.ranks)) {
    for (let i = 0; i < prof.ranks.length; i++) {
      const r = prof.ranks[i];
      if (!r || typeof r !== "object") continue;
      const ds = _getStr(r, ["dataSource", "data_source"], "").toLowerCase();
      const ty = _getStr(r, ["type"], "").toLowerCase();
      const mp = _getStr(r, ["mapName", "map_name"], "").toLowerCase();
      const latestRaw = r.latest !== undefined ? r.latest : (r.skillLevel !== undefined ? r.skillLevel : r.rank);
      const maxRaw = r.max !== undefined ? r.max : (r.highest !== undefined ? r.highest : null);
      const tsRaw = r.updatedAt || r.updated_at || r.latestGameFinishedAt || r.finishedAt || null;

      if (ds === "faceit") {
        const fl = Number(latestRaw) || 0;
        const elo = _getNum(r, ["elo", "faceitElo", "faceit_elo"], 0);
        if (fl >= 1 && fl <= 10) updateFaceit(1, fl, elo, tsRaw);
        else if (elo > 0) updateFaceit(1, eloToFaceitLevel(elo), elo, tsRaw);
        updatePeakFaceit(Number(maxRaw) || 0);
        continue;
      }

      if (ds === "matchmaking") {
        if (ty === "premier") {
          if (_isExplicitZeroPremier(latestRaw)) explicitZeroStructured = true;
          addCand(1, latestRaw, "ranks_array_premier", "official", tsRaw);
          updatePeakPrem(maxRaw);
        } else if (!ty && !mp) {
          if (_isExplicitZeroPremier(latestRaw)) explicitZeroStructured = true;
          addCand(3, latestRaw, "ranks_array_untyped_mm", "official_inferred", tsRaw);
          updatePeakPrem(maxRaw);
        }
      }
    }
  } else if (prof.ranks && typeof prof.ranks === "object") {
    const rk = prof.ranks;
    const rawPrem = rk.premier;
    const premSrc = _getStr(rk, ["premier_source", "premierSource"], "");
    const rawFc = _getNum(rk, ["faceit"], 0);
    const fcElo = _getNum(rk, ["faceit_elo", "faceitElo"], 0);
    // Guard against unconfirmed cached Lv10 when faceit_elo is 0
    let safeFc = rawFc;
    if (safeFc === 10 && fcElo <= 0) {
      const recArr = Array.isArray(prof.recent_matches) ? prof.recent_matches : [];
      const ok10 = recArr.some(rm =>
        String((rm && (rm.data_source || rm.dataSource)) || "").toLowerCase().indexOf("faceit") >= 0 &&
        Number((rm && (rm.skill_level || rm.skillLevel)) || 0) === 10
      );
      if (!ok10) safeFc = 0;
    }
    updateFaceit(2, safeFc, fcElo, rk.updatedAt || rk.updated_at || null);
    updatePeakPrem(_getNum(rk, ["premier_highest", "peak_premier"], 0));
    updatePeakFaceit(_getNum(rk, ["faceit_highest", "peak_faceit"], 0));

    if (_isValidPremier(rawPrem)) {
      if (prof._scraped || premSrc === "scraped_unverified") {
        // P5: legacy _scraped Premier
        addCand(5, rawPrem, "scraped_unverified", "scraped_unverified", null);
      } else if (premSrc === "dom_rank_overlay") {
        // P4: DOM-scoped rank overlay
        addCand(4, rawPrem, "dom_rank_overlay", "dom_verified", null);
      } else {
        // Structured dict premier (from /v3/profile or explicit non-scraped source)
        addCand(1, rawPrem, "ranks_dict_premier", "official", rk.updatedAt || rk.updated_at || null);
      }
    } else if (_isExplicitZeroPremier(rawPrem) && !prof._scraped) {
      explicitZeroStructured = true;
    }
  }

  // P2: Top-level structured primaryRank (only when type === 'premier')
  if (prof.primaryRank && typeof prof.primaryRank === "object") {
    const prObj = prof.primaryRank;
    const prType = _getStr(prObj, ["type"], "").toLowerCase();
    const prVal = prObj.skillLevel !== undefined ? prObj.skillLevel : (prObj.rank !== undefined ? prObj.rank : prObj.latest);
    const prDs = _getStr(prObj, ["dataSource", "data_source"], "").toLowerCase();
    const prTs = prObj.updatedAt || prObj.updated_at || prObj.latestGameFinishedAt || null;

    if (prType === "premier") {
      if (_isValidPremier(prVal)) {
        primaryRankPremier = Math.round(Number(prVal));
        addCand(2, prVal, "primary_rank_premier", "official", prTs);
      } else if (_isExplicitZeroPremier(prVal)) {
        explicitZeroStructured = true;
      }
    } else if (prDs === "faceit" || prType === "faceit") {
      const fl = Number(prVal) || 0;
      const elo = _getNum(prObj, ["elo", "faceitElo", "faceit_elo"], 0);
      if (fl >= 1 && fl <= 10) updateFaceit(2, fl, elo, prTs);
      else if (elo > 0) updateFaceit(2, eloToFaceitLevel(elo), elo, prTs);
    }
    // Map / FACEIT primaryRank neither corroborates nor negates Premier.
  }

  // Check if explicit structured 0 blocks P5 scraped backfill
  const filtered = explicitZeroStructured
    ? candidates.filter(c => c.priority < 5)
    : candidates;

  // Corroboration check: P5 _scraped === primaryRank(premier)
  const p5 = candidates.find(c => c.priority === 5);
  if (explicitZeroStructured && p5) {
    out.conflicts.push({
      aSource: "structured_unranked",
      aValue: 0,
      bSource: p5.source,
      bValue: p5.value,
      diff: p5.value
    });
  }
  if (p5 && primaryRankPremier > 0) {
    if (p5.value === primaryRankPremier) {
      out.corroborated = true;
    } else {
      out.conflicts.push({
        aSource: "primary_rank_premier",
        aValue: primaryRankPremier,
        bSource: p5.source,
        bValue: p5.value,
        diff: Math.abs(primaryRankPremier - p5.value)
      });
    }
  }

  // Record conflicts between distinct candidate values
  for (let i = 0; i < filtered.length; i++) {
    for (let j = i + 1; j < filtered.length; j++) {
      const a = filtered[i], b = filtered[j];
      if (a.value !== b.value) {
        const exists = out.conflicts.some(c =>
          (c.aSource === a.source && c.bSource === b.source) ||
          (c.aSource === b.source && c.bSource === a.source)
        );
        if (!exists) {
          out.conflicts.push({
            aSource: a.source,
            aValue: a.value,
            bSource: b.source,
            bValue: b.value,
            diff: Math.abs(a.value - b.value)
          });
        }
      }
    }
  }

  // Selection rule: if ALL filtered candidates have reliable timestamps (year >= 2023),
  // pick the newest; otherwise fall back to strict priority 1 -> 5.
  let chosen = null;
  if (filtered.length > 0) {
    const allHaveTs = filtered.every(c => c.ts !== null);
    if (allHaveTs) {
      filtered.sort((a, b) => (b.ts - a.ts) || (a.priority - b.priority));
    } else {
      filtered.sort((a, b) => a.priority - b.priority);
    }
    chosen = filtered[0];
  }

  if (chosen) {
    out.premier = chosen.value;
    out.premierSource = chosen.source;
    out.premierStatus = chosen.status;
    out.premierConfidence = chosen.priority <= 2 ? "high" : (chosen.priority <= 4 ? "medium" : (out.corroborated ? "medium" : "low"));
    if (chosen.priority <= 4) out.officialPremier = chosen.value;
  } else if (explicitZeroStructured) {
    out.premier = 0;
    out.premierSource = "structured_unranked";
    out.premierStatus = "unranked";
    out.premierConfidence = "high";
  }

  if (faceitCandidates.length > 0) {
    const datedFc = faceitCandidates.filter(c => c.ts !== null);
    let chosenFc = null;
    if (datedFc.length > 0) {
      datedFc.sort((a, b) => (b.ts - a.ts) || (a.priority - b.priority) || (b.elo - a.elo) || (b.level - a.level));
      chosenFc = datedFc[0];
    } else {
      faceitCandidates.sort((a, b) => (a.priority - b.priority) || (b.elo - a.elo) || (b.level - a.level));
      chosenFc = faceitCandidates[0];
    }
    out.faceit = chosenFc.level;
    out.faceitElo = chosenFc.elo;
  }

  if (out.officialPremier > out.peakPremier) out.peakPremier = out.officialPremier;
  if (out.faceit === 0 && out.faceitElo > 0) out.faceit = eloToFaceitLevel(out.faceitElo);
  if (out.faceit > out.peakFaceit) out.peakFaceit = out.faceit;

  return out;
}

export function extractProfileRatingsPure(prof) {
  if (!prof || typeof prof !== "object") {
    return { aim: 0, util: 0, pos: 0, clutch: 0, opening: 0, hasAUP: false, scraping: false };
  }
  const srcs = [
    prof.scrapedRatings,
    prof.recentGameRatings,
    prof.recent_game_ratings,
    prof.rating,
    prof.ratings,
    prof.meta && prof.meta.recentGameRatings,
    prof.stats,
    prof
  ];
  const aim = _pickRatingVal(srcs, ["aim", "aim_rating", "aimRating"]);
  const util = _pickRatingVal(srcs, ["utility", "utility_rating", "utilityRating"]);
  const pos = _pickRatingVal(srcs, ["positioning", "positioning_rating", "positioningRating"]);
  const clutch = _pickRatingVal(srcs, ["clutch", "clutch_rating", "clutchRating"]);
  const opening = _pickRatingVal(srcs, ["opening", "opening_rating", "openingRating"]);
  const hasAUP = aim > 0 || util > 0 || pos > 0;
  return { aim, util, pos, clutch, opening, hasAUP, scraping: Boolean(prof._scraping) && !hasAUP };
}

export function getPeakRanksPure(prof) {
  if (!prof || (prof._private && !(prof.extSources && Object.keys(prof.extSources).length))) {
    return { premier: 0, faceit: 0, label: "" };
  }
  const nr = normalizeRanks(prof);
  let pPrem = Math.max(nr.peakPremier || 0, nr.officialPremier || 0);
  let pFc = Math.max(nr.peakFaceit || 0, nr.faceit || 0);

  if (prof.extSources && typeof prof.extSources === "object") {
    Object.values(prof.extSources).forEach(d => {
      if (!d || typeof d !== "object" || Number(d.v || 0) < 2) return;
      const ep = Math.max(Number(d.peakPremier) || 0, Number(d.premier) || 0);
      const ef = Math.max(Number(d.peakFaceit) || 0, Number(d.faceitLevel) || eloToFaceitLevel(d.faceitElo));
      if (ep >= 1000 && ep > pPrem) pPrem = ep;
      if (ef >= 1 && ef <= 10 && ef > pFc) pFc = ef;
    });
  }
  if (Array.isArray(prof.recent_matches)) {
    prof.recent_matches.forEach(rm => {
      const ds = _getStr(rm, ["data_source", "dataSource"], "").toLowerCase();
      const sl = _getNum(rm, ["skill_level", "skillLevel"], 0);
      if (ds.includes("premier") && sl >= 1000 && sl > pPrem) pPrem = sl;
      if (ds.includes("faceit") && sl >= 1 && sl <= 10 && sl > pFc) pFc = sl;
    });
  }
  const parts = [];
  if (pPrem > 0) parts.push(pPrem.toLocaleString());
  if (pFc > 0) parts.push("Lv" + pFc);
  return { premier: pPrem, faceit: pFc, label: parts.join(" / ") };
}

export function blendExternalDataPure(prof, agg) {
  const p = prof || {};
  const ext = (p.extSources && typeof p.extSources === "object") ? p.extSources : {};
  const nr = normalizeRanks(p);
  const ratObj = p.ratings || p.rating || {};
  const st = p.stats || {};

  // Use officialPremier for rank blending (exclude unverified scraped unless no official & explicitly present)
  const lPrem = nr.officialPremier || (nr.corroborated ? nr.premier : 0) || (nr.premierStatus === "scraped_unverified" ? 0 : nr.premier);
  const lPeakPrem = Math.max(lPrem, nr.peakPremier || 0);
  const lFc = nr.faceit;
  const lFcElo = nr.faceitElo;
  const lPeakFc = Math.max(lFc, nr.peakFaceit || 0);

  const lKd = _getNum(p, ["kdRatio", "kd_ratio"], _getNum(st, ["kd", "kd_ratio"], agg ? agg.kd : null));
  let lWr = _pctNorm(_getNum(p, ["winRate", "winrate"], null));
  if (lWr === null && Array.isArray(p.recent_matches) && p.recent_matches.length > 0) {
    let rw = 0, rl = 0;
    p.recent_matches.slice(0, 30).forEach(rm => {
      const oc = _getStr(rm, ["outcome", "result"], "").toLowerCase();
      if (oc === "win" || oc === "w") rw++;
      else if (oc === "loss" || oc === "lose" || oc === "l") rl++;
    });
    if (rw + rl > 0) lWr = Math.round((rw / (rw + rl)) * 100);
  }
  const lHs = _pctNorm(_getNum(p, ["headshotKillPercentage"], _getNum(st, ["accuracy_head_kills", "hs_kill_pct"], agg ? agg.hsPct : null)));
  const lAdr = _getNum(st, ["adr", "dpr"], agg ? agg.adr : null);
  const lRatRaw = _getNum((!Array.isArray(p.ranks) && p.ranks) ? p.ranks : {}, ["leetify"], _getNum(ratObj, ["leetify"], _getNum(p, ["leetifyRating"], null)));
  const lRat = lRatRaw !== null ? _normRating(lRatRaw) : null;
  const lMatches = _getNum(p, ["total_matches", "totalMatches"], 0);
  const hasLeetify = !p._private && (lPrem > 0 || lFc > 0 || lKd !== null || lWr !== null || lRat !== null || lMatches > 0 || Boolean(p.recent_game_ratings || p.scrapedRatings));

  const mkExt = (key, label) => {
    const d = ext[key];
    if (!d || typeof d !== "object" || Number(d.v || 0) < 2) {
      return { key, label, synced: false, via: "", freshnessWeight: 0, premier: 0, peakPremier: 0, faceit: 0, peakFaceit: 0, faceitElo: 0, kd: null, winRate: null, hsPct: null, adr: null, rating: null, hltvRating: null, matches: 0, banned: false };
    }
    const fe = Number(d.faceitElo) || 0;
    const fl = Number(d.faceitLevel) || eloToFaceitLevel(fe);
    const fetchedMs = parseReliableTimestamp(d.fetchedAt || d.fetched_at || null);
    let freshnessWeight = 0.60;
    if (fetchedMs !== null) {
      const ageDays = Math.max(0, (Date.now() - fetchedMs) / 86400000);
      freshnessWeight = Math.max(0.35, Math.pow(0.5, ageDays / 30));
    }
    return {
      key, label, synced: true, via: d.via || "", freshnessWeight: Number(freshnessWeight.toFixed(3)),
      premier: Number(d.premier) || 0,
      peakPremier: Math.max(Number(d.peakPremier) || 0, Number(d.premier) || 0),
      faceit: fl >= 1 && fl <= 10 ? fl : 0,
      peakFaceit: Math.max(Number(d.peakFaceit) || 0, fl >= 1 && fl <= 10 ? fl : 0),
      faceitElo: fe,
      kd: d.kd !== undefined && d.kd !== null && !isNaN(Number(d.kd)) ? Number(d.kd) : null,
      winRate: d.winRate !== undefined && d.winRate !== null && !isNaN(Number(d.winRate)) ? _pctNorm(Number(d.winRate)) : null,
      hsPct: d.hsPct !== undefined && d.hsPct !== null && !isNaN(Number(d.hsPct)) ? _pctNorm(Number(d.hsPct)) : null,
      adr: d.adr !== undefined && d.adr !== null && !isNaN(Number(d.adr)) ? Number(d.adr) : null,
      rating: d.leetifyRating !== undefined && d.leetifyRating !== null && !isNaN(Number(d.leetifyRating)) ? Number(d.leetifyRating) : null,
      hltvRating: d.hltvRating !== undefined && d.hltvRating !== null && !isNaN(Number(d.hltvRating)) ? Number(d.hltvRating) : null,
      matches: Number(d.matches) || 0,
      banned: Boolean(d.banned)
    };
  };

  const sLeet = {
    key: "leetify", label: "Leetify", synced: hasLeetify, via: "", freshnessWeight: 1.0,
    premier: lPrem, peakPremier: lPeakPrem, faceit: lFc, peakFaceit: lPeakFc, faceitElo: lFcElo,
    kd: lKd, winRate: lWr, hsPct: lHs, adr: lAdr, rating: lRat, hltvRating: null, matches: lMatches, banned: false
  };
  const sCsstat = mkExt("csstat", "csst.at");
  const rawExt = [sCsstat, mkExt("cstracker", "CSTracker"), mkExt("scope", "SCOPE.GG")];
  // Phase 2: deduplicate sub-sources proxied via csst.at when csst.at itself is already synced.
  const extSynced = rawExt.filter(s => s.synced && !(sCsstat.synced && s.key !== "csstat" && String(s.via || "").toLowerCase() === "csstat"));
  const sources = [sLeet, ...rawExt];
  const activeWeightSources = [sLeet, ...extSynced];
  const wRank = { leetify: 1.0, csstat: 0.85, cstracker: 0.80, scope: 0.80 };
  const wStat = { leetify: 1.2, csstat: 0.75, cstracker: 0.70, scope: 0.70 };
  const wAvg = (field, weights, posOnly) => {
    let ws = 0, vs = 0;
    activeWeightSources.forEach(s => {
      if (!s.synced) return;
      const v = s[field];
      if (v === null || v === undefined || isNaN(v)) return;
      if (posOnly && v <= 0) return;
      const mult = (s.key === "leetify") ? 1.0 : (s.freshnessWeight || 0.6);
      const w = (weights[s.key] || 0.7) * mult;
      ws += w;
      vs += Number(v) * w;
    });
    return ws > 0 ? (vs / ws) : null;
  };

  // Decision B: officialPremier is NEVER diluted by extSources or scraped_unverified.
  const officialPremier = nr.officialPremier || 0;
  let blendedPremier = 0;
  let blendedPremierSource = "none";
  if (officialPremier >= 1000) {
    blendedPremier = officialPremier;
    blendedPremierSource = nr.premierSource;
  } else {
    let eWs = 0, eVs = 0;
    const extPremNames = [];
    extSynced.forEach(s => {
      if (s.premier >= 1000) {
        const w = (wRank[s.key] || 0.7) * (s.freshnessWeight || 0.6);
        eWs += w;
        eVs += Number(s.premier) * w;
        extPremNames.push(s.label);
      }
    });
    if (eWs > 0) {
      blendedPremier = Math.round((eVs / eWs) / 100) * 100;
      blendedPremierSource = "ext_blended:" + extPremNames.join("+");
    } else if (nr.premier >= 1000) {
      blendedPremier = nr.premier;
      blendedPremierSource = nr.premierSource;
    }
  }
  const bEloRaw = wAvg("faceitElo", wRank, true);
  const blendedFaceitElo = bEloRaw ? Math.round(bEloRaw) : 0;
  const bFcRaw = wAvg("faceit", wRank, true);
  const blendedFaceit = bFcRaw ? Math.max(1, Math.min(10, Math.round(bFcRaw))) : eloToFaceitLevel(blendedFaceitElo);

  const peakPremier = sources.reduce((m, s) => Math.max(m, s.peakPremier || 0, s.premier || 0), 0);
  const peakFaceit = sources.reduce((m, s) => Math.max(m, s.peakFaceit || 0, s.faceit || 0), 0);
  const matches = sources.reduce((m, s) => Math.max(m, s.matches || 0), 0);
  const bKd = wAvg("kd", wStat, true);
  const bWr = wAvg("winRate", wStat, true);
  const bHs = wAvg("hsPct", wStat, true);
  const bAdr = wAvg("adr", wStat, true);
  const bRat = wAvg("rating", wStat, false);
  const bHltv = wAvg("hltvRating", wStat, true);

  return {
    sources,
    hasLeetify,
    extCount: extSynced.length,
    extNames: extSynced.map(s => s.label),
    totalSources: (hasLeetify ? 1 : 0) + extSynced.length,
    isBlended: extSynced.length > 0,
    officialPremier,
    blendedPremier,
    blendedPremierSource,
    blendedFaceit,
    blendedFaceitElo,
    peakPremier,
    peakFaceit,
    matches,
    kd: bKd !== null ? Number(bKd.toFixed(2)) : null,
    winRate: bWr !== null ? Math.round(bWr) : null,
    hsPct: bHs !== null ? Math.round(bHs) : null,
    adr: bAdr !== null ? Math.round(bAdr) : null,
    leetifyRating: bRat !== null ? Number(bRat.toFixed(2)) : null,
    hltvRating: bHltv !== null ? Number(bHltv.toFixed(2)) : null,
    normalizedRanks: nr
  };
}

export function scoreMatchAim(raw, opts) {
  const s = raw || {};
  const minCov = (opts && typeof opts.minCoverage === "number") ? opts.minCoverage : 0.50;
  const hsPct = s.hsPct !== undefined ? Number(s.hsPct) : 0;
  const adr = s.adr !== undefined ? Number(s.adr) : 0;
  const kd = s.kd !== undefined ? Number(s.kd) : 0;
  const rating = s.rating !== undefined ? Number(s.rating) : 0;
  const fallbackScore = Math.max(15, Math.min(98, Math.round(46 + (hsPct - 42) * 0.42 + (adr - 75) * 0.34 + (kd - 1) * 11 + rating * 2.1)));

  const accSpot = _getNum(s, ["accuracy_enemy_spotted", "accuracyEnemySpotted"], null);
  const accHead = _getNum(s, ["accuracy_head", "accuracyHead"], null);
  const sprayAcc = _getNum(s, ["spray_accuracy", "sprayAccuracy"], null);
  const csGood = _getNum(s, ["counter_strafing_shots_good_ratio", "counter_strafing_good_shots_ratio", "counterStrafingShotsGoodRatio"], null);
  const preaim = _getNum(s, ["preaim"], null);
  const reactRaw = _getNum(s, ["reaction_time", "reaction_time_ms", "reactionTime"], null);
  const reactNorm = (reactRaw !== null && reactRaw > 0) ? (reactRaw > 2 ? reactRaw / 1000 : reactRaw) : null;

  const comps = [
    { w: 20, x: (accSpot !== null && accSpot >= 0) ? Math.min(1, accSpot / 0.40) : null },
    { w: 14, x: (accHead !== null && accHead >= 0) ? Math.min(1, accHead / 0.32) : null },
    { w: 10, x: (sprayAcc !== null && sprayAcc >= 0) ? Math.min(1, sprayAcc / 0.38) : null },
    { w: 8,  x: (csGood !== null && csGood >= 0) ? Math.min(1, csGood / 0.88) : null },
    { w: 12, x: (preaim !== null && preaim > 0) ? Math.max(0, Math.min(1, (18 - preaim) / 12)) : null },
    { w: 10, x: (reactNorm !== null && reactNorm > 0) ? Math.max(0, Math.min(1, (0.78 - reactNorm) / 0.40)) : null }
  ];

  const totalW = comps.reduce((a, c) => a + c.w, 0); // 74
  let availW = 0, weightedSum = 0, availableCount = 0;
  comps.forEach(c => {
    if (c.x !== null && Number.isFinite(c.x)) {
      availW += c.w;
      weightedSum += c.w * c.x;
      availableCount++;
    }
  });
  const coverage = totalW > 0 ? availW / totalW : 0;

  if (availW <= 0 || coverage < minCov) {
    return {
      score: fallbackScore,
      rawScore: null,
      method: "fallback_boxscore",
      coverage: Number(coverage.toFixed(3)),
      availableCount,
      totalCount: comps.length
    };
  }

  const scaled = 26 + weightedSum * (totalW / availW);
  const score = Math.max(15, Math.min(99, Math.round(scaled)));
  return {
    score,
    rawScore: Number(scaled.toFixed(2)),
    method: coverage >= 0.999 ? "telemetry_full" : "telemetry_partial",
    coverage: Number(coverage.toFixed(3)),
    availableCount,
    totalCount: comps.length
  };
}

export function scoreMatchUtil(raw, opts) {
  const s = raw || {};
  const minCov = (opts && typeof opts.minCoverage === "number") ? opts.minCoverage : 0.50;
  const assists = _getNum(s, ["total_assists", "assists"], 0);
  const rating = s.rating !== undefined ? Number(s.rating) : 0;
  const fallbackScore = Math.max(18, Math.min(98, Math.round(44 + assists * 3.1 + rating * 1.4)));

  const fThrown = _getNum(s, ["flashbang_thrown", "flashbangThrown"], null);
  const fHitFoe = _getNum(s, ["flashbang_hit_foe", "flashbangHitFoe"], null);
  const fDur = _getNum(s, ["flashbang_hit_foe_avg_duration", "flashbangHitFoeAvgDuration"], null);
  const fLead = _getNum(s, ["flashbang_leading_to_kill", "flashbangLeadingToKill"], null);
  const fAssist = _getNum(s, ["flash_assist", "flash_assists", "flashAssists"], null);
  const heDmg = _getNum(s, ["he_foes_damage_avg", "heFoesDamageAvg"], null);
  const uDeath = _getNum(s, ["utility_on_death_avg", "utilityOnDeathAvg"], null);
  const mThrown = _getNum(s, ["molotov_thrown", "molotovThrown"], null);
  const sThrown = _getNum(s, ["smoke_thrown", "smokeThrown"], null);
  const heThrown = _getNum(s, ["he_thrown", "heThrown"], null);

  // Genuine cumulative counts: preserve 0 when present!
  const hasAnyThrownField = (fThrown !== null || mThrown !== null || sThrown !== null || heThrown !== null);
  const totalThrown = (fThrown || 0) + (mThrown || 0) + (sThrown || 0) + (heThrown || 0);

  const hasFlashPer = (fThrown !== null && fHitFoe !== null);
  const fPerX = hasFlashPer ? (fThrown > 0 ? Math.min(1, (fHitFoe / fThrown) / 0.9) : 0) : null;
  const hasLeadOrAssist = (fLead !== null || fAssist !== null);
  const leadAssistX = hasLeadOrAssist ? Math.min(1, ((fLead || 0) + (fAssist || 0)) / 2.5) : null;
  const hasMoSm = (mThrown !== null || sThrown !== null);
  const moSmX = hasMoSm ? Math.min(1, ((mThrown || 0) + (sThrown || 0)) / 16.0) : null;

  const comps = [
    { w: 14, x: fPerX },
    { w: 10, x: (fDur !== null && fDur >= 0) ? Math.min(1, fDur / 3.0) : null },
    { w: 12, x: leadAssistX },
    { w: 14, x: (heDmg !== null && heDmg >= 0) ? Math.min(1, heDmg / 15.0) : null },
    { w: 12, x: moSmX },
    { w: 10, x: (uDeath !== null && uDeath >= 0) ? Math.max(0, Math.min(1, (520 - uDeath) / 420)) : null }
  ];

  const totalW = comps.reduce((a, c) => a + c.w, 0); // 72
  let availW = 0, weightedSum = 0, availableCount = 0;
  comps.forEach(c => {
    if (c.x !== null && Number.isFinite(c.x)) {
      availW += c.w;
      weightedSum += c.w * c.x;
      availableCount++;
    }
  });
  const coverage = totalW > 0 ? availW / totalW : 0;

  if (!hasAnyThrownField || (totalThrown === 0 && availW === 0) || availW <= 0 || coverage < minCov) {
    return {
      score: fallbackScore,
      rawScore: null,
      method: "fallback_boxscore",
      coverage: Number(coverage.toFixed(3)),
      availableCount,
      totalCount: comps.length
    };
  }

  const scaled = 28 + weightedSum * (totalW / availW);
  const score = Math.max(18, Math.min(99, Math.round(scaled)));
  return {
    score,
    rawScore: Number(scaled.toFixed(2)),
    method: coverage >= 0.999 ? "telemetry_full" : "telemetry_partial",
    coverage: Number(coverage.toFixed(3)),
    availableCount,
    totalCount: comps.length
  };
}

export function computeLobbyAvg(parsed, profiles, excludeSid) {
  const list = Array.isArray(parsed) ? parsed : [];
  const profMap = profiles && typeof profiles === "object" ? profiles : {};
  const excl = excludeSid ? String(excludeSid) : "";
  let sum = 0, count = 0, officialCount = 0, extCount = 0, scrapedCount = 0;
  list.forEach(p => {
    if (!p || !p.sid) return;
    if (excl && String(p.sid) === excl) return;
    const pr = profMap[p.sid];
    if (!pr) return;
    const bl = blendExternalDataPure(pr, null);
    const val = bl.blendedPremier || 0;
    if (val >= 1000) {
      sum += val;
      count++;
      if (bl.officialPremier >= 1000) officialCount++;
      else if (bl.blendedPremierSource.startsWith("ext_blended:")) extCount++;
      else scrapedCount++;
    }
  });
  const denom = excl ? Math.max(0, list.length - 1) : list.length;
  return {
    avg: count > 0 ? Math.round(sum / count) : 0,
    count,
    reliable: count >= 3,
    excludeSidApplied: Boolean(excl),
    officialCount,
    extCount,
    scrapedCount,
    totalPlayers: list.length,
    coverage: denom > 0 ? Number((count / denom).toFixed(3)) : 0
  };
}

export function estimateSkillRankPure(ps, prof, opts) {
  const o = opts || {};
  const weight = (typeof o.personalAuWeight === "number" && o.personalAuWeight > 0) ? o.personalAuWeight : PERSONAL_AU_WEIGHT_DEFAULT;
  const pr = extractProfileRatingsPure(prof);
  const peak = getPeakRanksPure(prof);
  const blend = o.blend || blendExternalDataPure(prof, o.agg || null);
  const curPrem = blend.blendedPremier || 0;
  const curFc = blend.blendedFaceit || 0;
  const r20 = o.r20 || null;

  let matchPerfComp = null;
  let matchEstPremier = 0;
  let matchFaceitNum = 0;
  let hasMatch = false;

  if (ps && typeof ps === "object") {
    hasMatch = true;
    const adr = Number(ps.adr) || 0;
    const kd = Number(ps.kd) || 0;
    const hsPct = Number(ps.hsPct) || 0;
    const rating = Number(ps.rating) || 0;
    const adrScore = Math.max(15, Math.min(98, 22 + adr * 0.62));
    const kdScore = Math.max(15, Math.min(98, 30 + kd * 28));
    const hsScore = Math.max(20, Math.min(95, 28 + hsPct * 0.95));
    const ratScore = Math.max(15, Math.min(98, 52 + rating * 3.0));
    const mAimScore = Math.max(15, Math.min(99, Number(ps.matchAim) || 50));
    const mUtilScore = Math.max(15, Math.min(99, Number(ps.matchUtil) || 50));
    matchPerfComp = mAimScore * 0.24 + mUtilScore * 0.14 + adrScore * 0.22 + kdScore * 0.16 + ratScore * 0.18 + hsScore * 0.06;
    matchEstPremier = compToPrem(matchPerfComp);
    matchFaceitNum = premToFaceit(matchEstPremier);
  }

  let skillComp = hasMatch ? matchPerfComp : 45;
  let calib = hasMatch ? "多維估算" : "預設基準";

  const calcAupComp = (aVal, uVal, pVal) => {
    const a = Number(aVal) || 0;
    const u = Number(uVal) || 0;
    const p = Number(pVal) || 0;
    if (p > 0) return a * 0.48 + u * 0.28 + p * 0.24;
    return a * 0.56 + u * 0.44;
  };

  if (r20) {
    const r20Comp = calcAupComp(r20.aim, r20.util, pr.pos);
    if (pr.hasAUP) {
      const aV = pr.aim || (hasMatch ? ps.matchAim : r20.aim);
      const uV = pr.util || (hasMatch ? ps.matchUtil : r20.util);
      const off = calcAupComp(aV, uV, pr.pos);
      if (hasMatch) {
        skillComp = (r20Comp * weight + off * 0.55 + matchPerfComp * 0.45) / (weight + 0.55 + 0.45);
      } else {
        skillComp = (r20Comp * weight + off * 0.55) / (weight + 0.55);
      }
    } else if (hasMatch) {
      skillComp = (r20Comp * weight + matchPerfComp * 0.45) / (weight + 0.45);
    } else {
      skillComp = r20Comp;
    }
    calib = "前20場AU權重" + weight;
  } else if (pr.hasAUP) {
    const aV = pr.aim || (hasMatch ? ps.matchAim : 50);
    const uV = pr.util || (hasMatch ? ps.matchUtil : 50);
    const off = calcAupComp(aV, uV, pr.pos);
    skillComp = hasMatch ? (off * 0.72 + matchPerfComp * 0.28) : off;
    calib = (prof && prof._fromWebProfile) ? "網頁校準" : "官方校準";
  } else if (blend.extCount > 0 && (blend.adr !== null || blend.kd !== null || blend.winRate !== null || blend.hltvRating !== null)) {
    const parts = [];
    if (blend.adr !== null) parts.push(Math.max(15, Math.min(98, 22 + blend.adr * 0.62)));
    if (blend.kd !== null) parts.push(Math.max(15, Math.min(98, 30 + blend.kd * 28)));
    if (blend.winRate !== null) parts.push(Math.max(18, Math.min(95, 16 + blend.winRate * 0.85)));
    if (blend.hltvRating !== null) parts.push(Math.max(15, Math.min(98, 20 + blend.hltvRating * 38)));
    const extPerfComp = parts.reduce((s, x) => s + x, 0) / parts.length;
    skillComp = hasMatch ? (extPerfComp * 0.48 + matchPerfComp * 0.52) : extPerfComp;
    calib = "多源數據校準";
  }

  const anchors = [];
  if (r20) {
    if (curPrem >= 1000) anchors.push({ c: premToComp(curPrem), w: 0.15 });
    if (peak.premier >= 1000 && peak.premier > curPrem) anchors.push({ c: premToComp(peak.premier), w: 0.08 });
    if (curFc >= 1 && curFc <= 10) anchors.push({ c: fcToComp(curFc), w: 0.15 });
    if (peak.faceit >= 1 && peak.faceit <= 10 && peak.faceit > curFc) anchors.push({ c: fcToComp(peak.faceit), w: 0.08 });
  } else {
    if (curPrem >= 1000) anchors.push({ c: premToComp(curPrem), w: 0.45 });
    if (peak.premier >= 1000 && peak.premier > curPrem) anchors.push({ c: premToComp(peak.premier), w: 0.25 });
    if (curFc >= 1 && curFc <= 10) anchors.push({ c: fcToComp(curFc), w: 0.45 });
    if (peak.faceit >= 1 && peak.faceit <= 10 && peak.faceit > curFc) anchors.push({ c: fcToComp(peak.faceit), w: 0.25 });
  }

  let comp = skillComp;
  if (anchors.length) {
    let ws = 0, vs = 0;
    anchors.forEach(a => { ws += a.w; vs += a.c * a.w; });
    const bw = Math.min(r20 ? 0.25 : 0.65, ws);
    comp = skillComp * (1 - bw) + (vs / ws) * bw;
    if (!r20) {
      calib = blend.extCount > 0 ? "多源牌位混合" : ((peak.premier > curPrem || peak.faceit > curFc) ? "歷史校準" : "段位驗證");
    }
  }

  const estPrem = compToPrem(comp);
  // Phase 2: pure unanchored skillEstimate (NEVER uses target player's current or peak rank).
  const skillEstimate = compToPrem(skillComp);
  const skillFaceit = premToFaceit(skillEstimate);
  const officialPremier = blend.officialPremier || 0;
  const officialFaceit = (blend.normalizedRanks && blend.normalizedRanks.faceit) || 0;
  const officialSource = (blend.normalizedRanks && blend.normalizedRanks.premierSource) || "none";
  const sampleSize = r20 ? (Number(r20.count) || 0) : (hasMatch ? 1 : 0);
  const signalPts = (hasMatch ? 0.25 : 0) + (pr.hasAUP ? 0.25 : 0) + (r20 && r20.count > 0 ? Math.min(0.25, (r20.count / 10) * 0.25) : 0) + (officialPremier >= 1000 || officialFaceit >= 1 ? 0.15 : 0) + (blend.extCount > 0 ? 0.10 : 0);
  const coverage = Number(Math.min(1, signalPts).toFixed(3));
  const confidence = coverage; // Data completeness indicator ONLY (not a calibrated probability).
  const status = (!hasMatch && !pr.hasAUP && !r20 && anchors.length === 0) ? "insufficient_data" : (coverage >= 0.50 ? "ok" : "partial");

  let fc = premToFaceit(estPrem);
  if (!r20 && curFc >= 1 && curFc <= 10 && Math.abs(curFc - fc) <= 1) fc = curFc;

  return {
    estPremier: estPrem,
    displayEstimate: estPrem,
    skillEstimate,
    skillFaceit,
    displayFaceit: fc,
    matchPerformance: matchEstPremier,
    officialPremier,
    officialFaceit,
    officialSource,
    coverage,
    confidence,
    sampleSize,
    status,
    faceitNum: fc,
    curPrem,
    curFc,
    matchEstPremier,
    matchFaceitNum,
    matchPerfComp: hasMatch ? matchPerfComp : 0,
    skillComp,
    aim: pr.aim,
    util: pr.util,
    pos: pr.pos,
    hasAUP: pr.hasAUP,
    scraping: pr.scraping,
    matchAim: hasMatch ? (Number(ps.matchAim) || 0) : 0,
    matchUtil: hasMatch ? (Number(ps.matchUtil) || 0) : 0,
    peak,
    rankCalibTag: calib,
    extCount: blend.extCount,
    extNames: blend.extNames,
    blendSourcesCount: blend.totalSources,
    blendedFaceitElo: blend.blendedFaceitElo,
    isDefaultBenchmark: !hasMatch && !pr.hasAUP && !r20 && anchors.length === 0
  };
}

export function evaluateSmurfPure(ps, prof, est, lobbyAvgOrInfo) {
  let sc = 0;
  const factors = [];
  const reasons = [];
  const isPriv = !prof || Boolean(prof._private);
  const matches = isPriv ? 0 : _getNum(prof, ["total_matches", "totalMatches"], 0);
  const wrRaw = isPriv ? 0 : _getNum(prof, ["winrate", "winRate"], 0);
  const wr = wrRaw > 0 && wrRaw <= 1 ? Math.round(wrRaw * 100) : Math.round(wrRaw);

  const lobbyAvg = (lobbyAvgOrInfo && typeof lobbyAvgOrInfo === "object")
    ? (Number(lobbyAvgOrInfo.avg) || 0)
    : (Number(lobbyAvgOrInfo) || 0);

  const shownPrem = (est && est.curPrem) || 0;
  // Conservative FACEIT level-only mapping: use interval UPPER bound (no ELO).
  const fcRange = (est && est.curFc >= 1 && est.curFc <= 10) ? FACEIT_TO_PREMIER_RANGES[Math.round(est.curFc)] : null;
  const fcEquivPrem = fcRange ? fcRange.max : 0;

  // Phase 1: NO silent 10000 fallback!
  const baseRankPrem = shownPrem || fcEquivPrem || lobbyAvg || 0;
  const baseSource = shownPrem > 0 ? "premier" : (fcEquivPrem > 0 ? "faceit_upper" : (lobbyAvg > 0 ? "lobby_avg" : "none"));

  let matchRankGap = null;
  let statDiff = null;

  if (baseRankPrem > 0) {
    matchRankGap = Math.round(((est && est.matchEstPremier) || 0) - baseRankPrem);
    const expectedComp = premToComp(baseRankPrem);

    // Re-normalize available components over { aim: 0.55, util: 0.25, matchPerfComp: 0.20 }
    // Do NOT treat missing Utility as 0, and do NOT add pos in Phase 1.
    let actualStatComp = (est && est.matchPerfComp) || 0;
    if (est && est.hasAUP) {
      const comps = [];
      if (est.aim > 0) comps.push({ w: 0.55, v: est.aim });
      if (est.util > 0) comps.push({ w: 0.25, v: est.util });
      if (est.matchPerfComp > 0) comps.push({ w: 0.20, v: est.matchPerfComp });
      const ws = comps.reduce((a, c) => a + c.w, 0);
      if (ws > 0) {
        actualStatComp = comps.reduce((a, c) => a + c.w * c.v, 0) / ws;
      }
    }
    statDiff = Math.round(actualStatComp - expectedComp);

    if (matchRankGap >= 8000) { sc += 34; reasons.push("當場超段 +" + matchRankGap.toLocaleString()); factors.push({ key: "matchRankGap", pts: 34, val: matchRankGap }); }
    else if (matchRankGap >= 5500) { sc += 24; reasons.push("當場超段 +" + matchRankGap.toLocaleString()); factors.push({ key: "matchRankGap", pts: 24, val: matchRankGap }); }
    else if (matchRankGap >= 3500) { sc += 14; reasons.push("當場高出 +" + matchRankGap.toLocaleString()); factors.push({ key: "matchRankGap", pts: 14, val: matchRankGap }); }

    if (statDiff >= 20) { sc += 26; reasons.push("數值超段 +" + statDiff); factors.push({ key: "statDiff", pts: 26, val: statDiff }); }
    else if (statDiff >= 13) { sc += 16; reasons.push("數值偏高 +" + statDiff); factors.push({ key: "statDiff", pts: 16, val: statDiff }); }
    else if (statDiff >= 7) { sc += 8; factors.push({ key: "statDiff", pts: 8, val: statDiff }); }
  } else {
    factors.push({ key: "no_baseline", pts: 0, note: "無基準牌位，略過段差與數值差計算" });
  }

  if (shownPrem > 0 && est && est.peak && est.peak.premier - shownPrem >= 5000) {
    sc += 16;
    reasons.push("低於歷史最高");
    factors.push({ key: "belowPeak", pts: 16, val: est.peak.premier - shownPrem });
  }
  if (!isPriv) {
    if (matches > 0 && matches < 30) {
      sc += 16;
      reasons.push("低場次(" + matches + ")");
      factors.push({ key: "lowMatches", pts: 16, val: matches });
    }
    if (wr >= 65) {
      sc += 14;
      reasons.push("勝率 " + wr + "%");
      factors.push({ key: "highWinrate", pts: 14, val: wr });
    }
  }
  if (ps && (ps.rating >= 6.5 || ps.adr >= 115)) {
    sc += 10;
    factors.push({ key: "hotMatch", pts: 10, val: ps.rating });
  }

  const rawScore = Math.min(100, Math.max(0, Math.round(sc)));

  // Decision C: Phase 1 has no cross-match evidence -> cap display score at 59 (max "med")
  const hasCrossMatchEvidence = Boolean(prof && prof._hasCrossMatchEvidence);
  const cappedBySingleMatchGuard = !hasCrossMatchEvidence && rawScore >= 60;
  const score = cappedBySingleMatchGuard ? 59 : rawScore;
  if (cappedBySingleMatchGuard) {
    factors.push({ key: "single_match_guard", pts: 0, note: "單場證據上限保護（cap=59），待跨場證據開放高疑警示" });
  }

  const level = score >= 60 ? "high" : (score >= 34 ? "med" : "low");
  const col = level === "high" ? "#f23645" : (level === "med" ? "#f59e0b" : "#26a69a");
  const label = level === "high" ? "高疑炸魚" : (level === "med" ? "偏強留意" : "正常");
  let reason = reasons.length
    ? reasons[0]
    : (baseSource === "none" ? "無基準牌位" : (matchRankGap !== null && matchRankGap >= 1500 ? ("當場 +" + matchRankGap.toLocaleString()) : "段位與數值相符"));
  if (cappedBySingleMatchGuard && reasons.length) {
    reason = reasons[0] + "（單場上限）";
  }

  return {
    score,
    rawScore,
    cappedBySingleMatchGuard,
    level,
    col,
    label,
    shownPrem,
    baseRankPrem,
    baseSource,
    matchRankGap,
    statDiff,
    reason,
    factors
  };
}
