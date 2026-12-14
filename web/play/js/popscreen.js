// Party Elephant phone page: the Jingle Pop drive screen (ControlScheme.Drive for the balloon battle), landscape, drawn by us.
//   - input: the Rally drive input (rallydrive.js: gravity-vector steering with a calibration tap, gas / brake touch zones, auto-accelerate,
//     touch-steer fallback, keyboard for desktop tests) plus the item button (C; the gremlin's dash) and the talent button (D)
//   - view: the server's `view` stream -> own-kart prediction on the arena physics (popkart.js) + interpolated rivals -> chase camera
//     (pop3d.js) or the 2D fallback (pop2d.js); HUD: balloons (big, colour coded, flashing on the last), item slots, talent cooldown,
//     status chips, the radar ring of rival directions (no minimap on the phone), the closing-zone arrow and timer, the Shake warning,
//     gremlin mode, the knock-out overlay; haptics from the changes between views
// makePop(mg, helpers) -> { el, ctl, onFb, update, destroy } (the play screen object, see screens-game.js playScreen)
import { h, t, env, prefs, savePrefs, getLang } from './base.js';
import { icon, sheet, btn, slotInfo, slotMarker, slotMarkerImage, drawNameLabel } from './widgets.js';
import { S, send, slotOf, playerById, changed, nameOnlyLabels } from './store.js';
import { motion, requestMotion, probeMotion } from './sensors.js';
import { SantaState } from './santa.js';
import { play, vibrate, flash, confetti } from './fx.js';
import { onGraphicsChange } from './gpucaps.js';
import { Steering, TouchSteer, packButtons, planeFromOrientation, G, BTN } from './rallydrive.js';
import { parsePopView, PopOthers, makePopPredictor, applyWorld, makePopWorld, itemKey, talentKey, radarAlive, ITEM_IDS, meStatus, rivalState } from './popdrive.js';

const DATA = (id) => new URL('../data/pop/' + id + '.json', import.meta.url).href;
const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
const TALENT_CD = 40;
// item and talent glyphs from the shared icon set (the names say what they do; the real art is a later step)
const ITEM_ICON = ['bolt', 'bolt', 'circle', 'glider', 'gift', 'puff', 'square', 'lock', 'star', 'giftOpen', 'heart', 'heart', 'flame', 'steal', 'gear', 'bumper'];
const TALENT_ICON = ['bolt', 'heart', 'puff', 'steal', 'cloud', 'swap'];
const ITEM_BG = ['#FF8A1F', '#FF8A1F', '#E8F2FF', '#F2364B', '#FFC93C', '#8A5C3C', '#7A4B2B', '#38B6FF', '#C6B0FB', '#FFC93C', '#27B36A', '#FF6FA3', '#F2364B', '#FF6FA3', '#B7C2D6', '#8FD8FF'];

// ---------------------------------------------------------------- keyboard (desktop tests)
const keys = new Set();
const onKeyDown = (e) => { if (e.target && e.target.closest && e.target.closest('input,textarea')) return; keys.add(e.key.toLowerCase()); if (e.key.startsWith('Arrow') || e.key === ' ') e.preventDefault(); };
const onKeyUp = (e) => keys.delete(e.key.toLowerCase());
const onBlur = () => keys.clear();

