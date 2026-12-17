// Party Elephant phone page: Glide Academy's landscape play screen for Party Elephant Online (no TV: the phone shows the TV's Glide screen
// itself). The 3D view (glide3d.js) fills the screen; the controls are the landscape controller overlay (controlleroverlay.js, kind
// 'glide': Tilt or Stick, semi-transparent at the bottom corners); practice puts Rules and Ready between the thumbs. Laid out by orientUi
// (landscape, also a sideways phone with orientation lock; no turn from gravity while tilt steers).
//   makeGlide3D(mg, { openRules, openSettings }) -> { el, ctl, onFb, update, destroy } (the play screen object, screens-game.js playScreen)
// Used only in online mode (glide3dWanted): the party laptop keeps the classic tilt controller (its server sends no Glide view).
import { h, t, has, env, prefs } from './base.js';
import { btn, icon } from './widgets.js';
import { S, send, players } from './store.js';
import { play, vibrate, flash, confetti } from './fx.js';
import { motion, probeMotion } from './sensors.js';
import { controllerOverlay, orientUi } from './controlleroverlay.js';
import { turnPrompt, NEUTRAL } from './turnprompt.js';
import { glideOwnPredictor } from './glidepredict.js';

/**
 * Whether this phone plays Glide in the landscape 3D view: Party Elephant Online (S.online, set by the online flow; `?glide3d=1` forces it
 * for tests) and WebGL. Anything else keeps the portrait tilt controller.
 */
export function glide3dWanted() {
  const q = env.qs && env.qs.get('glide3d');
  if (q === '0') return false;
  if (!(S.online || globalThis.__peOnline || q === '1')) return false;
  try { const c = document.createElement('canvas'); return !!(c.getContext('webgl2') || c.getContext('webgl')); } catch { return false; }
}

const T = (k, f) => (has(k) ? t(k) : f);

