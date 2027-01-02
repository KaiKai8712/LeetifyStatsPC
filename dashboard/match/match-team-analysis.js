// Module: match/match-team-analysis.js (DAG rank 7)
import { postToHost, runtime, state } from "../core/dashboard-state.js";
import { escapeHtml, getNum, getStr, parseMatchDate, renderMapIcon, roundRectPath } from "../core/dashboard-utils.js";
import { computeMatchOpScores, parsePlayerStats } from "../match/match-player-stats.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const openProfileInWeb = (...args) => callHook("openProfileInWeb", ...args);
const selectMatchQuick = (...args) => callHook("selectMatchQuick", ...args);

export function computeMapVetoAdvice(mapRows) {
  const res = { best: null, comfort: null, ban: null, roleByMap: {} };
  if (!Array.isArray(mapRows) || !mapRows.length) return res;
  const pool = mapRows.filter(m => (m.mn || m.cnt || 0) >= 2);
  const src = pool.length >= 2 ? pool : mapRows.slice();
  const scored = src.map(m => {
    const cnt = m.mn || m.cnt || 1;
    const wr = m.mwr !== undefined && m.mwr !== null ? m.mwr : ((m.w + m.l) > 0 ? Math.round(m.w / (m.w + m.l) * 100) : 50);
    const rat = m.mr !== undefined && m.mr !== null ? m.mr : (m.rCnt > 0 ? (m.rSum / m.rCnt) : 0);
    const conf = Math.min(1.25, 0.72 + cnt * 0.11);
    const score = ((wr - 50) * 1.15 + rat * 5.2) * conf;
    return { mp: m.mp, cnt, wr, rat, score };
  }).sort((a, b) => b.score - a.score);

  if (scored.length >= 1) { res.best = scored[0]; res.roleByMap[scored[0].mp] = "pick"; }
  if (scored.length >= 3) { res.comfort = scored[1]; res.roleByMap[scored[1].mp] = "comfort"; }
  if (scored.length >= 2) {
    const worst = scored[scored.length - 1];
    if (worst.mp !== scored[0].mp && (worst.wr < 55 || worst.rat < 0)) {
      res.ban = worst;
      res.roleByMap[worst.mp] = "ban";
    }
  }
  return res;
}


export function renderMapVetoHtml(mapRows) {
  const veto = computeMapVetoAdvice(mapRows);
  if (!veto.best && !veto.ban) return "";
  const en = state.lang === "en";
  const mk = (cls, tag, col, item) => {
    if (!item) return `<div class="veto-card" style="opacity:0.55;"><div style="font-size:10.5px;color:var(--muted);">${en ? 'Play more maps to unlock full Veto' : '累積更多地圖場次解鎖完整 Ban/Pick'}</div></div>`;
    return `<div class="veto-card ${cls}">
      ${renderMapIcon(item.mp, 28)}
      <div style="min-width:0;">
        <div class="veto-tag" style="color:${col};">${tag}</div>
        <div class="veto-map">${escapeHtml(item.mp)}</div>
        <div class="veto-meta">${item.cnt}M · ${item.wr}% WR · ${item.rat>=0?'+':''}${item.rat.toFixed(2)}</div>
      </div>
    </div>`;
  };
  return `<div class="veto-grid">
    ${mk("pick", en ? "⭐ Best Pick" : "⭐ 首選強圖", "var(--up-bright)", veto.best)}
    ${mk("comfort", en ? "🛡️ Comfort Pick" : "🛡️ 穩定副選", "var(--accent1)", veto.comfort)}
    ${mk("ban", en ? "🚫 Permaban" : "🚫 建議永 Ban", "var(--down)", veto.ban)}
  </div>`;
}


