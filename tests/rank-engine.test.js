// Phase 1 Unit & Regression Tests for dashboard/core/rank-engine.js
// Run with: node --test tests/rank-engine.test.js
// Zero PII: 100% synthetic fixtures.

import test from "node:test";
import assert from "node:assert/strict";
import {
  FACEIT_TO_PREMIER_RANGES,
  eloToFaceitLevel,
  faceitLevelToPremierRange,
  premToComp,
  compToPremExact,
  compToPrem,
  premToFaceit,
  fcToComp,
  parseReliableTimestamp,
  normalizeRanks,
  blendExternalDataPure,
  scoreMatchAim,
  scoreMatchUtil,
  computeLobbyAvg,
  estimateSkillRankPure,
  evaluateSmurfPure
} from "../dashboard/core/rank-engine.js";

test("premToComp is strictly monotone & continuous across all breakpoints", () => {
  const breakpoints = [5000, 10000, 15000, 20000, 25000];
  for (const bp of breakpoints) {
    const lo = premToComp(bp - 1);
    const at = premToComp(bp);
    const hi = premToComp(bp + 1);
    assert.ok(lo < at, `expected premToComp(${bp - 1})=${lo} < premToComp(${bp})=${at}`);
    assert.ok(at < hi, `expected premToComp(${bp})=${at} < premToComp(${bp + 1})=${hi}`);
    assert.ok(Math.abs(at - lo) < 0.05, `jump too large at ${bp - 1}->${bp}`);
  }
  assert.equal(premToComp(5000), 38);
  assert.equal(premToComp(10000), 52);
  assert.equal(premToComp(15000), 64);
  assert.equal(premToComp(20000), 76);
  assert.equal(premToComp(25000), 86);
  // Regression check: old bug had premToComp(9999) > premToComp(10000)
  assert.ok(premToComp(9999) < premToComp(10000));
});

test("compToPremExact is the exact inverse of premToComp on [2500, 31000]", () => {
  for (let e = 2500; e <= 31000; e += 500) {
    const c = premToComp(e);
    const back = compToPremExact(c);
    assert.ok(Math.abs(back - e) < 1e-6, `round-trip mismatch for ${e}: got ${back}`);
  }
});

test("fcToComp -> compToPrem -> premToFaceit is 100% round-trip invertible for Lv1..Lv10", () => {
  for (let lv = 1; lv <= 10; lv++) {
    const range = faceitLevelToPremierRange(lv);
    assert.ok(range && range.min <= range.mid && range.mid <= range.max);
    assert.equal(range.mid, FACEIT_TO_PREMIER_RANGES[lv].mid);
    const c = fcToComp(lv);
    const prem = compToPrem(c);
    const backLv = premToFaceit(prem);
    assert.equal(backLv, lv, `FACEIT Lv${lv} round-trip failed: c=${c}, prem=${prem}, back=${backLv}`);
  }
  assert.equal(eloToFaceitLevel(0), 0);
  assert.equal(eloToFaceitLevel(500), 1);
  assert.equal(eloToFaceitLevel(2001), 10);
});

test("parseReliableTimestamp rejects synthetic <2023 dates and accepts real 2026 ISO", () => {
  assert.equal(parseReliableTimestamp("1970-01-01T00:00:00.000Z"), null);
  assert.equal(parseReliableTimestamp("1970-01-01T00:00:00.008Z"), null);
  assert.equal(parseReliableTimestamp("2022-12-31T23:59:59Z"), null);
  assert.equal(parseReliableTimestamp(""), null);
  assert.equal(parseReliableTimestamp(null), null);
  const ok = parseReliableTimestamp("2026-06-15T12:00:00Z");
  assert.ok(typeof ok === "number" && ok > 0);
});

