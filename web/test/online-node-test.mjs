// The phone page's online mode (web/play/js/online/), headless: plain node with a fake DOM, fetch, WebSocket and Web Audio, no browser.
//   - mode detection: a room code never asks the service; config 200 → online, 404 / network / not the config → laptop mode; desktop vs phone;
//   - sign-in against a stubbed server: POST with X-PE: 1 and same-origin credentials, ok / wrong / throttled / network;
//   - prefs round trip: load → apply (language, graphics, voice mute, avatar), the picks the phone sends → one debounced PUT with all fields,
//     the kart pick preset (a colour another player holds is not asked for);
//   - voice gating: laptop mode ignores `say` (no AudioContext, no fetch); online it plays and captions; muted → caption only; fx.js's
//     phone-sound rule (soundAllowed) is unchanged by online mode;
//   - connection: laptop mode still opens api/play?room=… with relay envelopes; online opens online/ws?auth=… with the bare protocol and
//     no WebRTC; 4401 ends it with reason 'auth'.
//   node web/test/online-node-test.mjs        (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)

// ---- a forgiving fake browser: any unknown property is a callable no-op returning another stub
const stub = () => new Proxy(function () { }, {
  get: (t, k) => (k === Symbol.toPrimitive ? () => '' : k === 'then' ? undefined : k in t ? t[k] : stub()),
  apply: () => stub(), construct: () => stub(),
});
/** Just enough DOM for h(): elements with children, classes, attributes, dataset. */
globalThis.Node = function Node() { };
function el(tag) {
  const e = {
    tagName: String(tag).toUpperCase(), children: [], attrs: {}, style: { setProperty() { } }, dataset: {}, className: '', hidden: false, isConnected: true, textContent: '',
    classList: { add: (...c) => { const s = new Set(e.className.split(' ').filter(Boolean)); c.forEach((x) => s.add(x)); e.className = [...s].join(' '); }, remove: (...c) => { e.className = e.className.split(' ').filter((x) => !c.includes(x)).join(' '); }, contains: (c) => e.className.split(' ').includes(c), toggle() { } },
    setAttribute(k, v) { e.attrs[k] = v; }, getAttribute(k) { return e.attrs[k]; }, removeAttribute(k) { delete e.attrs[k]; },
    addEventListener() { }, append(...k) { e.children.push(...k); }, replaceChildren(...k) { e.children = k; }, remove() { }, querySelector: () => null, querySelectorAll: () => [],
    get offsetWidth() { return 1; },
  };
  return Object.setPrototypeOf(e, globalThis.Node.prototype); // h() tells children from props by instanceof Node
}
const docListeners = {};
const body = el('body');
const doc = Object.assign(stub(), {
  hidden: false, visibilityState: 'visible', body, documentElement: el('html'),
  createElement: el, createTextNode: (s) => ({ text: s }),
  addEventListener: (k, f) => { (docListeners[k] ||= []).push(f); }, removeEventListener() { },
  getElementById: () => null, querySelector: () => null, querySelectorAll: () => [],
});
const mem = new Map();
const loc = { search: '', hash: '', href: 'https://test-officialwebsite.azurewebsites.net/PartyElephant/', pathname: '/PartyElephant/', origin: 'https://test-officialwebsite.azurewebsites.net', host: 'test-officialwebsite.azurewebsites.net', hostname: 'test-officialwebsite.azurewebsites.net', port: '', protocol: 'https:' };
Object.assign(globalThis, {
  window: globalThis, document: doc, location: loc,
  localStorage: { getItem: (k) => mem.get(k) ?? null, setItem: (k, v) => mem.set(k, String(v)), removeItem: (k) => mem.delete(k) },
  history: stub(), matchMedia: () => ({ matches: false, addEventListener() { }, addListener() { } }),
  addEventListener: () => { }, removeEventListener: () => { },
});
const nav = { userAgent: 'Mozilla/5.0 (Linux; Android 14) Mobile', language: 'zh-TW', languages: ['zh-TW'], maxTouchPoints: 5, vibrate: () => true, platform: 'Linux' };
Object.defineProperty(globalThis, 'navigator', { value: nav, configurable: true });

