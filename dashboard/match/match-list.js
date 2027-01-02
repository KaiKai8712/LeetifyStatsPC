// Module: match/match-list.js (DAG rank 8)
import { postToHost, state } from "../core/dashboard-state.js";
import { escapeHtml, formatShortDate, getStr, parseMatchDate, renderMapIcon } from "../core/dashboard-utils.js";
import { getMatchOutcomeTag } from "../match/match-score.js";
import { extractMyRecords } from "../match/match-utility-analysis.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const renderCurrentMatch = (...args) => callHook("renderCurrentMatch", ...args);
const selectInspectorMatch = (...args) => callHook("selectInspectorMatch", ...args);
const setMatchDetailTab = (...args) => callHook("setMatchDetailTab", ...args);
const switchMainView = (...args) => callHook("switchMainView", ...args);
const toggleRecordsView = (...args) => callHook("toggleRecordsView", ...args);

export function onMatchSelected() {
  const idx = parseInt(document.getElementById("matchSelect").value, 10) || 0;
  state.currentMatchIndex = idx;
  if (state.inspector && state.inspector.active) {
    selectInspectorMatch(idx);
    return;
  }
  if (state.activeView === "records") toggleRecordsView(false);
  postToHost({ action: "loadMatchDetails", matchIndex: idx, isFriend: false });
}

export function setSort(mode) {
  if (state.sortMode === mode) state.sortDesc = !state.sortDesc;
  else { state.sortMode = mode; state.sortDesc = true; }
  ["sortDefault","sortOp","sortRating","sortElo","sortSmurf"].forEach(id => {
    const m = id === "sortDefault" ? "default" : id.replace("sort","").toLowerCase();
    const el = document.getElementById(id);
    if (el) el.className = "btn-tab" + (state.sortMode === m ? " active" : "");
  });
  renderCurrentMatch();
}

/* CORE DATA PARSING, RANK ESTIMATION & SMURF ENGINE */

export function toggleMatchPicker(ev) {
  if (ev) ev.stopPropagation();
  const menu = document.getElementById("matchPickerMenu");
  if (menu) menu.classList.toggle("hidden");
}

export function pickMatchFromMenu(idx) {
  const menu = document.getElementById("matchPickerMenu");
  if (menu) menu.classList.add("hidden");
  const sel = document.getElementById("matchSelect");
  if (sel) sel.value = String(idx);
  state.currentMatchIndex = idx;
  updateMatchPickerButton();
  onMatchSelected();
}

export function updateMatchPickerButton() {
  const m = state.matches[state.currentMatchIndex];
  const iconEl = document.getElementById("mpBtnIcon");
  const txtEl = document.getElementById("mpBtnTxt");
  if (!m) { if (iconEl) iconEl.innerHTML = ""; if (txtEl) txtEl.textContent = "--"; return; }
  const rawMap = getStr(m, ["map_name","mapName","map"], "Map");
  const mName = rawMap.replace(/^de_/i, "").toUpperCase();
  const dt = parseMatchDate(m);
  const dtStr = dt ? formatShortDate(dt) : "";
  if (iconEl) iconEl.innerHTML = renderMapIcon(rawMap, 18);
  if (txtEl) txtEl.textContent = "#" + (state.currentMatchIndex + 1) + " " + mName + (dtStr ? (" · " + dtStr) : "");
  const menu = document.getElementById("matchPickerMenu");
  if (menu) menu.querySelectorAll(".mp-item").forEach((b, idx) => b.classList.toggle("active", idx === state.currentMatchIndex));
}

export function populateMatchSelect() {
  const sel = document.getElementById("matchSelect");
  sel.innerHTML = "";
  const menu = document.getElementById("matchPickerMenu");
  const itemsHtml = [];
  state.matches.forEach((m, i) => {
    const opt = document.createElement("option");
    opt.value = i;
    const rawMap = getStr(m, ["map_name","mapName","map"], "Map");
    const mName = rawMap.replace(/^de_/i, "").toUpperCase();
    const dt = parseMatchDate(m);
    const dtStr = dt ? formatShortDate(dt) : "";
    const lbl = "#" + (i + 1) + " " + mName + (dtStr ? (" · " + dtStr) : "");
    opt.textContent = lbl;
    if (i === state.currentMatchIndex) opt.selected = true;
    sel.appendChild(opt);
    const tag = getMatchOutcomeTag(m);
    itemsHtml.push(`<button type="button" class="mp-item${i === state.currentMatchIndex ? ' active' : ''}" onclick="pickMatchFromMenu(${i})">${renderMapIcon(rawMap, 18)}<span style="flex:1;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;">${escapeHtml(lbl)}</span>${tag}</button>`);
  });
  if (menu) menu.innerHTML = itemsHtml.join("");
  updateMatchPickerButton();
}


