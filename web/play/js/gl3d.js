// Party Elephant phone page: shared plain-WebGL helpers (no library): colour, 4x4 matrices, quaternions, the Geo mesh
// builder, shader compile and buffer upload, slot colours. Used by sizzle3d.js (Sizzle Cube) and rally3d.js (Jingle Rally).
export const DEG = Math.PI / 180;

// ---- palette (sRGB hex → linear) ----
export const lin1 = (c) => (c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4));
export function hex(h, a = 1) {
  const n = parseInt(h.replace('#', ''), 16);
  return [lin1(((n >> 16) & 255) / 255), lin1(((n >> 8) & 255) / 255), lin1((n & 255) / 255), a];
}

// ================================================================ math (column-major 4x4, quaternions [x, y, z, w])
export const tmpM = new Float32Array(16);
export function mIdent(o = new Float32Array(16)) { o.fill(0); o[0] = o[5] = o[10] = o[15] = 1; return o; }
export function mMul(o, a, b) {
  for (let c = 0; c < 4; c++) for (let r = 0; r < 4; r++)
    tmpM[c * 4 + r] = a[r] * b[c * 4] + a[4 + r] * b[c * 4 + 1] + a[8 + r] * b[c * 4 + 2] + a[12 + r] * b[c * 4 + 3];
  o.set(tmpM);
  return o;
}
export function mTRS(o, t, q, s) {
  const [x, y, z, w] = q;
  const sx = typeof s === 'number' ? s : s[0], sy = typeof s === 'number' ? s : s[1], sz = typeof s === 'number' ? s : s[2];
  const x2 = x + x, y2 = y + y, z2 = z + z, xx = x * x2, xy = x * y2, xz = x * z2, yy = y * y2, yz = y * z2, zz = z * z2;
  const wx = w * x2, wy = w * y2, wz = w * z2;
  o[0] = (1 - (yy + zz)) * sx; o[1] = (xy + wz) * sx; o[2] = (xz - wy) * sx; o[3] = 0;
  o[4] = (xy - wz) * sy; o[5] = (1 - (xx + zz)) * sy; o[6] = (yz + wx) * sy; o[7] = 0;
  o[8] = (xz + wy) * sz; o[9] = (yz - wx) * sz; o[10] = (1 - (xx + yy)) * sz; o[11] = 0;
  o[12] = t[0]; o[13] = t[1]; o[14] = t[2]; o[15] = 1;
  return o;
}
export function mPersp(o, fovy, aspect, near, far) {
  const f = 1 / Math.tan(fovy / 2), nf = 1 / (near - far);
  o.fill(0); o[0] = f / aspect; o[5] = f; o[10] = (far + near) * nf; o[11] = -1; o[14] = 2 * far * near * nf;
  mPersp.last = aspect; mPersp.n = (mPersp.n || 0) + 1;       // the newest projection's aspect and a count (web/test/view-aspect-test.mjs)
  return o;
}
export const v3 = {
  sub: (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]],
  add: (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]],
  scale: (a, k) => [a[0] * k, a[1] * k, a[2] * k],
  dot: (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2],
  cross: (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]],
  norm: (a) => { const l = Math.hypot(a[0], a[1], a[2]) || 1; return [a[0] / l, a[1] / l, a[2] / l]; },
  lerp: (a, b, k) => [a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, a[2] + (b[2] - a[2]) * k],
};
export function mLookAt(o, eye, at, up) {
  const z = v3.norm(v3.sub(eye, at)), x = v3.norm(v3.cross(up, z)), y = v3.cross(z, x);
  o[0] = x[0]; o[1] = y[0]; o[2] = z[0]; o[3] = 0;
  o[4] = x[1]; o[5] = y[1]; o[6] = z[1]; o[7] = 0;
  o[8] = x[2]; o[9] = y[2]; o[10] = z[2]; o[11] = 0;
  o[12] = -v3.dot(x, eye); o[13] = -v3.dot(y, eye); o[14] = -v3.dot(z, eye); o[15] = 1;
  return o;
}
/** Rotates vector v by quaternion q. */
export function qRot(q, v) {
  const [x, y, z, w] = q;
  const tx = 2 * (y * v[2] - z * v[1]), ty = 2 * (z * v[0] - x * v[2]), tz = 2 * (x * v[1] - y * v[0]);
  return [v[0] + w * tx + y * tz - z * ty, v[1] + w * ty + z * tx - x * tz, v[2] + w * tz + x * ty - y * tx];
}
export const qConj = (q) => [-q[0], -q[1], -q[2], q[3]];
export function qAxis(ax, ay, az, ang) { const s = Math.sin(ang / 2); return [ax * s, ay * s, az * s, Math.cos(ang / 2)]; }
export function qNorm(q) { const l = Math.hypot(q[0], q[1], q[2], q[3]) || 1; return [q[0] / l, q[1] / l, q[2] / l, q[3] / l]; }
export function qSlerp(a, b, t) {
  let d = a[0] * b[0] + a[1] * b[1] + a[2] * b[2] + a[3] * b[3];
  let bb = b;
  if (d < 0) { d = -d; bb = [-b[0], -b[1], -b[2], -b[3]]; }
  if (d > 0.9995) return qNorm([a[0] + (bb[0] - a[0]) * t, a[1] + (bb[1] - a[1]) * t, a[2] + (bb[2] - a[2]) * t, a[3] + (bb[3] - a[3]) * t]);
  const th = Math.acos(d), s = Math.sin(th), ka = Math.sin((1 - t) * th) / s, kb = Math.sin(t * th) / s;
  return [a[0] * ka + bb[0] * kb, a[1] * ka + bb[1] * kb, a[2] * ka + bb[2] * kb, a[3] * ka + bb[3] * kb];
}
/** Godot Basis.FromEuler (order YXZ), degrees → quaternion. */
export function qEuler(dx, dy, dz) {
  const qx = qAxis(1, 0, 0, dx * DEG), qy = qAxis(0, 1, 0, dy * DEG), qz = qAxis(0, 0, 1, dz * DEG);
  return qMul(qMul(qy, qx), qz);
}
export function qMul(a, b) {
  return [a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1], a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
    a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3], a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2]];
}
export const clamp = (v, a, b) => (v < a ? a : v > b ? b : v);
export const lerp = (a, b, k) => a + (b - a) * k;
export const rand = (a, b) => a + Math.random() * (b - a);

