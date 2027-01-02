// Module: player/player-profile.js (DAG rank 17)
import { I18N, PERSONAL_AU_WEIGHT, postToHost, runtime, state, syncActiveContext } from "../core/dashboard-state.js";
import { blendExternalDataPure, estimateSkillRankPure } from "../core/rank-engine.js";
import { compToPrem, copySteam64, cs2RankName, eloToFaceitLevel, escapeHtml, extractProfileRatings, fcToComp, formatShortDate, getNum, getPeakRanks, getRecent20AU, getStr, hexToRgb, normalizeRating, normOfficialAU, openSteamProfile, parseMatchDate, premierTier, premToComp, premToFaceit, ratingTier, renderFaceitIcon, renderMapIcon, renderPlayerAvatarInner, renderPremierBadge, resolvePlayerAvatarUrl, roundRectPath, statColor, translateDomToEnglish } from "../core/dashboard-utils.js";
import { computeMatchOpScores, extractPlayerBans, parsePlayerStats } from "../match/match-player-stats.js";
import { computePlayerMatchTelemetry } from "../match/match-utility-analysis.js";
import { computeMapVetoAdvice, renderMapVetoHtml, shareCurrentMatchPng } from "../match/match-team-analysis.js";
import { populateMatchSelect } from "../match/match-list.js";
import { renderCurrentMatch } from "../match/match-overview.js";
import { extractCompareVector } from "../compare/compare-data.js";
import { buildComparePaneHtml, openHeadToHeadCompare, renderComparePaneDom } from "../compare/compare-init.js";
import { getActiveRankBench } from "../coaching/coaching-analysis.js";
import { renderCoachingCardHtml, renderDiagnosticView } from "../coaching/coaching-recommendations.js";
import { closeGlobalSearchMenu, isSavedFriend, openExternalSource, recordRecentLookup, renderExternalSourceButtonsHtml, renderFriendsHub, resolveFriendDisplayName, toggleSavedFriend, updateFriendBanner, updateSharedNoticeBar, viewFriendProfile } from "../player/player-search.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const applyLanguageUI = (...args) => callHook("applyLanguageUI", ...args);
const drawTvChart = (...args) => callHook("drawTvChart", ...args);
const openPlayerNoteModal = (...args) => callHook("openPlayerNoteModal", ...args);
const openProfileInWeb = (...args) => callHook("openProfileInWeb", ...args);
const renderRecordsView = (...args) => callHook("renderRecordsView", ...args);
const switchMainView = (...args) => callHook("switchMainView", ...args);
const switchOverallTab = (...args) => callHook("switchOverallTab", ...args);
const syncSideNavActive = (...args) => callHook("syncSideNavActive", ...args);

export function getBlendedExternalData(prof, sidHint) {
  const p = prof || {};
  const sid = sidHint || getStr(p, ["steam64_id", "steam64Id", "id"], "");
  const agg = (sid && typeof getPlayerMatchAggregates === "function") ? getPlayerMatchAggregates(sid) : null;
  return blendExternalDataPure(p, agg);
}

export function forceAutoSyncExternal(sid) {
  if (!sid) return;
  if (!state.extSyncState) state.extSyncState = {};
  state.extSyncState[sid] = "syncing";
  postToHost({ action: "autoSyncExternalProfile", steam64: sid, force: true });
  if (state.activeView === "profile" && state.overallTargetSid === sid && state.profiles[sid]) {
    renderOverallModalContent({ steam64: sid, profile: state.profiles[sid] });
  }
}

export function renderProfileBlendCardHtml(prof, sid, blend) {
  if (!sid || !blend) return "";
  const en = state.lang === "en";
  const isSelfOrFriend = Boolean(sid === state.steam64 || isSavedFriend(sid));
  const syncSt = (state.extSyncState && state.extSyncState[sid]) || "";
  const syncNote = isSelfOrFriend
    ? (syncSt === "syncing"
        ? `<span class="enc-pill">${en ? 'Auto-syncing csst.at…' : '自動同步 csst.at 中…'}</span>`
        : (syncSt === "manual_required"
            ? `<span class="award-pill warn">${en ? 'Open csst.at once to verify' : '需並排開啟 csst.at 確認一次'}</span>`
            : `<button type="button" class="ext-src-btn" onclick="forceAutoSyncExternal('${escapeHtml(sid)}')">↻ ${en ? 'Auto-Sync csst.at' : '自動同步 csst.at'}</button>`))
    : `<span class="award-pill">${en ? 'Auto-sync: Self & Friends only' : '僅自己／好友自動同步'}</span>`;

  const fmtPrem = v => v > 0 ? v.toLocaleString("en-US") : "--";
  const fmtFc = (lv, elo) => lv > 0 ? ("Lv" + lv + (elo > 0 ? " (" + elo + ")" : "")) : (elo > 0 ? String(elo) : "--");
  const fmtKd = v => v !== null ? Number(v).toFixed(2) : "--";
  const fmtPct = v => v !== null ? Math.round(v) + "%" : "--";
  const fmtRat = s => s.rating !== null ? ((s.rating >= 0 ? "+" : "") + Number(s.rating).toFixed(2)) : (s.hltvRating !== null ? ("HLTV " + Number(s.hltvRating).toFixed(2)) : "--");
  const rowsHtml = blend.sources.map(s => {
    const btn = s.key === "leetify"
      ? `<button type="button" class="ext-src-btn${s.synced ? ' has-data' : ''}" onclick="openExternalSource('leetify','${escapeHtml(sid)}')">${s.synced ? (en ? 'Synced' : '已同步') : (en ? 'Open' : '開啟')}</button>`
      : `<button type="button" class="ext-src-btn${s.synced ? ' has-data' : ''}" onclick="openExternalSource('${s.key}','${escapeHtml(sid)}')">${s.synced ? (en ? '✓ Resync' : '✓ 更新') : (en ? '+ Sync' : '+ 同步')}</button>`;
    const viaTag = s.via ? ` <span style="font-size:9px;color:var(--muted);font-weight:600;">via ${escapeHtml(s.via)}</span>` : "";
    return `<tr class="ov-blend-row">
      <td style="font-weight:800;color:var(--text-bright);">${escapeHtml(s.label)}${viaTag}</td>
      <td class="num">${fmtPrem(s.premier)}</td>
      <td class="num">${fmtFc(s.faceit, s.faceitElo)}</td>
      <td class="num">${fmtKd(s.kd)}</td>
      <td class="num">${fmtPct(s.winRate)}</td>
      <td class="num">${fmtPct(s.hsPct)}</td>
      <td class="num">${s.adr !== null ? Math.round(s.adr) : '--'}</td>
      <td class="num">${fmtRat(s)}</td>
      <td style="text-align:right;">${btn}</td>
    </tr>`;
  }).join("");
  const totalRat = blend.leetifyRating !== null ? ((blend.leetifyRating >= 0 ? "+" : "") + blend.leetifyRating.toFixed(2)) : (blend.hltvRating !== null ? ("HLTV " + blend.hltvRating.toFixed(2)) : "--");
  return `<div class="ov-blend-card">
    <div class="ov-blend-hdr">
      <div style="display:flex;align-items:center;gap:8px;flex-wrap:wrap;">
        <span class="ov-card-title">${en ? 'Multi-Source Rank & Stats Blend' : '多來源牌位與數據混合'}</span>
        <span class="mix-pill">${blend.totalSources}/4 ${en ? 'Sources' : '來源已混合'}</span>
        ${syncNote}
      </div>
      ${renderExternalSourceButtonsHtml(sid, false)}
    </div>
    <div class="ov-blend-tbl-wrap">
      <table class="ov-blend-tbl">
        <thead><tr><th>${en ? 'SOURCE' : '來源'}</th><th>PREMIER</th><th>FACEIT (ELO)</th><th>K/D</th><th>WIN%</th><th>HS%</th><th>ADR</th><th>RATING</th><th style="text-align:right;">${en ? 'SYNC' : '同步'}</th></tr></thead>
        <tbody>
          ${rowsHtml}
          <tr class="ov-blend-row total">
            <td>${en ? 'Blended Result' : '混合綜合'}</td>
            <td class="num">${fmtPrem(blend.blendedPremier)}</td>
            <td class="num">${fmtFc(blend.blendedFaceit, blend.blendedFaceitElo)}</td>
            <td class="num">${fmtKd(blend.kd)}</td>
            <td class="num">${fmtPct(blend.winRate)}</td>
            <td class="num">${fmtPct(blend.hsPct)}</td>
            <td class="num">${blend.adr !== null ? blend.adr : '--'}</td>
            <td class="num">${totalRat}</td>
            <td style="text-align:right;font-size:10px;color:var(--up-bright);">${blend.isBlended ? (en ? 'Active' : '已加權') : (en ? 'Leetify' : '單源')}</td>
          </tr>
        </tbody>
      </table>
    </div>
  </div>`;
}

export function renderExternalSourcesCardHtml(prof, sid) {
  if (!sid) return "";
  const en = state.lang === "en";
  const ext = (prof && prof.extSources && typeof prof.extSources === "object") ? prof.extSources : {};
  const entries = Object.keys(ext).map(k => ({ key: k, data: ext[k] })).filter(x => x.data && typeof x.data === "object" && Number(x.data.v || 0) >= 2);
  const rows = entries.map(({ data: d }) => {
    const bits = [];
    if (d.premier) bits.push("P " + Number(d.premier).toLocaleString("en-US"));
    if (d.peakPremier && d.peakPremier > (d.premier || 0)) bits.push("Peak " + Number(d.peakPremier).toLocaleString("en-US"));
    if (d.faceitLevel) bits.push("FC " + d.faceitLevel + (d.faceitElo ? " (" + d.faceitElo + ")" : ""));
    if (d.kd) bits.push("KD " + Number(d.kd).toFixed(2));
    if (d.winRate) bits.push("WR " + Math.round(Number(d.winRate)) + "%");
    if (d.hsPct) bits.push("HS " + Math.round(Number(d.hsPct)) + "%");
    if (d.adr) bits.push("ADR " + Math.round(Number(d.adr)));
    if (d.hltvRating) bits.push("HLTV " + Number(d.hltvRating).toFixed(2));
    if (d.matches) bits.push(d.matches + "M");
    if (d.banned) bits.push("BAN");
    return `<div class="ext-src-item"><span class="ext-src-badge">${escapeHtml(d.source || 'EXT')}</span><span class="num" style="color:var(--text-sub);text-align:right;">${escapeHtml(bits.join(" · ") || (en ? 'Synced' : '已匯入'))}</span></div>`;
  }).join("");
  return `<div class="ext-src-card">
    <div style="font-size:10px;font-weight:800;color:var(--muted);letter-spacing:0.4px;">${en ? 'MULTI-SOURCE LOOKUP (50/50 SPLIT)' : '多來源戰績查詢（右側並排開啟）'}</div>
    ${renderExternalSourceButtonsHtml(sid, false)}
    ${rows || `<div style="font-size:10px;color:var(--muted);">${en ? 'Open any source above to blend its rank & stats.' : '點上方來源並排開啟，即自動混合其牌位與數據。'}</div>`}
  </div>`;
}

/* A1: Standalone Friends Management (Zero Auto-Add!) */

export function openPlayerInspector(sid, name, initialTab, opts) {
  const fp = document.getElementById("friendsPopover");
  if (fp) fp.classList.add("hidden");
  closeGlobalSearchMenu();
  if (!sid || sid === state.steam64) {
    closeInspector(initialTab || "profile");
    return;
  }
  const tab = (initialTab === "match" || initialTab === "records") ? initialTab : "profile";
  const resolved = resolveFriendDisplayName(sid, name || ("Player " + sid.slice(-4)));
  if (state.inspector.active && state.inspector.sid && state.inspector.sid !== sid && !(opts && opts.fromBack)) {
    const stack = state.inspector.historyStack.filter(x => x.sid !== sid);
    stack.push({ sid: state.inspector.sid, name: state.inspector.name, subTab: state.inspector.subTab });
    state.inspector.historyStack = stack.slice(-8);
  }
  recordRecentLookup(sid, resolved);
  state.inspector.active = true;
  state.inspector.sid = sid;
  state.inspector.name = resolved;
  state.inspector.subTab = tab;
  state.inspector.loading = true;
  state.inspector.noMatches = false;
  state.inspector.noticeText = "";
  state.inspector.sharedOnly = false;
  state.inspector.matches = [];
  state.inspector.currentMatchIndex = 0;
  state.inspector.matchOfficialAU = {};

  syncActiveContext();
  renderInspectorHeader();
  switchInspectorTab(tab);
  postToHost({ action: "inspectPlayer", steam64: sid, name: resolved, force: Boolean(opts && opts.force), silent: false });
}

