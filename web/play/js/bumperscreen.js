// Party Elephant phone page: the Bumper Bash play screen of online play, landscape: the TV's rink redrawn on the phone (bumper3d.js) under the
// semi-transparent controls (controlleroverlay.js 'stickdash': the stick bottom left, the charge-up dash bottom right), with the TV-style HUD:
// the round card top left, the balls still in and the knock-out feed top right, name tags and comic pops in the view, the countdown and GO,
// the out / won card, and Ready / Rules in practice. A portrait browser held sideways (orientation lock) is turned by orientUi.
//   bumperLandscapeOn()           online mode (S.online) or ?land3d=1, with WebGL2, and not ?no3d: the laptop party keeps the portrait controller
//   makeBumper(mg, helpers)       -> { el, ctl, onFb, update, destroy } (the play screen object, screens-game.js playScreen)
// The `view` stream (app.js) goes to ctl.driveView; a full first message that beat the screen waits in S.fullView.
import { h, t, env, prefs } from './base.js';
import { icon, btn, slotInfo } from './widgets.js';
import { S, send, slotOf, playerById, players } from './store.js';
import { play, vibrate, flash, confetti } from './fx.js';
import { controllerOverlay, orientUi } from './controlleroverlay.js';
import { turnPrompt, NEUTRAL } from './turnprompt.js';
import { createBumper3D } from './bumper3d.js';
import { bumperOwnPredictor } from './bumperpredict.js';

const webgl2 = () => {
  try { const c = document.createElement('canvas'); const g = c.getContext('webgl2'); const x = g && g.getExtension('WEBGL_lose_context'); if (x) x.loseContext(); return !!g; } catch { return false; }
};
let gl2 = null;
/** Whether Bumper Bash plays in the landscape 3D view here (online play; ?land3d=1 forces it for tests). */
export function bumperLandscapeOn() {
  if (env.qs.has('no3d')) return false;
  if (!(S.online || env.qs.has('land3d') || globalThis.__peOnline)) return false;
  if (gl2 == null) gl2 = webgl2();
  return gl2;
}

const mmName = (mg) => t('mg.' + mg.id + '.name') !== 'mg.' + mg.id + '.name' ? t('mg.' + mg.id + '.name') : (mg.name || mg.id);
function roundText() {
  const st = S.st || {};
  return st.rounds ? t('common.round', { n: st.round || 1, of: st.rounds }) : '';
}

