// Module: player/player-search.js (DAG rank 16)
import { I18N, postToHost, runtime, state } from "../core/dashboard-state.js";
import { escapeHtml, extractProfileRatings, extractSteam64FromAnyInput, getStr, renderPlayerAvatarInner, resolvePlayerAvatarUrl } from "../core/dashboard-utils.js";
import { extractPlayerBans } from "../match/match-player-stats.js";
import { renderCurrentMatch } from "../match/match-overview.js";
import { addPlayerToCompare, openHeadToHeadCompare } from "../compare/compare-init.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const closeInspector = (...args) => callHook("closeInspector", ...args);
const getBlendedExternalData = (...args) => callHook("getBlendedExternalData", ...args);
const openOverallModal = (...args) => callHook("openOverallModal", ...args);
const openPlayerInspector = (...args) => callHook("openPlayerInspector", ...args);
const openPlayerNoteModal = (...args) => callHook("openPlayerNoteModal", ...args);
const renderInspectorHeader = (...args) => callHook("renderInspectorHeader", ...args);
const renderOverallModalContent = (...args) => callHook("renderOverallModalContent", ...args);
const saveSettings = (...args) => callHook("saveSettings", ...args);
const showAppToast = (...args) => callHook("showAppToast", ...args);
const switchMainView = (...args) => callHook("switchMainView", ...args);
const syncSidebarProfileCard = (...args) => callHook("syncSidebarProfileCard", ...args);

export function toggleFriendsPopover(ev) {
  if (ev && ev.stopPropagation) ev.stopPropagation();
  const p = document.getElementById("friendsPopover");
  if (p) p.classList.add("hidden");
  if (state.inspector && state.inspector.active) {
    closeInspector("friends");
    return;
  }
  if (state.activeView === "friends") switchMainView(state.lastMyView || "match");
  else {
    switchMainView("friends");
    refreshFriendsHub();
  }
}

export function loadSavedFriends() {
  if (Array.isArray(state.savedFriends) && state.savedFriends.length) return;
  try {
    const legacy = JSON.parse(localStorage.getItem("leetify_friends_v1") || "[]");
    if (Array.isArray(legacy) && legacy.length) state.savedFriends = legacy;
  } catch(e) {}
}

export function persistSavedFriends() {
  try { localStorage.setItem("leetify_friends_v1", JSON.stringify(state.savedFriends)); } catch(e) {}
  saveSettings();
}

/* F3: Custom Player Tag & Note Modal */

export function openExternalSource(source, sid) {
  if (!sid) return;
  let url = "";
  let split = true;
  if (source === "csstat") url = "https://csst.at/profile/" + sid;
  else if (source === "cstracker") url = "https://cstracker.gg/players/" + sid;
  else if (source === "scope") url = "https://app.scope.gg/profile/" + sid;
  else if (source === "leetify") url = "https://leetify.com/app/profile/" + sid;
  else if (source === "steam") { url = "https://steamcommunity.com/profiles/" + sid; split = false; }
  if (url) postToHost({ action: "openWeb", url, split5050: split });
}

export function renderExternalSourceButtonsHtml(sid, showLeetify) {
  if (!sid) return "";
  const prof = state.profiles[sid];
  const ext = (prof && prof.extSources) || {};
  const okV2 = d => Boolean(d && typeof d === "object" && Number(d.v || 0) >= 2);
  const s = escapeHtml(sid);
  return `<div class="ext-src-row">
    ${showLeetify ? `<button type="button" class="ext-src-btn" onclick="event.stopPropagation();openExternalSource('leetify','${s}')">Leetify</button>` : ""}
    <button type="button" class="ext-src-btn${okV2(ext.csstat) ? ' has-data' : ''}" title="https://csst.at/profile/${s}" onclick="event.stopPropagation();openExternalSource('csstat','${s}')">csst.at${okV2(ext.csstat) ? ' ✓' : ''}</button>
    <button type="button" class="ext-src-btn${okV2(ext.cstracker) ? ' has-data' : ''}" title="https://cstracker.gg/players/${s}" onclick="event.stopPropagation();openExternalSource('cstracker','${s}')">CSTracker${okV2(ext.cstracker) ? ' ✓' : ''}</button>
    <button type="button" class="ext-src-btn${okV2(ext.scope) ? ' has-data' : ''}" title="https://app.scope.gg/profile/${s}" onclick="event.stopPropagation();openExternalSource('scope','${s}')">SCOPE.GG${okV2(ext.scope) ? ' ✓' : ''}</button>
  </div>`;
}