export function renderInspectorHeader() {
  const bar = document.getElementById("inspectorBar");
  if (!bar) return;
  if (!state.inspector || !state.inspector.active) {
    bar.classList.add("hidden");
    return;
  }
  bar.classList.remove("hidden");
  const en = state.lang === "en";
  const sid = state.inspector.sid;
  const dName = resolveFriendDisplayName(sid, state.inspector.name);
  state.inspector.name = dName;
  const safeN = escapeHtml(dName).replace(/\\/g, "\\\\").replace(/'/g, "\\'").replace(/"/g, "&quot;");
  const prof = state.profiles[sid] || null;
  const avUrl = resolvePlayerAvatarUrl(prof);
  const isF = isSavedFriend(sid);
  const ban = extractPlayerBans(prof);
  const pNote = (state.playerNotes && state.playerNotes[sid]) || null;
  const tabLbl = { match: en ? "Matches" : "對局", profile: en ? "Profile" : "個人檔案", records: en ? "Records" : "表現紀錄" };

  const crumbs = [`<button type="button" class="insp-crumb" onclick="closeInspector()">${en ? 'My Stats' : '我的戰績'}</button>`];
  (state.inspector.historyStack || []).forEach((h, idx) => {
    crumbs.push(`<span class="insp-crumb-sep">›</span><button type="button" class="insp-crumb no-i18n" onclick="inspectorJumpToCrumb(${idx})">${escapeHtml(h.name || h.sid.slice(-6))}</button>`);
  });
  crumbs.push(`<span class="insp-crumb-sep">›</span><span class="insp-crumb current no-i18n">${escapeHtml(dName)}</span>`);
  crumbs.push(`<span class="insp-crumb-sep">›</span><span class="insp-crumb current">${tabLbl[state.inspector.subTab] || ''}</span>`);

  bar.innerHTML = `
    <div class="insp-crumb-row">
      <div class="insp-crumbs">${crumbs.join("")}</div>
      <div style="display:flex;align-items:center;gap:6px;">
        <button type="button" class="btn btn-sec" style="padding:3px 9px;" onclick="inspectorGoBack()">← ${state.inspector.historyStack.length ? (en ? 'Back' : '返回上一位') : (en ? 'Back to My Stats' : '返回我的戰績')}</button>
        <button type="button" class="btn btn-sec" style="padding:3px 8px;" onclick="closeInspector()" title="${en ? 'Close Inspector' : '關閉子頁面'}">✕</button>
      </div>
    </div>
    <div class="insp-main-row">
      <div class="insp-id-box">
        <div class="insp-avatar">${renderPlayerAvatarInner(avUrl, dName, sid, 15)}</div>
        <div style="min-width:0;">
          <div class="insp-name-row">
            <span class="insp-name no-i18n">${escapeHtml(dName)}</span>
            ${isF ? `<span class="badge-me" style="background:rgba(245,158,11,0.2);color:var(--amber);border:1px solid rgba(245,158,11,0.45);">★ ${en ? 'FRIEND' : '好友'}</span>` : `<span class="op-pill">${en ? 'INSPECT' : '檢視中'}</span>`}
            ${ban.banned ? `<span class="ban-pill" title="${escapeHtml(ban.label)}">🚫 BANNED</span>` : ''}
            ${pNote && pNote.tag ? `<span class="note-pill" onclick="openPlayerNoteModal('${escapeHtml(sid)}','${safeN}')">🏷️ ${escapeHtml(pNote.tag)}</span>` : ''}
          </div>
          <div class="insp-sub">
            <span>${escapeHtml(sid)}</span>
            <button type="button" class="p-inspect-btn" onclick="copySteam64('${escapeHtml(sid)}', this)"><span>${en ? 'Copy ID' : '複製'}</span></button>
            ${renderExternalSourceButtonsHtml(sid, true)}
          </div>
        </div>
      </div>
      <div class="insp-tabs">
        <button type="button" class="insp-tab-btn${state.inspector.subTab==='match'?' active':''}" onclick="switchInspectorTab('match')">${en ? 'Matches' : '對局'}${state.inspector.matches.length ? ` (${state.inspector.matches.length})` : ''}</button>
        <button type="button" class="insp-tab-btn${state.inspector.subTab==='profile'?' active':''}" onclick="switchInspectorTab('profile')">${en ? 'Profile' : '個人檔案'}</button>
        <button type="button" class="insp-tab-btn${state.inspector.subTab==='records'?' active':''}" onclick="switchInspectorTab('records')">${en ? 'Records' : '表現紀錄'}</button>
      </div>
      <div class="insp-actions">
        <button type="button" class="btn btn-sec insp-friend-btn${isF?' is-friend':''}" onclick="toggleSavedFriend('${escapeHtml(sid)}','${safeN}',event)">${isF ? (en ? '★ Friend' : '★ 已是好友') : (en ? '☆ Add Friend' : '☆ 加好友')}</button>
        <button type="button" class="btn btn-sec" onclick="openPlayerNoteModal('${escapeHtml(sid)}','${safeN}')">🏷️</button>
        <button type="button" class="btn btn-sec" onclick="openHeadToHeadCompare('${escapeHtml(sid)}')">VS</button>
        <button type="button" class="btn btn-sec" onclick="shareInspectorPng(this)">${en ? 'Share PNG' : '分享圖卡'}</button>
        <button type="button" class="btn btn-sec" onclick="refreshInspector()">↻</button>
      </div>
    </div>`;
}

export function switchInspectorTab(tab) {
  if (!state.inspector.active) return;
  const t = (tab === "match" || tab === "records" || tab === "diagnostic") ? tab : "profile";
  state.inspector.subTab = t;
  renderInspectorHeader();
  const emptyBox = document.getElementById("inspectorEmptyBox");
  const showEmpty = state.inspector.noMatches && t !== "profile";
  if (emptyBox) {
    if (showEmpty) {
      const en = state.lang === "en";
      const sid = state.inspector.sid;
      emptyBox.innerHTML = `<div style="font-size:13.5px;font-weight:800;color:var(--text-bright);">${escapeHtml(state.inspector.noticeText || (en ? 'No public match history found on Leetify.' : '查無此玩家的公開 Leetify 對局紀錄。'))}</div>
        <div style="font-size:11.5px;">${en ? 'Try checking this player on external sources below:' : '你可以透過以下資訊源並排查看此玩家：'}</div>
        <div style="display:flex;gap:8px;flex-wrap:wrap;justify-content:center;">
          <button type="button" class="btn btn-primary" onclick="openExternalSource('csstat','${escapeHtml(sid)}')">csst.at</button>
          <button type="button" class="btn btn-sec" onclick="openExternalSource('cstracker','${escapeHtml(sid)}')">CSTracker</button>
          <button type="button" class="btn btn-sec" onclick="openExternalSource('scope','${escapeHtml(sid)}')">SCOPE.GG</button>
          <button type="button" class="btn btn-sec" onclick="openExternalSource('steam','${escapeHtml(sid)}')">Steam</button>
          <button type="button" class="btn btn-sec" onclick="switchInspectorTab('profile')">${en ? 'View Profile Tab' : '切換到個人檔案'}</button>
        </div>`;
      emptyBox.classList.remove("hidden");
    } else {
      emptyBox.classList.add("hidden");
    }
  }
  syncActiveContext();
  const hud = document.getElementById("matchHudRow");
  const mlp = document.getElementById("matchListPanel");
  const mdp = document.getElementById("matchDetailPanel");
  const mv = document.getElementById("matchView");
  const rv = document.getElementById("recordsView");
  const pv = document.getElementById("profileView");
  const fv = document.getElementById("friendsView");
  const dv = document.getElementById("diagnosticView");
  const cv = document.getElementById("compareView");
  if (fv) fv.classList.add("hidden");
  if (cv) cv.classList.add("hidden");
  if (mlp) mlp.classList.add("hidden");
  if (showEmpty) {
    if (hud) hud.classList.add("hidden");
    if (mdp) mdp.classList.add("hidden");
    if (mv) mv.classList.add("hidden");
    if (rv) rv.classList.add("hidden");
    if (pv) pv.classList.add("hidden");
    if (dv) dv.classList.add("hidden");
    return;
  }
  state.activeView = t;
  const prc = document.getElementById("prevRoundCard");
  if (hud) hud.classList.toggle("hidden", t !== "match");
  if (prc) prc.classList.toggle("hidden", true);
  if (mlp) mlp.classList.toggle("hidden", true);
  if (mdp) mdp.classList.toggle("hidden", t !== "match");
  if (mv) mv.classList.toggle("hidden", t !== "match");
  if (rv) rv.classList.toggle("hidden", t !== "records");
  if (pv) pv.classList.toggle("hidden", t !== "profile");
  if (dv) dv.classList.toggle("hidden", t !== "diagnostic");
  if (t === "match") {
    if (mdp) mdp.setAttribute("data-md-tab", "players");
    renderInspectorMatchLedger();
    populateMatchSelect();
    if (state.matches.length) renderCurrentMatch();
  } else if (t === "profile") {
    openOverallModal(state.inspector.sid);
    requestAnimationFrame(() => {
      if (state.overallTab === "compare") renderComparePaneDom();
      else if (Array.isArray(state.profilePerfSeries)) drawProfilePerfChart(state.profilePerfSeries, state.profilePerfHoverIdx);
    });
  } else if (t === "records") {
    applyLanguageUI();
    if (state.matches.length) renderRecordsView();
    requestAnimationFrame(() => drawTvChart());
  } else if (t === "diagnostic") {
    applyLanguageUI();
    renderDiagnosticView();
  }
  if (typeof syncSideNavActive === "function") syncSideNavActive();
}

export function inspectorGoBack() {
  if (!state.inspector.active) return;
  if (state.inspector.historyStack.length > 0) {
    const prev = state.inspector.historyStack.pop();
    openPlayerInspector(prev.sid, prev.name, prev.subTab || "profile", { fromBack: true });
  } else {
    closeInspector();
  }
}

export function inspectorJumpToCrumb(idx) {
  if (!state.inspector.active) return;
  const item = state.inspector.historyStack[idx];
  if (!item) return;
  state.inspector.historyStack = state.inspector.historyStack.slice(0, idx);
  openPlayerInspector(item.sid, item.name, item.subTab || "profile", { fromBack: true });
}

export function closeInspector(targetMyView) {
  const wasActive = state.inspector && state.inspector.active;
  state.inspector.active = false;
  state.inspector.sid = "";
  state.inspector.name = "";
  state.inspector.historyStack = [];
  state.inspector.noMatches = false;
  state.inspector.loading = false;
  const bar = document.getElementById("inspectorBar");
  if (bar) bar.classList.add("hidden");
  const eb = document.getElementById("inspectorEmptyBox");
  if (eb) eb.classList.add("hidden");
  const lg = document.getElementById("inspectorMatchLedger");
  if (lg) lg.classList.add("hidden");
  if (wasActive) postToHost({ action: "closeInspector" });
  syncActiveContext();
  updateFriendBanner();
  updateSharedNoticeBar();
  const go = targetMyView || state.lastMyView || "match";
  switchMainView(go);
  if (go === "match") {
    populateMatchSelect();
    if (state.matches.length) renderCurrentMatch();
  } else if (go === "profile") {
    openOverallModal(state.steam64);
  } else if (go === "records") {
    renderRecordsView();
  } else if (go === "friends") {
    renderFriendsHub();
  } else if (go === "diagnostic") {
    renderDiagnosticView();
  }
}

export function refreshInspector() {
  if (!state.inspector.active || !state.inspector.sid) return;
  postToHost({ action: "inspectPlayer", steam64: state.inspector.sid, name: state.inspector.name, force: true, silent: false });
  postToHost({ action: "loadOverallProfile", steam64: state.inspector.sid, force: true });
}

export function shareInspectorPng(btn) {
  if (state.inspector.subTab === "profile") shareProfilePng(btn);
  else shareCurrentMatchPng(btn);
}

/* U4: Inspector Match History Ledger */

export function toggleInspectorLedger() {
  state.inspector.ledgerCollapsed = !state.inspector.ledgerCollapsed;
  renderInspectorMatchLedger();
}

export function selectInspectorMatch(idx) {
  if (!state.inspector.active) return;
  state.inspector.currentMatchIndex = idx;
  syncActiveContext();
  renderInspectorMatchLedger();
  postToHost({ action: "loadInspectorMatchDetails", steam64: state.inspector.sid, matchIndex: idx });
}

export function renderInspectorMatchLedger() {
  const box = document.getElementById("inspectorMatchLedger");
  if (!box) return;
  if (!state.inspector.active || state.inspector.subTab !== "match" || !state.inspector.matches.length) {
    box.classList.add("hidden");
    return;
  }
  box.classList.remove("hidden");
  const en = state.lang === "en";
  const rows = state.inspector.matches.slice(0, 20);
  const sid = state.inspector.sid;
  const bodyHtml = rows.map((m, i) => {
    const parsed = parseMatchData(m, sid);
    const myT = parsed.myTeam;
    const mySc = parsed.tScores[myT] || 0;
    const enSc = parsed.tScores[myT === 2 ? 3 : 2] || 0;
    const res = mySc > enSc ? "W" : (mySc < enSc ? "L" : "T");
    const resCol = res === "W" ? "var(--up-bright)" : (res === "L" ? "var(--down)" : "var(--amber)");
    const me = parsed.players.find(p => p.sid === sid) || parsed.players[0] || { kills: 0, deaths: 0, assists: 0, adr: 0, rating: 0 };
    const opMap = computeMatchOpScores(parsed, myT, mySc, enSc);
    const op = opMap[sid] || { score: 0, rank: 0, badge: "" };
    const hasBan = Boolean(m.has_banned_player || m.hasBannedPlayer);
    const dt = m.finished_at || m.finishedAt || m.created_at || "";
    const dtTxt = dt ? new Date(dt).toLocaleDateString("en-CA").slice(5) : "";
    const mapName = cleanMapName(m.map_name || m.mapName || m.map || "UNKNOWN");
    return `<tr class="insp-ledger-row${i === state.inspector.currentMatchIndex ? ' active' : ''}" onclick="selectInspectorMatch(${i})">
      <td style="font-weight:800;">${escapeHtml(mapName)}</td>
      <td class="num" style="color:${resCol};font-weight:800;">${res} ${mySc}:${enSc}</td>
      <td class="num">${me.kills}/${me.deaths}/${me.assists}</td>
      <td class="num">${me.adr}</td>
      <td class="num" style="color:${me.rating>=0?'var(--up-bright)':'var(--down)'};font-weight:800;">${me.rating>=0?'+':''}${me.rating.toFixed(2)}</td>
      <td><span class="op-pill">OP ${op.score.toFixed(1)}</span>${op.badge==='MVP'?' <span class="mvp-pill">MVP</span>':(op.badge==='ACE'?' <span class="ace-pill">ACE</span>':'')}${hasBan?' <span class="ban-pill">BAN</span>':''}</td>
      <td class="num" style="color:var(--muted);">${escapeHtml(dtTxt)}</td>
    </tr>`;
  }).join("");
  box.innerHTML = `<div class="insp-ledger-hdr">
      <span>${en ? `Recent Match Ledger (${rows.length})` : `近期戰績總覽表（共 ${rows.length} 場）`}</span>
      <button type="button" class="p-inspect-btn" onclick="toggleInspectorLedger()">${state.inspector.ledgerCollapsed ? (en ? 'Expand ▾' : '展開 ▾') : (en ? 'Collapse ▴' : '收合 ▴')}</button>
    </div>
    ${state.inspector.ledgerCollapsed ? '' : `<div class="insp-ledger-scroll"><table class="insp-ledger-tbl"><thead><tr><th>MAP</th><th>SCORE</th><th>K/D/A</th><th>ADR</th><th>RATING</th><th>OP / BADGE</th><th>DATE</th></tr></thead><tbody>${bodyHtml}</tbody></table></div>`}`;
}

/* U5: Full-Screen Friends Hub */

