// Dev harness: a headless Chrome / Edge phone (landscape, mobile emulation, DevTools protocol, no library) plays a REAL Jingle Rally race
// against a local dev server with bots, driven by an in-page autopilot, and shoots the phone's screen near chosen spots of the track.
// It also acts as the TV (the display client, like web/test/drive-host.mjs), so nothing else is needed:
//   set Transport__EnableCloud=false
//   dotnet run --project src/PartyElephant.Server -- --dev --bots 8 --no-network --fresh --data <empty dir>
//   node web/test/rally-live-phone.mjs [options]
// Options (all optional):
//   --out <dir>            screenshots + log (default .local/shots/live-phone)
//   --base <url>           phone page origin (default http://localhost:47801)      --display <port>  the TV port (default 47800)
//   --models full|low|light  the phone's graphics (?models=); default: its own decision       --size 860x412  (CSS px, DPR 1)
//   --laps <n>             race laps (default 2)        --track <id>  rallyTrack setting (default santa-workshop-run)
//   --target critters|none|s:<m>[,<m>...]   where to shoot: every critter element of the track (default), nothing, or these spots (m from the
//                          start line along the main loop, the `rel` of the status lines)
//   --hunt 0|1             steer into the critters' beings (default 1; with --target critters)
//   --frames <n> --every <ms>  burst length and spacing near a target (default 24 x 100 ms); --before <m> --after <m> burst window (40 / 8 m)
//   --overview <seconds>   also a screenshot every this many seconds while driving (<out>/_drive_<s>.png)
//   --max-s <seconds>      give up after this long (default 420)       --query <q>  extra phone page parameters (e.g. "hud")
//   --name <name>          the player's name (default Livecam)      --status-ms <ms>  the status line every this many ms (default 3000)
//   --check                exit code 3 when the desync check fired: the server had its kart on the verge or deep snow (sf 2, grounded, racing)
//                          where the phone's road has it inside the road (the phone predicting on another road than the server's; the final
//                          'desync check' line reports it either way)
//   --eval <file.js>       extra page script run once the rally screen is up (globalThis.__peRally is there), e.g. to aim at items
//   --trace-knocks         record, every drawn frame, the knock records the renderer gets (<out>/trace.json: at, ec, key p:e:b, dx, dz, dy, ta, s)
//   --smooth-knocks        feed the renderer the knocks through rallydrive.js KnockStream (wrapping st.renderer.render in the page), i.e. preview
//                          the rallyscreen.js wiring without editing it
//   (headless Chrome measures under 40 fps at the start, so the page caps its frames at 30; "fps=60" in --query lifts the cap)
// Fixed trouble (December 2026, Santa's Workshop Run): in about half the games the server reported the kart on the snow verge ~60 m after
// the start and on the climb at ~150-210 m, where the phone had it mid-road at the same x,z: the phone kept the practice's track model for
// the race, and the two games' mirroring differed (it is drawn from each game's seed). rallyscreen.js now rebuilds on a full view of another
// road; the desync check (--check) guards it. The autopilot still backs off when the server's kart stands still while racing. The status
// lines print the server's kart (speed, x,z, surface, state) next to the phone's. "--laps 1" did not shorten the race (2 laps were raced).
// What it does: joins through the real join UI (name, avatar, Go), the host selects only Jingle Rally and starts; the phone readies at the
// kart pick, the host forces practice -> countdown; the autopilot (patched __peRally.steering.read + held ArrowUp; see AUTOPILOT below) follows
// the centreline and, with --hunt, aims at the beings of the next critter (coasting while a herd is off the road). Bursts are written as
// <out>/<label>_<nn>.png with <out>/log.jsonl (one line per frame: kart, element clock, view tick, the view's `cr` knocks near the target)
// and an index.html. globalThis.__peLive (in the page) keeps the per-view log { k, at, ec, cr } of the last 600 views.
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';

