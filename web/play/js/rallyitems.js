// Party Elephant phone page: Jingle Rally items on the phone, the parts without DOM or WebGL (runs under node: web/test/rallyitems-test.mjs).
//   - the 18 items (RallyItems.Names in JingleRally.Items.cs): ids, i18n keys (`rally.items.<id>`), slot glyphs and colours
//   - the wire: `me.it` [slot 1 item, charges, roulette ticks, slot 2 item, charges, roulette ticks] (-1 empty), `fx` effect bits, `sx` pudding
//     seconds, `wn` warnings, `pj` items in play ({ty, o, x, y, z, h, a, tg})
//   - what a slot shows (slotLook), what changed between two views (itemEvents: haptics, shakes, flashes), the Mistletoe's tow target
//   - the pudding splat over the own screen (splatBlobs + drawSplat on a 2D canvas)
// The 3D drawing is rallyitems3d.js, the 2D fallback's dots are in rally2d.js.

export const ITEM_IDS = ['snowball', 'curlingStone', 'snowballTrio', 'robin', 'snowOwl', 'candyCane', 'cocoaTurbo', 'tripleCocoa',
  'eggnogSlick', 'prankPresent', 'jackInBox', 'puddingSplat', 'blizzard', 'shootingStar', 'goldenBell', 'giftSwap', 'mistletoe', 'baubleShield'];
export const ITEM_COUNT = ITEM_IDS.length;
/** SVG slot glyphs (widgets.js ICONS) and the coloured disc behind each (the dev previews; the phone screens show the 3D renders, icons3d.js rally set). */
export const ITEM_ICON = ['snowball', 'curling', 'snowball3', 'robin', 'owl', 'cane', 'cocoa', 'cocoa', 'eggnog', 'gift', 'jack', 'pudding',
  'snowflake', 'star', 'bell', 'swap', 'mistletoe', 'bauble'];
export const ITEM_BG = ['#8FD8FF', '#B7C2D6', '#3D6BFF', '#FFE59A', '#C6B0FB', '#8FE0B4', '#DDB892', '#B5733C', '#F2A8EC', '#8A5CF6', '#14C8B8', '#FFC48A',
  '#1378B8', '#E24BD6', '#27B36A', '#FFC93C', '#FF6FA3', '#F2364B'];
/** Item name key for the i18n tables. */
export const itemKey = (id) => (id >= 0 && id < ITEM_COUNT ? 'rally.items.' + ITEM_IDS[id] : '');

/** Kart effect bits (RallyItems.Fx*); bits 8-9 = orbiting snowballs. */
export const FX = { shield: 1, bell: 2, star: 4, frost: 8, splat: 16, tow: 32, invuln: 64, dizzy: 128, launched: 1024, boost: 2048 };
export const fxOrbit = (fx) => ((fx | 0) >> 8) & 3;
/** Item-in-play types (RallyItems.Pj*). */
export const PJ = { snowball: 1, curling: 2, robin: 3, owl: 4, cane: 5, slick: 6, prank: 7, jack: 8 };
/** Warning bits of `me.wn`: a homing robin is after me, the Snow Owl dives for me, a Shooting Star / Golden Bell kart is near. */
export const WN = { robin: 1, owl: 2, star: 4 };
/** The server steers the kart (Shooting Star autopilot) or throws it about (spun out, launched): the phone shows the server's kart. */
export const FX_SERVER_OWNED = FX.star | FX.dizzy | FX.launched;
/** Seconds of roulette (RouletteTicks / 60). */
export const ROULETTE_TICKS = 60;

const num = (v, d = 0) => (typeof v === 'number' && Number.isFinite(v) ? v : d);
/** The item fields of the own-kart record: { it: [6], fx, sx, wn } (no items: it all -1). fx = the server's item status bits `ix` (its `fx` carries the talent bits). */
export function parseItemsMe(me) {
  const a = me && Array.isArray(me.it) ? me.it : null;
  const it = [-1, 0, 0, -1, 0, 0];
  if (a) for (let i = 0; i < 6; i++) it[i] = num(a[i], i % 3 === 0 ? -1 : 0) | 0;
  return { it, fx: num(me && me.ix) | 0, sx: Math.max(0, num(me && me.sx)), wn: num(me && me.wn) | 0 };
}
/** The items in play (`pj`), or null. */
export function parsePj(a) {
  if (!Array.isArray(a)) return null;
  const out = [];
  for (const p of a) {
    if (!p || typeof p.ty !== 'number') continue;
    out.push({ ty: p.ty | 0, o: num(p.o, -1) | 0, x: num(p.x), y: num(p.y), z: num(p.z), h: num(p.h), a: num(p.a), tg: typeof p.tg === 'number' ? p.tg : -1 });
  }
  return out;
}

/**
 * What item slot `n` (0, 1) shows: { id, item (the item pictured: the held one, or the roulette's current one), empty, spin, icon, bg, key, charge, dim }. While the roulette runs the glyph cycles through the
 * items, slowing down toward its end (`nowMs`: the clock of the animation); a held item shows its glyph, name and the charges left (×3).
 */