// ================================================================ mesh building (like MgMesh)
export class Geo {
  constructor() { this.pos = []; this.nrm = []; this.col = []; this.idx = []; this.extra = null; }
  get count() { return this.pos.length / 3; }
  /** Appends local vertices (positions, normals) transformed by t/q/s with one colour. */
  add(p, n, idx, t = [0, 0, 0], q = [0, 0, 0, 1], s = [1, 1, 1], col = [1, 1, 1, 1]) {
    const base = this.count;
    for (let i = 0; i < p.length; i += 3) {
      const v = qRot(q, [p[i] * s[0], p[i + 1] * s[1], p[i + 2] * s[2]]);
      this.pos.push(v[0] + t[0], v[1] + t[1], v[2] + t[2]);
      const nn = v3.norm(qRot(q, [n[i] / s[0], n[i + 1] / s[1], n[i + 2] / s[2]]));
      this.nrm.push(nn[0], nn[1], nn[2]);
      this.col.push(col[0], col[1], col[2], col[3]);
    }
    for (const i of idx) this.idx.push(base + i);
    return this;
  }
  box(size, at, col, rot) {
    const [hx, hy, hz] = [size[0] / 2, size[1] / 2, size[2] / 2];
    const p = [], n = [], idx = [];
    const faces = [[1, 0, 0], [-1, 0, 0], [0, 1, 0], [0, -1, 0], [0, 0, 1], [0, 0, -1]];
    for (const f of faces) {
      const u = Math.abs(f[1]) > 0.5 ? [1, 0, 0] : [0, 1, 0];
      const w = v3.cross(f, u);
      const b = p.length / 3;
      for (const [a, c] of [[-1, -1], [1, -1], [1, 1], [-1, 1]]) {
        const v = [f[0] + u[0] * a + w[0] * c, f[1] + u[1] * a + w[1] * c, f[2] + u[2] * a + w[2] * c];
        p.push(v[0] * hx, v[1] * hy, v[2] * hz); n.push(...f);
      }
      idx.push(b, b + 1, b + 2, b, b + 2, b + 3);
    }
    return this.add(p, n, idx, at, rot ? qEuler(...rot) : undefined, undefined, col);
  }
  cyl(rTop, rBot, h, at, col, segs = 20, rot, caps = true) {
    const p = [], n = [], idx = [];
    const slope = (rBot - rTop) / h;
    for (let i = 0; i <= segs; i++) {
      const a = (i / segs) * Math.PI * 2, c = Math.cos(a), s = Math.sin(a);
      const nn = v3.norm([c, slope, s]);
      p.push(c * rTop, h / 2, s * rTop, c * rBot, -h / 2, s * rBot); n.push(...nn, ...nn);
      if (i < segs) { const b = i * 2; idx.push(b, b + 1, b + 3, b, b + 3, b + 2); }
    }
    if (caps) for (const [y, r, ny] of [[h / 2, rTop, 1], [-h / 2, rBot, -1]]) {
      const b = p.length / 3;
      p.push(0, y, 0); n.push(0, ny, 0);
      for (let i = 0; i <= segs; i++) { const a = (i / segs) * Math.PI * 2; p.push(Math.cos(a) * r, y, Math.sin(a) * r); n.push(0, ny, 0); }
      for (let i = 0; i < segs; i++) idx.push(b, b + 1 + i, b + 2 + i);
    }
    return this.add(p, n, idx, at, rot ? qEuler(...rot) : undefined, undefined, col);
  }
  sphere(r, at, col, scale = [1, 1, 1], segs = 16) {
    const p = [], n = [], idx = [], rings = Math.max(4, segs >> 1);
    for (let j = 0; j <= rings; j++) {
      const th = (j / rings) * Math.PI;
      for (let i = 0; i <= segs; i++) {
        const ph = (i / segs) * Math.PI * 2;
        const v = [Math.sin(th) * Math.cos(ph), Math.cos(th), Math.sin(th) * Math.sin(ph)];
        p.push(v[0] * r, v[1] * r, v[2] * r); n.push(...v);
        if (j < rings && i < segs) { const a = j * (segs + 1) + i, b = a + segs + 1; idx.push(a, b, a + 1, a + 1, b, b + 1); }
      }
    }
    return this.add(p, n, idx, at, undefined, scale, col);
  }
  capsule(r, h, at, col, rot) {
    const q = rot ? qEuler(...rot) : [0, 0, 0, 1];
    const mid = Math.max(0, h - 2 * r);
    this.cyl(r, r, mid, at, col, 12, rot, false);
    for (const sgn of [1, -1]) this.sphere(r, v3.add(at, qRot(q, [0, sgn * mid / 2, 0])), col, [1, 1, 1], 12);
    return this;
  }
  /** Surface of revolution about Y; profile [[r, y], …] with per-point colours; smooth normals (outward = left of travel). */
  lathe(prof, cols, segs) {
    const base = this.count, m = prof.length;
    for (let i = 0; i <= segs; i++) {
      const a = (i / segs) * Math.PI * 2, c = Math.cos(a), s = Math.sin(a);
      for (let k = 0; k < m; k++) {
        const pa = prof[Math.max(0, k - 1)], pb = prof[Math.min(m - 1, k + 1)];
        const tr = pb[0] - pa[0], ty = pb[1] - pa[1], l = Math.hypot(tr, ty) || 1;
        const nr = -ty / l, ny = tr / l;
        this.pos.push(c * prof[k][0], prof[k][1], s * prof[k][0]);
        this.nrm.push(c * nr, ny, s * nr);
        this.col.push(...cols[k]);
        if (i < segs && k < m - 1) { const v = base + i * m + k, w = v + m; this.idx.push(v, w, v + 1, v + 1, w, w + 1); }
      }
    }
    return this;
  }
}

