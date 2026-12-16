// Unit tests for the browser TV view (web/play/js/tv/), no browser needed:
//   node web/test/tv-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// Covers: the feed (the online service's {t:'tv', kind} messages, the compact form, the display's own messages, say lines with cut, the socket
// address with ?lang=, reconnects and the 4502 offline close), the graphics settings (levels, Ultra desktop-only, the stored pe.tvgfx, the
// detection from the GPU checks and benchmark, the level options, the fps monitor's step-down after 5 s under 40 fps and only one level at a
// time, the pixel ratio), the broadcast director (the leader by default, the battle, an event shot preempting, the camera hint, the TV's
// limits: no lens over 40 degrees, none nearer than 5 m, never under the ground), the spectator parsers of every game (phone views for
// everyone and the display frames), Sizzle's live cells, the placeholder games and their spectator-view lookup, the host voice queue, the
// Rally standings from a real track, and whether the page opens the TV view by itself.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
// ---- a fake browser: localStorage, navigator (a desktop), location, timers as in node
const store = new Map();
globalThis.localStorage = { getItem: (k) => (store.has(k) ? store.get(k) : null), setItem: (k, v) => store.set(k, String(v)), removeItem: (k) => store.delete(k) };
const nav = { userAgent: 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/140', maxTouchPoints: 0, deviceMemory: 16, hardwareConcurrency: 16 };
Object.defineProperty(globalThis, 'navigator', { value: nav, configurable: true });
globalThis.location = { search: '', pathname: '/PartyElephant/', host: 'aiservices', protocol: 'http:' };
globalThis.devicePixelRatio = 2;
// file: URLs for fetch (the Rally track JSON)
const realFetch = globalThis.fetch;
globalThis.fetch = async (u, o) => { const s = String(u); if (s.startsWith('file:')) { const b = fs.readFileSync(fileURLToPath(s)); return { ok: true, status: 200, json: async () => JSON.parse(b.toString('utf8')) }; } return realFetch(u, o); };

const feedM = await import('../play/js/tv/feed.js');
const gfxM = await import('../play/js/tv/gfx.js');
const dirM = await import('../play/js/tv/director.js');
const voiceM = await import('../play/js/tv/voice.js');
const rallyM = await import('../play/js/tv/rallytv.js');
const popM = await import('../play/js/tv/poptv.js');
const sizM = await import('../play/js/tv/sizzletv.js');
const othM = await import('../play/js/tv/othertv.js');
const entryM = await import('../play/js/tv/entry.js');
const adminM = await import('../play/js/online/adminlink.js');
const S = await import('./tv-synth.mjs');
const { TrackModel } = await import('../play/js/rallytrack.js');

let passed = 0, failed = 0;
const test = async (name, fn) => { try { await fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + (e && e.stack ? e.stack.split('\n').slice(0, 3).join('\n      ') : e)); } };
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

