// Party Elephant phone page: Trapdoor Twirl in 3D, landscape (plain WebGL, no library). Redraws the TV's Trapdoor screen
// (game/src/Minigames/Trapdoor/TrapdoorView.cs) on the phone for online play, and for the browser TV view (`spectator`): the music-box
// stage over the cloud sea at dusk, the ring floor of wooden toy tiles with the sweeping danger wedge, the trapdoors swinging open into the
// glowing pit, the tree on its drum with the spinning star, the rim posts and string lights, the floating gift islands, and every player as
// their own avatar with the TV's moods and reactions; the countdown on the tree, the go counter and the trap toasts.
//
// Art: astra's phone stage (assets-src/trapdoor_phone/build_stage.py -> /models/trapdoor/phone/: td_*.glb with the CC0 photo textures, and
// the look spec in stage.json: floor, wedge, sky, clouds, light) drawn with glb.js; the avatars and their clips are Sizzle's
// (sizzle3d/av/, trapdoor3d/anims.bin adds run, fall, jump). The stream and the layout maths are trapdoorview.js.
//
// Graphics levels (gpucaps.js modelsMode / levelOf, or opts.level):
//   high      the stage glbs with the 1024 px textures, textured floor with normal maps, all avatars with ink outlines, full effects, ≤ 2x pixels
//   standard  the 512 px textures, the same otherwise, ≤ 1.5x pixels
//   low       the 512 px textures with glb.js's cheap lighting, avatars without outlines, fewer particles, ≤ 1.25x pixels
//   light     (Basic; also every WebGL1 phone) the TV's procedural toy stage, untextured floor, the player's own avatar, the others as
//             slot-coloured tokens, 1x pixels
// A phone that runs too slowly drops a level (stored by gpucaps for High / Standard, as the kart views do).
//
//   const v = await createTrapdoor3D({ meId, avatarOf(id), nameOf(id), spectator, level, onLost, log });
//   host.append(v.el); v.feed(viewMsg); v.setLink('direct' | 'relay'); v.destroy();
import { DEG, hex, mIdent, mMul, mTRS, mPersp, v3, mLookAt, qAxis, qMul, qRot, clamp, lerp, rand, Geo, ATTR, compile, geoMesh, slotColors, loadTiledTexture } from './gl3d.js';
import { loadGlb, glbRenderer, bakeStatic } from './glb.js';
import { modelsMode, levelOf, onGraphicsChange, renderDpr, onResolutionChange, FrameWatch, demoteModels, isIOSDevice } from './gpucaps.js';
import { Avatar, loadShared, loadAvatar, resolveAvatar, styleOf, fetchBin, parseClips, AVATAR_SHADERS } from './sizzle3d.js';
import { TrapdoorStream, stageLayout, flapLayout, inSector, runnerSize, treeScale, outerRadius } from './trapdoorview.js';
import { t as tr } from './base.js';

const MODELS = (f) => new URL('../models/trapdoor/phone/' + f, import.meta.url).href;
const ANIMS = new URL('../trapdoor3d/anims.bin', import.meta.url).href;
const FPS_CAP = 30;
const TAU = Math.PI * 2;

/** The graphics levels (see the top of the file). */
export const LEVELS = {
  high: { dpr: 2, tex: 1024, glb: true, lite: false, outline: true, avatars: true, parts: 260, snow: 1, detail: 1 },
  standard: { dpr: 1.5, tex: 512, glb: true, lite: false, outline: true, avatars: true, parts: 180, snow: 0.7, detail: 1 },
  low: { dpr: 1.25, tex: 512, glb: true, lite: true, outline: false, avatars: true, parts: 100, snow: 0.35, detail: 0 },
  light: { dpr: 1, tex: 0, glb: false, lite: true, outline: false, avatars: false, parts: 60, snow: 0, detail: 0 },
};

// ---- astra's look spec (game/assets/minigames/trapdoor/phone/stage.json "look"), sRGB hex -> linear
const L3 = (h) => hex(h).slice(0, 3);
const LOOK = {
  tileA: L3('FFE1AF'), tileB: L3('CE885C'), seam: L3('512337'), ring: L3('B57836'), star: L3('FFDF83'), starLine: L3('743B2C'),
  trimIn: L3('A51D32'), trimGold: L3('F8BD50'), trimInk: L3('301C37'), flapUnder: L3('552039'), flapEdge: L3('E2A34D'),
  sweepA: L3('FF580C'), sweepB: L3('FFAC25'), countA: L3('C6072C'), countB: L3('FF3822'), borderA: L3('35172B'), borderB: L3('FFF1AC'),
  safe: L3('098659'), safeLine: L3('74FFC6'),
  sky: ['493965', 'FF9978', 'AE608F', '513782', '122351'].map(L3), aurora: L3('54E9CA'),
  cloudBase: L3('8477B0'), cloudPuff: L3('FFE0D7'), cloudFar: L3('DE9BC1'),
  sun: v3.norm([-0.60, 0.48, 0.64]), sunCol: L3('FFDAAA'), skyAmb: L3('BCCFFF'), ground: L3('B16B89'), amb: 0.64, fog: L3('C491BB'), fogR: [36, 75],
  bulbs: ['FFE099', 'FF4152', '56FFCD', '85B9FF', 'FFCA52'].map(L3), snow: L3('E7F6FF'),
};
const C = {
  red: hex('F2364B'), gold: hex('FFC93C'), snow: hex('FFFFFF'), pine: hex('27B36A'), pine2: hex('2FC578'), frost: hex('EAF4FF'), berry: hex('B81F3A'),
  twilight: hex('5A2A5E'), midnight: hex('2A1B45'), wood: hex('6E4322'), ink: hex('3A2348'),
};
const PARTY = ['F2364B', 'FFC93C', '27B36A', '38B6FF', 'FF6FA3', '8A5CF6', 'FF8A1F'].map((x) => hex(x));
const vec = (c) => `vec3(${c[0].toFixed(4)}, ${c[1].toFixed(4)}, ${c[2].toFixed(4)})`;

