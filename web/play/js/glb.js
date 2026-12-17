// Party Elephant phone page: glTF 2.0 binary (.glb) loader and PBR renderer for the plain-WebGL views (gl3d.js; no library). WebGL2 only:
// the "full models" mode (gpucaps.js) is never picked without it. Loads the same Blender models as the TV (game/assets/minigames/rally/*.glb,
// served under /models/, docs/PHONE_MODELS.md) with their external CC0 textures (textures/lib/*.jpg, shared and cached between models).
//
// Supported: triangle meshes (POSITION, NORMAL, TEXCOORD_0, TANGENT, COLOR_0, any index type, sparse accessors), the node hierarchy (TRS or
// matrix), PBR metallic-roughness materials (base colour, normal, metallic-roughness, occlusion and emissive textures, factors, alpha
// OPAQUE / MASK / BLEND, double sided), KHR_texture_transform (baked into the UVs), KHR_materials_emissive_strength, KHR_materials_clearcoat
// (factor only), node TRS animation clips (LINEAR, STEP, CUBICSPLINE; looped), skins posed once at load time (`skinPose: { clip, t }`: the vertices are
// skinned on the CPU to that frame of the clip and then baked like static geometry; the avatars' seated pose). Not supported: animated skins and
// morph targets (drawn in the bind pose),
// KTX2 / Basis textures (none of the game's models use them), cameras and lights.
//
// Draw cost: every primitive is baked at load time into the space of its "part" and merged per texture set across the whole model, so a car
// with 84 primitives and 34 materials, or the sleigh with its 80 animated legs, is one draw per texture set. Parts: the root (everything
// static), one per animated node (fly_loop legs: posed by the clip) and one per `split` node (kart wheels: geometry kept in the model's
// orientation around the node's origin so the caller can spin and steer it). Each vertex carries its part's index; the part matrices of a
// draw go into a small RGBA32F palette texture that the vertex shader reads (rigid skinning).
//
//   const r = glbRenderer(gl);                                   // one PBR program per context
//   const m = await loadGlb(gl, url, { split: ['Wheel_FL', ...], root: 'exhaust' });
//   r.begin({ VP, cam, sun, fog, fogR, amb, sky, ground });  r.draw(m, M, { tint, tint2, pattern, time, clip, pose }); r.end(prevProgram);
import { mIdent, mMul, mTRS, qSlerp, compile, sphereVisible } from './gl3d.js';

// ================================================================ small matrix helpers (column-major)
/** General 4x4 inverse (null when singular). */
export function mInvert(o, m) {
  const a00 = m[0], a01 = m[1], a02 = m[2], a03 = m[3], a10 = m[4], a11 = m[5], a12 = m[6], a13 = m[7];
  const a20 = m[8], a21 = m[9], a22 = m[10], a23 = m[11], a30 = m[12], a31 = m[13], a32 = m[14], a33 = m[15];
  const b00 = a00 * a11 - a01 * a10, b01 = a00 * a12 - a02 * a10, b02 = a00 * a13 - a03 * a10, b03 = a01 * a12 - a02 * a11;
  const b04 = a01 * a13 - a03 * a11, b05 = a02 * a13 - a03 * a12, b06 = a20 * a31 - a21 * a30, b07 = a20 * a32 - a22 * a30;
  const b08 = a20 * a33 - a23 * a30, b09 = a21 * a32 - a22 * a31, b10 = a21 * a33 - a23 * a31, b11 = a22 * a33 - a23 * a32;
  let det = b00 * b11 - b01 * b10 + b02 * b09 + b03 * b08 - b04 * b07 + b05 * b06;
  if (!det) return null;
  det = 1 / det;
  o[0] = (a11 * b11 - a12 * b10 + a13 * b09) * det; o[1] = (a02 * b10 - a01 * b11 - a03 * b09) * det;
  o[2] = (a31 * b05 - a32 * b04 + a33 * b03) * det; o[3] = (a22 * b04 - a21 * b05 - a23 * b03) * det;
  o[4] = (a12 * b08 - a10 * b11 - a13 * b07) * det; o[5] = (a00 * b11 - a02 * b08 + a03 * b07) * det;
  o[6] = (a32 * b02 - a30 * b05 - a33 * b01) * det; o[7] = (a20 * b05 - a22 * b02 + a23 * b01) * det;
  o[8] = (a10 * b10 - a11 * b08 + a13 * b06) * det; o[9] = (a01 * b08 - a00 * b10 - a03 * b06) * det;
  o[10] = (a30 * b04 - a31 * b02 + a33 * b00) * det; o[11] = (a21 * b02 - a20 * b04 - a23 * b00) * det;
  o[12] = (a11 * b07 - a10 * b09 - a12 * b06) * det; o[13] = (a00 * b09 - a01 * b07 + a02 * b06) * det;
  o[14] = (a31 * b01 - a30 * b03 - a32 * b00) * det; o[15] = (a20 * b03 - a21 * b01 + a22 * b00) * det;
  return o;
}
/** The normal matrix (inverse transpose of the upper 3x3) of a 4x4, into a mat3. */
export function mNormal(o, m) {
  const a00 = m[0], a01 = m[1], a02 = m[2], a10 = m[4], a11 = m[5], a12 = m[6], a20 = m[8], a21 = m[9], a22 = m[10];
  const b01 = a22 * a11 - a12 * a21, b11 = -a22 * a10 + a12 * a20, b21 = a21 * a10 - a11 * a20;
  let det = a00 * b01 + a01 * b11 + a02 * b21;
  det = det ? 1 / det : 0;
  o[0] = b01 * det; o[1] = (-a22 * a01 + a02 * a21) * det; o[2] = (a12 * a01 - a02 * a11) * det;
  o[3] = b11 * det; o[4] = (a22 * a00 - a02 * a20) * det; o[5] = (-a12 * a00 + a02 * a10) * det;
  o[6] = b21 * det; o[7] = (-a21 * a00 + a01 * a20) * det; o[8] = (a11 * a00 - a01 * a10) * det;
  // transpose (inverse -> inverse transpose)
  let t = o[1]; o[1] = o[3]; o[3] = t; t = o[2]; o[2] = o[6]; o[6] = t; t = o[5]; o[5] = o[7]; o[7] = t;
  return o;
}
const det3 = (m) => m[0] * (m[5] * m[10] - m[9] * m[6]) - m[4] * (m[1] * m[10] - m[9] * m[2]) + m[8] * (m[1] * m[6] - m[5] * m[2]);
export const mTranslate = (t) => { const o = mIdent(); o[12] = t[0]; o[13] = t[1]; o[14] = t[2]; return o; };
export const mRotY = (a) => { const o = mIdent(), c = Math.cos(a), s = Math.sin(a); o[0] = c; o[2] = -s; o[8] = s; o[10] = c; return o; };
const xform = (m, x, y, z) => [m[0] * x + m[4] * y + m[8] * z + m[12], m[1] * x + m[5] * y + m[9] * z + m[13], m[2] * x + m[6] * y + m[10] * z + m[14]];

// ================================================================ parsing
const CT = { 5120: Int8Array, 5121: Uint8Array, 5122: Int16Array, 5123: Uint16Array, 5125: Uint32Array, 5126: Float32Array };
const NC = { SCALAR: 1, VEC2: 2, VEC3: 3, VEC4: 4, MAT2: 4, MAT3: 9, MAT4: 16 };
const NORM = { 5120: 127, 5121: 255, 5122: 32767, 5123: 65535, 5125: 1, 5126: 1 };

export function parseGlb(buf) {
  const dv = new DataView(buf);
  if (dv.byteLength < 20 || dv.getUint32(0, true) !== 0x46546C67) throw new Error('not a glb');
  if (dv.getUint32(4, true) !== 2) throw new Error('glTF version ' + dv.getUint32(4, true));
  let off = 12, json = null, bin = null;
  while (off + 8 <= dv.byteLength) {
    const len = dv.getUint32(off, true), type = dv.getUint32(off + 4, true);
    if (type === 0x4E4F534A) json = JSON.parse(new TextDecoder().decode(new Uint8Array(buf, off + 8, len)));
    else if (type === 0x004E4942) bin = new Uint8Array(buf, off + 8, len);
    off += 8 + len;
  }
  if (!json) throw new Error('glb without JSON');
  return { json, bin };
}

