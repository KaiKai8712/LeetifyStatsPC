// Module: ui/modal.js (DAG rank 23)
import { I18N, PLAYER_NOTE_PRESETS, postToHost, runtime, state } from "../core/dashboard-state.js";
import { colorDist, ensureEnglishObserver, escapeHtml, hexToRgbStr, pickMostDistinctColor, shiftHex, translateDomToEnglish } from "../core/dashboard-utils.js";
import { renderGsiLiveBar } from "../match/match-score.js";
import { renderPrevRoundCard } from "../match/match-round-analysis.js";
import { renderMatchListPanel } from "../match/match-list.js";
import { renderCurrentMatch, renderHomeSummaryStrip } from "../match/match-overview.js";
import { renderStandaloneCompareView } from "../compare/compare-init.js";
import { renderDiagnosticView } from "../coaching/coaching-recommendations.js";
import { updateDiagFabStatus } from "../coaching/coaching-init.js";
import { renderFriendsList, renderGlobalSearchMenu, updateFriendBanner, updateSharedNoticeBar } from "../player/player-search.js";
import { renderOverallModalContent } from "../player/player-profile.js";
import { drawTvChart, renderRecordsView } from "../player/player-stats.js";
import { renderMediaDock, showAppToast, updateTrayPrefsUI } from "../ui/notifications.js";
import { renderGifGallery, searchGifGallery, syncSplashSettingsUI } from "../ui/loading.js";
import { syncSideNavLabels } from "../ui/sidebar.js";

export function applyTheme() {
  let r = state.themeMode;
  if (r === "system") r = (window.matchMedia && window.matchMedia("(prefers-color-scheme: light)").matches) ? "light" : "dark";
  document.documentElement.setAttribute("data-theme", r);
  const gBg = state.glassBg || "#0b1120";
  const bgHex = r === "light" ? "#f8f9fd" : (r === "black" ? "#000000" : ((r === "glass" || r === "glow-glass") ? gBg : "#131722"));
  let effAlly = state.accent1;
  let effEnemy = "#f23645";
  let effAcc2 = "#089981";
  const notes = [];
  if (colorDist(effAlly, effEnemy) < 155) {
    effEnemy = pickMostDistinctColor(effAlly, bgHex);
    notes.push("敵方棒狀條已自動改為高對比色 " + effEnemy.toUpperCase());
  }
  if (colorDist(effAlly, effAcc2) < 130) {
    effAcc2 = pickMostDistinctColor(effAlly, bgHex);
  }
  document.documentElement.style.setProperty("--accent1", effAlly);
  document.documentElement.style.setProperty("--accent1-rgb", hexToRgbStr(effAlly));
  document.documentElement.style.setProperty("--accent2", effAcc2);
  document.documentElement.style.setProperty("--accent2-rgb", hexToRgbStr(effAcc2));
  document.documentElement.style.setProperty("--bar-ally", effAlly);
  document.documentElement.style.setProperty("--bar-enemy", effEnemy);
  document.documentElement.style.setProperty("--glass-bg", gBg);
  document.documentElement.style.setProperty("--glass-bg-2", shiftHex(gBg, 14));
  document.documentElement.style.setProperty("--glass-bg-3", shiftHex(gBg, -6));
  [["tmDark","dark"],["tmGlass","glass"],["tmGlowGlass","glow-glass"],["tmBlack","black"],["tmLight","light"],["tmSystem","system"]].forEach(([id, val]) => {
    const el = document.getElementById(id);
    if (el) el.classList.toggle("active", state.themeMode === val);
  });
  const h1 = document.getElementById("tpAcc1Hex"); if (h1) h1.textContent = effAlly.toUpperCase();
  const p1 = document.getElementById("pickAccent1"); if (p1) p1.value = effAlly;
  const hg = document.getElementById("tpGlassBgHex"); if (hg) hg.textContent = gBg.toUpperCase();
  const pg = document.getElementById("pickGlassBg"); if (pg) pg.value = gBg;
  const cn = document.getElementById("tpContrastNote");
  if (cn) {
    if (notes.length) { cn.textContent = "防混淆對比保護：" + notes.join("；"); cn.style.display = "block"; }
    else { cn.style.display = "none"; }
  }
  postToHost({ action: "setTheme", theme: r, glassBg: gBg });
  postToHost({ action: "accentColorChanged", hex: effAlly });
  if (state.activeView === "records") drawTvChart();
}

export function applyScale() {
  const ts = Math.max(0.85, Math.min(1.30, Number(state.textScale) || 1));
  const ns = Math.max(0.80, Math.min(1.35, Number(state.numScale) || 1));
  const ss = Math.max(0.70, Math.min(2.20, Number(state.smurfScale) || 1));
  state.textScale = ts; state.numScale = ns; state.smurfScale = ss;
  document.documentElement.style.setProperty("--text-scale", String(ts));
  document.documentElement.style.setProperty("--num-scale", String(ns));
  document.documentElement.style.setProperty("--smurf-scale", String(ss));
  const rT = document.getElementById("rangeTextScale"); if (rT) rT.value = String(Math.round(ts * 100));
  const vT = document.getElementById("textScaleVal"); if (vT) vT.textContent = Math.round(ts * 100) + "%";
  const rN = document.getElementById("rangeNumScale"); if (rN) rN.value = String(Math.round(ns * 100));
  const vN = document.getElementById("numScaleVal"); if (vN) vN.textContent = Math.round(ns * 100) + "%";
  const rS = document.getElementById("rangeSmurfScale"); if (rS) rS.value = String(Math.round(ss * 100));
  const vS = document.getElementById("smurfScaleVal"); if (vS) vS.textContent = Math.round(ss * 100) + "%";
}

