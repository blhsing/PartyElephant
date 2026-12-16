// Party Elephant phone page: the textured scenery of the Rally view on the Standard and High graphics levels (docs/PHONE_MODELS.md "Scenery").
// Low and Basic keep the flat vertex-coloured world of rally3d.js. The pieces, all from the TV's own art:
//   ground     the TV's CC0 surface sets (RallySurfaces: snow, packed snow, ice, planks, cobbles, steel, gingerbread, asphalt, rock, dirt, gravel) as one
//              texture array (game/assets/minigames/rally/phone/surf_*.jpg, tools/phone_surface_textures.py): 256 px albedo on Standard, 512 px albedo
//              and normal maps on High. A vertex asks for a layer through its colour alpha (2 + layer; below 1.5 the old meaning: slot tints and plain
//              colour), the texture modulates the vertex colour around the layer's mean as on the TV (rally_surf.gdshaderinc), triplanar, fading out
//              with distance. The look (layer per surface, colours, tiling, sky, props) is rallylook.js.
//   terrain    the TV's height field (rallyterrain.js): rolling snow, embankments, ravines, frozen lakes and the mountains at the rim, in place of the
//              flat ground plane. Its fog thins with height, so the mountains stand above the valley haze.
//   sky        a dome (one full-screen triangle): the TV's dome colours by time of day, the sun's glow, stars at night; the fog colour at the horizon.
//   props      the roadside pack (assets-src/rally/phone_props_pack.py: the TV's firs, snowmen, lamp posts, presents, rocks... decimated, one atlas)
//              on the server's obstacles and scattered beyond the verges, merged per 40 m chunk (glb.js bakeStatic: one draw per material per chunk),
//              near models within NEAR_RANGE and the firs' impostor cards beyond.
import { hex, compile, Geo, mTRS, qAxis, chunkGeo, DEG } from './gl3d.js';
import { loadGlb, bakeStatic, mInvert } from './glb.js';
import { TerrainField, buildTerrainGeo } from './rallyterrain.js';
import { OBSTACLE_KINDS } from './rallytrack.js';
import { SKY, LAYERS, SURFACES, SCATTER, OBSTACLES, MOUNDS } from './rallylook.js';

const DIR = (f) => new URL('../models/rally/phone/' + f, import.meta.url).href;
/** Chunk-centre distance (m) inside which the props are drawn as full models; beyond it the firs are impostor cards. */
export const NEAR_RANGE = 80;
/** Props shorter than this (m) are not drawn past NEAR_RANGE. */
export const FAR_MIN_H = 2.4;
/** Distance (m) over which the ground textures fade to the plain vertex colour (the TV: 45 .. 140 m). */
export const TEX_FADE = [45, 140];
const PACK = 'rally_phone_props.glb';

