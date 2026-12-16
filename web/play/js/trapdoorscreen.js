// Party Elephant phone page: Trapdoor Twirl's landscape game screen for online play (docs/ONLINE_SERVICE_PLAN.md item 3): the TV's
// Trapdoor screen redrawn on the phone (trapdoor3d.js, fed by the server's `view` stream) with the semi-transparent controls on top
// (controlleroverlay.js 'shove': the stick at the bottom left, the shove button at the bottom right), turned to landscape by orientUi
// (also a portrait-locked phone held sideways). The laptop party keeps the portrait controller (screens-game.js decides: landscapeView).
//
//   const scr = makeTrapdoorLand(mg, { openRules });   // { el, ctl: { sample, feedback, driveView, destroy }, onFb, update, destroy }
import { h, t, env, prefs } from './base.js';
import { btn, icon } from './widgets.js';
import { S, send, playerById } from './store.js';
import { controllerOverlay, orientUi } from './controlleroverlay.js';
import { turnPrompt, NEUTRAL } from './turnprompt.js';
import { play, vibrate, flash, confetti } from './fx.js';
import { trapdoorOwnPredictor } from './trapdoorpredict.js';

/** Online play (and `?land3d` for testing): Trapdoor gets the landscape game view instead of the portrait controller. */
export const landscapeView = (mgId) => mgId === 'trapdoor' && (!!S.online || env.qs.has('land3d'));

let cssDone = false;
function addCss() {
  if (cssDone) return;
  cssDone = true;
  const s = document.createElement('style');
  s.textContent = `
.screen.play.td-screen{position:absolute;left:0;top:0;right:auto;bottom:auto;width:100%;height:100%;transform-origin:0 0;padding:0;overflow:hidden;background:#513782;animation:none}
.td-screen .td-stage{position:absolute;inset:0}
.td-screen .td-top{position:absolute;z-index:3;top:calc(var(--ut, var(--sat)) + 6px);left:calc(var(--ul, var(--sal)) + 8px);display:flex;align-items:center;gap:8px;pointer-events:none}
.td-screen .td-top .mg-badge{width:30px;height:30px;border-radius:15px;display:grid;place-items:center;background:rgba(255,246,229,.85);border:2px solid #3A2348}
.td-screen .td-top .phase-tag{font:600 12px/1 Fredoka,system-ui;padding:4px 8px;border-radius:9px;background:rgba(58,35,72,.6);color:#FFF6E5}
.td-screen .td-hint{position:absolute;z-index:3;left:50%;bottom:calc(var(--ub, var(--sab)) + 10px);transform:translateX(-50%);max-width:44%;text-align:center;font:600 14px/1.2 Fredoka,system-ui;color:#FFF6E5;-webkit-text-stroke:4px #3A2348;paint-order:stroke fill;pointer-events:none}
.td-screen .td-hint.orange{color:#FFC48A}.td-screen .td-hint.gold{color:#FFE59A}.td-screen .td-hint.grey{color:#ddd}
.td-screen .td-side{position:absolute;z-index:4;top:calc(var(--ut, var(--sat)) + 6px);right:calc(var(--ur, var(--sar)) + 8px);display:flex;gap:6px}
.td-screen .td-side .btn,.td-screen .td-side .td-gear{pointer-events:auto}
.td-screen .td-prac{display:flex;gap:6px}
.td-screen .td-gear{height:36px;min-width:36px;align-self:flex-start}
.td-screen .td-over{position:absolute;z-index:3;left:50%;top:30%;transform:translate(-50%,-50%);display:none;flex-direction:column;align-items:center;gap:4px;font:700 34px/1 Fredoka,system-ui;color:#FFF6E5;-webkit-text-stroke:7px #3A2348;paint-order:stroke fill;pointer-events:none}
.td-screen .td-over.show{display:flex}
.td-screen .td-over span{font:600 15px/1 Fredoka,system-ui;-webkit-text-stroke:4px #3A2348}
.td-screen .td-pre{position:absolute;z-index:3;left:50%;top:45%;transform:translate(-50%,-50%);font:700 96px/1 Fredoka,system-ui;color:#FFC93C;-webkit-text-stroke:12px #3A2348;paint-order:stroke fill;display:none;pointer-events:none}
.td-screen .td-pre.show{display:block}
.td-screen .td-why{position:absolute;z-index:3;left:8px;right:8px;top:45%;text-align:center;font:600 14px/1.3 Fredoka,system-ui;color:#FFF6E5;pointer-events:none}
.td-screen .ctl-ov{z-index:2}
`;
  document.head.append(s);
}