test("normalizeRanks obeys 5-level priority, explicit 0 guard, corroboration, and conflicts", () => {
  // P1: ranks[] matchmaking type=premier beats P2 primaryRank
  const r1 = normalizeRanks({
    ranks: [{ dataSource: "matchmaking", type: "premier", latest: 14200, max: 15500 }],
    primaryRank: { dataSource: "matchmaking", type: "premier", skillLevel: 13000 }
  });
  assert.equal(r1.premier, 14200);
  assert.equal(r1.officialPremier, 14200);
  assert.equal(r1.premierSource, "ranks_array_premier");
  assert.equal(r1.peakPremier, 15500);
  assert.equal(r1.conflicts.length, 1);

  // P2: primaryRank type=premier beats P5 _scraped and records mismatch conflict
  const r2 = normalizeRanks({
    _scraped: true,
    ranks: { premier: 1000 },
    primaryRank: { dataSource: "matchmaking", type: "premier", skillLevel: 11658 }
  });
  assert.equal(r2.premier, 11658);
  assert.equal(r2.premierSource, "primary_rank_premier");
  assert.equal(r2.corroborated, false);
  assert.ok(r2.conflicts.length >= 1);

  // Corroboration: P5 _scraped === primaryRank(premier)
  const rCorr = normalizeRanks({
    _scraped: true,
    ranks: { premier: 9500 },
    primaryRank: { dataSource: "matchmaking", type: "premier", skillLevel: 9500 }
  });
  assert.equal(rCorr.corroborated, true);
  assert.equal(rCorr.premier, 9500);

  // P3: untyped matchmaking {latest, max}
  const r3 = normalizeRanks({
    ranks: [{ dataSource: "matchmaking", latest: 4999, max: 5100 }]
  });
  assert.equal(r3.premier, 4999);
  assert.equal(r3.premierSource, "ranks_array_untyped_mm");
  assert.equal(r3.officialPremier, 4999);

  // Explicit structured 0 blocks P5 _scraped backfill
  const rZero = normalizeRanks({
    _scraped: true,
    ranks: { premier: 1000 },
    primaryRank: { dataSource: "matchmaking", type: "premier", skillLevel: 0 }
  });
  assert.equal(rZero.premier, 0);
  assert.equal(rZero.premierStatus, "unranked");

  // Map primaryRank neither corroborates nor negates Premier
  const rMap = normalizeRanks({
    _scraped: true,
    ranks: { premier: 1000 },
    primaryRank: { dataSource: "matchmaking", mapName: "de_dust2", skillLevel: 1 }
  });
  assert.equal(rMap.premier, 1000);
  assert.equal(rMap.corroborated, false);
  assert.equal(rMap.officialPremier, 0);

  // P4: dom_rank_overlay
  const r4 = normalizeRanks({
    ranks: { premier: 12345, premier_source: "dom_rank_overlay" }
  });
  assert.equal(r4.premier, 12345);
  assert.equal(r4.premierSource, "dom_rank_overlay");
  assert.equal(r4.officialPremier, 12345);

  // All reliable timestamps -> pick newest even if lower priority
  const rTs = normalizeRanks({
    ranks: [{ dataSource: "matchmaking", type: "premier", latest: 10000, updatedAt: "2026-01-01T00:00:00Z" }],
    primaryRank: { dataSource: "matchmaking", type: "premier", skillLevel: 12500, updatedAt: "2026-06-01T00:00:00Z" }
  });
  assert.equal(rTs.premier, 12500);
  assert.equal(rTs.premierSource, "primary_rank_premier");
});

test("scoreMatchAim & scoreMatchUtil handle missing telemetry with coverage threshold (no fake defaults)", () => {
  // Missing all telemetry -> fallback boxscore
  const aimMiss = scoreMatchAim({ hsPct: 50, adr: 80, kd: 1.2, rating: 1.5 });
  assert.equal(aimMiss.method, "fallback_boxscore");
  assert.equal(aimMiss.coverage, 0);

  // Partial telemetry >= 50% (accSpot 20 + accHead 14 + preaim 12 = 46/74 = 62.2%)
  const aimPart = scoreMatchAim({
    hsPct: 50, adr: 80, kd: 1.2, rating: 1.5,
    accuracy_enemy_spotted: 0.30,
    accuracy_head: 0.22,
    preaim: 9.0
  });
  assert.equal(aimPart.method, "telemetry_partial");
  assert.ok(aimPart.coverage >= 0.5 && aimPart.coverage < 1);
  assert.ok(aimPart.score >= 15 && aimPart.score <= 99);

  // Genuine zero utility counts preserved
  const utilZero = scoreMatchUtil({
    total_assists: 2, rating: 0.5,
    flashbang_thrown: 0, flashbang_hit_foe: 0, flashbang_leading_to_kill: 0,
    flash_assist: 0, molotov_thrown: 0, smoke_thrown: 0, he_thrown: 0,
    he_foes_damage_avg: 0
  });
  assert.equal(utilZero.method, "telemetry_partial");
  assert.ok(utilZero.score >= 18);

  // Missing utility fields -> fallback
  const utilMiss = scoreMatchUtil({ total_assists: 4, rating: 1.0 });
  assert.equal(utilMiss.method, "fallback_boxscore");
});

