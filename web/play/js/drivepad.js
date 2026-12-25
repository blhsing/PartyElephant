// Party Elephant phone page: the controls the two drive screens share (Jingle Rally rallyscreen.js, Jingle Pop popscreen.js).
//   - Landscape on every phone, held either way: the UI root is turned 0 / 90 / -90 / 180 degrees so its top edge is the phone's upper
//     long edge (gravity), whatever the browser's own orientation is (no orientation lock needed).
//   - The wheel: the angle of gravity in the UI plane, level = straight ahead (Steering, rallydrive.js). The world view turns back by
//     the same angle (`rollRad()`), so its horizon stays level with the real one; the HUD and the touch areas stay put.
//   - Hold areas (gas = right half, brake = left half, the two item slots and the talent in the top-left corner, for the left thumb while the right one holds the gas): multi-touch, each
//     finger is counted on the area it went down on (touch events, so a finger on an item slot is never gas or brake); mouse and pen
//     through pointer events (desktop tests).
import { env, h } from './base.js';
import { motion } from './sensors.js';
import { icon } from './widgets.js';
import { sizeHolder } from './gpucaps.js';
import { Steering, UiPose, GravitySource, rotVec, uiTransform, uiXOf } from './rallydrive.js';

/** The browser's screen orientation angle in degrees (0, 90, 180, 270: the phone turned counter-clockwise from portrait). */
export function screenAngle() {
  const a = (screen.orientation && typeof screen.orientation.angle === 'number') ? screen.orientation.angle : (typeof window.orientation === 'number' ? window.orientation : 0);
  return ((a % 360) + 360) % 360;
}

const touchEvents = typeof window !== 'undefined' && 'ontouchstart' in window;

/**
 * Tracks the fingers (and the mouse) held on one element. `down(id, x, y, count)`, `move(id, x, y)`, `up(id, count)` are optional.
 * Touches come through touch events (bound to the element they started on, as many as there are fingers); pointer events only for
 * mouse and pen (and for touch on browsers without touch events).
 */
export function holdArea(el, { down, move, up, adopt = true } = {}) {
  const ids = new Set();
  const start = (id, x, y) => { if (ids.has(id)) return; ids.add(id); el.classList.add('on'); if (down) down(id, x, y, ids.size); };
  const end = (id) => { if (!ids.delete(id)) return; if (!ids.size) el.classList.remove('on'); if (up) up(id, ids.size); };
  // a touch whose end never came here (the browser took the gesture, its target left the page, the screen went off under the thumb) is no
  // longer on the screen: let it go, or the area stays held (a pedal pressed with no thumb on it) and a tap there never makes a new press edge
  const prune = (e) => { if (e.touches) for (const id of [...ids]) if (id[0] === 't' && ![...e.touches].some((t) => 't' + t.identifier === id)) end(id); };
  el.addEventListener('touchstart', (e) => {
    e.preventDefault(); e.stopPropagation();
    prune(e);
    for (const t of e.changedTouches) start('t' + t.identifier, t.clientX, t.clientY);
  }, { passive: false });
  el.addEventListener('touchmove', (e) => {
    e.preventDefault();
    prune(e);
    for (const t of e.changedTouches) {
      const id = 't' + t.identifier;
      // a finger that went down here and is still on the screen after release() (the page came back with the thumb on the pedal): held again
      if (!ids.has(id)) { if (adopt && t.target instanceof Node && el.contains(t.target)) start(id, t.clientX, t.clientY); continue; }
      if (move) move(id, t.clientX, t.clientY);
    }
  }, { passive: false });
  const tend = (e) => { for (const t of e.changedTouches) end('t' + t.identifier); prune(e); };
  el.addEventListener('touchend', tend); el.addEventListener('touchcancel', tend);
  const mine = (e) => e.pointerType !== 'touch' || !touchEvents;
  el.addEventListener('pointerdown', (e) => {
    if (!mine(e)) return;
    try { el.setPointerCapture(e.pointerId); } catch { }
    start('p' + e.pointerId, e.clientX, e.clientY); e.preventDefault(); e.stopPropagation();
  });
  el.addEventListener('pointermove', (e) => { if (mine(e) && move && ids.has('p' + e.pointerId)) move('p' + e.pointerId, e.clientX, e.clientY); });
  const pend = (e) => { if (mine(e)) end('p' + e.pointerId); };
  el.addEventListener('pointerup', pend); el.addEventListener('pointercancel', pend); el.addEventListener('lostpointercapture', pend);
  return {
    get held() { return ids.size > 0; },
    get count() { return ids.size; },
    release() { for (const id of [...ids]) end(id); },
  };
}

