// Module: core/dashboard-utils.js (DAG rank 2)
import { I18N, postToHost, RANK_BENCHMARKS, runtime, state, ZH_TO_EN_SORTED } from "../core/dashboard-state.js";
import { callHook } from "../core/dashboard-events.js";
import {
  compToPrem as _compToPrem,
  eloToFaceitLevel as _eloToFaceitLevel,
  extractProfileRatingsPure as _extractProfileRatings,
  fcToComp as _fcToComp,
  getPeakRanksPure as _getPeakRanks,
  premToComp as _premToComp,
  premToFaceit as _premToFaceit
} from "../core/rank-engine.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const extractMyRecords = (...args) => callHook("extractMyRecords", ...args);

export function hexToRgb(hex) {
  const clean = String(hex || "").replace("#", "");
  const n = parseInt(clean, 16);
  if (clean.length !== 6 || isNaN(n)) return [41, 98, 255];
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
}

export function hexToRgbStr(hex) { const c = hexToRgb(hex); return c[0] + ", " + c[1] + ", " + c[2]; }

export function shiftHex(hex, delta) {
  const [r, g, b] = hexToRgb(hex).map(v => Math.max(0, Math.min(255, Math.round(v + delta))));
  return "#" + [r, g, b].map(v => v.toString(16).padStart(2, "0")).join("");
}

export function colorDist(h1, h2) {
  const a = hexToRgb(h1), b = hexToRgb(h2);
  const rm = (a[0] + b[0]) / 2;
  const dr = a[0] - b[0], dg = a[1] - b[1], db = a[2] - b[2];
  return Math.sqrt((2 + rm / 256) * dr * dr + 4 * dg * dg + (2 + (255 - rm) / 256) * db * db);
}

export function pickMostDistinctColor(baseHex, bgHex) {
  const cands = ["#00e5ff", "#ffab00", "#f23645", "#089981", "#2962ff", "#e040fb", "#76ff03", "#ff6d00"];
  let best = cands[0], bestScore = -1;
  cands.forEach(c => {
    const dBase = colorDist(baseHex, c);
    const dBg = colorDist(bgHex, c);
    const score = Math.min(dBase, dBg * 0.9) + dBase * 0.35;
    if (score > bestScore) { bestScore = score; best = c; }
  });
  return best;
}

export function translateTextToEn(str) {
  if (!str || !/[\u4e00-\u9fff]/.test(str)) return str;
  let s = str;
  s = s.replace(/(\d+)\s*排\s*([A-Z]?)/g, "$1-Stack $2");
  s = s.replace(/(\d+)\s*分鐘/g, "$1 min");
  s = s.replace(/近\s*(\d+)\s*場均\s*K\/D\/A/g, "Last $1 avg K/D/A");
  s = s.replace(/近\s*(\d+)\s*場/g, "Last $1M");
  s = s.replace(/平均\s*ADR/g, "Avg ADR");
  s = s.replace(/已查詢/g, "Searched");
  s = s.replace(/GIF 動畫/g, "GIF");
  s = s.replace(/MP4 影片/g, "MP4");
  s = s.replace(/關閉動畫/g, "Off");
  for (let i = 0; i < ZH_TO_EN_SORTED.length; i++) {
    if (s.indexOf(ZH_TO_EN_SORTED[i][0]) >= 0) {
      s = s.split(ZH_TO_EN_SORTED[i][0]).join(ZH_TO_EN_SORTED[i][1]);
    }
  }
  return s;
}

export function shouldSkipI18nEl(el) {
  if (!el) return true;
  const tag = el.tagName;
  if (tag === "SCRIPT" || tag === "STYLE" || tag === "NOSCRIPT") return true;
  if (el.classList && (el.classList.contains("p-name") || el.classList.contains("fr-name") || el.classList.contains("wl-name") || el.classList.contains("no-i18n"))) return true;
  return false;
}

