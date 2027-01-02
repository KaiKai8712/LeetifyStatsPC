// Module: ui/loading.js (DAG rank 20)
import { postToHost, runtime, state } from "../core/dashboard-state.js";
import { escapeHtml } from "../core/dashboard-utils.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const closeSettingsModal = (...args) => callHook("closeSettingsModal", ...args);
const saveSettings = (...args) => callHook("saveSettings", ...args);

export function setSplashMode(m) {
  state.splash.mode = m;
  saveSettings();
  syncSplashSettingsUI();
  if (m === "gif" && !state.gifFetchedOnce) {
    state.gifFetchedOnce = true;
    searchGifGallery("counter strike 2");
  }
}

export function setSplashDuration(ms) { state.splash.duration = ms; saveSettings(); syncSplashSettingsUI(); }

export function syncSplashSettingsUI() {
  const sp = state.splash;
  ["Bw","Gif","Mp4","Off"].forEach(k => {
    const el = document.getElementById("spMode" + k);
    if (el) el.classList.toggle("active", sp.mode === k.toLowerCase());
  });
  [2000,3000,5000,0].forEach(d => {
    const el = document.getElementById("spDur" + d);
    if (el) el.classList.toggle("active", sp.duration === d || (d === 2000 && sp.duration === 2200));
  });
  document.getElementById("spGifBox").classList.toggle("hidden", sp.mode !== "gif");
  document.getElementById("spMp4Box").classList.toggle("hidden", sp.mode !== "mp4");
  const isEn = state.lang === "en";
  const mp4Name = document.getElementById("spMp4Name");
  if (mp4Name) mp4Name.textContent = (sp.mode === "mp4" && (sp.fileName || sp.url)) ? (sp.fileName || sp.url) : (isEn ? "No file selected" : "尚未選擇檔案");
  const info = document.getElementById("spCurrentInfo");
  if (info) {
    info.style.color = "";
    const map = isEn ? { bw: "Black & White", gif: "GIF Animation", mp4: "MP4 Video", off: "Off" } : { bw: "黑底白字", gif: "GIF 動畫", mp4: "MP4 影片", off: "已關閉" };
    info.textContent = (isEn ? "Current: " : "目前：") + (map[sp.mode] || (isEn ? "Black & White" : "黑底白字")) + (sp.url && (sp.mode === "gif" || sp.mode === "mp4") ? (" · " + (sp.fileName || (isEn ? "Custom media" : "已設定媒體"))) : "");
  }
}

export function pickLocalMedia(kind) { postToHost({ action: "pickSplashMedia", kind }); }

export function applyCustomSplashUrl(kind) {
  const inp = document.getElementById(kind === "mp4" ? "spMp4UrlIn" : "spGifUrlIn");
  const u = (inp && inp.value || "").trim();
  if (!u) return;

  const isTenorPage = /^https?:\/\/(www\.)?tenor\.com\//i.test(u) && !/\.(gif|mp4|webm)(\?|$)/i.test(u);
  if (isTenorPage) {
    const info = document.getElementById("spCurrentInfo");
    if (info) {
      info.style.color = "";
      info.textContent = state.lang === "en" ? "Resolving Tenor link..." : "正在解析 Tenor 連結...";
    }
    postToHost({ action: "resolveTenorUrl", url: u, kind: kind });
    return;
  }

  state.splash.mode = kind;
  state.splash.url = u;
  state.splash.fileName = u.split("/").pop().split("?")[0].slice(0, 40);
  if (kind === "mp4") state.splash.duration = 0;
  saveSettings();
  syncSplashSettingsUI();
}

export function searchGifGallery(presetQ) {
  const inp = document.getElementById("gifSearchIn");
  const q = presetQ || (inp && inp.value.trim()) || "counter strike 2";
  if (inp && presetQ) inp.value = presetQ;
  state.gifSearchedOnce = true;
  const grid = document.getElementById("gifGalleryGrid");
  if (grid) {
    const msg = state.lang === "en" ? "Searching Tenor GIFs..." : "正在搜尋 Tenor GIF 圖庫...";
    grid.innerHTML = `<div style="grid-column:1/-1;text-align:center;padding:24px;color:var(--muted);">${msg}</div>`;
  }
  postToHost({ action: "searchGifs", query: q });
}

export function renderGifGallery() {
  const grid = document.getElementById("gifGalleryGrid");
  if (!grid) return;
  const list = state.gifResults || [];
  if (!list.length) {
    const isEn = state.lang === "en";
    const msg = state.gifSearchedOnce
      ? (isEn ? "No GIFs found. Try another keyword or paste a direct Tenor link." : "找不到相關 GIF，請換個關鍵字或直接貼上 Tenor 連結。")
      : (isEn ? "Click a tag above or enter a keyword to search Tenor." : "點擊上方分類或輸入關鍵字搜尋 Tenor GIF 圖庫");
    grid.innerHTML = `<div style="grid-column:1/-1;text-align:center;padding:22px;color:var(--muted);">${msg}</div>`;
    return;
  }
  grid.innerHTML = list.map((g, i) => `
    <div class="gif-item ${state.splash.mode==='gif' && state.splash.url===g.url ? 'active' : ''}" title="${escapeHtml(g.title || 'GIF')}" onclick="selectGalleryGif(${i})">
      <img src="${escapeHtml(g.preview || g.url)}" loading="lazy" />
    </div>`).join("");
}

