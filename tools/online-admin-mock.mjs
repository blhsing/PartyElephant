// A small stand-in for the Party Elephant Online admin API (docs/ONLINE_CONTRACT.md "Admin"), so the admin UI
// (src/PartyElephant.Online/wwwroot-admin/) can be built and tested before the real service lands. No dependencies.
//   node tools/online-admin-mock.mjs [port]          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
//   then open http://127.0.0.1:<port>/PartyElephant/admin/
// Accounts: 902216 (or admin.test@tmc.example) / "admin" is the admin; 100001 / "player" is a plain player; "slow" as the
// account answers like a down DirectoryLookup (503); five wrong passwords in a row are throttled (429).
//
// Response shapes the UI codes against (the contract names the routes; these are the payloads, keep the real API in step):
//   POST /api/online/auth/signin {account,password} -> 200 {ok,employeeId,name} + cookie pe_auth
//                                                      401 {ok:false,error:'badCredentials'} | 429 {ok:false,error:'throttled',retryAfter}
//                                                      503 {ok:false,error:'directoryDown'}
//   GET  /api/online/auth/me      -> 200 {ok:true,employeeId,name,admin} | 401 {ok:false}
//   POST /api/online/auth/signout -> 200 {ok:true}
//   Admin routes: 401 when not signed in, 403 {ok:false,error:'notAdmin'} for a non-admin. Non-GET needs X-PE: 1 (else 400).
//   GET  /api/online/admin/state -> {now, rotation, idle, minigames:[id], index, minigame, phase, secondsLeft, minPlayers,
//          players:[{employeeId,name,ping,status:'connected'|'late'|'spectating'|'disconnected'}], bots:[{name,skill}],
//          standings:[{place,name,employeeId|null,isBot,gone,points,rounds}]}
//        phase: Lobby | Practice | Countdown | Playing | RoundResults | Podium (Core Phase names); idle: lobby with no human.
//   GET  /api/online/admin/settings -> {minPlayers,practiceCapSeconds,podiumSeconds,idleGraceSeconds,minigames:[id],rallyLaps,
//          writerEnabled,voiceEnabled, known:[{id,nameEn,nameZh}]}
//   PUT  /api/online/admin/settings (same fields, known ignored) -> {ok:true,settings} | 400 {ok:false,errors:{field:'range'|'empty'}}
//   POST /api/online/admin/skip | /reset -> {ok:true};  POST /api/online/admin/ban {employeeId,on} -> {ok:true,banned}
//   GET  /api/online/admin/players?q= -> {players:[{employeeId,name,lastSeen,rounds,banned}]}
//   GET  /api/online/admin/players/{id} -> {employeeId,name,banned,lastSeen,prefs:{avatar,car,paint,talent,lang,gfx,voiceMute},
//          perGame:[{game,rounds,wins,avgPlace,points}], rounds:[{game,place,of,points,date,source:'online'|'party'}],
//          rotations:[{rotation,date,place,of,points}]}  (404 {ok:false} when unknown)
//   GET  /api/online/admin/health -> {checks:{directory|tts|writer|tunnel:{state:'ok'|'degraded'|'down'|'disabled',ms,detail,checkedAt}}}
//   GET  /api/online/admin/export.csv -> text/csv (date,source,rotation,game,employeeId,name,place,of,points)
// Test hooks (mock only): GET /__mock/log (the admin calls received), POST /__mock/reset.
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.join(here, '..', 'src', 'PartyElephant.Online', 'wwwroot-admin');
const port = Number(process.argv[2] || process.env.PORT || 18131);
const BASE = '/PartyElephant';
const ADMINS = ['902216'];

