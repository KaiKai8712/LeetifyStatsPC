// Module: ui/navigation.js (DAG rank 24)
import { postToHost, state } from "../core/dashboard-state.js";
import { renderPrevRoundCard, renderRoundAnalysisPanel } from "../match/match-round-analysis.js";
import { renderMatchListPanel } from "../match/match-list.js";
import { renderCurrentMatch, renderHomeSummaryStrip } from "../match/match-overview.js";
import { renderStandaloneCompareView } from "../compare/compare-init.js";
import { renderDiagnosticView } from "../coaching/coaching-recommendations.js";
import { openGlobalSearchMenu, refreshFriendsHub, renderFriendsHub } from "../player/player-search.js";
import { closeInspector, openOverallModal, refreshInspector, switchInspectorTab } from "../player/player-profile.js";
import { toggleRecordsView } from "../player/player-stats.js";
import { syncSideNavActive } from "../ui/sidebar.js";
import { closeSettingsModal, openSettingsModal } from "../ui/modal.js";

export function switchMainView(viewName, opts) {
  const allowed = ["profile","records","friends","diagnostic","compare","match","matches","search"];
  const v = allowed.indexOf(viewName) >= 0 ? viewName : "match";
  if (!(opts && opts.fromBack) && state.activeView && state.activeView !== v && !(state.inspector && state.inspector.active)) {
    state.navHistory = (state.navHistory || []).slice(-14);
    state.navHistory.push(state.activeView);
  }
  state.activeView = v;
  if (!(state.inspector && state.inspector.active) && v !== "friends") state.lastMyView = v;
  const hud = document.getElementById("matchHudRow");
  const prc = document.getElementById("prevRoundCard");
  const mlp = document.getElementById("matchListPanel");
  const mdp = document.getElementById("matchDetailPanel");
  const mv = document.getElementById("matchView");
  const rv = document.getElementById("recordsView");
  const pv = document.getElementById("profileView");
  const fv = document.getElementById("friendsView");
  const dv = document.getElementById("diagnosticView");
  const cv = document.getElementById("compareView");
  const sv = document.getElementById("searchView");
  const eb = document.getElementById("inspectorEmptyBox");
  if (eb && !(state.inspector && state.inspector.active)) eb.classList.add("hidden");
  const isMatchHome = v === "match";
  const isMatchesPage = v === "matches";
  const isAnyMatch = isMatchHome || isMatchesPage;
  const isInsp = Boolean(state.inspector && state.inspector.active);
  const hss = document.getElementById("homeSummaryStrip");
  if (hud) hud.classList.toggle("hidden", !isAnyMatch);
  if (prc) prc.classList.toggle("hidden", !isAnyMatch || isInsp || !(state.gsi && state.gsi.active));
  if (hss) hss.classList.toggle("hidden", !isMatchHome || isInsp);
  if (mlp) mlp.classList.toggle("hidden", !isMatchesPage || isInsp);
  if (mdp) {
    mdp.classList.toggle("hidden", !isAnyMatch);
    mdp.setAttribute("data-md-mode", isMatchesPage ? "matches" : "home");
  }
  if (mv) mv.classList.toggle("hidden", !isAnyMatch);
  if (rv) rv.classList.toggle("hidden", v !== "records");
  if (pv) pv.classList.toggle("hidden", v !== "profile");
  if (fv) fv.classList.toggle("hidden", v !== "friends");
  if (dv) dv.classList.toggle("hidden", v !== "diagnostic");
  if (cv) cv.classList.toggle("hidden", v !== "compare");
  if (sv) sv.classList.toggle("hidden", v !== "search");
  if (isAnyMatch) {
    if (!isInsp) {
      if (isMatchesPage && typeof renderMatchListPanel === "function") renderMatchListPanel();
      if (typeof renderPrevRoundCard === "function") renderPrevRoundCard();
      if (isMatchHome && typeof renderHomeSummaryStrip === "function") renderHomeSummaryStrip();
    }
    if (state.matches.length) renderCurrentMatch();
    else if (typeof renderRoundAnalysisPanel === "function") renderRoundAnalysisPanel(null);
  }
  if (v === "search") {
    openGlobalSearchMenu();
    const inp = document.getElementById("globalSearchInput");
    if (inp) setTimeout(() => inp.focus(), 40);
  }
  if (v === "friends") renderFriendsHub();
  if (v === "diagnostic") renderDiagnosticView();
  if (v === "compare") renderStandaloneCompareView();
  if (typeof syncSideNavActive === "function") syncSideNavActive();
}