// ---- fake fetch: a tiny online service; every call is recorded. Paths are relative to the page root (web/play/ here, /PartyElephant/ live)
const root = new URL('../play/', import.meta.url);
const rel = (u) => String(u).slice(root.href.length).replace(/^\//, '');
const calls = [];
let server = null;   // (method, path, body, init) → { status, body, headers }
globalThis.fetch = async (u, init = {}) => {
  const url = new URL(String(u));
  calls.push({ method: init.method || 'GET', path: url.pathname.slice(root.pathname.length), headers: init.headers || {}, body: init.body ? JSON.parse(init.body) : undefined, credentials: init.credentials });
  if (url.pathname.includes('/audio/') || url.pathname.endsWith('.json') && !url.pathname.includes('/api/')) return { ok: false, status: 404, json: async () => ({}), headers: { get: () => null } };
  if (!server) throw new TypeError('Failed to fetch');
  const r = await server(init.method || 'GET', url.pathname.slice(root.pathname.length), init.body ? JSON.parse(init.body) : undefined, init);
  if (r === 'network') throw new TypeError('Failed to fetch');
  return { ok: r.status >= 200 && r.status < 300, status: r.status, json: async () => { if (r.body === undefined) throw new Error('no json'); return r.body; }, arrayBuffer: async () => new ArrayBuffer(8), headers: { get: (k) => (r.headers || {})[k] ?? null } };
};
// ---- fake Web Audio
const audio = { contexts: 0, starts: 0, decodes: 0 };
class FakeAC {
  constructor() { audio.contexts++; this.state = 'running'; this.currentTime = 0; this.destination = {}; }
  createGain() { return { gain: { value: 1 }, connect() { } }; }
  createBufferSource() { const s = { connect() { }, start() { audio.starts++; setTimeout(() => s.onended && s.onended(), 5); }, stop() { } }; return s; }
  decodeAudioData(d, ok) { audio.decodes++; const b = { duration: 1 }; ok(b); return Promise.resolve(b); }
  resume() { return Promise.resolve(); }
}
globalThis.AudioContext = FakeAC;
// ---- fake WebSocket
const sockets = [];
class FakeWS {
  constructor(url) { this.url = url; this.sent = []; this.readyState = 0; sockets.push(this); }
  send(s) { this.sent.push(JSON.parse(s)); }
  close() { this.readyState = 3; }
  open() { this.readyState = 1; this.onopen && this.onopen(); }
  recv(m) { this.onmessage && this.onmessage({ data: JSON.stringify(m) }); }
  shut(code) { this.readyState = 3; this.onclose && this.onclose({ code, reason: '' }); }
}
FakeWS.OPEN = 1;
globalThis.WebSocket = FakeWS;
globalThis.RTCPeerConnection = function () { throw new Error('no WebRTC in this test'); };

let passed = 0, failed = 0;
const check = (ok, what, got) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what + (got !== undefined ? '  got ' + JSON.stringify(got) : '')); } };
const settle = (ms = 20) => new Promise((r) => setTimeout(r, ms));

const api = await import('../play/js/online/api.js');
const { S, send: storeSend } = await import('../play/js/store.js');
const base = await import('../play/js/base.js');
const fx = await import('../play/js/fx.js');
const voice = await import('../play/js/online/voice.js');
const op = await import('../play/js/online/prefs.js');
const gpu = await import('../play/js/gpucaps.js');
const net = await import('../play/js/net/connection.js');