export function selectGalleryGif(idx) {
  const g = (state.gifResults || [])[idx];
  if (!g) return;
  state.splash.mode = "gif";
  state.splash.url = g.url;
  state.splash.fileName = g.title || "Gallery GIF";
  saveSettings();
  syncSplashSettingsUI();
  renderGifGallery();
}


export function runSplash(isPreview) {
  const el = document.getElementById("welcomeSplash");
  const mediaLayer = document.getElementById("wsMediaLayer");
  const scrim = document.getElementById("wsMediaScrim");
  const bw = document.getElementById("wsBwContent");
  if (!el) return;
  if (runtime.splashTimerId) { clearTimeout(runtime.splashTimerId); runtime.splashTimerId = null; }

  if (!isPreview && state.splash.mode === "off") {
    el.classList.add("hidden");
    state.splashDismissed = true;
    postToHost({ action: "splashDone" });
    return;
  }

  state.splashPreviewing = Boolean(isPreview);
  if (isPreview) {
    closeSettingsModal();
    postToHost({ action: "previewSplashStart" });
  }
  state.splashDismissed = false;
  el.classList.remove("hidden", "fade-out");
  mediaLayer.innerHTML = "";

  const mode = state.splash.mode;
  const url = state.splash.url;
  const dur = state.splash.duration;
  if (!isPreview) state.lastSplashSig = [mode, url, dur].join("|");

  if (mode === "gif" && url) {
    mediaLayer.classList.remove("hidden");
    scrim.classList.remove("hidden");
    bw.style.opacity = "0.92";
    mediaLayer.innerHTML = `<img src="${escapeHtml(url)}" alt="" />`;
    runtime.splashTimerId = setTimeout(dismissWelcomeSplash, dur > 0 ? dur : 3000);
  } else if (mode === "mp4" && url) {
    mediaLayer.classList.remove("hidden");
    scrim.classList.add("hidden");
    bw.style.opacity = "0";
    const shouldLoop = dur > 0;
    mediaLayer.innerHTML = `<video id="wsVideoEl" src="${escapeHtml(url)}" autoplay muted playsinline ${shouldLoop ? "loop" : ""}></video>`;
    const vid = document.getElementById("wsVideoEl");
    if (vid) {
      vid.onloadedmetadata = () => {
        if (dur === 0 && Number.isFinite(vid.duration) && vid.duration > 0) {
          const videoMs = Math.ceil(vid.duration * 1000);
          if (runtime.splashTimerId) { clearTimeout(runtime.splashTimerId); runtime.splashTimerId = null; }
          runtime.splashTimerId = setTimeout(dismissWelcomeSplash, videoMs + 1800);
          postToHost({ action: "splashMediaMeta", durationMs: videoMs + 3000 });
        }
      };
      vid.onended = () => { if (dur === 0) dismissWelcomeSplash(); };
      vid.onerror = () => {
        bw.style.opacity = "1";
        if (runtime.splashTimerId) { clearTimeout(runtime.splashTimerId); runtime.splashTimerId = null; }
        runtime.splashTimerId = setTimeout(dismissWelcomeSplash, 1800);
      };
      const p = vid.play();
      if (p && typeof p.catch === "function") p.catch(() => {});
    }
    if (dur > 0) {
      runtime.splashTimerId = setTimeout(dismissWelcomeSplash, dur);
    } else {
      runtime.splashTimerId = setTimeout(dismissWelcomeSplash, 60000);
    }
  } else {
    mediaLayer.classList.add("hidden");
    scrim.classList.add("hidden");
    bw.style.opacity = "1";
    runtime.splashTimerId = setTimeout(dismissWelcomeSplash, dur > 0 ? dur : 2200);
  }
}

export function previewSplashAnimation() { runSplash(true); }

export function dismissWelcomeSplash() {
  if (state.splashDismissed) return;
  state.splashDismissed = true;
  if (runtime.splashTimerId) { clearTimeout(runtime.splashTimerId); runtime.splashTimerId = null; }
  const el = document.getElementById("welcomeSplash");
  const wasPreview = state.splashPreviewing;
  state.splashPreviewing = false;
  if (el) {
    el.classList.add("fade-out");
    setTimeout(() => {
      el.classList.add("hidden");
      const ml = document.getElementById("wsMediaLayer");
      if (ml) ml.innerHTML = "";
    }, 420);
  }
  postToHost({ action: wasPreview ? "previewSplashEnd" : "splashDone" });
}

/* Friends Hub Toggle (U5: delegates to full-screen Friends Hub) */

export function showLoadingState(text) {
  const bar = document.getElementById("loadingBar");
  const txt = document.getElementById("loadingText");
  if (txt && text) txt.textContent = text;
  if (bar) bar.classList.remove("hidden");
}
export function hideLoadingState() {
  const bar = document.getElementById("loadingBar");
  if (bar) bar.classList.add("hidden");
}
