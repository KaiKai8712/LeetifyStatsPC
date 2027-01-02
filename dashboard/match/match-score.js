// Module: match/match-score.js (DAG rank 3)
import { postToHost, runtime, state } from "../core/dashboard-state.js";
import { escapeHtml, getNum, getStr, renderMapIcon, translateTextToEn } from "../core/dashboard-utils.js";
import { recordGsiEconRound } from "../coaching/competitive-insights.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const extractMyRecords = (...args) => callHook("extractMyRecords", ...args);
const renderPrevRoundCard = (...args) => callHook("renderPrevRoundCard", ...args);
const renderRoundAnalysisPanel = (...args) => callHook("renderRoundAnalysisPanel", ...args);
const saveSettings = (...args) => callHook("saveSettings", ...args);
const selectMatchQuick = (...args) => callHook("selectMatchQuick", ...args);
const showAppToast = (...args) => callHook("showAppToast", ...args);

export function installGsiConfig(pickFolder) {
  postToHost({ action: "installGsiCfg", pickFolder: Boolean(pickFolder) });
}

export function renderGsiLiveBar(msg) {
  const bar = document.getElementById("gsiLiveBar");
  if (!bar) return;
  if (runtime.gsiHideTimerId) { clearTimeout(runtime.gsiHideTimerId); runtime.gsiHideTimerId = null; }
  if (!msg || !msg.active) {
    state.gsi = null;
    state.gsiPrevRound = null;
    state.gsiLastMap = "";
    bar.classList.add("hidden");
    bar.innerHTML = "";
    if (typeof renderPrevRoundCard === "function") renderPrevRoundCard();
    if (state.activeView === "match" || state.activeView === "matches") {
      if (state.matchDetailTab === "rounds" && typeof renderRoundAnalysisPanel === "function") {
        renderRoundAnalysisPanel(state.matches[state.currentMatchIndex]);
      }
    }
    return;
  }
  if (msg.map !== state.gsiLastMap || msg.phase === "warmup") {
    state.gsiPrevRound = null;
  }
  state.gsiLastMap = msg.map || "";
  state.gsi = msg;
  if (msg.prevRound && typeof msg.prevRound === "object") {
    state.gsiPrevRound = msg.prevRound;
  }
  if (msg.roundPhase === "over") {
    recordGsiEconRound(msg);
  }
  const en = state.lang === "en";
  const rawMap = msg.map || "CS2";
  const mp = String(rawMap).replace(/^de_|^cs_/i, "").toUpperCase();
  const rDisp = (msg.round || 0) + (msg.roundPhase === "over" ? 0 : 1);
  const phaseMap = {
    live: msg.roundPhase === "freezetime"
      ? (en ? ("BUY · R" + rDisp) : ("凍結購買 · R" + rDisp))
      : (msg.roundPhase === "over"
        ? (en ? ("ROUND OVER · R" + Math.max(1, msg.round || 1)) : ("回合結束 · R" + Math.max(1, msg.round || 1)))
        : (en ? ("LIVE · R" + rDisp) : ("進行中 · 第 " + rDisp + " 回合"))),
    warmup: en ? "WARMUP" : "熱身中",
    intermission: en ? "HALFTIME" : "換邊中場",
    gameover: en ? "MATCH ENDED" : "對局結束"
  };
  const pTxt = phaseMap[msg.phase] || String(msg.phase || "LIVE").toUpperCase();
  const bombMap = {
    planted: en ? "BOMB PLANTED" : "炸彈已下包",
    defused: en ? "BOMB DEFUSED" : "已成功拆彈",
    exploded: en ? "BOMB EXPLODED" : "炸彈已引爆"
  };
  const bombChip = msg.bombState && bombMap[msg.bombState]
    ? `<span class="gsi-stat-chip bomb">${escapeHtml(bombMap[msg.bombState])}</span>` : "";
  const spectChip = msg.isSpectating
    ? `<span class="gsi-stat-chip spectate">${en ? ("Spectating " + escapeHtml(msg.spectatingName || "Ally") + " · Self Locked (Protected)") : ("觀戰保護（" + escapeHtml(msg.spectatingName || "隊友") + "）· 已鎖定本人數據")}</span>` : "";
  const syncMap = {
    synced: { cls: "sync-ok", txt: en ? ("Synced" + (msg.gsiSyncedMatchLabel ? " (" + msg.gsiSyncedMatchLabel + ")" : "") + " · Refresh Stopped") : ("已同步上一局" + (msg.gsiSyncedMatchLabel ? " (" + msg.gsiSyncedMatchLabel + ")" : "") + " · 已停止刷新") },
    awaiting: { cls: "sync-wait", txt: en ? "Awaiting Last Match..." : "等待上一局入帳…" },
    live: { cls: "gsi-stat-chip", txt: en ? "Polling Paused During Match" : "對局中已暫停輪詢" }
  };
  const syncInfo = msg.gsiSyncState && syncMap[msg.gsiSyncState] ? syncMap[msg.gsiSyncState] : null;
  const syncChip = syncInfo ? `<span class="gsi-stat-chip ${syncInfo.cls}">${escapeHtml(syncInfo.txt)}</span>` : "";
  const teamTag = msg.playerTeam ? `<span class="gsi-stat-chip" style="color:${msg.playerTeam==='CT'?'#38bdf8':'#f59e0b'};">${escapeHtml(msg.playerTeam)}</span>` : "";

  // Self economy, armor & loadout chips
  const myLoss = msg.playerTeam === "CT" ? (msg.ctConsecLosses || 0) : (msg.playerTeam === "T" ? (msg.tConsecLosses || 0) : 0);
  const myBonus = 1400 + Math.min(4, Math.max(0, myLoss)) * 500;
  const armorTxt = (msg.armor || 0) > 0 ? (`${msg.helmet ? (en ? 'A+H' : '甲+頭') : (en ? 'A' : '甲')} ${msg.armor}`) : (en ? 'No Armor' : '無甲');
  const kitTxt = msg.playerTeam === "CT" && msg.defuseKit ? (en ? " · KIT" : " · 拆彈") : "";
  const wp = msg.weapons || {};
  const grList = Array.isArray(wp.grenades) ? wp.grenades : [];
  const wpnChips = [];
  if (wp.primary) {
    const ammo = (wp.primaryAmmo !== undefined && wp.primaryAmmo >= 0) ? ` ${wp.primaryAmmo}/${wp.primaryAmmoReserve >= 0 ? wp.primaryAmmoReserve : 0}` : "";
    wpnChips.push(`<span class="gsi-stat-chip wpn">${escapeHtml(wp.primary + ammo)}</span>`);
  }
  if (wp.secondary) wpnChips.push(`<span class="gsi-stat-chip">${escapeHtml(wp.secondary)}</span>`);
  if (grList.length) wpnChips.push(`<span class="gsi-stat-chip">${escapeHtml(grList.join(" · "))}</span>`);
  if (wp.hasC4) wpnChips.push(`<span class="gsi-stat-chip bomb">C4</span>`);

  const rwArr = Array.isArray(msg.roundWins) ? msg.roundWins : [];
  const rwHtml = rwArr.length
    ? `<div class="gsi-rw-strip" title="${en ? 'Recent Round Wins' : '近期回合勝方'}">${rwArr.map(r => `<span class="gsi-rw-dot ${r.team === 'CT' ? 'ct' : 't'}" title="R${r.round} ${escapeHtml(r.team || '')}"></span>`).join("")}</div>`
    : "";

  const adv = msg.buyAdvice || null;
  const advHtml = adv ? `
    <div class="gsi-buy-strip">
      <div class="gsi-live-left">
        <span class="gsi-buy-badge ${escapeHtml(adv.callType || 'FULL_ECO')}">${escapeHtml(en ? (adv.callLabelEn || adv.callType) : (adv.callLabelZh || adv.callType))}</span>
        <span class="gsi-stat-chip">${en ? 'Primary: ' : '主武：'}${escapeHtml(en ? String(adv.recommendedPrimary || '').replace(/保留 /g, 'Keep ').replace(/無（手槍局）/g, 'None (Pistol)').replace(/無（省錢）/g, 'None (Save)').replace(/無（控管花費）/g, 'None (Cap Spend)').replace(/或 /g, 'or ') : (adv.recommendedPrimary || '--'))}</span>
        ${adv.recommendedSecondary ? `<span class="gsi-stat-chip">${en ? 'Sidearm: ' : '副武：'}${escapeHtml(en ? String(adv.recommendedSecondary).replace(/保留 /g, 'Keep ') : adv.recommendedSecondary)}</span>` : ''}
        ${adv.recommendedGear ? `<span class="gsi-stat-chip">${en ? 'Gear: ' : '裝備：'}${escapeHtml(en ? String(adv.recommendedGear).replace(/全套甲/g, 'Full Armor').replace(/防彈衣/g, 'Kevlar').replace(/頭盔/g, 'Helmet').replace(/拆彈器/g, 'Defuse Kit').replace(/保留經濟/g, 'Hold Cash').replace(/裝備齊全/g, 'Complete').replace(/已有防具/g, 'Owned').replace(/不買防具，保留現金/g, 'Save Cash').replace(/或 /g, 'or ') : adv.recommendedGear)}</span>` : ''}
        ${adv.recommendedUtility ? `<span class="gsi-stat-chip">${en ? 'Util: ' : '道具：'}${escapeHtml(en ? String(adv.recommendedUtility).replace(/無 \/ 保留/g, 'None / Save').replace(/（輔助位）/g, ' (Support)') : adv.recommendedUtility)}</span>` : ''}
      </div>
      <div class="gsi-live-right">
        <span class="gsi-stat-chip">${en ? 'Est. ' : '預估 '}$${adv.estimatedCost || 0}</span>
        <span class="gsi-stat-chip" style="color:var(--up-bright);">${en ? 'Next Min ' : '下局保底 '}$${adv.nextRoundMinMoney || myBonus}</span>
      </div>
      <div class="gsi-buy-reason">${escapeHtml(en ? (adv.reasonEn || '') : (adv.reasonZh || ''))} <span class="gsi-eco-disclaimer">· ${en ? 'Personal eco only — coordinate buys with team.' : '僅依個人經濟，請與隊友同步起槍。'}</span></div>
    </div>` : "";

  const kdTxt = (msg.liveKd !== undefined && msg.liveKd !== null) ? Number(msg.liveKd).toFixed(2) : "--";
  const adrTxt = (msg.liveAdr !== undefined && msg.liveAdr !== null) ? String(msg.liveAdr) : "--";
  const cashTxt = (msg.money !== undefined && msg.money !== null) ? ("$" + msg.money) : "--";

  bar.innerHTML = `
    <div class="gsi-row">
      <div class="gsi-live-left">
        <span class="gsi-dot${msg.gsiSyncState === 'synced' ? ' synced' : ''}"></span>
        <span class="gsi-badge">CS2 GSI</span>
        ${renderMapIcon(rawMap, 22)}
        <span style="font-weight:900;color:var(--text-bright);">${escapeHtml(mp)}</span>
        <span class="gsi-stat-chip">${escapeHtml(pTxt)}</span>
        <span class="gsi-score"><span style="color:#38bdf8;">CT ${msg.ctScore || 0}</span> : <span style="color:#f59e0b;">${msg.tScore || 0} T</span></span>
        ${bombChip}
        ${rwHtml}
      </div>
      <div class="gsi-live-right">
        <span class="gsi-stat-chip">${en ? 'Loss Bonus ' : '敗補 '}$${myBonus}</span>
        ${(msg.ctTimeouts || msg.tTimeouts) ? `<span class="gsi-stat-chip">${en ? 'TO ' : '暫停 '}${msg.ctTimeouts || 0}/${msg.tTimeouts || 0}</span>` : ''}
        ${spectChip}
        ${syncChip}
      </div>
    </div>
    <div class="gsi-row">
      <div class="gsi-live-left">
        ${teamTag}
        <span class="gsi-stat-chip">K/D/A ${msg.kills || 0}/${msg.deaths || 0}/${msg.assists || 0}</span>
        <span class="gsi-stat-chip">K/D ${kdTxt}</span>
        <span class="gsi-stat-chip">ADR ${adrTxt}</span>
        ${msg.mvps ? `<span class="gsi-stat-chip" style="color:var(--amber);">★ ${msg.mvps} MVP</span>` : ''}
        <span class="gsi-stat-chip">HP ${msg.health || 0} · ${escapeHtml(armorTxt + kitTxt)}</span>
        <span class="gsi-stat-chip" style="color:var(--up-bright);">${en ? 'Cash ' : '現金 '}${cashTxt}</span>
        <span class="gsi-stat-chip">${en ? 'Equip ' : '裝備值 '}$${msg.equipValue || 0}</span>
      </div>
      <div class="gsi-live-right">${wpnChips.join("")}</div>
    </div>
    ${advHtml}`;
  bar.classList.remove("hidden");
  document.body.classList.toggle("gsi-live", msg.phase === "live");
  if (typeof renderPrevRoundCard === "function") renderPrevRoundCard();
  if ((state.activeView === "match" || state.activeView === "matches") && state.matchDetailTab === "rounds" && typeof renderRoundAnalysisPanel === "function") {
    renderRoundAnalysisPanel(state.matches[state.currentMatchIndex]);
  }
  runtime.gsiHideTimerId = setTimeout(() => { bar.classList.add("hidden"); }, 120000);
}

