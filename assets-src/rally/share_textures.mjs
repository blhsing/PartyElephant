// node share_textures.mjs [srcDir=_build] [dstDir=../../game/assets/minigames/rally] [--new-only]
// Rewrites each GLB so its images are NOT embedded: every unique image (by content hash) is written once to <dst>/textures/lib/
// and referenced by relative URI ("textures/lib/<name>_<hash>.jpg"). Geometry, materials and animation are untouched.
import fs from "node:fs"; import path from "node:path"; import crypto from "node:crypto";
const args = process.argv.slice(2).filter((a) => !a.startsWith("--"));
const here = import.meta.dirname;
const src = path.resolve(args[0] ?? path.join(here, "_build"));
const dst = path.resolve(args[1] ?? path.join(here, "../../game/assets/minigames/rally"));
const newOnly = process.argv.includes("--new-only");
const lib = path.join(dst, "textures", "lib"); fs.mkdirSync(lib, { recursive: true });
let embedded = 0, written = 0, count = 0, outBytes = 0;
const seen = new Set();
for (const f of fs.readdirSync(src).filter((x) => x.endsWith(".glb")).sort()) {
  if (newOnly && !f.startsWith("wk_")) continue;
  const b = fs.readFileSync(path.join(src, f));
  const jl = b.readUInt32LE(12); const j = JSON.parse(b.subarray(20, 20 + jl).toString("utf8"));
  const bo = 20 + jl + (4 - (jl % 4)) % 4; const binLen = b.readUInt32LE(bo); const bin = b.subarray(bo + 8, bo + 8 + binLen);
  const drop = new Set();
  for (const im of j.images ?? []) {
    if (im.bufferView === undefined) continue;
    const bv = j.bufferViews[im.bufferView]; const data = bin.subarray(bv.byteOffset ?? 0, (bv.byteOffset ?? 0) + bv.byteLength);
    embedded += data.length;
    const ext = im.mimeType === "image/png" ? "png" : "jpg";
    const h = crypto.createHash("sha1").update(data).digest("hex").slice(0, 8);
    const nm = `${(im.name || "img").replace(/[^A-Za-z0-9_]/g, "_")}_${h}.${ext}`;
    if (!seen.has(nm)) { seen.add(nm); const p = path.join(lib, nm); if (!fs.existsSync(p)) { fs.writeFileSync(p, data); written++; } }
    drop.add(im.bufferView); im.uri = "textures/lib/" + nm; delete im.bufferView;
  }
  // repack the binary chunk without the image views
  const map = new Map(); const nbv = []; const parts = []; let off = 0;
  j.bufferViews.forEach((bv, i) => {
    if (drop.has(i)) return;
    const d = bin.subarray(bv.byteOffset ?? 0, (bv.byteOffset ?? 0) + bv.byteLength);
    const pad = (4 - (off % 4)) % 4; if (pad) { parts.push(Buffer.alloc(pad)); off += pad; }
    map.set(i, nbv.length); nbv.push({ ...bv, byteOffset: off }); parts.push(d); off += d.length;
  });
  const fix = (o) => { if (o && o.bufferView !== undefined) o.bufferView = map.get(o.bufferView); };
  for (const a of j.accessors ?? []) { fix(a); if (a.sparse) { fix(a.sparse.indices); fix(a.sparse.values); } }
  j.bufferViews = nbv;
  const tail = (4 - (off % 4)) % 4; if (tail) parts.push(Buffer.alloc(tail)); off += tail;
  j.buffers = [{ byteLength: off }];
  let js = Buffer.from(JSON.stringify(j), "utf8"); const jp = (4 - (js.length % 4)) % 4; js = Buffer.concat([js, Buffer.alloc(jp, 0x20)]);
  const binb = Buffer.concat(parts);
  const hdr = Buffer.alloc(12); hdr.write("glTF", 0); hdr.writeUInt32LE(2, 4); hdr.writeUInt32LE(12 + 8 + js.length + 8 + binb.length, 8);
  const jh = Buffer.alloc(8); jh.writeUInt32LE(js.length, 0); jh.write("JSON", 4);
  const bh = Buffer.alloc(8); bh.writeUInt32LE(binb.length, 0); bh.write("BIN\0", 4);
  const out = Buffer.concat([hdr, jh, js, bh, binb]); fs.writeFileSync(path.join(dst, f), out); outBytes += out.length; count++;
}
const mb = (n) => (n / 1048576).toFixed(1);
console.log(`${count} GLBs (${mb(outBytes)} MB geometry), embedded images before ${mb(embedded)} MB, unique images written ${written} (lib total ${seen.size})`);