/** Reads an accessor into a plain typed array (floats are de-normalised; `raw` keeps the integer type, for indices). */
export function readAccessor(j, bin, index, raw = false) {
  const a = j.accessors[index], n = NC[a.type], T = CT[a.componentType], count = a.count;
  const out = raw ? new T(count * n) : new Float32Array(count * n);
  if (a.bufferView != null) {
    const bv = j.bufferViews[a.bufferView], es = T.BYTES_PER_ELEMENT, stride = bv.byteStride || es * n;
    const base = bin.byteOffset + (bv.byteOffset || 0) + (a.byteOffset || 0);
    if (stride === es * n && base % es === 0) {
      const src = new T(bin.buffer, base, count * n);
      if (raw || T === Float32Array) out.set(src); else { const k = a.normalized ? 1 / NORM[a.componentType] : 1; for (let i = 0; i < src.length; i++) out[i] = src[i] * k; }
    } else {
      const dv = new DataView(bin.buffer, bin.byteOffset, bin.byteLength), rel = base - bin.byteOffset;
      const get = { 5120: 'getInt8', 5121: 'getUint8', 5122: 'getInt16', 5123: 'getUint16', 5125: 'getUint32', 5126: 'getFloat32' }[a.componentType];
      const k = !raw && a.normalized ? 1 / NORM[a.componentType] : 1;
      for (let i = 0; i < count; i++) for (let c = 0; c < n; c++) out[i * n + c] = dv[get](rel + i * stride + c * es, true) * k;
    }
  }
  if (a.sparse) {
    const s = a.sparse, iv = j.bufferViews[s.indices.bufferView], vv = j.bufferViews[s.values.bufferView];
    const IT = CT[s.indices.componentType];
    const idx = new IT(bin.buffer.slice(bin.byteOffset + (iv.byteOffset || 0) + (s.indices.byteOffset || 0), bin.byteOffset + (iv.byteOffset || 0) + (s.indices.byteOffset || 0) + s.count * IT.BYTES_PER_ELEMENT));
    const vals = new T(bin.buffer.slice(bin.byteOffset + (vv.byteOffset || 0) + (s.values.byteOffset || 0), bin.byteOffset + (vv.byteOffset || 0) + (s.values.byteOffset || 0) + s.count * n * T.BYTES_PER_ELEMENT));
    const k = !raw && a.normalized ? 1 / NORM[a.componentType] : 1;
    for (let i = 0; i < s.count; i++) for (let c = 0; c < n; c++) out[idx[i] * n + c] = vals[i * n + c] * k;
  }
  return out;
}

function localMatrix(n) {
  if (n.matrix) return Float32Array.from(n.matrix);
  return mTRS(new Float32Array(16), n.translation || [0, 0, 0], n.rotation || [0, 0, 0, 1], n.scale || [1, 1, 1]);
}

// ================================================================ textures (shared per context)
const texCaches = new WeakMap();           // gl -> key -> Promise<{ tex, w, h } | null>
const texReady = new WeakMap();            // gl -> key -> { tex, w, h }: the textures already on the GPU (uploadGlb takes them at once)
const uploadQueue = [];
let uploading = false;
/** Uploads run one per task, so the frame loop keeps running while a model's textures come in. */
function queueUpload(fn) {
  return new Promise((res, rej) => {
    uploadQueue.push(() => { try { res(fn()); } catch (e) { rej(e); } });
    if (!uploading) { uploading = true; pump(); }
  });
}
function pump() {
  const f = uploadQueue.shift();
  if (!f) { uploading = false; return; }
  f();
  setTimeout(pump, 0);
}
const stats = { bytes: 0, textures: 0, models: 0 };
/** Bytes fetched by the loader (glb files and images), for the download-size log. */
export const glbStats = stats;

async function fetchBytes(url) {
  const r = await fetch(url, { cache: 'default' });
  if (!r.ok) throw new Error(`${r.status} ${url}`);
  const b = await r.arrayBuffer();
  stats.bytes += b.byteLength;
  return b;
}

const mapOf = (wm, gl) => { let m = wm.get(gl); if (!m) wm.set(gl, m = new Map()); return m; };
/** A texture's cache key: its image (url, or the glb's own image), colour space, size cap and wrap modes. */
const texKey = (src, srgb, maxSize) => (src.url || src.key) + '|' + (srgb ? 's' : 'l') + '|' + (maxSize || 0) + '|' + (src.sampler ? [src.sampler.wrapS, src.sampler.wrapT].join(',') : '');
/** The decoded image of a texture source ({ url } or a glb's embedded { bytes, mime }), scaled down to maxSize px. */
async function decodeImage(src, maxSize) {
  const blob = src.url ? new Blob([await fetchBytes(src.url)]) : new Blob([src.bytes], { type: src.mime });
  let bmp = await createImageBitmap(blob, { premultiplyAlpha: 'none', colorSpaceConversion: 'none' });
  if (maxSize && Math.max(bmp.width, bmp.height) > maxSize) {
    const k = maxSize / Math.max(bmp.width, bmp.height);
    const small = await createImageBitmap(bmp, { resizeWidth: Math.max(1, Math.round(bmp.width * k)), resizeHeight: Math.max(1, Math.round(bmp.height * k)), resizeQuality: 'high', premultiplyAlpha: 'none', colorSpaceConversion: 'none' });
    bmp.close(); bmp = small;
  }
  return bmp;
}
/** Uploads a decoded image (sRGB for colour maps) with mipmaps; the bitmap stays open. */
function uploadTexture(gl, bmp, srgb, sampler) {
  const t = gl.createTexture();
  gl.bindTexture(gl.TEXTURE_2D, t);
  gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false);
  gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
  gl.texImage2D(gl.TEXTURE_2D, 0, srgb ? gl.SRGB8_ALPHA8 : gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, bmp);
  gl.generateMipmap(gl.TEXTURE_2D);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, sampler?.wrapS ?? gl.REPEAT);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, sampler?.wrapT ?? gl.REPEAT);
  const an = gl.getExtension('EXT_texture_filter_anisotropic');
  if (an) gl.texParameterf(gl.TEXTURE_2D, an.TEXTURE_MAX_ANISOTROPY_EXT, Math.min(4, gl.getParameter(an.MAX_TEXTURE_MAX_ANISOTROPY_EXT)));
  gl.bindTexture(gl.TEXTURE_2D, null);
  stats.textures++;
  return { tex: t, w: bmp.width, h: bmp.height };
}

/** A texture from an image source (sRGB for colour maps). Cached per context, image, colour space and size cap. */
function loadTexture(gl, src, srgb, maxSize) {
  const cache = mapOf(texCaches, gl), key = texKey(src, srgb, maxSize);
  let p = cache.get(key);
  if (!p) {
    p = (async () => {
      const bmp = await decodeImage(src, maxSize);
      return queueUpload(() => {
        if (gl.isContextLost()) { bmp.close(); return null; }
        if (mapOf(texReady, gl).has(key)) { bmp.close(); return mapOf(texReady, gl).get(key); }   // uploadGlb put it there meanwhile
        const info = uploadTexture(gl, bmp, srgb, src.sampler);
        bmp.close();
        mapOf(texReady, gl).set(key, info);
        return info;
      });
    })();
    p.catch(() => cache.delete(key));
    cache.set(key, p);
  }
  return p;
}
/** A texture from a decoded image, on the GPU now (or the one already there for the same key). */
function textureNow(gl, src, srgb, maxSize) {
  const ready = mapOf(texReady, gl), key = texKey(src, srgb, maxSize);
  let info = ready.get(key);
  if (!info) {
    info = uploadTexture(gl, src.bmp, srgb, src.sampler);
    ready.set(key, info);
    const cache = mapOf(texCaches, gl);
    if (!cache.has(key)) cache.set(key, Promise.resolve(info));
  }
  return info;
}

// ================================================================ loading
const needGl2 = (gl) => { if (typeof WebGL2RenderingContext === 'undefined' || !(gl instanceof WebGL2RenderingContext)) throw new Error('glb needs WebGL2'); };
const absUrl = (url) => new URL(url, typeof location !== 'undefined' ? location.href : 'http://x/').href;
/**
 * Loads a .glb and uploads it. Resolves when the geometry and every texture are on the GPU.
 *  opts.split   node names whose subtrees become their own parts (geometry in the model's orientation, origin on the node: wheels)
 *  opts.root    'exhaust' (a car: turn half round when its Exhaust node is on the -Z side, KartWheelModels.FrontFix), or a yaw in radians
 *  opts.skip    node names left out with their subtrees (outlines)
 *  opts.slot    material name(s) painted in the slot colour (default SLOT_BODY)
 *  opts.opaqueGlass  BLEND materials become dark glossy opaque ones (karts, as on the TV: no sorting)
 *  opts.texSize 512: the half-size copies of the shared library (textures/lib/ -> textures/lib_512/, tools/godot/phone_textures.gd)
 *  opts.maxTex  cap on the texture size (px): resized after decoding (any other texture)
 *  opts.texUri  (uri) -> uri: rewrites every external texture uri (e.g. a kit's atlas_d.webp -> atlas_d_512.webp on the smaller levels)
 *  opts.cpu     keep the merged vertices and indices in memory (batch.cpu) so the model can be placed many times by bakeStatic
 *  opts.flat    { '<file name>': mean } (textures/flat_colors.json, tools/phone_texture_means.py): the Low graphics level draws the shared
 *               library textures as flat colours. A base colour map becomes its mean colour (x baseColorFactor), the ORM map scales roughness
 *               and metalness by its means, an emissive map its mean; normal and occlusion maps are dropped. Nothing of the library is
 *               fetched. Kept as textures: maps embedded in the glb (the avatars' face atlas), base maps of MASK / BLEND materials
 *               (cut-out cards) and any file without a mean. A model left with no texture merges into one draw per alpha mode.
 */
export async function loadGlb(gl, url, opts = {}) {
  needGl2(gl);
  const abs = absUrl(url);
  const cpu = glbGeometry(abs, await fetchBytes(abs), opts);
  // textures in parallel (shared cache), each uploaded in its own task
  const texJobs = [];
  const model = glbUpload(gl, cpu, (t, srgb) => {
    const holder = { tex: null };
    texJobs.push(loadTexture(gl, t, srgb, opts.maxTex).then((i) => { holder.tex = i && i.tex; }));
    return holder;
  });
  await Promise.all(texJobs);
  if (gl.isContextLost()) throw new Error('context lost');
  return model;
}