function buildMatchShareCanvas(styleKey) {
  const match = state.matches[state.currentMatchIndex];
  if (!match) return null;
  const rawStats = match.stats || match.player_stats || match.playerStats || [];
  if (!rawStats.length) return null;
  const parsed = rawStats.map(s => parsePlayerStats(s, true));
  const focusSid = state.viewingFriendSteam64 || state.steam64;
  const me = parsed.find(x => focusSid && x.sid === focusSid) || parsed[0];
  const myTeam = me.team;
  let mySc = 0, enSc = 0;
  (match.team_scores || match.teamScores || []).forEach(t => {
    const tn = getNum(t, ["team_number","teamNumber"], -1), sc = getNum(t, ["score"], 0);
    if (tn === myTeam) mySc = sc; else if (tn >= 0) enSc = sc;
  });
  const opMap = computeMatchOpScores(parsed, myTeam, mySc, enSc);
  const myOp = opMap[me.sid || ("name:" + me.name)] || { score: 6.0, rank: 1, badge: "" };
  const mapName = getStr(match, ["map_name","mapName","map"], "CS2").replace(/^de_|^cs_/i, "").toUpperCase();
  const res = mySc > enSc ? "VICTORY" : (mySc < enSc ? "DEFEAT" : "DRAW");
  const resCol = mySc > enSc ? "#26a69a" : (mySc < enSc ? "#f23645" : "#f59e0b");
  const acc = state.accent1 || "#2962ff";
  const dt = parseMatchDate(match);
  const dtStr = dt ? dt.toISOString().slice(0, 16).replace("T", " ") : "CS2 ANALYTICS";

  const st = (styleKey === "minimal" || styleKey === "light" || styleKey === "cyber") ? styleKey : "esports";
  const isLight = st === "light";
  const isCyber = st === "cyber";

  const c = document.createElement("canvas");
  c.width = 1200; c.height = 630;
  const ctx = c.getContext("2d");

  const splitGraphemes = (str) => {
    if (typeof Intl !== "undefined" && typeof Intl.Segmenter === "function") {
      return Array.from(new Intl.Segmenter(undefined, { granularity: "grapheme" }).segment(str), s => s.segment);
    }
    return Array.from(str);
  };
  const fitText = (text, maxW) => {
    const s = String(text || "Player");
    if (ctx.measureText(s).width <= maxW) return s;
    const parts = splitGraphemes(s);
    while (parts.length > 1 && ctx.measureText(parts.join("") + "…").width > maxW) parts.pop();
    return parts.join("") + "…";
  };

  // Full-bleed borderless background (ZERO outer border or 18px inset margin!)
  if (isLight) {
    ctx.fillStyle = "#f8fafc";
    ctx.fillRect(0, 0, 1200, 630);
    ctx.fillStyle = resCol;
    ctx.fillRect(0, 0, 1200, 6);
  } else if (isCyber) {
    ctx.fillStyle = "#05070c";
    ctx.fillRect(0, 0, 1200, 630);
    const g2 = ctx.createLinearGradient(0, 0, 1200, 0);
    g2.addColorStop(0, resCol); g2.addColorStop(0.5, acc); g2.addColorStop(1, "rgba(0,0,0,0)");
    ctx.fillStyle = g2; ctx.fillRect(0, 0, 1200, 5);
  } else {
    const bg = ctx.createLinearGradient(0, 0, 1200, 630);
    bg.addColorStop(0, "#090e1a"); bg.addColorStop(0.5, "#111827"); bg.addColorStop(1, "#0b1220");
    ctx.fillStyle = bg; ctx.fillRect(0, 0, 1200, 630);
    const glow = ctx.createRadialGradient(180, 40, 10, 180, 40, 520);
    glow.addColorStop(0, mySc > enSc ? "rgba(38,166,154,0.18)" : (mySc < enSc ? "rgba(242,54,69,0.18)" : "rgba(245,158,11,0.16)"));
    glow.addColorStop(1, "rgba(0,0,0,0)");
    ctx.fillStyle = glow; ctx.fillRect(0, 0, 1200, 630);
    ctx.fillStyle = resCol; ctx.fillRect(0, 0, 1200, 5);
  }

  const fgBright = isLight ? "#0f172a" : "#f8fafc";
  const fgText = isLight ? "#1e293b" : "#e2e8f0";
  const fgSub = isLight ? "#475569" : "#94a3b8";
  const fgMuted = isLight ? "#64748b" : "#64748b";
  const panelFill = isLight ? "#ffffff" : (isCyber ? "rgba(255,255,255,0.025)" : "rgba(255,255,255,0.045)");
  const lineCol = isLight ? "#e2e8f0" : "rgba(255,255,255,0.09)";
  const meRowFill = isLight ? "rgba(41,98,255,0.08)" : "rgba(41,98,255,0.18)";
  const opCol = isLight ? "#0284c7" : "#38bdf8";

  // Header
  roundRectPath(ctx, 40, 34, 146, 42, 6); ctx.fillStyle = resCol; ctx.fill();
  ctx.fillStyle = "#ffffff"; ctx.font = "900 20px Montserrat, Segoe UI, sans-serif"; ctx.textAlign = "center";
  ctx.fillText(res, 113, 62);

  ctx.textAlign = "left";
  ctx.fillStyle = fgBright; ctx.font = "900 46px Montserrat, Consolas, sans-serif";
  ctx.fillText(`${mySc} : ${enSc}`, 206, 72);
  ctx.fillStyle = fgSub; ctx.font = "800 22px Montserrat, Segoe UI, sans-serif";
  ctx.fillText(fitText(mapName, 440), 372, 66);

  ctx.textAlign = "right";
  ctx.fillStyle = acc; ctx.font = "900 18px Montserrat, Segoe UI, sans-serif";
  ctx.fillText("LEETIFY STATS PC", 1160, 56);
  ctx.fillStyle = fgMuted; ctx.font = "700 14px Consolas, monospace";
  ctx.fillText(dtStr, 1160, 80);

  if (st === "minimal") {
    // Style 2: Minimal Spotlight Poster (full-bleed typography, zero boxed clutter)
    ctx.textAlign = "left";
    ctx.fillStyle = lineCol; ctx.fillRect(40, 108, 1120, 1);

    ctx.fillStyle = fgBright; ctx.font = "900 56px Montserrat, 'Microsoft JhengHei', sans-serif";
    ctx.fillText(fitText(me.name || "Player", 760), 40, 200);
    ctx.fillStyle = myOp.badge === "MVP" ? "#f59e0b" : opCol;
    ctx.font = "800 24px Consolas, monospace";
    ctx.fillText((myOp.badge ? `[${myOp.badge}] ` : "") + `OP ${myOp.score.toFixed(1)} · #${myOp.rank}/10`, 40, 246);

    const bigKpis = [
      ["RATING", (me.rating >= 0 ? "+" : "") + me.rating.toFixed(2), me.rating >= 0 ? "#26a69a" : "#f23645"],
      ["K / D / A", `${me.kills} / ${me.deaths} / ${me.assists}`, fgBright],
      ["ADR", String(me.adr), fgBright],
      ["HEADSHOT", `${me.hsPct}%`, fgBright],
      ["AIM RATING", String(me.matchAim), opCol],
      ["UTIL RATING", String(me.matchUtil), opCol]
    ];
    bigKpis.forEach((k, i) => {
      const colIdx = i % 3;
      const rowIdx = Math.floor(i / 3);
      const bx = 40 + colIdx * 380;
      const by = 326 + rowIdx * 116;
      ctx.fillStyle = fgMuted; ctx.font = "700 14px Montserrat, sans-serif";
      ctx.fillText(k[0], bx, by);
      ctx.fillStyle = k[2]; ctx.font = "900 44px Consolas, monospace";
      ctx.fillText(fitText(k[1], 350), bx, by + 48);
    });

    const allyAvg = Math.round(parsed.filter(x => x.team === myTeam).reduce((s, x) => s + x.adr, 0) / Math.max(1, parsed.filter(x => x.team === myTeam).length));
    const enAvg = Math.round(parsed.filter(x => x.team !== myTeam).reduce((s, x) => s + x.adr, 0) / Math.max(1, parsed.filter(x => x.team !== myTeam).length));
    const ratio = (allyAvg + enAvg) > 0 ? (allyAvg / (allyAvg + enAvg)) : 0.5;
    ctx.fillStyle = fgMuted; ctx.font = "700 13px Consolas, monospace";
    ctx.fillText(`ALLY ADR ${allyAvg}`, 40, 566);
    ctx.textAlign = "right";
    ctx.fillText(`ENEMY ADR ${enAvg}`, 1160, 566);
    ctx.textAlign = "left";
    ctx.fillStyle = acc; ctx.fillRect(40, 578, Math.round(1120 * ratio), 10);
    ctx.fillStyle = "#f23645"; ctx.fillRect(40 + Math.round(1120 * ratio), 578, 1120 - Math.round(1120 * ratio), 10);
    return { canvas: c, fileName: `Leetify_${mapName}_${mySc}-${enSc}_${st}.png` };
  }

  // Hero strip (Esports Dark / Clean Light / Obsidian)
  if (!isCyber) {
    roundRectPath(ctx, 40, 102, 1120, 118, isLight ? 4 : 8);
    ctx.fillStyle = panelFill; ctx.fill();
    if (isLight) { ctx.strokeStyle = lineCol; ctx.lineWidth = 1; ctx.stroke(); }
  } else {
    ctx.fillStyle = lineCol; ctx.fillRect(40, 102, 1120, 1);
    ctx.fillRect(40, 220, 1120, 1);
  }

  ctx.textAlign = "left";
  ctx.fillStyle = fgBright; ctx.font = "800 30px Montserrat, 'Microsoft JhengHei', sans-serif";
  ctx.fillText(fitText(me.name || "Player", 360), 64, 152);
  const badgeStr = (myOp.badge ? `[${myOp.badge}] ` : "") + `OP ${myOp.score.toFixed(1)} (#${myOp.rank}/10)`;
  ctx.fillStyle = myOp.badge === "MVP" ? "#f59e0b" : (myOp.badge === "ACE" ? "#a855f7" : opCol);
  ctx.font = "800 17px Consolas, monospace";
  ctx.fillText(badgeStr, 64, 188);

  const kpis = [
    ["RATING", (me.rating >= 0 ? "+" : "") + me.rating.toFixed(2), me.rating >= 0 ? "#26a69a" : "#f23645"],
    ["K / D / A", `${me.kills}/${me.deaths}/${me.assists}`, fgBright],
    ["ADR · HS%", `${me.adr} · ${me.hsPct}%`, fgBright],
    ["AIM / UTIL", `${me.matchAim} / ${me.matchUtil}`, opCol]
  ];
  kpis.forEach((k, idx) => {
    const kx = 468 + idx * 172;
    ctx.fillStyle = fgMuted; ctx.font = "700 12px Montserrat, sans-serif";
    ctx.fillText(k[0], kx, 144);
    ctx.fillStyle = k[2]; ctx.font = "900 28px Consolas, monospace";
    ctx.fillText(fitText(k[1], 160), kx, 186);
  });

  const allies = parsed.filter(x => x.team === myTeam).sort((a, b) => b.rating - a.rating).slice(0, 5);
  const enemies = parsed.filter(x => x.team !== myTeam).sort((a, b) => b.rating - a.rating).slice(0, 5);
  const drawTeamCol = (arr, x0, title, col) => {
    ctx.textAlign = "left";
    ctx.fillStyle = col; ctx.font = "800 14px Montserrat, sans-serif";
    ctx.fillText(title, x0, 260);
    ctx.fillStyle = fgMuted; ctx.font = "700 11px Consolas, sans-serif";
    ctx.fillText("PLAYER", x0 + 14, 282);
    ctx.textAlign = "right";
    ctx.fillText("K/D/A", x0 + 314, 282);
    ctx.fillText("ADR", x0 + 374, 282);
    ctx.fillText("OP", x0 + 444, 282);
    ctx.fillText("RATING", x0 + 528, 282);
    ctx.textAlign = "left";
    ctx.fillStyle = lineCol; ctx.fillRect(x0, 290, 540, 1);

    arr.forEach((p, i) => {
      const y = 296 + i * 56;
      const isMe = p.sid === me.sid;
      if (isCyber || isLight) {
        if (isMe) { ctx.fillStyle = meRowFill; ctx.fillRect(x0, y, 540, 50); ctx.fillStyle = acc; ctx.fillRect(x0, y, 3, 50); }
        ctx.fillStyle = lineCol; ctx.fillRect(x0, y + 50, 540, 1);
      } else {
        roundRectPath(ctx, x0, y + 3, 540, 46, 6);
        ctx.fillStyle = isMe ? meRowFill : "rgba(255,255,255,0.032)";
        ctx.fill();
        if (isMe) { ctx.fillStyle = acc; ctx.fillRect(x0, y + 3, 3, 46); }
      }
      const op = opMap[p.sid || ("name:" + p.name)] || { score: 5.0, badge: "" };
      ctx.fillStyle = fgText; ctx.font = "700 15px 'Microsoft JhengHei', Segoe UI, sans-serif";
      const nameMaxW = op.badge ? 132 : 178;
      ctx.fillText(fitText(p.name || "Player", nameMaxW), x0 + 14, y + 31);
      if (op.badge) {
        const bx = x0 + 156;
        roundRectPath(ctx, bx, y + 15, 40, 20, 4);
        ctx.fillStyle = op.badge === "MVP" ? "rgba(245,158,11,0.18)" : "rgba(168,85,247,0.18)";
        ctx.fill();
        ctx.fillStyle = op.badge === "MVP" ? "#f59e0b" : "#a855f7";
        ctx.font = "800 11px Consolas, monospace"; ctx.textAlign = "center";
        ctx.fillText(op.badge, bx + 20, y + 29); ctx.textAlign = "left";
      }
      ctx.textAlign = "right";
      ctx.fillStyle = fgText; ctx.font = "700 14px Consolas, monospace";
      ctx.fillText(`${p.kills}/${p.deaths}/${p.assists}`, x0 + 314, y + 31);
      ctx.fillStyle = fgSub; ctx.font = "700 14px Consolas, monospace";
      ctx.fillText(String(p.adr), x0 + 374, y + 31);
      ctx.fillStyle = opCol; ctx.font = "800 14px Consolas, monospace";
      ctx.fillText(`OP ${op.score.toFixed(1)}`, x0 + 444, y + 31);
      ctx.fillStyle = p.rating >= 0 ? "#26a69a" : "#f23645";
      ctx.font = "900 15px Consolas, monospace";
      ctx.fillText((p.rating >= 0 ? "+" : "") + p.rating.toFixed(2), x0 + 528, y + 31);
      ctx.textAlign = "left";
    });
  };
  drawTeamCol(allies, 40, "ALLY TEAM", acc);
  drawTeamCol(enemies, 620, "ENEMY TEAM", "#f23645");
  return { canvas: c, fileName: `Leetify_${mapName}_${mySc}-${enSc}_${st}.png` };
}

