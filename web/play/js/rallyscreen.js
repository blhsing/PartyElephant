// Party Elephant phone page: the Jingle Rally drive screen (ControlScheme.Drive), landscape, drawn by us (no orientation
// lock: when the page is portrait the whole screen is rotated 90 degrees, so it also works in the Wi-Fi sign-in popup).
//   - input: gravity-vector steering with a calibration tap (rallydrive.js), gas / brake touch zones, item and talent
//     buttons (hooks only: the server ignores them until the item step), auto-accelerate, touch-steer fallback, keyboard
//   - view: the server's `view` stream -> own-kart prediction + interpolated rivals -> chase camera (rally3d.js) or the
//     2D fallback (rally2d.js), HUD (place, lap, speed / boost meter, drift sparks, wrong way, respawn)
// makeDrive(mg, helpers) -> { el, ctl, onFb, update, destroy } (the play screen object, see screens-game.js playScreen)
import { h, t, env, prefs, savePrefs, getLang } from './base.js';
import { icon, sheet, btn, slotInfo, slotMarker, slotMarkerImage, drawNameLabel } from './widgets.js';
import { S, send, slotOf, playerById, players, changed, nameOnlyLabels } from './store.js';
import { motion, requestMotion, probeMotion, sensorsUsable } from './sensors.js';
import { SantaState } from './santa.js';
import { play, vibrate, flash, confetti } from './fx.js';
import { onGraphicsChange } from './gpucaps.js';
import { TrackModel, mirrorTrack, SURF } from './rallytrack.js';
import { CARS } from './rallykart.js';
import { Steering, TouchSteer, packButtons, parseView, OthersStream, Predictor, planeFromOrientation, G, BTN } from './rallydrive.js';

const DATA = (id) => new URL('../data/rally/' + id + '.json', import.meta.url).href;
const clamp = (v, a, b) => Math.min(b, Math.max(a, v));

// ---------------------------------------------------------------- keyboard (desktop tests)
const keys = new Set();
const onKeyDown = (e) => { if (e.target && e.target.closest && e.target.closest('input,textarea')) return; keys.add(e.key.toLowerCase()); if (e.key.startsWith('Arrow') || e.key === ' ') e.preventDefault(); };
const onKeyUp = (e) => keys.delete(e.key.toLowerCase());
const onBlur = () => keys.clear();

// ---------------------------------------------------------------- slot marker images for the canvas overlay
const markerImg = (n) => slotMarkerImage(n);   // shape + slot colour + the player's tag, as on the TV (widgets.js)

const webglOk = () => {
  try {
    const c = document.createElement('canvas'); const g = c.getContext('webgl2') || c.getContext('webgl');
    const x = g && g.getExtension('WEBGL_lose_context'); if (x) x.loseContext();
    return !!g;
  } catch { return false; }
};

