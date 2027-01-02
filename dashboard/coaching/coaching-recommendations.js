// Module: coaching/coaching-recommendations.js (DAG rank 14)
import { runtime, state } from "../core/dashboard-state.js";
import { escapeHtml, formatShortDate } from "../core/dashboard-utils.js";
import { extractMyRecords } from "../match/match-utility-analysis.js";
import { buildCoachingInsights, computeDiagnosticReport, diagAvgNum, diagAvgPos, diagFmtSigned, diagStatusLabel, getActiveRankBench } from "../coaching/coaching-analysis.js";
import { renderCompetitiveInsightsHtml } from "../coaching/competitive-insights.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const jumpDiagMatch = (...args) => callHook("jumpDiagMatch", ...args);
const renderOverallModalContent = (...args) => callHook("renderOverallModalContent", ...args);
const renderRecordsView = (...args) => callHook("renderRecordsView", ...args);
const toggleDiagEvidence = (...args) => callHook("toggleDiagEvidence", ...args);
const updateDiagFabStatus = (...args) => callHook("updateDiagFabStatus", ...args);

export function loadWeeklyGoals() {
  try {
    const raw = localStorage.getItem("leetify_weekly_goals_v1");
    const arr = raw ? JSON.parse(raw) : [];
    state.weeklyGoals = Array.isArray(arr) ? arr.slice(0, 5) : [];
  } catch (e) { state.weeklyGoals = []; }
  return state.weeklyGoals;
}

export function saveWeeklyGoals() {
  try { localStorage.setItem("leetify_weekly_goals_v1", JSON.stringify(state.weeklyGoals || [])); } catch (e) {}
}

export function toggleWeeklyGoal(key, title, target) {
  if (!Array.isArray(state.weeklyGoals)) loadWeeklyGoals();
  const idx = state.weeklyGoals.findIndex(g => g.key === key);
  if (idx >= 0) state.weeklyGoals.splice(idx, 1);
  else {
    if (state.weeklyGoals.length >= 5) state.weeklyGoals.shift();
    state.weeklyGoals.push({ key, title: String(title || key), target: Number(target) || 0, createdAt: Date.now() });
  }
  saveWeeklyGoals();
  if (state.activeView === "records" && typeof renderRecordsView === "function") renderRecordsView();
  if (state.activeView === "profile" && state.profiles[state.steam64] && typeof renderOverallModalContent === "function") {
    renderOverallModalContent({ steam64: state.steam64, userName: state.userName, profile: state.profiles[state.steam64] });
  }
}