export function shareProfilePng(btnEl) {
  const sid = state.overallTargetSid || state.viewingFriendSteam64 || state.steam64;
  const prof = sid ? state.profiles[sid] : null;
  if (!prof || prof._private) return;
  runtime.lastShareBtn = btnEl || null;
  const v = extractCompareVector(sid);
  const pr = extractProfileRatings(prof);
  const acc = state.accent1 || "#2962ff";

  const c = document.createElement("canvas");
  c.width = 1200; c.height = 630;
  const ctx = c.getContext("2d");
  const bg = ctx.createLinearGradient(0, 0, 1200, 630);
  bg.addColorStop(0, "#0b1120"); bg.addColorStop(0.5, "#151c2e"); bg.addColorStop(1, "#0a0f1c");
  ctx.fillStyle = bg; ctx.fillRect(0, 0, 1200, 630);
  ctx.strokeStyle = acc; ctx.lineWidth = 4;
  roundRectPath(ctx, 18, 18, 1164, 594, 18); ctx.stroke();

  ctx.fillStyle = acc; ctx.font = "900 20px Montserrat, sans-serif";
  ctx.fillText("CS2 PLAYER PROFILE · LEETIFY STATS PC", 56, 72);
  ctx.fillStyle = "#ffffff"; ctx.font = "900 46px Montserrat, 'Microsoft JhengHei', sans-serif";
  ctx.fillText(String(v.name || "Player").slice(0, 22), 56, 134);
  ctx.fillStyle = "#38bdf8"; ctx.font = "800 24px Consolas, monospace";
  ctx.fillText(v.elo ? (`PREMIER / EST ELO  ${v.elo.toLocaleString("en-US")}`) : `STEAM64  ${sid}`, 56, 176);

  const tiles = [
    ["LEETIFY RATING", v.rating !== null ? ((v.rating>=0?"+":"")+v.rating.toFixed(2)) : "--", (v.rating||0)>=0 ? "#26a69a" : "#f23645"],
    ["AIM RATING", pr.aim ? String(pr.aim) : "--", "#fbbf24"],
    ["UTILITY RATING", pr.util ? String(pr.util) : "--", "#38bdf8"],
    ["POSITIONING", pr.pos ? String(pr.pos) : "--", "#a855f7"],
    ["WIN RATE", v.wr !== null ? (v.wr + "%") : "--", (v.wr||0)>=50 ? "#26a69a" : "#f23645"],
    ["K/D RATIO", v.kd !== null ? Number(v.kd).toFixed(2) : "--", (v.kd||0)>=1 ? "#26a69a" : "#f23645"],
    ["AVG ADR", v.adr !== null ? String(Math.round(v.adr)) : "--", "#ffffff"],
    ["REACTION TTD", v.ttd !== null ? (Math.round(v.ttd) + " ms") : "--", "#e2e8f0"]
  ];
  tiles.forEach((t, i) => {
    const colIdx = i % 4, rowIdx = Math.floor(i / 4);
    const tx = 56 + colIdx * 276, ty = 226 + rowIdx * 155;
    roundRectPath(ctx, tx, ty, 256, 132, 14);
    ctx.fillStyle = "rgba(255,255,255,0.045)"; ctx.fill();
    ctx.strokeStyle = "rgba(255,255,255,0.12)"; ctx.lineWidth = 1.5; ctx.stroke();
    ctx.fillStyle = "#94a3b8"; ctx.font = "700 14px Montserrat, sans-serif";
    ctx.fillText(t[0], tx + 22, ty + 42);
    ctx.fillStyle = t[2]; ctx.font = "900 38px Consolas, monospace";
    ctx.fillText(t[1], tx + 22, ty + 96);
  });

  ctx.fillStyle = "#64748b"; ctx.font = "700 15px Consolas, monospace";
  ctx.fillText("github.com/KaiKai8712/LeetifyStatsPC", 56, 578);

  postToHost({ action: "copySharePng", dataUrl: c.toDataURL("image/png") });
}


export function drawProfilePerfChart(recentList, hoverIdx) {
  const canvas = document.getElementById("ovPerfCanvas");
  const hoverEl = document.getElementById("ovPerfHover");
  if (!canvas) return;
  const rect = canvas.getBoundingClientRect();
  if (rect.width < 40 || rect.height < 40) return;
  const dpr = window.devicePixelRatio || 1;
  const W = Math.round(rect.width), H = Math.min(260, Math.round(rect.height));
  const targetW = Math.round(W * dpr), targetH = Math.round(H * dpr);
  if (canvas.width !== targetW || canvas.height !== targetH) {
    canvas.width = targetW;
    canvas.height = targetH;
  }
  const ctx = canvas.getContext("2d");
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  ctx.clearRect(0, 0, W, H);
  const cs = getComputedStyle(document.documentElement);
  const colGrid = cs.getPropertyValue("--border").trim() || "#2a2e39";
  const colStrong = cs.getPropertyValue("--border-strong").trim() || "#363a45";
  const colMuted = cs.getPropertyValue("--muted").trim() || "#787b86";
  const colAcc = cs.getPropertyValue("--accent1").trim() || "#2962ff";
  const colSurf = cs.getPropertyValue("--surface").trim() || "#1e222d";
  const colUp = "#26a69a", colDown = "#f23645", colTie = "#f59e0b";
  if (!recentList || !recentList.length) {
    ctx.fillStyle = colMuted;
    ctx.font = '600 12px "Montserrat", "Noto Sans TC", sans-serif';
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.fillText(state.lang === "en" ? "No public recent trend" : "無公開近期走勢", W / 2, H / 2);
    if (hoverEl) hoverEl.textContent = "";
    return;
  }
  const ordered = recentList.slice(0, 30).reverse();
  let cumWL = 0;
  const rawPts = ordered.map((rm, idx) => {
    const oc = getStr(rm, ["outcome","result"], "").toLowerCase();
    const res = oc === "win" || oc === "w" ? "W" : (oc === "loss" || oc === "lose" || oc === "l" ? "L" : "T");
    if (res === "W") cumWL += 1; else if (res === "L") cumWL -= 1;
    const rawR = getNum(rm, ["leetify_rating","leetifyRating","rating"], null);
    const val = rawR !== null ? normalizeRating(rawR) : null;
    const mp = getStr(rm, ["map_name","mapName","map"], "MAP").replace(/^de_|^cs_/i, "").toUpperCase();
    const sc = Array.isArray(rm.score) && rm.score.length >= 2 ? `${rm.score[0]}:${rm.score[1]}` : "";
    return { idx, res, val, cumWL, mp, sc };
  });
  const hasRatings = rawPts.some(p => p.val !== null);
  const vals = rawPts.map(p => hasRatings ? (p.val !== null ? p.val : 0) : p.cumWL);
  const padL = 46, padR = 16, padT = 18, padB = 20;
  const cw = W - padL - padR, ch = H - padT - padB;
  let minV = Math.min(...vals, 0), maxV = Math.max(...vals, 0);
  if (maxV - minV < 2) { minV -= 1.5; maxV += 1.5; }
  else { const pad = (maxV - minV) * 0.14; minV -= pad; maxV += pad; }
  const xAt = i => rawPts.length === 1 ? (padL + cw / 2) : (padL + (i / (rawPts.length - 1)) * cw);
  const yAt = v => padT + ((maxV - v) / (maxV - minV)) * ch;
  const ySpan = maxV - minV;
  const fmtY = v => hasRatings ? ((v >= 0 ? "+" : "") + v.toFixed(1)) : ((v >= 0 ? "+" : "") + (ySpan < 4 ? v.toFixed(1) : Math.round(v)));

  ctx.font = '700 10.5px "Montserrat", "Noto Sans TC", sans-serif';
  ctx.textAlign = "right";
  ctx.textBaseline = "middle";
  let lastYLbl = null;
  for (let t = 0; t <= 4; t++) {
    const v = maxV - (t / 4) * (maxV - minV);
    const y = padT + (t / 4) * ch;
    ctx.save();
    ctx.strokeStyle = colGrid;
    ctx.lineWidth = 1;
    ctx.setLineDash([3, 3]);
    ctx.beginPath(); ctx.moveTo(padL, Math.round(y) + 0.5); ctx.lineTo(W - padR, Math.round(y) + 0.5); ctx.stroke();
    ctx.restore();
    const yLbl = fmtY(v);
    if (yLbl !== lastYLbl) {
      ctx.fillStyle = colMuted;
      ctx.fillText(yLbl, padL - 7, y);
      lastYLbl = yLbl;
    }
  }
  const zeroY = yAt(0);
  ctx.save();
  ctx.strokeStyle = colStrong;
  ctx.lineWidth = 1.1;
  ctx.setLineDash([5, 4]);
  ctx.beginPath(); ctx.moveTo(padL, zeroY); ctx.lineTo(W - padR, zeroY); ctx.stroke();
  ctx.restore();

  const pts = rawPts.map((p, i) => ({ x: xAt(i), y: yAt(vals[i]), raw: p, v: vals[i] }));
  const traceCurve = () => {
    ctx.moveTo(pts[0].x, pts[0].y);
    for (let i = 0; i < pts.length - 1; i++) {
      const p0 = pts[Math.max(0, i - 1)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Math.min(pts.length - 1, i + 2)];
      const cp1x = p1.x + (p2.x - p0.x) / 6, cp1y = p1.y + (p2.y - p0.y) / 6;
      const cp2x = p2.x - (p3.x - p1.x) / 6, cp2y = p2.y - (p3.y - p1.y) / 6;
      ctx.bezierCurveTo(cp1x, cp1y, cp2x, cp2y, p2.x, p2.y);
    }
  };
  const baseY = padT + ch;
  if (pts.length > 1) {
    const grad = ctx.createLinearGradient(0, padT, 0, baseY);
    const rgb = hexToRgb(colAcc);
    grad.addColorStop(0, `rgba(${rgb[0]},${rgb[1]},${rgb[2]},0.30)`);
    grad.addColorStop(1, `rgba(${rgb[0]},${rgb[1]},${rgb[2]},0.01)`);
    ctx.beginPath();
    traceCurve();
    ctx.lineTo(pts[pts.length - 1].x, baseY);
    ctx.lineTo(pts[0].x, baseY);
    ctx.closePath();
    ctx.fillStyle = grad;
    ctx.fill();
  }
  ctx.beginPath();
  traceCurve();
  ctx.strokeStyle = colAcc;
  ctx.lineWidth = 2.4;
  ctx.lineJoin = "round";
  ctx.lineCap = "round";
  ctx.stroke();

  const hi = (typeof hoverIdx === "number" && hoverIdx >= 0 && hoverIdx < pts.length) ? hoverIdx : -1;
  if (hi >= 0) {
    const hp = pts[hi];
    ctx.save();
    ctx.strokeStyle = colMuted;
    ctx.setLineDash([3, 3]);
    ctx.lineWidth = 1;
    ctx.beginPath(); ctx.moveTo(hp.x, padT); ctx.lineTo(hp.x, baseY); ctx.stroke();
    ctx.restore();
    if (hoverEl) {
      const valTxt = hasRatings ? ("Rating " + (hp.v >= 0 ? "+" : "") + hp.v.toFixed(2)) : ("W-L " + (hp.v >= 0 ? "+" : "") + hp.v);
      hoverEl.textContent = `${hp.raw.mp}${hp.raw.sc ? " (" + hp.raw.sc + ")" : ""} · ${hp.raw.res} · ${valTxt}`;
    }
  } else if (hoverEl) {
    hoverEl.textContent = "";
  }

  pts.forEach((pt, i) => {
    const dc = pt.raw.res === "W" ? colUp : (pt.raw.res === "L" ? colDown : colTie);
    const r = i === hi ? 5.2 : 3.6;
    ctx.beginPath();
    ctx.arc(pt.x, pt.y, r, 0, Math.PI * 2);
    ctx.fillStyle = dc;
    ctx.fill();
    ctx.strokeStyle = colSurf;
    ctx.lineWidth = 1.5;
    ctx.stroke();
  });

  state.profilePerfPtsCount = pts.length;
}

export function bindProfileChartEvents() {
  const canvas = document.getElementById("ovPerfCanvas");
  if (!canvas || canvas.dataset.bound === "1") return;
  canvas.dataset.bound = "1";
  canvas.addEventListener("mousemove", ev => {
    const cnt = state.profilePerfPtsCount || 0;
    if (!cnt || !Array.isArray(state.profilePerfSeries)) return;
    const rect = canvas.getBoundingClientRect();
    const padL = 46, padR = 16;
    const cw = rect.width - padL - padR;
    const relX = Math.max(0, Math.min(cw, ev.clientX - rect.left - padL));
    const idx = cnt === 1 ? 0 : Math.round((relX / cw) * (cnt - 1));
    if (idx !== state.profilePerfHoverIdx) {
      state.profilePerfHoverIdx = idx;
      drawProfilePerfChart(state.profilePerfSeries, idx);
    }
  });
  canvas.addEventListener("mouseleave", () => {
    if (state.profilePerfHoverIdx !== -1) {
      state.profilePerfHoverIdx = -1;
      drawProfilePerfChart(state.profilePerfSeries, -1);
    }
  });
}

export function getPlayerMatchAggregates(sid) {
  if (!sid || !Array.isArray(state.matches) || !state.matches.length) return null;
  let cnt = 0, kSum = 0, dSum = 0, aSum = 0, adrSum = 0, hsSum = 0;
  state.matches.forEach(m => {
    const rawStats = m.stats || m.player_stats || [];
    if (!Array.isArray(rawStats) || !rawStats.length) return;
    const found = rawStats.find(s => getStr(s, ["steam64_id","steam64Id","steam_id","id"], "") === sid);
    if (!found) return;
    const ps = parsePlayerStats(found, false);
    cnt++;
    kSum += ps.kills; dSum += ps.deaths; aSum += ps.assists;
    adrSum += ps.adr; hsSum += ps.hsPct;
  });
  if (!cnt) return null;
  return {
    cnt,
    avgK: Math.round(kSum / cnt),
    avgD: Math.round(dSum / cnt),
    avgA: Math.round(aSum / cnt),
    kd: dSum > 0 ? (kSum / dSum) : kSum,
    adr: Math.round(adrSum / cnt),
    hsPct: Math.round(hsSum / cnt)
  };
}

