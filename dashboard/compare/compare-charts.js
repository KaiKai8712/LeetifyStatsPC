// Module: compare/compare-charts.js (DAG rank 11)
import { hexToRgb } from "../core/dashboard-utils.js";

export function drawCompareDualRadar(ptsA, ptsB, labels) {
  const canvas = document.getElementById("ovCompareRadarCanvas");
  if (!canvas) return;
  const rect = canvas.getBoundingClientRect();
  if (rect.width < 60 || rect.height < 60) return;
  const dpr = window.devicePixelRatio || 1;
  const W = Math.round(rect.width), H = Math.min(240, Math.round(rect.height));
  const tW = Math.round(W * dpr), tH = Math.round(H * dpr);
  if (canvas.width !== tW || canvas.height !== tH) { canvas.width = tW; canvas.height = tH; }
  const ctx = canvas.getContext("2d");
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  ctx.clearRect(0, 0, W, H);
  const cs = getComputedStyle(document.documentElement);
  const colGrid = cs.getPropertyValue("--border").trim() || "#2a2e39";
  const colMuted = cs.getPropertyValue("--muted").trim() || "#8b949e";
  const colA = cs.getPropertyValue("--accent1").trim() || "#2962ff";
  const colB = "#f23645";
  const cx = W / 2, cy = H / 2, R = Math.min(W, H) * 0.34, N = labels.length;
  for (let ring = 1; ring <= 4; ring++) {
    const rr = (R * ring) / 4;
    ctx.beginPath();
    for (let i = 0; i < N; i++) {
      const ang = -Math.PI / 2 + (i * 2 * Math.PI) / N;
      const x = cx + rr * Math.cos(ang), y = cy + rr * Math.sin(ang);
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    }
    ctx.closePath();
    ctx.strokeStyle = colGrid; ctx.lineWidth = 1; ctx.stroke();
  }
  ctx.font = '700 10px "Montserrat", "Noto Sans TC", sans-serif';
  ctx.fillStyle = colMuted; ctx.textAlign = "center"; ctx.textBaseline = "middle";
  for (let i = 0; i < N; i++) {
    const ang = -Math.PI / 2 + (i * 2 * Math.PI) / N;
    ctx.fillText(labels[i], cx + (R + 18) * Math.cos(ang), cy + (R + 18) * Math.sin(ang));
  }
  const drawPoly = (pts, col, fillAlpha) => {
    const rgb = hexToRgb(col);
    ctx.beginPath();
    pts.forEach((v, i) => {
      const rr = (Math.max(8, Math.min(100, v)) / 100) * R;
      const ang = -Math.PI / 2 + (i * 2 * Math.PI) / N;
      const x = cx + rr * Math.cos(ang), y = cy + rr * Math.sin(ang);
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    });
    ctx.closePath();
    ctx.fillStyle = `rgba(${rgb[0]},${rgb[1]},${rgb[2]},${fillAlpha})`;
    ctx.fill();
    ctx.strokeStyle = col; ctx.lineWidth = 2.1; ctx.stroke();
  };
  drawPoly(ptsB, colB, 0.20);
  drawPoly(ptsA, colA, 0.26);
}

/* F10: Offscreen HiDPI Esports PNG Share Card Generator */

export function drawCmpViewRadar(a, b) {
  const canvas = document.getElementById('cmpViewRadarCanvas');
  if (!canvas) return;
  const rect = canvas.getBoundingClientRect();
  if (rect.width < 60 || rect.height < 60) return;
  const dpr = window.devicePixelRatio || 1;
  const W = Math.round(rect.width), H = Math.round(rect.height);
  const tW = Math.round(W * dpr), tH = Math.round(H * dpr);
  if (canvas.width !== tW || canvas.height !== tH) { canvas.width = tW; canvas.height = tH; }
  const ctx = canvas.getContext('2d');
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  ctx.clearRect(0, 0, W, H);
  const cx = W / 2, cy = H / 2, R = Math.min(W, H) * 0.34;
  const labels = ['Aim', 'Util', 'Pos', 'ADR', 'K/D', 'CS%'];
  const norm = (x) => [
    Math.max(10, Math.min(100, x.aim || 50)),
    Math.max(10, Math.min(100, x.util || 50)),
    Math.max(10, Math.min(100, x.pos || 50)),
    Math.max(10, Math.min(100, ((x.adr || 70) / 110) * 100)),
    Math.max(10, Math.min(100, ((Number(x.kd) || 1) / 1.6) * 100)),
    Math.max(10, Math.min(100, x.cs || 65))
  ];
  const cs = getComputedStyle(document.documentElement);
  const colG = cs.getPropertyValue('--border').trim() || '#2a2e39';
  const colM = cs.getPropertyValue('--muted').trim() || '#8b949e';
  const colA = cs.getPropertyValue('--accent1').trim() || '#2962ff';
  const colB = cs.getPropertyValue('--down').trim() || '#f23645';
  for (let r = 1; r <= 4; r++) {
    ctx.beginPath();
    for (let i = 0; i < 6; i++) {
      const ang = -Math.PI / 2 + (i * Math.PI * 2) / 6;
      const rr = (R * r) / 4;
      const x = cx + rr * Math.cos(ang), y = cy + rr * Math.sin(ang);
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    }
    ctx.closePath(); ctx.strokeStyle = colG; ctx.lineWidth = 1; ctx.stroke();
  }
  ctx.font = '11px "Noto Sans TC", sans-serif'; ctx.fillStyle = colM;
  for (let i = 0; i < 6; i++) {
    const ang = -Math.PI / 2 + (i * Math.PI * 2) / 6;
    ctx.beginPath(); ctx.moveTo(cx, cy); ctx.lineTo(cx + R * Math.cos(ang), cy + R * Math.sin(ang)); ctx.strokeStyle = colG; ctx.stroke();
    ctx.textAlign = Math.cos(ang) > 0.25 ? 'left' : (Math.cos(ang) < -0.25 ? 'right' : 'center');
    ctx.textBaseline = 'middle';
    ctx.fillText(labels[i], cx + (R + 18) * Math.cos(ang), cy + (R + 16) * Math.sin(ang));
  }
  const drawPoly = (pts, stroke, fill) => {
    ctx.beginPath();
    pts.forEach((v, i) => {
      const ang = -Math.PI / 2 + (i * Math.PI * 2) / 6;
      const rr = (R * v) / 100;
      const x = cx + rr * Math.cos(ang), y = cy + rr * Math.sin(ang);
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    });
    ctx.closePath(); ctx.fillStyle = fill; ctx.fill();
    ctx.strokeStyle = stroke; ctx.lineWidth = 2; ctx.stroke();
  };
  drawPoly(norm(a), colA, 'rgba(41,98,255,0.22)');
  drawPoly(norm(b), colB, 'rgba(242,54,69,0.20)');
}

/* ====== BETA: Global Keyboard Shortcuts (Ctrl+K, Alt+Left, Escape) ====== */
