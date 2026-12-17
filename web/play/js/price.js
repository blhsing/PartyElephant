// Party Elephant phone page: the AI gift price estimate (docs/GIFT_PRICE_PLAN.md §4) — the ticket on a gallery tile
// (total + item count chip, or "pricing…" while the lookup runs) and the receipt in the full-screen viewer (up to 6
// items, "+N more", "+N not priced", the total, "AI estimate"). The wording mirrors Core's GiftPricing (C#): exact
// figures, thousands separators only, one price when low == high, "≥" (low end only) when some items are unpriced.
// One language at a time (docs/DESIGN.md §3). No sound, no vibration.
import { h, getLang } from './base.js';

const zh = (lang) => !String(lang || '').toLowerCase().startsWith('en');

/** 1200 → "1,200" (whole NT$, no rounding). */
export function money(n) {
  const s = String(Math.trunc(Math.abs(n)));
  return (n < 0 ? '-' : '') + s.replace(/\B(?=(\d{3})+(?!\d))/g, ',');
}
/** "NT$400–600", or "NT$450" when low == high. */
export function range(low, high) { return low === high ? 'NT$' + money(low) : 'NT$' + money(low) + '–' + money(high); }
/** The tag total: "約 NT$400–600" / "≈ NT$400–600"; "≥ NT$400" when some items are unpriced. */
export function total(p, lang = getLang()) {
  return p.unpriced > 0 ? '≥ NT$' + money(p.totalLow) : (zh(lang) ? '約 ' : '≈ ') + range(p.totalLow, p.totalHigh);
}
/** Items in the gift (quantities count). */
export function count(p) { return (p.items || []).reduce((a, i) => a + (i.quantity || 1), 0); }
/** "3 件" / "3 items"; null for one item. */
export function countChip(p, lang = getLang()) {
  const n = count(p);
  return n <= 1 ? null : zh(lang) ? n + ' 件' : n + ' items';
}
export function note(lang = getLang()) { return zh(lang) ? 'AI 估價' : 'AI estimate'; }
/** List rows: {kind: item|more|unpriced|total, text, price}. At most `max` items, then "+N", then the unpriced line,
 *  then the total (only with several entries or unpriced ones). */
export function lines(p, lang = getLang(), max = 6) {
  const items = p.items || [];
  const out = [];
  const shown = items.length > max ? Math.max(0, max) : items.length;
  for (const i of items.slice(0, shown)) {
    const name = (zh(lang) ? i.nameZh : i.nameEn) + (i.quantity > 1 ? ' ×' + i.quantity : '');
    out.push({ kind: 'item', text: name, price: range(i.low, i.high) });
  }
  const more = items.length - shown;
  if (more > 0) out.push({ kind: 'more', text: zh(lang) ? `+${more} 項` : `+${more} more`, price: '' });
  if (p.unpriced > 0) out.push({ kind: 'unpriced', text: zh(lang) ? `+${p.unpriced} 項未估價` : `+${p.unpriced} not priced`, price: '' });
  if (items.length > 1 || p.unpriced > 0) out.push({ kind: 'total', text: zh(lang) ? '合計' : 'Total', price: total(p, lang) });
  return out;
}

/** What a gift shows: 'ready' (with a price), 'pending', or null (nothing: none, failed, hidden, prices off). */
export function priceState(g) {
  if (!g || g.priceHidden) return null;
  if (g.priceStatus === 'ready' && g.price && (g.price.items || []).length) return 'ready';
  if (g.priceStatus === 'pending') return 'pending';
  return null;
}

/** The ticket on a gallery tile's photo (null when nothing to show). */
export function priceTag(g, lang = getLang()) {
  const st = priceState(g);
  if (st === 'pending') return h('span.price-tag.pending', { 'aria-hidden': 'true' }, zh(lang) ? '估價中…' : 'pricing…');
  if (st !== 'ready') return null;
  const chip = countChip(g.price, lang);
  return h('span.price-tag', { title: note(lang) }, h('b', total(g.price, lang)), chip && h('i.price-chip', chip));
}

/** The receipt in the viewer (null when there is no estimate to show). */
export function priceReceipt(g, lang = getLang()) {
  if (priceState(g) !== 'ready') return null;
  return h('div.price-receipt',
    lines(g.price, lang, 6).map((l) => h('div.pr-row.' + l.kind, h('span.pr-name', l.text), l.price && h('b.pr-price', l.price))),
    h('p.pr-note', h('i.pr-spark'), note(lang)));
}
