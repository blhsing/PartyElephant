// Party Elephant phone page: Glide Academy in 3D, landscape (Party Elephant Online: no TV, so the phone redraws the TV's Glide screen,
// game/src/Minigames/Glide/GlideView.cs, and its HUD). Plain WebGL (no library), the phone 3D stack (gl3d.js, glb.js), fed by the server's
// `view` messages (GlidePhoneView, docs/PROTOCOL.md "Phone views") through glidestream.js (playback a little late, interpolated).
//   The scene, as the TV: the aurora sky (mg_sky) over a cloud sea (mg_clouds) with floating snow islands; the candy-cane ice tunnel
//   (glide_tunnel) with its ribbon rings (glide_ring) and string lights; wrapping-paper walls with round gaps (glide_wall), toy baubles and
//   striped giant ornaments (glide_ball), depth rings by obstacle kind, see-through copies of obstacles over the flock, dotted path
//   telegraphs and ghost rings for moving obstacles, pattern banners; paper-dart gliders in the slot colour with the avatar lying on top in
//   the glide_loop pose, wing-tip trails, snow streaks, speed lines, knock-out tumbles, confetti. Colours are the TV shaders' own.
//   Phone framing, local-player marking, HUD, tags and level budgets: astra's art direction (.local/astra/astra-glide/final.md).
// Graphics levels (gpucaps.js levelOf): high (the TV's avatar glbs, 1024 px textures, own + 7 nearest; glide LODs for the rest), standard
// (512 px, own + 3), low (the glide-posed LODs game/assets/characters/lod_glide/ for everyone, pixel ratio 1.5), light = Basic (procedural
// riders, no glb at all, works on WebGL1).
//
//   const v = await createGlide3D({ spectator: false, practice: false });   // throws without WebGL (the caller keeps its 2D controller)
//   host.append(v.el); v.feed(viewMsg); v.setState({ practice, fb }); v.destroy();
//   spectator: true -> the broadcast camera (whole tunnel, no "you" marking, every tag) for the browser TV view.
import { DEG, hex, mIdent, mMul, mTRS, mPersp, mLookAt, qAxis, qMul, clamp, lerp, rand, Geo, ATTR, compile, geoMesh, slotColors } from './gl3d.js';
import { mInvert, loadGlb, glbRenderer } from './glb.js';
import { modelsMode, levelOf, onGraphicsChange, renderDpr, onResolutionChange, FrameWatch, isIOSDevice } from './gpucaps.js';
import { GlideStream, evalMotion, TICK } from './glidestream.js';

const FPS_CAP = 60;
const TUNNEL_FRONT = 14, TUNNEL_LEN = 140, RING_GAP = 10;
const MAX_BALLS = 200, MAX_PARTS = 900;
const AVATAR_ID = /^[fm]-(cool|cute|evil)-\d\d$/;
const AVATAR_URL = (id) => new URL('../models/characters/' + id + '.glb', import.meta.url).href;
const AVATAR_LOD_URL = (id) => new URL('../models/characters/lod_glide/' + id + '.glb', import.meta.url).href;
const FLAT_URL = new URL('../models/rally/textures/flat_colors.json', import.meta.url).href;

// ---- palette (the TV's, sRGB hex -> linear) ----
const C = {
  ink: hex('3A2348'), red: hex('F2364B'), berry: hex('B81F3A'), pine: hex('27B36A'), deepPine: hex('147A47'), gold: hex('FFC93C'), ice: hex('38B6FF'),
  pink: hex('FF6FA3'), grape: hex('8A5CF6'), grape2: hex('6A3FD6'), tangerine: hex('FF8A1F'), snow: hex('FFFFFF'), frost: hex('EAF4FF'), cream: hex('FFF6E5'),
  woodDark: hex('8E5A3C'), isleBase: hex('7C6BD6'), warm5: hex('FFF1DC'), pathGiant: hex('FFE9A8'),
};
const PARTY = [C.red, C.gold, C.pine, C.ice, C.pink, C.grape, C.tangerine, C.snow];
const WARM = [C.red, C.gold, C.pink, C.tangerine, C.warm5];
const PAPERS = [[C.red, C.berry, C.gold], [C.pine, C.deepPine, C.red], [C.grape, C.grape2, C.gold]];
const RING_COL = [C.red, C.pine, C.ice];

/** Per level: pixel-ratio cap and the decorative budgets (astra §2). */
const LEVEL = {
  light: { dpr: 1, tunnelSegs: 32, ringSegs: 32, rings: 7, bulbs: 6, isles: 3, aurora: 1, clouds: 0, ballSegs: [10, 6], giantSegs: [16, 10], tags: 3, snow: 10, trails: 1, xray: false, full: 0, conf: 32 },
  low: { dpr: 1.5, tunnelSegs: 40, ringSegs: 40, rings: 9, bulbs: 8, isles: 5, aurora: 2, clouds: 1, ballSegs: [12, 8], giantSegs: [20, 14], tags: 4, snow: 18, trails: 4, xray: true, full: 0, conf: 64 },
  standard: { dpr: 1.75, tunnelSegs: 48, ringSegs: 56, rings: 12, bulbs: 12, isles: 8, aurora: 3, clouds: 2, ballSegs: [16, 10], giantSegs: [28, 18], tags: 5, snow: 30, trails: 8, xray: true, full: 4, conf: 112 },
  high: { dpr: 2, tunnelSegs: 64, ringSegs: 64, rings: 14, bulbs: 12, isles: 12, aurora: 3, clouds: 2, ballSegs: [20, 12], giantSegs: [36, 22], tags: 6, snow: 44, trails: 12, xray: true, full: 8, conf: 180 },
};

/** The graphics level this phone draws Glide at: 'high' | 'standard' | 'low' | 'light' (Basic). */
export function glideLevel() { return levelOf(modelsMode()); }

const AVATAR_IDS = [];
for (const s of ['f', 'm']) for (const st of ['cute', 'cool', 'evil']) for (let i = 1; i <= 12; i++) AVATAR_IDS.push(`${s}-${st}-${String(i).padStart(2, '0')}`);
/** AvatarFaces.Resolve: known ids pass, anything else maps to a stable real avatar (as sizzle3d.js). */
export function resolveAvatar(id) {
  if (AVATAR_ID.test(String(id || ''))) return id;
  let h = 2166136261 >>> 0;
  for (const ch of String(id || '')) { h ^= ch.charCodeAt(0); h = Math.imul(h, 16777619) >>> 0; }
  const m = /:(\d+)$/.exec(String(id || ''));
  if (m) h = (Number(m[1]) * 29 + 5) >>> 0;
  return AVATAR_IDS[h % AVATAR_IDS.length];
}
/** Mg.Hash: a stable 0..1 per integer. */
function mgHash(n) {
  let x = (Math.imul(n >>> 0, 747796405) + 2891336453) >>> 0;
  x = Math.imul(((x >>> ((x >>> 28) + 4)) ^ x) >>> 0, 277803737) >>> 0;
  x = ((x >>> 22) ^ x) >>> 0;
  return x / 4294967296;
}