/**
 * The CPU half of loadGlb, kept by the caller (no GL): the glb fetched, parsed and merged into its vertex batches, and every texture
 * decoded. uploadGlb puts it on the GPU of any context at once, as often as needed: a view rebuilt on a new WebGL context (another road,
 * another graphics level) draws the models it had loaded in its first frame (models3d.js keeps these records through a kart game).
 * opts: as loadGlb's (not `cpu`), plus `images`: a Map shared by the records of one owner, so each texture is decoded once.
 */
export async function prepareGlb(url, opts = {}) {
  const abs = absUrl(url);
  const cpu = glbGeometry(abs, await fetchBytes(abs), { ...opts, cpu: false });
  const images = opts.images || new Map(), jobs = [];
  for (const t of cpu.textures) {
    const k = (t.url || t.key) + '|' + (opts.maxTex || 0);
    let p = images.get(k);
    if (!p) { p = decodeImage(t, opts.maxTex); images.set(k, p); p.catch(() => images.delete(k)); }
    jobs.push(p.then((bmp) => { t.bmp = bmp; }));
  }
  await Promise.all(jobs);
  cpu.maxTex = opts.maxTex;
  return cpu;
}
/** A prepareGlb record on this context's GPU, synchronously (textures shared per context): the model, as loadGlb's. */
export function uploadGlb(gl, cpu) {
  needGl2(gl);
  if (gl.isContextLost()) throw new Error('context lost');
  return glbUpload(gl, cpu, (t, srgb) => ({ tex: textureNow(gl, t, srgb, cpu.maxTex).tex }));
}
/** uploadGlb with the textures this context lacks uploaded first, one per task (a model coming in while the view runs). */
export async function uploadGlbQueued(gl, cpu) {
  const ready = mapOf(texReady, gl);
  for (const t of cpu.textures) for (const srgb of t.spaces) {
    if (ready.has(texKey(t, srgb, cpu.maxTex))) continue;
    await queueUpload(() => { if (!gl.isContextLost()) textureNow(gl, t, srgb, cpu.maxTex); });
  }
  return uploadGlb(gl, cpu);
}