export function setTextScale(v) { state.textScale = Number(v) || 1; applyScale(); saveSettings(); }

export function setNumScale(v) { state.numScale = Number(v) || 1; applyScale(); saveSettings(); }

export function setSmurfScale(v) { state.smurfScale = Number(v) || 1; applyScale(); saveSettings(); }

export function resetTextNumScale() { state.textScale = 1; state.numScale = 1; state.smurfScale = 1; applyScale(); saveSettings(); }

export function getPrefsJsonString() {
  return JSON.stringify({
    themeMode: state.themeMode, accent1: state.accent1, glassBg: state.glassBg,
    textScale: state.textScale, numScale: state.numScale, smurfScale: state.smurfScale,
    lang: state.lang, autoSync: state.autoSync, syncIntervalMin: state.syncIntervalMin,
    autoUpdate: state.autoUpdate, splash: state.splash,
    savedFriends: state.savedFriends || [],
    recentLookups: state.recentLookups || [],
    playerNotes: state.playerNotes || {},
    minimizeToTray: state.minimizeToTray,
    matchNotifyEnabled: state.matchNotifyEnabled,
    sessionMode: state.sessionMode || "today",
    sessionResetTs: state.sessionResetTs || 0,
    sidebarCollapsed: Boolean(state.sidebarCollapsed),
    defaultStartView: state.defaultStartView || "match",
    defaultSort: state.defaultSort || "default",
    dateFormat: state.dateFormat || "ymd24",
    shortcutsEnabled: state.shortcutsEnabled !== false,
    showHomeSummary: state.showHomeSummary !== false,
    radiusPreset: state.radiusPreset || "sharp",
    densityPreset: state.densityPreset || "balanced",
    smurfDisplay: state.smurfDisplay || "full"
  });
}

export function saveSettings() {
  const raw = getPrefsJsonString();
  try { localStorage.setItem("leetify_prefs_v3", raw); } catch(e) {}
  postToHost({ action: "savePrefs", json: raw });
}

export function applyLoadedPrefsObj(o) {
  if (!o || typeof o !== "object") return;
  if (o.themeMode) state.themeMode = o.themeMode;
  if (o.accent1) state.accent1 = o.accent1;
  if (o.glassBg) state.glassBg = o.glassBg;
  if (typeof o.textScale === "number" && o.textScale >= 0.85 && o.textScale <= 1.30) state.textScale = o.textScale;
  if (typeof o.numScale === "number" && o.numScale >= 0.80 && o.numScale <= 1.35) state.numScale = o.numScale;
  if (typeof o.smurfScale === "number" && o.smurfScale >= 0.70 && o.smurfScale <= 2.20) state.smurfScale = o.smurfScale;
  if (o.lang) state.lang = o.lang === "en" ? "en" : "zh";
  if (typeof o.autoSync === "boolean") state.autoSync = o.autoSync;
  if (typeof o.syncIntervalMin === "number" && o.syncIntervalMin >= 1 && o.syncIntervalMin <= 30) state.syncIntervalMin = Math.round(o.syncIntervalMin);
  if (typeof o.autoUpdate === "boolean") state.autoUpdate = o.autoUpdate;
  if (o.splash && typeof o.splash === "object") state.splash = Object.assign(state.splash, o.splash);
  if (Array.isArray(o.savedFriends)) state.savedFriends = o.savedFriends;
  if (Array.isArray(o.recentLookups)) state.recentLookups = o.recentLookups;
  if (o.playerNotes && typeof o.playerNotes === "object") state.playerNotes = o.playerNotes;
  if (typeof o.minimizeToTray === "boolean") state.minimizeToTray = o.minimizeToTray;
  if (typeof o.matchNotifyEnabled === "boolean") state.matchNotifyEnabled = o.matchNotifyEnabled;
  if (o.sessionMode === "session" || o.sessionMode === "today") state.sessionMode = o.sessionMode;
  if (typeof o.sessionResetTs === "number" && o.sessionResetTs >= 0) state.sessionResetTs = o.sessionResetTs;
  if (typeof o.sidebarCollapsed === "boolean") state.sidebarCollapsed = o.sidebarCollapsed;
  if (["match","matches","diagnostic","friends"].indexOf(o.defaultStartView) >= 0) {
    state.defaultStartView = o.defaultStartView;
    if (!runtime.startViewApplied && o.defaultStartView !== "match") {
      runtime.startViewApplied = true;
      setTimeout(() => { if (typeof window.navSelectTab === "function") window.navSelectTab(o.defaultStartView); }, 0);
    } else {
      runtime.startViewApplied = true;
    }
  }
  if (["default","op","rating","elo","smurf"].indexOf(o.defaultSort) >= 0) {
    state.defaultSort = o.defaultSort;
    state.sortMode = o.defaultSort;
  }
  if (["ymd24","dmy24","ymd12"].indexOf(o.dateFormat) >= 0) state.dateFormat = o.dateFormat;
  if (typeof o.shortcutsEnabled === "boolean") state.shortcutsEnabled = o.shortcutsEnabled;
  if (typeof o.showHomeSummary === "boolean") state.showHomeSummary = o.showHomeSummary;
  if (["sharp","minimal","soft"].indexOf(o.radiusPreset) >= 0) state.radiusPreset = o.radiusPreset;
  if (["compact","balanced","spacious"].indexOf(o.densityPreset) >= 0) state.densityPreset = o.densityPreset;
  if (["full","icon","hide"].indexOf(o.smurfDisplay) >= 0) state.smurfDisplay = o.smurfDisplay;
  document.documentElement.classList.toggle("sidebar-collapsed", Boolean(state.sidebarCollapsed));
  applyVisualPrefs();
  applyTheme();
  applyScale();
  applyLanguageUI();
  updateAutoSyncUI();
  updateAutoUpdateUI();
  updateTrayPrefsUI();
  syncSplashSettingsUI();
  renderFriendsList();
  postToHost({ action: "setLang", lang: state.lang });
  postToHost({ action: "setAutoSync", enabled: state.autoSync });
  postToHost({ action: "setSyncInterval", minutes: state.syncIntervalMin || 3 });
  postToHost({ action: "setTrayPrefs", minimizeToTray: state.minimizeToTray, matchNotifyEnabled: state.matchNotifyEnabled });
}

