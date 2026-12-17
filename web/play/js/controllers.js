// Party Elephant phone page: the four controllers (ControlScheme: stick, stickDash, tilt, panFlick).
// Each returns { el, sample() → {sx,sy,b,tx,ty,f}, feedback(fb), destroy() }. Stick, stick + dash and tilt are the reusable
// controllerOverlay (controlleroverlay.js: portrait and landscape, also over a game view); the pan stays here (portrait only).
import { h, t, clamp, env } from './base.js';
import { motion, takeFlick, injectFlick, sensorsUsable, flickUsable, calibrate } from './sensors.js';
import { controllerOverlay, keys, keyAxis } from './controlleroverlay.js';
import { play, vibrate } from './fx.js';
import { S, slotOf, playerById } from './store.js';
import { slotInfo } from './widgets.js';
import { createDriveController } from './rallyscreen.js';
import { makePop } from './popscreen.js';

// ---------------------------------------------------------------- pan + flick
// Sizzle cube in CSS 3D (PLAN §4): a real cube standing on the pan, seen from the pan's raised angle and turned so the
// up face and two side faces show. Faces = fb.detail [down, up, front, right, back, left], cook 0 raw … 1 seared …
// 2 charred, drawn as three stacked layers whose opacities blend between the looks. The down face shows as a glowing
// rim on the pan while it cooks. Hop on a weak flick, tumble on a flip (state air), fly off when lost.
const CUBE_FACES = ['down', 'up', 'front', 'right', 'back', 'left'];
function makeCube() {
  const faces = CUBE_FACES.map((n) => h('i.cface.cface-' + n, h('b.cl.raw'), h('b.cl.sear'), h('b.cl.char')));
  const motionEl = h('div.cube-motion', ...faces);
  const glow = h('i.cube-glow');
  const cube = h('div.cube3d', glow, motionEl);
  const setFaces = (detail) => {
    CUBE_FACES.forEach((n, i) => {
      const c = clamp(Array.isArray(detail) && typeof detail[i] === 'number' ? detail[i] : 0, 0, 2);
      const f = faces[i];
      f.style.setProperty('--raw', '1'); // opaque base; seared and charred layers cover it
      f.style.setProperty('--sear', Math.min(1, c).toFixed(2));
      f.style.setProperty('--char', clamp(c - 1, 0, 1).toFixed(2));
    });
  };
  const anim = (cls) => { motionEl.classList.remove('hop', 'tumble', 'flyoff'); void motionEl.offsetWidth; if (cls) motionEl.classList.add(cls); };
  setFaces(null);
  return { el: cube, setFaces, anim, setGlow: (k) => cube.style.setProperty('--glow', clamp(k, 0, 1).toFixed(2)) };
}

// The live 3D view (sizzle3d.js) replaces the CSS pan + cube when WebGL and its assets work: the player's own pan,
// cube and avatar as on their TV cell, fed by the server's `sz` stream. Anything failing (no WebGL, a shader, a
// download, a lost context) keeps or brings back the CSS view below. `?no3d` in the page URL forces the CSS view.
const webglAvailable = () => {
  try {
    const g = document.createElement('canvas').getContext('webgl2') || document.createElement('canvas').getContext('webgl');
    const x = g && g.getExtension('WEBGL_lose_context');
    if (x) x.loseContext(); // only a probe: give the context back at once
    return !!g;
  } catch { return false; }
};
// Diagnostics for devices where the 3D view silently falls back (shown under the pad, small): the reason text
function why3D(pad, text) {
  try { pad.append(h('div', { style: { position: 'absolute', left: '6px', right: '6px', bottom: '2px', font: '10px/1.2 sans-serif', color: '#8a7a66', textAlign: 'center', pointerEvents: 'none', zIndex: 5 } }, '2D view: ' + String(text).slice(0, 160))); } catch { /* cosmetic */ }
}
function attach3D(pad, el) {
  const st = { view: null, dead: false, pending: [] };
  if (env.qs.has('no3d')) return st;
  if (!webglAvailable()) { why3D(pad, 'WebGL unavailable'); return st; }
  const me = S.you || {};
  import('./sizzle3d.js')
    .then((m) => m.createSizzle3D({ avatarId: me.avatarId, slot: slotOf(S.playerId) || 1, predict: !env.qs.has('nopredict'), onLost: () => drop('context lost') }))
    .then((v) => {
      if (st.dead) { v.destroy(); return; }
      st.view = v;
      if (env.dev) globalThis.__peSz3d = v; // dev: stats / screenshots
      v.setLink(S.link);
      pad.prepend(v.el);
      pad.classList.add('has3d');
      el.classList.add('view3d');
      for (const m of st.pending.splice(0)) v.feed(m);
    })
    .catch((e) => { console.warn('sizzle3d unavailable, keeping the 2D pan', e); st.dead = true; why3D(pad, (e && e.message) || e); });
  function drop(why) {
    console.warn('sizzle3d dropped:', why); why3D(pad, 'dropped: ' + why);
    if (st.view) st.view.destroy();
    st.view = null; st.dead = true;
    pad.classList.remove('has3d'); el.classList.remove('view3d');
  }
  st.feed = (m) => { if (st.view) st.view.feed(m); else if (!st.dead && st.pending.length < 60) st.pending.push(m); };
  st.sent = (pkt) => { if (st.view) st.view.sent(pkt); };
  st.destroy = () => { st.dead = true; if (st.view) st.view.destroy(); st.view = null; };
  return st;
}