// ---------------------------------------------------------------- the skin: surface name -> vertex colour with the layer code
const lin1 = (c) => (c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4));
const SKIN = Object.fromEntries(Object.entries(SURFACES).map(([k, v]) => { const c = hex(v.col); return [k, [c[0], c[1], c[2], 2 + (v.layer | 0)]]; }));
/** The textured colour of a surface name ([r, g, b, 2 + layer], linear), or null for an unknown name. */
export const skinCol = (name) => SKIN[name] || null;
/** Phone surface index (rallytrack.js SURF) -> look name. */
export const SURF_NAMES = ['road', 'snow', 'deepSnow', 'ice', 'icing', 'road', 'vergeSnow', 'mud', 'slush', 'oil', 'jelly', 'trailDirt'];
export const TRAIL_NAMES = { dirt: 'trailDirt', snowmobile: 'trailSnowmobile', creek: 'trailCreek', gravel: 'trailGravel' };
export const VERGE_NAMES = { snow: 'vergeSnow', grass: 'vergeGrass', frozen: 'vergeFrozen', rock: 'vergeRock' };
// the tunnels' palette (rallyworld.js TC: masonry, brick, rock lining, snow, ice, timber) -> texture layer; their colours stay as drawn
const TUNNEL_LAYERS = new Map(Object.entries({
  DCD5C7: 4, C9C1B2: 4, E6D3AC: 4, '8F939C': 8, '7F8591': 8, '8E3B2B': 4, '7A3328': 4, A5A9B6: 8, '979BAA': 8, '6F6A64': 8, A9ADBA: 8, '9498A7': 8,
  F2F6FF: 0, E4ECF8: 0, C9C2B4: 4, A9D8F2: 2, BFE4F8: 2, BFE9FF: 2, '9C9488': 8, '8D867C': 8, '6E5038': 3, '7C5B40': 3,
}).map(([h, l]) => [hex(h).slice(0, 3).map((v) => v.toFixed(4)).join(), l]));
/** Gives the vertices from `from` on of a Geo (tunnel bores and mouths) the texture layer of their palette colour. */
export function skinTunnels(g, from) {
  for (let i = from * 4; i < g.col.length; i += 4) {
    const l = TUNNEL_LAYERS.get(g.col[i].toFixed(4) + ',' + g.col[i + 1].toFixed(4) + ',' + g.col[i + 2].toFixed(4));
    if (l !== undefined) g.col[i + 3] = 2 + l;
  }
}
// the snow's colour by time of day (RallyAtmosphere Look.Snow, a little dimmer at night as the TV's exposure): d 0, 0.5, 0.78, 1
const SNOW_LIGHT = [[0, [0.93, 0.96, 1]], [0.5, [1, 0.89, 0.8]], [0.78, [0.72, 0.7, 0.82]], [1, [0.56, 0.62, 0.78]]];
function snowLight(d) {
  let i = 0; while (i < SNOW_LIGHT.length - 2 && d > SNOW_LIGHT[i + 1][0]) i++;
  const [da, a] = SNOW_LIGHT[i], [db, b] = SNOW_LIGHT[i + 1];
  let t = Math.max(0, Math.min(1, (d - da) / (db - da))); t = t * t * (3 - 2 * t);
  return a.map((v, j) => v + (b[j] - v) * t);
}

