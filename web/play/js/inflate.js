// Party Elephant phone page: zlib inflate for the Sizzle 3D assets (sizzle3d/*.bin are zlib streams). Uses the
// browser's DecompressionStream when it has one (Chrome 80+, Safari 16.4+, Firefox 113+), else this small decoder
// (RFC 1950/1951, after Mark Adler's puff.c: canonical Huffman decoded bit by bit — plenty fast for ~100 KB).

const LBASE = [3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258];
const LEXT = [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0];
const DBASE = [1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577];
const DEXT = [0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13];
const CLORDER = [16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15];

function table(lengths, n) {
  const counts = new Uint16Array(16), offs = new Uint16Array(16), syms = new Uint16Array(n);
  for (let i = 0; i < n; i++) counts[lengths[i]]++;
  counts[0] = 0;
  for (let i = 1; i < 16; i++) offs[i] = offs[i - 1] + counts[i - 1];
  for (let i = 0; i < n; i++) if (lengths[i]) syms[offs[lengths[i]]++] = i;
  return { counts, syms };
}

/** Inflates a zlib stream (2-byte header, deflate data; the Adler-32 trailer is not checked). */
export function inflateSync(src) {
  let pos = 2, bitbuf = 0, bitcnt = 0, op = 0;
  let out = new Uint8Array(Math.max(1024, src.length * 4));
  const room = (n) => { if (op + n > out.length) { const o = new Uint8Array(Math.max(out.length * 2, op + n)); o.set(out); out = o; } };
  const bits = (n) => {
    while (bitcnt < n) { if (pos >= src.length) throw new Error('inflate: truncated'); bitbuf |= src[pos++] << bitcnt; bitcnt += 8; }
    const v = bitbuf & ((1 << n) - 1);
    bitbuf >>>= n; bitcnt -= n;
    return v;
  };
  const decode = (t) => {
    let code = 0, first = 0, index = 0;
    for (let len = 1; len < 16; len++) {
      code |= bits(1);
      const count = t.counts[len];
      if (code - count < first) return t.syms[index + (code - first)];
      index += count; first += count; first <<= 1; code <<= 1;
    }
    throw new Error('inflate: bad code');
  };
  let last;
  do {
    last = bits(1);
    const type = bits(2);
    if (type === 0) {
      bitbuf = 0; bitcnt = 0;
      const len = src[pos] | (src[pos + 1] << 8);
      pos += 4;
      room(len); out.set(src.subarray(pos, pos + len), op); op += len; pos += len;
      continue;
    }
    let lt, dt;
    if (type === 1) {
      const l = new Uint8Array(288);
      l.fill(8, 0, 144); l.fill(9, 144, 256); l.fill(7, 256, 280); l.fill(8, 280, 288);
      lt = table(l, 288);
      dt = table(new Uint8Array(30).fill(5), 30);
    } else if (type === 2) {
      const nlen = bits(5) + 257, ndist = bits(5) + 1, ncode = bits(4) + 4;
      const cl = new Uint8Array(19);
      for (let i = 0; i < ncode; i++) cl[CLORDER[i]] = bits(3);
      const ct = table(cl, 19);
      const lens = new Uint8Array(nlen + ndist);
      for (let i = 0; i < nlen + ndist;) {
        const sym = decode(ct);
        if (sym < 16) { lens[i++] = sym; continue; }
        let rep = 0, val = 0;
        if (sym === 16) { if (!i) throw new Error('inflate: bad repeat'); val = lens[i - 1]; rep = 3 + bits(2); }
        else if (sym === 17) rep = 3 + bits(3);
        else rep = 11 + bits(7);
        while (rep-- > 0) lens[i++] = val;
      }
      lt = table(lens.subarray(0, nlen), nlen);
      dt = table(lens.subarray(nlen), ndist);
    } else throw new Error('inflate: bad block');
    for (;;) {
      let sym = decode(lt);
      if (sym < 256) { room(1); out[op++] = sym; continue; }
      if (sym === 256) break;
      sym -= 257;
      const len = LBASE[sym] + bits(LEXT[sym]);
      const ds = decode(dt);
      const dist = DBASE[ds] + bits(DEXT[ds]);
      room(len);
      for (let i = 0; i < len; i++, op++) out[op] = out[op - dist];
    }
  } while (!last);
  return out.subarray(0, op);
}

/** Inflates a zlib stream: the browser's DecompressionStream when available, else inflateSync. */
export async function inflate(buf) {
  const bytes = buf instanceof Uint8Array ? buf : new Uint8Array(buf);
  if (typeof DecompressionStream === 'function' && !globalThis.__peNoDS) {
    try {
      const s = new Blob([bytes]).stream().pipeThrough(new DecompressionStream('deflate'));
      return new Uint8Array(await new Response(s).arrayBuffer());
    } catch { /* fall through */ }
  }
  return inflateSync(bytes);
}
