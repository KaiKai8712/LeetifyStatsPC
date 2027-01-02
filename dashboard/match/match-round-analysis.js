// Module: match/match-round-analysis.js (DAG rank 6)
import { I18N, state } from "../core/dashboard-state.js";
import { escapeHtml, getNum, getStr } from "../core/dashboard-utils.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const openPlayerInspector = (...args) => callHook("openPlayerInspector", ...args);

export function renderPrevRoundCard() {
  const el = document.getElementById('prevRoundCard');
  if (!el) return;
  const en = state.lang === 'en';
  const g = state.gsi && state.gsi.active ? state.gsi : null;
  if (g) {
    el.className = 'prev-round-card is-live';
    const pr = state.gsiPrevRound;
    const modeTxt = g.mode ? String(g.mode).toUpperCase() : 'CS2';
    const mp = String(g.map || 'CS2').replace(/^de_|^cs_/i, '').toUpperCase();
    const sideCol = g.playerTeam === 'CT' ? '#38bdf8' : '#f59e0b';
    if (pr) {
      const resCls = pr.result === 'WIN' ? 'res-win' : (pr.result === 'LOSS' ? 'res-loss' : 'res-tie');
      el.innerHTML = `
        <div class="pr-left">
          <span class="pr-badge-live">● ${en ? 'LIVE GSI' : '即時對局'}</span>
          <span style="font-weight:700;color:var(--text-bright);font-size:12px;">${escapeHtml(mp)} · ${escapeHtml(modeTxt)}</span>
          <span class="pr-kpi"><span class="pr-kpi-k">${en ? 'SIDE' : '陣營'}</span><span class="pr-kpi-v" style="color:${sideCol};">${escapeHtml(g.playerTeam || 'N/A')}</span></span>
          <span class="pr-kpi"><span class="pr-kpi-k">${en ? 'NOW' : '目前'}</span><span class="pr-kpi-v">R${(g.round || 0) + 1}</span></span>
          <span class="res-tag ${resCls}" style="padding:2px 7px;font-size:10px;">${en ? 'PREV R' : '上一回合 R'}${pr.round} · ${escapeHtml(pr.result || 'N/A')}</span>
        </div>
        <div class="pr-grid">
          <span class="pr-kpi"><span class="pr-kpi-k">${en ? 'SCORE' : '比分'}</span><span class="pr-kpi-v">${pr.ctScore}:${pr.tScore}</span></span>
          <span class="pr-kpi"><span class="pr-kpi-k">K/D/A</span><span class="pr-kpi-v">${pr.kills}/${pr.deaths}/${pr.assists}</span></span>
          <span class="pr-kpi"><span class="pr-kpi-k">${en ? 'DMG' : '傷害'}</span><span class="pr-kpi-v">${pr.damage !== null && pr.damage !== undefined ? pr.damage : 'N/A'}</span></span>
          <span class="pr-kpi"><span class="pr-kpi-k">HS</span><span class="pr-kpi-v">${pr.headshots !== null && pr.headshots !== undefined ? pr.headshots : 'N/A'}</span></span>
          <span class="pr-kpi"><span class="pr-kpi-k">${en ? 'UTIL DMG' : '道具傷害'}</span><span class="pr-kpi-v">N/A</span></span>
        </div>`;
    } else {
      el.innerHTML = `
        <div class="pr-left">
          <span class="pr-badge-live">● ${en ? 'LIVE GSI' : '即時對局'}</span>
          <span style="font-weight:700;color:var(--text-bright);font-size:12px;">${escapeHtml(mp)} · ${escapeHtml(modeTxt)} · ${en ? 'Round' : '第'} ${(g.round || 0) + 1}</span>
          <span class="pr-kpi"><span class="pr-kpi-k">${en ? 'SIDE' : '陣營'}</span><span class="pr-kpi-v" style="color:${sideCol};">${escapeHtml(g.playerTeam || 'N/A')}</span></span>
        </div>
        <div class="pr-grid" style="font-size:11px;color:var(--muted);">${en ? 'Waiting for the first round to finish to lock Previous Round stats…' : '等待本回合結束後鎖定並顯示上一已完成回合數據…'}</div>`;
    }
    return;
  }
  el.className = 'prev-round-card is-done hidden';
  el.innerHTML = '';
  return;
}