console.log('feed');
await test('the service\'s tv kinds: hello, session, standings, frame, views, event', () => {
  const P = feedM.partsOf;
  assert.deepEqual(P({ t: 'tv', kind: 'hello', online: true, minigames: ['rally'] })[0].kind, 'hello');
  assert.equal(P({ t: 'tv', kind: 'session', view: { phase: 'lobby' } })[0].session.phase, 'lobby');
  const st = P({ t: 'tv', kind: 'standings', rotation: 3, standings: [{ place: 1, playerId: 5, name: 'A', points: 9 }] })[0];
  assert.equal(st.kind, 'rotation'); assert.equal(st.rotation, 3); assert.equal(st.rows[0].playerId, 5);
  const fr = P({ t: 'tv', kind: 'frame', game: 'rally', k: 120, practice: true, data: { t: 120, k: [] } })[0];
  assert.equal(fr.kind, 'frame'); assert.equal(fr.game, 'rally'); assert.equal(fr.tick, 120); assert.equal(fr.practice, true);
  const vw = P({ t: 'tv', kind: 'views', game: 'rally', k: 7, full: true, cam: { focus: 12 }, views: [{ id: 12, t: 'view', k: 7 }] })[0];
  assert.equal(vw.kind, 'views'); assert.equal(vw.focus, 12); assert.equal(vw.views.length, 1); assert.equal(vw.full, true);
  assert.equal(P({ t: 'tv', kind: 'views', cam: { focus: null }, views: [] })[0].focus, null);
  assert.equal(P({ t: 'tv', kind: 'event', name: 'roundResults', data: { round: 2 } })[0].data.round, 2);
  assert.deepEqual(P({ t: 'tv', kind: 'frame' }), []);
});
await test('the compact form and the display\'s own messages', () => {
  const P = feedM.partsOf;
  const parts = P({ t: 'tv', s: { phase: 'playing' }, g: 'pop', k: 5, d: { k: 5, near: [] }, st: [{ id: 1, pl: 1 }], say: { seat: 'col', text: 'hi', ms: 900 } });
  assert.deepEqual(parts.map((p) => p.kind), ['session', 'frame', 'standings', 'say']);
  assert.equal(parts[3].say.seat, 'col');
  assert.equal(P({ t: 'session', view: { phase: 'pick' } })[0].session.phase, 'pick');
  assert.equal(P({ t: 'frame', game: 'sizzle', tick: 9, data: { t: 9, pn: [] } })[0].game, 'sizzle');
  assert.equal(P({ t: 'event', name: 'phase', data: {} })[0].name, 'phase');
  assert.deepEqual(P({ t: 'state' }), []); assert.deepEqual(P(null), []);
});
await test('say lines: seat, cut, clamped length, language', () => {
  const s = feedM.partsOf({ t: 'say', seat: 'pbp', clip: 'c1', text: 'Go!', ms: 99999, lang: 'zh-TW', cut: true })[0].say;
  assert.equal(s.seat, 'pbp'); assert.equal(s.clip, 'c1'); assert.equal(s.cut, true); assert.equal(s.lang, 'zh-TW'); assert.equal(s.ms, 20000);
  assert.equal(feedM.partsOf({ t: 'say', seat: 'x', text: 'a' })[0].say.seat, 'pbp');
  // the host's display name (the online service sends its voice's label from voices.json) reaches the caption chip; none: the seat's
  assert.equal(feedM.partsOf({ t: 'say', seat: 'col', text: 'a', name: '爽朗大姐' })[0].say.name, '爽朗大姐');
  assert.equal(feedM.partsOf({ t: 'say', seat: 'col', text: 'a' })[0].say.name, '');
});
await test('the socket address next to the page, with the language and the auth token', () => {
  assert.equal(feedM.tvSocketUrl({ search: '', pathname: '/PartyElephant/', host: 'aiservices', protocol: 'http:' }), 'ws://aiservices/PartyElephant/online/ws?role=tv');
  assert.equal(feedM.tvSocketUrl({ search: '?auth=a b', pathname: '/PartyElephant/index.html', host: 'x.net', protocol: 'https:' }, 'en'), 'wss://x.net/PartyElephant/online/ws?role=tv&lang=en&auth=a%20b');
  assert.equal(feedM.tvSocketUrl({ search: '?tvws=ws://h/x', pathname: '/', host: 'h', protocol: 'http:' }), 'ws://h/x');
  assert.equal(feedM.tvApiUrl('api/online/speech/a.ogg', { pathname: '/PartyElephant/', host: 'h', protocol: 'https:' }), 'https://h/PartyElephant/api/online/speech/a.ogg');
});
await test('the connection: live on open, reconnecting with a backoff, offline on 4502, dispatch', async () => {
  const made = [];
  class FakeWS { constructor(u) { this.url = u; made.push(this); setTimeout(() => this.onopen && this.onopen(), 1); } close() { this.onclose && this.onclose({ code: 1000 }); } }
  const links = [], seen = [];
  const f = new feedM.TvFeed({ url: 'ws://t/x', WebSocket: FakeWS, onLink: (s) => links.push(s), onSession: (s) => seen.push('s:' + s.phase), onFrame: (p) => seen.push('f:' + p.game), onViews: (p) => seen.push('v:' + p.focus), onSay: (l) => seen.push('say:' + l.text), onRotation: (r) => seen.push('r:' + r.rows.length) });
  f.start();
  await sleep(10);
  assert.equal(f.link, 'live');
  made[0].onmessage({ data: JSON.stringify({ t: 'tv', kind: 'session', view: { phase: 'lobby' } }) });
  made[0].onmessage({ data: JSON.stringify({ t: 'tv', kind: 'frame', game: 'pop', k: 1, data: { t: 1 } }) });
  made[0].onmessage({ data: JSON.stringify({ t: 'tv', kind: 'views', game: 'pop', k: 1, cam: { focus: 4 }, views: [] }) });
  made[0].onmessage({ data: JSON.stringify({ t: 'tv', kind: 'standings', rotation: 1, standings: [{ place: 1 }] }) });
  made[0].onmessage({ data: JSON.stringify({ t: 'say', seat: 'pbp', text: 'Hello' }) });
  made[0].onmessage({ data: 'not json' });
  assert.deepEqual(seen, ['s:lobby', 'f:pop', 'v:4', 'r:1', 'say:Hello']);
  made[0].onclose({ code: 1006 });
  assert.equal(f.link, 'reconnecting');
  await sleep(700);
  assert.equal(made.length, 2, 'reconnected after the backoff');
  await sleep(10);
  made[1].onclose({ code: 4502 });
  assert.equal(f.link, 'offline', '4502 = the service is offline');
  f.close();
  assert.ok(links.includes('live') && links.includes('reconnecting') && links.includes('offline'));
});