export function selectMatchQuick(idx) {
  const sel = document.getElementById("matchSelect");
  if (sel) sel.value = String(idx);
  state.currentMatchIndex = idx;
  updateMatchPickerButton();
  if (typeof openMatchDetailView === "function" && !(state.inspector && state.inspector.active)) {
    openMatchDetailView(idx, true);
  } else {
    toggleRecordsView(false);
  }
  postToHost({ action: "loadMatchDetails", matchIndex: idx, isFriend: Boolean(state.viewingFriendSteam64) });
}

/* MY RECORDS VIEW (TradingView Charts + 1D/3D/5D/30D/All) */

export function setMlResFilter(val) {
  state.mlFilter.res = val || 'all';
  document.querySelectorAll('#mlResFilterGrp [data-ml-res]').forEach(b => {
    b.classList.toggle('active', b.getAttribute('data-ml-res') === state.mlFilter.res);
  });
  renderMatchListPanel();
}

export function onMatchListFilterChange() {
  state.mlFilter.search = ((document.getElementById('mlSearchInput') || {}).value || '').trim().toLowerCase();
  state.mlFilter.map = (document.getElementById('mlMapFilter') || {}).value || 'all';
  state.mlFilter.date = (document.getElementById('mlDateFilter') || {}).value || 'all';
  renderMatchListPanel();
}

export function renderMatchListPanel() {
  const body = document.getElementById('mlTableBody');
  const pill = document.getElementById('mlCountPill');
  const mapSel = document.getElementById('mlMapFilter');
  if (!body) return;
  const en = state.lang === 'en';
  const all = (typeof extractMyRecords === 'function') ? extractMyRecords() : [];
  // Populate map dropdown options dynamically
  if (mapSel) {
    const maps = Array.from(new Set(all.map(r => r.map).filter(Boolean))).sort();
    const cur = state.mlFilter.map || 'all';
    mapSel.innerHTML = `<option value="all">${en ? 'All Maps' : '全部地圖'}</option>` + maps.map(m => `<option value="${escapeHtml(m)}"${m === cur ? ' selected' : ''}>${escapeHtml(m)}</option>`).join('');
  }
  const now = Date.now();
  const filtered = all.filter(r => {
    if (state.mlFilter.res !== 'all' && r.res !== state.mlFilter.res) return false;
    if (state.mlFilter.map !== 'all' && r.map !== state.mlFilter.map) return false;
    if (state.mlFilter.date !== 'all') {
      const ageDays = (now - r.ts) / 86400000;
      if (state.mlFilter.date === '1d' && ageDays > 1.2) return false;
      if (state.mlFilter.date === '7d' && ageDays > 7.5) return false;
      if (state.mlFilter.date === '30d' && ageDays > 30.5) return false;
    }
    if (state.mlFilter.search) {
      const hay = (r.map + ' ' + r.score + ' ' + formatShortDate(r.date)).toLowerCase();
      if (hay.indexOf(state.mlFilter.search) < 0) return false;
    }
    return true;
  });
  // Mandatory 10 recent matches displayed directly (never 5, never fake!)
  const shown = filtered.slice(0, 10);
  if (pill) pill.textContent = `${shown.length} / ${Math.min(10, all.length || 10)}`;
  if (!shown.length) {
    body.innerHTML = `<tr><td colspan="8" style="text-align:center;color:var(--muted);padding:28px;">${all.length ? (en ? 'No matches match your current filters.' : '沒有符合篩選條件的對局紀錄。') : (en ? 'Waiting for match data... Sync or sign in to view your 10 recent matches.' : '尚未載入對局資料，請先登入或點擊重整同步近期 10 場對局。')}</td></tr>`;
    return;
  }
  body.innerHTML = shown.map(r => {
    const active = r.origIdx === state.currentMatchIndex;
    const rc = r.res === 'W' ? 'res-win' : (r.res === 'L' ? 'res-loss' : 'res-tie');
    const rTxt = r.res === 'W' ? 'WIN' : (r.res === 'L' ? 'LOSS' : 'DRAW');
    const isStub = (!r.map || r.map === 'MAP') && r.score === '0:0' && r.kills === 0 && r.deaths === 0 && r.adr === 0;
    if (isStub) {
      return `<tr class="ml-row${active ? ' active' : ''}" onclick="openMatchDetailView(${r.origIdx})">
      <td><span class="res-tag ${rc}">${rTxt}</span></td>
      <td style="color:var(--muted);">${en ? 'Loading…' : '載入中…'}</td>
      <td style="color:var(--muted);font-family:var(--mono);font-size:11px;">--</td>
      <td class="r num" style="color:var(--muted);">--</td>
      <td class="r num" style="color:var(--muted);">--</td>
      <td class="r num" style="color:var(--muted);">--</td>
      <td class="r num" style="color:var(--muted);">--</td>
      <td class="r"><span class="ml-open-pill">${en ? 'Load ›' : '載入 ›'}</span></td>
    </tr>`;
    }
    return `<tr class="ml-row${active ? ' active' : ''}" onclick="openMatchDetailView(${r.origIdx})">
      <td><span class="res-tag ${rc}">${rTxt}</span></td>
      <td><div class="ml-map-cell">${typeof renderMapIcon === 'function' ? renderMapIcon('de_' + r.map.toLowerCase()) : ''}<span>${escapeHtml(r.map)}</span></div></td>
      <td style="color:var(--muted);font-family:var(--mono);font-size:11px;">${formatShortDate(r.date)}</td>
      <td class="r num">${escapeHtml(r.score)}</td>
      <td class="r num">${r.kills}/${r.deaths}/${r.assists}</td>
      <td class="r num">${r.adr}</td>
      <td class="r num" style="color:${r.rating >= 0 ? 'var(--up-bright)' : 'var(--down)'};">${r.rating >= 0 ? '+' : ''}${r.rating.toFixed(2)}</td>
      <td class="r"><span class="ml-open-pill">${en ? 'Analyze ›' : '詳細分析 ›'}</span></td>
    </tr>`;
  }).join('');
  // Restore previous scroll position
  const sb = document.getElementById('mlScrollBox');
  if (sb && state.mlScrollTop > 0) sb.scrollTop = state.mlScrollTop;
}