// ================================================================ shaders (GLSL ES 1.00: WebGL1 and 2)
const HEAD = `
#ifdef GL_FRAGMENT_PRECISION_HIGH
precision highp float;
#else
precision mediump float;
#endif
`;
const SHADE = `
uniform vec3 uSun, uSunCol, uSkyC, uGroundC, uFog, uCam; uniform float uAmb; uniform vec2 uFogR;
vec3 lit(vec3 albedo, vec3 n) {
  float nl = max(dot(n, uSun), 0.0);
  vec3 hemi = mix(uGroundC, uSkyC, n.y * 0.5 + 0.5);
  return albedo * (hemi * uAmb + uSunCol * nl * (1.0 - uAmb + 0.15));
}
vec3 finish(vec3 c, vec3 w) {
  c = c / (1.0 + max(c - 0.8, 0.0) * 0.6);
  float f = clamp((distance(w, uCam) - uFogR.x) / (uFogR.y - uFogR.x), 0.0, 1.0);
  c = mix(c, uFog, f * f);
  return pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2));
}
`;
// ---- the floor and the flaps' tops (trapdoor_floor.gdshader with astra's realistic tiles): aUv = the closed floor position in the sim
// plane relative to the first sector's centre when uFlap > 0 (rotated by uAng), the sim-plane position itself on the floor
const VS_FLOOR = `
attribute vec3 aPos; attribute vec3 aNrm; attribute vec4 aCol; attribute vec2 aUv;
uniform mat4 uVP, uModel; uniform float uFlapRot;
varying vec2 vP; varying vec3 vW; varying vec3 vN; varying vec4 vCol;
void main() {
  vec4 w = uModel * vec4(aPos, 1.0);
  float c = cos(uFlapRot), s = sin(uFlapRot);
  vP = vec2(aUv.x * c - aUv.y * s, aUv.x * s + aUv.y * c);
  vW = w.xyz; vN = mat3(uModel[0].xyz, uModel[1].xyz, uModel[2].xyz) * aNrm; vCol = aCol;
  gl_Position = uVP * w;
}`;
const FS_FLOOR = HEAD + SHADE + `
uniform float uRi, uRo, uAng, uWidth, uSectors, uMode, uHeat, uShow, uSafe, uBlur, uTime, uFlap, uTex, uTexLin, uDetail;
uniform sampler2D tD, tN;
varying vec2 vP; varying vec3 vW; varying vec3 vN; varying vec4 vCol;
float hash(float n) { return fract(sin(n * 91.345) * 47453.5453); }
float star5(vec2 p, float r, float rf) {   // signed distance to a five-point star (iq)
  const vec2 k1 = vec2(0.809016994375, -0.587785252292);
  const vec2 k2 = vec2(-k1.x, k1.y);
  p.x = abs(p.x);
  p -= 2.0 * max(dot(k1, p), 0.0) * k1;
  p -= 2.0 * max(dot(k2, p), 0.0) * k2;
  p.x = abs(p.x);
  p.y -= r;
  vec2 ba = rf * vec2(-k1.y, k1.x) - vec2(0.0, 1.0);
  float h = clamp(dot(p, ba) / dot(ba, ba), 0.0, r);
  return length(p - ba * h) * sign(p.y * ba.x - p.x * ba.y);
}
void main() {
  if (uFlap > 0.0 && vCol.a < 0.75) {
    // the door's underside and edges: dark lacquered wood and gold
    vec3 base = vCol.a > 0.25 ? ${vec(LOOK.flapUnder)} : ${vec(LOOK.flapEdge)};
    vec3 n0 = normalize(vN); if (!gl_FrontFacing) n0 = -n0;
    gl_FragColor = vec4(finish(lit(base, n0) + base * 0.25, vW), 1.0);
    return;
  }
  float r = length(vP);
  float an = atan(vP.y, vP.x);
  float seg = 6.2831853 / uSectors;
  float d = abs(mod(an - uAng + seg * 0.5, seg) - seg * 0.5);
  float arc = (d - uWidth * 0.5) * r;      // metres to the sector edge, < 0 inside
  if (uFlap < 0.5 && uMode > 2.5 && arc < 0.0) discard;
  float tiles = 24.0;
  float ta = (an + 3.14159265) / 6.2831853 * tiles;
  float id = floor(ta), tf = fract(ta);
  float tw = r * 6.2831853 / tiles;        // tile width here (m)
  vec2 uv = vec2(tf * tw, r) / 2.4 + vec2(hash(id) * 3.7, hash(id + 5.0) * 1.3);
  vec3 tint = mod(id, 2.0) < 0.5 ? ${vec(LOOK.tileA)} : ${vec(LOOK.tileB)};
  vec3 col;
  vec3 n = vec3(0.0, 1.0, 0.0);
  if (uTex > 0.5) {
    vec3 tx = texture2D(tD, uv).rgb;
    if (uTexLin < 0.5) tx = pow(tx, vec3(2.2));
    col = tx * tint * 1.4;
    if (uDetail > 0.5) {
      vec3 tn = texture2D(tN, uv).xyz * 2.0 - 1.0;
      // tangent = the tile's tangential direction, bitangent = radial (world axes: sim (x, z) -> (x, -z))
      vec2 rd = vP / max(r, 1e-3);
      vec3 T = vec3(-rd.y, 0.0, -rd.x), B = vec3(rd.x, 0.0, -rd.y);
      n = normalize(T * tn.x * 0.7 + B * tn.y * 0.7 + vec3(0.0, 1.0, 0.0) * tn.z);
    }
  } else {
    col = tint * (0.94 + 0.10 * hash(id * 3.1 + floor(r * 1.4)));
    col *= 0.97 + 0.03 * sin(tf * 40.0 + hash(id) * 6.0);
  }
  float aa = fwidthSafe();
  // seams, the two decorative rings, the star inlay, the trims
  float seam = min(tf, 1.0 - tf) * tw;
  col = mix(col, ${vec(LOOK.seam)}, 1.0 - smoothstep(0.012, 0.022, seam));
  float span = uRo - uRi;
  float ring = min(abs(r - (uRi + span * 0.465)), abs(r - (uRi + span * 0.535)));
  col = mix(col, ${vec(LOOK.ring)}, (1.0 - smoothstep(0.018, 0.026, ring)) * 0.9);
  vec2 q = vec2((tf - 0.5) * tw, r - (uRi + span * 0.75));
  float sd = star5(vec2(q.x, -q.y), 0.19, 0.46);
  col = mix(col, ${vec(LOOK.starLine)}, 1.0 - smoothstep(0.0, 0.02, sd));
  col = mix(col, ${vec(LOOK.star)}, 1.0 - smoothstep(-0.03, -0.012, sd));
  col = mix(col, ${vec(LOOK.trimIn)}, 1.0 - smoothstep(0.14, 0.16, r - uRi));
  col = mix(col, ${vec(LOOK.trimGold)}, smoothstep(uRo - 0.235, uRo - 0.215, r));
  col = mix(col, ${vec(LOOK.trimInk)}, smoothstep(uRo - 0.075, uRo - 0.055, r));
  vec3 c = lit(col, n);
  vec3 emit = vec3(0.0);
  // the danger wedge (astra: 45 deg stripes, 0.64 m period; hot orange sweeping, red and faster in the countdown; most of the ring
  // trapped: the safe remainder glows pine green instead)
  if (uMode > 0.5 && uShow > 0.0) {
    float m = 1.0 - smoothstep(-0.02, 0.02, arc);
    float sharp = 1.0 - smoothstep(0.12, 0.5, abs(uBlur));
    if (abs(uBlur) > 0.02) {
      float acc = m;
      for (int i = 1; i <= 5; i++) {
        float off = uBlur * float(i) / 5.0;
        float di = abs(mod(an - uAng + off + seg * 0.5, seg) - seg * 0.5);
        acc += (1.0 - smoothstep(-0.02, 0.02, (di - uWidth * 0.5) * r)) * (1.0 - float(i) / 6.0);
      }
      m = clamp(max(m, acc / 3.5), 0.0, 1.0);
    }
    m *= uShow;
    float counting = clamp(uMode - 1.0, 0.0, 1.0);
    float pulseHz = mix(1.5, 3.6 + 4.0 * uHeat, counting);
    float pulse = 0.5 + 0.5 * sin(uTime * 6.2831853 * pulseHz);
    // wedge-local coordinates: along the radius and across (arc)
    float rel = mod(an - uAng + seg * 0.5, seg) - seg * 0.5;
    float stripe = step(0.5, fract((r + rel * r) / 0.64 * 0.7071 - uTime * mix(0.6, 1.6, uHeat)));
    vec3 hotA = mix(${vec(LOOK.sweepA)}, ${vec(LOOK.countA)}, counting), hotB = mix(${vec(LOOK.sweepB)}, ${vec(LOOK.countB)}, counting);
    vec3 hot = mix(hotA, hotB, stripe);
    float dangerGain = uSafe > 0.5 ? 0.70 : 0.78;
    float safeGain = mix(0.80, 0.55, counting);
    c *= mix(1.0, safeGain, (1.0 - m) * uShow * (1.0 - uSafe));
    c = mix(c, hot * (0.55 + 0.3 * pulse), m * dangerGain);
    emit += hot * mix(0.12, 0.42, pulse) * m;
    if (uSafe > 0.0) {
      float sz = (1.0 - m) * uShow * uSafe;
      c = mix(c, ${vec(LOOK.safe)}, sz * 0.66);
      emit += ${vec(LOOK.safe)} * 0.36 * sz * (0.8 + 0.2 * sin(uTime * 3.0 + r));
      emit += ${vec(LOOK.safeLine)} * (1.0 - smoothstep(0.0, 0.12, arc)) * step(0.0, arc) * sz * 0.9;
    }
    // marching border along the radial cuts
    float border = step(arc, 0.0) * step(-0.15, arc) * uShow * sharp;
    float dash = step(0.5, fract(r / 0.5 - uTime * 1.2 / 0.5));
    c = mix(c, mix(${vec(LOOK.borderA)}, ${vec(LOOK.borderB)}, dash), border);
    c = mix(c, vec3(1.0), (1.0 - smoothstep(0.0, 0.05, abs(arc - 0.04))) * uShow * sharp * 0.8);
  }
  if (uFlap < 0.5 && uMode > 2.5) {
    float edge = 1.0 - smoothstep(0.0, 0.12, arc);   // the hole's dark rim
    c = mix(c, ${vec(LOOK.trimInk)} * 0.6, edge * 0.85);
  }
  gl_FragColor = vec4(finish(c + emit, vW), 1.0);
}`.replace('float aa = fwidthSafe();', '');
// ---- props without textures (Basic, and while the glbs load): mg_toon's two-tone shading, plus unlit vertex colours (the pit)
const VS_BASIC = `
attribute vec3 aPos; attribute vec3 aNrm; attribute vec4 aCol;
uniform mat4 uVP, uModel;
varying vec3 vN; varying vec4 vCol; varying vec3 vW;
void main() { vec4 w = uModel * vec4(aPos, 1.0); vW = w.xyz; vN = mat3(uModel[0].xyz, uModel[1].xyz, uModel[2].xyz) * aNrm; vCol = aCol; gl_Position = uVP * w; }`;
const FS_TOON = HEAD + SHADE + `
uniform vec3 uTintC; uniform float uUnlit, uGlowK;
varying vec3 vN; varying vec4 vCol; varying vec3 vW;
void main() {
  vec3 base = vCol.rgb * uTintC;
  if (uUnlit > 0.5) { gl_FragColor = vec4(pow(clamp(base, 0.0, 1.0), vec3(1.0 / 2.2)), 1.0); return; }
  vec3 n = normalize(vN); if (!gl_FrontFacing) n = -n;
  float ndl = dot(n, uSun);
  float l = smoothstep(-0.03, 0.03, ndl + 0.08);
  float grey = dot(base, vec3(0.299, 0.587, 0.114));
  vec3 sh = mix(vec3(grey), base, 1.15) * 0.74 * vec3(0.787, 0.604, 0.888);
  vec3 col = mix(sh, base, l) * mix(vec3(1.0), uSkyC, 0.15) + base * uGlowK;
  gl_FragColor = vec4(finish(col, vW), 1.0);
}`;
// ---- sky dome (astra's dusk gradient and aurora) and the cloud sea
const VS_SKY = `
attribute vec3 aPos; uniform mat4 uVP; uniform vec3 uCam; varying vec3 vD;
void main() { vD = aPos; gl_Position = uVP * vec4(uCam + aPos * 400.0, 1.0); gl_Position.z = gl_Position.w * 0.9999; }`;
const FS_SKY = HEAD + `
uniform float uTime; varying vec3 vD;
vec3 band(float y) {
  vec3 s0 = ${vec(LOOK.sky[0])}, s1 = ${vec(LOOK.sky[1])}, s2 = ${vec(LOOK.sky[2])}, s3 = ${vec(LOOK.sky[3])}, s4 = ${vec(LOOK.sky[4])};
  if (y < 0.0) return mix(s0, s1, smoothstep(-1.0, 0.0, y));
  if (y < 0.18) return mix(s1, s2, smoothstep(0.0, 0.18, y));
  if (y < 0.52) return mix(s2, s3, smoothstep(0.18, 0.52, y));
  return mix(s3, s4, smoothstep(0.52, 1.0, y));
}
void main() {
  vec3 d = normalize(vD);
  vec3 c = band(d.y);
  float az = atan(d.x, -d.z);
  float rib = 0.36 + 0.075 * sin(3.0 * az + 0.12 * uTime);
  float a = exp(-pow((d.y - rib) / 0.065, 2.0)) * (0.6 + 0.4 * sin(az * 7.0 + uTime * 0.3));
  c += ${vec(LOOK.aurora)} * a * 0.24;
  gl_FragColor = vec4(pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2)), 1.0);
}`;
const VS_CLOUD = `
attribute vec3 aPos; uniform mat4 uVP; varying vec3 vW;
void main() { vW = aPos; gl_Position = uVP * vec4(aPos, 1.0); }`;
const FS_CLOUD = HEAD + `
uniform vec3 uCam; uniform float uTime; varying vec3 vW;
float h2(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
  return mix(mix(h2(i), h2(i + vec2(1.0, 0.0)), f.x), mix(h2(i + vec2(0.0, 1.0)), h2(i + vec2(1.0, 1.0)), f.x), f.y); }
void main() {
  vec2 p = vW.xz + vec2(uTime * 0.35, uTime * 0.12);
  float n = noise(p / 7.0) * 0.60 + noise(p / 2.8 + 3.1) * 0.28 + noise(p / 1.12 + 7.7) * 0.12;
  vec3 c = mix(${vec(LOOK.cloudBase)}, ${vec(LOOK.cloudPuff)}, smoothstep(0.35, 0.8, n));
  float dist = length(vW.xz - uCam.xz);
  c = mix(c, ${vec(LOOK.cloudFar)}, smoothstep(28.0, 65.0, dist));
  gl_FragColor = vec4(pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2)), 1.0);
}`;
// ---- ground decals: the soft shadow under each player and the slot ring
const VS_DECAL = `
attribute vec3 aPos; uniform mat4 uVP; uniform vec4 uAt; varying vec2 vQ;
void main() { vQ = aPos.xz; gl_Position = uVP * vec4(uAt.xyz + vec3(aPos.x, 0.0, aPos.z) * uAt.w, 1.0); }`;
const FS_DECAL = HEAD + `
uniform vec4 uCol; uniform float uRing; varying vec2 vQ;
void main() {
  float d = length(vQ);
  float a = uRing > 0.0 ? (smoothstep(uRing - 0.12, uRing - 0.05, d) * (1.0 - smoothstep(0.9, 1.0, d))) : (1.0 - smoothstep(0.3, 1.0, d));
  a *= uCol.a;
  gl_FragColor = vec4(pow(uCol.rgb, vec3(1.0 / 2.2)) * a, a);
}`;
// ---- outline-free avatars and tokens use the Sizzle programs (sizzle3d.js AVATAR_SHADERS)

// ================================================================ assets
let animsP = null;
function loadAnims() {
  return (animsP ||= fetchBin(ANIMS).then(parseClips).catch((e) => { animsP = null; throw e; }));
}
/** Starts downloading the view's assets early (the rules sheet is open): the clips, Sizzle's avatar index and, by level, the stage. */
export function prefetchTrapdoor3D(avatarIds = []) {
  loadAnims().catch(() => { });
  loadShared().catch(() => { });
  for (const id of avatarIds.slice(0, 8)) loadAvatar(resolveAvatar(id)).catch(() => { });
}