const KNOWN = [
  { id: 'rally', nameEn: 'Jingle Rally', nameZh: '叮噹飆車' },
  { id: 'pop', nameEn: 'Jingle Pop', nameZh: '叮噹爆爆樂' },
  { id: 'sizzle', nameEn: 'Sizzle Cube', nameZh: '滋滋骰子牛' },
  { id: 'glide', nameEn: 'Glide Academy', nameZh: '滑翔學園' },
  { id: 'trapdoor', nameEn: 'Trapdoor Twirl', nameZh: '陷阱轉轉樂' },
  { id: 'bumper', nameEn: 'Bumper Bash', nameZh: '碰碰大亂鬥' },
];
const ACCOUNTS = [
  { employeeId: '902216', mail: 'admin.test@tmc.example', name: '測試管理員 Admin Tester', password: 'admin' },
  { employeeId: '100001', mail: 'amy.lin@tmc.example', name: '林雅美 Amy Lin', password: 'player' },
];
const PEOPLE = [
  ['100001', '林雅美 Amy Lin'], ['100002', '陳志豪 Howard Chen'], ['100003', '王怡君 Iris Wang'], ['100004', '張家豪 Jack Chang'],
  ['100005', '李佩珊 Peggy Lee'], ['100006', '黃冠宇 Kevin Huang'], ['100007', '吳淑芬 Sophie Wu'], ['100008', '劉建宏 Leo Liu'],
  ['100009', '蔡宜蓁 Yvonne Tsai'], ['100010', '楊承翰 Henry Yang'], ['100011', '許雅婷 Tina Hsu'], ['100012', '鄭宇軒 Eric Cheng'],
];

let state, settings, log, sessions, fails, banned, people;
function reset() {
  settings = { minPlayers: 8, practiceCapSeconds: 60, podiumSeconds: 20, idleGraceSeconds: 15, minigames: ['rally', 'pop', 'sizzle'],
    rallyLaps: 3, writerEnabled: false, voiceEnabled: true };
  log = []; sessions = new Map(); fails = new Map(); banned = new Set(['100012']);
  people = PEOPLE.map(([employeeId, name], i) => ({ employeeId, name, rounds: 4 + ((i * 7) % 23), lastSeen: new Date(Date.now() - i * 3600e3 * 5).toISOString() }));
  state = { rotation: 12, index: 1, phase: 'Playing', left: 74, idle: false, standings: null };
}
reset();

const PHASES = [['Practice', 30], ['Countdown', 4], ['Playing', 90], ['RoundResults', 10]];
function tick() {
  if (state.idle) return;
  state.left -= 1;
  if (state.left > 0) return;
  if (state.phase === 'Podium' || state.phase === 'Lobby') { startRotation(); return; }
  const i = PHASES.findIndex(([p]) => p === state.phase);
  if (i < PHASES.length - 1) { [state.phase, state.left] = PHASES[i + 1]; if (state.phase === 'Practice') state.left = Math.min(state.left, settings.practiceCapSeconds); return; }
  nextGame();
}
function nextGame() {
  if (state.index + 1 >= settings.minigames.length) { state.phase = 'Podium'; state.left = settings.podiumSeconds; return; }
  state.index++; state.phase = 'Practice'; state.left = Math.min(30, settings.practiceCapSeconds) || 1;
}
function startRotation() { state.rotation++; state.index = 0; state.phase = 'Practice'; state.left = Math.min(30, settings.practiceCapSeconds) || 1; }
setInterval(tick, 1000).unref();