// ---------------------------------------------------------------- mode detection
{
  calls.length = 0;
  server = async () => ({ status: 200, body: { tmcAuth: true, minigames: ['rally', 'pop'], voice: true } });
  check(await api.detectOnline(new URLSearchParams('room=ABCD')) === null && calls.length === 0, 'a room code: laptop mode, the service is never asked', calls);
  const c = await api.detectOnline(new URLSearchParams(''));
  check(c && c.tmcAuth === true && c.voice === true && c.minigames.map((m) => m.id).join() === 'rally,pop', 'config 200: online mode', c);
  check(calls.length === 1 && calls[0].path === 'api/online/config' && calls[0].method === 'GET', 'config: GET api/online/config under the page root', calls);
  server = async () => ({ status: 404, body: { error: 'nope' } });
  check(await api.detectOnline(new URLSearchParams('')) === null, 'config 404: laptop mode (room screen)');
  server = async () => 'network';
  check(await api.detectOnline(new URLSearchParams('')) === null, 'config unreachable: laptop mode');
  server = async () => ({ status: 200, body: { hello: 1 } });
  check(await api.detectOnline(new URLSearchParams('')) === null, 'a 200 that is not the config (e.g. a SPA fallback): laptop mode');
  server = async () => ({ status: 200 });
  check(await api.detectOnline(new URLSearchParams('')) === null, 'a 200 without JSON (an HTML page): laptop mode');
  const phone = { userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) Mobile/15E148', maxTouchPoints: 5 };
  const desk = { userAgent: 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/131', maxTouchPoints: 0 };
  const touchLaptop = { userAgent: 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/131', maxTouchPoints: 10 };
  const ipad = { userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) Safari/605', maxTouchPoints: 5 };
  const q = (s) => new URLSearchParams(s);
  check(!api.wantsTvView(phone, q('')) && api.wantsTvView(desk, q('')) && api.wantsTvView(touchLaptop, q('')) && !api.wantsTvView(ipad, q('')), 'device: phones and iPads play, desktops (touch or not) watch');
  check(api.wantsTvView(phone, q('tv=1')) && !api.wantsTvView(desk, q('tv=0')), 'device: ?tv=1 / ?tv=0 override');
}

// ---------------------------------------------------------------- sign-in (stubbed server)
{
  let throttled = false;
  server = async (method, p, b, init) => {
    if (p === 'api/online/auth/signin') {
      if (method !== 'POST' || (init.headers || {})['X-PE'] !== '1') return { status: 400, body: { ok: false } };
      if (throttled) return { status: 429, body: { ok: false, reason: 'throttled', retryAfter: 300 } };
      if (b.account === '902216' && b.password === 'pw') return { status: 200, body: { ok: true, employeeId: '902216', name: 'Ben Hsing', token: 'tok1' } };
      if (b.account === 'banned') return { status: 403, body: { ok: false, error: 'banned' } };
      return { status: 401, body: { ok: false, error: 'wrongPassword' } };
    }
    return { status: 404 };
  };
  calls.length = 0;
  const ok = await api.signIn(' 902216 ', 'pw');
  check(ok.ok && ok.employeeId === '902216' && ok.name === 'Ben Hsing' && ok.token === 'tok1', 'sign-in ok → id, real name, token', ok);
  const c = calls[0];
  check(c.method === 'POST' && c.headers['X-PE'] === '1' && c.credentials === 'same-origin' && c.body.account === '902216', 'sign-in: POST, X-PE: 1, same-origin cookie, trimmed account', c);
  check((await api.signIn('902216', 'no')).reason === 'bad', 'sign-in: a wrong password (401 wrongPassword) → bad');
  check((await api.signIn('banned', 'pw')).reason === 'banned', 'sign-in: 403 banned → banned');
  check((await api.signIn('', 'x')).reason === 'missing' && calls.length === 3, 'sign-in: an empty account is not sent');
  throttled = true;
  const th = await api.signIn('902216', 'pw');
  check(th.reason === 'throttled' && th.retryAfter === 300, 'sign-in: 429 → throttled with the wait', th);
  server = async () => 'network';
  check((await api.signIn('902216', 'pw')).reason === 'network', 'sign-in: unreachable → network');
  server = async () => ({ status: 502, body: undefined });
  check((await api.signIn('902216', 'pw')).reason === 'server', 'sign-in: 502 → server');
  server = async (m, p) => (p === 'api/online/auth/me' ? { status: 200, body: { ok: true, employeeId: '902216', name: 'Ben Hsing' } } : { status: 404 });
  const me = await api.whoAmI();
  check(me && me.name === 'Ben Hsing', 'whoAmI: the cookie session', me);
  server = async () => ({ status: 200, body: { ok: true, signedIn: false } });
  check(await api.whoAmI() === null, 'whoAmI: signedIn false → null');
  server = async () => ({ status: 200, body: { ok: true, signedIn: true, employeeId: '902216', name: 'Ben Hsing', token: 't', prefs: { avatar: 'a1' } } });
  const me2 = await api.whoAmI();
  check(me2 && me2.token === 't' && me2.prefs.avatar === 'a1', 'whoAmI: token and prefs from the service', me2);
  calls.length = 0; server = async () => ({ status: 200, body: { ok: true } });
  await api.signOut();
  check(calls[0].method === 'POST' && calls[0].headers['X-PE'] === '1' && calls[0].path === 'api/online/auth/signout', 'sign-out: POST with X-PE', calls[0]);
}

// ---------------------------------------------------------------- voice gating (before online mode: laptop mode)
{
  check(voice.onSay({ t: 'say', seat: 'pbp', clip: 'c0', text: 'hi', ms: 1000 }) === 'ignored', 'laptop mode: say is ignored');
  voice.unlockVoice();
  check(audio.contexts === 0 && !calls.some((c) => c.path.includes('/speech/')), 'laptop mode: no AudioContext, no clip fetched', audio);
}

// ---------------------------------------------------------------- prefs round trip
{
  const puts = [];
  op.prefsState.saver = async (p) => { puts.push(p); return true; };
  base.savePrefs({ lang: 'zh-TW' }); base.setLang('zh-TW');
  const loaded = await op.startPrefs({ loader: async () => ({ avatar: 'm-cool-02', car: 'gingersnap', paint: 7, talent: 'iceRink', lang: 'en', gfx: 'low', voiceMute: true }) });
  check(loaded && base.getLang() === 'en', 'prefs: the language is applied', base.getLang());
  check(gpu.graphicsPref() === 'low', 'prefs: the graphics level is applied', gpu.graphicsPref());
  check(base.prefs.voiceMute === true && base.prefs.avatarId === 'm-cool-02', 'prefs: voice mute and avatar are applied', { m: base.prefs.voiceMute, a: base.prefs.avatarId });
  await op.flushPrefs();
  check(puts.length === 0, 'prefs: nothing is written back right after loading', puts);
  // the kart pick preset
  const sent = [];
  S.phase = 'pick'; S.playerId = 1;
  S.you = { id: 1, car: 'dasher', paint: 3, talent: 'sugarRush', playing: true };
  S.st = { playing: true, round: 2, minigame: { id: 'rally' }, players: [S.you, { id: 2, paint: 7, playing: true, left: false }] };
  const want = op.presetPick((m) => sent.push(m));
  check(want && want.car === 'gingersnap' && want.talent === 'iceRink' && !('paint' in want), 'pick preset: car and talent; a colour another player holds is not asked for', want);
  check(op.presetPick((m) => sent.push(m)) === false && sent.length === 1, 'pick preset: once per round');
  S.st = { ...S.st, round: 3, players: [S.you] };
  check(op.presetPick((m) => sent.push(m)).paint === 7, 'pick preset: the saved colour when it is free');
  // what the player picks is saved, once, with every field
  storeSend({ t: 'pick', paint: 11 });
  storeSend({ t: 'pick', car: 'snowplow' });
  storeSend({ t: 'setAvatar', avatarId: 'f-cute-01' });
  await op.flushPrefs();
  const p = puts[puts.length - 1];
  check(puts.length === 1 && p.paint === 11 && p.car === 'snowplow' && p.avatar === 'f-cute-01' && p.talent === 'iceRink' && p.lang === 'en' && p.gfx === 'low' && p.voiceMute === true,
    'prefs: one PUT with all fields after a burst of picks', puts);
  gpu.setGraphicsPref('high');
  await op.flushPrefs();
  check(puts.length === 2 && puts[1].gfx === 'high', 'prefs: a graphics change is saved', puts[1]);
  await op.flushPrefs();
  check(puts.length === 2, 'prefs: no PUT when nothing changed');
  // the real PUT body
  calls.length = 0; server = async () => ({ status: 200, body: { ok: true } });
  await api.savePrefsRemote({ avatar: 'a', car: 'b', paint: 1, talent: 't', lang: 'en', gfx: 'auto', voiceMute: false, junk: 1 });
  const c = calls[0];
  check(c.method === 'PUT' && c.path === 'api/online/me/prefs' && c.headers['X-PE'] === '1' && Object.keys(c.body).sort().join() === 'avatar,car,gfx,lang,paint,talent,voiceMute', 'prefs: PUT api/online/me/prefs with X-PE and exactly the contract fields', c);
  server = async () => ({ status: 200, body: { avatar: 'x', paint: 2, extra: 1, voiceMute: false } });
  const lp = await api.loadPrefs();
  check(lp.avatar === 'x' && lp.paint === 2 && lp.voiceMute === false && !('extra' in lp), 'prefs: GET keeps the contract fields', lp);
}

// ---------------------------------------------------------------- voice in online mode
{
  S.phase = 'lobby'; S.st = { playing: false, minigame: null }; S.you = { id: 1 };
  voice.enableVoice((clip) => api.speechUrl(clip), true);
  base.savePrefs({ voiceMute: false });
  server = async () => ({ status: 200, body: {} });
  calls.length = 0;
  check(voice.onSay({ t: 'say', seat: 'pbp', clip: 'line-1', text: 'Hello!', ms: 1000 }) === 'queued', 'online: say is queued for playing');
  await settle(40);
  check(audio.contexts === 1 && audio.starts === 1 && calls.some((c) => c.path === 'api/online/speech/line-1.ogg'), 'online: the clip is fetched from api/online/speech/{clip}.ogg and played', { audio, calls: calls.map((c) => c.path) });
  check(voice.voiceState.captionItem && voice.voiceState.captionItem.text === 'Hello!', 'online: the caption is up');
  check(voice.onSay({ t: 'say', seat: 'pbp', clip: 'line-1', text: 'Hello!', ms: 1000 }) === 'dup', 'online: the same clip twice (socket + TV feed) plays once');
  voice.setVoiceMuted(true);
  const starts = audio.starts;
  check(voice.onSay({ t: 'say', seat: 'col', clip: 'line-2', text: 'Muted', ms: 1000 }) === 'caption', 'muted: caption only');
  await settle(30);
  check(audio.starts === starts, 'muted: nothing plays');
  check(!fx.soundAllowed(), 'fx.js soundAllowed is unchanged by online mode (the lobby stays silent for game sounds)');
  voice.setVoiceMuted(false);
  doc.hidden = true;
  check(voice.onSay({ t: 'say', seat: 'col', clip: 'line-3', text: 'Hidden', ms: 1000 }) === 'caption', 'a hidden page: caption only');
  doc.hidden = false;
  // cut: the new line stops the one playing
  let stops = 0;
  voice.voiceState.playing = { item: {}, src: { stop() { stops++; } } };
  voice.onSay({ t: 'say', seat: 'pbp', clip: 'line-4', text: 'Cut in', ms: 800, cut: true });
  check(stops === 1, 'cut: the line before stops at once');
  // the service with the voice off: clip-less lines are captions
  check(voice.onSay({ t: 'say', seat: 'pbp', clip: null, text: 'No clip', ms: 800 }) === 'caption', 'a line without a clip: caption only');
}

// ---------------------------------------------------------------- connection: laptop mode vs online
{
  const hello = () => ({ t: 'hello', playerKey: 'k' });
  sockets.length = 0;
  const lap = net.connect('ABCD', { hello, onMessage() { }, onState() { } }, { direct: false });
  const s1 = sockets[0];
  check(s1 && rel(s1.url) === 'api/play?room=ABCD', 'laptop mode: the relay socket api/play?room=ABCD', s1 && s1.url);
  s1.open(); s1.recv({ t: 'ready', peer: 'p1' });
  check(s1.sent.some((m) => m.t === 'link') && s1.sent.some((m) => m.t === 'msg' && m.m.t === 'hello'), 'laptop mode: relay envelopes (link, msg{hello})', s1.sent);
  lap.close();
  sockets.length = 0;
  const states = [];
  const on = net.connect('ONLINE', { hello: () => ({ t: 'hello', playerKey: 'k', auth: 'tok1' }), onMessage() { }, onState: (s, d) => states.push([s, d.reason]) }, { online: { url: 'online/ws', auth: () => 'tok 1' } });
  const s2 = sockets[0];
  check(s2 && rel(s2.url) === 'online/ws?auth=tok+1', 'online: online/ws with the auth= query', s2 && s2.url);
  s2.open();
  check(s2.sent[0] && s2.sent[0].t === 'hello' && s2.sent[0].auth === 'tok1', 'online: the bare protocol, hello first with the token', s2.sent);
  check(on.directEnabled === false, 'online: no WebRTC');
  // the round trip for the kart prediction: a ping right after the hello (and every 2 s), the pong read here, not handed to the page
  const ping = s2.sent.find((m) => m.t === 'ping');
  check(ping && typeof ping.at === 'number', 'online: a ping with its clock right after the hello', s2.sent);
  const delivered = [];
  on.handlers.onMessage = (m) => delivered.push(m);
  s2.recv({ t: 'pong', at: performance.now() - 180 });
  check(on.rtt >= 170 && on.rtt < 400, 'online: the pong sets the round trip', on.rtt);
  for (const ms of [190, 2900, 175]) s2.recv({ t: 'pong', at: performance.now() - ms });
  check(on.rtt >= 170 && on.rtt < 400, 'online: one stalled pong does not move it (median)', on.rtt);
  check(!delivered.some((m) => m.t === 'pong'), 'online: pongs are not handed to the page', delivered);
  s2.shut(4401);
  check(states.some(([s, r]) => s === 'offline' && r === 'auth') && sockets.length === 1, 'online: 4401 → offline, reason auth, no reconnect', states);
  on.close();
}

console.log(`online-node: ${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