export function isSavedFriend(sid) {
  return Boolean(sid && (state.savedFriends || []).some(x => x.sid === sid));
}

export function addSavedFriend(sid, name) {
  if (!sid || sid === state.steam64) return false;
  const dName = resolveFriendDisplayName(sid, name || ("Player " + sid.slice(-4)));
  if (!isSavedFriend(sid)) {
    state.savedFriends.unshift({ sid, name: dName });
    persistSavedFriends();
    showAppToast((state.lang === "en" ? "Added to Friends: " : "已加入好友：") + dName, 2200);
  }
  refreshFriendDependentUI();
  return true;
}

export function removeSavedFriend(sid) {
  if (!sid) return;
  const target = (state.savedFriends || []).find(x => x.sid === sid);
  state.savedFriends = (state.savedFriends || []).filter(x => x.sid !== sid);
  persistSavedFriends();
  showAppToast((state.lang === "en" ? "Removed from Friends: " : "已移除好友：") + ((target && target.name) || sid.slice(-6)), 2000);
  refreshFriendDependentUI();
}

export function toggleSavedFriend(sid, name, ev) {
  if (ev && ev.stopPropagation) ev.stopPropagation();
  if (!sid || sid === state.steam64) return;
  if (isSavedFriend(sid)) removeSavedFriend(sid);
  else addSavedFriend(sid, name);
}

export function recordRecentLookup(sid, name) {
  if (!sid || sid === state.steam64) return;
  const dName = resolveFriendDisplayName(sid, name || ("Player " + sid.slice(-4)));
  const next = [{ sid, name: dName, ts: Date.now() }].concat((state.recentLookups || []).filter(x => x.sid !== sid));
  state.recentLookups = next.slice(0, 10);
  saveSettings();
}

export function clearRecentLookups() {
  state.recentLookups = [];
  saveSettings();
  if (state.activeView === "friends") renderFriendsHub();
  renderGlobalSearchMenu();
}

export function refreshFriendDependentUI() {
  renderFriendsList();
  if (state.inspector && state.inspector.active) renderInspectorHeader();
  if (state.activeView === "friends") renderFriendsHub();
  if (state.matches && state.matches.length) renderCurrentMatch();
  if (state.activeView === "profile" && state.overallTargetSid && state.profiles[state.overallTargetSid]) {
    renderOverallModalContent({ steam64: state.overallTargetSid, profile: state.profiles[state.overallTargetSid] });
  }
  const gm = document.getElementById("globalSearchMenu");
  if (gm && !gm.classList.contains("hidden")) renderGlobalSearchMenu();
}

/* U1: Global Player Search Bar */

export function updateGlobalSearchMyAcct() {
  const nmEl = document.getElementById("gsMyName");
  const avEl = document.getElementById("gsMyAvatar");
  const myName = state.userName || (state.lang === "en" ? "My Account" : "我的帳號");
  const myProf = state.steam64 ? state.profiles[state.steam64] : null;
  const avUrl = resolvePlayerAvatarUrl(myProf);
  if (nmEl) nmEl.textContent = myName;
  if (avEl) avEl.innerHTML = renderPlayerAvatarInner(avUrl, myName, state.steam64 || "me", 10);
  if (typeof syncSidebarProfileCard === "function") syncSidebarProfileCard();
}

export function openGlobalSearchMenu() {
  const m = document.getElementById("globalSearchMenu");
  if (!m) return;
  renderGlobalSearchMenu();
  m.classList.remove("hidden");
}

export function closeGlobalSearchMenu() {
  if (state.activeView === "search") return;
  const m = document.getElementById("globalSearchMenu");
  if (m) m.classList.add("hidden");
}

