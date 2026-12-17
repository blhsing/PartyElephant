// Dev harness: a stub of the Party Elephant Online service (docs/ONLINE_CONTRACT.md) for the phone page's online mode, no .NET needed.
//   node web/test/online-stub.mjs [port=47830] [--no-tmc] [--no-voice]
// Serves web/play under /PartyElephant/ (as the intranet IIS app does), the HTTP API under /PartyElephant/api/online/ (config, auth with
// the X-PE header and the pe_auth cookie, prefs, speech clips) and the phone WebSocket at /PartyElephant/online/ws (a bare-protocol mini
// game: hello → welcome, setName / setAvatar → registered, watch). The test drives it through /__stub/*:
//   GET  /__stub/log                 everything the phones did (requests, hello, ws urls, messages, prefs saves)
//   POST /__stub/state  {phase, ...} push a `state` to every phone (merged into the current one; players[] replaces the roster)
//   POST /__stub/send   {...}        send a raw message (e.g. {t:'say', seat:'pbp', clip:'c1', text:'…', ms:1500}) to every phone
//   POST /__stub/reset               forget sessions, prefs and the log
// Accounts: 902216 / "pw" (Ben Hsing, prefs preset: avatar m-cool-02, lang en, car gingersnap, paint 7, talent iceRink); ada / "pw" (Ada Lin,
// no prefs). Five wrong passwords → 429 with retryAfter 300.
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const play = path.resolve(here, '..', 'play');
const args = process.argv.slice(2);
const port = Number(args.find((a) => /^\d+$/.test(a))) || 47830;
const TMC = !args.includes('--no-tmc'), VOICE = !args.includes('--no-voice');
const BASE = '/PartyElephant/';
const TYPES = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.json': 'application/json', '.css': 'text/css', '.glb': 'model/gltf-binary',
  '.jpg': 'image/jpeg', '.png': 'image/png', '.webp': 'image/webp', '.woff2': 'font/woff2', '.svg': 'image/svg+xml', '.m4a': 'audio/mp4', '.mp3': 'audio/mpeg',
  '.bin': 'application/octet-stream' };   // the 3D avatars and clips (sizzle3d/), the podium's avatars

const USERS = { '902216': { name: 'Ben Hsing', pw: 'pw' }, ada: { id: '900123', name: 'Ada Lin', pw: 'pw' } };
let log, sessions, prefs, fails, phones, game;
function reset() {
  log = { requests: [], hellos: [], wsUrls: [], msgs: [], prefsPuts: [], signins: [] };
  sessions = new Map();     // token → employeeId
  prefs = new Map([['902216', { avatar: 'm-cool-02', car: 'gingersnap', paint: 7, talent: 'iceRink', lang: 'en', gfx: 'low', voiceMute: false }]]);
  fails = 0;
  phones = new Set();
  game = { nextId: 1, players: [], state: { phase: 'lobby', round: 0, rounds: 3, minigame: null, phaseEndsIn: null, minigameOrder: ['rally', 'pop', 'sizzle'] } };
}
reset();

// ---------------------------------------------------------------- a short beep as a WAV (served as the .ogg clip: decodeAudioData sniffs)
function beep(ms = 300) {
  const rate = 16000, n = Math.round(rate * ms / 1000), b = Buffer.alloc(44 + n * 2);
  b.write('RIFF', 0); b.writeUInt32LE(36 + n * 2, 4); b.write('WAVEfmt ', 8); b.writeUInt32LE(16, 16); b.writeUInt16LE(1, 20); b.writeUInt16LE(1, 22);
  b.writeUInt32LE(rate, 24); b.writeUInt32LE(rate * 2, 28); b.writeUInt16LE(2, 32); b.writeUInt16LE(16, 34); b.write('data', 36); b.writeUInt32LE(n * 2, 40);
  for (let i = 0; i < n; i++) b.writeInt16LE(Math.round(Math.sin(i / rate * 2 * Math.PI * 660) * 6000), 44 + i * 2);
  return b;
}
const BEEP = beep();

// ---------------------------------------------------------------- HTTP
const json = (res, code, obj, headers = {}) => { const b = Buffer.from(JSON.stringify(obj)); res.writeHead(code, { 'Content-Type': 'application/json', 'Content-Length': b.length, 'Cache-Control': 'no-store', ...headers }); res.end(b); };
const cookieOf = (req) => (/(?:^|;\s*)pe_auth=([^;]+)/.exec(req.headers.cookie || '') || [])[1] || null;
const userOf = (req, token) => { const tk = token || cookieOf(req); return tk && sessions.has(tk) ? sessions.get(tk) : null; };
const body = (req) => new Promise((ok) => { let s = ''; req.on('data', (d) => { s += d; }); req.on('end', () => { try { ok(s ? JSON.parse(s) : {}); } catch { ok(null); } }); });

