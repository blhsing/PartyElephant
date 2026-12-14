// Graphics adjustments during a pause of a kart game (Jingle Rally / Jingle Pop; server PauseReason `graphicsAdjust`).
// While such a game is paused for any reason, changing Graphics or Resolution sends `gfxAdjust`: the server then holds
// the game until this phone sends `gfxReady` (at most a minute from the first change of that pause). Outside a pause
// the server ignores it and the change just applies. This module owns the messages and the Ready card the pause
// overlay (screens-game.js makeOverlays) shows over the frozen game view, so the player can judge the new look.
import { h, t } from './base.js';
import { btn, icon } from './widgets.js';
import { S, send, isMe, MG_PHASES } from './store.js';
import { play, vibrate } from './fx.js';

const KART_GAMES = ['rally', 'pop'];
export const mmss = (s) => `${Math.floor(Math.max(0, s) / 60)}:${String(Math.max(0, s) % 60).padStart(2, '0')}`;

/** I take part in a kart game right now (practice, countdown or the run): a graphics change may hold its pause. */
const inKartGame = () => !!(S.st && S.st.playing && S.st.minigame && KART_GAMES.includes(S.st.minigame.id) && MG_PHASES.includes(S.phase));

/** Called by the Graphics and Resolution rows after a change. The server decides whether it holds the game (only
 * during a pause), so it is sent whenever a kart game is on: a sheet that has just paused the game may not have the
 * paused state back yet, and `settings {open}` reaches the server first anyway. */
export function noteGfxAdjust() {
  if (inKartGame() && S.welcomed && !S.bye) send({ t: 'gfxAdjust' });
}

/** My `graphicsAdjust` pause reason (the game waits for my Ready), or null. */
export const myGfxHold = () => (S.st && S.st.paused && (S.st.pauseReasons || []).find((r) => r.reason === 'graphicsAdjust' && isMe(r.playerId))) || null;

/** "I'm happy with it": ends my hold. */
export function sendGfxReady() {
  send({ t: 'gfxReady' });
  play('ready'); vibrate('tap');
}

/** The card over the frozen game view: what is going on, the time left, Change again (reopens the settings) and Ready.
 * `card.update(hold)` refreshes the time without rebuilding (the card pops in only once). */
export function gfxReadyCard(hold, { onChange }) {
  const time = h('span');
  const el = h('div.gfx-ready',
    h('div.gfx-ready-head', icon('gfx'), h('div', h('b', t('gfxPause.title')), h('span', t('gfxPause.text')))),
    h('div.gfx-ready-row',
      h('span.gfx-ready-time', icon('hourglass'), time),
      btn({ label: t('gfxPause.change'), icon: 'gear', kind: 'cream', small: true, block: false, onclick: onChange }),
      btn({ label: t('gfxPause.ready'), icon: 'check', kind: 'green', block: false, cls: 'gfx-ready-btn', quiet: true, onclick: sendGfxReady })));
  el.update = (hd) => { time.textContent = t('gfxPause.auto', { time: mmss(hd.secondsLeft ?? 0) }); };
  el.update(hold);
  return el;
}