/**
 * A tap target that holds its button bit while a finger is on it, and after a tap for at least 110 ms AND until 3 input samples
 * carried it: the screen's `sample()` calls `sent()` after reading `on`. The server reads the press edge between two of its ticks;
 * on 110 ms of wall clock alone a quick tap followed by one long frame (a phone busy drawing the 3D view) ran out before any input
 * sample read it, and the item was never used. `onTap()` runs on every new touch.
 */
export function tapArea(el, onTap) {
  const hold = { until: 0, owed: 0 };
  const area = holdArea(el, { adopt: false, down: () => { hold.until = performance.now() + 110; hold.owed = 3; if (onTap) onTap(); } });
  return {
    get on() { return area.held || performance.now() < hold.until || hold.owed > 0; },
    /** One input sample went out with `on` read: counts down the samples a tap is owed. */
    sent() { if (hold.owed > 0) hold.owed--; },
    /** Lets go of every finger and of a tap not yet sent (the page was away: a stale press must not fire on the way back). */
    release() { area.release(); hold.until = 0; hold.owed = 0; },
    area,
  };
}

/**
 * The top-left cluster (app.css .dr-items): the two item slots and the talent (smaller, right of the slots; hidden until a view carries a talent).
 * Returns { el, slots: [{el, glyph, charge, name}], talent: {el, glyph, name, tap} }; `talent.tap.on` is the talent bit (D) and is
 * only true while the talent is ready (paintTalent).
 */
export function makeItemCluster({ labels, onTap } = {}) {
  const slot = (n) => {
    const glyph = h('span.po-glyph'), charge = h('b.po-charge'), name = h('span.po-itemname');
    const el = h('div.dr-slot.empty', { role: 'button', 'aria-label': (labels && labels.item ? labels.item : 'item') + ' ' + n, 'data-slot': String(n) }, h('span.dr-empty', icon('gift')), glyph, charge, name);
    return { el, glyph, charge, name };
  };
  const slots = [slot(1), slot(2)];
  const tglyph = h('span.po-glyph'), tname = h('span.po-itemname');
  const tel = h('div.dr-talent', { role: 'button', 'aria-label': labels && labels.talent ? labels.talent : 'talent' }, h('i.dr-tal-in', tglyph), tname);
  tel.hidden = true;
  const tal = { el: tel, glyph: tglyph, name: tname, ready: false };
  // a tap while it recharges (or the kart cannot use it this moment) sends nothing: the button gives a short shake so the tap is not lost silently
  const tt = tapArea(tel, () => {
    if (tal.ready) { if (onTap) onTap(); return; }
    tel.classList.remove('nope'); void tel.offsetWidth; tel.classList.add('nope');
  });
  tel.addEventListener('animationend', () => tel.classList.remove('nope'));
  tal.tap = { get on() { return tal.ready && !tel.hidden && tt.on; }, sent: () => tt.sent(), release: () => tt.release() };
  const el = h('div.dr-items', tel, slots[0].el, slots[1].el);
  return { el, slots, talent: tal };
}

/**
 * Sets the name under an item slot or the talent (app.css .po-itemname: centred, capped at the slot pitch, wrapping onto two lines).
 * A name that would still need a third line goes a size smaller (.tight). Measures only when the text changes.
 */