// ---------------------------------------------------------------- shaders
const WVS = `#version 300 es
in vec3 aPos; in vec3 aNrm; in vec4 aCol;
uniform mat4 uVP; uniform mat4 uModel; uniform vec3 uCam;
out vec3 vN; out vec3 vW; out vec3 vC; flat out float vL; out float vD;
void main() {
  vec4 w = uModel * vec4(aPos, 1.0);
  vW = w.xyz; vN = (uModel * vec4(aNrm, 0.0)).xyz; vC = aCol.rgb; vL = aCol.a; vD = distance(w.xyz, uCam);
  gl_Position = uVP * w;
}`;
const WFS = `#version 300 es
precision highp float; precision mediump sampler2DArray;
uniform sampler2DArray uAlb; uniform sampler2DArray uNrm;
uniform vec3 uMean[11]; uniform vec4 uLay[11];
uniform float uNormalOn; uniform vec2 uTexFade; uniform float uFogLift;
uniform vec2 uFade; uniform vec3 uLight; uniform vec3 uTint; uniform vec3 uTint2; uniform vec3 uFog; uniform vec2 uFogR; uniform float uAmb; uniform float uEmit; uniform float uAlpha; uniform vec3 uSunC; uniform vec3 uCam;
in vec3 vN; in vec3 vW; in vec3 vC; flat in float vL; in float vD;
out vec4 o;
float h21(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vn(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f); return mix(mix(h21(i), h21(i + vec2(1, 0)), f.x), mix(h21(i + vec2(0, 1)), h21(i + vec2(1, 1)), f.x), f.y); }
void main() {
  if (uFade.y > uFade.x) {
    float th = clamp((vD - uFade.x) / (uFade.y - uFade.x), 0.3, 1.0);
    vec2 q = mod(floor(gl_FragCoord.xy), 4.0);
    float b = (mod(q.x * 5.0 + q.y * 3.0 + floor(q.y * 0.5) * 7.0, 16.0) + 0.5) / 16.0;
    if (th < b) discard;
  }
  vec3 base = vL < 0.55 ? uTint : (vL < 0.85 ? uTint2 : vC);
  vec3 n = normalize(vN);
  float tf = 1.0 - smoothstep(uTexFade.x, uTexFade.y, vD);
  float spec = 0.0;
  if (vL > 1.5 && tf > 0.0) {
    int L = int(vL - 1.5);
    vec4 lay = uLay[L]; float sc = lay.x, fl = float(L);
    vec3 w = pow(abs(n), vec3(4.0)); w /= (w.x + w.y + w.z + 1e-4);
    vec3 c = vec3(0.0); vec2 nx = vec2(0.0), ny = vec2(0.0), nz = vec2(0.0);
    bool nm = uNormalOn > 0.5;
    if (w.y > 0.02) { vec3 u = vec3(vW.xz * sc, fl); c += texture(uAlb, u).rgb * w.y; if (nm) ny = texture(uNrm, u).rg * 2.0 - 1.0; }
    if (w.x > 0.02) { vec3 u = vec3(vW.zy * sc, fl); c += texture(uAlb, u).rgb * w.x; if (nm) nx = texture(uNrm, u).rg * 2.0 - 1.0; }
    if (w.z > 0.02) { vec3 u = vec3(vW.xy * sc, fl); c += texture(uAlb, u).rgb * w.z; if (nm) nz = texture(uNrm, u).rg * 2.0 - 1.0; }
    vec3 ratio = pow(clamp(c / max(uMean[L], vec3(0.02)), vec3(0.25), vec3(2.4)), vec3(L == 7 || L == 1 ? 1.7 : 1.1));
    base *= mix(vec3(1.0), ratio, lay.y * tf);
    if (L == 7 || L == 1) {
      // worn road (rally_world.gdshader): patchy wear at 3 to 12 m, coarse grit and a scatter of snow crystals and salt, fading with distance
      float macro = vn(vW.xz * 0.33) * 0.55 + vn(vW.xz * 1.6 + 3.0) * 0.45;
      base *= mix(1.0, 0.66 + 0.75 * macro, max(tf, 0.5));
      base *= mix(1.0, 0.9 + 0.2 * h21(floor(vW.xz * 70.0)), tf * tf);
      base = mix(base, vec3(0.78, 0.82, 0.9), step(0.972, h21(floor(vW.xz * 38.0 + 11.0))) * 0.55 * tf * tf);
    }
    if (nm) {
      vec3 pert = vec3(0.0, nx.y, nx.x) * w.x + vec3(ny.x, 0.0, ny.y) * w.y + vec3(nz.x, nz.y, 0.0) * w.z;
      n = normalize(n + pert * lay.z * tf * 1.7);
    }
    if (L == 2 || L == 5) spec = tf;             // ice and steel: a sun glint
  }
  float l = max(dot(n, uLight), 0.0);
  vec3 col = base * (uAmb + (1.0 - uAmb) * l) * uSunC;
  if (spec > 0.0) { vec3 v = normalize(uCam - vW), h = normalize(v + uLight); col += uSunC * pow(max(dot(n, h), 0.0), 48.0) * 0.35 * spec; }
  col = mix(col, base, uEmit);
  float f = clamp((vD - uFogR.x) / (uFogR.y - uFogR.x), 0.0, 1.0);
  f *= f;
  f *= 1.0 - uFogLift * 0.8 * smoothstep(8.0, 70.0, vW.y - uCam.y);  // the mountains stand above the valley haze
  o = vec4(pow(clamp(mix(col, uFog, f), 0.0, 1.0), vec3(1.0 / 2.2)), uAlpha);
}`;
const SVS = `#version 300 es
in vec3 aPos; out vec2 vP;
void main() { vP = aPos.xy; gl_Position = vec4(aPos.xy, 0.0, 1.0); }`;
const SFS = `#version 300 es
precision highp float;
uniform mat4 uInv; uniform vec3 uCam; uniform vec3 uSun;
uniform vec3 uFog; uniform vec3 uBottom; uniform vec3 uMid; uniform vec3 uTop; uniform vec3 uGlowCol; uniform float uGlow; uniform float uStars;
in vec2 vP; out vec4 o;
float h3(vec3 p) { return fract(sin(dot(p, vec3(127.1, 311.7, 74.7))) * 43758.5453); }
void main() {
  vec4 p = uInv * vec4(vP, 1.0, 1.0);
  vec3 d = normalize(p.xyz / p.w - uCam);
  float y = d.y;
  vec3 c = mix(uFog, uBottom, smoothstep(0.0, 0.1, y));
  c = mix(c, uMid, smoothstep(0.08, 0.38, y));
  c = mix(c, uTop, smoothstep(0.32, 0.95, y));
  float s = max(dot(d, uSun), 0.0);
  c += uGlowCol * uGlow * (pow(s, 6.0) * 0.35 + pow(s, 64.0) * 0.6) * smoothstep(-0.05, 0.05, y);
  if (uStars > 0.0 && y > 0.04) {
    vec3 q = d * 220.0, i = floor(q);
    float r = h3(i), m = smoothstep(0.42, 0.1, length(q - i - 0.5));
    c += vec3(0.9, 0.93, 1.0) * step(0.9965, r) * m * uStars * smoothstep(0.04, 0.3, y) * (0.5 + 0.5 * h3(i + 3.1));
  }
  o = vec4(pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2)), 1.0);
}`;