export function debouncedGlobalSearch() {
  state.gsActiveIdx = -1;
  if (runtime.gsDebounceTimer) clearTimeout(runtime.gsDebounceTimer);
  runtime.gsDebounceTimer = setTimeout(() => {
    renderGlobalSearchMenu();
    const m = document.getElementById("globalSearchMenu");
    if (m) m.classList.remove("hidden");
  }, 180);
}

export function handleGlobalSearchKeydown(ev) {
  const m = document.getElementById("globalSearchMenu");
  if (ev.key === "Escape") {
    closeGlobalSearchMenu();
    return;
  }
  const rows = m && !m.classList.contains("hidden") ? Array.from(m.querySelectorAll(".gs-item[data-gs-sid]")) : [];
  if (ev.key === "ArrowDown" && rows.length) {
    ev.preventDefault();
    state.gsActiveIdx = Math.min(rows.length - 1, (state.gsActiveIdx || -1) + 1);
    rows.forEach((r, i) => r.classList.toggle("kb-active", i === state.gsActiveIdx));
    rows[state.gsActiveIdx].scrollIntoView({ block: "nearest" });
    return;
  }
  if (ev.key === "ArrowUp" && rows.length) {
    ev.preventDefault();
    state.gsActiveIdx = Math.max(0, (state.gsActiveIdx <= 0 ? 0 : state.gsActiveIdx - 1));
    rows.forEach((r, i) => r.classList.toggle("kb-active", i === state.gsActiveIdx));
    rows[state.gsActiveIdx].scrollIntoView({ block: "nearest" });
    return;
  }
  if (ev.key === "Enter") {
    if (state.gsActiveIdx >= 0 && rows[state.gsActiveIdx]) {
      ev.preventDefault();
      rows[state.gsActiveIdx].click();
    } else {
      submitGlobalSearch(false);
    }
  }
}

