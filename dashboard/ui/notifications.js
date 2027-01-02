// Module: ui/notifications.js (DAG rank 19)
import { postToHost, runtime, state } from "../core/dashboard-state.js";
import { translateTextToEn } from "../core/dashboard-utils.js";
import { callHook } from "../core/dashboard-events.js";

// Late-bound cross-module hooks (keeps import graph strictly acyclic)
const saveSettings = (...args) => callHook("saveSettings", ...args);

export function toggleMinimizeToTray() {
  state.minimizeToTray = !state.minimizeToTray;
  saveSettings();
  updateTrayPrefsUI();
  postToHost({ action: "setTrayPrefs", minimizeToTray: state.minimizeToTray, matchNotifyEnabled: state.matchNotifyEnabled });
}

export function toggleMatchNotify() {
  state.matchNotifyEnabled = !state.matchNotifyEnabled;
  saveSettings();
  updateTrayPrefsUI();
  postToHost({ action: "setTrayPrefs", minimizeToTray: state.minimizeToTray, matchNotifyEnabled: state.matchNotifyEnabled });
}

export function updateTrayPrefsUI() {
  const b1 = document.getElementById("btnMinTrayToggle");
  if (b1) { b1.classList.toggle("on", !!state.minimizeToTray); b1.setAttribute("aria-checked", state.minimizeToTray ? "true" : "false"); }
  const b2 = document.getElementById("btnMatchNotifyToggle");
  if (b2) { b2.classList.toggle("on", !!state.matchNotifyEnabled); b2.setAttribute("aria-checked", state.matchNotifyEnabled ? "true" : "false"); }
}

export function showAppToast(text, durationMs) {
  const el = document.getElementById("appToast");
  if (!el || !text) return;
  el.textContent = state.lang === "en" ? translateTextToEn(text) : text;
  el.classList.remove("hidden");
  if (runtime.toastTimerId) clearTimeout(runtime.toastTimerId);
  runtime.toastTimerId = setTimeout(() => { el.classList.add("hidden"); }, durationMs || 3200);
}

export function renderMediaDock() {
  const dock = document.getElementById("mediaDock");
  if (!dock) return;
  const m = state.media || {};
  const en = state.lang === "en";
  const artEl = document.getElementById("mdArtImg");
  const svgEl = document.getElementById("mdArtSvg");
  const dotEl = document.getElementById("mdPlayDot");
  const tEl = document.getElementById("mdTitle");
  const aEl = document.getElementById("mdArtist");
  const pBtn = document.getElementById("mdPlayBtn");
  const pinBtn = document.getElementById("mdPinBtn");
  dock.classList.toggle("pinned", Boolean(m.pinned));
  dock.classList.toggle("is-idle", !m.active && !m.pinned);
  if (m.active && m.art) {
    if (artEl) { artEl.src = m.art; artEl.classList.remove("hidden"); }
    if (svgEl) svgEl.classList.add("hidden");
  } else {
    if (artEl) artEl.classList.add("hidden");
    if (svgEl) svgEl.classList.remove("hidden");
  }
  if (dotEl) dotEl.classList.toggle("hidden", !(m.active && m.playing));
  if (tEl) tEl.textContent = m.active ? (m.title || (en ? "Playing Media" : "播放中媒體")) : (en ? "System Media" : "系統媒體控制");
  if (aEl) aEl.textContent = m.active ? (m.artist || (m.app ? String(m.app).split(/[!.]/)[0] : "System Media")) : (en ? "Zero-login · auto-hides when idle" : "免登入 · 未播放自動收合");
  if (pBtn) { pBtn.textContent = m.playing ? "⏸" : "▶"; pBtn.title = en ? "Play / Pause" : "播放 / 暫停"; }
  if (pinBtn) { pinBtn.classList.toggle("active", Boolean(m.pinned)); pinBtn.title = en ? "Pin Player" : "釘選播放器"; }
}

export function toggleMediaDockPin() {
  state.media.pinned = !state.media.pinned;
  renderMediaDock();
}

/* Startup Splash Engine (B&W / GIF / MP4 / Off) */
