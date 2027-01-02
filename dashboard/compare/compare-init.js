// Module: compare/compare-init.js (DAG rank 12)
import { postToHost, state } from "../core/dashboard-state.js";
import { escapeHtml, renderPlayerAvatarInner, resolvePlayerAvatarUrl } from "../core/dashboard-utils.js";
import { extractCompareVector, getCompareCandidatePool } from "../compare/compare-data.js";
import { drawCmpViewRadar, drawCompareDualRadar } from "../compare/compare-charts.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const closeInspector = (...args) => callHook("closeInspector", ...args);
const openOverallModal = (...args) => callHook("openOverallModal", ...args);
const resolveFriendDisplayName = (...args) => callHook("resolveFriendDisplayName", ...args);
const switchInspectorTab = (...args) => callHook("switchInspectorTab", ...args);
const switchMainView = (...args) => callHook("switchMainView", ...args);

export function openHeadToHeadCompare(opponentSid) {
  if (state.inspector && state.inspector.active && opponentSid && state.inspector.sid === opponentSid) {
    state.compareSidA = state.steam64 || opponentSid;
    state.compareSidB = opponentSid;
    state.overallTab = "compare";
    switchInspectorTab("profile");
    if (!state.profiles[opponentSid] || state.profiles[opponentSid]._private) {
      postToHost({ action: "loadOverallProfile", steam64: opponentSid, force: false });
    }
    return;
  }
  const baseSid = state.steam64;
  state.compareSidA = baseSid || opponentSid;
  state.compareSidB = opponentSid && opponentSid !== state.compareSidA ? opponentSid : "";
  state.overallTab = "compare";
  if (state.inspector && state.inspector.active) closeInspector("profile");
  else openOverallModal(state.compareSidA);
  if (state.compareSidB && (!state.profiles[state.compareSidB] || state.profiles[state.compareSidB]._private)) {
    postToHost({ action: "loadOverallProfile", steam64: state.compareSidB, force: false });
  }
}

export function onCompareSelectChanged() {
  const sA = (document.getElementById("cmpSelectA") || {}).value || "";
  const sB = (document.getElementById("cmpSelectB") || {}).value || "";
  state.compareSidA = sA;
  state.compareSidB = sB;
  [sA, sB].forEach(sid => {
    if (sid && (!state.profiles[sid] || state.profiles[sid]._private)) {
      postToHost({ action: "loadOverallProfile", steam64: sid, force: false });
    }
  });
  renderComparePaneDom();
}

export function buildComparePaneHtml(defaultSidA) {
  const pool = getCompareCandidatePool();
  if (!state.compareSidA) state.compareSidA = defaultSidA || (pool[0] && pool[0].sid) || "";
  if (!state.compareSidB || state.compareSidB === state.compareSidA) {
    const other = pool.find(p => p.sid !== state.compareSidA);
    state.compareSidB = other ? other.sid : state.compareSidA;
  }
  const optsA = pool.map(p => `<option value="${escapeHtml(p.sid)}"${p.sid===state.compareSidA?' selected':''}>${escapeHtml(p.name)}</option>`).join("");
  const optsB = pool.map(p => `<option value="${escapeHtml(p.sid)}"${p.sid===state.compareSidB?' selected':''}>${escapeHtml(p.name)}</option>`).join("");
  return `
    <div class="cmp-bar">
      <select id="cmpSelectA" class="rv-select" style="width:100%;" onchange="onCompareSelectChanged()">${optsA}</select>
      <div class="cmp-vs">1v1 VS</div>
      <select id="cmpSelectB" class="rv-select" style="width:100%;" onchange="onCompareSelectChanged()">${optsB}</select>
    </div>
    <div id="cmpDynamicBody"></div>`;
}