export function loadSettings() {
  try {
    const raw = window.__INITIAL_PREFS_JSON__ || localStorage.getItem("leetify_prefs_v3");
    if (raw) applyLoadedPrefsObj(JSON.parse(raw));
  } catch(e) {}
  applyVisualPrefs();
  applyTheme();
  applyScale();
  applyLanguageUI();
  updateAutoSyncUI();
  updateAutoUpdateUI();
  updateTrayPrefsUI();
  syncSplashSettingsUI();
  postToHost({ action: "loadPrefs" });
  postToHost({ action: "setSyncInterval", minutes: state.syncIntervalMin || 3 });
  postToHost({ action: "getUpdateState" });
}

export function applyVisualPrefs() {
  const r = ["sharp", "minimal", "soft"].indexOf(state.radiusPreset) >= 0 ? state.radiusPreset : "sharp";
  const d = ["compact", "balanced", "spacious"].indexOf(state.densityPreset) >= 0 ? state.densityPreset : "balanced";
  const s = ["full", "icon", "hide"].indexOf(state.smurfDisplay) >= 0 ? state.smurfDisplay : "full";
  document.documentElement.setAttribute("data-radius", r);
  document.documentElement.setAttribute("data-density", d);
  document.documentElement.setAttribute("data-smurf-display", s);
  [["radSharp","sharp"],["radMinimal","minimal"],["radSoft","soft"]].forEach(([id, v]) => {
    const el = document.getElementById(id); if (el) el.classList.toggle("active", r === v);
  });
  [["denCompact","compact"],["denBalanced","balanced"],["denSpacious","spacious"]].forEach(([id, v]) => {
    const el = document.getElementById(id); if (el) el.classList.toggle("active", d === v);
  });
  [["smurfFull","full"],["smurfIcon","icon"],["smurfHide","hide"]].forEach(([id, v]) => {
    const el = document.getElementById(id); if (el) el.classList.toggle("active", s === v);
  });
  const selStart = document.getElementById("selDefaultStart");
  if (selStart) selStart.value = state.defaultStartView || "match";
  const selSort = document.getElementById("selDefaultSort");
  if (selSort) selSort.value = state.defaultSort || "default";
  const selDate = document.getElementById("selDateFormat");
  if (selDate) selDate.value = state.dateFormat || "ymd24";
  const bSc = document.getElementById("btnShortcutsToggle");
  if (bSc) { bSc.classList.toggle("on", state.shortcutsEnabled !== false); bSc.setAttribute("aria-checked", state.shortcutsEnabled !== false ? "true" : "false"); }
  const bHs = document.getElementById("btnHomeSummaryToggle");
  if (bHs) { bHs.classList.toggle("on", state.showHomeSummary !== false); bHs.setAttribute("aria-checked", state.showHomeSummary !== false ? "true" : "false"); }
  const sortIds = { default: "sortDefault", op: "sortOp", rating: "sortRating", elo: "sortElo", smurf: "sortSmurf" };
  Object.keys(sortIds).forEach(k => { const el = document.getElementById(sortIds[k]); if (el) el.classList.toggle("active", state.sortMode === k); });
}

export function setRadiusPreset(v) { state.radiusPreset = v; saveSettings(); applyVisualPrefs(); showAppToast(state.lang === "en" ? "Corner style saved" : "已套用圓角風格", 1400); }
export function setDensityPreset(v) { state.densityPreset = v; saveSettings(); applyVisualPrefs(); showAppToast(state.lang === "en" ? "Density saved" : "已套用版面密度", 1400); }
export function setSmurfDisplay(v) { state.smurfDisplay = v; saveSettings(); applyVisualPrefs(); }
export function setDefaultStartView(v) { state.defaultStartView = v; saveSettings(); }
export function setDefaultSort(v) { state.defaultSort = v; state.sortMode = v; saveSettings(); applyVisualPrefs(); if (state.matches.length) renderCurrentMatch(); }
export function setDateFormat(v) {
  state.dateFormat = v; saveSettings();
  if (state.matches.length) renderCurrentMatch();
  if (state.activeView === "matches") renderMatchListPanel();
  if (state.activeView === "records") renderRecordsView();
  if (state.activeView === "diagnostic") renderDiagnosticView();
}
export function toggleShortcutsEnabled() { state.shortcutsEnabled = state.shortcutsEnabled === false; saveSettings(); applyVisualPrefs(); }
export function toggleHomeSummary() { state.showHomeSummary = state.showHomeSummary === false; saveSettings(); applyVisualPrefs(); renderHomeSummaryStrip(); }
export function resetGeneralPrefs() {
  state.defaultStartView = "match"; state.defaultSort = "default"; state.sortMode = "default";
  state.dateFormat = "ymd24"; state.shortcutsEnabled = true; state.showHomeSummary = true;
  saveSettings(); applyVisualPrefs(); renderHomeSummaryStrip();
  if (state.matches.length) renderCurrentMatch();
  showAppToast(state.lang === "en" ? "General defaults restored" : "已重設一般設定預設值", 1500);
}

