// Module: coaching/coaching-init.js (DAG rank 15)
import { postToHost, state } from "../core/dashboard-state.js";
import { extractMyRecords } from "../match/match-utility-analysis.js";
import { updateMatchPickerButton } from "../match/match-list.js";
import { renderCurrentMatch } from "../match/match-overview.js";
import { renderDiagnosticView } from "../coaching/coaching-recommendations.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const closeSettingsModal = (...args) => callHook("closeSettingsModal", ...args);
const switchInspectorTab = (...args) => callHook("switchInspectorTab", ...args);
const switchMainView = (...args) => callHook("switchMainView", ...args);
const syncSideNavActive = (...args) => callHook("syncSideNavActive", ...args);

export function openDiagnosticCenter(ev) {
  if (ev && ev.stopPropagation) ev.stopPropagation();
  const fp = document.getElementById("friendsPopover");
  if (fp) fp.classList.add("hidden");
  if (typeof closeSettingsModal === "function") closeSettingsModal();
  if (state.activeView === "diagnostic") {
    if (state.inspector && state.inspector.active) switchInspectorTab("profile");
    else switchMainView("match");
    return;
  }
  if (state.inspector && state.inspector.active) {
    switchInspectorTab("diagnostic");
  } else {
    switchMainView("diagnostic");
  }
  if (typeof syncSideNavActive === "function") syncSideNavActive();
}


export function setDiagTf(tf) {
  state.diagTf = (tf === "m10" || tf === "m20" || tf === "m30" || tf === "all") ? tf : "m20";
  renderDiagnosticView();
}


export function jumpDiagMatch(origIdx) {
  const sel = document.getElementById("matchSelect");
  if (sel) sel.value = String(origIdx);
  state.currentMatchIndex = origIdx;
  updateMatchPickerButton();
  if (state.inspector && state.inspector.active) {
    switchInspectorTab("match");
  } else {
    state.matchSubView = "detail";
    state.matchDetailTab = "overview";
    switchMainView("match");
    if (state.matches.length) renderCurrentMatch();
  }
  postToHost({ action: "loadMatchDetails", matchIndex: origIdx, isFriend: Boolean(state.viewingFriendSteam64) });
}

export function toggleDiagEvidence(pillarId) {
  state.diagExpandedEv = (state.diagExpandedEv === pillarId) ? "" : pillarId;
  renderDiagnosticView();
}


export function updateDiagFabStatus() {
  const btn = document.getElementById("diagFabBtn");
  const badge = document.getElementById("diagFabBadge");
  const lbl = document.getElementById("diagFabLbl");
  const en = state.lang === "en";
  if (lbl) lbl.textContent = en ? "Coach" : "診斷中心";
  if (btn) {
    btn.title = en ? "CS2 Competitive Diagnostic Center" : "CS2 個人競技分析中心";
    const dv = document.getElementById("diagnosticView");
    btn.classList.toggle("active", Boolean(dv && !dv.classList.contains("hidden")));
  }
  if (!badge) return;
  const rows = (typeof extractMyRecords === "function") ? extractMyRecords() : [];
  const decided = rows.filter(r => r.res === "W" || r.res === "L");
  let lossStreak = 0;
  for (let i = 0; i < decided.length; i++) {
    if (decided[i].res === "L") lossStreak++;
    else break;
  }
  const last10 = decided.slice(0, 10);
  const w10 = last10.filter(r => r.res === "W").length;
  const wr10 = last10.length ? Math.round((w10 / last10.length) * 100) : 50;
  badge.classList.remove("bad", "good", "hidden");
  if (lossStreak >= 2) {
    badge.textContent = "-" + lossStreak + "L";
    badge.classList.add("bad");
  } else if (last10.length >= 4 && wr10 < 45) {
    badge.textContent = wr10 + "%";
    badge.classList.add("bad");
  } else if (last10.length >= 4 && wr10 >= 58) {
    badge.textContent = wr10 + "%";
    badge.classList.add("good");
  } else {
    badge.classList.add("hidden");
  }
}