// ================================================================ shaders (GLSL ES 1.00: WebGL1 and 2)
const HEAD = `
#ifdef GL_FRAGMENT_PRECISION_HIGH
precision highp float;
#else
precision mediump float;
#endif
vec3 toSrgb(vec3 c) { return pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2)); }
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float dither(vec2 f) { return fract(52.9829189 * fract(dot(f, vec2(0.06711056, 0.00583715)))); }
`;
const KEY = 'normalize(vec3(-0.42, 0.66, 0.62))';
// the sky dome as one full-screen pass (mg_sky): the view ray from the inverse view-projection
const VS_SKY = `
attribute vec3 aPos;
uniform mat4 uInvVP; uniform vec3 uCam;
varying vec3 vDir;
void main() {
  vec4 w = uInvVP * vec4(aPos.xy, 1.0, 1.0);
  vDir = w.xyz / w.w - uCam;
  gl_Position = vec4(aPos.xy, 0.9999, 1.0);
}`;
const FS_SKY = HEAD + `
uniform vec3 uTop, uMid, uBottom; uniform float uHorizon, uTime, uAurora; uniform int uCurtains;
varying vec3 vDir;
void main() {
  vec3 d = normalize(vDir);
  float h = d.y - uHorizon;
  vec3 col = mix(uMid, uTop, smoothstep(0.0, 0.8, h));
  col = mix(col, uBottom, smoothstep(0.0, -0.55, h));
  col = mix(col, mix(uMid, uBottom, 0.35), (1.0 - smoothstep(0.0, 0.22, abs(h))) * 0.5);
  float az = atan(d.z, d.x);
  if (h > 0.0) {
    vec2 g = vec2(az * 40.0, h * 60.0);
    vec2 id = floor(g); vec2 f = fract(g) - 0.5;
    float rnd = hash(id);
    float tw = 0.6 + 0.4 * sin(uTime * (1.0 + rnd * 3.0) + rnd * 40.0);
    float s = (1.0 - smoothstep(0.02, 0.10 + rnd * 0.08, length(f + (vec2(hash(id + 3.1), hash(id + 7.7)) - 0.5) * 0.6))) * step(0.72, rnd);
    col += vec3(1.0, 0.94, 0.69) * s * tw * smoothstep(0.0, 0.25, h);
  }
  vec3 aa = vec3(0.0194, 0.7874, 0.3185), ab = vec3(0.2502, 0.107, 0.9216);
  for (int i = 0; i < 3; i++) {
    if (i >= uCurtains) break;
    float fi = float(i);
    float wave = 0.32 + fi * 0.13 + 0.07 * sin(az * (2.0 + fi) + uTime * 0.12 * (1.0 + fi * 0.4) + fi * 2.1) + 0.03 * sin(az * 7.0 - uTime * 0.2 + fi);
    float band = (1.0 - smoothstep(0.0, 0.16, h - wave)) * smoothstep(-0.02, 0.0, h - wave);
    float streak = 0.65 + 0.35 * sin(az * 60.0 + fi * 11.0 + sin(uTime * 0.3 + az * 9.0));
    col += mix(aa, ab, fract(fi * 0.5 + 0.5 * sin(az * 1.5 + fi))) * band * streak * 0.42 * uAurora;
  }
  gl_FragColor = vec4(toSrgb(col), 1.0);
}`;
// plain world-space mesh
const VS_MESH = `
attribute vec3 aPos; attribute vec3 aNrm; attribute vec4 aCol;
uniform mat4 uVP, uModel, uView;
varying vec3 vN; varying vec4 vCol; varying vec3 vLp; varying vec3 vW; varying float vZ;
void main() {
  vec4 w = uModel * vec4(aPos, 1.0);
  vW = w.xyz; vLp = aPos; vCol = aCol;
  vN = mat3(uModel[0].xyz, uModel[1].xyz, uModel[2].xyz) * aNrm;
  vZ = -(uView * w).z;
  gl_Position = uVP * w;
}`;
// the cloud sea under the islands (mg_clouds), world xz
const FS_CLOUDS = HEAD + `
uniform vec3 uBase, uPuff, uFar; uniform vec2 uOffset; uniform float uScale, uTime, uLayers;
varying vec3 vN; varying vec4 vCol; varying vec3 vLp; varying vec3 vW; varying float vZ;
float blobs(vec2 q) {
  vec2 g = floor(q), f = fract(q);
  float m = 0.0;
  for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
    vec2 o = vec2(float(x), float(y));
    float h = hash(g + o);
    vec2 c = o + vec2(h, hash(g + o + 4.7)) - f;
    m = max(m, 1.0 - smoothstep(0.25 + h * 0.3, 0.42 + h * 0.3, length(c)));
  }
  return m;
}
void main() {
  vec2 q = (vW.xz + uOffset) * uScale + vec2(uTime * 0.01, 0.0);
  float a = blobs(q);
  vec3 col = uBase;
  if (uLayers > 1.5) { float b = blobs(q * 2.1 + 3.7 + vec2(uTime * 0.016, 0.0)); col = mix(uBase, mix(uBase, uPuff, 0.55), b * 0.7); }
  col = mix(col, uPuff, a);
  float dist = length(vW - vec3(0.0, 0.0, 0.0));
  gl_FragColor = vec4(toSrgb(mix(col, uFar, smoothstep(150.0, 600.0, vZ))), 1.0);
}`;
// toon props (mg_toon): islands
const FS_TOON = HEAD + `
varying vec3 vN; varying vec4 vCol; varying vec3 vLp; varying vec3 vW; varying float vZ;
uniform vec3 uFog; uniform float uFogAmt;
void main() {
  vec3 base = vCol.rgb;
  float ndl = dot(normalize(vN), ${KEY});
  float lit = smoothstep(-0.03, 0.03, ndl + 0.08);
  float grey = dot(base, vec3(0.299, 0.587, 0.114));
  vec3 sh = mix(vec3(grey), base, 1.15) * 0.74 * vec3(0.787, 0.604, 0.888);
  vec3 col = mix(sh, base, lit);
  col = mix(col, uFog, smoothstep(60.0, 420.0, vZ) * uFogAmt);
  gl_FragColor = vec4(toSrgb(col), 1.0);
}`;
// the tunnel wall seen from inside (glide_tunnel): translucent candy-cane spiral stripes rushing past
const FS_TUNNEL = HEAD + `
uniform float uScroll, uRadius, uDanger;
varying vec3 vN; varying vec4 vCol; varying vec3 vLp; varying vec3 vW; varying float vZ;
void main() {
  float an = atan(vLp.y, vLp.x);
  float z = vLp.z - uScroll;
  float spiral = fract(an / 6.2831853 * 6.0 + z * 0.045);
  float s = smoothstep(0.0, 0.04, spiral) * (1.0 - smoothstep(0.5, 0.54, spiral));
  vec2 g = vec2(an * uRadius * 0.8, z * 0.8);
  float h = fract(sin(dot(floor(g), vec2(127.1, 311.7))) * 43758.5453);
  float sp = step(0.93, h) * (1.0 - smoothstep(0.1, 0.3, length(fract(g) - 0.5)));
  vec3 col = mix(vec3(0.2789, 0.6376, 1.0), vec3(1.0), s);
  float a = mix(0.10, 0.46, s) + sp * 0.5;
  a *= (1.0 - smoothstep(55.0, 110.0, vZ)) * smoothstep(4.0, 16.0, vZ);
  col = mix(col, vec3(1.0, 0.45, 0.4), uDanger * 0.4);
  gl_FragColor = vec4(toSrgb(col) * a, a);
}`;
// ribbon rings and obstacle depth rings (glide_ring): stripes of white and the colour
const FS_RING = HEAD + `
uniform vec3 uColor; uniform float uStripes, uFade;
varying vec3 vN; varying vec4 vCol; varying vec3 vLp; varying vec3 vW; varying float vZ;
void main() {
  if (uFade < 0.999 && dither(gl_FragCoord.xy) > uFade) discard;
  float an = atan(vLp.y, vLp.x);
  float s = step(0.5, fract(an / 6.2831853 * uStripes));
  vec3 col = mix(vec3(1.0), uColor, s);
  float lit = smoothstep(-0.03, 0.03, dot(normalize(vN), ${KEY}) + 0.25);
  col = mix(col * 0.72 * vec3(0.90, 0.80, 0.95), col, lit);
  col = mix(col, vec3(0.20, 0.17, 0.42), smoothstep(60.0, 115.0, vZ) * 0.9);
  gl_FragColor = vec4(toSrgb(col), 1.0);
}`;
// a swarm wall (glide_wall): wrapping paper filling the tunnel, round gaps cut out; uXr > 0: the see-through copy (alpha)
const VS_WALL = `
attribute vec3 aPos;
uniform mat4 uVP, uView; uniform float uRadius, uZ;
varying vec2 vP; varying float vZ;
void main() {
  vec4 w = vec4(aPos.xy * uRadius, uZ, 1.0);
  vP = aPos.xy * uRadius;
  vZ = -(uView * w).z;
  gl_Position = uVP * w;
}`;
const FS_WALL = HEAD + `
uniform float uRadius, uFade, uXr, uTime; uniform int uGapCount; uniform vec3 uGaps[8];
uniform vec3 uPaper, uPaper2, uRibbon;
varying vec2 vP; varying float vZ;
void main() {
  float r = length(vP);
  if (r > uRadius) discard;
  float dgap = 1000.0;
  for (int i = 0; i < 8; i++) { if (i >= uGapCount) break; dgap = min(dgap, length(vP - uGaps[i].xy) - uGaps[i].z); }
  if (dgap < 0.0) discard;
  float appear = 1.0 - smoothstep(70.0, 84.0, vZ);
  if (uXr <= 0.0 && dither(gl_FragCoord.xy) > uFade * appear) discard;
  float st = step(0.5, fract((vP.x + vP.y) * 0.35));
  vec3 col = mix(uPaper, uPaper2, st);
  vec2 q = fract(vP * 0.9 + vec2(0.0, st * 0.5)) - 0.5;
  col = mix(col, vec3(1.0, 0.86, 0.69), (1.0 - smoothstep(0.13, 0.17, length(q))) * 0.9);
  float m = min(abs(vP.x), abs(vP.y));
  float rb = 1.0 - smoothstep(0.32, 0.36, m);
  col = mix(col, uRibbon, rb);
  col = mix(col, uRibbon * 0.82, rb * step(0.24, m));
  float pulse = 0.75 + 0.25 * sin(uTime * 6.0);
  col = mix(col, vec3(0.0423, 0.0168, 0.0648), 1.0 - smoothstep(0.30, 0.36, dgap));
  col = mix(col, vec3(1.0, 0.71, 0.10) * pulse + vec3(0.25), step(dgap, 0.30));
  col = mix(col, vec3(1.0), step(dgap, 0.10));
  col = mix(col, vec3(0.0423, 0.0168, 0.0648), smoothstep(uRadius - 0.12, uRadius - 0.08, r));
  col = mix(col, vec3(0.30, 0.22, 0.50), smoothstep(45.0, 90.0, vZ) * 0.55);
  float a = uXr > 0.0 ? 0.2 * uXr * uFade * appear : 1.0;
  gl_FragColor = vec4(toSrgb(col) * a, a);
}`;
// scatter balls and giants (glide_ball), instanced: aJ = centre + radius, aW = colour + fade, aFace = giant, x-ray, spin
const VS_BALL = `
attribute vec3 aPos; attribute vec3 aNrm; attribute vec4 aJ; attribute vec4 aW; attribute vec4 aFace;
uniform mat4 uVP, uView;
varying vec3 vLp; varying vec3 vN; varying vec4 vCol; varying vec3 vW; varying float vZ; varying vec2 vK;
mat3 spinM(float a) { vec3 ax = normalize(vec3(0.3, 1.0, 0.2)); float c = cos(a), s = sin(a), t = 1.0 - c;
  return mat3(t*ax.x*ax.x + c, t*ax.x*ax.y + s*ax.z, t*ax.x*ax.z - s*ax.y, t*ax.x*ax.y - s*ax.z, t*ax.y*ax.y + c, t*ax.y*ax.z + s*ax.x,
              t*ax.x*ax.z + s*ax.y, t*ax.y*ax.z - s*ax.x, t*ax.z*ax.z + c); }
void main() {
  mat3 R = spinM(aFace.z);
  vec3 w = aJ.xyz + R * (aPos * aJ.w);
  vLp = aPos; vN = R * aNrm; vCol = aW; vW = w; vK = aFace.xy;
  vZ = -(uView * vec4(w, 1.0)).z;
  gl_Position = uVP * vec4(w, 1.0);
}`;
const FS_BALL = HEAD + `
uniform vec3 uCam; uniform float uXray;
varying vec3 vLp; varying vec3 vN; varying vec4 vCol; varying vec3 vW; varying float vZ; varying vec2 vK;
void main() {
  float appear = 1.0 - smoothstep(72.0, 84.0, vZ);
  if (uXray < 0.5 && dither(gl_FragCoord.xy) > vCol.a * appear) discard;
  vec3 base = vCol.rgb;
  vec3 n = normalize(vN);
  if (vK.x > 0.5) {
    float band = step(0.5, fract(vLp.y * 2.5 + 0.25));
    base = mix(base, vec3(1.0, 0.89, 0.69), band * 0.9);
    float zig = abs(fract(atan(vLp.z, vLp.x) / 6.2831853 * 10.0) - 0.5) * 0.5;
    base = mix(base, vec3(0.89, 0.036, 0.069), step(abs(vLp.y - 0.05 - zig * 0.5), 0.07));
  } else {
    base = mix(base, vec3(1.0, 0.71, 0.10), smoothstep(0.80, 0.84, vLp.y));
    base = mix(base, vec3(1.0), step(abs(vLp.y - 0.15), 0.09) * 0.75);
  }
  float ndl = dot(n, ${KEY});
  float lit = smoothstep(-0.03, 0.03, ndl + 0.05);
  vec3 col = mix(base * 0.70 * vec3(0.90, 0.78, 0.95), base, lit);
  col = mix(col, vec3(1.0), smoothstep(0.90, 0.93, ndl) * 0.85);
  float rim = 1.0 - clamp(dot(n, normalize(uCam - vW)), 0.0, 1.0);
  col = mix(col, vec3(0.0423, 0.0168, 0.0648), smoothstep(0.80, 0.86, rim));
  col = mix(col, vec3(0.30, 0.22, 0.50), smoothstep(45.0, 90.0, vZ) * 0.5);
  float a = uXray > 0.5 ? 0.22 * vK.y * vCol.a * appear : 1.0;
  gl_FragColor = vec4(toSrgb(col) * a, a);
}`;
// gliders and the Basic riders: one dynamic batch, world-space vertices, final colours (mg_slot / mg_toon), alpha = screen-door fade
const VS_BATCH = `
attribute vec3 aPos; attribute vec3 aNrm; attribute vec4 aCol;
uniform mat4 uVP;
varying vec3 vN; varying vec4 vCol;
void main() { vN = aNrm; vCol = aCol; gl_Position = uVP * vec4(aPos, 1.0); }`;
const FS_BATCH = HEAD + `
varying vec3 vN; varying vec4 vCol;
void main() {
  if (vCol.a < 0.999 && dither(gl_FragCoord.xy) > vCol.a) discard;
  vec3 n = normalize(vN);
  if (!gl_FrontFacing) n = -n;
  float lit = smoothstep(-0.03, 0.03, dot(n, ${KEY}) + 0.1);
  vec3 col = mix(vCol.rgb * 0.76 * vec3(0.90, 0.80, 0.95), vCol.rgb, lit);
  gl_FragColor = vec4(toSrgb(col), 1.0);
}`;
// points: bulbs, path dots, ghost rings, particles (puff, dot, sparkle, confetti); premultiplied
const VS_PART = `
attribute vec3 aPos; attribute vec4 aCol; attribute vec3 aNrm;
uniform mat4 uVP; uniform float uPx;
varying vec4 vCol; varying float vShape; varying float vRot;
void main() {
  vec4 c = uVP * vec4(aPos, 1.0);
  gl_Position = c;
  gl_PointSize = clamp(aNrm.x * uPx / max(c.w, 0.05), 1.0, 256.0);
  vCol = aCol; vShape = aNrm.y; vRot = aNrm.z;
}`;
const FS_PART = HEAD + `
varying vec4 vCol; varying float vShape; varying float vRot;
void main() {
  vec2 q = gl_PointCoord * 2.0 - 1.0;
  vec2 r = vec2(q.x * cos(vRot) - q.y * sin(vRot), q.x * sin(vRot) + q.y * cos(vRot));
  float d = length(q), m;
  if (vShape < 0.5) m = smoothstep(1.0, 0.3, d) * (0.75 + 0.25 * sin(r.x * 5.0 + r.y * 3.0));
  else if (vShape < 1.5) m = 1.0 - smoothstep(0.75, 1.0, d);
  else if (vShape < 2.5) { vec2 a = abs(r); m = max(1.0 - smoothstep(0.0, 0.18, min(a.x, a.y) + max(a.x, a.y) * 0.1), 0.0) * (1.0 - smoothstep(0.7, 1.0, d)); }
  else if (vShape < 3.5) { vec2 a = abs(r); m = step(a.x, 0.9) * step(a.y, 0.5); }
  else if (vShape < 4.5) m = smoothstep(0.84, 0.88, d) * (1.0 - smoothstep(0.96, 1.0, d));         // ghost ring
  else { m = (1.0 - smoothstep(0.35, 0.5, d)) + 0.45 * (1.0 - smoothstep(0.5, 1.0, d)); }             // bulb with a halo
  float al = clamp(m, 0.0, 1.0) * vCol.a;
  gl_FragColor = vec4(toSrgb(vCol.rgb) * al, al);
}`;
// full-screen speed lines (glide_speed)
const VS_FULL = `attribute vec3 aPos; varying vec2 vUv; void main() { vUv = aPos.xy * 0.5 + 0.5; gl_Position = vec4(aPos.xy, 0.0, 1.0); }`;
const FS_SPEED = HEAD + `
uniform float uAmount, uTime, uAspect;
varying vec2 vUv;
float h1(float n) { return fract(sin(n * 127.1) * 43758.5453); }
void main() {
  vec2 q = vUv - vec2(0.5); q.x *= uAspect;
  float r = length(q) / max(1.0, uAspect * 0.5625);
  float an = atan(q.y, q.x);
  float id = floor(an / 6.2831853 * 90.0), f = fract(an / 6.2831853 * 90.0), h = h1(id);
  float on = step(0.72, h1(id + floor(uTime * (2.0 + h * 3.0)) * 7.0));
  float t = fract(uTime * (1.2 + h * 1.6) + h * 9.0), head = 0.35 + t * 0.9;
  float streak = smoothstep(head - 0.28, head, r) * (1.0 - smoothstep(head, head + 0.02, r));
  float width = 1.0 - smoothstep(0.0, 0.5, abs(f - 0.5) * 2.0);
  float a = streak * width * on * smoothstep(0.38, 0.85, r) * uAmount * 0.7;
  gl_FragColor = vec4(vec3(a), a);
}`;