export function renderGlobalSearchMenu() {
  const m = document.getElementById("globalSearchMenu");
  if (!m) return;
  const en = state.lang === "en";
  const q = ((document.getElementById("globalSearchInput") || {}).value || "").trim().toLowerCase();
  const sidMatch = extractSteam64FromAnyInput(q);
  const items = [];
  const buildRow = (sid, rawName, isFriendRow, secTag) => {
    const dName = resolveFriendDisplayName(sid, rawName || ("Player " + sid.slice(-4)));
    const safeN = escapeHtml(dName).replace(/\\/g, "\\\\").replace(/'/g, "\\'").replace(/"/g, "&quot;");
    const prof = state.profiles[sid] || null;
    const avUrl = resolvePlayerAvatarUrl(prof);
    const blend = prof ? getBlendedExternalData(prof, sid) : null;
    const premTxt = (blend && blend.blendedPremier > 0) ? ("P " + blend.blendedPremier.toLocaleString("en-US")) : ((blend && blend.blendedFaceit > 0) ? ("FC Lv" + blend.blendedFaceit) : "");
    const srcLabel = prof && !prof._private ? (en ? "Cached" : "已快取") : (en ? "Lookup" : "可查詢");
    const srcOk = Boolean(prof && !prof._private);
    const isF = isSavedFriend(sid);
    return `<div class="gs-item" data-gs-sid="${escapeHtml(sid)}" onclick="closeGlobalSearchMenu();openPlayerInspector('${sid}','${safeN}','profile')">
      <div class="gs-item-main" style="display:flex;align-items:center;gap:8px;min-width:0;">
        <div class="gs-item-avatar">${renderPlayerAvatarInner(avUrl, dName, sid, 11)}</div>
        <div style="min-width:0;">
          <div class="gs-item-name no-i18n">${escapeHtml(dName)}</div>
          <div class="gs-item-badges">
            <span class="gs-item-sub">${sid.slice(-8)}</span>
            ${premTxt ? `<span class="gs-src-badge">${escapeHtml(premTxt)}</span>` : ""}
            <span class="gs-src-badge${srcOk ? ' ok' : ''}">${srcLabel}</span>
          </div>
        </div>
      </div>
      <div class="gs-act-row">
        <button type="button" class="gs-vs-btn" title="${en ? 'Add to 1v1 Compare' : '加入 1v1 對比'}" onclick="event.stopPropagation();closeGlobalSearchMenu();addPlayerToCompare('${sid}','${safeN}')">VS</button>
        <button type="button" class="gs-star-btn${isF ? ' is-friend' : ''}" onclick="toggleSavedFriend('${sid}','${safeN}',event)">${isF ? '★' : '☆'}</button>
      </div>
    </div>`;
  };
  if (sidMatch && sidMatch !== state.steam64) {
    items.push(`<div class="gs-sec-hdr"><span>${en ? 'Direct Match' : '直接查詢'}</span></div>`);
    items.push(buildRow(sidMatch, "Player " + sidMatch.slice(-4), isSavedFriend(sidMatch), "direct"));
  }
  const matchesQ = (sid, name) => !q || String(name || "").toLowerCase().indexOf(q) >= 0 || String(sid || "").indexOf(q) >= 0;
  const fRows = (state.savedFriends || []).filter(f => matchesQ(f.sid, resolveFriendDisplayName(f.sid, f.name))).slice(0, 6);
  if (fRows.length) {
    items.push(`<div class="gs-sec-hdr"><span>${en ? 'Friends' : '我的好友'}</span></div>`);
    fRows.forEach(f => items.push(buildRow(f.sid, f.name, true, "friend")));
  }
  const rRows = (state.recentLookups || []).filter(r => !isSavedFriend(r.sid) && matchesQ(r.sid, resolveFriendDisplayName(r.sid, r.name))).slice(0, 6);
  if (rRows.length) {
    items.push(`<div class="gs-sec-hdr"><span>${en ? 'Recent Lookups' : '最近查詢'}</span><button type="button" class="p-inspect-btn" onclick="event.stopPropagation();clearRecentLookups()">${en ? 'Clear' : '清除'}</button></div>`);
    rRows.forEach(r => items.push(buildRow(r.sid, r.name, false, "recent")));
  }
  if (q && !sidMatch && state.lastMatchRoster && state.lastMatchRoster.length) {
    const mRows = state.lastMatchRoster.filter(p => p.sid !== state.steam64 && !isSavedFriend(p.sid) && matchesQ(p.sid, p.name)).slice(0, 5);
    if (mRows.length) {
      items.push(`<div class="gs-sec-hdr"><span>${en ? 'Match Players' : '對局玩家'}</span></div>`);
      mRows.forEach(p => items.push(buildRow(p.sid, p.name, false, "roster")));
    }
  }
  m.innerHTML = items.length ? items.join("") : `<div style="padding:12px;text-align:center;color:var(--muted);font-size:11px;">${q ? (en ? 'No matching players found. Paste a Steam64 or profile URL.' : '找不到相符玩家，請貼上 Steam64 或個人檔案網址。') : (en ? 'Paste Steam64, Leetify, csst.at, CSTracker, or SCOPE.GG link' : '貼上 Steam64、Leetify / csst.at / CSTracker / SCOPE.GG 連結')}</div>`;
}

export function submitGlobalSearch(addAsFriend) {
  const inp = document.getElementById("globalSearchInput");
  if (!inp) return;
  const raw = (inp.value || "").trim();
  let sid = extractSteam64FromAnyInput(raw);
  let name = "";
  if (!sid && raw) {
    const low = raw.toLowerCase();
    const cand = (state.savedFriends || []).concat(state.recentLookups || []).concat(state.lastMatchRoster || [])
      .find(x => x && x.name && x.name.toLowerCase().indexOf(low) >= 0);
    if (cand) { sid = cand.sid; name = cand.name; }
  }
  if (!sid) {
    inp.style.borderColor = "var(--down)";
    showAppToast(state.lang === "en" ? "Please enter a valid Steam64 or profile URL" : "請輸入有效的 Steam64 或個人檔案網址", 2400);
    return;
  }
  inp.style.borderColor = "";
  const dName = resolveFriendDisplayName(sid, name || ("Player " + sid.slice(-4)));
  inp.value = "";
  closeGlobalSearchMenu();
  if (addAsFriend) {
    if (sid === state.steam64) { showAppToast(state.lang === "en" ? "Cannot add yourself as a friend" : "無法將自己加為好友", 2000); return; }
    addSavedFriend(sid, dName);
  } else {
    openPlayerInspector(sid, dName, "profile");
  }
}