// ================================================================ GL
export const ATTR = { aPos: 0, aNrm: 1, aCol: 2, aUv: 3, aJ: 4, aW: 5, aFace: 6 };

export function compile(gl, vs, fs) {
  const mk = (type, src) => {
    const s = gl.createShader(type);
    gl.shaderSource(s, src);
    gl.compileShader(s);
    if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error('shader: ' + gl.getShaderInfoLog(s));
    return s;
  };
  const p = gl.createProgram();
  gl.attachShader(p, mk(gl.VERTEX_SHADER, vs));
  gl.attachShader(p, mk(gl.FRAGMENT_SHADER, fs));
  for (const [n, i] of Object.entries(ATTR)) gl.bindAttribLocation(p, i, n);
  gl.linkProgram(p);
  if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error('link: ' + gl.getProgramInfoLog(p));
  const u = {};
  const n = gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS);
  for (let i = 0; i < n; i++) {
    const info = gl.getActiveUniform(p, i);
    const name = info.name.replace(/\[0\]$/, '');
    u[name] = gl.getUniformLocation(p, info.name);
  }
  return { p, u };
}

/** A static mesh from a Geo (float attributes) or from typed arrays (avatar). */
export function upload(gl, attrs, idx) {
  const list = [], sharedBufs = {};
  for (const a of attrs) {
    let buf = a.shared ? sharedBufs[a.shared] : null;
    if (!buf) {
      buf = gl.createBuffer();
      gl.bindBuffer(gl.ARRAY_BUFFER, buf);
      gl.bufferData(gl.ARRAY_BUFFER, a.data, gl.STATIC_DRAW);
      if (a.shared) sharedBufs[a.shared] = buf;
    }
    list.push({ ...a, buf, data: null });
  }
  const ib = gl.createBuffer();
  gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, ib);
  gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, idx, gl.STATIC_DRAW);
  return { attrs: list, ib, count: idx.length, type: idx instanceof Uint32Array ? gl.UNSIGNED_INT : gl.UNSIGNED_SHORT };
}
export function geoMesh(gl, g, extra = []) {
  const n = g.count;
  const gl2 = typeof WebGL2RenderingContext !== 'undefined' && gl instanceof WebGL2RenderingContext;
  if (n > 65535 && !gl2 && !gl.getExtension('OES_element_index_uint')) throw new Error('mesh too big');
  const attrs = [
    { loc: ATTR.aPos, data: new Float32Array(g.pos), size: 3, type: gl.FLOAT },
    { loc: ATTR.aNrm, data: new Float32Array(g.nrm), size: 3, type: gl.FLOAT },
    { loc: ATTR.aCol, data: new Float32Array(g.col), size: 4, type: gl.FLOAT },
    ...extra.map((e) => ({ ...e, type: gl.FLOAT })),
  ];
  return upload(gl, attrs, n > 65535 ? new Uint32Array(g.idx) : new Uint16Array(g.idx));
}

