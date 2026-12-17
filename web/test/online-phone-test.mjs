// The phone page's online mode end to end, in headless Chrome or Edge (DevTools protocol, no library) against web/test/online-stub.mjs
// (started here; a stub of the online service: config, TMC sign-in, prefs, speech clips and the phone WebSocket):
//   - mode detection: no room code + api/online/config answers → online mode; a desktop (no touch) goes straight to the TV view
//     without signing in; `?room=` is laptop mode exactly as before (no config request, the relay socket api/play?room=…);
//   - TMC sign-in: a plain form (no popup), X-PE header, wrong password → message, then the real name; the cookie is remembered (a
//     reload goes straight in), the token rides in hello and the socket's `auth=` query;
//   - prefs: loaded after sign-in (language, avatar → auto-join), a kart pick is preset from them, changes are saved back;
//   - the online lobby (rotation strip, status, ranking, watch switch), the host voice (`say` → caption + WebAudio clip; muted in the
//     settings → caption only), the "Watch the TV view" switch (`watch {on}`) and the rotation podium.
// Screenshots go to <out> (default .local/shots/online).
//   node web/test/online-phone-test.mjs [out]        (portable node: .local/tools/node-v26.15.0-win-x64/node.exe; CHROME=path to override)
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const out = path.resolve(process.argv[2] || path.join(here, '..', '..', '.local', 'shots', 'online'));
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.log('online-phone: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
fs.mkdirSync(out, { recursive: true });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const srvPort = 47830 + Math.floor(Math.random() * 60);
const srv = spawn(process.execPath, [path.join(here, 'online-stub.mjs'), String(srvPort)], { stdio: 'ignore' });
const port = 9300 + Math.floor(Math.random() * 500);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-online-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', '--autoplay-policy=no-user-gesture-required', 'about:blank'], { stdio: 'ignore' });
const stop = () => { try { proc.kill(); } catch { /* */ } try { srv.kill(); } catch { /* */ } };
let ver = null;
for (let i = 0; i < 60 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch { /* starting */ } }
if (!ver) { console.error('browser did not start'); stop(); process.exit(1); }
const base = `http://127.0.0.1:${srvPort}`;
for (let i = 0; i < 50; i++) { try { if ((await fetch(base + '/__stub/log')).ok) break; } catch { /* */ } await sleep(100); }
const ctl = async (p, body) => (await fetch(base + '/__stub/' + p, body ? { method: 'POST', body: JSON.stringify(body) } : {})).json();

const ws = new WebSocket(ver.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener('open', r, { once: true }));
let id = 0; const pend = new Map();
const pageErrors = [];
ws.addEventListener('message', (ev) => {
  const m = JSON.parse(ev.data);
  if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
  else if (m.method === 'Runtime.exceptionThrown') pageErrors.push(m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });

let failed = 0, passed = 0;
const check = (ok, what, got) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what + (got !== undefined ? '  got ' + JSON.stringify(got).slice(0, 400) : '')); } return ok; };