const markerImg = (n) => slotMarkerImage(n);   // shape + slot colour + the player's tag, as on the TV (widgets.js)
const webglOk = () => {
  try { const c = document.createElement('canvas'); const g = c.getContext('webgl2') || c.getContext('webgl'); const x = g && g.getExtension('WEBGL_lose_context'); if (x) x.loseContext(); return !!g; } catch { return false; }
};
const mmss = (s) => { s = Math.max(0, Math.ceil(s)); return Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0'); };

export function makePop(mg, helpers = {}) {
  // ------------------------------------------------------------ state
  const steering = new Steering();
  const touch = new TouchSteer(76);
  const pad = { steer: 0, b: 0, accelHeld: false, brakeHeld: false, item: false };
  const itemHold = { until: 0 }, talentHold = { until: 0 };
  const st = {
    model: null, dyn: null, loading: false, loadErr: null, full: null, predictor: null, others: new PopOthers(), renderer: null, rendererWhy: '',
    src: '', gx: 0, gy: 0, haveG: false, calibrated: false, destroyed: false, lastHud: 0, fps: 60, frames: 0, t0: 0, pitch: 0, shown: null, pending: null,
    sens: prefs.rallySens ?? 1, auto: !!prefs.rallyAuto, horizon: prefs.rallyHorizon !== false, touchPref: !!prefs.rallyTouch,
    santa: new SantaState(), santaAt: -1e9,
    viewCount: 0, serverMe: null, pj: [], bd: null, prev: null, lastWn: 0, gremSince: 0, outShown: false, shakeShown: false, zoneWarned: false,
  };
  steering.sens = st.sens;

  // ------------------------------------------------------------ DOM
  const stage = h('div.ra-stage');
  const over = h('canvas.ra-over');
  const octx = over.getContext('2d');
  const zoneL = h('div.ra-zone.left', h('span', t('rally.brake')));
  const zoneR = h('div.ra-zone.right', h('span', t('rally.gas')));
  const balRow = h('div.po-bals'), balCount = h('b.po-balcount');
  const balEl = h('div.po-balbox', balRow, balCount);
  const placeNum = h('b'), placeSub = h('span');
  const placeEl = h('div.po-place', placeNum, placeSub);
  const timeEl = h('div.po-time');
  const zoneChip = h('div.po-zonechip'); zoneChip.hidden = true;
  const zoneArrow = h('div.po-zonearrow', icon('back')); zoneArrow.hidden = true;
  const fxRow = h('div.po-fx');
  const inflateBar = h('div.po-inflate', h('i')); inflateBar.hidden = true;
  const banner = h('div.ra-banner');
  const shakeEl = h('div.po-shake'); shakeEl.hidden = true;
  const speedNum = h('b.ra-speed-n', '0');
  const fill = h('i.ra-fill'), boostFill = h('i.ra-boostfill');
  const sparks = [0, 1, 2].map((i) => h('i.ra-spark.s' + (i + 1)));
  const meter = h('div.ra-meter', h('div.ra-bar', fill, boostFill), h('div.ra-sparks', sparks), h('div.ra-speed', speedNum, h('span', t('rally.kmh'))));
  const itemGlyph = h('span.po-glyph'), itemName = h('span.po-itemname'), itemCharge = h('b.po-charge'), nextGlyph = h('span.po-next');
  const itemBtn = h('div.ra-btn.item.po-item', { role: 'button', 'aria-label': t('rally.item') }, itemGlyph, itemCharge, nextGlyph, itemName);
  const talentGlyph = h('span.po-glyph'), talentName = h('span.po-itemname');
  const talentBtn = h('div.ra-btn.talent.po-talent', { role: 'button', 'aria-label': t('rally.talent') }, talentGlyph, talentName);
  const gearBtn = h('button.ra-mini.gear', { type: 'button', 'aria-label': t('rally.menu.title') }, icon('gear'));
  const recenterBtn = h('button.ra-mini.recenter', { type: 'button' }, icon('phone'), h('span', t('rally.recenter')));
  // FrameWatch with a manual Graphics choice: a small hint (tap: settings), never a forced change
  const slowHint = h('button.ra-slowhint', { type: 'button' }, icon('gfx'), h('span', t('gfx.slowHint'))); slowHint.hidden = true;
  const count = h('div.ra-count');
  const diag = h('div.ra-diag');
  const card = h('div.ra-card'); card.hidden = true;
  const outEl = h('div.po-out'); outEl.hidden = true;
  const readyBtn = btn({ label: '', kind: 'cream', cls: 'ready', small: true, block: false, quiet: true, onclick: () => { const r = !(S.you && S.you.ready); send({ t: 'ready', ready: r }); play(r ? 'ready' : 'tap', 0.8); vibrate('tap'); } });
  const rulesBtn = btn({ icon: 'book', label: t('rules.short'), kind: 'cream', small: true, block: false, onclick: () => { rules = helpers.openRules && helpers.openRules(mg); } });
  const practice = h('div.ra-practice', rulesBtn, readyBtn);
  let rules = null;
  const root = h('div.ra-root.po-root', stage, over, zoneL, zoneR,
    h('div.ra-hud', balEl, placeEl, timeEl, zoneChip, h('div.ra-topbtns.po-topbtns', recenterBtn, gearBtn, slowHint), banner, practice, fxRow, inflateBar, meter, itemBtn, talentBtn, zoneArrow, shakeEl, count, outEl, diag),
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
  const toastLite = (s) => { banner.textContent = s; banner.className = 'ra-banner show info'; clearTimeout(toastLite.t); toastLite.t = setTimeout(() => { banner.className = 'ra-banner'; banner.dataset.t = ''; }, 900); };

  // ------------------------------------------------------------ settings sheet
  const tgl = (on, onchange, label) => { const i = h('input', { type: 'checkbox', checked: !!on, 'aria-label': label, onchange: () => { play('tap', 0.6); onchange(i.checked); } }); if (env.isIOS) i.setAttribute('switch', ''); return h('label.tgl', i, h('i')); };
  function driveRows() {
    const segs = [0, 1, 2].map((i) => h('button.seg' + (st.sens === i ? '.on' : ''), { type: 'button', onclick: () => { st.sens = i; steering.sens = i; savePrefs({ rallySens: i }); segs.forEach((b, j) => b.classList.toggle('on', j === i)); play('tap', 0.6); } }, t('rally.sens' + i)));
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
    const grem = !!(st.serverMe && st.serverMe.s === 7);
    const accel = zR.held || !!k('arrowup', 'w') || drift || grem;       // a gremlin auto-accelerates
    const brake = zL.held || !!k('arrowdown', 's') || drift;
    const item = now < itemHold.until || keys.has('z') || !!itemHold.down;
    pad.steer = s; pad.accelHeld = accel; pad.brakeHeld = brake; pad.item = item;
    pad.b = packButtons({ accel, brake, auto: st.auto, item, talent: now < talentHold.until || keys.has('x') || !!talentHold.down });
    return pad;
  }
  const padForPredictor = () => ({ steer: pad.steer, accel: !!(pad.b & BTN.A), brake: !!(pad.b & BTN.B), item: pad.item });

  // ------------------------------------------------------------ arena + renderer
  function loadArena(full) {
    if (st.model || st.loading) return;
    st.loading = true;
    fetch(DATA(String(full.arena).replace(/_/g, '-'))).then((r) => { if (!r.ok) throw new Error('arena ' + r.status); return r.json(); })
      .then((json) => {
        if (st.destroyed) return;
        const w = makePopWorld(json, full.pc);
        st.model = w.model; st.dyn = w.dyn;
        st.predictor = makePopPredictor(st.model, st.dyn);
        st.predictor.rttMs = (S.conn && S.conn.rtt) || 40;
        if (!env.qs.has('nobump')) st.predictor.rivals = st.others;
        st.predictor.identity(full.sd ?? 0, S.playerId);
        makeRenderer();
        if (st.pending) { const m = st.pending; st.pending = null; ctl.driveView(m); }
        changed();
      })
      .catch((e) => { st.loadErr = e; console.warn('pop arena', e); banner.textContent = t('rally.loadFailed'); banner.className = 'ra-banner show warn'; });
  }
  async function makeRenderer() {
    const want3d = !env.qs.has('no3d') && !env.qs.has('no2d');
    let why = '';
    if (!want3d) why = 'no3d'; else if (!webglOk()) why = t('rally.noWebgl');
    let r = null;
    if (!why) {
      try { const m = await import('./pop3d.js'); r = m.createPop3D({ model: st.model, dyn: st.dyn, weak: false, avatarOf: (id) => (id < 0 ? S.you && S.you.avatarId : playerById(id)?.avatarId) || null, onLost: () => dropTo2D('context lost'), onSlow: showSlowHint }); }
      catch (e) { console.warn('pop3d unavailable', e); why = String((e && e.message) || e).slice(0, 120); }
    }
    if (st.destroyed) { if (r) r.destroy(); return; }
    if (!r) { const m = await import('./pop2d.js'); r = m.createPop2D({ model: st.model, dyn: st.dyn }); st.rendererWhy = why; }
    st.renderer = r; stage.replaceChildren(r.el);
    diag.textContent = r.kind === '2d' ? t('rally.view2d', { why: st.rendererWhy }) : '';
    if (env.dev) globalThis.__pePop = { st, steering, pad, ctl };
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
    const m = await import('./pop2d.js');
    st.renderer = m.createPop2D({ model: st.model, dyn: st.dyn }); st.rendererWhy = why;
    stage.replaceChildren(st.renderer.el);
    diag.textContent = t('rally.view2d', { why });
  }

  // ------------------------------------------------------------ haptics from what changed between two views
  function haptics(me, prev) {
    if (!prev) return;
    if (me.b < prev.b) {
      if (me.s === 3 || me.s === 4) { vibrate('hit', 1); play('hit', 0.6); } else { vibrate('pop', 1); play('hit', 0.6); }
      if (me.b === 1 && me.s <= 2) { vibrate('last', 1); flash('#F2364B', 1); }
    } else if (me.b > prev.b && prev.s <= 2) { vibrate('steal', 0.9); play('ready', 0.6); }
    if (me.b === 1 && prev.b > 1) { vibrate('last', 1); flash('#F2364B', 1); }
    const slotUsed = (prev.it[0] >= 0 && prev.it[2] <= 0 && (me.it[0] !== prev.it[0] || me.it[1] < prev.it[1]));
    if (slotUsed && me.s <= 2) vibrate('itemUse', 0.8);
    if (me.it[0] >= 0 && me.it[2] > 0 && !(prev.it[0] >= 0 && prev.it[2] > 0)) vibrate('tick', 0.5);
    if (me.sk > 0 && !(prev.sk > 0)) { vibrate('warning', 1); flash('#FF8A1F', 0.8); }
    if (me.zw >= 0 && prev.zw < 0) { vibrate('warning', 1); flash('#F2364B', 0.8); }
    if (me.s === 5 && prev.s !== 5) { vibrate('out', 1); flash('#F2364B', 1); play('hit', 0.8); }
    if (me.s === 7 && prev.s !== 7) { vibrate('bump', 0.9); }
    if ((me.wn & 1) && !(prev.wn & 1)) vibrate('warning', 0.7);
    if (me.tc > prev.tc + 20 && prev.tc <= 0.1) vibrate('dash', 0.8);          // the talent was used (the cooldown restarted)
    if (me.gh === 0 && prev.gh > 0 && me.s <= 2 && me.iv > 0) vibrate('land', 0.5);
  }

  // ------------------------------------------------------------ the controller the page calls
  const ctl = {
    el,
    sample() { updatePad(performance.now()); return { sx: 0, sy: 0, b: pad.b, tx: pad.steer, ty: 0, f: 0 }; },
    feedback(fb) { onFb(fb); },
    driveView(m) {
      const v = parsePopView(m);
      if (!v) return;
      const now = performance.now();
      st.viewCount++;
      if (v.full) { st.full = v.full; loadArena(v.full); }
      if (!st.model) { st.pending = m; return; }
      st.serverMe = v.me;
      st.cel = v.cel != null && v.cel >= 0 ? v.cel : -1; st.win = v.w != null ? v.w : -1;
      st.pj = v.pj; st.bd = v.bd;
      applyWorld(st.dyn, st.predictor, v, S.playerId);
      st.others.feed(v, now);
      st.predictor.rttMs = (S.conn && S.conn.rtt) || st.predictor.rttMs;
      st.predictor.onServer(v.me, v.k, now);
      if (st.santa.feed(v.sa, v.k)) { st.santaAt = now; play('go', 0.7); }
      haptics(v.me, st.prev);
      st.prev = v.me;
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
      if (globalThis.__pePop && globalThis.__pePop.ctl === ctl) delete globalThis.__pePop;
    },
  };

  // ------------------------------------------------------------ feedback / phase
  let lastState = '', lastPhase = '', goTimer = 0, lastReady = null, lastCount = null;
  function onFb(fb) {
    const s = fb.state || '';
    if (s !== lastState) { el.dataset.state = s; if (s === 'won') confetti(30); lastState = s; }
  }
  function paintCard() {
    if (!(S.phase === 'practice' || S.phase === 'countdown')) { card.hidden = true; return; }
    const portrait = window.innerHeight > window.innerWidth, mode = touchMode();
    let kind = '';
    if (env.needsMotionTap && motion.status === 'unknown' && !st.touchPref) kind = 'motion';
    else if (!mode && !st.calibrated) kind = 'calibrate';
    else if (mode && S.phase === 'practice' && !st.touchShown) kind = 'touch';
    if (!kind && portrait && !st.turnDismissed && S.phase === 'practice') kind = 'turn';
    const key = kind + '|' + getLang() + '|' + portrait;
    if (card.dataset.key === key) { card.hidden = !kind; return; }
    card.dataset.key = key; card.hidden = !kind;
    if (!kind) return;
    const phone = h('div.ra-phone', { html: icon('phone').outerHTML });
    if (kind === 'motion') card.replaceChildren(phone, h('p', t('motion.holdSteer')), btn({ label: t('motion.enable'), kind: 'gold', icon: 'phone', block: false, onclick: async () => { await requestMotion(); if (motion.status === 'granted') doCalibrate(); changed(); } }),
      btn({ label: t('rally.touchSteer'), kind: 'cream', small: true, block: false, onclick: () => { st.touchPref = true; savePrefs({ rallyTouch: true }); st.touchShown = true; paintCard(); } }));
    else if (kind === 'calibrate') card.replaceChildren(phone, h('p', t('rally.calibrate.title')), btn({ label: t('rally.calibrate.btn'), kind: 'green', icon: 'check', block: false, onclick: () => doCalibrate() }));
    else if (kind === 'touch') card.replaceChildren(h('p', t('rally.calibrate.touch')), btn({ label: t('rules.gotIt'), kind: 'green', small: true, block: false, onclick: () => { st.touchShown = true; paintCard(); } }));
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
  const glyph = (name, bg) => { const s = h('span.po-ic', { style: { background: bg } }, icon(name)); return s; };
  function paintItem(slotEl, nameEl, id, roulette, charges, bg) {
    if (id < 0) { slotEl.replaceChildren(); nameEl.textContent = ''; return; }
    if (roulette > 0) { const g = glyph(ITEM_ICON[Math.floor(performance.now() / 90) % 16], ITEM_BG[Math.floor(performance.now() / 90) % 16]); g.classList.add('spin'); slotEl.replaceChildren(g); nameEl.textContent = '?'; return; }
    slotEl.replaceChildren(glyph(ITEM_ICON[id] || 'gift', bg || ITEM_BG[id] || '#FFC93C')); nameEl.textContent = t(itemKey(id));
    void charges;
  }
  let balKey = '';
  function hud(now) {
    const sm = st.serverMe, k = st.predictor && st.predictor.kart;
    if (!sm || !k) return;
    const slot = slotInfo(slotOf(S.playerId));
    const grem = sm.s === 7 || sm.s === 8 || sm.s === 9, out = sm.s === 5 || sm.s === 6 || sm.s === 8 || sm.s === 9;
    // balloons: big, in the slot colour, flashing on the last
    const bkey = sm.b + '|' + slot.color + '|' + (grem ? 1 : 0);
    if (bkey !== balKey) {
      balKey = bkey;
      balRow.replaceChildren(...Array.from({ length: Math.max(sm.b, 0) }, () => h('i.po-balloon', { style: { background: slot.color } })));
      balCount.textContent = grem ? '' : '×' + sm.b;
    }
    balEl.classList.toggle('last', sm.b === 1 && !grem); balEl.classList.toggle('hide', grem);
    root.classList.toggle('inv', sm.iv > 0);
    placeNum.textContent = '#' + sm.pl; placeSub.textContent = t('pop.alive', { n: sm.al });
    timeEl.textContent = S.phase === 'playing' ? mmss(sm.left) : '';
    // closing zone
    const pos = k, dist = Math.hypot(pos.x, pos.z), outside = sm.zr > 0 && dist > sm.zr;
    if (sm.zt >= 0 && S.phase === 'playing') { zoneChip.hidden = false; zoneChip.textContent = t('pop.zoneIn', { s: Math.ceil(sm.zt) }); zoneChip.classList.toggle('soon', sm.zt < 10); } else zoneChip.hidden = true;
    const warnZone = (sm.wn & 8) !== 0 || outside || sm.zw >= 0;
    zoneArrow.hidden = !warnZone || out;
    if (warnZone) {
      const ang = Math.atan2(-pos.x, pos.z) - 0;           // bearing to the centre (clockwise from north: x east, z south)
      const bearing = Math.atan2(-pos.x, pos.z), rel = bearing - pos.psi;
      zoneArrow.style.transform = `translate(-50%, -50%) rotate(${(rel * 180 / Math.PI + 90).toFixed(0)}deg)`;
      void ang;
      zoneArrow.dataset.t = sm.zw >= 0 ? Math.ceil(sm.zw) + 's' : '';
    }
    // speed, boost, drift sparks
    const sp = Math.hypot(k.vx, k.vz);
    speedNum.textContent = String(Math.round(sp * 3.6));
    fill.style.transform = `scaleX(${clamp(sp / (k.car.top * 1.3), 0, 1).toFixed(3)})`;
    boostFill.style.transform = `scaleX(${clamp(k.boostTicks / 60 / 1.6, 0, 1).toFixed(3)})`;
    meter.classList.toggle('boosting', k.boostTicks > 0);
    const tier = k.drifting ? k.driftTier : 0;
    sparks.forEach((s, i) => s.classList.toggle('on', tier > i));
    meter.classList.toggle('drifting', k.drifting);
    // item slots and the talent
    const key = [sm.it.join(','), grem ? 1 : 0, getLang()].join('|');
    if (grem) { itemBtn.classList.remove('dim'); itemGlyph.replaceChildren(glyph('bolt', '#FFC93C')); itemName.textContent = t('pop.dash'); itemCharge.textContent = ''; nextGlyph.replaceChildren(); }
    else {
      const first = sm.it[0] >= 0 && sm.it[2] <= 0 ? 0 : sm.it[3] >= 0 && sm.it[5] <= 0 ? 1 : (sm.it[0] >= 0 ? 0 : sm.it[3] >= 0 ? 1 : -1);
      const cur = first === 0 ? sm.it.slice(0, 3) : first === 1 ? sm.it.slice(3, 6) : [-1, 0, 0], nxt = first === 0 ? sm.it.slice(3, 6) : [-1, 0, 0];
      if (sm.it.some((v) => v > 0) || key !== itemBtn.dataset.k || (cur[2] > 0)) {
        paintItem(itemGlyph, itemName, cur[0], cur[2], cur[1]);
        itemCharge.textContent = cur[0] >= 0 && cur[2] <= 0 && cur[1] > 1 ? '×' + cur[1] : '';
        nextGlyph.replaceChildren(...(nxt[0] >= 0 ? [glyph(ITEM_ICON[nxt[0]] || 'gift', ITEM_BG[nxt[0]])] : []));
      }
      itemBtn.dataset.k = key;
      itemBtn.classList.toggle('dim', cur[0] < 0 || cur[2] > 0);
    }
    talentBtn.hidden = grem;
    if (!grem) {
      const tk = 'tal' + sm.tal + getLang();
      if (talentBtn.dataset.k !== tk) { talentBtn.dataset.k = tk; talentGlyph.replaceChildren(glyph(TALENT_ICON[sm.tal] || 'star', '#FF6FA3')); talentName.textContent = t(talentKey(sm.tal)); }
      talentBtn.style.setProperty('--cd', clamp(sm.tc / TALENT_CD, 0, 1).toFixed(3));
      talentBtn.classList.toggle('cooling', sm.tc > 0.05); talentBtn.classList.toggle('dim', sm.tc > 0.05);
    }
    // status chips (guards, effects)
    const chips = [];
    if (sm.sh > 0) chips.push(['shield', sm.sh]); if (sm.mi > 0) chips.push(['mirror', sm.mi]); if (sm.ho > 0) chips.push(['holly', sm.ho]); if (sm.or > 0) chips.push(['orbit', sm.or]);
    if (sm.lv > 0) chips.push(['love', sm.lv]); if (sm.so > 0) chips.push(['soot', sm.so]); if (sm.fx & 1) chips.push(['magnet', 1]); if (sm.iv > 0 && !out) chips.push(['inv', sm.iv]);
    const ck = chips.map((c) => c[0]).join() + getLang();
    if (ck !== fxRow.dataset.k) { fxRow.dataset.k = ck; fxRow.replaceChildren(...chips.map((c) => h('span.po-chip.' + c[0], t('pop.fx.' + c[0])))); }
    inflateBar.hidden = !(sm.inf > 0); if (sm.inf > 0) inflateBar.firstChild.style.transform = `scaleX(${sm.inf.toFixed(3)})`;
    // banner: the most urgent line
    let text = '', cls = '', who = null;
    if (st.cel >= 0 && st.win >= 0) { const wp = st.win === S.playerId ? null : playerById(st.win); if (wp) who = st.win; text = wp ? t('rally.winner', { name: wp.name }) : st.win === S.playerId ? t('rally.youWin') : ''; cls = 'good'; } else
    if (sm.s === 5 || sm.s === 6) { /* out: the overlay says it */ } else
    if (sm.s === 3) { text = t('rally.fell'); cls = 'warn'; }
    else if (sm.s === 4) { text = t('rally.respawn'); cls = 'info'; }
    else if (sm.s === 7) { text = t('pop.gremlin'); cls = 'warn'; if (!st.gremSince) st.gremSince = now; }
    else if (sm.s === 8 || sm.s === 9) { text = t(sm.s === 9 ? 'pop.wound' : 'pop.gremOut'); cls = 'info'; }
    else if (sm.sk > 0) { text = t('pop.shake'); cls = 'bad'; }
    else if (now - st.santaAt < 3000) { text = t('pop.santa'); cls = 'good'; }
    else if (sm.zw >= 0) { text = t('pop.zoneWarn', { s: Math.ceil(sm.zw) }); cls = 'bad'; }
    else if (sm.wn & 1) { text = t('pop.robin'); cls = 'bad'; }
    else if (sm.wn & 2) { text = t('pop.gremlinNear'); cls = 'warn'; }
    else if (sm.b === 1) { text = t('pop.lastBalloon'); cls = 'bad'; }
    else if (S.phase !== 'playing' && S.fb && S.fb.hint) { text = t(S.fb.hint); cls = 'info'; }
    if (sm.s !== 7) st.gremSince = 0;
    if (text !== banner.dataset.t) { banner.dataset.t = text; if (who != null) banner.replaceChildren(slotMarker(slotOf(who), 24), ' ' + text); else banner.textContent = text; banner.className = 'ra-banner' + (text ? ' show ' + cls : ''); }
    root.classList.toggle('wrong', sm.sk > 0 || sm.zw >= 0 || (sm.wn & 1) !== 0);
    shakeEl.hidden = !(sm.sk > 0); root.classList.toggle('shaking', sm.sk > 0);
    // the knock-out overlay and the final placement
    const done = out || S.phase === 'roundResults';
    const okey = done + '|' + sm.s + '|' + sm.pl + '|' + getLang();
    if (okey !== outEl.dataset.k) {
      outEl.dataset.k = okey; outEl.hidden = !done || (sm.s === 8 && false);
      if (done) {
        if (sm.s === 7 || (sm.s === 8 || sm.s === 9)) outEl.replaceChildren(h('b', t('pop.knocked')), h('span', t('pop.gremlinHint')));
        else outEl.replaceChildren(h('b', t('pop.final', { n: sm.pl })), h('span', t('rally.watch')));
        if (sm.s === 5) { play('ready', 0.5); }
      }
    }
    outEl.hidden = !(sm.s === 5 || sm.s === 6 || S.phase === 'roundResults' || (st.gremSince && now - st.gremSince < 4500) || sm.s === 8 || sm.s === 9);
    if (sm.s === 7 && st.gremSince && now - st.gremSince < 4500 && outEl.dataset.g !== '1') { outEl.dataset.g = '1'; outEl.replaceChildren(h('b', t('pop.knocked')), h('span', t('pop.gremlinHint'))); }
    if (sm.s !== 7) outEl.dataset.g = '';
    root.classList.toggle('gremlin', sm.s === 7);
  }

  // ------------------------------------------------------------ overlay: the radar ring, kart tags
  const everyone = [];
  function drawOverlay(now) {
    const Wd = over.width, Hd = over.height;
    if (!Wd) return;
    const dpr = Wd / (rot ? over.getBoundingClientRect().height : over.getBoundingClientRect().width) || 1;
    octx.setTransform(1, 0, 0, 1, 0, 0); octx.clearRect(0, 0, Wd, Hd);
    const pr = st.predictor, k = pr && pr.kart;
    if (st.renderer && st.renderer.kind === 'webgl') {
      // the name alone (host setting labelStyle 'name', the default; farthest drawn first, so the nearest is on top) or the slot marker
      const names = nameOnlyLabels();
      const tags = names ? [...st.renderer.tags].sort((a, b) => b.dist - a.dist) : st.renderer.tags;
      for (const tg of tags) {
        const slot = tg.id === -1 ? (st.ownSlot ?? slotOf(S.playerId)) : slotOf(tg.id), x = tg.sx * Wd, y = tg.sy * Hd;
        let s;
        if (names) {
          const p = playerById(tg.id === -1 ? S.playerId : tg.id);
          if (!p) continue;
          const px = (tg.own ? 15 : Math.max(11, 14 * tg.scale)) * dpr;
          drawNameLabel(octx, x, y, p.name, slot, px, tg.own ? 0.95 : 0.9);
          s = px * 1.5; octx.globalAlpha = tg.own ? 0.95 : 0.9;
        } else {
          // badge mode: a rival's badge doubles as its life meter (a dial over its balloons of the start 3, as the TV's folded tags)
          const dial = !tg.own && tg.b != null, im = dial ? slotMarkerImage(slot, Math.min(3, Math.max(0, tg.b | 0)) / 3) : markerImg(slot);
          if (!im.complete || !im.naturalWidth) continue;
          s = (tg.own ? 28 : 26 * tg.scale) * dpr;
          octx.globalAlpha = tg.own ? 0.95 : 0.9; octx.drawImage(im, x - s / 2, y - s, s, s);
        }
        if (names && !tg.own && tg.b != null) {                       // name labels: balloons left, over the label
          const n = Math.min(5, tg.b | 0), c = slotInfo(slot).color;
          for (let i = 0; i < n; i++) { octx.fillStyle = c; octx.strokeStyle = '#3A2348'; octx.lineWidth = 1.5 * dpr; octx.beginPath(); octx.arc(x + (i - (n - 1) / 2) * 8 * dpr, y - s - 5 * dpr, 3.6 * dpr, 0, Math.PI * 2); octx.fill(); octx.stroke(); }
        }
        if (tg.own) { octx.fillStyle = '#FFC93C'; octx.beginPath(); octx.moveTo(x - 5 * dpr, y + 3 * dpr); octx.lineTo(x + 5 * dpr, y + 3 * dpr); octx.lineTo(x, y + 9 * dpr); octx.fill(); }
      }
      octx.globalAlpha = 1;
    }
    if (!k || !st.serverMe || st.serverMe.s >= 5 && st.serverMe.s !== 7) return;
    // the radar ring: every rival in range as a dot on an ellipse round the middle of the screen, at its bearing from the kart's heading
    // (straight up = ahead), bigger when near, with its balloon count; rivals on screen stay faint
    const cx = Wd / 2, cy = Hd * 0.46, rx = Wd * 0.40, ry = Hd * 0.40;
    octx.strokeStyle = 'rgba(58,35,72,.22)'; octx.lineWidth = 2 * dpr; octx.setLineDash([4 * dpr, 8 * dpr]);
    octx.beginPath(); octx.ellipse(cx, cy, rx, ry, 0, 0, Math.PI * 2); octx.stroke(); octx.setLineDash([]);
    everyone.length = 0;
    for (const o of st.others.everyone()) if (radarAlive(o.s)) { const dx = o.x - k.x, dz = o.z - k.z; everyone.push({ o, d: Math.hypot(dx, dz), a: Math.atan2(dx, -dz) - k.psi }); }
    everyone.sort((p, q) => p.d - q.d);
    let nShown = 0;
    for (const e of everyone) {
      if (nShown >= 10 || e.d > 90 || e.d < 9) continue;
      nShown++;
      const r = clamp(14 - e.d * 0.1, 5, 12) * dpr, sx = cx + Math.sin(e.a) * rx, sy = cy - Math.cos(e.a) * ry, slot = slotOf(e.o.id), info = slotInfo(slot);
      octx.globalAlpha = e.d < 20 ? 0.55 : 0.92;
      octx.fillStyle = info.color; octx.strokeStyle = '#3A2348'; octx.lineWidth = 2.5 * dpr;
      octx.beginPath(); octx.arc(sx, sy, r, 0, Math.PI * 2); octx.fill(); octx.stroke();
      octx.fillStyle = info.textOn; octx.font = `700 ${Math.round(r * 1.25)}px sans-serif`; octx.textAlign = 'center'; octx.textBaseline = 'middle';
      octx.fillText(String(Math.max(0, e.o.b | 0)), sx, sy + 1 * dpr);
      if (e.o.s === 7) { octx.fillStyle = '#6BCB3A'; octx.beginPath(); octx.arc(sx + r * 0.8, sy - r * 0.8, r * 0.4, 0, Math.PI * 2); octx.fill(); }
    }
    octx.globalAlpha = 1;
    if (k.boostTicks > 0) {
      octx.strokeStyle = 'rgba(255,255,255,.55)'; octx.lineWidth = 2 * dpr;
      for (let i = 0; i < 14; i++) {
        const a = ((i * 137.5 + now * 0.35) % 360) * Math.PI / 180, r0 = (0.34 + ((i * 0.37 + now * 0.002) % 0.3)) * Hd, r1 = r0 + (0.1 + 0.05 * (i % 3)) * Hd;
        octx.beginPath(); octx.moveTo(Wd / 2 + Math.cos(a) * r0 * 1.7, Hd / 2 + Math.sin(a) * r0 * 0.9); octx.lineTo(Wd / 2 + Math.cos(a) * r1 * 1.7, Hd / 2 + Math.sin(a) * r1 * 0.9); octx.stroke();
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
    if (pr) { pr.setFrozen(frozenNow(), now); pr.advance(now, padForPredictor); }
    if (!st.t0) st.t0 = now;
    st.frames++;
    if (now - st.t0 > 2000 && !st.fpsDecided) { st.fpsMeasured = (st.frames * 1000) / (now - st.t0); st.fpsDecided = true; if (!env.qs.get('fps') && st.fpsMeasured < 40) st.fps = 30; }
    const wantFps = Number(env.qs.get('fps')) || st.fps;
    if (now - lastRender < 1000 / wantFps - 3) return;
    const dt = Math.min(0.1, (now - lastRender) / 1000 || 0.016); lastRender = now;
    if (now - st.lastHud > 90) { st.lastHud = now; hud(now); }
    if (!st.renderer || !pr || !pr.have || !st.model) { if (!st.model && !st.loadErr) diag.textContent = diag.textContent || t('rally.loading'); drawOverlay(now); return; }
    if (diag.textContent === t('rally.loading')) diag.textContent = '';
    const k = pr.kart, sm = st.serverMe;
    if (pr.serverOwned && sm) {                  // falling, carried back, knocked out: the server's kart, eased
      if (!st.shown) st.shown = { x: sm.x, y: sm.y, z: sm.z, psi: sm.h };
      const e = 0.3; st.shown.x += (sm.x - st.shown.x) * e; st.shown.y += (sm.y - st.shown.y) * e; st.shown.z += (sm.z - st.shown.z) * e;
      let dp = sm.h - st.shown.psi; dp = Math.atan2(Math.sin(dp), Math.cos(dp)); st.shown.psi += dp * e;
    } else st.shown = null;
    const sh = st.shown, sp = Math.hypot(k.vx, k.vz);
    const pitchT = k.grounded ? 0 : Math.atan2(k.vy, Math.max(sp, 1)) * 0.6;
    st.pitch += (pitchT - st.pitch) * 0.25;
    const sCode = pr.serverOwned && sm ? sm.s : k.state === 'gremlin' ? 7 : !k.grounded ? 2 : k.drifting ? 1 : 0;
    const me = { x: sh ? sh.x : k.x, y: sh ? sh.y : k.y, z: sh ? sh.z : k.z, psi: sh ? sh.psi : k.psi, pitch: st.pitch, vx: k.vx, vz: k.vz, car: k.carIndex, tier: k.drifting ? k.driftTier : 0, boost: k.boostTicks / 60, s: sCode, surf: k.surface,
      ...meStatus(sm), id: -1 };
    const om = st.others.sample(now, 100), list = [];
    for (const [id, o] of om) { const r = rivalState(id, o, slotOf(id)); r.d = (o.x - me.x) ** 2 + (o.z - me.z) ** 2; list.push(r); }
    list.sort((a, b) => a.d - b.d);
    // victory cruise: every other phone's camera rides with the winner; the own kart (or gremlin) joins the field
    let myslot = slotOf(S.playerId);
    const wo = st.cel >= 0 && st.win >= 0 && st.win !== S.playerId ? om.get(st.win) : null;
    if (wo) {
      const i = list.findIndex((o) => o.id === st.win);
      if (i >= 0) list.splice(i, 1);
      list.unshift({ id: S.playerId, x: me.x, y: me.y, z: me.z, h: me.psi, s: me.s, car: me.car, slot: myslot, b: me.b, iv: me.iv, sh: me.sh, ho: me.ho, gh: me.gh, d: 0 });
      Object.assign(me, { x: wo.x, y: wo.y, z: wo.z, psi: wo.h, pitch: 0, vx: 0, vz: 0, car: wo.car || 0, tier: 0, boost: 0, s: wo.s, b: wo.b ?? 3, iv: wo.iv || 0, gh: wo.gh || 0, sh: wo.sh || 0, mi: 0, ho: wo.ho || 0 });
      myslot = slotOf(st.win);
      for (const o of list) o.d = (o.x - me.x) ** 2 + (o.z - me.z) ** 2;
      list.sort((a, b) => a.d - b.d);
    }
    st.ownSlot = myslot;
    const roll = (steering.deg || 0) * Math.PI / 180;
    const zr = sm && sm.zr > 0 ? sm.zr : 0;
    const stick = pr.elementClock() * 60;
    st.renderer.render({ me, others: list, pj: st.pj, bd: st.bd, santa: { sleigh: st.santa.sleigh(stick), gifts: st.santa.giftsAt(stick) }, myslot, roll: touchMode() ? 0 : roll, horizon: st.horizon, t: now / 1000, eclock: pr.elementClock(), steer: pad.steer, zr }, dt);
    drawOverlay(now);
    if (env.dev || env.qs.has('hud')) {
      const ps = pr.errorStats(), rs = st.renderer.stats();
      diag.textContent = (st.renderer.kind === '2d' ? t('rally.view2d', { why: st.rendererWhy }) + ' · ' : '') + `${(st.fpsMeasured || 0).toFixed(0)}fps cap ${wantFps} · js ${rs.jsMs}ms draws ${rs.draws} verts ${rs.verts}${rs.res ? ' res ' + rs.res : ''} · miss ${ps.mean.toFixed(2)}/${ps.p95.toFixed(2)} m snaps ${ps.snaps} · ${touchMode() ? 'touch' : st.src}`;
    }
    st.fpsMeasured = (st.fpsMeasured || 60) * 0.98 + (1000 / Math.max(1, dtMs)) * 0.02;
  }
  layout();
  if (S.fullView) { const fv = S.fullView; S.fullView = null; ctl.driveView(fv); }
  raf = requestAnimationFrame(frame);
  if (!st.touchPref && !sensorUsable()) probeMotion();

  void ITEM_IDS;
  return { el, ctl, onFb: (fb) => ctl.feedback(fb), update, destroy: () => ctl.destroy() };
}