const args = {};
for (let i = 2; i < process.argv.length; i++) { const a = process.argv[i]; if (a.startsWith('--')) { const v = process.argv[i + 1]; if (v == null || v.startsWith('--')) args[a.slice(2)] = '1'; else { args[a.slice(2)] = v; i++; } } }
const out = path.resolve(args.out || '.local/shots/live-phone');
const base = args.base || 'http://localhost:47801';
const displayPort = Number(args.display) || 47800;
const [VW, VH] = (args.size || '860x412').split('x').map(Number);
const laps = Number(args.laps) || 2;
const frames = Number(args.frames) || 24, every = Number(args.every) || 100;
const before = Number(args.before) || 40, after = Number(args.after) || 8;
const maxMs = (Number(args['max-s']) || 420) * 1000;
const target = args.target || 'critters';
const hunt = args.hunt == null ? target === 'critters' : args.hunt !== '0';
const pname = args.name || 'Livecam';
const query = ['room=DEV', args.models ? 'models=' + args.models : '', args.query || ''].filter(Boolean).join('&');
const extraEval = args.eval ? fs.readFileSync(args.eval, 'utf8') : '';
fs.mkdirSync(out, { recursive: true });
const logFile = path.join(out, 'log.jsonl');
fs.writeFileSync(logFile, '');
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const t0 = Date.now();
const say = (...a) => console.log(((Date.now() - t0) / 1000).toFixed(1).padStart(6) + 's', ...a);

// ---------------------------------------------------------------- the TV (display client)
let hostPhase = '', hostSettings = null, hostN = 0, hostWs = null;
function hostConnect() {
  return new Promise((res, rej) => {
    const ws = new WebSocket(`ws://127.0.0.1:${displayPort}/display`);
    ws.onmessage = (ev) => {
      let m; try { m = JSON.parse(ev.data); } catch { return; }
      if (m.t === 'state' || m.t === 'session') { if (m.settings) hostSettings = m.settings; if (m.phase && m.phase !== hostPhase) { hostPhase = m.phase; say('host phase', hostPhase, m.minigame ? m.minigame.id : ''); } }
      else if (m.t === 'reply' && !m.ok) say('host reply', m.cmd, m.ok, m.error || '');
    };
    ws.onopen = () => { hostWs = ws; res(ws); };
    ws.onerror = (e) => rej(new Error('display ws: ' + (e.message || 'error') + ' (is the dev server running?)'));
  });
}
const host = (cmd, extra = {}) => hostWs.send(JSON.stringify({ t: 'host', cmd, id: String(++hostN), ...extra }));

// ---------------------------------------------------------------- the browser
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.error('no Chrome / Edge found (set CHROME)'); process.exit(1); }
const port = 9300 + Math.floor(Math.random() * 500);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-live-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', '--enable-gpu', '--ignore-gpu-blocklist', '--use-angle=d3d11',
  '--enable-unsafe-swiftshader', '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows', '--autoplay-policy=no-user-gesture-required',
  `--window-size=${VW},${VH}`, 'about:blank'], { stdio: 'ignore' });