console.log('graphics settings');
await test('levels, Ultra only on a desktop, stored in pe.tvgfx', () => {
  store.clear();
  assert.deepEqual(gfxM.TV_LEVELS, ['basic', 'low', 'standard', 'high', 'ultra']);
  let g = gfxM.tvGfx();
  assert.equal(g.pref, 'auto'); assert.equal(g.level, 'standard', 'nothing detected yet'); assert.equal(g.res, 'auto');
  gfxM.setTvPref('ultra'); g = gfxM.tvGfx();
  assert.equal(g.level, 'ultra'); assert.equal(JSON.parse(store.get('pe.tvgfx')).pref, 'ultra');
  assert.equal(gfxM.clampLevel('ultra', false), 'high', 'a phone gets High at most');
  assert.equal(gfxM.isDesktop({ userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) Mobile', maxTouchPoints: 5 }, {}), false);
  assert.equal(gfxM.isDesktop({ userAgent: 'Mozilla/5.0 (Linux; Android 15) Mobile', maxTouchPoints: 5 }, {}), false);
  assert.equal(gfxM.isDesktop({ userAgent: 'Mozilla/5.0 (Windows NT 10.0) Chrome', maxTouchPoints: 10 }, {}), true, 'a touch laptop is a desktop');
  gfxM.setTvRes('75'); assert.equal(gfxM.tvGfx().res, '75');
  gfxM.setTvRes('33'); assert.equal(gfxM.tvGfx().res, '75', 'an unknown scale is ignored');
  gfxM.setTvPref('nope'); assert.equal(gfxM.tvGfx().pref, 'ultra');
  assert.equal(store.get('pe.gfx'), undefined, 'the phone\'s own Graphics choice is untouched');
});
await test('change listeners hear the watcher\'s choice', () => {
  store.clear();
  const heard = [];
  const off = gfxM.onTvGfxChange((g, why) => heard.push(g.level + ':' + why));
  gfxM.setTvPref('low'); gfxM.setTvPref('low'); gfxM.setTvRes('50');
  off(); gfxM.setTvPref('high');
  assert.deepEqual(heard, ['low:pref', 'low:res']);
});
await test('detection: no WebGL2 -> Basic, a weak GPU -> Low, the benchmark picks Standard / High / Ultra', async () => {
  const caps = (o = {}) => ({ webgl2: true, ok: true, maxTex: 16384, gpu: 'NVIDIA RTX 4060', memory: 16, why: '', ...o });
  assert.equal(gfxM.levelFor(caps({ webgl2: false, ok: false }), null).level, 'basic');
  assert.equal(gfxM.levelFor(caps({ ok: false, why: 'weak gpu' }), 1).level, 'low');
  assert.equal(gfxM.levelFor(caps(), 1.8, true).level, 'ultra');
  assert.equal(gfxM.levelFor(caps(), 1.8, false).level, 'high', 'no Ultra off a desktop');
  assert.equal(gfxM.levelFor(caps({ memory: 4 }), 1.8, true).level, 'high', 'no Ultra under 8 GB');
  assert.equal(gfxM.levelFor(caps(), 4).level, 'high');
  assert.equal(gfxM.levelFor(caps(), 9).level, 'standard');
  assert.equal(gfxM.levelFor(caps(), 30).level, 'low');
  assert.equal(gfxM.levelFor(caps(), null).level, 'standard');
  store.clear();
  let benches = 0;
  const g = await gfxM.detectTvGfx(true, { staticCaps: () => caps(), benchmark: async () => { benches++; return 2.1; } });
  assert.equal(g.level, 'ultra'); assert.equal(g.detected.gpu, 'NVIDIA RTX 4060');
  await gfxM.detectTvGfx(true, { staticCaps: () => caps(), benchmark: async () => { benches++; return 2.1; } });
  const again = gfxM.detectTvGfx(false, { staticCaps: () => caps(), benchmark: async () => { benches++; return 99; } });
  assert.equal((await again).level, 'ultra', 'a fresh result for this GPU is kept');
});
await test('what each level means for the renderers', () => {
  const b = gfxM.levelOptions('basic'), l = gfxM.levelOptions('low'), s = gfxM.levelOptions('standard'), h = gfxM.levelOptions('high'), u = gfxM.levelOptions('ultra', 'GPU');
  assert.equal(b.models, 'light'); assert.equal(b.decision, null);
  assert.equal(l.decision.lite, true); assert.equal(s.decision.tex, 512); assert.equal(h.decision.tex, 1024);
  assert.equal(u.decision.manual, true, 'never demoted by models3d itself: our monitor decides');
  assert.ok(u.fogScale > h.fogScale && h.fogScale >= s.fogScale, 'more distant objects on Ultra');
  assert.ok(u.maxOthers === 36 && u.maxOthers > h.maxOthers && h.maxOthers > s.maxOthers);
  assert.ok(u.detail === 2 && h.detail === 1 && b.detail === 0);
  assert.ok(u.dprCap > h.dprCap && h.dprCap > s.dprCap && s.dprCap > l.dprCap && l.dprCap > b.dprCap);
  assert.ok(b.sizzleCells < l.sizzleCells && l.sizzleCells <= s.sizzleCells);
  assert.equal(gfxM.levelOptions('bogus').level, 'standard');
});
await test('the pixel ratio: Auto = the level\'s cap x the adaptive scale; a fixed share of the screen', () => {
  assert.equal(gfxM.tvPixelRatio('auto', 1.5, 1, 2), 1.5);
  assert.equal(gfxM.tvPixelRatio('auto', 2.5, 0.8, 2), 1.6);
  assert.equal(gfxM.tvPixelRatio('100', 1, 1, 2), 2);
  assert.equal(gfxM.tvPixelRatio('50', 2.5, 1, 2), 1);
});
await test('the fps monitor steps down after 5 s under 40 fps (after the grace), one level at a time, with a toast reason', () => {
  store.clear();
  gfxM.setTvPref('ultra');
  const m = new gfxM.FpsMonitor();
  let t = 0, tripped = -1;
  for (let i = 0; i < 400; i++) { t += 1 / 60; if (m.feed(1 / 60)) { tripped = t; break; } }
  assert.equal(tripped, -1, '60 fps never steps down');
  m.reset();
  t = 0;
  for (let i = 0; i < 1000; i++) { t += 1 / 25; if (m.feed(1 / 25)) { tripped = t; break; } }
  assert.ok(tripped > 9.5 && tripped < 11, 'grace 5 s + 5 s under: ' + tripped.toFixed(2));
  assert.equal(m.feed(1 / 25), false, 'tripped once until reset');
  m.reset(); t = 0; tripped = -1;
  for (let i = 0; i < 2000; i++) { const dt = i % 2 ? 1 / 60 : 1 / 30; t += dt; if (m.feed(dt)) { tripped = t; break; } }
  assert.equal(tripped, -1, '~40 fps average is not slow enough');
  m.reset();
  assert.equal(m.feed(0.9), false, 'a hidden tab\'s gap is no frame'); assert.equal(m.frames, 0);
  const why = []; const off = gfxM.onTvGfxChange((g, w) => why.push(w + ':' + g.level));
  assert.equal(gfxM.stepDownTv(), 'high'); assert.equal(gfxM.stepDownTv(), 'standard'); assert.equal(gfxM.stepDownTv(), 'low'); assert.equal(gfxM.stepDownTv(), 'basic');
  assert.equal(gfxM.stepDownTv(), null, 'Basic is the floor');
  off();
  assert.deepEqual(why, ['step:high', 'step:standard', 'step:low', 'step:basic']);
  store.clear();
  gfxM.setTvPref('auto');
  store.set('pe.tvgfx', JSON.stringify({ v: 1, pref: 'auto', res: 'auto', detected: { level: 'high', gpu: 'x', at: Date.now() } }));
  assert.equal(gfxM.stepDownTv(), 'standard');
  const s = JSON.parse(store.get('pe.tvgfx'));
  assert.equal(s.pref, 'auto', 'Auto stays Auto'); assert.equal(s.detected.level, 'standard'); assert.equal(s.detected.why, 'slow');
});

console.log('broadcast director');
const kart = (id, x, z, h = 0, o = {}) => ({ id, x, y: 0, z, h, sp: 20, s: 0, pl: 0, b: 3, out: false, ...o });
await test('the leader by default, wide: 13 to 14 m away, about 20 degrees down, a 58 degree lens', () => {
  const d = new dirM.Director({ game: 'rally' });
  const karts = [kart(1, 0, 0, 0, { pl: 2 }), kart(2, 0, -60, 0, { pl: 1 }), kart(3, 5, 40, 0, { pl: 3 })];
  let p; for (let i = 0; i < 120; i++) p = d.update(i / 60, 1 / 60, karts);
  assert.equal(p.focus, 2); assert.equal(p.kind, 'leader');
  const a = dirM.poseAngles(p, karts[1]);
  assert.ok(a.dist > 12 && a.dist < 16, 'distance ' + a.dist.toFixed(1));
  assert.ok(a.elev > 0.2 && a.elev < 0.45, 'elevation ' + (a.elev * 57.3).toFixed(1));
  assert.ok(Math.abs(p.fov - 58 * Math.PI / 180) < 0.05);
  assert.ok(p.eye[2] > karts[1].z, 'behind the kart (heading north = -z)');
});
await test('the fight for the lead: both karts framed', () => {
  const d = new dirM.Director({ game: 'rally' });
  const karts = [kart(1, 0, 0, 0, { pl: 1 }), kart(2, 3, 8, 0, { pl: 2 })];
  let p; for (let i = 0; i < 60; i++) p = d.update(i / 60, 1 / 60, karts);
  assert.equal(p.kind, 'battle'); assert.equal(p.second, 2);
});
await test('a strong event takes the picture, then the leader again; the server\'s camera hint picks the subject', () => {
  const d = new dirM.Director({ game: 'pop' });
  const karts = [kart(1, 0, 0, 0, { pl: 1 }), kart(2, 40, 0, 0, { pl: 2 }), kart(3, -40, 30, 0, { pl: 3 })];
  let p; for (let i = 0; i < 60; i++) p = d.update(i / 60, 1 / 60, karts);
  p = d.update(1.1, 1 / 60, karts, [{ k: 'pop', p: 3, q: 1, v: 0 }]);
  assert.equal(p.kind, 'event'); assert.equal(p.focus, 3);
  for (let i = 0; i < 260; i++) p = d.update(1.2 + i / 60, 1 / 60, karts);
  assert.notEqual(p.kind, 'event', 'the event shot ended');
  const h2 = new dirM.Director({ game: 'rally' });
  for (let i = 0; i < 60; i++) p = h2.update(i / 60, 1 / 60, karts, [], { f: 3 });
  assert.equal(p.focus, 3, 'the hint');
});
await test('the TV\'s limits: never over 40 degrees, never nearer than 5 m, never under the ground', () => {
  const s = kart(1, 0, 0, 0);
  const steep = { eye: [0, 30, 3], at: [0, 0, 0], fov: 1 };
  dirM.limit(steep, s, null);
  const a = dirM.poseAngles(steep, s);
  assert.ok(a.elev <= dirM.MAX_ELEV + 1e-6, 'elevation ' + (a.elev * 57.3).toFixed(1));
  assert.ok(Math.abs(a.dist - Math.hypot(30 - 0.6, 3)) < 0.01, 'same distance');
  const near = { eye: [1, 1, 1], at: [0, 0, 0], fov: 1 };
  dirM.limit(near, s, null);
  assert.ok(dirM.poseAngles(near, s).dist >= dirM.MIN_DIST - 1e-6);
  const low = { eye: [0, 0.5, 12], at: [0, 0, 0], fov: 1 };
  dirM.limit(low, s, () => 2);
  assert.ok(low.eye[1] >= 3.2 - 1e-6, 'over the ground: ' + low.eye[1]);
  dirM.limit(low, s, () => ({ has: true, y: 4 }));
  assert.ok(low.eye[1] >= 5.2 - 1e-6, 'Pop ground form');
  // a whole race from the director stays inside the limits
  const d = new dirM.Director({ game: 'rally', groundAt: () => 0 });
  let worst = 0, nearest = 99;
  for (let i = 0; i < 1800; i++) {
    const tt = i / 60, karts = [0, 1, 2, 3].map((j) => kart(j + 1, Math.sin(tt * 0.3 + j) * 80, Math.cos(tt * 0.3 + j) * 80, -tt * 0.3 - j + Math.PI / 2, { pl: j + 1 }));
    const ev = i % 300 === 0 ? [{ k: 'crash', p: 2, v: 12 }] : i % 450 === 0 ? [{ k: 'finish', p: 1, v: 1 }] : [];
    const p = d.update(tt, 1 / 60, karts, ev);
    const subj = karts.find((k) => k.id === p.focus), an = dirM.poseAngles(p, subj);
    worst = Math.max(worst, an.elev); nearest = Math.min(nearest, an.dist);
    assert.ok(p.eye[1] >= 1.2 - 1e-6);
  }
  assert.ok(worst <= dirM.MAX_ELEV + 1e-6, 'steepest ' + (worst * 57.3).toFixed(1));
  assert.ok(nearest >= dirM.MIN_DIST - 1e-6, 'nearest ' + nearest.toFixed(2));
});

console.log('spectator parsers');
await test('Rally: the phone view for everyone and the display RallyFrame give the same karts', () => {
  const pv = rallyM.parseRallySpectator({ k: 90, near: [{ id: 4, x: 1, y: 2, z: 3, h: 0.5, sp: 20, s: 1, car: 2, ix: 64, pl: 2, lp: 2 }], trk: 'toyland_circuit', laps: 3, dk: 128, lp: [0, 1, 2, 3, 4, 5] });
  assert.equal(pv.k, 90); assert.equal(pv.karts[0].fx, 64, 'the phone view\'s ix'); assert.equal(pv.karts[0].pl, 2); assert.equal(pv.karts[0].lp, 2);
  assert.equal(pv.full.trk, 'toyland_circuit'); assert.equal(pv.full.sunset, true); assert.ok(Math.abs(pv.dk - 128 / 255) < 1e-9);
  assert.ok(pv.loose, 'the loose props');
  const fr = rallyM.parseRallySpectator({ t: 91, tm: 1.5, laps: 3, trk: 'toyland-circuit', night: true, mir: true, fc: -1, k: [{ id: 4, x: 1, y: 2, z: 3, h: 0.5, sp: 20, s: 0, pl: 1, lp: 1, ft: 0, car: 2, fx: 8, pa: 7 }], ev: [{ t: 90, k: 'overtake', p: 4, v: 1 }] });
  assert.equal(fr.k, 91); assert.equal(fr.karts[0].fx, 8); assert.equal(fr.karts[0].pa, 7); assert.equal(fr.full.night, true); assert.equal(fr.full.mir, true);
  assert.equal(fr.ev.length, 1); assert.equal(fr.loose, undefined, 'no loose list: unchanged');
  assert.equal(rallyM.parseRallySpectator({ near: [] }), null);
});
await test('Pop: PopFrame boxes up/down to the phone\'s down-words; places and balloons', () => {
  const fr = popM.parsePopSpectator({ t: 60, arena: 'snow-globe', left: 120, zr: 40, al: 2, k: [{ id: 1, x: 0, y: 0, z: 0, h: 0, b: 2, s: 0, pl: 1 }, { id: 2, b: 0, s: 5, pl: 2 }], bx: [1, 0, 1, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0], pj: [{ ty: 1, o: 2, x: 1, y: 0, z: 2, a: 0.2 }], ev: [] });
  assert.equal(fr.k, 60); assert.equal(fr.full.arena, 'snow-globe'); assert.equal(fr.full.pc, 2);
  assert.deepEqual(fr.bd, [(1 << 1) | (1 << 3), 1]);
  assert.equal(fr.pj.length, 1); assert.equal(fr.zr, 40); assert.equal(fr.left, 120); assert.equal(fr.karts[1].s, 5);
  const pv = popM.parsePopSpectator({ k: 61, near: [{ id: 1, b: 1, pl: 1 }], bd: [4], arena: 'snow-globe', pc: 12 });
  assert.deepEqual(pv.bd, [4]); assert.equal(pv.full.pc, 12);
});
await test('Sizzle: the frame\'s pans (oil agitation 0..1 to percent), the most interesting pans first', () => {
  const v = sizM.parseSizzleSpectator(S.synthSizzle(30, 12));
  assert.equal(v.pans.size, 12); assert.equal(v.cap, 180);
  for (const p of v.pans.values()) assert.ok(p.oi >= 0 && p.oi <= 100);
  assert.ok(sizM.interest({ s: 4, nd: 6, fp: 1 }) > sizM.interest({ s: 0, nd: 5 }), 'a finisher before a cook');
  assert.ok(sizM.interest({ s: 1, nd: 3 }) > sizM.interest({ s: 0, nd: 3 }), 'the flip cue');
  assert.equal(sizM.interest({ s: 5, nd: 6 }), -1, 'a quitter is never live');
  assert.equal(sizM.parseSizzleSpectator({ t: 1 }), null);
});
await test('Sizzle: live cells follow the level\'s count and stay with their player', async () => {
  const cells = [];
  const host = { dataset: {}, append: (el) => cells.push(el) };
  const v = sizM.createSizzleTv({ host, gfx: { level: 'low', res: 'auto', opts: gfxM.levelOptions('low') }, avatarOf: () => 'f-cute-01', slotOf: () => 1,
    makeCell: (id) => ({ el: { id, remove() { cells.splice(cells.indexOf(this), 1); }, prepend() {} }, update() {} }) });
  for (let i = 0; i < 20; i++) v.frame({ data: S.synthSizzle(20 + i * 0.1, 20) });
  assert.equal(v.cellIds.length, gfxM.levelOptions('low').sizzleCells);
  const first = v.cellIds.slice();
  v.frame({ data: S.synthSizzle(22.1, 20) });
  assert.deepEqual(v.cellIds, first, 'no reshuffle on the next frame');
  const st = v.standings();
  assert.equal(st.length, 20); assert.ok(st.filter((r) => r.live).length === first.length);
  v.destroy();
});
await test('Glide / Trapdoor / Bumper: the scoreboard, then the 3D spectator view once its module is there', async () => {
  const g = othM.parseOtherSpectator('glide', S.synthGlide(40, 6));
  assert.equal(g.rows.length, 6); assert.ok(g.rows.every((r) => r.lives >= 0 && r.lives <= 3));
  const td = othM.parseOtherSpectator('trapdoor', S.synthTrapdoor(12, 8));
  assert.equal(td.goes, 6); assert.equal(td.rows.filter((r) => r.out).length, 2);
  assert.equal(othM.parseOtherSpectator('bumper', S.synthBumper(9, 9)).rows.filter((r) => r.out).length, 3);
  assert.equal(othM.parseOtherSpectator('glide', {}), null);
  // the lookup: a missing module -> null (the placeholder stays); createSpectator, then the create<Game>3D({spectator}) form
  assert.equal(await othM.loadSpectator('glide', {}, async () => { throw new Error('404'); }), null);
  const fed = [];
  const v1 = await othM.loadSpectator('bumper', { a: 1 }, async () => ({ createSpectator: (o) => ({ el: { o }, feed: (d) => fed.push(d), destroy() {} }) }));
  assert.ok(v1 && v1.el.o.spectator === true);
  const v2 = await othM.loadSpectator('glide', {}, async () => ({ createGlide3D: (o) => (o.spectator ? { el: {}, feed() {}, destroy() {} } : null) }));
  assert.ok(v2, 'create<Game>3D with spectator: true');
  assert.equal(await othM.loadSpectator('trapdoor', {}, async () => ({ createTrapdoor3D: () => ({}) })), null, 'no feed(): not a spectator view');
  // the view's standings: still in first (by lives), then the order out, last out first
  const tv = othM.createOtherTv({ game: 'glide', stage: { replaceChildren() {} }, gfx: { level: 'standard', opts: gfxM.levelOptions('standard') } });
  for (let t = 0; t < 70; t += 5) tv.frame({ data: S.synthGlide(t, 6) });
  const rows = tv.standings();
  assert.equal(rows.length, 6);
  const firstOut = rows.findIndex((r) => r.out);
  assert.ok(firstOut < 0 || rows.slice(firstOut).every((r) => r.out), 'alive before out');
  tv.destroy();
});
await test('Rally standings from a real track: places, laps, gaps grow down the order', async () => {
  const json = JSON.parse(fs.readFileSync(path.join(here, '../play/data/rally/toyland-circuit.json'), 'utf8'));
  const model = new TrackModel(json);
  const v = rallyM.createRallyTv({ stage: { replaceChildren() {} }, gfx: { level: 'basic', res: 'auto', opts: gfxM.levelOptions('basic') }, avatarOf: () => null, slotOf: () => 1, paintOf: () => 1, onLost: () => {} });
  v.frame({ data: S.synthRally(model, 40, 8) });
  for (let i = 0; i < 40 && !v.map(); i++) await sleep(25);
  v.frame({ data: S.synthRally(model, 40.1, 8) });
  const st = v.standings();
  assert.equal(st.length, 8);
  assert.deepEqual(st.map((r) => r.pl), [1, 2, 3, 4, 5, 6, 7, 8]);
  assert.equal(st[0].gap, 0);
  for (let i = 2; i < st.length; i++) assert.ok(st[i].gap >= st[i - 1].gap - 0.05, 'gap order ' + st.map((r) => r.gap.toFixed(2)).join(' '));
  assert.ok(st[7].gap > 0.5, 'the last kart is behind');
  assert.ok(v.map().line.length > 100, 'the minimap\'s road');
  v.destroy();
});

console.log('host voice');
await test('captions queue, the other host hands over, a cut replaces, mute keeps the captions', async () => {
  store.clear();
  let clock = 0;
  const caps = [], played = [];
  const audio = () => ({ set src(u) { played.push(u); }, play: () => Promise.resolve(), pause() {} });
  const v = voiceM.createVoice({ clipUrl: (c) => '/s/' + c + '.ogg', onCaption: (l) => caps.push(l ? l.seat + ':' + l.text : null), audio, now: () => clock });
  v.say({ seat: 'pbp', clip: 'a', text: 'one', ms: 5000 });
  v.say({ seat: 'pbp', clip: 'b', text: 'two', ms: 5000 });
  assert.deepEqual(caps, ['pbp:one']); assert.deepEqual(played, ['/s/a.ogg']);
  clock = 1000; v.say({ seat: 'col', clip: 'c', text: 'answer', ms: 800 });
  assert.equal(caps.at(-1), 'col:answer', 'the other host hands over');
  v.say({ seat: 'col', clip: 'd', text: 'cut', ms: 800, cut: true });
  assert.equal(caps.at(-1), 'col:cut', 'a cut replaces at once');
  v.setMuted(true);
  assert.equal(store.get('pe.tvmute'), '1');
  v.say({ seat: 'pbp', clip: 'e', text: 'silent', ms: 600, cut: true });
  assert.equal(caps.at(-1), 'pbp:silent', 'captions without the voice');
  assert.ok(!played.includes('/s/e.ogg'), 'no clip while muted');
  v.destroy();
});

console.log('entry');
await test('?tv=1 opens it; a room, ?tv=0, the dev server or a phone never; a desktop only when the online service answers', async () => {
  const L = (search) => ({ search, pathname: '/PartyElephant/', host: 'h', protocol: 'http:' });
  const ok = async () => ({ ok: true, json: async () => ({ tmcAuth: true, minigames: [], voice: true }) });
  assert.equal(await entryM.tvWanted(L('?tv=1&room=ABCD'), { fetch: ok }), true);
  assert.equal(await entryM.tvWanted(L('?room=ABCD'), { fetch: ok, desktop: true }), false);
  assert.equal(await entryM.tvWanted(L('?tv=0'), { fetch: ok, desktop: true }), false);
  assert.equal(await entryM.tvWanted(L(''), { fetch: ok, desktop: true, dev: true }), false);
  assert.equal(await entryM.tvWanted(L(''), { fetch: ok, desktop: false }), false);
  assert.equal(await entryM.tvWanted(L(''), { fetch: ok, desktop: true }), true);
  assert.equal(await entryM.tvWanted(L(''), { fetch: async () => ({ ok: false }), desktop: true }), false, 'no online service: the party page as before');
  assert.equal(await entryM.tvWanted(L(''), { fetch: async () => { throw new Error('offline'); }, desktop: true }), false);
});

await test('the Admin button: only for a signed-in admin, opening /PartyElephant/admin/ in a new tab', async () => {
  const loc = { protocol: 'https:', host: 'x.net', pathname: '/PartyElephant/', search: '' };
  assert.equal(adminM.adminUrl(loc), 'https://x.net/PartyElephant/admin/');
  const answer = (status, body) => async (u) => { answer.url = u; return { ok: status === 200, status, json: async () => body }; };
  const doc = { createElement: () => { const el = { dataset: {}, attrs: {}, kids: [], setAttribute(k, v) { this.attrs[k] = v; }, append(x) { this.kids.push(x); } }; return el; } };
  const a = await adminM.adminButton({ loc, document: doc, fetch: answer(200, { ok: true, signedIn: true, admin: true }), className: 'tv-tool', label: 'Admin' });
  assert.ok(a); assert.equal(a.href, 'https://x.net/PartyElephant/admin/'); assert.equal(a.target, '_blank'); assert.equal(a.className, 'tv-tool');
  assert.equal(answer.url, 'https://x.net/PartyElephant/api/online/auth/me');
  assert.equal(await adminM.adminButton({ loc, document: doc, fetch: answer(200, { ok: true, signedIn: true, admin: false }) }), null, 'not an admin');
  assert.equal(await adminM.adminButton({ loc, document: doc, fetch: answer(401, { ok: false, signedIn: false }) }), null, 'not signed in: no button, no prompt');
  assert.equal(await adminM.isAdmin({ loc, fetch: async () => { throw new Error('offline'); } }), false);
});

console.log('synthetic frames');
await test('the session has every screen\'s data: 36 players, bots, results, three-digit totals', () => {
  const s = S.synthSession({ phase: 'roundResults', round: 3, rounds: 6, n: 36 });
  assert.equal(s.players.length, 36); assert.ok(s.players.some((p) => p.isBot));
  assert.equal(s.lastResults.placements.length, 36);
  assert.ok(s.players.some((p) => p.points >= 100));
  assert.deepEqual([...new Set(s.players.map((p) => p.rank))].length, 36);
});

console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