export function handleGsiStatus(msg) {
  const el = document.getElementById("gsiStatusText");
  if (!el || !msg) return;
  const en = state.lang === "en";
  const listenTxt = msg.listening
    ? (en ? ("Listening on 127.0.0.1:" + msg.port) : ("監聽中 127.0.0.1:" + msg.port))
    : (en ? "Listener inactive" : "監聽未啟動");
  const cfgTxt = msg.cfgInstalled
    ? (en ? "CFG Installed ✓" : "CS2 設定檔已安裝 ✓")
    : (en ? "CFG Not Installed" : "尚未安裝 CS2 設定檔");
  const note = msg.text ? (" · " + (en ? translateTextToEn(msg.text) : msg.text)) : "";
  el.textContent = listenTxt + " · " + cfgTxt + note;
  el.style.color = msg.cfgInstalled ? "var(--up-bright)" : "var(--amber)";
  const banner = document.getElementById("gsiQuickSetupBanner");
  if (banner) {
    if (!msg.cfgInstalled && !state.gsiBannerDismissed) {
      banner.innerHTML = `
        <div><strong>${en ? "Enable Live CS2 Buy Advice & Prev Round" : "啟用 CS2 即時購買建議與上一回合數據"}</strong><span class="gsb-sub">${en ? "1-click local GSI setup (no password, VAC-safe)" : "一鍵自動寫入本機 GSI 設定檔（無須密碼、VAC 安全）"}</span></div>
        <div style="display:flex;align-items:center;gap:6px;">
          <button type="button" class="btn btn-primary" style="padding:4px 10px;font-size:11px;" onclick="installGsiConfig(false)">${en ? "1-Click Enable GSI" : "一鍵啟用 CS2 GSI"}</button>
          <button type="button" class="btn btn-sec" style="padding:3px 7px;font-size:11px;" onclick="state.gsiBannerDismissed=true;document.getElementById('gsiQuickSetupBanner').classList.add('hidden')">✕</button>
        </div>`;
      banner.classList.remove("hidden");
    } else {
      banner.classList.add("hidden");
      banner.innerHTML = "";
    }
  }
}