// ---------------------------------------------------------------- textures
/** A layered texture from a vertical strip of square layers (top = layer 0): sRGB colour, or a linear two-channel normal map (RG8), mipmapped, repeating, anisotropic. */
async function loadArray(gl, url, srgb) {
  const res = await fetch(url);
  if (!res.ok) throw new Error(url + ': ' + res.status);
  const blob = await res.blob(), bytes = blob.size;
  const bmp = await createImageBitmap(blob, { colorSpaceConversion: 'none', premultiplyAlpha: 'none' });
  const S = bmp.width, N = Math.round(bmp.height / S);
  const t = gl.createTexture();
  gl.bindTexture(gl.TEXTURE_2D_ARRAY, t);
  gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false);
  gl.texImage3D(gl.TEXTURE_2D_ARRAY, 0, srgb ? gl.SRGB8_ALPHA8 : gl.RG8, S, S, N, 0, srgb ? gl.RGBA : gl.RG, gl.UNSIGNED_BYTE, bmp);
  gl.generateMipmap(gl.TEXTURE_2D_ARRAY);
  gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
  gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
  gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_WRAP_S, gl.REPEAT);
  gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_WRAP_T, gl.REPEAT);
  const an = gl.getExtension('EXT_texture_filter_anisotropic');
  if (an) gl.texParameterf(gl.TEXTURE_2D_ARRAY, an.TEXTURE_MAX_ANISOTROPY_EXT, Math.min(4, gl.getParameter(an.MAX_TEXTURE_MAX_ANISOTROPY_EXT)));
  gl.bindTexture(gl.TEXTURE_2D_ARRAY, null);
  if (bmp.close) bmp.close();
  return { tex: t, size: S, layers: N, bytes, gpuBytes: Math.round(S * S * N * (srgb ? 4 : 2) * 1.333) };
}

// ---------------------------------------------------------------- placement helpers
const hash = (a, b) => { let h = (Math.imul(a | 0, 374761393) + Math.imul(b | 0, 668265263)) | 0; h = Math.imul(h ^ (h >>> 13), 1274126177); h ^= h >>> 16; return (h >>> 0) / 4294967296; };
function pickWeighted(mix, r) {
  let tot = 0; for (const w of Object.values(mix)) tot += w;
  let x = r * tot;
  for (const [k, w] of Object.entries(mix)) { x -= w; if (x <= 0) return k; }
  return Object.keys(mix)[0];
}
const farOf = (key) => (/^fir_(large|medium|small)/.test(key) ? key.replace(/^fir_(large|medium|small).*$/, 'fir_$1_far') : key);

/**
 * The prop instances of a track: { key, x, y, z, yaw, s } for the server's obstacles (OBSTACLES) and the roadside scatter (SCATTER[level]),
 * with a snow mound at the foot of the upright ones (MOUNDS). info: { key: { size: [x, y, z], radius } } of the pack. Deterministic.
 */
