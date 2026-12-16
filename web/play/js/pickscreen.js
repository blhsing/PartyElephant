// Party Elephant phone page: the kart pick (session phase "pick", PROTOCOL §2 "pick") before the practice of a kart game (Jingle Rally,
// Jingle Pop). Every participant already holds a free colour and a talent (the server assigns them at the start of the phase), so the screen
// shows the current pick: the car (six to choose from, the chosen one's live 3D kart, stats and pros and cons: pickcars.js; people start in
// the Dasher, a choice stays for the session), a 36-swatch colour grid (12 hues × 3 tones, colours another participant holds are crossed out), the six talents
// with a line about what each does in this game, the other players' picks, and a big Ready toggle. Each tap sends `pick` at once; the
// server answers with the next state (or a toast: toast.pickTaken / toast.pickInvalid).
import { h, t, getLang } from './base.js';
import { btn, icon, slotInfo, avatarTile, garland } from './widgets.js';
import { S, send, players, isMe } from './store.js';
import { play, vibrate } from './fx.js';
import { TALENT_IDS, TALENT_COLOR, icon3d, talentDisc, badgeImg } from './icons3d.js';
import { mgName } from './screens-game.js';
import { pickKart, miniKart } from './pickkart.js';
import { carPicker } from './pickcars.js';

const PAINTS = 36;
/** Kart paint (0..35, KartPaints) → CSS colour: the 1-based slot colour of the same index. */
export const paintColor = (p) => slotInfo((p | 0) + 1).color;
const PENDING_MS = 1500;   // a tapped colour / talent shows at once; the server's state confirms (or a toast refuses) within this