export function renderCoachingCardHtml(metrics, bench, meta) {
  const en = state.lang === "en";
  if (!Array.isArray(state.weeklyGoals) || !state.weeklyGoals.length) loadWeeklyGoals();
  const evalRes = buildCoachingInsights(metrics, bench, meta);
  const tips = evalRes.items;
  const sampleTxt = (evalRes.sampleSize !== null && evalRes.sampleSize > 0)
    ? (en ? `Sample ${evalRes.sampleSize}M` : `樣本 ${evalRes.sampleSize} 場`)
    : (en ? "Sample N/A" : "樣本未標註");
  const lowConfTxt = evalRes.lowConfidence
    ? (en ? " · Low sample (reference only)" : " · 樣本偏少，僅供參考")
    : "";
  const statusLabelMap = en
    ? { insufficient: "INSUFFICIENT", improve: "IMPROVE", on_target: "ON TARGET", exceeds_all: "EXCEEDS ALL" }
    : { insufficient: "資料不足", improve: "待改善", on_target: "達標", exceeds_all: "全面超越" };
  const goalsStrip = (state.weeklyGoals && state.weeklyGoals.length)
    ? `<div class="coach-goals-strip">${state.weeklyGoals.map(g => {
        const mv = metrics ? metrics[g.key] : null;
        const isLower = (g.key === "preaim" || g.key === "ttd" || g.key === "uDeath");
        const met = mv !== null && mv !== undefined && Number.isFinite(Number(mv)) && (isLower ? Number(mv) <= g.target : Number(mv) >= g.target);
        return `<span class="coach-goal-pill${met ? ' met' : ''}">${met ? '✓' : '◎'} ${escapeHtml(g.title)} ${isLower ? '≤' : '≥'} ${g.target}</span>`;
      }).join("")}</div>`
    : "";
  return `
    <div class="rail-title">
      <span>${en ? "AI Coaching Focus · Top 3 Priority Fixes" : "AI 弱點教練卡 · 前 3 大優先突破口"}</span>
      <span class="rail-sub">${statusLabelMap[evalRes.status] || ""} · ${evalRes.validCount}/${evalRes.totalMetrics} · TARGET ${escapeHtml(evalRes.benchLabel)}</span>
    </div>
    <div class="coach-grid">
      ${tips.map(t => {
        const trBadge = t.trendDir === "up"
          ? `<span class="coach-trend up" title="${en ? 'Improving trend' : '近 5 場改善中'}">↑</span>`
          : (t.trendDir === "down" ? `<span class="coach-trend down" title="${en ? 'Worsening trend' : '近 5 場惡化中'}">↓</span>` : "");
        const isPinned = !t.good && !t.insufficient && (state.weeklyGoals || []).some(g => g.key === t.key);
        const safeTitle = escapeHtml(t.title).replace(/'/g, "\\'");
        const goalBtn = (!t.good && !t.insufficient && t.target !== undefined)
          ? `<button type="button" class="coach-goal-btn${isPinned ? ' pinned' : ''}" onclick="toggleWeeklyGoal('${escapeHtml(t.key)}','${safeTitle}',${Number(t.target)})">${isPinned ? (en ? '✓ Weekly Goal' : '✓ 本週目標') : (en ? '+ Set Weekly Goal' : '+ 設為本週目標')}</button>`
          : "";
        return `<div class="coach-card${t.good ? ' good' : (t.crit ? ' crit' : '')}">
          <div class="coach-hdr">
            <span>${escapeHtml(t.title)}${trBadge}</span>
            <span class="coach-gap" style="color:${t.insufficient ? 'var(--muted)' : (t.good ? 'var(--up-bright)' : (t.crit ? 'var(--down)' : 'var(--amber)'))};">${escapeHtml(t.gapTxt)}</span>
          </div>
          <div class="coach-tip">${escapeHtml(t.tip)}</div>
          ${goalBtn}
        </div>`;
      }).join("")}
    </div>
    ${goalsStrip}
    <div class="coach-basis">
      <span>${escapeHtml(sampleTxt + lowConfTxt)} · ${en ? `Evaluated ${evalRes.validCount}/${evalRes.totalMetrics} valid metrics` : `有效評估指標 ${evalRes.validCount}/${evalRes.totalMetrics} 項`}</span>
      <span>${en ? "Basis: Interpolated rank tier; missing / zero-opportunity fields are null (never defaulted to 0)." : "依據：牌位連續插值均標比對；缺值或無機會項目以 null 略過，不預設為 0。"}</span>
    </div>`;
}