test("computeLobbyAvg reads normalized ranks[] and primaryRank (Bug 4 fix)", () => {
  const parsed = [{ sid: "s1" }, { sid: "s2" }, { sid: "s3" }];
  const profiles = {
    s1: { ranks: [{ dataSource: "matchmaking", type: "premier", latest: 10000 }] },
    s2: { primaryRank: { dataSource: "matchmaking", type: "premier", skillLevel: 14000 } },
    s3: { _private: true }
  };
  const info = computeLobbyAvg(parsed, profiles);
  assert.equal(info.avg, 12000);
  assert.equal(info.count, 2);
  assert.equal(info.officialCount, 2);
  assert.equal(info.totalPlayers, 3);
});

test("evaluateSmurfPure: no silent 10000 fallback, FACEIT upper bound, missing util renorm, Decision C cap=59", () => {
  const ps = { rating: 8.5, adr: 128, kd: 2.1, hsPct: 68, matchAim: 92, matchUtil: 80 };
  // No baseline rank & no lobbyAvg -> skip matchRankGap / statDiff
  const estNoBase = estimateSkillRankPure(ps, { _private: true });
  const smNoBase = evaluateSmurfPure(ps, { _private: true }, estNoBase, 0);
  assert.equal(smNoBase.baseSource, "none");
  assert.equal(smNoBase.matchRankGap, null);
  assert.equal(smNoBase.statDiff, null);
  assert.ok(smNoBase.factors.some(f => f.key === "no_baseline"));

  // FACEIT level-only uses interval upper bound (Lv4 -> max 11499)
  const profFc = { ranks: [{ dataSource: "faceit", latest: 4 }] };
  const estFc = estimateSkillRankPure(ps, profFc);
  const smFc = evaluateSmurfPure(ps, profFc, estFc, 0);
  assert.equal(smFc.baseSource, "faceit_upper");
  assert.equal(smFc.baseRankPrem, 11499);

  // High rawScore capped at 59 under Decision C single-match guard
  const profLow = {
    ranks: [{ dataSource: "matchmaking", type: "premier", latest: 4000, max: 12000 }],
    total_matches: 12,
    winrate: 0.75,
    ratings: { aim: 90, utility: 0 } // utility missing=0 should be re-normalized, not pull down to 0
  };
  const estLow = estimateSkillRankPure(ps, profLow);
  const smLow = evaluateSmurfPure(ps, profLow, estLow, 4000);
  assert.ok(smLow.rawScore >= 60, `expected rawScore >= 60, got ${smLow.rawScore}`);
  assert.equal(smLow.score, 59);
  assert.equal(smLow.level, "med");
  assert.equal(smLow.cappedBySingleMatchGuard, true);
  assert.ok(smLow.factors.some(f => f.key === "single_match_guard"));
});

test("estimateSkillRankPure produces unified results with and without match ps", () => {
  const prof = {
    ranks: [{ dataSource: "matchmaking", type: "premier", latest: 12000 }],
    ratings: { aim: 62, utility: 58, positioning: 55 }
  };
  const estNoMatch = estimateSkillRankPure(null, prof);
  assert.ok(estNoMatch.estPremier >= 2000 && estNoMatch.estPremier <= 35000);
  assert.equal(estNoMatch.isDefaultBenchmark, false);

  const estDefault = estimateSkillRankPure(null, { _private: true });
  assert.equal(estDefault.isDefaultBenchmark, true);
});

test("compToPrem floor 1000 (Phase 2 CS2 Premier floor alignment)", () => {
  assert.equal(compToPrem(0), 1000);
  assert.equal(compToPrem(8), 1000);
  assert.equal(compToPrem(18), 2500);
  assert.equal(compToPrem(99), 31500);
  assert.equal(compToPrem(120), 35000);
});

test("Phase 2: skillEstimate is unanchored, displayEstimate uses anchors, coverage/status reported", () => {
  const ps = { adr: 95, kd: 1.4, hsPct: 55, rating: 3.5, matchAim: 72, matchUtil: 68 };
  const lowRankProf = { ranks: [{ dataSource: "matchmaking", type: "premier", latest: 5000 }], ratings: { aim: 74, utility: 66, positioning: 62 } };
  const highRankProf = { ranks: [{ dataSource: "matchmaking", type: "premier", latest: 22000 }], ratings: { aim: 74, utility: 66, positioning: 62 } };
  const eLow = estimateSkillRankPure(ps, lowRankProf);
  const eHigh = estimateSkillRankPure(ps, highRankProf);
  assert.equal(eLow.skillEstimate, eHigh.skillEstimate, "skillEstimate MUST NOT depend on target player's rank");
  assert.ok(eHigh.displayEstimate > eLow.displayEstimate, "displayEstimate reflects anchor");
  assert.equal(eLow.officialPremier, 5000);
  assert.equal(eHigh.officialPremier, 22000);
  assert.equal(eLow.status, "ok");
  assert.ok(eLow.confidence >= 0 && eLow.confidence <= 1);
  assert.equal(estimateSkillRankPure(null, { _private: true }).status, "insufficient_data");
});