function liveState() {
  const st = ['connected', 'connected', 'connected', 'late', 'connected', 'spectating', 'connected', 'disconnected', 'connected'];
  const humans = state.idle ? [] : people.slice(0, 9).filter((p) => !banned.has(p.employeeId)).map((p, i) => ({
    employeeId: p.employeeId, name: p.name, ping: [32, 58, 141, 77, 260, 45, 95, 0, 512][i] + ((Date.now() / 1000 | 0) % 7), status: st[i],
  }));
  const playing = humans.filter((p) => p.status === 'connected' || p.status === 'late').length;
  const bots = state.idle ? [] : Array.from({ length: Math.max(0, settings.minPlayers - playing) }, (_, i) => ({ name: ['Elfie', 'Rudy', 'Tinsel', 'Nutmeg', 'Holly', 'Sprout', 'Jingles', 'Pip'][i % 8] + ' (bot)', skill: 'Easy' }));
  const standings = state.idle ? [] : [
    ...humans.filter((p) => p.status !== 'spectating').map((p, i) => ({ name: p.name, employeeId: p.employeeId, isBot: false, gone: p.status === 'disconnected', points: 30 - i * 3, rounds: state.index + 1 })),
    ...bots.slice(0, 2).map((b, i) => ({ name: b.name, employeeId: null, isBot: true, gone: false, points: 8 - i * 4, rounds: state.index + 1 })),
  ].sort((a, b) => b.points - a.points).map((r, i) => ({ place: i + 1, ...r }));
  return {
    now: new Date().toISOString(), rotation: state.rotation, idle: state.idle, minigames: settings.minigames, index: state.idle ? -1 : state.index,
    minigame: state.idle || state.phase === 'Podium' ? null : settings.minigames[state.index], phase: state.idle ? 'Lobby' : state.phase,
    secondsLeft: state.idle ? null : state.left, minPlayers: settings.minPlayers, players: humans, bots, standings,
  };
}

function profile(id) {
  const p = people.find((x) => x.employeeId === id) || (ACCOUNTS.find((a) => a.employeeId === id) && { employeeId: id, name: ACCOUNTS.find((a) => a.employeeId === id).name, rounds: 3, lastSeen: new Date().toISOString() });
  if (!p) return null;
  const n = Number(id.slice(-2));
  const rounds = Array.from({ length: Math.min(p.rounds, 14) }, (_, i) => {
    const game = KNOWN[(i + n) % 4].id;
    return { game, place: 1 + ((i * 3 + n) % 8), of: 8, points: 10 - ((i * 3 + n) % 8), date: new Date(Date.now() - i * 1800e3).toISOString(), source: i % 5 === 4 ? 'party' : 'online' };
  });
  const perGame = KNOWN.map((g) => {
    const r = rounds.filter((x) => x.game === g.id);
    return { game: g.id, rounds: r.length, wins: r.filter((x) => x.place === 1).length, avgPlace: r.length ? r.reduce((s, x) => s + x.place, 0) / r.length : null, points: r.reduce((s, x) => s + x.points, 0) };
  }).filter((g) => g.rounds);
  const rotations = Array.from({ length: 3 }, (_, i) => ({ rotation: 11 - i * 2, date: new Date(Date.now() - (i + 1) * 3 * 3600e3).toISOString(), place: 1 + ((n + i) % 9), of: 9, points: 40 - i * 7 }));
  return { employeeId: p.employeeId, name: p.name, banned: banned.has(p.employeeId), lastSeen: p.lastSeen,
    prefs: { avatar: 'elephant-' + (n % 6), car: 'sleigh', paint: '#F2364B', talent: n % 3, lang: n % 2 ? 'zh-TW' : 'en', gfx: ['Low', 'Standard', 'High'][n % 3], voiceMute: n % 4 === 0 },
    perGame, rounds, rotations };
}

function health() {
  const at = new Date().toISOString();
  return { checks: {
    directory: { state: 'ok', ms: 38, detail: 'verify 200', checkedAt: at },
    tts: { state: 'degraded', ms: 1840, detail: 'aiml03 slow; named lines fall back', checkedAt: at },
    writer: settings.writerEnabled ? { state: 'ok', ms: 920, detail: 'gpt writer', checkedAt: at } : { state: 'disabled', ms: null, detail: 'off in settings', checkedAt: at },
    tunnel: { state: 'down', ms: null, detail: 'relay not connected', checkedAt: at },
  } };
}