/* A2 + U7: Full-Screen Player Inspector Controller (100% Isolated From My Account) */

export function refreshFriendsHub() {
  const sids = (state.savedFriends || []).map(f => f.sid).filter(Boolean);
  if (sids.length) postToHost({ action: "loadFriendsSummary", steam64s: sids });
  renderFriendsHub();
}

export function fhLookupPlayer() {
  const inp = document.getElementById("fhSteamInput");
  if (!inp) return;
  const sid = extractSteam64FromAnyInput(inp.value || "");
  if (!sid) { inp.style.borderColor = "var(--down)"; return; }
  inp.style.borderColor = "";
  const dName = resolveFriendDisplayName(sid, "Player " + sid.slice(-4));
  inp.value = "";
  openPlayerInspector(sid, dName, "profile");
}

export function fhAddFriend() {
  const inp = document.getElementById("fhSteamInput");
  if (!inp) return;
  const sid = extractSteam64FromAnyInput(inp.value || "");
  if (!sid) { inp.style.borderColor = "var(--down)"; return; }
  inp.style.borderColor = "";
  if (sid === state.steam64) { showAppToast(state.lang === "en" ? "Cannot add yourself as a friend" : "無法將自己加為好友", 2000); return; }
  const dName = resolveFriendDisplayName(sid, "Player " + sid.slice(-4));
  inp.value = "";
  addSavedFriend(sid, dName);
  postToHost({ action: "loadFriendsSummary", steam64s: [sid] });
}