export function renderComparePaneDom() {
  const box = document.getElementById("cmpDynamicBody");
  if (!box) return;
  const en = state.lang === "en";
  const a = extractCompareVector(state.compareSidA);
  const b = extractCompareVector(state.compareSidB);
  const metrics = [
    { l: "Premier / ELO", va: a.elo || null, vb: b.elo || null, fmt: v => v.toLocaleString("en-US"), lower: false },
    { l: "Leetify Rating", va: a.rating, vb: b.rating, fmt: v => (v>=0?"+":"") + v.toFixed(2), lower: false },
    { l: "Aim Rating", va: a.aim || null, vb: b.aim || null, fmt: v => String(Math.round(v)), lower: false },
    { l: "Utility Rating", va: a.util || null, vb: b.util || null, fmt: v => String(Math.round(v)), lower: false },
    { l: en ? "Win Rate" : "勝率", va: a.wr, vb: b.wr, fmt: v => v + "%", lower: false },
    { l: "K/D Ratio", va: a.kd ? Number(a.kd) : null, vb: b.kd ? Number(b.kd) : null, fmt: v => Number(v).toFixed(2), lower: false },
    { l: "ADR", va: a.adr ? Math.round(a.adr) : null, vb: b.adr ? Math.round(b.adr) : null, fmt: v => String(Math.round(v)), lower: false },
    { l: en ? "Counter-Strafe" : "急停 CS%", va: a.cs || null, vb: b.cs || null, fmt: v => Math.round(v) + "%", lower: false },
    { l: en ? "Preaim°" : "預瞄角度", va: a.pre || null, vb: b.pre || null, fmt: v => Number(v).toFixed(1) + "°", lower: true },
    { l: en ? "Reaction TTD" : "反應 TTD", va: a.ttd || null, vb: b.ttd || null, fmt: v => Math.round(v) + "ms", lower: true }
  ];
  let winA = 0, winB = 0;
  const rowsHtml = metrics.map(m => {
    const hasBoth = m.va !== null && m.vb !== null && !isNaN(m.va) && !isNaN(m.vb);
    const aBetter = hasBoth && (m.lower ? m.va < m.vb : m.va > m.vb);
    const bBetter = hasBoth && (m.lower ? m.vb < m.va : m.vb > m.va);
    if (aBetter) winA++; else if (bBetter) winB++;
    const aPct = hasBoth ? Math.max(12, Math.min(88, Math.round(m.lower ? (m.vb / ((m.va + m.vb) || 1) * 100) : (m.va / ((Math.abs(m.va) + Math.abs(m.vb)) || 1) * 100)))) : 50;
    return `<div class="cmp-row">
      <span class="cmp-val${aBetter?' win':''}">${m.va!==null?m.fmt(m.va):'--'}</span>
      <div class="wc-mid">
        <div class="wc-lbl">${escapeHtml(m.l)}</div>
        <div class="wc-bar"><div class="wc-a" style="width:${aPct}%"></div><div class="wc-e" style="width:${100-aPct}%"></div></div>
      </div>
      <span class="cmp-val r${bBetter?' win':''}">${m.vb!==null?m.fmt(m.vb):'--'}</span>
    </div>`;
  }).join("");

  box.innerHTML = `
    <div class="cmp-grid">
      <div class="ov-sec">
        <div class="ov-sec-hdr"><span>${en ? 'Radar Overlay' : '六維重疊雷達'}</span><span class="num" style="color:var(--accent1);">${winA} : ${winB}</span></div>
        <div class="cmp-radar-wrap"><canvas id="ovCompareRadarCanvas"></canvas></div>
        <div style="display:flex;justify-content:space-between;font-size:10.5px;font-weight:700;">
          <span style="color:var(--accent1);">● ${escapeHtml(a.name)} (${winA})</span>
          <span style="color:#f23645;">● ${escapeHtml(b.name)} (${winB})</span>
        </div>
      </div>
      <div class="cmp-rows">${rowsHtml}</div>
    </div>`;

  const preScore = v => v ? Math.max(10, Math.min(100, (18 - v) * 8.2)) : 45;
  const ttdScore = v => v ? Math.max(10, Math.min(100, (860 - v) / 4.2)) : 45;
  const ptsA = [a.aim || 45, a.util || 45, a.cs || 55, Math.min(100, (a.kd || 0.9) * 55), preScore(a.pre), ttdScore(a.ttd)];
  const ptsB = [b.aim || 45, b.util || 45, b.cs || 55, Math.min(100, (b.kd || 0.9) * 55), preScore(b.pre), ttdScore(b.ttd)];
  requestAnimationFrame(() => drawCompareDualRadar(ptsA, ptsB, ["Aim","Util","CS%","K/D","Preaim","TTD"]));
}

export function addPlayerToCompare(sid, name) {
  if (!sid) return;
  if (!state.compareSidA) state.compareSidA = state.steam64 || sid;
  if (sid !== state.compareSidA) state.compareSidB = sid;
  else state.compareSidA = sid;
  if (typeof switchMainView === 'function') switchMainView('compare');
}

export function swapCompareViewPlayers() {
  const tmp = state.compareSidA;
  state.compareSidA = state.compareSidB;
  state.compareSidB = tmp;
  renderStandaloneCompareView();
}

export function clearCompareSlot(slot) {
  if (slot === 'A') state.compareSidA = '';
  else state.compareSidB = '';
  renderStandaloneCompareView();
}

export function onCmpViewSelectChanged() {
  const sA = (document.getElementById('cmpViewSelA') || {}).value || '';
  const sB = (document.getElementById('cmpViewSelB') || {}).value || '';
  state.compareSidA = sA;
  state.compareSidB = sB;
  [sA, sB].forEach(sid => {
    if (sid && (!state.profiles[sid] || state.profiles[sid]._private)) {
      postToHost({ action: 'loadOverallProfile', steam64: sid, force: false });
    }
  });
  renderStandaloneCompareView();
}

