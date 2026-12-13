// Party Elephant phone page: the four controllers (ControlScheme: stick, stickDash, tilt, panFlick).
// Each returns { el, sample() → {sx,sy,b,tx,ty,f}, feedback(fb), destroy() }.
import { h, t, clamp, env, prefs, savePrefs, getLang } from './base.js';
import { icon, ICONS } from './widgets.js';
import { motion, takeFlick, injectFlick, sensorsUsable, flickUsable, calibrate } from './sensors.js';
import { play, vibrate } from './fx.js';
import { S, slotOf } from './store.js';
import { createDriveController } from './rallyscreen.js';
import { makePop } from './popscreen.js';

const STICK_R = 62; // px of knob travel = full deflection

// Desktop testing: arrows / WASD = stick or tilt, Space = dash / flick.
const keys = new Set();
addEventListener('keydown', (e) => { if (!e.target.closest || !e.target.closest('input,textarea')) keys.add(e.key.toLowerCase()); });
addEventListener('keyup', (e) => keys.delete(e.key.toLowerCase()));
addEventListener('blur', () => keys.clear());
const keyAxis = () => {
  const k = (a, b) => (keys.has(a) || keys.has(b) ? 1 : 0);
  return { x: k('arrowright', 'd') - k('arrowleft', 'a'), y: k('arrowup', 'w') - k('arrowdown', 's') };
};

/** Floating virtual joystick inside `pad`: the touch-down point becomes the centre. */
function makeStick(pad) {
  const base = h('div.stick-base', { html: '<svg viewBox="0 0 172 172"><g fill="none" stroke="#3A2348" stroke-opacity=".28" stroke-width="7" stroke-linecap="round" stroke-linejoin="round"><path d="M74 24l12-11 12 11M74 148l12 11 12-11M24 74L13 86l11 12M148 74l11 12-11 12"/></g></svg>' });
  const knob = h('div.stick-knob', h('i.shine'));
  pad.append(base, knob);
  const out = { x: 0, y: 0, active: false };
  let pid = null, ox = 0, oy = 0;
  const place = (el, x, y) => { el.style.transform = `translate3d(${x}px,${y}px,0)`; };
  const home = () => {
    const r = pad.getBoundingClientRect();
    ox = r.width / 2; oy = r.height / 2;
    place(base, ox, oy); place(knob, ox, oy);
  };
  const move = (e) => {
    const r = pad.getBoundingClientRect();
    let dx = e.clientX - r.left - ox, dy = e.clientY - r.top - oy;
    const d = Math.hypot(dx, dy);
    if (d > STICK_R) { // drag the base along so the thumb never runs out of travel
      const over = d - STICK_R;
      ox += dx / d * over; oy += dy / d * over;
      dx = dx / d * STICK_R; dy = dy / d * STICK_R;
      place(base, ox, oy);
    }
    place(knob, ox + dx, oy + dy);
    out.x = dx / STICK_R; out.y = -dy / STICK_R;
  };
  const down = (e) => {
    if (pid !== null) return;
    pid = e.pointerId;
    try { pad.setPointerCapture(pid); } catch { }
    const r = pad.getBoundingClientRect();
    ox = clamp(e.clientX - r.left, STICK_R, r.width - STICK_R); oy = clamp(e.clientY - r.top, STICK_R, r.height - STICK_R);
    place(base, ox, oy);
    out.active = true; pad.classList.add('active');
    move(e);
    e.preventDefault();
  };
  const up = (e) => {
    if (e.pointerId !== pid) return;
    pid = null; out.x = 0; out.y = 0; out.active = false; pad.classList.remove('active');
    home();
  };
  pad.addEventListener('pointerdown', down);
  pad.addEventListener('pointermove', (e) => { if (e.pointerId === pid) move(e); });
  pad.addEventListener('pointerup', up);
  pad.addEventListener('pointercancel', up);
  const ro = new ResizeObserver(() => { if (pid === null) home(); });
  ro.observe(pad);
  requestAnimationFrame(home);
  return {
    read() {
      const k = keyAxis();
      if (!out.active && (k.x || k.y)) { const n = Math.hypot(k.x, k.y) || 1; return { x: k.x / n, y: k.y / n }; }
      return out;
    },
    destroy() { ro.disconnect(); },
  };
}

function hearts(n, max = 3) {
  return Array.from({ length: max }, (_, i) => h('span.ic.heart' + (i < n ? '' : '.lost'), { html: i < n ? ICONS.heart : ICONS.heartEmpty }));
}