export function setThemeMode(m) { state.themeMode = m; saveSettings(); applyTheme(); showAppToast(state.lang === "en" ? "Theme saved ✓" : "主題已自動儲存 ✓", 1500); }

export function setAccent1(c) { state.accent1 = c; saveSettings(); applyTheme(); }

export function setGlassBg(c) { state.glassBg = c; saveSettings(); applyTheme(); }


export function setLanguage(l) {
  state.lang = l === "en" ? "en" : "zh";
  saveSettings();
  applyLanguageUI();
  if (state.matches.length) {
    renderCurrentMatch();
    if (state.activeView === "records") renderRecordsView();
    if (state.activeView === "diagnostic") renderDiagnosticView();
  }
  if (state.activeView === "profile" && state.overallTargetSid && state.profiles[state.overallTargetSid]) {
    renderOverallModalContent({ steam64: state.overallTargetSid, profile: state.profiles[state.overallTargetSid] });
  }
  if (state.lang === "en") translateDomToEnglish(document.body);
  postToHost({ action: "setLang", lang: state.lang });
}

export function applyLanguageUI() {
  ensureEnglishObserver();
  const dict = I18N[state.lang] || I18N.zh;
  document.querySelectorAll("[data-i18n]").forEach(el => {
    const k = el.getAttribute("data-i18n");
    if (dict[k]) el.textContent = dict[k];
  });
  document.querySelectorAll("[data-i18n-ph]").forEach(el => {
    const k = el.getAttribute("data-i18n-ph");
    if (dict[k]) el.setAttribute("placeholder", dict[k]);
  });
  const bRec = document.getElementById("btnMyRecords");
  if (bRec) bRec.textContent = state.activeView === "records" ? dict.backToMatch : dict.myRecords;
  const bFr = document.getElementById("btnFriends"); if (bFr) bFr.textContent = dict.friends;
  const bRf = document.getElementById("btnForceRefresh"); if (bRf) bRf.title = dict.refresh;
  const bSt = document.getElementById("btnSettings"); if (bSt) bSt.textContent = dict.settings;
  const aH = document.getElementById("allyHdrTitle"); if (aH) aH.textContent = dict.allyTeam;
  const eH = document.getElementById("enemyHdrTitle"); if (eH) eH.textContent = dict.enemyTeam;
  const lz = document.getElementById("langZh"), le = document.getElementById("langEn");
  if (lz) lz.classList.toggle("active", state.lang === "zh");
  if (le) le.classList.toggle("active", state.lang === "en");
  updateAutoSyncUI();
  updateAutoUpdateUI();
  syncSplashSettingsUI();
  const st = document.getElementById("updateStatusText");
  if (st && (st.textContent.indexOf("尚未檢查") >= 0 || st.textContent.indexOf("Not checked") >= 0)) {
    st.textContent = state.lang === "en" ? "Current Version: V6.0 · Not checked yet" : "目前版本：V6.0 · 尚未檢查更新";
  }
  const bSelf = document.getElementById("rvBtnSelf");
  if (bSelf) bSelf.textContent = dict.myRecords;
  if (typeof syncSideNavLabels === "function") syncSideNavLabels();
  if (typeof updateDiagFabStatus === "function") updateDiagFabStatus();
  if (typeof updateFriendBanner === "function") updateFriendBanner();
  if (typeof updateSharedNoticeBar === "function") updateSharedNoticeBar();
  if (typeof renderFriendsList === "function") renderFriendsList();
  const btnCol = document.getElementById("btnToggleMlList");
  if (btnCol) btnCol.textContent = state.mlCollapsed ? dict.mlExpand : dict.mlCollapse;
  const sIds = { sortDefault: state.lang === "en" ? "Default" : "預設排序", sortSmurf: state.lang === "en" ? "Smurf Index" : "炸魚指數" };
  Object.keys(sIds).forEach(id => { const el = document.getElementById(id); if (el) el.textContent = sIds[id]; });
  if (typeof renderPrevRoundCard === "function") renderPrevRoundCard();
  if (state.gsi && state.gsi.active && typeof renderGsiLiveBar === "function") renderGsiLiveBar(state.gsi);
  if (typeof renderMediaDock === "function") renderMediaDock();
  if (typeof renderHomeSummaryStrip === "function") renderHomeSummaryStrip();
  if (typeof renderApiKeyStatusUI === "function") renderApiKeyStatusUI();
  if (typeof renderSyncStateUI === "function") renderSyncStateUI();
  if (typeof renderGifGallery === "function") renderGifGallery();
  if (typeof updateSettingsHero === "function") {
    const curQ = ((document.getElementById("settingsSearchIn") || {}).value || "").trim();
    if (curQ) filterSettingsSearch(curQ);
    else updateSettingsHero(state.settingsTab || "general", "");
  }
  if (state.activeView === "matches" && typeof renderMatchListPanel === "function") renderMatchListPanel();
  if ((state.activeView === "match" || state.activeView === "matches") && state.matches && state.matches.length && typeof renderCurrentMatch === "function") renderCurrentMatch();
  if (state.activeView === "search" && typeof renderGlobalSearchMenu === "function") renderGlobalSearchMenu();
  if (state.activeView === "compare" && typeof renderStandaloneCompareView === "function") renderStandaloneCompareView();
  if (state.activeView === "diagnostic" && typeof renderDiagnosticView === "function") renderDiagnosticView();
  if (state.lang === "en") translateDomToEnglish(document.body);
}

export function toggleAutoSync() {
  state.autoSync = !state.autoSync;
  saveSettings();
  updateAutoSyncUI();
  postToHost({ action: "setAutoSync", enabled: state.autoSync });
}