export function placeProps(model, tf, info, level) {
  const out = [], has = (k) => !!info[k];
  const put = (key, x, y, z, yaw, s, mound = true) => {
    if (!has(key)) return;
    out.push({ key, x, y, z, yaw, s });
    if (mound && MOUNDS.keys.includes(key) && has('snow_mound')) {
      const r = Math.max(0.5, Math.min(2.6, (info[key].radius || 1) * s * MOUNDS.radius)), mr = info.snow_mound.radius || 1;
      out.push({ key: 'snow_mound', x, y: y - 0.05, z, yaw: yaw * 1.7 + x, s: r / mr });
    }
  };
  // the server's solid props, where the sim has them
  const obs = model.obstacles;
  if (obs) obs.items.forEach((o, i) => {
    const kind = OBSTACLE_KINDS[o.kind], spec = kind && OBSTACLES[kind];
    if (!spec || !spec.keys.length) return;
    if (kind === 'trailFence' && o.variant !== 2) return;          // a fence bay is five colliders: the middle one carries the bay
    const key = spec.keys[Math.floor(hash(i, 7) * spec.keys.length) % spec.keys.length];
    if (!has(key)) return;
    const sz = info[key].size || [1, 1, 1];
    const s = (spec.by === 'height' ? (o.height || sz[1]) / Math.max(0.1, sz[1]) : spec.by === 'radius' ? (o.r || 1) * 2 / Math.max(0.1, Math.max(sz[0], sz[2])) : 1) * (spec.k || 1);
    const yaw = kind === 'trailFence' || kind === 'bannerPole' ? o.yaw : kind === 'giftPile' || kind === 'present' ? -o.yaw : hash(i, 11) * Math.PI * 2;
    put(key, o.x, o.y, o.z, yaw, Math.max(0.3, Math.min(3, s)));
  });
  // the scatter beyond the verges (main loop and shortcuts), on the terrain, clear of every road and ravine
  const sc = SCATTER[level] || SCATTER.standard;
  if (sc) for (const p of model.pieces) {
    const D = p.data, inGap = (u) => D.gaps.some((g) => u > g.u0 && u < g.u1);
    let n = 0;
    for (let s = 0; s < p.length; s += sc.spacing) for (const sgn of [-1, 1]) {
      n++;
      const r1 = hash(n + p.pieceIndex * 100003, 1), r2 = hash(n, 2 + p.pieceIndex), r3 = hash(n, 3), r4 = hash(n, 4);
      const c = p.positionAt(s + (r1 - 0.5) * sc.spacing, 0);
      if (inGap(c.u)) continue;
      const sec = D.sections[c.section], edge = sgn < 0 ? sec.leftEdge : sec.rightEdge;
      const lim = edge === 'verge' ? p.vergeLimit(c.section, c.half) + p.landAtS(s + (r1 - 0.5) * sc.spacing, sgn) : c.half + (edge === 'shoulder' ? sec.shoulderWidth : 0) + 1.5;
      const d = lim + sc.band[0] + r2 * (sc.band[1] - sc.band[0]);
      const x = c.x - c.tz * sgn * d, z = c.z + c.tx * sgn * d;
      const key = pickWeighted(sc.mix, r3);
      if (!has(key)) continue;
      const scale = sc.scale[0] + r4 * (sc.scale[1] - sc.scale[0]), rad = (info[key].radius || 1) * scale;
      if (tf.inPit(x, z, rad) || nearRoad(tf, x, z, rad + 1.2)) continue;
      const g = tf.height(x, z).h;
      put(key, x, g - 0.15, z, r1 * 6.283, scale);
    }
  }
  return out;
}
/** True when (x, z) lies within `m` m of any road's drawn ground (its verge limit), at any height. */
function nearRoad(tf, x, z, m) {
  const cx = Math.floor(x / 24), cz = Math.floor(z / 24);
  for (let gx = -2; gx <= 2; gx++) for (let gz = -2; gz <= 2; gz++) {
    const l = tf.grid.get((cx + gx) * 65536 + (cz + gz)); if (!l) continue;
    for (const i of l) { const s = tf.s[i]; if ((x - s.x) ** 2 + (z - s.z) ** 2 < (s.lim + m) ** 2) return true; }
  }
  return false;
}