test("Phase 2: computeLobbyAvg supports leave-one-out excludeSid and reliable>=3 flag", () => {
  const parsed = [{ sid: "a" }, { sid: "b" }, { sid: "c" }, { sid: "d" }];
  const profiles = {
    a: { ranks: [{ dataSource: "matchmaking", type: "premier", latest: 20000 }] },
    b: { ranks: [{ dataSource: "matchmaking", type: "premier", latest: 10000 }] },
    c: { ranks: [{ dataSource: "matchmaking", type: "premier", latest: 12000 }] },
    d: { ranks: [{ dataSource: "matchmaking", type: "premier", latest: 14000 }] }
  };
  const loo = computeLobbyAvg(parsed, profiles, "a");
  assert.equal(loo.avg, 12000);
  assert.equal(loo.count, 3);
  assert.equal(loo.reliable, true);
  assert.equal(loo.excludeSidApplied, true);
  assert.equal(computeLobbyAvg(parsed.slice(0, 3), profiles, "a").reliable, false);
});

test("Phase 2: blendExternalDataPure deduplicates via=csstat and applies freshness decay", () => {
  const nowIso = new Date().toISOString();
  const oldIso = new Date(Date.now() - 90 * 86400000).toISOString();
  const bl = blendExternalDataPure({
    _private: true,
    extSources: {
      csstat: { v: 2, premier: 10000, fetchedAt: nowIso },
      cstracker: { v: 2, premier: 20000, via: "csstat", fetchedAt: nowIso },
      scope: { v: 2, premier: 20000, fetchedAt: oldIso }
    }
  }, null);
  // cstracker skipped due to via=csstat dedup; fresh csstat (10k) outweighs 90-day-old scope (20k)
  assert.ok(bl.blendedPremier < 15000, `expected fresh csstat to dominate, got ${bl.blendedPremier}`);
  assert.ok(!bl.blendedPremierSource.includes("CSTracker"));
});

test("normalizeRanks explicit structured 0 blocks P5 scraped and records conflict", () => {
  const nr = normalizeRanks({
    _scraped: true,
    ranks: { premier: 4500 },
    primaryRank: { dataSource: "matchmaking", type: "premier", skillLevel: 0 }
  });
  assert.equal(nr.premier, 0);
  assert.equal(nr.premierStatus, "unranked");
  assert.ok(nr.conflicts.some(c =>
    c.aSource === "structured_unranked" && c.aValue === 0 &&
    c.bSource === "scraped_unverified" && c.bValue === 4500
  ));
});

test("blendExternalDataPure keeps extSources out of officialPremier and blendedPremier when official exists", () => {
  const withOfficial = blendExternalDataPure({
    ranks: [{ dataSource: "matchmaking", type: "premier", latest: 12000 }],
    extSources: { csstat: { v: 2, premier: 18000 } }
  }, null);
  assert.equal(withOfficial.officialPremier, 12000);
  assert.equal(withOfficial.blendedPremier, 12000);
  assert.equal(withOfficial.blendedPremierSource, "ranks_array_premier");

  const withoutOfficial = blendExternalDataPure({
    _private: true,
    extSources: { csstat: { v: 2, premier: 15000 } }
  }, null);
  assert.equal(withoutOfficial.officialPremier, 0);
  assert.equal(withoutOfficial.blendedPremier, 15000);
  assert.ok(withoutOfficial.blendedPremierSource.startsWith("ext_blended:"));
});