function renderSharePreview() {
  const st = state.shareCardStyle || "esports";
  document.querySelectorAll("#shareStyleRow [data-sh-st]").forEach(b => {
    b.classList.toggle("active", b.getAttribute("data-sh-st") === st);
  });
  const built = buildMatchShareCanvas(st);
  if (!built) return null;
  const img = document.getElementById("sharePreviewImg");
  const dataUrl = built.canvas.toDataURL("image/png");
  if (img) img.src = dataUrl;
  return { dataUrl, fileName: built.fileName };
}

export function shareCurrentMatchPng(btnEl) {
  const match = state.matches[state.currentMatchIndex];
  if (!match) return;
  runtime.lastShareBtn = btnEl || null;
  const modal = document.getElementById("shareCardModal");
  if (!modal) {
    const built = buildMatchShareCanvas(state.shareCardStyle || "esports");
    if (built) postToHost({ action: "copySharePng", dataUrl: built.canvas.toDataURL("image/png") });
    return;
  }
  modal.classList.remove("hidden");
  renderSharePreview();
}

export function selectShareCardStyle(styleKey) {
  state.shareCardStyle = styleKey || "esports";
  renderSharePreview();
}

export function closeShareCardModal() {
  const modal = document.getElementById("shareCardModal");
  if (modal) modal.classList.add("hidden");
}