// ================================================================ geometry
function torusGeo(R, r, segs, sides) {
  const g = new Geo();
  for (let i = 0; i <= segs; i++) {
    const a = (i / segs) * Math.PI * 2, ca = Math.cos(a), sa = Math.sin(a);
    for (let j = 0; j <= sides; j++) {
      const b = (j / sides) * Math.PI * 2, cb = Math.cos(b), sb = Math.sin(b);
      g.pos.push(ca * (R + r * cb), sa * (R + r * cb), r * sb); g.nrm.push(ca * cb, sa * cb, sb); g.col.push(1, 1, 1, 1);
      if (i < segs && j < sides) { const v = i * (sides + 1) + j, w = v + sides + 1; g.idx.push(v, w, v + 1, v + 1, w, w + 1); }
    }
  }
  return g;
}
/** The tunnel: an open cylinder of radius 1 along Z from TUNNEL_FRONT to TUNNEL_FRONT - TUNNEL_LEN (positions in metres along z). */
function tunnelGeo(segs) {
  const g = new Geo(), rows = 28;
  for (let j = 0; j <= rows; j++) {
    const z = TUNNEL_FRONT - (j / rows) * TUNNEL_LEN;
    for (let i = 0; i <= segs; i++) {
      const a = (i / segs) * Math.PI * 2;
      g.pos.push(Math.cos(a), Math.sin(a), z); g.nrm.push(-Math.cos(a), -Math.sin(a), 0); g.col.push(1, 1, 1, 1);
      if (j < rows && i < segs) { const v = j * (segs + 1) + i, w = v + segs + 1; g.idx.push(v, w, v + 1, v + 1, w, w + 1); }
    }
  }
  return g;
}
/** GlideView's floating snow island (MgMesh: frost cap, lilac rock cone, two pines, a gift, a candy cane). */
function isleGeo() {
  const g = new Geo();
  g.sphere(2.2, [0, 0, 0], C.frost, [1.6, 0.55, 1.6], 12);
  g.cyl(2.6, 0.4, 3.2, [0, -1.9, 0], C.isleBase, 10);
  const pine = (p, h, r, green) => {
    g.cyl(r * 0.16, r * 0.2, h * 0.2, [p[0], p[1] + h * 0.1, p[2]], C.woodDark, 8);
    for (let k = 0; k < 3; k++) {
      const y = h * (0.18 + k * 0.24), rr = r * (1 - k * 0.26), hh = h * 0.42;
      g.cyl(0.02, rr, hh, [p[0], p[1] + y + hh / 2, p[2]], green, 12);
      g.cyl(0.02, rr * 0.5, hh * 0.5, [p[0], p[1] + y + hh * 0.76, p[2]], C.frost, 12);
    }
  };
  pine([-0.8, 0.8, 0.3], 4.2, 1.4, C.pine);
  pine([1.4, 0.7, -0.5], 3.0, 1.0, C.deepPine);
  const gp = [0.6, 1.0, 1.2], gs = [1.1, 0.9, 1.1];
  g.box(gs, [gp[0], gp[1] + gs[1] / 2, gp[2]], C.red, [0, 20, 0]);
  g.box([gs[0] * 1.02, gs[1] * 1.02, gs[2] * 0.2], [gp[0], gp[1] + gs[1] / 2, gp[2]], C.gold, [0, 20, 0]);
  g.box([gs[0] * 0.2, gs[1] * 1.02, gs[2] * 1.02], [gp[0], gp[1] + gs[1] / 2, gp[2]], C.gold, [0, 20, 0]);
  for (let k = 0; k < 7; k++) g.cyl(0.16, 0.16, 2.4 / 7 * 1.02, [-2.0, 0.8 + 2.4 / 7 * (k + 0.5), -0.8], k % 2 ? C.snow : C.red, 10);
  for (let k = 0; k < 6; k++) { const a = Math.PI * (k + 0.5) / 6, hr = 0.16 * 2.6; g.sphere(0.168, [-2.0 + hr - Math.cos(a) * hr, 0.8 + 2.4 + Math.sin(a) * hr, -0.8], k % 2 ? C.red : C.snow, [1, 1, 1], 10); }
  return g;
}
/** GlideView.PaperPlane: a folded dart (nose toward -Z), about 1.5 long and 1.3 wide. col 1 = slot colour, 0.86 = shade. */
function planeTemplate() {
  const nose = [0, 0.02, -0.85], wl = [-0.68, 0.10, 0.55], wr = [0.68, 0.10, 0.55], fl = [-0.11, 0.06, 0.55], fr = [0.11, 0.06, 0.55], keel = [0, -0.24, 0.55];
  const tris = [];
  const add = (a, b, c, shade) => tris.push([a, b, c, shade]);
  add(nose, wl, fl, 1); add(nose, fr, wr, 1); add(nose, fl, keel, 0.86); add(nose, keel, fr, 0.86);
  add(wl, [wl[0] + 0.02, wl[1] + 0.22, wl[2] + 0.02], [wl[0] + 0.12, wl[1], wl[2] - 0.5], 0.86);
  add(wr, [wr[0] - 0.02, wr[1] + 0.22, wr[2] + 0.02], [wr[0] - 0.12, wr[1], wr[2] - 0.5], 0.86);
  const pos = [], nrm = [], shade = [];
  for (const [a, b, c, s] of tris) {
    const u = [b[0] - a[0], b[1] - a[1], b[2] - a[2]], v = [c[0] - a[0], c[1] - a[1], c[2] - a[2]];
    let n = [u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]];
    const l = Math.hypot(...n) || 1; n = n.map((x) => x / l);
    if (n[1] < 0 && s === 1) n = n.map((x) => -x);
    for (const p of [a, b, c]) { pos.push(...p); nrm.push(...n); shade.push(s); }
  }
  return { pos, nrm, shade, n: pos.length / 3 };
}
/** Basic level: a small procedural rider lying belly down along -Z (astra §3.4), parts tagged: 1 slot colour, 2 second colour, 0 own colour. */
function riderTemplate() {
  const g = new Geo(), tag = [];
  const mark = (t, f) => { const n0 = g.count; f(); for (let i = n0; i < g.count; i++) tag.push(t); };
  const skin = hex('F2C9A0'), ivory = hex('FFF6E5'), dark = hex('3A2348'), gold = C.gold;
  mark(1, () => g.box([0.42, 0.24, 0.5], [0, 0.17, 0.12], [1, 1, 1, 1]));                         // jacket
  mark(0, () => g.sphere(0.2, [0, 0.27, -0.26], skin, [1, 1, 1], 8));                             // head
  mark(1, () => g.sphere(0.205, [0, 0.33, -0.24], [1, 1, 1, 1], [1, 0.7, 1.02], 8));              // cap
  mark(0, () => g.sphere(0.07, [0, 0.47, -0.16], gold, [1, 1, 1], 6));                            // pompom
  mark(0, () => g.sphere(0.028, [-0.07, 0.27, -0.45], dark, [1, 1, 1], 4));                       // eyes
  mark(0, () => g.sphere(0.028, [0.07, 0.27, -0.45], dark, [1, 1, 1], 4));
  mark(2, () => g.box([0.44, 0.08, 0.12], [0, 0.22, -0.1], [1, 1, 1, 1]));                         // scarf
  mark(0, () => g.sphere(0.07, [-0.24, 0.16, -0.42], ivory, [1, 1, 1], 6));                        // mittens forward
  mark(0, () => g.sphere(0.07, [0.24, 0.16, -0.42], ivory, [1, 1, 1], 6));
  mark(1, () => g.box([0.09, 0.09, 0.3], [-0.24, 0.16, -0.25], [1, 1, 1, 1]));
  mark(1, () => g.box([0.09, 0.09, 0.3], [0.24, 0.16, -0.25], [1, 1, 1, 1]));
  mark(0, () => g.box([0.12, 0.12, 0.34], [-0.12, 0.14, 0.5], dark));                              // legs trailing
  mark(0, () => g.box([0.12, 0.12, 0.34], [0.12, 0.14, 0.5], dark));
  return { pos: g.pos, nrm: g.nrm, col: g.col, idx: g.idx, tag, n: g.count };
}

// ================================================================ the view
export function webglAvailable() {
  try { const c = document.createElement('canvas'); return !!(c.getContext('webgl2') || c.getContext('webgl')); } catch { return false; }
}

/**
 * Creates the Glide view. opts: { spectator, practice, level ('high'|'standard'|'low'|'light'; default gpucaps), i18n: (key, fallback) -> text,
 * onLost }. Resolves to { el, feed(msg), resetStream(), setState({ practice, fb }), setLink(kind), setInsets(), stats(), probe(), destroy() }.
 */
