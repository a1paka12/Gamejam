// 인간 실격(GAME JAM'26) 채점 중계 서버.
// 게임은 system/user 글만 보내고, 키는 이 서버만 갖는다. 모델과 출력 길이는 서버가 정한다.
// 의존성 없음(Node 22). 요청 본문은 저장하지 않는다.
import http from 'node:http';
import crypto from 'node:crypto';

const KEY = process.env.ANTHROPIC_API_KEY || '';
const CLIENT_TOKEN = process.env.CLIENT_TOKEN || '';
const PORT = Number(process.env.PORT || 8791);
const MODEL = process.env.MODEL || 'claude-haiku-5-5';
const MAX_TOKENS = Number(process.env.MAX_TOKENS || 300);
const PER_IP_MIN = Number(process.env.PER_IP_MIN || 60);
const PER_IP_DAY = Number(process.env.PER_IP_DAY || 3000);
const GLOBAL_DAY = Number(process.env.GLOBAL_DAY || 8000);
const MAX_BODY = 48 * 1024;
const MAX_SYSTEM = 24000;
const MAX_USER = 6000;
const UPSTREAM_TIMEOUT_MS = 25000;

if (!KEY || !CLIENT_TOKEN) {
  console.error('ANTHROPIC_API_KEY 또는 CLIENT_TOKEN이 없습니다.');
  process.exit(1);
}

let day = today();
let globalCount = 0;
const perDay = new Map();   // ip -> count
const perMin = new Map();   // ip -> [timestamps]

function today() { return new Date().toISOString().slice(0, 10); }

function rollDay() {
  const d = today();
  if (d !== day) { day = d; globalCount = 0; perDay.clear(); perMin.clear(); }
}

function clientIp(req) {
  const xff = String(req.headers['x-forwarded-for'] || '').split(',').map(s => s.trim()).filter(Boolean);
  return xff.length ? xff[xff.length - 1] : (req.socket.remoteAddress || '?');
}

function ipTag(ip) { return crypto.createHash('sha256').update(ip).digest('hex').slice(0, 8); }

function tokenOk(got) {
  const a = Buffer.from(String(got || ''));
  const b = Buffer.from(CLIENT_TOKEN);
  return a.length === b.length && crypto.timingSafeEqual(a, b);
}

function send(res, status, obj) {
  const body = JSON.stringify(obj);
  res.writeHead(status, { 'content-type': 'application/json; charset=utf-8', 'cache-control': 'no-store' });
  res.end(body);
}

function fail(res, status, type, message) {
  send(res, status, { type: 'error', error: { type, message } });
}

function readBody(req) {
  return new Promise((resolve, reject) => {
    let size = 0; const chunks = [];
    req.on('data', c => {
      size += c.length;
      if (size > MAX_BODY) { reject(new Error('too_large')); req.destroy(); return; }
      chunks.push(c);
    });
    req.on('end', () => resolve(Buffer.concat(chunks).toString('utf8')));
    req.on('error', reject);
  });
}

function allow(ip) {
  rollDay();
  if (globalCount >= GLOBAL_DAY) return 'global_day';
  if ((perDay.get(ip) || 0) >= PER_IP_DAY) return 'ip_day';
  const now = Date.now();
  const recent = (perMin.get(ip) || []).filter(t => now - t < 60000);
  if (recent.length >= PER_IP_MIN) { perMin.set(ip, recent); return 'ip_min'; }
  recent.push(now); perMin.set(ip, recent);
  perDay.set(ip, (perDay.get(ip) || 0) + 1);
  globalCount++;
  return null;
}

const server = http.createServer(async (req, res) => {
  const started = Date.now();
  const ip = clientIp(req);
  try {
    if (req.method === 'GET' && req.url === '/health') {
      rollDay();
      return send(res, 200, { ok: true, day, used: globalCount, limit: GLOBAL_DAY });
    }
    if (req.method !== 'POST' || req.url !== '/v1/judge') return fail(res, 404, 'not_found', 'not found');
    if (!tokenOk(req.headers['x-client'])) return fail(res, 401, 'unauthorized', 'bad client');

    let data;
    try { data = JSON.parse(await readBody(req)); }
    catch (e) { return fail(res, e.message === 'too_large' ? 413 : 400, 'invalid_request', 'bad body'); }
    const system = typeof data.system === 'string' ? data.system : '';
    const user = typeof data.user === 'string' ? data.user : '';
    if (!user || user.length > MAX_USER || system.length > MAX_SYSTEM)
      return fail(res, 400, 'invalid_request', 'bad fields');

    const blocked = allow(ip);
    if (blocked) {
      console.log(`${new Date().toISOString()} ${ipTag(ip)} 429 ${blocked}`);
      return fail(res, 429, 'rate_limit', blocked);
    }

    const ctrl = new AbortController();
    const timer = setTimeout(() => ctrl.abort(), UPSTREAM_TIMEOUT_MS);
    let up, text;
    try {
      up = await fetch('https://api.anthropic.com/v1/messages', {
        method: 'POST',
        signal: ctrl.signal,
        headers: { 'content-type': 'application/json', 'x-api-key': KEY, 'anthropic-version': '2023-06-01' },
        body: JSON.stringify({
          model: MODEL,
          max_tokens: MAX_TOKENS,
          system,
          messages: [{ role: 'user', content: user }],
          thinking: { type: 'disabled' },
        }),
      });
      text = await up.text();
    } finally { clearTimeout(timer); }

    let usage = '';
    try { const j = JSON.parse(text); if (j.usage) usage = `in=${j.usage.input_tokens} out=${j.usage.output_tokens}`; } catch { /* 그대로 넘긴다 */ }
    console.log(`${new Date().toISOString()} ${ipTag(ip)} ${up.status} ${usage} ${Date.now() - started}ms n=${globalCount}`);
    res.writeHead(up.status, { 'content-type': 'application/json; charset=utf-8', 'cache-control': 'no-store' });
    res.end(text);
  } catch (e) {
    console.log(`${new Date().toISOString()} ${ipTag(ip)} 502 ${e.name}`);
    if (!res.headersSent) fail(res, 502, 'upstream_error', e.name === 'AbortError' ? 'timeout' : 'upstream');
    else res.end();
  }
});

server.requestTimeout = 40000;
server.listen(PORT, '127.0.0.1', () => console.log(`gamejam-proxy 127.0.0.1:${PORT} model=${MODEL}`));