function panController() {
  const cube3 = makeCube();
  const steam = h('div.steam-wrap', h('i.steam.s1'), h('i.steam.s2'), h('i.steam.s3'));
  const pan = h('div.pan', h('i.pan-handle'), h('i.pan-body'), h('i.pan-inner'), cube3.el);
  const word = h('div.flipword', t('ctl.flip'));
  const pips = h('div.pips', Array.from({ length: 6 }, () => h('i')));
  const meter = h('div.power', h('i.zone'), h('i.needle'), h('span.power-l', t('ctl.powerWeak')), h('span.power-r', t('ctl.powerStrong')));
  const mode = h('div.pad-hint');
  const recenter = h('button.minibtn', { type: 'button', onclick: () => { calibrate(); vibrate('tap'); play('tap', 0.6); } }, t('ctl.recenter'));
  const pad = h('div.pad.panpad', h('div.pan-stage', pan, steam), word, mode);
  const el = h('div.ctl.ctl-pan', h('div.ctl-top', pips, recenter), pad, meter);
  let usable = null, state = '', needleTimer = null, link = '';
  const v3d = attach3D(pad, el);
  // ---- the split-screen watch view once this player's run is over (finished or out): the own 3D view gives its GPU context back
  let watch = null, watchDead = false, watchStarted = false, fp = 0, ownS = 0;
  // Numbered flicks (SizzleCube: input `b` = the flick's number 1..255): the number and the strength ride every packet until a view
  // acknowledges one of them (`ak` ≥ its first packet), so the newest-packet-wins input path cannot drop a flick in a burst after a server
  // stall, and it counts once. Without acknowledgements (an old server) it rides 4 packets as before.
  let fl = null, flSerial = 0, acks = false;
  // the own pan's numbers for tests and the field (window.__peSizzle, like window.__peRally): flicks made, tosses the server confirmed
  // (its `flip` / `hop` events), the predictor's corrections
  const probe = { flicks: 0, serverTosses: 0, seenEv: new Set() };
  globalThis.__peSizzle = { stats: () => ({ flicks: probe.flicks, serverTosses: probe.serverTosses, pending: fl ? fl.serial : 0, predictor: v3d.view && v3d.view.predictor ? { ...v3d.view.predictor.errorStats(), anchored: v3d.view.predictor.stats.anchored || 0, stale: v3d.view.predictor.stats.stale || 0 } : null }) };
  function startWatch() {
    watchStarted = true;   // once: the module loads while more views arrive
    el.classList.add('watching');
    document.documentElement.classList.add('szw-on');
    const root = el.closest('.play-root'); if (root) root.dataset.watch = '1';
    if (v3d.destroy) v3d.destroy();
    import('./sizzlewatch.js').then((w) => {
      if (watchDead) return;
      watch = w.createSizzleWatch({
        host: el,
        mine: () => ({ fp, out: ownS === 5 || (S.fb && S.fb.state === 'out') }),
        info: (id) => { const p = playerById(id) || {}; return { name: p.name, avatarId: p.avatarId, slot: slotOf(id), color: slotInfo(slotOf(id)).color }; },
        make3D: env.qs.has('no3d') ? null : (o) => import('./sizzle3d.js').then((m) => m.createSizzle3D(o)),
      });
      if (env.dev) globalThis.__peSzWatch = watch;
    }).catch((e) => { console.warn('sizzle watch unavailable', e); watchDead = true; });
  }

  // Flick power shown against the game's window: below 1.1 g = a small hop, above 2.8 g = the cube flies off.
  const showPower = (g) => {
    const p = clamp(g / 3.6, 0, 1);
    meter.style.setProperty('--p', String(p));
    meter.classList.add('show');
    meter.dataset.q = g < 1.1 ? 'weak' : g > 2.8 ? 'strong' : 'good';
    clearTimeout(needleTimer);
    needleTimer = setTimeout(() => meter.classList.remove('show'), 1400);
  };
  const prevOnFlick = motion.onFlick;
  motion.onFlick = (g) => { showPower(g); pan.classList.remove('flick'); void pan.offsetWidth; pan.classList.add('flick'); if (g < 1.1) cube3.anim('hop'); };

  // Fallback: swipe up on the pan. Speed (px/ms) → impulse; a brisk swipe lands in the sweet spot (1.1–2.8 g).
  let sp = null;
  pad.addEventListener('pointerdown', (e) => { sp = { id: e.pointerId, y: e.clientY, x: e.clientX, t: performance.now(), sent: false }; try { pad.setPointerCapture(e.pointerId); } catch { } });
  pad.addEventListener('pointermove', (e) => {
    if (!sp || sp.id !== e.pointerId || sp.sent || flickUsable()) return;
    const dy = sp.y - e.clientY, dt = performance.now() - sp.t;
    if (dy > 46 && dt > 8) {
      const v = dy / dt; // px per ms
      sp.sent = true;
      injectFlick(clamp(0.9 + v * 0.9, 0.8, 2.6)); // forgiving: a swipe can be too soft but never flings the cube
    } else if (dt > 260) { sp.y = e.clientY; sp.t = performance.now(); } // slow drag: restart the measurement
  });
  const end = (e) => { if (sp && sp.id === e.pointerId) sp = null; };
  pad.addEventListener('pointerup', end); pad.addEventListener('pointercancel', end);
  let spaceWas = false;

  return {
    el,
    sample() {
      const u = flickUsable();
      if (u !== usable) { usable = u; mode.textContent = t(u ? 'ctl.panHint' : 'ctl.panTouchHint'); recenter.hidden = !sensorsUsable(); el.classList.toggle('touchmode', !u); }
      const sp2 = keys.has(' ');
      if (sp2 && !spaceWas) injectFlick(1.9);
      spaceWas = sp2;
      const k = keyAxis();
      const tilt = sensorsUsable() ? motion.tilt : { x: k.x * 0.3, y: k.y * 0.3 };
      if (v3d.view && S.link !== link) { link = S.link; v3d.view.setLink(link); }
      if (v3d.view) v3d.view.setFrozen(!!(S.st && (S.st.paused || S.st.resumeIn != null)));   // the server does not tick: neither does the own-pan predictor
      pan.style.setProperty('--rx', (clamp(-tilt.y, -1, 1) * 30).toFixed(1) + 'deg');
      pan.style.setProperty('--ry', (clamp(tilt.x, -1, 1) * 30).toFixed(1) + 'deg');
      const g = takeFlick(), nowMs = performance.now();
      if (g > 0) { probe.flicks++; flSerial = flSerial % 255 + 1; fl = { g, serial: flSerial, first: 0, sends: 0, at: nowMs }; }
      if (fl && nowMs - fl.at > 3000) fl = null;          // never acknowledged (the round ended, the link died): let it go
      return { sx: 0, sy: 0, b: fl ? fl.serial : 0, tx: tilt.x, ty: tilt.y, f: fl ? fl.g : 0, fh: false };
    },
    feedback(fb) {
      const s = fb.state || '';
      if (s !== state) {
        el.dataset.state = s;
        if (s === 'flipNow') { word.classList.remove('pop'); void word.offsetWidth; word.classList.add('pop'); }
        if (s === 'air') cube3.anim('tumble');
        else if (s === 'lost') cube3.anim('flyoff');
        else if (state === 'lost') cube3.anim(null); // a new cube: drop the fly-off pose (the tumble just finishes)
        state = s;
      }
      // the cube's faces and the glowing rim of the face on the pan (fb.detail / fb.level, PROTOCOL phone feedback)
      if (fb.detail !== undefined) cube3.setFaces(fb.detail ?? (s === 'done' ? [1, 1, 1, 1, 1, 1] : null));
      cube3.setGlow(s === 'cooking' || s === 'flipNow' ? (typeof fb.level === 'number' ? 0.5 + 0.5 * Math.min(1, fb.level) : 0.8) : 0);
      if (fb.progress != null) {
        const n = Math.round(fb.progress * 6 + 0.001);
        [...pips.children].forEach((p, i) => p.classList.toggle('on', i < Math.floor(fb.progress * 6 + 0.001)));
        void n;
      }
    },
    /** Sizzle's live view of this player's pan (`sz`, PROTOCOL "Phone views"); once the player is done or out it carries the pans
     *  still cooking (`w`): the pad turns into the split-screen watch view (sizzlewatch.js). */
    view(m) {
      if (m && typeof m.fp === 'number') fp = m.fp;
      if (m && typeof m.s === 'number') ownS = m.s;
      for (const e of (m && m.ev) || []) if ((e.k === 'flip' || e.k === 'hop') && !probe.seenEv.has(e.t)) { probe.seenEv.add(e.t); probe.serverTosses++; }
      if (m && typeof m.ak === 'number') { acks = true; if (fl && fl.first && m.ak >= fl.first) fl = null; }
      if (m && Array.isArray(m.w) && m.w.length && !watchStarted) startWatch();
      if (watch) { watch.feed(m); return; }
      v3d.feed && v3d.feed(m);
    },
    /** The packet the phone just sent (app.js input loop, as for the other games' own-avatar prediction): the own-pan predictor runs on it. */
    onSent(seq, pkt) {
      if (fl && pkt.b === fl.serial) { if (!fl.first) fl.first = seq; if (++fl.sends >= 4 && !acks) fl = null; }
      if (!watch && v3d.sent) v3d.sent(pkt);
    },
    /** The watch view when it runs (tests, screenshots). */
    get watch() { return watch; },
    get watching() { return !!watch; },
    /** The 3D view when it runs (tests, screenshots). */
    get view3d() { return v3d.view; },
    destroy() { motion.onFlick = prevOnFlick; clearTimeout(needleTimer); v3d.destroy && v3d.destroy(); if (watch) watch.destroy(); watchDead = true; document.documentElement.classList.remove('szw-on'); },
  };
}

// the laptop-mode play screen: portrait first, on its own page background (screens-game.js turns it to landscape when the phone is)
const PLAY = { landscape: false, transparent: false };
export function createController(scheme, mgId = '') {
  switch (String(scheme || '').toLowerCase()) {
    case 'stickdash': return controllerOverlay(mgId === 'trapdoor' ? 'shove' : 'stickdash', PLAY); // Trapdoor's A is a plain shove, Bumper's a charge-up dash
    case 'tilt': return controllerOverlay('glide', PLAY); // only Glide Academy uses tilt: it offers Tilt | Stick
    case 'panflick': return panController();
    case 'drive': return mgId === 'pop' ? makePop({ id: 'pop' }).ctl : createDriveController({ id: mgId || 'rally' }); // Jingle Rally: the whole landscape screen (rallyscreen.js)
    default: return controllerOverlay('stick', PLAY);
  }
}
export const needsMotion = (scheme) => ['tilt', 'panflick', 'drive'].includes(String(scheme || '').toLowerCase());