const PHONE_UA = 'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36';
const DESK_UA = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36';
async function open(url, { phone = true, w = 390, hgt = 844 } = {}) {
  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
  await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
  await call('Emulation.setUserAgentOverride', { userAgent: phone ? PHONE_UA : DESK_UA }, sessionId);
  await call('Emulation.setDeviceMetricsOverride', { width: phone ? w : 1280, height: phone ? hgt : 800, deviceScaleFactor: phone ? 2 : 1, mobile: phone }, sessionId);
  if (phone) await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }, sessionId);
  await call('Page.navigate', { url }, sessionId);
  const page = { targetId, sessionId };
  page.eval = async (expr, gesture = false) => {
    const r = await call('Runtime.evaluate', { expression: expr, awaitPromise: true, returnByValue: true, userGesture: gesture }, sessionId);
    if (r.exceptionDetails) throw new Error('eval: ' + (r.exceptionDetails.exception?.description || r.exceptionDetails.text));
    return r.result.value;
  };
  page.wait = async (expr, ms = 8000) => { const t0 = Date.now(); while (Date.now() - t0 < ms) { try { if (await page.eval(expr)) return true; } catch { /* loading */ } await sleep(100); } return false; };
  page.shot = async (name) => { const { data } = await call('Page.captureScreenshot', { format: 'png' }, sessionId); fs.writeFileSync(path.join(out, name + '.png'), Buffer.from(data, 'base64')); };
  page.close = () => call('Target.closeTarget', { targetId });
  return page;
}
const screen = "document.getElementById('screen') && document.getElementById('screen').dataset.screen";
const PLAYERS = (me) => [
  { id: 2, name: 'Bot Holly', avatarId: 'f-cute-02', points: 30, rank: 1, connected: true, isBot: true, joinSeq: 2, slot: 1, playing: true },
  { id: 5, name: 'Chen Mei', avatarId: 'f-cool-03', points: 18, rank: 2, connected: true, joinSeq: 5, slot: 4, playing: true },
  { id: 3, name: 'Bot Ivy', avatarId: 'm-evil-01', points: 12, rank: 3, connected: true, isBot: true, joinSeq: 3, slot: 2, playing: true },
  me,
];