// ---------------------------------------------------------------- the scenery of one view
/**
 * opts: { model, level: 'standard' | 'high', full (models3d set: its renderer draws the props), detail }. Returns null without WebGL2.
 * The ground textures and the prop pack load in the background; until then the ground is drawn in its plain colours and without props.
 */
export function createRallyScenery(gl, opts) {
  if (!(typeof WebGL2RenderingContext !== 'undefined' && gl instanceof WebGL2RenderingContext)) return null;
  const { model, level, full } = opts;
  const high = level === 'high';
  const prog = compile(gl, WVS, WFS), sky = compile(gl, SVS, SFS);
  const U = prog.u;
  const st = { texKB: 0, texGpuKB: 0, propsKB: 0, props: 0, propTris: 0, terrainTris: 0, buildMs: 0, draws: 0, propsReady: false, texReady: false };
  const t0 = performance.now();
  const tf = new TerrainField(model);
  const tg = buildTerrainGeo(tf, { cell: high ? 6 : 8, farCell: high ? 24 : 32, near: 70, surf: terrainSurf });
  const terrain = { near: chunkGeo(gl, tg.near, 48), far: chunkGeo(gl, tg.far, 160) };
  st.terrainTris = terrain.near.tris + terrain.far.tris;
  st.buildMs = Math.round(performance.now() - t0);
  const skyBuf = gl.createBuffer();
  gl.bindBuffer(gl.ARRAY_BUFFER, skyBuf);
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 0, 3, -1, 0, -1, 3, 0]), gl.STATIC_DRAW);
  let alb = null, nrm = null, means = null, off = false;
  const layU = new Float32Array(44), meanU = new Float32Array(33);
  LAYERS.forEach((l, i) => { layU[i * 4] = 1 / Math.max(0.5, l.tile); layU[i * 4 + 1] = l.detail; layU[i * 4 + 2] = l.normal ?? 0; });
  (async () => {
    const [m, a, n] = await Promise.all([fetch(DIR('surf_means.json')).then((r) => r.json()), loadArray(gl, DIR(high ? 'surf_albedo_512.jpg' : 'surf_albedo_256.jpg'), true),
      high ? loadArray(gl, DIR('surf_normal_512.jpg'), false) : Promise.resolve(null)]);
    if (off) return;
    means = m.means; means.forEach((c, i) => meanU.set(c, i * 3));
    alb = a; nrm = n; st.texReady = true;
    st.texKB = Math.round((a.bytes + (n ? n.bytes : 0)) / 1024); st.texGpuKB = Math.round((a.gpuBytes + (n ? n.gpuBytes : 0)) / 1024);
  })().catch((e) => console.warn('[scenery] ground textures', e));
  // the prop pack: placed once it is in, near and far bakes
  let near = null, far = null, pack = null;
  if (full) (async () => {
    const info = await fetch(DIR('rally_phone_props.json')).then((r) => r.json());
    const keys = Object.keys(info);
    const m = await loadGlb(gl, DIR(PACK), { cpu: true, split: keys, maxTex: high ? undefined : 512 });
    if (off) { m.destroy(); return; }
    pack = m;
    const sub = new Map();
    for (const k of keys) { const p = m.partByName.get(k); if (p) sub.set(k, subModel(m, p.index)); }
    const avail = Object.fromEntries(keys.filter((k) => sub.has(k)).map((k) => [k, info[k]]));
    const list = placeProps(model, tf, avail, level);
    const M = (it) => mTRS(new Float32Array(16), [it.x, it.y, it.z], qAxis(0, 1, 0, it.yaw), it.s);
    near = bakeStatic(gl, list.map((it) => ({ model: sub.get(it.key), M: M(it) })), { cell: 40 });
    // past NEAR_RANGE: the firs as their impostor cards and only the tall props (small ones are a few pixels there)
    // (a card is scaled to its near fir's height: the impostors are modelled taller than the firs they stand for)
    const hOf = (k) => ((info[k] && info[k].size) || [0, 1])[1];
    far = bakeStatic(gl, list.filter((it) => farOf(it.key) !== it.key || hOf(it.key) * it.s >= FAR_MIN_H).map((it) => {
      const fk = sub.has(farOf(it.key)) ? farOf(it.key) : it.key;
      return { model: sub.get(fk), M: M({ ...it, s: it.s * (fk === it.key ? 1 : hOf(it.key) / Math.max(0.1, hOf(fk))) }) };
    }).filter((x) => x.model), { cell: 40 });
    st.props = list.length; st.propTris = near.stats.tris; st.farTris = far.stats.tris; st.propsKB = Math.round((m.gpuBytes || 0) / 1024); st.propsReady = true;
    console.info(`[scenery] ${list.length} props, near ${near.stats.tris} tris in ${near.stats.chunks} chunks, far ${far.stats.tris} tris`);
  })().catch((e) => console.warn('[scenery] props', e));

  /** Uniforms shared with rally3d's own program (same names) plus the textures. */
  function useWorld(f) {
    gl.useProgram(prog.p);
    gl.uniformMatrix4fv(U.uVP, false, f.VP);
    gl.uniform3f(U.uCam, f.cam[0], f.cam[1], f.cam[2]);
    gl.uniform3f(U.uLight, f.light[0], f.light[1], f.light[2]);
    gl.uniform3f(U.uFog, f.fog[0], f.fog[1], f.fog[2]);
    gl.uniform2f(U.uFogR, f.fogR[0], f.fogR[1]);
    gl.uniform1f(U.uAmb, f.amb);
    const sl = snowLight(f.d || 0);
    gl.uniform3f(U.uSunC, f.tint[0] * sl[0], f.tint[1] * sl[1], f.tint[2] * sl[2]);
    gl.uniform3f(U.uTint, 1, 1, 1); gl.uniform3f(U.uTint2, 1, 1, 1);
    gl.uniform1f(U.uEmit, 0); gl.uniform1f(U.uAlpha, 1); gl.uniform2f(U.uFade, 0, 0); gl.uniform1f(U.uFogLift, 0);
    gl.uniform2f(U.uTexFade, alb ? TEX_FADE[0] : -2, alb ? TEX_FADE[1] : -1);
    gl.uniform4fv(U.uLay, layU); gl.uniform3fv(U.uMean, meanU);
    gl.uniform1f(U.uNormalOn, nrm ? 1 : 0);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D_ARRAY, alb ? alb.tex : null); gl.uniform1i(U.uAlb, 0);
    gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D_ARRAY, nrm ? nrm.tex : null); gl.uniform1i(U.uNrm, 1);
    gl.activeTexture(gl.TEXTURE0);
    return U;
  }

  /** The dome, before everything (no depth). f: { VP, cam, sun, fog, d } */
  function drawSky(f, bind) {
    const k = skyAt(f.d), inv = mInvert(new Float32Array(16), f.VP);
    if (!inv) return;
    gl.useProgram(sky.p);
    const u = sky.u;
    gl.uniformMatrix4fv(u.uInv, false, inv);
    gl.uniform3f(u.uCam, f.cam[0], f.cam[1], f.cam[2]); gl.uniform3f(u.uSun, f.sun[0], f.sun[1], f.sun[2]);
    gl.uniform3fv(u.uFog, f.fog.slice(0, 3)); gl.uniform3fv(u.uBottom, k.bottom); gl.uniform3fv(u.uMid, k.mid); gl.uniform3fv(u.uTop, k.top);
    gl.uniform3fv(u.uGlowCol, k.sunGlowCol); gl.uniform1f(u.uGlow, k.sunGlow); gl.uniform1f(u.uStars, k.stars);
    gl.disable(gl.DEPTH_TEST); gl.depthMask(false);
    bind({ attrs: [{ buf: skyBuf, loc: 0, size: 3, type: gl.FLOAT }], ib: null });
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    gl.depthMask(true); gl.enable(gl.DEPTH_TEST);
  }

  /** The terrain (inside useWorld): near grid to the fog's end, the far grid with its mountains well past it. */
  function drawTerrain(draw, planes, cam, fogFar, ownProgram = null) {
    if (!ownProgram) gl.uniform1f(U.uFogLift, 1);
    const a = terrain.near.draw(draw, planes, cam[0], cam[1], cam[2], fogFar * 1.6);
    const b = terrain.far.draw(draw, planes, cam[0], cam[1], cam[2], FAR_DIST);
    if (!ownProgram) gl.uniform1f(U.uFogLift, 0);
    return { chunks: a.drawn + b.drawn, tris: a.tris + b.tris };
  }

  /** The props (glb renderer of the full models; its frame was set by models3d.frame). */
  function drawProps(planes, cam, fogFar) {
    if (!near || !full) return { chunks: 0, draws: 0, tris: 0 };
    const r = full.renderer, prev = gl.getParameter(gl.CURRENT_PROGRAM);
    r.begin();
    const a = near.draw(r, { planes, cam, range: [0, NEAR_RANGE], maxDist: fogFar, fade: [2.5, 6.5] });
    const b = far.draw(r, { planes, cam, range: [NEAR_RANGE, 1e9], maxDist: fogFar });
    r.end(prev);
    return { chunks: a.chunks + b.chunks, draws: a.draws + b.draws, tris: a.tris + b.tris };
  }

  return {
    prog, terrainField: tf, stats: st, lite: false, useWorld, drawSky, drawTerrain, drawProps,
    destroy() { off = true; for (const b of [near, far]) if (b) b.destroy(); if (pack) pack.destroy(); for (const t of [alb, nrm]) if (t) gl.deleteTexture(t.tex); },
  };
}
/** How far (m) the far terrain (the mountains at the rim) is drawn; the view's far plane reaches it. */
export const FAR_DIST = 700;