export function toggleMatchListCollapse() {
  state.mlCollapsed = !state.mlCollapsed;
  const mlp = document.getElementById('matchListPanel');
  if (mlp) mlp.classList.toggle('ml-collapsed', Boolean(state.mlCollapsed));
  const btn = document.getElementById('btnToggleMlList');
  const en = state.lang === 'en';
  if (btn) btn.textContent = state.mlCollapsed ? (en ? 'Expand 10 Matches' : '展開清單') : (en ? 'Collapse List' : '收合清單');
}

export function openMatchDetailView(origIdx, skipHostLoad) {
  const sb = document.getElementById('mlScrollBox');
  if (sb) state.mlScrollTop = sb.scrollTop;
  let validIdx = false;
  if (typeof origIdx === 'number' && origIdx >= 0 && origIdx < state.matches.length) {
    validIdx = true;
    state.currentMatchIndex = origIdx;
    const sel = document.getElementById('matchSelect');
    if (sel) sel.value = String(origIdx);
    if (typeof updateMatchPickerButton === 'function') updateMatchPickerButton();
  }
  const targetView = state.activeView === 'matches' ? 'matches' : 'match';
  const wasOtherView = state.activeView !== 'match' && state.activeView !== 'matches';
  state.matchSubView = 'detail';
  setMatchDetailTab(state.matchDetailTab || 'overview');
  switchMainView(targetView);
  if (state.matches.length && typeof renderCurrentMatch === 'function') renderCurrentMatch();
  if (!skipHostLoad && validIdx && !(state.inspector && state.inspector.active)) {
    postToHost({ action: 'loadMatchDetails', matchIndex: origIdx, isFriend: Boolean(state.viewingFriendSteam64) });
  }
  if (wasOtherView) {
    const mdp = document.getElementById('matchDetailPanel');
    if (mdp && mdp.scrollIntoView) mdp.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }
}

export function backToMatchList() {
  const mlp = document.getElementById('matchListPanel');
  state.mlCollapsed = false;
  if (mlp) {
    mlp.classList.remove('ml-collapsed');
    if (mlp.scrollIntoView) mlp.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }
  const btn = document.getElementById('btnToggleMlList');
  if (btn) btn.textContent = state.lang === 'en' ? 'Collapse List' : '收合清單';
}

export function stepMatchDetail(delta) {
  if (!state.matches || !state.matches.length) return;
  const next = Math.max(0, Math.min(state.matches.length - 1, state.currentMatchIndex + delta));
  if (next !== state.currentMatchIndex) {
    state.currentMatchIndex = next;
    const sel = document.getElementById('matchSelect');
    if (sel) sel.value = String(next);
    if (typeof updateMatchPickerButton === 'function') updateMatchPickerButton();
    if (typeof renderCurrentMatch === 'function') renderCurrentMatch();
    if (typeof renderMatchListPanel === 'function') renderMatchListPanel();
    if (!(state.inspector && state.inspector.active)) {
      postToHost({ action: 'loadMatchDetails', matchIndex: next, isFriend: Boolean(state.viewingFriendSteam64) });
    }
  }
}
