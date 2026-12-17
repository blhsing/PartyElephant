// The phone's AI gift price (web/play/js/price.js), headless: plain node with a fake DOM, no browser.
//   - wording mirrors Core GiftPricing (C#): exact figures with thousands separators, one price when low == high, 約 / ≈, "≥" low end
//     only when items are unpriced, the count chip counts quantities;
//   - the gallery tile ticket: total + chip, "pricing…" while pending, nothing when failed / hidden / off / nothing recognised;
//   - the viewer receipt: up to 6 items then "+N", the unpriced line, the total (only with several entries), the AI note;
//   - no sound or vibration calls in price.js.
//   node web/test/price-test.mjs        (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
import fs from 'node:fs';

const stub = () => new Proxy(function () { }, {
  get: (t, k) => (k === Symbol.toPrimitive ? () => '' : k === 'then' ? undefined : k in t ? t[k] : stub()),
  apply: () => stub(), construct: () => stub(),
});
globalThis.Node = function Node() { };
function el(tag) {
  const e = {
    tagName: String(tag).toUpperCase(), children: [], attrs: {}, style: { setProperty() { } }, dataset: {}, className: '', hidden: false, isConnected: true, textContent: '',
    classList: { add: (...c) => { const s = new Set(e.className.split(' ').filter(Boolean)); c.forEach((x) => s.add(x)); e.className = [...s].join(' '); }, remove: (...c) => { e.className = e.className.split(' ').filter((x) => !c.includes(x)).join(' '); }, contains: (c) => e.className.split(' ').includes(c), toggle() { } },
    setAttribute(k, v) { e.attrs[k] = v; }, getAttribute(k) { return e.attrs[k]; }, removeAttribute(k) { delete e.attrs[k]; },
    addEventListener() { }, append(...k) { e.children.push(...k); }, replaceChildren(...k) { e.children = k; }, remove() { }, querySelector: () => null, querySelectorAll: () => [],
    get offsetWidth() { return 1; },
  };
  return Object.setPrototypeOf(e, globalThis.Node.prototype);
}
const doc = Object.assign(stub(), {
  hidden: false, visibilityState: 'visible', body: el('body'), documentElement: el('html'),
  createElement: el, createTextNode: (s) => ({ text: String(s) }),
  addEventListener() { }, removeEventListener() { }, getElementById: () => null, querySelector: () => null, querySelectorAll: () => [],
});
const mem = new Map();
Object.assign(globalThis, {
  window: globalThis, document: doc,
  location: { search: '', hash: '', href: 'http://127.0.0.1:47801/', pathname: '/', origin: 'http://127.0.0.1:47801', host: '127.0.0.1:47801', hostname: '127.0.0.1', port: '47801', protocol: 'http:' },
  localStorage: { getItem: (k) => mem.get(k) ?? null, setItem: (k, v) => mem.set(k, String(v)), removeItem: (k) => mem.delete(k) },
  history: stub(), matchMedia: () => ({ matches: false, addEventListener() { }, addListener() { } }),
  addEventListener() { }, removeEventListener() { },
});
Object.defineProperty(globalThis, 'navigator', { value: { userAgent: 'Mozilla/5.0 (Linux; Android 14) Mobile', language: 'zh-TW', languages: ['zh-TW'], maxTouchPoints: 5, vibrate: () => true, platform: 'Linux' }, configurable: true });

const P = await import('../play/js/price.js');

let passed = 0, failed = 0;
function check(name, cond, detail = '') {
  if (cond) passed++; else { failed++; console.log('FAIL', name, detail); }
}
const eq = (name, a, b) => check(name, JSON.stringify(a) === JSON.stringify(b), `got ${JSON.stringify(a)} want ${JSON.stringify(b)}`);
/** All text of a fake element tree, in order. */
const text = (n) => n == null || n === false ? '' : typeof n === 'string' ? n : n.text !== undefined ? n.text : (n.textContent || '') + (n.children || []).map(text).join('');
const find = (n, cls, out = []) => { if (n && n.className !== undefined) { if (n.className.split(' ').includes(cls)) out.push(n); (n.children || []).forEach((c) => find(c, cls, out)); } return out; };

const three = { items: [{ nameZh: '馬克杯', nameEn: 'Mug', quantity: 1, low: 350, high: 590 }, { nameZh: '濾掛咖啡 10 入', nameEn: 'Drip coffee, 10 bags', quantity: 1, low: 199, high: 299 }, { nameZh: '聖誕襪', nameEn: 'Christmas socks', quantity: 2, low: 120, high: 120 }], totalLow: 789, totalHigh: 1129, unpriced: 0 };
const gift = (over) => ({ giftId: 'g-1', number: 1, priceStatus: 'ready', price: three, priceHidden: false, ...over });

