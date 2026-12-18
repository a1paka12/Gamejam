// Builds Unity-ready OBJ pieces and packed textures from the decoded tevy rail track.
import fs from 'fs';
import { createRequire } from 'module';
const require = createRequire(import.meta.url);
const { PNG } = require('pngjs');

const [,, inDir, outDir] = process.argv;
fs.mkdirSync(outDir, { recursive: true });
const prims = JSON.parse(fs.readFileSync(inDir + '/mesh.json', 'utf8'));
const LENGTH = 10, RADIUS = 20, STEP = 0.5;

// triangle soup per material; s = distance along the track from the piece start (0..10)
const soups = prims.map((p) => {
  const tris = [];
  for (let i = 0; i < p.indices.length; i += 3) {
    tris.push([0, 1, 2].map((k) => { const j = p.indices[i + k]; const P = p.positions[j]; return { p: [P[0], P[1], P[2] + LENGTH], n: p.normals[j], uv: [p.uvs[j][0], 1 - p.uvs[j][1]] }; }));
  }
  return { material: p.material, tris };
});

const lerp = (a, b, t) => a.map((v, i) => v + (b[i] - v) * t);
const mix = (A, B, t) => { const n = lerp(A.n, B.n, t); const l = Math.hypot(...n) || 1; return { p: lerp(A.p, B.p, t), n: n.map((v) => v / l), uv: lerp(A.uv, B.uv, t) }; };

// clip a convex polygon to one side of the plane z = c (keep = +1 keeps z >= c, -1 keeps z <= c); winding is kept
function clip(poly, c, keep) {
  const out = [];
  for (let i = 0; i < poly.length; i++) {
    const A = poly[i], B = poly[(i + 1) % poly.length];
    const da = (A.p[2] - c) * keep, db = (B.p[2] - c) * keep;
    if (da >= 0) out.push(A);
    if ((da > 0 && db < 0) || (da < 0 && db > 0)) out.push(mix(A, B, da / (da - db)));
  }
  return out;
}
// only long triangles (the rails) need cutting to follow the bend; sleepers, clips and ballast rings are short enough as they are
function slice(tris) {
  const out = [];
  for (const t of tris) {
    const zs = t.map((v) => v.p[2]), lo = Math.min(...zs), hi = Math.max(...zs);
    if (hi - lo <= 0.75) { out.push(t); continue; }
    for (let c = Math.floor(lo / STEP) * STEP; c < hi; c += STEP) {
      const poly = clip(clip(t, c, 1), c + STEP, -1);
      for (let i = 1; i + 1 < poly.length; i++) {
        const tri = [poly[0], poly[i], poly[i + 1]];
        const e1 = tri[1].p.map((v, k) => v - tri[0].p[k]), e2 = tri[2].p.map((v, k) => v - tri[0].p[k]);
        const area = Math.hypot(e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0]);
        if (area > 1e-9) out.push(tri);
      }
    }
  }
  return out;
}

// bend toward -x (OBJ is right-handed; Unity flips x on import, so this is a right-hand turn in Unity)
function bend(v) {
  const s = v.p[2], th = s / RADIUS, cs = Math.cos(th), sn = Math.sin(th), l = v.p[0];
  return { p: [-RADIUS * (1 - cs) + l * cs, v.p[1], RADIUS * sn + l * sn], n: [v.n[0] * cs - v.n[2] * sn, v.n[1], v.n[0] * sn + v.n[2] * cs], uv: v.uv };
}

function writeObj(name, pieces) {
  const V = [], VT = [], VN = [], idx = { v: new Map(), vt: new Map(), vn: new Map() };
  const add = (map, list, arr, digits) => { const k = arr.map((x) => x.toFixed(digits)).join(' '); let i = map.get(k); if (i === undefined) { list.push(k); i = list.length; map.set(k, i); } return i; };
  let body = '', triCount = 0;
  for (const piece of pieces) {
    body += `usemtl ${piece.material}\n`;
    for (const t of piece.tris) {
      body += 'f ' + t.map((v) => `${add(idx.v, V, v.p, 5)}/${add(idx.vt, VT, v.uv, 5)}/${add(idx.vn, VN, v.n, 4)}`).join(' ') + '\n';
      triCount++;
    }
  }
  const text = `# Railway Track by tevy.dev, CC0 1.0. Rebuilt for Unity; units are meters.\nmtllib RailTrack.mtl\no ${name}\n` + V.map((s) => 'v ' + s).join('\n') + '\n' + VT.map((s) => 'vt ' + s).join('\n') + '\n' + VN.map((s) => 'vn ' + s).join('\n') + '\n' + body;
  fs.writeFileSync(`${outDir}/${name}.obj`, text);
  const xs = [], zs = []; for (const piece of pieces) for (const t of piece.tris) for (const v of t) { xs.push(v.p[0]); zs.push(v.p[2]); }
  console.log(name, 'tris', triCount, 'verts', V.length, 'x', Math.min(...xs).toFixed(3), Math.max(...xs).toFixed(3), 'z', Math.min(...zs).toFixed(3), Math.max(...zs).toFixed(3), 'bytes', text.length);
}

// Unity only splits an OBJ into materials when a .mtl names them
fs.writeFileSync(`${outDir}/RailTrack.mtl`, soups.map((s) => `newmtl ${s.material}\nKd 1 1 1\n`).join('\n'));
writeObj('RailTrack_Straight', soups);
writeObj('RailTrack_BranchCurve', soups.map((s) => ({ material: s.material, tris: slice(s.tris).map((t) => t.map(bend)) })));
const th = LENGTH / RADIUS;
console.log('curve end: x', (-RADIUS * (1 - Math.cos(th))).toFixed(4), 'z', (RADIUS * Math.sin(th)).toFixed(4), 'yaw deg', (th * 180 / Math.PI).toFixed(3));

// textures: color and normal as they are; ORM (G roughness, B metalness) -> URP metallic (RGB) + smoothness (A)
const names = { track: 'Sleepers', track_rail: 'Rail', track_ballast: 'Ballast' };
for (const [src, dst] of Object.entries(names)) {
  fs.copyFileSync(`${inDir}/${src}_color.png`, `${outDir}/RailTrack_${dst}_Color.png`);
  fs.copyFileSync(`${inDir}/${src}_normal.png`, `${outDir}/RailTrack_${dst}_Normal.png`);
  const orm = PNG.sync.read(fs.readFileSync(`${inDir}/${src}_orm.png`));
  const out = new PNG({ width: orm.width, height: orm.height });
  for (let i = 0; i < orm.data.length; i += 4) { const m = orm.data[i + 2]; out.data[i] = m; out.data[i + 1] = m; out.data[i + 2] = m; out.data[i + 3] = 255 - orm.data[i + 1]; }
  fs.writeFileSync(`${outDir}/RailTrack_${dst}_MetallicSmoothness.png`, PNG.sync.write(out));
}