export function renderStandaloneCompareView() {
  const slotsEl = document.getElementById('cmpViewSlots');
  const resEl = document.getElementById('cmpViewResult');
  if (!slotsEl || !resEl) return;
  const en = state.lang === 'en';
  const pool = (typeof getCompareCandidatePool === 'function') ? getCompareCandidatePool() : [];
  if (!state.compareSidA && pool[0]) state.compareSidA = pool[0].sid;
  if (!state.compareSidB && pool.length > 1) {
    const other = pool.find(p => p.sid !== state.compareSidA);
    if (other) state.compareSidB = other.sid;
  }
  const buildSlot = (slot, sid) => {
    const opts = `<option value="">${en ? '-- Select player --' : '-- 選擇玩家 --'}</option>` +
      pool.map(p => `<option value="${escapeHtml(p.sid)}"${p.sid === sid ? ' selected' : ''}>${escapeHtml(p.name)}</option>`).join('');
    const prof = sid ? state.profiles[sid] : null;
    const dName = sid ? resolveFriendDisplayName(sid, sid.slice(-6)) : (en ? 'No Player Selected' : '尚未選擇玩家');
    const av = prof ? resolvePlayerAvatarUrl(prof) : '';
    const hasData = Boolean(prof && !prof._private);
    return `<div class="cmp-v-card ${slot === 'A' ? 'side-a' : 'side-b'}">
      <div style="display:flex;justify-content:space-between;align-items:center;">
        <span style="font-size:10.5px;font-weight:700;color:${slot==='A'?'var(--accent1)':'var(--down)'};">PLAYER ${slot}</span>
        ${sid ? `<button type="button" class="p-inspect-btn" onclick="clearCompareSlot('${slot}')">${en ? 'Remove' : '移除'}</button>` : ''}
      </div>
      <div class="cmp-v-head">
        <div class="cmp-v-avatar">${renderPlayerAvatarInner(av, dName, sid || slot, 16)}</div>
        <div style="min-width:0;flex:1;">
          <div style="font-weight:700;color:var(--text-bright);font-size:13.5px;overflow:hidden;text-overflow:ellipsis;">${escapeHtml(dName)}</div>
          <div style="font-family:var(--mono);font-size:10.5px;color:var(--muted);">${sid ? sid : '--'} · <span style="color:${hasData?'var(--up-bright)':'var(--amber)'};">${sid ? (hasData ? (en ? 'Data Ready' : '數據已就緒') : (en ? 'Limited Data' : '數據有限')) : '--'}</span></div>
        </div>
      </div>
      <select id="cmpViewSel${slot}" class="rv-select" style="width:100%;" onchange="onCmpViewSelectChanged()">${opts}</select>
    </div>`;
  };
  slotsEl.innerHTML = buildSlot('A', state.compareSidA) +
    `<div class="cmp-v-mid"><button type="button" class="btn btn-sec" onclick="swapCompareViewPlayers()" title="Swap">⇄</button><span style="font-family:var(--mono);font-weight:800;font-size:11px;color:var(--muted);">VS</span></div>` +
    buildSlot('B', state.compareSidB);

  if (!state.compareSidA || !state.compareSidB) {
    resEl.innerHTML = `<div class="diag-card" style="text-align:center;padding:34px 20px;"><div class="diag-headline">${en ? 'Select two players to compare' : '請選擇兩位玩家以開始 1v1 對比'}</div><div class="diag-summary">${en ? 'Use the dropdowns above or press Ctrl+K to search any player and click VS.' : '可使用上方下拉選單，或按 Ctrl+K 搜尋任意玩家並點擊 VS 加入比較。'}</div></div>`;
    return;
  }

  const a = extractCompareVector(state.compareSidA);
  const b = extractCompareVector(state.compareSidB);
  const metrics = [
    { l: 'Premier / ELO', va: a.elo || null, vb: b.elo || null, fmt: v => Math.round(v).toLocaleString('en-US'), lower: false },
    { l: 'Leetify Rating', va: a.rating, vb: b.rating, fmt: v => (v >= 0 ? '+' : '') + v.toFixed(2), lower: false },
    { l: 'Aim', va: a.aim || null, vb: b.aim || null, fmt: v => String(Math.round(v)), lower: false },
    { l: 'Utility', va: a.util || null, vb: b.util || null, fmt: v => String(Math.round(v)), lower: false },
    { l: 'Positioning', va: a.pos || null, vb: b.pos || null, fmt: v => String(Math.round(v)), lower: false },
    { l: en ? 'Win Rate' : '勝率', va: a.wr, vb: b.wr, fmt: v => v + '%', lower: false },
    { l: 'K/D', va: a.kd ? Number(a.kd) : null, vb: b.kd ? Number(b.kd) : null, fmt: v => Number(v).toFixed(2), lower: false },
    { l: 'ADR', va: a.adr ? Math.round(a.adr) : null, vb: b.adr ? Math.round(b.adr) : null, fmt: v => String(Math.round(v)), lower: false },
    { l: 'CS%', va: a.cs || null, vb: b.cs || null, fmt: v => Math.round(v) + '%', lower: false },
    { l: 'Preaim°', va: a.pre || null, vb: b.pre || null, fmt: v => Number(v).toFixed(1) + '°', lower: true },
    { l: 'TTD', va: a.ttd || null, vb: b.ttd || null, fmt: v => Math.round(v) + 'ms', lower: true }
  ];
  let winsA = 0, winsB = 0;
  const barsHtml = metrics.map(m => {
    const ok = m.va !== null && m.vb !== null;
    const aWin = ok && (m.lower ? m.va < m.vb : m.va > m.vb);
    const bWin = ok && (m.lower ? m.vb < m.va : m.vb > m.va);
    if (aWin) winsA++; else if (bWin) winsB++;
    const sum = ok ? Math.max(0.001, Math.abs(m.va) + Math.abs(m.vb)) : 1;
    const pA = ok ? (m.lower ? Math.round((Math.abs(m.vb) / sum) * 100) : Math.round((Math.max(0, m.va) / Math.max(0.001, Math.max(0, m.va) + Math.max(0, m.vb))) * 100)) : 50;
    const pB = 100 - pA;
    const diffTxt = ok ? ((m.va - m.vb >= 0 ? '+' : '') + (Math.abs(m.va) < 10 ? (m.va - m.vb).toFixed(2) : Math.round(m.va - m.vb))) : 'N/A';
    return `<div class="cmp-v-bar-row">
      <span class="num" style="color:${aWin?'var(--accent1)':'var(--text)'};">${m.va !== null ? m.fmt(m.va) : 'N/A'}</span>
      <div class="cmp-v-track-l"><div class="cmp-v-fill-a" style="width:${pA}%;"></div></div>
      <span class="cmp-v-lbl">${escapeHtml(m.l)}</span>
      <div class="cmp-v-track-r"><div class="cmp-v-fill-b" style="width:${pB}%;"></div></div>
      <span class="num" style="text-align:right;color:${bWin?'var(--down)':'var(--text)'};">${m.vb !== null ? m.fmt(m.vb) : 'N/A'}</span>
      <span class="cmp-v-diff">${diffTxt}</span>
    </div>`;
  }).join('');
  const leader = winsA > winsB ? a.name : (winsB > winsA ? b.name : (en ? 'Evenly Matched' : '勢均力敵'));
  resEl.innerHTML = `
    <div class="cmp-v-summary">
      <div>
        <div style="font-size:10.5px;color:var(--muted);font-weight:700;text-transform:uppercase;">${en ? 'PERFORMANCE SUMMARY' : '綜合表現總結'}</div>
        <div style="font-size:15px;font-weight:700;color:var(--text-bright);margin-top:2px;">${escapeHtml(leader)} <span style="font-size:12px;color:var(--text-sub);font-weight:500;">(${escapeHtml(a.name)} ${winsA} : ${winsB} ${escapeHtml(b.name)})</span></div>
      </div>
      <span class="rv-exchange">${en ? 'Normalized 6-axis Radar + Actual Units' : '單位標準化雷達 + 真實數值對比'}</span>
    </div>
    <div class="cmp-v-grid" style="margin-top:12px;">
      <div class="diag-card">
        <div class="diag-card-hdr"><span class="diag-card-title">${en ? 'Normalized Skill Radar' : '標準化六角能力雷達'}</span></div>
        <div class="cmp-v-radar-wrap"><canvas id="cmpViewRadarCanvas"></canvas></div>
        <div style="display:flex;justify-content:center;gap:16px;font-size:11px;color:var(--text-sub);">
          <span><i style="display:inline-block;width:9px;height:9px;background:var(--accent1);border-radius:2px;margin-right:4px;"></i>${escapeHtml(a.name)}</span>
          <span><i style="display:inline-block;width:9px;height:9px;background:var(--down);border-radius:2px;margin-right:4px;"></i>${escapeHtml(b.name)}</span>
        </div>
      </div>
      <div class="diag-card">
        <div class="diag-card-hdr"><span class="diag-card-title">${en ? 'Metric Breakdown (Δ = A - B)' : '各項指標對比（Δ = A - B）'}</span></div>
        <div>${barsHtml}</div>
      </div>
    </div>`;
  requestAnimationFrame(() => drawCmpViewRadar(a, b));
}