let ver = null;
for (let i = 0; i < 50 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch { /* starting */ } }
if (!ver) { console.error('browser did not start'); proc.kill(); process.exit(1); }
const ws = new WebSocket(ver.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener('open', r, { once: true }));
let id = 0; const pend = new Map();
ws.addEventListener('message', (ev) => {
  const m = JSON.parse(ev.data);
  if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
  else if (m.method === 'Runtime.exceptionThrown') say('page exception:', m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
  else if (m.method === 'Runtime.consoleAPICalled' && (m.params.type === 'error' || m.params.type === 'warning' || m.params.type === 'warn')) say('console.' + m.params.type + ':', m.params.args.map((a) => a.value ?? a.description).join(' ').slice(0, 300));
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });
let sid = null;
const evalJs = async (expression) => { const r = await call('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true }, sid); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result && r.result.value; };
const shoot = async (file) => { const png = await call('Page.captureScreenshot', { format: 'png' }, sid); fs.writeFileSync(file, Buffer.from(png.data, 'base64')); };
function cleanup(code = 0) {
  try { ws.close(); } catch { /* */ } try { proc.kill(); } catch { /* */ } try { hostWs && hostWs.close(); } catch { /* */ }
  setTimeout(() => { try { fs.rmSync(prof, { recursive: true, force: true }); } catch { /* locked */ } process.exit(code); }, 800);
}

// ---------------------------------------------------------------- in-page code
// The autopilot: steering.read is replaced (the motion sensors are marked live so updatePad uses it; the wheel roll is held level), ArrowUp
// held by key events; aims a point `look` metres up the centreline at lateral `aimD`, which (hunting) is the lateral of the being of the next
// critter that will be nearest the road centre when the kart gets there. __peAuto.status() reports where the kart is against the targets.
const AUTOPILOT = String.raw`(async () => {
  if (globalThis.__peAuto) return 'again';
  const R = globalThis.__peRally;
  const { motion } = await import('/js/sensors.js');
  const { critterBeings, critterPhase, isHerd } = await import('/js/rallycritters.js');
  const st = R.st;
  const ap = globalThis.__peAuto = { hunt: HUNT, aimD: 0, steer: 0, accel: true, held: false, targets: [], seg: -1, note: '', desync: 0, desyncAt: null };
  // The desync check: every view, the server's own kart racing, grounded and (by the server) on the verge or deep snow (sf 2) while the
  // phone's road has it well inside the road at the same x,z: the phone predicts on another road than the server races on (December 2026:
  // the race kept the practice's model, mirrored the other way). Counted in ap.desync; --check fails the run on it.
  {
    const dvw = R.ctl.driveView.bind(R.ctl);
    R.ctl.driveView = (m) => {
      dvw(m);
      const sm = st.serverMe, mdl = st.model;
      if (!sm || !mdl || sm.s !== 0 || !sm.gr || sm.sf !== 2 || !globalThis.__pe || __pe.S.phase !== 'playing') { ap.desyncRun = 0; return; }
      const p = (mdl.pieces[sm.rt || 0] || mdl), tp = p.project(sm.x, sm.z, -1, sm.y);
      // two views in a row (one view right after a carry back can still carry the surface it had off the road)
      if (Math.abs(tp.d) >= tp.half - 1.5) { ap.desyncRun = 0; return; }
      if (Math.abs(tp.d) < tp.half - 1.5) { if (++ap.desyncRun < 2) return; ap.desync++; if (!ap.desyncAt) ap.desyncAt = { x: sm.x, z: sm.z, y: sm.y, rel: p.relToStart ? p.relToStart(tp.s) : tp.s, d: tp.d, half: tp.half, full: st.full }; }
    };
  }
  const live = globalThis.__peLive = { views: [] };
  const ctl = R.ctl, dv = ctl.driveView.bind(ctl);
  ctl.driveView = (m) => {
    dv(m);
    const pr = st.predictor;
    live.views.push({ k: m.k, at: performance.now(), ec: pr && pr.have ? pr.elementClock() : null, cr: m.cr || null });
    if (live.views.length > 600) live.views.shift();
  };
  setInterval(() => { motion.status = 'granted'; motion.rawAt = performance.now(); }, 40);
  R.lands.rollRad = () => 0;
  const key = (type, k) => window.dispatchEvent(new KeyboardEvent(type, { key: k, bubbles: true }));
  const wrap = (a) => Math.atan2(Math.sin(a), Math.cos(a));
  // the targets: every critter element of every piece (label kind_index), or the given arc lengths on the main loop
  const T = TARGETS;
  const main = st.model;
  if (T === 'critters') { for (const m of main.pieces) for (const e of m.elements) if (e.critter) ap.targets.push({ label: e.kind + '_' + m.pieceIndex + '_' + e.index, piece: m.pieceIndex, e: e.index, s: e.smid, kind: e.kind }); }
  else if (Array.isArray(T)) for (const r of T) ap.targets.push({ label: 'at' + Math.round(r), piece: main.pieceIndex, e: -1, s: main.wrapS(main.startS + r), kind: 'spot' });
  ap.targets.sort((a, b) => main.relToStart(a.s) - main.relToStart(b.s));
  const along = (m, from, to) => { if (m.isOpen) return to - from; let d = to - from; const L = m.length; if (d < -L / 2) d += L; if (d > L / 2) d -= L; return d; };
  function next(k) {
    // the road point on the kart sim's own piece, from its own segment (the hint keeps it on this road where roads pass over each other)
    const m = k.m || main, tp = m.project(k.x, k.z, Number.isInteger(k.seg) ? k.seg : -1, k.y);
    let best = null;
    for (const t of ap.targets) { if (t.piece !== m.pieceIndex) continue; const d = along(m, tp.s, t.s); if (d > -after && (!best || d < best.d)) best = { t, d }; }
    return { m, tp, best };
  }
  ap.status = () => {
    const pr = st.predictor; if (!pr || !pr.have) return null;
    const k = pr.kart, { m, tp, best } = next(k);
    return { x: k.x, z: k.z, psi: k.psi, sp: Math.hypot(k.vx, k.vz), piece: m.pieceIndex, s: tp.s, rel: m.relToStart ? m.relToStart(tp.s) : tp.s, d: tp.d, lap: st.serverMe ? st.serverMe.lp : 0, sm: st.serverMe ? st.serverMe.s : 0,
      owned: pr.serverOwned, desync: ap.desync, hold: !!st.hold, sent: (globalThis.__peIn || []).slice(-1)[0] || null, ec: pr.elementClock(), target: best ? best.t.label : null, dist: best ? best.d : null, aimD: ap.aimD, accel: ap.accel, note: ap.note,
      cr: (st.cr || []).filter((c) => best && c.p === best.t.piece && c.e === best.t.e), crAll: (st.cr || []).length, views: st.viewCount,
      pad: R.pad.b, steer: R.pad.steer, srvSp: st.serverMe ? Math.hypot(st.serverMe.vx, st.serverMe.vz) : null, srvS: st.serverMe ? st.serverMe.s_ : null, srvX: st.serverMe ? st.serverMe.x : null, srvZ: st.serverMe ? st.serverMe.z : null,
      srv: st.serverMe ? { car: st.serverMe.car, sf: st.serverMe.sf, fx: st.serverMe.fx, st: st.serverMe.st, bo: st.serverMe.bo, pl: st.serverMe.pl, rt: st.serverMe.rt, gr: st.serverMe.gr, s: st.serverMe.s, y: st.serverMe.y, h: st.serverMe.h, tb: st.serverMe.tb, ky: k.y, kgr: k.grounded, km: (k.m || main).pieceIndex } : null };
  };
  const after = AFTER;
  function steerNow() {
    const pr = st.predictor; if (!pr || !pr.have) return 0;
    // the countdown: wheels straight (the prediction rolls the kart forward on the held throttle while the server holds it on the grid, and
    // a lock steered there was still in the server's last input at GO when the page stalled; the laptop's headless page stalls for seconds)
    if (globalThis.__pe && __pe.S.phase === 'countdown') return 0;
    const k = pr.kart, { m, tp, best } = next(k);
    const sp = Math.hypot(k.vx, k.vz), half = tp.half || 5;
    let aimD = 0, accel = true; ap.note = '';
    // stuck while hunting (a tree, a wall, the critter itself): leave that critter alone and drive on
    const nowMs = performance.now();
    if (sp > 2 || !best) ap.slowSince = 0; else if (!ap.slowSince) ap.slowSince = nowMs; else if (nowMs - ap.slowSince > 2500 && best) { best.t.skip = true; ap.slowSince = 0; }
    if (ap.hunt && best && !best.t.skip && best.d > -2 && best.d < 70 && best.t.e >= 0) {
      const e = m.elements[best.t.e], c = e && e.critter;
      if (c) {
        const eta = Math.max(0, best.d) / Math.max(sp, 6), tArr = pr.elementClock() + eta;
        const bs = critterBeings(c, tArr, []);
        let pick = null;
        for (const b of bs) { const dl = Math.abs(b.lat); if (Math.abs(b.lat) < half + 4 && (!pick || dl < Math.abs(pick.lat))) pick = b; }
        if (c.kind === 'pendulumGate') aimD = Math.max(-half + 1, Math.min(half - 1, pick ? pick.lat : 0));
        else if (pick && Math.abs(pick.lat) < half - 0.3) aimD = pick.lat;
        else if (pick) aimD = Math.sign(pick.lat) * (half + (c.kind === 'yeti' || c.kind === 'snowmanRoller' || c.kind === 'elfThrower' ? 2.5 : 0.5));
        if (isHerd(c.kind)) {
          const onRoad = bs.some((b) => Math.abs(b.lat) < half - 0.5);
          if (!onRoad && best.d < 45 && best.d > 4) { accel = sp < 4; ap.note = 'wait herd'; }
        }
        ap.note = ap.note || 'hunt ' + c.kind;
      }
    }
    ap.aimD = aimD; ap.accel = accel;
    // the server's kart standing still while this one drives (seen on Santa's Workshop Run ~60 m after the start: the server had the kart on
    // the snow verge 12-14 m left of the centre, the phone mid-road): back off for a second, then on
    const sm = st.serverMe, srvSp = sm ? Math.hypot(sm.vx, sm.vz) : 99;
    if (!pr.serverOwned && srvSp < 0.5 && sp > 1.5 && globalThis.__pe && __pe.S.phase === 'playing') { if (!ap.stillSince) ap.stillSince = nowMs; else if (nowMs - ap.stillSince > 2500) { ap.reverseUntil = nowMs + 1200; ap.stillSince = 0; } } else ap.stillSince = 0;
    if (nowMs < (ap.reverseUntil || 0)) { ap.accel = false; ap.reverse = true; ap.note = 'backing off'; return sm && sm.d < 0 ? -0.8 : 0.8; }
    ap.reverse = false;
    const aim = (look) => { const p = m.positionAt(tp.s + look, Math.max(-half - 3, Math.min(half + 3, aimD))); return wrap(Math.atan2(p.x - k.x, -(p.z - k.z)) - k.psi); };
    let err = aim(Math.max(8, 6 + sp * 0.4));
    if (Math.abs(err) > 1) err = aim(26);          // turned round (a spin, a bump): a far point, never one inside the turning circle
    return Number.isFinite(err) ? Math.max(-1, Math.min(1, err * 2.4)) : 0;
  }
  const read0 = R.steering.read.bind(R.steering);
  R.steering.read = (now) => { try { ap.steer = steerNow(); } catch (e) { ap.note = 'err ' + e.message; ap.steer = 0; } return ap.steer; };
  R.steering.read.orig = read0;
  setInterval(() => {
    const want = ap.accel; if (want && !ap.held) { key('keydown', 'ArrowUp'); ap.held = true; } else if (!want && ap.held) { key('keyup', 'ArrowUp'); ap.held = false; } if (ap.held) key('keydown', 'ArrowUp');
    if (ap.reverse && !ap.back) { key('keydown', 'ArrowDown'); ap.back = true; } else if (!ap.reverse && ap.back) { key('keyup', 'ArrowDown'); ap.back = false; }
  }, 100);
  // --trace-knocks: every drawn frame, the knock each knocked being is drawn with (live.trace); --smooth-knocks: draw the knocks through
  // rallydrive.js KnockStream (what rallyscreen.js would do with it wired in) instead of the newest view's records
  const TRACE = TRACE_KNOCKS, SMOOTH = SMOOTH_KNOCKS;
  if (TRACE || SMOOTH) {
    const rd = await import('/js/rallydrive.js');
    const ks = SMOOTH ? new rd.KnockStream() : null;
    live.trace = [];
    const dv2 = ctl.driveView;
    ctl.driveView = (m) => { dv2(m); if (ks) ks.feed(rd.parseCr(m.cr), m.k, performance.now()); };
    setInterval(() => {
      const r = st.renderer; if (!r || r.__live) return;
      const render = r.render.bind(r); r.__live = true;
      r.render = (state, dt) => {
        const now = performance.now();
        if (ks) state = { ...state, cr: ks.at(now) };
        if (TRACE && state.cr) for (const c of state.cr) live.trace.push({ at: now, ec: state.eclock, key: c.p + ':' + c.e + ':' + c.b, dx: c.dx, dz: c.dz, dy: c.dy, ta: c.ta, s: c.s });
        if (live.trace.length > 20000) live.trace.splice(0, 5000);
        return render(state, dt);
      };
    }, 100);
  }
  return 'ok ' + ap.targets.length + ' targets: ' + ap.targets.map((t) => t.label + '@' + Math.round(main.relToStart(t.s))).join(' ');
})()`;

// ---------------------------------------------------------------- run
try {
  await hostConnect();
  await sleep(800);
  if (hostPhase && hostPhase !== 'lobby') {                 // a game from an earlier run: back to the lobby
    say('host: newGame (was', hostPhase + ')'); host('newGame');
    for (let i = 0; i < 30 && hostPhase !== 'lobby'; i++) await sleep(300);
  }
  host('settings', { settings: { ...(hostSettings || {}), minigames: ['rally'], rallyLaps: laps, ...(args.track ? { rallyTrack: args.track } : {}) } });
  await sleep(500);

  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  ({ sessionId: sid } = await call('Target.attachToTarget', { targetId, flatten: true }));
  await call('Page.enable', {}, sid); await call('Runtime.enable', {}, sid);
  await call('Emulation.setDeviceMetricsOverride', { width: VW, height: VH, deviceScaleFactor: 1, mobile: true, screenOrientation: { type: 'landscapePrimary', angle: 90 } }, sid);
  await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }, sid);
  await call('Page.addScriptToEvaluateOnNewDocument', { source: 'globalThis.__peShots = true;' }, sid);
  await call('Page.navigate', { url: `${base}/?${query}` }, sid);
  say('phone at', `${base}/?${query}`);

  // join through the real join screen: the name, the first free avatar, Go
  let joined = false;
  for (let i = 0; i < 60 && !joined; i++) {
    await sleep(500);
    const r = await evalJs(`(() => {
      const S = globalThis.__pe && globalThis.__pe.S; if (!S) return 'boot';
      if (S.registered) return 'joined';
      const inp = document.querySelector('.screen.join input.name-input'); if (!inp) return 'wait';
      if (inp.value !== ${JSON.stringify(pname)}) { inp.focus(); inp.value = ${JSON.stringify(pname)}; inp.dispatchEvent(new Event('input', { bubbles: true })); inp.blur(); return 'name'; }
      const cell = document.querySelector('.av-cell.sel') || document.querySelector('.av-cell:not(.taken)'); if (!cell) return 'no avatar';
      if (!cell.classList.contains('sel')) { cell.click(); return 'avatar'; }
      const go = document.querySelector('.bottombar button'); if (!go || go.disabled) return 'go disabled';
      go.click(); return 'go';
    })()`).catch((e) => 'err ' + e.message);
    if (r === 'joined') joined = true; else if (i % 4 === 0 || r !== 'wait') say('join:', r);
  }
  if (!joined) throw new Error('could not join');
  await shoot(path.join(out, '_joined.png'));
  // a game left over from an earlier run (the phone would only join from its next minigame): a new game first
  for (let i = 0; i < 40; i++) {
    const ph = await evalJs('__pe.S.phase || ""').catch(() => '');
    if (ph === 'lobby') break;
    if (i % 10 === 0) { say('phone in', ph, '-> host newGame'); host('newGame'); }
    await sleep(500);
  }
  say('joined; host start');
  host('settings', { settings: { ...(hostSettings || {}), minigames: ['rally'], rallyLaps: laps, ...(args.track ? { rallyTrack: args.track } : {}) } });
  await sleep(400);
  host('start');

  // pick: ready; practice: the autopilot; then force the countdown
  let installed = false, forced = false, lastPhase = '', raced = false, lastNext = 0, stuckAt = 0, stuckDumped = false, pickAt = 0, lastOverview = 0;
  const deadline = Date.now() + maxMs;
  const shotsByTarget = new Map(), done = new Set(), index = [];
  let lastStatus = 0;
  while (Date.now() < deadline) {
    const ph = await evalJs('(globalThis.__pe && globalThis.__pe.S.phase) || ""').catch(() => '');
    if (ph !== lastPhase) { say('phone phase', ph); lastPhase = ph; await shoot(path.join(out, `_phase_${ph}.png`)).catch(() => {}); }
    // paused for an earlier run's phone that lost its connection: the host kicks it (kick works while paused)
    const gone = await evalJs('(__pe.S.st && __pe.S.st.paused) ? (__pe.S.st.players || []).filter((p) => !p.connected && !p.isBot && !p.kicked && p.id !== __pe.S.playerId).map((p) => p.id) : null').catch(() => null);
    if (gone) { if (gone.length) { say('paused: host kicks', gone.join(',')); for (const pid of gone) host('kick', { playerId: pid }); } await sleep(1500); continue; }
    if (ph === 'pick') {
      await evalJs(`(() => { const S = __pe.S; if (!(S.you && S.you.ready)) __pe.send({ t: 'pick', ready: true }); return 1; })()`).catch(() => {});
      if (!pickAt) pickAt = Date.now(); else if (Date.now() - pickAt > 4000 && Date.now() - lastNext > 4000) { lastNext = Date.now(); say('pick waits (players of earlier runs): host forceStart'); host('forceStart'); }
      await sleep(700); continue;
    }
    if (ph === 'lobby') { if (Date.now() - lastNext > 5000) { lastNext = Date.now(); host('start'); } await sleep(700); continue; }
    if (ph === 'practice' || ph === 'countdown' || ph === 'playing') {
      if (ph === 'playing') raced = true;
      if (!installed) {
        const has = await evalJs('!!(globalThis.__peRally && __peRally.st && __peRally.st.model && __peRally.st.predictor)').catch(() => false);
        if (!has) { await sleep(300); continue; }
        const tg = target === 'critters' ? '"critters"' : target === 'none' ? '[]' : JSON.stringify(target.replace(/^s:/, '').split(',').map(Number));
        const r = await evalJs(AUTOPILOT.replace('HUNT', String(hunt)).replace('TARGETS', tg).replace('AFTER', String(after))
          .replace('TRACE_KNOCKS', String(!!args['trace-knocks'])).replace('SMOOTH_KNOCKS', String(!!args['smooth-knocks'])));
        say('autopilot', r, '| track', await evalJs('JSON.stringify(__peRally.st.full)').catch(() => '?')); installed = true;
        if (extraEval) say('eval', await evalJs(extraEval).catch((e) => 'err ' + e.message));
      }
      if (ph === 'practice' && !forced) { await sleep(1500); await evalJs(`__pe.send({ t: 'ready', ready: true })`).catch(() => {}); host('forceStart'); forced = true; say('ready + forceStart'); }
      const s = await evalJs('globalThis.__peAuto && __peAuto.status()').catch(() => null);
      if (!s) { await sleep(200); continue; }
      if (args.overview && Date.now() - lastOverview > Number(args.overview) * 1000) { lastOverview = Date.now(); await shoot(path.join(out, `_drive_${String(Math.round((Date.now() - t0) / 1000)).padStart(4, '0')}.png`)).catch(() => {}); }
      if (Date.now() - lastStatus > (Number(args['status-ms']) || 3000)) { lastStatus = Date.now(); say(`${s.hold ? 'HOLD ' : ''}sent ${s.sent ? s.sent.b + '/' + s.sent.tx : '-'} lap ${s.lap} piece ${s.piece} rel ${s.rel.toFixed(0)} sp ${s.sp.toFixed(1)} d ${s.d.toFixed(1)} -> ${s.target} ${s.dist != null ? s.dist.toFixed(0) : ''} ${s.note} cr ${s.crAll} owned ${s.owned} pad ${s.pad} steer ${(+s.steer).toFixed(2)} server sp ${s.srvSp != null ? s.srvSp.toFixed(1) : '-'} phone/server x,z ${s.x.toFixed(1)},${s.z.toFixed(1)} / ${s.srvX},${s.srvZ} ${JSON.stringify(s.srv)}`); }
      // the server's kart standing still while the phone drives: dump what the phone knows once (a screenshot and the state)
      if (ph === 'playing' && s.srvSp != null && s.srvSp < 0.3 && !s.owned) { if (!stuckAt) stuckAt = Date.now(); else if (Date.now() - stuckAt > 4000 && !stuckDumped) {
        stuckDumped = true; say('server kart standing still: _stuck.png / _stuck.json');
        await shoot(path.join(out, '_stuck.png')).catch(() => {});
        fs.writeFileSync(path.join(out, '_stuck.json'), String(await evalJs('JSON.stringify({ me: __peRally.st.serverMe, paused: __pe.S.st && __pe.S.st.paused, reasons: __pe.S.st && __pe.S.st.pauseReasons, resumeIn: __pe.S.st && __pe.S.st.resumeIn, phase: __pe.S.phase, link: __pe.S.link, inputs: (globalThis.__peIn || []).slice(-8), views: __peLive.views.slice(-3).map((v) => ({ k: v.k, at: v.at })), now: performance.now() }, null, 1)').catch((e) => 'err ' + e.message)));
      } } else stuckAt = 0;
      if (ph === 'playing' && s.target && s.dist != null && s.dist < before && s.dist > -after) {
        const key = s.target + '_L' + s.lap;
        if (!done.has(key)) {
          done.add(key);
          say('burst', key, 'at', s.dist.toFixed(1), 'm');
          for (let f = 0; f < frames; f++) {
            const ft = Date.now();
            const st = await evalJs('__peAuto.status()').catch(() => null);
            const lv = await evalJs('(() => { const v = __peLive.views; const l = v[v.length - 1]; return l ? { k: l.k, at: l.at, ec: l.ec, now: performance.now() } : null; })()').catch(() => null);
            const name = `${key}_${String(f).padStart(2, '0')}`;
            await shoot(path.join(out, name + '.png'));
            fs.appendFileSync(logFile, JSON.stringify({ name, ...st, view: lv }) + '\n');
            index.push(name);
            if (st && (st.target !== s.target || (st.dist != null && st.dist < -after))) break;
            const w = every - (Date.now() - ft); if (w > 0) await sleep(w);
          }
        }
      }
      await sleep(80);
      continue;
    }
    if (ph === 'roundResults' || ph === 'podium' || ph === 'finished' || ph === 'whiteElephant') {
      if (raced) { say('race over:', ph); break; }
      // left over from an earlier run: on to the next round (another rally), or a new game after the last
      if (Date.now() - lastNext > 4000) { lastNext = Date.now(); const c = ph === 'roundResults' ? 'next' : 'newGame'; say('host:', c, '(phone in', ph + ')'); host(c); }
      await sleep(500); continue;
    }
    await sleep(500);
  }
  await shoot(path.join(out, '_end.png')).catch(() => {});
  // the view log (clock and knocks) for offline checks
  const views = await evalJs('JSON.stringify((globalThis.__peLive && __peLive.views) || [])').catch(() => '[]');
  fs.writeFileSync(path.join(out, 'views.json'), views);
  if (args['trace-knocks']) fs.writeFileSync(path.join(out, 'trace.json'), await evalJs('JSON.stringify((globalThis.__peLive && __peLive.trace) || [])').catch(() => '[]'));
  fs.writeFileSync(path.join(out, 'index.html'), '<!doctype html><meta charset="utf-8"><style>body{background:#111;color:#eee;font:13px sans-serif} figure{display:inline-block;margin:4px} img{width:430px}</style>'
    + index.map((n) => `<figure><img src="${n}.png"><figcaption>${n}</figcaption></figure>`).join(''));
  say(`${index.length} frames in ${out}`);
  const ds = await evalJs('globalThis.__peAuto ? JSON.stringify({ n: __peAuto.desync, at: __peAuto.desyncAt }) : "null"').catch(() => 'null');
  const dj = JSON.parse(ds || 'null');
  say(dj && dj.n ? `DESYNC: ${dj.n} views had the server's kart on the verge where the phone's road has it on the road, first ${JSON.stringify(dj.at)}` : 'desync check: clean');
  cleanup(args.check && dj && dj.n ? 3 : 0);
} catch (e) {
  say('error', e.message);
  try { await shoot(path.join(out, '_error.png')); } catch { /* */ }
  cleanup(1);
}
