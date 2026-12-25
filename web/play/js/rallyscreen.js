// Party Elephant phone page: the Jingle Rally drive screen (ControlScheme.Drive), landscape, drawn by us (no orientation
// lock: the screen is turned to however the phone is held, drivepad.js, so it also works in the Wi-Fi sign-in popup).
//   - input (drivepad.js): turn the phone like a steering wheel (level = straight ahead; the world view turns back by the same
//     angle, so the horizon stays level), hold the right half for gas and the left half for brake (both while steering: drift),
//     two item slots top left, for the left thumb (slot 1 sends C: the first ready item; slot 2 sends E), auto-accelerate, touch-steer
//     fallback only without motion sensors, keyboard
//   - view: the server's `view` stream -> own-kart prediction + interpolated rivals -> chase camera (rally3d.js) or the
//     2D fallback (rally2d.js), HUD (place, lap, speed / boost meter, drift sparks, wrong way, respawn)
//   - items (rallyitems.js): the held items in the slots (glyph, name, charges, the roulette spin), haptics and flashes from what changed
//     between two views (used, hit, splat, frost, warnings), the pudding splat over the screen, the robin / owl warning with a red edge,
//     the Shooting Star's autopilot hint; the items in play and the kart effects are drawn by rally3d.js (rallyitems3d.js)
// makeDrive(mg, helpers) -> { el, ctl, onFb, update, destroy } (the play screen object, see screens-game.js playScreen)
import { h, t, env, prefs, savePrefs, getLang } from './base.js';
import { icon, sheet, btn, slotInfo, drawNameLabel } from './widgets.js';
import { S, send, slotOf, paintOf, playerById, players, changed } from './store.js';
import { motion, requestMotion, probeMotion } from './sensors.js';
import { SantaState } from './santa.js';
import { play, vibrate, flash, confetti } from './fx.js';
import { onGraphicsChange } from './gpucaps.js';
import { TrackModel, mirrorTrack, SURF } from './rallytrack.js';
import { CARS } from './rallykart.js';
import { TouchSteer, packButtons, parseView, OthersStream, Predictor, frameDue, BTN, talentDial, rallyTalentUsable, KnockStream } from './rallydrive.js';
import { LIGHTS_ON } from './rallydusk.js';
import { makeLandscape, holdArea, tapArea, makeItemCluster, paintTalent, setItemName, resumeWatch } from './drivepad.js';
import { turnPrompt } from './turnprompt.js';
import { slotLook, itemEvents, splatBlobs, drawSplat, FX, WN, ITEM_IDS } from './rallyitems.js';
import { talentKey } from './popdrive.js';
import { icon3d, preload, TALENT_IDS, TALENT_COLOR, iconKey, CHIP_ICON } from './icons3d.js';      // items and talents: the Blender renders shared with the TV
import { createSpeedLines } from './rallyspeedlines.js';
import { itemBoxSpots, BoxPredict } from './rallyboxes.js';
import { BoostSource } from './boostfx.js';

const DATA = (id) => new URL('../data/rally/' + id + '.json', import.meta.url).href;
const clamp = (v, a, b) => Math.min(b, Math.max(a, v));

// ---------------------------------------------------------------- keyboard (desktop tests)
const keys = new Set();
const onKeyDown = (e) => { if (e.target && e.target.closest && e.target.closest('input,textarea')) return; keys.add(e.key.toLowerCase()); if (e.key.startsWith('Arrow') || e.key === ' ') e.preventDefault(); };
const onKeyUp = (e) => keys.delete(e.key.toLowerCase());
const onBlur = () => keys.clear();

const webglOk = () => {
  try {
    const c = document.createElement('canvas'); const g = c.getContext('webgl2') || c.getContext('webgl');
    const x = g && g.getExtension('WEBGL_lose_context'); if (x) x.loseContext();
    return !!g;
  } catch { return false; }
};