// ================================================================ tiling textures (ground, walls, track: world-space UVs in the caller's shader)
/**
 * The URL of a texture at a graphics level's size. `texSize` 512 (the Standard / Low levels, gpucaps modelsMode().tex): the half-size copy
 * of the shared library (`textures/lib/` -> `textures/lib_512/`, as glb.js), and `{size}` in the URL becomes '512' (else '1024'), so a
 * set of your own can ship as `foo_{size}.webp`.
 */
export function tieredTextureUrl(url, texSize = 1024) {
  const half = texSize && texSize <= 512;
  let u = half ? url.replace(/(^|\/)textures\/lib\//, '$1textures/lib_512/') : url;
  return u.replace(/\{size\}/g, half ? '512' : '1024');
}
const tiledCache = new WeakMap();
/**
 * Loads an image (WebP / JPEG / PNG) into a repeating, mipmapped texture: one per context, URL and colour space (cached; a failed load is
 * retried by the next call). Resolves { tex, w, h, url } once it is on the GPU (null when the context was lost meanwhile); rejects when the
 * fetch or the decode fails, so the caller keeps its untextured look.
 *   opts: srgb (colour maps: SRGB8_ALPHA8 on WebGL2; WebGL1 stores the bytes as they are and the shader decodes), texSize (tieredTextureUrl),
 *         maxSize (px: resized after decoding), wrap ('repeat' | 'clamp' | 'mirror'), aniso (max anisotropy, default 4)
 *   const t = await loadTiledTexture(gl, new URL('../tex/asphalt_d_{size}.webp', import.meta.url).href, { srgb: true, texSize: 512 });
 *   gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, t.tex);
 */
export function loadTiledTexture(gl, url, opts = {}) {
  const src = tieredTextureUrl(url, opts.texSize);
  let cache = tiledCache.get(gl);
  if (!cache) tiledCache.set(gl, cache = new Map());
  const key = src + '|' + (opts.srgb ? 's' : 'l') + '|' + (opts.maxSize || 0) + '|' + (opts.wrap || 'repeat');
  let p = cache.get(key);
  if (p) return p;
  p = (async () => {
    const r = await fetch(src, { cache: 'default' });
    if (!r.ok) throw new Error(`${r.status} ${src}`);
    const blob = await r.blob();
    let bmp = await createImageBitmap(blob, { premultiplyAlpha: 'none', colorSpaceConversion: 'none' });
    const gl2 = typeof WebGL2RenderingContext !== 'undefined' && gl instanceof WebGL2RenderingContext;
    let w = bmp.width, h = bmp.height;
    const pot = (n) => (n & (n - 1)) === 0;
    // the cap, and on WebGL1 the next lower power of two (mipmaps and REPEAT need it there)
    let tw = w, th = h;
    if (opts.maxSize && Math.max(w, h) > opts.maxSize) { const k = opts.maxSize / Math.max(w, h); tw = Math.max(1, Math.round(w * k)); th = Math.max(1, Math.round(h * k)); }
    if (!gl2 && (!pot(tw) || !pot(th))) { tw = 2 ** Math.floor(Math.log2(tw)); th = 2 ** Math.floor(Math.log2(th)); }
    if (tw !== w || th !== h) {
      const small = await createImageBitmap(bmp, { resizeWidth: tw, resizeHeight: th, resizeQuality: 'high', premultiplyAlpha: 'none', colorSpaceConversion: 'none' });
      bmp.close(); bmp = small; w = tw; h = th;
    }
    if (gl.isContextLost()) { bmp.close(); return null; }
    const t = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, t);
    gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
    if (gl2) gl.texImage2D(gl.TEXTURE_2D, 0, opts.srgb ? gl.SRGB8_ALPHA8 : gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, bmp);
    else gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, bmp);
    gl.generateMipmap(gl.TEXTURE_2D);
    const wrap = opts.wrap === 'clamp' ? gl.CLAMP_TO_EDGE : opts.wrap === 'mirror' ? gl.MIRRORED_REPEAT : gl.REPEAT;
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, wrap); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, wrap);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
    const an = gl.getExtension('EXT_texture_filter_anisotropic');
    if (an) gl.texParameterf(gl.TEXTURE_2D, an.TEXTURE_MAX_ANISOTROPY_EXT, Math.min(opts.aniso ?? 4, gl.getParameter(an.MAX_TEXTURE_MAX_ANISOTROPY_EXT)));
    gl.bindTexture(gl.TEXTURE_2D, null);
    bmp.close();
    tiledTextureStats.textures++; tiledTextureStats.bytes += blob.size;
    return { tex: t, w, h, url: src, srgb: !!opts.srgb && gl2 };
  })();
  p.catch(() => cache.delete(key));
  cache.set(key, p);
  return p;
}
/** Downloads by loadTiledTexture (textures, bytes), for the payload log. */
export const tiledTextureStats = { textures: 0, bytes: 0 };