/** The CPU work of a load: the nodes, parts, clips and merged vertex batches of a fetched glb, and the textures they use (no GL). */
function glbGeometry(abs, buf, opts) {
  const { json: j, bin } = parseGlb(buf);
  stats.models++;
  const nodes = j.nodes || [], scene = (j.scenes || [])[j.scene || 0] || { nodes: nodes.map((_, i) => i) };
  const parent = new Int32Array(nodes.length).fill(-1);
  nodes.forEach((n, i) => (n.children || []).forEach((c) => { parent[c] = i; }));
  const local = nodes.map(localMatrix);
  const world = new Array(nodes.length);
  const walk = (i, pm) => { world[i] = mMul(new Float32Array(16), pm, local[i]); for (const c of nodes[i].children || []) walk(c, world[i]); };
  for (const r of scene.nodes) walk(r, mIdent());
  const byName = new Map(); nodes.forEach((n, i) => { if (n.name != null && !byName.has(n.name)) byName.set(n.name, i); });

  // the root fix (a car's front)
  let fix = mIdent();
  if (opts.root === 'exhaust') {
    const e = byName.get('Exhaust');
    if (e != null && world[e] && world[e][14] < 0) fix = mRotY(Math.PI);
  } else if (typeof opts.root === 'number' && opts.root) fix = mRotY(opts.root);
  const fixed = world.map((w) => (w ? mMul(new Float32Array(16), fix, w) : null));

  // animation clips and the nodes they move
  const animated = new Set(), clips = new Map();
  for (const a of j.animations || []) {
    const ch = [];
    let dur = 0;
    for (const c of a.channels) {
      if (c.target.node == null || c.target.path === 'weights') continue;
      const s = a.samplers[c.sampler];
      const times = readAccessor(j, bin, s.input), values = readAccessor(j, bin, s.output);
      dur = Math.max(dur, times[times.length - 1] || 0);
      animated.add(c.target.node);
      ch.push({ node: c.target.node, path: c.target.path, times, values, interp: s.interpolation || 'LINEAR', n: c.target.path === 'rotation' ? 4 : 3 });
    }
    clips.set(a.name || 'clip' + clips.size, { name: a.name, duration: dur, channels: ch });
  }
  // skinned meshes (opts.skinPose): the joints' model-space matrices at one frame of a clip, root fix included
  let skinWorld = null;
  if (opts.skinPose && j.skins) {
    const clip = clips.get(opts.skinPose.clip), trs = new Map();
    if (clip) {
      const t = Math.max(0, Math.min(opts.skinPose.t || 0, clip.duration));
      for (const c of clip.channels) {
        let e = trs.get(c.node);
        if (!e) { const n = nodes[c.node]; e = { t: (n.translation || [0, 0, 0]).slice(), r: (n.rotation || [0, 0, 0, 1]).slice(), s: (n.scale || [1, 1, 1]).slice() }; trs.set(c.node, e); }
        sampleChannel(c, t, c.path === 'translation' ? e.t : c.path === 'rotation' ? e.r : e.s);
      }
    }
    const memo = new Array(nodes.length);
    skinWorld = (i) => {
      if (memo[i]) return memo[i];
      const e = trs.get(i), l = e ? mTRS(new Float32Array(16), e.t, e.r, e.s) : local[i];
      return (memo[i] = mMul(new Float32Array(16), parent[i] >= 0 ? skinWorld(parent[i]) : fix, l));
    };
    animated.clear();                      // posed into the geometry: no animated parts
  }
  const skip = new Set((opts.skip || []).map((n) => byName.get(n)).filter((i) => i != null));
  const splitIdx = new Set((opts.split || []).map((n) => byName.get(n)).filter((i) => i != null));
  // the part of each node: its nearest animated / split ancestor-or-self, else the root (-1)
  const partOf = new Int32Array(nodes.length).fill(-1), dropped = new Uint8Array(nodes.length);
  const assign = (i, p, drop) => {
    drop = drop || skip.has(i);
    dropped[i] = drop ? 1 : 0;
    const me = animated.has(i) || splitIdx.has(i) ? i : p;
    partOf[i] = me;
    for (const c of nodes[i].children || []) assign(c, me, drop);
  };
  for (const r of scene.nodes) assign(r, -1, false);

  const parts = new Map(), groups = new Map();
  const partFor = (pi) => {
    let p = parts.get(pi);
    if (p) return p;
    const name = pi < 0 ? '' : nodes[pi].name || 'node' + pi;
    const kind = pi < 0 ? 'root' : animated.has(pi) ? 'anim' : 'pivot';
    const pivot = pi >= 0 ? [fixed[pi][12], fixed[pi][13], fixed[pi][14]] : [0, 0, 0];
    // bake space: root = fixed model space; pivot = model orientation around the node origin; anim = the node's own space
    const toPart = pi < 0 ? mIdent() : kind === 'pivot' ? mTranslate([-pivot[0], -pivot[1], -pivot[2]]) : mInvert(new Float32Array(16), fixed[pi]) || mIdent();
    p = { name, node: pi, kind, pivot, toPart, index: parts.size, min: [Infinity, Infinity, Infinity], max: [-Infinity, -Infinity, -Infinity] };
    parts.set(pi, p);
    return p;
  };

  // the texture sources: one object per image and sampler ({ url } or the glb's own { bytes, mime, key }), shared by the materials using it
  const base = abs.slice(0, abs.lastIndexOf('/') + 1);
  const sources = new Map();
  const imageSrc = (ti) => {
    const tex = j.textures[ti], src = tex.source ?? tex.extensions?.EXT_texture_webp?.source;
    const img = j.images[src], sampler = j.samplers?.[tex.sampler];
    let s;
    if (img.uri) {
      let u = opts.texSize === 512 ? img.uri.replace(/(^|\/)textures\/lib\//, '$1textures/lib_512/') : img.uri;
      if (opts.texUri) u = opts.texUri(u);
      s = { url: new URL(u, base).href, sampler };
    } else {
      const bv = j.bufferViews[img.bufferView];
      s = { bytes: bin.slice(bv.byteOffset || 0, (bv.byteOffset || 0) + bv.byteLength), mime: img.mimeType, sampler, key: abs + '#img' + src };
    }
    const k = (s.url || s.key) + (sampler ? `@${sampler.wrapS},${sampler.wrapT}` : '');
    if (!sources.has(k)) sources.set(k, { ...s, spaces: new Set() });
    return sources.get(k);
  };
  const slotNames = new Set([].concat(opts.slot || 'SLOT_BODY'));
  let tris = 0, verts = 0;

  nodes.forEach((n, ni) => {
    if (n.mesh == null || dropped[ni] || !fixed[ni]) return;
    const part = partFor(partOf[ni]);
    // a posed skin: the joint matrices carry the vertices into model space (the mesh node's own transform does not apply, per glTF)
    const skin = skinWorld && n.skin != null ? j.skins[n.skin] : null;
    let jointM = null;
    if (skin) {
      const ibm = skin.inverseBindMatrices != null ? readAccessor(j, bin, skin.inverseBindMatrices) : null;
      jointM = skin.joints.map((ji, k) => mMul(new Float32Array(16), skinWorld(ji), ibm ? ibm.subarray(k * 16, k * 16 + 16) : mIdent()));
    }
    const B = skin ? Float32Array.from(part.toPart) : mMul(new Float32Array(16), part.toPart, fixed[ni]);
    const N = mNormal(new Float32Array(9), B), flip = det3(B) < 0;
    for (const pr of j.meshes[n.mesh].primitives) {
      if ((pr.mode ?? 4) !== 4 || pr.attributes.POSITION == null) continue;
      const mat = pr.material != null ? j.materials[pr.material] : {};
      const pbr = mat.pbrMetallicRoughness || {};
      const ext = mat.extensions || {};
      const texOf = (ti) => (ti ? { src: imageSrc(ti.index), url: null, scale: ti.scale, strength: ti.strength, tt: ti.extensions?.KHR_texture_transform, tc: ti.texCoord || 0 } : null);
      let tb = texOf(pbr.baseColorTexture), tn = texOf(mat.normalTexture), tm = texOf(pbr.metallicRoughnessTexture), te = texOf(mat.emissiveTexture), to = texOf(mat.occlusionTexture);
      for (const t of [tb, tn, tm, te, to]) if (t) t.url = t.src.url;
      let alphaMode = mat.alphaMode || 'OPAQUE';
      let bc = pbr.baseColorFactor || [1, 1, 1, 1];
      let rough = pbr.roughnessFactor ?? 1, metal = pbr.metallicFactor ?? 1;
      let emScale = [1, 1, 1];
      if (opts.flat) {                                      // Low: the library maps as their mean values (see opts.flat)
        const mean = (t) => (t && t.url ? opts.flat[decodeURIComponent(t.url.slice(t.url.lastIndexOf('/') + 1))] : null);
        const mb = mean(tb), mm = mean(tm), me = mean(te);
        // SLOT_BODY: the shader paints the slot colours over the paint map alone (not its factor), so its flat stand-in is the map's mean alone
        if (mb && alphaMode === 'OPAQUE') { bc = slotNames.has(mat.name) ? [mb[0], mb[1], mb[2], bc[3]] : [bc[0] * mb[0], bc[1] * mb[1], bc[2] * mb[2], bc[3]]; tb = null; }
        if (mm) { rough *= mm[1]; metal *= mm[2]; tm = null; }
        if (me) { emScale = me; te = null; }
        if (tn && tn.url) tn = null;
        if (to && to.url) to = null;
      }
      if (alphaMode === 'BLEND' && opts.opaqueGlass) { alphaMode = 'OPAQUE'; bc = [bc[0] * 0.5, bc[1] * 0.55, bc[2] * 0.6, 1]; rough = 0.05; metal = 0.2; }
      const textured = !!(tb || tn || tm || te || to);
      const tkey = (t) => (t ? (t.src.url || t.src.key) + (t.src.sampler ? `@${t.src.sampler.wrapS},${t.src.sampler.wrapT}` : '') : '-');
      const key = (textured ? [tkey(tb), tkey(tn), tkey(tm), tkey(te), tkey(to)].join('|') : 'flat') + '|' + alphaMode + (alphaMode === 'MASK' ? (mat.alphaCutoff ?? 0.5) : '') + '|' + (mat.doubleSided ? 2 : 1);
      let g = groups.get(key);
      if (!g) {
        g = { key, textured, alphaMode, cutoff: mat.alphaCutoff ?? 0.5, doubleSided: !!mat.doubleSided, tex: { base: tb && tb.src, nrm: tn && tn.src, mr: tm && tm.src, emi: te && te.src, occ: to && to.src },
          nrmScale: tn?.scale ?? 1, occStr: to?.strength ?? 1, f: [], idx: [], count: 0, hasTan: true };
        groups.set(key, g);
      }
      let P = readAccessor(j, bin, pr.attributes.POSITION);
      const nv = P.length / 3;
      let Nm = pr.attributes.NORMAL != null ? readAccessor(j, bin, pr.attributes.NORMAL) : null;
      if (jointM && pr.attributes.JOINTS_0 != null && pr.attributes.WEIGHTS_0 != null)
        ({ P, Nm } = skinVerts(P, Nm, readAccessor(j, bin, pr.attributes.JOINTS_0, true), readAccessor(j, bin, pr.attributes.WEIGHTS_0), jointM));
      const uvSet = tb?.tc || 0;
      const UV = pr.attributes['TEXCOORD_' + uvSet] != null ? readAccessor(j, bin, pr.attributes['TEXCOORD_' + uvSet]) : null;
      const TG = pr.attributes.TANGENT != null ? readAccessor(j, bin, pr.attributes.TANGENT) : null;
      const C0 = pr.attributes.COLOR_0 != null ? readAccessor(j, bin, pr.attributes.COLOR_0) : null;
      const c0n = C0 ? C0.length / nv : 0;
      if (!TG && tn) g.hasTan = false;
      // KHR_texture_transform of the base colour map (the art uses one transform per material): baked into the UVs
      const tt = (tb || tn || tm)?.tt;
      const off = tt?.offset || [0, 0], rot = tt?.rotation || 0, sc = tt?.scale || [1, 1], cr = Math.cos(rot), sr = Math.sin(rot);
      const em = (mat.emissiveFactor || [0, 0, 0]).map((v, k) => v * emScale[k] * (ext.KHR_materials_emissive_strength?.emissiveStrength ?? 1));
      const slot = slotNames.has(mat.name) ? 1 : 0, coat = ext.KHR_materials_clearcoat?.clearcoatFactor ?? 0;
      if (slot && !tb && !opts.flat) bc = [0.75, 0.75, 0.75, bc[3]];       // an unpainted slot body: plain mid grey under the slot colours
      const start = g.count;
      for (let v = 0; v < nv; v++) {
        const p = xform(B, P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
        let nx = 0, ny = 1, nz = 0;
        if (Nm) { const a = Nm[v * 3], b = Nm[v * 3 + 1], c = Nm[v * 3 + 2]; nx = N[0] * a + N[3] * b + N[6] * c; ny = N[1] * a + N[4] * b + N[7] * c; nz = N[2] * a + N[5] * b + N[8] * c; const l = Math.hypot(nx, ny, nz) || 1; nx /= l; ny /= l; nz /= l; }
        let u = 0, w = 0;
        if (UV) { const u0 = UV[v * 2], v0 = UV[v * 2 + 1]; u = (cr * sc[0] * u0 + sr * sc[1] * v0) + off[0]; w = (-sr * sc[0] * u0 + cr * sc[1] * v0) + off[1]; }
        let tx = 1, ty = 0, tz = 0, tw = 1;
        if (TG) { const a = TG[v * 4], b = TG[v * 4 + 1], c = TG[v * 4 + 2]; tx = B[0] * a + B[4] * b + B[8] * c; ty = B[1] * a + B[5] * b + B[9] * c; tz = B[2] * a + B[6] * b + B[10] * c; const l = Math.hypot(tx, ty, tz) || 1; tx /= l; ty /= l; tz /= l; tw = TG[v * 4 + 3] * (flip ? -1 : 1); }
        let cr0 = bc[0], cg0 = bc[1], cb0 = bc[2], ca0 = bc[3];
        if (C0) { cr0 *= C0[v * c0n]; cg0 *= C0[v * c0n + 1]; cb0 *= C0[v * c0n + 2]; if (c0n === 4) ca0 *= C0[v * c0n + 3]; }
        g.f.push(p[0], p[1], p[2], nx, ny, nz, cr0, cg0, cb0, ca0, u, w, tx, ty, tz, tw, rough, metal, slot, coat, em[0], em[1], em[2], part.index);
        for (let k = 0; k < 3; k++) { if (p[k] < part.min[k]) part.min[k] = p[k]; if (p[k] > part.max[k]) part.max[k] = p[k]; }
      }
      g.count += nv;
      const I = pr.indices != null ? readAccessor(j, bin, pr.indices, true) : null;
      const ni2 = I ? I.length : nv;
      for (let t = 0; t + 2 < ni2; t += 3) {
        const a = I ? I[t] : t, b = I ? I[t + 1] : t + 1, c = I ? I[t + 2] : t + 2;
        if (flip) g.idx.push(start + a, start + c, start + b); else g.idx.push(start + a, start + b, start + c);
      }
      tris += Math.floor(ni2 / 3); verts += nv;
    }
  });

  // the batches' vertex and index arrays (one interleaved buffer per texture set), opaque ones first
  const batches = [];
  for (const g of groups.values()) {
    if (!g.idx.length) continue;
    const data = new Float32Array(g.f), I = g.count > 65535 ? new Uint32Array(g.idx) : new Uint16Array(g.idx);
    for (const [slot, srgb] of [['base', true], ['nrm', false], ['mr', false], ['emi', true], ['occ', false]]) if (g.tex[slot]) g.tex[slot].spaces.add(srgb);
    batches.push({ key: g.key, data, I, alphaMode: g.alphaMode, cutoff: g.cutoff, doubleSided: g.doubleSided, nrmScale: g.nrmScale, occStr: g.occStr, hasTan: g.hasTan, tex: g.tex });
    g.f = null; g.idx = null;
  }
  batches.sort((a, b) => (a.alphaMode === 'BLEND') - (b.alphaMode === 'BLEND'));

  // rest bounds of the whole model (pivot parts at their pivots)
  const min = [Infinity, Infinity, Infinity], max = [-Infinity, -Infinity, -Infinity];
  for (const p of parts.values()) {
    if (p.min[0] > p.max[0]) continue;
    const corners = [];
    for (const x of [p.min[0], p.max[0]]) for (const y of [p.min[1], p.max[1]]) for (const z of [p.min[2], p.max[2]]) corners.push([x, y, z]);
    for (const c of corners) {
      const w = p.kind === 'root' ? c : p.kind === 'pivot' ? [c[0] + p.pivot[0], c[1] + p.pivot[1], c[2] + p.pivot[2]] : xform(fixed[p.node], c[0], c[1], c[2]);
      for (let k = 0; k < 3; k++) { if (w[k] < min[k]) min[k] = w[k]; if (w[k] > max[k]) max[k] = w[k]; }
    }
  }
  const partList = [...parts.values()];
  const partByName = new Map(partList.filter((p) => p.name).map((p) => [p.name, p]));
  // the animated nodes' ancestor chains (root first), to pose them at draw time
  const chains = new Map();
  for (const p of partList) if (p.kind === 'anim') { const c = []; for (let i = p.node; i >= 0; i = parent[i]) c.unshift(i); chains.set(p.node, c); }
  // each part's rest placement in model space (bakeStatic: a vertex of a pivot or animated part is carried by it)
  const partRest = partList.map((p) => (p.kind === 'root' ? mIdent() : p.kind === 'pivot' ? mTranslate(p.pivot) : Float32Array.from(fixed[p.node])));
  return {
    url: abs, keepCpu: !!opts.cpu, batches, textures: [...sources.values()].filter((s) => s.spaces.size), parts: partList, partByName, partRest, clips, tris, verts,
    bounds: { min, max, size: [max[0] - min[0], max[1] - min[1], max[2] - min[2]], center: [(min[0] + max[0]) / 2, (min[1] + max[1]) / 2, (min[2] + max[2]) / 2], radius: Math.hypot(max[0] - min[0], max[1] - min[1], max[2] - min[2]) / 2 },
    byName, fixed, anim: { nodes, local, parent, chains, fix },
  };
}

/** The GPU half: one interleaved buffer + VAO per batch, the part palette; texFor(source, srgb) -> { tex } (the texture or null). */
function glbUpload(gl, cpu, texFor) {
  const STRIDE = 24;
  let draws = 0, gpuBytes = 0;
  const batches = [];
  for (const c of cpu.batches) {
    const { data, I } = c;
    const vao = gl.createVertexArray();
    gl.bindVertexArray(vao);
    const vb = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, vb); gl.bufferData(gl.ARRAY_BUFFER, data, gl.STATIC_DRAW);
    const at = (loc, size, offF) => { gl.enableVertexAttribArray(loc); gl.vertexAttribPointer(loc, size, gl.FLOAT, false, STRIDE * 4, offF * 4); };
    at(0, 3, 0); at(1, 3, 3); at(2, 4, 6); at(3, 2, 10); at(4, 4, 12); at(5, 4, 16); at(6, 3, 20); at(7, 1, 23);
    const ib = gl.createBuffer();
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, ib); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, I, gl.STATIC_DRAW);
    gl.bindVertexArray(null);
    gl.bindBuffer(gl.ARRAY_BUFFER, null);
    gpuBytes += data.byteLength + I.byteLength;
    const t = c.tex, tf = (s, srgb) => (s ? texFor(s, srgb) : null);
    batches.push({ vao, vb, ib, count: I.length, type: I instanceof Uint32Array ? gl.UNSIGNED_INT : gl.UNSIGNED_SHORT, alphaMode: c.alphaMode, cutoff: c.cutoff, doubleSided: c.doubleSided,
      nrmScale: c.nrmScale, occStr: c.occStr, hasTan: c.hasTan,
      t: { base: tf(t.base, true), nrm: tf(t.nrm, false), mr: tf(t.mr, false), emi: tf(t.emi, true), occ: tf(t.occ, false) },
      // opts.cpu: the interleaved vertices and indices stay in memory for bakeStatic (the group key names the texture set it merges by)
      cpu: cpu.keepCpu ? { key: c.key, f: data, idx: I } : null });
    draws++;
  }
  // the part palette: 4 texels (matrix columns) per part
  const n = cpu.parts.length;
  const palTex = gl.createTexture();
  gl.bindTexture(gl.TEXTURE_2D, palTex);
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA32F, 4, n, 0, gl.RGBA, gl.FLOAT, null);
  for (const pn of [gl.TEXTURE_MIN_FILTER, gl.TEXTURE_MAG_FILTER]) gl.texParameteri(gl.TEXTURE_2D, pn, gl.NEAREST);
  gl.bindTexture(gl.TEXTURE_2D, null);
  const { byName, fixed } = cpu;
  return {
    url: cpu.url, parts: cpu.parts, partByName: cpu.partByName, partRest: cpu.partRest, batches, palTex, palette: new Float32Array(n * 16), clips: cpu.clips, tris: cpu.tris, verts: cpu.verts, draws, gpuBytes,
    bounds: cpu.bounds,
    /** A node's rest position in model space (sockets: Seat, DriverSeat, Exhaust, Trail). */
    socket(name) { const i = byName.get(name); return i == null || !fixed[i] ? null : [fixed[i][12], fixed[i][13], fixed[i][14]]; },
    _anim: { ...cpu.anim, scratch: new Float32Array(16) },
    destroy() { for (const b of batches) { gl.deleteVertexArray(b.vao); gl.deleteBuffer(b.vb); gl.deleteBuffer(b.ib); } gl.deleteTexture(palTex); },
  };
}