export function setItemName(el, text) {
  text = text || '';
  if (el.textContent === text && el.dataset.fit === '1') return;
  el.textContent = text;
  el.classList.remove('tight');
  el.dataset.fit = '0';
  if (!text) return;
  const lh = parseFloat(getComputedStyle(el).lineHeight) || 12;
  if (!el.offsetHeight) return;                               // not laid out (hidden): measured on the next change
  el.dataset.fit = '1';
  if (el.offsetHeight > lh * 2.5) el.classList.add('tight');
}

/**
 * Paints the talent button from `dial` (rallydrive.js talentDial: null = no talent, the button is hidden and leaves no gap).
 * While it recharges it stays in place, dimmed, taps ignored, its border filling clockwise from 12 o'clock like a dial
 * (`--p` = recharge done 0..1); a full ring is ready: the normal look. `paint(id)` fills the glyph and the name when the talent changes.
 */
export function paintTalent(tal, dial, paint, extraKey = '') {
  const show = !!dial;
  if (tal.el.hidden === show) tal.el.hidden = !show;
  tal.ready = show && dial.ready;
  if (!show) return;
  const k = dial.id + '|' + extraKey;
  if (tal.el.dataset.k !== k) { tal.el.dataset.k = k; if (paint) paint(dial.id); }
  tal.el.style.setProperty('--p', dial.frac.toFixed(3));
  tal.el.classList.toggle('cooling', !dial.ready);
}

/**
 * Landscape layout and the wheel for a drive screen. `root` is the screen's root element (turned), `over` its overlay canvas.
 * Call `tick(now)` once per frame: it reads the sensors, turns the UI when the phone is turned round and feeds the wheel.
 */
