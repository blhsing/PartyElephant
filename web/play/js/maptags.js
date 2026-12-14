// Party Elephant phone page: player tags (no DOM: runs under node for the parity test). A JavaScript port of MapTags.cs
// (src/PartyElephant.Core/Players): the tag inside every player badge, unique in the game. A name's candidates, best first:
//   1. single glyphs: Chinese characters, other wide characters (kana, Hangul, full-width symbols) and emoji, each a whole grapheme cluster
//      (ZWJ sequences, skin tones, keycaps, flags), the last in the name first (小明 → 明, 小明🐘 → 🐘); a name with any offers nothing else
//   2. two characters from its words: runs of letters (any script) or digits after NFKD, marks dropped, ß æ ø ł đ œ þ folded; words also
//      break at camelCase and between letters and digits (José → JO, MotorMo → MM, Bot 12 → B1, R2D2 → R2, Иван → ИВ)
//   3. printable symbols the TV draws, the same pairs ("!?" → !?, "..." → ..)
//   4. the seat number (nothing printable, or every candidate taken)
// Uniqueness ignores skin tones and variation selectors (👍🏻 = 👍🏿). The TV and the phones must agree: change both, and the golden cases
// in web/test/maptags-vectors.json (checked by MapTagsTests.cs and web/test/maptags-test.mjs).

/** MapTags.IsCjk: one UTF-16 code unit in CJK Extension A + Unified Ideographs, or the Compatibility Ideographs. */
export const isCjk = (code) => (code >= 0x3400 && code <= 0x9FFF) || (code >= 0xF900 && code <= 0xFAFF);

/** NameRules.IsWide (src/PartyElephant.Core/Players/NameRules.cs): East-Asian wide / full-width characters and emoji. */
export const isWide = (cp) => (cp >= 0x1100 && cp <= 0x115F) || (cp >= 0x2600 && cp <= 0x27BF) || (cp >= 0x2E80 && cp <= 0x303E)
  || (cp >= 0x3041 && cp <= 0x33FF) || (cp >= 0x3400 && cp <= 0x4DBF) || (cp >= 0x4E00 && cp <= 0x9FFF) || (cp >= 0xA000 && cp <= 0xA4CF)
  || (cp >= 0xAC00 && cp <= 0xD7A3) || (cp >= 0xF900 && cp <= 0xFAFF) || (cp >= 0xFE30 && cp <= 0xFE4F) || (cp >= 0xFF00 && cp <= 0xFF60)
  || (cp >= 0xFFE0 && cp <= 0xFFE6) || (cp >= 0x1F000 && cp <= 0x1FAFF) || (cp >= 0x20000 && cp <= 0x3FFFD);

const cps = (s) => Array.from(s, (c) => c.codePointAt(0));

/** MapTags.Key: what uniqueness compares (no skin-tone modifiers, no variation selectors). */
export const tagKey = (tag) => Array.from(tag).filter((c) => { const v = c.codePointAt(0); return !((v >= 0x1F3FB && v <= 0x1F3FF) || v === 0xFE0E || v === 0xFE0F); }).join('');

/** MapTags.IsGlyph: a grapheme cluster that is one glyph (wide after NFKC, an emoji presentation selector or a keycap). */
export function isGlyph(cluster) {
  if (cps(cluster).some((v) => v === 0xFE0F || v === 0x20E3)) return true;
  return cps(cluster.normalize('NFKC')).some(isWide);
}

/** MapTags.IsEmoji: a tag drawn as an emoji (own colours, no outline). */
export const isEmoji = (tag) => cps(tag).some((v) => v === 0xFE0F || v === 0x20E3 || v === 0x200D || (v >= 0x2600 && v <= 0x27BF) || (v >= 0x1F000 && v <= 0x1FAFF));