export function renderDiagnosticView() {
  const body = document.getElementById("diagBody");
  if (!body) return;
  const en = state.lang === "en";
  const tf = state.diagTf || "m20";
  document.querySelectorAll("#diagTfGroup [data-diag-tf]").forEach(b => {
    b.classList.toggle("active", b.getAttribute("data-diag-tf") === tf);
  });
  const benchSel = document.getElementById("diagRankBenchSel");
  if (benchSel && benchSel.value !== (state.rankBenchKey || "auto")) {
    benchSel.value = state.rankBenchKey || "auto";
  }

  const focusSid = state.viewingFriendSteam64 || state.steam64;
  const prof = focusSid ? state.profiles[focusSid] : null;
  const focusName = (state.inspector && state.inspector.active)
    ? (state.inspector.name || state.inspector.sid)
    : (state.userName || (en ? "MY ACCOUNT" : "我的帳號"));
  const scopeEl = document.getElementById("diagScopeBadge");
  if (scopeEl) scopeEl.textContent = (state.inspector && state.inspector.active) ? (focusName.toUpperCase() + " · INSPECT") : (en ? "MY ACCOUNT" : "我的帳號");

  const allRows = extractMyRecords();
  const limit = tf === "m10" ? 10 : (tf === "m20" ? 20 : (tf === "m30" ? 30 : allRows.length));
  const rows = allRows.slice(0, limit);
  const sampleEl = document.getElementById("diagSampleBadge");
  if (sampleEl) sampleEl.textContent = `${rows.length} MATCHES`;

  const bench = getActiveRankBench();
  const rep = computeDiagnosticReport(rows, bench, prof);
  runtime.currentDiagChartRows = rows.slice().sort((a, b) => a.ts - b.ts);
  if (typeof updateDiagFabStatus === "function") updateDiagFabStatus();

  if (rep.lowData) {
    body.innerHTML = `<div class="diag-card" style="text-align:center;padding:36px 20px;">
      <div class="diag-headline">${en ? "Need at least 3 matches to run diagnosis" : "至少需要 3 場對局才能進行深度競技診斷"}</div>
      <div class="diag-summary">${en ? `Currently found ${rep.count} match(es). Play or sync more CS2 matches to unlock root-cause loss analysis.` : `目前僅讀取到 ${rep.count} 場對局。請先同步或完成更多 CS2 比賽後再回到這裡查看敗因分析。`}</div>
    </div>`;
    return;
  }

  const streakTxt = rep.streakCount >= 2
    ? (rep.streakType === "L" ? (en ? `${rep.streakCount}L Streak` : `${rep.streakCount} 連敗`) : (en ? `${rep.streakCount}W Streak` : `${rep.streakCount} 連勝`))
    : (en ? "Mixed" : "勝負交錯");
  const streakCol = (rep.streakType === "L" && rep.streakCount >= 2) ? "var(--down)" : (rep.streakType === "W" && rep.streakCount >= 2 ? "var(--up-bright)" : "var(--text-bright)");
  const wrCol = rep.wr < 45 ? "var(--down)" : (rep.wr >= 55 ? "var(--up-bright)" : "var(--amber)");
  const ratCol = rep.avgRating < 0 ? "var(--down)" : "var(--up-bright)";

  const top3Html = rep.top3.map((p, i) => {
    const evOpen = state.diagExpandedEv === p.id;
    const evMatches = rows.slice().filter(r => {
      if (p.id === "aim") return (r.preaim > 0 && r.preaim > bench.preaim + 0.5) || (r.csGood > 0 && r.csGood < bench.csGood - 3);
      if (p.id === "firepower") return r.rating <= -0.5 || (r.adr > 0 && r.adr < bench.adr - 5);
      if (p.id === "sides") return (r.tRating !== null && r.tRating <= -1.0) || (r.ctRating !== null && r.ctRating <= -1.0);
      if (p.id === "teamplay") return r.tradeAtt > 0 && (r.tradeSucc / r.tradeAtt) * 100 < bench.trade;
      if (p.id === "utility") return r.uDeath > bench.uDeath + 40 || (r.util !== null && r.util < bench.util - 5);
      return r.res === "L";
    }).slice(0, 4);
    const evHtml = evOpen ? `<div class="diag-ev-drawer">${evMatches.length ? evMatches.map(mr =>
      `<button type="button" class="diag-loss-row" style="padding:5px 8px;" onclick="jumpDiagMatch(${mr.origIdx})">
        <span class="diag-loss-map">${escapeHtml(mr.map)}</span>
        <span class="diag-loss-score" style="color:${mr.res==='W'?'var(--up-bright)':'var(--down)'};">${escapeHtml(mr.score)}</span>
        <span class="diag-loss-stat">R ${diagFmtSigned(mr.rating, 2)} · ADR ${mr.adr}</span>
      </button>`).join("") : `<span class="diag-card-sub">${en ? "No outlier matches found for this metric." : "此指標暫無明顯離群對局。"}</span>`}</div>` : "";
    return `
    <div class="diag-top3-item" style="flex-direction:column;gap:4px;">
      <div style="display:flex;align-items:flex-start;gap:8px;width:100%;">
        <span class="diag-rank-num r${i + 1}">${i + 1}</span>
        <div class="diag-top3-info">
          <div class="diag-top3-title">
            <span>${escapeHtml(en ? p.titleEn : p.titleZh)}</span>
            <span class="diag-sev-pill ${p.status}">${diagStatusLabel(p.status, en)} · ${p.score}</span>
          </div>
          <div class="diag-top3-sub"><b>${en ? "Fact:" : "觀察事實："}</b>${escapeHtml(en ? p.evidenceEn : p.evidenceZh)}</div>
          <button type="button" class="diag-ev-btn" onclick="toggleDiagEvidence('${p.id}')">${evOpen ? (en ? "Hide Evidence" : "收合相關對局") : (en ? `View Related Matches (${evMatches.length})` : `查看相關對局證據 (${evMatches.length} 場)`)}</button>
        </div>
      </div>
      ${evHtml}
    </div>`;
  }).join("");

  const pillarsHtml = rep.pillars.map(p => `
    <div class="diag-pillar-item">
      <div class="diag-pillar-top">
        <span class="diag-pillar-name">${escapeHtml(en ? p.titleEn : p.titleZh)} <span class="diag-sev-pill ${p.status}">${diagStatusLabel(p.status, en)}</span></span>
        <span class="diag-pillar-meta"><span>${escapeHtml(p.mainValStr)}</span><span style="color:var(--muted);">vs ${escapeHtml(p.benchStr)}</span><b style="color:${p.status==='critical'?'var(--down)':(p.status==='warning'?'var(--amber)':(p.status==='strong'?'var(--up-bright)':'var(--accent1)'))}">${p.score}</b></span>
      </div>
      <div class="diag-bar-track"><div class="diag-bar-fill ${p.status}" style="width:${p.score}%"></div></div>
      <div class="diag-pillar-ev">${escapeHtml(en ? p.evidenceEn : p.evidenceZh)}</div>
    </div>`).join("");

  const wlHtml = rep.wlRows.map(row => `
    <tr class="${row.bad ? "bad-drop" : (row.good ? "good-delta" : "")}">
      <td>${escapeHtml(en ? row.lblEn : row.lblZh)}</td>
      <td>${escapeHtml(String(row.w))}</td>
      <td>${escapeHtml(String(row.l))}</td>
      <td>${escapeHtml(String(row.d))}</td>
      <td style="color:var(--muted);">${escapeHtml(String(row.b))}</td>
    </tr>`).join("");

  const mapHtml = rep.mapBleed.slice(0, 7).map(m => {
    const mCol = m.wr < 45 ? "var(--down)" : (m.wr >= 55 ? "var(--up-bright)" : "var(--amber)");
    return `<div class="diag-map-row">
      <span class="diag-map-name">${escapeHtml(m.map)}</span>
      <span class="diag-map-rec">${m.w}W-${m.l}L${m.t ? "-" + m.t + "T" : ""}</span>
      <div class="diag-map-bar"><i style="width:${m.wr}%;background:${mCol};"></i></div>
      <span class="diag-map-wr" style="color:${mCol};">${m.wr}%</span>
      <span class="diag-map-split">T ${diagFmtSigned(m.tRat, 1)} / CT ${diagFmtSigned(m.ctRat, 1)}</span>
    </div>`;
  }).join("");

  const f = rep.fatigue;
  const fmtB = (b) => b.n ? `${b.wr !== null ? b.wr + "%" : "--"} WR` : "--";
  const fmtBRat = (b) => b.n ? `${b.n}M · R ${diagFmtSigned(b.rat, 2)}` : (en ? "No data" : "無樣本");

  const planHtml = rep.top3.map((p, i) => `
    <div class="diag-plan-card p${i + 1}">
      <div class="diag-plan-hdr">
        <span class="diag-plan-title">#${i + 1} ${escapeHtml(en ? p.drillTitleEn : p.drillTitleZh)}</span>
        <span class="diag-plan-min">${escapeHtml(p.drillMinutes)}</span>
      </div>
      <div class="diag-plan-body">${escapeHtml(en ? p.drillBodyEn : p.drillBodyZh)}</div>
    </div>`).join("");

  const lossesHtml = rep.lossList.length ? rep.lossList.map(item => {
    const r = item.row;
    return `<button type="button" class="diag-loss-row" onclick="jumpDiagMatch(${r.origIdx})">
      <span class="diag-loss-map">${escapeHtml(r.map)}</span>
      <span class="diag-loss-score">${escapeHtml(r.score)}</span>
      <span class="diag-loss-stat">${formatShortDate(r.date)} · K/D ${r.kills}/${r.deaths} · ADR ${r.adr} · R ${diagFmtSigned(r.rating, 2)}</span>
      <span class="diag-loss-tags">${item.tags.map(tg => `<span class="diag-tag ${tg.cls}">${escapeHtml(en ? tg.txtEn : tg.txtZh)}</span>`).join("")}</span>
    </button>`;
  }).join("") : `<div class="diag-card-sub" style="padding:8px 2px;">${en ? "No losses found in this timeframe." : "此區間沒有敗場紀錄，繼續保持！"}</div>`;

  body.innerHTML = `
    <div class="diag-hero sev-${rep.verdictLevel}">
      <div class="diag-hero-left">
        <div class="diag-eyebrow">
          <span>${en ? "ROOT-CAUSE LOSS VERDICT" : "核心敗因診斷報告"}</span>
          <span class="diag-sev-pill ${rep.verdictLevel}">${en ? "VS " + bench.label : "基準 " + bench.label}</span>
        </div>
        <div class="diag-headline">${escapeHtml(en ? rep.headlineEn : rep.headlineZh)}</div>
        <div class="diag-summary">${escapeHtml(en ? rep.summaryEn : rep.summaryZh)}</div>
        <div class="diag-kpi-row">
          <div class="diag-kpi-chip"><span class="diag-kpi-lbl">${en ? "Record" : "區間戰績"}</span><span class="diag-kpi-val">${rep.wins}W-${rep.losses}L${rep.ties ? "-" + rep.ties + "T" : ""}</span></div>
          <div class="diag-kpi-chip"><span class="diag-kpi-lbl">${en ? "Win Rate" : "勝率"}</span><span class="diag-kpi-val" style="color:${wrCol};">${rep.wr}%</span></div>
          <div class="diag-kpi-chip"><span class="diag-kpi-lbl">${en ? "Avg Rating" : "場均 Rating"}</span><span class="diag-kpi-val" style="color:${ratCol};">${diagFmtSigned(rep.avgRating, 2)}</span></div>
          <div class="diag-kpi-chip"><span class="diag-kpi-lbl">${en ? "Current Streak" : "目前狀態"}</span><span class="diag-kpi-val" style="color:${streakCol};">${escapeHtml(streakTxt)}</span></div>
          <div class="diag-kpi-chip"><span class="diag-kpi-lbl">${en ? "5M Trend" : "近 5 場走勢"}</span><span class="diag-kpi-val" style="color:${rep.trendDrop < -0.5 ? "var(--down)" : (rep.trendDrop > 0.5 ? "var(--up-bright)" : "var(--text-bright)")};">${diagFmtSigned(rep.trendDrop, 2)}</span></div>
        </div>
      </div>
      <div class="diag-top3-box">
        <div class="diag-top3-hdr">${en ? "TOP 3 BOTTLENECKS TO FIX FIRST" : "最優先修正的 3 大技術瓶頸"}</div>
        <div class="diag-top3-list">${top3Html}</div>
      </div>
    </div>

    <div class="diag-grid-2">
      <div class="diag-card">
        <div class="diag-card-hdr">
          <span class="diag-card-title">${en ? "6-Pillar Diagnostic Scorecard" : "六大技術環節健檢分數"}</span>
          <span class="diag-card-sub">${en ? "Sorted by severity (worst first)" : "依急迫度由高到低排序"}</span>
        </div>
        <div class="diag-pillar-list">${pillarsHtml}</div>
      </div>

      <div class="diag-card">
        <div class="diag-card-hdr">
          <span class="diag-card-title">${en ? "Win vs Loss Technical Breakdown" : "勝場 vs 敗場技術對比"}</span>
          <span class="diag-card-sub">${en ? "Red = big drop when losing" : "紅字代表敗場時明顯下滑"}</span>
        </div>
        <div class="diag-loss-only-bar">
          ${(rep.wlRows || []).filter(r => r && r.bad).slice(0, 4).map(r => `<span class="diag-loss-only-pill">${en ? 'Loss Drop: ' : '敗場下滑：'}${escapeHtml(en ? (r.lblEn || r.lblZh) : r.lblZh)} ${escapeHtml(r.deltaTxt || '')}</span>`).join("")}
        </div>
        <div class="diag-wl-wrap">
          <table class="diag-wl-table">
            <thead><tr>
              <th>${en ? "Metric" : "數據指標"}</th>
              <th>${en ? "Wins" : "勝場均"}</th>
              <th>${en ? "Losses" : "敗場均"}</th>
              <th>${en ? "Delta" : "落差"}</th>
              <th>${en ? "Rank Avg" : "同段均標"}</th>
            </tr></thead>
            <tbody>${wlHtml}</tbody>
          </table>
        </div>
      </div>
    </div>

    <div class="diag-card">
      <div class="diag-card-hdr">
        <span class="diag-card-title">${en ? "Form Trajectory & Session Fatigue Markers" : "近期狀態曲線與連打疲勞標記"}</span>
        <span class="diag-card-sub">${en ? "Green = Win · Red = Loss · Ring = Session Game 4+" : "綠點=勝 · 紅點=敗 · 外圈=同日連打第 4 場以上"}</span>
      </div>
      <div class="diag-chart-wrap"><canvas id="diagFormCanvas"></canvas></div>
    </div>

    <div class="diag-grid-2">
      <div class="diag-card">
        <div class="diag-card-hdr">
          <span class="diag-card-title">${en ? "Map Bleed Breakdown" : "掉分黑洞地圖分析"}</span>
          <span class="diag-card-sub">${en ? "Sorted by worst net W-L" : "依淨勝差由最差排序"}</span>
        </div>
        <div class="diag-map-list">${mapHtml}</div>
      </div>

      <div class="diag-card">
        <div class="diag-card-hdr">
          <span class="diag-card-title">${en ? "Session Fatigue, Tilt & Loss Anatomy" : "連打疲勞、上頭與敗場結構"}</span>
          <span class="diag-card-sub">${en ? "Same session = < 90 min gap" : "間隔 90 分鐘內視為同次連打"}</span>
        </div>
        <div class="diag-fatigue-grid">
          <div class="diag-fat-box"><span class="diag-fat-lbl">${en ? "Games 1-2" : "前 1-2 場"}</span><span class="diag-fat-val">${fmtB(f.b12)}</span><span class="diag-fat-sub">${fmtBRat(f.b12)}</span></div>
          <div class="diag-fat-box"><span class="diag-fat-lbl">${en ? "Games 3-4" : "連打 3-4 場"}</span><span class="diag-fat-val" style="color:${f.b34.rat !== null && f.b12.rat !== null && f.b34.rat < f.b12.rat - 0.8 ? "var(--down)" : "var(--text-bright)"};">${fmtB(f.b34)}</span><span class="diag-fat-sub">${fmtBRat(f.b34)}</span></div>
          <div class="diag-fat-box"><span class="diag-fat-lbl">${en ? "Games 5+" : "連打 5+ 場"}</span><span class="diag-fat-val" style="color:${f.b5p.rat !== null && f.b12.rat !== null && f.b5p.rat < f.b12.rat - 0.8 ? "var(--down)" : "var(--text-bright)"};">${fmtB(f.b5p)}</span><span class="diag-fat-sub">${fmtBRat(f.b5p)}</span></div>
        </div>
        <div class="diag-anatomy-strip">
          <div class="diag-fat-box"><span class="diag-fat-lbl">${en ? "Low Impact L" : "個人失常敗"}</span><span class="diag-fat-val" style="color:${rep.underperformLosses > 0 ? "var(--down)" : "var(--text-bright)"};">${rep.underperformLosses}</span><span class="diag-fat-sub">Rating ≤ -1.0</span></div>
          <div class="diag-fat-box"><span class="diag-fat-lbl">${en ? "Close Losses" : "3 分內惜敗"}</span><span class="diag-fat-val" style="color:var(--amber);">${rep.closeLosses}</span><span class="diag-fat-sub">${en ? "Decided by clutch" : "差關鍵局收尾"}</span></div>
          <div class="diag-fat-box"><span class="diag-fat-lbl">${en ? "Carry Losses" : "高輸出盡力局"}</span><span class="diag-fat-val" style="color:var(--accent1);">${rep.carryLosses}</span><span class="diag-fat-sub">${en ? "Rating ≥ +0.3" : "個人發揮正常"}</span></div>
        </div>
        <div class="diag-card-sub" style="line-height:1.45;">
          ${en
            ? `Post-loss requeue (<90m): ${f.tiltStat.n}M, avg R ${diagFmtSigned(f.tiltStat.rat, 2)} vs fresh/post-win: ${f.freshStat.n}M, avg R ${diagFmtSigned(f.freshStat.rat, 2)}.`
            : `輸後 90 分鐘內秒排：${f.tiltStat.n} 場（均 R ${diagFmtSigned(f.tiltStat.rat, 2)}） · 休息或勝後開排：${f.freshStat.n} 場（均 R ${diagFmtSigned(f.freshStat.rat, 2)}）。`}
        </div>
      </div>
    </div>

    <div class="diag-card">
      <div class="diag-card-hdr">
        <span class="diag-card-title">${en ? "AI Training Advice (Separated from Observed Facts)" : "訓練建議（與上方觀察事實區隔）"}</span>
        <span class="diag-card-sub">${en ? `Confidence: ${rows.length >= 15 ? 'High' : (rows.length >= 8 ? 'Medium' : 'Low')} (${rows.length}M)` : `數據信心度：${rows.length >= 15 ? '高' : (rows.length >= 8 ? '中' : '低')}（${rows.length} 場）`}</span>
      </div>
      <div class="diag-plan-grid">${planHtml}</div>
    </div>

    ${(() => {
      if (allRows.length < 12) {
        return `<div class="diag-card"><div class="diag-card-hdr"><span class="diag-card-title">${en ? "Historical Improvement Tracker" : "歷史進步追蹤（近 10 場 vs 前 10 場）"}</span><span class="diag-card-sub">${en ? "Insufficient data" : "數據不足"}</span></div><div class="diag-card-sub">${en ? `Need at least 12 matches to compare periods (currently ${allRows.length}).` : `至少需要 12 場對局才能比較前後區間進步幅度（目前 ${allRows.length} 場）。`}</div></div>`;
      }
      const cur10 = allRows.slice(0, 10);
      const prev10 = allRows.slice(10, 20);
      const avg = (a, fn) => diagAvgNum(a, fn);
      const avgP = (a, fn) => diagAvgPos(a, fn);
      const wrOf = (a) => { const dec = a.filter(x => x.res === "W" || x.res === "L"); return dec.length ? Math.round((dec.filter(x => x.res === "W").length / dec.length) * 100) : null; };
      const items = [
        { l: en ? "Win Rate" : "勝率", c: wrOf(cur10), p: wrOf(prev10), u: "%", low: false },
        { l: "Rating", c: avg(cur10, x => x.rating), p: avg(prev10, x => x.rating), u: "", dec: 2, low: false },
        { l: "ADR", c: avgP(cur10, x => x.adr), p: avgP(prev10, x => x.adr), u: "", dec: 0, low: false },
        { l: "CS%", c: avgP(cur10, x => x.csGood), p: avgP(prev10, x => x.csGood), u: "%", dec: 0, low: false }
      ];
      const boxes = items.map(it => {
        const valid = it.c !== null && it.p !== null;
        const d = valid ? (it.c - it.p) : 0;
        const better = valid && (it.low ? d < 0 : d > 0);
        const col = !valid ? "var(--muted)" : (Math.abs(d) < 0.01 ? "var(--text-sub)" : (better ? "var(--up-bright)" : "var(--down)"));
        const dec = it.dec !== undefined ? it.dec : 0;
        return `<div class="diag-fat-box">
          <span class="diag-fat-lbl">${escapeHtml(it.l)}</span>
          <span class="diag-fat-val">${it.c !== null ? it.c.toFixed(dec) + it.u : "N/A"}</span>
          <span class="diag-fat-sub" style="color:${col};">${valid ? ((d >= 0 ? "+" : "") + d.toFixed(dec) + it.u + (en ? " vs prior" : " 較前期")) : "N/A"}</span>
        </div>`;
      }).join("");
      return `<div class="diag-card"><div class="diag-card-hdr"><span class="diag-card-title">${en ? "Historical Improvement Tracker" : "歷史進步追蹤（近 10 場 vs 前 10 場）"}</span><span class="diag-card-sub">${cur10.length}M vs ${prev10.length}M</span></div><div class="diag-imp-grid">${boxes}</div></div>`;
    })()}

    ${renderCompetitiveInsightsHtml(allRows, state.matches, focusSid, state.profiles, state.lang)}

    <div class="diag-card">
      <div class="diag-card-hdr">
        <span class="diag-card-title">${en ? "Recent Losses Quick-Jump Review" : "近期敗場復盤快切"}</span>
        <span class="diag-card-sub">${en ? "Click any loss to open its 10-player scoreboard" : "點擊任一敗場直接跳轉 10 人詳細數據"}</span>
      </div>
      <div class="diag-loss-list">${lossesHtml}</div>
    </div>
  `;

  requestAnimationFrame(() => drawDiagFormCanvas(runtime.currentDiagChartRows));
}