const HINT = { out: 'grey', won: 'gold', countdown: 'orange', respawn: 'grey' };

/** The landscape Trapdoor screen (see the top of the file). helpers: { openRules(mg) -> sheet, openSettings() }. */
export function makeTrapdoorLand(mg, helpers = {}) {
  addCss();
  const stage = h('div.td-stage');
  const phaseTag = h('span.phase-tag');
  const hint = h('div.td-hint');
  const over = h('div.td-over');
  const pre = h('div.td-pre');
  const why = h('div.td-why');
  let rules = null, view = null, dead = false, pending = [], lastPhase = '', lastState = '', lastCount = null, lastReady = null;
  const readyBtn = btn({ label: '', kind: 'cream', cls: 'ready', small: true, block: false, quiet: true, onclick: () => { const r = !(S.you && S.you.ready); send({ t: 'ready', ready: r }); play(r ? 'ready' : 'tap', 0.8); vibrate('tap'); } });
  const rulesBtn = btn({ icon: 'book', label: t('rules.short'), kind: 'cream', small: true, block: false, onclick: () => { rules = helpers.openRules && helpers.openRules(mg); } });
  // the settings gear (the header is hidden in landscape): always there; Rules and Ready in practice only
  const gearBtn = h('button.ra-mini.gear.td-gear', { type: 'button', 'aria-label': t('settings.title'), onclick: () => { if (helpers.openSettings) helpers.openSettings(); } }, icon('gear'));
  const prac = h('div.td-prac', rulesBtn, readyBtn);
  const side = h('div.td-side', prac, gearBtn);
  const ov = controllerOverlay('shove', { transparent: true, landscape: true });
  const el = h('div.screen.play.td-screen', { 'data-scheme': 'stickdash' },
    stage, h('div.td-top', h('span.mg-badge.trapdoor', icon('trapdoor')), phaseTag), hint, over, pre, why, ov.el, side);
  const turn = orientUi(el, { onChange: () => ov.relayout() });
  const turnUp = turnPrompt({ kind: 'game', upright: () => !turn.land });     // "Turn your phone sideways" while the portrait layout shows (turnprompt.js): inputs neutral meanwhile
  // own-avatar prediction: the player walks and lunges at once on the stick (?nopredict: the server's player only, for comparing)
  const own = trapdoorOwnPredictor({ meId: S.playerId, running: () => (S.phase === 'playing' || S.phase === 'practice') && !(S.st && (S.st.paused || S.st.resumeIn)) });
  globalThis.__peTrapPredict = own;

  // the 3D view: loads in the background; the controls work from the start
  import('./trapdoor3d.js')
    .then((m) => m.createTrapdoor3D({
      meId: S.playerId,
      avatarOf: (id) => (playerById(id) || {}).avatarId || (id === S.playerId && S.you ? S.you.avatarId : null),
      nameOf: (id) => (playerById(id) || {}).name || '',
      onLost: () => { why.textContent = '3D view: context lost'; },
      log: (s) => console.info(s),
    }))
    .then((v) => {
      if (dead) { v.destroy(); return; }
      view = v;
      if (!env.qs.has('nopredict')) v.setOwn(own);
      stage.append(v.el);
      v.setLink(S.link === 'direct' ? 'direct' : 'relay');
      if (S.fullView && Array.isArray(S.fullView.ids)) { own.view(S.fullView, performance.now()); v.feed(S.fullView); S.fullView = null; }
      for (const m of pending) v.feed(m);
      pending = [];
    })
    .catch((e) => { console.warn('trapdoor3d unavailable', e); why.textContent = '3D view: ' + String((e && e.message) || e).slice(0, 120); });

  const ctl = {
    el: ov.el,
    sample: () => (turnUp.shown ? { ...NEUTRAL } : ov.sample()),
    feedback: (fb) => ov.feedback(fb),
    /** The `view` stream (TrapdoorView). */
    driveView(m) { own.setMe(S.playerId); own.view(m, performance.now()); if (view) view.feed(m); else { pending.push(m); if (pending.length > 30) pending.shift(); } },
    /** Every `in` packet app.js sends: the own player moves on it at once. */
    onSent(seq, pkt) { own.input(seq, pkt); },
    get view3d() { return view; },
    destroy() { dead = true; ov.destroy(); turn.destroy(); turnUp.destroy(); if (view) view.destroy(); if (rules) { rules.close(); rules = null; } },
  };

  function onFb(fb) {
    ctl.feedback(fb);
    const st = fb.state || '';
    if (st !== lastState) {
      const playing = S.phase === 'playing';
      if ((st === 'out' || st === 'respawn') && lastState && lastState !== 'spectate') { play('out'); flash('#F2364B', 1); }
      else if (st === 'won') { play('ready'); flash('#FFC93C', 1); if (playing) confetti(30); }
      lastState = st;
      const big = playing && st === 'out' ? 'out' : playing && st === 'won' ? 'won' : '';
      over.className = 'td-over' + (big ? ' show' : '');
      over.replaceChildren(...(big ? [h('b', t(big === 'out' ? 'play.out' : 'play.won'))] : []));
    }
    hint.textContent = fb.hint ? t(fb.hint) : '';
    hint.className = 'td-hint ' + (HINT[st] || '');
  }
  function update() {
    const phase = S.phase;
    if (phase !== lastPhase) {
      el.dataset.phase = phase;
      phaseTag.textContent = t('play.phase.' + phase);
      prac.hidden = phase !== 'practice';
      if (phase !== 'practice' && rules) { rules.close(); rules = null; }
      // the rules sheet once per minigame (as the portrait play screen: autoRules), in practice
      if (phase === 'practice' && !prefs.seenRules[mg.id] && !rules && helpers.openRules && S.rulesShownFor !== mg.id + ':' + (S.st && S.st.round)) {
        S.rulesShownFor = mg.id + ':' + (S.st && S.st.round);
        rules = helpers.openRules(mg);
      }
      if (phase === 'playing' && lastPhase === 'countdown') { pre.textContent = t('play.go'); pre.className = 'td-pre show'; play('go'); setTimeout(() => { pre.className = 'td-pre'; }, 900); }
      lastPhase = phase;
      onFb(S.fb || {});
    }
    if (phase === 'countdown') {
      const n = S.st && S.st.phaseEndsIn;
      if (n != null && n !== lastCount) { lastCount = n; pre.textContent = String(Math.max(1, n)); pre.className = 'td-pre show'; play('tap', 0.9); }
    } else if (phase === 'practice') { lastCount = null; pre.className = 'td-pre'; }
    const ready = !!(S.you && S.you.ready);
    if (ready !== lastReady) {
      lastReady = ready;
      readyBtn.classList.toggle('green', ready); readyBtn.classList.toggle('cream', !ready);
      readyBtn.replaceChildren(...[readyBtn.querySelector('input.hx'), icon(ready ? 'check' : 'hourglass'), h('span.lbl-wrap', h('span.lbl', t(ready ? 'play.ready' : 'play.notReady')))].filter(Boolean));
    }
    if (view) view.setLink(S.link === 'direct' ? 'direct' : 'relay');
  }
  return { el, ctl, onFb, update, destroy: () => ctl.destroy() };
}