// ---------------------------------------------------------------- stick / stick + dash
// Bumper Bash charge-up dash (PLAN §4): hold to charge (ring fills locally from the press time, no network delay;
// full after DASH_FULL_MS), release to launch; `b` stays 1 in every input packet while the button is held, also when
// the finger slides off it (pointer capture). After release the ring shows the cooldown from `fb.progress`.
// `fb` state `charging` carries the server's charge in `progress`; the local clock is re-synced to it when they drift.
const DASH_FULL_MS = 1000;
function stickController(withDash, shove = false) {
  // shove (Trapdoor Twirl): the same button as a plain tap with a cooldown ring — no charge, no FULL
  const pad = h('div.pad.stickpad', h('span.pad-hint', t('ctl.stickHint')));
  const stick = makeStick(pad);
  let dashHeld = false, dashEl = null, ringEl = null, chargeEl = null, fullEl = null, lastReady = true, ready = true;
  let pressAt = 0, chargeAt = 0, dashPid = null, wasFull = false, raf = 0;
  const airTag = h('div.airborne-tag', icon('bumper'), h('b', t('ctl.airborne')));
  const el = h('div.ctl.' + (withDash ? 'ctl-dash' : 'ctl-stick'), pad, withDash && airTag);
  // PROTOCOL bumper: charge = (held s / 1.0)², full at 1 s; charging starts only once the dash is ready
  const charge = () => (!shove && dashHeld && chargeAt ? clamp(((performance.now() - chargeAt) / DASH_FULL_MS) ** 2, 0, 1) : 0);
  function paintCharge() {
    raf = 0;
    if (!dashEl) return;
    const c = charge();
    chargeEl.style.setProperty('--c', c.toFixed(3));
    dashEl.classList.toggle('charging', dashHeld && !shove);
    const full = dashHeld && c >= 1;
    if (full && !wasFull) { dashEl.classList.remove('full'); void dashEl.offsetWidth; dashEl.classList.add('full'); play('tap', 0.5); } // the server's `tick` haptic buzzes
    if (!dashHeld) dashEl.classList.remove('full');
    wasFull = full;
    if (dashHeld) raf = requestAnimationFrame(paintCharge);
  }
  if (withDash) {
    ringEl = h('i.cool');
    chargeEl = h('i.charge');
    fullEl = h('b.dash-full', t('ctl.dashFull'));
    const sw = env.isIOS ? h('input.hx', { type: 'checkbox', switch: true, 'aria-label': t('ctl.dash') }) : null;
    dashEl = h((env.isIOS ? 'label.dash' : 'div.dash') + (shove ? '.shove' : ''), { role: 'button' }, sw, ringEl, !shove && chargeEl, h('span.dash-face', icon(shove ? 'hand' : 'bolt'), h('b', t(shove ? 'ctl.shove' : 'ctl.dash'))), !shove && fullEl);
    const down = (e) => {
      if (dashPid !== null) return;
      dashPid = e.pointerId;
      try { dashEl.setPointerCapture(dashPid); } catch { } // keep holding when the thumb slides off the button
      dashHeld = true; pressAt = performance.now(); chargeAt = ready ? pressAt : 0; wasFull = false;
      dashEl.classList.add('down');
      vibrate('tap', 0.5);
      if (!raf) raf = requestAnimationFrame(paintCharge);
      if (!env.isIOS) e.preventDefault(); // iOS: the label's switch gives its native tick
    };
    const up = (e) => {
      if (e.pointerId !== dashPid) return;
      dashPid = null; dashHeld = false; chargeAt = 0;
      dashEl.classList.remove('down');
      paintCharge();
    };
    dashEl.addEventListener('pointerdown', down);
    dashEl.addEventListener('pointerup', up);
    dashEl.addEventListener('pointercancel', up);
    dashEl.addEventListener('lostpointercapture', up);
    el.append(h('div.dash-col', dashEl));
  }
  return {
    el,
    sample() {
      const s = stick.read();
      // keyboard (desktop tests): Space holds the dash like the button
      const key = keys.has(' ');
      if (withDash && key !== (dashEl.dataset.key === '1')) {
        dashEl.dataset.key = key ? '1' : '';
        if (dashPid === null) { dashHeld = key; if (key) { pressAt = performance.now(); chargeAt = ready ? pressAt : 0; wasFull = false; if (!raf) raf = requestAnimationFrame(paintCharge); } else paintCharge(); }
      }
      return { sx: s.x, sy: s.y, b: dashHeld ? 1 : 0, tx: 0, ty: 0, f: 0 };
    },
    feedback(fb) {
      // got shoved (Trapdoor Twirl): the victim's `bump` haptic shakes the controller (app.js onHaptic); a `shoved` state too
      if (fb.state === 'shoved' && !el.classList.contains('shoved')) { el.classList.add('shoved'); setTimeout(() => el.classList.remove('shoved'), 450); }
      if (!withDash) return;
      // Bumper `airborne`: popped into the air by a hit — no steering or dash until it lands (PROTOCOL bumper)
      const air = fb.state === 'airborne';
      if (air !== el.classList.contains('airborne')) {
        el.classList.toggle('airborne', air);
        if (air) { vibrate('bump', 0.8); play('hit', 0.5); airTag.classList.remove('pop'); void airTag.offsetWidth; airTag.classList.add('pop'); }
      }
      const p = fb.progress == null ? 1 : clamp(fb.progress, 0, 1);
      if (fb.state === 'charging') {
        // reconcile the local charge with the server's (only when they drift apart, so the ring does not jitter)
        if (dashHeld) {
          const at = performance.now() - Math.sqrt(p) * DASH_FULL_MS;
          if (!chargeAt || Math.abs(at - chargeAt) > 150) chargeAt = at;
        }
        return;
      }
      ringEl.style.setProperty('--p', String(p));
      ready = fb.state === 'dashReady' || p >= 1;
      if (ready && dashHeld && !chargeAt) chargeAt = performance.now(); // held through the cooldown: charging starts now
      dashEl.classList.toggle('ready', ready);
      if (ready && !lastReady) vibrate('tick', 0.4);
      lastReady = ready;
    },
    /** Local charge 0..1 (tests). */
    get charge() { return charge(); },
    destroy() { stick.destroy(); if (raf) cancelAnimationFrame(raf); },
  };
}