export function makeDrive(mg, helpers = {}) {
  // ------------------------------------------------------------ state
  const steering = new Steering();
  const touch = new TouchSteer(76);
  const pad = { steer: 0, b: 0, accelHeld: false, brakeHeld: false };
  const itemHold = { until: 0 }, talentHold = { until: 0 };
  const st = {
    model: null, loading: false, loadErr: null, full: null, laps: 3, mir: false, night: false,
    predictor: null, others: new OthersStream(), me: null, renderer: null, rendererWhy: '',
    src: '', gx: 0, gy: 0, haveG: false, calibrated: false, destroyed: false,
    lastDraw: 0, lastHud: 0, fps: 60, frames: 0, t0: 0, pitch: 0, shown: null, lastView: 0, pending: null,
    sens: prefs.rallySens ?? 1, auto: !!prefs.rallyAuto, horizon: prefs.rallyHorizon !== false, touchPref: !!prefs.rallyTouch,
    lastPlace: 0, lastLap: 0, finishedShown: false, flashLap: 0, viewCount: 0, serverMe: null,
    santa: new SantaState(), santaAt: -1e9, giftAt: -1e9,
  };
  steering.sens = st.sens;

  // ------------------------------------------------------------ DOM
  const stage = h('div.ra-stage');
  const over = h('canvas.ra-over');
  const octx = over.getContext('2d');
  const zoneL = h('div.ra-zone.left', h('span', t('rally.brake')));
  const zoneR = h('div.ra-zone.right', h('span', t('rally.gas')));
  const posNum = h('b'), posOf = h('span');
  const posEl = h('div.ra-pos', posNum, posOf);
  const lapEl = h('div.ra-lap');
  const banner = h('div.ra-banner');
  const speedNum = h('b.ra-speed-n', '0'), speedUnit = h('span', t('rally.kmh'));
  const fill = h('i.ra-fill'), boostFill = h('i.ra-boostfill');
  const sparks = [0, 1, 2].map((i) => h('i.ra-spark.s' + (i + 1)));
  const meter = h('div.ra-meter', h('div.ra-bar', fill, boostFill), h('div.ra-sparks', sparks), h('div.ra-speed', speedNum, speedUnit));
  const itemBtn = h('div.ra-btn.item', { role: 'button', 'aria-label': t('rally.item') }, icon('gift'), h('span', t('rally.item')));
  const talentBtn = h('div.ra-btn.talent', { role: 'button', 'aria-label': t('rally.talent') }, icon('star'), h('span', t('rally.talent')));
  const gearBtn = h('button.ra-mini.gear', { type: 'button', 'aria-label': t('rally.menu.title') }, icon('gear'));
  const recenterBtn = h('button.ra-mini.recenter', { type: 'button' }, icon('phone'), h('span', t('rally.recenter')));
  // FrameWatch with a manual Graphics choice: a small hint (tap: settings), never a forced change
  const slowHint = h('button.ra-slowhint', { type: 'button' }, icon('gfx'), h('span', t('gfx.slowHint'))); slowHint.hidden = true;
  const count = h('div.ra-count');
  const diag = h('div.ra-diag');
  const card = h('div.ra-card'); card.hidden = true;
  const finishEl = h('div.ra-finish'); finishEl.hidden = true;
  const readyBtn = btn({ label: '', kind: 'cream', cls: 'ready', small: true, block: false, quiet: true, onclick: () => { const r = !(S.you && S.you.ready); send({ t: 'ready', ready: r }); play(r ? 'ready' : 'tap', 0.8); vibrate('tap'); } });
  const rulesBtn = btn({ icon: 'book', label: t('rules.short'), kind: 'cream', small: true, block: false, onclick: () => { rules = helpers.openRules && helpers.openRules(mg); } });
  const practice = h('div.ra-practice', rulesBtn, readyBtn);
  let rules = null;
  const root = h('div.ra-root', stage, over, zoneL, zoneR,
    h('div.ra-hud', posEl, lapEl, h('div.ra-topbtns', recenterBtn, gearBtn, slowHint), banner, practice, meter, itemBtn, talentBtn, count, finishEl, diag),
    card);
  root.setAttribute('data-scheme', 'drive');
  const el = h('div.screen.play.ra-screen', { 'data-scheme': 'drive' }, root);

  // ------------------------------------------------------------ landscape layout (drawn by us, no orientation lock)
  let rot = false;
  function layout() {
    const w = window.innerWidth, hh = window.innerHeight;
    rot = hh > w;
    document.documentElement.classList.toggle('rot90', rot);
    root.classList.toggle('rot', rot);
    if (rot) { root.style.width = hh + 'px'; root.style.height = w + 'px'; root.style.transform = `translateX(${w}px) rotate(90deg)`; }
    else { root.style.width = '100%'; root.style.height = '100%'; root.style.transform = ''; }
    const r = over.getBoundingClientRect();
    const dpr = Math.min(devicePixelRatio || 1, 2);
    const cw = Math.round((rot ? r.height : r.width) * dpr), ch = Math.round((rot ? r.width : r.height) * dpr);
    if (cw && (over.width !== cw || over.height !== ch)) { over.width = cw; over.height = ch; }
  }
  document.documentElement.classList.add('drive-on');
  addEventListener('resize', layout);
  if (screen.orientation && screen.orientation.addEventListener) screen.orientation.addEventListener('change', layout);
  addEventListener('keydown', onKeyDown); addEventListener('keyup', onKeyUp); addEventListener('blur', onBlur);

  // ------------------------------------------------------------ touch zones, buttons
  const uiX = (e) => (rot ? e.clientY : e.clientX);
  function zone(elz, kind) {
    const ids = new Set();
    const down = (e) => {
      if (ids.has(e.pointerId)) return;
      ids.add(e.pointerId);
      try { elz.setPointerCapture(e.pointerId); } catch { }
      elz.classList.add('on');
      if (kind === 'right' && touchMode() && ids.size === 1) touch.down(uiX(e));
      e.preventDefault();
    };
    const move = (e) => { if (kind === 'right' && ids.has(e.pointerId) && touchMode()) touch.move(uiX(e)); };
    const up = (e) => { if (!ids.delete(e.pointerId)) return; if (!ids.size) { elz.classList.remove('on'); if (kind === 'right') touch.up(); } };
    elz.addEventListener('pointerdown', down); elz.addEventListener('pointermove', move);
    elz.addEventListener('pointerup', up); elz.addEventListener('pointercancel', up); elz.addEventListener('lostpointercapture', up);
    return { get held() { return ids.size > 0; } };
  }
  const zL = zone(zoneL, 'left'), zR = zone(zoneR, 'right');
  function tapButton(elb, hold) {
    elb.addEventListener('pointerdown', (e) => { hold.until = performance.now() + 110; hold.down = true; elb.classList.add('on'); vibrate('tap', 0.5); try { elb.setPointerCapture(e.pointerId); } catch { } e.preventDefault(); e.stopPropagation(); });
    const up = () => { hold.down = false; elb.classList.remove('on'); };
    elb.addEventListener('pointerup', up); elb.addEventListener('pointercancel', up); elb.addEventListener('lostpointercapture', up);
  }
  tapButton(itemBtn, itemHold); tapButton(talentBtn, talentHold);

  recenterBtn.addEventListener('click', () => { doCalibrate(); toastLite(t('rally.recenter')); });
  function doCalibrate() { steering.calibrate(); st.calibrated = true; play('ready', 0.7); vibrate('tap'); card.hidden = true; }
  const prevOnCal = motion.onCalibrate;
  motion.onCalibrate = () => { steering.calibrate(); st.calibrated = true; };
  const toastLite = (s) => { banner.textContent = s; banner.className = 'ra-banner show info'; clearTimeout(toastLite.t); toastLite.t = setTimeout(() => { banner.className = 'ra-banner'; }, 900); };

  // ------------------------------------------------------------ settings sheet
  const tgl = (on, onchange, label) => { const i = h('input', { type: 'checkbox', checked: !!on, 'aria-label': label, onchange: () => { play('tap', 0.6); onchange(i.checked); } }); if (env.isIOS) i.setAttribute('switch', ''); return h('label.tgl', i, h('i')); };
  function driveRows() {
    const segs = [0, 1, 2].map((i) => h('button.seg' + (st.sens === i ? '.on' : ''), { type: 'button', onclick: (e) => { st.sens = i; steering.sens = i; savePrefs({ rallySens: i }); segs.forEach((b, j) => b.classList.toggle('on', j === i)); play('tap', 0.6); } }, t('rally.sens' + i)));
    const row = (label, sub, ctl) => h('div.set-row', h('div.set-main', h('div.set-top', h('b', label), ctl), sub && h('span.fine', sub)));
    return [
      row(t('rally.sens'), null, h('div.segs', segs)),
      row(t('rally.auto'), t('rally.autoSub'), tgl(st.auto, (v) => { st.auto = v; savePrefs({ rallyAuto: v }); }, t('rally.auto'))),
      row(t('rally.horizon'), t('rally.horizonSub'), tgl(st.horizon, (v) => { st.horizon = v; savePrefs({ rallyHorizon: v }); }, t('rally.horizon'))),
      row(t('rally.touchSteer'), t('rally.touchSteerSub'), tgl(st.touchPref, (v) => { st.touchPref = v; savePrefs({ rallyTouch: v }); paintCard(); }, t('rally.touchSteer'))),
    ];
  }
  const openMenu = () => { slowHint.hidden = true; if (helpers.openSettings) helpers.openSettings({ extra: driveRows(), extraTitle: t('rally.menu.title') }); else sheet(driveRows(), { title: t('rally.menu.title'), tab: 'green', cls: 'rally-menu' }); };
  gearBtn.addEventListener('click', openMenu);
  slowHint.addEventListener('click', openMenu);

  // ------------------------------------------------------------ input
  const touchMode = () => st.touchPref || !sensorUsable();
  function sensorUsable() { const now = performance.now(); return motion.status === 'granted' && ((motion.acc && now - motion.accAt < 600) || now - motion.rawAt < 600); }
  function pollSensors(now) {
    let gx = null, gy = null;
    if (motion.acc && now - motion.accAt < 400 && st.src !== 'ori') { st.src = 'acc'; gx = motion.acc[0] / G; gy = motion.acc[1] / G; }
    else if (now - motion.rawAt < 400 && st.src !== 'acc') { st.src = 'ori'; [gx, gy] = planeFromOrientation(motion.raw.beta, motion.raw.gamma); }
    else if (st.src && now - Math.max(motion.accAt, motion.rawAt) > 1500) st.src = '';
    if (gx == null) return;
    if (!st.haveG) { st.gx = gx; st.gy = gy; st.haveG = true; } else { st.gx += (gx - st.gx) * 0.6; st.gy += (gy - st.gy) * 0.6; }
    steering.feed(st.gx, st.gy);
  }
  let keySteer = 0;
  function updatePad(now) {
    pollSensors(now);
    const k = (a, b) => (keys.has(a) || keys.has(b) ? 1 : 0);
    const kx = k('arrowright', 'd') - k('arrowleft', 'a');
    keySteer += (kx - keySteer) * 0.3; if (Math.abs(keySteer) < 0.02 && !kx) keySteer = 0;
    let s;
    if (kx || Math.abs(keySteer) > 0.05) s = keySteer;
    else if (touchMode()) s = touch.out;
    else s = steering.read(now);
    const drift = keys.has('shift');
    const accel = zR.held || !!k('arrowup', 'w') || drift;
    const brake = zL.held || !!k('arrowdown', 's') || drift;
    pad.steer = s; pad.accelHeld = accel; pad.brakeHeld = brake;
    pad.b = packButtons({ accel, brake, auto: st.auto, item: now < itemHold.until || keys.has('z') || !!itemHold.down, talent: now < talentHold.until || keys.has('x') || !!talentHold.down });
    return pad;
  }
  const padForPredictor = () => ({ steer: pad.steer, accel: !!(pad.b & BTN.A), brake: !!(pad.b & BTN.B) });

  // ------------------------------------------------------------ track + renderer
  function loadTrack(full) {
    if (st.model || st.loading) return;
    st.loading = true;
    const id = String(full.trk).replace(/[-_]mirror$/, '').replace(/_/g, '-');
    fetch(DATA(id)).then((r) => { if (!r.ok) throw new Error('track ' + r.status); return r.json(); })
      .then((json) => {
        if (st.destroyed) return;
        st.model = new TrackModel(full.mir ? mirrorTrack(json) : json);
        st.predictor = new Predictor(st.model);
        st.predictor.rttMs = (S.conn && S.conn.rtt) || 40;
        if (!env.qs.has('nobump')) st.predictor.rivals = st.others;
        st.predictor.identity(full.sd ?? 0, S.playerId);
        makeRenderer();
        if (st.pending) { const m = st.pending; st.pending = null; ctl.driveView(m); }
        changed();
      })
      .catch((e) => { st.loadErr = e; console.warn('rally track', e); banner.textContent = t('rally.loadFailed'); banner.className = 'ra-banner show warn'; });
  }
  async function makeRenderer() {
    const model = st.model;
    const want3d = !env.qs.has('no3d') && !env.qs.has('no2d');
    let why = '';
    if (!want3d) why = 'no3d';
    else if (!webglOk()) why = t('rally.noWebgl');
    let r = null;
    if (!why) {
      try { const m = await import('./rally3d.js'); r = m.createRally3D({ model, night: st.night, weak: false, avatarOf: (id) => (id < 0 ? S.you && S.you.avatarId : playerById(id)?.avatarId) || null, onLost: () => dropTo2D('context lost'), onSlow: showSlowHint }); }
      catch (e) { console.warn('rally3d unavailable', e); why = String((e && e.message) || e).slice(0, 120); }
    }
    if (st.destroyed) { if (r) r.destroy(); return; }
    if (!r) { const m = await import('./rally2d.js'); r = m.createRally2D({ model }); st.rendererWhy = why; }
    st.renderer = r; stage.replaceChildren(r.el);
    diag.textContent = r.kind === '2d' ? t('rally.view2d', { why: st.rendererWhy }) : '';
    if (env.dev) globalThis.__peRally = { st, steering, pad, ctl };
  }
  function showSlowHint() {
    if (st.destroyed) return;
    slowHint.hidden = false;
    clearTimeout(showSlowHint.t); showSlowHint.t = setTimeout(() => { slowHint.hidden = true; }, 9000);
  }
  /** Graphics changed in the settings sheet: a new renderer with the new models / textures, no reload (the track, prediction and stream stay). */
  let rebuilding = false;
  async function rebuildRenderer() {
    if (st.destroyed || !st.model || rebuilding) return;
    rebuilding = true;
    const old = st.renderer; st.renderer = null;
    if (old) old.destroy();
    try { await makeRenderer(); } finally { rebuilding = false; }
  }
  const offGfx = onGraphicsChange(() => { slowHint.hidden = true; rebuildRenderer(); });
  async function dropTo2D(why) {
    const old = st.renderer; if (old) old.destroy();
    const m = await import('./rally2d.js');
    st.renderer = m.createRally2D({ model: st.model }); st.rendererWhy = why;
    stage.replaceChildren(st.renderer.el);
    diag.textContent = t('rally.view2d', { why });
  }

  // ------------------------------------------------------------ the controller the page calls
  const ctl = {
    el,
    /** Called by the 60/s input loop of app.js: the packet fields. */
    sample() { updatePad(performance.now()); return { sx: 0, sy: 0, b: pad.b, tx: pad.steer, ty: 0, f: 0 }; },
    feedback(fb) { onFb(fb); },
    driveView(m) {
      const v = parseView(m);
      if (!v) return;
      const now = performance.now();
      st.viewCount++;
      if (v.full) { st.full = v.full; st.laps = v.full.laps || st.laps; st.night = v.full.night; st.mir = v.full.mir; loadTrack(v.full); }
      if (!st.model) { st.pending = m; return; }
      if (!st.full && S.st && S.st.minigame) { /* first message was missed: ask nothing, the server resends on reconnect */ }
      st.serverMe = v.me;
      st.cel = v.cel != null && v.cel >= 0 ? v.cel : -1; st.win = v.w != null ? v.w : -1;
      st.others.feed(v, now);
      st.predictor.rttMs = (S.conn && S.conn.rtt) || st.predictor.rttMs;
      st.predictor.onServer(v.me, v.k, now);
      if (st.santa.feed(v.sa, v.k)) { st.santaAt = now; play('go', 0.7); }
      if (v.sa !== undefined) st.predictor.setSanta(st.santa.gifts);
      st.lastView = now;
      if (v.me.lp !== st.lastLap && v.me.lp > 1) { st.lastLap = v.me.lp; st.flashLap = now; }
      st.lastLap = v.me.lp;
    },
    stats() {
      const r = st.renderer ? st.renderer.stats() : {};
      return { fps: st.fpsMeasured || 0, renderer: st.renderer ? st.renderer.kind : 'none', ...r, predict: st.predictor ? st.predictor.errorStats() : null, views: st.viewCount };
    },
    get predictor() { return st.predictor; },
    get state() { return st; },
    destroy() {
      st.destroyed = true; cancelAnimationFrame(raf); offGfx(); clearTimeout(showSlowHint.t);
      removeEventListener('resize', layout); removeEventListener('keydown', onKeyDown); removeEventListener('keyup', onKeyUp); removeEventListener('blur', onBlur);
      if (screen.orientation && screen.orientation.removeEventListener) screen.orientation.removeEventListener('change', layout);
      document.documentElement.classList.remove('drive-on', 'rot90');
      motion.onCalibrate = prevOnCal;
      if (st.renderer) st.renderer.destroy();
      if (rules) rules.close();
      if (globalThis.__peRally && globalThis.__peRally.ctl === ctl) delete globalThis.__peRally;
    },
  };

  // ------------------------------------------------------------ feedback / phase
  let lastState = '', lastPhase = '', goTimer = 0, lastReady = null, lastCount = null;
  function onFb(fb) {
    const s = fb.state || '';
    if (s !== lastState) {
      el.dataset.state = s;
      if (s === 'won' || s === 'finished') { if (s === 'won') confetti(30); }
      lastState = s;
    }
  }
  function paintCard() {
    if (!(S.phase === 'practice' || S.phase === 'countdown')) { card.hidden = true; return; }
    const portrait = window.innerHeight > window.innerWidth;
    const mode = touchMode();
    let kind = '';
    if (env.needsMotionTap && motion.status === 'unknown' && !st.touchPref) kind = 'motion';
    else if (!mode && !st.calibrated) kind = 'calibrate';
    else if (mode && S.phase === 'practice' && !st.touchShown) kind = 'touch';
    if (!kind && portrait && !st.turnDismissed && S.phase === 'practice') kind = 'turn';
    const key = kind + '|' + getLang() + '|' + portrait;
    if (card.dataset.key === key) { card.hidden = !kind; return; }
    card.dataset.key = key;
    card.hidden = !kind;
    if (!kind) return;
    const phone = h('div.ra-phone', { html: icon('phone').outerHTML });
    if (kind === 'motion') card.replaceChildren(phone, h('p', t('motion.holdSteer')), btn({ label: t('motion.enable'), kind: 'gold', icon: 'phone', block: false, onclick: async () => { await requestMotion(); if (motion.status === 'granted') doCalibrate(); changed(); } }),
      btn({ label: t('rally.touchSteer'), kind: 'cream', small: true, block: false, onclick: () => { st.touchPref = true; savePrefs({ rallyTouch: true }); st.touchShown = true; paintCard(); } }));
    else if (kind === 'calibrate') card.replaceChildren(phone, h('p', t('rally.calibrate.title')), btn({ label: t('rally.calibrate.btn'), kind: 'green', icon: 'check', block: false, onclick: () => doCalibrate() }));
    else if (kind === 'touch') { card.replaceChildren(h('p', t('rally.calibrate.touch')), btn({ label: t('rules.gotIt'), kind: 'green', small: true, block: false, onclick: () => { st.touchShown = true; paintCard(); } })); }
    else card.replaceChildren(phone, h('p', t('rally.turn')), h('p.fine', t('rally.turnTip')), btn({ label: t('rules.gotIt'), kind: 'green', small: true, block: false, onclick: () => { st.turnDismissed = true; paintCard(); } }));
  }

  function update() {
    const phase = S.phase;
    if (phase !== lastPhase) {
      root.dataset.phase = phase;
      practice.hidden = phase !== 'practice';
      if (phase !== 'practice' && rules) { rules.close(); rules = null; }
      if (phase === 'playing' && lastPhase === 'countdown') {
        count.className = 'ra-count go show'; count.textContent = t('play.go'); play('go'); flash('#27B36A', 1);
        clearTimeout(goTimer); goTimer = setTimeout(() => { count.className = 'ra-count'; }, 900);
      }
      if (phase === 'practice' && !st.rulesAsked) { st.rulesAsked = true; autoRules(); }
      lastPhase = phase;
    }
    if (phase === 'countdown') {
      const n = S.st.phaseEndsIn;
      if (n !== lastCount && n != null) { lastCount = n; count.className = 'ra-count show'; count.textContent = String(Math.max(1, n)); void count.offsetWidth; count.classList.add('punch'); play('tap', 0.9); }
    } else if (phase === 'practice') { lastCount = null; if (!count.classList.contains('go')) count.className = 'ra-count'; }
    const ready = !!(S.you && S.you.ready);
    if (ready !== lastReady || readyBtn.dataset.l !== getLang()) {
      lastReady = ready; readyBtn.dataset.l = getLang();
      readyBtn.classList.toggle('green', ready); readyBtn.classList.toggle('cream', !ready);
      readyBtn.replaceChildren(...[readyBtn.querySelector('input.hx'), icon(ready ? 'check' : 'hourglass'), h('span.lbl-wrap', h('span.lbl', t(ready ? 'rally.ready' : 'rally.notReady')))].filter(Boolean));
    }
    paintCard();
    layout();
  }
  async function autoRules() {
    await probeMotion();
    if (st.destroyed || S.phase !== 'practice') return;
    if (!prefs.seenRules[mg.id] || (motion.status === 'unknown' && env.needsMotionTap)) rules = helpers.openRules && helpers.openRules(mg);
  }

  // ------------------------------------------------------------ HUD
  function hud(now) {
    const sm = st.serverMe, k = st.predictor && st.predictor.kart;
    if (!sm || !k) { return; }
    const place = sm.pl, total = Math.max(1, players().filter((p) => p.playing !== false && !p.left).length || 1);
    if (posNum.textContent !== String(place)) posNum.textContent = String(place);
    const of = '/' + total; if (posOf.textContent !== of) posOf.textContent = of;
    const lap = t('rally.lap', { n: Math.min(sm.lp, st.laps), of: st.laps });
    if (lapEl.textContent !== lap) lapEl.textContent = lap;
    lapEl.classList.toggle('last', sm.lp >= st.laps);
    const sp = Math.hypot(k.vx, k.vz);
    speedNum.textContent = String(Math.round(sp * 3.6));
    const top = k.car.top * 1.3;
    fill.style.transform = `scaleX(${clamp(sp / top, 0, 1).toFixed(3)})`;
    boostFill.style.transform = `scaleX(${clamp(k.boostTicks / 60 / 1.6, 0, 1).toFixed(3)})`;
    meter.classList.toggle('boosting', k.boostTicks > 0);
    const tier = k.drifting ? k.driftTier : 0;
    sparks.forEach((s, i) => s.classList.toggle('on', tier > i));
    meter.classList.toggle('drifting', k.drifting);
    // banner: wrong way, respawn, final lap
    let text = '', cls = '', who = null;
    if (st.cel >= 0 && st.win >= 0) { const wp = st.win === S.playerId ? null : playerById(st.win); if (wp) who = st.win; text = wp ? t('rally.winner', { name: wp.name }) : st.win === S.playerId ? t('rally.youWin') : ''; cls = 'good'; } else
    if (sm.s === 3) { text = t('rally.fell'); cls = 'warn'; }
    else if (sm.s === 4) { text = t('rally.respawn'); cls = 'info'; }
    else if (sm.wr) { text = '⚠ ' + t('rally.wrongWay') + ' ⚠'; cls = 'bad'; }
    else if (now - st.giftAt < 1200) { text = t('rally.santaGift'); cls = 'good'; }
    else if (now - st.santaAt < 3000) { text = t('rally.santa'); cls = 'good'; }
    else if (now - st.flashLap < 2500 && sm.lp >= st.laps) { text = t('rally.lastLap'); cls = 'good'; }
    else if (S.phase !== 'playing' && S.fb && S.fb.hint) { text = t(S.fb.hint); cls = 'info'; }
    if (text !== banner.dataset.t) { banner.dataset.t = text; if (who != null) banner.replaceChildren(slotMarker(slotOf(who), 24), ' ' + text); else banner.textContent = text; banner.className = 'ra-banner' + (text ? ' show ' + cls : ''); }
    // finish overlay
    const done = sm.s === 5;
    if (done !== !finishEl.hidden) {
      finishEl.hidden = !done;
      if (done) { finishEl.replaceChildren(h('b', t('rally.finished', { n: sm.pl })), h('span', t('rally.watch'))); play('ready'); confetti(24); }
    }
    root.classList.toggle('wrong', !!sm.wr);
    itemBtn.classList.toggle('dim', true); talentBtn.classList.toggle('dim', true);   // items and talents come in a later step
  }

  // ------------------------------------------------------------ overlay: kart tags, speed lines (no minimap on the phone: the TV has it)
  function drawOverlay(now, others) {
    const W = over.width, H = over.height;
    if (!W) return;
    const dpr = W / (rot ? over.getBoundingClientRect().height : over.getBoundingClientRect().width) || 1;
    octx.setTransform(1, 0, 0, 1, 0, 0); octx.clearRect(0, 0, W, H);
    // kart tags above the nearest rivals and the own kart: the name alone (host setting labelStyle 'name', the default; farthest
    // drawn first, so the nearest is on top) or the slot marker (colour + shape + the player's tag)
    if (st.renderer && st.renderer.kind === 'webgl') {
      const names = nameOnlyLabels();
      const tags = names ? [...st.renderer.tags].sort((a, b) => b.dist - a.dist) : st.renderer.tags;
      for (const tg of tags) {
        const slot = tg.id === -1 ? (st.ownSlot ?? slotOf(S.playerId)) : slotOf(tg.id);
        if (names) {
          const p = playerById(tg.id === -1 ? S.playerId : tg.id);
          const x = tg.sx * W, y = tg.sy * H;
          if (p) drawNameLabel(octx, x, y, p.name, slot, (tg.own ? 15 : Math.max(11, 14 * tg.scale)) * dpr, tg.own ? 0.95 : 0.9);
          if (tg.own) { octx.fillStyle = '#FFC93C'; octx.beginPath(); octx.moveTo(x - 5 * dpr, y + 3 * dpr); octx.lineTo(x + 5 * dpr, y + 3 * dpr); octx.lineTo(x, y + 9 * dpr); octx.fill(); }
          continue;
        }
        const im = markerImg(slot);
        if (!im.complete || !im.naturalWidth) continue;
        const s = (tg.own ? 30 : 26 * tg.scale) * dpr;
        const x = tg.sx * W, y = tg.sy * H;
        octx.globalAlpha = tg.own ? 0.95 : 0.9;
        octx.drawImage(im, x - s / 2, y - s, s, s);
        if (tg.own) { octx.fillStyle = '#FFC93C'; octx.beginPath(); octx.moveTo(x - 5 * dpr, y + 3 * dpr); octx.lineTo(x + 5 * dpr, y + 3 * dpr); octx.lineTo(x, y + 9 * dpr); octx.fill(); }
      }
      octx.globalAlpha = 1;
    }
    // speed lines while boosting
    const k = st.predictor && st.predictor.kart;
    if (k && k.boostTicks > 0) {
      octx.strokeStyle = 'rgba(255,255,255,.55)'; octx.lineWidth = 2 * dpr;
      for (let i = 0; i < 14; i++) {
        const a = ((i * 137.5 + now * 0.35) % 360) * Math.PI / 180, r0 = (0.34 + ((i * 0.37 + now * 0.002) % 0.3)) * H, r1 = r0 + (0.1 + 0.05 * (i % 3)) * H;
        octx.beginPath(); octx.moveTo(W / 2 + Math.cos(a) * r0 * 1.7, H / 2 + Math.sin(a) * r0 * 0.9); octx.lineTo(W / 2 + Math.cos(a) * r1 * 1.7, H / 2 + Math.sin(a) * r1 * 0.9); octx.stroke();
      }
    }
  }

  // ------------------------------------------------------------ frame loop
  let raf = 0, lastNow = 0, lastRender = 0;
  const frozenNow = () => !!(S.st && (S.st.paused || S.st.resumeIn != null));   // the server is not ticking
  function frame(now) {
    raf = requestAnimationFrame(frame);
    if (document.hidden || st.destroyed) return;
    const dtMs = lastNow ? Math.min(100, now - lastNow) : 16.7; lastNow = now;
    updatePad(now);
    const pr = st.predictor;
    if (pr) {
      pr.setFrozen(frozenNow(), now);
      pr.advance(now, padForPredictor);
      if (pr.events.length) { if (pr.events.includes('santaGift')) { st.giftAt = now; play('ready', 0.8); } pr.events.length = 0; }
    }
    if (!st.t0) st.t0 = now;
    st.frames++;
    if (now - st.t0 > 2000 && !st.fpsDecided) { st.fpsMeasured = (st.frames * 1000) / (now - st.t0); st.fpsDecided = true; if (!env.qs.get('fps') && st.fpsMeasured < 40) st.fps = 30; }
    const wantFps = Number(env.qs.get('fps')) || st.fps;
    if (now - lastRender < 1000 / wantFps - 3) return;
    const dt = Math.min(0.1, (now - lastRender) / 1000 || 0.016); lastRender = now;
    if (now - st.lastHud > 90) { st.lastHud = now; hud(now); }
    if (!st.renderer || !pr || !pr.have || !st.model) { if (!st.model && !st.loadErr) diag.textContent = diag.textContent || t('rally.loading'); drawOverlay(now, new Map()); return; }
    if (diag.textContent === t('rally.loading')) diag.textContent = '';
    const k = pr.kart;
    if (pr.serverOwned) {                       // falling, carried back, finished: the server's kart, eased
      const sm = st.serverMe;
      if (sm) {
        if (!st.shown) st.shown = { x: sm.x, y: sm.y, z: sm.z, psi: sm.h };
        const e = 0.3; st.shown.x += (sm.x - st.shown.x) * e; st.shown.y += (sm.y - st.shown.y) * e; st.shown.z += (sm.z - st.shown.z) * e;
        let dp = sm.h - st.shown.psi; dp = Math.atan2(Math.sin(dp), Math.cos(dp)); st.shown.psi += dp * e;
      }
    } else st.shown = null;
    const sh = st.shown;
    const sp = Math.hypot(k.vx, k.vz);
    const pitchT = k.grounded ? (k.tp ? Math.atan(k.m.slope(k.tp)) : 0) : Math.atan2(k.vy, Math.max(sp, 1));
    st.pitch += (pitchT - st.pitch) * 0.25;
    const sCode = pr.serverOwned && st.serverMe ? st.serverMe.s : !k.grounded ? 2 : k.drifting ? 1 : 0;
    const me = { x: sh ? sh.x : k.x, y: sh ? sh.y : k.y, z: sh ? sh.z : k.z, psi: sh ? sh.psi : k.psi, pitch: st.pitch, vx: k.vx, vz: k.vz, car: k.carIndex, tier: k.drifting ? k.driftTier : 0, boost: k.boostTicks / 60, s: sCode, surf: k.surface,
      ce: pr.serverOwned && st.serverMe ? st.serverMe.ce || 0 : (k.tp ? k.m.ceilingAt(k.tp) : 0) };
    const om = st.others.sample(now, 100);
    const list = [];
    for (const [id, o] of om) list.push({ id, x: o.x, y: o.y, z: o.z, h: o.h, s: o.s, car: o.car || 0, slot: slotOf(id), d: (o.x - me.x) ** 2 + (o.z - me.z) ** 2 });
    // victory lap: every other phone's camera rides with the winner; the own kart joins the field
    let myslot = slotOf(S.playerId);
    const wo = st.cel >= 0 && st.win >= 0 && st.win !== S.playerId ? om.get(st.win) : null;
    if (wo) {
      const i = list.findIndex((o) => o.id === st.win);
      if (i >= 0) list.splice(i, 1);
      list.unshift({ id: S.playerId, x: me.x, y: me.y, z: me.z, h: me.psi, s: me.s, car: me.car, slot: myslot, d: 0 });
      Object.assign(me, { x: wo.x, y: wo.y, z: wo.z, psi: wo.h, pitch: 0, vx: 0, vz: 0, car: wo.car || 0, tier: 0, boost: 0, s: wo.s, ce: 0 });
      myslot = slotOf(st.win);
      for (const o of list) o.d = (o.x - me.x) ** 2 + (o.z - me.z) ** 2;
      list.sort((a, b) => a.d - b.d);
    }
    st.ownSlot = myslot;
    const roll = (steering.deg || 0) * Math.PI / 180;
    const stick = pr.elementClock() * 60;
    st.renderer.render({ me, others: list, santa: { sleigh: st.santa.sleigh(stick), gifts: st.santa.giftsAt(stick) }, myslot, roll: touchMode() ? 0 : roll, horizon: st.horizon, t: now / 1000, eclock: pr.elementClock(), steer: pad.steer }, dt);
    drawOverlay(now, om);
    if (env.dev || env.qs.has('hud')) {
      const ps = pr.errorStats(), rs = st.renderer.stats();
      diag.textContent = (st.renderer.kind === '2d' ? t('rally.view2d', { why: st.rendererWhy }) + ' · ' : '') + `${(st.fpsMeasured || 0).toFixed(0)}fps cap ${wantFps} · draw ${rs.drawMs}ms${rs.res ? ' res ' + rs.res : ''} · miss ${ps.mean.toFixed(2)}/${ps.p95.toFixed(2)} m snaps ${ps.snaps} · ${touchMode() ? 'touch' : st.src}`;
    }
    st.fpsMeasured = (st.fpsMeasured || 60) * 0.98 + (1000 / Math.max(1, dtMs)) * 0.02;
  }
  layout();
  if (S.fullView) { const fv = S.fullView; S.fullView = null; ctl.driveView(fv); }
  raf = requestAnimationFrame(frame);
  if (!st.touchPref && !sensorUsable()) probeMotion();

  const screenObj = { el, ctl, onFb: (fb) => ctl.feedback(fb), update, destroy: () => ctl.destroy() };
  void SURF; void CARS; void playerById;
  return screenObj;
}

export function createDriveController(mg = { id: 'rally' }) { return makeDrive(mg).ctl; }