export function translateDomToEnglish(root) {
  if (state.lang !== "en" || !root) return;
  const walk = node => {
    if (!node) return;
    if (node.nodeType === 3) {
      const p = node.parentElement;
      if (p && shouldSkipI18nEl(p)) return;
      const nv = translateTextToEn(node.nodeValue);
      if (nv !== node.nodeValue) node.nodeValue = nv;
      return;
    }
    if (node.nodeType !== 1) return;
    if (shouldSkipI18nEl(node)) return;
    if (node.hasAttribute && node.hasAttribute("placeholder")) {
      const ph = node.getAttribute("placeholder");
      const nph = translateTextToEn(ph);
      if (nph !== ph) node.setAttribute("placeholder", nph);
    }
    if (node.hasAttribute && node.hasAttribute("title")) {
      const ti = node.getAttribute("title");
      const nti = translateTextToEn(ti);
      if (nti !== ti) node.setAttribute("title", nti);
    }
    if (node.tagName === "OPTGROUP" && node.hasAttribute("label")) {
      const lb = node.getAttribute("label");
      const nlb = translateTextToEn(lb);
      if (nlb !== lb) node.setAttribute("label", nlb);
    }
    for (let c = node.firstChild; c; c = c.nextSibling) walk(c);
  };
  walk(root);
}

export function ensureEnglishObserver() {
  if (runtime.enDomObserver || !window.MutationObserver || !document.body) return;
  runtime.enDomObserver = new MutationObserver(() => {
    if (state.lang !== "en" || runtime.enDomScheduled) return;
    runtime.enDomScheduled = true;
    requestAnimationFrame(() => {
      runtime.enDomScheduled = false;
      if (state.lang === "en") translateDomToEnglish(document.body);
    });
  });
  runtime.enDomObserver.observe(document.body, { childList: true, subtree: true, characterData: true });
}


export function extractSteam64FromAnyInput(raw) {
  const s = String(raw || "");
  const m64 = s.match(/7656119\d{10}/);
  if (m64) return m64[0];
  const mScope = s.match(/app\.scope\.gg\/profile\/(\d{5,10})/i);
  if (mScope) {
    try { return (BigInt("76561197960265728") + BigInt(mScope[1])).toString(); } catch(e) {}
  }
  return "";
}

export function eloToFaceitLevel(elo) {
  return _eloToFaceitLevel(elo);
}