export function buildSmoothPath(pts) {
  if (!pts.length) return "";
  if (pts.length === 1) return `M ${pts[0].x.toFixed(1)} ${pts[0].y.toFixed(1)}`;
  let d = `M ${pts[0].x.toFixed(1)} ${pts[0].y.toFixed(1)}`;
  for (let i = 0; i < pts.length - 1; i++) {
    const p0 = pts[Math.max(0, i - 1)];
    const p1 = pts[i];
    const p2 = pts[i + 1];
    const p3 = pts[Math.min(pts.length - 1, i + 2)];
    const cp1x = p1.x + (p2.x - p0.x) / 6;
    const cp1y = p1.y + (p2.y - p0.y) / 6;
    const cp2x = p2.x - (p3.x - p1.x) / 6;
    const cp2y = p2.y - (p3.y - p1.y) / 6;
    d += ` C ${cp1x.toFixed(1)} ${cp1y.toFixed(1)}, ${cp2x.toFixed(1)} ${cp2y.toFixed(1)}, ${p2.x.toFixed(1)} ${p2.y.toFixed(1)}`;
  }
  return d;
}

export function buildRecentPerfSvg(recentList) {
  if (!recentList || !recentList.length) {
    return `<div style="height:100%;display:flex;align-items:center;justify-content:center;color:var(--muted);font-size:11px;">無公開近期走勢</div>`;
  }
  const ordered = recentList.slice(0, 30).reverse();
  let cumWL = 0;
  const rawPts = ordered.map((rm, idx) => {
    const oc = getStr(rm, ["outcome","result"], "").toLowerCase();
    const res = oc === "win" || oc === "w" ? "W" : (oc === "loss" || oc === "lose" || oc === "l" ? "L" : "T");
    if (res === "W") cumWL += 1; else if (res === "L") cumWL -= 1;
    const rawR = getNum(rm, ["leetify_rating","leetifyRating","rating"], null);
    const val = rawR !== null ? normalizeRating(rawR) : null;
    const mp = getStr(rm, ["map_name","mapName","map"], "MAP").replace(/^de_|^cs_/i, "").toUpperCase();
    const sc = Array.isArray(rm.score) && rm.score.length >= 2 ? `${rm.score[0]}:${rm.score[1]}` : "";
    return { idx, res, val, cumWL, mp, sc };
  });
  const hasRatings = rawPts.some(p => p.val !== null);
  const vals = rawPts.map(p => hasRatings ? (p.val !== null ? p.val : 0) : p.cumWL);
  const W = 560, H = 122, padL = 34, padR = 12, padT = 12, padB = 14;
  const cw = W - padL - padR, ch = H - padT - padB;
  let minV = Math.min(...vals, 0), maxV = Math.max(...vals, 0);
  if (maxV - minV < 2) { minV -= 1.5; maxV += 1.5; }
  else { const pad = (maxV - minV) * 0.14; minV -= pad; maxV += pad; }
  const xAt = i => rawPts.length === 1 ? (padL + cw / 2) : (padL + (i / (rawPts.length - 1)) * cw);
  const yAt = v => padT + ((maxV - v) / (maxV - minV)) * ch;
  const pts = rawPts.map((p, i) => ({ x: xAt(i), y: yAt(vals[i]), raw: p, v: vals[i] }));
  const linePath = buildSmoothPath(pts);
  const baseY = padT + ch;
  const areaPath = pts.length > 1
    ? `${linePath} L ${pts[pts.length - 1].x.toFixed(1)} ${baseY.toFixed(1)} L ${pts[0].x.toFixed(1)} ${baseY.toFixed(1)} Z`
    : "";
  const zeroY = yAt(0);
  const uid = "ovg" + Math.floor(Math.random() * 100000);
  const fmtY = v => hasRatings ? ((v >= 0 ? "+" : "") + v.toFixed(1)) : ((v >= 0 ? "+" : "") + Math.round(v));
  const dots = pts.map(pt => {
    const dc = pt.raw.res === "W" ? "#26a69a" : (pt.raw.res === "L" ? "#f23645" : "#f59e0b");
    const tip = `${pt.raw.mp}${pt.raw.sc ? ' (' + pt.raw.sc + ')' : ''} · ${pt.raw.res} · ${hasRatings ? ('Rating ' + (pt.v >= 0 ? '+' : '') + pt.v.toFixed(2)) : ('W-L ' + (pt.v >= 0 ? '+' : '') + pt.v)}`;
    return `<circle cx="${pt.x.toFixed(1)}" cy="${pt.y.toFixed(1)}" r="${pts.length > 22 ? 2.8 : 3.4}" fill="${dc}" stroke="var(--surface)" stroke-width="1.3"><title>${escapeHtml(tip)}</title></circle>`;
  }).join("");
  return `<svg class="ov-chart-svg" viewBox="0 0 ${W} ${H}" preserveAspectRatio="none">
    <defs>
      <linearGradient id="${uid}" x1="0" y1="0" x2="0" y2="1">
        <stop offset="0%" stop-color="var(--accent1)" stop-opacity="0.34"/>
        <stop offset="100%" stop-color="var(--accent1)" stop-opacity="0.01"/>
      </linearGradient>
    </defs>
    <line x1="${padL}" y1="${padT}" x2="${W - padR}" y2="${padT}" stroke="var(--border)" stroke-width="0.8" stroke-dasharray="3 3"/>
    <line x1="${padL}" y1="${zeroY.toFixed(1)}" x2="${W - padR}" y2="${zeroY.toFixed(1)}" stroke="var(--border-strong)" stroke-width="1" stroke-dasharray="4 3"/>
    <line x1="${padL}" y1="${baseY}" x2="${W - padR}" y2="${baseY}" stroke="var(--border)" stroke-width="0.8"/>
    <text x="${padL - 5}" y="${padT + 3}" text-anchor="end" fill="var(--muted)" font-family="var(--mono)" font-size="9" font-weight="700">${fmtY(maxV)}</text>
    <text x="${padL - 5}" y="${(zeroY + 3).toFixed(1)}" text-anchor="end" fill="var(--muted)" font-family="var(--mono)" font-size="9" font-weight="700">0</text>
    <text x="${padL - 5}" y="${baseY + 1}" text-anchor="end" fill="var(--muted)" font-family="var(--mono)" font-size="9" font-weight="700">${fmtY(minV)}</text>
    ${areaPath ? `<path d="${areaPath}" fill="url(#${uid})"/>` : ""}
    <path d="${linePath}" fill="none" stroke="var(--accent1)" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"/>
    ${dots}
  </svg>`;
}

export function buildMiniSparklineSvg(recentList, isPositive) {
  const vals = (recentList || []).slice(0, 12).reverse().map(rm => {
    const r = getNum(rm, ["leetify_rating","leetifyRating","rating"], null);
    return r !== null ? normalizeRating(r) : null;
  }).filter(v => v !== null);
  if (vals.length < 2) return "";
  const W = 74, H = 26, pad = 3;
  const minV = Math.min(...vals), maxV = Math.max(...vals);
  const span = (maxV - minV) || 1;
  const pts = vals.map((v, i) => ({
    x: pad + (i / (vals.length - 1)) * (W - pad * 2),
    y: pad + ((maxV - v) / span) * (H - pad * 2)
  }));
  const col = isPositive ? "var(--up-bright)" : "var(--down)";
  return `<svg width="${W}" height="${H}" viewBox="0 0 ${W} ${H}" style="flex-shrink:0;overflow:visible;">
    <path d="${buildSmoothPath(pts)}" fill="none" stroke="${col}" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"/>
  </svg>`;
}


export function keepPlayerQuickPop() {
  if (runtime.pcPopHideTimer) { clearTimeout(runtime.pcPopHideTimer); runtime.pcPopHideTimer = null; }
}

export function scheduleHidePlayerQuickPop() {
  keepPlayerQuickPop();
  runtime.pcPopHideTimer = setTimeout(() => {
    const pop = document.getElementById("playerQuickPopover");
    if (pop) pop.classList.add("hidden");
  }, 200);
}

export function showPlayerQuickPop(sid, anchorEl, ev) {
  if (ev && ev.stopPropagation) ev.stopPropagation();
  keepPlayerQuickPop();
  const pop = document.getElementById("playerQuickPopover");
  if (!pop || !sid) return;
  const prof = state.profiles[sid];
  if (!prof || prof._private) {
    pop.classList.add("hidden");
    return;
  }
  const name = getStr(prof, ["name","username"], sid.slice(-6));
  const pr = extractProfileRatings(prof);
  const totalM = getNum(prof, ["total_matches","totalMatches"], 0);
  const wrRaw = getNum(prof, ["winRate","winrate"], null);
  const wr = wrRaw !== null ? (wrRaw > 0 && wrRaw <= 1 ? Math.round(wrRaw * 100) : Math.round(wrRaw)) : null;
  const curPrem = prof.ranks && !Array.isArray(prof.ranks) ? getNum(prof.ranks, ["premier"], 0) : 0;
  const curFc = prof.ranks && !Array.isArray(prof.ranks) ? getNum(prof.ranks, ["faceit"], 0) : 0;
  const recent = (Array.isArray(prof.recent_matches) ? prof.recent_matches : (Array.isArray(prof.recentMatches) ? prof.recentMatches : [])).slice(0, 5);
  const rowsHtml = recent.map(rm => {
    const oc = getStr(rm, ["outcome","result"], "").toLowerCase();
    const res = oc === "win" || oc === "w" ? "W" : (oc === "loss" || oc === "lose" || oc === "l" ? "L" : "T");
    const cls = res.toLowerCase();
    const mp = getStr(rm, ["map_name","mapName","map"], "MAP").replace(/^de_|^cs_/i, "").toUpperCase();
    const sc = Array.isArray(rm.score) && rm.score.length >= 2 ? `${rm.score[0]}:${rm.score[1]}` : "--";
    const rRaw = getNum(rm, ["leetify_rating","leetifyRating","rating"], null);
    const rVal = rRaw !== null ? normalizeRating(rRaw) : null;
    return `<div class="pc-pop-row">
      <span class="ov-wl ${cls}" style="width:18px;height:18px;font-size:9px;">${res}</span>
      <span style="display:inline-flex;align-items:center;gap:5px;min-width:0;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;">${renderMapIcon(mp, 14)}<span>${escapeHtml(mp)}</span></span>
      <span class="num" style="font-size:10px;color:var(--text-sub);">${escapeHtml(sc)}</span>
      <span class="num" style="font-size:10.5px;color:${rVal!==null?(rVal>=0?'var(--up-bright)':'var(--down)'):'var(--muted)'};">${rVal!==null?((rVal>=0?'+':'')+rVal.toFixed(2)):'--'}</span>
    </div>`;
  }).join("");
  pop.innerHTML = `
    <div class="pc-pop-hdr">
      <div style="min-width:0;">
        <div class="no-i18n" style="font-size:12px;font-weight:800;color:var(--text-bright);white-space:nowrap;overflow:hidden;text-overflow:ellipsis;">${escapeHtml(name)}</div>
        <div class="num" style="font-size:9.5px;color:var(--muted);">${totalM ? (totalM + ' Matches') : 'Cached Profile'}${wr !== null ? (' · WR ' + wr + '%') : ''}</div>
      </div>
      <div style="display:flex;align-items:center;gap:4px;flex-shrink:0;">
        ${curPrem > 0 ? renderPremierBadge(curPrem) : ''}
        ${curFc > 0 ? renderFaceitIcon(curFc) : ''}
      </div>
    </div>
    <div class="pc-pop-kpis">
      <div class="pc-pop-kpi"><div class="ov-kpi-lbl">AIM</div><div class="num" style="font-size:13px;color:${statColor(pr.aim,70,50)}">${pr.aim || '--'}</div></div>
      <div class="pc-pop-kpi"><div class="ov-kpi-lbl">UTIL</div><div class="num" style="font-size:13px;color:${statColor(pr.util,65,45)}">${pr.util || '--'}</div></div>
      <div class="pc-pop-kpi"><div class="ov-kpi-lbl">POS</div><div class="num" style="font-size:13px;color:${statColor(pr.pos,65,45)}">${pr.pos || '--'}</div></div>
    </div>
    ${rowsHtml ? `<div class="pc-pop-list">${rowsHtml}</div>` : `<div style="font-size:10.5px;color:var(--muted);text-align:center;padding:4px 0;">尚無近期對局資料</div>`}
    <button type="button" class="btn btn-primary" style="width:100%;justify-content:center;padding:5px 8px;font-size:10.5px;" onclick="document.getElementById('playerQuickPopover').classList.add('hidden');openOverallModal('${escapeHtml(sid)}')">查看完整檔案</button>`;
  if (state.lang === "en") translateDomToEnglish(pop);
  pop.classList.remove("hidden");
  const rect = anchorEl.getBoundingClientRect();
  const pw = pop.offsetWidth || 278, ph = pop.offsetHeight || 240;
  let left = rect.right + 8;
  if (left + pw > window.innerWidth - 16) left = Math.max(12, rect.left - pw - 8);
  let top = rect.top - 12;
  if (top + ph > window.innerHeight - 12) top = Math.max(12, window.innerHeight - ph - 12);
  pop.style.left = Math.round(left) + "px";
  pop.style.top = Math.round(top) + "px";
}

export function openOverallModal(targetSid) {
  const sid = targetSid || state.viewingFriendSteam64 || state.steam64;
  state.overallTargetSid = sid;
  if (!state.overallTab) state.overallTab = "summary";
  switchMainView("profile");
  updateFriendBanner();
  const cached = sid ? state.profiles[sid] : null;
  // Automatically sync external multi-source data via csst.at ONLY for My Profile & Saved Friends
  if (sid && (sid === state.steam64 || isSavedFriend(sid))) {
    const extCs = cached && cached.extSources && cached.extSources.csstat;
    const isFresh = extCs && Number(extCs.v || 0) >= 2 && extCs.fetchedAt && ((Date.now() - Date.parse(extCs.fetchedAt)) < 6 * 3600 * 1000);
    if (!isFresh && !(state.extSyncState && state.extSyncState[sid])) {
      if (!state.extSyncState) state.extSyncState = {};
      state.extSyncState[sid] = "syncing";
      postToHost({ action: "autoSyncExternalProfile", steam64: sid, force: false });
    }
  }
  if (cached && !cached._private) {
    renderOverallModalContent({ steam64: sid, profile: cached });
    postToHost({ action: "loadOverallProfile", steam64: sid, force: false });
    return;
  }
  const body = document.getElementById("ovBody");
  if (body) body.innerHTML = `<div style="padding:36px;text-align:center;color:var(--muted);">${state.lang === 'en' ? 'Loading overall profile...' : '正在載入總體戰績...'}</div>`;
  postToHost({ action: "loadOverallProfile", steam64: sid, force: false });
}

export function refreshOverallModal() { postToHost({ action: "loadOverallProfile", steam64: state.overallTargetSid || state.steam64, force: true }); }