export function renderFriendsHub() {
  const grid = document.getElementById("fhSavedGrid");
  if (!grid) return;
  const en = state.lang === "en";
  const filterQ = ((document.getElementById("fhFilterInput") || {}).value || "").trim().toLowerCase();
  const friends = state.savedFriends || [];
  const cntEl = document.getElementById("fhCountBadge");
  if (cntEl) cntEl.textContent = friends.length + (en ? " FRIENDS" : " 位好友");
  const metaEl = document.getElementById("fhSavedMeta");
  if (metaEl) metaEl.textContent = friends.length ? `${friends.length} ${en ? 'saved' : '位已儲存'}` : "";

  const filtered = friends.filter(f => {
    if (!filterQ) return true;
    const dName = resolveFriendDisplayName(f.sid, f.name).toLowerCase();
    const pn = (state.playerNotes && state.playerNotes[f.sid]) || {};
    return dName.indexOf(filterQ) >= 0 || f.sid.indexOf(filterQ) >= 0 || String(pn.tag || "").toLowerCase().indexOf(filterQ) >= 0;
  });

  if (!filtered.length) {
    grid.innerHTML = `<div class="fh-empty" style="grid-column:1/-1;">${friends.length ? (en ? 'No friends match your filter.' : '沒有符合篩選條件的好友。') : (en ? 'No saved friends yet. Paste a Steam64/URL above or click ☆ on any player card to add manually.' : '尚未手動加入任何好友。可在上方貼上 Steam64 / 網址按「加入我的好友」，或在對局玩家卡按 ☆ 加入。')}</div>`;
  } else {
    grid.innerHTML = filtered.map(f => {
      const sid = f.sid;
      const dName = resolveFriendDisplayName(sid, f.name);
      const safeN = escapeHtml(dName).replace(/\\/g, "\\\\").replace(/'/g, "\\'").replace(/"/g, "&quot;");
      const prof = state.profiles[sid] || null;
      const blend = getBlendedExternalData(prof, sid);
      const avUrl = resolvePlayerAvatarUrl(prof);
      const pr = prof ? extractProfileRatings(prof) : { aim: 0, util: 0, pos: 0 };
      const prem = blend.blendedPremier;
      const fc = blend.blendedFaceit;
      const lr = blend.leetifyRating;
      const wr = blend.winRate;
      const ban = extractPlayerBans(prof);
      const pNote = (state.playerNotes && state.playerNotes[sid]) || null;
      return `<div class="fh-card">
        <div class="fh-card-head">
          <div class="fh-avatar" onclick="openPlayerInspector('${escapeHtml(sid)}','${safeN}','profile')">${renderPlayerAvatarInner(avUrl, dName, sid, 15)}</div>
          <div style="min-width:0;flex:1;">
            <div class="fh-name no-i18n" onclick="openPlayerInspector('${escapeHtml(sid)}','${safeN}','profile')">${escapeHtml(dName)}</div>
            <div style="display:flex;align-items:center;gap:4px;flex-wrap:wrap;margin-top:2px;">
              <span class="num" style="font-size:10px;color:var(--muted);">${sid.slice(-8)}</span>
              ${blend.extCount > 0 ? `<span class="mix-pill" title="${escapeHtml(blend.extNames.join(', '))}">${blend.totalSources}${en?'x':'源'}</span>` : ''}
              ${ban.banned ? `<span class="ban-pill">BAN</span>` : ''}
              ${pNote && pNote.tag ? `<span class="note-pill" onclick="openPlayerNoteModal('${escapeHtml(sid)}','${safeN}')">🏷️ ${escapeHtml(pNote.tag)}</span>` : ''}
            </div>
          </div>
          <button type="button" class="p-inspect-btn" title="${en ? 'Remove Friend' : '移除好友'}" onclick="removeSavedFriend('${escapeHtml(sid)}')">✕</button>
        </div>
        <div class="fh-stats">
          <div class="fh-stat-cell"><div class="fh-stat-val">${prem ? (prem/1000).toFixed(1)+'k' : '--'}</div><div class="fh-stat-lbl">PREMIER</div></div>
          <div class="fh-stat-cell"><div class="fh-stat-val">${fc ? 'L'+fc : '--'}</div><div class="fh-stat-lbl">FACEIT</div></div>
          <div class="fh-stat-cell"><div class="fh-stat-val" style="color:${lr===null?'var(--muted)':(lr>=0?'var(--up-bright)':'var(--down)')};">${lr!==null?(lr>=0?'+':'')+lr.toFixed(2):'--'}</div><div class="fh-stat-lbl">RATING</div></div>
          <div class="fh-stat-cell"><div class="fh-stat-val">${wr!==null?wr+'%':(pr.aim>0?'A'+pr.aim:'--')}</div><div class="fh-stat-lbl">${wr!==null?'WIN%':'AIM'}</div></div>
        </div>
        ${renderExternalSourceButtonsHtml(sid, false)}
        <div class="fh-card-actions">
          <button type="button" class="p-inspect-btn" onclick="openPlayerInspector('${escapeHtml(sid)}','${safeN}','match')">${en ? 'Matches' : '對局'}</button>
          <button type="button" class="p-inspect-btn" onclick="openPlayerInspector('${escapeHtml(sid)}','${safeN}','profile')">${en ? 'Profile' : '個人檔案'}</button>
          <button type="button" class="p-inspect-btn" onclick="openPlayerInspector('${escapeHtml(sid)}','${safeN}','records')">${en ? 'Records' : '表現紀錄'}</button>
          <button type="button" class="p-inspect-btn" onclick="openHeadToHeadCompare('${escapeHtml(sid)}')">VS</button>
          <button type="button" class="p-inspect-btn" onclick="openPlayerNoteModal('${escapeHtml(sid)}','${safeN}')">🏷️</button>
        </div>
      </div>`;
    }).join("");
  }

  const recBox = document.getElementById("fhRecentBox");
  if (recBox) {
    const rec = (state.recentLookups || []).filter(r => r && r.sid && r.sid !== state.steam64 && !isSavedFriend(r.sid));
    recBox.innerHTML = rec.length ? rec.map(r => {
      const dName = resolveFriendDisplayName(r.sid, r.name);
      const safeN = escapeHtml(dName).replace(/\\/g, "\\\\").replace(/'/g, "\\'").replace(/"/g, "&quot;");
      return `<div class="fh-chip-card">
        <div style="min-width:0;cursor:pointer;" onclick="openPlayerInspector('${escapeHtml(r.sid)}','${safeN}','profile')">
          <div class="gs-item-name no-i18n">${escapeHtml(dName)}</div>
          <div class="gs-item-sub">${r.sid.slice(-8)}</div>
        </div>
        <div style="display:flex;gap:4px;">
          <button type="button" class="gs-star-btn" title="${en ? 'Add Friend' : '加好友'}" onclick="toggleSavedFriend('${escapeHtml(r.sid)}','${safeN}',event)">☆</button>
        </div>
      </div>`;
    }).join("") : `<div style="color:var(--muted);font-size:11px;padding:6px 2px;">${en ? 'No recent lookups.' : '尚無最近查詢紀錄。'}</div>`;
  }

  const tmBox = document.getElementById("fhTeammatesBox");
  if (tmBox) {
    const myProf = state.steam64 ? state.profiles[state.steam64] : null;
    const tms = myProf ? (Array.isArray(myProf.recent_teammates) ? myProf.recent_teammates : (Array.isArray(myProf.teammates) ? myProf.teammates : [])) : [];
    const sug = [];
    tms.forEach(tm => {
      const sid = getStr(tm, ["steam64_id","steam64Id","id"], "");
      if (sid && sid !== state.steam64 && !isSavedFriend(sid) && !sug.some(x => x.sid === sid)) {
        sug.push({ sid, name: getStr(tm, ["name","username"], sid.slice(-6)) });
      }
    });
    tmBox.innerHTML = sug.length ? sug.slice(0, 12).map(tm => {
      const dName = resolveFriendDisplayName(tm.sid, tm.name);
      const safeN = escapeHtml(dName).replace(/\\/g, "\\\\").replace(/'/g, "\\'").replace(/"/g, "&quot;");
      return `<div class="fh-chip-card">
        <div style="min-width:0;cursor:pointer;" onclick="openPlayerInspector('${escapeHtml(tm.sid)}','${safeN}','profile')">
          <div class="gs-item-name no-i18n">${escapeHtml(dName)}</div>
          <div class="gs-item-sub">${tm.sid.slice(-8)}</div>
        </div>
        <button type="button" class="gs-star-btn" title="${en ? 'Add Friend' : '加好友'}" onclick="toggleSavedFriend('${escapeHtml(tm.sid)}','${safeN}',event)">☆</button>
      </div>`;
    }).join("") : `<div style="color:var(--muted);font-size:11px;padding:6px 2px;">${en ? 'No additional teammate suggestions.' : '暫無其他近期隊友推薦。'}</div>`;
  }
}