// ================================================================ static instances (scenery placed many times)
const VSTRIDE = 24;
/**
 * The CPU half of bakeStatic (no GL; tested by web/test/glb-bake-test.mjs). instances: [{ model (loaded with opts.cpu), M (4x4 world matrix),
 * tint ([r, g, b] multiplied into the vertex colour, optional) }]. Every instance goes whole into the chunk of its origin (`cell` m in x / z,
 * `cellY` in y), and inside a chunk the batches of every model that share a texture set (and alpha mode and sidedness) are merged into one.
 * Returns [{ cx, cy, cz, r (bounding sphere), tris, verts, groups: [{ key, src (a source batch: textures, alpha, normal scale), f, idx, count }] }].
 */
export function bakeStaticGeometry(instances, opts = {}) {
  const cell = opts.cell || 40, cellY = opts.cellY || cell * 25;
  const chunks = new Map();
  for (const inst of instances) {
    const m = inst.model, M = inst.M;
    if (!m || !m.batches) continue;
    const ck = Math.floor(M[12] / cell) * 1e6 + Math.floor(M[14] / cell) * 1e3 + Math.floor(M[13] / cellY);
    let c = chunks.get(ck);
    if (!c) chunks.set(ck, c = { groups: new Map(), min: [Infinity, Infinity, Infinity], max: [-Infinity, -Infinity, -Infinity], tris: 0, verts: 0 });
    const tint = inst.tint || null;
    // the world matrix, normal matrix and handedness of each part of this instance
    const per = (m.partRest || [mIdent()]).map((R) => { const Wp = mMul(new Float32Array(16), M, R); return { W: Wp, N: mNormal(new Float32Array(9), Wp), flip: det3(Wp) < 0 }; });
    for (const b of m.batches) {
      if (!b.cpu) throw new Error('bakeStatic: load the model with { cpu: true }');
      let g = c.groups.get(b.cpu.key);
      if (!g) c.groups.set(b.cpu.key, g = { key: b.cpu.key, src: b, f: [], idx: [], count: 0 });
      const f = b.cpu.f, I = b.cpu.idx, nv = f.length / VSTRIDE, base = g.count;
      let flipAny = false;
      for (let v = 0; v < nv; v++) {
        const o = v * VSTRIDE, pp = per[Math.min(per.length - 1, f[o + 23] | 0)], Wm = pp.W, Nm = pp.N;
        flipAny = flipAny || pp.flip;
        const x = f[o], y = f[o + 1], z = f[o + 2];
        const px = Wm[0] * x + Wm[4] * y + Wm[8] * z + Wm[12], py = Wm[1] * x + Wm[5] * y + Wm[9] * z + Wm[13], pz = Wm[2] * x + Wm[6] * y + Wm[10] * z + Wm[14];
        let nx = Nm[0] * f[o + 3] + Nm[3] * f[o + 4] + Nm[6] * f[o + 5], ny = Nm[1] * f[o + 3] + Nm[4] * f[o + 4] + Nm[7] * f[o + 5], nz = Nm[2] * f[o + 3] + Nm[5] * f[o + 4] + Nm[8] * f[o + 5];
        const nl = Math.hypot(nx, ny, nz) || 1; nx /= nl; ny /= nl; nz /= nl;
        let tx = Wm[0] * f[o + 12] + Wm[4] * f[o + 13] + Wm[8] * f[o + 14], ty = Wm[1] * f[o + 12] + Wm[5] * f[o + 13] + Wm[9] * f[o + 14], tz = Wm[2] * f[o + 12] + Wm[6] * f[o + 13] + Wm[10] * f[o + 14];
        const tl = Math.hypot(tx, ty, tz) || 1; tx /= tl; ty /= tl; tz /= tl;
        g.f.push(px, py, pz, nx, ny, nz,
          f[o + 6] * (tint ? tint[0] : 1), f[o + 7] * (tint ? tint[1] : 1), f[o + 8] * (tint ? tint[2] : 1), f[o + 9],
          f[o + 10], f[o + 11], tx, ty, tz, f[o + 15] * (pp.flip ? -1 : 1), f[o + 16], f[o + 17], f[o + 18], f[o + 19], f[o + 20], f[o + 21], f[o + 22], 0);
        if (px < c.min[0]) c.min[0] = px; if (px > c.max[0]) c.max[0] = px; if (py < c.min[1]) c.min[1] = py; if (py > c.max[1]) c.max[1] = py; if (pz < c.min[2]) c.min[2] = pz; if (pz > c.max[2]) c.max[2] = pz;
      }
      // a mirrored instance (negative scale) turns its triangles round so they still face out
      for (let t = 0; t + 2 < I.length; t += 3) {
        const fl = flipAny && per[Math.min(per.length - 1, f[I[t] * VSTRIDE + 23] | 0)].flip;
        if (fl) g.idx.push(base + I[t], base + I[t + 2], base + I[t + 1]); else g.idx.push(base + I[t], base + I[t + 1], base + I[t + 2]);
      }
      g.count += nv; c.tris += I.length / 3; c.verts += nv;
    }
  }
  return [...chunks.values()].filter((c) => c.verts > 0).map((c) => ({
    cx: (c.min[0] + c.max[0]) / 2, cy: (c.min[1] + c.max[1]) / 2, cz: (c.min[2] + c.max[2]) / 2,
    r: Math.hypot(c.max[0] - c.min[0], c.max[1] - c.min[1], c.max[2] - c.min[2]) / 2, tris: c.tris, verts: c.verts,
    groups: [...c.groups.values()].sort((a, b) => (a.src.alphaMode === 'BLEND') - (b.src.alphaMode === 'BLEND'))
      .map((g) => ({ key: g.key, src: g.src, f: new Float32Array(g.f), idx: g.count > 65535 ? new Uint32Array(g.idx) : new Uint16Array(g.idx), count: g.count })),
  }));
}