async function api(req, res, p) {
  if (req.method !== 'GET' && req.headers['x-pe'] !== '1') return json(res, 400, { ok: false, reason: 'xpe' });
  if (p === 'config') return json(res, 200, { tmcAuth: TMC, minigames: game.state.minigameOrder, voice: VOICE });
  if (p === 'auth/signin' && req.method === 'POST') {
    const b = await body(req) || {};
    log.signins.push({ account: b.account, hasPassword: !!b.password });
    if (fails >= 5) return json(res, 429, { ok: false, error: 'throttled' }, { 'Retry-After': '300' });
    const acct = String(b.account || '').trim().toLowerCase().replace(/@tmcnet\.com\.tw$/, '');
    const u = USERS[acct];
    if (!u || u.pw !== b.password) { fails++; return json(res, 401, { ok: false, error: 'wrongPassword' }); }
    const id = u.id || acct, token = 'tok-' + id + '-' + crypto.randomBytes(4).toString('hex');
    sessions.set(token, id);
    return json(res, 200, { ok: true, employeeId: id, name: u.name, token }, { 'Set-Cookie': `pe_auth=${token}; Path=/PartyElephant; HttpOnly; SameSite=Lax; Max-Age=5184000` });
  }
  if (p === 'auth/me') {
    const id = userOf(req);
    if (!id) return json(res, 200, { ok: true, signedIn: false });
    const u = Object.entries(USERS).find(([k, v]) => (v.id || k) === id)[1];
    return json(res, 200, { ok: true, signedIn: true, employeeId: id, name: u.name, admin: id === '902216', prefs: prefs.get(id) || {}, token: cookieOf(req) });
  }
  if (p === 'auth/signout' && req.method === 'POST') { const tk = cookieOf(req); if (tk) sessions.delete(tk); return json(res, 200, { ok: true }, { 'Set-Cookie': 'pe_auth=; Path=/PartyElephant; Max-Age=0' }); }
  if (p === 'me/prefs') {
    const id = userOf(req);
    if (!id) return json(res, 401, { ok: false });
    if (req.method === 'PUT') { const b = await body(req); log.prefsPuts.push({ id, prefs: b }); prefs.set(id, { ...(prefs.get(id) || {}), ...b }); return json(res, 200, { ok: true }); }
    return json(res, 200, prefs.get(id) || {});
  }
  const sp = /^speech\/([\w-]+)\.ogg$/.exec(p);
  if (sp) { res.writeHead(200, { 'Content-Type': 'audio/ogg', 'Content-Length': BEEP.length }); res.end(BEEP); return; }
  return json(res, 404, { ok: false });
}

async function control(req, res, p) {
  if (p === 'log') return json(res, 200, { ...log, players: game.players, state: game.state });
  if (p === 'reset') { phones.forEach((ph) => ph.sock.destroy()); reset(); return json(res, 200, { ok: true }); }
  const b = await body(req) || {};
  if (p === 'state') {
    if (b.players) { game.players = b.players; delete b.players; }
    Object.assign(game.state, b);
    phones.forEach(pushState);
    return json(res, 200, { ok: true });
  }
  if (p === 'send') { phones.forEach((ph) => ph.send(b)); return json(res, 200, { ok: true, phones: phones.size }); }
  return json(res, 404, {});
}

const server = http.createServer(async (req, res) => {
  const url = new URL(req.url, 'http://x');
  log.requests.push(req.method + ' ' + url.pathname + url.search);
  if (url.pathname.startsWith('/__stub/')) return control(req, res, url.pathname.slice(8));
  if (url.pathname.startsWith(BASE + 'api/online/')) return api(req, res, url.pathname.slice(BASE.length + 11));
  if (url.pathname === '/PartyElephant') { res.writeHead(301, { Location: BASE }); res.end(); return; }
  if (!url.pathname.startsWith(BASE)) { res.writeHead(404); res.end(); return; }
  let rel = decodeURIComponent(url.pathname.slice(BASE.length)) || 'index.html';
  if (rel.endsWith('/')) rel += 'index.html';
  // online mode's game audio: web/online-audio at play/audio/online/ (as the service publish and the Azure deploy place it)
  const onlineAudio = path.resolve(play, '..', 'online-audio');
  const file = rel.startsWith('audio/online/') ? path.join(onlineAudio, rel.slice(13)) : path.join(play, rel);
  if (!(file.startsWith(play) || file.startsWith(onlineAudio)) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) { res.writeHead(404); res.end(); return; }
  const type = TYPES[path.extname(file).toLowerCase()];
  if (!type) { res.writeHead(404); res.end(); return; }
  const b = fs.readFileSync(file);
  res.writeHead(200, { 'Content-Type': type, 'Content-Length': b.length, 'Cache-Control': 'no-cache' });
  res.end(b);
});