// ================================================================ procedural stage (TrapdoorView: the light level and the fallback)
function lathe(g, prof, cols, segs) { return g.lathe(prof.map(([r, y]) => [r, y]), cols, segs); }
function buildProcStage(ro, ri) {
  const box = new Geo(), pit = new Geo(), tree = new Geo(), star = new Geo(), posts = new Geo(), isl = new Geo();
  const L = ro * 0.72;
  // the music box under the floor (a lathe: Geo.lathe's normals point left of travel, so the profile runs top -> bottom outside)
  const prof = [[ro + 0.02, 0], [ro + 0.42, -0.02], [ro + 0.42, -0.5], [ro + 0.36, -0.75], [ro + 0.36, -L - 0.4], [ro * 0.92, -L - 1.3], [ro * 0.9, -L - 1.7],
    [ro * 0.6, -L - 3.2], [ro * 0.56, -L - 3.6], [ro * 0.2, -L - 5.2], [0.05, -L - 6.8]];
  const pc = [C.gold, C.gold, C.red, C.berry, C.red, C.red, C.gold, C.twilight, C.gold, C.twilight, C.midnight];
  lathe(box, prof.slice().reverse(), pc.slice().reverse(), 72);
  // the pit seen through the open doors (unlit glow) and the shaft
  const pp = [[0.05, -L - 1.6], [ro * 0.55, -L - 1.4], [ro * 0.93, -L - 0.6], [ro + 0.3, -L - 0.2], [ro + 0.3, -0.3], [ro + 0.01, -0.02]];
  const pcol = ['FF8A1F', 'D9452E', 'B81F3A', '8A2552', '5A2A5E', '3A2348'].map((x) => hex(x));
  lathe(pit, pp, pcol, 48);
  pit.cyl(ri - 0.06, ri - 0.3, L + 1.6, [0, -(L + 1.6) / 2, 0], C.wood, 32, undefined, false);
  // the drum and the tree
  lathe(tree, [[ri - 0.5, 0.86], [ri - 0.12, 0.8], [ri, 0.62], [ri, 0]], [C.gold, C.gold, C.red, C.berry], 48);
  for (let k = 0; k < 16; k++) { const a = TAU * k / 16; tree.sphere(0.16, [Math.cos(a) * (ri + 0.02), 0.34, Math.sin(a) * (ri + 0.02)], k % 2 ? C.gold : C.snow, [1, 1, 1], 8); }
  const rad = [2.05, 1.72, 1.36, 0.98], y0 = [0.8, 1.6, 2.35, 3.05];
  for (let k = 0; k < 4; k++) {
    tree.cyl(0.12, rad[k], 1.35, [0, y0[k] + 0.675, 0], k % 2 ? C.pine2 : C.pine, 24);
    const nb = 8 - k;
    for (let j = 0; j < nb; j++) { const a = TAU * (j + 0.5 * k) / nb, br = rad[k] * 0.78; tree.sphere(0.2 - k * 0.02, [Math.cos(a) * br, y0[k] + 0.42, Math.sin(a) * br], PARTY[(j + k * 2) % 7], [1, 1, 1], 10); }
  }
  // the star (a five-point prism)
  const sp = [], R = 0.62, r2 = 0.28;
  for (let k = 0; k < 10; k++) { const a = Math.PI / 2 + k * Math.PI / 5, rr = k % 2 ? r2 : R; sp.push([Math.cos(a) * rr, Math.sin(a) * rr]); }
  for (const z of [0.1, -0.1]) {
    const b = star.count;
    star.pos.push(0, 0, z * 1.6); star.nrm.push(0, 0, Math.sign(z)); star.col.push(...C.gold);
    for (const [x, y] of sp) { star.pos.push(x, y, z); star.nrm.push(0, 0, Math.sign(z)); star.col.push(...C.gold); }
    for (let k = 0; k < 10; k++) star.idx.push(b, b + 1 + k, b + 1 + ((k + 1) % 10));
  }
  // the rim posts and the islands
  const lay = stageLayout(ro);
  for (const p of lay.posts) {
    for (let j = 0; j < 4; j++) posts.cyl(0.1, 0.1, 0.16, [p.x, 0.08 + j * 0.16, -p.z], j % 2 ? C.red : C.snow, 8);
    posts.sphere(0.15, [p.x, 0.74, -p.z], C.gold, [1, 1, 1], 8);
  }
  for (const [k, s] of lay.islands.entries()) {
    isl.sphere(1.5 * s.s, [s.x, s.y - 0.5, -s.z], C.frost, [1.5, 0.6, 1.5], 12);
    const g = 1.0 + (k % 3) * 0.3;
    isl.box([g, g * 0.85, g], [s.x, s.y + 0.2 + g * 0.42, -s.z], PARTY[k % 7], [0, s.yaw * 57, 0]);
    isl.box([g * 1.04, g * 0.87, g * 0.22], [s.x, s.y + 0.2 + g * 0.42, -s.z], k % 2 ? C.snow : C.gold, [0, s.yaw * 57, 0]);
  }
  return { box, pit, tree, star, posts, isl };
}

/** The ring floor: an annulus, aUv = the sim-plane position (x, -z). */
function buildFloorGeo(ri, ro) {
  const g = new Geo(), seg = 160, rings = 8, uv = [];
  for (let s = 0; s <= seg; s++) {
    const a = TAU * s / seg;
    for (let k = 0; k <= rings; k++) {
      const r = ri - 0.05 + (ro - ri + 0.05) * k / rings, x = Math.cos(a) * r, z = -Math.sin(a) * r;
      g.pos.push(x, 0, z); g.nrm.push(0, 1, 0); g.col.push(1, 1, 1, 1); uv.push(x, -z);
      if (s < seg && k < rings) { const v = s * (rings + 1) + k, w = v + rings + 1; g.idx.push(v, v + 1, w, v + 1, w + 1, w); }
    }
  }
  return { g, uv };
}
/**
 * One trapdoor (a wedge 0.2 m thick) in its hinge frame: x along the hinge (radial), y up, z toward the seam (the model matrix turns it to
 * the hinge and swings it down). aUv = the closed floor position in the sim plane relative to the sector centre (the floor shader's tiles).
 * Vertex colour alpha: 1 top (the floor), 0.5 underside, 0 edges.
 */
function buildFlapGeo(ri, ro, off, dir, span) {
  const g = new Geo(), uv = [], e = 0.006, n = 10, th = 0.2;
  const P = (r, phi, y) => [r * Math.cos(phi), y, r * Math.sin(phi)];
  const UV = (r, phi) => { const a = off + dir * phi; return [r * Math.cos(a), r * Math.sin(a)]; };
  const quad = (a, b, c, d, nrm, col, uvs) => {
    const base = g.count;
    for (const [p, u] of [[a, uvs[0]], [b, uvs[1]], [c, uvs[2]], [d, uvs[3]]]) { g.pos.push(...p); g.nrm.push(...nrm); g.col.push(...col); uv.push(...u); }
    g.idx.push(base, base + 1, base + 2, base, base + 2, base + 3);
  };
  const r0 = ri + 0.01, r1 = ro, TOP = [1, 1, 1, 1], UNDER = [1, 1, 1, 0.5], EDGE = [1, 1, 1, 0];
  for (let i = 0; i < n; i++) {
    const p0 = e + (span - 2 * e) * i / n, p1 = e + (span - 2 * e) * (i + 1) / n;
    // the floor shader works in sim angles: the hinge frame's z is the sim's angle direction (dir) -> handled by aUv
    quad(P(r0, p0, 0), P(r1, p0, 0), P(r1, p1, 0), P(r0, p1, 0), [0, 1, 0], TOP, [UV(r0, p0), UV(r1, p0), UV(r1, p1), UV(r0, p1)]);
    quad(P(r0, p1, -th), P(r1, p1, -th), P(r1, p0, -th), P(r0, p0, -th), [0, -1, 0], UNDER, [UV(r0, p1), UV(r1, p1), UV(r1, p0), UV(r0, p0)]);
    const mid = (p0 + p1) / 2, on = [Math.cos(mid), 0, Math.sin(mid)];
    quad(P(r1, p0, 0), P(r1, p0, -th), P(r1, p1, -th), P(r1, p1, 0), on, EDGE, [UV(r1, p0), UV(r1, p0), UV(r1, p1), UV(r1, p1)]);
    quad(P(r0, p1, 0), P(r0, p1, -th), P(r0, p0, -th), P(r0, p0, 0), v3.scale(on, -1), EDGE, [UV(r0, p1), UV(r0, p1), UV(r0, p0), UV(r0, p0)]);
  }
  const ps = e, pe = span - e;
  quad(P(r0, ps, 0), P(r0, ps, -th), P(r1, ps, -th), P(r1, ps, 0), [Math.sin(ps), 0, -Math.cos(ps)], EDGE, [UV(r0, ps), UV(r0, ps), UV(r1, ps), UV(r1, ps)]);
  quad(P(r1, pe, 0), P(r1, pe, -th), P(r0, pe, -th), P(r0, pe, 0), [-Math.sin(pe), 0, Math.cos(pe)], EDGE, [UV(r1, pe), UV(r1, pe), UV(r0, pe), UV(r0, pe)]);
  return { g, uv };
}
/** A light-level player token: a slot-coloured capsule body and a head (the TV's crowd look without the avatar download). */
function buildTokenGeo(col) {
  return new Geo().capsule(0.22, 0.62, [0, 0.33, 0], col).sphere(0.27, [0, 0.86, 0], hex('FFE2C8'), [1, 1, 1], 12)
    .sphere(0.04, [-0.09, 0.9, 0.24], C.ink, [1, 1, 1], 6).sphere(0.04, [0.09, 0.9, 0.24], C.ink, [1, 1, 1], 6);
}

// ================================================================ the runner (one player's avatar: MgChibi with the TV's base clips)
class Runner extends Avatar {
  constructor(gl, data, sh, seed, style) {
    super(gl, data, sh, seed, style);
    this.baseClip = 'idle'; this.baseSpeed = 1;
    this.mood = 'neutral'; this.setFace(this.moodFace('neutral'), 0);
    this.play('idle', 0, true); this.cur.time = this.rand() * this.clips.idle.len;
  }
  /** Moods in Trapdoor only set the face (MgChibi.SetMood body: false): the body plays the base clip. */
  moodLoop() { return [this.baseClip, this.baseSpeed]; }
  setMood(m) { if (m === this.mood) return; this.mood = m; this.setFace(this.moodFace(m), 0); }
  /** MgChibi.Base: idle, run, fall, jump. */
  setBase(clip, speed = 1) {
    if (!this.clips[clip]) clip = 'idle';
    this.baseClip = clip; this.baseSpeed = speed;
    if (this.busy <= 0) this.play(clip, 0.15, true, speed);
  }
  /** MgChibi.Celebrate: the style's victory loop. */
  celebrate() { const [c, sp] = Avatar.prototype.moodLoop.call(this, 'victory'); this.setFace(this.moodFace('victory'), 0); this.baseClip = c; this.baseSpeed = sp; this.mood = 'victory'; this.busy = 0; this.play(c, 0.2, true, sp); }
}

