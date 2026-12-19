// 개발용: 브라우저 하나로 여러 장을 찍는다.
// node dev.mjs "index.html?mode=sheet" out/x.png [t]  ...  (주소 파일 t 를 세 개씩 반복)
import { createRequire } from "node:module";
import http from "node:http";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
const here = path.dirname(fileURLToPath(import.meta.url));
const require = createRequire("/Users/kyuchan/Contest/ksponco-data-2026/build/crowd/site_src/package.json");
const { chromium } = require("playwright");
const TYPES = { ".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8", ".png": "image/png" };
const server = http.createServer((req, res) => {
  const u = decodeURIComponent(new URL(req.url, "http://x").pathname), p = path.join(here, u === "/" ? "index.html" : u);
  if (!p.startsWith(here) || !fs.existsSync(p) || fs.statSync(p).isDirectory()) { res.statusCode = 404; return res.end(); }
  res.setHeader("Content-Type", TYPES[path.extname(p)] || "application/octet-stream"); fs.createReadStream(p).pipe(res);
});
await new Promise((r) => server.listen(0, "127.0.0.1", r));
const browser = await chromium.launch({ channel: "chrome" });
const a = process.argv.slice(2);
try {
  const page = await (await browser.newContext({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 1 })).newPage();
  page.on("pageerror", (e) => { console.error("pageerror", String(e)); process.exitCode = 1; });
  page.on("console", (m) => console.log("console:", m.text()));
  let lastUrl = null;
  for (let i = 0; i < a.length; i += 3) {
    const url = a[i], file = a[i + 1], t = Number(a[i + 2] || 0);
    if (url !== lastUrl) { await page.goto(`http://127.0.0.1:${server.address().port}/${url}${url.includes("?") ? "&" : "?"}render=1`); await page.evaluate(() => window.ready); lastUrl = url; }
    const t0 = Date.now();
    await page.evaluate((x) => window.render(x), t);
    const ms = Date.now() - t0;
    await page.screenshot({ path: path.resolve(file), clip: { x: 0, y: 0, width: 1920, height: 1080 } });
    console.log(file, t, ms + "ms");
  }
} finally { await browser.close(); server.close(); }
