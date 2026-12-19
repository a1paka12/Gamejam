// 뉴스 두 장면(앵커, 익명 인터뷰)을 손그림 셀 애니메이션처럼 그린다.
// window.NewsShots = { ready, anchor(ctx, t, o), interview(ctx, t) }
// 그림은 t 만으로 정해진다(난수는 씨앗 고정). 두 장면 모두 8초 주기.
(function () {
"use strict";
const W = 1920, H = 1080, LOOP = 8;

// ---------------------------------------------------------------- 도구
const clamp = (x, a = 0, b = 1) => Math.max(a, Math.min(b, x));
const lerp = (a, b, x) => a + (b - a) * x;
const sstep = (a, b, x) => { const t = clamp((x - a) / (b - a)); return t * t * (3 - 2 * t); };
function hash(n) { n = (n | 0) ^ 0x9e3779b9; n = Math.imul(n ^ (n >>> 16), 0x85ebca6b); n = Math.imul(n ^ (n >>> 13), 0xc2b2ae35); n ^= n >>> 16; return (n >>> 0) / 4294967296; }
function noise1(x, seed) { const i = Math.floor(x), f = x - i, u = f * f * (3 - 2 * f); return lerp(hash(i * 7919 + seed * 104729), hash((i + 1) * 7919 + seed * 104729), u); }
function rng(seed) { let a = seed >>> 0; return () => { a |= 0; a = (a + 0x6D2B79F5) | 0; let t = Math.imul(a ^ (a >>> 15), 1 | a); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; }
function sseed(s) { let h = 2166136261; for (let i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 16777619); } return (h >>> 0) % 100000; }
const canvas = (w, h) => { const c = document.createElement("canvas"); c.width = w; c.height = h; return c; };

// ---------------------------------------------------------------- 곡선
// 점은 [x, y] 배열. 점에 .c = true 가 붙으면 그 자리에서 꺾인다.
function crPoint(p0, p1, p2, p3, t) {
  const d = (p, q) => Math.max(1e-3, Math.sqrt(Math.hypot(q[0] - p[0], q[1] - p[1])));
  const t0 = 0, t1 = d(p0, p1), t2 = t1 + d(p1, p2), t3 = t2 + d(p2, p3), tt = lerp(t1, t2, t);
  const L = (a, b, ta, tb) => { const k = (tt - ta) / (tb - ta); return [a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k]; };
  const A1 = L(p0, p1, t0, t1), A2 = L(p1, p2, t1, t2), A3 = L(p2, p3, t2, t3);
  return L(L(A1, A2, t0, t2), L(A2, A3, t1, t3), t1, t2);
}
function splineOpen(pts, step) {
  const n = pts.length, out = [];
  if (n === 1) return [pts[0].slice(0, 2)];
  const ext = (a, b) => [2 * a[0] - b[0], 2 * a[1] - b[1]];
  for (let i = 0; i < n - 1; i++) {
    const p1 = pts[i], p2 = pts[i + 1], p0 = i > 0 ? pts[i - 1] : ext(p1, p2), p3 = i + 2 < n ? pts[i + 2] : ext(p2, p1);
    const k = Math.max(2, Math.ceil(Math.hypot(p2[0] - p1[0], p2[1] - p1[1]) / step));
    for (let j = 0; j < k; j++) out.push(crPoint(p0, p1, p2, p3, j / k));
  }
  out.push(pts[n - 1].slice(0, 2));
  return out;
}
function dense(pts, closed, step = 1.2) {
  const n = pts.length;
  if (!closed) {
    const out = []; let s = 0;
    for (let i = 1; i < n; i++) if (pts[i].c || i === n - 1) { const part = splineOpen(pts.slice(s, i + 1), step); if (out.length) part.shift(); out.push(...part); s = i; }
    return out;
  }
  const ci = pts.findIndex((p) => p.c);
  if (ci >= 0) { const r = pts.slice(ci).concat(pts.slice(0, ci + 1)); r[r.length - 1] = Object.assign(r[0].slice(), { c: true }); const d = dense(r, false, step); d.pop(); return d; }
  const out = [];
  for (let i = 0; i < n; i++) {
    const p0 = pts[(i - 1 + n) % n], p1 = pts[i], p2 = pts[(i + 1) % n], p3 = pts[(i + 2) % n];
    const k = Math.max(2, Math.ceil(Math.hypot(p2[0] - p1[0], p2[1] - p1[1]) / step));
    for (let j = 0; j < k; j++) out.push(crPoint(p0, p1, p2, p3, j / k));
  }
  return out;
}
function pathOf(c, pts, closed = true) {
  const d = dense(pts, closed, 1.6);
  c.beginPath(); c.moveTo(d[0][0], d[0][1]);
  for (let i = 1; i < d.length; i++) c.lineTo(d[i][0], d[i][1]);
  if (closed) c.closePath();
}
function fill(c, pts, col) { pathOf(c, pts, true); c.fillStyle = col; c.fill(); }
function C(x, y) { const p = [x, y]; p.c = true; return p; }

// 잉크 선: 필압(굵기 흔들림), 꺾이는 곳 굵어짐, 끝 가늘어짐, 아주 작은 손떨림.
function ink(c, pts, o = {}) {
  const d = dense(pts, !!o.closed, 0.9), n = d.length;
  if (n < 2) return;
  const cum = [0];
  for (let i = 1; i < n; i++) cum[i] = cum[i - 1] + Math.hypot(d[i][0] - d[i - 1][0], d[i][1] - d[i - 1][1]);
  const Ltot = cum[n - 1] || 1, sc = o.sc || 1;
  const seed = o.seed != null ? o.seed : sseed(JSON.stringify(pts[0]) + n);
  const w0 = (o.w || 2) * sc, press = o.press != null ? o.press : 0.22, wob = (o.wob != null ? o.wob : 0.3) * sc;
  const t0 = o.t0 != null ? o.t0 : 0.2, t1 = o.t1 != null ? o.t1 : 0.25, s0 = o.s0 != null ? o.s0 : 0.12, s1 = o.s1 != null ? o.s1 : 0.06;
  const corner = o.corner != null ? o.corner : 0.7, belly = o.belly || 0, freq = (o.freq || 0.03) / sc;
  const Lp = [], Rp = [], ws = [];
  for (let i = 0; i < n; i++) {
    const a = d[Math.max(0, i - 1)], b = d[Math.min(n - 1, i + 1)];
    let tx = b[0] - a[0], ty = b[1] - a[1]; const tl = Math.hypot(tx, ty) || 1; tx /= tl; ty /= tl;
    const s = cum[i] / Ltot;
    let w = w0;
    if (!o.closed) w *= lerp(s0, 1, Math.pow(sstep(0, t0, s), 0.8)) * lerp(s1, 1, Math.pow(sstep(1, 1 - t1, s), 0.8));
    if (o.wfn) w *= o.wfn(s);
    w *= 1 + belly * Math.sin(Math.PI * s);
    w *= 1 + press * (2 * noise1(cum[i] * freq + 0.37, seed) - 1);
    // 꺾임: 앞뒤 4px 방향 차이
    const k = 5, pa = d[Math.max(0, i - k)], pb = d[Math.min(n - 1, i + k)];
    const a1 = Math.atan2(d[i][1] - pa[1], d[i][0] - pa[0]), a2 = Math.atan2(pb[1] - d[i][1], pb[0] - d[i][0]);
    let da = Math.abs(a2 - a1); if (da > Math.PI) da = 2 * Math.PI - da;
    if (i >= k && i < n - k) w *= 1 + corner * clamp(da / 1.1);
    w = Math.max((o.min != null ? o.min : 0.25) * sc, w);
    const off = wob * (2 * noise1(cum[i] * 0.045 / sc, seed + 71) - 1);
    const nx = -ty, ny = tx;
    Lp.push([d[i][0] + nx * (off + w / 2), d[i][1] + ny * (off + w / 2)]);
    Rp.push([d[i][0] + nx * (off - w / 2), d[i][1] + ny * (off - w / 2)]);
    ws.push(w);
  }
  c.fillStyle = o.color || LINE;
  if (o.alpha != null) c.globalAlpha = o.alpha;
  c.beginPath(); c.moveTo(Lp[0][0], Lp[0][1]);
  for (let i = 1; i < n; i++) c.lineTo(Lp[i][0], Lp[i][1]);
  if (o.closed) { c.closePath(); c.moveTo(Rp[0][0], Rp[0][1]); for (let i = 1; i < n; i++) c.lineTo(Rp[i][0], Rp[i][1]); c.closePath(); c.fill("evenodd"); }
  else {
    for (let i = n - 1; i >= 0; i--) c.lineTo(Rp[i][0], Rp[i][1]);
    c.closePath(); c.fill();
    for (const i of [0, n - 1]) if (ws[i] > 0.9) { c.beginPath(); c.arc((Lp[i][0] + Rp[i][0]) / 2, (Lp[i][1] + Rp[i][1]) / 2, ws[i] / 2, 0, Math.PI * 2); c.fill(); }
  }
  if (o.alpha != null) c.globalAlpha = 1;
}

// ---------------------------------------------------------------- 색
const LINE = "#1d1519";
const SKIN = { base: "#edc6ad", sh: "#c99782", sh2: "#a87768", hi: "#f8dccb", line: "#2a1a1c", trace: "#9b6455", rim: "#f3f1fb" };
const HAIR = { base: "#22263a", sh: "#13151f", hi: "#55617f", rim: "#d5e1f7", line: "#0b0c12" };

// ---------------------------------------------------------------- 머리(설정화)
// 머리 좌표: 원점=두 눈 사이(눈높이), x 오른쪽, y 아래, z 화면 쪽. 1단위 = 기준 배율에서 1px.
function zf(x, y) {
  let z = 84 * Math.sqrt(Math.max(0, 1 - (x / 112) ** 2));
  z -= 0.0018 * Math.max(0, -y - 40) ** 2;
  z -= 0.0014 * Math.max(0, y - 95) ** 2;
  const nb = Math.exp(-(x * x) / (2 * 10 * 10)) * sstep(-12, 58, y) * (y < 66 ? 1 : Math.exp(-((y - 66) ** 2) / 50));
  return z + 24 * nb;
}
const WX = 0.9;
function makeProj(pose) {
  const cy = Math.cos(pose.yaw), sy = Math.sin(pose.yaw), cp = Math.cos(pose.pitch), sp = Math.sin(pose.pitch), cr = Math.cos(pose.roll), sr = Math.sin(pose.roll);
  const pv = [0, 70, -20], s = pose.s;
  return (x, y, z) => {
    if (z === undefined) z = zf(x, y);
    const X = (x - pv[0]) * WX, Y = y - pv[1], Z = z - pv[2];
    const X1 = X * cy + Z * sy, Z1 = -X * sy + Z * cy;
    const Y2 = Y * cp + Z1 * sp;
    const X3 = X1 * cr - Y2 * sr, Y3 = X1 * sr + Y2 * cr;
    return [pose.x + (X3 + pv[0] * WX) * s, pose.y + (Y3 + pv[1]) * s];
  };
}
// 점 목록을 투영한다. 각 점 [x,y] 또는 [x,y,z]. 꺾임 표시는 유지.
const mir = (pts) => pts.map((p) => { const q = [-p[0], p[1]]; if (p.length > 2) q.push(p[2]); if (p.c) q.c = true; return q; });
const rev = (pts) => pts.slice().reverse();
function zOut(x, y) { return 10 + 62 * Math.pow(clamp(1 - Math.abs(x) / 100), 1.2) * sstep(20, 135, y); }

// st: { eye: 0 열림 / 1 반 / 2 감음, mouth: 0 / 1 / 2, gx, gy (눈동자 이동), jaw (턱 내려감 px) }
function drawHead(c, pose, st, part) {
  const P0 = makeProj(pose), sc = pose.s;
  const jawY = (x, y) => y + (st.jaw || 0) * sstep(86, 112, y);
  const P = (x, y, z) => P0(x, jawY(x, y), z === undefined ? zf(x, y) : z);
  const Pp = (pts, zfn) => pts.map((p) => { const q = P(p[0], p[1], p.length > 2 ? p[2] : zfn ? zfn(p[0], p[1]) : undefined); if (p.c) q.c = true; return q; });
  const L = (pts, o, zfn) => ink(c, Pp(pts, zfn), Object.assign({ sc }, o));
  const F = (pts, col, zfn) => fill(c, Pp(pts, zfn), col);
  const clipTo = (pts, zfn) => { pathOf(c, Pp(pts, zfn), true); c.clip(); };

  // ---- 윤곽 설계
  const faceR = [[94, -70], [97, -40], [98, -10], [97, 18], [95, 42], [90, 64], [80, 88], [63, 112], [42, 130], [20, 139], [4, 140.5]];
  const faceL = mir(faceR);
  const faceFill = [[-80, -112], [0, -118], [80, -112], ...faceR, ...rev(faceL)];
  const zN = (x, y) => 24 - 0.1 * y;
  const neck = [[-54, 70], [-55, 130], [-58, 190], [-64, 250], [64, 250], [58, 190], [56, 130], [55, 70]];
  const earR = [[96, -16], [103, -22], [110, -16], [113, -2], [111, 16], [106, 32], [99, 44], [95, 46]];
  const earL = mir(earR);
  const zEar = (x) => -6 - (Math.abs(x) - 95) * 0.8;

  if (part !== "head") {
  // ---- 뒷머리 (목 뒤)
  F([[-100, -30, 0], [-96, 40, -40], [-70, 95, -60], [70, 95, -60], [96, 40, -40], [100, -30, 0]], HAIR.sh);

  // ---- 목
  F(neck, SKIN.base, zN);
  c.save(); clipTo(neck, zN);
  F([[-70, 60, 40], [-62, 108, 40], [-38, 132, 50], [0, 150, 55], [36, 146, 50], [60, 132, 40], [74, 108, 30], [80, 60, 30]], SKIN.sh);
  F([[30, 120, 40], [56, 136, 30], [60, 200, 20], [80, 200, 20], [80, 100, 30]], SKIN.sh2);
  c.restore();
  L([[-54, 104], [-56, 150], [-58, 200]], { w: 1.9, t0: 0.05, s0: 0.5 }, zN);
  L([[55, 100], [57, 150], [59, 200]], { w: 2.1, t0: 0.05, s0: 0.5 }, zN);
  L([[-4, 172], [1, 176], [5, 174]], { w: 0.9, color: SKIN.trace }, () => 30);

  }
  if (part === "neck") return;
  // ---- 귀
  for (const [ear, side] of [[earL, -1], [earR, 1]]) {
    F([...ear, [side * 92, 40], [side * 92, -10]], SKIN.base, zEar);
    if (side > 0) { c.save(); clipTo([...ear, [92, 40], [92, -10]], zEar); F([[100, -24], [116, -10], [116, 50], [96, 50], [103, 20], [104, -4]], SKIN.sh, zEar); c.restore(); }
    L(ear, { w: 1.9, t0: 0.08, t1: 0.15 }, zEar);
    L([[side * 101, -10], [side * 106, -6], [side * 107, 8], [side * 103, 22]], { w: 1.1, color: SKIN.trace }, zEar);
    L([[side * 101, 26], [side * 99, 32]], { w: 1.0, color: SKIN.trace }, zEar);
  }

  // ---- 얼굴 면
  F(faceFill, SKIN.base, zOut);
  c.save(); clipTo(faceFill, zOut);
  // 오른쪽 볼·턱 그림자(빛은 위 왼쪽)
  F([[78, -90, 40], [82, -40, 40], [83, -6], [81, 22], [77, 48], [68, 74], [52, 100], [32, 120], [10, 131], [-14, 135], [-30, 160, 60], [130, 170, 0], [130, -90, 0]], SKIN.sh);
  // 앞머리가 이마에 드리운 그림자
  F([[-96, -46, 30], [-82, -62], [-66, -73], [-46, -83], [-26, -79], [-6, -73], [14, -67], [32, -61], [50, -59], [68, -53], [86, -47], [100, -40, 30], [100, -120, 0], [-100, -120, 0]], SKIN.sh);
  // 코 그림자(오른쪽 면)와 코 밑
  F([[9, 34], [13, 46], [15.5, 55], [13, 61], [7, 63.5], [4, 61], [8.5, 52]], SKIN.sh);
  F([[-5, 65], [3, 68], [10, 67], [6, 73], [0, 75]], SKIN.sh);
  // 아랫입술 아래
  F([[-11, 103], [-2, 106], [8, 105], [14, 103], [6, 111], [-4, 111]], SKIN.sh);
  // 테두리 빛(뒤 오른쪽)
  F([[97, -40, 10], [99, -10, 10], [98, 18, 10], [96, 42, 12], [91, 64, 20], [82, 86, 30], [86, 86, 30], [96, 62, 12], [102, 30, 8], [104, -40, 8]], "rgba(236,242,255,0.85)");
  c.restore();

  // ---- 눈
  const g = { x: st.gx || 0, y: st.gy || 0 };
  for (const side of [-1, 1]) {
    const m = (pts) => (side > 0 ? pts : mir(pts));
    const S = (x) => side * x;
    const wf = (a, b) => (s) => (side > 0 ? lerp(a, b, s) : lerp(b, a, s));
    const eyeTop = m([[18, 1.5], [23, -3.5], [31, -7.8], [40, -9.4], [49, -8.6], [55, -6], [59.5, -2]]);
    const eyeBot = m([[57, 2.5], [52, 5.5], [44, 8.2], [34, 8.6], [25, 6.2], [19, 2.5]]);
    if (st.eye === 0) {
      const white = [...eyeTop, ...eyeBot];
      F(white, "#eef0f6");
      c.save(); clipTo(white);
      F(m([[14, 3.5], [23, -1], [31, -4.6], [40, -6], [49, -5.2], [56, -2.6], [64, 0], [64, -20], [14, -20]]), "#b7bed0");
      const ix = S(38.5) + g.x, iy = 1.2 + g.y;
      const ell = (rx, ry, ox = 0, oy = 0) => { const a = []; for (let k = 0; k < 28; k++) { const th = (k / 28) * Math.PI * 2; a.push([ix + ox + rx * Math.cos(th), iy + oy + ry * Math.sin(th)]); } return a; };
      F(ell(9.4, 10.8), "#4d3832");
      F(ell(9.4, 10.8, 0, -7.2), "#231919");
      F(ell(4.4, 5.4, 0, 0.6), "#100b0d");
      c.save(); clipTo(ell(9.4, 10.8)); F(ell(6.8, 4, 0.6, 7.8), "#7c5b4c"); c.restore();
      L(ell(9.4, 10.8), { closed: true, w: 0.9, color: "#1a1214", press: 0.1 });
      c.restore();
      const hx = ix - 3.4, hy = iy - 3.6;
      F([[hx - 2.3, hy], [hx, hy - 2.3], [hx + 2.3, hy], [hx, hy + 2.3]], "#ffffff");
      F([[ix + 3.4 - 0.9, iy + 3.8], [ix + 3.4, iy + 2.9], [ix + 3.4 + 0.9, iy + 3.8], [ix + 3.4, iy + 4.7]], "rgba(255,255,255,0.7)");
      L(eyeTop, { w: 4.0, wfn: wf(0.55, 1.1), t0: 0.12, t1: 0.1, s0: 0.3, s1: 0.35, press: 0.15 });
      L(m([[57, -4], [60.5, -0.5], [60.5, 3]]), { w: 1.5, t0: 0.1 });
      L(m([[54, 5], [45, 8.2], [35, 9], [27, 7.2]]), { w: 1.1, color: SKIN.trace, t0: 0.3, t1: 0.4 });
      L(m([[25, -11.5], [36, -14.5], [48, -14], [55, -10.5]]), { w: 1.0, color: SKIN.trace, t0: 0.35, t1: 0.35 });
    } else if (st.eye === 1) {
      const top = m([[18, 2.2], [24, 0.2], [32, -1.8], [40, -2.4], [49, -1.6], [55, 0.2], [59.5, 2]]);
      const white = [...top, ...eyeBot];
      F(white, "#cfd3de");
      c.save(); clipTo(white);
      const ix = S(38.5) + g.x, iy = 1.2 + g.y;
      const a = []; for (let k = 0; k < 24; k++) { const th = (k / 24) * Math.PI * 2; a.push([ix + 9.4 * Math.cos(th), iy + 10.8 * Math.sin(th)]); }
      F(a, "#231919");
      c.restore();
      L(top, { w: 4.2, wfn: wf(0.55, 1.1), t0: 0.12, t1: 0.1, s0: 0.3, s1: 0.35 });
      L(m([[54, 5], [45, 8.2], [35, 9], [27, 7.2]]), { w: 1.1, color: SKIN.trace, t0: 0.3, t1: 0.4 });
      L(m([[25, -7], [36, -9.5], [48, -9], [55, -6]]), { w: 1.0, color: SKIN.trace, t0: 0.35, t1: 0.35 });
    } else {
      L(m([[19, 3.5], [28, 6.2], [39, 7.4], [50, 6.6], [59, 3.2]]), { w: 3.3, wfn: wf(0.6, 1.1), t0: 0.15, t1: 0.15 });
      L(m([[25, -3], [36, -5], [48, -4.5], [55, -1.5]]), { w: 1.0, color: SKIN.trace, t0: 0.35, t1: 0.35 });
    }
    // 눈썹: 곧고 굵다. 안쪽이 뭉툭하고 바깥으로 빠진다.
    const bTop = m([[11, -23.5], C(12.5, -26.5), [22, -29.8], [37, -32], [52, -30.6], C(64, -25)]);
    const bBot = m([[58, -24.8], [50, -27], [37, -27.4], [23, -24.6], C(12, -20)]);
    F([...bTop, ...bBot], HAIR.line);
    L(bTop, { w: 1.4, color: HAIR.line, t0: 0.1, t1: 0.3 });
    L(m([[14, -24], [24, -27.5], [38, -29.5]]), { w: 0.8, color: "#3a3446", t0: 0.3, t1: 0.5, alpha: 0.8 });
  }

  // ---- 코
  L([[8, 26], [11, 40], [13, 50]], { w: 1.1, color: SKIN.trace, t0: 0.4, t1: 0.3 });
  L([[-6, 62], [0, 64.6], [6, 63.6]], { w: 1.9, t0: 0.3, t1: 0.25, color: SKIN.line });
  L([[11, 53], [14.5, 58], [11.5, 62.5]], { w: 1.5, t0: 0.25, t1: 0.4, color: SKIN.line });
  L([[-11, 58], [-9.5, 61.5]], { w: 1.1, color: SKIN.trace });

  // ---- 입
  const mo = st.mouth || 0;
  if (mo === 0) {
    L([[-24, 92.5], [-13, 93.6], [-3, 93.1], [7, 93.5], [17, 92.8], [25, 91]], { w: 2.0, belly: 0.4, t0: 0.25, t1: 0.25, color: SKIN.line });
    L([[-8, 103], [0, 104.5], [8, 103]], { w: 1.1, color: SKIN.trace, t0: 0.4, t1: 0.4 });
  } else {
    const up = mo === 1 ? [[-22, 91.6], [-11, 92], [0, 91.6], [11, 92], [22, 90.6]] : [[-21, 90.6], [-10, 90.6], [0, 90.2], [10, 90.6], [21, 89.6]];
    const lo = mo === 1 ? [[17, 94], [8, 97.5], [0, 98.2], [-8, 97.5], [-17, 94]] : [[16, 94], [8, 102], [0, 103.5], [-8, 102], [-16, 94]];
    const hole = [...up, ...lo];
    F(hole, "#4b2a31");
    c.save(); clipTo(hole);
    if (mo === 2) { F([[-20, 86], [20, 86], [18, 93.5], [0, 94.4], [-18, 93.5]], "#eceef4"); F([[-10, 100], [0, 97.5], [10, 100], [8, 106], [-8, 106]], "#8a4a4f"); }
    else F([[-18, 86], [18, 86], [16, 92.6], [0, 93.2], [-16, 92.6]], "#d9dbe3");
    c.restore();
    L(up, { w: 2.0, belly: 0.4, t0: 0.25, t1: 0.25, color: SKIN.line });
    L(lo.slice(1, -1), { w: 1.2, color: SKIN.line, t0: 0.35, t1: 0.35 });
    L([[-8, mo === 1 ? 106 : 110], [0, mo === 1 ? 107.5 : 111.5], [8, mo === 1 ? 106 : 110]], { w: 1.0, color: SKIN.trace, t0: 0.4, t1: 0.4 });
  }

  // ---- 얼굴 윤곽(두 획이 턱에서 겹친다)
  L([[95, -52], [97, -30], [98, -10], [97, 18], [95, 42], [90, 64], [80, 88], [63, 112], [42, 130], [20, 139], [4, 140.5], [-8, 140.6]], { w: 2.3, t0: 0.06, t1: 0.12, s0: 0.4, press: 0.2 }, zOut);
  L([[-95, -52], [-97, -30], [-98, -10], [-97, 18], [-95, 42], [-90, 64], [-80, 88], [-63, 112], [-42, 130], [-20, 139], [-6, 140.6]], { w: 2.1, t0: 0.06, t1: 0.15, s0: 0.4, press: 0.2 }, zOut);
  L([[26, 128], [36, 131]], { w: 0.9, color: SKIN.trace }, zOut);

  // ---- 머리
  const zHair = (x, y) => 26 + 70 * Math.sqrt(Math.max(0, 1 - (x / 118) ** 2)) * (1 - 0.6 * sstep(-90, -185, y));
  const hairOuter = [[-97, -12], [-101, -30], [-104, -54], C(-105, -78), [-109, -94], [-108, -118], [-98, -142], [-80, -158], [-60, -166], C(-47, -168), [-34, -177], [-12, -185], [16, -186], [44, -179], [70, -164], [90, -144], C(102, -120), [106, -104], [108, -80], [106, -52], [103, -30], C(98, -12)];
  const fringe = [C(93, -14), [93, -30], C(92, -46), [84, -53], [72, -57], C(61, -57), [55, -63], [41, -67], C(25, -67), [15, -73], [-1, -80], [-19, -86], C(-41, -92), [-55, -88], [-70, -80], [-82, -68], [-90, -52], [-93, -30], C(-93, -14)];
  const hair = [...hairOuter, ...fringe];
  F(hair, HAIR.base, zHair);
  c.save(); clipTo(hair, zHair);
  // 그림자: 오른쪽 옆머리, 앞머리 끝 띠, 가르마 홈
  F([[66, -30], [84, -84], [96, -118], [104, -150], [130, -150], [130, 10], [86, 10]], HAIR.sh, zHair);
  F([[-100, -40], [-88, -60], [-70, -72], [-50, -80], [-40, -84], [-20, -78], [0, -72], [20, -62], [40, -60], [60, -52], [80, -48], [96, -40], [96, 20], [-100, 20]], HAIR.sh, zHair);
  F([[-48, -168], [-40, -150], [-36, -120], [-44, -100], [-50, -130], [-54, -160]], HAIR.sh, zHair);
  // 하이라이트: 빗질 결을 따라 끊긴 띠
  const hl = [
    [[-36, -170], [-14, -176], C(6, -176), [2, -170], [-12, -166], C(-24, -160), [-22, -166], C(-34, -164)],
    [[10, -176], [32, -170], C(50, -160), [40, -158], C(30, -152), [24, -160], C(8, -166)],
    [[-24, -156], [-6, -160], C(8, -158), [-2, -152], C(-16, -148)],
    [[-100, -112], [-92, -134], C(-78, -150), [-70, -152], [-82, -140], C(-88, -126), [-90, -132], C(-97, -104)],
  ];
  for (const h of hl) F(h, HAIR.hi, zHair);
  c.restore();
  const strands = [
    [[-40, -170], [-22, -158], [4, -138], [30, -114], [50, -92], [62, -74]],
    [[-26, -178], [-2, -168], [28, -150], [56, -124], [76, -98], [88, -72]],
    [[-38, -150], [-26, -130], [-8, -112], [10, -96], [22, -84]],
    [[0, -182], [30, -172], [62, -150], [88, -118], [100, -90]],
    [[-54, -164], [-72, -150], [-88, -126], [-98, -96]],
    [[-60, -140], [-76, -118], [-86, -92]],
    [[94, -96], [99, -70], [100, -40]],
  ];
  for (const s of strands) L(s, { w: 1.15, color: HAIR.line, t0: 0.3, t1: 0.45, s0: 0.05, alpha: 0.85 }, zHair);
  // 테두리 빛: 오른쪽 위에서 끊어진 가는 빛 선
  L([[14, -183], [44, -176], [70, -161], [88, -143]], { w: 3.4, color: HAIR.rim, t0: 0.35, t1: 0.3 }, (x, y) => zHair(x, y) + 2);
  L([[103, -112], [105.5, -90], [105, -66]], { w: 2.6, color: HAIR.rim, t0: 0.4, t1: 0.4 }, (x, y) => zHair(x, y) + 2);
  L(hairOuter, { w: 2.5, t0: 0.03, t1: 0.03, s0: 0.5, s1: 0.5, color: HAIR.line }, zHair);
  L(fringe, { w: 1.9, t0: 0.03, t1: 0.03, s0: 0.5, s1: 0.5, color: HAIR.line }, zHair);
}

// ---------------------------------------------------------------- 몸(정장)
const SUIT = { base: "#26304d", sh: "#161c30", hi: "#34416a", rim: "#cfdcf6", line: "#0a0d17" };
const SHIRT = { base: "#e6e9f1", sh: "#a8b1c7", line: "#2a2c38" };
const TIE = { base: "#5b7096", sh: "#3c4c6c", hi: "#7f94ba" };
// 원점 = 목 밑(넥타이 매듭 근처). b = { br: 숨(0~1) }
function drawBody(c, ox, oy, b) {
  const br = b.br || 0;
  const T = (pts) => pts.map((p) => { const sh = Math.abs(p[0]) > 40 ? sstep(300, 0, p[1]) : 0.5; const q = [ox + p[0], oy + p[1] - br * (1.2 + 1.6 * sh)]; if (p.c) q.c = true; return q; });
  const L = (pts, o) => ink(c, T(pts), o);
  const F = (pts, col) => fill(c, T(pts), col);
  const clipTo = (pts) => { pathOf(c, T(pts), true); c.clip(); };

  // 재킷 바깥 윤곽(왼쪽은 오른쪽과 조금 다르게)
  const outR = [[58, -34], [100, -24], [160, -6], [208, 14], C(238, 34), [254, 64], [262, 104], [266, 200], [272, 320], [280, 520]];
  const outL = [[-58, -34], [-102, -25], [-162, -8], [-212, 12], C(-242, 33), [-259, 64], [-267, 106], [-271, 200], [-276, 320], [-284, 520]];
  const jacket = [...rev(outL), ...outR];
  // V 안쪽(셔츠가 보이는 곳)
  const vL = [[-50, -26], [-46, 30], [-34, 110], C(-2, 214)];
  const vR = [[50, -26], [46, 30], [34, 110], C(2, 214)];
  F(jacket, SUIT.base);
  c.save(); clipTo(jacket);
  // 오른쪽 몸통·팔 그림자, 겨드랑이 아래
  F([[150, 120], [176, 60], [214, 36], [300, 30], [300, 560], [190, 560], [168, 300]], SUIT.sh);
  F([[-300, 160], [-226, 150], [-214, 300], [-206, 560], [-300, 560]], SUIT.sh);
  // 왼쪽 가슴 빛 한 단
  F([[-210, 60], [-160, 30], [-110, 40], [-130, 120], [-160, 220], [-200, 240], [-226, 140]], SUIT.hi);
  c.restore();

  // 셔츠
  const shirtV = [[-50, -40], [50, -40], ...vR, ...rev(vL)];
  F(shirtV, SHIRT.base);
  c.save(); clipTo(shirtV);
  F([[8, 20], [40, 10], [60, 60], [40, 230], [10, 230], [22, 120]], SHIRT.sh);
  F([[-60, -40], [60, -40], [60, -16], [0, -4], [-60, -16]], SHIRT.sh);
  // 넥타이
  const blade = [[-10, 24], [10, 24], [17, 90], [22, 170], [0, 230], [-22, 170], [-17, 90]];
  F(blade, TIE.base);
  c.save(); clipTo(blade); F([[3, 26], [12, 24], [24, 170], [0, 240]], TIE.sh); F([[-11, 30], [-6, 30], [-12, 140], [-17, 120]], TIE.hi); c.restore();
  L([[-10, 26], [-17, 90], [-22, 170], [-14, 200]], { w: 1.5, t0: 0.05, color: SUIT.line });
  L([[10, 26], [17, 90], [22, 170], [14, 200]], { w: 1.6, t0: 0.05, color: SUIT.line });
  L([[-2, 32], [0, 60], [-1, 88]], { w: 0.9, color: "#34405c", t0: 0.3, t1: 0.5 });
  c.restore();
  // 매듭
  const knot = [[-15, -6], [15, -6], C(12, 4), [8, 24], [0, 28], [-8, 24], C(-12, 4)];
  F(knot, TIE.base);
  c.save(); clipTo(knot); F([[2, -8], [18, -8], [10, 30], [0, 30]], TIE.sh); F([[-13, -5], [-6, -5], [-6, 10], [-10, 12]], TIE.hi); c.restore();
  L([C(-15, -6), [-12, 4], [-8, 24], [0, 28.5], [8, 24], [12, 4], C(15, -6)], { w: 1.7, t0: 0.05, t1: 0.05, s0: 0.6, s1: 0.6, color: SUIT.line });
  L([[-3, 18], [0, 25], [2, 32]], { w: 1.0, color: SUIT.line, t0: 0.3, t1: 0.4 });

  // 셔츠 깃(양쪽 날개)
  const colL = [[-50, -42], [-44, -20], [-36, 10], C(-28, 46), [-20, 30], [-12, 8], C(-15, -4), [-30, -20]];
  const colR = [[50, -42], [44, -20], [36, 10], C(28, 46), [20, 30], [12, 8], C(15, -4), [30, -20]];
  F(colL, SHIRT.base); F(colR, SHIRT.base);
  c.save(); clipTo(colR); F([[20, 0], [60, -40], [60, 50], [28, 50]], SHIRT.sh); c.restore();
  L([[-50, -42], [-44, -20], [-36, 10], C(-28, 46), [-20, 30], [-12, 8], [-15, -4]], { w: 1.5, t0: 0.04, t1: 0.1, s0: 0.5, color: SHIRT.line });
  L([[50, -42], [44, -20], [36, 10], C(28, 46), [20, 30], [12, 8], [15, -4]], { w: 1.6, t0: 0.04, t1: 0.1, s0: 0.5, color: SHIRT.line });

  // 재킷 깃과 라펠(오른쪽 설계, 왼쪽은 거울)
  for (const side of [-1, 1]) {
    const m = (pts) => (side > 0 ? pts : mir(pts));
    const collar = m([[50, -46], [64, -38], C(96, 12), C(122, 60), [104, 54], C(72, 24), [52, 0], [48, -24]]);
    const lapel = m([C(72, 24), C(108, 58), C(128, 74), [104, 140], [60, 190], C(4, 216), [26, 130], [44, 60], [50, 30]]);
    F(lapel, side < 0 ? SUIT.hi : SUIT.base);
    c.save(); clipTo(lapel);
    if (side > 0) F([[80, 80], [128, 74], [110, 150], [60, 200], [40, 200]], SUIT.sh);
    else F([[-128, 74], [-116, 100], [-80, 170], [-40, 210], [-50, 214], [-96, 150]], SUIT.base);
    c.restore();
    F(collar, side < 0 ? SUIT.hi : SUIT.base);
    c.save(); clipTo(collar); F(m([[80, 0], [130, 60], [100, 60], [60, 20]]), SUIT.sh); c.restore();
    // 라펠이 셔츠에 드리운 그림자
    if (side > 0) { c.save(); clipTo(shirtV); F([[44, 60], [26, 130], [4, 216], [14, 216], [36, 130], [52, 60]], SHIRT.sh); c.restore(); }
    L(m([[50, -46], [64, -38], [96, 12], C(122, 60)]), { w: 1.8, t0: 0.05, t1: 0.05, s0: 0.6, s1: 0.8, color: SUIT.line });
    L(m([C(122, 60), [104, 54], [72, 24]]), { w: 1.5, t0: 0.05, t1: 0.2, s0: 0.8, color: SUIT.line });
    L(m([[72, 24], [108, 58], C(128, 74), [104, 140], [60, 190], [4, 216]]), { w: 1.9, t0: 0.05, t1: 0.12, s0: 0.5, color: SUIT.line });
    L(m([[52, 0], [46, 40], [36, 100], [20, 160], [4, 214]]), { w: 1.6, t0: 0.08, t1: 0.1, color: SUIT.line });
    L(m([[82, 44], [70, 110], [50, 170]]), { w: 0.9, color: "#3d4a72", t0: 0.3, t1: 0.4, alpha: 0.7 });
  }
  // 옷깃 핀(아주 작은 붉은 점)
  F([[-96, 104], [-92, 100], [-88, 104], [-92, 108]], "#c8543f");
  // 팔과 몸통 사이 주름, 진동 둘레
  L([[204, 40], [214, 120], [208, 240], [214, 360]], { w: 1.4, color: SUIT.line, t0: 0.2, t1: 0.4 });
  L([[-208, 40], [-216, 124], [-210, 240], [-216, 360]], { w: 1.3, color: SUIT.line, t0: 0.2, t1: 0.4 });
  L([[228, 230], [242, 250], [250, 286]], { w: 1.0, color: SUIT.line, t0: 0.3, t1: 0.4 });
  L([[-232, 220], [-244, 246], [-250, 280]], { w: 1.0, color: SUIT.line, t0: 0.3, t1: 0.4 });
  // 어깨 테두리 빛
  L([[110, -20], [160, -3], [208, 17], [236, 36], [252, 64], [260, 104]], { w: 3.2, color: SUIT.rim, t0: 0.3, t1: 0.35, alpha: 0.9 });
  L([[-120, -18], [-170, -2], [-214, 16], [-240, 36], [-256, 66]], { w: 2.2, color: SUIT.rim, t0: 0.35, t1: 0.4, alpha: 0.6 });
  // 바깥 윤곽
  L(outR, { w: 2.4, t0: 0.03, t1: 0.05, s0: 0.5, color: SUIT.line });
  L(outL, { w: 2.4, t0: 0.03, t1: 0.05, s0: 0.5, color: SUIT.line });
}

// ---------------------------------------------------------------- 시험용
function sheet(ctx, t) {
  ctx.save();
  ctx.fillStyle = "#1a2440"; ctx.fillRect(0, 0, W, H);
  const st = [{ eye: 0, mouth: 0 }, { eye: 1, mouth: 1 }, { eye: 2, mouth: 2 }];
  for (let i = 0; i < 3; i++) drawHead(ctx, { x: 330 + i * 630, y: 500, s: 2.0, yaw: [0.12, 0.05, 0.18][i], pitch: [0, 0.04, -0.03][i], roll: 0 }, Object.assign({ gx: -2, gy: 0, jaw: i * 2 }, st[i]));
  ctx.restore();
}

// ---------------------------------------------------------------- 과슈 배경 칠하기
// 설계도(layout)를 보고 붓 자국으로 다시 칠한다. 큰 붓 → 작은 붓, 차이가 큰 곳만 덧칠.
function brush(o, x, y, ang, w, len, col, alpha, R) {
  const n = 9, curv = (R() - 0.5) * 0.35, top = [], bot = [];
  const ca = Math.cos(ang), sa = Math.sin(ang);
  for (let i = 0; i <= n; i++) {
    const u = i / n, s = u - 0.5, px = s * len, py = curv * len * (s * s - 0.25);
    const hw = (w / 2) * (0.55 + 0.45 * Math.sin(Math.PI * Math.min(1, u * 1.15 + 0.04))) * (0.85 + R() * 0.3);
    top.push([x + px * ca - (py - hw) * sa, y + px * sa + (py - hw) * ca]);
    bot.push([x + px * ca - (py + hw) * sa, y + px * sa + (py + hw) * ca]);
  }
  o.fillStyle = `rgba(${col[0] | 0},${col[1] | 0},${col[2] | 0},${alpha})`;
  o.beginPath(); o.moveTo(top[0][0], top[0][1]);
  for (const p of top) o.lineTo(p[0], p[1]);
  for (let i = bot.length - 1; i >= 0; i--) o.lineTo(bot[i][0], bot[i][1]);
  o.closePath(); o.fill();
  // 마른 붓: 결 따라 가는 줄 몇 개
  if (R() < 0.35 && w > 5) {
    o.fillStyle = `rgba(${Math.min(255, col[0] * 1.08 + 3) | 0},${Math.min(255, col[1] * 1.08 + 3) | 0},${Math.min(255, col[2] * 1.08 + 4) | 0},${alpha * 0.55})`;
    for (let k = 0; k < 3; k++) {
      const off = (R() - 0.5) * w * 0.7, l2 = len * (0.4 + R() * 0.5), x0 = x - sa * off, y0 = y + ca * off;
      o.save(); o.translate(x0, y0); o.rotate(ang); o.fillRect(-l2 / 2 + (R() - 0.5) * len * 0.3, -0.5, l2, 1 + R()); o.restore();
    }
  }
}
function paintOver(layout, opts) {
  const lw = layout.width, lh = layout.height;
  const src = layout.getContext("2d").getImageData(0, 0, lw, lh).data;
  const out = canvas(lw, lh), o = out.getContext("2d");
  o.filter = "blur(10px)"; o.drawImage(layout, 0, 0); o.filter = "none";
  const R = rng(opts.seed || 7);
  const at = (d, x, y) => { x = clamp(x | 0, 0, lw - 1); y = clamp(y | 0, 0, lh - 1); const i = (y * lw + x) * 4; return [d[i], d[i + 1], d[i + 2]]; };
  const lum = (c) => 0.3 * c[0] + 0.59 * c[1] + 0.11 * c[2];
  for (const ps of opts.passes) {
    const cur = o.getImageData(0, 0, lw, lh).data, step = ps.size * ps.spacing;
    for (let gy = -step; gy < lh + step; gy += step) for (let gx = -step; gx < lw + step; gx += step) {
      const x = gx + (R() - 0.5) * step * 1.2, y = gy + (R() - 0.5) * step * 1.2;
      const col = at(src, x, y);
      if (ps.thresh) { const cc = at(cur, x, y); if (Math.abs(cc[0] - col[0]) + Math.abs(cc[1] - col[1]) + Math.abs(cc[2] - col[2]) < ps.thresh) { R(); R(); continue; } }
      const d = ps.size * 0.5;
      const gxv = lum(at(src, x + d, y)) - lum(at(src, x - d, y)), gyv = lum(at(src, x, y + d)) - lum(at(src, x, y - d));
      let ang = Math.hypot(gxv, gyv) > 6 ? Math.atan2(gyv, gxv) + Math.PI / 2 : opts.dir(x, y);
      ang += (R() - 0.5) * 0.35;
      const v = 1 + (R() - 0.5) * (ps.jit || 0.08), wb = (R() - 0.5) * 6;
      const cj = [col[0] * v + wb * 0.6, col[1] * v + wb * 0.3, col[2] * v + wb];
      brush(o, x, y, ang, ps.size * (0.7 + R() * 0.6), ps.size * ps.len * (0.7 + R() * 0.6), cj, ps.alpha, R);
    }
  }
  return out;
}
// 종이 결·필름 결
function grainTile(seed, amp) {
  const g = canvas(512, 512), x = g.getContext("2d"), im = x.createImageData(512, 512), R = rng(seed);
  for (let i = 0; i < 512 * 512; i++) { const v = 128 + (R() + R() + R() - 1.5) * amp; im.data[i * 4] = im.data[i * 4 + 1] = im.data[i * 4 + 2] = v; im.data[i * 4 + 3] = 255; }
  x.putImageData(im, 0, 0); return g;
}
function tileOver(o, tile, alpha, mode, ox = 0, oy = 0) {
  o.save(); o.globalAlpha = alpha; o.globalCompositeOperation = mode;
  for (let y = -oy; y < H; y += tile.height) for (let x = -ox; x < W; x += tile.width) o.drawImage(tile, x, y);
  o.restore();
}
function glowRect(o, x, y, w, h, col, blur, alpha = 1) { o.save(); o.filter = `blur(${blur}px)`; o.globalAlpha = alpha; o.fillStyle = col; o.fillRect(x, y, w, h); o.restore(); }
function glowEll(o, x, y, rx, ry, col, blur, alpha = 1) { o.save(); o.filter = `blur(${blur}px)`; o.globalAlpha = alpha; o.fillStyle = col; o.beginPath(); o.ellipse(x, y, rx, ry, 0, 0, Math.PI * 2); o.fill(); o.restore(); }

// ---------------------------------------------------------------- 스튜디오 배경 설계도
function studioLayout() {
  const L = canvas(W, H), o = L.getContext("2d");
  let g = o.createLinearGradient(0, 0, 0, H); g.addColorStop(0, "#0d1630"); g.addColorStop(0.55, "#0b1328"); g.addColorStop(1, "#070b18"); o.fillStyle = g; o.fillRect(0, 0, W, H);
  // 유리판: 판마다 가운데가 조금 밝다
  const seams = [0, 300, 560, 1000, 1140, 1500, 1860, 1920];
  for (let i = 0; i < seams.length - 1; i++) {
    const x0 = seams[i], x1 = seams[i + 1];
    g = o.createLinearGradient(x0, 0, x1, 0); g.addColorStop(0, "rgba(30,48,92,0.0)"); g.addColorStop(0.5, "rgba(34,54,104,0.45)"); g.addColorStop(1, "rgba(30,48,92,0.0)");
    o.fillStyle = g; o.fillRect(x0, 40, x1 - x0, 760);
    o.fillStyle = "#060a16"; o.fillRect(x0 - 3, 40, 6, 760);
  }
  // 오른쪽 위 차분한 판: 비스듬한 유리 반사 두 줄(아주 옅게)
  o.save(); o.filter = "blur(30px)"; o.globalAlpha = 0.16; o.fillStyle = "#6f8cc8";
  o.beginPath(); o.moveTo(1260, 40); o.lineTo(1340, 40); o.lineTo(1200, 800); o.lineTo(1120, 800); o.fill();
  o.beginPath(); o.moveTo(1620, 40); o.lineTo(1650, 40); o.lineTo(1520, 800); o.lineTo(1490, 800); o.fill();
  o.restore();
  // 모니터 벽(왼쪽): 흐린 화면 네 장
  const mons = [[40, 150, 250, 210], [300, 150, 250, 210], [40, 370, 250, 210], [300, 370, 250, 210]];
  for (const [x, y, w, h] of mons) {
    o.fillStyle = "#04070f"; o.fillRect(x - 6, y - 6, w + 12, h + 12);
    g = o.createLinearGradient(x, y, x + w, y + h); g.addColorStop(0, "#1d3a78"); g.addColorStop(1, "#122650"); o.fillStyle = g; o.fillRect(x, y, w, h);
  }
  o.save(); o.beginPath(); for (const [x, y, w, h] of mons) o.rect(x, y, w, h); o.clip();
  glowEll(o, 210, 260, 150, 70, "#5c86d6", 26, 0.8);
  glowEll(o, 470, 230, 90, 110, "#8fb0ee", 30, 0.55);
  glowRect(o, 70, 450, 200, 26, "#c6d6f6", 10, 0.55);
  glowRect(o, 70, 500, 140, 18, "#9fb6e6", 10, 0.45);
  glowEll(o, 430, 480, 120, 60, "#3a5fae", 24, 0.9);
  glowEll(o, 520, 520, 10, 10, "#c8543f", 6, 0.9);
  o.restore();
  // 앵커 뒤 큰 후광(뒤판 조명)
  glowEll(o, 790, 360, 330, 300, "#2c4c96", 90, 0.55);
  glowEll(o, 790, 330, 170, 170, "#5577c4", 70, 0.35);
  // 세로 빛기둥
  for (const x of [1104, 1888]) { glowRect(o, x - 22, 40, 44, 760, "#5c7fce", 26, 0.5); glowRect(o, x - 4, 40, 8, 760, "#e6eeff", 3, 0.95); }
  glowRect(o, 572, 40, 30, 760, "#3d5ea8", 24, 0.35);
  // 가로 빛 띠(어깨 뒤)와 천장 띠
  glowRect(o, 0, 640, W, 40, "#5b7ccc", 22, 0.5); glowRect(o, 0, 656, W, 5, "#dfe8ff", 2, 0.95);
  glowRect(o, 0, 30, W, 18, "#2f4a8c", 14, 0.6); glowRect(o, 0, 36, W, 3, "#9fb4e6", 1.5, 0.8);
  // 바닥 쪽 어두운 띠
  g = o.createLinearGradient(0, 680, 0, H); g.addColorStop(0, "rgba(5,8,18,0)"); g.addColorStop(1, "rgba(5,8,18,0.9)"); o.fillStyle = g; o.fillRect(0, 680, W, H - 680);
  // 오른쪽 위 붉은 표시등(아주 작은 점)
  glowEll(o, 1862, 82, 4, 4, "#d0583f", 2, 1);
  return L;
}
// 책상(인물 앞에 놓인다)
function deskShape(o) { o.beginPath(); o.moveTo(0, 892); o.bezierCurveTo(600, 872, 1300, 872, W, 896); o.lineTo(W, H); o.lineTo(0, H); o.closePath(); }
function deskLayout() {
  const L = canvas(W, H), o = L.getContext("2d");
  deskShape(o); o.save(); o.clip();
  let g = o.createLinearGradient(0, 870, 0, H); g.addColorStop(0, "#1b2a50"); g.addColorStop(0.08, "#101a34"); g.addColorStop(1, "#060a16"); o.fillStyle = g; o.fillRect(0, 860, W, 220);
  glowEll(o, 800, 940, 520, 30, "#3b5aa0", 30, 0.6);
  glowRect(o, 0, 880, W, 6, "#c7d6f6", 3, 0.7);
  o.restore();
  return L;
}

let ART = null;
async function prepare() {
  const t0 = performance.now();
  const passes = [
    { size: 46, spacing: 0.55, len: 2.0, alpha: 0.92, jit: 0.07 },
    { size: 22, spacing: 0.5, len: 2.2, alpha: 0.9, thresh: 10, jit: 0.08 },
    { size: 10, spacing: 0.55, len: 2.4, alpha: 0.9, thresh: 16, jit: 0.07 },
    { size: 5, spacing: 0.6, len: 2.6, alpha: 0.92, thresh: 22, jit: 0.05 },
  ];
  const lay = studioLayout();
  const bgP = paintOver(lay, { seed: 11, passes, dir: (x, y) => (y > 620 && y < 700) || y < 60 ? 0 : Math.PI / 2 });
  // 인물보다 살짝 흐리게 + 밝은 곳 번짐
  const bg = canvas(W, H), b = bg.getContext("2d");
  b.filter = "blur(1.3px)"; b.drawImage(bgP, 0, 0); b.filter = "none";
  b.save(); b.globalCompositeOperation = "screen"; b.globalAlpha = 0.35; b.filter = "blur(16px) brightness(1.4)"; b.drawImage(bgP, 0, 0); b.restore();
  const paper = grainTile(3, 26); tileOver(b, paper, 0.18, "soft-light");
  const dk = deskLayout(), dkP = paintOver(dk, { seed: 12, passes: passes.slice(1), dir: () => 0 });
  const desk = canvas(W, H), d = desk.getContext("2d");
  deskShape(d); d.save(); d.clip(); d.filter = "blur(0.8px)"; d.drawImage(dkP, 0, 0); d.restore();
  ink(d, [[0, 892], [480, 878], [960, 873], [1440, 878], [W, 896]], { w: 2.2, color: "#cfdcf6", t0: 0.02, t1: 0.02, s0: 0.8, s1: 0.8, alpha: 0.8 });
  // 필름 결 4장
  const grains = [0, 1, 2, 3].map((i) => grainTile(100 + i, 40));
  // 테두리 어둡게
  const vig = canvas(W, H), v = vig.getContext("2d");
  const rg = v.createRadialGradient(W * 0.45, H * 0.45, H * 0.35, W * 0.5, H * 0.5, H * 1.05); rg.addColorStop(0, "rgba(0,0,0,0)"); rg.addColorStop(1, "rgba(2,4,12,0.62)"); v.fillStyle = rg; v.fillRect(0, 0, W, H);
  ART = { bg, desk, grains, vig, work: canvas(W, H) };
  ART.ms = performance.now() - t0;
  console.log("prepare ms", ART.ms | 0);
}

// ---------------------------------------------------------------- 앵커 시간표(8초 주기)
const FPS_DRAW = 8; // 몸·고개는 3콤마(초당 8장)
const PHRASES = [[0.25, 2.5], [3.0, 5.5], [5.95, 7.5]];
const HEADKEYS = [
  [0.0, { yaw: 0.10, pitch: 0.0, roll: 0.0 }],
  [0.75, { yaw: 0.10, pitch: 0.045, roll: 0.005 }],
  [1.25, { yaw: 0.105, pitch: 0.012, roll: 0.0 }],
  [2.625, { yaw: 0.145, pitch: -0.01, roll: -0.025 }],
  [4.0, { yaw: 0.145, pitch: 0.035, roll: -0.02 }],
  [4.5, { yaw: 0.14, pitch: 0.002, roll: -0.02 }],
  [5.625, { yaw: 0.07, pitch: 0.015, roll: 0.022 }],
  [6.5, { yaw: 0.07, pitch: 0.05, roll: 0.02 }],
  [7.0, { yaw: 0.075, pitch: 0.02, roll: 0.016 }],
  [7.625, { yaw: 0.10, pitch: 0.0, roll: 0.0 }],
];
const HEADKEYS_SILENT = [
  [0.0, { yaw: 0.10, pitch: 0.0, roll: 0.0 }],
  [2.0, { yaw: 0.105, pitch: 0.04, roll: 0.012 }],
  [2.625, { yaw: 0.11, pitch: 0.01, roll: 0.012 }],
  [5.25, { yaw: 0.09, pitch: 0.035, roll: -0.008 }],
  [5.875, { yaw: 0.095, pitch: 0.008, roll: -0.006 }],
  [7.5, { yaw: 0.10, pitch: 0.0, roll: 0.0 }],
];
const BLINKS = [2.667, 5.667, 7.25];
// 키 사이: 원화 → 중간 그림 두 장(0.35, 0.8) → 다음 원화에서 멈춤
function keyed(keys, tq) {
  let i = 0; while (i + 1 < keys.length && keys[i + 1][0] <= tq + 1e-6) i++;
  const [kt, cur] = keys[i], prev = i > 0 ? keys[i - 1][1] : keys[keys.length - 1][1];
  const d = Math.floor((tq - kt) * FPS_DRAW + 1e-6), f = d <= 0 ? 0.35 : d === 1 ? 0.8 : 1;
  const o = {}; for (const k in cur) o[k] = lerp(prev[k], cur[k], f); return o;
}
// 입 모양 표(초당 12칸). 음절마다 열고 닫는다.
const MOUTH = (() => {
  const R = rng(2024), slots = new Array(96).fill(0), pats = [[2, 1], [1, 0], [2, 1, 0], [1, 1], [2, 2, 1], [1, 2, 1], [1, 0]];
  for (const [a, b] of PHRASES) {
    let i = Math.round(a * 12); const end = Math.round(b * 12) - 1;
    while (i < end) { const p = pats[Math.floor(R() * pats.length)]; for (const v of p) if (i < end) slots[i++] = v; if (R() < 0.15 && i < end) slots[i++] = 0; }
    slots[end] = 0;
  }
  return slots;
})();
function breath(t, silent) {
  if (silent) return 0.5 - 0.5 * Math.cos((t / 4) * Math.PI * 2);
  const seg = [[0, 0.25, 0.7, 1], [0.25, 2.5, 1, 0], [2.5, 3.0, 0, 1], [3.0, 5.5, 1, 0], [5.5, 5.95, 0, 1], [5.95, 7.5, 1, 0], [7.5, 8.0, 0, 0.7]];
  for (const [a, b, v0, v1] of seg) if (t >= a && t < b) return lerp(v0, v1, sstep(0, 1, (t - a) / (b - a)));
  return 0.7;
}
function anchorState(t, silent) {
  t = ((t % LOOP) + LOOP) % LOOP;
  const tq = Math.floor(t * FPS_DRAW + 1e-6) / FPS_DRAW;
  const ms = Math.floor(t * 12 + 1e-6);
  const hp = keyed(silent ? HEADKEYS_SILENT : HEADKEYS, tq);
  let eye = 0; for (const b of BLINKS) { const k = Math.floor((t - b) * 12 + 1e-6); if (k === 0 || k === 2) eye = 1; else if (k === 1) eye = 2; }
  const mouth = silent ? 0 : MOUTH[ms];
  return { hp, eye, mouth, jaw: [0, 1.6, 3.6][mouth], br: breath(tq, silent) };
}

function anchor(ctx, t, o = {}) {
  const st = anchorState(t, !!o.silent), w = ART.work, c = w.getContext("2d");
  c.save(); c.setTransform(1, 0, 0, 1, 0, 0); c.globalAlpha = 1; c.filter = "none"; c.globalCompositeOperation = "source-over";
  c.drawImage(ART.bg, 0, 0);
  // 공기 중 먼지(천천히 떠다닌다, 8초에 한 바퀴)
  const ph = (((t % LOOP) + LOOP) % LOOP) / LOOP, R = rng(77);
  c.fillStyle = "#cfdcf6";
  for (let i = 0; i < 26; i++) {
    const x0 = R() * W, y0 = R() * 760 + 40, sp = 1 + Math.floor(R() * 2), a = R() * Math.PI * 2, r = 0.8 + R() * 1.6;
    const x = (x0 + Math.cos(a) * 40 * sp * ph * 6.283 / 6.283 + W) % W, y = y0 + Math.sin(ph * Math.PI * 2 * sp + a) * 14;
    if (x > 1170 && x < 1830 && y > 110 && y < 510) continue;
    c.globalAlpha = 0.12 + 0.18 * (0.5 + 0.5 * Math.sin(ph * Math.PI * 2 * 2 + i)); c.beginPath(); c.arc(x, y, r, 0, Math.PI * 2); c.fill();
  }
  c.globalAlpha = 1;
  const S = 0.88, br = st.br * 2.2;
  const pose = { x: 772, y: 367 - br * 0.55, s: S, yaw: st.hp.yaw, pitch: st.hp.pitch, roll: st.hp.roll };
  const hs = { eye: st.eye, mouth: st.mouth, jaw: st.jaw, gx: -st.hp.yaw * 20, gy: st.hp.pitch * 10 };
  drawHead(c, pose, hs, "neck");
  drawBody(c, 774, 548, { br });
  drawHead(c, pose, hs, "head");
  c.drawImage(ART.desk, 0, 0);
  // 촬영 처리: 결, 테두리
  c.drawImage(ART.vig, 0, 0);
  const gi = Math.floor(t * 12) % 4;
  tileOver(c, ART.grains[gi], 0.16, "soft-light", (gi * 97) % 512, (gi * 211) % 512);
  c.restore();
  ctx.save(); ctx.drawImage(w, 0, 0); ctx.restore();
}

function interview(ctx, t) {
  ctx.save(); ctx.fillStyle = "#05070d"; ctx.fillRect(0, 0, W, H); ctx.restore();
}

window.NewsShots = { ready: prepare().then(() => true), anchor, interview, sheet, drawHead, anchorState };
})();