export function makeBumper(mg, helpers = {}) {
  // ------------------------------------------------------------ DOM
  const stage = h('div.bb-stage');
  const phaseTag = h('span.phase-tag');
  const title = h('div.mg-title', h('b', helpers.mgName ? helpers.mgName(mg) : mmName(mg)), h('span.bb-round', roundText()));
  const card = h('div.bb-card', h('span.mg-badge.bumper', icon('bumper')), title, phaseTag);
  const hint = h('div.hintline.bb-hint');
  const aliveN = h('b'), aliveEl = h('div.bb-alive', icon('bumper'), aliveN);
  const feedEl = h('div.bb-feed');
  const gearBtn = h('button.ra-mini.gear.bb-gear', { type: 'button', 'aria-label': t('settings.title') }, icon('gear'));
  const count = h('div.countdown.bb-count');
  const over = h('div.overlay-state.bb-over');
  const readyBtn = btn({ label: '', kind: 'cream', cls: 'ready', small: true, block: false, quiet: true, onclick: () => { const r = !(S.you && S.you.ready); send({ t: 'ready', ready: r }); play(r ? 'ready' : 'tap', 0.8); vibrate('tap'); } });
  const readyCount = h('span.ready-count');
  const rulesBtn = btn({ icon: 'book', label: t('rules.short'), kind: 'cream', small: true, block: false, onclick: () => { rules = helpers.openRules ? helpers.openRules(mg) : null; } });
  const practiceEl = h('div.bb-practice', h('div.ready-wrap', readyBtn, readyCount), rulesBtn);
  const why = h('div.bb-why'); why.hidden = true;
  const hud = h('div.bb-hud', h('div.bb-top', card, hint, h('div.bb-right', aliveEl, gearBtn)), feedEl, practiceEl, count, over, why);
  const pad = controllerOverlay('stickdash', { transparent: true, landscape: true });
  const root = h('div.bb-root', stage, hud, pad.el);
  const el = h('div.screen.play.bb-screen', { 'data-scheme': 'stickdash', 'data-mg': 'bumper' }, root);
  gearBtn.addEventListener('click', () => { if (helpers.openSettings) helpers.openSettings(); });

  // ------------------------------------------------------------ the 3D view (falls back to the plain controls when it cannot run)
  let view = null, dead = false, rules = null, destroyed = false;
  const pending = [];
  // own-avatar prediction: the ball rolls and dashes at once on the stick (?nopredict: the server's ball only, for comparing)
  const own = bumperOwnPredictor({ meId: S.playerId, running: () => (S.phase === 'playing' || S.phase === 'practice') && !(S.st && (S.st.paused || S.st.resumeIn)) });
  globalThis.__peBumperPredict = own;
  function start3D() {
    if (view || dead) return;
    try {
      view = createBumper3D({
        ownId: S.playerId, avatarOf: (id) => (playerById(id) || {}).avatarId || null, slotOf: (id) => slotOf(id), nameOf: (id) => (playerById(id) || {}).name || '',
        text: (k) => t('bumper3d.' + k), onLost: () => drop('context lost'), onGraphics: () => restart3D(),
      });
      stage.append(view.el);
      if (env.dev) globalThis.__peBb3d = view;
      if (!env.qs.has('nopredict')) view.setPredict(own);
      if (S.fullView && S.fullView.b) { own.view(S.fullView, performance.now()); view.feed(S.fullView); S.fullView = null; }
      for (const m of pending.splice(0)) view.feed(m);
    } catch (e) { drop((e && e.message) || String(e)); }
  }
  function drop(reason) {
    console.warn('bumper3d unavailable:', reason);
    if (view) view.destroy();
    view = null; dead = true;
    why.hidden = false; why.textContent = '3D: ' + String(reason).slice(0, 120);
    root.classList.add('no3d');
  }
  function restart3D() { if (!view || destroyed) return; view.destroy(); view = null; start3D(); }
  start3D();

  // ------------------------------------------------------------ landscape turn (a portrait browser held sideways)
  const orient = orientUi(root, { onChange: () => { pad.relayout(); } });
  const turnUp = turnPrompt({ kind: 'game', upright: () => !orient.land });     // "Turn your phone sideways" while the portrait layout shows (turnprompt.js): inputs neutral meanwhile
  document.documentElement.classList.add('bb-on');

  // ------------------------------------------------------------ knock-out feed (the TV's elimination chips) and the count of balls in
  const shownKo = new Set();
  let lastAlive = -1, lastKoAt = 0;
  function onRink(m) {
    if (typeof m.al === 'number' && m.al !== lastAlive) { lastAlive = m.al; aliveN.textContent = t('bumper3d.left', { n: m.al }); }
    for (const id of m.ko || []) {
      if (shownKo.has(id)) continue;
      shownKo.add(id);
      if (shownKo.size > 1 && performance.now() - lastKoAt < 50 && feedEl.childElementCount > 4) continue;
      lastKoAt = performance.now();
      const p = playerById(id);
      const chip = h('div.bb-ko', h('i.bb-dot', { style: { background: slotInfo(slotOf(id)).color } }), h('b', p ? p.name : '?'), h('span.bb-x', icon('close')));
      feedEl.append(chip);
      while (feedEl.childElementCount > 5) feedEl.firstElementChild.remove();
      setTimeout(() => chip.classList.add('gone'), 3000);
      setTimeout(() => chip.remove(), 3500);
    }
  }

  // ------------------------------------------------------------ the controller object (app.js input loop and `view` routing)
  const ctl = {
    el: root,
    sample: () => (turnUp.shown ? { ...NEUTRAL } : pad.sample()),
    feedback: (fb) => pad.feedback(fb),
    /** Every `in` packet app.js sends: the own ball moves on it at once. */
    onSent(seq, pkt) { own.input(seq, pkt); },
    driveView(m) {
      if (m.pr != null && m.r0 != null && m.k != null && m.k < 8) { shownKo.clear(); feedEl.replaceChildren(); }
      onRink(m);
      own.setMe(S.playerId); own.view(m, performance.now());
      if (view) view.feed(m); else if (!dead && pending.length < 30) pending.push(m);
    },
    get view3d() { return view; },
    relayout() { orient.relayout(); pad.relayout(); },
    destroy() {
      destroyed = true;
      if (view) view.destroy();
      pad.destroy();
      orient.destroy(); turnUp.destroy();
      document.documentElement.classList.remove('bb-on');
      if (rules) rules.close();
    },
  };

  // ------------------------------------------------------------ phase, countdown, cues (as the portrait play screen)
  let lastPhase = '', lastCount = null, lastState = '', lastHint = '', goTimer = null, lastReady = null;
  function onFb(fb) {
    ctl.feedback(fb);
    const st = fb.state || '';
    if (st !== lastState) {
      el.dataset.state = st;
      const playing = S.phase === 'playing';
      if ((st === 'out' || st === 'respawn') && lastState && lastState !== 'spectate') { play('out'); flash('#F2364B', 1); }
      else if (st === 'won') { play('ready'); flash('#FFC93C', 1); if (playing) confetti(30); }
      lastState = st;
      const big = playing && (st === 'out' || st === 'spectate') ? 'out' : playing && st === 'won' ? 'won' : '';
      over.className = 'overlay-state bb-over ' + big;
      // out: a small card at the top so the rink stays in view (the view keeps playing: watch the rest on the phone)
      over.replaceChildren(...(big === 'out' ? [icon('puff', 'puffic'), h('b', t('play.out'))] : big === 'won' ? [icon('star'), h('b', t('play.won'))] : []));
    }
    const key = fb.hint || '';
    if (key !== lastHint || st !== hint.dataset.st) {
      lastHint = key; hint.dataset.st = st;
      hint.textContent = key ? t(key) : '';
      hint.className = 'hintline bb-hint ' + ({ airborne: 'orange', out: 'grey', won: 'gold' }[st] || '');
    }
  }
  function update() {
    const phase = S.phase;
    if (phase !== lastPhase) {
      el.dataset.phase = phase;
      phaseTag.textContent = t('play.phase.' + phase);
      phaseTag.className = 'phase-tag ' + phase;
      practiceEl.hidden = phase !== 'practice';
      title.querySelector('.bb-round').textContent = roundText();
      if (phase !== 'practice' && rules) { rules.close(); rules = null; }
      // the rules sheet once per player (as the portrait play screen: openRules marks it seen when closed)
      const key = mg.id + ':' + (S.st && S.st.round);
      if (phase === 'practice' && helpers.openRules && S.rulesShownFor !== key && !(prefs.seenRules || {})[mg.id]) { S.rulesShownFor = key; rules = helpers.openRules(mg); }
      if (phase === 'playing' && lastPhase === 'countdown') {
        count.className = 'countdown bb-count go show'; count.textContent = t('play.go');
        play('go'); flash('#27B36A', 1);
        clearTimeout(goTimer); goTimer = setTimeout(() => { count.className = 'countdown bb-count'; }, 900);
      }
      lastPhase = phase;
      onFb(S.fb || {});
    }
    if (phase === 'countdown') {
      const n = S.st && S.st.phaseEndsIn;
      if (n !== lastCount && n != null) {
        lastCount = n;
        count.className = 'countdown bb-count show'; count.textContent = String(Math.max(1, n));
        void count.offsetWidth; count.classList.add('punch');
        play('tap', 0.9);
      }
    } else if (phase === 'practice') { lastCount = null; if (!count.classList.contains('go')) count.className = 'countdown bb-count'; }
    const ready = !!(S.you && S.you.ready);
    if (ready !== lastReady) {
      lastReady = ready;
      readyBtn.classList.toggle('green', ready); readyBtn.classList.toggle('cream', !ready);
      readyBtn.replaceChildren(icon(ready ? 'check' : 'hourglass'), h('span.lbl-wrap', h('span.lbl', t(ready ? 'play.ready' : 'play.notReady'))));
    }
    const part = players().filter((p) => p.playing && !p.left);
    readyCount.textContent = t('play.readyCount', { n: part.filter((p) => p.ready).length, of: part.length });
    if (view && S.playerId != null) view.setOwn(S.playerId);
  }
  update();
  return { el, ctl, onFb, update, destroy: () => { clearTimeout(goTimer); ctl.destroy(); } };
}
