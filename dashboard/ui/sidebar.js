// Module: ui/sidebar.js (DAG rank 22)
import { state } from "../core/dashboard-state.js";
import { renderPlayerAvatarInner, resolvePlayerAvatarUrl } from "../core/dashboard-utils.js";
import { extractMyRecords } from "../match/match-utility-analysis.js";
import { isSavedFriend } from "../player/player-search.js";

export function toggleSidebar() { /* hover-driven sidebar; kept as no-op for legacy callers */ }

export function syncSidebarProfileCard() {
  const avEl = document.getElementById('lsbProfAvatar');
  const nmEl = document.getElementById('lsbProfName');
  const idEl = document.getElementById('lsbProfId');
  const en = typeof state !== 'undefined' && state.lang === 'en';
  const sid = (typeof state !== 'undefined' && state.steam64) ? state.steam64 : '';
  const myProf = (sid && state.profiles) ? state.profiles[sid] : null;
  const fullName = (myProf && myProf.name) || (typeof state !== 'undefined' && state.userName) || (en ? 'My Account' : '我的帳號');
  const avUrl = (typeof resolvePlayerAvatarUrl === 'function' && myProf) ? resolvePlayerAvatarUrl(myProf) : '';
  if (nmEl) nmEl.textContent = fullName;
  if (idEl) idEl.textContent = sid || (en ? 'Not Signed In' : '尚未登入');
  if (avEl && typeof renderPlayerAvatarInner === 'function') {
    avEl.innerHTML = renderPlayerAvatarInner(avUrl, fullName, sid || 'me', 16);
  }
}

export function syncSideNavLabels() {
  const en = typeof state !== 'undefined' && state.lang === 'en';
  const hp = document.querySelector('[data-nav-home-pill="1"]');
  if (hp) hp.textContent = en ? 'HOME' : '首頁';
  syncSidebarProfileCard();
  const insp = typeof state !== 'undefined' && state.inspector && state.inspector.active;
  const chip = document.getElementById('lsbInspChip');
  const tag = document.getElementById('lsbInspTag');
  const nm = document.getElementById('lsbInspName');
  if (chip) chip.classList.toggle('hidden', !insp);
  if (insp) {
    const isF = typeof isSavedFriend === 'function' && isSavedFriend(state.inspector.sid);
    if (tag) tag.textContent = isF ? (en ? 'FRIEND' : '★好友') : (en ? 'INSPECT' : '檢視中');
    if (nm) nm.textContent = state.inspector.name || state.inspector.sid;
  }
  const homeLbl = document.querySelector('[data-nav-lbl="home"]');
  if (homeLbl) homeLbl.textContent = en ? 'Back to My' : '返回我的';
  // Mirror streak badge into sidebar AI Coaching pill
  const pill = document.getElementById('lsbCoachPill');
  if (pill && typeof extractMyRecords === 'function') {
    const rows = extractMyRecords().filter(r => r.res === 'W' || r.res === 'L');
    let ls = 0; for (let i = 0; i < rows.length; i++) { if (rows[i].res === 'L') ls++; else break; }
    const l10 = rows.slice(0, 10);
    const wr10 = l10.length ? Math.round((l10.filter(r => r.res === 'W').length / l10.length) * 100) : 50;
    pill.classList.remove('bad', 'good', 'hidden');
    if (ls >= 2) { pill.textContent = '-' + ls + 'L'; pill.classList.add('bad'); }
    else if (l10.length >= 4 && wr10 < 45) { pill.textContent = wr10 + '%'; pill.classList.add('bad'); }
    else if (l10.length >= 4 && wr10 >= 58) { pill.textContent = wr10 + '%'; pill.classList.add('good'); }
    else { pill.classList.add('hidden'); }
  }
  document.documentElement.classList.remove('sidebar-collapsed');
}

export function syncSideNavActive() {
  syncSideNavLabels();
  const setM = document.getElementById('settingsModal');
  const fv = document.getElementById('friendsView');
  const pv = document.getElementById('profileView');
  const rv = document.getElementById('recordsView');
  const dv = document.getElementById('diagnosticView');
  const cv = document.getElementById('compareView');
  const sv = document.getElementById('searchView');
  let active = 'match';
  if (setM && !setM.classList.contains('hidden')) active = 'settings';
  else if (sv && !sv.classList.contains('hidden')) active = 'search';
  else if (cv && !cv.classList.contains('hidden')) active = 'compare';
  else if (dv && !dv.classList.contains('hidden')) active = 'diagnostic';
  else if (typeof state !== 'undefined' && state.inspector && state.inspector.active) {
    if (state.inspector.subTab === 'profile' && state.overallTab === 'compare') active = 'compare';
    else active = state.inspector.subTab || 'profile';
  }
  else if (fv && !fv.classList.contains('hidden')) active = 'friends';
  else if (pv && !pv.classList.contains('hidden')) active = 'profile';
  else if (rv && !rv.classList.contains('hidden')) active = 'records';
  else if (typeof state !== 'undefined' && state.activeView === 'matches') active = 'matches';
  document.querySelectorAll('#leftSidebar [data-nav]').forEach(b => {
    b.classList.toggle('active', b.getAttribute('data-nav') === active);
  });
}

let sideNavObserverStarted = false;
export function initSideNavObserver() {
  if (sideNavObserverStarted) return;
  sideNavObserverStarted = true;
  const obs = new MutationObserver(() => syncSideNavActive());
  ["settingsModal", "profileView", "friendsView", "recordsView", "diagnosticView", "compareView", "searchView", "matchListPanel", "matchDetailPanel", "inspectorBar"].forEach(id => {
    const el = document.getElementById(id);
    if (el) obs.observe(el, { attributes: true, attributeFilter: ["class"] });
  });
  setTimeout(() => syncSideNavActive(), 80);
}