/* U2: Expandable Player Card Drawer Toggle */

export function addCustomFriend() {
  const inp = document.getElementById("fpSteamInput");
  if (!inp) return;
  const sid = extractSteam64FromAnyInput(inp.value || "");
  if (!sid) { inp.style.borderColor = "var(--down)"; return; }
  inp.style.borderColor = "";
  const name = resolveFriendDisplayName(sid, "Player " + sid.slice(-4));
  inp.value = "";
  openPlayerInspector(sid, name, "profile");
}

export function renderFriendsList() {
  const box = document.getElementById("fpList");
  if (!box) return;
  const en = state.lang === "en";
  const list = [...(state.savedFriends || [])];
  const rows = [];
  list.forEach(f => {
    const dName = resolveFriendDisplayName(f.sid, f.name);
    const safeF = escapeHtml(dName).replace(/\\/g, "\\\\").replace(/'/g, "\\'").replace(/"/g, "&quot;");
    rows.push(`<div class="fp-item" onclick="openPlayerInspector('${f.sid}','${safeF}','profile')">
      <div style="min-width:0;">
        <div class="fp-item-name no-i18n">${escapeHtml(dName)}</div>
        <div class="fp-item-sub">${f.sid.slice(-8)}</div>
      </div>
      <div class="fp-item-actions">
        <button type="button" class="p-inspect-btn" onclick="event.stopPropagation();openPlayerInspector('${f.sid}','${safeF}','match')">${en ? 'Match' : '對局'}</button>
        <button type="button" class="p-inspect-btn" onclick="event.stopPropagation();openPlayerInspector('${f.sid}','${safeF}','profile')">${en ? 'Profile' : '個人'}</button>
        <button type="button" class="p-inspect-btn" onclick="event.stopPropagation();removeSavedFriend('${f.sid}')">✕</button>
      </div>
    </div>`);
  });
  box.innerHTML = rows.length ? rows.join("") : `<div style="color:var(--muted);text-align:center;padding:10px;">${en ? 'No saved friends yet' : '尚未手動加入好友'}</div>`;
}

