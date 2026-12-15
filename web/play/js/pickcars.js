// Party Elephant phone page: the car choice of the kart pick (pickscreen.js; design: astra). Six thumbnails of the cars in the player's paint
// (pickkart.js miniKart), and the chosen car's card: its name, the live 3D kart (pickkart.js), six stat bars, the trait rows (ice grip, jump
// height) and its pros and cons. Every number comes from the physics (PartyElephant.Core RallyCarSheet, copied to data/cars.json and kept
// equal by SessionPickTests): bars are the car's effective stat 0.5..5.5 for this game (3 = the Dasher), the pros and cons its biggest gains
// and losses against the Dasher, worded from i18n templates (pick.car.pro.<trait>, pick.car.con.<trait>).
//
//   const cp = carPicker({ game, kartEl, onPick(id) });  el.append(cp.el);  cp.set({ car, paint, ready, pending });
import { h, t, getLang } from './base.js';
import { icon } from './widgets.js';
import { CAR_IDS, miniKart } from './pickkart.js';

const DATA_URL = new URL('../data/cars.json', import.meta.url).href;
let dataP = null;
/** The car sheets ({ bars, rally: [...], pop: [...] }), fetched once per page. */
export function loadCarSheets() {
  return (dataP ||= fetch(DATA_URL).then((r) => (r.ok ? r.json() : null)).catch(() => null));
}

/** A bar's fill share (0..1) for a value 0.5..5.5, and whether it reaches past 5 (the gold end). */
export const barFill = (v) => Math.max(0, Math.min(5.5, v)) / 5.5;
/** The value as the card writes it: whole numbers plain, others with one decimal. */
export const barText = (v) => (Math.abs(v - Math.round(v)) < 0.05 ? String(Math.round(v)) : v.toFixed(1));

export function carPicker({ game, kartEl, onPick }) {
  const tiles = CAR_IDS.map((id) => h('button.pk-car', { type: 'button', 'data-id': id, 'aria-pressed': 'false', onclick: () => onPick(id) },
    h('span.pk-car-pic'), h('span.pk-car-on')));
  const name = h('b.pk-car-name');
  const bars = h('div.pk-bars');
  const traits = h('div.pk-traits');
  const cmp = h('div.pk-cmp');
  const card = h('div.pk-carcard', h('div.pk-carcard-top', h('div.pk-car-left', name, kartEl), bars), traits, h('hr.pk-rule'), cmp);
  const el = h('div.pk-cars', h('div.pk-carrow', tiles), card);
  let sheets = null, last = '', lastPaint = null;
  loadCarSheets().then((d) => { sheets = d; last = ''; if (lastState) set(lastState); });
  let lastState = null;

  function sheetOf(id) {
    const list = sheets && sheets[game];
    return list ? list.find((c) => c.id === id) || list[0] : null;
  }
  function set(st) {
    lastState = st;
    const { car, paint, ready, pending } = st;
    // the thumbnails follow the paint
    if (paint != null && paint !== lastPaint) {
      lastPaint = paint;
      tiles.forEach((b) => b.querySelector('.pk-car-pic').replaceChildren(miniKart(b.dataset.id, paint, 'pk-car-mini')));
    }
    tiles.forEach((b) => {
      const on = b.dataset.id === car;
      b.classList.toggle('on', on); b.classList.toggle('pending', on && !!pending);
      b.setAttribute('aria-pressed', on ? 'true' : 'false');
      b.querySelector('.pk-car-on').replaceChildren(on ? icon(pending ? 'hourglass' : 'check') : '');
    });
    card.classList.toggle('ready', !!ready);
    el.classList.toggle('ready', !!ready);
    const s = sheetOf(car);
    const key = JSON.stringify([car, !!s, getLang()]);
    if (key === last || !s) return;
    last = key;
    const zh = getLang() === 'zh-TW';
    tiles.forEach((b) => { const c = sheetOf(b.dataset.id); if (c) b.setAttribute('aria-label', zh ? c.zh : c.en); });
    name.textContent = zh ? s.zh : s.en;
    bars.replaceChildren(...sheets.bars.map((k, i) => {
      const v = s.bars[i];
      return h('div.pk-bar', h('span.pk-bar-k', t('pick.stat.' + k)),
        h('span.pk-bar-t', { style: { '--f': String(barFill(v)), '--g': String(v > 5 ? (v - 5) / 0.5 : 0) } }, h('i')),
        h('span.pk-bar-v', barText(v)));
    }));
    const tr = [];
    if (Math.abs(s.ice - 1) > 0.01) tr.push(h('div.pk-trait', icon('snowflake'), t(s.ice > 1 ? 'pick.car.pro.ice' : 'pick.car.con.ice')));
    if (Math.abs(s.jump - 1) > 0.01) tr.push(h('div.pk-trait', icon('bolt'), t(s.jump > 1 ? 'pick.car.pro.jump' : 'pick.car.con.jump')));
    traits.replaceChildren(...tr);
    traits.hidden = tr.length === 0;
    if (!s.pros.length && !s.cons.length) cmp.replaceChildren(h('span.pk-allround', t('pick.car.allround')));
    else cmp.replaceChildren(
      h('div.pk-pros', ...s.pros.map((k) => h('span.pk-pro', h('i', '+'), t('pick.car.pro.' + k)))),
      h('div.pk-cons', ...s.cons.map((k) => h('span.pk-con', h('i', '−'), t('pick.car.con.' + k)))));
  }
  return { el, set, get tiles() { return tiles; } };
}