export function setSessionMode(m) {
  state.sessionMode = m === "session" ? "session" : "today";
  saveSettings();
  renderSessionRecapBar();
}

export function resetSessionRecap() {
  state.sessionMode = "session";
  state.sessionResetTs = Date.now();
  saveSettings();
  renderSessionRecapBar();
  showAppToast(state.lang === "en" ? "Live session stats reset ✓" : "已重置本次開台戰報 ✓", 2000);
}

export function renderSessionRecapBar() {
  const bar = document.getElementById("sessionRecapBar");
  if (!bar) return;
  if (!Array.isArray(state.matches) || !state.matches.length) {
    bar.classList.add("hidden");
    return;
  }
  const en = state.lang === "en";
  const rows = extractMyRecords();
  const now = new Date();
  const todayStart = new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime();
  const cutoff = state.sessionMode === "session" && state.sessionResetTs > 0
    ? state.sessionResetTs
    : todayStart;
  const list = rows.filter(r => r.ts >= cutoff);

  let streakCnt = 0, streakType = "";
  for (let i = 0; i < rows.length; i++) {
    const r = rows[i].res;
    if (r !== "W" && r !== "L") break;
    if (!streakType) { streakType = r; streakCnt = 1; }
    else if (r === streakType) streakCnt++;
    else break;
  }
  const streakHtml = streakCnt >= 2
    ? `<span class="sr-streak ${streakType==='W'?'hot':'cold'}">${streakType==='W' ? ('🔥 ' + streakCnt + (en?'W Streak':'連勝')) : ('❄️ ' + streakCnt + (en?'L':'連敗'))}</span>`
    : "";

  const w = list.filter(x => x.res === "W").length;
  const l = list.filter(x => x.res === "L").length;
  const t = list.length - w - l;
  const wr = list.length ? Math.round((w / list.length) * 100) : 0;
  const avgRat = list.length ? (list.reduce((s, x) => s + x.rating, 0) / list.length) : 0;
  const avgAdr = list.length ? Math.round(list.reduce((s, x) => s + x.adr, 0) / list.length) : 0;
  let best = null;
  list.forEach(x => { if (!best || x.rating > best.rating) best = x; });

  bar.classList.remove("hidden");
  bar.innerHTML = `
    <div class="sr-left">
      <div class="rv-tf-group">
        <button type="button" class="rv-tf-btn ${state.sessionMode!=='session'?'active':''}" onclick="setSessionMode('today')">${en ? 'Today' : '今日戰報'}</button>
        <button type="button" class="rv-tf-btn ${state.sessionMode==='session'?'active':''}" onclick="setSessionMode('session')">${en ? 'Live Session' : '本次開台'}</button>
      </div>
      ${streakHtml}
    </div>
    <div class="sr-metrics">
      ${list.length ? `
        <span class="sr-stat">${en ? 'Games' : '場次'} <b>${list.length}</b> <span class="num" style="color:${wr>=50?'var(--up-bright)':'var(--down)'};">(${w}W-${l}L${t?'-'+t+'T':''} · ${wr}%)</span></span>
        <span class="sr-stat">Rating <b style="color:${avgRat>=0?'var(--up-bright)':'var(--down)'};">${avgRat>=0?'+':''}${avgRat.toFixed(2)}</b></span>
        <span class="sr-stat">ADR <b>${avgAdr}</b></span>
        ${best ? `<button type="button" class="sr-best-btn" onclick="selectMatchQuick(${best.origIdx})">★ ${en ? 'Best' : '最佳'} ${escapeHtml(best.map)} (${best.rating>=0?'+':''}${best.rating.toFixed(2)})</button>` : ''}
      ` : `<span style="font-size:11px;color:var(--muted);">${en ? 'No matches recorded in this session window yet.' : '目前時段尚無新對局紀錄（開打完賽後自動統計）'}</span>`}
    </div>
    <div class="sr-right">
      <button type="button" class="btn btn-sec" style="padding:3px 9px;font-size:10.5px;" onclick="resetSessionRecap()">${en ? 'Reset Session' : '重置本次'}</button>
    </div>`;
}

