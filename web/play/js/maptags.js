// Party Elephant phone page: player tags (no DOM: runs under node for the parity test). A JavaScript port of MapTags.cs
// (src/PartyElephant.Core/Players): one Chinese character from a Chinese name, last character first (小明 → 明), or two capital
// letters from a Latin name (initials when there are two words, else the first letter and a later one; accented letters count as their
// plain letter, ß æ ø ł đ œ þ fold, camelCase splits words); every tag in the field is unique, the names with the fewest options choose
// first, a name whose first choices are taken falls back to its other characters / letter pairs, and a name with nothing usable gets
// its seat number. The tag stands inside the player's slot marker on the TV and the phones, so both must agree: change both, and the
// golden cases in web/test/maptags-vectors.json (checked by MapTagsTests.cs and web/test/maptags-test.mjs).

/** MapTags.IsCjk: one UTF-16 code unit in CJK Extension A + Unified Ideographs, or the Compatibility Ideographs. */
export const isCjk = (code) => (code >= 0x3400 && code <= 0x9FFF) || (code >= 0xF900 && code <= 0xFAFF);

/** MapTags.Fold: letters that do not decompose under NFKD, folded to plain ones (change both). */
const MARK = /^\p{M}$/u;     // combining marks: Mn, Mc, Me (C#: NonSpacingMark, SpacingCombiningMark, EnclosingMark)
const FOLD = { 'ß': 'ss', 'ẞ': 'SS', 'æ': 'ae', 'Æ': 'AE', 'ø': 'o', 'Ø': 'O', 'ł': 'l', 'Ł': 'L', 'đ': 'd', 'Đ': 'D', 'œ': 'oe', 'Œ': 'OE', 'þ': 'th', 'Þ': 'TH' };

/** MapTags.LatinWords: decomposed (NFKD), combining marks dropped, the non-decomposing letters folded, and a space before a capital that
 *  follows a lowercase letter (camelCase: MotorMo → Motor Mo; a run of capitals stays one word). Case is kept. */
export function latinWords(name) {
  let s = '';
  const d = String(name).normalize('NFKD');
  for (let i = 0; i < d.length; i++) {          // per UTF-16 code unit, like the C# chars (a surrogate half is not a mark)
    const ch = d[i];
    if (!MARK.test(ch)) s += FOLD[ch] ?? ch;
  }
  return s.replace(/([a-z])(?=[A-Z])/g, '$1 ');
}

/** MapTags.Candidates: the tags a name could have, best first. Latin words: see latinWords; anything that is not A-Z splits words. */
export function candidates(name) {
  name = name == null ? '' : String(name);
  const cjk = [];
  for (let i = 0; i < name.length; i++) { const c = name.charCodeAt(i); if (isCjk(c)) cjk.push(name[i]); }
  if (cjk.length) {
    const out = [];
    for (let i = cjk.length - 1; i >= 0; i--) if (!out.includes(cjk[i])) out.push(cjk[i]);   // the last characters (the given name) first
    return out;
  }
  const words = latinWords(name).split(/[^A-Za-z]+/).filter((w) => w.length > 0).map((w) => w.toUpperCase());
  if (!words.length) return [];
  const out = [], seen = new Set();
  const add = (s) => { if (!seen.has(s)) { seen.add(s); out.push(s); } };
  if (words.length > 1) add(words[0][0] + words[1][0]);
  const all = words.join('');
  if (all.length === 1) { add(all); return out; }
  for (let j = 1; j < all.length; j++) add(all[0] + all[j]);
  for (let a = 1; a < all.length; a++) for (let b = a + 1; b < all.length; b++) add(all[a] + all[b]);
  return out;
}

/** MapTags.Build: tags for `names` (index = the same driver); `seats` gives each driver's 1-based fallback number. */
export function buildTags(names, seats = null) {
  const tags = new Array(names.length), used = new Set();
  const cands = names.map((n) => candidates(n ?? ''));
  // names with fewer options choose first so a short name is not starved by a long one
  const order = names.map((_, i) => i).sort((a, b) => cands[a].length - cands[b].length || a - b);
  for (const i of order) {
    let t = cands[i].find((c) => !used.has(c));
    if (t === undefined) {
      let n = seats && i < seats.length ? seats[i] : i + 1;
      t = String(n);
      while (used.has(t)) t = String(++n);
    }
    used.add(t);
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