export function kartPickScreen() {
  const mg = S.st.minigame;
  const game = mg && mg.id === 'pop' ? 'pop' : 'rally';
  const clock = h('b.pk-clock-n');
  const top = h('div.pk-top',
    badgeImg(game, 44, 'pk-badge'),
    h('div.pk-title', h('b', t('pick.title')), h('span', mgName(mg))),
    h('div.pk-clock', icon('hourglass'), clock));

  // ---- colours: portrait 6 columns (hues 0-5, then 6-11, each block one row per tone); landscape 12 columns × 3 tones
  const swatches = [];
  for (let p = 0; p < PAINTS; p++) {
    const hue = p % 12, tone = (p / 12) | 0;
    const s = slotInfo(p + 1);
    const b = h('button.pk-sw' + (tone === 1 ? '.light' : tone === 2 ? '.deep' : ''), {
      type: 'button', 'aria-label': t('pick.colour') + ' ' + (p + 1),
      style: { '--c': s.color, '--pr': String((hue < 6 ? 0 : 3) + tone + 1), '--pc': String((hue % 6) + 1), '--lr': String(tone + 1), '--lc': String(hue + 1) },
      onclick: () => pickPaint(p),
    }, h('i.pk-x'), icon('check'));
    swatches.push(b);
  }
  const colourBox = h('div.pk-sec.colours',
    h('div.sec-head', h('h3', t('pick.colour'))),
    h('div.pk-grid', swatches));

  // ---- the car: six thumbnails and the chosen car's card with the own kart in 3D (pickkart.js) and its stats (pickcars.js)
  const kart = pickKart();
  const cars = carPicker({ game, kartEl: kart.el, onPick: (id) => pickCar(id) });
  // the picked talent as a chip in the kart heading (the talent list is below the fold on most phones): a tap scrolls to it
  const talChip = h('button.pk-talchip', { type: 'button', onclick: () => talentBox.scrollIntoView({ behavior: 'smooth', block: 'start' }) });
  const kartBox = h('div.pk-sec.karts', h('div.sec-head', h('h3', t('pick.kart')), talChip), cars.el);

  // ---- talents
  const talents = TALENT_IDS.map((id, i) => h('button.pk-tal', { type: 'button', 'data-id': id, onclick: () => pickTalent(id) },
    h('span.pk-tal-ic', { style: { background: TALENT_COLOR[i] } }, icon3d('talent', id)),
    h('span.pk-tal-txt', h('b', t('pop.talent.' + id)), h('span', t(`pick.desc.${game}.${id}`))),
    h('span.pk-tal-on', icon('check'))));
  const talentBox = h('div.pk-sec.talents',
    h('div.sec-head', h('h3', t('pick.talent'))),
    h('div.pk-tals', talents),
    h('p.pk-foot', icon('hourglass'), t('pick.recharge')));

  // ---- the others' picks
  const roster = h('div.pk-roster');
  const rosterBox = h('div.pk-sec.others', h('div.sec-head', h('h3', t('lobby.players')), h('span.count.pk-count')), roster);

  // ---- ready toggle
  const readyBtn = btn({ label: '', kind: 'green', cls: 'ready.pk-ready', quiet: true, onclick: () => {
    const r = !(S.you && S.you.ready);
    send({ t: 'pick', ready: r });
    play(r ? 'ready' : 'tap', 0.8); vibrate('tap');
  } });

  const el = h('div.screen.pick', { 'data-game': game }, garland(),
    h('div.scroll', top, h('div.pk-body', kartBox, colourBox, talentBox, rosterBox), h('div.bar-space')),
    h('div.bottombar', readyBtn));

  // optimistic local picks (shown until the server's state agrees, or for PENDING_MS)
  let wantPaint = null, wantPaintAt = 0, wantTalent = null, wantTalentAt = 0, wantCar = null, wantCarAt = 0;
  let sig = '', lastReady = null, lastClock = null;
  const taken = () => {
    const m = new Map();
    for (const p of players()) if (!isMe(p.id) && p.playing && !p.left && Number.isInteger(p.paint)) m.set(p.paint, p);
    return m;
  };
  function pickPaint(p) {
    if (S.you && S.you.ready) return;
    if (taken().has(p)) { vibrate('tap', 0.3); return; }        // someone else's colour: nothing happens
    if (curPaint() === p) return;
    wantPaint = p; wantPaintAt = Date.now();
    send({ t: 'pick', paint: p });
    play('tap', 0.6); vibrate('tap');
    paint();
  }
  function pickTalent(id) {
    if (S.you && S.you.ready) return;
    if (curTalent() === id) return;
    wantTalent = id; wantTalentAt = Date.now();
    send({ t: 'pick', talent: id });
    play('tap', 0.6); vibrate('tap');
    paint();
  }
  function pickCar(id) {
    if (S.you && S.you.ready) return;
    if (curCar() === id) return;
    wantCar = id; wantCarAt = Date.now();
    send({ t: 'pick', car: id });
    play('tap', 0.6); vibrate('tap');
    paint();
  }
  const curCar = () => {
    const srv = (S.you && S.you.car) || 'dasher';
    if (wantCar != null && (srv === wantCar || Date.now() - wantCarAt > PENDING_MS)) wantCar = null;
    return wantCar ?? srv;
  };
  const curPaint = () => {
    const srv = S.you && Number.isInteger(S.you.paint) ? S.you.paint : null;
    if (wantPaint != null && (srv === wantPaint || Date.now() - wantPaintAt > PENDING_MS)) wantPaint = null;
    return wantPaint ?? srv;
  };
  const curTalent = () => {
    const srv = (S.you && S.you.talent) || null;
    if (wantTalent != null && (srv === wantTalent || Date.now() - wantTalentAt > PENDING_MS)) wantTalent = null;
    return wantTalent ?? srv;
  };

  function paint() {
    const mine = curPaint(), tal = curTalent(), car = curCar(), ready = !!(S.you && S.you.ready);
    const tk = taken();
    const part = players().filter((p) => p.playing && !p.left);
    const s = JSON.stringify([mine, tal, car, wantCar != null, ready, [...tk.keys()], part.map((p) => [p.id, p.paint, p.talent, p.ready, p.name, p.avatarId, p.car]), getLang()]);
    if (s === sig) return;
    sig = s;
    el.classList.toggle('is-ready', ready);
    if (mine != null) el.style.setProperty('--mine', paintColor(mine));
    kart.set(mine, ready, car);
    cars.set({ car, paint: mine, ready, pending: wantCar != null });
    swatches.forEach((b, p) => {
      const isTaken = tk.has(p);
      b.classList.toggle('on', p === mine);
      b.classList.toggle('taken', isTaken);
      b.setAttribute('aria-disabled', isTaken ? 'true' : 'false');
      b.title = isTaken ? tk.get(p).name : '';
    });
    talents.forEach((b) => b.classList.toggle('on', b.dataset.id === tal));
    talChip.replaceChildren(...(tal && TALENT_IDS.includes(tal) ? [talentDisc(tal), h('b', t('pop.talent.' + tal))] : [h('b', t('pick.talent'))]), h('span.pk-chev', icon('back')));
    roster.replaceChildren(...part.map((p) => h('div.pk-who' + (isMe(p.id) ? '.me' : '') + (p.ready ? '.ready' : ''),
      { style: { '--c': Number.isInteger(p.paint) ? paintColor(p.paint) : '#C9D3E6' } },
      Number.isInteger(p.paint) ? miniKart(p.car || 'dasher', p.paint, 'pk-who-kart') : h('span.pk-dot'), avatarTile(p.avatarId, 30), h('b.name', isMe(p.id) ? t('common.you') : p.name),
      p.talent && TALENT_IDS.includes(p.talent) && h('span.pk-who-tal', { title: t('pop.talent.' + p.talent) }, icon3d('talent', p.talent)),
      h('span.pk-tick', icon(p.ready ? 'check' : 'hourglass')))));
    el.querySelector('.pk-count').textContent = t('play.readyCount', { n: part.filter((p) => p.ready).length, of: part.length });
    if (ready !== lastReady || readyBtn.dataset.l !== getLang()) {
      lastReady = ready; readyBtn.dataset.l = getLang();
      readyBtn.classList.toggle('green', !ready); readyBtn.classList.toggle('cream', ready);
      readyBtn.replaceChildren(...[readyBtn.querySelector('input.hx'), icon(ready ? 'pencil' : 'check'),
        h('span.lbl-wrap', h('span.lbl', t(ready ? 'pick.change' : 'pick.ready')), ready && h('span.sub', t('pick.waiting')))].filter(Boolean));
    }
  }

  return {
    el,
    update() {
      const n = S.st && S.st.phaseEndsIn != null ? Math.max(0, Math.ceil(S.st.phaseEndsIn)) : null;
      if (n !== lastClock) {
        lastClock = n;
        clock.textContent = n == null ? '' : t('pick.seconds', { n });
        top.querySelector('.pk-clock').classList.toggle('low', n != null && n <= 10);
      }
      paint();
    },
    destroy() { kart.destroy(); },
  };
}