// ================================================================ slot colours
export const SLOT_HUES = [['F2364B', 'FF9AA5', 'A3182B'], ['38B6FF', 'A5DDFF', '1378B8'], ['FFC93C', 'FFE59A', 'B38600'], ['27B36A', '8FE0B4', '12754A'],
  ['8A5CF6', 'C6B0FB', '5330B0'], ['FF8A1F', 'FFC48A', 'B85A00'], ['FF6FA3', 'FFB9D2', 'C2356E'], ['14C8B8', '8BE6DC', '0B7F78'],
  ['3D6BFF', 'A3B8FF', '1F3BB3'], ['9BD53A', 'CDEB98', '5E8F12'], ['E24BD6', 'F2A8EC', '9A2191'], ['B5733C', 'DDB892', '6E4322']];
/** Mg.SlotColor / SlotColor2 / SlotTone for a 1-based slot number. */
export function slotColors(n) {
  const s = (((n | 0) - 1) % 36 + 36) % 36, hue = s % 12, tone = Math.floor(s / 12);
  const c = hex(SLOT_HUES[hue][tone]);
  const srgb = SLOT_HUES[hue][tone];
  let c2 = c;
  if (tone === 1) c2 = hex('FFFFFF');
  else if (tone === 2) { const v = parseInt(srgb, 16); const ch = [(v >> 16) & 255, (v >> 8) & 255, v & 255].map((x) => x / 255 + (1 - x / 255) * 0.35); c2 = [lin1(ch[0]), lin1(ch[1]), lin1(ch[2]), 1]; }
  return { c, c2, tone };
}