export function getPlayerMonogram(name) {
  const clean = String(name || "?").replace(/['"<>\\]/g, "").trim().replace(/^[^A-Za-z0-9\u4e00-\u9fff]+/, "");
  if (!clean) return "?";
  if (/[\u4e00-\u9fff]/.test(clean[0])) return clean.slice(0, 1);
  const parts = clean.split(/[\s._-]+/).filter(Boolean);
  if (parts.length >= 2) return (parts[0][0] + parts[1][0]).toUpperCase();
  return clean.slice(0, 2).toUpperCase();
}

export function getAvatarGradient(seedStr) {
  const palettes = [
    ["#2962ff", "#00b0ff"], ["#089981", "#26c6da"], ["#7c3aed", "#ec4899"],
    ["#f59e0b", "#ef4444"], ["#2563eb", "#7c3aed"], ["#059669", "#10b981"],
    ["#e11d48", "#f97316"], ["#0284c7", "#38bdf8"]
  ];
  let h = 0;
  const s = String(seedStr || "cs2");
  for (let i = 0; i < s.length; i++) h = ((h << 5) - h + s.charCodeAt(i)) | 0;
  const p = palettes[Math.abs(h) % palettes.length];
  return `linear-gradient(135deg, ${p[0]} 0%, ${p[1]} 100%)`;
}

export function resolvePlayerAvatarUrl(prof) {
  if (!prof || typeof prof !== "object") return "";
  let u = getStr(prof, ["steamAvatarUrl", "avatar", "avatar_url", "avatarUrl", "steam_avatar_url", "avatarFull"], "");
  if (!u && prof.extSources && typeof prof.extSources === "object") {
    const ex = prof.extSources;
    u = getStr(ex.csstat, ["avatar"], "") || getStr(ex.cstracker, ["avatar"], "") || getStr(ex.scope, ["avatar"], "");
  }
  if (!u) return "";
  u = String(u).trim();
  if (u.startsWith("//")) u = "https:" + u;
  else if (u.startsWith("http://")) u = "https://" + u.slice(7);
  u = u.replace("steamcdn-a.akamaihd.net/steamcommunity/public/images/avatars/", "avatars.fastly.steamstatic.com/");
  return u;
}

export function renderPlayerAvatarInner(avatarUrl, name, sid, fontSizePx) {
  const mono = escapeHtml(getPlayerMonogram(name));
  const grad = getAvatarGradient(sid || name);
  const fs = fontSizePx || 14;
  let url = avatarUrl ? String(avatarUrl).trim() : "";
  if (url.startsWith("//")) url = "https:" + url;
  else if (url.startsWith("http://")) url = "https://" + url.slice(7);
  url = url.replace("steamcdn-a.akamaihd.net/steamcommunity/public/images/avatars/", "avatars.fastly.steamstatic.com/");
  if (url) {
    return `<img class="pc-avatar-img" src="${escapeHtml(url)}" alt="" referrerpolicy="no-referrer" onerror="this.outerHTML='<span class=&quot;pc-avatar-mono&quot; style=&quot;background:${grad};font-size:${fs}px;&quot;>${mono}</span>'" />`;
  }
  return `<span class="pc-avatar-mono" style="background:${grad};font-size:${fs}px;">${mono}</span>`;
}

export function copySteam64(sid, btnEl) {
  if (!sid) return;
  const done = () => {
    if (!btnEl) return;
    const sp = btnEl.querySelector("span");
    if (!sp) return;
    const orig = sp.getAttribute("data-orig") || sp.textContent;
    sp.setAttribute("data-orig", orig);
    sp.textContent = state.lang === "en" ? "Copied ✓" : "已複製 ✓";
    setTimeout(() => { sp.textContent = orig; }, 1600);
  };
  if (navigator.clipboard && navigator.clipboard.writeText) {
    navigator.clipboard.writeText(String(sid)).then(done).catch(() => {
      try {
        const ta = document.createElement("textarea");
        ta.value = String(sid); ta.style.position = "fixed"; ta.style.opacity = "0";
        document.body.appendChild(ta); ta.select(); document.execCommand("copy");
        document.body.removeChild(ta); done();
      } catch(e) {}
    });
  } else {
    try {
      const ta = document.createElement("textarea");
      ta.value = String(sid); ta.style.position = "fixed"; ta.style.opacity = "0";
      document.body.appendChild(ta); ta.select(); document.execCommand("copy");
      document.body.removeChild(ta); done();
    } catch(e) {}
  }
}

export function openSteamProfile(sid) {
  if (sid) postToHost({ action: "openWeb", url: "https://steamcommunity.com/profiles/" + sid });
}

/* ================= F1, F2, F3, F4, F5, F6, F7, F8, F10 FEATURE ENGINES ================= */

export function trimmedMean(arr, cut) {
  const c = (typeof cut === "number" && cut >= 0 && cut < 0.4) ? cut : 0.1;
  const v = (Array.isArray(arr) ? arr : []).filter(x => x !== null && x !== undefined && Number.isFinite(Number(x))).map(Number).sort((a, b) => a - b);
  if (!v.length) return null;
  const k = v.length >= 10 ? Math.floor(v.length * c) : 0;
  const s = v.slice(k, v.length - k);
  return s.reduce((a, b) => a + b, 0) / s.length;
}


export function lerpBench(rating) {
  const keys = ["lt5k", "5k", "10k", "15k", "20k", "25k"];
  const edges = [0, 5000, 10000, 15000, 20000, 25000];
  const r = Math.max(0, Number(rating) || 0);
  let i = 0;
  for (let j = 0; j < edges.length; j++) {
    if (r >= edges[j]) i = j;
  }
  const a = RANK_BENCHMARKS[keys[i]];
  const b = RANK_BENCHMARKS[keys[Math.min(i + 1, keys.length - 1)]];
  const t = i >= edges.length - 1 ? 0 : Math.min(1, Math.max(0, (r - edges[i]) / 5000));
  const out = { key: a.key, label: a.label };
  Object.keys(a).forEach(k => {
    if (typeof a[k] === "number" && typeof b[k] === "number") {
      out[k] = Number((a[k] + (b[k] - a[k]) * t).toFixed(2));
    }
  });
  return out;
}


export function roundRectPath(ctx, x, y, w, h, r) {
  ctx.beginPath();
  ctx.moveTo(x + r, y);
  ctx.arcTo(x + w, y, x + w, y + h, r);
  ctx.arcTo(x + w, y + h, x, y + h, r);
  ctx.arcTo(x, y + h, x, y, r);
  ctx.arcTo(x, y, x + w, y, r);
  ctx.closePath();
}

export function cs2RankName(n) {
  const names = ["Unranked","Silver I","Silver II","Silver III","Silver IV","Silver Elite","Silver Elite Master","Gold Nova I","Gold Nova II","Gold Nova III","Gold Nova Master","MG I","MG II","MGE","DMG","LE","LEM","Supreme","Global Elite"];
  const i = Math.round(Number(n) || 0);
  return (i >= 0 && i < names.length) ? names[i] : ("Rank " + i);
}

export function getNum(obj, keys, def) {
  if (!obj || typeof obj !== "object") return def;
  for (let i = 0; i < keys.length; i++) { const v = obj[keys[i]]; if (v !== undefined && v !== null && v !== "" && !isNaN(Number(v))) return Number(v); }
  return def;
}

export function getStr(obj, keys, def) {
  if (!obj || typeof obj !== "object") return def;
  for (let i = 0; i < keys.length; i++) { const v = obj[keys[i]]; if (v !== undefined && v !== null && String(v).trim() !== "") return String(v); }
  return def;
}

export function escapeHtml(s) { return String(s).replace(/&/g,"&amp;").replace(/</g,"&lt;").replace(/>/g,"&gt;"); }

export function normalizeRating(r) { return (r === null || r === undefined || isNaN(r)) ? 0 : (Math.abs(r) <= 0.5 ? r * 100 : r); }

export function norm100(v) { return (!v || isNaN(v) || v <= 0) ? 0 : (v < 1.0 ? Math.round(v * 100) : Math.round(Math.min(100, v))); }

export function normOfficialAU(v) {
  if (v === null || v === undefined || v === "" || isNaN(Number(v))) return null;
  const n = Number(v);
  if (n < 0) return null;
  if (n > 0 && n < 1.0) return Math.round(n * 100);
  return Math.round(Math.min(100, n));
}

export function statColor(v, hi, mid) { return v >= hi ? "#26a69a" : (v >= mid ? "#2962ff" : "#f59e0b"); }

export function ratingTier(val) {
  if (val >= 5.0) return { col: "#b388ff", bg: "rgba(179,136,255,0.14)", lbl: "爆表" };
  if (val >= 1.5) return { col: "#26a69a", bg: "rgba(38,166,154,0.14)", lbl: "優秀" };
  if (val >= -1.0) return { col: "#2962ff", bg: "rgba(41,98,255,0.14)", lbl: "中上" };
  if (val >= -3.5) return { col: "#f59e0b", bg: "rgba(245,158,11,0.14)", lbl: "偏低" };
  return { col: "#f23645", bg: "rgba(242,54,69,0.14)", lbl: "低迷" };
}

export function premierTier(elo) {
  if (elo >= 30000) return { col: "#ffd700", bg: "rgba(255,215,0,0.14)" };
  if (elo >= 25000) return { col: "#eb4b4b", bg: "rgba(235,75,75,0.16)" };
  if (elo >= 20000) return { col: "#e845c9", bg: "rgba(232,69,201,0.14)" };
  if (elo >= 15000) return { col: "#a469ff", bg: "rgba(164,105,255,0.14)" };
  if (elo >= 10000) return { col: "#4c7dff", bg: "rgba(76,125,255,0.14)" };
  if (elo >= 5000)  return { col: "#60b4ff", bg: "rgba(96,180,255,0.14)" };
  return { col: "#9598a1", bg: "rgba(149,152,161,0.14)" };
}

export function renderPremierBadge(elo) {
  const n = Math.max(1000, Math.round(elo || 0)), pt = premierTier(n), s = n.toLocaleString("en-US"), c = s.indexOf(",");
  return `<span class="cs2-prem" style="--p-col:${pt.col};--p-bg:${pt.bg};"><span class="cs2-prem-big">${c>=0?s.slice(0,c+1):s}</span><span class="cs2-prem-sm">${c>=0?s.slice(c+1):""}</span></span>`;
}

export function renderFaceitIcon(lv) {
  const level = Math.max(1, Math.min(10, Math.round(lv || 1)));
  const col = level >= 10 ? "#fe1f00" : (level >= 8 ? "#ff6309" : (level >= 4 ? "#ffc800" : (level >= 2 ? "#26a69a" : "#9598a1")));
  const r = 13, circ = 2 * Math.PI * r, sweep = circ * 0.78, fill = sweep * (level / 10);
  return `<svg class="fc-icon" viewBox="0 0 36 36"><circle cx="18" cy="18" r="16" fill="#131722"/><circle cx="18" cy="18" r="${r}" fill="none" stroke="#2a2e39" stroke-width="3.2" stroke-dasharray="${sweep.toFixed(1)} ${circ.toFixed(1)}" stroke-linecap="round" transform="rotate(130 18 18)"/><circle cx="18" cy="18" r="${r}" fill="none" stroke="${col}" stroke-width="3.2" stroke-dasharray="${fill.toFixed(1)} ${circ.toFixed(1)}" stroke-linecap="round" transform="rotate(130 18 18)"/><text x="18" y="22" text-anchor="middle" fill="${col}" font-size="13.5" font-weight="800">${level}</text></svg>`;
}

export function renderGauge(score, col) {
  const r = 12, c = 2 * Math.PI * r, off = c * (1 - score / 100);
  return `<svg class="gauge-svg" viewBox="0 0 32 32"><circle cx="16" cy="16" r="${r}" fill="none" stroke="var(--track-bg)" stroke-width="3"/><circle cx="16" cy="16" r="${r}" fill="none" stroke="${col}" stroke-width="3" stroke-dasharray="${c.toFixed(1)}" stroke-dashoffset="${off.toFixed(1)}" stroke-linecap="round" transform="rotate(-90 16 16)"/><text x="16" y="19.5" text-anchor="middle" fill="${col}" font-family="var(--mono)" font-size="10" font-weight="800">${score}</text></svg>`;
}

export function renderDivergingBar(val, col) {
  const pct = Math.min(50, (Math.abs(val) / 10) * 50);
  const st = val >= 0 ? `left:50%;width:${pct.toFixed(1)}%;background:${col};` : `right:50%;width:${pct.toFixed(1)}%;background:${col};`;
  return `<div class="div-track"><div class="div-mid"></div><div class="div-fill" style="${st}"></div></div>`;
}


export function pickRatingVal(srcs, keys) {
  for (const src of srcs) {
    if (!src || typeof src !== "object") continue;
    for (const k of keys) {
      if (src[k] !== undefined && src[k] !== null && src[k] !== "") {
        const n = Number(src[k]);
        if (!isNaN(n) && n > 0) return n < 1.0 ? Math.round(n * 100) : Math.round(n);
      }
    }
  }
  return 0;
}

export function extractProfileRatings(prof) {
  return _extractProfileRatings(prof);
}

export function getPeakRanks(prof) {
  return _getPeakRanks(prof);
}

export function premToComp(e) {
  return _premToComp(e);
}

export function compToPrem(comp) {
  return _compToPrem(comp);
}

export function fcToComp(lv) {
  return _fcToComp(lv);
}

export function premToFaceit(prem) {
  return _premToFaceit(prem);
}

export function getRecent20AU(sid, pr) {
  const focusSid = state.viewingFriendSteam64 || state.steam64;
  if (!sid || !focusSid || String(sid) !== String(focusSid)) return null;
  const recs = (typeof extractMyRecords === "function" ? extractMyRecords() : []).slice(0, 20);
  const aimVals = [], utilVals = [];
  recs.forEach(r => {
    if (r.aim !== null && r.aim !== undefined && !isNaN(r.aim)) aimVals.push(Number(r.aim));
    if (r.util !== null && r.util !== undefined && !isNaN(r.util)) utilVals.push(Number(r.util));
  });
  const count = Math.max(aimVals.length, utilVals.length);
  if (count > 0) {
    const aim = aimVals.length ? (aimVals.reduce((s, v) => s + v, 0) / aimVals.length) : (pr && pr.aim ? pr.aim : 50);
    const util = utilVals.length ? (utilVals.reduce((s, v) => s + v, 0) / utilVals.length) : (pr && pr.util ? pr.util : 50);
    return { aim, util, count, fromMatches: true };
  }
  return null;
}

export function renderMapIcon(mapName, sz) {
  const s = sz || 26;
  const raw = String(mapName || "").toLowerCase().trim();
  const m = raw.replace(/^de_|^cs_|^ar_/i, "");
  const keyMap = {
    dust2: "de_dust2", dust_2: "de_dust2", mirage: "de_mirage", inferno: "de_inferno",
    nuke: "de_nuke", ancient: "de_ancient", anubis: "de_anubis", overpass: "de_overpass",
    vertigo: "de_vertigo", train: "de_train", cache: "de_cache", cobblestone: "de_cbble",
    cbble: "de_cbble", mills: "de_mills", thera: "de_thera", basalt: "de_basalt",
    edin: "de_edin", office: "cs_office", italy: "cs_italy", agency: "cs_agency"
  };
  const iconKey = keyMap[m] || (raw.startsWith("de_") || raw.startsWith("cs_") ? raw : ("de_" + m));
  const url = "https://raw.githubusercontent.com/MurkyYT/cs2-map-icons/main/images/" + encodeURIComponent(iconKey) + ".png";
  const fallbackTxt = (m.slice(0, 2) || "CS").toUpperCase();
  return `<img src="${url}" alt="${escapeHtml(m)}" style="width:${s}px;height:${s}px;object-fit:contain;display:block;flex-shrink:0;filter:drop-shadow(0 1px 3px rgba(0,0,0,0.45));" onerror="this.outerHTML='<span style=&quot;display:inline-flex;align-items:center;justify-content:center;width:${s}px;height:${s}px;border-radius:4px;border:1px solid var(--border-strong);font-family:var(--mono);font-size:8px;font-weight:800;color:var(--text-sub);flex-shrink:0;&quot;>${fallbackTxt}</span>'" />`;
}

export function parseMatchDate(m) {
  const raw = getStr(m, ["finished_at","finishedAt","game_finished_at","created_at","createdAt","date","timestamp"], "");
  if (!raw) return null;
  if (/^\d{10,13}$/.test(raw)) {
    const n = Number(raw);
    return new Date(raw.length === 10 ? n * 1000 : n);
  }
  const d = new Date(raw);
  return isNaN(d.getTime()) ? null : d;
}

export function formatShortDate(d) {
  if (!d) return "--";
  const mo = String(d.getMonth() + 1).padStart(2, "0");
  const da = String(d.getDate()).padStart(2, "0");
  const fmt = state.dateFormat || "ymd24";
  let tPart = "";
  if (fmt === "ymd12") {
    const h24 = d.getHours();
    const ap = h24 >= 12 ? "PM" : "AM";
    const h12 = String(h24 % 12 || 12).padStart(2, "0");
    tPart = `${h12}:${String(d.getMinutes()).padStart(2, "0")} ${ap}`;
  } else {
    tPart = `${String(d.getHours()).padStart(2, "0")}:${String(d.getMinutes()).padStart(2, "0")}`;
  }
  if (fmt === "dmy24") return `${da}/${mo} ${tPart}`;
  return `${mo}/${da} ${tPart}`;
}

export function premToBenchKey(prem) {
  if (prem >= 25000) return "25k";
  if (prem >= 20000) return "20k";
  if (prem >= 15000) return "15k";
  if (prem >= 10000) return "10k";
  if (prem >= 5000) return "5k";
  return "lt5k";
}
