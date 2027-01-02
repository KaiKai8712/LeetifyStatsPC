// LeetifyStatsPC Dashboard Entry Point (Native ES Modules)
import { on, off, emit, registerHooks, callHook, exposeToWindow, bindGlobalEventsOnce } from "./core/dashboard-events.js";
import { runtime } from "./core/dashboard-state.js";
import * as modRankEngine from "./core/rank-engine.js";
import * as mod0 from "./core/dashboard-state.js";
import * as mod1 from "./core/dashboard-utils.js";
import * as mod2 from "./match/match-score.js";
import * as mod3 from "./match/match-player-stats.js";
import * as mod4 from "./match/match-utility-analysis.js";
import * as mod5 from "./match/match-round-analysis.js";
import * as mod6 from "./match/match-team-analysis.js";
import * as mod7 from "./match/match-list.js";
import * as mod8 from "./match/match-overview.js";
import * as mod9 from "./compare/compare-data.js";
import * as mod10 from "./compare/compare-charts.js";
import * as mod11 from "./compare/compare-init.js";
import * as mod12 from "./coaching/coaching-analysis.js"; import * as modCI from "./coaching/competitive-insights.js";
import * as mod13 from "./coaching/coaching-recommendations.js";
import * as mod14 from "./coaching/coaching-init.js";
import * as mod15 from "./player/player-search.js";
import * as mod16 from "./player/player-profile.js";
import * as mod17 from "./player/player-stats.js";
import * as mod18 from "./ui/notifications.js";
import * as mod19 from "./ui/loading.js";
import * as mod20 from "./ui/tabs.js";
import * as mod21 from "./ui/sidebar.js";
import * as mod22 from "./ui/modal.js";
import * as mod23 from "./ui/navigation.js";
import * as mod24 from "./core/dashboard-init.js";

const allApi = {
  ...modRankEngine,
  ...mod0,
  ...mod1,
  ...mod2,
  ...mod3,
  ...mod4,
  ...mod5,
  ...mod6,
  ...mod7,
  ...mod8,
  ...mod9,
  ...mod10,
  ...mod11,
  ...mod12, ...modCI,
  ...mod13,
  ...mod14,
  ...mod15,
  ...mod16,
  ...mod17,
  ...mod18,
  ...mod19,
  ...mod20,
  ...mod21,
  ...mod22,
  ...mod23,
  ...mod24,
  on,
  off,
  emit,
  callHook,
  bindGlobalEventsOnce,
  runtime
};

// Register all cross-module hooks before initialization (zero circular imports)
registerHooks(allApi);

// Expose public API onto window for inline HTML handlers and regression tests
exposeToWindow(allApi);
window.__DASHBOARD_MODULES__ = [
  "./core/dashboard-events.js",
  "./core/rank-engine.js",
  "./core/dashboard-state.js",
  "./core/dashboard-utils.js",
  "./match/match-score.js",
  "./match/match-player-stats.js",
  "./match/match-utility-analysis.js",
  "./match/match-round-analysis.js",
  "./match/match-team-analysis.js",
  "./match/match-list.js",
  "./match/match-overview.js",
  "./compare/compare-data.js",
  "./compare/compare-charts.js",
  "./compare/compare-init.js",
  "./coaching/coaching-analysis.js", "./coaching/competitive-insights.js",
  "./coaching/coaching-recommendations.js",
  "./coaching/coaching-init.js",
  "./player/player-search.js",
  "./player/player-profile.js",
  "./player/player-stats.js",
  "./ui/notifications.js",
  "./ui/loading.js",
  "./ui/tabs.js",
  "./ui/sidebar.js",
  "./ui/modal.js",
  "./ui/navigation.js",
  "./core/dashboard-init.js"
];

if (document.readyState === "loading") {
  document.addEventListener("DOMContentLoaded", () => allApi.initializeDashboard(), { once: true });
} else {
  allApi.initializeDashboard();
}