export function slotLook(it, n, nowMs = 0) {
  const id = it ? it[n * 3] : -1, ch = it ? it[n * 3 + 1] : 0, rl = it ? it[n * 3 + 2] : 0;
  if (!(id >= 0 && id < ITEM_COUNT)) return { id: -1, item: -1, empty: true, spin: false, icon: '', bg: '', key: '', charge: '', dim: true };
  if (rl > 0) {
    const period = 70 + 110 * (1 - Math.min(1, rl / ROULETTE_TICKS));     // 70 ms per glyph at first, 180 ms at the end
    const f = (Math.floor(nowMs / period) + n * 7) % ITEM_COUNT;
    return { id, item: f, empty: false, spin: true, icon: ITEM_ICON[f], bg: ITEM_BG[f], key: '', charge: '', dim: true };
  }
  return { id, item: id, empty: false, spin: false, icon: ITEM_ICON[id], bg: ITEM_BG[id], key: itemKey(id), charge: ch > 1 ? '×' + ch : '', dim: false };
}

const readyCharges = (it) => { let s = 0; for (let n = 0; n < 2; n++) if (it[n * 3] >= 0 && it[n * 3 + 2] <= 0) s += Math.max(1, it[n * 3 + 1]); return s; };
const rising = (a, b, bit) => (a & bit) !== 0 && (b & bit) === 0;
/**
 * What changed between two own views (`parseItemsMe` results, or the view's `me` with those fields): a list of names.
 *   use (an item was used: fewer ready charges), roll (a roulette started), land (a roulette stopped on an item), hit (spun out or launched by an
 *   item), launch (launched), splat (pudding on my screen), frost (Blizzard), robin / owl (a warning started), star / bell (my own power-up started),
 *   shieldOn, shieldOff, tow.
 */
export function itemEvents(me, prev) {
  if (!me || !prev) return [];
  const ev = [], it = me.it, pi = prev.it, fx = me.fx | 0, pf = prev.fx | 0;
  if (it && pi) {
    if (readyCharges(it) < readyCharges(pi) && !rising(fx, pf, FX.dizzy)) ev.push('use');
    for (let n = 0; n < 2; n++) {
      if (it[n * 3] >= 0 && it[n * 3 + 2] > 0 && !(pi[n * 3] >= 0 && pi[n * 3 + 2] > 0)) ev.push('roll');
      if (it[n * 3] >= 0 && it[n * 3 + 2] <= 0 && pi[n * 3] === it[n * 3] && pi[n * 3 + 2] > 0) ev.push('land');
    }
  }
  if (rising(fx, pf, FX.dizzy)) ev.push('hit');
  if (rising(fx, pf, FX.launched)) ev.push('launch');
  if (me.sx > 0 && !(prev.sx > 0)) ev.push('splat');
  if (rising(fx, pf, FX.frost)) ev.push('frost');
  if (rising(me.wn | 0, prev.wn | 0, WN.robin)) ev.push('robin');
  if (rising(me.wn | 0, prev.wn | 0, WN.owl)) ev.push('owl');
  if (rising(fx, pf, FX.star)) ev.push('star');
  if (rising(fx, pf, FX.bell)) ev.push('bell');
  if (rising(fx, pf, FX.shield)) ev.push('shieldOn');
  if (rising(pf, fx, FX.shield)) ev.push('shieldOff');
  if (rising(fx, pf, FX.tow)) ev.push('tow');
  return ev;
}

/**
 * A guess at the Mistletoe's tow target for a view without `tg` (the view names it now; the sim pulls toward the kart one place ahead, 4..90 m
 * away, which is the nearest kart in front): the id of the nearest kart within 90 m inside a 70 degree cone ahead of heading `h`, or null.
 */
export function towTarget(k, h, others) {
  const fx = Math.sin(h), fz = -Math.cos(h), cc = Math.cos(70 * Math.PI / 180);
  let best = null, bd = Infinity;
  for (const o of others || []) {
    if (o === k) continue;
    const dx = o.x - k.x, dz = o.z - k.z, d = Math.hypot(dx, dz);
    if (d < 1 || d > 90 || (dx * fx + dz * fz) / d < cc) continue;
    if (d < bd) { bd = d; best = o.id; }
  }
  return best;
}

// ---------------------------------------------------------------- pudding splat over the own screen
/** A small deterministic random stream. */
function rng(seed) { let s = (seed | 0) || 1; return () => { s = Math.imul(s ^ (s >>> 15), 2246822507) ^ Math.imul(s ^ (s >>> 13), 3266489909); s ^= s >>> 16; return ((s >>> 0) % 100000) / 100000; }; }
/**
 * The splats of one pudding hit (seeded: the same blobs every frame): [{x, y, r, lobes: [[angle, radius]...], drips: [[x offset, length, width]...],
 * holly}] in units of the screen height (x 0..aspect, y 0..1). Big blobs in the middle band, where the road is.
 */