export function copyShareCardFromModal() {
  const out = renderSharePreview();
  if (!out) return;
  postToHost({ action: "copySharePng", dataUrl: out.dataUrl });
}

export function exportShareCardFromModal() {
  const out = renderSharePreview();
  if (!out) return;
  if (window.chrome && window.chrome.webview) {
    postToHost({ action: "saveSharePng", dataUrl: out.dataUrl, fileName: out.fileName });
  } else {
    const a = document.createElement("a");
    a.href = out.dataUrl;
    a.download = out.fileName;
    a.click();
  }
}


export function renderWideRail(allies, enemies, parsed, me) {
  const cmpBox = document.getElementById("wideTeamCompare");
  const myBox = document.getElementById("wideMyTelemetry");
  const ldrBox = document.getElementById("wideMatchLeaders");
  const recBox = document.getElementById("wideRecentMatches");
  if (!cmpBox || !myBox || !ldrBox || !recBox) return;

  const avg = (arr, fn) => {
    const vals = arr.map(fn).filter(v => v !== null && v !== undefined && !isNaN(v) && v > 0);
    return vals.length ? (vals.reduce((s, v) => s + v, 0) / vals.length) : 0;
  };
  const sum = (arr, fn) => arr.reduce((s, x) => s + (fn(x) || 0), 0);
  const tradePct = arr => { const opp = sum(arr, x => x.tradeOpp), suc = sum(arr, x => x.tradeSucc); return opp > 0 ? Math.round(suc / opp * 100) : 0; };
  const cmpRows = [
    { lbl: "平均 ADR", a: Math.round(avg(allies, x => x.adr)), e: Math.round(avg(enemies, x => x.adr)), unit: "", lowerBetter: false },
    { lbl: "當場 Aim", a: Math.round(avg(allies, x => x.matchAim)), e: Math.round(avg(enemies, x => x.matchAim)), unit: "", lowerBetter: false },
    { lbl: "當場 Util", a: Math.round(avg(allies, x => x.matchUtil)), e: Math.round(avg(enemies, x => x.matchUtil)), unit: "", lowerBetter: false },
    { lbl: "爆頭率 HS", a: Math.round(avg(allies, x => x.hsPct)), e: Math.round(avg(enemies, x => x.hsPct)), unit: "%", lowerBetter: false },
    { lbl: "急停命中", a: Math.round(avg(allies, x => x.csGood)), e: Math.round(avg(enemies, x => x.csGood)), unit: "%", lowerBetter: false },
    { lbl: "預瞄角度", a: Number(avg(allies, x => x.preaim).toFixed(1)), e: Number(avg(enemies, x => x.preaim).toFixed(1)), unit: "°", lowerBetter: true },
    { lbl: "反應 TTD", a: Math.round(avg(allies, x => x.reactMs)), e: Math.round(avg(enemies, x => x.reactMs)), unit: "ms", lowerBetter: true },
    { lbl: "補槍成功率", a: tradePct(allies), e: tradePct(enemies), unit: "%", lowerBetter: false },
    { lbl: "閃白敵人", a: sum(allies, x => x.fHitFoe), e: sum(enemies, x => x.fHitFoe), unit: "", lowerBetter: false }
  ];
  cmpBox.innerHTML = cmpRows.map(r => {
    const tot = (r.a + r.e) || 1;
    const aPct = Math.max(12, Math.min(88, Math.round((r.a / tot) * 100)));
    const aWin = r.lowerBetter ? (r.a > 0 && (r.e === 0 || r.a < r.e)) : (r.a > r.e);
    const eWin = r.lowerBetter ? (r.e > 0 && (r.a === 0 || r.e < r.a)) : (r.e > r.a);
    return `<div class="wc-row">
      <span class="wc-num" style="color:${aWin?'var(--accent1)':'var(--text-sub)'}">${r.a || '--'}${r.a?r.unit:''}</span>
      <div class="wc-mid"><div class="wc-lbl">${r.lbl}</div><div class="wc-bar"><div class="wc-a" style="width:${aPct}%"></div><div class="wc-e" style="width:${100-aPct}%"></div></div></div>
      <span class="wc-num" style="text-align:right;color:${eWin?'var(--down)':'var(--text-sub)'}">${r.e || '--'}${r.e?r.unit:''}</span>
    </div>`;
  }).join("");

  const myKpis = [
    { l: "Preaim", v: me.preaim > 0 ? me.preaim.toFixed(1) + "°" : "--" },
    { l: "TTD", v: me.reactMs > 0 ? me.reactMs + "ms" : "--" },
    { l: "鎖敵命中", v: me.accSpot > 0 ? me.accSpot + "%" : "--" },
    { l: "掃射控槍", v: me.sprayAcc > 0 ? me.sprayAcc + "%" : "--" },
    { l: "急停命中", v: me.csGood > 0 ? me.csGood + "%" : "--" },
    { l: "生存率", v: me.survPct > 0 ? me.survPct + "%" : "--" },
    { l: "閃白/投擲", v: me.fHitFoe + "/" + me.fThrown },
    { l: "HE 均傷", v: me.heDmg > 0 ? me.heDmg.toFixed(1) : "0" },
    { l: "陣亡殘留", v: me.uDeath > 0 ? "$" + Math.round(me.uDeath) : "$0" }
  ];
  myBox.innerHTML = myKpis.map(k => `<div class="wt-kpi"><div class="wt-v">${k.v}</div><div class="wt-l">${k.l}</div></div>`).join("");

  const topBy = (fn, asc) => {
    const valid = parsed.filter(x => fn(x) > 0);
    if (!valid.length) return null;
    valid.sort((a, b) => asc ? (fn(a) - fn(b)) : (fn(b) - fn(a)));
    return valid[0];
  };
  const mkScore = x => x.multi5k * 5 + x.multi4k * 4 + x.multi3k * 3 + x.multi2k * 2;
  const leaders = [
    { tag: "最高擊殺", p: topBy(x => x.kills, false), val: p => p.kills + " K" },
    { tag: "最高 ADR", p: topBy(x => x.adr, false), val: p => p.adr + " ADR" },
    { tag: "最佳 Aim", p: topBy(x => x.matchAim, false), val: p => "Aim " + p.matchAim },
    { tag: "最佳 Util", p: topBy(x => x.matchUtil, false), val: p => "Util " + p.matchUtil },
    { tag: "最快反應", p: topBy(x => x.reactMs, true), val: p => p.reactMs + "ms" },
    { tag: "多殺核心", p: topBy(mkScore, false), val: p => {
      const arr = []; if (p.multi5k) arr.push("5K×"+p.multi5k); if (p.multi4k) arr.push("4K×"+p.multi4k); if (p.multi3k) arr.push("3K×"+p.multi3k); if (p.multi2k) arr.push("2K×"+p.multi2k);
      return arr.slice(0,2).join(" ") || "--";
    }}
  ].filter(x => x.p);
  ldrBox.innerHTML = leaders.map(item => `<div class="wl-row">
    <span class="wl-tag">${item.tag}</span>
    <span class="wl-name" onclick="openProfileInWeb('${item.p.sid}')">${escapeHtml(item.p.name)}</span>
    <span class="wl-val">${item.val(item.p)}</span>
  </div>`).join("");

  recBox.innerHTML = state.matches.slice(0, 8).map((m, i) => {
    const mp = getStr(m, ["map_name","mapName","map"], "MAP").replace(/^de_/i, "").toUpperCase();
    const active = i === state.currentMatchIndex;
    let scTxt = "";
    const ts = m.team_scores || m.teamScores || [];
    if (Array.isArray(ts) && ts.length >= 2) scTxt = getNum(ts[0],["score"],0) + ":" + getNum(ts[1],["score"],0);
    return `<button class="wr-item ${active?'active':''}" onclick="selectMatchQuick(${i})">
      <span class="wr-idx">#${i+1}</span>
      <span class="wr-map" style="display:inline-flex;align-items:center;gap:5px;">${renderMapIcon(mp, 16)}<span>${escapeHtml(mp)}</span></span>
      <span class="wr-sc">${scTxt || '--'}</span>
    </button>`;
  }).join("");
}
