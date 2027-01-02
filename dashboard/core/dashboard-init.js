// Module: core/dashboard-init.js (DAG rank 25)
import { postToHost, runtime, state, syncActiveContext } from "../core/dashboard-state.js";
import { escapeHtml, translateTextToEn } from "../core/dashboard-utils.js";
import { handleGsiStatus, renderGsiLiveBar } from "../match/match-score.js";
import { renderPrevRoundCard } from "../match/match-round-analysis.js";
import { populateMatchSelect, renderMatchListPanel } from "../match/match-list.js";
import { initializeMatch, renderCurrentMatch, renderHomeSummaryStrip } from "../match/match-overview.js";
import { renderComparePaneDom, renderStandaloneCompareView } from "../compare/compare-init.js";
import { renderDiagnosticView } from "../coaching/coaching-recommendations.js";
import { updateDiagFabStatus } from "../coaching/coaching-init.js";
import { loadSavedFriends, renderFriendsHub, renderFriendsList, updateFriendBanner, updateGlobalSearchMyAcct, updateSharedNoticeBar } from "../player/player-search.js";
import { renderInspectorHeader, renderOverallModalContent, switchInspectorTab } from "../player/player-profile.js";
import { bindChartInteractions, renderRecordsView } from "../player/player-stats.js";
import { renderMediaDock, showAppToast } from "../ui/notifications.js";
import { dismissWelcomeSplash, renderGifGallery, runSplash, syncSplashSettingsUI } from "../ui/loading.js";
import { initSideNavObserver } from "../ui/sidebar.js";
import { applyLanguageUI, applyLoadedPrefsObj, loadSettings, renderApiKeyStatusUI, renderSyncStateUI, saveSettings, submitApiKey, updateAutoUpdateUI } from "../ui/modal.js";
import { submitManualSteam64, submitManualSteam64Hero } from "../ui/navigation.js";
import { bindGlobalEventsOnce } from "../core/dashboard-events.js";

