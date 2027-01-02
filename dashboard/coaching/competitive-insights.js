// Module: coaching/competitive-insights.js (DAG rank 0 — zero imports, zero extra API requests)
// F1 Form Heat · F2 Duo Synergy · F3 Best Queue Hours · F4 Fatigue Alert · F5 Local GSI Econ Review

const GSI_ECON_KEY = "leetify_gsi_econ_v1";
const MAX_ECON_ROUNDS = 200;

function _esc(s) {
  return String(s === null || s === undefined ? "" : s)
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

function _avg(arr, fn) {
  const vals = arr.map(fn).filter(v => typeof v === "number" && Number.isFinite(v));
  if (!vals.length) return null;
  return vals.reduce((s, v) => s + v, 0) / vals.length;
}

// F1: Form Heat (Last 5 vs Prior 5) — reads real extractMyRecords() field `r.aim` (fallback `r.matchAim`)
export function computeFormHeat(records) {
  const list = Array.isArray(records) ? records : [];
  if (list.length < 6) {
    return { status: "insufficient", sample: list.length, partial: false, ratDelta: null, adrDelta: null, aimDelta: null, curRat: null, prevRat: null };
  }
  const cur = list.slice(0, 5);
  const prev = list.slice(5, 10);
  const toNumOrNaN = v => (v === null || v === undefined || v === "" ? NaN : Number(v));
  const curRat = _avg(cur, r => toNumOrNaN(r.rating));
  const prevRat = _avg(prev, r => toNumOrNaN(r.rating));
  const curAdr = _avg(cur, r => (Number(r.adr) > 0 ? Number(r.adr) : NaN));
  const prevAdr = _avg(prev, r => (Number(r.adr) > 0 ? Number(r.adr) : NaN));
  const pickAim = r => {
    const a = r && r.aim !== undefined && r.aim !== null ? Number(r.aim) : (r && r.matchAim !== undefined && r.matchAim !== null ? Number(r.matchAim) : NaN);
    return a > 0 ? a : NaN;
  };
  const curAim = _avg(cur, pickAim);
  const prevAim = _avg(prev, pickAim);
  const ratDelta = (curRat !== null && prevRat !== null) ? Number((curRat - prevRat).toFixed(2)) : null;
  const adrDelta = (curAdr !== null && prevAdr !== null) ? Math.round(curAdr - prevAdr) : null;
  const aimDelta = (curAim !== null && prevAim !== null) ? Math.round(curAim - prevAim) : null;
  let status = "steady";
  if ((ratDelta !== null && ratDelta >= 1.0) || (adrDelta !== null && adrDelta >= 8)) status = "hot";
  else if ((ratDelta !== null && ratDelta <= -1.0) || (adrDelta !== null && adrDelta <= -8)) status = "cold";
  return {
    status,
    sample: Math.min(10, list.length),
    partial: list.length < 10,
    curRat: curRat !== null ? Number(curRat.toFixed(2)) : null,
    prevRat: prevRat !== null ? Number(prevRat.toFixed(2)) : null,
    ratDelta,
    adrDelta,
    aimDelta
  };
}

// F2: Duo Synergy Leaderboard (teammates with >= 2 shared cached matches, deduplicated per match)
export function computeDuoSynergy(matches, mySid, profiles) {
  const list = Array.isArray(matches) ? matches : [];
  const meId = String(mySid || "");
  if (!meId || !list.length) return [];
  const map = {};
  const getTeam = p => {
    const raw = p.initial_team_number !== undefined ? p.initial_team_number
      : (p.initialTeamNumber !== undefined ? p.initialTeamNumber
      : (p.team_number !== undefined ? p.team_number
      : (p.teamNumber !== undefined ? p.teamNumber : p.team)));
    return raw === null || raw === undefined || raw === "" ? NaN : Number(raw);
  };
  for (let i = 0; i < list.length; i++) {
    const m = list[i];
    if (!m || typeof m !== "object") continue;
    const stats = Array.isArray(m.stats) ? m.stats : (Array.isArray(m.player_stats) ? m.player_stats : (Array.isArray(m.playerStats) ? m.playerStats : []));
    const me = stats.find(p => String((p && (p.steam64_id || p.steam64Id || p.steam_id || p.id)) || "") === meId);
    if (!me) continue;
    const myTeam = getTeam(me);
    if (!Number.isFinite(myTeam)) continue;
    const ts = Array.isArray(m.team_scores) ? m.team_scores : (Array.isArray(m.teamScores) ? m.teamScores : []);
    let mySc = null, enSc = null;
    for (let j = 0; j < ts.length; j++) {
      const t = ts[j];
      if (!t) continue;
      const tn = Number(t.team_number !== undefined ? t.team_number : t.teamNumber);
      const sc = Number(t.score);
      if (tn === myTeam) mySc = sc; else if (Number.isFinite(tn)) enSc = sc;
    }
    const res = (mySc !== null && enSc !== null) ? (mySc > enSc ? "W" : (mySc < enSc ? "L" : "T")) : "";
    const seenInMatch = new Set();
    for (let k = 0; k < stats.length; k++) {
      const p = stats[k];
      const sid = String((p && (p.steam64_id || p.steam64Id || p.steam_id || p.id)) || "");
      if (!sid || sid === meId || seenInMatch.has(sid)) continue;
      const pt = getTeam(p);
      if (pt !== myTeam) continue;
      seenInMatch.add(sid);
      if (!map[sid]) {
        const pr = (profiles && profiles[sid]) || {};
        map[sid] = { sid, name: p.name || pr.name || sid.slice(-6), w: 0, l: 0, t: 0, games: 0 };
      }
      map[sid].games++;
      if (res === "W") map[sid].w++;
      else if (res === "L") map[sid].l++;
      else if (res === "T") map[sid].t++;
    }
  }
  return Object.values(map)
    .filter(x => x.games >= 2)
    .map(x => {
      const dec = x.w + x.l;
      return { ...x, wr: dec > 0 ? Math.round((x.w / dec) * 100) : null };
    })
    .sort((a, b) => ((b.wr === null ? -1 : b.wr) - (a.wr === null ? -1 : a.wr)) || (b.games - a.games))
    .slice(0, 5);
}

// F3: Best Queue Hours (4 local time-of-day buckets; requires >= 2 decided games)
export function computeBestQueueHours(records) {
  const list = Array.isArray(records) ? records : [];
  const buckets = [
    { key: "06-12", labelZh: "上午 06–12", labelEn: "06-12 AM", w: 0, l: 0, n: 0, ratSum: 0, ratN: 0 },
    { key: "12-18", labelZh: "下午 12–18", labelEn: "12-18 PM", w: 0, l: 0, n: 0, ratSum: 0, ratN: 0 },
    { key: "18-24", labelZh: "晚間 18–24", labelEn: "18-24 EVE", w: 0, l: 0, n: 0, ratSum: 0, ratN: 0 },
    { key: "00-06", labelZh: "深夜 00–06", labelEn: "00-06 NIGHT", w: 0, l: 0, n: 0, ratSum: 0, ratN: 0 }
  ];
  list.forEach(r => {
    const dt = r && r.date instanceof Date ? r.date : (r && r.date ? new Date(r.date) : null);
    if (!dt || isNaN(dt.getTime())) return;
    const h = dt.getHours();
    const bi = (h >= 6 && h < 12) ? 0 : (h >= 12 && h < 18 ? 1 : (h >= 18 ? 2 : 3));
    const b = buckets[bi];
    b.n++;
    if (r.res === "W") b.w++;
    else if (r.res === "L") b.l++;
    if (typeof r.rating === "number" && Number.isFinite(r.rating)) { b.ratSum += r.rating; b.ratN++; }
  });
  const out = buckets.map(b => ({
    ...b,
    wr: (b.w + b.l) > 0 ? Math.round((b.w / (b.w + b.l)) * 100) : null,
    avgRat: b.ratN > 0 ? Number((b.ratSum / b.ratN).toFixed(2)) : null
  }));
  const ranked = out.filter(b => (b.w + b.l) >= 2 && b.wr !== null).sort((a, b) => (b.wr - a.wr) || ((b.avgRat || 0) - (a.avgRat || 0)));
  return { buckets: out, bestKey: ranked.length ? ranked[0].key : "" };
}

// F4: Loss Streak & Fatigue Alert
export function computeFatigueAlert(records) {
  const list = Array.isArray(records) ? records : [];
  if (list.length < 3) return null;
  let lossStreak = 0;
  for (let i = 0; i < list.length; i++) {
    if (list[i].res === "L") lossStreak++;
    else break;
  }
  const declining3 = list.length >= 3
    && typeof list[0].rating === "number" && typeof list[1].rating === "number" && typeof list[2].rating === "number"
    && list[0].rating < list[1].rating && list[1].rating < list[2].rating
    && (list[2].rating - list[0].rating) >= 1.5;
  if (lossStreak >= 3) {
    return {
      level: lossStreak >= 4 ? "high" : "med",
      type: "loss_streak",
      count: lossStreak,
      zh: `目前已連敗 ${lossStreak} 場，建議先休息 15 分鐘或打 10 分鐘死鬥調整狀態。`,
      en: `${lossStreak}-match losing streak detected. Consider a 15-minute break before queuing again.`
    };
  }
  if (declining3) {
    return {
      level: "med",
      type: "declining_rating",
      count: 3,
      zh: "近 3 場 Rating 連續下滑 ≥ 1.5，可能有疲勞傾向。",
      en: "Rating has dropped across your last 3 matches (>= 1.5 swing). Watch for fatigue."
    };
  }
  return null;
}

// F5: Local GSI Economy Review — parses production prevRound.result ("WIN"/"LOSS"/"N/A")
function _loadEconStore(storage) {
  try {
    const s = storage || (typeof localStorage !== "undefined" ? localStorage : null);
    if (!s) return [];
    const raw = s.getItem(GSI_ECON_KEY);
    const arr = raw ? JSON.parse(raw) : [];
    return Array.isArray(arr) ? arr : [];
  } catch (e) { return []; }
}

function _saveEconStore(arr, storage) {
  try {
    const s = storage || (typeof localStorage !== "undefined" ? localStorage : null);
    if (!s) return;
    s.setItem(GSI_ECON_KEY, JSON.stringify(arr.slice(-MAX_ECON_ROUNDS)));
  } catch (e) {}
}

export function classifyBuyTier(equipValue) {
  const eq = Number(equipValue) || 0;
  if (eq >= 3900) return "full";
  if (eq >= 2000) return "half";
  return "eco";
}

export function recordGsiEconRound(msg, storage) {
  if (!msg || !msg.active || msg.roundPhase !== "over" || !msg.playerTeam) return false;
  const pr = msg.prevRound;
  const rnd = Number((pr && pr.round) || msg.round) || 0;
  if (rnd <= 0) return false;
  let won = null;
  if (pr && typeof pr.result === "string") {
    const rs = pr.result.trim().toUpperCase();
    if (rs === "WIN") won = true;
    else if (rs === "LOSS") won = false;
  } else if (pr && typeof pr.won === "boolean") {
    won = pr.won;
  }
  if (won === null) return false;
  const ctS = (pr && pr.ctScore !== undefined) ? pr.ctScore : (msg.ctScore || 0);
  const tS = (pr && pr.tScore !== undefined) ? pr.tScore : (msg.tScore || 0);
  const key = `${msg.map || "cs2"}#${rnd}#${ctS}-${tS}`;
  const arr = _loadEconStore(storage);
  if (arr.some(x => x && x.k === key)) return false;
  arr.push({
    k: key,
    tier: classifyBuyTier(msg.equipValue),
    eq: Math.round(Number(msg.equipValue) || 0),
    won: Boolean(won),
    ts: Date.now()
  });
  _saveEconStore(arr, storage);
  return true;
}

export function computeGsiEconReview(storage) {
  const arr = _loadEconStore(storage);
  const tiers = {
    full: { w: 0, l: 0, n: 0 },
    half: { w: 0, l: 0, n: 0 },
    eco: { w: 0, l: 0, n: 0 }
  };
  arr.forEach(r => {
    const t = tiers[r && r.tier] ? r.tier : "eco";
    tiers[t].n++;
    if (r.won) tiers[t].w++; else tiers[t].l++;
  });
  const fmt = t => ({ ...t, wr: t.n > 0 ? Math.round((t.w / t.n) * 100) : null });
  return { total: arr.length, full: fmt(tiers.full), half: fmt(tiers.half), eco: fmt(tiers.eco) };
}

export function renderCompetitiveInsightsHtml(records, matches, mySid, profiles, lang) {
  const en = lang === "en";
  const heat = computeFormHeat(records);
  const duos = computeDuoSynergy(matches, mySid, profiles);
  const hours = computeBestQueueHours(records);
  const fatigue = computeFatigueAlert(records);
  const econ = computeGsiEconReview();

  const heatBadge = heat.status === "hot"
    ? (en ? "HOT FORM" : "手感升溫")
    : (heat.status === "cold" ? (en ? "COOLING" : "手感偏冷") : (heat.status === "steady" ? (en ? "STEADY" : "穩定持平") : (en ? "NEED 6M+" : "需滿 6 場")));
  const partialTag = heat.partial ? (en ? ` (${heat.sample}M)` : `（${heat.sample} 場）`) : "";
  const heatCol = heat.status === "hot" ? "var(--up-bright)" : (heat.status === "cold" ? "var(--down)" : "var(--text-bright)");
  const fmtD = (v, unit) => v === null ? "--" : `${v >= 0 ? "+" : ""}${v}${unit || ""}`;

  const duoHtml = duos.length
    ? duos.map(d => `<div class="ci-duo-row"><span style="overflow:hidden;text-overflow:ellipsis;white-space:nowrap;">${_esc(d.name)}</span><span class="num" style="color:${d.wr !== null && d.wr >= 55 ? 'var(--up-bright)' : 'var(--text-sub)'};">${d.wr !== null ? (d.wr + "%") : "--"} (${d.w}W-${d.l}L)</span></div>`).join("")
    : `<div class="ci-meta">${en ? "No recurring teammates (2+ matches) yet." : "目前尚無共同出戰 2 場以上的隊友紀錄。"}</div>`;

  const slotHtml = `<div class="ci-slot-grid">${hours.buckets.map(b => {
    const isBest = hours.bestKey && b.key === hours.bestKey;
    return `<div class="ci-slot${isBest ? ' best' : ''}"><span>${_esc(en ? b.labelEn : b.labelZh)}</span><span class="num">${b.wr !== null ? (b.wr + "%") : "--"}</span></div>`;
  }).join("")}</div>`;

  const econHtml = econ.total > 0
    ? `<div class="ci-meta num">${en ? "Full" : "全起"}: ${econ.full.wr !== null ? econ.full.wr + "%" : "--"} (${econ.full.n}) · ${en ? "Half" : "半起"}: ${econ.half.wr !== null ? econ.half.wr + "%" : "--"} (${econ.half.n}) · Eco: ${econ.eco.wr !== null ? econ.eco.wr + "%" : "--"} (${econ.eco.n})</div>`
    : `<div class="ci-meta">${en ? "Records automatically once live CS2 GSI rounds complete (0 extra API calls)." : "啟用 CS2 GSI 完成回合後自動記錄，零額外 API 請求。"}</div>`;

  return `<div class="ci-panel">
    <div class="ci-hdr">
      <span class="ci-title">${en ? "Competitive Insights (Zero Extra API)" : "進階競技洞察（零額外 API 請求）"}</span>
      <span class="ci-sub">${en ? "Local Cache + Live GSI" : "純本機快取 + GSI"}</span>
    </div>
    ${fatigue ? `<div class="ci-fatigue">${_esc(en ? fatigue.en : fatigue.zh)}</div>` : ""}
    <div class="ci-grid">
      <div class="ci-cell">
        <div class="ci-lbl">${en ? "F1 · FORM HEAT (5M VS PRIOR 5M)" : "F1 · 狀態熱度（近 5 場 vs 前 5 場）"}</div>
        <div class="ci-val" style="color:${heatCol};">${heatBadge}${_esc(partialTag)}</div>
        <div class="ci-meta num">Rating ${fmtD(heat.ratDelta)} · ADR ${fmtD(heat.adrDelta)} · Aim ${fmtD(heat.aimDelta)}</div>
      </div>
      <div class="ci-cell">
        <div class="ci-lbl">${en ? "F2 · DUO SYNERGY" : "F2 · 雙排默契排行榜"}</div>
        ${duoHtml}
      </div>
      <div class="ci-cell">
        <div class="ci-lbl">${en ? "F3 · BEST QUEUE HOURS" : "F3 · 最佳排位時段"}</div>
        ${slotHtml}
      </div>
      <div class="ci-cell">
        <div class="ci-lbl">${en ? "F5 · GSI ECON REVIEW" : "F5 · GSI 經濟復盤"}</div>
        <div class="ci-val num">${econ.total} <span style="font-size:11px;font-weight:600;color:var(--muted);">${en ? "rounds" : "回合"}</span></div>
        ${econHtml}
      </div>
    </div>
  </div>`;
}