// ================================================================ the view
export function webglAvailable() {
  try { const c = document.createElement('canvas'); return !!(c.getContext('webgl2') || c.getContext('webgl')); } catch { return false; }
}
let cssDone = false;
function addCss() {
  if (cssDone || typeof document === 'undefined') return;
  cssDone = true;
  const s = document.createElement('style');
  s.textContent = `
.td3d{position:absolute;inset:0;overflow:hidden;background:#513782}
.td3d canvas{position:absolute;inset:0;width:100%;height:100%;display:block}
.td3d .td-hud{position:absolute;inset:0;pointer-events:none;font-family:Fredoka,system-ui,sans-serif}
.td3d .td-tag{position:absolute;left:0;top:0;display:flex;align-items:center;gap:3px;transform-origin:50% 100%;white-space:nowrap;will-change:transform}
.td3d .td-tag i{display:grid;place-items:center;min-width:18px;height:18px;border-radius:9px;font:700 11px/1 Fredoka,system-ui;color:#fff;border:2px solid #3A2348;font-style:normal;padding:0 2px}
.td3d .td-tag b{font:600 13px/1 Fredoka,system-ui;color:#fff;-webkit-text-stroke:3px #3A2348;paint-order:stroke fill;max-width:9em;overflow:hidden;text-overflow:ellipsis}
.td3d .td-tag.dim{opacity:.45}
.td3d .td-tag.me{padding:2px 7px 2px 2px;border-radius:12px;background:#FFC93C;border:2px solid #3A2348;animation:tdbob .9s ease-in-out infinite}
.td3d .td-tag.me b{font-size:14px;color:#3A2348;-webkit-text-stroke:0}
.td3d .td-tag.me:after{content:'';position:absolute;left:50%;bottom:-12px;margin-left:-7px;border:7px solid transparent;border-top:9px solid #3A2348}
@keyframes tdbob{50%{margin-top:-4px}}
.td3d .td-count{position:absolute;left:0;top:0;width:200px;height:160px;margin:-80px 0 0 -100px;display:grid;place-items:center;font:700 84px/1 Fredoka,system-ui;-webkit-text-stroke:11px #3A2348;paint-order:stroke fill;text-shadow:0 0 12px #fff;will-change:transform}
.td3d .td-wave{position:absolute;left:50%;top:max(8px,env(safe-area-inset-top));transform:translateX(-50%);font:600 20px/1 Fredoka,system-ui;color:#FFF6E5;-webkit-text-stroke:5px #3A2348;paint-order:stroke fill}
.td3d .td-toast{position:absolute;left:0;right:0;top:22%;text-align:center;font:700 34px/1.1 Fredoka,system-ui;color:#FFC93C;-webkit-text-stroke:8px #3A2348;paint-order:stroke fill;opacity:0;transition:opacity .3s}
.td3d .td-toast.show{opacity:1;animation:tdpop .35s ease-out}
@keyframes tdpop{from{transform:scale(.6)}to{transform:scale(1)}}
.td3d .td-load{position:absolute;left:50%;top:50%;transform:translate(-50%,-50%);font:600 16px/1 Fredoka,system-ui;color:#FFF6E5;-webkit-text-stroke:4px #3A2348;paint-order:stroke fill}
`;
  document.head.append(s);
}

/**
 * Creates the view. opts: { meId (the player's id; null in spectator mode), spectator, avatarOf(id) -> avatar id, nameOf(id) -> name,
 * level ('high' | 'standard' | 'low' | 'light'; default: the phone's graphics level), onLost, log, hud (false: no DOM HUD) }.
 * Resolves to { el, feed(view), setLink(kind), resetStream(), stats(), probe(), destroy() }; rejects when WebGL or the scene fails.
 */
