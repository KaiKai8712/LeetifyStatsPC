// Module: ui/tabs.js (DAG rank 21)
import { state } from "../core/dashboard-state.js";
import { renderCurrentMatch } from "../match/match-overview.js";
import { renderComparePaneDom } from "../compare/compare-init.js";
import { drawProfilePerfChart } from "../player/player-profile.js";
import { drawTvChart, renderRecordsView } from "../player/player-stats.js";

export function switchOverallTab(tabKey) {
  state.overallTab = tabKey || "summary";
  const body = document.getElementById("ovBody");
  if (!body) return;
  body.querySelectorAll(".ov-subtab").forEach(b => b.classList.toggle("active", b.getAttribute("data-ovtab") === state.overallTab));
  body.querySelectorAll(".ov-tab-pane").forEach(p => p.classList.toggle("hidden", p.getAttribute("data-ovpane") !== state.overallTab));
  if (state.overallTab === "summary" && Array.isArray(state.profilePerfSeries)) {
    requestAnimationFrame(() => drawProfilePerfChart(state.profilePerfSeries, state.profilePerfHoverIdx));
  } else if (state.overallTab === "compare") {
    renderComparePaneDom();
  }
}

export function setRecordsMode(mode) {
  state.recordsMode = mode === "days" ? "days" : "match";
  const mg = document.getElementById("rvModeGroup");
  if (mg) mg.querySelectorAll(".rv-tf-btn").forEach(b => b.classList.toggle("active", b.getAttribute("data-rm") === state.recordsMode));
  const grp = document.getElementById("rvTfGroup");
  if (grp) {
    const todayLbl = state.lang === "en" ? "Today" : "當日";
    const opts = state.recordsMode === "match"
      ? [["1d", todayLbl], ["m5", "5M"], ["m10", "10M"], ["m25", "25M"], ["m100", "100M"], ["all", "All Time"]]
      : [["1d", todayLbl], ["3d", "3D"], ["5d", "5D"], ["30d", "30D"], ["all", "All Time"]];
    const nextTf = state.recordsMode === "match" ? "m25" : "30d";
    grp.innerHTML = opts.map(([tf, lbl]) => `<button class="rv-tf-btn${tf === nextTf ? ' active' : ''}" data-tf="${tf}" onclick="setRecordsTimeframe('${tf}')">${lbl}</button>`).join("");
    setRecordsTimeframe(nextTf);
  }
}

export function setRecordsTimeframe(tf) {
  state.recordsTf = tf;
  state.chartHoverIdx = -1;
  const mg = document.getElementById("rvModeGroup");
  if (mg) mg.querySelectorAll(".rv-tf-btn").forEach(b => b.classList.toggle("active", b.getAttribute("data-rm") === state.recordsMode));
  document.querySelectorAll("#rvTfGroup .rv-tf-btn").forEach(b => b.classList.toggle("active", b.getAttribute("data-tf") === tf));
  renderRecordsView();
}

export function setChartMetric(m) {
  state.chartMetric = m;
  state.chartHoverIdx = -1;
  document.querySelectorAll("#tvMetricTabs .btn-tab").forEach(b => b.classList.toggle("active", b.getAttribute("data-m") === m));
  drawTvChart();
}

export function setChartType(ct) {
  state.chartType = ct === "bar" ? "bar" : "line";
  state.chartHoverIdx = -1;
  document.querySelectorAll("#tvChartTypeGroup .rv-tf-btn").forEach(b => b.classList.toggle("active", b.getAttribute("data-ct") === state.chartType));
  drawTvChart();
}

export function toggleChartMA() {
  state.chartShowMA = !state.chartShowMA;
  document.getElementById("btnToggleMA").textContent = "MA5: " + (state.chartShowMA ? "ON" : "OFF");
  drawTvChart();
}


export function setMatchDetailTab(tab) {
  const mapped = tab === 'utility' ? 'team' : tab;
  const t = (mapped === 'players' || mapped === 'team' || mapped === 'rounds') ? mapped : 'overview';
  state.matchDetailTab = t;
  const mdp = document.getElementById('matchDetailPanel');
  if (mdp) mdp.setAttribute('data-md-tab', t);
  document.querySelectorAll('#mdTabGroup [data-md-t]').forEach(b => {
    b.classList.toggle('active', b.getAttribute('data-md-t') === t);
  });
  if (t === 'rounds' && typeof renderCurrentMatch === 'function' && state.matches && state.matches.length) {
    renderCurrentMatch();
  }
}

/* ====== BETA: Standalone 1v1 Compare View ====== */