export function splatBlobs(seed, aspect = 2, n = 6) {
  const R = rng(seed * 7919 + 13), out = [];
  for (let i = 0; i < n; i++) {
    const big = i < 2;
    const x = aspect * (0.12 + R() * 0.76), y = 0.2 + R() * (big ? 0.45 : 0.6), r = big ? 0.13 + R() * 0.06 : 0.04 + R() * 0.05;
    const lobes = [];
    const nl = 7 + Math.floor(R() * 5);
    for (let j = 0; j < nl; j++) lobes.push([(j / nl) * Math.PI * 2 + R() * 0.4, r * (0.35 + R() * 0.45)]);
    const drips = [];
    const nd = big ? 3 : Math.floor(R() * 2);
    for (let j = 0; j < nd; j++) drips.push([(R() - 0.5) * r * 1.3, r * (0.6 + R() * 1.4), r * (0.12 + R() * 0.1)]);
    out.push({ x, y, r, lobes, drips, holly: big && i === 0 });
  }
  return out;
}
/**
 * Paints the pudding: dark plum pudding blobs with custard on top, drips running down as it ages, a holly sprig on the biggest. `alpha` fades it
 * out (the last second), `age` (s since the hit) lengthens the drips, `wipe` 0..1 clears a band from the left (optional wiping look).
 */
export function drawSplat(ctx, W, H, blobs, alpha = 1, age = 0, wipe = 0) {
  if (alpha <= 0.01 || !blobs) return;
  ctx.save();
  ctx.globalAlpha = Math.min(1, alpha);
  if (wipe > 0) { ctx.beginPath(); ctx.rect(W * wipe, 0, W, H); ctx.clip(); }
  const s = H, grow = Math.min(1, age * 2.5 + 0.55);
  for (const b of blobs) {
    const cx = b.x * s, cy = b.y * s, r = b.r * s * grow;
    // drips first (under the blob)
    ctx.fillStyle = '#4A2616';
    for (const [dx, len, w] of b.drips) {
      const L = len * s * Math.min(1, 0.25 + age * 0.35), x = cx + dx * s, ww = w * s;
      ctx.beginPath(); ctx.moveTo(x - ww, cy); ctx.lineTo(x - ww * 0.8, cy + L); ctx.arc(x, cy + L, ww * 0.9, Math.PI, 0, true); ctx.lineTo(x + ww, cy); ctx.closePath(); ctx.fill();
    }
    // the pudding: a lumpy disc of lobes
    const blob = (k, color) => {
      ctx.fillStyle = color; ctx.beginPath(); ctx.arc(cx, cy, r * k, 0, Math.PI * 2); ctx.fill();
      for (const [a, lr] of b.lobes) { ctx.beginPath(); ctx.arc(cx + Math.cos(a) * r * k * 0.85, cy + Math.sin(a) * r * k * 0.85, lr * s * grow * k, 0, Math.PI * 2); ctx.fill(); }
    };
    blob(1, '#4A2616');
    blob(0.86, '#6A3A22');
    // currants and a shine
    ctx.fillStyle = '#2A140C';
    for (let j = 0; j < 5; j++) { const a = j * 2.4 + b.x * 9, d = r * (0.2 + 0.12 * j); ctx.beginPath(); ctx.arc(cx + Math.cos(a) * d, cy + Math.sin(a) * d, r * 0.06, 0, Math.PI * 2); ctx.fill(); }
    ctx.fillStyle = 'rgba(255,240,220,.28)'; ctx.beginPath(); ctx.ellipse(cx - r * 0.35, cy - r * 0.4, r * 0.22, r * 0.11, -0.5, 0, Math.PI * 2); ctx.fill();
    // custard poured over the top of the big ones
    if (b.r > 0.12) {
      ctx.fillStyle = '#FFF1C9';
      ctx.beginPath(); ctx.ellipse(cx, cy - r * 0.45, r * 0.62, r * 0.3, 0, 0, Math.PI * 2); ctx.fill();
      for (let j = 0; j < 4; j++) { const x = cx + (j - 1.5) * r * 0.35, L = r * (0.25 + 0.18 * ((j * 7) % 3)) * Math.min(1, 0.5 + age * 0.4); ctx.beginPath(); ctx.ellipse(x, cy - r * 0.3 + L / 2, r * 0.08, L / 2 + r * 0.05, 0, 0, Math.PI * 2); ctx.fill(); }
    }
    if (b.holly) {                 // a holly sprig: two leaves and red berries
      ctx.fillStyle = '#1F9A5A'; ctx.strokeStyle = '#0E5A34'; ctx.lineWidth = Math.max(1, r * 0.03);
      for (const sg of [-1, 1]) { ctx.beginPath(); ctx.ellipse(cx + sg * r * 0.2, cy - r * 0.72, r * 0.2, r * 0.08, sg * 0.5, 0, Math.PI * 2); ctx.fill(); ctx.stroke(); }
      ctx.fillStyle = '#F2364B';
      for (const [dx, dy] of [[-0.05, -0.66], [0.06, -0.68], [0, -0.6]]) { ctx.beginPath(); ctx.arc(cx + dx * r, cy + dy * r, r * 0.06, 0, Math.PI * 2); ctx.fill(); }
    }
  }
  ctx.restore();
}