// ---------------------------------------------------------------- tilt / Glide (Tilt | Stick, PLAN §4)
const GLIDE_MODES = ['tilt', 'stick'];
const STICK_FULL = 0.7;       // full stick = a little past full steering (the game reads 0.6 as full), like a full tilt
const STICK_SMOOTH_S = 0.07;  // light smoothing so the stick is no twitchier than tilting
function tiltController(glide = false) {
  const glider = h('div.att-glider', { html: '<svg viewBox="0 0 64 64"><path d="M32 6l26 46-26-10L6 52z" fill="var(--slot)" stroke="#3A2348" stroke-width="4" stroke-linejoin="round"/><path d="M32 6v36" stroke="#3A2348" stroke-width="3"/><path d="M32 10l-16 34 16-5z" fill="#fff" opacity=".35"/></svg>' });
  const dial = h('div.att-dial', h('i.att-ring.r1'), h('i.att-ring.r2'), h('i.att-cross'), glider);
  const mode = h('div.pad-hint');
  const recenter = h('button.minibtn', { type: 'button', onclick: () => { calibrate(); vibrate('tap'); play('tap', 0.6); } }, t('ctl.recenter'));
  const lives = h('div.lives');
  // Glide Academy: Tilt | Stick, remembered on this phone; changeable during practice
  const seg = h('div.ctl-seg', GLIDE_MODES.map((m) => h('button.seg-b', { type: 'button', 'data-m': m, onclick: () => { if (prefs.glideCtl !== m) { savePrefs({ glideCtl: m }); play('tap', 0.6); vibrate('tap'); } } },
    icon(m === 'tilt' ? 'phone' : m), h('span', t('glide.ctl' + m[0].toUpperCase() + m.slice(1))))));
  const tiltpad = h('div.pad.tiltpad', dial, mode);
  // Stick: the same floating joystick as Trapdoor / Bumper (also the automatic choice without motion sensors)
  const stickHint = h('span.pad-hint');
  const stickpad = h('div.pad.stickpad.glidestick', stickHint);
  const stick = makeStick(stickpad);
  const el = h('div.ctl.ctl-tilt', h('div.ctl-top', lives, seg, recenter), tiltpad, stickpad);
  const sm = { x: 0, y: 0 };
  let lastT = 0, usable = null, lastLives = -1;
  const pref = () => (GLIDE_MODES.includes(prefs.glideCtl) ? prefs.glideCtl : 'tilt');
  /** The control in use: the chosen one, or the stick when tilting does not work here. */
  const eff = () => {
    const p = glide ? pref() : 'tilt';
    if (p === 'tilt') return sensorsUsable() ? 'tilt' : 'stick';
    return 'stick';
  };
  const current = (m) => {
    if (m === 'tilt') return motion.tilt;
    const s = stick.read();
    const now = performance.now();
    const dt = lastT ? Math.min(0.1, (now - lastT) / 1000) : 0.016;
    lastT = now;
    const k = 1 - Math.exp(-dt / STICK_SMOOTH_S);
    sm.x += (s.x * STICK_FULL - sm.x) * k; sm.y += (s.y * STICK_FULL - sm.y) * k;
    if (Math.abs(sm.x) < 0.005) sm.x = 0;
    if (Math.abs(sm.y) < 0.005) sm.y = 0;
    return sm;
  };
  seg.hidden = !glide;
  return {
    el,
    sample() {
      const m = eff();
      const c = current(m);
      const key = m + ':' + pref() + ':' + getLang();
      if (key !== usable) {
        usable = key;
        mode.textContent = t('ctl.tiltHint');
        // chose Tilt but the phone cannot do it: say why the stick is shown
        stickHint.textContent = t(glide && pref() !== 'stick' ? 'glide.stickAuto' : 'ctl.stickHint');
        recenter.hidden = m !== 'tilt'; // the stick needs no re-centring
        tiltpad.hidden = m === 'stick'; stickpad.hidden = m !== 'stick';
        el.classList.toggle('stickmode', m === 'stick');
        seg.querySelectorAll('.seg-b').forEach((b) => b.classList.toggle('on', b.dataset.m === pref()));
        if (m !== 'stick') { sm.x = sm.y = 0; }
      }
      if (m !== 'stick') {
        const R = dial.clientWidth / 2 - 30;
        const x = clamp(c.x / 0.7, -1, 1), y = clamp(c.y / 0.7, -1, 1);
        glider.style.transform = `translate3d(${(x * R).toFixed(1)}px,${(-y * R).toFixed(1)}px,0) rotate(${(x * 28).toFixed(1)}deg)`;
      }
      return { sx: 0, sy: 0, b: 0, tx: c.x, ty: c.y, f: 0 };
    },
    feedback(fb) {
      if (fb.lives != null && fb.lives !== lastLives) { lastLives = fb.lives; lives.replaceChildren(...hearts(fb.lives)); }
      el.classList.toggle('hit', fb.state === 'hit');
    },
    destroy() { stick.destroy(); },
  };
}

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
    .then((m) => m.createSizzle3D({ avatarId: me.avatarId, slot: slotOf(S.playerId) || 1, onLost: () => drop('context lost') }))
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
      pan.style.setProperty('--rx', (clamp(-tilt.y, -1, 1) * 30).toFixed(1) + 'deg');
      pan.style.setProperty('--ry', (clamp(tilt.x, -1, 1) * 30).toFixed(1) + 'deg');
      return { sx: 0, sy: 0, b: 0, tx: tilt.x, ty: tilt.y, f: takeFlick() };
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
    /** Sizzle's live view of this player's pan (`sz`, PROTOCOL "Phone views"). */
    view(m) { v3d.feed && v3d.feed(m); },
    /** The 3D view when it runs (tests, screenshots). */
    get view3d() { return v3d.view; },
    destroy() { motion.onFlick = prevOnFlick; clearTimeout(needleTimer); v3d.destroy && v3d.destroy(); },
  };
}

export function createController(scheme, mgId = '') {
  switch (String(scheme || '').toLowerCase()) {
    case 'stickdash': return stickController(true, mgId === 'trapdoor'); // Trapdoor's A is a plain shove, Bumper's a charge-up dash
    case 'tilt': return tiltController(true); // only Glide Academy uses tilt: it offers Tilt | Stick
    case 'panflick': return panController();
    case 'drive': return mgId === 'pop' ? makePop({ id: 'pop' }).ctl : createDriveController({ id: mgId || 'rally' }); // Jingle Rally: the whole landscape screen (rallyscreen.js)
    default: return stickController(false);
  }
}
export const needsMotion = (scheme) => ['tilt', 'panflick', 'drive'].includes(String(scheme || '').toLowerCase());