export function setSyncIntervalMin(val) {
  const m = Math.max(1, Math.min(30, Math.round(Number(val) || 3)));
  state.syncIntervalMin = m;
  saveSettings();
  updateAutoSyncUI();
  postToHost({ action: "setSyncInterval", minutes: m });
}

export function updateAutoSyncUI() {
  const m = state.syncIntervalMin || 3;
  const btn = document.getElementById("btnAutoSyncToggle");
  if (btn) {
    btn.classList.toggle("on", !!state.autoSync);
    btn.setAttribute("aria-checked", state.autoSync ? "true" : "false");
  }
  const sl = document.getElementById("syncIntervalSlider");
  if (sl) sl.value = String(m);
  const sv = document.getElementById("syncIntervalVal");
  if (sv) sv.textContent = state.lang === "en" ? (m + " min") : (m + " 分鐘");
  const tt = document.getElementById("autoSyncTitleTxt");
  if (tt) tt.textContent = state.lang === "en" ? "Auto-fetch MatchStats" : "自動抓取 MatchStats";
  const dot = document.getElementById("autoSyncDot");
  const lbl = document.getElementById("autoSyncLbl");
  if (dot) dot.className = "auto-dot" + (state.autoSync ? "" : " off");
  if (lbl) lbl.textContent = state.autoSync ? (m + "m") : "OFF";
}

export function toggleAutoUpdate() {
  state.autoUpdate = !state.autoUpdate;
  saveSettings();
  updateAutoUpdateUI();
  postToHost({ action: "setAutoUpdate", enabled: state.autoUpdate });
}

export function updateAutoUpdateUI() {
  const btn = document.getElementById("btnAutoUpdateToggle");
  if (btn) {
    btn.classList.toggle("on", !!state.autoUpdate);
    btn.setAttribute("aria-checked", state.autoUpdate ? "true" : "false");
  }
}

export function checkUpdatesManual() {
  const st = document.getElementById("updateStatusText");
  if (st) st.textContent = state.lang === "en" ? "Checking GitHub Releases for updates..." : "正在檢查 GitHub Releases 最新版本...";
  postToHost({ action: "checkUpdates" });
}

export function applyUpdateNow() {
  const st = document.getElementById("updateStatusText");
  if (st) st.textContent = state.lang === "en" ? "Downloading update from GitHub Releases..." : "正在從 GitHub Releases 下載更新並準備重啟...";
  const pb = document.getElementById("updPromptBody");
  const pBtn = document.getElementById("btnPromptApplyUpdate");
  if (pb) pb.textContent = state.lang === "en" ? "Downloading update from GitHub Releases (keeping all local data)..." : "正在從 GitHub Releases 下載更新（完整保留本機資料）...";
  if (pBtn) pBtn.disabled = true;
  postToHost({ action: "applyUpdate" });
}

export function closeUpdatePrompt() {
  const m = document.getElementById("updatePromptModal");
  if (m) m.classList.add("hidden");
}

/* Settings Modal (V5.1: 6 groups, General default) */

export function openSettingsModal() {
  document.getElementById("friendsPopover").classList.add("hidden");
  document.getElementById("settingsModal").classList.remove("hidden");
  switchSettingsTab(state.settingsTab || "general");
  syncSplashSettingsUI();
  updateTrayPrefsUI();
  renderApiKeyStatusUI();
  renderSyncStateUI();
  postToHost({ action: "getGsiStatus" });
  postToHost({ action: "getApiKeyStatus" });
  renderGifGallery();
  if (!state.gifFetchedOnce && state.splash.mode === "gif") {
    state.gifFetchedOnce = true;
    searchGifGallery("counter strike 2");
  }
}

export function closeSettingsModal() {
  toggleClearKeyConfirm(false);
  document.getElementById("settingsModal").classList.add("hidden");
}

const SETTINGS_META = {
  general: {
    zh: ["一般設定", "管理介面語言與基本使用偏好。"],
    en: ["General Settings", "Manage interface language and basic app preferences."],
    svg: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9c.26.604.852.997 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z"/></svg>'
  },
  account: {
    zh: ["帳號與隱私", "管理 Leetify 登入狀態與 DPAPI 加密儲存的 API Key。"],
    en: ["Account & Privacy", "Manage your Leetify sign-in and DPAPI-encrypted API Key."],
    svg: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/></svg>'
  },
  sync: {
    zh: ["同步與 GSI", "控制自動抓檔頻率、請求配額與 CS2 即時狀態整合。"],
    en: ["Sync & GSI", "Configure background sync intervals, request budget, and CS2 Game State Integration."],
    svg: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="23 4 23 10 17 10"/><polyline points="1 20 1 14 7 14"/><path d="M3.51 9a9 9 0 0 1 14.85-3.36L23 10M1 14l4.64 4.36A9 9 0 0 0 20.49 15"/></svg>'
  },
  notify: {
    zh: ["通知與系統匣", "設定最小化行為與對局結束後的桌面提醒。"],
    en: ["Notifications & Tray", "Customize tray behavior and match completion alerts."],
    svg: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M18 8A6 6 0 0 0 6 8c0 7-3 9-3 9h18s-3-2-3-9"/><path d="M13.73 21a2 2 0 0 1-3.46 0"/></svg>'
  },
  appearance: {
    zh: ["外觀與自訂", "調整主題風格、強調色、字體比例與啟動視覺效果。"],
    en: ["Appearance & Themes", "Personalize theme style, accent colors, scaling, and startup splash."],
    svg: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="13.5" cy="6.5" r=".5"/><circle cx="17.5" cy="10.5" r=".5"/><circle cx="8.5" cy="7.5" r=".5"/><circle cx="6.5" cy="12.5" r=".5"/><path d="M12 2C6.5 2 2 6.5 2 12s4.5 10 10 10c.926 0 1.648-.746 1.648-1.688 0-.437-.18-.835-.437-1.125-.29-.289-.438-.652-.438-1.125a1.64 1.64 0 0 1 1.668-1.668h1.996c3.051 0 5.555-2.503 5.555-5.554C21.965 6.012 17.461 2 12 2z"/></svg>'
  },
  updates: {
    zh: ["更新與診斷", "檢視版本狀態、檢查更新與本機錯誤日誌說明。"],
    en: ["Updates & Diagnostics", "Review version status, updates, and local diagnostic logs."],
    svg: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg>'
  }
};