export async function createTrapdoor3D(opts = {}) {
  addCss();
  const el = document.createElement('div');
  el.className = 'td3d';
  const canvas = document.createElement('canvas');
  el.append(canvas);
  const hud = document.createElement('div');
  hud.className = 'td-hud';
  if (opts.hud !== false) el.append(hud);
  const ctxOpts = { antialias: !isIOSDevice(), alpha: false, depth: true, stencil: false, powerPreference: 'default', preserveDrawingBuffer: !!globalThis.__peShots };
  const gl = canvas.getContext('webgl2', ctxOpts) || canvas.getContext('webgl', ctxOpts);
  if (!gl) throw new Error('no WebGL');
  const gl2 = typeof WebGL2RenderingContext !== 'undefined' && gl instanceof WebGL2RenderingContext;
  if (!gl2) gl.getExtension('OES_standard_derivatives');
  const log = opts.log || (() => { });
  const spectator = !!opts.spectator;
  const meId = spectator ? null : opts.meId ?? null;
  const pickLevel = () => {
    let l = opts.level || levelOf(modelsMode());
    if (!LEVELS[l]) l = 'standard';
    if (!gl2) l = 'light';
    return l;
  };
  let level = pickLevel();
  let LV = LEVELS[level];

  // ---- programs
  const { VS_SKIN, FS_SKIN, VS_PART, FS_PART } = AVATAR_SHADERS;
  const P = {
    floor: compile(gl, VS_FLOOR, FS_FLOOR),
    toon: compile(gl, VS_BASIC, FS_TOON),
    sky: compile(gl, VS_SKY, FS_SKY),
    cloud: compile(gl, VS_CLOUD, FS_CLOUD),
    decal: compile(gl, VS_DECAL, FS_DECAL),
    skin: compile(gl, VS_SKIN, FS_SKIN),
    part: compile(gl, VS_PART, FS_PART),
  };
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
  const draw = (m) => { bindMesh(m); gl.drawElements(gl.TRIANGLES, m.count, m.type, 0); };
  const resetAttribs = () => { for (const l of enabled) gl.disableVertexAttribArray(l); enabled = new Set(); };
  const shade = (p) => {
    const u = p.u;
    if (u.uSun) gl.uniform3fv(u.uSun, LOOK.sun);
    if (u.uSunCol) gl.uniform3fv(u.uSunCol, LOOK.sunCol);
    if (u.uSkyC) gl.uniform3fv(u.uSkyC, LOOK.skyAmb);
    if (u.uGroundC) gl.uniform3fv(u.uGroundC, LOOK.ground);
    if (u.uAmb) gl.uniform1f(u.uAmb, LOOK.amb);
    if (u.uFog) gl.uniform3fv(u.uFog, LOOK.fog);
    if (u.uFogR) gl.uniform2fv(u.uFogR, LOOK.fogR);
    if (u.uCam) gl.uniform3fv(u.uCam, camPos);
  };

  // ---- the shared meshes
  const skyGeo = new Geo().sphere(1, [0, 0, 0], [1, 1, 1, 1], [1, 1, 1], 24);
  const cloudGeo = new Geo();
  cloudGeo.pos.push(-350, -9, -350, 350, -9, -350, 350, -9, 350, -350, -9, 350); cloudGeo.nrm.push(0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0);
  cloudGeo.col.push(...Array(16).fill(1)); cloudGeo.idx.push(0, 2, 1, 0, 3, 2);
  const quadGeo = new Geo();
  quadGeo.pos.push(-1, 0, -1, 1, 0, -1, 1, 0, 1, -1, 0, 1); quadGeo.nrm.push(0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0); quadGeo.col.push(...Array(16).fill(1)); quadGeo.idx.push(0, 2, 1, 0, 3, 2);
  const M0 = { sky: geoMesh(gl, skyGeo), cloud: geoMesh(gl, cloudGeo), quad: geoMesh(gl, quadGeo) };
  const partBuf = gl.createBuffer();

  // ---- state
  const stream = new TrapdoorStream();
  let ri = 2.2, ro = outerRadius(8), size = 1.5, treeH = 1, built = null, floorMesh = null, procMeshes = null, layout = stageLayout(ro);
  let flaps = [], flapKey = '';
  const runners = new Map();        // id -> { id, slot, idx, av (Runner) | null, token, tag, pos, yaw, state, pop, lungeT, stumbleT, stumbleK, stumbleDir, seen, gone, lost, dim }
  let winners = [], ended = false, endAge = 0;
  const fx = { shake: 0, zoom: 0, zoomDir: [0, 0, 0], wheelAv: 0, show: 0, safe: 0, trapShown: -1, countPunch: 0, lastCd: -1, lastWave: -1, phase: '', confettiT: 0, intro: 0, snowAcc: 0 };
  const parts = [];
  let camPos = [0, 10, 20], VP = new Float32Array(16), view = new Float32Array(16), proj = new Float32Array(16);
  const model = new Float32Array(16), ident = mIdent();
  let fovy = 35 * DEG, W = 0, H = 0, age = 0, cur = null;
  const dbg = { level, frames: 0, drawMs: 0, glb: 'none', avatars: 0, tokens: 0, failed: '' };

  // ---- DOM HUD
  const countEl = document.createElement('div'); countEl.className = 'td-count'; countEl.hidden = true;
  const waveEl = document.createElement('div'); waveEl.className = 'td-wave'; waveEl.hidden = true;
  const toastEl = document.createElement('div'); toastEl.className = 'td-toast';
  const loadEl = document.createElement('div'); loadEl.className = 'td-load'; loadEl.textContent = safeT('td.loading', 'Setting up the stage…');
  hud.append(countEl, waveEl, toastEl, loadEl);
  let toastT = 0;

  // ---- avatars and clips
  let sh = null;
  try {
    const [shared, anims] = await Promise.all([loadShared(), loadAnims()]);
    sh = { ...shared, anims };
  } catch (e) { log('trapdoor3d: avatar clips unavailable: ' + (e && e.message)); }
  if (gl.isContextLost()) throw new Error('context lost');

  // ---- glb stage (WebGL2, not light): loads in the background; the procedural stage stands in until it is on the GPU
  const glb = { r: null, box: null, pillar: null, star: null, bake: null, ready: false, failed: false, loading: false, starY: 5.02, bulbY: 0.63 };
  function loadStage() {
    if (!LV.glb || glb.loading || glb.ready) return;
    glb.loading = true;
    const small = LV.tex <= 512;
    const texUri = small ? (u) => (/_512\.webp$/.test(u) || !/\.webp$/.test(u) ? u : u.replace(/\.webp$/, '_512.webp')) : undefined;
    const lo = { texUri, texSize: small ? 512 : 1024 };
    const t0 = performance.now();
    (async () => {
      try {
        const meta = await fetch(MODELS('stage.json')).then((r) => (r.ok ? r.json() : null)).catch(() => null);
        if (meta && meta.anchors) {
          if (meta.anchors.StarAnchor) glb.starY = meta.anchors.StarAnchor.position[1];
          if (meta.anchors.BulbAnchor) glb.bulbY = meta.anchors.BulbAnchor.position[1];
        }
        const [box, pillar, star, post, ia, ib, ic] = await Promise.all(['td_box', 'td_pillar', 'td_star', 'td_post', 'td_island_a', 'td_island_b', 'td_island_c']
          .map((n) => loadGlb(gl, MODELS(n + '.glb'), { ...lo, cpu: n === 'td_post' || n.startsWith('td_island') })));
        if (destroyed || gl.isContextLost()) return;
        glb.r = glbRenderer(gl, { lite: LV.lite });
        Object.assign(glb, { box, pillar, star, post, isl: { a: ia, b: ib, c: ic } });
        rebake();
        glb.ready = true;
        dbg.glb = `${Math.round(performance.now() - t0)} ms`;
        log(`trapdoor3d: stage (${level}) in ${dbg.glb}`);
      } catch (e) { glb.failed = true; dbg.failed = String((e && e.message) || e); log('trapdoor3d: stage failed, keeping the toy stage: ' + dbg.failed); }
      finally { glb.loading = false; }
    })();
  }
  function rebake() {
    if (!glb.post) return;
    if (glb.bake) glb.bake.destroy();
    const list = [];
    for (const p of layout.posts) list.push({ model: glb.post, M: mTRS(new Float32Array(16), [p.x, 0, -p.z], qAxis(0, 1, 0, p.a), 1) });
    for (const s of layout.islands) list.push({ model: glb.isl[s.kind], M: mTRS(new Float32Array(16), [s.x, s.y, -s.z], qAxis(0, 1, 0, s.yaw), s.s) });
    glb.bake = bakeStatic(gl, list, { cell: 40 });
  }

  // ---- the ring (rebuilt when the player count changes)
  function buildRing(newRi, newRo) {
    ri = newRi; ro = newRo; treeH = treeScale(ro); layout = stageLayout(ro);
    if (floorMesh) for (const a of floorMesh.attrs) gl.deleteBuffer(a.buf);
    const f = buildFloorGeo(ri, ro);
    floorMesh = geoMesh(gl, f.g, [{ loc: ATTR.aUv, data: new Float32Array(f.uv), size: 2 }]);
    const pg = buildProcStage(ro, ri);
    procMeshes = Object.fromEntries(Object.entries(pg).map(([k, g]) => [k, geoMesh(gl, g)]));
    flapKey = '';
    if (glb.ready) rebake();
    built = ro;
  }
  function buildFlaps(k, sw) {
    const key = k + ':' + sw.toFixed(3) + ':' + ro;
    if (key === flapKey) return;
    flapKey = key;
    flaps = flapLayout(k, sw).map((f) => { const b = buildFlapGeo(ri, ro, f.off, f.dir, f.span); return { ...f, mesh: geoMesh(gl, b.g, [{ loc: ATTR.aUv, data: new Float32Array(b.uv), size: 2 }]) }; });
  }

  // ---- floor textures
  const floorTex = { d: null, n: null, lin: false };
  function loadFloorTex() {
    if (!LV.tex) return;
    const sz = LV.tex <= 512 ? '_512' : '';
    loadTiledTexture(gl, MODELS(`td_wood_d${sz}.webp`), { srgb: true }).then((t) => { if (t) { floorTex.d = t.tex; floorTex.lin = !!t.srgb; } }).catch(() => { });
    if (LV.detail) loadTiledTexture(gl, MODELS(`td_wood_n${sz}.webp`), {}).then((t) => { if (t) floorTex.n = t.tex; }).catch(() => { });
  }

  // ---- players
  function setupPlayers(meta) {
    for (const r of runners.values()) r.tag && r.tag.remove();
    runners.clear();
    winners = []; ended = false; endAge = 0;
    size = runnerSize(meta.ids.length);
    meta.ids.forEach((id, idx) => {
      const slot = meta.sl[idx] ?? idx;
      const r = { id, slot, idx, av: null, token: null, pos: [0, 0, 0], yaw: 0, state: -1, pop: 0, lungeT: -1, stumbleT: -1, stumbleK: 0, stumbleDir: [0, 0, 1], seen: false, gone: false, lost: false, dim: false, me: id === meId };
      const sc = slotColors(slot + 1);
      r.col = sc.c;
      // name tag: on the phone only the player's own ("you"), with no seat number (no minimap there to match numbers to);
      // the browser TV view (spectator) keeps the TV's numbered slot badges, and names for small games
      const tag = document.createElement('div');
      tag.className = 'td-tag' + (r.me ? ' me' : '');
      if (spectator) {
        const badge = document.createElement('i');
        badge.textContent = String(slot + 1);
        badge.style.background = '#' + slotHex(slot + 1);
        tag.append(badge);
      }
      // the player's own tag is a gold pill with an arrow ("you"), so it is found at a glance among 36
      if (r.me || (spectator && meta.ids.length <= 12)) { const b = document.createElement('b'); b.textContent = (opts.nameOf && opts.nameOf(id)) || (r.me ? safeT('td.you', 'YOU') : ''); tag.append(b); }
      tag.style.display = 'none';
      if (r.me || spectator) { hud.append(tag); r.tag = tag; }
      runners.set(id, r);
      const want = sh && (LV.avatars || r.me);
      if (want) {
        const avId = resolveAvatar((opts.avatarOf && opts.avatarOf(id)) || 'bot:' + id);
        loadAvatar(avId).then((data) => {
          if (destroyed || runners.get(id) !== r || gl.isContextLost()) return;
          r.av = new Runner(gl, data, sh, (id * 2654435761) >>> 0, styleOf(avId));
          dbg.avatars++;
        }).catch((e) => { log('trapdoor3d: avatar ' + avId + ': ' + (e && e.message)); });
      }
      r.token = geoMesh(gl, buildTokenGeo(sc.c));
    });
  }

  // ---- particles (MgParticles: 0 puff, 1 dot, 2 sparkle, 3 confetti)
  function emit(shape, pos, vel, col, life, size0, size1, gravity = 0, drag = 0, rotVel = 0, alpha = 1) {
    if (parts.length >= LV.parts) return;
    parts.push({ shape, pos: pos.slice(), vel: vel.slice(), col, life: 0, max: life, size0, size1, gravity, drag, rot: Math.random() * 6.28, rotVel, alpha });
  }
  const puff = (at, s, n, col = hex('FFE2C2')) => { for (let i = 0; i < n; i++) { const d = v3.norm([rand(-1, 1), rand(0.2, 1), rand(-1, 1)]); emit(0, at, v3.scale(d, rand(0.6, 1.4) * s), col, rand(0.4, 0.8), 0.25 * s, 0.6 * s, -0.5, 2, 0, 0.8); } };
  const hit = (at, s, n) => { for (let i = 0; i < n * 3; i++) { const d = v3.norm([rand(-1, 1), rand(-0.2, 1), rand(-1, 1)]); emit(2, at, v3.scale(d, rand(2, 4) * s), C.gold, rand(0.3, 0.55), 0.22 * s, 0.04, 4, 1, rand(-6, 6)); } };
  const confetti = (at, n, sp = 7) => { for (let i = 0; i < n; i++) { const d = v3.norm(v3.add([0, 1, 0], v3.scale(v3.norm([rand(-1, 1), rand(-1, 1), rand(-1, 1)]), 0.7))); emit(3, at, v3.scale(d, rand(0.5, 1) * sp), PARTY[(Math.random() * 7) | 0], rand(1.4, 2.6), rand(0.14, 0.22), rand(0.1, 0.16), 5.5, 1.4, rand(-12, 12)); } };
  const dir = (a) => [Math.cos(a), 0, -Math.sin(a)];

  // ---- events (TrapdoorView.OnEvent)
  function onEvent(e, s) {
    const r = runners.get(e.p);
    switch (e.k) {
      case 'brake': fx.shake = Math.max(fx.shake, 0.25); break;
      case 'freeze':
        fx.shake = Math.max(fx.shake, 0.8); fx.zoom = 1;
        fx.zoomDir = v3.scale(dir(s.ang), (ri + ro) * 0.5);
        for (const o of runners.values()) if ((o.state === 0 || o.state === 1) && !o.gone && !inSector(Math.atan2(-o.pos[2], o.pos[0]), s.ang, s.sk, s.sw) && o.av) o.av.reactTo('cheer', 0.7 + Math.random() * 0.3);
        for (let k = 0; k < s.sk; k++) {
          const a = s.ang + TAU * k / s.sk;
          for (let j = 0; j < 10; j++) { const aa = a + rand(-s.sw / 2, s.sw / 2), rr = rand(ri + 0.3, ro - 0.3); emit(0, v3.add(v3.scale(dir(aa), rr), [0, 0.1, 0]), [0, rand(0.5, 1.5), 0], hex('FFD9B0'), 0.7, 0.4, 1.1, 0, 1, 0, 0.7); }
        }
        break;
      case 'fell': if (r) { hit(v3.add(r.pos, [0, 0.6, 0]), 0.9, 2); if (!s.pr) r.dim = true; } break;
      case 'shove':
        if (r) {
          r.lungeT = 0;
          if (r.av) r.av.reactTo('effort', 0.4);
          const fwd = [Math.sin(r.yaw), 0, Math.cos(r.yaw)], side = [fwd[2], 0, -fwd[0]];
          for (let i = 0; i < 7; i++) { const u = i / 6 - 0.5; emit(1, v3.add(r.pos, v3.add(v3.scale(fwd, (0.55 - Math.abs(u) * 0.25) * size), v3.add(v3.scale(side, u * 0.9 * size), [0, 0.55 * size, 0]))), v3.scale(fwd, 2.2), C.snow, 0.22, 0.12, 0.03, 0, 2, 0, 0.9); }
        }
        break;
      case 'shoved':
        if (r) {
          const k = clamp((e.v ?? 2.5) / 5, 0.2, 1);
          r.stumbleT = 0; r.stumbleK = k;
          let by = null, bd = 9;
          for (const o of runners.values()) if (o !== r && o.lungeT >= 0 && o.lungeT < 0.3) { const d2 = (o.pos[0] - r.pos[0]) ** 2 + (o.pos[2] - r.pos[2]) ** 2; if (d2 < bd) { bd = d2; by = o; } }
          const away = by ? [r.pos[0] - by.pos[0], 0, r.pos[2] - by.pos[2]] : [-Math.sin(r.yaw), 0, -Math.cos(r.yaw)];
          r.stumbleDir = v3.norm(away);
          if (r.av) r.av.reactTo('shock', 0.5 + 0.4 * k);
          for (let i = 0; i < 3 + k * 4; i++) emit(0, v3.add(r.pos, [rand(-0.2, 0.2), 0.06, rand(-0.2, 0.2)]), v3.add(v3.scale(r.stumbleDir, rand(0.4, 1.2)), [0, 0.3, 0]), hex('F1D2A6'), 0.45, 0.14, 0.38, 0, 1.5, 0, 0.7);
          if (k > 0.5) hit(v3.add(r.pos, [0, 0.9 * size, 0]), 0.5 + 0.4 * k, 2);
        }
        break;
      case 'flung': if (r) { if (r.av) r.av.reactTo('shock', 0.8); puff(v3.add(r.pos, [0, 0.15, 0]), 0.7, 5, hex('F1D2A6')); } break;
      case 'land': if (r) puff(v3.add(r.pos, [0, 0.1, 0]), 0.6, 4); break;
      case 'spawn': if (r) { r.dim = false; r.seen = false; r.gone = false; } break;
      case 'end': finale(s.win); break;
    }
  }
  function finale(win) {
    if (ended) return;
    ended = true; endAge = 0;
    winners = [];
    for (const r of runners.values()) {
      if (r.state < 0 || r.state > 2 || r.gone) continue;
      if (r.state !== 2 && (!win || win.includes(r.id))) { winners.push(r); if (r.av) r.av.celebrate(); }
      else { r.lost = true; r.gone = true; r.dim = true; hit(v3.add(r.pos, [0, 0.6, 0]), 1, 3); puff(v3.add(r.pos, [0, 0.4, 0]), 1.5, 9); }
    }
    waveEl.hidden = true; countEl.hidden = true;
  }

  // ---- per-frame state (TrapdoorView.Draw / UpdateFloor / DrawRunner)
  function update(s, dt) {
    age += dt;
    fx.intro = Math.min(1, fx.intro + dt / 2.2);
    if (built !== s.ro) buildRing(s.ri, s.ro);
    for (const e of s.events) onEvent(e, s);
    if (s.win && !ended) finale(s.win);
    // wheel feel
    fx.wheelAv = lerp(fx.wheelAv, s.av, 1 - Math.exp(-14 * dt));
    if (s.ph !== fx.phase) { fx.phase = s.ph; fx.lastCd = -1; }
    fx.show = moveToward(fx.show, s.ph === 'rest' ? 0 : 1, dt * 3);
    const trap = Math.max(1, s.sk) * s.sw / TAU;
    fx.safe = moveToward(fx.safe, trap > 0.55 && s.ph !== 'rest' ? 1 : 0, dt * 2.5);
    if (fx.trapShown >= 0 && trap > fx.trapShown + 0.1 && !s.pr && !ended) {
      toastEl.textContent = safeT(Math.round(trap * 4) >= 3 ? 'td.oneSafe' : 'td.twoTraps', '');
      toastEl.classList.remove('show'); void toastEl.offsetWidth; toastEl.classList.add('show'); toastT = 2.6;
      confetti([0, (glb.starY || 4.8) * treeH, 0], 46, 8);
    }
    fx.trapShown = trap;
    if (toastT > 0 && (toastT -= dt) <= 0) toastEl.classList.remove('show');
    // countdown numerals and the go counter
    if (s.ph === 'count' && !ended) {
      const n = clamp(Math.ceil(s.cd), 1, 9);
      if (n !== fx.lastCd) { fx.lastCd = n; countEl.textContent = String(n); countEl.style.color = n >= 4 ? '#FFC93C' : n >= 2 ? '#FF8A1F' : '#F2364B'; fx.countPunch = 1; }
      countEl.hidden = false;
    } else countEl.hidden = true;
    fx.countPunch = Math.max(0, fx.countPunch - dt * 3.2);
    if (s.w !== fx.lastWave) { fx.lastWave = s.w; waveEl.textContent = s.pr ? '' : safeT('td.wave', 'Go {n}/{total}', { n: s.w, total: s.wn }); }
    const hideWave = !!s.pr || ended || !s.ok;
    if (waveEl.hidden !== hideWave) waveEl.hidden = hideWave;
    if (s.sk && s.sw) buildFlaps(s.sk, s.sw);
    // players
    for (const p of s.pl) {
      const r = runners.get(p.id);
      if (!r || r.lost) continue;
      const prev = r.state;
      r.state = p.s;
      if (p.s === 3) { r.hidden = true; continue; }
      const pos = [p.x, p.y, p.z];
      if (!r.seen || (prev === 3 && p.s < 2)) { r.seen = true; r.gone = false; r.pop = 0; r.hidden = false; puff(v3.add(pos, [0, 0.4, 0]), 1.1, 7, C.snow); }
      r.pos = pos; r.hidden = false;
      r.pop = Math.min(1, r.pop + dt * 4);
      if (p.s === 2) {
        if (pos[1] < -2.9) { if (!r.gone) { r.gone = true; puff([pos[0], -2.6, pos[2]], 1.8, 9); } }
        r.fallSpin = (r.fallSpin || 0) + dt * 7;
        if (r.av) { r.av.setBase('fall'); r.av.setMood('shock'); }
        continue;
      }
      r.fallSpin = 0;
      if (!(ended && winners.includes(r))) {
        const want = Math.atan2(Math.cos(p.yaw), -Math.sin(p.yaw));
        r.yaw = r.yaw + wrapA(want - r.yaw) * (1 - Math.exp(-14 * dt));
        if (r.av) {
          if (p.s === 4) { r.av.setBase('fall', 0.8); r.av.setMood('shock'); if (Math.random() < dt * 10) emit(0, v3.add(pos, [rand(-0.15, 0.15), 0.05, rand(-0.15, 0.15)]), [0, 0.4, 0], hex('F1D2A6'), 0.4, 0.12, 0.3, 0, 1, 0, 0.6); }
          else if (p.s === 5) { r.av.setBase('jump'); r.av.setMood('shock'); }
          else {
            r.av.setBase(p.s === 1 ? 'run' : 'idle', p.s === 1 ? 1.5 : 1);
            r.av.setMood(s.ph === 'count' && inSector(Math.atan2(-pos[2], pos[0]), s.ang, s.sk, s.sw) ? 'nervous' : 'neutral');
          }
        }
      } else {
        r.yaw = r.yaw + wrapA(Math.atan2(camPos[0] - pos[0], camPos[2] - pos[2]) - r.yaw) * (1 - Math.exp(-6 * dt));
      }
    }
    for (const r of runners.values()) {
      if (r.lungeT >= 0 && (r.lungeT += dt) > 0.3) r.lungeT = -1;
      if (r.stumbleT >= 0 && (r.stumbleT += dt) > 0.8) r.stumbleT = -1;
      if (r.av) r.av.update(dt);
    }
    if (ended) {
      endAge += dt;
      fx.confettiT -= dt;
      if (fx.confettiT <= 0 && endAge < 5 && winners.length) {
        fx.confettiT = 0.6;
        for (const w of winners) confetti(v3.add(w.pos, [0, 0.3, 0]), winners.length > 6 ? 10 : 28, 7);
        confetti([0, (glb.starY || 4.8) * treeH, 0], 30, 8);
      }
    }
    // snowfall
    if (LV.snow > 0) {
      fx.snowAcc += dt * 22 * LV.snow;
      while (fx.snowAcc >= 1) { fx.snowAcc -= 1; emit(1, [rand(-ro - 4, ro + 4), 7 + rand(0, 4), rand(-ro - 4, ro + 4)], [rand(-0.3, 0.3), -1.5, rand(-0.3, 0.3)], LOOK.snow.concat(1), 5, 0.07, 0.07, 0, 0, 0, 0.85); }
    }
  }

  // ---- camera (TrapdoorView.UpdateCamera)
  function camera(dt, aspect) {
    const k = easeInOut(fx.intro);
    const R = ro + 1;
    let pitch = lerp(18, 44, k) * DEG;
    let yaw = (lerp(80, 0, k) + 2 * Math.sin(age * 0.35)) * DEG;
    let dist = (2.3 * R + 2.2) * lerp(0.6, 1, k);
    // a narrow screen (portrait, or the TV view in a tall window) backs off so the ring's width fits
    const fovx = 2 * Math.atan(Math.tan(fovy / 2) * aspect);
    dist = Math.max(dist, (R + 1.2) / Math.tan(fovx / 2) * 0.92);
    let focus = [0, 0.5, R * 0.06];
    fx.zoom = Math.max(0, fx.zoom - dt * 1.4);
    if (fx.zoom > 0) { const z = Math.sin(Math.min(1, fx.zoom) * Math.PI); dist *= 1 - 0.05 * z; focus = v3.add(focus, v3.scale(fx.zoomDir, 0.12 * z)); }
    if (ended && winners.length) {
      let c = [0, 0, 0];
      for (const w of winners) c = v3.add(c, w.pos);
      c = v3.scale(c, 1 / winners.length);
      const e = smooth(endAge / 1.8);
      if (winners.length <= 3) {
        focus = v3.lerp(focus, v3.add(c, [0, 0.6, 0]), e);
        dist = lerp(dist, 11 + winners.length * 2, e);
        pitch = lerp(pitch, 30 * DEG, e);
        yaw = yaw + wrapA(Math.atan2(c[0], c[2]) - yaw) * e;
      } else { dist *= 1 - 0.12 * e; yaw += e * 0.3 * Math.sin(endAge * 0.4); }
    }
    const d = [Math.sin(yaw) * Math.cos(pitch), Math.sin(pitch), Math.cos(yaw) * Math.cos(pitch)];
    camPos = v3.add(focus, v3.scale(d, dist));
    fx.shake = Math.max(0, fx.shake - dt * 2.2);
    if (fx.shake > 0) { const a = fx.shake * fx.shake * 0.12; camPos = v3.add(camPos, [Math.sin(age * 61) * a, Math.sin(age * 47 + 1) * a, 0]); }
    mLookAt(view, camPos, focus, [0, 1, 0]);
    mPersp(proj, fovy, aspect, 0.5, 900);
    mMul(VP, proj, view);
  }

  // ---- drawing
  function drawScene(s, t) {
    gl.viewport(0, 0, W, H);
    gl.clearColor(0.32, 0.22, 0.51, 1);
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
    gl.disable(gl.BLEND); gl.disable(gl.CULL_FACE);
    // sky
    gl.depthMask(false); gl.enable(gl.DEPTH_TEST);
    gl.useProgram(P.sky.p);
    gl.uniformMatrix4fv(P.sky.u.uVP, false, VP); gl.uniform3fv(P.sky.u.uCam, camPos); gl.uniform1f(P.sky.u.uTime, t);
    draw(M0.sky);
    gl.depthMask(true);
    // clouds
    gl.useProgram(P.cloud.p);
    gl.uniformMatrix4fv(P.cloud.u.uVP, false, VP); gl.uniform3fv(P.cloud.u.uCam, camPos); gl.uniform1f(P.cloud.u.uTime, t);
    draw(M0.cloud);
    const useGlb = glb.ready && LV.glb;
    const treeM = mMul(new Float32Array(16), mTRS(new Float32Array(16), [0, 0, 0], qAxis(0, 1, 0, t * 0.25), 1), mTRS(new Float32Array(16), [0, 0, 0], [0, 0, 0, 1], [1, treeH, 1]));
    const starPos = [0, (useGlb ? glb.starY : 4.75) * treeH + 0.08 * Math.sin(t * 2), 0];
    const starM = mTRS(new Float32Array(16), starPos, qAxis(0, 1, 0, t * 1.6), 1);
    // the stage
    if (useGlb) {
      resetAttribs();
      const r = glb.r;
      r.setFrame({ VP, cam: camPos, sun: LOOK.sun, sunCol: LOOK.sunCol, sky: LOOK.skyAmb, ground: LOOK.ground, amb: LOOK.amb, fog: LOOK.fog, fogR: LOOK.fogR });
      r.begin();
      r.draw(glb.box, mTRS(model, [0, 0, 0], [0, 0, 0, 1], ro / 8));
      r.draw(glb.pillar, treeM);
      r.draw(glb.star, starM, { glow: [0.25, 0.18, 0.05] });
      if (glb.bake) glb.bake.draw(r, {});
      r.end(null);
      enabled = new Set();
    } else {
      gl.useProgram(P.toon.p); shade(P.toon);
      gl.uniformMatrix4fv(P.toon.u.uVP, false, VP);
      gl.uniform3f(P.toon.u.uTintC, 1, 1, 1); gl.uniform1f(P.toon.u.uGlowK, 0);
      gl.uniformMatrix4fv(P.toon.u.uModel, false, ident);
      gl.uniform1f(P.toon.u.uUnlit, 1); draw(procMeshes.pit);
      gl.uniform1f(P.toon.u.uUnlit, 0);
      draw(procMeshes.box); draw(procMeshes.posts); draw(procMeshes.isl);
      gl.uniformMatrix4fv(P.toon.u.uModel, false, treeM); draw(procMeshes.tree);
      gl.uniform1f(P.toon.u.uGlowK, 0.25);
      gl.uniformMatrix4fv(P.toon.u.uModel, false, starM); draw(procMeshes.star);
    }
    // the floor and the doors
    const mode = s.open ? 3 : s.ph === 'sweep' ? 1 : s.ph === 'count' ? 2 : s.ph === 'drop' ? 3 : 0;
    const heat = s.ph === 'count' ? clamp(1 - s.cd / 5, 0, 1) : s.ph === 'drop' ? 1 : 0;
    gl.useProgram(P.floor.p); shade(P.floor);
    const fu = P.floor.u;
    gl.uniformMatrix4fv(fu.uVP, false, VP);
    gl.uniform1f(fu.uRi, ri); gl.uniform1f(fu.uRo, ro);
    gl.uniform1f(fu.uWidth, s.sw); gl.uniform1f(fu.uSectors, Math.max(1, s.sk));
    gl.uniform1f(fu.uMode, mode); gl.uniform1f(fu.uHeat, heat); gl.uniform1f(fu.uShow, s.open ? 1 : fx.show); gl.uniform1f(fu.uSafe, fx.safe);
    gl.uniform1f(fu.uBlur, s.open ? 0 : clamp(fx.wheelAv * 0.09, -0.75, 0.75));
    gl.uniform1f(fu.uTime, t); gl.uniform1f(fu.uDetail, LV.detail && floorTex.n ? 1 : 0);
    const texOn = !!floorTex.d;
    gl.uniform1f(fu.uTex, texOn ? 1 : 0); gl.uniform1f(fu.uTexLin, floorTex.lin ? 1 : 0);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, floorTex.d); gl.uniform1i(fu.tD, 0);
    gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, floorTex.n); gl.uniform1i(fu.tN, 1);
    gl.uniform1f(fu.uAng, s.ang);
    gl.uniform1f(fu.uFlap, 0); gl.uniform1f(fu.uFlapRot, 0);
    gl.uniformMatrix4fv(fu.uModel, false, ident);
    draw(floorMesh);
    if (s.open) {
      // the doors: hinged on the quarter's radial edges, swung down by the sim's angle (hinge frame: x along the hinge, z toward the seam)
      gl.uniform1f(fu.uFlap, 1); gl.uniform1f(fu.uMode, 1.0); gl.uniform1f(fu.uShow, 0.45); gl.uniform1f(fu.uSafe, 0);
      gl.uniform1f(fu.uAng, 0); gl.uniform1f(fu.uWidth, TAU); gl.uniform1f(fu.uSectors, 1);
      for (const f of flaps) {
        const centre = s.ang + TAU * f.sector / Math.max(1, s.sk);
        const h = centre + f.off;
        const u = [Math.cos(h), 0, -Math.sin(h)];                 // along the hinge
        const n = v3.scale([-Math.sin(h), 0, -Math.cos(h)], f.dir); // toward the seam (in the floor plane)
        const ca = Math.cos(s.fa), sa = Math.sin(s.fa);
        const z = v3.sub(v3.scale(n, ca), [0, sa, 0]);             // the seam direction swung down
        const y = v3.add([0, ca, 0], v3.scale(n, sa));
        // local (x, y, z) -> x u + y Y' + z n'; the mesh's local z is r sin(phi): the angle toward the seam
        const M = new Float32Array([u[0], u[1], u[2], 0, y[0], y[1], y[2], 0, z[0], z[1], z[2], 0, 0, 0, 0, 1]);
        gl.uniformMatrix4fv(fu.uModel, false, M);
        gl.uniform1f(fu.uFlapRot, centre);
        draw(f.mesh);
      }
    }
    // shadows and slot rings under the players
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    gl.enable(gl.POLYGON_OFFSET_FILL); gl.polygonOffset(-2, -2);
    gl.useProgram(P.decal.p);
    gl.uniformMatrix4fv(P.decal.u.uVP, false, VP);
    bindMesh(M0.quad);
    for (const r of runners.values()) {
      if (r.hidden || r.lost || r.state === 2 || r.state < 0) continue;
      const overHole = r.state === 5 && s.open && inSector(Math.atan2(-r.pos[2], r.pos[0]), s.ang, s.sk, s.sw);
      if (overHole) continue;
      const gy = r.state === 4 ? r.pos[1] + 0.03 : 0.03, hk = r.state === 5 ? clamp(r.pos[1] / 1.5, 0, 1) : 0;
      gl.uniform4f(P.decal.u.uAt, r.pos[0], gy, r.pos[2], 0.5 * size * (1 - 0.5 * hk));
      gl.uniform4f(P.decal.u.uCol, 0.13, 0.08, 0.16, 0.45); gl.uniform1f(P.decal.u.uRing, 0);
      gl.drawElements(gl.TRIANGLES, M0.quad.count, M0.quad.type, 0);
      const pulse = r.me ? 0.85 + 0.15 * Math.sin(t * 6) : 1;
      gl.uniform4f(P.decal.u.uAt, r.pos[0], gy + 0.005, r.pos[2], (r.me ? 0.72 : 0.6) * size * (1 - 0.3 * hk) * pulse);
      gl.uniform4f(P.decal.u.uCol, r.col[0], r.col[1], r.col[2], r.dim ? 0.35 : r.me ? 1 : 0.8); gl.uniform1f(P.decal.u.uRing, r.me ? 0.78 : 0.84);
      gl.drawElements(gl.TRIANGLES, M0.quad.count, M0.quad.type, 0);
    }
    gl.disable(gl.POLYGON_OFFSET_FILL);
    gl.depthMask(true); gl.disable(gl.BLEND);
    // the players
    let nAv = 0, nTok = 0;
    for (const r of runners.values()) {
      if (r.hidden || r.lost || r.state < 0 || (r.state === 2 && r.gone)) continue;
      let scale = size * (0.5 + 0.5 * easeOutBack(r.pop));
      let pos = r.pos, rot = qAxis(0, 1, 0, r.yaw);
      if (r.state === 2) { scale *= clamp(1 + pos[1] * 0.12, 0.55, 1); rot = qAxis(0, 1, 0, r.yaw + r.fallSpin); }
      else {
        if (r.lungeT >= 0) {
          const l = Math.sin(clamp(r.lungeT / 0.3, 0, 1) * Math.PI);
          pos = v3.add(pos, v3.scale([Math.sin(r.yaw), 0, Math.cos(r.yaw)], 0.28 * size * l));
          rot = qMul(rot, qAxis(1, 0, 0, 0.3 * l));
        }
        if (r.stumbleT >= 0) {
          const st = Math.exp(-5 * r.stumbleT) * Math.sin(Math.min(r.stumbleT / 0.12, 1) * Math.PI * 0.5);
          const ax = v3.norm([r.stumbleDir[2], 0, -r.stumbleDir[0]]);
          rot = qMul(qAxis(ax[0], 0, ax[2], -0.5 * r.stumbleK * st), rot);
          pos = v3.add(pos, [0, 0.12 * r.stumbleK * Math.abs(Math.sin(r.stumbleT * 14)) * Math.exp(-6 * r.stumbleT), 0]);
        }
        if (r.av && r.av.mood === 'nervous' && !(r.av.reactLeft > 0)) pos = v3.add(pos, [Math.sin(r.av.t * 21) * 0.005 * size, 0, 0]);
      }
      mTRS(model, pos, rot, scale);
      r.screen = pos;
      if (r.av) { drawAvatar(r.av, model); nAv++; }
      else {
        gl.useProgram(P.toon.p); shade(P.toon);
        gl.uniformMatrix4fv(P.toon.u.uVP, false, VP); gl.uniform3f(P.toon.u.uTintC, r.dim ? 0.6 : 1, r.dim ? 0.6 : 1, r.dim ? 0.6 : 1); gl.uniform1f(P.toon.u.uGlowK, 0); gl.uniform1f(P.toon.u.uUnlit, 0);
        const bob = r.state === 1 ? Math.abs(Math.sin(t * 9 + r.idx)) * 0.06 : 0;
        gl.uniformMatrix4fv(P.toon.u.uModel, false, mTRS(model, v3.add(pos, [0, bob, 0]), rot, scale));
        draw(r.token); nTok++;
      }
    }
    dbg.drawnAvatars = nAv; dbg.tokens = nTok;
    // string lights, particles
    drawParticles(t);
  }
  function drawAvatar(av, M) {
    gl.useProgram(P.skin.p);
    const su = P.skin.u;
    gl.uniformMatrix4fv(su.uVP, false, VP);
    gl.uniformMatrix4fv(su.uModel, false, M);
    gl.uniformMatrix4fv(su.uBones, false, av.bones);
    gl.uniform3fv(su.uPosMin, av.meta.posMin);
    gl.uniform3fv(su.uPosScale, av.meta.posScale);
    gl.uniform2f(su.uViewport, W, H);
    gl.uniform4f(su.uTint, 0, 0, 0, 0);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, av.tex); gl.uniform1i(su.uTex, 0);
    gl.uniform2fv(su.uFace, av.faceCell());
    gl.uniform1f(su.uOutline, 0);
    draw(av.mesh);
    if (LV.outline) {
      gl.enable(gl.CULL_FACE); gl.cullFace(gl.FRONT);
      gl.uniform1f(su.uOutline, 0.0065);
      gl.uniform1f(su.uOutlinePx, 1.1 * Math.min(2, W / Math.max(1, canvas.clientWidth || W)));
      gl.drawElements(gl.TRIANGLES, av.mesh.count, av.mesh.type, 0);
      gl.disable(gl.CULL_FACE);
    }
  }
  function drawParticles(t) {
    const dt = lastDt;
    const live = [];
    for (const p of parts) {
      p.life += dt;
      if (p.life >= p.max) continue;
      p.vel[1] -= p.gravity * dt;
      if (p.drag > 0) p.vel = v3.scale(p.vel, Math.max(0, 1 - p.drag * dt));
      p.pos = v3.add(p.pos, v3.scale(p.vel, dt));
      p.rot += p.rotVel * dt;
      if (p.pos[1] < -12) continue;
      live.push(p);
    }
    parts.length = 0; parts.push(...live);
    const bulbs = layout.bulbs, by = (glb.ready ? glb.bulbY : 0.62) * 0.92;
    const n = parts.length + bulbs.length * 2;
    if (!n) return;
    const data = new Float32Array(n * 10);
    let o = 0;
    for (const b of bulbs) {
      const c = LOOK.bulbs[b.c], tw = 0.75 + 0.25 * Math.sin(t * 3 + b.c * 1.7 + b.x);
      data.set([b.x, by + b.y, -b.z, 0.5, 0, 0, c[0] * 0.8, c[1] * 0.8, c[2] * 0.8, 0.35 * tw], o); o += 10;      // glow halo
      data.set([b.x, by + b.y, -b.z, 0.12, 1, 0, Math.min(1, c[0] * 1.6), Math.min(1, c[1] * 1.6), Math.min(1, c[2] * 1.6), tw], o); o += 10;
    }
    for (const p of parts) {
      const tt = p.life / p.max;
      const sz = lerp(p.size0, p.size1, 1 - (1 - tt) * (1 - tt));
      const a = p.alpha * Math.min(1, (1 - tt) * 3.5);
      data.set([p.pos[0], p.pos[1], p.pos[2], sz, p.shape, p.rot, p.col[0], p.col[1], p.col[2], a], o); o += 10;
    }
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    gl.useProgram(P.part.p);
    gl.uniformMatrix4fv(P.part.u.uVP, false, VP);
    gl.uniform1f(P.part.u.uPx, (H / 2) / Math.tan(fovy / 2));
    gl.uniform1f(P.part.u.uSprite, 0);
    gl.bindBuffer(gl.ARRAY_BUFFER, partBuf);
    gl.bufferData(gl.ARRAY_BUFFER, data, gl.DYNAMIC_DRAW);
    resetAttribs();
    enabled = new Set([ATTR.aPos, ATTR.aNrm, ATTR.aCol]);
    gl.enableVertexAttribArray(ATTR.aPos); gl.vertexAttribPointer(ATTR.aPos, 3, gl.FLOAT, false, 40, 0);
    gl.enableVertexAttribArray(ATTR.aNrm); gl.vertexAttribPointer(ATTR.aNrm, 3, gl.FLOAT, false, 40, 12);
    gl.enableVertexAttribArray(ATTR.aCol); gl.vertexAttribPointer(ATTR.aCol, 4, gl.FLOAT, false, 40, 24);
    gl.drawArrays(gl.POINTS, 0, n);
    gl.depthMask(true); gl.disable(gl.BLEND);
  }

  // ---- the DOM HUD: tags, "you", the countdown on the tree
  const project = (p) => {
    const x = VP[0] * p[0] + VP[4] * p[1] + VP[8] * p[2] + VP[12], y = VP[1] * p[0] + VP[5] * p[1] + VP[9] * p[2] + VP[13], w = VP[3] * p[0] + VP[7] * p[1] + VP[11] * p[2] + VP[15];
    if (w <= 0.01) return null;
    const cw = canvas.clientWidth, ch = canvas.clientHeight;
    return [(x / w * 0.5 + 0.5) * cw, (0.5 - y / w * 0.5) * ch];
  };
  function placeHud() {
    if (opts.hud === false) return;
    for (const r of runners.values()) {
      if (!r.tag) continue;   // the phone tags only the player
      const show = !r.hidden && !r.lost && r.state >= 0 && r.state !== 3 && !(r.state === 2 && r.gone) && r.screen;
      if (!show) { if (r.tag.style.display !== 'none') r.tag.style.display = 'none'; continue; }
      const p = project(v3.add(r.screen, [0, size * 1.12, 0]));
      if (!p) { r.tag.style.display = 'none'; continue; }
      r.tag.style.display = '';
      if (!r.tagW) r.tagW = r.tag.offsetWidth;
      r.tag.style.transform = `translate3d(${(p[0] - r.tagW / 2).toFixed(1)}px,${(p[1] - (r.me ? 34 : 20)).toFixed(1)}px,0)`;
      r.tag.classList.toggle('dim', r.dim);
      r.tag.style.zIndex = r.me ? 5 : 1;
    }
    if (!countEl.hidden) {
      const p = project([0, 2.7 * treeH, 0]);
      if (p) { const sc = 1 + 0.6 * fx.countPunch * fx.countPunch; countEl.style.transform = `translate3d(${p[0].toFixed(1)}px,${p[1].toFixed(1)}px,0) scale(${sc.toFixed(3)})`; }
      const k = Math.min(canvas.clientHeight / 400, 1.6);
      countEl.style.fontSize = Math.round(84 * k) + 'px';
    }
  }

  // ---- sizing, pacing, visibility
  const watch = new FrameWatch(5);
  let dprCap = LV.dpr;
  function resize() {
    // the layout size, in the canvas's own axes: a bounding rect is the turned box while orientUi turns the screen (a phone being turned
    // sideways reports gravity before the browser turns the viewport), and the view stayed stretched once the viewport had turned
    const r = { width: canvas.clientWidth, height: canvas.clientHeight };
    if (!r.width || !r.height) { if (!W || !H) { W = canvas.width || 1; H = canvas.height || 1; } return; }     // not laid out yet (hidden)
    const dpr = renderDpr(dprCap);
    const w = Math.max(1, Math.round(r.width * dpr)), h = Math.max(1, Math.round(r.height * dpr));
    if (w !== canvas.width || h !== canvas.height) { canvas.width = w; canvas.height = h; }
    W = w; H = h;
  }
  const ro2 = typeof ResizeObserver === 'function' ? new ResizeObserver(() => resize()) : null;
  if (ro2) ro2.observe(canvas);
  const offRes = onResolutionChange(() => resize());
  const offGfx = opts.level ? () => { } : onGraphicsChange(() => setLevel(pickLevel()));
  function setLevel(l) {
    if (l === level || !LEVELS[l]) return;
    const hadGlb = LV.glb, oldTex = LV.tex;
    level = l; LV = LEVELS[l]; dbg.level = l; dprCap = LV.dpr; resize();
    if (LV.tex !== oldTex) { floorTex.d = floorTex.n = null; loadFloorTex(); }
    if (LV.glb && (!hadGlb || glb.r && glb.r.lite !== LV.lite)) { glb.ready = false; glb.loading = false; loadStage(); }
    if (cur && stream.meta) setupPlayers(stream.meta);
  }
  let raf = 0, lastDraw = 0, lastDt = 0.033, destroyed = false, lost = false, slowFrames = 0;
  canvas.addEventListener('webglcontextlost', (e) => { e.preventDefault(); lost = true; if (opts.onLost) opts.onLost(); });
  let playersFor = 0;
  function loop(now) {
    raf = requestAnimationFrame(loop);
    if ((typeof document !== 'undefined' && document.hidden) || lost || destroyed) return;
    if (now - lastDraw < 1000 / FPS_CAP - 2) return;
    const dt = Math.min(0.1, lastDraw ? (now - lastDraw) / 1000 : 0.033);
    lastDraw = now; lastDt = dt;
    const t0 = performance.now();
    try { frame(now, dt); } catch (e) { console.error(e); }
    const ms = performance.now() - t0;
    dbg.drawMs = dbg.drawMs * 0.9 + ms * 0.1; dbg.frames++;
    // a weak GPU: first fewer pixels, then a level down (stored for the kart views' levels too, as their FrameWatch does)
    if (dt > 0.05) slowFrames++; else slowFrames = Math.max(0, slowFrames - 1);
    if (slowFrames > 60) { slowFrames = 0; if (dprCap > 1) { dprCap = Math.max(1, dprCap - 0.25); resize(); } }
    if (!opts.level && watch.feed(dt) && (level === 'high' || level === 'standard')) { demoteModels('slow'); setLevel('low'); watch.slow = false; watch.under = 0; watch.hold(5); }
  }
  let ownHook = null;   // own-avatar prediction (trapdoorscreen.js): { own(now, streamMe) -> fields to draw instead | null } (setOwn)
  function frame(now, dt) {
    if (!W) resize();
    const s = stream.sample(now);
    if (s && ownHook && meId != null) {
      const j = s.pl.findIndex((p) => p.id === meId);
      const o = ownHook.own(now, j >= 0 ? s.pl[j] : null);
      if (o && j >= 0) s.pl[j] = { ...s.pl[j], ...o };
    }
    if (!s) {
      // nothing yet: the empty stage turning slowly (also the first frame for screenshots)
      if (!built) buildRing(2.2, ro);
      cur = idleState();
    } else {
      if (stream.gen !== playersFor) { playersFor = stream.gen; setupPlayers(stream.meta); fx.trapShown = -1; fx.lastWave = -1; }
      cur = s;
      loadEl.hidden = true;
    }
    update(cur, dt);
    const aspect = W / Math.max(1, H);
    camera(dt, aspect);
    drawScene(cur, (now / 1000) % 3600);
    placeHud();
  }
  const idleState = () => ({ ok: false, n: 0, w: 1, wn: 6, ph: 'rest', cd: 0, ang: age * 0.4, av: 0, sk: 1, sw: Math.PI / 2, fa: 0, open: false, pl: [], win: null, pr: false, ri, ro, events: [] });

  loadFloorTex();
  loadStage();
  resize();
  raf = requestAnimationFrame(loop);

  return {
    el,
    canvas,
    /** One `view` message (TrapdoorView). */
    feed(m) { stream.feed(m, performance.now()); },
    resetStream() { stream.reset(); },
    setLink(kind) { stream.setLink(kind); },
    /** Own-avatar prediction hook (trapdoorpredict.js): own(now, streamMe) returns the own player's fields to draw instead of the stream's. */
    setOwn(hook) { ownHook = hook || null; },
    get level() { return level; },
    setLevel,
    probe: () => ({ ...dbg, renderN: stream.renderN, ro, glbReady: glb.ready, floorTex: !!floorTex.d, parts: parts.length, runners: runners.size }),
    stats: () => ({ w: W, h: H, level, ...dbg, buffered: stream.buf.length }),
    destroy() {
      destroyed = true;
      cancelAnimationFrame(raf);
      offGfx(); offRes();
      if (ro2) ro2.disconnect();
      const ext = gl.getExtension('WEBGL_lose_context');
      if (ext) ext.loseContext();
      el.remove();
    },
  };
}