/**
 * Many placed copies of glb models as static, chunked geometry drawn with glbRenderer (one draw per texture set per visible chunk, whatever
 * the instance count). The models must be loaded with loadGlb(..., { cpu: true }); their textures are shared, not copied, so keep the models
 * alive (not destroyed) while the bake is drawn. Game-agnostic: the caller decides the instances and the level of detail.
 *   const bake = bakeStatic(gl, [{ model: fir, M: m4 }, ...], { cell: 40 });
 *   per frame (inside or outside r.begin / r.end): bake.draw(r, { planes, cam: [x, y, z], range: [0, 90], maxDist: fogFar, fade: [4, 10] })
 * draw options: planes (gl3d.frustumPlanes; null = no frustum test), cam, range ([min, max): the chunk centre's distance from the camera, for
 * a near / far pair of bakes made with the same `cell`), maxDist (skip chunks whose nearest point is farther), plus glbRenderer.draw's own
 * (alpha, fade, tint, glow, dull). Returns { chunks, draws, tris } drawn. stats: { chunks, draws (total batches), tris, gpuBytes }.
 */
export function bakeStatic(gl, instances, opts = {}) {
  const chunks = bakeStaticGeometry(instances, opts);
  const pal = gl.createTexture();
  gl.bindTexture(gl.TEXTURE_2D, pal);
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA32F, 4, 1, 0, gl.RGBA, gl.FLOAT, mIdent());
  for (const pn of [gl.TEXTURE_MIN_FILTER, gl.TEXTURE_MAG_FILTER]) gl.texParameteri(gl.TEXTURE_2D, pn, gl.NEAREST);
  gl.bindTexture(gl.TEXTURE_2D, null);
  const ROOT = { name: '', node: -1, kind: 'root', index: 0, pivot: [0, 0, 0] };
  const noAnim = { chains: new Map() }, I4 = mIdent();
  let gpuBytes = 0, draws = 0, tris = 0;
  const list = chunks.map((c) => {
    const batches = c.groups.map((g) => {
      const vao = gl.createVertexArray();
      gl.bindVertexArray(vao);
      const vb = gl.createBuffer();
      gl.bindBuffer(gl.ARRAY_BUFFER, vb); gl.bufferData(gl.ARRAY_BUFFER, g.f, gl.STATIC_DRAW);
      const at = (loc, size, offF) => { gl.enableVertexAttribArray(loc); gl.vertexAttribPointer(loc, size, gl.FLOAT, false, VSTRIDE * 4, offF * 4); };
      at(0, 3, 0); at(1, 3, 3); at(2, 4, 6); at(3, 2, 10); at(4, 4, 12); at(5, 4, 16); at(6, 3, 20); at(7, 1, 23);
      const ib = gl.createBuffer();
      gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, ib); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, g.idx, gl.STATIC_DRAW);
      gl.bindVertexArray(null);
      gl.bindBuffer(gl.ARRAY_BUFFER, null);
      gpuBytes += g.f.byteLength + g.idx.byteLength; draws++;
      const s = g.src;
      return { vao, vb, ib, count: g.idx.length, type: g.idx instanceof Uint32Array ? gl.UNSIGNED_INT : gl.UNSIGNED_SHORT, alphaMode: s.alphaMode, cutoff: s.cutoff,
        doubleSided: s.doubleSided, nrmScale: s.nrmScale, occStr: s.occStr, hasTan: s.hasTan, t: s.t };
    });
    tris += c.tris;
    // a model as glbRenderer.draw expects it: one root part, no clips
    return { cx: c.cx, cy: c.cy, cz: c.cz, r: c.r, tris: c.tris, model: { parts: [ROOT], batches, palTex: pal, palette: new Float32Array(16), clips: new Map(), _anim: noAnim, staticPal: I4 } };
  });
  return {
    stats: { chunks: list.length, draws, tris, gpuBytes },
    draw(r, o = {}) {
      const { planes = null, cam = null, range = null, maxDist = Infinity, ...drawOpts } = o;
      let n = 0, d = 0, t = 0;
      for (const c of list) {
        if (cam) {
          const dist = Math.hypot(c.cx - cam[0], c.cy - cam[1], c.cz - cam[2]);
          if (dist - c.r > maxDist) continue;
          if (range && (dist < range[0] || dist >= range[1])) continue;
        }
        if (planes && !sphereVisible(planes, c.cx, c.cy, c.cz, c.r)) continue;
        r.draw(c.model, I4, drawOpts);
        n++; d += c.model.batches.length; t += c.tris;
      }
      return { chunks: n, draws: d, tris: t };
    },
    destroy() { for (const c of list) for (const b of c.model.batches) { gl.deleteVertexArray(b.vao); gl.deleteBuffer(b.vb); gl.deleteBuffer(b.ib); } gl.deleteTexture(pal); },
  };
}

// ================================================================ animation
/** Linear blend skinning of positions and normals (4 influences) with the given joint matrices. */
function skinVerts(P, Nm, J, W, jm) {
  const nv = P.length / 3, oP = new Float32Array(P.length), oN = Nm ? new Float32Array(Nm.length) : null;
  for (let v = 0; v < nv; v++) {
    const x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
    const a = Nm ? Nm[v * 3] : 0, b = Nm ? Nm[v * 3 + 1] : 0, c = Nm ? Nm[v * 3 + 2] : 0;
    let px = 0, py = 0, pz = 0, nx = 0, ny = 0, nz = 0, ws = 0;
    for (let k = 0; k < 4; k++) {
      const w = W[v * 4 + k];
      if (!w) continue;
      const m = jm[J[v * 4 + k]];
      if (!m) continue;
      ws += w;
      px += w * (m[0] * x + m[4] * y + m[8] * z + m[12]); py += w * (m[1] * x + m[5] * y + m[9] * z + m[13]); pz += w * (m[2] * x + m[6] * y + m[10] * z + m[14]);
      nx += w * (m[0] * a + m[4] * b + m[8] * c); ny += w * (m[1] * a + m[5] * b + m[9] * c); nz += w * (m[2] * a + m[6] * b + m[10] * c);
    }
    if (ws > 0) { oP[v * 3] = px / ws; oP[v * 3 + 1] = py / ws; oP[v * 3 + 2] = pz / ws; } else { oP[v * 3] = x; oP[v * 3 + 1] = y; oP[v * 3 + 2] = z; }
    if (oN) { const l = Math.hypot(nx, ny, nz); if (l > 0) { oN[v * 3] = nx / l; oN[v * 3 + 1] = ny / l; oN[v * 3 + 2] = nz / l; } else { oN[v * 3] = a; oN[v * 3 + 1] = b; oN[v * 3 + 2] = c; } }
  }
  return { P: oP, Nm: oN };
}

function sampleChannel(c, t, out) {
  const T = c.times, n = c.n, last = T.length - 1;
  const cubic = c.interp === 'CUBICSPLINE', vstride = cubic ? n * 3 : n, voff = cubic ? n : 0;
  if (t <= T[0] || last === 0) { for (let k = 0; k < n; k++) out[k] = c.values[voff + k]; return out; }
  if (t >= T[last]) { for (let k = 0; k < n; k++) out[k] = c.values[last * vstride + voff + k]; return out; }
  let lo = 0, hi = last;
  while (hi - lo > 1) { const m = (lo + hi) >> 1; if (T[m] <= t) lo = m; else hi = m; }
  const dt = T[hi] - T[lo], u = dt > 0 ? (t - T[lo]) / dt : 0;
  if (c.interp === 'STEP') { for (let k = 0; k < n; k++) out[k] = c.values[lo * n + k]; return out; }
  if (cubic) {
    const u2 = u * u, u3 = u2 * u, h00 = 2 * u3 - 3 * u2 + 1, h10 = u3 - 2 * u2 + u, h01 = -2 * u3 + 3 * u2, h11 = u3 - u2;
    for (let k = 0; k < n; k++) {
      const p0 = c.values[lo * vstride + n + k], m0 = c.values[lo * vstride + 2 * n + k] * dt, p1 = c.values[hi * vstride + n + k], m1 = c.values[hi * vstride + k] * dt;
      out[k] = h00 * p0 + h10 * m0 + h01 * p1 + h11 * m1;
    }
    if (n === 4) { const l = Math.hypot(out[0], out[1], out[2], out[3]) || 1; for (let k = 0; k < 4; k++) out[k] /= l; }
    return out;
  }
  if (n === 4) {
    const a = [c.values[lo * 4], c.values[lo * 4 + 1], c.values[lo * 4 + 2], c.values[lo * 4 + 3]], b = [c.values[hi * 4], c.values[hi * 4 + 1], c.values[hi * 4 + 2], c.values[hi * 4 + 3]];
    const q = qSlerp(a, b, u); out[0] = q[0]; out[1] = q[1]; out[2] = q[2]; out[3] = q[3]; return out;
  }
  for (let k = 0; k < n; k++) out[k] = c.values[lo * n + k] + (c.values[hi * n + k] - c.values[lo * n + k]) * u;
  return out;
}