export function renderRoundAnalysisPanel(match, parsed, me, allies, enemies, mySc, enSc, myTeam) {
  const el = document.getElementById('mdRoundAnalysisPanel');
  if (!el) return;
  const en = state.lang === 'en';
  if (!match || !Array.isArray(parsed) || !parsed.length) {
    const g = state.gsi && state.gsi.active && state.gsiPrevRound ? state.gsiPrevRound : null;
    el.innerHTML = `<div class="ra-card"><div class="ra-card-hdr"><span>${en ? 'Round Analysis' : '回合分析'}</span><span class="num" style="color:var(--muted);">N/A</span></div><div style="font-size:11.5px;color:var(--muted);">${g ? (en ? `Live GSI prev round R${g.round}: ${g.result} (${g.ctScore}:${g.tScore}) · K/D/A ${g.kills}/${g.deaths}/${g.assists}` : `即時 GSI 上一回合 R${g.round}：${g.result}（${g.ctScore}:${g.tScore}）· K/D/A ${g.kills}/${g.deaths}/${g.assists}`) : (en ? 'No detailed round statistics available for this match yet.' : '此對局暫無可顯示的回合分析數據。')}</div></div>`;
    return;
  }
  const det = match.details || {};
  const maxR = getNum(det, ['mpMaxrounds'], 24);
  const totalRounds = (mySc || 0) + (enSc || 0);
  const odArr = Array.isArray(match.openingDuelPlayerStats) ? match.openingDuelPlayerStats : [];
  const odMap = {};
  odArr.forEach(o => { const id = getStr(o, ['steam64Id', 'steam64_id'], ''); if (id) odMap[id] = o; });
  const myOd = me && me.sid ? (odMap[me.sid] || null) : null;
  const fmtPct = v => (v !== null && v !== undefined && !isNaN(Number(v))) ? (Math.round(Number(v) <= 1 ? Number(v) * 100 : Number(v)) + '%') : 'N/A';
  const fmtRat = v => (v !== null && v !== undefined && !isNaN(Number(v))) ? ((v >= 0 ? '+' : '') + Number(v).toFixed(2)) : 'N/A';
  const pr = state.gsi && state.gsi.active ? state.gsiPrevRound : null;
  const sorted = parsed.slice().sort((a, b) => (b.multi5k*5 + b.multi4k*4 + b.multi3k*3 + b.multi2k*2 + b.rating) - (a.multi5k*5 + a.multi4k*4 + a.multi3k*3 + a.multi2k*2 + a.rating));
  const tRat = me && me.tRating !== undefined ? me.tRating : null;
  const ctRat = me && me.ctRating !== undefined ? me.ctRating : null;

  el.innerHTML = `
    <div class="ra-grid">
      <div class="ra-card">
        <div class="ra-card-hdr"><span>${en ? 'Match Round Structure' : '對局回合結構'}</span><span class="num" style="color:var(--accent1);">MR${Math.round(maxR / 2)}</span></div>
        <div class="ra-stat-row"><span>${en ? 'Final Score' : '終場比分'}</span><span class="num" style="font-weight:700;color:var(--text-bright);">${mySc} : ${enSc}</span></div>
        <div class="ra-stat-row"><span>${en ? 'Total Rounds Played' : '總進行回合數'}</span><span class="num">${totalRounds || 'N/A'}</span></div>
        <div class="ra-stat-row"><span>${en ? 'Max Regulation Rounds' : '正規賽上限'}</span><span class="num">${maxR}</span></div>
        <div class="ra-stat-row"><span>${en ? 'Tickrate / Server' : 'Tickrate / 伺服器'}</span><span class="num" style="color:var(--text-sub);">${getNum(det, ['tickrate'], 0) || 'N/A'} tick</span></div>
      </div>
      <div class="ra-card">
        <div class="ra-card-hdr"><span>${en ? 'Your Side & Survival Impact' : '個人攻守與回合影響'}</span><span class="num" style="color:var(--muted);">HALF / SURV</span></div>
        <div class="ra-stat-row"><span>T Side Rating</span><span class="num" style="color:${(tRat||0)>=0?'var(--up-bright)':'var(--down)'};">${tRat !== null && !isNaN(tRat) ? fmtRat(tRat) : 'N/A'}</span></div>
        <div class="ra-stat-row"><span>CT Side Rating</span><span class="num" style="color:${(ctRat||0)>=0?'var(--up-bright)':'var(--down)'};">${ctRat !== null && !isNaN(ctRat) ? fmtRat(ctRat) : 'N/A'}</span></div>
        <div class="ra-stat-row"><span>${en ? 'Rounds Survived' : '回合生存率'}</span><span class="num">${me && me.survPct > 0 ? me.survPct + '%' : 'N/A'}</span></div>
        <div class="ra-stat-row"><span>${en ? 'Trade Success' : '補槍成功率'}</span><span class="num">${me && me.tradeOpp > 0 ? Math.round((me.tradeSucc / me.tradeOpp) * 100) + '% (' + me.tradeSucc + '/' + me.tradeOpp + ')' : 'N/A'}</span></div>
      </div>
      <div class="ra-card">
        <div class="ra-card-hdr"><span>${en ? 'Opening Duels & Prev Round' : '首殺對決與上一回合'}</span><span class="num" style="color:var(--muted);">OPENING</span></div>
        <div class="ra-stat-row"><span>${en ? 'Opening Success' : '總首殺勝率'}</span><span class="num">${myOd ? fmtPct(getNum(myOd, ['openingDuelSuccessPercentage'], null)) : 'N/A'}</span></div>
        <div class="ra-stat-row"><span>${en ? 'CT / T Opening Win%' : 'CT / T 首殺勝率'}</span><span class="num">${myOd ? (fmtPct(getNum(myOd, ['ctOpeningDuelSuccessPercentage'], null)) + ' / ' + fmtPct(getNum(myOd, ['tOpeningDuelSuccessPercentage'], null))) : 'N/A'}</span></div>
        <div class="ra-stat-row"><span>${en ? 'Opening Attempts' : '首殺嘗試率'}</span><span class="num">${myOd ? fmtPct(getNum(myOd, ['openingDuelAttemptsPercentage'], null)) : 'N/A'}</span></div>
        <div class="ra-stat-row"><span>${en ? 'Live Previous Round (GSI)' : '即時上一回合 (GSI)'}</span><span class="num">${pr ? (`R${pr.round} ${pr.result} · ${pr.kills}/${pr.deaths}/${pr.assists}`) : 'N/A'}</span></div>
      </div>
    </div>
    <div class="ra-card">
      <div class="ra-card-hdr">
        <span>${en ? 'Multi-Kill & Opening Round Breakdown (All 10 Players)' : '全場 10 人多殺與首殺回合分布'}</span>
        <span class="num" style="color:var(--muted);font-size:10px;">${en ? 'Round-by-round timeline logs: N/A (not emitted by zero-key API)' : '逐回合時間軸明細：N/A（免 Key API 未提供）'}</span>
      </div>
      <div class="ra-table-wrap">
        <table class="ra-table">
          <thead><tr>
            <th>${en ? 'Player' : '玩家'}</th><th>${en ? 'Side' : '隊伍'}</th><th class="r">2K</th><th class="r">3K</th><th class="r">4K</th><th class="r">5K</th><th class="r">${en ? 'Surv%' : '生存率'}</th><th class="r">${en ? 'Trade' : '補槍'}</th><th class="r">${en ? 'Opening Win%' : '首殺勝率'}</th>
          </tr></thead>
          <tbody>
            ${sorted.map(p => {
              const od = p.sid ? odMap[p.sid] : null;
              const isAlly = p.team === myTeam;
              return `<tr>
                <td><span class="no-i18n" style="font-weight:${p.sid === me.sid ? '800' : '600'};color:${p.sid === me.sid ? 'var(--accent1)' : 'var(--text-bright)'};cursor:pointer;" onclick="${p.sid ? `openPlayerInspector('${escapeHtml(p.sid)}','${escapeHtml(p.name).replace(/'/g,"\\'")}','profile')` : ''}">${escapeHtml(p.name)}</span></td>
                <td style="color:${isAlly ? 'var(--accent1)' : 'var(--down)'};font-weight:700;">${isAlly ? (en ? 'ALLY' : '我方') : (en ? 'ENEMY' : '敵方')}</td>
                <td class="r num">${p.multi2k || 0}</td>
                <td class="r num">${p.multi3k || 0}</td>
                <td class="r num" style="color:${p.multi4k ? 'var(--amber)' : 'var(--muted)'};">${p.multi4k || 0}</td>
                <td class="r num" style="color:${p.multi5k ? 'var(--up-bright)' : 'var(--muted)'};">${p.multi5k || 0}</td>
                <td class="r num">${p.survPct > 0 ? p.survPct + '%' : 'N/A'}</td>
                <td class="r num">${p.tradeOpp > 0 ? (p.tradeSucc + '/' + p.tradeOpp) : 'N/A'}</td>
                <td class="r num">${od ? fmtPct(getNum(od, ['openingDuelSuccessPercentage'], null)) : 'N/A'}</td>
              </tr>`;
            }).join('')}
          </tbody>
        </table>
      </div>
    </div>`;
}