export async function createGlide3D(opts = {}) {
  const T = opts.i18n || ((k, f) => f);
  const el = document.createElement('div');
  el.className = 'gl3-view' + (opts.spectator ? ' gl3-spec' : '');
  const canvas = document.createElement('canvas');
  canvas.className = 'gl3-canvas';
  const tagLayer = document.createElement('div');
  tagLayer.className = 'gl3-tags';
  const hud = document.createElement('div');
  hud.className = 'gl3-hud';
  el.append(canvas, tagLayer, hud);
  const ctxOpts = { antialias: !isIOSDevice(), alpha: false, depth: true, stencil: false, powerPreference: 'default', preserveDrawingBuffer: !!globalThis.__peShots };
  const gl = canvas.getContext('webgl2', ctxOpts) || canvas.getContext('webgl', ctxOpts);
  if (!gl) throw new Error('no WebGL');
  const gl2 = typeof WebGL2RenderingContext !== 'undefined' && gl instanceof WebGL2RenderingContext;
  let level = opts.level || glideLevel();
  if (!gl2 && level !== 'light') level = 'light';
  let L = LEVEL[level] || LEVEL.standard;
  const inst = gl2 ? { div: (l, d) => gl.vertexAttribDivisor(l, d), draw: (n, t, k) => gl.drawElementsInstanced(gl.TRIANGLES, n, t, 0, k) }
    : (() => { const e = gl.getExtension('ANGLE_instanced_arrays'); return e ? { div: (l, d) => e.vertexAttribDivisorANGLE(l, d), draw: (n, t, k) => e.drawElementsInstancedANGLE(gl.TRIANGLES, n, t, 0, k) } : null; })();
  if (!gl2) gl.getExtension('OES_element_index_uint');

  const P = {
    sky: compile(gl, VS_SKY, FS_SKY), clouds: compile(gl, VS_MESH, FS_CLOUDS), toon: compile(gl, VS_MESH, FS_TOON), tunnel: compile(gl, VS_MESH, FS_TUNNEL),
    ring: compile(gl, VS_MESH, FS_RING), wall: compile(gl, VS_WALL, FS_WALL), ball: compile(gl, VS_BALL, FS_BALL), batch: compile(gl, VS_BATCH, FS_BATCH),
    part: compile(gl, VS_PART, FS_PART), speed: compile(gl, VS_FULL, FS_SPEED),
  };
  const fullTri = geoMesh(gl, Object.assign(new Geo(), { pos: [-1, -1, 0, 3, -1, 0, -1, 3, 0], nrm: [0, 0, 1, 0, 0, 1, 0, 0, 1], col: Array(12).fill(1), idx: [0, 1, 2] }));
  const wallQuad = geoMesh(gl, Object.assign(new Geo(), { pos: [-1, -1, 0, 1, -1, 0, 1, 1, 0, -1, 1, 0], nrm: Array(12).fill(0), col: Array(16).fill(1), idx: [0, 1, 2, 0, 2, 3] }));
  const cloudPlane = (() => { const g = new Geo(); const n = 24, S = 1600; for (let j = 0; j <= n; j++) for (let i = 0; i <= n; i++) { g.pos.push(-S / 2 + S * i / n, 0, -S / 2 + S * j / n); g.nrm.push(0, 1, 0); g.col.push(1, 1, 1, 1); if (i < n && j < n) { const v = j * (n + 1) + i, w = v + n + 1; g.idx.push(v, w, v + 1, v + 1, w, w + 1); } } return geoMesh(gl, g); })();
  const isleMesh = geoMesh(gl, isleGeo());
  let meshes = null;
  function buildLevelMeshes() {
    meshes = {
      tunnel: geoMesh(gl, tunnelGeo(L.tunnelSegs)),
      ring: geoMesh(gl, torusGeo(1.005, 0.03, L.ringSegs, 6)),
      depth: geoMesh(gl, torusGeo(0.965, 0.035, L.ringSegs, 5)),
      ball: geoMesh(gl, new Geo().sphere(1, [0, 0, 0], [1, 1, 1, 1], [1, 1, 1], L.ballSegs[0])),
      giant: geoMesh(gl, new Geo().sphere(1, [0, 0, 0], [1, 1, 1, 1], [1, 1, 1], L.giantSegs[0])),
    };
  }
  buildLevelMeshes();
  const PLANE = planeTemplate(), RIDER = riderTemplate();
  const batchBuf = gl.createBuffer(), batchIdx = gl.createBuffer(), partBuf = gl.createBuffer(), ballBuf = gl.createBuffer();
  let batchData = new Float32Array(0), batchIdxData = new Uint32Array(0);

  // ---- GL helpers ----
  let enabled = new Set();
  function bindMesh(m) {
    const now = new Set();
    for (const a of m.attrs) {
      gl.bindBuffer(gl.ARRAY_BUFFER, a.buf);
      gl.enableVertexAttribArray(a.loc);
      gl.vertexAttribPointer(a.loc, a.size, a.type, !!a.norm, a.stride || 0, a.off || 0);
      now.add(a.loc);
    }
    for (const l of enabled) if (!now.has(l)) gl.disableVertexAttribArray(l);
    enabled = now;
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, m.ib);
  }
  const draw = (m) => { bindMesh(m); gl.drawElements(gl.TRIANGLES, m.count, m.type, 0); counters.draws++; };
  function rawAttribs(list) {
    for (const l of enabled) gl.disableVertexAttribArray(l);
    enabled = new Set();
    for (const [loc, size, stride, off] of list) { gl.enableVertexAttribArray(loc); gl.vertexAttribPointer(loc, size, gl.FLOAT, false, stride, off); enabled.add(loc); }
  }
  const counters = { draws: 0 };

  // ---- avatars: the TV's glb in glide_loop (High / Standard, priority riders), the glide-posed LOD (Low, the rest), procedural (Basic) ----
  const avatars = new Map();   // url -> { state, model }
  const avQueue = [];
  let avBusy = false, flat = null, avOff = false;
  const renderer = gl2 && level !== 'light' ? (() => { try { return glbRenderer(gl, { lite: level === 'low' }); } catch (e) { console.warn('glide3d: glb renderer', e); return null; } })() : null;
  let rend = renderer;
  function avPump() {
    if (avBusy || avOff) return;
    const url = avQueue.shift();
    if (!url) return;
    const e = avatars.get(url);
    avBusy = true; e.state = 'loading';
    const low = url.includes('/lod_glide/');
    (low ? (flat ||= fetch(FLAT_URL).then((r) => (r.ok ? r.json() : {})).catch(() => ({}))) : Promise.resolve(null))
      .then((fl) => loadGlb(gl, url, low ? { texSize: 512, flat: fl || undefined } : { skinPose: { clip: 'glide_loop', t: 0 }, texSize: level === 'high' ? 1024 : 512 }))
      .then((m) => { if (avOff) { m.destroy(); return; } e.model = m; e.state = 'ready'; watch.hold(2); })
      .catch((err) => { e.state = 'failed'; console.warn('glide3d avatar', url, err && err.message); })
      .finally(() => { avBusy = false; avPump(); });
  }
  function avatarModel(url, first) {
    let e = avatars.get(url);
    if (!e) { e = { state: 'queued', model: null }; avatars.set(url, e); if (first) avQueue.unshift(url); else avQueue.push(url); avPump(); }
    return e.state === 'ready' ? e.model : null;
  }

  // ---- stream and scene state ----
  const parts = [];
  const gl3 = new Map();     // glider id -> view-side state { slot, colors, avatar, name, wob, ko, trail, seen, prevS, alpha, lives, tag }
  const seenPatterns = new Set(), seenSwarms = new Set(), bannerQ = [];
  let practice = !!opts.practice, fbState = '', banner = null, winner = null;
  // the own glider's hit is shown as soon as the server's sample with it arrives (onOwnEvent), not a playback delay later; the
  // playback copy is skipped then
  const ownHits = new Set();
  const stream = new GlideStream({
    onEvent: (e) => { if (e.k === 'hit' && e.p === stream.me && ownHits.has(e.t)) return; onEvent(e); },
    onOwnEvent: (e) => { if (e.k !== 'hit' || !gl3.has(e.p)) return; ownHits.add(e.t); if (ownHits.size > 20) ownHits.delete(ownHits.values().next().value); onEvent(e); },
  });
  let drawnOwn = null;   // { k: the swarm tick drawn, x, y: the own glider drawn } (the server judges hits on it: report())
  let scene = null;
  const dbg = { renderT: 0, swarms: 0, gliders: 0, balls: 0, walls: 0 };

  function info(id) {
    let g = gl3.get(id);
    if (!g) {
      const ro = (stream.roster || []).find((r) => r.id === id);
      const slot = ro ? ro.sl : gl3.size;
      const sc = slotColors((slot | 0) + 1);
      g = { id, slot, sc, name: ro ? ro.n : '', avatar: resolveAvatar(ro ? ro.a : 'id:' + id), wob: 0, wobT: 0, wobDir: [0, 0, 0], ko: null, trail: rand(0, 1), seen: false, prevS: -1, alpha: 1, flash: 0, pos: [0, 0, 0], rot: [0, 0, 0, 1], scale: 1, tagEl: null };
      gl3.set(id, g);
    }
    if (!g.name && stream.roster) { const ro = stream.roster.find((r) => r.id === id); if (ro) { g.name = ro.n; g.slot = ro.sl; g.sc = slotColors((ro.sl | 0) + 1); g.avatar = resolveAvatar(ro.a); } }
    return g;
  }

  function onEvent(e) {
    const g = e.p >= 0 ? gl3.get(e.p) : null;
    const pos = g ? g.pos : [0, 0, 0];
    switch (e.k) {
      case 'hit':
        if (!g) break;
        g.wob = 1; g.wobT = 0; g.wobDir = contactDir(g); g.flash = 1;
        burst(pos, g.sc.c, 6); puff(pos, 4);
        if (g.id === stream.me) { hud.classList.remove('hit'); void hud.offsetWidth; hud.classList.add('hit'); shake = 1; }
        break;
      case 'out':
        if (!g) break;
        startKo(g);
        burst(pos, g.sc.c, 9); puff(pos, 9); confetti(pos, Math.round(L.conf / 6), 4);
        if (g.id === stream.me) shake = 1;
        break;
      case 'bump': if (g) sparkle(pos, 3); break;
      case 'spawn': if (g) { g.ko = null; g.alpha = 1; puff(pos, 6); } break;
      default: break;
    }
  }
  function contactDir(g) {
    let best = [0, 0, 1], bd = Infinity;
    for (const s of scene ? scene.swarms : []) {
      if (Math.abs(s.z) > 4) continue;
      const arr = s.k === 0 ? s.g : s.b;
      for (let k = 0; k + 2 < arr.length; k += 3) {
        const ox = g.pos[0] - arr[k], oy = g.pos[1] - arr[k + 1], l = Math.hypot(ox, oy) || 1;
        const d = s.k === 0 ? Math.abs(l - arr[k + 2]) : l - arr[k + 2];
        if (d < bd) { bd = d; best = s.k === 0 ? [ox / l * 0.45, oy / l * 0.45, 1] : [ox / l, oy / l, 0.55]; }
      }
    }
    const l = Math.hypot(...best) || 1;
    return best.map((x) => x / l);
  }
  function startKo(g) {
    if (g.ko) return;
    const n = contactDir(g), closing = (scene ? scene.v : 16) + 2;
    g.ko = { t: 0, pos: g.pos.slice(), vel: [n[0] * (2 + 0.22 * closing), n[1] * (2 + 0.22 * closing) + 1.2, n[2] * (2 + 0.22 * closing)],
      ang: [n[2] * (5 + 0.2 * closing) * (Math.random() < 0.5 ? 1 : -1) + rand(-1, 1), n[0] * 3 + rand(-1, 1), -Math.sign(n[0] || 1) * Math.hypot(n[0], n[1]) * (7 + 0.25 * closing) + rand(-1, 1)], rot: g.rot.slice() };
    g.wob = 0;
  }

  // ---- particles (MgParticles) ----
  function emit(shape, pos, vel, col, life, size0, size1, gravity = 0, drag = 0, rotVel = 0, alpha = 1) {
    if (parts.length >= MAX_PARTS) return;
    parts.push({ shape, pos: pos.slice(), vel: vel.slice(), col, life: 0, max: life, size0, size1, gravity, drag, rot: Math.random() * 6.28, rotVel, alpha });
  }
  const rdir = () => { const v = [rand(-1, 1), rand(-1, 1), rand(-1, 1)]; const l = Math.hypot(...v) || 1; return v.map((x) => x / l); };
  function burst(at, col, n) { for (let i = 0; i < n; i++) { const d = rdir(); emit(3, at, d.map((x) => x * rand(2, 5)), i % 2 ? C.snow : col, rand(0.8, 1.4), 0.22, 0.16, 6, 1.5, rand(-12, 12)); } }
  function puff(at, n) { for (let i = 0; i < n; i++) emit(0, at, rdir().map((x) => x * 0.6), hex('DAD3EA'), rand(0.5, 0.8), 0.3, 0.9, 0, 1, 0, 0.7); }
  function sparkle(at, n) { for (let i = 0; i < n; i++) emit(2, at, rdir().map((x) => x * 2.5), C.snow, 0.3, 0.2, 0.05); }
  function confetti(at, n, sp) { for (let i = 0; i < n; i++) { const d = rdir(); emit(3, at, [d[0] * sp, Math.abs(d[1]) * sp + 2, d[2] * sp], PARTY[(Math.random() * 7) | 0], rand(1.4, 2.6), 0.16, 0.12, 5.5, 1.6, rand(-12, 12)); } }

  // ---- sizing ----
  let W = 0, H = 0, cssW = 1, cssH = 1, dprAdapt = 1;
  function resize() {
    const r = canvas.getBoundingClientRect();
    cssW = Math.max(1, canvas.clientWidth || r.width); cssH = Math.max(1, canvas.clientHeight || r.height);
    const dpr = renderDpr(L.dpr, dprAdapt);
    const w = Math.max(1, Math.round(cssW * dpr)), h = Math.max(1, Math.round(cssH * dpr));
    if (w !== canvas.width || h !== canvas.height) { canvas.width = w; canvas.height = h; }
    W = w; H = h;
  }
  const ro = typeof ResizeObserver === 'function' ? new ResizeObserver(() => resize()) : null;
  if (ro) ro.observe(canvas);
  const offRes = onResolutionChange(() => resize());
  const offGfx = onGraphicsChange(() => { if (!opts.level) setLevel(glideLevel()); });
  function setLevel(lv) {
    if (!gl2 && lv !== 'light') lv = 'light';
    if (lv === level) return;
    level = lv; L = LEVEL[level] || LEVEL.standard;
    rend = gl2 && level !== 'light' ? (() => { try { return glbRenderer(gl, { lite: level === 'low' }); } catch { return null; } })() : null;
    buildLevelMeshes(); resize();
  }
  const watch = new FrameWatch(5);

  // ---- camera (astra §1.2 phone framing, §6 broadcast) ----
  const cam = { D: 20, centre: null, fov: 60, init: false, x: 0, y: 0, R: 6 };
  let shake = 0;
  const VP = new Float32Array(16), view = new Float32Array(16), proj = new Float32Array(16), invVP = new Float32Array(16), model = new Float32Array(16), ident = mIdent();
  let camPos = [0, 0, 20], focal = 400;
  function placeCamera(dt) {
    const sc = scene;
    const spec = !!opts.spectator;
    const k = clamp((sc.v - 16) / 16, 0, 1), ks = k * k * (3 - 2 * k);
    const targetFov = spec ? lerp(60, 75, clamp((sc.v - 16) / 26, 0, 1)) : lerp(58, 68, ks);
    const damp = (tau) => (cam.init ? 1 - Math.exp(-dt / tau) : 1);
    cam.fov = lerp(cam.fov, targetFov, damp(0.45));
    const Wc = cssW, Hc = cssH;
    let P, V, centre;
    const R = Math.max(0.5, sc.r * 1.04);
    if (spec) {
      P = Math.min(0.405 * Hc, 0.43 * Wc);
      V = [0.5 * Wc, 0.525 * Hc];
      centre = V;
    } else {
      const Cr = Math.min(200, 0.25 * Wc, 0.54 * Hc);
      P = Math.max(40, Math.min(0.43 * Hc, (Wc / 2 - Cr - 16) / 1.15, (Hc - 72) / 2));
      V = [0.5 * Wc, 0.46 * Hc];
      const s = P / R;
      const me = sc.gliders.find((g) => g.me);
      const follow = me && me.s <= 1 ? 0.32 : 0;
      const u = me ? [me.x, -me.y] : [0, 0];
      const want = [0.5 * Wc - follow * s * u[0], 0.5 * Hc - follow * s * u[1]];
      if (!cam.centre) cam.centre = want;
      const kc = damp(0.14);
      cam.centre = [lerp(cam.centre[0], want[0], kc), lerp(cam.centre[1], want[1], kc)];
      centre = [clamp(cam.centre[0], Cr + 16 + P, Math.max(Cr + 16 + P, Wc - Cr - 16 - P)), clamp(cam.centre[1], 48 + P, Math.max(48 + P, Hc - 24 - P))];
    }
    const fovR = cam.fov * DEG;
    focal = Hc / (2 * Math.tan(fovR / 2));
    const Dw = (focal * R) / P;
    cam.D = !cam.init || Dw > cam.D ? Dw : lerp(cam.D, Dw, damp(0.35));
    const s = P / R;
    const tx = (V[0] - centre[0]) / s, ty = (centre[1] - V[1]) / s;
    cam.x = cam.init ? lerp(cam.x, tx, damp(spec ? 0.25 : 0.08)) : tx;
    cam.y = cam.init ? lerp(cam.y, ty, damp(spec ? 0.25 : 0.08)) : ty;
    cam.init = true;
    let sx = 0, sy = 0;
    if (shake > 0) { const a = shake * shake * 0.04 * cam.D / 10; sx = rand(-a, a); sy = rand(-a, a); shake = Math.max(0, shake - dt * 4); }
    camPos = [cam.x + sx, cam.y + sy, cam.D];
    mLookAt(view, camPos, [cam.x + sx, cam.y + sy, cam.D - 10], [0, 1, 0]);
    mPersp(proj, fovR, Wc / Hc, 0.3, 1200);
    // off-axis: the principal point at V (NDC shift)
    proj[8] = -((V[0] / Wc) * 2 - 1); proj[9] = -(1 - (V[1] / Hc) * 2);
    mMul(VP, proj, view);
    mInvert(invVP, VP);
  }
  /** World -> CSS px of the canvas (null behind the camera). */
  function project(p) {
    const x = VP[0] * p[0] + VP[4] * p[1] + VP[8] * p[2] + VP[12], y = VP[1] * p[0] + VP[5] * p[1] + VP[9] * p[2] + VP[13], w = VP[3] * p[0] + VP[7] * p[1] + VP[11] * p[2] + VP[15];
    if (w <= 0.05) return null;
    return [(x / w * 0.5 + 0.5) * cssW, (1 - (y / w * 0.5 + 0.5)) * cssH, w];
  }

  // ---- HUD (astra §4) ----
  const H_ = (tag, cls, txt) => { const e = document.createElement(tag); if (cls) e.className = cls; if (txt != null) e.textContent = txt; return e; };
  const hudLives = H_('div', 'gl3-lives'), hudCount = H_('div', 'gl3-count'), hudTime = H_('div', 'gl3-time'), hudBanner = H_('div', 'gl3-banner'), hudBig = H_('div', 'gl3-big'), hudTitle = H_('div', 'gl3-title', T('glide3d.title', 'Glide Academy'));
  const hudFlash = H_('div', 'gl3-flash');
  hud.append(hudFlash, hudTitle, hudLives, hudCount, hudTime, hudBanner, hudBig);
  const youEl = H_('div', 'gl3-you');
  youEl.innerHTML = '<svg viewBox="-50 -40 100 80" preserveAspectRatio="none"><g fill="none" stroke-linecap="round"><path d="M-30-18A44 30 0 0 1 -6-29M6-29A44 30 0 0 1 30-18M30 18A44 30 0 0 1 6 29M-6 29A44 30 0 0 1 -30 18" stroke="#3A2348" stroke-width="7"/><path d="M-30-18A44 30 0 0 1 -6-29M6-29A44 30 0 0 1 30-18M30 18A44 30 0 0 1 6 29M-6 29A44 30 0 0 1 -30 18" stroke="#FFF9E9" stroke-width="3.5"/></g></svg><i class="gl3-ptr"></i><b class="gl3-youtag"><i></i><span></span></b>';
  if (!opts.spectator) tagLayer.append(youEl);
  youEl.querySelector('.gl3-youtag span').textContent = T('glide3d.you', 'YOU');
  let livesShown = -1, countShown = '', timeShown = '', bigShown = '';
  function heartSvg(on) { return `<svg viewBox="0 0 24 22" class="${on ? 'on' : 'off'}"><path d="M12 20.5C5 15.6 1.6 12 1.6 7.6A5.4 5.4 0 0 1 12 5.2a5.4 5.4 0 0 1 10.4 2.4c0 4.4-3.4 8-10.4 12.9z"/></svg>`; }
  function updateHud() {
    const sc = scene;
    const me = sc.gliders.find((g) => g.me);
    const lives = me ? me.l : -1;
    if (!opts.spectator && lives !== livesShown) {
      if (livesShown > lives && livesShown >= 0) { hudLives.classList.remove('lost'); void hudLives.offsetWidth; hudLives.classList.add('lost'); }
      livesShown = lives;
      hudLives.innerHTML = lives < 0 ? '' : [0, 1, 2].map((i) => heartSvg(i < lives)).join('');
    }
    const n = sc.gliders.length, al = sc.gliders.filter((g) => g.s <= 1).length;
    const ct = `<svg viewBox="0 0 64 64"><path d="M32 6l26 46-26-10L6 52z" fill="#FFF9E9" stroke="#3A2348" stroke-width="5" stroke-linejoin="round"/></svg><span>${al} / ${n}</span>`;
    if (ct !== countShown) { countShown = ct; hudCount.innerHTML = ct; }
    const secs = Math.max(0, Math.floor(sc.t / TICK));
    const tm = String(Math.floor(secs / 60)).padStart(2, '0') + ':' + String(secs % 60).padStart(2, '0');
    if (tm !== timeShown) { timeShown = tm; hudTime.textContent = tm; }
    // the player's own state: out / spectating / respawning / win
    let big = '', cls = '';
    const st = me ? me.s : -1;
    if (winner) { big = winner; cls = 'win'; }
    else if (!opts.spectator && me && (st === 2 || st === 3)) {
      if (practice) { big = T('glide3d.respawning', 'RESPAWNING'); cls = 'resp'; }
      else { big = (me.koT ?? 0) < 0.65 ? T('glide3d.out', 'OUT!') : T('glide3d.spectating', 'SPECTATING'); cls = (me.koT ?? 0) < 0.65 ? 'out' : 'spec'; }
    }
    const key = cls + '|' + big;
    if (key !== bigShown) { bigShown = key; hudBig.textContent = big; hudBig.className = 'gl3-big ' + cls; }
    el.classList.toggle('me-out', !opts.spectator && !practice && !!me && st >= 2);
  }
  function announce(moves) {
    for (const m of moves || []) {
      const key = m.p === 'spiralIn' || m.p === 'spiralOut' ? 'spiral' : m.p || '';
      if (!key || seenPatterns.has(key)) continue;
      seenPatterns.add(key);
      const txt = T('glide3d.p.' + key, null);
      if (txt) bannerQ.push(txt);
    }
    nextBanner();
  }
  function nextBanner() {
    if (banner || !bannerQ.length) return;
    banner = { t: 0, len: bannerQ.length > 1 ? 1.3 : 1.6 };
    hudBanner.textContent = bannerQ.shift();
    hudBanner.classList.remove('show'); void hudBanner.offsetWidth; hudBanner.classList.add('show');
  }

  // ---- tags (astra §4.3) ----
  const tagPool = [];
  function tagEl(i) {
    while (tagPool.length <= i) { const e = H_('div', 'gl3-tag'); e.innerHTML = '<i class="fill"></i><span></span>'; tagLayer.append(e); tagPool.push(e); }
    return tagPool[i];
  }
  let tagPick = [], tagPickAt = 0;
  function updateTags(now, drawn) {
    const spec = !!opts.spectator;
    const me = scene.gliders.find((g) => g.me);
    const cap = spec ? 36 : L.tags;
    if (now - tagPickAt > 100) {
      tagPickAt = now;
      const ref = me || { x: scene.cam[0], y: scene.cam[1] };
      const cand = scene.gliders.filter((g) => !g.me && g.s <= 1);
      cand.sort((a, b) => (Math.hypot(a.x - ref.x, a.y - ref.y) * (tagPick.includes(a.id) ? 0.85 : 1)) - (Math.hypot(b.x - ref.x, b.y - ref.y) * (tagPick.includes(b.id) ? 0.85 : 1)) || info(a.id).slot - info(b.id).slot);
      tagPick = cand.slice(0, cap).map((g) => g.id);
    }
    const boxes = [];
    let i = 0;
    // the local marker first
    if (!spec) {
      const p = me && me.s <= 1 ? drawn.get(me.id) : null;
      if (p) {
        const wpx = clamp(p.px + 14, 36, 82);
        youEl.style.display = '';
        youEl.style.transform = `translate3d(${p.sx.toFixed(1)}px,${p.sy.toFixed(1)}px,0)`;
        youEl.style.setProperty('--w', wpx.toFixed(0) + 'px');
        youEl.querySelector('.gl3-youtag i').style.background = cssColor(info(me.id).sc.c);
        boxes.push([p.sx - wpx / 2, p.sy - wpx * 0.33 - 40, p.sx + wpx / 2, p.sy + wpx * 0.33]);
      } else youEl.style.display = 'none';
    }
    for (const id of tagPick) {
      const p = drawn.get(id);
      const g = scene.gliders.find((x) => x.id === id);
      if (!p || !g) continue;
      const inf = info(id);
      const e = tagEl(i);
      const name = inf.name || '?';
      if (e._name !== name) { e._name = name; e._w = 0; e.querySelector('span').textContent = name; e.style.setProperty('--c', cssColor(inf.sc.c)); }
      if (e._l !== g.l) { e._l = g.l; e.querySelector('.fill').style.width = (clamp(g.l / 3, 0, 1) * 100).toFixed(0) + '%'; }
      const w = e._w || (e._w = e.offsetWidth || 70), hgt = spec ? 30 : 19;
      let x = p.sx, y = p.sy - p.py - 6 - hgt / 2, ok = false;
      for (const [dx, dy] of [[0, 0], [-18, 0], [18, 0], [0, -18]]) {
        const bx = [x + dx - w / 2 - 2, y + dy - hgt / 2 - 2, x + dx + w / 2 + 2, y + dy + hgt / 2 + 2];
        if (!boxes.some((b) => bx[0] < b[2] && bx[2] > b[0] && bx[1] < b[3] && bx[3] > b[1])) { x += dx; y += dy; boxes.push(bx); ok = true; break; }
      }
      if (!ok && !spec) continue;
      e.style.display = '';
      e.style.transform = `translate3d(${(x - w / 2).toFixed(1)}px,${(y - hgt / 2).toFixed(1)}px,0)`;
      i++;
    }
    for (let j = i; j < tagPool.length; j++) tagPool[j].style.display = 'none';
  }
  const cssColor = (c) => `rgb(${c.slice(0, 3).map((x) => Math.round(Math.pow(clamp(x, 0, 1), 1 / 2.2) * 255)).join(',')})`;

  // ---- frame ----
  let raf = 0, lastDraw = 0, destroyed = false, lost = false, frames = 0, drawMs = 0, slow = 0;
  canvas.addEventListener('webglcontextlost', (e) => { e.preventDefault(); lost = true; if (opts.onLost) opts.onLost(); });
  function loop(now) {
    raf = requestAnimationFrame(loop);
    if (document.hidden || lost || destroyed) return;
    if (now - lastDraw < 1000 / FPS_CAP - 2) return;
    const dt = Math.min(0.1, lastDraw ? (now - lastDraw) / 1000 : 0.016);
    lastDraw = now;
    const t0 = performance.now();
    try { frame(now, dt); } catch (e) { console.error(e); }
    const ms = performance.now() - t0;
    drawMs = drawMs * 0.9 + ms * 0.1;
    frames++;
    // a weak GPU: frames slow for a while -> lower the pixel ratio (astra §7.3 step 4); FrameWatch keeps its own record
    if (dt > 0.034) slow++; else slow = Math.max(0, slow - 1);
    if (slow > 90 && dprAdapt > 0.6) { slow = 0; dprAdapt = Math.max(0.6, dprAdapt - 0.15); resize(); }
    watch.feed(dt);
  }

  const drawnAt = new Map();
  let ownHook = null;   // { own(now, streamMe) -> {x, y, rl, pt, s} | null, clock(now) -> server tick | null } (setOwn)
  function frame(now, dt) {
    if (!W) resize();
    counters.draws = 0;
    // own-avatar prediction (glidescreen.js): the swarms on the predicted glider's clock, the own glider where the phone flies it
    const ownT = ownHook && ownHook.clock ? ownHook.clock(now) : null;
    scene = stream.sample(now, ownT);
    const t = (now / 1000) % 600;
    if (!scene) { clearOnly(); return; }
    if (ownHook) {
      const gi = scene.gliders.findIndex((g) => g.me);
      const o = ownHook.own(now, gi >= 0 ? scene.gliders[gi] : null);
      if (o && gi >= 0) scene.gliders[gi] = { ...scene.gliders[gi], ...o };
    }
    {
      const me = scene.gliders.find((g) => g.me);
      drawnOwn = me && me.s <= 1 && Number.isFinite(scene.swarmT) ? { k: scene.swarmT, x: me.x, y: me.y } : null;
    }
    dbg.renderT = scene.t; dbg.swarms = scene.swarms.length; dbg.gliders = scene.gliders.length;
    // view-side glider state (knock-outs, wobble, trails)
    for (const g of scene.gliders) {
      const v = info(g.id);
      if (g.s <= 1 && v.ko && (v.prevS === 3 || v.prevS === 2) && practice) { v.ko = null; v.alpha = 1; }
      if (g.s === 2 && !v.ko) startKo(v);
      if (v.ko) g.koT = v.ko.t;
      v.prevS = g.s;
    }
    placeCamera(dt);
    gl.viewport(0, 0, W, H);
    gl.clearColor(0.03, 0.02, 0.1, 1);
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
    gl.disable(gl.CULL_FACE); gl.disable(gl.BLEND); gl.depthMask(true);

    // sky (no depth)
    gl.disable(gl.DEPTH_TEST); gl.depthMask(false);
    gl.useProgram(P.sky.p);
    gl.uniformMatrix4fv(P.sky.u.uInvVP, false, invVP);
    gl.uniform3fv(P.sky.u.uCam, camPos);
    gl.uniform3fv(P.sky.u.uTop, hex('191547').slice(0, 3)); gl.uniform3fv(P.sky.u.uMid, hex('3E3590').slice(0, 3)); gl.uniform3fv(P.sky.u.uBottom, hex('9C8BE8').slice(0, 3));
    gl.uniform1f(P.sky.u.uHorizon, -0.1); gl.uniform1f(P.sky.u.uTime, t); gl.uniform1f(P.sky.u.uAurora, 1.5); gl.uniform1i(P.sky.u.uCurtains, L.aurora);
    draw(fullTri);
    gl.enable(gl.DEPTH_TEST); gl.depthMask(true);

    // clouds and islands
    if (L.clouds > 0) {
      gl.useProgram(P.clouds.p);
      const u = P.clouds.u;
      gl.uniformMatrix4fv(u.uVP, false, VP); gl.uniformMatrix4fv(u.uView, false, view);
      gl.uniformMatrix4fv(u.uModel, false, mTRS(model, [camPos[0], -40, -300], [0, 0, 0, 1], 1));
      gl.uniform3fv(u.uBase, hex('5B4FB8').slice(0, 3)); gl.uniform3fv(u.uPuff, hex('E9E4FF').slice(0, 3)); gl.uniform3fv(u.uFar, hex('9C8CE8').slice(0, 3));
      gl.uniform2f(u.uOffset, 0, -scene.dz * 0.35); gl.uniform1f(u.uScale, 0.03); gl.uniform1f(u.uTime, t); gl.uniform1f(u.uLayers, L.clouds);
      draw(cloudPlane);
    }
    gl.useProgram(P.toon.p);
    gl.uniformMatrix4fv(P.toon.u.uVP, false, VP); gl.uniformMatrix4fv(P.toon.u.uView, false, view);
    gl.uniform3fv(P.toon.u.uFog, hex('9C8BE8').slice(0, 3)); gl.uniform1f(P.toon.u.uFogAmt, 0.6);
    const SPAN = 520, nIsle = L.isles;
    for (let k = 0; k < nIsle; k++) {
      const kk = Math.round(k * 26 / nIsle);
      const side = kk % 2 === 0 ? -1 : 1;
      const rr = scene.r + 7 + mgHash(kk * 51 + 4) * 30;
      const z = -SPAN + 40 + ((((scene.dz * 0.8 + kk * (SPAN / 26)) % SPAN) + SPAN) % SPAN);
      const y = -11 + mgHash(kk * 51 + 3) * 13, s = 1 + mgHash(kk * 51 + 5) * 1.4;
      gl.uniformMatrix4fv(P.toon.u.uModel, false, mTRS(model, [side * rr, y, z], qAxis(0, 1, 0, kk * 1.3), s));
      draw(isleMesh);
    }

    // rings (stand still in the world, slide toward the camera, wrap round)
    const r = scene.r * 1.04;
    gl.useProgram(P.ring.p);
    const ru = P.ring.u;
    gl.uniformMatrix4fv(ru.uVP, false, VP); gl.uniformMatrix4fv(ru.uView, false, view);
    gl.uniform1f(ru.uStripes, 24); gl.uniform1f(ru.uFade, 1);
    const span = 14 * RING_GAP;
    const bulbs = [];
    for (let k = 0; k < 14; k++) {
      const z = TUNNEL_FRONT - span + ((((scene.dz + k * RING_GAP) % span) + span) % span);
      if (TUNNEL_FRONT - z > L.rings * RING_GAP + 1) continue;
      gl.uniform1f(ru.uFade, clamp((cam.D - z - 2) / 8, 0, 1));
      gl.uniformMatrix4fv(ru.uModel, false, mTRS(model, [0, 0, z], [0, 0, 0, 1], [r, r, r * 0.6 + 2]));
      gl.uniform3fv(ru.uColor, RING_COL[k % 3].slice(0, 3));
      draw(meshes.ring);
      const nb = L.bulbs;
      for (let j = 0; j < nb; j++) {
        const a = Math.PI * 2 * (j + 0.5 * (k % 2)) / nb, bs = 0.1 + r * 0.008;
        const col = PARTY[(k * 12 + j) % 7], tw = 0.75 + 0.25 * Math.sin(t * 3 + k * 1.7 + j * 2.3);
        bulbs.push([Math.cos(a) * r * 0.955, Math.sin(a) * r * 0.965, z, bs * 3.2, 5, 0, col[0] * tw, col[1] * tw, col[2] * tw, 0.95]);
      }
    }

    // swarms: depth rings, walls, balls, telegraphs
    const balls = [], walls = [], pts = [];
    let nd = 0;
    for (const s of scene.swarms) {
      const z = s.z, fade = s.fade;
      if (fade <= 0) continue;
      const xray = 1 - smoothstep(12, 26, z);
      if (nd < 10 && z > 0) {
        gl.uniformMatrix4fv(ru.uModel, false, mTRS(model, [0, 0, -z], [0, 0, 0, 1], [r, r, 2.2]));
        gl.uniform3fv(ru.uColor, (s.k === 0 ? C.gold : s.k === 2 ? C.red : C.tangerine).slice(0, 3));
        gl.uniform1f(ru.uStripes, 48); gl.uniform1f(ru.uFade, 1);
        draw(meshes.depth);
        gl.uniform1f(ru.uStripes, 24);
        nd++;
      }
      if (s.m) {
        if (!seenSwarms.has(s.id)) { seenSwarms.add(s.id); announce(s.m); }
        if (z > 3 && z < 62 && s.ta > s.ag) {
          const show = clamp((62 - z) / 10, 0, 1) * clamp((z - 3) / 4, 0, 1);
          const src = s.k === 0 ? s.g0 : s.b0, nowA = s.k === 0 ? s.g : s.b;
          let n = src && nowA ? Math.min(src.length, nowA.length) / 3 : 0;
          if (s.k !== 0) n = Math.min(n, s.k === 2 ? 1 : 0);
          const pc = s.k === 0 ? C.gold : C.pathGiant;
          const steps = Math.min(9, Math.round(L.trails >= 8 ? 9 : 6));
          for (let k2 = 0; k2 < n; k2++) {
            const b0 = [src[k2 * 3], src[k2 * 3 + 1], src[k2 * 3 + 2]];
            const end = evalMotion(s, b0, k2, s.ta, scene.r);
            if ((end[0] - nowA[k2 * 3]) ** 2 + (end[1] - nowA[k2 * 3 + 1]) ** 2 < 0.09) continue;
            for (let i = 1; i <= steps; i++) {
              const f = i / (steps + 1), p = evalMotion(s, b0, k2, lerp(s.ag, s.ta, f), scene.r);
              const march = 0.75 + 0.25 * Math.sin(t * 9 - i * 0.9);
              pts.push([p[0], p[1], -z + 0.06, (0.2 + 0.2 * f) * (s.k === 0 ? 1 : 1.6), 1, 0, pc[0], pc[1], pc[2], show * march]);
            }
            const pulse = 1 + 0.05 * Math.sin(t * 7);
            pts.push([end[0], end[1], -z + 0.07, 2 * end[2] * pulse, 4, 0, 1, 1, 1, show * 0.9]);
          }
        }
      }
      if (s.k === 0) walls.push({ s, z, fade, xray });
      else for (let k2 = 0; k2 + 2 < s.b.length && balls.length < MAX_BALLS; k2 += 3) {
        const giant = s.k === 2 && k2 === 0, kk = k2 / 3;
        const col = giant ? C.tangerine : WARM[(((s.id * 31 + kk) % 5) + 5) % 5];
        balls.push([s.b[k2], s.b[k2 + 1], -z, s.b[k2 + 2], col[0], col[1], col[2], fade, giant ? 1 : 0, xray, t * (giant ? 0.5 : 1.2) + kk, 0]);
      }
    }
    dbg.balls = balls.length; dbg.walls = walls.length;
    const wallU = P.wall.u;
    const drawWalls = (xr) => {
      gl.useProgram(P.wall.p);
      gl.uniformMatrix4fv(wallU.uVP, false, VP); gl.uniformMatrix4fv(wallU.uView, false, view);
      gl.uniform1f(wallU.uRadius, scene.r); gl.uniform1f(wallU.uTime, t);
      for (const w of walls) {
        if (xr && w.xray <= 0.01) continue;
        const s = w.s, gc = Math.min(8, (s.g.length / 3) | 0), arr = new Float32Array(24);
        for (let k = 0; k < gc * 3; k++) arr[k] = s.g[k];
        gl.uniform1i(wallU.uGapCount, gc); gl.uniform3fv(wallU.uGaps, arr);
        gl.uniform1f(wallU.uZ, -w.z); gl.uniform1f(wallU.uFade, w.fade); gl.uniform1f(wallU.uXr, xr ? w.xray : 0);
        const pp = PAPERS[((s.id % 3) + 3) % 3];
        gl.uniform3fv(wallU.uPaper, pp[0].slice(0, 3)); gl.uniform3fv(wallU.uPaper2, pp[1].slice(0, 3)); gl.uniform3fv(wallU.uRibbon, pp[2].slice(0, 3));
        draw(wallQuad);
      }
    };
    drawWalls(false);
    const drawBalls = (xr) => {
      if (!balls.length) return;
      gl.useProgram(P.ball.p);
      gl.uniformMatrix4fv(P.ball.u.uVP, false, VP); gl.uniformMatrix4fv(P.ball.u.uView, false, view);
      gl.uniform3fv(P.ball.u.uCam, camPos); gl.uniform1f(P.ball.u.uXray, xr ? 1 : 0);
      for (const giant of [false, true]) {
        const list = balls.filter((b) => (b[8] > 0.5) === giant && (!xr || b[9] > 0.01));
        if (!list.length) continue;
        const m = giant ? meshes.giant : meshes.ball;
        bindMesh(m);
        const data = new Float32Array(list.length * 12);
        list.forEach((b, i) => data.set(b, i * 12));
        gl.bindBuffer(gl.ARRAY_BUFFER, ballBuf);
        gl.bufferData(gl.ARRAY_BUFFER, data, gl.DYNAMIC_DRAW);
        if (inst) {
          for (const [loc, off] of [[ATTR.aJ, 0], [ATTR.aW, 16], [ATTR.aFace, 32]]) { gl.enableVertexAttribArray(loc); gl.vertexAttribPointer(loc, 4, gl.FLOAT, false, 48, off); inst.div(loc, 1); enabled.add(loc); }
          gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, m.ib);
          inst.draw(m.count, m.type, list.length); counters.draws++;
          for (const loc of [ATTR.aJ, ATTR.aW, ATTR.aFace]) inst.div(loc, 0);
        } else {
          for (const loc of [ATTR.aJ, ATTR.aW, ATTR.aFace]) { gl.disableVertexAttribArray(loc); enabled.delete(loc); }
          for (const b of list) { gl.vertexAttrib4f(ATTR.aJ, b[0], b[1], b[2], b[3]); gl.vertexAttrib4f(ATTR.aW, b[4], b[5], b[6], b[7]); gl.vertexAttrib4f(ATTR.aFace, b[8], b[9], b[10], b[11]); gl.drawElements(gl.TRIANGLES, m.count, m.type, 0); counters.draws++; }
        }
      }
    };
    drawBalls(false);

    // gliders: planes (+ Basic riders) in one batch, then the glb riders
    const verts = [], idx = [];
    drawnAt.clear();
    const me = scene.gliders.find((g) => g.me);
    const avList = [];
    for (const g of scene.gliders) {
      const v = info(g.id);
      if (g.s === 3 && !v.ko) continue;
      let pos, rq, alpha = 1, scale = 1;
      if (v.ko) {
        const ko = v.ko; ko.t += dt;
        ko.vel[1] -= 9.8 * dt;
        const kd = Math.min(1, 1.9 * dt); ko.vel = ko.vel.map((x) => x - x * kd);
        ko.vel[2] += (0.75 * scene.v - ko.vel[2]) * Math.min(1, 0.9 * dt);
        const leaf = clamp(ko.t - 0.35, 0, 1);
        ko.pos = [ko.pos[0] + ko.vel[0] * dt + Math.cos(ko.t * 4.6) * 1.6 * leaf * dt, ko.pos[1] + ko.vel[1] * dt, ko.pos[2] + ko.vel[2] * dt];
        ko.ang = ko.ang.map((x) => x * (1 - Math.min(1, 1.6 * dt)));
        const w = Math.hypot(...ko.ang);
        if (w > 1e-3) ko.rot = qNormMul(qAxis(ko.ang[0] / w, ko.ang[1] / w, ko.ang[2] / w, w * dt), ko.rot);
        pos = ko.pos; rq = qMul(ko.rot, qAxis(0, 0, 1, 0.7 * leaf * Math.sin(ko.t * 4.6)));
        alpha = clamp((3.2 - ko.t) / 0.5, 0, 1) * clamp((cam.D - ko.pos[2] - 1.2) / 2.5, 0, 1);
        scale = lerp(1, 0.6, clamp(ko.t / 1.0, 0, 1));
        if (ko.t > 3.5 || alpha <= 0.01) continue;
        if (Math.random() < dt * 10) emit(0, pos, rdir().map((x) => x * 0.4), hex('DAD3EA'), 0.5, 0.25, 0.6, 0, 1, 0, 0.5 * alpha);
      } else {
        pos = [g.x, g.y, -g.z];
        const bob = 0.04 * Math.sin(t * 2.2 + v.slot * 1.3);
        rq = qMul(qAxis(1, 0, 0, g.pt + bob), qAxis(0, 0, 1, -g.rl));
        if (v.wob > 0) {
          v.wobT += dt;
          const back = Math.exp(-10 * v.wobT), wo = Math.exp(-5 * v.wobT);
          pos = [pos[0] + v.wobDir[0] * 0.9 * back, pos[1] + v.wobDir[1] * 0.9 * back, pos[2] + v.wobDir[2] * 0.9 * back];
          rq = qMul(rq, qMul(qAxis(1, 0, 0, 0.25 * wo * Math.sin(v.wobT * 15)), qMul(qAxis(0, 1, 0, 2.2 * wo * v.wobT), qAxis(0, 0, 1, 0.55 * wo * Math.sin(v.wobT * 18)))));
          if (v.wobT > 0.9) v.wob = 0;
        }
        if (g.s === 1) alpha = 0.58 + 0.42 * (0.5 + 0.5 * Math.sin(t * 6 * Math.PI));
        // wing-tip trails (own + nearest few)
        v.trail += dt * 16;
        if (v.trail >= 1 && (g.me || avList.length < L.trails)) {
          v.trail = 0;
          const cl = v.sc.c.map((x, i) => (i < 3 ? lerp(x, 1, 0.35) : x));
          for (const sx of [-0.66, 0.66]) emit(1, rotAdd(pos, rq, [sx, 0.1, 0.55]), [0, 0, scene.v * 0.5], cl, 0.35, 0.11, 0.02, 0, 0, 0, 0.8);
        }
        // a minimum apparent size: 24 px for the own plane, 12 px for the others (astra §3.1), at most x1.35
        const d = Math.max(1, camPos[2] - pos[2]), px = 1.35 * focal / d;
        scale = clamp((g.me ? 24 : 12) / px, 1, 1.35);
        // remote gliders crowding the local one turn see-through (astra §1.3)
        if (me && !g.me && me.s <= 1 && Math.hypot((g.x - me.x) * focal / d, (g.y - me.y) * focal / d) < 30) alpha = Math.min(alpha, 0.5);
      }
      v.pos = pos; v.rot = rq; v.scale = scale;
      v.flash = Math.max(0, v.flash - dt * 6);
      const M = mTRS(new Float32Array(16), pos, rq, scale);
      appendTemplate(verts, idx, PLANE, M, v.sc.c, v.flash, alpha);
      if (level === 'light' || !rend) appendRider(verts, idx, M, v, alpha);
      else avList.push({ g, v, M, alpha });
      const pr = project(pos);
      if (pr) drawnAt.set(g.id, { sx: pr[0], sy: pr[1], px: 1.35 * scale * focal / pr[2], py: 0.5 * scale * focal / pr[2] + 8 });
    }
    // the Basic riders / planes batch
    if (idx.length) {
      gl.useProgram(P.batch.p);
      gl.uniformMatrix4fv(P.batch.u.uVP, false, VP);
      const vd = new Float32Array(verts);
      gl.bindBuffer(gl.ARRAY_BUFFER, batchBuf);
      gl.bufferData(gl.ARRAY_BUFFER, vd, gl.DYNAMIC_DRAW);
      rawAttribs([[ATTR.aPos, 3, 40, 0], [ATTR.aNrm, 3, 40, 12], [ATTR.aCol, 4, 40, 24]]);
      gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, batchIdx);
      const big = verts.length / 10 > 65535;
      gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, big ? new Uint32Array(idx) : new Uint16Array(idx), gl.DYNAMIC_DRAW);
      gl.drawElements(gl.TRIANGLES, idx.length, big ? gl.UNSIGNED_INT : gl.UNSIGNED_SHORT, 0); counters.draws++;
    }
    // the glb riders: own + the nearest few full, the rest the glide LOD
    if (rend && avList.length) {
      const ref = me || { x: scene.cam[0], y: scene.cam[1] };
      avList.sort((a, b) => (b.g.me - a.g.me) || Math.hypot(a.g.x - ref.x, a.g.y - ref.y) - Math.hypot(b.g.x - ref.x, b.g.y - ref.y));
      rend.setFrame({ VP, cam: camPos, sun: [-0.42, 0.66, 0.62].map((x) => x / Math.hypot(-0.42, 0.66, 0.62)), sunCol: [1.05, 1.0, 1.0], sky: hex('B7A8F0').slice(0, 3), ground: hex('5B4FB8').slice(0, 3), amb: 0.75, fog: hex('9C8BE8').slice(0, 3), fogR: [200, 900] });
      const prog = gl.getParameter(gl.CURRENT_PROGRAM);
      rend.begin();
      let fullUsed = 0;
      for (const a of avList) {
        const wantFull = level !== 'low' && (a.g.me || fullUsed < L.full - 1);
        const fullUrl = AVATAR_URL(a.v.avatar), lodUrl = AVATAR_LOD_URL(a.v.avatar);
        let m = wantFull ? avatarModel(fullUrl, a.g.me) : null;
        if (wantFull) fullUsed++;
        if (!m) m = avatarModel(lodUrl, a.g.me);
        if (!m) { const e = avatars.get(wantFull ? fullUrl : lodUrl); if (e && e.state === 'failed' && wantFull) m = avatarModel(lodUrl, a.g.me); }
        if (!m) { rend.end(prog); appendRiderNow(a); rend.begin(); continue; }
        const Mav = mMul(new Float32Array(16), a.M, mTRS(model, [0, 0.06, 0.18], qAxis(0, 1, 0, Math.PI), 0.95));
        rend.draw(m, Mav, a.alpha < 1 ? { alpha: a.alpha } : {});
      }
      rend.end(prog);
      for (let l = 0; l < 8; l++) gl.disableVertexAttribArray(l);
      enabled.clear();
    }

    // see-through copies of the obstacles over the flock: only where something (a glider) is in front of them
    if (L.xray) {
      gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false); gl.depthFunc(gl.GREATER);
      drawWalls(true); drawBalls(true);
      gl.depthFunc(gl.LESS); gl.depthMask(true); gl.disable(gl.BLEND);
    }

    // the tunnel (transparent, after the opaque world)
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    gl.useProgram(P.tunnel.p);
    gl.uniformMatrix4fv(P.tunnel.u.uVP, false, VP); gl.uniformMatrix4fv(P.tunnel.u.uView, false, view);
    gl.uniformMatrix4fv(P.tunnel.u.uModel, false, mTRS(model, [0, 0, 0], [0, 0, 0, 1], [r, r, 1]));
    gl.uniform1f(P.tunnel.u.uScroll, scene.dz); gl.uniform1f(P.tunnel.u.uRadius, r); gl.uniform1f(P.tunnel.u.uDanger, 0);
    draw(meshes.tunnel);

    // snow streaks rushing past, then all points (bulbs, telegraphs, particles)
    snowAcc += dt * (L.snow + scene.v * L.snow / 20);
    while (snowAcc >= 1) {
      snowAcc -= 1;
      const a = rand(0, Math.PI * 2), rr2 = scene.r * rand(0.3, 1.25);
      emit(1, [Math.cos(a) * rr2, Math.sin(a) * rr2, -90], [0, 0, scene.v * 1.6], C.snow, Math.min(4, 110 / (scene.v * 1.6)), 0.12, 0.14, 0, 0, 0, 0.8);
    }
    const live = [];
    for (const p of parts) {
      p.life += dt;
      if (p.life >= p.max) continue;
      p.vel[1] -= p.gravity * dt;
      if (p.drag > 0) { const k2 = Math.max(0, 1 - p.drag * dt); p.vel = p.vel.map((x) => x * k2); }
      p.pos = [p.pos[0] + p.vel[0] * dt, p.pos[1] + p.vel[1] * dt, p.pos[2] + p.vel[2] * dt];
      p.rot += p.rotVel * dt;
      if (p.pos[2] > camPos[2] - 0.6) continue;
      live.push(p);
    }
    parts.length = 0; parts.push(...live);
    const all = bulbs.concat(pts);
    for (const p of parts) {
      const tt = p.life / p.max, size = lerp(p.size0, p.size1, 1 - (1 - tt) * (1 - tt));
      const near = clamp((camPos[2] - p.pos[2] - 1) / 6, 0, 1);
      all.push([p.pos[0], p.pos[1], p.pos[2], size, p.shape, p.rot, p.col[0], p.col[1], p.col[2], p.alpha * Math.min(1, (1 - tt) * 3.5) * near]);
    }
    if (all.length) {
      const data = new Float32Array(all.length * 10);
      all.forEach((p, i) => data.set(p, i * 10));
      gl.useProgram(P.part.p);
      gl.uniformMatrix4fv(P.part.u.uVP, false, VP);
      gl.uniform1f(P.part.u.uPx, (H / 2) / Math.tan(cam.fov * DEG / 2));
      gl.bindBuffer(gl.ARRAY_BUFFER, partBuf);
      gl.bufferData(gl.ARRAY_BUFFER, data, gl.DYNAMIC_DRAW);
      rawAttribs([[ATTR.aPos, 3, 40, 0], [ATTR.aNrm, 3, 40, 12], [ATTR.aCol, 4, 40, 24]]);
      gl.drawArrays(gl.POINTS, 0, all.length); counters.draws++;
    }

    // speed lines over the 3D view
    const amount = clamp((scene.v - 14) / 30, 0.12, 1);
    gl.disable(gl.DEPTH_TEST);
    gl.useProgram(P.speed.p);
    gl.uniform1f(P.speed.u.uAmount, amount); gl.uniform1f(P.speed.u.uTime, t); gl.uniform1f(P.speed.u.uAspect, cssW / cssH);
    draw(fullTri);
    gl.enable(gl.DEPTH_TEST); gl.depthMask(true); gl.disable(gl.BLEND);

    // DOM: tags, HUD, banner
    updateTags(now, drawnAt);
    updateHud();
    if (banner) { banner.t += dt; if (banner.t > banner.len + 0.25) { banner = null; hudBanner.classList.remove('show'); nextBanner(); } }
  }
  let snowAcc = 0;
  function clearOnly() {
    gl.viewport(0, 0, W, H);
    gl.clearColor(0.1, 0.08, 0.28, 1);
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
  }
  function smoothstep(a, b, x) { const k = clamp((x - a) / (b - a), 0, 1); return k * k * (3 - 2 * k); }
  function qNormMul(a, b) { const q = qMul(a, b), l = Math.hypot(...q) || 1; return q.map((x) => x / l); }
  function rotAdd(p, q, v) { const m = mTRS(new Float32Array(16), p, q, 1); return [m[0] * v[0] + m[4] * v[1] + m[8] * v[2] + m[12], m[1] * v[0] + m[5] * v[1] + m[9] * v[2] + m[13], m[2] * v[0] + m[6] * v[1] + m[10] * v[2] + m[14]]; }
  /** Appends a template (pos, nrm per vertex; shade 1 = slot colour) transformed by M with the colour (flash: toward white; alpha: dither). */
  function appendTemplate(verts, idx, tpl, M, col, flash, alpha) {
    const base = verts.length / 10;
    for (let i = 0; i < tpl.n; i++) {
      const x = tpl.pos[i * 3], y = tpl.pos[i * 3 + 1], z = tpl.pos[i * 3 + 2], nx = tpl.nrm[i * 3], ny = tpl.nrm[i * 3 + 1], nz = tpl.nrm[i * 3 + 2];
      const s = tpl.shade[i];
      verts.push(M[0] * x + M[4] * y + M[8] * z + M[12], M[1] * x + M[5] * y + M[9] * z + M[13], M[2] * x + M[6] * y + M[10] * z + M[14],
        M[0] * nx + M[4] * ny + M[8] * nz, M[1] * nx + M[5] * ny + M[9] * nz, M[2] * nx + M[6] * ny + M[10] * nz,
        lerp(col[0] * s, 1, flash * 0.75), lerp(col[1] * s, 1, flash * 0.75), lerp(col[2] * s, 1, flash * 0.75), alpha);
      idx.push(base + i);
    }
  }
  function appendRider(verts, idx, M, v, alpha) {
    const Mr = mMul(new Float32Array(16), M, mTRS(new Float32Array(16), [0, 0.06, 0.12], [0, 0, 0, 1], 0.95));
    const base = verts.length / 10, c1 = v.sc.c, c2 = v.sc.c2;
    for (let i = 0; i < RIDER.n; i++) {
      const x = RIDER.pos[i * 3], y = RIDER.pos[i * 3 + 1], z = RIDER.pos[i * 3 + 2], nx = RIDER.nrm[i * 3], ny = RIDER.nrm[i * 3 + 1], nz = RIDER.nrm[i * 3 + 2];
      const tg = RIDER.tag[i];
      const c = tg === 1 ? c1 : tg === 2 ? (v.sc.tone === 1 ? hex('3A2348') : c2) : [RIDER.col[i * 4], RIDER.col[i * 4 + 1], RIDER.col[i * 4 + 2]];
      verts.push(Mr[0] * x + Mr[4] * y + Mr[8] * z + Mr[12], Mr[1] * x + Mr[5] * y + Mr[9] * z + Mr[13], Mr[2] * x + Mr[6] * y + Mr[10] * z + Mr[14],
        Mr[0] * nx + Mr[4] * ny + Mr[8] * nz, Mr[1] * nx + Mr[5] * ny + Mr[9] * nz, Mr[2] * nx + Mr[6] * ny + Mr[10] * nz, c[0], c[1], c[2], alpha);
    }
    for (const k of RIDER.idx) idx.push(base + k);
  }
  /** A glb rider not on the GPU yet: drawn at once as the Basic rider (its own small draw). */
  function appendRiderNow(a) {
    const verts = [], idx = [];
    appendRider(verts, idx, a.M, a.v, a.alpha);
    gl.useProgram(P.batch.p);
    gl.uniformMatrix4fv(P.batch.u.uVP, false, VP);
    gl.bindBuffer(gl.ARRAY_BUFFER, batchBuf);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(verts), gl.DYNAMIC_DRAW);
    rawAttribs([[ATTR.aPos, 3, 40, 0], [ATTR.aNrm, 3, 40, 12], [ATTR.aCol, 4, 40, 24]]);
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, batchIdx);
    gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint16Array(idx), gl.DYNAMIC_DRAW);
    gl.drawElements(gl.TRIANGLES, idx.length, gl.UNSIGNED_SHORT, 0); counters.draws++;
  }
  void batchData; void batchIdxData; void ident;

  resize();
  raf = requestAnimationFrame(loop);

  return {
    el, canvas,
    get level() { return level; },
    feed(m) { const s = stream.feed(m, performance.now()); if (s && s.ro) for (const r2 of s.ro) { const g = gl3.get(r2.id); if (g) g.name = ''; } return !!s; },
    resetStream() { stream.reset(); gl3.clear(); seenPatterns.clear(); seenSwarms.clear(); bannerQ.length = 0; banner = null; winner = null; livesShown = -1; },
    /** Own-avatar prediction hook (glidescreen.js): own(now, streamMe) returns the own glider's fields to draw instead of the stream's
     *  (null: the stream's); clock(now) the server tick the swarms are drawn at (null: the stream's playback point). */
    setOwn(hook) { ownHook = hook || null; },
    /** What the last frame drew: { k (the server tick the swarms stood at), x, y (the own glider, m) } or null (not flying, no data).
     *  Sent with every `in` (gk, gx, gy): the server judges the own glider's hits on this picture (GlideAcademy.ReportView). */
    drawnOwn() { return drawnOwn; },
    /** practice: respawns instead of "out"; fb: the server's cue state ('won' shows the win line). */
    setState(st = {}) {
      if (st.practice != null) practice = !!st.practice;
      if (st.fb) {
        fbState = st.fb.state || '';
        if (fbState === 'won' && !winner) { winner = T('glide3d.youWin', 'YOU WIN!'); const me = scene && scene.gliders.find((g) => g.me); if (me) confetti([me.x, me.y, 0], L.conf, 6); }
      }
      if (st.winner !== undefined) winner = st.winner;
    },
    setLevel,
    relayout() { resize(); },
    probe: () => dbg,
    stats: () => ({ level, w: W, h: H, dpr: +(W / cssW).toFixed(2), drawMs: +drawMs.toFixed(2), frames, draws: counters.draws, buffered: stream.buf.length, parts: parts.length, gliders: dbg.gliders, swarms: dbg.swarms, balls: dbg.balls, walls: dbg.walls, avatars: [...avatars.values()].filter((e) => e.state === 'ready').length, camD: +cam.D.toFixed(2), fov: +cam.fov.toFixed(1), renderT: +dbg.renderT.toFixed(1) }),
    destroy() {
      destroyed = true; avOff = true;
      offGfx(); offRes();
      cancelAnimationFrame(raf);
      if (ro) ro.disconnect();
      for (const e of avatars.values()) if (e.model) e.model.destroy();
      const ext = gl.getExtension('WEBGL_lose_context');
      if (ext) ext.loseContext();
      el.remove();
    },
  };
}