function updateSettingsHero(tab, searchQuery) {
  const iconEl = document.getElementById("smHeroIcon");
  const titleEl = document.getElementById("smHeroTitle");
  const subEl = document.getElementById("smHeroSub");
  if (!titleEl || !subEl) return;
  const en = state.lang === "en";
  if (searchQuery) {
    titleEl.textContent = en ? "Search Results" : "搜尋結果";
    subEl.textContent = en ? `Showing matching sections for "${searchQuery}".` : `顯示符合「${searchQuery}」的設定區塊。`;
    if (iconEl) iconEl.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="11" cy="11" r="7"/><line x1="20" y1="20" x2="16.2" y2="16.2"/></svg>';
    return;
  }
  const meta = SETTINGS_META[tab] || SETTINGS_META.general;
  const pair = en ? meta.en : meta.zh;
  titleEl.textContent = pair[0];
  subEl.textContent = pair[1];
  if (iconEl) iconEl.innerHTML = meta.svg;
}

export function switchSettingsTab(tab) {
  const valid = ["general", "account", "sync", "notify", "appearance", "updates"];
  const t = valid.indexOf(tab) >= 0 ? tab : "general";
  state.settingsTab = t;
  const sIn = document.getElementById("settingsSearchIn");
  if (sIn && sIn.value) sIn.value = "";
  const noRes = document.getElementById("settingsNoResults");
  if (noRes) noRes.classList.add("hidden");
  document.querySelectorAll(".sm-nav-btn").forEach(b => {
    const act = b.getAttribute("data-tab") === t;
    b.classList.toggle("active", act);
    b.setAttribute("aria-selected", act ? "true" : "false");
  });
  const map = { general: "setTabGeneral", account: "setTabAccount", sync: "setTabSync", notify: "setTabNotify", appearance: "setTabAppear", updates: "setTabUpdates" };
  Object.keys(map).forEach(k => {
    const el = document.getElementById(map[k]);
    if (el) el.classList.toggle("hidden", k !== t);
  });
  updateSettingsHero(t, "");
  const mw = document.querySelector(".sm-main-wrap");
  if (mw) mw.scrollTop = 0;
}

export function renderApiKeyStatusUI() {
  const en = state.lang === "en";
  const st = state.apiKeyStatus || { hasKey: false, result: "ok", pending: false };
  const pill = document.getElementById("apiKeyStatusPill");
  const msgEl = document.getElementById("apiKeyMsgText");
  const delBtn = document.getElementById("btnClearApiKeyAsk");
  const saveBtn = document.getElementById("btnSaveApiKey");
  const isErr = st.result === "decrypt_failed" || st.result === "migration_failed" || st.result === "save_failed" || st.result === "empty_key";
  if (pill) {
    pill.className = "key-status-pill " + (isErr ? "err" : (st.hasKey ? "set" : "unset"));
    pill.textContent = isErr
      ? (en ? "Key Error" : "金鑰異常")
      : (st.hasKey ? (en ? "Encrypted & Set" : "已加密設定") : (en ? "Not Set" : "尚未設定"));
  }
  if (delBtn) delBtn.classList.toggle("hidden", !st.hasKey && st.result !== "decrypt_failed");
  if (saveBtn) saveBtn.disabled = Boolean(st.pending);
  if (msgEl) {
    const msgs = en ? {
      pending: "Waiting for host confirmation...",
      saved: "API Key encrypted (DPAPI) and saved locally.",
      migrated: "Legacy plain-text key migrated to DPAPI encryption.",
      cleared: "API Key permanently deleted from memory and disk.",
      empty_key: "Please enter a non-empty API Key.",
      decrypt_failed: "Saved encrypted key could not be decrypted by this Windows user. Original file preserved.",
      migration_failed: "Legacy key migration failed. Original session.json was preserved untouched.",
      save_failed: "Failed to persist API Key change. Previous state was kept.",
      ok: ""
    } : {
      pending: "等待後端確認儲存結果...",
      saved: "API Key 已以 DPAPI 加密儲存於本機。",
      migrated: "偵測到舊版明文 Key，已安全遷移為 DPAPI 加密儲存。",
      cleared: "API Key 已從記憶體與本機檔案永久刪除。",
      empty_key: "請輸入有效的 API Key（不可為空白）。",
      decrypt_failed: "無法以目前 Windows 使用者解密既有金鑰，已保留原檔未覆寫。",
      migration_failed: "舊版明文 Key 遷移失敗，已保留原始 session.json 未覆寫。",
      save_failed: "儲存失敗，已還原原本金鑰狀態。",
      ok: ""
    };
    const k = st.pending ? "pending" : (st.result || "ok");
    msgEl.textContent = msgs[k] || "";
    msgEl.style.color = isErr ? "var(--down)" : (k === "saved" || k === "migrated" || k === "cleared" ? "var(--up-bright)" : "var(--muted)");
  }
}

