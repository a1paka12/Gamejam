// 프레임을 찍어 PNG 로 저장하고 ffmpeg 로 묶는다. 브라우저는 하나만 띄운다.
// 정지 그림: node render.mjs --still 2.8=../시안_1.png --still 7.6=../시안_2.png
// 움직임:   node render.mjs --from 0 --to 8 --out ../시안_0-8초.mp4 [--crf 24] [--freeze 7.2] [--poster ../시안_poster.jpg] [--frames <폴더>] [--keep]
//   --freeze 초: 그 뒤의 프레임은 그 순간의 그림으로 멈춘다(끝이 정지 그림으로 서게).
//   --query "hit=21~22시|21~22시": 4번 컷의 맞은 사례 갈래를 미리 볼 때만 쓴다(주소 뒤에 붙는다).
//   --posterAt 초: 포스터를 끝 프레임 대신 그 순간의 프레임으로 낸다.  --texts: 화면 글자 표를 찍는다.
// Playwright 는 build/crowd/site_src 에 깔린 것을 불러 쓴다(새로 설치하지 않는다).
import { createRequire } from "node:module";
import { execFileSync } from "node:child_process";
import http from "node:http";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const require = createRequire("/Users/kyuchan/Contest/ksponco-data-2026/build/crowd/site_src/package.json");
const { chromium } = require("playwright");
const FFMPEG = "/opt/homebrew/bin/ffmpeg";
const FPS = 30;

const args = process.argv.slice(2), opt = { still: [] };
for (let i = 0; i < args.length; i += 2) { const k = args[i].replace(/^--/, ""); if (k === "keep" || k === "texts") { opt[k] = true; i--; } else if (k === "still") opt.still.push(args[i + 1]); else opt[k] = args[i + 1]; }

// src 폴더만 내어 주는 작은 서버(바깥으로 나가는 요청은 없다)
const TYPES = { ".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8", ".json": "application/json", ".woff2": "font/woff2", ".ttf": "font/ttf", ".otf": "font/otf", ".png": "image/png" };
const server = http.createServer((req, res) => {
  const u = decodeURIComponent(new URL(req.url, "http://x").pathname), p = path.join(here, u === "/" ? "index.html" : u);
  if (!p.startsWith(here) || !fs.existsSync(p) || fs.statSync(p).isDirectory()) { res.statusCode = 404; return res.end(); }
  res.setHeader("Content-Type", TYPES[path.extname(p)] || "application/octet-stream"); fs.createReadStream(p).pipe(res);
});
await new Promise((r) => server.listen(0, "127.0.0.1", r));
const browser = await chromium.launch({ channel: "chrome" });
try {
  const ctx = await browser.newContext({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 1 });
  const page = await ctx.newPage();
  page.on("pageerror", (e) => { console.error("pageerror", String(e)); process.exitCode = 1; });
  await page.goto(`http://127.0.0.1:${server.address().port}/index.html?render=1&set=${opt.set || "start"}${opt.anchor ? "&anchor=" + opt.anchor : ""}`);
  const fontOK = await page.evaluate(() => window.ready);
  if (!fontOK) throw new Error("글꼴을 읽지 못했다.");
  if (opt.texts) console.log(JSON.stringify(await page.evaluate(() => window.screenTexts()), null, 1));
  const shot = async (t, file, type = "png") => {
    await page.evaluate((x) => window.render(x), t);
    await page.screenshot({ path: file, type, ...(type === "jpeg" ? { quality: 82 } : {}), clip: { x: 0, y: 0, width: 1920, height: 1080 } });
  };
  for (const s of opt.still) { const [t, f] = s.split("="); await shot(Number(t), path.resolve(f)); console.log("정지 그림", t + "초", path.resolve(f)); }
  if (opt.out) {
    const from = Number(opt.from || 0), to = Number(opt.to || 30), freeze = opt.freeze ? Number(opt.freeze) : Infinity;
    const dir = opt.frames ? path.resolve(opt.frames) : fs.mkdtempSync(path.join(os.tmpdir(), "olpark-frames-"));
    fs.mkdirSync(dir, { recursive: true });
    const n = Math.round((to - from) * FPS), started = Date.now();
    let frozen = null;
    for (let i = 0; i < n; i++) {
      const t = from + i / FPS, f = path.join(dir, String(i).padStart(5, "0") + ".png");
      if (t >= freeze && frozen) fs.copyFileSync(frozen, f);
      else { await shot(Math.min(t, freeze), f); if (t >= freeze) frozen = f; }
      if (i % 60 === 0) console.log(`프레임 ${i}/${n}`);
    }
    const sec = (Date.now() - started) / 1000;
    console.log(`프레임 ${n}장, ${sec.toFixed(1)}초 걸림(장당 ${((sec / n) * 1000).toFixed(0)}ms)`);
    const out = path.resolve(opt.out);
    execFileSync(FFMPEG, ["-y", "-loglevel", "error", "-framerate", String(FPS), "-i", path.join(dir, "%05d.png"), "-an", "-c:v", "libx264", "-preset", "slow", "-crf", String(opt.crf || 24), "-pix_fmt", "yuv420p", "-movflags", "+faststart", out]);
    console.log("영상", out, (fs.statSync(out).size / 1048576).toFixed(2) + "MB");
    if (opt.poster) { const pf = path.resolve(opt.poster); const pi = opt.posterAt ? Math.min(n - 1, Math.round((Number(opt.posterAt) - from) * FPS)) : n - 1; fs.copyFileSync(path.join(dir, String(pi).padStart(5, "0") + ".png"), pf + ".png"); execFileSync(FFMPEG, ["-y", "-loglevel", "error", "-i", pf + ".png", "-q:v", String(opt.posterq || 4), pf]); fs.unlinkSync(pf + ".png"); console.log("포스터", pf, (fs.statSync(pf).size / 1024).toFixed(0) + "KB"); }
    if (opt.keep || opt.frames) console.log("프레임 폴더", dir); else fs.rmSync(dir, { recursive: true, force: true });
  }
} finally {
  await browser.close(); server.close();
}