// ---- wording (same vectors as CoreGiftPriceTests)
eq('money', [P.money(0), P.money(999), P.money(1000), P.money(1234567)], ['0', '999', '1,000', '1,234,567']);
eq('range', [P.range(400, 600), P.range(1280, 1280)], ['NT$400–600', 'NT$1,280']);
eq('total zh', P.total(three, 'zh-TW'), '約 NT$789–1,129');
eq('total en', P.total(three, 'en'), '≈ NT$789–1,129');
eq('total single', P.total({ items: [three.items[0]], totalLow: 450, totalHigh: 450, unpriced: 0 }, 'en'), '≈ NT$450');
eq('total unpriced', P.total({ ...three, unpriced: 2 }, 'zh-TW'), '≥ NT$789');
eq('count chip', [P.countChip(three, 'zh-TW'), P.countChip(three, 'en'), P.countChip({ items: [three.items[0]] }, 'en')], ['4 件', '4 items', null]);
eq('note', [P.note('zh-TW'), P.note('en')], ['AI 估價', 'AI estimate']);

// ---- tile ticket
const tag = P.priceTag(gift(), 'zh-TW');
check('tile: ticket', tag && tag.className.includes('price-tag') && !tag.className.includes('pending'));
eq('tile: total + chip', text(tag), '約 NT$789–1,1294 件');
eq('tile: chip element', find(tag, 'price-chip').map(text), ['4 件']);
const pend = P.priceTag(gift({ priceStatus: 'pending', price: null }), 'en');
check('tile: pending shimmer', pend && pend.className.includes('pending') && text(pend) === 'pricing…', text(pend));
for (const [why, g] of [['failed', gift({ priceStatus: 'failed', price: null })], ['hidden', gift({ priceHidden: true, price: null })], ['off', gift({ priceStatus: 'none', price: null })], ['empty', gift({ price: null })], ['no items', gift({ price: { ...three, items: [] } })]])
  check('tile: nothing when ' + why, P.priceTag(g, 'en') === null);
check('tile: single item has no chip', find(P.priceTag(gift({ price: { items: [three.items[0]], totalLow: 350, totalHigh: 590, unpriced: 0 } }), 'en'), 'price-chip').length === 0);

// ---- viewer receipt
const many = { items: Array.from({ length: 8 }, (_, i) => ({ nameZh: '物' + (i + 1), nameEn: 'Thing ' + (i + 1), quantity: i === 1 ? 3 : 1, low: 100 * (i + 1), high: 100 * (i + 1) + 50 })), totalLow: 1, totalHigh: 2, unpriced: 2 };
const rows = P.lines(many, 'en', 6);
eq('receipt: kinds', rows.map((r) => r.kind), ['item', 'item', 'item', 'item', 'item', 'item', 'more', 'unpriced', 'total']);
eq('receipt: multipack', rows[1].text, 'Thing 2 ×3');
eq('receipt: +N', rows[6].text, '+2 more');
eq('receipt: unpriced', rows[7].text, '+2 not priced');
eq('receipt: total', [rows[8].text, rows[8].price], ['Total', '≥ NT$1']);
eq('receipt: zh one language only', P.lines(three, 'zh-TW', 6).map((r) => r.text), ['馬克杯', '濾掛咖啡 10 入', '聖誕襪 ×2', '合計']);
eq('receipt: single item, no total', P.lines({ items: [three.items[0]], totalLow: 350, totalHigh: 590, unpriced: 0 }, 'en', 6), [{ kind: 'item', text: 'Mug', price: 'NT$350–590' }]);
const rc = P.priceReceipt(gift(), 'en');
check('receipt: element', rc && rc.className.includes('price-receipt'));
eq('receipt: rows', find(rc, 'pr-row').length, 4);
eq('receipt: note', find(rc, 'pr-note').map(text), ['AI estimate']);
check('receipt: none when pending', P.priceReceipt(gift({ priceStatus: 'pending', price: null }), 'en') === null);
check('receipt: none when hidden', P.priceReceipt(gift({ priceHidden: true }), 'en') === null);

// ---- no phone sounds (only Sizzle Cube may play sounds; docs/GIFT_PRICE_PLAN.md §4)
const src = fs.readFileSync(new URL('../play/js/price.js', import.meta.url), 'utf8');
check('no sound or vibration in price.js', !/\b(play|vibrate)\s*\(|fx\.js/.test(src));

console.log(`price: ${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