// ---------------------------------------------------------------- WebSocket (RFC 6455, text frames only)
function wsFrame(text, opcode = 1, code) {
  let payload = Buffer.from(text || '');
  if (opcode === 8 && code) { const c = Buffer.alloc(2); c.writeUInt16BE(code); payload = Buffer.concat([c, payload]); }
  const len = payload.length;
  const head = len < 126 ? Buffer.from([0x80 | opcode, len]) : len < 65536 ? Buffer.from([0x80 | opcode, 126, len >> 8, len & 255]) : null;
  if (!head) { const h = Buffer.alloc(10); h[0] = 0x80 | opcode; h[1] = 127; h.writeBigUInt64BE(BigInt(len), 2); return Buffer.concat([h, payload]); }
  return Buffer.concat([head, payload]);
}
server.on('upgrade', (req, sock) => {
  const url = new URL(req.url, 'http://x');
  log.wsUrls.push(url.pathname + url.search);
  if (url.pathname !== BASE + 'online/ws') { sock.destroy(); return; }
  const accept = crypto.createHash('sha1').update(req.headers['sec-websocket-key'] + '258EAFA5-E914-47DA-95CA-C5AB0DC85B11').digest('base64');
  sock.write(`HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: ${accept}\r\n\r\n`);
  const ph = { sock, emp: userOf(req, url.searchParams.get('auth')), cookieAuth: !!cookieOf(req), queryAuth: url.searchParams.get('auth'), pid: null, buf: Buffer.alloc(0) };
  ph.send = (m) => { try { sock.write(wsFrame(JSON.stringify(m))); } catch { } };
  ph.close = (code) => { try { sock.write(wsFrame('', 8, code)); sock.end(); } catch { } };
  if (url.searchParams.get('auth') === 'expired') { ph.close(4401); return; }   // the front door refusing a stale session
  phones.add(ph);
  sock.on('data', (d) => {
    ph.buf = Buffer.concat([ph.buf, d]);
    while (ph.buf.length >= 2) {
      const op = ph.buf[0] & 15; let len = ph.buf[1] & 127, off = 2;
      if (len === 126) { if (ph.buf.length < 4) return; len = ph.buf.readUInt16BE(2); off = 4; } else if (len === 127) { if (ph.buf.length < 10) return; len = Number(ph.buf.readBigUInt64BE(2)); off = 10; }
      const masked = ph.buf[1] & 128;
      if (ph.buf.length < off + (masked ? 4 : 0) + len) return;
      const mask = masked ? ph.buf.subarray(off, off + 4) : null; off += masked ? 4 : 0;
      const data = Buffer.from(ph.buf.subarray(off, off + len)); if (mask) for (let i = 0; i < data.length; i++) data[i] ^= mask[i & 3];
      ph.buf = ph.buf.subarray(off + len);
      if (op === 8) { sock.end(); return; }
      if (op === 9) { sock.write(wsFrame(data.toString(), 10)); continue; }
      if (op === 1) { let m; try { m = JSON.parse(data.toString()); } catch { continue; } onPhone(ph, m); }
    }
  });
  const gone = () => { phones.delete(ph); const p = game.players.find((x) => x.id === ph.pid); if (p) p.connected = false; };
  sock.on('close', gone); sock.on('error', gone);
});

