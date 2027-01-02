// Layer 0 centralized event bus, cross-module hook registry & idempotent global listeners
import { state } from "./dashboard-state.js";

const listeners = new Map();
const hooks = Object.create(null);
let globalEventsBound = false;

export function on(eventName, fn) {
  if (!eventName || typeof fn !== "function") return;
  if (!listeners.has(eventName)) listeners.set(eventName, new Set());
  listeners.get(eventName).add(fn);
}

export function off(eventName, fn) {
  const s = listeners.get(eventName);
  if (s) s.delete(fn);
}

export function emit(eventName, payload) {
  const s = listeners.get(eventName);
  if (!s) return;
  s.forEach(fn => {
    try { fn(payload); } catch (err) { console.error("[events:" + eventName + "]", err); }
  });
}

export function registerHooks(map) {
  if (!map || typeof map !== "object") return;
  Object.keys(map).forEach(k => {
    if (typeof map[k] === "function") hooks[k] = map[k];
  });
}

export function callHook(name, ...args) {
  const fn = hooks[name];
  if (typeof fn === "function") return fn(...args);
  if (typeof window !== "undefined" && typeof window[name] === "function") return window[name](...args);
  return undefined;
}

export function hasHook(name) {
  return typeof hooks[name] === "function";
}

export function exposeToWindow(apiMap) {
  if (typeof window === "undefined" || !apiMap) return;
  Object.keys(apiMap).forEach(k => {
    window[k] = apiMap[k];
  });
}

export function bindGlobalEventsOnce() {
  if (globalEventsBound) return false;
  globalEventsBound = true;

  // Centralized global click dismisser (replaces 3 scattered click listeners)
  document.addEventListener("click", (ev) => {
    const fp = document.getElementById("friendsPopover");
    if (fp) fp.classList.add("hidden");

    const pop = document.getElementById("playerQuickPop");
    if (pop && !pop.classList.contains("hidden") && ev && ev.target && !pop.contains(ev.target)) {
      if (!(ev.target.closest && ev.target.closest(".pc-pop-trigger"))) {
        pop.classList.add("hidden");
      }
    }

    const mm = document.getElementById("matchPickerMenu");
    if (mm && !mm.classList.contains("hidden")) mm.classList.add("hidden");

    setTimeout(() => { callHook("syncSideNavActive"); }, 20);
  });

  // Centralized global keyboard shortcuts (Ctrl+K, Escape, Alt+Left, J/K, 1-4)
  document.addEventListener("keydown", (ev) => {
    const shortcutsOn = state.shortcutsEnabled !== false;
    if (shortcutsOn && (ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === "k") {
      ev.preventDefault();
      callHook("navSelectTab", "search");
      return;
    }
    if (ev.key === "Escape") {
      callHook("closeGlobalSearchMenu");
      callHook("closeShareCardModal");
      callHook("closeSettingsModal");
      callHook("closePlayerNoteModal");
      ["friendsPopover", "matchPickerMenu"].forEach(id => {
        const el = document.getElementById(id);
        if (el) el.classList.add("hidden");
      });
      return;
    }
    if (shortcutsOn && ev.altKey && ev.key === "ArrowLeft") {
      ev.preventDefault();
      if (state.activeView === "match" && state.matchSubView === "detail" && !(state.inspector && state.inspector.active)) {
        callHook("backToMatchList");
      } else if (state.inspector && state.inspector.active) {
        callHook("inspectorGoBack");
      } else if (Array.isArray(state.navHistory) && state.navHistory.length) {
        const prev = state.navHistory.pop();
        callHook("switchMainView", prev, { fromBack: true });
      }
      return;
    }
    const ae = document.activeElement;
    const inField = ae && (ae.tagName === "INPUT" || ae.tagName === "TEXTAREA" || ae.tagName === "SELECT" || ae.isContentEditable);
    const smEl = document.getElementById("settingsModal");
    const settingsOpen = smEl && !smEl.classList.contains("hidden");
    if (shortcutsOn && !inField && !settingsOpen && !ev.ctrlKey && !ev.metaKey && !ev.altKey && (state.activeView === "match" || state.activeView === "matches") && !(state.inspector && state.inspector.active)) {
      const k = ev.key.toLowerCase();
      if (k === "j") { callHook("stepMatchDetail", 1); }
      else if (k === "k") { callHook("stepMatchDetail", -1); }
      else if (["1", "2", "3", "4"].indexOf(k) >= 0) {
        const tabMap = ["overview", "players", "team", "rounds"];
        callHook("setMatchDetailTab", tabMap[Number(k) - 1]);
      }
    }
  });
  return true;
}