export function makeGlide3D(mg, helpers = {}) {
  const overlay = controllerOverlay('glide', { transparent: true, landscape: true });
  const stage = h('div.gl3-stage');
  const msg = h('div.gl3-msg', T('glide3d.loading', 'Loading the tunnel…'));
  const gearBtn = h('button.gl3-gear', { type: 'button', 'aria-label': t('settings.title'), onclick: () => { if (helpers.openSettings) helpers.openSettings(); } }, icon('gear'));
  const readyBtn = btn({ label: '', kind: 'cream', cls: 'ready', small: true, block: false, quiet: true, onclick: () => { const r = !(S.you && S.you.ready); send({ t: 'ready', ready: r }); play(r ? 'ready' : 'tap', 0.8); vibrate('tap'); } });
  const rulesBtn = btn({ icon: 'book', label: t('rules.short'), kind: 'cream', small: true, block: false, onclick: () => { rules = helpers.openRules && helpers.openRules(mg); } });
  const readyCount = h('span.gl3-readycount');
  const practiceEl = h('div.gl3-practice', rulesBtn, readyBtn, readyCount);
  const count = h('div.gl3-countdown');
  const root = h('div.gl3-root', stage, msg, overlay.el, gearBtn, practiceEl, count);
  const el = h('div.screen.play.gl3-screen', { 'data-scheme': 'tilt' }, root);
  let view = null, dead = false, destroyed = false, rules = null, lastPhase = '', lastCount = null, lastReady = null, goTimer = null, lastState = '';
  const pending = [];
  if (S.fullView && S.fullView.ro) { pending.push(S.fullView); S.fullView = null; }

  // landscape: the browser's own, or turned by us; no turn from gravity while the phone's tilt steers the glider (but out of the portrait
  // layout, the turn prompt's, it always turns)
  const lands = orientUi(root, { canTurn: () => overlay.mode !== 'tilt' || !lands.land, onChange: () => { overlay.relayout(); if (view) view.relayout(); } });
  document.documentElement.classList.add('gl3-on');
  const turnUp = turnPrompt({ kind: 'game', upright: () => !lands.land });     // "Turn your phone sideways" while the portrait layout shows (turnprompt.js): inputs neutral meanwhile

  import('./glide3d.js')
    .then((m) => m.createGlide3D({ practice: S.phase === 'practice', i18n: T, onLost: () => drop('context lost') }))
    .then((v) => {
      if (destroyed) { v.destroy(); return; }
      view = v;
      stage.append(v.el);
      msg.hidden = true;
      for (const m of pending.splice(0)) v.feed(m);
      if (!(env.qs && env.qs.has('nopredict'))) v.setOwn(own);   // ?nopredict: the old picture (the server's glider only), for comparing
      v.setState({ practice: S.phase === 'practice', fb: S.fb || {} });
      globalThis.__peGlide = v;
    })
    .catch((e) => { console.warn('glide3d unavailable', e); drop((e && e.message) || String(e)); });
  function drop(why) {
    dead = true;
    if (view) { try { view.destroy(); } catch { } view = null; }
    msg.hidden = false;
    msg.textContent = T('glide3d.noView', 'The 3D view does not run on this phone. Keep steering: the hints below tell you how you are doing.') + (env.dev ? ' (' + why + ')' : '');
  }

  // iOS grants motion access only inside a tap: the rules sheet asks once per page (as the portrait play screen)
  const autoRules = async () => {
    const key = mg.id + ':' + S.st.round;
    if (S.rulesShownFor === key) return;
    S.rulesShownFor = key;
    await probeMotion();
    if (destroyed || S.phase !== 'practice') return;
    const motionGame = prefs.glideCtl !== 'stick';
    if (!prefs.seenRules[mg.id] || (motionGame && motion.status === 'unknown')) rules = helpers.openRules && helpers.openRules(mg);
  };

  const own = glideOwnPredictor({ running: () => (S.phase === 'playing' || S.phase === 'practice') && !(S.st && (S.st.paused || S.st.resumeIn)), practice: () => S.phase === 'practice' });
  globalThis.__peGlidePredict = own;

  const ctl = {
    el: overlay.el,
    get mode() { return overlay.mode; },
    sample: () => (turnUp.shown ? { ...NEUTRAL } : overlay.sample()),
    feedback: (fb) => overlay.feedback(fb),
    /** Every `in` packet app.js sends: the own glider flies on it at once (own-avatar prediction). */
    onSent(seq, pkt) { own.input(seq, pkt); },
    /** Extra fields of every `in` (app.js): what the screen drew last frame, the swarm tick `gk` and the own glider `gx`, `gy` (cm);
     *  the server judges this player's hits on that picture (GlideAcademy.ReportView, PROTOCOL "Own-avatar prediction"). */
    report() {
      const d = view && view.drawnOwn ? view.drawnOwn() : null;
      return d ? { gk: Math.round(d.k * 100) / 100, gx: Math.round(d.x * 100), gy: Math.round(d.y * 100) } : null;
    },
    /** The server's `view` messages (app.js): straight to the 3D view (and the own glider's reconciliation). */
    driveView(m) {
      own.view(m, performance.now());
      if (view) view.feed(m); else if (!dead) { pending.push(m); if (pending.length > 30) pending.splice(1, pending.length - 20); }
    },
    destroy() { overlay.destroy(); },
  };

  return {
    el, ctl,
    onFb(fb) {
      ctl.feedback(fb);
      if (view) view.setState({ fb });
      const st = fb.state || '';
      if (st === lastState) return;
      const playing = S.phase === 'playing';
      if (st === 'hit') { play('hit'); flash('#F2364B', 0.6); }
      else if ((st === 'out' || st === 'respawn') && lastState && lastState !== 'spectate') { play('out'); flash('#F2364B', 0.8); }
      else if (st === 'won') { play('ready'); flash('#FFC93C', 1); if (playing) confetti(30); }
      lastState = st;
    },
    update() {
      const phase = S.phase;
      if (phase !== lastPhase) {
        el.dataset.phase = phase;
        root.dataset.phase = phase;
        practiceEl.hidden = phase !== 'practice';
        if (phase === 'practice') autoRules();
        if (phase !== 'practice' && rules) { rules.close(); rules = null; }
        if (view) view.setState({ practice: phase === 'practice' });
        if (phase === 'playing' && lastPhase === 'countdown') {
          count.className = 'gl3-countdown go show'; count.textContent = t('play.go');
          play('go'); flash('#27B36A', 1);
          clearTimeout(goTimer); goTimer = setTimeout(() => { count.className = 'gl3-countdown'; }, 900);
        }
        lastPhase = phase;
      }
      if (phase === 'countdown') {
        const n = S.st.phaseEndsIn;
        if (n !== lastCount && n != null) {
          lastCount = n;
          count.className = 'gl3-countdown show'; count.textContent = String(Math.max(1, n));
          void count.offsetWidth; count.classList.add('punch');
          play('tap', 0.9);
        }
      } else if (phase === 'practice') { lastCount = null; if (!count.classList.contains('go')) count.className = 'gl3-countdown'; }
      const ready = !!(S.you && S.you.ready);
      if (ready !== lastReady) {
        lastReady = ready;
        readyBtn.classList.toggle('green', ready); readyBtn.classList.toggle('cream', !ready);
        readyBtn.replaceChildren(...[readyBtn.querySelector('input.hx'), icon(ready ? 'check' : 'hourglass'), h('span.lbl-wrap', h('span.lbl', t(ready ? 'play.ready' : 'play.notReady')))].filter(Boolean));
      }
      const part = players().filter((p) => p.playing && !p.left);
      readyCount.textContent = t('play.readyCount', { n: part.filter((p) => p.ready).length, of: part.length });
    },
    destroy() {
      destroyed = true;
      clearTimeout(goTimer);
      if (rules) rules.close();
      ctl.destroy();
      lands.destroy(); turnUp.destroy();
      if (view) view.destroy();
      if (globalThis.__peGlide === view) globalThis.__peGlide = null;
      document.documentElement.classList.remove('gl3-on');
    },
  };
}