/** World (model space, root fix included) matrices of the animated parts' nodes at clip time t (looped). */
function poseAnimated(model, clipName, t) {
  const A = model._anim;
  const clip = clipName ? model.clips.get(clipName) : model.clips.values().next().value;
  const trs = new Map();
  if (clip && clip.duration > 0) {
    const tt = ((t % clip.duration) + clip.duration) % clip.duration;
    for (const c of clip.channels) {
      let e = trs.get(c.node);
      if (!e) { const n = A.nodes[c.node]; e = { t: (n.translation || [0, 0, 0]).slice(), r: (n.rotation || [0, 0, 0, 1]).slice(), s: (n.scale || [1, 1, 1]).slice() }; trs.set(c.node, e); }
      sampleChannel(c, tt, c.path === 'translation' ? e.t : c.path === 'rotation' ? e.r : e.s);
    }
  }
  const out = new Map(), memo = new Map();
  const worldOf = (i) => {
    let m = memo.get(i);
    if (m) return m;
    const e = trs.get(i), l = e ? mTRS(new Float32Array(16), e.t, e.r, e.s) : A.local[i];
    m = A.parent[i] >= 0 ? mMul(new Float32Array(16), worldOf(A.parent[i]), l) : mMul(new Float32Array(16), A.fix, l);
    memo.set(i, m);
    return m;
  };
  for (const node of A.chains.keys()) out.set(node, worldOf(node));
  return out;
}

// ================================================================ the PBR program
const VS = `#version 300 es
layout(location=0) in vec3 aPos; layout(location=1) in vec3 aNrm; layout(location=2) in vec4 aCol; layout(location=3) in vec2 aUv;
layout(location=4) in vec4 aTan; layout(location=5) in vec4 aMat; layout(location=6) in vec3 aEmi; layout(location=7) in float aPart;
uniform mat4 uVP; uniform highp sampler2D uPal;
out vec3 vW; out vec3 vN; out vec4 vT; out vec2 vUv; out vec4 vC; out vec4 vM; out vec3 vE; out vec3 vL;
void main() {
  int i = int(aPart + 0.5);
  mat4 M = mat4(texelFetch(uPal, ivec2(0, i), 0), texelFetch(uPal, ivec2(1, i), 0), texelFetch(uPal, ivec2(2, i), 0), texelFetch(uPal, ivec2(3, i), 0));
  vec4 w = M * vec4(aPos, 1.0);
  mat3 R = mat3(M);
  vW = w.xyz; vN = R * aNrm; vT = vec4(R * aTan.xyz, aTan.w); vUv = aUv; vC = aCol; vM = aMat; vE = aEmi; vL = aPos;
  gl_Position = uVP * w;
}`;
const FS = `#version 300 es
precision highp float;
uniform sampler2D tBase; uniform sampler2D tNrm; uniform sampler2D tMr; uniform sampler2D tEmi; uniform sampler2D tOcc;
uniform vec4 uHas; uniform float uHasOcc; uniform float uNrmScale; uniform float uOccStr; uniform float uMask; uniform float uDeriveTan;
uniform vec3 uCam; uniform vec3 uSun; uniform vec3 uSunCol; uniform vec3 uSky; uniform vec3 uGround; uniform float uAmb;
uniform vec3 uFog; uniform vec2 uFogR; uniform vec2 uFade;
uniform vec3 uTint; uniform vec3 uTint2; uniform float uPattern; uniform float uAlpha; uniform vec3 uGlow; uniform float uDull; uniform float uBlend;
in vec3 vW; in vec3 vN; in vec4 vT; in vec2 vUv; in vec4 vC; in vec4 vM; in vec3 vE; in vec3 vL;
out vec4 frag;
float bayer() { vec2 q = mod(floor(gl_FragCoord.xy), 4.0); return (mod(q.x * 5.0 + q.y * 3.0 + floor(q.y * 0.5) * 7.0, 16.0) + 0.5) / 16.0; }
void main() {
  float dist = distance(vW, uCam);
  if (uFade.y > uFade.x && clamp((dist - uFade.x) / (uFade.y - uFade.x), 0.3, 1.0) < bayer()) discard;   // near props dissolve (as the toon shader)
  if (uAlpha < 0.999 && uBlend < 0.5 && uAlpha < bayer()) discard;                                      // fading / ghost: screen-door
  vec4 base = vC;
  if (uHas.x > 0.5) base *= texture(tBase, vUv);
  if (uMask > 0.0 && base.a < uMask) discard;
  float rough = vM.x, metal = vM.y, body = step(0.5, vM.z), ao = 1.0;
  if (uHas.z > 0.5) { vec3 o = texture(tMr, vUv).rgb; rough *= o.g; metal *= o.b; if (uHasOcc > 1.5) ao = o.r; }
  if (uHasOcc > 0.5 && uHasOcc < 1.5) ao = texture(tOcc, vUv).r;
  ao = mix(1.0, ao, uOccStr);
  if (body > 0.5) {                                       // SLOT_BODY: the slot colour and pattern over the paint map (pop_kart_tex.gdshader)
    vec3 tex = uHas.x > 0.5 ? texture(tBase, vUv).rgb : vC.rgb;                   // untextured (Low): the paint map's mean colour
    float pat = 0.0; vec2 pc = vL.xz + vL.y * vec2(0.37, 0.93);
    if (uPattern > 1.5) pat = step(0.5, fract((pc.x + pc.y) * 2.4));
    else if (uPattern > 0.5) { vec2 q = fract(pc * 3.0 + 0.5) - 0.5; pat = 1.0 - smoothstep(0.2, 0.24, length(q)); }
    base.rgb = mix(uTint, uTint2, pat) * clamp(tex * 1.35, 0.0, 1.4);
    rough = rough * 0.5; metal = min(metal, 0.6);
  }
  rough = clamp(rough, 0.05, 1.0);
  vec3 n = normalize(vN);
  if (!gl_FrontFacing) n = -n;
#ifndef LITE
  if (uHas.y > 0.5) {
    vec3 tn = texture(tNrm, vUv).xyz * 2.0 - 1.0; tn.xy *= uNrmScale;
    vec3 t, b;
    if (uDeriveTan > 0.5) {
      vec3 dp1 = dFdx(vW), dp2 = dFdy(vW); vec2 du1 = dFdx(vUv), du2 = dFdy(vUv);
      vec3 dp2p = cross(dp2, n), dp1p = cross(n, dp1);
      t = dp2p * du1.x + dp1p * du2.x; b = dp2p * du1.y + dp1p * du2.y;
      float inv = inversesqrt(max(max(dot(t, t), dot(b, b)), 1e-12)); t *= inv; b *= inv;
    } else { t = normalize(vT.xyz - n * dot(n, vT.xyz)); b = cross(n, t) * (vT.w < 0.0 ? -1.0 : 1.0); }
    n = normalize(t * tn.x + b * tn.y + n * tn.z);
  }
#endif
  vec3 v = normalize(uCam - vW), l = uSun, h = normalize(l + v);
  float nl = max(dot(n, l), 0.0), nv = max(dot(n, v), 1e-4), nh = max(dot(n, h), 0.0), vh = max(dot(v, h), 0.0);
  vec3 albedo = base.rgb;
  albedo = mix(albedo, vec3(dot(albedo, vec3(0.299, 0.587, 0.114)) * 0.55), uDull);
  vec3 f0 = mix(vec3(0.04), albedo, metal), diff = albedo * (1.0 - metal);
  vec3 hemi = mix(uGround, uSky, n.y * 0.5 + 0.5);
#ifdef LITE
  // Low: Lambert + hemisphere + one Blinn-Phong lobe and a flat sky reflection (no GGX / Smith / split-sum, no clear coat)
  vec3 c = diff * (hemi * uAmb * ao + uSunCol * nl * (1.0 - uAmb + 0.15));
  float sp = exp2((1.0 - rough) * 10.0 + 1.0);
  vec3 Fl = f0 + (1.0 - f0) * pow(1.0 - nv, 5.0) * (1.0 - rough);
  c += Fl * uSunCol * pow(nh, sp) * nl * (sp + 8.0) / 25.0;
  vec3 env = mix(uGround, uSky, clamp(reflect(-v, n).y * 1.4 + 0.35, 0.0, 1.0));
  c += env * Fl * ao * mix(0.35, 0.9, 1.0 - rough) * (1.0 + body * 0.4);
#else
  float a = rough * rough, a2 = a * a, d = nh * nh * (a2 - 1.0) + 1.0, D = a2 / (3.14159 * d * d);
  float k = (rough + 1.0) * (rough + 1.0) / 8.0, G = nl / (nl * (1.0 - k) + k) * nv / (nv * (1.0 - k) + k) / max(4.0 * nl * nv, 1e-4);
  vec3 F = f0 + (1.0 - f0) * pow(1.0 - vh, 5.0);
  // hemisphere ambient (sky above, snow below) at the views' ambient level, plus the sun
  vec3 c = diff * (hemi * uAmb * ao + uSunCol * nl * (1.0 - uAmb + 0.15));
  c += D * G * F * uSunCol * nl * (1.0 - uAmb + 0.15);
  // environment specular: the sky / ground gradient along the reflection, through an analytic BRDF fit (Karis, mobile)
  vec3 r = reflect(-v, n);
  vec3 env = mix(uGround, uSky, smoothstep(-0.25, 0.45, r.y));
  vec4 c0 = vec4(-1.0, -0.0275, -0.572, 0.022), c1 = vec4(1.0, 0.0425, 1.04, -0.04);
  vec4 rr = rough * c0 + c1; float a004 = min(rr.x * rr.x, exp2(-9.28 * nv)) * rr.x + rr.y;
  vec2 ab = vec2(-1.04, 1.04) * a004 + rr.zw;
  c += env * (f0 * ab.x + ab.y) * ao * mix(0.35, 0.9, 1.0 - rough);
  // clear coat: a sharp second lobe on paint
  float coat = max(vM.w, body);
  if (coat > 0.0) {
    float ca2 = 0.0036, cd = nh * nh * (ca2 - 1.0) + 1.0, Fc = 0.04 + 0.96 * pow(1.0 - nv, 5.0);
    c += coat * (ca2 / (3.14159 * cd * cd) * 0.25 * uSunCol * nl * 0.04 + env * Fc * 0.6);
  }
#endif
  vec3 e = vE;
  if (uHas.w > 0.5) e *= texture(tEmi, vUv).rgb;
  c += e + uGlow;
  float f = clamp((dist - uFogR.x) / (uFogR.y - uFogR.x), 0.0, 1.0);
  c = c / (1.0 + max(c - 0.8, 0.0) * 0.6);                // soft shoulder for highlights (no hard clip on chrome and snow)
  c = mix(c, uFog, f * f);
  frag = vec4(pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2)), uBlend > 0.5 ? base.a * uAlpha : 1.0);
}`;