export function makeLandscape(root, over) {
  const pose = new UiPose(), grav = new GravitySource(env.isIOS), steering = new Steering();
  let rot = 0, key = '', sm = null, lastUp = null, lastUpAt = 0, overNow = false;
  const overHold = sizeHolder(() => { overNow = true; key = ''; });      // then the next frame's layout sizes the overlay
  /** Up vector in viewport axes from the sensors (lightly smoothed), or null. */
  function sense(now) {
    const ori = motion.rawAt && now - motion.rawAt < 400 ? [motion.raw.beta, motion.raw.gamma] : null;
    const acc = motion.acc && now - motion.accAt < 400 ? motion.acc : null;
    const d = grav.read(ori, acc);
    if (!d) return null;
    if (!sm) sm = [d[0], d[1]]; else { sm[0] += (d[0] - sm[0]) * 0.6; sm[1] += (d[1] - sm[1]) * 0.6; }
    return rotVec(sm[0], sm[1], screenAngle());
  }
  function layout(now, up) {
    const w = window.innerWidth, hh = window.innerHeight;
    rot = pose.pick(hh > w, up, now);
    const k = rot + '|' + w + '|' + hh;
    if (k !== key) {
      key = k;
      const t = uiTransform(rot, w, hh);
      root.style.width = t.width + 'px'; root.style.height = t.height + 'px'; root.style.transform = t.transform;
      const html = document.documentElement;
      html.classList.toggle('rot90', rot === 90); html.classList.toggle('rot270', rot === -90); html.classList.toggle('rot180', rot === 180);
      root.classList.toggle('rot', rot !== 0);
      // the safe-area insets (a notch, the Android 3-button navigation bar) in the UI's own axes, for the HUD (--ul / --ur / --ut / --ub, as
      // controlleroverlay.js): turned clockwise, the UI's left side is the screen's top
      const ins = rot === 90 ? ['--sat', '--sab', '--sar', '--sal'] : rot === -90 ? ['--sab', '--sat', '--sal', '--sar'] : rot === 180 ? ['--sar', '--sal', '--sab', '--sat'] : ['--sal', '--sar', '--sat', '--sab'];
      ['--ul', '--ur', '--ut', '--ub'].forEach((v, i) => root.style.setProperty(v, `var(${ins[i]})`));
      root.classList.toggle('narrow', t.width < 760);          // small phones (667x375): smaller banner and practice buttons
      const dpr = Math.min(devicePixelRatio || 1, env.isIOS ? 1.25 : 2);
      const cw = Math.round(over.clientWidth * dpr), ch = Math.round(over.clientHeight * dpr);
      if (!cw) key = '';                                        // not in the page yet: again next frame
      // small height-only changes (Safari toolbar): keep the overlay buffer, exact size after settle (rally3d.js resize)
      else if (over.width === cw && over.height === ch) { overHold.clear(); overNow = false; }
      else if (overNow || !overHold.hold(over.width, over.height, cw, ch)) { overNow = false; over.width = cw; over.height = ch; }
    }
  }
  const api = {
    steering,
    get rot() { return rot; },
    get src() { return grav.src; },
    /** Per frame: sensors -> UI rotation -> wheel. */
    tick(now = performance.now()) {
      const up = sense(now);
      if (up) { lastUp = up; lastUpAt = now; }
      layout(now, up);
      if (up) { const u = rotVec(up[0], up[1], rot); steering.feed(u[0], u[1]); }
    },
    /** Re-applies the layout now (resize, orientation change, every screen update). With the newest sensor reading: without one, the
     *  UiPose took "no reading" and restarted its 250 ms wait before turning the UI round, and the screens call this on every state change
     *  (several a second in a game), so a phone held the other way (270 degrees in a locked portrait browser) never got its UI turned. */
    relayout() { const now = performance.now(); layout(now, lastUp && now - lastUpAt < 400 ? lastUp : null); },
    /** The wheel angle in radians (clockwise positive): the world view turns back by this much. */
    rollRad() { return (steering.degrees() || 0) * Math.PI / 180; },
    uiX(clientX, clientY) { return uiXOf(rot, clientX, clientY); },
    /** CSS px per overlay canvas pixel. */
    overScale() { return over.width / (over.clientWidth || 1) || 1; },
    destroy() { overHold.clear(); document.documentElement.classList.remove('rot90', 'rot270', 'rot180'); },
  };
  return api;
}

/** A frame this much later than the one before (ms) means the page was frozen (screen off, another app) even without a visibility event. */
export const RESUME_GAP_MS = 1000;

/**
 * Calls `onResume(now, wasAway)` when the drive screen comes back after being away: the page hidden then shown again (screen off and on,
 * another app) or shown from the back/forward cache (`wasAway` true: fingers that were on the screen may never send their touchend), or a
 * frame gap over RESUME_GAP_MS (a frozen page that got no visibility event, or a long stall such as building a track: `wasAway` false, the
 * touches' events only queued). `onAway()` runs when it goes (let go of everything held). Call `frame(now)` once per animation frame.
 * Returns { frame, destroy }.
 */
export function resumeWatch(onResume, onAway) {
  let away = false, last = 0;
  const back = () => { const now = performance.now(); last = now; away = false; onResume(now, true); };
  const onVis = () => {
    if (document.visibilityState === 'hidden') { away = true; if (onAway) onAway(); }
    else if (away) back();
  };
  const onShow = (e) => { if (e && e.persisted) back(); };
  const onHide = () => { away = true; if (onAway) onAway(); };
  document.addEventListener('visibilitychange', onVis);
  addEventListener('pageshow', onShow); addEventListener('pagehide', onHide);
  return {
    /** Per animation frame (while visible). */
    frame(now) {
      if (away && !document.hidden) { back(); return; }
      if (last && now - last > RESUME_GAP_MS) { last = now; onResume(now, false); return; }
      last = now;
    },
    destroy() { document.removeEventListener('visibilitychange', onVis); removeEventListener('pageshow', onShow); removeEventListener('pagehide', onHide); },
  };
}