// ================================================================ culling and chunked static meshes
/** The 6 frustum planes (a, b, c, d; inside = a x + b y + c z + d >= 0, normalised) of a column-major view-projection matrix. */
export function frustumPlanes(vp, out = new Float32Array(24)) {
  const m = vp;
  const rows = [[m[3] + m[0], m[7] + m[4], m[11] + m[8], m[15] + m[12]], [m[3] - m[0], m[7] - m[4], m[11] - m[8], m[15] - m[12]],
    [m[3] + m[1], m[7] + m[5], m[11] + m[9], m[15] + m[13]], [m[3] - m[1], m[7] - m[5], m[11] - m[9], m[15] - m[13]],
    [m[3] + m[2], m[7] + m[6], m[11] + m[10], m[15] + m[14]], [m[3] - m[2], m[7] - m[6], m[11] - m[10], m[15] - m[14]]];
  for (let i = 0; i < 6; i++) {
    const [a, b, c, d] = rows[i], l = Math.hypot(a, b, c) || 1;
    out[i * 4] = a / l; out[i * 4 + 1] = b / l; out[i * 4 + 2] = c / l; out[i * 4 + 3] = d / l;
  }
  return out;
}
/** False when the sphere lies completely outside one of the planes. */
export function sphereVisible(planes, x, y, z, r) {
  for (let i = 0; i < 24; i += 4) if (planes[i] * x + planes[i + 1] * y + planes[i + 2] * z + planes[i + 3] < -r) return false;
  return true;
}
/**
 * Splits a static Geo into spatial chunks (triangles grouped by the cell of their centroid, `cell` metres in x/z and `cellY` in y) and
 * uploads one mesh per chunk with its bounding sphere, so a renderer can skip what is outside the view frustum or beyond the fog.
 *   const cm = chunkGeo(gl, geo, 40);   cm.draw(drawMesh, planes, camX, camY, camZ, maxDist) -> { drawn, total, tris, verts }
 */
export function chunkGeo(gl, g, cell = 40, cellY = cell) {
  const groups = new Map(), nt = g.idx.length / 3;
  for (let t = 0; t < nt; t++) {
    const a = g.idx[t * 3], b = g.idx[t * 3 + 1], c = g.idx[t * 3 + 2];
    const cx = (g.pos[a * 3] + g.pos[b * 3] + g.pos[c * 3]) / 3, cy = (g.pos[a * 3 + 1] + g.pos[b * 3 + 1] + g.pos[c * 3 + 1]) / 3, cz = (g.pos[a * 3 + 2] + g.pos[b * 3 + 2] + g.pos[c * 3 + 2]) / 3;
    const key = Math.floor(cx / cell) * 1e6 + Math.floor(cz / cell) * 1e3 + Math.floor(cy / cellY);
    let l = groups.get(key); if (!l) groups.set(key, l = []);
    l.push(t);
  }
  const chunks = []; let tris = 0, verts = 0;
  for (const list of groups.values()) {
    const sub = new Geo(), map = new Map();
    let x0 = Infinity, y0 = Infinity, z0 = Infinity, x1 = -Infinity, y1 = -Infinity, z1 = -Infinity;
    for (const t of list) for (let j = 0; j < 3; j++) {
      const v = g.idx[t * 3 + j];
      let n = map.get(v);
      if (n === undefined) {
        n = sub.count; map.set(v, n);
        const x = g.pos[v * 3], y = g.pos[v * 3 + 1], z = g.pos[v * 3 + 2];
        sub.pos.push(x, y, z); sub.nrm.push(g.nrm[v * 3], g.nrm[v * 3 + 1], g.nrm[v * 3 + 2]); sub.col.push(g.col[v * 4], g.col[v * 4 + 1], g.col[v * 4 + 2], g.col[v * 4 + 3]);
        if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; if (z < z0) z0 = z; if (z > z1) z1 = z;
      }
      sub.idx.push(n);
    }
    const cx = (x0 + x1) / 2, cy = (y0 + y1) / 2, cz = (z0 + z1) / 2;
    chunks.push({ mesh: geoMesh(gl, sub), cx, cy, cz, r: Math.hypot(x1 - x0, y1 - y0, z1 - z0) / 2, tris: list.length, verts: sub.count });
    tris += list.length; verts += sub.count;
  }
  return {
    chunks, tris, verts, total: chunks.length,
    /** Draws the chunks that are inside the frustum and within maxDist of the camera (their nearest point). */
    draw(drawMesh, planes, camX, camY, camZ, maxDist = Infinity) {
      let drawn = 0, dtris = 0, dverts = 0;
      for (const c of chunks) {
        if (Math.hypot(c.cx - camX, c.cy - camY, c.cz - camZ) - c.r > maxDist) continue;
        if (planes && !sphereVisible(planes, c.cx, c.cy, c.cz, c.r)) continue;
        drawMesh(c.mesh); drawn++; dtris += c.tris; dverts += c.verts;
      }
      return { drawn, total: chunks.length, tris: dtris, verts: dverts };
    },
  };
}