const renderers = new WeakMap();
/**
 * The PBR program of a context (compiled once per variant). opts.lite: the Low graphics level's cheaper fragment shader (no normal mapping,
 * Blinn-Phong in place of GGX + split-sum environment, no clear coat lobe); same uniforms and draw options.
 */
export function glbRenderer(gl, opts = {}) {
  let byGl = renderers.get(gl);
  if (!byGl) renderers.set(gl, byGl = new Map());
  const variant = opts.lite ? 'lite' : 'full';
  let r = byGl.get(variant);
  if (r) return r;
  const prog = compile(gl, VS, opts.lite ? FS.replace('#version 300 es\n', '#version 300 es\n#define LITE\n') : FS);
  const U = prog.u;
  const white = gl.createTexture();
  gl.bindTexture(gl.TEXTURE_2D, white);
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, 1, 1, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array([255, 255, 255, 255]));
  gl.bindTexture(gl.TEXTURE_2D, null);
  const M2 = new Float32Array(16), P2 = new Float32Array(16);
  let frame = null, active = false, drawn = 0, tris = 0;
  const units = ['tBase', 'tNrm', 'tMr', 'tEmi', 'tOcc'];
  r = {
    prog,
    lite: !!opts.lite,
    get drawn() { return drawn; },
    get tris() { return tris; },
    resetStats() { drawn = 0; tris = 0; },
    /** Per-frame state: { VP, cam:[x,y,z], sun:[x,y,z] (unit, towards the light), sunCol, sky, ground (linear), amb, fog (linear), fogR:[near,far] }. */
    setFrame(f) { frame = f; },
    begin() {
      if (!frame) throw new Error('glbRenderer.setFrame first');
      gl.useProgram(prog.p);
      gl.uniformMatrix4fv(U.uVP, false, frame.VP);
      const v3u = (u, v) => gl.uniform3f(u, v[0], v[1], v[2]);
      v3u(U.uCam, frame.cam); v3u(U.uSun, frame.sun); v3u(U.uSunCol, frame.sunCol || [1, 1, 1]);
      v3u(U.uSky, frame.sky); v3u(U.uGround, frame.ground); gl.uniform1f(U.uAmb, frame.amb ?? 0.6);
      v3u(U.uFog, frame.fog); gl.uniform2fv(U.uFogR, frame.fogR);
      units.forEach((n, i) => gl.uniform1i(U[n], i));
      gl.uniform1i(U.uPal, 5);
      gl.enable(gl.DEPTH_TEST);
      active = true;
    },
    /** Restores what the caller's toon pass expects: its program, the default VAO, no culling or blending. */
    end(prevProgram) {
      if (!active) return;
      active = false;
      gl.bindVertexArray(null);
      gl.disable(gl.CULL_FACE); gl.disable(gl.BLEND); gl.depthMask(true);
      for (let i = 5; i >= 0; i--) { gl.activeTexture(gl.TEXTURE0 + i); gl.bindTexture(gl.TEXTURE_2D, null); }
      if (prevProgram) gl.useProgram(prevProgram);
    },
    /**
     * Draws a model with world matrix M. o: { tint, tint2 (linear rgb), pattern (0 plain, 1 dots, 2 stripes), alpha (screen-door below 1), fade:[near,far]
     * (dissolve close to the camera), glow (rgb emission), dull (0..1 grey), time + clip (animation), pose(part) -> 4x4 local matrix of a split part
     * (about its pivot), hide: Set of part names, partBase(part) -> world matrix used for that part in place of M (null: M; Santa's team
     * places every reindeer pair on its own frame) }.
     */
    draw(model, M, o = {}) {
      const wasActive = active;
      if (!wasActive) r.begin();
      const tint = o.tint || [1, 1, 1];
      const t2 = o.tint2 || tint, gw = o.glow || [0, 0, 0];
      gl.uniform3f(U.uTint, tint[0], tint[1], tint[2]); gl.uniform3f(U.uTint2, t2[0], t2[1], t2[2]); gl.uniform1f(U.uPattern, o.pattern || 0);
      gl.uniform1f(U.uAlpha, o.alpha ?? 1); gl.uniform3f(U.uGlow, gw[0], gw[1], gw[2]); gl.uniform1f(U.uDull, o.dull || 0);
      gl.uniform2fv(U.uFade, o.fade || [0, 0]);
      const posed = model.clips.size && model._anim.chains.size ? poseAnimated(model, o.clip, o.time || 0) : null;
      const pal = model.palette;
      // a baked static model (bakeStatic) with the identity matrix: its palette texture already holds it, no upload
      if (model.staticPal && M === model.staticPal) { gl.activeTexture(gl.TEXTURE5); gl.bindTexture(gl.TEXTURE_2D, model.palTex); }
      else {
        for (const p of model.parts) {
          if (o.hide && o.hide.has(p.name)) { pal.fill(0, p.index * 16, p.index * 16 + 16); continue; }
          const Mp = (o.partBase && o.partBase(p)) || M;
          if (p.kind === 'root') M2.set(Mp);
          else if (p.kind === 'anim') mMul(M2, Mp, posed ? posed.get(p.node) : mIdent(P2));
          else {
            mMul(M2, Mp, mTranslate(p.pivot));
            const L = o.pose ? o.pose(p.name, p) : null;
            if (L) mMul(M2, M2, L);
          }
          pal.set(M2, p.index * 16);
        }
        gl.activeTexture(gl.TEXTURE5); gl.bindTexture(gl.TEXTURE_2D, model.palTex);
        gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, 0, 4, model.parts.length, gl.RGBA, gl.FLOAT, pal);
      }
      {
        for (const b of model.batches) {
          const t = b.t;
          const has = [t.base?.tex ? 1 : 0, t.nrm?.tex ? 1 : 0, t.mr?.tex ? 1 : 0, t.emi?.tex ? 1 : 0];
          gl.uniform4fv(U.uHas, has); gl.uniform1f(U.uHasOcc, !t.occ?.tex ? 0 : t.occ.tex === t.mr?.tex ? 2 : 1);
          gl.uniform1f(U.uNrmScale, b.nrmScale); gl.uniform1f(U.uOccStr, t.occ?.tex ? b.occStr : 1); gl.uniform1f(U.uDeriveTan, b.hasTan ? 0 : 1);
          gl.uniform1f(U.uMask, b.alphaMode === 'MASK' ? b.cutoff : 0);
          [t.base, t.nrm, t.mr, t.emi, t.occ].forEach((x, i) => { gl.activeTexture(gl.TEXTURE0 + i); gl.bindTexture(gl.TEXTURE_2D, x?.tex || white); });
          if (b.doubleSided) gl.disable(gl.CULL_FACE); else { gl.enable(gl.CULL_FACE); gl.cullFace(gl.BACK); }
          const blend = b.alphaMode === 'BLEND';
          gl.uniform1f(U.uBlend, blend ? 1 : 0);
          if (blend) { gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false); }
          gl.bindVertexArray(b.vao);
          gl.drawElements(gl.TRIANGLES, b.count, b.type, 0);
          if (blend) { gl.disable(gl.BLEND); gl.depthMask(true); }
          drawn++; tris += b.count / 3;
        }
      }
      gl.bindVertexArray(null);
      if (!wasActive) r.end();
    },
  };
  byGl.set(variant, r);
  return r;
}