/** The terrain's surface by ground kind, frozen lake, rockiness (0..1 above the snow line) and normal's y (steepness). */
function terrainSurf(kind, lake, rock, ny) {
  let name = kind === 1 ? 'terrainGrass' : kind === 3 ? 'terrainRock' : 'terrainSnow';
  if (lake > 0.5) name = 'terrainFrozen';
  if (rock > 0.45 || ny < 0.72) name = 'mountainRock';
  return SKIN[name] || [1, 1, 1, 1];
}

function skyAt(d) {
  d = Math.max(0, Math.min(1, Number.isFinite(d) ? d : 0));
  let i = 0; while (i < SKY.length - 2 && d > SKY[i + 1].d) i++;
  const a = SKY[i], b = SKY[i + 1];
  let t = (d - a.d) / Math.max(1e-6, b.d - a.d); t = Math.max(0, Math.min(1, t)); t = t * t * (3 - 2 * t);
  const L = (x, y) => x + (y - x) * t, V = (x, y) => x.map((v, j) => L(v, y[j]));
  return { top: V(a.top, b.top), mid: V(a.mid, b.mid), bottom: V(a.bottom, b.bottom), sunGlow: L(a.sunGlow, b.sunGlow), sunGlowCol: V(a.sunGlowCol, b.sunGlowCol), stars: L(a.stars, b.stars) };
}

/** One part of a model loaded with split (every vertex carries its part index) as a model of its own for bakeStatic. */
function subModel(m, partIndex) {
  const batches = [];
  for (const b of m.batches) {
    const f = b.cpu.f, I = b.cpu.idx, map = new Map(), nf = [], ni = [];
    for (let t = 0; t + 2 < I.length; t += 3) {
      if ((f[I[t] * 24 + 23] | 0) !== partIndex) continue;
      for (let j = 0; j < 3; j++) {
        const v = I[t + j];
        let n = map.get(v);
        if (n === undefined) { n = map.size; map.set(v, n); for (let q = 0; q < 24; q++) nf.push(q === 23 ? 0 : f[v * 24 + q]); }
        ni.push(n);
      }
    }
    if (ni.length) batches.push({ ...b, cpu: { key: b.cpu.key, f: new Float32Array(nf), idx: map.size > 65535 ? new Uint32Array(ni) : new Uint16Array(ni) } });
  }
  return { batches, partRest: [m.partRest[partIndex]] };
}
void DEG; void lin1; void Geo;