/* Avatar, Monogram, Clipboard & Quick Popover Helpers */

export function submitManualSteam64() { const v = (document.getElementById("manualSidIn")||{}).value || ""; postToHost({ action: "setManualSteam64", steam64: v }); }

export function submitManualSteam64Hero() { const v = (document.getElementById("manualSidHero")||{}).value || ""; postToHost({ action: "setManualSteam64", steam64: v }); }

export function forceRefreshFromHost() {
  if (state.inspector && state.inspector.active) refreshInspector();
  else if (state.viewingFriendSteam64) postToHost({ action: "inspectPlayer", steam64: state.viewingFriendSteam64, name: state.viewingFriendName, force: true });
  else postToHost({ action: "forceSync" });
}

export function openCurrentMatchInWeb() {
  const m = state.matches[state.currentMatchIndex];
  const id = m && (m.id || m.match_id || m.gameId);
  postToHost({ action: "openWeb", url: id ? ("https://leetify.com/app/match-details/" + id + "/overview") : "https://leetify.com/app/matches/list" });
}

export function openProfileInWeb(sid) { if (sid) postToHost({ action: "openWeb", url: "https://leetify.com/app/profile/" + sid, split5050: true }); }

export function navSelectTab(tab, ev) {
  if (ev && ev.stopPropagation) ev.stopPropagation();
  if (ev && ev.currentTarget && ev.currentTarget.blur) ev.currentTarget.blur();
  const fp = document.getElementById('friendsPopover');
  if (fp) fp.classList.add('hidden');
  if (tab !== 'settings' && typeof closeSettingsModal === 'function') closeSettingsModal();
  if (tab === 'home') {
    if (typeof closeInspector === 'function') closeInspector();
    setTimeout(syncSideNavActive, 10);
    return;
  }
  if (tab === 'search') {
    if (state.inspector && state.inspector.active && typeof closeInspector === 'function') closeInspector('search');
    else if (typeof switchMainView === 'function') switchMainView('search');
    setTimeout(syncSideNavActive, 10);
    return;
  }
  if (tab === 'compare') {
    if (state.inspector && state.inspector.active && typeof closeInspector === 'function') {
      const opp = state.inspector.sid;
      closeInspector('compare');
      if (opp) { state.compareSidA = state.steam64 || state.compareSidA; state.compareSidB = opp; }
    }
    if (typeof switchMainView === 'function') switchMainView('compare');
    setTimeout(syncSideNavActive, 10);
    return;
  }
  if (tab === 'diagnostic') {
    if (state.inspector && state.inspector.active && typeof switchInspectorTab === 'function') switchInspectorTab('diagnostic');
    else if (typeof switchMainView === 'function') switchMainView('diagnostic');
    setTimeout(syncSideNavActive, 10);
    return;
  }
  if (typeof state !== 'undefined' && state.inspector && state.inspector.active) {
    if (tab === 'match' || tab === 'profile' || tab === 'records') {
      if (tab === 'profile' && state.overallTab === 'compare') state.overallTab = 'summary';
      if (typeof switchInspectorTab === 'function') switchInspectorTab(tab);
    } else if (tab === 'friends') {
      if (typeof closeInspector === 'function') closeInspector('friends');
      if (typeof refreshFriendsHub === 'function') refreshFriendsHub();
    } else if (tab === 'settings') {
      if (typeof openSettingsModal === 'function') openSettingsModal();
    }
    setTimeout(syncSideNavActive, 10);
    return;
  }
  if (tab === 'match' || tab === 'overview') {
    state.matchSubView = 'detail';
    if (typeof switchMainView === 'function') switchMainView('match');
  } else if (tab === 'matches') {
    state.matchSubView = 'detail';
    if (typeof switchMainView === 'function') switchMainView('matches');
  } else if (tab === 'profile') {
    if (typeof openOverallModal === 'function') openOverallModal(state.steam64);
  } else if (tab === 'records') {
    if (typeof toggleRecordsView === 'function') toggleRecordsView(true);
  } else if (tab === 'friends') {
    if (typeof switchMainView === 'function') switchMainView('friends');
    if (typeof refreshFriendsHub === 'function') refreshFriendsHub();
  } else if (tab === 'settings') {
    if (typeof openSettingsModal === 'function') openSettingsModal();
  }
  setTimeout(syncSideNavActive, 10);
}

/* ====== BETA: Match Analysis 10-Match List + Separated Detail Workspace ====== */