export function drawDiagFormCanvas(rows) {
  const canvas = document.getElementById("diagFormCanvas");
  if (!canvas || !Array.isArray(rows) || !rows.length) return;
  const rect = canvas.getBoundingClientRect();
  if (rect.width < 60 || rect.height < 60) return;
  const dpr = window.devicePixelRatio || 1;
  const W = Math.round(rect.width), H = Math.round(rect.height);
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
  const colMuted = cs.getPropertyValue("--muted").trim() || "#8b949e";
  const colAcc = cs.getPropertyValue("--accent1").trim() || "#2962ff";
  const colUp = cs.getPropertyValue("--up-bright").trim() || "#26a69a";
  const colDn = cs.getPropertyValue("--down").trim() || "#f23645";
  const colAmb = cs.getPropertyValue("--amber").trim() || "#f59e0b";

  const padL = 42, padR = 18, padT = 18, padB = 26;
  const cw = W - padL - padR, ch = H - padT - padB;
  const vals = rows.map(r => r.rating || 0);
  let minV = Math.min(-2, ...vals), maxV = Math.max(2, ...vals);
  const span = Math.max(1, maxV - minV);
  minV -= span * 0.12; maxV += span * 0.12;
  const yOf = (v) => padT + ((maxV - v) / (maxV - minV)) * ch;
  const xOf = (i) => rows.length === 1 ? (padL + cw / 2) : (padL + (i / (rows.length - 1)) * cw);

  // Grid lines
  ctx.strokeStyle = colGrid; ctx.lineWidth = 1;
  ctx.font = '10px "Euclid Circular B", "Euclid Circular A", sans-serif';
  ctx.fillStyle = colMuted; ctx.textAlign = "right"; ctx.textBaseline = "middle";
  const ticks = [minV, 0, maxV];
  ticks.forEach(t => {
    const y = yOf(t);
    ctx.save();
    if (t === 0) ctx.setLineDash([4, 3]);
    ctx.beginPath(); ctx.moveTo(padL, y); ctx.lineTo(W - padR, y); ctx.stroke();
    ctx.restore();
    ctx.fillText((t >= 0 ? "+" : "") + t.toFixed(1), padL - 6, y);
  });

  // Area fill
  if (rows.length >= 2) {
    const grad = ctx.createLinearGradient(0, padT, 0, H - padB);
    grad.addColorStop(0, "rgba(41,98,255,0.22)");
    grad.addColorStop(1, "rgba(41,98,255,0.01)");
    ctx.beginPath();
    rows.forEach((r, i) => {
      const x = xOf(i), y = yOf(r.rating || 0);
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    });
    ctx.lineTo(xOf(rows.length - 1), yOf(0));
    ctx.lineTo(xOf(0), yOf(0));
    ctx.closePath();
    ctx.fillStyle = grad;
    ctx.fill();
  }

  // Line
  ctx.beginPath();
  ctx.strokeStyle = colAcc; ctx.lineWidth = 2.2;
  rows.forEach((r, i) => {
    const x = xOf(i), y = yOf(r.rating || 0);
    if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
  });
  ctx.stroke();

  // Nodes
  rows.forEach((r, i) => {
    const x = xOf(i), y = yOf(r.rating || 0);
    const nc = r.res === "W" ? colUp : (r.res === "L" ? colDn : colAmb);
    if (r._sessGameIdx >= 4) {
      ctx.beginPath(); ctx.arc(x, y, 7, 0, Math.PI * 2);
      ctx.strokeStyle = colAmb; ctx.lineWidth = 1.6; ctx.stroke();
    }
    ctx.beginPath(); ctx.arc(x, y, 3.8, 0, Math.PI * 2);
    ctx.fillStyle = nc; ctx.fill();
  });

  // X-axis first/mid/last labels
  ctx.fillStyle = colMuted; ctx.textAlign = "center"; ctx.textBaseline = "top";
  const idxs = rows.length <= 2 ? rows.map((_, i) => i) : [0, Math.floor((rows.length - 1) / 2), rows.length - 1];
  idxs.forEach(i => {
    ctx.fillText(formatShortDate(rows[i].date).split(" ")[0], xOf(i), H - padB + 7);
  });
}

/* Interactive TradingView Canvas Chart */