/* F4: 1v1 Head-to-Head Compare */

export function getMatchOutcomeTag(m) {
  if (!m || typeof m !== "object") return "";
  let mySc = 0, enSc = 0, hasSc = false;
  const focusSid = state.viewingFriendSteam64 || state.steam64;
  const rawStats = m.stats || m.player_stats || [];
  let myTeam = -1;
  if (Array.isArray(rawStats) && rawStats.length) {
    const meRaw = rawStats.find(s => focusSid && getStr(s, ["steam64_id","steam64Id","steam_id","id"], "") === focusSid) || rawStats[0];
    if (meRaw) myTeam = getNum(meRaw, ["initial_team_number","team_number","teamNumber","team"], -1);
  }
  const ts = m.team_scores || m.teamScores || [];
  if (Array.isArray(ts) && ts.length >= 2) {
    if (myTeam >= 0) {
      ts.forEach(t => { if (t && typeof t === "object") { const tn = getNum(t,["team_number","teamNumber"],-1), sc = getNum(t,["score"],0); if (tn === myTeam) { mySc = sc; hasSc = true; } else if (tn >= 0) { enSc = sc; hasSc = true; } } });
    } else {
      mySc = getNum(ts[0], ["score"], 0); enSc = getNum(ts[1], ["score"], 0); hasSc = true;
    }
  }
  let res = "";
  if (hasSc) res = mySc > enSc ? "W" : (mySc < enSc ? "L" : "T");
  else {
    const o = getStr(m, ["outcome","result"], "").toLowerCase();
    if (o === "win" || o === "w") res = "W";
    else if (o === "loss" || o === "lose" || o === "l") res = "L";
    else if (o === "tie" || o === "draw" || o === "t") res = "T";
  }
  if (!res) return "";
  const cls = res === "W" ? "res-win" : (res === "L" ? "res-loss" : "res-tie");
  const txt = res === "W" ? "WIN" : (res === "L" ? "LOSS" : "DRAW");
  const banTag = (m.has_banned_player || m.hasBannedPlayer) ? `<span class="ban-pill" title="Banned player in match">BAN</span>` : "";
  return `${banTag}<span class="res-tag ${cls}" style="padding:1px 5px;font-size:9.5px;flex-shrink:0;">${txt}</span>`;
}