export function submitSettingsApiKey() {
  const inp = document.getElementById("settingsApiKeyIn");
  const v = inp ? inp.value.trim() : "";
  if (!v) {
    state.apiKeyStatus = Object.assign({}, state.apiKeyStatus, { result: "empty_key", pending: false });
    renderApiKeyStatusUI();
    return;
  }
  state.apiKeyStatus = Object.assign({}, state.apiKeyStatus, { pending: true });
  renderApiKeyStatusUI();
  postToHost({ action: "setApiKey", apiKey: v });
  if (inp) inp.value = "";
}

export function toggleClearKeyConfirm(show) {
  const bar = document.getElementById("clearKeyConfirmBar");
  if (bar) bar.classList.toggle("hidden", !show);
}

export function confirmClearApiKey() {
  toggleClearKeyConfirm(false);
  state.apiKeyStatus = Object.assign({}, state.apiKeyStatus, { pending: true });
  renderApiKeyStatusUI();
  postToHost({ action: "clearApiKey" });
}

export function renderSyncStateUI() {
  const en = state.lang === "en";
  const s = state.syncStatusObj || {};
  const status = s.status || (!state.autoSync ? "disabled" : (state.splitMode !== 1 ? "paused" : "idle"));
  const badge = document.getElementById("syncRealBadge");
  const lastEl = document.getElementById("syncLastSuccessTxt");
  const labels = en ? {
    disabled: "Disabled by User",
    idle_suspended: "Idle · Suspended",
    paused: s.mode === 0 ? "Paused (50/50 Split)" : "Paused (Web View)",
    running: "Syncing...",
    cooldown: "Cooldown (" + (s.cooldownSec || 0) + "s)",
    gsi_live: "In Match · Polling Paused",
    gsi_awaiting: "Awaiting Last Match...",
    gsi_synced: "Last Match Synced" + (s.gsiSyncedMatchLabel ? " (" + s.gsiSyncedMatchLabel + ")" : "") + " · Stopped",
    idle: "Active · Every " + (s.intervalMin || state.syncIntervalMin || 15) + "m"
  } : {
    disabled: "使用者已關閉",
    idle_suspended: "閒置 · 已暫停讀取",
    paused: s.mode === 0 ? "暫停（50/50 分割）" : "暫停（網頁模式）",
    running: "同步執行中…",
    cooldown: "429 冷卻中（" + (s.cooldownSec || 0) + " 秒）",
    gsi_live: "對局中 · 暫停輪詢",
    gsi_awaiting: "等待上一局入帳…",
    gsi_synced: "已同步上一局" + (s.gsiSyncedMatchLabel ? "（" + s.gsiSyncedMatchLabel + "）" : "") + " · 已停止刷新",
    idle: "運作中 · 每 " + (s.intervalMin || state.syncIntervalMin || 15) + " 分鐘"
  };
  if (badge) {
    badge.className = "sync-badge " + status;
    badge.textContent = labels[status] || status;
  }
  if (lastEl) {
    if (s.lastSuccessUtc) {
      const dt = new Date(s.lastSuccessUtc);
      const tStr = isNaN(dt.getTime()) ? s.lastSuccessUtc : dt.toLocaleTimeString("en-GB", { hour12: false });
      lastEl.textContent = (en ? "Last Sync: " : "上次成功：") + tStr;
    } else {
      lastEl.textContent = en ? "Last Sync: --" : "上次成功：--";
    }
  }
  const dot = document.getElementById("autoSyncDot");
  const lbl = document.getElementById("autoSyncLbl");
  const pill = document.getElementById("autoSyncPill");
  if (pill) pill.title = (en ? "Requests this minute: " : "本分鐘請求數：") + (s.reqCount1m || 0) + "/" + (s.reqBudget1m || 20);
  if (dot) dot.classList.toggle("off", status === "disabled" || status === "idle_suspended" || status === "paused" || status === "cooldown" || status === "gsi_synced" || status === "gsi_live");
  if (lbl) {
    lbl.textContent = status === "disabled" ? "OFF"
      : (status === "idle_suspended" ? (en ? "Idle" : "閒置")
        : (status === "paused" ? (s.mode === 0 ? (en ? "50/50 Paused" : "50/50 暫停") : (en ? "Web Paused" : "網頁暫停"))
          : (status === "cooldown" ? ((s.cooldownSec || 0) + "s")
            : (status === "gsi_live" ? (en ? "In Match" : "對局中")
              : (status === "gsi_awaiting" ? (en ? "Awaiting..." : "等待入帳")
                : (status === "gsi_synced" ? (en ? "Synced · Stopped" : "已停刷")
                  : (status === "running" ? (en ? "Sync..." : "同步中") : ((s.intervalMin || state.syncIntervalMin || 15) + "m"))))))));
  }
  const rbEl = document.getElementById("reqBudgetText");
  if (rbEl) rbEl.textContent = (s.reqCount1m || 0) + " / " + (s.reqBudget1m || 20);
  const rlEl = document.getElementById("reqLogBox");
  if (rlEl) {
    const reqs = Array.isArray(s.recentReqs) ? s.recentReqs : [];
    rlEl.innerHTML = reqs.length
      ? reqs.map(r => `<div class="req-log-row"><span>${escapeHtml(r.ts || '')} · ${escapeHtml(r.source || '')}</span><span style="overflow:hidden;text-overflow:ellipsis;">${escapeHtml(r.label || '')}</span></div>`).join("")
      : `<span style="color:var(--muted);">${en ? 'No recent requests' : '尚無近期請求紀錄'}</span>`;
  }
}