export function viewFriendMatches(sid, name) {
  if (!sid || sid === state.steam64) { closeInspector("match"); return; }
  openPlayerInspector(sid, name, "match");
}

export function viewFriendProfile(sid, name) {
  if (!sid || sid === state.steam64) { closeInspector("profile"); return; }
  openPlayerInspector(sid, name, "profile");
}

export function openPlayerRecords(sid, name) {
  if (!sid || sid === state.steam64) { closeInspector("records"); return; }
  openPlayerInspector(sid, name, "records");
}

export function resolveFriendDisplayName(sid, fallbackName) {
  const isRawSid = s => !s || /^7656\d{13}$/.test(String(s).trim()) || /^Player\s+\d{4}$/.test(String(s).trim());
  if (sid && state.profiles[sid]) {
    const pn = getStr(state.profiles[sid], ["name", "username", "steam_name"], "");
    if (!isRawSid(pn)) return pn;
  }
  if (!isRawSid(fallbackName)) return fallbackName;
  if (sid) {
    const sf = (state.savedFriends || []).find(x => x.sid === sid);
    if (sf && !isRawSid(sf.name)) return sf.name;
    const lr = (state.lastMatchRoster || []).find(x => x.sid === sid);
    if (lr && !isRawSid(lr.name)) return lr.name;
    for (let i = 0; i < (state.matches || []).length; i++) {
      const st = (state.matches[i].stats || state.matches[i].player_stats || []).find(p => getStr(p, ["steam64_id", "steam64Id", "steam_id", "id"], "") === sid);
      if (st) {
        const mn = getStr(st, ["name", "username"], "");
        if (!isRawSid(mn)) return mn;
      }
    }
  }
  return fallbackName || sid || "PLAYER";
}

export function returnToMyMatches() {
  const keepView = state.activeView || "match";
  state.viewingFriendSteam64 = "";
  state.viewingFriendName = "";
  state.friendMatchesSharedOnly = false;
  updateFriendBanner();
  updateSharedNoticeBar();
  const fp = document.getElementById("friendsPopover");
  if (fp) fp.classList.add("hidden");
  postToHost({ action: "exitFriendView" });
  if (keepView === "profile") openOverallModal(state.steam64);
}

export function updateSharedNoticeBar() {
  const bar = document.getElementById("sharedNoticeBar");
  if (!bar) return;
  if (state.viewingFriendSteam64 && state.friendMatchesSharedOnly && state.matches.length > 0) {
    const cnt = state.matches.length;
    bar.textContent = state.lang === "en"
      ? ("This player's Leetify history is private or unregistered — showing " + cnt + " shared cached match(es).")
      : ("此玩家未公開 Leetify 歷史對局，目前顯示本機快取中與你同場的 " + cnt + " 場對局。");
    bar.classList.remove("hidden");
  } else {
    bar.classList.add("hidden");
  }
}

export function updateFriendBanner() {
  const dName = state.viewingFriendSteam64
    ? resolveFriendDisplayName(state.viewingFriendSteam64, state.viewingFriendName)
    : "";
  if (dName) state.viewingFriendName = dName;
  [["activeFriendChip", "activeFriendChipTxt"], ["pvFriendChip", "pvFriendChipTxt"], ["rvFriendChip", "rvFriendChipTxt"]].forEach(([cId, tId]) => {
    const chip = document.getElementById(cId);
    const chipTxt = document.getElementById(tId);
    if (!chip || !chipTxt) return;
    if (state.viewingFriendSteam64 && dName) {
      chipTxt.textContent = dName;
      chip.classList.remove("hidden");
    } else {
      chip.classList.add("hidden");
    }
  });
  const scope = document.getElementById("ovScopeBadge");
  if (scope) {
    const en = state.lang === "en";
    scope.textContent = state.viewingFriendSteam64 && state.overallTargetSid === state.viewingFriendSteam64
      ? (en ? "FRIEND PROFILE" : "好友個人檔案")
      : (en ? "MY PROFILE" : "我的個人檔案");
  }
}