/** MapTags.SymbolTable: hex ranges of the symbols both TV fonts carry (the same string: change both). */
export const SYMBOL_TABLE =
  '21-2f 3a-40 5b-60 7b-7e a1-a9 ab-ac ae-b4 b6-b9 bb-bf d7 f7 2d8-2dd 5be 5f3-5f4 e3f 2010 2012-2015 ' +
  '2018-201a 201c-201e 2020-2022 2025-2027 2030 2032-2033 2035 2039-203c 2044 2047-2049 2070 2074-207a ' +
  '2080-2089 20a1 20a3-20a4 20a6-20a7 20a9-20ad 20b1-20b2 20b4-20b5 20b9-20ba 20bc-20bd 20bf 2103 2109 ' +
  '2116 2121-2122 212e 2153-2154 215b-215e 2160-216b 2170-2179 2190-2199 21d2 21d4 2200 2202-2203 ' +
  '2205-2208 220b 220f 2211-2212 2215 2219-221a 221d-2220 2223 2225 2227-222c 222e 2234-2235 223d 2248 ' +
  '2252 2260-2261 2264-2267 226a-226b 2282-2283 2286-2287 2295 2299 22a5 22bf 22ee-22ef 2303 2312 ' +
  '2460-2487 249c-24ea 2500-2503 250c 250f-2510 2513-2514 2517-2518 251b-251d 2520 2523-2525 2528 ' +
  '252b-252c 252f-2530 2533-2534 2537-2538 253b-253c 253f 2542 254b 2550-2551 2554 2557 255a 255d-255e ' +
  '2560-2561 2563 2566 2569-256a 256c-2574 2581-258f 2594-2595 25a0-25a1 25b2-25b3 25bc-25bd 25c6-25c7 ' +
  '25ca-25cc 25ce-25cf 25e2-25e5 25ef';
const SYMBOLS = SYMBOL_TABLE.split(' ').map((r) => { const [a, b] = r.split('-').map((x) => parseInt(x, 16)); return [a, b ?? a]; });
/** MapTags.DrawableSymbol: a punctuation mark or symbol the TV fonts draw. */
export const drawableSymbol = (v) => SYMBOLS.some(([a, b]) => v >= a && v <= b);

/** MapTags.Fold: letters that do not decompose under NFKD, folded to plain ones (change both). */
const FOLD = { 'ß': 'ss', 'ẞ': 'SS', 'æ': 'ae', 'Æ': 'AE', 'ø': 'o', 'Ø': 'O', 'ł': 'l', 'Ł': 'L', 'đ': 'd', 'Đ': 'D', 'œ': 'oe', 'Œ': 'OE', 'þ': 'th', 'Þ': 'TH' };
const MARK = /^\p{M}$/u, LETTER_DIGIT = /^[\p{L}\p{Nd}]$/u, DIGIT = /^\p{Nd}$/u, LOWER = /^\p{Ll}$/u, UPPER = /^\p{Lu}$/u;
const UNPRINTABLE = /^[\p{Cc}\p{Cf}\p{Cn}\p{Co}\p{Cs}\p{Zs}\p{Zl}\p{Zp}\p{M}\s]$/u;
/** Grapheme clusters (code points where Intl.Segmenter is missing). */
const SEG = typeof Intl !== 'undefined' && Intl.Segmenter ? new Intl.Segmenter('en', { granularity: 'grapheme' }) : null;
export const clusters = (s) => (SEG ? Array.from(SEG.segment(s), (x) => x.segment) : Array.from(s));
/** Rune.ToUpperInvariant: simple (one-to-one) upper case. */
const upper1 = (c) => { const u = c.toUpperCase(); return Array.from(u).length === 1 ? u : c; };

/** MapTags.Plain: NFKD, combining marks dropped, the non-decomposing letters folded; one entry per code point. */
export function plain(name) {
  const o = [];
  for (const c of String(name).normalize('NFKD')) { if (MARK.test(c)) continue; const f = FOLD[c]; if (f) o.push(...f); else o.push(c); }
  return o;
}