export function closeOverallModal() {
  if (state.activeView === "profile") switchMainView("match");
}

export function renderOverallModalContent(payload) {
  const prof = payload.profile || { _private: true };
  const sid = payload.steam64 || "";
  const name = getStr(prof, ["name","username"], sid.slice(-6));
  const titleEl = document.getElementById("ovTitle");
  titleEl.className = "ov-title no-i18n";
  titleEl.textContent = name;
  const blend = getBlendedExternalData(prof, sid);
  const mt = computePlayerMatchTelemetry(sid);
  const body = document.getElementById("ovBody");
  if (!prof || (prof._private && blend.extCount === 0 && mt.cnt === 0)) {
    const enP = state.lang === "en";
    body.innerHTML = `<div style="padding:28px;text-align:center;color:var(--muted);display:flex;flex-direction:column;align-items:center;gap:10px;">
      <div>${enP ? 'This Leetify profile is private or has no public data yet.' : '此 Leetify 帳號為私人或暫無公開數據。'}</div>
      <div style="font-size:11px;">${enP ? 'Open any source below to blend public rank & stats into this profile:' : '點下方資訊源並排開啟，即可匯入並混合公開牌位與數據：'}</div>
      ${renderExternalSourceButtonsHtml(sid, false)}
    </div>`;
    return;
  }

  const totalM = getNum(prof, ["total_matches","totalMatches"], 0);
  const games30 = getNum(prof.ratings || {}, ["gamesPlayed"], getNum(prof, ["matchesPlayed"], 0));
  const wr30Raw = getNum(prof, ["winRate"], null);
  const wrAllRaw = getNum(prof, ["winrate"], null);
  const toPct = v => v === null ? null : (v > 0 && v <= 1 ? Math.round(v * 100) : Math.round(v));
  const wr30 = toPct(wr30Raw);
  const wrAll = toPct(wrAllRaw);
  const wrDisp = wr30 !== null ? wr30 : wrAll;

  const ratObj = prof.ratings || prof.rating || {};
  const leetRaw = getNum(prof.ranks || {}, ["leetify"], getNum(ratObj, ["leetify"], getNum(prof, ["leetifyRating"], null)));
  const leetRat = leetRaw !== null ? normalizeRating(leetRaw) : (mt.leetRat !== null ? normalizeRating(mt.leetRat) : null);
  const ctRaw = getNum(ratObj, ["ctLeetify","ct_leetify"], getNum(prof, ["ctLeetifyRating"], null));
  const tRaw = getNum(ratObj, ["tLeetify","t_leetify"], getNum(prof, ["tLeetifyRating"], null));
  const ctRat = ctRaw !== null ? normalizeRating(ctRaw) : (mt.ctRat !== null ? normalizeRating(mt.ctRat) : null);
  const tRat = tRaw !== null ? normalizeRating(tRaw) : (mt.tRat !== null ? normalizeRating(mt.tRat) : null);

  const kdRatio = getNum(prof, ["kdRatio","kd_ratio"], null);
  const kastRaw = getNum(prof, ["kast"], null);
  const kastPct = kastRaw !== null ? (kastRaw <= 1.0 ? Math.round(kastRaw * 100) : Math.round(kastRaw)) : null;
  const hsKillPctRaw = getNum(prof, ["headshotKillPercentage"], null);
  const hsKillPct = hsKillPctRaw !== null ? hsKillPctRaw : mt.hsKillPct;
  const agg = getPlayerMatchAggregates(sid);

  const curPrem = blend.blendedPremier || (prof.ranks && !Array.isArray(prof.ranks) ? getNum(prof.ranks, ["premier"], 0) : 0);
  const curFc = blend.blendedFaceit || (prof.ranks && !Array.isArray(prof.ranks) ? getNum(prof.ranks, ["faceit"], 0) : 0);
  const curFcElo = blend.blendedFaceitElo || (prof.ranks && !Array.isArray(prof.ranks) ? getNum(prof.ranks, ["faceit_elo","faceitElo"], 0) : 0);
  const peak = getPeakRanks(prof);
  const pr = extractProfileRatings(prof);
  const r20 = getRecent20AU(sid, pr);
  const ovEst = estimateSkillRankPure(null, prof, { r20, blend, personalAuWeight: PERSONAL_AU_WEIGHT });
  const predPrem = ovEst.estPremier;
  const predFc = ovEst.faceitNum;
  const hasAnyRank = curPrem > 0 || curFc > 0 || peak.premier > 0 || peak.faceit > 0;

  const compRanks = [];
  if (prof.ranks && Array.isArray(prof.ranks.competitive)) {
    prof.ranks.competitive.forEach(r => {
      const mp = getStr(r, ["map_name","mapName"], "").replace(/^de_|^cs_/i, "").toUpperCase();
      const rk = getNum(r, ["rank","skillLevel"], 0);
      if (mp && rk > 0) compRanks.push({ mp, rk });
    });
  } else if (Array.isArray(prof.ranks)) {
    prof.ranks.forEach(r => {
      const mp = getStr(r, ["mapName","type"], "").replace(/^de_|^cs_/i, "").toUpperCase();
      const rk = getNum(r, ["latest","skillLevel"], 0);
      if (mp && mp !== "PREMIER" && rk > 0) compRanks.push({ mp, rk });
    });
  }
  compRanks.sort((a, b) => b.rk - a.rk);

  const st = prof.stats || {};
  const pickStat = (sKeys, pKeys) => {
    let v = getNum(st, sKeys, null);
    if (v === null && pKeys) v = getNum(prof, pKeys, null);
    return v;
  };
  const pctNorm = v => v === null ? null : (v > 0 && v <= 1 ? v * 100 : v);
  const msNorm = v => v === null ? null : (v > 0 && v < 10 ? v * 1000 : v);
  const accSpot = pctNorm(pickStat(["accuracy_enemy_spotted"], ["accuracyEnemySpotted"]) ?? mt.accSpot);
  const accHead = pctNorm(pickStat(["accuracy_head"], ["accuracyHead"]) ?? mt.accHead);
  const accAll = pctNorm(pickStat(["accuracy"], ["accuracy"]) ?? mt.accAll);
  const csGood = pctNorm(pickStat(["counter_strafing_good_shots_ratio"], ["counterStrafingShotsGoodRatio"]) ?? mt.csGood);
  const sprayAcc = pctNorm(pickStat(["spray_accuracy"], ["sprayAccuracy"]) ?? mt.sprayAcc);
  const preaim = pickStat(["preaim"], ["preaim"]) ?? mt.preaim;
  const reactMs = msNorm(pickStat(["reaction_time_ms"], ["reactionTime"]) ?? mt.reactMs);
  const tradeKill = pctNorm(pickStat(["trade_kills_success_percentage"], null) ?? mt.tradeKill);
  const ctOpen = pctNorm(pickStat(["ct_opening_duel_success_percentage"], null));
  const tOpen = pctNorm(pickStat(["t_opening_duel_success_percentage"], null));
  const bench = getActiveRankBench(curPrem || predPrem || 0);
  const cmpCol = (val, ref, lowerBetter) => {
    if (val === null || val === undefined || isNaN(val)) return 'var(--text-bright)';
    const ok = lowerBetter ? (val <= ref) : (val >= ref);
    const close = lowerBetter ? (val <= ref * 1.12) : (val >= ref * 0.88);
    return ok ? 'var(--up-bright)' : (close ? 'var(--amber)' : 'var(--down)');
  };
  const benchTag = txt => `<span style="font-size:9.5px;color:var(--muted);font-weight:500;margin-left:5px;">均標 ${txt}</span>`;

  const uQual = normOfficialAU(getNum(ratObj, ["utilityQuality"], getNum(prof, ["utilityQualityRating"], null)));
  const uQuant = normOfficialAU(getNum(ratObj, ["utilityQuantity"], getNum(prof, ["utilityQuantityRating"], null)));
  const flKill = pickStat(["flashbang_leading_to_kill"], ["flashbangLeadingToKill"]) ?? mt.flKill;
  const flFoe = pickStat(["flashbang_hit_foe_per_flashbang"], ["flashbangHitFoePerFlashbang"]) ?? mt.flFoe;
  const flFr = pickStat(["flashbang_hit_friend_per_flashbang"], ["flashbangHitFriendPerFlashbang"]);
  const flDur = pickStat(["flashbang_hit_foe_avg_duration"], ["flashbangHitFoeAvgDuration"]) ?? mt.flDur;
  const heFoe = pickStat(["he_foes_damage_avg"], ["heFoesDamageAvg"]) ?? mt.heFoe;
  const heFr = pickStat(["he_friends_damage_avg"], ["heFriendsDamageAvg"]);
  const uDeath = pickStat(["utility_on_death_avg"], ["utilityOnDeathAvg"]) ?? mt.uDeath;

  const pFl = getNum(prof, ["flashbangThrown"], null);
  const pHe = getNum(prof, ["heThrown"], null);
  const pSm = getNum(prof, ["smokeThrown"], null);
  const pMo = getNum(prof, ["molotovThrown"], null);
  const hasProfUtilTot = (pFl !== null || pHe !== null || pSm !== null || pMo !== null);
  const nFl = hasProfUtilTot ? pFl : (mt.totalUtilThrown > 0 ? mt.nFl : null);
  const nHe = hasProfUtilTot ? pHe : (mt.totalUtilThrown > 0 ? mt.nHe : null);
  const nSm = hasProfUtilTot ? pSm : (mt.totalUtilThrown > 0 ? mt.nSm : null);
  const nMo = hasProfUtilTot ? pMo : (mt.totalUtilThrown > 0 ? mt.nMo : null);
  const totalUtilThrown = (nFl !== null || nHe !== null || nSm !== null || nMo !== null) ? ((nFl||0)+(nHe||0)+(nSm||0)+(nMo||0)) : null;
  const flPerMatch = getNum(st, ["flashbang_thrown"], null) ?? mt.flPerMatch;

  const bars = [
    ["Aim", pr.aim, 70, 50],
    ["Utility", pr.util, 65, 45],
    ["Positioning", pr.pos, 65, 45]
  ].filter(x => x[1] > 0);
  const clutchVal = getNum(ratObj, ["clutch"], null);
  const openVal = getNum(ratObj, ["opening"], null);
  const fmtPctSign = v => v === null ? "--" : (((v >= 0 ? "+" : "") + (Math.abs(v) <= 1 ? (v * 100).toFixed(2) : v.toFixed(2)) + "%"));

  const rawProfRecent = Array.isArray(prof.recent_matches) ? prof.recent_matches : (Array.isArray(prof.recentMatches) ? prof.recentMatches : []);
  const hydratedProfCnt = rawProfRecent.filter(r => r && getStr(r, ["map_name","mapName","map"], "")).length;
  const hasProfStubs = rawProfRecent.length > 0 && hydratedProfCnt < rawProfRecent.length;
  let recentAll = rawProfRecent;
  if (mt.recent.length > 0 && (hydratedProfCnt === 0 || hasProfStubs || mt.recent.length > hydratedProfCnt)) {
    const mergedRec = [];
    const seenRec = new Set();
    mt.recent.forEach(r => { if (r.id) seenRec.add(r.id); mergedRec.push(r); });
    rawProfRecent.forEach(r => {
      if (!r || !getStr(r, ["map_name","mapName","map"], "")) return;
      const rid = getStr(r, ["id","gameId"], "");
      if (rid && seenRec.has(rid)) return;
      if (rid) seenRec.add(rid);
      mergedRec.push(r);
    });
    recentAll = mergedRec;
  }
  const recent30 = recentAll.slice(0, 30);
  let wCnt = 0, lCnt = 0, tCnt = 0;
  const mapAgg = {};
  recent30.forEach(rm => {
    const oc = getStr(rm, ["outcome","result"], "").toLowerCase();
    const res = oc === "win" || oc === "w" ? "W" : (oc === "loss" || oc === "lose" || oc === "l" ? "L" : "T");
    if (res === "W") wCnt++; else if (res === "L") lCnt++; else tCnt++;
    const mp = getStr(rm, ["map_name","mapName","map"], "").replace(/^de_|^cs_/i, "").toUpperCase();
    if (mp) {
      if (!mapAgg[mp]) mapAgg[mp] = { mp, cnt: 0, w: 0, l: 0, rSum: 0, rCnt: 0 };
      mapAgg[mp].cnt++;
      if (res === "W") mapAgg[mp].w++; else if (res === "L") mapAgg[mp].l++;
      const rr = getNum(rm, ["leetify_rating","leetifyRating","rating"], null);
      if (rr !== null) { mapAgg[mp].rSum += normalizeRating(rr); mapAgg[mp].rCnt++; }
    }
  });
  const recentMapRows = Object.values(mapAgg).sort((a, b) => b.cnt - a.cnt);
  const formHtml = recent30.slice(0, 18).map(rm => {
    const oc = getStr(rm, ["outcome","result"], "").toLowerCase();
    const cls = oc === "win" || oc === "w" ? "w" : (oc === "loss" || oc === "lose" || oc === "l" ? "l" : "t");
    const mp = getStr(rm, ["map_name","mapName","map"], "").replace(/^de_|^cs_/i, "").toUpperCase();
    return `<span class="ov-wl ${cls}" title="${escapeHtml(mp)}">${cls.toUpperCase()}</span>`;
  }).join("");

  const firstDate = getStr(prof, ["first_match_date"], "").slice(0, 10);
  const avatarUrl = resolvePlayerAvatarUrl(prof);
  const catObj = prof.leetifyRatingCategories && typeof prof.leetifyRatingCategories === "object" ? prof.leetifyRatingCategories : null;

  /* Gauge ring metrics (Aim primary, fallback to estimated skill score) */
  const en = state.lang === "en";
  const gaugeScore = pr.aim > 0 ? pr.aim : Math.round(estComp);
  const gaugeLabel = pr.aim > 0 ? "AIM RATING" : "SKILL SCORE";
  const gaugeCol = statColor(gaugeScore, 70, 50);
  const gR = 42, gC = 2 * Math.PI * gR, gOff = gC * (1 - Math.max(0, Math.min(100, gaugeScore)) / 100);

  /* Hero Banner ELO readout */
  const heroEloNum = curPrem > 0 ? curPrem : (curFcElo > 0 ? curFcElo : predPrem);
  const heroEloLabel = curPrem > 0 ? "CS2 PREMIER" : (curFcElo > 0 ? "FACEIT ELO" : (en ? "EST. PREMIER" : "預測 PREMIER"));
  const heroTierCol = curPrem > 0 ? premierTier(curPrem).col : (curFcElo > 0 ? "#ff6309" : premierTier(predPrem).col);
  const heroMatchCount = Math.max(totalM || 0, games30 || 0, recent30.length || 0, blend.matches || 0);
  const recentWrCalc = (wCnt + lCnt) > 0 ? Math.round((wCnt / (wCnt + lCnt)) * 100) : null;
  const effWr = blend.winRate !== null ? blend.winRate : (wrDisp !== null ? wrDisp : recentWrCalc);
  const effKd = blend.kd !== null ? blend.kd : (kdRatio !== null ? kdRatio : (agg ? agg.kd : null));
  const effHs = blend.hsPct !== null ? blend.hsPct : (hsKillPct !== null ? Math.round(hsKillPct) : (agg ? agg.hsPct : (accHead !== null ? Math.round(accHead) : null)));
  const effHsLbl = (blend.hsPct !== null || hsKillPct !== null || agg) ? "HS%" : "HEAD ACC";
  const kdaDisp = agg ? `${agg.avgK}/${agg.avgD}/${agg.avgA}` : (kastPct !== null ? (kastPct + "%") : "--");
  const kdaLbl = agg ? "K/D/A" : "KAST";
  const kdaSub = agg
    ? (en ? `Last ${agg.cnt}M avg` : `近 ${agg.cnt} 場均 K/D/A`)
    : (hsKillPct !== null ? (en ? `HS Kill ${Math.round(hsKillPct)}%` : `HS擊殺 ${Math.round(hsKillPct)}%`) : (en ? "Round impact" : "回合貢獻率"));
  const adrDisp = blend.adr !== null ? String(blend.adr) : (agg ? String(agg.adr) : (reactMs !== null ? (Math.round(reactMs) + "ms") : (preaim !== null ? (preaim.toFixed(1) + "°") : "--")));
  const adrLbl = (blend.adr !== null || agg) ? "ADR" : (reactMs !== null ? "REACTION" : "PREAIM");
  const adrSub = (blend.adr !== null || agg)
    ? (en ? `Avg ${bench.adr}` : `均傷 · 均標 ${bench.adr}`)
    : (reactMs !== null ? (en ? `Avg ${bench.ttd}ms` : `均標 ${bench.ttd}ms`) : (en ? `Avg ${bench.preaim}°` : `均標 ${bench.preaim}°`));
  const openPosDisp = openVal !== null ? fmtPctSign(openVal) : (pr.pos > 0 ? String(pr.pos) : (ctOpen !== null ? (Math.round(ctOpen) + "%") : "--"));
  const openPosLbl = openVal !== null ? "OPENING" : (pr.pos > 0 ? "POSITIONING" : "CT OPENING");
  const openPosSub = (ctOpen !== null && tOpen !== null) ? `CT ${Math.round(ctOpen)}% · T ${Math.round(tOpen)}%` : (pr.pos > 0 ? (en ? "Positioning score" : "身位站位評分") : (en ? "Opening impact" : "首殺影響力"));
  const leetTier = leetRat !== null ? ratingTier(leetRat) : { col: "var(--text-bright)", bg: "var(--surface-2)", lbl: "--" };
  const activeTab = state.overallTab || "summary";
  const tmsList = (Array.isArray(prof.recent_teammates) ? prof.recent_teammates : (Array.isArray(prof.teammates) ? prof.teammates : [])).filter(tm => {
    const tSid = getStr(tm, ["steam64_id","steam64Id","id"], "");
    return tSid && tSid !== sid;
  }).slice(0, 4);
  state.profilePerfSeries = recent30;
  state.profilePerfHoverIdx = -1;

  const recentRowsHtml = recent30.length ? recent30.map(rm => {
    const oc = getStr(rm, ["outcome","result"], "").toLowerCase();
    const res = oc === "win" || oc === "w" ? "WIN" : (oc === "loss" || oc === "lose" || oc === "l" ? "LOSS" : "DRAW");
    const rCls = res === "WIN" ? "res-win" : (res === "LOSS" ? "res-loss" : "res-tie");
    const mp = getStr(rm, ["map_name","mapName","map"], "MAP").replace(/^de_|^cs_/i, "").toUpperCase();
    const sc = Array.isArray(rm.score) && rm.score.length >= 2 ? `${rm.score[0]} : ${rm.score[1]}` : "--";
    const src = getStr(rm, ["data_source","dataSource"], "").replace(/matchmaking/i, "MM").toUpperCase();
    const rRaw = getNum(rm, ["leetify_rating","leetifyRating","rating"], null);
    const rVal = rRaw !== null ? normalizeRating(rRaw) : null;
    const rMs = msNorm(getNum(rm, ["reaction_time_ms"], null));
    const rPre = getNum(rm, ["preaim"], null);
    const dt = parseMatchDate(rm);
    const dtTxt = dt ? formatShortDate(dt) : "";
    return `<div class="ov-recent-row">
      <span>${renderMapIcon(mp, 20)}</span>
      <span style="font-weight:800;color:var(--text-bright);overflow:hidden;text-overflow:ellipsis;white-space:nowrap;">${escapeHtml(mp)}</span>
      <span><span class="res-tag ${rCls}" style="padding:2px 6px;font-size:9.5px;">${res}</span></span>
      <span class="num" style="color:var(--text-bright);">${escapeHtml(sc)}</span>
      <span class="num ov-recent-hide-sm" style="font-size:10px;color:var(--muted);">${escapeHtml(src || '--')}</span>
      <span class="num ov-recent-hide-sm" style="font-size:10px;color:var(--text-sub);">${rPre!==null?(rPre.toFixed(1)+'°'):''}${rMs!==null?(' · '+Math.round(rMs)+'ms'):''}${dtTxt?(' · '+dtTxt):''}</span>
      <span class="ov-recent-rat" style="color:${rVal!==null?(rVal>=0?'var(--up-bright)':'var(--down)'):'var(--muted)'};">${rVal!==null?((rVal>=0?'+':'')+rVal.toFixed(2)):'--'}</span>
    </div>`;
  }).join("") : `<div style="padding:22px;text-align:center;color:var(--muted);">${en ? 'No recent match data yet' : '尚無近期對局資料'}</div>`;

  body.innerHTML = `
    <div class="ov-faceit-grid">
      <!-- LEFT SIDEBAR -->
      <aside class="ov-side">
        <div class="ov-hero-card">
          <div class="ov-hero-cover"></div>
          <div class="ov-hero-body">
            <div class="ov-avatar-lg">${renderPlayerAvatarInner(avatarUrl, name, sid, 28)}</div>
            <div class="ov-player-name">
              <span class="no-i18n">${escapeHtml(name)}</span>
              ${prof.isProPlan ? '<span class="badge-me" style="background:rgba(245,158,11,0.2);color:var(--amber);border:1px solid rgba(245,158,11,0.4);">PRO</span>' : ''}
              ${(() => { const b = extractPlayerBans(prof); return b.banned ? `<span class="ban-pill" title="${escapeHtml(b.label)}">🚫 BANNED</span>` : ''; })()}
            </div>
            ${(() => {
              const pn = (state.playerNotes && state.playerNotes[sid]) || null;
              const safeOvName = escapeHtml(name).replace(/\\/g, "\\\\").replace(/'/g, "\\'").replace(/"/g, "&quot;");
              const isSelfProf = sid === state.steam64;
              const isF = isSavedFriend(sid);
              return `<div style="display:flex;align-items:center;justify-content:center;gap:5px;flex-wrap:wrap;">
                ${!isSelfProf ? `<button type="button" class="p-inspect-btn pc-star-btn${isF?' is-friend':''}" onclick="toggleSavedFriend('${escapeHtml(sid)}','${safeOvName}',event)">${isF ? (en ? '★ Friend' : '★ 已是好友') : (en ? '☆ Add Friend' : '☆ 加好友')}</button>` : ''}
                ${pn && pn.tag ? `<span class="note-pill" title="${escapeHtml(pn.note || '')}" onclick="openPlayerNoteModal('${escapeHtml(sid)}','${safeOvName}')">🏷️ ${escapeHtml(pn.tag)}</span>` : ''}
                <button type="button" class="p-inspect-btn" onclick="openPlayerNoteModal('${escapeHtml(sid)}','${safeOvName}')">${en ? '+ Tag / Note' : '🏷️ 標籤備註'}</button>
              </div>`;
            })()}
            <div class="ov-player-meta">${firstDate ? (en ? `First match ${firstDate}` : `首次對局 ${firstDate}`) : `ID ${escapeHtml(sid.slice(-8))}`}</div>
            <button type="button" class="btn btn-primary ov-side-cta" onclick="openProfileInWeb('${escapeHtml(sid)}')">${en ? 'View on Leetify' : '在 Leetify 查看'}</button>
            ${renderExternalSourcesCardHtml(prof, sid)}
            <div class="ov-icon-actions">
              <button type="button" class="ov-icon-btn" title="Steam64: ${escapeHtml(sid)}" onclick="copySteam64('${escapeHtml(sid)}', this)">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round"><rect x="9" y="9" width="13" height="13" rx="2"/><path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1"/></svg>
                <span>${en ? 'Copy ID' : '複製 ID'}</span>
              </button>
              <button type="button" class="ov-icon-btn" onclick="refreshOverallModal()">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round"><path d="M21 12a9 9 0 1 1-2.64-6.36"/><polyline points="21 3 21 9 15 9"/></svg>
                <span>${en ? 'Refresh' : '更新'}</span>
              </button>
              <button type="button" class="ov-icon-btn" onclick="openSteamProfile('${escapeHtml(sid)}')">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round"><path d="M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6"/><polyline points="15 3 21 3 21 9"/><line x1="10" y1="14" x2="21" y2="3"/></svg>
                <span>Steam</span>
              </button>
            </div>
          </div>
        </div>

        <div class="ov-side-card">
          <div class="ov-side-hdr"><span>${en ? 'GAME HISTORY' : '對戰概覽'}</span><span>CS2</span></div>
          <div class="ov-mode-item">
            <div class="ov-mode-top">
              <span class="ov-mode-name">CS2 Matches</span>
              <span class="ov-side-val num" style="color:var(--text-bright);">${heroMatchCount ? heroMatchCount.toLocaleString('en-US') : '--'}</span>
            </div>
            <div class="ov-mode-top" style="font-size:10.5px;color:var(--text-sub);">
              <span>${wr30 !== null ? (en ? 'Last 30M Win%' : '近30場勝率') : (en ? 'All-Time Win%' : '總勝率')}</span>
              <span class="num" style="color:${(effWr||0)>=50?'var(--up-bright)':'var(--down)'};">${effWr !== null ? effWr + '%' : '--'}</span>
            </div>
            <div class="ov-wr-bar"><div class="ov-wr-fill" style="width:${effWr !== null ? effWr : 0}%;background:${(effWr||0)>=50?'var(--up-bright)':'var(--down)'};"></div></div>
            ${wr30 !== null && wrAll !== null ? `<div class="num" style="font-size:9.5px;color:var(--muted);">${en ? `All-Time ${wrAll}%` : `全部場次 ${wrAll}%`}</div>` : ''}
          </div>

          <div class="ov-mode-item">
            <div class="ov-mode-top">
              <span class="ov-mode-name">Premier</span>
              <div>${curPrem > 0 ? renderPremierBadge(curPrem) : `<span style="font-size:9px;color:var(--muted);margin-right:4px;">${en ? 'Est' : '預測'}</span>${renderPremierBadge(predPrem)}`}</div>
            </div>
            ${peak.premier > 0 ? `<div class="ov-mode-top" style="font-size:10px;color:var(--muted);"><span>${en ? 'Peak' : '最高'}</span><span class="num" style="color:var(--amber);">${peak.premier.toLocaleString('en-US')}</span></div>` : ''}
          </div>

          <div class="ov-mode-item">
            <div class="ov-mode-top">
              <span class="ov-mode-name">FACEIT</span>
              <div style="display:flex;align-items:center;gap:5px;">
                ${curFcElo > 0 ? `<span class="num" style="font-size:11px;color:var(--text-bright);">${curFcElo.toLocaleString('en-US')}</span>` : ''}
                ${renderFaceitIcon(curFc > 0 ? curFc : predFc)}
              </div>
            </div>
            ${r20 ? `<div class="ov-mode-top" style="font-size:9.5px;color:var(--muted);"><span>${en ? '20M Wt 1.65x' : '前20場預測'}</span><span class="num" style="color:var(--accent1);">A${Math.round(r20.aim)} / U${Math.round(r20.util)}</span></div>` : ''}
          </div>
        </div>

        <div class="ov-side-card">
          <div class="ov-side-hdr"><span>${en ? 'QUICK TELEMETRY' : '槍法快覽'}</span><span>vs ${escapeHtml(bench.label)}</span></div>
          <div class="ov-side-tel-grid">
            <div class="ov-side-tel-item"><span class="ov-side-tel-k">TTD</span><span class="ov-side-tel-v" style="color:${cmpCol(reactMs,bench.ttd,true)}">${reactMs!==null?Math.round(reactMs)+'ms':'--'}</span></div>
            <div class="ov-side-tel-item"><span class="ov-side-tel-k">Preaim</span><span class="ov-side-tel-v" style="color:${cmpCol(preaim,bench.preaim,true)}">${preaim!==null?preaim.toFixed(1)+'°':'--'}</span></div>
            <div class="ov-side-tel-item"><span class="ov-side-tel-k">CS%</span><span class="ov-side-tel-v" style="color:${cmpCol(csGood,bench.csGood,false)}">${csGood!==null?Math.round(csGood)+'%':'--'}</span></div>
            <div class="ov-side-tel-item"><span class="ov-side-tel-k">${en ? 'Head Acc' : '爆頭準度'}</span><span class="ov-side-tel-v" style="color:${cmpCol(accHead,bench.accHead,false)}">${accHead!==null?Math.round(accHead)+'%':'--'}</span></div>
            <div class="ov-side-tel-item"><span class="ov-side-tel-k">${en ? 'Spotted' : '鎖敵命中'}</span><span class="ov-side-tel-v" style="color:${cmpCol(accSpot,bench.accSpot,false)}">${accSpot!==null?Math.round(accSpot)+'%':'--'}</span></div>
            <div class="ov-side-tel-item"><span class="ov-side-tel-k">${en ? 'Trade%' : '補槍率'}</span><span class="ov-side-tel-v" style="color:${cmpCol(tradeKill,bench.trade,false)}">${tradeKill!==null?Math.round(tradeKill)+'%':'--'}</span></div>
          </div>
          <div style="display:flex;justify-content:space-between;font-size:10.5px;padding-top:4px;border-top:1px solid var(--border);">
            <span style="color:var(--text-sub);">T <b class="num" style="color:${(tRat||0)>=0?'var(--up-bright)':'var(--down)'};">${tRat!==null?((tRat>=0?'+':'')+tRat.toFixed(2)):'--'}</b></span>
            <span style="color:var(--text-sub);">CT <b class="num" style="color:${(ctRat||0)>=0?'var(--up-bright)':'var(--down)'};">${ctRat!==null?((ctRat>=0?'+':'')+ctRat.toFixed(2)):'--'}</b></span>
            <span style="color:var(--text-sub);">KAST <b class="num" style="color:var(--text-bright);">${kastPct!==null?kastPct+'%':'--'}</b></span>
          </div>
        </div>

        ${tmsList.length ? `<div class="ov-side-card">
          <div class="ov-side-hdr"><span>${en ? 'RECENT TEAMMATES' : '常駐隊友'}</span><span>${tmsList.length}</span></div>
          <div style="display:flex;flex-direction:column;gap:5px;">
            ${tmsList.map(tm => {
              const tSid = getStr(tm, ["steam64_id","steam64Id","id"], "");
              const tName = resolveFriendDisplayName(tSid, getStr(tm, ["name","username"], tSid.slice(-6)));
              const tCnt = getNum(tm, ["recent_matches_count","recentMatchesCount","matches","count"], 0);
              const safeTm = escapeHtml(tName).replace(/\\/g, "\\\\").replace(/'/g, "\\'").replace(/"/g, "&quot;");
              return `<button type="button" class="ov-tm-row" onclick="viewFriendProfile('${escapeHtml(tSid)}','${safeTm}')">
                <span class="no-i18n" style="font-size:11px;font-weight:700;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;">${escapeHtml(tName)}</span>
                <span class="num" style="font-size:10px;color:var(--muted);flex-shrink:0;">${tCnt ? (tCnt + 'M') : '→'}</span>
              </button>`;
            }).join("")}
          </div>
        </div>` : ""}
      </aside>

      <!-- RIGHT MAIN CONTENT -->
      <div class="ov-main">
        <div class="ov-subtabs">
          <button type="button" class="ov-subtab ${activeTab==='summary'?'active':''}" data-ovtab="summary" onclick="switchOverallTab('summary')">${en ? 'Summary' : '總覽'}</button>
          <button type="button" class="ov-subtab ${activeTab==='aimutil'?'active':''}" data-ovtab="aimutil" onclick="switchOverallTab('aimutil')">${en ? 'Aim & Util' : '瞄準與道具'}</button>
          <button type="button" class="ov-subtab ${activeTab==='maps'?'active':''}" data-ovtab="maps" onclick="switchOverallTab('maps')">${en ? 'Maps' : '地圖段位'}</button>
          <button type="button" class="ov-subtab ${activeTab==='recent'?'active':''}" data-ovtab="recent" onclick="switchOverallTab('recent')">${en ? 'Recent' : '近期對局'}${recent30.length ? ` (${recent30.length})` : ''}</button>
          <button type="button" class="ov-subtab ${activeTab==='compare'?'active':''}" data-ovtab="compare" onclick="switchOverallTab('compare')">${en ? '1v1 Compare' : '1v1 對比'}</button>
        </div>

        <!-- TAB 1: SUMMARY -->
        <div class="ov-tab-pane ${activeTab==='summary'?'':'hidden'}" data-ovpane="summary">
          <div class="ov-top-row">
            <div class="ov-gauge-card">
              <div class="ov-gauge-wrap">
                <svg class="ov-gauge-svg" viewBox="0 0 104 104">
                  <circle cx="52" cy="52" r="${gR}" fill="none" stroke="var(--track-bg)" stroke-width="7"/>
                  <circle cx="52" cy="52" r="${gR}" fill="none" stroke="${gaugeCol}" stroke-width="7" stroke-dasharray="${gC.toFixed(1)}" stroke-dashoffset="${gOff.toFixed(1)}" stroke-linecap="round"/>
                </svg>
                <div class="ov-gauge-center">
                  <span class="ov-gauge-num num" style="color:${gaugeCol};">${gaugeScore}</span>
                </div>
              </div>
              <span class="ov-gauge-sub">${gaugeLabel}</span>
              <div class="num" style="font-size:10px;color:var(--text-sub);">Util ${pr.util || '--'} · Pos ${pr.pos || '--'}</div>
            </div>

            <div class="ov-rank-banner">
              <div class="ov-rank-left">
                <div style="transform:scale(1.35);transform-origin:left center;margin-right:8px;">${renderFaceitIcon(curFc > 0 ? curFc : predFc)}</div>
                <div>
                  <div style="display:flex;align-items:center;gap:6px;flex-wrap:wrap;">
                    <span style="font-size:10px;font-weight:800;color:var(--muted);letter-spacing:0.6px;">${heroEloLabel}</span>
                    ${curPrem > 0 ? renderPremierBadge(curPrem) : renderPremierBadge(predPrem)}
                    ${peak.premier > 0 ? `<span class="peak-pill">PEAK ${peak.premier.toLocaleString('en-US')}</span>` : ''}
                    ${blend.extCount > 0 ? `<span class="mix-pill" title="${escapeHtml(blend.extNames.join(' + '))}">${blend.totalSources}${en ? ' Sources Blended' : ' 來源混合'}</span>` : ''}
                  </div>
                  <div class="ov-rank-elo num" style="color:${heroTierCol};margin-top:4px;">${heroEloNum.toLocaleString('en-US')}</div>
                  <div class="ov-rank-meta" style="margin-top:2px;">${hasAnyRank ? (en ? 'Current Premier / FACEIT' : '目前官牌 / FACEIT') : (en ? 'Est. Premier / FACEIT' : '預測官牌 / FACEIT')}${r20 ? (en ? ` · 20M Wt ${predPrem.toLocaleString('en-US')}` : ` · 前20場預測 ${predPrem.toLocaleString('en-US')}`) : ''}</div>
                </div>
              </div>
              <div class="ov-rank-right">
                <div class="ov-rank-stat num">${heroMatchCount ? heroMatchCount.toLocaleString('en-US') : '--'} Matches</div>
                <div class="ov-rank-stat num" style="color:${(effWr||0)>=50?'var(--up-bright)':'var(--down)'};">${effWr !== null ? effWr + '% Win rate' : '--'}</div>
                <div class="ov-rank-meta">T <b style="color:${(tRat||0)>=0?'var(--up-bright)':'var(--down)'};">${tRat!==null?((tRat>=0?'+':'')+tRat.toFixed(2)):'--'}</b> · CT <b style="color:${(ctRat||0)>=0?'var(--up-bright)':'var(--down)'};">${ctRat!==null?((ctRat>=0?'+':'')+ctRat.toFixed(2)):'--'}</b></div>
              </div>
            </div>
          </div>

          <div class="ov-perf-card">
            <div class="ov-perf-hdr">
              <div style="display:flex;align-items:center;gap:8px;flex-wrap:wrap;">
                <span class="ov-card-title">${en ? 'Recent Performance' : '近期表現'}</span>
                <span class="num" style="font-size:10px;color:var(--muted);">Last ${recent30.length || games30 || 0} Matches</span>
                <span id="ovPerfHover" class="num" style="font-size:10.5px;color:var(--accent1);"></span>
              </div>
              <div class="ov-wl-pills">
                <span class="ov-pill ov-pill-w">W ${wCnt}</span>
                <span class="ov-pill ov-pill-l">L ${lCnt}</span>
                ${tCnt > 0 ? `<span class="ov-pill ov-pill-t">T ${tCnt}</span>` : ''}
              </div>
            </div>
            <div class="ov-chart-box"><canvas id="ovPerfCanvas"></canvas></div>
            ${formHtml ? `<div style="display:flex;align-items:center;gap:4px;flex-wrap:wrap;padding-top:2px;">${formHtml}</div>` : ''}
          </div>

          <div class="ov-bottom-row">
            <div class="ov-feat-card">
              <div>
                <div style="font-size:10px;font-weight:800;color:var(--muted);letter-spacing:0.5px;margin-bottom:6px;">LEETIFY RATING (${games30 ? (en ? 'Last 30M' : '近30場') : 'Profile'})</div>
                <div class="ov-feat-top">
                  <span class="ov-feat-pill num" style="background:${leetTier.bg};color:${leetTier.col};">${leetRat!==null?((leetRat>=0?'+':'')+leetRat.toFixed(2)):'--'}</span>
                  ${buildMiniSparklineSvg(recent30, (leetRat || 0) >= 0)}
                </div>
              </div>
              <div class="ov-feat-rows">
                ${bars.map(([l, v]) => {
                  const refV = l === 'Aim' ? bench.aim : (l === 'Utility' ? bench.util : 50);
                  return `<div class="ov-feat-row">
                    <div class="ov-feat-row-hdr"><span style="color:var(--text-sub);">${l}</span><span class="num" style="color:${cmpCol(v,refV,false)};">${v} <span style="font-size:9px;color:var(--muted);">/ ${refV}</span></span></div>
                    <div class="tb-track" style="height:5px;position:relative;overflow:visible;"><div class="tb-fill" style="width:${v}%;background:${cmpCol(v,refV,false)};"></div><div style="position:absolute;left:${refV}%;top:-1.5px;width:2px;height:8px;background:var(--text-bright);opacity:0.65;border-radius:1px;"></div></div>
                  </div>`;
                }).join('')}
                <div style="display:flex;justify-content:space-between;padding-top:4px;border-top:1px solid var(--border);font-size:10.5px;">
                  <span style="color:var(--text-sub);">Clutch <b class="num" style="color:${(clutchVal||0)>=0?'var(--up-bright)':'var(--down)'};">${fmtPctSign(clutchVal)}</b></span>
                  <span style="color:var(--text-sub);">Open <b class="num" style="color:${(openVal||0)>=0?'var(--up-bright)':'var(--down)'};">${fmtPctSign(openVal)}</b></span>
                </div>
              </div>
            </div>

            <div class="ov-kpi-grid-6">
              <div class="ov-stat-tile">
                <div class="ov-stat-tile-lbl">${kdaLbl}</div>
                <div class="ov-stat-tile-val num">${kdaDisp}</div>
                <div class="ov-stat-tile-sub">${kdaSub}</div>
              </div>
              <div class="ov-stat-tile">
                <div class="ov-stat-tile-lbl">K/D</div>
                <div class="ov-stat-tile-val num" style="color:${effKd!==null?(effKd>=1?'var(--up-bright)':'var(--down)'):'var(--text-bright)'};">${effKd!==null?effKd.toFixed(2):'--'}</div>
                <div class="ov-stat-tile-sub">${en ? `Avg ${bench.kd.toFixed(2)}` : `均標 ${bench.kd.toFixed(2)}`}</div>
              </div>
              <div class="ov-stat-tile">
                <div class="ov-stat-tile-lbl">${openPosLbl}</div>
                <div class="ov-stat-tile-val num" style="color:${openVal!==null?(openVal>=0?'var(--up-bright)':'var(--down)'):'var(--text-bright)'};">${openPosDisp}</div>
                <div class="ov-stat-tile-sub">${openPosSub}</div>
              </div>
              <div class="ov-stat-tile">
                <div class="ov-stat-tile-lbl">${effHsLbl}</div>
                <div class="ov-stat-tile-val num" style="color:${cmpCol(effHs, effHsLbl==='HS%'?bench.hsKill:bench.accHead, false)};">${effHs!==null?(effHs+'%'):'--'}</div>
                <div class="ov-stat-tile-sub">${en ? `Avg ${effHsLbl==='HS%'?bench.hsKill:bench.accHead}%` : `均標 ${effHsLbl==='HS%'?bench.hsKill:bench.accHead}%`}</div>
              </div>
              <div class="ov-stat-tile">
                <div class="ov-stat-tile-lbl">${adrLbl}</div>
                <div class="ov-stat-tile-val num">${adrDisp}</div>
                <div class="ov-stat-tile-sub">${adrSub}</div>
              </div>
              <div class="ov-stat-tile">
                <div class="ov-stat-tile-lbl">WIN RATE</div>
                <div class="ov-stat-tile-val num" style="color:${(effWr||0)>=50?'var(--up-bright)':'var(--down)'};">${effWr!==null?(effWr+'%'):'--'}</div>
                <div class="ov-stat-tile-sub">${(wCnt+lCnt)>0?(en ? `Last ${wCnt+lCnt+tCnt}M ${wCnt}W-${lCnt}L` : `近${wCnt+lCnt+tCnt}場 ${wCnt}W-${lCnt}L`):(en ? `Total ${totalM||'--'}` : `總場次 ${totalM||'--'}`)}</div>
              </div>
            </div>
          </div>
          ${renderProfileBlendCardHtml(prof, sid, blend)}
          <div class="ov-sec">
            ${renderCoachingCardHtml({
              csGood: csGood, preaim: preaim, ttd: reactMs,
              uDeath: uDeath, trade: tradeKill, spray: sprayAcc, util: pr.util > 0 ? pr.util : null
            }, bench, { sampleSize: mt.cnt || recent30.length || 0 })}
          </div>
        </div>

        <!-- TAB 2: AIM & UTILITY TELEMETRY -->
        <div class="ov-tab-pane ${activeTab==='aimutil'?'':'hidden'}" data-ovpane="aimutil">
          <div class="ov-grid-2">
            <div class="ov-sec">
              <div class="ov-sec-hdr"><span>基礎能力與進階細項</span><span class="num" style="color:var(--muted);">牌位均標 ${escapeHtml(bench.label)}</span></div>
              <div style="display:flex;flex-direction:column;gap:7px;">
                ${bars.map(([l,v]) => {
                  const refV = l === 'Aim' ? bench.aim : (l === 'Utility' ? bench.util : 50);
                  return `<div class="tb-row" style="grid-template-columns:72px 1fr 78px;font-size:11px;gap:8px;align-items:center;"><span style="color:var(--text-sub);">${l}</span><div class="tb-track" style="height:6px;position:relative;overflow:visible;"><div class="tb-fill" style="width:${v}%;background:${cmpCol(v,refV,false)}"></div><div title="均標 ${refV}" style="position:absolute;left:${refV}%;top:-2px;width:2px;height:10px;background:var(--text-bright);opacity:0.75;border-radius:1px;"></div></div><span class="num" style="text-align:right;font-weight:700;color:${cmpCol(v,refV,false)}">${v}${benchTag(refV)}</span></div>`;
                }).join("")}
                <div class="ov-stat-row"><span class="ov-stat-k">Clutch</span><span class="ov-stat-v" style="color:${(clutchVal||0)>=0?'var(--up-bright)':'var(--down)'}">${fmtPctSign(clutchVal)}</span></div>
                <div class="ov-stat-row"><span class="ov-stat-k">Opening</span><span class="ov-stat-v" style="color:${(openVal||0)>=0?'var(--up-bright)':'var(--down)'}">${fmtPctSign(openVal)}</span></div>
              </div>
            </div>

            <div class="ov-sec">
              <div class="ov-sec-hdr"><span>瞄準與對槍細節</span><span class="num" style="color:var(--muted);">vs ${escapeHtml(bench.label)}</span></div>
              <div class="ov-stat-grid">
                <div class="ov-stat-row"><span class="ov-stat-k">爆頭準度</span><span class="ov-stat-v" style="color:${cmpCol(accHead,bench.accHead,false)}">${accHead!==null?Math.round(accHead)+'%':'--'}${benchTag(bench.accHead+'%')}</span></div>
                <div class="ov-stat-row"><span class="ov-stat-k">鎖敵命中</span><span class="ov-stat-v" style="color:${cmpCol(accSpot,bench.accSpot,false)}">${accSpot!==null?Math.round(accSpot)+'%':'--'}${benchTag(bench.accSpot+'%')}</span></div>
                <div class="ov-stat-row"><span class="ov-stat-k">掃射控槍</span><span class="ov-stat-v" style="color:${cmpCol(sprayAcc,bench.sprayAcc,false)}">${sprayAcc!==null?Math.round(sprayAcc)+'%':'--'}${benchTag(bench.sprayAcc+'%')}</span></div>
                <div class="ov-stat-row"><span class="ov-stat-k">急停命中</span><span class="ov-stat-v" style="color:${cmpCol(csGood,bench.csGood,false)}">${csGood!==null?Math.round(csGood)+'%':'--'}${benchTag(bench.csGood+'%')}</span></div>
                <div class="ov-stat-row"><span class="ov-stat-k">預瞄角度</span><span class="ov-stat-v" style="color:${cmpCol(preaim,bench.preaim,true)}">${preaim!==null?preaim.toFixed(2)+'°':'--'}${benchTag(bench.preaim+'°')}</span></div>
                <div class="ov-stat-row"><span class="ov-stat-k">反應時間</span><span class="ov-stat-v" style="color:${cmpCol(reactMs,bench.ttd,true)}">${reactMs!==null?Math.round(reactMs)+' ms':'--'}${benchTag(bench.ttd+'ms')}</span></div>
                <div class="ov-stat-row"><span class="ov-stat-k">補槍成功率</span><span class="ov-stat-v" style="color:${cmpCol(tradeKill,bench.trade,false)}">${tradeKill!==null?Math.round(tradeKill)+'%':'--'}${benchTag(bench.trade+'%')}</span></div>
                <div class="ov-stat-row"><span class="ov-stat-k">HS擊殺%</span><span class="ov-stat-v" style="color:${cmpCol(hsKillPct,bench.hsKill,false)}">${hsKillPct!==null?Math.round(hsKillPct)+'%':'--'}${benchTag(bench.hsKill+'%')}</span></div>
                <div class="ov-stat-row"><span class="ov-stat-k">總命中率</span><span class="ov-stat-v" style="color:${cmpCol(accAll,bench.accAll,false)}">${accAll!==null?Math.round(accAll)+'%':'--'}${benchTag(bench.accAll+'%')}</span></div>
                <div class="ov-stat-row"><span class="ov-stat-k">CT / T 首殺</span><span class="ov-stat-v">${ctOpen!==null?Math.round(ctOpen)+'%':'--'} / ${tOpen!==null?Math.round(tOpen)+'%':'--'}</span></div>
              </div>
            </div>
          </div>

          <div class="ov-grid-2">
            <div class="ov-sec">
              <div class="ov-sec-hdr"><span>道具品質評分</span><span class="num" style="color:${statColor(uQual||0,65,45)}">${uQual!==null?uQual:'--'}</span></div>
              <div class="ov-stat-row"><span class="ov-stat-k">閃光助攻擊殺</span><span class="ov-stat-v" style="color:${cmpCol(flKill,bench.flKill,false)}">${flKill!==null?Math.round(flKill)+'%':'--'}${benchTag(bench.flKill+'%')}</span></div>
              <div class="ov-stat-row"><span class="ov-stat-k">每顆閃白敵人</span><span class="ov-stat-v" style="color:${cmpCol(flFoe,bench.flFoe,false)}">${flFoe!==null?flFoe.toFixed(2):'--'}${benchTag(bench.flFoe.toFixed(2))}</span></div>
              <div class="ov-stat-row"><span class="ov-stat-k">每顆閃白隊友</span><span class="ov-stat-v" style="color:${cmpCol(flFr,bench.flFr,true)}">${flFr!==null?flFr.toFixed(2):'--'}${benchTag(bench.flFr.toFixed(2))}</span></div>
              <div class="ov-stat-row"><span class="ov-stat-k">閃白平均時長</span><span class="ov-stat-v" style="color:${cmpCol(flDur,bench.flDur,false)}">${flDur!==null?flDur.toFixed(1)+'s':'--'}${benchTag(bench.flDur.toFixed(1)+'s')}</span></div>
              <div class="ov-stat-row"><span class="ov-stat-k">手雷對敵均傷</span><span class="ov-stat-v" style="color:${cmpCol(heFoe,bench.heFoe,false)}">${heFoe!==null?heFoe.toFixed(2):'--'}${benchTag(bench.heFoe.toFixed(2))}</span></div>
              <div class="ov-stat-row"><span class="ov-stat-k">手雷誤傷隊友</span><span class="ov-stat-v" style="color:${cmpCol(heFr,bench.heFr,true)}">${heFr!==null?heFr.toFixed(2):'--'}${benchTag(bench.heFr.toFixed(2))}</span></div>
              <div class="ov-stat-row"><span class="ov-stat-k">陣亡未用道具</span><span class="ov-stat-v" style="color:${cmpCol(uDeath,bench.uDeath,true)}">${uDeath!==null?'$'+Math.round(uDeath):'--'}${benchTag('$'+bench.uDeath)}</span></div>
            </div>

            <div class="ov-sec">
              <div class="ov-sec-hdr"><span>道具投擲數量</span><span class="num" style="color:${statColor(uQuant||0,65,45)}">${uQuant!==null?uQuant:'--'}</span></div>
              ${totalUtilThrown ? `
                <div style="display:flex;justify-content:space-between;align-items:baseline;"><span style="font-size:11px;color:var(--text-sub);">總投擲</span><span class="num" style="font-size:18px;font-weight:800;color:var(--text-bright);">${totalUtilThrown}</span></div>
                <div class="ov-util-bar">
                  <div style="width:${(nFl||0)/totalUtilThrown*100}%;background:#26c6da;"></div>
                  <div style="width:${(nHe||0)/totalUtilThrown*100}%;background:#f59e0b;"></div>
                  <div style="width:${(nSm||0)/totalUtilThrown*100}%;background:#4c7dff;"></div>
                  <div style="width:${(nMo||0)/totalUtilThrown*100}%;background:#f23645;"></div>
                </div>
                <div class="ov-stat-row"><span class="ov-stat-k" style="color:#26c6da;">閃光彈</span><span class="ov-stat-v">${nFl||0}</span></div>
                <div class="ov-stat-row"><span class="ov-stat-k" style="color:#f59e0b;">手雷</span><span class="ov-stat-v">${nHe||0}</span></div>
                <div class="ov-stat-row"><span class="ov-stat-k" style="color:#4c7dff;">煙霧彈</span><span class="ov-stat-v">${nSm||0}</span></div>
                <div class="ov-stat-row"><span class="ov-stat-k" style="color:#f23645;">燃燒彈</span><span class="ov-stat-v">${nMo||0}</span></div>
              ` : `
                <div class="ov-stat-row"><span class="ov-stat-k">閃光彈 / 場</span><span class="ov-stat-v">${flPerMatch!==null?flPerMatch.toFixed(1):'--'}</span></div>
                <div style="font-size:10.5px;color:var(--muted);padding-top:4px;">Click Refresh to sync full 30-match grenade totals from Leetify Web.</div>
              `}
              ${catObj ? (() => {
                const entries = Object.entries(catObj).map(([k,v]) => [k, Number(v) || 0]).sort((a,b) => b[1] - a[1]);
                const maxAbs = Math.max(1, ...entries.map(e => Math.abs(e[1])));
                return `<div class="ov-sec-hdr" style="margin-top:8px;"><span>評分影響分類</span><span class="num" style="color:var(--muted);">GAINED / LOST</span></div><div style="display:flex;flex-direction:column;gap:4px;">${entries.slice(0,8).map(([k,v]) => `<div style="display:grid;grid-template-columns:105px 1fr 46px;align-items:center;gap:6px;font-size:10.5px;"><span style="color:var(--text-sub);white-space:nowrap;overflow:hidden;text-overflow:ellipsis;">${escapeHtml(k)}</span><div style="height:6px;background:var(--track-bg);border-radius:999px;position:relative;overflow:hidden;"><div style="position:absolute;top:0;bottom:0;left:50%;width:1px;background:var(--border-strong);"></div><div style="position:absolute;top:0;bottom:0;${v>=0?`left:50%;width:${Math.min(50,(v/maxAbs)*50)}%;background:var(--up-bright);`:`right:50%;width:${Math.min(50,(Math.abs(v)/maxAbs)*50)}%;background:var(--down);`}"></div></div><span class="num" style="text-align:right;font-weight:700;color:${v>=0?'var(--up-bright)':'var(--down)'}">${v>=0?'+':''}${v.toFixed(1)}</span></div>`).join('')}</div>`;
              })() : ''}
            </div>
          </div>
        </div>

        <!-- TAB 3: MAPS -->
        <div class="ov-tab-pane ${activeTab==='maps'?'':'hidden'}" data-ovpane="maps">
          <div class="ov-sec">
            <div class="ov-sec-hdr"><span>${en ? 'Map Veto Recommendation & Recent Pool' : '地圖 Ban / Pick 建議與近期表現'}</span><span class="num" style="color:var(--muted);">LAST ${recent30.length} MATCHES</span></div>
            ${renderMapVetoHtml(recentMapRows)}
            ${recentMapRows.length ? (() => {
              const veto = computeMapVetoAdvice(recentMapRows);
              return `<div class="tv-table-wrap"><table class="tv-table"><thead><tr><th>地圖</th><th class="r">場次</th><th class="r">勝-敗</th><th class="r">勝率</th><th class="r">Rating</th><th class="r">建議</th></tr></thead><tbody>${recentMapRows.map(mr => {
                const wrM = (mr.w + mr.l) > 0 ? Math.round((mr.w / (mr.w + mr.l)) * 100) : null;
                const avgR = mr.rCnt > 0 ? (mr.rSum / mr.rCnt) : null;
                const role = veto.roleByMap[mr.mp];
                const roleBadge = role === 'pick' ? `<span style="color:var(--up-bright);font-weight:800;">⭐ ${en?'BEST PICK':'首選'}</span>` : (role === 'comfort' ? `<span style="color:var(--accent1);font-weight:700;">🛡️ ${en?'COMFORT':'副選'}</span>` : (role === 'ban' ? `<span style="color:var(--down);font-weight:800;">🚫 ${en?'PERMABAN':'永Ban'}</span>` : '--'));
                return `<tr><td class="txt"><span style="display:inline-flex;align-items:center;gap:6px;">${renderMapIcon(mr.mp, 18)}<span>${escapeHtml(mr.mp)}</span></span></td><td class="r">${mr.cnt}</td><td class="r">${mr.w}-${mr.l}</td><td class="r" style="color:${(wrM||0)>=50?'var(--up-bright)':'var(--down)'};">${wrM!==null?(wrM+'%'):'--'}</td><td class="r" style="color:${avgR!==null?(avgR>=0?'var(--up-bright)':'var(--down)'):'var(--muted)'};">${avgR!==null?((avgR>=0?'+':'')+avgR.toFixed(2)):'--'}</td><td class="r">${roleBadge}</td></tr>`;
              }).join('')}</tbody></table></div>`;
            })() : `<div style="padding:14px;text-align:center;color:var(--muted);font-size:11px;">尚無近期對局資料</div>`}
          </div>
          <div class="ov-sec">
            <div class="ov-sec-hdr"><span>競技地圖段位</span><span class="num" style="color:var(--muted);">CS2 COMPETITIVE</span></div>
            ${compRanks.length ? `<div class="ov-map-cards">${compRanks.map(c => `<div class="ov-map-card">${renderMapIcon(c.mp, 28)}<div style="min-width:0;"><div style="font-weight:800;color:var(--text-bright);font-size:12px;">${escapeHtml(c.mp)}</div><div style="color:var(--accent1);font-size:10.5px;font-weight:700;">${cs2RankName(c.rk)}</div></div></div>`).join('')}</div>` : `<div style="padding:14px;text-align:center;color:var(--muted);font-size:11px;">暫無公開競技地圖段位</div>`}
          </div>
        </div>

        <!-- TAB 4: RECENT MATCHES -->
        <div class="ov-tab-pane ${activeTab==='recent'?'':'hidden'}" data-ovpane="recent">
          <div class="ov-sec">
            <div class="ov-sec-hdr"><span>近期對局</span><span class="num" style="color:var(--muted);">W ${wCnt} · L ${lCnt}${tCnt ? (' · T ' + tCnt) : ''}</span></div>
            <div class="ov-recent-list">${recentRowsHtml}</div>
          </div>
        </div>

        <!-- TAB 5: 1v1 HEAD-TO-HEAD COMPARE -->
        <div class="ov-tab-pane ${activeTab==='compare'?'':'hidden'}" data-ovpane="compare">
          ${buildComparePaneHtml(sid)}
        </div>
      </div>
    </div>`;
  if (state.lang === "en") translateDomToEnglish(body);
  bindProfileChartEvents();
  if (activeTab === "compare") renderComparePaneDom();
  requestAnimationFrame(() => drawProfilePerfChart(recent30, -1));
}

/* HOST MESSAGE HANDLER */