// ================================================================ helpers
function moveToward(a, b, d) { return Math.abs(b - a) <= d ? b : a + Math.sign(b - a) * d; }
function wrapA(a) { a = (a + Math.PI) % TAU; if (a < 0) a += TAU; return a - Math.PI; }
function easeOutBack(x) { const c1 = 1.70158, c3 = c1 + 1; return 1 + c3 * Math.pow(x - 1, 3) + c1 * Math.pow(x - 1, 2); }
function easeInOut(x) { return x < 0.5 ? 2 * x * x : 1 - Math.pow(-2 * x + 2, 2) / 2; }
function smooth(x) { x = clamp(x, 0, 1); return x * x * (3 - 2 * x); }
function slotHex(n) {
  const HUES = [['F2364B', 'FF9AA5', 'A3182B'], ['38B6FF', 'A5DDFF', '1378B8'], ['FFC93C', 'FFE59A', 'B38600'], ['27B36A', '8FE0B4', '12754A'], ['8A5CF6', 'C6B0FB', '5330B0'], ['FF8A1F', 'FFC48A', 'B85A00'],
    ['FF6FA3', 'FFB9D2', 'C2356E'], ['14C8B8', '8BE6DC', '0B7F78'], ['3D6BFF', 'A3B8FF', '1F3BB3'], ['9BD53A', 'CDEB98', '5E8F12'], ['E24BD6', 'F2A8EC', '9A2191'], ['B5733C', 'DDB892', '6E4322']];
  const s = (((n | 0) - 1) % 36 + 36) % 36;
  return HUES[s % 12][Math.floor(s / 12)];
}
function safeT(key, fallback, args) {
  try { const v = tr(key, args || {}); if (v && v !== key) return v; } catch { /* i18n not loaded (test pages) */ }
  return String(fallback).replace(/\{(\w+)\}/g, (_, k) => (args && args[k] != null ? args[k] : ''));
}