export function makeDrive(mg, helpers = {}) {
  // ------------------------------------------------------------ state
  const touch = new TouchSteer(76);
  const pad = { steer: 0, b: 0, accelHeld: false, brakeHeld: false };
  const st = {
    model: null, loading: false, loadErr: null, full: null, laps: 3, mir: false, night: false, sunset: false, dk: null, lightsAt: -1e9,
    predictor: null, others: new OthersStream(), me: null, renderer: null, rendererWhy: '',
    destroyed: false,
    lastDraw: 0, lastHud: 0, fps: 60, frames: 0, t0: 0, pitch: 0, shown: null, lastView: 0, pending: null,
    sens: prefs.rallySens ?? 1, auto: !!prefs.rallyAuto,
    lastPlace: 0, lastLap: 0, finishedShown: false, flashLap: 0, viewCount: 0, serverMe: null,
    santa: new SantaState(), santaAt: -1e9, giftAt: -1e9, knocks: new KnockStream(), boostSrc: new BoostSource(),
    boxes: new BoxPredict(), boxSpots: null,     // the item boxes as shown: the server's ib plus the own kart's takes, predicted (rallyboxes.js)
  };
  // ------------------------------------------------------------ DOM
  const stage = h('div.ra-stage');
  const over = h('canvas.ra-over');
  const octx = over.getContext('2d');
  const speedLines = createSpeedLines();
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
  // the same top-left cluster as Jingle Pop's (the right thumb holds the gas; place, lap and the gear are top right): two item slots (rallyitems.js slotLook) and the talent (hidden: the view has no talent yet)
  const items = makeItemCluster({ labels: { item: t('rally.item'), talent: t('rally.talent') }, onTap: () => vibrate('tap', 0.5) });
  const gearBtn = h('button.ra-mini.gear', { type: 'button', 'aria-label': t('rally.menu.title') }, icon('gear'));
  // FrameWatch with a manual Graphics choice: a small hint (tap: settings), never a forced change
  const slowHint = h('button.ra-slowhint', { type: 'button' }, icon('gfx'), h('span', t('gfx.slowHint'))); slowHint.hidden = true;
  const count = h('div.ra-count');
  const diag = h('div.ra-diag');
  const warnEl = h('div.ri-warn'); warnEl.hidden = true;     // robin / owl after me, a Star or Bell kart near
  const card = h('div.ra-card'); card.hidden = true;
  const finishEl = h('div.ra-finish'); finishEl.hidden = true;
  const readyBtn = btn({ label: '', kind: 'cream', cls: 'ready', small: true, block: false, quiet: true, onclick: () => { const r = !(S.you && S.you.ready); send({ t: 'ready', ready: r }); play(r ? 'ready' : 'tap', 0.8); vibrate('tap'); } });
  const rulesBtn = btn({ icon: 'book', label: t('rules.short'), kind: 'cream', small: true, block: false, onclick: () => { rules = helpers.openRules && helpers.openRules(mg); } });
  const practice = h('div.ra-practice', rulesBtn, readyBtn);
  let rules = null;
  const root = h('div.ra-root', stage, over, zoneL, zoneR,
    h('div.ra-hud', posEl, lapEl, h('div.ra-topbtns', gearBtn, slowHint), h('div.ra-topmid', banner, practice), meter, items.el, warnEl, count, finishEl, diag),
    card);
  root.setAttribute('data-scheme', 'drive');
  const el = h('div.screen.play.ra-screen', { 'data-scheme': 'drive' }, root);

  // ------------------------------------------------------------ landscape layout (drawn by us, no orientation lock) and the wheel
  const lands = makeLandscape(root, over);
  const turn = turnPrompt({ kind: 'drive' });     // "Turn your phone sideways" while it is held upright (turnprompt.js): inputs neutral meanwhile
  const steering = lands.steering;
  steering.sens = st.sens;
  const layout = () => lands.relayout();
  document.documentElement.classList.add('drive-on');
  addEventListener('resize', layout);
  if (screen.orientation && screen.orientation.addEventListener) screen.orientation.addEventListener('change', layout);
  addEventListener('keydown', onKeyDown); addEventListener('keyup', onKeyUp); addEventListener('blur', onBlur);

  // ------------------------------------------------------------ touch: right half gas, left half brake, item slots (multi-touch)
  // The touch-steer fallback (no motion sensors) slides the first gas thumb left and right.
  let steerId = null;
  const zL = holdArea(zoneL);
  const zR = holdArea(zoneR, {
    down: (id, x, y) => { if (touchMode() && steerId == null) { steerId = id; touch.down(lands.uiX(x, y)); } },
    move: (id, x, y) => { if (id === steerId && touchMode()) touch.move(lands.uiX(x, y)); },
    up: (id) => { if (id === steerId) { steerId = null; touch.up(); } },
  });
  const slotTap = items.slots.map((sl) => tapArea(sl.el, () => vibrate('tap', 0.5)));

  // ------------------------------------------------------------ away and back (screen off and on, another app): nothing held, a fresh prediction
  // Fingers on the screen when it went off never send their touchend: every hold is let go (a thumb still on the gas is taken again on its
  // next move, drivepad.js holdArea). The prediction starts over from the server's newest kart (rallydrive.js Predictor.resume): its inputs,
  // time alignment and stream clock are from before, and a socket's backlog of views comes in a burst.
  function releaseAll() {
    zL.release(); zR.release(); for (const s of slotTap) s.release(); items.talent.tap.release();
    steerId = null; touch.up(); keys.clear(); keySteer = 0;
  }
  const away = resumeWatch((now, wasAway) => {
    if (wasAway) releaseAll();
    lastNow = 0;
    if (st.predictor) st.predictor.resume(now);
    st.others.reset();
  }, releaseAll);

  // ------------------------------------------------------------ settings sheet
  const tgl = (on, onchange, label) => { const i = h('input', { type: 'checkbox', checked: !!on, 'aria-label': label, onchange: () => { play('tap', 0.6); onchange(i.checked); } }); if (env.isIOS) i.setAttribute('switch', ''); return h('label.tgl', i, h('i')); };
  function driveRows() {
    const segs = [0, 1, 2].map((i) => h('button.seg' + (st.sens === i ? '.on' : ''), { type: 'button', onclick: (e) => { st.sens = i; steering.sens = i; savePrefs({ rallySens: i }); segs.forEach((b, j) => b.classList.toggle('on', j === i)); play('tap', 0.6); } }, t('rally.sens' + i)));
    const row = (label, sub, ctl) => h('div.set-row', h('div.set-main', h('div.set-top', h('b', label), ctl), sub && h('span.fine', sub)));
    return [
      row(t('rally.sens'), null, h('div.segs', segs)),
      row(t('rally.auto'), t('rally.autoSub'), tgl(st.auto, (v) => { st.auto = v; savePrefs({ rallyAuto: v }); }, t('rally.auto'))),
    ];
  }
  const openMenu = () => { slowHint.hidden = true; if (helpers.openSettings) helpers.openSettings({ extra: driveRows(), extraTitle: t('rally.menu.title') }); else sheet(driveRows(), { title: t('rally.menu.title'), tab: 'green', cls: 'rally-menu' }); };
  gearBtn.addEventListener('click', openMenu);
  slowHint.addEventListener('click', openMenu);

  // ------------------------------------------------------------ input
  const touchMode = () => !sensorUsable();          // the touch-steer fallback: only without motion sensors
  function sensorUsable() { const now = performance.now(); return motion.status === 'granted' && ((motion.acc && now - motion.accAt < 600) || now - motion.rawAt < 600); }
  let keySteer = 0;
  function updatePad(now) {
    lands.tick(now);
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
    pad.b = packButtons({ accel, brake, auto: st.auto, item: slotTap[0].on || keys.has('z'), item2: slotTap[1].on || keys.has('c'), talent: items.talent.tap.on || keys.has('x') });
    if (turn.shown) { pad.steer = 0; pad.b = 0; pad.accelHeld = false; pad.brakeHeld = false; }
    return pad;
  }
  const padForPredictor = () => ({ steer: pad.steer, accel: !!(pad.b & BTN.A), brake: !!(pad.b & BTN.B) });

  // ------------------------------------------------------------ track + renderer
  // The road this screen's model, prediction and renderer were built for: the track, its mirroring, night and sunset. The practice and the
  // race are separate games with their own seeds (this screen stays up from one to the other) and the mirroring is drawn from the seed: a
  // full view of another road rebuilds all of it. Otherwise the prediction drives the race on the practice's road (where the two roads part,
  // the server's kart ran off its own road onto the verge, stalled or fell). The same road with a new seed only takes the seed (a rebuild
  // costs the phone a second or more, right in the countdown).
  const trackKey = (full) => [String(full.trk).replace(/[-_]mirror$/, '').replace(/_/g, '-'), full.mir ? 1 : 0, full.night ? 1 : 0, full.sunset ? 1 : 0].join('|');
  function loadTrack(full) {
    const key = trackKey(full);
    if (st.model && st.modelKey !== key) {
      // another road: first the neutral inputs go out for a few frames (sample), then the old road goes and the new one is built from the
      // newest full view. Building holds the page for a second or more, and the server keeps the last input meanwhile: no throttle or lock
      // is left held through it (it comes in the countdown, and may last into the start)
      st.hold = true;
      if (!st.dropTimer) st.dropTimer = setTimeout(() => { st.dropTimer = 0; if (st.destroyed) return; dropTrack(); loadTrack(st.full); }, 150);
      return;
    }
    if (st.model && st.predictor) st.predictor.identity(full.sd ?? 0, S.playerId);
    if (st.model || (st.loading && st.loadingKey === key)) return;
    st.loading = true; st.loadingKey = key;
    const id = String(full.trk).replace(/[-_]mirror$/, '').replace(/_/g, '-');
    fetch(DATA(id)).then((r) => { if (!r.ok) throw new Error('track ' + r.status); return r.json(); })
      .then((json) => {
        if (st.destroyed) return;
        if (st.loadingKey !== key) return;          // superseded by a view of another road while this one loaded
        st.loading = false; st.modelKey = key;
        const model = st.model = new TrackModel(full.mir ? mirrorTrack(json) : json);
        st.predictor = new Predictor(st.model);
        st.predictor.rttMs = (S.conn && S.conn.rtt) || 40;
        if (!env.qs.has('nobump')) st.predictor.rivals = st.others;
        st.predictor.identity((st.full || full).sd ?? 0, S.playerId);      // the newest full view's seed (the same road may have come again)
        st.predictor.setLoose(st.model.loose);
        st.boxSpots = itemBoxSpots(st.model); st.boxes.reset();
        makeRenderer().finally(() => { if (st.model === model) st.hold = false; });
        if (st.pending) { const m = st.pending; st.pending = null; ctl.driveView(m); }
        changed();
      })
      .catch((e) => { if (st.loadingKey !== key) return; st.loading = false; st.hold = false; st.loadErr = e; console.warn('rally track', e); banner.textContent = t('rally.loadFailed'); banner.className = 'ra-banner show warn'; });
  }
  /** Forgets the model, the prediction and the renderer of the previous road (loadTrack builds the new one); the phone sends no throttle and
   *  no steering (st.hold) until the new road is up. */
  function dropTrack() {
    st.hold = true;
    const old = st.renderer; st.renderer = null; if (old) old.destroy();
    st.model = null; st.predictor = null; st.modelKey = null; st.pending = null; st.serverMe = null;
    st.others = new OthersStream(); st.knocks = new KnockStream(); st.santa = new SantaState(); st.boxSpots = null; st.boxes.reset();
  }
  async function makeRenderer() {
    const model = st.model;
    const want3d = !env.qs.has('no3d') && !env.qs.has('no2d');
    let why = '';
    if (!want3d) why = 'no3d';
    else if (!webglOk()) why = t('rally.noWebgl');
    let r = null;
    if (!why) {
      try { const m = await import('./rally3d.js'); r = m.createRally3D({ model, night: st.night, sunset: st.sunset, weak: false, avatarOf: (id) => (id < 0 ? S.you && S.you.avatarId : playerById(id)?.avatarId) || null, onLost: () => dropTo2D('context lost'), onSlow: showSlowHint }); }
      catch (e) { console.warn('rally3d unavailable', e); why = String((e && e.message) || e).slice(0, 120); }
    }
    if (st.destroyed || st.model !== model) { if (r) r.destroy(); return; }       // destroyed, or another road came in meanwhile
    if (!r) { const m = await import('./rally2d.js'); r = m.createRally2D({ model }); st.rendererWhy = why; }
    if (st.destroyed || st.model !== model) { r.destroy(); return; }
    st.renderer = r; stage.replaceChildren(r.el);
    diag.textContent = r.kind === '2d' ? t('rally.view2d', { why: st.rendererWhy }) : '';
    if (env.dev) globalThis.__peRally = { st, steering, lands, pad, ctl };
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

  // ------------------------------------------------------------ items: haptics, flashes and sounds from what changed between two views
  function itemFeedback(me, prev, now) {
    if (me.sx > 0) { if (!(st.sx > 0) || !st.splat) st.splat = { blobs: splatBlobs((now | 0) + 1, over.width / Math.max(1, over.height) || 2), at: now }; st.sx = me.sx; st.sxAt = now; } else st.sx = 0;
    // the boost's source (boostfx.js): a cocoa just used, the talent just fired (its recharge starts)
    if (me && prev && me.it && prev.it) for (let n = 0; n < 2; n++) if (prev.it[n * 3] >= 0 && prev.it[n * 3 + 2] <= 0 && (me.it[n * 3] !== prev.it[n * 3] || me.it[n * 3 + 1] < prev.it[n * 3 + 1])) st.boostSrc.item(prev.it[n * 3], now / 1000);
    if (me && prev && me.tal >= 0 && me.tc > 1 && !(prev.tc > 0.05)) {
      // the talent fired: a short glow in its colour (the server's haptic buzzes), besides the button emptying into its recharge dial
      st.boostSrc.talent(me.tal, now / 1000);
      flash(TALENT_COLOR[me.tal] || '#FFC93C', 0.5);
    }
    for (const e of itemEvents(me, prev)) {
      switch (e) {
        case 'use': vibrate('itemUse', 0.8); play('tap', 0.7); break;
        case 'roll': play('tap', 0.5); break;
        case 'land': vibrate('tick', 0.4); play('ready', 0.45); break;
        case 'hit': vibrate('hit', 1); flash('#F2364B', 0.8); play('hit', 0.7); break;
        case 'launch': vibrate('bump', 1); break;
        case 'splat': vibrate('hit', 0.6); play('hit', 0.4); break;
        case 'frost': vibrate('bump', 0.7); flash('#8FD8FF', 0.8); break;
        case 'robin': case 'owl': vibrate('warning', 1); play('tap', 0.8); break;
        case 'star': case 'bell': vibrate('boost', 1); flash('#FFC93C', 0.7); play('go', 0.6); break;
        case 'shieldOn': flash('#8FD8FF', 0.5); break;
        default: break;
      }
    }
  }

  // ------------------------------------------------------------ the controller the page calls
  const ctl = {
    el,
    /** Called by the 60/s input loop of app.js: the packet fields. */
    sample() {
      updatePad(performance.now());
      for (const s of slotTap) s.sent(); items.talent.tap.sent();      // a tap stays pressed until it went out (drivepad.js tapArea)
      return st.hold ? { sx: 0, sy: 0, b: 0, tx: 0, ty: 0, f: 0 } : { sx: 0, sy: 0, b: pad.b, tx: pad.steer, ty: 0, f: 0 };
    },
    feedback(fb) { onFb(fb); },
    driveView(m) {
      const v = parseView(m);
      if (!v) return;
      const now = performance.now();
      st.viewCount++;
      if (v.full) { st.full = v.full; st.laps = v.full.laps || st.laps; st.night = v.full.night; st.sunset = v.full.sunset; st.mir = v.full.mir; loadTrack(v.full); }
      if (v.dk != null) {                    // a sunset run's light (rallydusk.js); the banner when the lamps come on (not when joining after it)
        if (st.dk != null && st.dk < LIGHTS_ON && v.dk >= LIGHTS_ON) st.lightsAt = now;
        st.dk = v.dk;
      }
      if (!st.model) { st.pending = m; return; }
      if (!st.full && S.st && S.st.minigame) { /* first message was missed: ask nothing, the server resends on reconnect */ }
      st.serverMe = v.me;
      st.cel = v.cel != null && v.cel >= 0 ? v.cel : -1; st.win = v.w != null ? v.w : -1;
      st.ib = v.ib; st.boxes.server(v.ib); st.pj = v.pj; st.cr = v.cr; st.knocks.feed(v.cr, v.k, now);
      st.model.loose.apply(v.loose, now);      // the loose props where the server has them (rallyloose.js)
      itemFeedback(v.me, st.prevMe, now); st.prevMe = v.me;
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
      st.destroyed = true; cancelAnimationFrame(raf); offGfx(); away.destroy(); clearTimeout(showSlowHint.t);
      removeEventListener('resize', layout); removeEventListener('keydown', onKeyDown); removeEventListener('keyup', onKeyUp); removeEventListener('blur', onBlur);
      if (screen.orientation && screen.orientation.removeEventListener) screen.orientation.removeEventListener('change', layout);
      document.documentElement.classList.remove('drive-on'); lands.destroy(); turn.destroy();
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
    const mode = touchMode();
    let kind = '';
    if (env.needsMotionTap && motion.status === 'unknown') kind = 'motion';
    else if (mode && S.phase === 'practice' && !st.touchShown) kind = 'touch';
    const key = kind + '|' + getLang();
    if (card.dataset.key === key) { card.hidden = !kind; return; }
    card.dataset.key = key;
    card.hidden = !kind;
    if (!kind) return;
    const phone = h('div.ra-phone', { html: icon('phone').outerHTML });
    if (kind === 'motion') card.replaceChildren(phone, h('p', t('motion.holdSteer')), btn({ label: t('motion.enable'), kind: 'gold', icon: 'phone', block: false, onclick: async () => { await requestMotion(); play('ready', 0.7); vibrate('tap'); changed(); } }));
    else if (kind === 'touch') { card.replaceChildren(h('p', t('rally.calibrate.touch')), btn({ label: t('rules.gotIt'), kind: 'green', small: true, block: false, onclick: () => { st.touchShown = true; paintCard(); } })); }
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
  const itemPic = (i) => icon3d('rally', ITEM_IDS[i] || ITEM_IDS[0], 'item');
  preload('rally', ITEM_IDS);          // the roulette cycles through all of them
  function paintSlots(sm, now) {
    const spinning = sm.it[2] > 0 || sm.it[5] > 0;
    const key = sm.it.join(',') + '|' + getLang();
    if (key === items.el.dataset.k && !spinning) return;
    items.el.dataset.k = key;
    for (let n = 0; n < 2; n++) {
      const sl = items.slots[n], L = slotLook(sm.it, n, now);
      if (L.empty) { sl.glyph.replaceChildren(); setItemName(sl.name, ''); }
      else {
        const g = itemPic(L.item); if (L.spin) g.classList.add('spin');
        sl.glyph.replaceChildren(g); setItemName(sl.name, L.spin ? '?' : t(L.key));
      }
      sl.charge.textContent = L.charge;
      sl.el.classList.toggle('empty', L.empty); sl.el.classList.toggle('has3d', !L.empty); sl.el.classList.toggle('dim', L.dim && !L.empty);
      const rl = sm.it[n * 3 + 2], was = sl.rl || 0; sl.rl = rl;
      if (was > 0 && rl <= 0 && !L.empty) { sl.el.classList.remove('land'); void sl.el.offsetWidth; sl.el.classList.add('land'); setTimeout(() => sl.el.classList.remove('land'), 450); }   // the roulette stopped: a pop
    }
  }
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
    let text = '', cls = '', ic = '';
    if (st.cel >= 0 && st.win >= 0) { const wp = st.win === S.playerId ? null : playerById(st.win); text = wp ? t('rally.winner', { name: wp.name }) : st.win === S.playerId ? t('rally.youWin') : ''; cls = 'good'; ic = 'event/finish'; } else
    if (sm.s === 3) { text = t('rally.fell'); cls = 'warn'; ic = 'event/fall'; }
    else if (sm.s === 4) { text = t('rally.respawn'); cls = 'info'; ic = 'event/respawn'; }
    else if (sm.fx & FX.star) { text = t('rally.autopilot'); cls = 'good'; ic = 'rally/shootingStar'; }      // the Shooting Star: the server steers
    else if (sm.wr) { text = '⚠ ' + t('rally.wrongWay') + ' ⚠'; cls = 'bad'; ic = 'event/wrongWay'; }
    else if (now - st.giftAt < 1200) { text = t('rally.santaGift'); cls = 'good'; ic = 'event/santa'; }
    else if (now - st.santaAt < 3000) { text = t('rally.santa'); cls = 'good'; ic = 'event/santa'; }
    else if (now - st.lightsAt < 3000) { text = t('rally.lightsOn'); cls = 'good'; ic = 'event/lightsOn'; }
    else if (now - st.flashLap < 2500 && sm.lp >= st.laps) { text = t('rally.lastLap'); cls = 'good'; ic = 'event/lastLap'; }
    else if (S.phase !== 'playing' && S.fb && S.fb.hint) { text = t(S.fb.hint); cls = 'info'; }
    if (text !== banner.dataset.t) { banner.dataset.t = text; banner.replaceChildren(...[iconKey(ic, 'ban-ic'), text].filter(Boolean)); banner.className = 'ra-banner' + (text ? ' show ' + cls : ''); }
    // finish overlay
    const done = sm.s === 5;
    if (done !== !finishEl.hidden) {
      finishEl.hidden = !done;
      if (done) { finishEl.replaceChildren(h('b', t('rally.finished', { n: sm.pl })), h('span', t('rally.watch'))); play('ready'); confetti(24); }
    }
    root.classList.toggle('wrong', !!sm.wr);
    // the two item slots: the held item (glyph, name, charges), the roulette spinning while it runs
    paintSlots(sm, now);
    // warnings: a homing robin or the Snow Owl after me (red edge, its glyph), a Shooting Star / Golden Bell kart near (orange)
    const wk = sm.wn & WN.owl ? 'owl' : sm.wn & WN.robin ? 'robin' : sm.wn & WN.star ? 'star' : '';
    if (warnEl.dataset.k !== wk + getLang()) {
      warnEl.dataset.k = wk + getLang(); warnEl.hidden = !wk;
      warnEl.className = 'ri-warn' + (wk === 'star' ? ' soft' : '');
      if (wk) warnEl.replaceChildren(icon3d('rally', wk === 'owl' ? 'snowOwl' : wk === 'robin' ? 'robin' : 'shootingStar', 'warn'), h('b', t(wk === 'owl' ? 'rally.warnOwl' : wk === 'robin' ? 'rally.warnRobin' : 'rally.warnStar')));
    }
    root.classList.toggle('ri-danger', (sm.wn & (WN.robin | WN.owl)) !== 0);
    // the talent button follows the view's tal / tc (the same talents as Jingle Pop)
    paintTalent(items.talent, talentDial(sm, 40, rallyTalentUsable(sm)), (id) => { items.talent.glyph.replaceChildren(icon3d('talent', TALENT_IDS[id] || TALENT_IDS[0])); items.talent.el.style.setProperty('--tc', TALENT_COLOR[id] || TALENT_COLOR[0]); setItemName(items.talent.name, t(talentKey(id))); }, getLang());
  }

  // ------------------------------------------------------------ overlay: kart tags, speed lines (no minimap on the phone: the TV has it)
  function drawOverlay(now, others) {
    const W = over.width, H = over.height;
    if (!W) return;
    const dpr = lands.overScale();
    octx.setTransform(1, 0, 0, 1, 0, 0); octx.clearRect(0, 0, W, H);
    // kart tags above the nearest rivals and the own kart: the name alone on a pill in the slot colour, farthest drawn first so the
    // nearest is on top. Never the slot marker (whatever the host's labelStyle): it pairs a kart with the TV's minimap, which the phone has not
    if (st.renderer && st.renderer.kind === 'webgl') {
      for (const tg of [...st.renderer.tags].sort((a, b) => b.dist - a.dist)) {
        const p = playerById(tg.id === -1 ? S.playerId : tg.id);
        const slot = tg.id === -1 ? (st.ownSlot ?? slotOf(S.playerId)) : slotOf(tg.id), x = tg.sx * W, y = tg.sy * H;
        if (p) drawNameLabel(octx, x, y, p.name, slot, (tg.own ? 15 : Math.max(11, 14 * tg.scale)) * dpr, tg.own ? 0.95 : 0.9);
        if (tg.own) { octx.fillStyle = '#FFC93C'; octx.beginPath(); octx.moveTo(x - 5 * dpr, y + 3 * dpr); octx.lineTo(x + 5 * dpr, y + 3 * dpr); octx.lineTo(x, y + 9 * dpr); octx.fill(); }
      }
    }
    // pudding splat over my screen (Pudding Splat): fades out in its last second
    if (st.sx > 0 && st.splat) {
      const left = st.sx - (now - st.sxAt) / 1000;
      if (left > 0) drawSplat(octx, W, H, st.splat.blobs, Math.min(1, left), (now - st.splat.at) / 1000);
      else { st.sx = 0; st.splat = null; }
    } else st.splat = null;
    // speed lines while boosting
    const k = st.predictor && st.predictor.kart;
    speedLines.draw(octx, W, H, !!(k && k.boostTicks > 0), k ? Math.min(1.3, Math.max(0.75, k.boostStr || 0.85)) : 1, now);
  }

  // ------------------------------------------------------------ frame loop
  let raf = 0, lastNow = 0, lastRender = 0;
  const frozenNow = () => !!(S.st && (S.st.paused || S.st.resumeIn != null));   // the server is not ticking
  function frame(now) {
    raf = requestAnimationFrame(frame);
    if (document.hidden || st.destroyed) return;
    away.frame(now);
    const dtMs = lastNow ? Math.min(100, now - lastNow) : 16.7; lastNow = now;
    updatePad(now);
    const pr = st.predictor;
    if (pr) {
      pr.setFrozen(frozenNow(), now);
      pr.advance(now, padForPredictor);
      // the boost source of my kart (boostfx.js): what fired it this frame, for the plume's colours
      if (pr.have) { const kk = pr.kart, b = st.boostSrc.frame(pr.events, kk.drifting ? kk.driftTier : 0, kk.surface === SURF.boost, kk.boostTicks > 0, now / 1000); if (b.fired != null) st.bfire = b.fired; st.bsrc = b.src; }
      // the own kart through an item box: it goes at once on this phone (the server's word is a round trip away, the box back after 1 s)
      if (pr.have && !pr.serverOwned && st.boxSpots && !env.qs.has('noboxpredict')) st.boxes.touch(st.boxSpots, pr.kart, now);
      if (pr.events.length) { if (pr.events.includes('santaGift')) { st.giftAt = now; play('ready', 0.8); } pr.events.length = 0; }
    }
    if (!st.t0) st.t0 = now;
    st.frames++;
    if (now - st.t0 > 2000 && !st.fpsDecided) { st.fpsMeasured = (st.frames * 1000) / (now - st.t0); st.fpsDecided = true; if (!env.qs.get('fps') && st.fpsMeasured < 40) st.fps = 30; }
    const wantFps = Number(env.qs.get('fps')) || st.fps;
    if (!frameDue(now, lastRender, wantFps, env.qs.has('fps'))) return;
    const dt = Math.min(0.1, (now - lastRender) / 1000 || 0.016); lastRender = now;
    if (now - st.lastHud > 90) { st.lastHud = now; hud(now); }
    if (!st.renderer || !pr || !pr.have || !st.model) { if (!st.model && !st.loadErr) diag.textContent = diag.textContent || t('rally.loading'); drawOverlay(now, new Map()); return; }
    if (diag.textContent === t('rally.loading')) diag.textContent = '';
    const k = pr.kart;
    if (pr.serverOwned) {                       // falling, carried back, finished: the server's kart, eased
      const sm = st.serverMe;
      if (sm) {
        if (!st.shown) st.shown = st.drawn && Math.hypot(sm.x - st.drawn.x, sm.z - st.drawn.z) < 6 ? { ...st.drawn } : { x: sm.x, y: sm.y, z: sm.z, psi: sm.h };
        const e = 1 - Math.exp(-dt * 21); st.shown.x += (sm.x - st.shown.x) * e; st.shown.y += (sm.y - st.shown.y) * e; st.shown.z += (sm.z - st.shown.z) * e;
        let dp = sm.h - st.shown.psi; dp = Math.atan2(Math.sin(dp), Math.cos(dp)); st.shown.psi += dp * e;
      }
    } else { if (st.shown) pr.easeFrom(st.shown); st.shown = null; }
    const at = st.shown || pr.pose(); st.drawn = { x: at.x, y: at.y, z: at.z, psi: at.psi };
    const sp = Math.hypot(k.vx, k.vz);
    const pitchT = k.grounded ? (k.tp ? Math.atan(k.m.slope(k.tp)) : 0) : Math.atan2(k.vy, Math.max(sp, 1));
    st.pitch += (pitchT - st.pitch) * (1 - Math.exp(-dt * 17));
    const sCode = pr.serverOwned && st.serverMe ? st.serverMe.s : !k.grounded ? 2 : k.drifting ? 1 : 0;
    const me = { x: at.x, y: at.y, z: at.z, psi: at.psi, pitch: st.pitch, vx: k.vx, vz: k.vz, car: k.carIndex, tier: k.drifting ? k.driftTier : 0, boost: k.boostTicks / 60, s: sCode, surf: k.surface,
      ce: pr.serverOwned && st.serverMe ? st.serverMe.ce || 0 : (k.tp ? k.m.ceilingAt(k.tp) : 0), fx: st.serverMe ? st.serverMe.fx | 0 : 0, tg: st.serverMe ? st.serverMe.tg : null,
      bsrc: st.bsrc ?? 0, bfire: st.bfire ?? null };
    st.bfire = null;
    const om = st.others.sample(now, 100);
    const list = [];
    for (const [id, o] of om) list.push({ id, x: o.x, y: o.y, z: o.z, h: o.h, sp: o.sp, s: o.s, car: o.car || 0, fx: o.fx | 0, tg: o.tg, slot: slotOf(id), paint: paintOf(id), d: (o.x - me.x) ** 2 + (o.z - me.z) ** 2 });
    // victory lap: every other phone's camera rides with the winner; the own kart joins the field
    let myslot = slotOf(S.playerId);
    let mypaint = paintOf(S.playerId);
    const wo = st.cel >= 0 && st.win >= 0 && st.win !== S.playerId ? om.get(st.win) : null;
    if (wo) {
      const i = list.findIndex((o) => o.id === st.win);
      if (i >= 0) list.splice(i, 1);
      list.unshift({ id: S.playerId, x: me.x, y: me.y, z: me.z, h: me.psi, s: me.s, car: me.car, fx: me.fx, slot: myslot, paint: mypaint, d: 0 });
      Object.assign(me, { x: wo.x, y: wo.y, z: wo.z, psi: wo.h, pitch: 0, vx: 0, vz: 0, car: wo.car || 0, tier: 0, boost: 0, s: wo.s, ce: 0, fx: wo.fx | 0 });
      myslot = slotOf(st.win);
      mypaint = paintOf(st.win);
      for (const o of list) o.d = (o.x - me.x) ** 2 + (o.z - me.z) ** 2;
      list.sort((a, b) => a.d - b.d);
    }
    st.ownSlot = myslot;
    const roll = touchMode() ? 0 : lands.rollRad();     // the world turns back by the wheel angle: its horizon stays level with the real one
    const stick = pr.elementClock() * 60;
    st.renderer.render({ me, others: list, preload: S.phase !== 'playing', santa: { sleigh: st.santa.sleigh(stick), gifts: st.santa.giftsAt(stick) }, myslot, mypaint, roll, horizon: true, t: now / 1000, eclock: pr.elementClock(), steer: pad.steer, dusk: st.dk, ib: st.boxes.shown(), pj: st.pj, cr: st.knocks.at(now) }, dt);
    drawOverlay(now, om);
    if (env.dev || env.qs.has('hud')) {
      const ps = pr.errorStats(), rs = st.renderer.stats();
      diag.textContent = (st.renderer.kind === '2d' ? t('rally.view2d', { why: st.rendererWhy }) + ' · ' : '') + `${(st.fpsMeasured || 0).toFixed(0)}fps cap ${wantFps} · draw ${rs.drawMs}ms${rs.res ? ' res ' + rs.res : ''} · miss ${ps.mean.toFixed(2)}/${ps.p95.toFixed(2)} m snaps ${ps.snaps} · ${touchMode() ? 'touch' : lands.src} rot ${lands.rot} wheel ${steering.degrees().toFixed(0)}`;
    }
    st.fpsMeasured = (st.fpsMeasured || 60) * 0.98 + (1000 / Math.max(1, dtMs)) * 0.02;
  }
  layout();
  if (S.fullView) { const fv = S.fullView; S.fullView = null; ctl.driveView(fv); }
  raf = requestAnimationFrame(frame);
  if (!sensorUsable()) probeMotion();

  const screenObj = { el, ctl, onFb: (fb) => ctl.feedback(fb), update, destroy: () => ctl.destroy() };
  void SURF; void CARS; void playerById;
  return screenObj;
}

export function createDriveController(mg = { id: 'rally' }) { return makeDrive(mg).ctl; }