export function filterSettingsSearch(q) {
  const raw = String(q || "").trim();
  const query = raw.toLowerCase();
  const noRes = document.getElementById("settingsNoResults");
  const mw = document.querySelector(".sm-main-wrap");
  const map = { general: "setTabGeneral", account: "setTabAccount", sync: "setTabSync", notify: "setTabNotify", appearance: "setTabAppear", updates: "setTabUpdates" };
  if (!query) {
    Object.keys(map).forEach(k => {
      const el = document.getElementById(map[k]);
      if (el) el.classList.toggle("hidden", k !== (state.settingsTab || "general"));
    });
    if (noRes) noRes.classList.add("hidden");
    updateSettingsHero(state.settingsTab || "general", "");
    if (mw) mw.scrollTop = 0;
    return;
  }
  let hits = 0;
  Object.keys(map).forEach(k => {
    const el = document.getElementById(map[k]);
    if (!el) return;
    const hit = (el.textContent || "").toLowerCase().indexOf(query) >= 0;
    el.classList.toggle("hidden", !hit);
    if (hit) hits++;
  });
  if (noRes) {
    noRes.classList.toggle("hidden", hits > 0);
    noRes.textContent = state.lang === "en"
      ? `No settings match "${raw}".`
      : `找不到符合「${raw}」的設定項目。`;
  }
  updateSettingsHero(state.settingsTab || "general", raw);
  if (mw) mw.scrollTop = 0;
}


export function openPlayerNoteModal(sid, name) {
  if (!sid) return;
  runtime.editingNoteSid = sid;
  runtime.editingNoteName = name || sid.slice(-6);
  const en = state.lang === "en";
  const cur = (state.playerNotes && state.playerNotes[sid]) || { tag: "", note: "" };
  const titleEl = document.getElementById("pnModalTitle");
  if (titleEl) titleEl.textContent = (en ? "Tag & Note · " : "玩家標籤與備註 · ") + runtime.editingNoteName;
  const tagIn = document.getElementById("pnTagIn");
  const noteIn = document.getElementById("pnNoteIn");
  if (tagIn) { tagIn.value = cur.tag || ""; tagIn.placeholder = en ? "Custom tag (e.g. Carry / Smurf / IGL)" : "自訂標籤（例如：大腿 / 炸魚 / 指揮）"; }
  if (noteIn) { noteIn.value = cur.note || ""; noteIn.placeholder = en ? "Optional note (e.g. Mirage A smokes, trio stack)" : "備註（例如：擅長 Mirage A 點道具、常三排）"; }
  const box = document.getElementById("pnPresets");
  if (box) {
    box.innerHTML = PLAYER_NOTE_PRESETS.map(p => {
      const lbl = en ? p.en : p.zh;
      return `<button type="button" class="note-preset-btn${cur.tag === lbl ? ' active' : ''}" onclick="pickNotePreset('${escapeHtml(lbl)}')">${escapeHtml(lbl)}</button>`;
    }).join("");
  }
  const m = document.getElementById("playerNoteModal");
  if (m) m.classList.remove("hidden");
}

export function pickNotePreset(lbl) {
  const tagIn = document.getElementById("pnTagIn");
  if (tagIn) tagIn.value = lbl;
  document.querySelectorAll("#pnPresets .note-preset-btn").forEach(b => b.classList.toggle("active", b.textContent === lbl));
}

export function closePlayerNoteModal() {
  const m = document.getElementById("playerNoteModal");
  if (m) m.classList.add("hidden");
}

export function savePlayerNote() {
  if (!runtime.editingNoteSid) return;
  const tag = ((document.getElementById("pnTagIn") || {}).value || "").trim();
  const note = ((document.getElementById("pnNoteIn") || {}).value || "").trim();
  if (!state.playerNotes) state.playerNotes = {};
  if (!tag && !note) delete state.playerNotes[runtime.editingNoteSid];
  else state.playerNotes[runtime.editingNoteSid] = { tag, note };
  saveSettings();
  closePlayerNoteModal();
  if (state.matches.length) renderCurrentMatch();
  if (state.activeView === "profile" && state.overallTargetSid && state.profiles[state.overallTargetSid]) {
    renderOverallModalContent({ steam64: state.overallTargetSid, profile: state.profiles[state.overallTargetSid] });
  }
  showAppToast(state.lang === "en" ? "Player tag saved ✓" : "已儲存玩家標籤 ✓", 2000);
}

export function clearPlayerNote() {
  if (runtime.editingNoteSid && state.playerNotes) delete state.playerNotes[runtime.editingNoteSid];
  saveSettings();
  closePlayerNoteModal();
  if (state.matches.length) renderCurrentMatch();
  if (state.activeView === "profile" && state.overallTargetSid && state.profiles[state.overallTargetSid]) {
    renderOverallModalContent({ steam64: state.overallTargetSid, profile: state.profiles[state.overallTargetSid] });
  }
}
/* Multi-Source Helpers (csst.at / cstracker.gg / app.scope.gg / Leetify / Steam) */

export function submitApiKey(id) {
  const inp = document.getElementById(id);
  const v = inp ? inp.value.trim() : "";
  if (!v) {
    state.apiKeyStatus = Object.assign({}, state.apiKeyStatus, { result: "empty_key", pending: false });
    if (typeof renderApiKeyStatusUI === "function") renderApiKeyStatusUI();
    return;
  }
  state.apiKeyStatus = Object.assign({}, state.apiKeyStatus, { pending: true });
  if (typeof renderApiKeyStatusUI === "function") renderApiKeyStatusUI();
  postToHost({ action: "setApiKey", apiKey: v });
  if (inp) inp.value = "";
}