try {
  // ---------------------------------------------------------------- 1. laptop mode is untouched
  {
    const p = await open(`${base}/PartyElephant/?room=ABCD&nodev`);
    await p.wait(`${screen} === 'connect'`);
    await sleep(600);
    const log = await ctl('log');
    check(!log.requests.some((r) => r.includes('/api/online/')), 'laptop mode: no online API request', log.requests.filter((r) => r.includes('api')));
    check(log.wsUrls.some((u) => u === '/PartyElephant/api/play?room=ABCD'), 'laptop mode: the relay socket api/play?room=ABCD', log.wsUrls);
    check(!log.wsUrls.some((u) => u.includes('online/ws')), 'laptop mode: never the online socket', log.wsUrls);
    check(!(await p.eval("document.body.classList.contains('online')")), 'laptop mode: body is not .online');
    check(!(await p.eval("!!document.querySelector('.ol-admin-link')")), 'laptop mode: no Admin control');
    await p.eval("document.body.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true }))");
    await sleep(400);
    const log2 = await ctl('log');
    check(!log2.requests.some((r) => r.includes('/audio/online/')), 'laptop mode: no online game audio request (music, crowd, effects)', log2.requests.filter((r) => r.includes('/audio/')));
    check(!(await p.eval("!!globalThis.__peGameAudio")), 'laptop mode: the game audio is never switched on');
    await p.close();
    await ctl('reset');
  }
  // ---------------------------------------------------------------- 2. desktop: the TV view at once, no sign-in
  {
    const p = await open(`${base}/PartyElephant/`, { phone: false });
    check(await p.wait("document.documentElement.classList.contains('tv-on') && !!document.querySelector('.tv')", 10000), 'desktop: the TV view (js/tv/tv.js)');
    const log = await ctl('log');
    check(!log.requests.some((r) => r.includes('auth/signin')) && !log.requests.some((r) => r.includes('me/prefs')), 'desktop: no sign-in (only the cookie check for the Admin control)', log.requests.filter((r) => r.includes('auth')));
    check(log.wsUrls.every((u) => u.includes('role=tv')), 'desktop: only the TV feed socket, no phone socket', log.wsUrls);
    await sleep(1500);
    await p.shot('desktop-tv');
    await p.close();
    await ctl('reset');
  }
  // ---------------------------------------------------------------- 3. phone: sign-in, prefs, lobby, voice, watch, podium
  {
    const p = await open(`${base}/PartyElephant/`);
    check(await p.wait(`${screen} === 'signin'`), 'phone: the sign-in screen', await p.eval(screen).catch(() => null));
    check(await p.eval("!!document.querySelector('form.ol-signin-form input[type=password][autocomplete=current-password]')"), 'sign-in: a plain form with a password field');
    await p.shot('signin');
    const fill = (a, pw) => p.eval(`(() => { const f = document.querySelector('form.ol-signin-form'); f.querySelector('#ol-account').value = ${JSON.stringify(a)}; f.querySelector('#ol-password').value = ${JSON.stringify(pw)}; f.requestSubmit(); return true; })()`, true);
    await fill('902216', 'nope');
    check(await p.wait("(document.querySelector('#ol-signin-error') || {}).textContent"), 'sign-in: a wrong password shows the message in the form');
    check(await p.eval("document.activeElement && document.activeElement.id") === 'ol-password' && await p.eval("document.querySelector('#ol-account').value") === '902216', 'sign-in: account kept, password focused');
    await p.shot('signin-wrong');
    let log = await ctl('log');
    check(log.signins.length === 1 && log.signins[0].account === '902216', 'sign-in: posted the account', log.signins);
    await fill('902216', 'pw');
    check(await p.wait(`${screen} === 'olobby'`, 10000), 'sign-in → prefs avatar → auto-join → the online lobby', await p.eval(screen).catch(() => null));
    log = await ctl('log');
    const hello = log.hellos[log.hellos.length - 1];
    check(hello && /^tok-902216-/.test(hello.auth || ''), 'hello carries the auth token', hello);
    check(hello && /^tok-902216-/.test(hello.queryAuth || ''), 'the socket URL carries auth=', log.wsUrls);
    check(hello && hello.lang === 'en', 'prefs: the saved language (en) is used before connecting', hello);
    check(log.players.some((x) => x.key === 'tmc:902216' && x.avatarId === 'm-cool-02'), 'prefs: the stored avatar joins at once (no join screen)', log.players);
    check(!log.msgs.some((m) => m.t === 'setName'), 'TMC: the phone never sends a name');
    check(await p.eval("document.documentElement.lang") === 'en', 'prefs: page language en');
    check(await p.eval("(document.querySelector('.hdr-name b.name') || {}).textContent") === 'Ben Hsing', 'the real name in the header', await p.eval("(document.querySelector('.hdr') || {}).textContent"));
    // a running rotation, late joiner
    const me = (await ctl('log')).players.find((x) => x.key === 'tmc:902216');
    await ctl('state', { phase: 'playing', round: 2, rounds: 3, minigame: { id: 'pop', nameEn: 'Jingle Pop', nameZh: '叮噹爆爆樂', controls: 'drive' }, phaseEndsIn: 74, players: PLAYERS({ ...me, late: true, playing: false, rank: 4, points: 0 }) });
    await p.wait("document.querySelector('.ol-lobby[data-variant=late]')");
    check(await p.eval("document.querySelectorAll('.ol-rot-item').length") === 3, 'lobby: the rotation strip has the 3 games');
    check(await p.eval("!!document.querySelector('.ol-rot-item.ol-now')"), 'lobby: the current game is marked');
    check(await p.eval("!!document.querySelector('.ol-watch input')"), 'lobby: the watch switch');
    // the admin (auth/me admin:true): a crown in the lobby header, opening the admin UI on the same origin
    if (!check(await p.wait("document.querySelector('#hdr .ol-admin-header')"), 'admin: the crown in the lobby header')) console.log('  debug:', await p.eval("(async () => { const m = await import(new URL('js/online/adminlink.js', location.href).href); return JSON.stringify({ admin: m.hasAdminAccess(), screen: document.body.dataset.screen, hdr: document.getElementById('hdr').className }); })()"), (await ctl('log')).requests.filter((r) => r.includes('auth')));
    check(await p.eval("new URL(document.querySelector('#hdr .ol-admin-header').href).pathname") === '/PartyElephant/admin/', 'admin: the link opens /PartyElephant/admin/');
    check(await p.eval("(async () => { const m = await import(new URL('js/online/adminlink.js', location.href).href); const a = m.adminTvButton({ phone: false }), b = m.adminTvButton({ phone: true }); return !!a && a.textContent.trim() === 'Admin' && !!b && !b.textContent.trim(); })()"), 'admin: the shared TV-view buttons (desktop pill, phone crown)');
    await sleep(500);
    await p.shot('lobby-late');
    // host voice: a tap unlocks audio, a `say` plays and shows its caption
    await p.eval("document.querySelector('.ol-rot').dispatchEvent(new PointerEvent('pointerdown', { bubbles: true })), true", true);
    await sleep(200);
    await ctl('send', { t: 'say', seat: 'pbp', clip: 'line-001', text: 'Chen Mei takes the lead in Jingle Pop!', ms: 2400 });
    check(await p.wait("document.querySelector('.ol-page-slot .ol-cap.ol-on')"), 'voice: the caption shows in the lobby band');
    check(await p.wait("(window.__peVoice && window.__peVoice.log || []).some((x) => x.k === 'play' && x.clip === 'line-001')", 4000), 'voice: the clip played', await p.eval("window.__peVoice && window.__peVoice.log"));
    await p.shot('caption-lobby');
    // mute in the settings → the next line is a caption only; the mute is saved to the prefs
    await p.eval("document.querySelector('.hdr .gear').click(), true", true);
    await p.wait("document.querySelector('.sheet.settings')");
    await sleep(300);
    await p.shot('settings');
    check(await p.eval("!!document.querySelector('.sheet.settings .ol-admin-row a.ol-admin-open')"), 'admin: the Admin card in the settings sheet');
    await p.eval("document.querySelector('.ol-admin-row').scrollIntoView({ block: 'end' }), true");
    await sleep(300);
    await p.shot('settings-account');
    const toggled = await p.eval("(() => { const i = document.querySelector('.sheet.settings .set-row.ol-voice .tgl input'); if (!i) return false; i.click(); return true; })()", true);
    check(toggled, 'settings: the Host voice row');
    await p.eval("document.querySelector('.sheet-x button, .sheet-x label').click(), true", true);
    await ctl('send', { t: 'say', seat: 'col', clip: 'line-002', text: 'Muted, but you can still read me.', ms: 1500 });
    await sleep(600);
    const vlog = await p.eval('window.__peVoice.log');
    check(vlog.some((x) => x.k === 'caption' && x.clip === 'line-002') && !vlog.some((x) => x.k === 'play' && x.clip === 'line-002'), 'voice: muted → caption only', vlog);
    await sleep(1500);
    log = await ctl('log');
    check(log.prefsPuts.some((x) => x.prefs.voiceMute === true), 'prefs: the voice mute is saved', log.prefsPuts);
    // kart pick: preset from the saved car / talent / paint
    await ctl('state', { phase: 'pick', round: 3, minigame: { id: 'rally', nameEn: 'Jingle Rally', nameZh: '叮噹拉力', controls: 'drive' }, phaseEndsIn: 30, players: PLAYERS({ ...me, late: false, playing: true, paint: 1, talent: 'sugarRush', car: 'dasher' }) });
    await p.wait(`${screen} === 'pick'`);
    await sleep(500);
    log = await ctl('log');
    const pick = log.msgs.find((m) => m.t === 'pick');
    check(pick && pick.car === 'gingersnap' && pick.talent === 'iceRink' && pick.paint === 7, 'prefs: the kart pick is preset', pick);
    // a pick the player makes is saved
    await p.eval("(() => { const b = document.querySelectorAll('.pk-sw')[11]; b.click(); return true; })()", true);
    await sleep(1600);
    log = await ctl('log');
    check(log.prefsPuts.some((x) => x.prefs.paint === 11), 'prefs: a new colour is saved', log.prefsPuts.map((x) => x.prefs.paint));
    // the portrait controller (Sizzle Cube): the caption has its own band above the title row, the controls do not move
    await ctl('state', { phase: 'practice', round: 3, minigame: { id: 'sizzle', nameEn: 'Sizzle Cube', nameZh: '滋滋骰子牛', controls: 'panflick' }, phaseEndsIn: 40, players: PLAYERS({ ...me, late: false, playing: true }) });
    check(await p.wait(`${screen} === 'play'`), 'sizzle: the controller', await p.eval(screen));
    await sleep(600);
    await p.eval("(() => { const x = document.querySelector('.sheet-x button, .sheet-x label'); if (x) x.click(); return true; })()", true);
    await sleep(300);
    const ctlBefore = await p.eval("JSON.stringify(document.querySelector('.ctl').getBoundingClientRect())");
    await ctl('send', { t: 'say', seat: 'pbp', clip: 'line-010', text: 'Flip it now, Ben! The cube is golden.', ms: 4000 });
    check(await p.wait("document.querySelector('.ol-play-slot .ol-cap.ol-on')"), 'controller: the caption in its band above the title');
    await sleep(400);
    check(await p.eval("JSON.stringify(document.querySelector('.ctl').getBoundingClientRect())") === ctlBefore, 'controller: a caption never moves the controls');
    await p.shot('caption-controller');
    // Jingle Rally, landscape: the caption sits in the gap between the HUD clusters (hidden while the banner or a button is in the way)
    await call('Emulation.setDeviceMetricsOverride', { width: 844, height: 390, deviceScaleFactor: 2, mobile: true, screenOrientation: { type: 'landscapePrimary', angle: 90 } }, p.sessionId);
    await ctl('state', { phase: 'practice', round: 1, minigame: { id: 'rally', nameEn: 'Jingle Rally', nameZh: '叮噹飆車', controls: 'drive' }, phaseEndsIn: 50, players: PLAYERS({ ...me, late: false, playing: true }) });
    check(await p.wait("document.querySelector('.ra-topmid .ol-drive-slot')"), 'drive: a caption slot inside the HUD gap');
    await sleep(800);
    await p.eval("(() => { const x = document.querySelector('.sheet-x button, .sheet-x label'); if (x) x.click(); return true; })()", true);
    await sleep(300);
    await ctl('send', { t: 'say', seat: 'col', clip: 'line-011', text: 'Three laps of Santa\'s Workshop Run. Mind the ice!', ms: 5000 });
    check(await p.wait("document.querySelector('.ol-drive-slot .ol-cap.ol-on')"), 'drive: the caption shows in the slot');
    await sleep(700);
    check(await p.eval("document.querySelector('.ol-drive-slot').classList.contains('ol-blocked')"), 'drive: practice — the Rules / Ready buttons own the gap, the caption steps aside');
    // the race: the gap is free, the caption shows
    await ctl('state', { phase: 'playing', phaseEndsIn: null });
    await sleep(500);
    await ctl('send', { t: 'say', seat: 'pbp', clip: 'line-012', text: 'Ben slides past two karts into third!', ms: 5000 });
    await sleep(900);
    check(await p.eval("!document.querySelector('.ol-drive-slot').classList.contains('ol-blocked') && !!document.querySelector('.ol-drive-slot .ol-cap.ol-on')"), 'drive: racing — the caption shows in the HUD gap');
    await p.shot('caption-drive');
    await call('Emulation.setDeviceMetricsOverride', { width: 390, height: 844, deviceScaleFactor: 2, mobile: true, screenOrientation: { type: 'portraitPrimary', angle: 0 } }, p.sessionId);
    // the round results: "Next round in 14 s" counts down on the phone itself. The server sends the state once (it resends only on a
    // change), with phaseEndsMs, the exact time left; the number must keep falling with no new message (it stood at 14 on a real phone).
    const secondsIn = (sel) => `(() => { const m = /(\\d+)/.exec((document.querySelector(${JSON.stringify(sel)}) || {}).textContent || ''); return m ? +m[1] : null; })()`;
    await ctl('state', { phase: 'roundResults', round: 2, rounds: 3, lastRound: false, phaseEndsIn: 14, phaseEndsMs: 13950,
      lastResults: { round: 2, minigameId: 'rally', placements: [{ playerId: 5, place: 1, points: 10 }, { playerId: me.id, place: 2, points: 7 }] },
      players: PLAYERS({ ...me, playing: true, rank: 3, points: 16 }) });
    check(await p.wait(`${screen} === 'results'`), 'round results: the results screen', await p.eval(screen));
    const statesBefore = (await ctl('log')).msgs.length;
    const r0 = await p.eval(secondsIn('.screen.results p.next'));
    await sleep(2300);
    const r1 = await p.eval(secondsIn('.screen.results p.next'));
    await sleep(1000);
    const r2 = await p.eval(secondsIn('.screen.results p.next'));
    check(r0 === 14 && r1 >= 11 && r1 <= 12 && r2 === r1 - 1, 'round results: "next round in" counts down every second without a new state (14 → 12 → 11)', [r0, r1, r2]);
    // (the RTT ping every 2 s, net/connection.js, is not the countdown's)
    check((await ctl('log')).msgs.slice(statesBefore).filter((m) => m.t !== 'ping').length === 0, 'round results: the countdown needs nothing from the phone either');
    // the rotation podium: an older server without phaseEndsMs (whole seconds only) still counts down
    await ctl('state', { phase: 'podium', phaseEndsIn: 18, phaseEndsMs: null, lastResults: null, players: PLAYERS({ ...me, playing: false, rank: 4, points: 9 }) });
    check(await p.wait(`${screen} === 'opodium'`), 'the rotation podium', await p.eval(screen));
    // (the TV's podium on the phone, online/podium.js: the countdown is the TV's footer chip; web/test/online-podium-test.mjs tests the rest)
    await p.wait("/\\d/.test((document.querySelector('.ol-tvpod .tv-foot-right') || {}).textContent || '')");
    const q0 = await p.eval(secondsIn('.ol-tvpod .tv-foot-right'));
    await sleep(2200);
    const q1 = await p.eval(secondsIn('.ol-tvpod .tv-foot-right'));
    check(q0 >= 17 && q0 <= 18 && q1 >= 15 && q1 <= 16, 'podium: "next rotation starts in" counts down on the phone (18 → 16)', [q0, q1]);
    await p.shot('podium');
    // watch the TV view
    await ctl('state', { phase: 'lobby', round: 0, minigame: null, phaseEndsIn: null, players: PLAYERS({ ...me, rank: 0, points: 0 }) });
    await p.wait(`${screen} === 'olobby'`);
    await ctl('send', { t: 'say', seat: 'col', clip: 'line-003', text: 'Next up, Jingle Rally. Pick a fast car!', ms: 5000 });
    await sleep(500);
    await p.shot('lobby-idle');
    await p.eval("(() => { const i = document.querySelector('.ol-watch input'); i.click(); return true; })()", true);
    check(await p.wait(`${screen} === 'tv'`), 'watch: the TV view');
    check(await p.wait("document.documentElement.classList.contains('tv-on') && !!document.querySelector('.tv .tv-shell .ol-tv-back')", 10000), 'watch: the TV view is up with Back to playing in its tool cluster');
    await sleep(400);
    log = await ctl('log');
    check(log.msgs.some((m) => m.t === 'watch' && m.on === true), 'watch: {t:watch, on:true} sent', log.msgs.filter((m) => m.t === 'watch'));
    await p.shot('watch-tv');
    await p.eval("(document.querySelector('.ol-tv-back') || document.querySelector('.ol-tv-missing .btn')).click(), true", true);
    check(await p.wait(`${screen} === 'olobby'`), 'watch: back to playing');
    log = await ctl('log');
    check(log.msgs.some((m) => m.t === 'watch' && m.on === false), 'watch: {t:watch, on:false} sent');
    // a reload goes straight in (the cookie is remembered)
    await call('Page.reload', {}, p.sessionId);
    check(await p.wait(`${screen} === 'olobby'`, 10000), 'reload: signed in by the cookie, back in the lobby', await p.eval(screen).catch(() => null));
    await p.close();
  }
  // ---------------------------------------------------------------- 5. a guest watches from the sign-in screen (Chinese), and comes back
  {
    await ctl('reset');
    const p = await open(`${base}/PartyElephant/?profile=guest`, { w: 360, hgt: 780 });
    await p.wait(`${screen} === 'signin'`);
    await p.eval("localStorage.setItem('pe.v1.guest', JSON.stringify({ ...JSON.parse(localStorage.getItem('pe.v1.guest') || '{}'), lang: 'zh-TW' })), true");
    await call('Page.reload', {}, p.sessionId);
    check(await p.wait(`${screen} === 'signin' && document.documentElement.lang === 'zh-TW'`), 'zh-TW: the sign-in screen');
    await sleep(500);
    await p.shot('signin-zh');
    await p.eval("document.querySelector('.ol-signin-watch').click(), true", true);
    check(await p.wait(`${screen} === 'tv'`), 'guest: the TV view without signing in');
    await p.wait("document.querySelector('.ol-tv-missing .btn, .ol-tv-back')", 10000);
    await sleep(1200);
    check((await p.eval("(document.querySelector('.ol-tv-missing .btn, .ol-tv-back') || {}).textContent")) === '回到登入畫面', 'guest: the way back says Back to sign-in', await p.eval("(document.querySelector('.ol-tv-missing .btn, .ol-tv-back') || {}).textContent"));
    await p.shot('tv-guest-zh');
    await p.eval("document.querySelector('.ol-tv-missing .btn, .ol-tv-back').click(), true", true);
    check(await p.wait(`${screen} === 'signin'`), 'guest: back to sign-in');
    const log = await ctl('log');
    check(!log.msgs.some((m) => m.t === 'watch'), 'guest: no watch message (never joined)', log.msgs);
    await p.close();
  }
  // ---------------------------------------------------------------- 6. a stale token (cookies dropped): the socket closes 4401 → sign in again
  {
    await ctl('reset');
    const p = await open(`${base}/PartyElephant/?profile=stale`);
    await p.wait(`${screen} === 'signin'`);
    await p.eval("localStorage.setItem('pe.v1.stale', JSON.stringify({ ...JSON.parse(localStorage.getItem('pe.v1.stale') || '{}'), onlineAuth: { employeeId: '902216', name: 'Ben Hsing', token: 'expired' } })), document.cookie = 'pe_auth=; Path=/PartyElephant; Max-Age=0', true");
    await call('Page.reload', {}, p.sessionId);
    await sleep(1500);
    check(await p.wait(`${screen} === 'signin'`, 8000), '4401: back to the sign-in screen', await p.eval(screen).catch(() => null));
    const log = await ctl('log');
    check(log.wsUrls.some((u) => u.includes('auth=expired')), '4401: the remembered token was tried on the socket', log.wsUrls);
    check(await p.eval("!JSON.parse(localStorage.getItem('pe.v1.stale')).onlineAuth"), '4401: the stale token is forgotten');
    await p.close();
  }
  // ---------------------------------------------------------------- 4. the join screen in TMC mode (no prefs: Ada picks an avatar; no name box)
  {
    await ctl('reset');
    const p = await open(`${base}/PartyElephant/?profile=ada`, { w: 360, hgt: 760 });
    await p.wait(`${screen} === 'signin'`);
    await p.eval(`(() => { const f = document.querySelector('form.ol-signin-form'); f.querySelector('#ol-account').value = 'ada@tmcnet.com.tw'; f.querySelector('#ol-password').value = 'pw'; f.requestSubmit(); return true; })()`, true);
    check(await p.wait(`${screen} === 'join'`, 10000), 'no saved avatar: the join screen', await p.eval(screen).catch(() => null));
    check(await p.eval("!document.querySelector('.name-input') && (document.querySelector('.ol-realname') || {}).textContent === 'Ada Lin'"), 'join: the real name, no name box');
    check(!(await p.eval("!!document.querySelector('.ol-admin-link')")), 'not an admin: no Admin control');
    await sleep(500);
    await p.shot('join-tmc');
    await p.close();
  }
} catch (e) {
  failed++; console.log('FAIL  ' + (e && e.stack || e));
} finally {
  stop();
}
if (pageErrors.length) { console.log('page errors:\n  ' + pageErrors.slice(0, 8).join('\n  ')); }
check(!pageErrors.length, 'no page errors');
console.log(`online-phone: ${passed} passed, ${failed} failed (screenshots: ${out})`);
process.exit(failed ? 1 : 0);