const AVATARS = ['f-cool-01', 'f-cute-02', 'm-evil-01', 'f-cool-03'];
function player(over) {
  const id = game.nextId++;
  return { id, name: '', avatarId: null, points: 0, rank: 0, connected: true, ready: false, left: false, late: false, isProvider: false, isBot: false, hidden: false, kicked: false,
    playing: false, joinSeq: id, slot: id - 1, roundPoints: [], lang: 'en', vibration: true, paint: null, talent: null, car: null, ...over };
}
function you(ph) { return game.players.find((p) => p.id === ph.pid); }
const registered = (p) => !!(p && p.name && p.avatarId);
function welcome(ph) {
  const p = you(ph);
  ph.send({ t: 'welcome', playerId: p.id, you: p, registered: registered(p), canEdit: true, taken: game.players.filter((x) => x.id !== p.id && x.avatarId).map((x) => x.avatarId), phase: game.state.phase, lang: p.lang, room: null, nameBudget: 10, demo: false,
    online: true, tmc: ph.emp ? { employeeId: ph.emp, name: p.name } : null, prefs: ph.emp ? prefs.get(ph.emp) || {} : null });
  pushState(ph);
}
function pushState(ph) {
  const p = you(ph);
  if (!p) return;
  const standings = game.players.filter((x) => registered(x) && (x.points || x.rank)).sort((a, b) => (a.rank || 99) - (b.rank || 99)).map((x, i) => ({ place: x.rank || i + 1, playerId: x.id, name: x.name, avatarId: x.avatarId, isBot: !!x.isBot, points: x.points || 0, roundsPlayed: 1 }));
  const perpetual = { rotation: 3, idle: game.state.phase === 'lobby', minPlayers: 8, practiceCapSeconds: 60, podiumSeconds: 20, minigames: game.state.minigameOrder, standings };
  ph.send({ t: 'state', ...game.state, perpetual, you: p, registered: registered(p), canEdit: true, playing: !!p.playing, players: game.players.filter(registered), paused: false, pauseReasons: [],
    taken: game.players.filter((x) => x.id !== p.id && x.avatarId).map((x) => x.avatarId), room: null, demo: false });
}
function onPhone(ph, m) {
  log.msgs.push({ emp: ph.emp, ...m });
  switch (m.t) {
    case 'hello': {
      log.hellos.push({ emp: ph.emp, auth: m.auth || null, playerKey: m.playerKey, lang: m.lang, cookieAuth: ph.cookieAuth, queryAuth: ph.queryAuth });
      if (!ph.emp && m.auth) ph.emp = userOf({ headers: {} }, m.auth);
      if (TMC && !ph.emp) { ph.send({ t: 'reject', reason: 'invalid', detail: 'auth' }); break; }   // the page shows the sign-in form
      ph.lastHello = m;
      const key = ph.emp ? 'tmc:' + ph.emp : m.playerKey;
      let p = game.players.find((x) => x.key === key);
      if (!p) {
        const u = ph.emp && Object.entries(USERS).find(([k, v]) => (v.id || k) === ph.emp);
        p = player({ key, name: u ? u[1].name : '', lang: m.lang || 'en', avatarId: (ph.emp && (prefs.get(ph.emp) || {}).avatar) || null }); // the service joins with the stored avatar
        game.players.push(p);
        if (game.players.filter((x) => x.isBot).length === 0) for (let i = 0; i < 3; i++) game.players.push(player({ name: ['Bot Holly', 'Bot Ivy', 'Bot Noel'][i], avatarId: AVATARS[i + 1], isBot: true, botSkill: 'Easy' }));
      }
      p.connected = true;
      ph.pid = p.id;
      welcome(ph);
      break;
    }
    case 'setName': { const p = you(ph); if (ph.emp) ph.send({ t: 'reject', reason: 'locked', detail: 'name' }); else if (p) p.name = String(m.name || '').slice(0, 32); welcome(ph); break; }
    case 'setAvatar': {
      const p = you(ph); if (!p) break;
      if (game.players.some((x) => x.id !== p.id && !x.isBot && x.avatarId === m.avatarId)) { ph.send({ t: 'reject', reason: 'avatarTaken', detail: 'avatar' }); welcome(ph); break; }
      p.avatarId = m.avatarId;
      if (game.state.phase !== 'lobby') p.late = true;
      welcome(ph);
      phones.forEach(pushState);
      break;
    }
    case 'watch': {
      // on: the player leaves the game and this socket becomes a TV feed; off: the service replays the hello (back at the next minigame)
      if (m.on) { const p = you(ph); if (p) { p.connected = false; p.watching = true; } ph.pid = null; ph.send({ t: 'tv', kind: 'hello', online: true, tmcAuth: TMC, minigames: game.state.minigameOrder }); }
      else if (ph.lastHello) { const p = game.players.find((x) => x.key === (ph.emp ? 'tmc:' + ph.emp : ph.lastHello.playerKey)); if (p) { p.watching = false; p.connected = true; ph.pid = p.id; welcome(ph); } }
      break;
    }
    case 'pick': { const p = you(ph); if (p) { if (Number.isInteger(m.paint)) p.paint = m.paint; if (m.talent) p.talent = m.talent; if (m.car) p.car = m.car; } phones.forEach(pushState); break; }
    case 'prefs': { const p = you(ph); if (p && m.lang) p.lang = m.lang; break; }
    case 'ping': ph.send({ t: 'pong' }); break;
  }
}

server.listen(port, '127.0.0.1', () => console.log(`online stub on http://127.0.0.1:${port}${BASE} (tmc ${TMC ? 'on' : 'off'}, voice ${VOICE ? 'on' : 'off'})`));