test("legacy V5.2 cache compatibility: preaim=0 & reaction_time=0 excluded instead of free points", () => {
  const part = scoreMatchAim({
    hsPct: 48, adr: 76, kd: 1.1, rating: 0.8,
    accuracy_enemy_spotted: 0.25,
    accuracy_head: 0.18,
    spray_accuracy: 0.22,
    counter_strafing_shots_good_ratio: 0.75,
    preaim: 0,
    reaction_time: 0
  });
  assert.equal(part.availableCount, 4);
  assert.equal(part.coverage, 0.703);
  assert.equal(part.method, "telemetry_partial");

  const onlyZero = scoreMatchAim({
    hsPct: 48, adr: 76, kd: 1.1, rating: 0.8,
    preaim: 0,
    reaction_time: 0
  });
  assert.equal(onlyZero.coverage, 0);
  assert.equal(onlyZero.method, "fallback_boxscore");
});

test("normalizeRanks selects a coherent FACEIT level/elo candidate instead of mixing max", () => {
  // Newer primaryRank timestamp beats older ranks[] entry as a coherent pair, while peakFaceit still tracks max
  const rTs = normalizeRanks({
    ranks: [{ dataSource: "faceit", latest: 9, elo: 1850, max: 10, updatedAt: "2026-01-01T00:00:00Z" }],
    primaryRank: { dataSource: "faceit", skillLevel: 6, elo: 1280, updatedAt: "2026-06-01T00:00:00Z" }
  });
  assert.equal(rTs.faceit, 6);
  assert.equal(rTs.faceitElo, 1280);
  assert.equal(rTs.peakFaceit, 10);

  // Without timestamps, higher priority (ranks[] P1) beats lower priority (primaryRank P2) even if lower level
  const rPri = normalizeRanks({
    ranks: [{ dataSource: "faceit", latest: 5, elo: 1120 }],
    primaryRank: { dataSource: "faceit", skillLevel: 8, elo: 1680 }
  });
  assert.equal(rPri.faceit, 5);
  assert.equal(rPri.faceitElo, 1120);
  assert.equal(rPri.peakFaceit, 5);

  // Mixed timestamps: one undated fallback must NOT reverse newer dated Lv6 back to older dated Lv9
  const rMixed = normalizeRanks({
    ranks: [{ dataSource: "faceit", latest: 9, elo: 1850, max: 10, updatedAt: "2026-01-01T00:00:00Z" }],
    primaryRank: { dataSource: "faceit", skillLevel: 6, elo: 1280, updatedAt: "2026-06-01T00:00:00Z" },
    highest_ranks: { faceit: 10 }
  });
  assert.equal(rMixed.faceit, 6);
  assert.equal(rMixed.faceitElo, 1280);
  const rMixedWithUndated = normalizeRanks({
    ranks: [
      { dataSource: "faceit", latest: 9, elo: 1850, max: 10, updatedAt: "2026-01-01T00:00:00Z" },
      { dataSource: "faceit", latest: 6, elo: 1280, updatedAt: "2026-06-01T00:00:00Z" }
    ],
    primaryRank: { dataSource: "faceit", skillLevel: 8, elo: 1700 }
  });
  assert.equal(rMixedWithUndated.faceit, 6);
  assert.equal(rMixedWithUndated.faceitElo, 1280);
  assert.equal(rMixedWithUndated.peakFaceit, 10);

  // Equal timestamps: priority breaks ties cleanly
  const rTie = normalizeRanks({
    ranks: [{ dataSource: "faceit", latest: 7, elo: 1450, updatedAt: "2026-06-01T00:00:00Z" }],
    primaryRank: { dataSource: "faceit", skillLevel: 9, elo: 1900, updatedAt: "2026-06-01T00:00:00Z" }
  });
  assert.equal(rTie.faceit, 7);
  assert.equal(rTie.faceitElo, 1450);
});

test("estimateSkillRankPure keeps skillFaceit independent of curFc while displayFaceit follows anchor", () => {
  const ps = { adr: 92, kd: 1.35, hsPct: 54, rating: 2.8, matchAim: 70, matchUtil: 66 };
  const lowFc = { ranks: [{ dataSource: "faceit", latest: 2, elo: 650 }], ratings: { aim: 72, utility: 64, positioning: 60 } };
  const highFc = { ranks: [{ dataSource: "faceit", latest: 9, elo: 1920 }], ratings: { aim: 72, utility: 64, positioning: 60 } };
  const eLow = estimateSkillRankPure(ps, lowFc);
  const eHigh = estimateSkillRankPure(ps, highFc);
  assert.equal(eLow.skillFaceit, eHigh.skillFaceit);
  assert.equal(eLow.skillFaceit, premToFaceit(eLow.skillEstimate));
  assert.ok(eHigh.displayFaceit > eLow.displayFaceit);
  assert.equal(eLow.displayFaceit, eLow.faceitNum);
});
