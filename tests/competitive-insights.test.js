// Unit tests for dashboard/coaching/competitive-insights.js (F1-F5)
// Run with: node --test tests/competitive-insights.test.js

import test from "node:test";
import assert from "node:assert/strict";
import {
  computeFormHeat,
  computeDuoSynergy,
  computeBestQueueHours,
  computeFatigueAlert,
  classifyBuyTier,
  recordGsiEconRound,
  computeGsiEconReview,
  renderCompetitiveInsightsHtml
} from "../dashboard/coaching/competitive-insights.js";

test("F1 computeFormHeat detects hot/cold/insufficient accurately using real r.aim & null safety", () => {
  assert.equal(computeFormHeat([{}, {}]).status, "insufficient");
  const hotRecs = [
    ...Array.from({ length: 5 }, () => ({ rating: 2.5, adr: 92, aim: 74 })),
    ...Array.from({ length: 5 }, () => ({ rating: 0.2, adr: 72, aim: 58 }))
  ];
  const h = computeFormHeat(hotRecs);
  assert.equal(h.status, "hot");
  assert.equal(h.partial, false);
  assert.ok(h.ratDelta >= 2.0);
  assert.equal(h.adrDelta, 20);
  assert.equal(h.aimDelta, 16);
  const partialNull = computeFormHeat([
    { rating: null, adr: 90, aim: 70 }, { rating: 1.0, adr: 88, aim: 72 }, { rating: 1.2, adr: 91, aim: 74 },
    { rating: 1.4, adr: 89, aim: 71 }, { rating: 1.0, adr: 87, aim: 70 }, { rating: 0.5, adr: 75, aim: 60 }
  ]);
  assert.equal(partialNull.partial, true);
  assert.ok(Number.isFinite(partialNull.curRat));
});

test("F2 computeDuoSynergy counts recurring teammates, deduplicates per match, and handles undecided games", () => {
  const mkMatch = (meWon, allySid, allyName) => ({
    teamScores: [{ teamNumber: 2, score: meWon ? 13 : 8 }, { teamNumber: 3, score: meWon ? 8 : 13 }],
    stats: [
      { steam64Id: "me", initialTeamNumber: 2, name: "Me" },
      { steam64Id: allySid, initialTeamNumber: 2, name: allyName },
      { steam64Id: allySid, initialTeamNumber: 2, name: allyName },
      { steam64Id: "enemy1", initialTeamNumber: 3, name: "Enemy" }
    ]
  });
  const duos = computeDuoSynergy([mkMatch(true, "a1", "<Ace>"), mkMatch(true, "a1", "<Ace>"), mkMatch(false, "b1", "Bob"), mkMatch(true, "b1", "Bob"), mkMatch(true, "c1", "Solo")], "me", {});
  assert.equal(duos.length, 2);
  assert.equal(duos[0].name, "<Ace>");
  assert.equal(duos[0].games, 2);
  assert.equal(duos[0].wr, 100);
  assert.equal(duos[1].name, "Bob");
  assert.equal(duos[1].wr, 50);
  const escHtml = renderCompetitiveInsightsHtml([], [mkMatch(true, "a1", "<img src=x onerror=alert(1)>"), mkMatch(true, "a1", "<img src=x onerror=alert(1)>")], "me", {}, "en");
  assert.ok(!escHtml.includes("<img src=x") && escHtml.includes("&lt;img"));
});

test("F3 computeBestQueueHours picks best local time bucket", () => {
  const mk = (hr, res, rating) => ({ date: new Date(2027, 0, 2, hr, 0, 0), res, rating });
  const res = computeBestQueueHours([mk(20, "W", 2.0), mk(21, "W", 1.5), mk(2, "L", -2.0), mk(3, "L", -1.5)]);
  assert.equal(res.bestKey, "18-24");
});

test("F4 computeFatigueAlert flags loss streaks and declining ratings", () => {
  assert.equal(computeFatigueAlert([{ res: "W", rating: 1 }, { res: "W", rating: 1 }, { res: "L", rating: 0 }]), null);
  const f = computeFatigueAlert([{ res: "L", rating: -2 }, { res: "L", rating: -1 }, { res: "L", rating: 0 }]);
  assert.ok(f && f.type === "loss_streak" && f.count === 3);
  const d = computeFatigueAlert([{ res: "W", rating: -1.5 }, { res: "L", rating: 0.0 }, { res: "W", rating: 1.5 }]);
  assert.ok(d && d.type === "declining_rating");
});

test("F5 GSI econ review parses production prevRound.result (WIN/LOSS/N/A) and deduplicates rounds", () => {
  const mem = {};
  const mockStore = { getItem: k => mem[k] || null, setItem: (k, v) => { mem[k] = v; } };
  assert.equal(classifyBuyTier(4200), "full");
  assert.equal(classifyBuyTier(2500), "half");
  assert.equal(classifyBuyTier(900), "eco");
  assert.equal(recordGsiEconRound({ active: true, roundPhase: "over", playerTeam: "CT", round: 5, map: "de_mirage", ctScore: 3, tScore: 2, equipValue: 4100, prevRound: { round: 5, result: "WIN", ctScore: 3, tScore: 2 } }, mockStore), true);
  // Duplicate round ignored
  assert.equal(recordGsiEconRound({ active: true, roundPhase: "over", playerTeam: "CT", round: 5, map: "de_mirage", ctScore: 3, tScore: 2, equipValue: 4100, prevRound: { round: 5, result: "WIN", ctScore: 3, tScore: 2 } }, mockStore), false);
  // Unknown result ignored
  assert.equal(recordGsiEconRound({ active: true, roundPhase: "over", playerTeam: "CT", round: 6, map: "de_mirage", ctScore: 3, tScore: 2, equipValue: 1200, prevRound: { round: 6, result: "N/A" } }, mockStore), false);
  assert.equal(recordGsiEconRound({ active: true, roundPhase: "over", playerTeam: "CT", round: 6, map: "de_mirage", ctScore: 3, tScore: 3, equipValue: 1200, prevRound: { round: 6, result: "LOSS", ctScore: 3, tScore: 3 } }, mockStore), true);
  const rev = computeGsiEconReview(mockStore);
  assert.equal(rev.total, 2);
  assert.equal(rev.full.wr, 100);
  assert.equal(rev.eco.wr, 0);
  const html = renderCompetitiveInsightsHtml([], [], "me", {}, "en");
  assert.ok(html.includes("Competitive Insights") && !/[\u4e00-\u9fff]/.test(html));
});