function validate(s) {
  const errors = {};
  const rng = (k, lo, hi) => { if (typeof s[k] !== 'number' || !Number.isFinite(s[k]) || s[k] < lo || s[k] > hi) errors[k] = 'range'; };
  rng('minPlayers', 0, 16); rng('practiceCapSeconds', 0, 600); rng('podiumSeconds', 1, 600); rng('idleGraceSeconds', 0, 600); rng('rallyLaps', 1, 9);
  if (!Array.isArray(s.minigames) || !s.minigames.filter((g) => KNOWN.some((k) => k.id === g)).length) errors.minigames = 'empty';
  return errors;
}

const send = (res, code, body, headers = {}) => {
  res.writeHead(code, { 'content-type': 'application/json; charset=utf-8', 'cache-control': 'no-store', ...headers });
  res.end(JSON.stringify(body));
};
const readBody = (req) => new Promise((r) => { let b = ''; req.on('data', (c) => (b += c)); req.on('end', () => { try { r(b ? JSON.parse(b) : {}); } catch { r(null); } }); });
const cookieOf = (req) => (/(?:^|;\s*)pe_auth=([^;]+)/.exec(req.headers.cookie || '') || [])[1];
const MIME = { '.html': 'text/html; charset=utf-8', '.css': 'text/css; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.json': 'application/json', '.woff2': 'font/woff2', '.svg': 'image/svg+xml', '.txt': 'text/plain; charset=utf-8', '.png': 'image/png', '.ico': 'image/x-icon' };