/** MapTags.Words: runs of letters or digits (upper-cased), broken by anything else, camelCase and letter/digit boundaries. */
export function words(name) {
  const out = []; let w = '', prev = '', inWord = false;
  for (const c of plain(name)) {
    if (!LETTER_DIGIT.test(c)) { if (inWord) out.push(w); w = ''; inWord = false; continue; }
    if (inWord && ((LOWER.test(prev) && UPPER.test(c)) || DIGIT.test(prev) !== DIGIT.test(c))) { out.push(w); w = ''; }
    w += upper1(c); prev = c; inWord = true;
  }
  if (inWord) out.push(w);
  return out;
}

function pairs(all, seen, out) {
  const add = (s) => { if (!seen.has(s)) { seen.add(s); out.push(s); } };
  if (all.length === 1) { add(all[0]); return out; }
  for (let j = 1; j < all.length; j++) add(all[0] + all[j]);
  for (let a = 1; a < all.length; a++) for (let b = a + 1; b < all.length; b++) add(all[a] + all[b]);
  return out;
}

/** MapTags.Candidates: the tags a name could have, best first. */
export function candidates(name) {
  name = name == null ? '' : String(name);
  const glyphs = clusters(name).filter(isGlyph);
  if (glyphs.length) {
    const out = [], keys = new Set();
    for (let i = glyphs.length - 1; i >= 0; i--) { const k = tagKey(glyphs[i]); if (!keys.has(k)) { keys.add(k); out.push(glyphs[i]); } }
    return out;
  }
  const seen = new Set(), out = [];
  const ws = words(name);
  if (ws.length) {
    const first = (w) => Array.from(w)[0];
    if (ws.length > 1) { const s = first(ws[0]) + first(ws[1]); seen.add(s); out.push(s); }
    return pairs(Array.from(ws.join('')), seen, out);
  }
  const syms = plain(name).filter((c) => !UNPRINTABLE.test(c) && drawableSymbol(c.codePointAt(0)));
  return syms.length ? pairs(syms, seen, out) : out;
}

/** MapTags.Build: tags for `names` (index = the same driver); `seats` gives each driver's 1-based fallback number. */
export function buildTags(names, seats = null) {
  const tags = new Array(names.length), used = new Set();
  const cands = names.map((n) => candidates(n ?? ''));
  // names with fewer options choose first so a short name is not starved by a long one
  const order = names.map((_, i) => i).sort((a, b) => cands[a].length - cands[b].length || a - b);
  for (const i of order) {
    let t = cands[i].find((c) => !used.has(tagKey(c)));
    if (t === undefined) {
      let n = seats && i < seats.length ? seats[i] : i + 1;
      t = String(n);
      while (used.has(t)) t = String(++n);
    }
    used.add(tagKey(t));
    tags[i] = t;
  }
  return tags;
}

/** MapTags.ForSeats: [{seat (0-based), name}] → Map seat → tag (built in seat order, seat + 1 as the fallback number). */
export function tagsForSeats(field) {
  const seen = new Set(), f = [];
  for (const x of field) if (!seen.has(x.seat)) { seen.add(x.seat); f.push(x); }
  f.sort((a, b) => a.seat - b.seat);
  const t = buildTags(f.map((x) => x.name ?? ''), f.map((x) => x.seat + 1));
  const m = new Map();
  f.forEach((x, i) => m.set(x.seat, t[i]));
  return m;
}

/** MapTags.ForPlayers: the session's registered players (any order) → Map seat (0-based) → tag. A player's seat is its `slot`, else its
 *  position in join order (the same rule as store.js slotOf and the TV's Players.Slots). */
export function tagsForPlayers(players) {
  const list = [...players].sort((a, b) => (a.joinSeq ?? 0) - (b.joinSeq ?? 0));
  return tagsForSeats(list.map((p, i) => ({ seat: Number.isInteger(p.slot) && p.slot >= 0 ? p.slot : i, name: p.name ?? '' })));
}