export function handleHostMessage(msg) {
  if (!msg || !msg.type) return;
  if (msg.type === "init") {
    state.steam64 = msg.steam64 || "";
    state.userName = msg.userName || "";
    if (msg.lang) { state.lang = msg.lang === "en" ? "en" : "zh"; applyLanguageUI(); }
    const eb1 = document.getElementById("wsEyebrow"); if (eb1 && state.userName) eb1.textContent = "WELCOME · " + state.userName.toUpperCase();
    if (!msg.loggedIn) {
      document.getElementById("myHero").innerHTML = `<div style="grid-column:1/-1;display:flex;flex-direction:column;gap:10px;text-align:center;padding:18px 10px;">
        <div style="font-size:14px;font-weight:700;color:var(--text-bright);">尚未偵測到你的 Leetify 帳號</div>
        <div style="display:flex;gap:8px;justify-content:center;flex-wrap:wrap;">
          <button class="btn btn-primary" onclick="postToHost({action:'openLogin'})">前往登入畫面</button>
        </div>
        <div style="font-size:11px;color:var(--muted);">或直接貼上 Steam64 ID / Leetify 個人網址立即載入：</div>
        <div style="display:flex;gap:6px;max-width:440px;margin:0 auto;width:100%;">
          <input id="manualSidHero" class="fp-in" placeholder="76561198xxxxxxxxx 或個人檔案網址" />
          <button class="btn btn-primary" onclick="submitManualSteam64Hero()">套用</button>
        </div>
      </div>`;
    }
  } else if (msg.type === "status" || msg.type === "loading") {
    const lb = document.getElementById("loadingBar");
    lb.textContent = (msg.text || "讀取中...");
    lb.classList.remove("hidden");
    document.getElementById("errorBox").style.display = "none";
  } else if (msg.type === "needLogin") {
    document.getElementById("loadingBar").classList.add("hidden");
    document.getElementById("myHero").innerHTML = `<div style="grid-column:1/-1;display:flex;flex-direction:column;gap:10px;text-align:center;padding:18px 10px;"><div style="font-size:14px;font-weight:700;color:var(--text-bright);">請點擊左上角「登入 Leetify」完成登入並自動同步</div><div style="display:flex;gap:8px;justify-content:center;"><button class="btn btn-primary" onclick="postToHost({action:'openLogin'})">登入 Leetify</button></div><div style="display:flex;gap:6px;max-width:420px;margin:0 auto;width:100%;"><input id="manualSidHero" class="fp-in" placeholder="或貼上 Steam64 ID / 個人網址" /><button class="btn btn-primary" onclick="submitManualSteam64Hero()">套用</button></div></div>`;
  } else if (msg.type === "needSteam64") {
    document.getElementById("loadingBar").classList.add("hidden");
    const eb = document.getElementById("errorBox");
    eb.style.display = "block";
    eb.innerHTML = `<div style="display:flex;flex-direction:column;gap:8px;">
      <div>已偵測到登入狀態，請點「2D」進入一次個人主頁，或直接貼上 Steam64 / Leetify 個人網址：</div>
      <div style="display:flex;gap:6px;">
        <input id="manualSidIn" class="fp-in" placeholder="例如 76561198xxxxxxxxx 或 leetify.com/app/profile/..." />
        <button class="btn btn-primary" onclick="submitManualSteam64()">套用</button>
      </div>
    </div>`;
  } else if (msg.type === "error") {
    state.recordsLoading = false;
    document.getElementById("loadingBar").classList.add("hidden");
    if (msg.revertFriend) {
      state.viewingFriendSteam64 = msg.prevFriendSteam64 || "";
      state.viewingFriendName = msg.prevFriendName || "";
      updateFriendBanner();
      updateSharedNoticeBar();
      if (state.activeView === "records") {
        if (state.matches.length > 0) renderRecordsView();
        else {
          const wm = document.getElementById("rvWindowMeta");
          if (wm) wm.textContent = state.lang === "en" ? "No player records available" : "查無可顯示的玩家紀錄";
        }
      }
      if (state.activeView === "diagnostic") renderDiagnosticView();
    }
    const eb = document.getElementById("errorBox");
    const rawTxt = msg.text || (state.lang === "en" ? "Load failed" : "讀取失敗");
    const txt = state.lang === "en" ? translateTextToEn(rawTxt) : rawTxt;
    const showKeyBox = txt.indexOf("401") >= 0 || txt.indexOf("API Key") >= 0;
    eb.innerHTML = `<div>${escapeHtml(txt)}</div>` + (showKeyBox ? `
      <div style="margin-top:8px;display:flex;gap:6px;flex-wrap:wrap;">
        <input id="apiKeyErrIn" class="fp-in" placeholder="貼上 Leetify API Key" />
        <button class="btn btn-primary" onclick="submitApiKey('apiKeyErrIn')">儲存 Key</button>
        <button class="btn btn-sec" onclick="postToHost({action:'openWeb',url:'https://leetify.com/app/developer'})">申請免費 Key</button>
      </div>` : "");
    eb.style.display = "block";
  } else if (msg.type === "profileUpdated") {
    if (msg.steam64 && msg.profile) {
      state.profiles[msg.steam64] = Object.assign({}, state.profiles[msg.steam64] || {}, msg.profile);
      updateGlobalSearchMyAcct();
      if (state.inspector && state.inspector.active && msg.steam64 === state.inspector.sid) renderInspectorHeader();
      if (state.activeView === "friends") renderFriendsHub();
      if (state.matches.length && (state.activeView === "match" || state.activeView === "matches")) renderCurrentMatch();
    }
  } else if (msg.type === "friendsSummaryLoaded") {
    if (msg.profiles && typeof msg.profiles === "object") {
      Object.keys(msg.profiles).forEach(k => {
        state.profiles[k] = Object.assign({}, state.profiles[k] || {}, msg.profiles[k]);
      });
    }
    if (state.activeView === "friends") renderFriendsHub();
  } else if (msg.type === "matchAUUpdated") {
    if (msg.matchAU && typeof msg.matchAU === "object") {
      if (msg.forInspector) {
        state.inspector.matchOfficialAU = Object.assign({}, state.inspector.matchOfficialAU || {}, msg.matchAU);
      } else {
        state.myData.matchOfficialAU = Object.assign({}, state.myData.matchOfficialAU || {}, msg.matchAU);
      }
      syncActiveContext();
      const relevant = (msg.forInspector && state.inspector.active) || (!msg.forInspector && !state.inspector.active);
      if (relevant && state.matches.length) {
        renderCurrentMatch();
        if (state.activeView === "records") renderRecordsView();
        if (state.activeView === "diagnostic") renderDiagnosticView();
        if (typeof updateDiagFabStatus === "function") updateDiagFabStatus();
      }
    }
  } else if (msg.type === "matchHistoryAUUpdated") {
    if (msg.matchHistoryAU && typeof msg.matchHistoryAU === "object") {
      state.matchHistoryAU = Object.assign({}, state.matchHistoryAU, msg.matchHistoryAU);
      if (state.activeView === "records" && state.matches.length) renderRecordsView();
      if (state.activeView === "diagnostic" && state.matches.length) renderDiagnosticView();
    }
  } else if (msg.type === "scrapeStatus") {
    const lu = document.getElementById("lastUpdated");
    if (lu && msg.text) lu.textContent = msg.text;
  } else if (msg.type === "overallProfileLoaded") {
    if (msg.profile && msg.steam64) state.profiles[msg.steam64] = msg.profile;
    if (state.activeView === "profile" && state.overallTab === "compare" && (msg.steam64 === state.compareSidA || msg.steam64 === state.compareSidB)) {
      renderComparePaneDom();
    } else {
      renderOverallModalContent(msg);
    }
  } else if (msg.type === "externalSyncStatus") {
    if (msg.steam64) {
      if (!state.extSyncState) state.extSyncState = {};
      state.extSyncState[msg.steam64] = msg.status || "";
      if (state.activeView === "profile" && state.overallTargetSid === msg.steam64 && state.profiles[msg.steam64]) {
        renderOverallModalContent({ steam64: msg.steam64, profile: state.profiles[msg.steam64] });
      }
    }
  } else if (msg.type === "gsiState") {
    renderGsiLiveBar(msg);
  } else if (msg.type === "gsiStatus") {
    handleGsiStatus(msg);
  } else if (msg.type === "newMatchToast") {
    showAppToast((msg.title ? msg.title + " · " : "") + (msg.text || ""), 5200);
  } else if (msg.type === "sharePngResult") {
    const en = state.lang === "en";
    if (msg.ok) {
      showAppToast(en ? "Esports PNG Card copied to clipboard (Ctrl+V in Discord) ✓" : "已複製戰績圖卡 PNG 至剪貼簿（可直接 Ctrl+V 貼到 Discord）✓", 3400);
      if (runtime.lastShareBtn) {
        const orig = runtime.lastShareBtn.getAttribute("data-orig") || runtime.lastShareBtn.textContent;
        runtime.lastShareBtn.setAttribute("data-orig", orig);
        runtime.lastShareBtn.textContent = en ? "Copied PNG ✓" : "已複製 ✓";
        const btnRef = runtime.lastShareBtn;
        setTimeout(() => { btnRef.textContent = orig; }, 1800);
      }
    } else {
      showAppToast((en ? "Copy PNG failed: " : "複製圖卡失敗：") + (msg.text || ""), 3500);
    }
  } else if (msg.type === "splashMediaPicked") {
    if (msg.url) {
      state.splash.mode = msg.kind === "mp4" ? "mp4" : "gif";
      state.splash.url = msg.url;
      state.splash.fileName = msg.fileName || "";
      if (state.splash.mode === "mp4") state.splash.duration = 0;
      saveSettings();
      syncSplashSettingsUI();
    }
  } else if (msg.type === "tenorUrlResolved") {
    if (msg.url) {
      state.splash.mode = msg.kind === "mp4" ? "mp4" : "gif";
      state.splash.url = msg.url;
      state.splash.fileName = msg.fileName || "Tenor Media";
      if (state.splash.mode === "mp4") state.splash.duration = 0;
      saveSettings();
      syncSplashSettingsUI();
      renderGifGallery();
    }
  } else if (msg.type === "tenorUrlError") {
    syncSplashSettingsUI();
    const info = document.getElementById("spCurrentInfo");
    if (info) {
      const rawErr = msg.text || (state.lang === "en" ? "Failed to resolve Tenor URL" : "解析 Tenor 連結失敗");
      info.textContent = state.lang === "en" ? translateTextToEn(rawErr) : rawErr;
      info.style.color = "var(--down)";
    }
  } else if (msg.type === "gifSearchResults") {
    state.gifResults = Array.isArray(msg.items) ? msg.items : [];
    renderGifGallery();
  } else if (msg.type === "prefsLoaded") {
    try {
      if (msg.json) {
        applyLoadedPrefsObj(JSON.parse(msg.json));
        if (!state.splashDismissed && !state.splashPreviewing) {
          const newSig = [state.splash.mode, state.splash.url, state.splash.duration].join("|");
          if (state.splash.mode === "off") {
            dismissWelcomeSplash();
          } else if (newSig !== state.lastSplashSig) {
            runSplash(false);
          }
        }
      }
    } catch(e) {}
  } else if (msg.type === "updateStatus") {
    if (typeof msg.autoUpdateEnabled === "boolean" && state.autoUpdate !== msg.autoUpdateEnabled) {
      state.autoUpdate = msg.autoUpdateEnabled;
      updateAutoUpdateUI();
    }
    state.updateHasNew = Boolean(msg.hasUpdate);
    if (msg.latestTag) state.updateLatestTag = msg.latestTag;
    const navDot = document.getElementById("settingsNavDot");
    if (navDot) navDot.classList.toggle("hidden", !state.updateHasNew);
    const st = document.getElementById("updateStatusText");
    const ver = msg.currentVersion || "V5.1";
    const isEn = state.lang === "en";
    const elevTag = msg.needsElevation ? (isEn ? " · Protected folder (UAC prompt on update)" : " · 受保護資料夾（更新時自動跳出授權）") : "";
    if (st) {
      const prefix = isEn ? ("Current Version: " + ver) : ("目前版本：" + ver);
      const latest = msg.latestTag ? ((isEn ? " · Latest: " : " · 最新：") + msg.latestTag) : "";
      const stMsg = isEn ? translateTextToEn(msg.statusText || "") : (msg.statusText || "");
      st.textContent = (stMsg ? (prefix + " · " + stMsg) : (prefix + latest)) + elevTag;
      st.style.color = msg.hasUpdate ? "var(--up-bright)" : "var(--muted)";
    }
    const bChk = document.getElementById("btnCheckUpdate");
    const bApp = document.getElementById("btnApplyUpdate");
    const bPromptApp = document.getElementById("btnPromptApplyUpdate");
    if (bChk) bChk.disabled = Boolean(msg.checking || msg.applying);
    if (bApp) bApp.disabled = Boolean(msg.applying);
    if (bPromptApp) bPromptApp.disabled = Boolean(msg.applying);

    const pModal = document.getElementById("updatePromptModal");
    const pTitle = document.getElementById("updPromptTitle");
    const pBody = document.getElementById("updPromptBody");
    const promptKey = msg.latestBuildId || msg.latestTag || "";
    const dispTag = msg.isHotfix ? (msg.latestTag + (isEn ? " Hotfix" : " 熱修更新")) : msg.latestTag;
    if (msg.hasUpdate && !msg.applying && promptKey && state.updatePromptedTag !== promptKey) {
      state.updatePromptedTag = promptKey;
      if (pTitle) pTitle.textContent = isEn ? ("New Update Available: " + dispTag) : ("發現 GitHub 新版本：" + dispTag);
      if (pBody) pBody.textContent = isEn
        ? ("A newer build (" + dispTag + ") is available on GitHub (current: " + ver + "). Update now? All local login sessions, settings, and caches will be preserved." + elevTag)
        : ("GitHub 上有更新的版本（" + dispTag + "，目前為 " + ver + "）。是否立即更新並重新啟動？更新會完整保留所有本機登入、設定與快取資料。" + elevTag);
      if (pModal) pModal.classList.remove("hidden");
    } else if (msg.applying && pModal && !pModal.classList.contains("hidden") && pBody) {
      pBody.textContent = (msg.statusText || (isEn ? "Downloading update..." : "正在下載更新...")) + elevTag;
    }
  } else if (msg.type === "apiKeyStatus") {
    state.apiKeyStatus = { hasKey: Boolean(msg.hasKey), result: msg.result || "ok", pending: false };
    renderApiKeyStatusUI();
  } else if (msg.type === "media") {
    state.media = Object.assign({}, state.media, {
      active: Boolean(msg.active), app: msg.app || "", title: msg.title || "",
      artist: msg.artist || "", art: msg.art || "", playing: Boolean(msg.playing),
      ytMusicOpen: Boolean(msg.ytMusicOpen)
    });
    renderMediaDock();
  } else if (msg.type === "syncState") {
    state.syncStatusObj = {
      status: msg.status || "idle",
      autoSyncEnabled: Boolean(msg.autoSyncEnabled),
      autoSyncRunning: Boolean(msg.autoSyncRunning),
      mode: typeof msg.mode === "number" ? msg.mode : state.splitMode,
      intervalMin: msg.intervalMin || state.syncIntervalMin || 15,
      cooldownSec: msg.cooldownSec || 0,
      lastSuccessUtc: msg.lastSuccessUtc || "",
      gsiSyncedMatchLabel: msg.gsiSyncedMatchLabel || "",
      isIdle: Boolean(msg.isIdle),
      reqCount1m: msg.reqCount1m || 0,
      reqBudget1m: msg.reqBudget1m || 20,
      recentReqs: Array.isArray(msg.recentReqs) ? msg.recentReqs : []
    };
    renderSyncStateUI();
  } else if (msg.type === "openSettingsTab") {
    if (typeof window.openSettingsModal === "function") window.openSettingsModal();
    if (msg.tab && typeof window.switchSettingsTab === "function") window.switchSettingsTab(msg.tab);
  } else if (msg.type === "modeChanged") {
    state.splitMode = typeof msg.mode === "number" ? msg.mode : 1;
    state.syncStatusObj = Object.assign({}, state.syncStatusObj, {
      mode: state.splitMode,
      autoSyncRunning: Boolean(msg.autoSyncRunning),
      status: !state.autoSync ? "disabled" : (state.splitMode !== 1 ? "paused" : "idle")
    });
    renderSyncStateUI();
  } else if (msg.type === "inspectorLoaded") {
    document.getElementById("loadingBar").classList.add("hidden");
    if (!state.inspector.active || msg.steam64 !== state.inspector.sid) return;
    state.inspector.loading = false;
    state.inspector.name = msg.userName || state.inspector.name;
    state.inspector.matches = Array.isArray(msg.matches) ? msg.matches : [];
    state.inspector.currentMatchIndex = msg.currentMatchIndex || 0;
    state.inspector.matchOfficialAU = msg.matchAU || {};
    state.inspector.sharedOnly = Boolean(msg.sharedOnly);
    state.inspector.noMatches = Boolean(msg.noMatches) || state.inspector.matches.length === 0;
    state.inspector.noticeText = msg.noticeText || "";
    if (msg.profiles && typeof msg.profiles === "object") {
      Object.keys(msg.profiles).forEach(k => {
        state.profiles[k] = Object.assign({}, state.profiles[k] || {}, msg.profiles[k]);
      });
    }
    if (msg.matchHistoryAU && typeof msg.matchHistoryAU === "object") state.matchHistoryAU = Object.assign({}, state.matchHistoryAU, msg.matchHistoryAU);
    syncActiveContext();
    renderInspectorHeader();
    updateSharedNoticeBar();
    if (typeof updateDiagFabStatus === "function") updateDiagFabStatus();
    switchInspectorTab(state.inspector.subTab || "profile");
  } else if (msg.type === "dataLoaded") {
    state.recordsLoading = false;
    document.getElementById("loadingBar").classList.add("hidden");
    document.getElementById("errorBox").style.display = "none";
    state.steam64 = msg.steam64 || state.steam64;
    if (msg.userName) state.userName = msg.userName;
    state.myData.matches = Array.isArray(msg.matches) ? msg.matches : [];
    state.myData.currentMatchIndex = msg.currentMatchIndex || 0;
    state.myData.matchOfficialAU = msg.matchAU || {};
    state.myData.encounters = msg.encounters || {};
    state.encounters = state.myData.encounters;
    if (msg.matchHistoryAU && typeof msg.matchHistoryAU === "object") state.matchHistoryAU = Object.assign({}, state.matchHistoryAU, msg.matchHistoryAU);
    if (msg.profiles && typeof msg.profiles === "object") {
      Object.keys(msg.profiles).forEach(k => {
        state.profiles[k] = Object.assign({}, state.profiles[k] || {}, msg.profiles[k]);
      });
    }
    const eb2 = document.getElementById("wsEyebrow"); if (eb2 && state.userName) eb2.textContent = "WELCOME · " + state.userName.toUpperCase();
    updateGlobalSearchMyAcct();
    renderFriendsList();
    if (state.activeView === "friends") renderFriendsHub();
    if (!(state.inspector && state.inspector.active)) {
      syncActiveContext();
      updateFriendBanner();
      updateSharedNoticeBar();
      populateMatchSelect();
      renderCurrentMatch();
      if (state.activeView === "match" || state.activeView === "matches") {
        if (state.activeView === "matches" && typeof renderMatchListPanel === "function") renderMatchListPanel();
        if (typeof renderPrevRoundCard === "function") renderPrevRoundCard();
        if (state.activeView === "match" && typeof renderHomeSummaryStrip === "function") renderHomeSummaryStrip();
      }
      if (state.activeView === "records") renderRecordsView();
      if (state.activeView === "diagnostic") renderDiagnosticView();
      if (state.activeView === "compare") renderStandaloneCompareView();
      if (state.activeView === "profile") updateFriendBanner();
    }
    if (typeof updateDiagFabStatus === "function") updateDiagFabStatus();
    document.getElementById("lastUpdated").textContent = "SYNC " + new Date().toLocaleTimeString("en-GB", { hour12: false }) + " · AUTO " + (state.syncIntervalMin || 3) + "M · OFFICIAL /v3/profile A/U";
  }
}


let dashboardInitialized = false;
let hostMsgBound = false;
export function initializeDashboard() {
  if (dashboardInitialized) return false;
  dashboardInitialized = true;

  if (!hostMsgBound && window.chrome && window.chrome.webview && typeof window.chrome.webview.addEventListener === "function") {
    hostMsgBound = true;
    window.chrome.webview.addEventListener("message", ev => handleHostMessage(ev.data));
  }

  callHook("loadSettings");
  callHook("loadSavedFriends");
  callHook("bindChartInteractions");
  bindGlobalEventsOnce();
  callHook("initSideNavObserver");
  callHook("initializeMatch");
  callHook("runSplash", false);
  postToHost({ action: "setAutoSync", enabled: state.autoSync });
  postToHost({ action: "ready" });

  window.__DASHBOARD_READY__ = true;
  window.dispatchEvent(new CustomEvent("dashboard:ready"));
  return true;
}