const server = http.createServer(async (req, res) => {
  const url = new URL(req.url, 'http://x');
  const p = url.pathname;
  if (p === '/__mock/log') return send(res, 200, log);
  if (p === '/__mock/reset' && req.method === 'POST') { reset(); return send(res, 200, { ok: true }); }
  if (p === '/__mock/idle' && req.method === 'POST') { state.idle = url.searchParams.get('on') !== '0'; return send(res, 200, { ok: true }); }
  if (p === BASE + '/admin') { res.writeHead(301, { location: BASE + '/admin/' }); return res.end(); }
  if (p.startsWith(BASE + '/admin/')) {
    const rel = decodeURIComponent(p.slice((BASE + '/admin/').length)) || 'index.html';
    const file = path.resolve(root, rel);
    if (!file.startsWith(root) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) { res.writeHead(404); return res.end('not found'); }
    res.writeHead(200, { 'content-type': MIME[path.extname(file)] || 'application/octet-stream', 'cache-control': 'no-cache' });
    return fs.createReadStream(file).pipe(res);
  }
  if (!p.startsWith(BASE + '/api/online/')) { res.writeHead(404); return res.end('not found'); }
  const api = p.slice((BASE + '/api/online/').length);
  if (req.method !== 'GET' && req.headers['x-pe'] !== '1') return send(res, 400, { ok: false, error: 'missingHeader' });
  const who = sessions.get(cookieOf(req));

  if (api === 'auth/signin' && req.method === 'POST') {
    const b = await readBody(req) || {};
    const acct = String(b.account || '').trim().toLowerCase();
    if (acct === 'slow') return send(res, 503, { ok: false, error: 'directoryDown' });
    const f = fails.get(acct) || 0;
    if (f >= 5) return send(res, 429, { ok: false, error: 'throttled', retryAfter: 60 });
    const a = ACCOUNTS.find((x) => x.employeeId === acct || x.mail === acct);
    if (!a || a.password !== b.password) { fails.set(acct, f + 1); return send(res, 401, { ok: false, error: 'badCredentials' }); }
    fails.delete(acct);
    const tok = crypto.randomBytes(16).toString('hex');
    sessions.set(tok, a);
    return send(res, 200, { ok: true, employeeId: a.employeeId, name: a.name }, { 'set-cookie': `pe_auth=${tok}; Path=${BASE}; HttpOnly; SameSite=Lax; Max-Age=${60 * 86400}` });
  }
  if (api === 'auth/me') return who ? send(res, 200, { ok: true, employeeId: who.employeeId, name: who.name, admin: ADMINS.includes(who.employeeId) }) : send(res, 401, { ok: false });
  if (api === 'auth/signout' && req.method === 'POST') { sessions.delete(cookieOf(req)); return send(res, 200, { ok: true }, { 'set-cookie': `pe_auth=; Path=${BASE}; Max-Age=0` }); }
  if (api === 'config') return send(res, 200, { tmcAuth: true, minigames: settings.minigames, voice: true });

  if (!api.startsWith('admin/')) return send(res, 404, { ok: false });
  if (!who) return send(res, 401, { ok: false, error: 'signIn' });
  if (!ADMINS.includes(who.employeeId)) return send(res, 403, { ok: false, error: 'notAdmin' });
  const a = api.slice(6);
  if (req.method !== 'GET' || a.startsWith('players')) log.push({ method: req.method, path: a, t: Date.now() });
  if (a === 'state') return send(res, 200, liveState());
  if (a === 'settings' && req.method === 'GET') return send(res, 200, { ...settings, known: KNOWN });
  if (a === 'settings' && req.method === 'PUT') {
    const b = await readBody(req);
    if (!b) return send(res, 400, { ok: false, error: 'badJson' });
    const next = { ...settings };
    for (const k of Object.keys(settings)) if (k in b) next[k] = b[k];
    const errors = validate(next);
    if (Object.keys(errors).length) return send(res, 400, { ok: false, errors });
    settings = next; log[log.length - 1].body = b;
    if (state.index >= settings.minigames.length) state.index = settings.minigames.length - 1;
    return send(res, 200, { ok: true, settings: { ...settings, known: KNOWN } });
  }
  if (a === 'skip' && req.method === 'POST') { if (state.phase === 'Podium') startRotation(); else nextGame(); return send(res, 200, { ok: true }); }
  if (a === 'reset' && req.method === 'POST') { state.rotation++; state.index = 0; state.phase = 'Practice'; state.left = 30; return send(res, 200, { ok: true }); }
  if (a === 'ban' && req.method === 'POST') {
    const b = await readBody(req) || {};
    if (!profile(String(b.employeeId))) return send(res, 404, { ok: false });
    if (b.on) banned.add(String(b.employeeId)); else banned.delete(String(b.employeeId));
    log[log.length - 1].body = b;
    return send(res, 200, { ok: true, banned: !!b.on });
  }
  if (a === 'players') {
    const q = (url.searchParams.get('q') || '').trim().toLowerCase();
    const list = people.filter((x) => !q || x.employeeId.includes(q) || x.name.toLowerCase().includes(q)).map((x) => ({ ...x, banned: banned.has(x.employeeId) }));
    return send(res, 200, { players: list });
  }
  if (a.startsWith('players/')) { const pr = profile(decodeURIComponent(a.slice(8))); return pr ? send(res, 200, pr) : send(res, 404, { ok: false }); }
  if (a === 'health') return send(res, 200, health());
  if (a === 'export.csv') {
    const rows = ['date,source,rotation,game,employeeId,name,place,of,points'];
    for (const x of people.slice(0, 6)) for (const r of profile(x.employeeId).rounds.slice(0, 3)) rows.push([r.date, r.source, 11, r.game, x.employeeId, '"' + x.name + '"', r.place, r.of, r.points].join(','));
    res.writeHead(200, { 'content-type': 'text/csv; charset=utf-8', 'content-disposition': 'attachment; filename="partyelephant-history.csv"' });
    return res.end('﻿' + rows.join('\r\n') + '\r\n');
  }
  return send(res, 404, { ok: false });
});
server.listen(port, '127.0.0.1', () => console.log(`online-admin-mock listening on http://127.0.0.1:${port}${BASE}/admin/`));
