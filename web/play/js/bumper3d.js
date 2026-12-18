// Party Elephant phone page: Bumper Bash in 3D on the phone, landscape (online play). Redraws the TV's shared rink
// (game/src/Minigames/Bumper/BumperView.cs): the frozen pond on the lake with its shrinking ice (the band that breaks off next cracks and pulses),
// the candy posts riding the rim and toppling into the water, ice shards, the snowy shore with pines, candy canes and string lights, gifts and
// snowmen, every player's translucent capsule ball in the slot colours with their avatar inside, the slot rings and shadows on the ice, the
// charge-up halo, dash trails, hit stars, pops, splashes and floating knocked-out balls, the TV's camera, name tags and comic pops.
// Fed by the server's `view` (BumperView, docs/PROTOCOL.md "Phone views", ~15/s) through bumperstream.js (interpolated ~125 ms behind).
//
//   const v = createBumper3D({ ownId, spectator, avatarOf, slotOf, nameOf, models, onLost, log });   // throws without WebGL2
//   host.append(v.el); v.feed(viewMessage); v.destroy();
//
// Graphics levels (gpucaps.js modelsMode, docs/PHONE_MODELS.md): High = the TV's avatars, astra's phone kit and the CC0 ice / snow photos at
// 1024 px; Standard = the same at 512 px; Low = the reduced avatars and kit, no photo textures, pixel ratio <= 1.5; Basic (light) = no glb
// at all: procedural props and blob avatars. A view that runs too slowly on High / Standard drops to Low in place (models3d FrameWatch).
// `spectator: true` (the browser TV view): no own ball, the same camera as the TV.
import { onGraphicsChange, renderDpr, onResolutionChange, isIOSDevice } from './gpucaps.js';
import { hex, mIdent, mMul, mTRS, mPersp, mLookAt, qAxis, qMul, qNorm, Geo, compile, geoMesh, slotColors, loadTiledTexture, frustumPlanes, DEG } from './gl3d.js';
import { loadGlb, bakeStatic, mInvert } from './glb.js';
import { createFullModels, LOW_DPR } from './models3d.js';
import { drawNameLabel } from './widgets.js';
import {
  BALL_R, WATER_Y, ICE_Y, POP_BIG, SHARD_STEP, startRadius, lakeRadius, parseBumperView, BumperStream, EventQueue, shoreLayout, shoreHeight,
  RimPosts, bumperCamera,
} from './bumperstream.js';
import { LOOK } from './bumperlook.js';

const KIT = (f) => new URL('../models/pop/phone/' + f, import.meta.url).href;
const PROPS = (f) => new URL('../models/bumper/phone/' + f, import.meta.url).href;
const LIB = (f) => new URL('../models/rally/textures/lib/' + f, import.meta.url).href;
const INK = hex('3A2348');
const TV_HFOV = 2 * Math.atan(Math.tan(17.5 * Math.PI / 180) * 16 / 9);    // the TV camera's horizontal field (35 degrees vertical at 16:9)

// ================================================================ shaders (GLSL ES 3.00: WebGL2 only)
const HEAD = `#version 300 es
precision highp float;
vec3 toSrgb(vec3 c) { return pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2)); }
float hash(vec2 q) { return fract(sin(dot(q, vec2(127.1, 311.7))) * 43758.5453); }
`;
const FOG = `
uniform vec3 uFog; uniform vec2 uFogR; uniform vec3 uCam;
vec3 fogged(vec3 c, vec3 w) { float f = smoothstep(uFogR.x, uFogR.y, distance(w, uCam)); return mix(c, uFog, f); }
`;
// ---- toon: procedural meshes (Basic props, the shore, the ice wall, blob avatars, bulbs, shards); vertex alpha > 1.5 = emissive (bulbs)
const VS_TOON = `#version 300 es
layout(location=0) in vec3 aPos; layout(location=1) in vec3 aNrm; layout(location=2) in vec4 aCol;
uniform mat4 uVP, uModel;
out vec3 vN; out vec4 vCol; out vec3 vW;
void main() { vec4 w = uModel * vec4(aPos, 1.0); vW = w.xyz; vN = mat3(uModel) * aNrm; vCol = aCol; gl_Position = uVP * w; }`;
const FS_TOON = HEAD + FOG + `
uniform vec3 uSun; uniform vec3 uTint; uniform float uAlpha, uEmit, uSnowOn, uSnowTile, uSnowK; uniform sampler2D tSnow; uniform float uTime;
in vec3 vN; in vec4 vCol; in vec3 vW;
out vec4 frag;
void main() {
  vec3 base = vCol.rgb * uTint;
  if (uSnowOn > 0.5 && vCol.a > 0.5 && vCol.a < 1.5) {
    vec3 ph = texture(tSnow, vW.xz / uSnowTile).rgb;
    base *= mix(vec3(1.0), ph / 0.80, uSnowK);
  }
  vec3 n = normalize(vN);
  float ndl = dot(n, uSun);
  float lit = smoothstep(-0.05, 0.12, ndl + 0.08);
  float grey = dot(base, vec3(0.299, 0.587, 0.114));
  vec3 sh = mix(vec3(grey), base, 1.15) * 0.72 * vec3(0.80, 0.70, 0.92);
  vec3 col = mix(sh, base, lit) + base * 0.10 * smoothstep(0.75, 0.95, ndl);
  if (vCol.a > 1.5) col = base * (1.1 + 0.4 * sin(uTime * 3.0 + vW.x * 7.0 + vW.z * 5.0));    // the bulbs twinkle
  col += base * uEmit;
  frag = vec4(toSrgb(fogged(col, vW)), uAlpha);
}`;
// ---- the ice rink (bumper_ice.gdshader) with the CC0 ice photo on Standard / High
const VS_ICE = `#version 300 es
layout(location=0) in vec3 aPos;
uniform mat4 uVP;
out vec2 p; out vec3 vW;
void main() { p = vec2(aPos.x, -aPos.z); vW = aPos; gl_Position = uVP * vec4(aPos, 1.0); }`;
const FS_ICE = HEAD + FOG + `
uniform float uR, uNext, uR0, uTime, uTexOn, uTexK, uTile; uniform sampler2D tIce; uniform vec3 uSun;
uniform vec3 uIceA, uIceB;
in vec2 p; in vec3 vW;
out vec4 frag;
vec2 hash2(vec2 q) { return vec2(hash(q), hash(q + 17.3)); }
float crack(vec2 q) {
  vec2 g = floor(q), f = fract(q); float d1 = 8.0, d2 = 8.0;
  for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
    vec2 o = vec2(float(x), float(y)); vec2 c = o + hash2(g + o) * 0.8 + 0.1 - f; float d = dot(c, c);
    if (d < d1) { d2 = d1; d1 = d; } else if (d < d2) { d2 = d; }
  }
  return sqrt(d2) - sqrt(d1);
}
void main() {
  float r = length(p);
  if (r > uR) discard;
  float an = atan(p.y, p.x);
  float band = smoothstep(0.45, 0.55, fract(r * 0.5));
  vec3 col = mix(uIceA, uIceB, band * 0.6 + 0.2);
  if (uTexOn > 0.5) {
    vec3 ph = texture(tIce, vW.xz / uTile).rgb;
    col = mix(col, col * ph / 0.62, uTexK);
  }
  float arcs = 0.0;
  for (int i = 0; i < 3; i++) {
    float fi = float(i);
    vec2 c = vec2(sin(fi * 2.4 + 1.0), cos(fi * 3.7)) * uR0 * 0.9;
    float d = abs(length(p - c) - uR0 * (0.7 + 0.25 * fi));
    arcs = max(arcs, 1.0 - smoothstep(0.02, 0.07, d));
  }
  col = mix(col, vec3(1.0), arcs * 0.5);
  float rr = r / max(uR0 * 0.28, 0.5), arm = abs(sin(an * 3.0));
  float flake = (1.0 - smoothstep(0.10, 0.14, arm * rr)) * (1.0 - smoothstep(0.9, 1.0, rr));
  flake = max(flake, 1.0 - smoothstep(0.03, 0.06, abs(rr - 1.05)));
  col = mix(col, vec3(0.30, 0.62, 0.98), flake * 0.08);
  vec2 sg = p * 3.0;
  float sp = step(0.985, hash(floor(sg))) * (0.5 + 0.5 * sin(uTime * 3.0 + hash(floor(sg)) * 30.0));
  col += vec3(sp) * 0.5 * (1.0 - smoothstep(0.0, 0.35, length(fract(sg) - 0.5)));
  // the sun's sheen across the polished ice
  vec3 v = normalize(uCam - vW), h = normalize(uSun + v);
  col += vec3(1.0, 0.97, 0.92) * pow(max(h.y, 0.0), 90.0) * 0.35;
  if (r > uNext) {
    float k = clamp((r - uNext) / max(uR - uNext, 0.001), 0.0, 1.0);
    float c = crack(p * 2.2), line = 1.0 - smoothstep(0.02, 0.09, c), pulse = 0.6 + 0.4 * sin(uTime * 9.0);
    col = mix(col, vec3(1.0, 0.78, 0.62), 0.35 + 0.25 * pulse * k);
    col = mix(col, vec3(0.95, 0.21, 0.29), line * (0.55 + 0.45 * pulse));
    col = mix(col, vec3(1.0, 0.54, 0.12), (1.0 - smoothstep(0.0, 0.07, abs(r - uNext))) * pulse);
  }
  col = mix(col, vec3(1.0), smoothstep(uR - 0.28, uR - 0.2, r) * 0.85);
  col = mix(col, vec3(0.227, 0.137, 0.282), smoothstep(uR - 0.07, uR - 0.04, r));
  frag = vec4(toSrgb(fogged(col, vW)), 1.0);
}`;
// ---- the lake (bumper_water): darker under the rink, ripples from splashes, sparkle
const VS_WATER = VS_ICE;
const FS_WATER = HEAD + FOG + `
uniform float uHole, uTime; uniform vec4 uRip[8]; uniform vec3 uNear, uFar, uSun;
in vec2 p; in vec3 vW;
out vec4 frag;
void main() {
  vec2 q = vW.xz;
  float r = length(q);
  vec3 col = mix(uNear, uFar, smoothstep(uHole, uHole + 14.0, r));
  col *= 0.55 + 0.45 * smoothstep(uHole - 0.2, uHole + 1.8, r);             // shade under the ice edge
  float w = sin(q.x * 1.7 + uTime * 0.9) * sin(q.y * 1.3 - uTime * 0.7) + 0.5 * sin((q.x + q.y) * 3.1 + uTime * 1.6);
  for (int i = 0; i < 8; i++) {
    vec4 rp = uRip[i];
    if (rp.w <= 0.0) continue;
    float age = uTime - rp.z, d = distance(q, rp.xy);
    if (age < 0.0 || age > 3.5) continue;
    float front = age * 1.6;
    w += rp.w * 3.0 * sin((d - front) * 9.0) * exp(-abs(d - front) * 2.5) * (1.0 - age / 3.5);
  }
  vec3 v = normalize(uCam - vW), n = normalize(vec3(-w * 0.06, 1.0, w * 0.05)), h = normalize(uSun + v);
  col += vec3(1.0, 0.97, 0.9) * pow(max(dot(n, h), 0.0), 140.0) * 0.9;
  col += vec3(0.75, 0.88, 1.0) * pow(1.0 - max(dot(n, v), 0.0), 4.0) * 0.25;
  frag = vec4(toSrgb(fogged(col, vW)), 1.0);
}`;
// ---- the sky (one full-screen triangle)
const VS_SKY = `#version 300 es
layout(location=0) in vec3 aPos;
out vec2 vP;
void main() { vP = aPos.xy; gl_Position = vec4(aPos.xy, 0.9999, 1.0); }`;
const FS_SKY = HEAD + `
uniform mat4 uInv; uniform vec3 uTop, uHor, uSun, uSunC;
in vec2 vP; out vec4 frag;
void main() {
  vec4 a = uInv * vec4(vP, -1.0, 1.0), b = uInv * vec4(vP, 1.0, 1.0);
  vec3 d = normalize(b.xyz / b.w - a.xyz / a.w);
  vec3 col = mix(uHor, uTop, smoothstep(-0.02, 0.55, d.y));
  col += uSunC * pow(max(dot(d, uSun), 0.0), 24.0) * 0.35;
  frag = vec4(toSrgb(col), 1.0);
}`;
// ---- the capsule ball (bumper_ball.gdshader): ~25 % slot colour, the equatorial band, dots / stripes, a highlight, a plum silhouette;
// High / Standard add a clear-plastic reflection of the sky and the lit shore
const VS_BALL = `#version 300 es
layout(location=0) in vec3 aPos; layout(location=1) in vec3 aNrm;
uniform mat4 uVP, uModel;
out vec3 vN; out vec3 vW; out vec3 vLp;
void main() { vec4 w = uModel * vec4(aPos, 1.0); vW = w.xyz; vN = mat3(uModel) * aNrm; vLp = normalize(aPos); gl_Position = uVP * w; }`;
const FS_BALL = HEAD + `
uniform vec3 uCam, uColor, uColor2, uSun, uTop, uHor; uniform float uPattern, uGlow, uFade, uViewH, uRefl, uRimL;
in vec3 vN; in vec3 vW; in vec3 vLp;
out vec4 frag;
void main() {
  vec3 n = normalize(vN), v = normalize(uCam - vW);
  bool front = gl_FrontFacing;
  if (!front) n = -n;
  float cv = clamp(dot(n, v), 0.0, 1.0), fres = pow(1.0 - cv, 2.2);
  vec3 col = uColor; float s = uViewH / 1080.0;
  float a = 0.25 + fres * 0.2;
  float fwy = max(length(vec2(dFdx(vLp.y), dFdy(vLp.y))), 0.001);
  float bh = clamp(3.5 * s * fwy, 0.02, 0.22);
  float band = 1.0 - smoothstep(bh * 0.85, bh, abs(vLp.y));
  float pat = 0.0;
  if (uPattern > 1.5) pat = smoothstep(0.42, 0.5, abs(fract((vLp.x + vLp.y + vLp.z) * 2.6) - 0.5) * 2.0 - 0.1);
  else if (uPattern > 0.5) { vec3 q = fract(vLp * 2.4 + 0.5) - 0.5; pat = 1.0 - smoothstep(0.16, 0.2, length(q)); }
  col = mix(col, uColor2, pat * 0.9); a = max(a, pat * 0.6);
  col = mix(col, uColor, band); a = max(a, band);
  float seam = 1.0 - smoothstep(0.03, 0.05, abs(vLp.x));
  col = mix(col, uColor * 0.75, seam * (1.0 - band)); a = max(a, seam * 0.6);
  if (front) {
    // clear plastic: the sky and the bright shore mirrored in the shell (High / Standard), strongest at grazing angles
    vec3 rd = reflect(-v, n);
    vec3 env = mix(uHor * 0.9, uTop, smoothstep(-0.1, 0.6, rd.y)) + vec3(0.9) * smoothstep(0.0, -0.25, rd.y) * 0.5;
    col = mix(col, env, uRefl * (0.35 + 0.35 * fres) * 0.55);
    a = max(a, uRefl * fres * 0.5);
    col += uColor * pow(fres, 3.0) * uRimL;          // a thin rim light in the slot colour
    float hl = smoothstep(0.93, 0.95, dot(n, normalize(vec3(-0.70, 0.45, 0.55))));
    float sh = pow(max(dot(n, normalize(uSun + v)), 0.0), 220.0);
    col = mix(col, vec3(1.0), max(hl, sh)); a = max(a, max(hl, sh) * 0.9);
  } else a *= 0.3;
  float sinT = sqrt(max(0.0, 1.0 - cv * cv));
  float fwr = max(length(vec2(dFdx(sinT), dFdy(sinT))), 0.002);
  float rim = 1.0 - smoothstep(5.0 * s - 1.0, 5.0 * s, (1.0 - sinT) / fwr);
  if (front) { col = mix(col, vec3(0.227, 0.137, 0.282), rim); a = max(a, rim); }
  col = mix(col, vec3(1.0), uGlow * 0.7); a = clamp(a + uGlow * 0.3, 0.0, 1.0);
  frag = vec4(toSrgb(col), a * uFade);
}`;
// ---- flat quads on the ice / camera-facing: 0 soft shadow, 1 slot ring (bumper_ring), 2 charge halo (bumper_aura), 3 a ground shock ring
const VS_QUAD = `#version 300 es
layout(location=0) in vec3 aPos;
uniform mat4 uVP; uniform vec3 uAt; uniform float uSize, uMode; uniform vec3 uRight, uUp;
out vec2 vUv;
void main() {
  vUv = aPos.xy * 0.5 + 0.5;
  vec3 w = uMode > 1.5 && uMode < 2.5 ? uAt + (uRight * aPos.x + uUp * aPos.y) * uSize * 0.5 : uAt + vec3(aPos.x, 0.0, -aPos.y) * uSize * 0.5;
  gl_Position = uVP * vec4(w, 1.0);
}`;
const FS_QUAD = HEAD + `
uniform float uMode, uTime, uViewH, uK; uniform vec4 uColor;
in vec2 vUv; out vec4 frag;
void main() {
  float d = length(vUv - 0.5) * 2.0;
  if (uMode < 0.5) { frag = vec4(toSrgb(uColor.rgb), uColor.a * (1.0 - smoothstep(0.25, 1.0, d))); return; }
  if (uMode < 1.5) {
    float px = max(length(vec2(dFdx(d), dFdy(d))), 0.0005), s = uViewH / 1080.0;
    float line = 3.0 * s * px, band = 6.0 * s * px, edge = 0.75 * px, o = 0.92, ob = o - line, ib = ob - band, ii = ib - line;
    float aOut = 1.0 - smoothstep(o - edge, o, d), aIn = smoothstep(ii, ii + edge, d);
    float inBand = smoothstep(ib - edge, ib, d) * (1.0 - smoothstep(ob - edge, ob, d));
    frag = vec4(toSrgb(mix(vec3(0.227, 0.137, 0.282), uColor.rgb, inBand)), aOut * aIn * uColor.a); return;
  }
  if (uMode < 2.5) {
    float inner = 0.42;
    float halo = smoothstep(inner - 0.1, inner + 0.04, d) * (1.0 - smoothstep(inner + 0.25, 1.0, d)) * 1.3;
    float fill = 0.1 * (1.0 - smoothstep(0.0, inner + 0.1, d));
    float an = atan(vUv.y - 0.5, vUv.x - 0.5), rays = 0.5 + 0.5 * sin(an * 8.0 + uTime * 5.0);
    float m = halo * (0.75 + 0.35 * rays) + fill;
    float rim = smoothstep(inner - 0.1, inner, d) * (1.0 - smoothstep(inner + 0.02, inner + 0.14, d));
    frag = vec4(toSrgb(mix(uColor.rgb, vec3(1.0), 0.6 * rim)), clamp(m * uColor.a, 0.0, 1.0)); return;
  }
  // shock ring: a band that thins as it spreads (uK = age 0..1)
  float w = mix(0.22, 0.05, uK), r0 = 1.0 - w;
  float ring = smoothstep(r0 - 0.05, r0, d) * (1.0 - smoothstep(1.0 - 0.02, 1.0, d));
  frag = vec4(toSrgb(uColor.rgb), ring * uColor.a * (1.0 - uK));
}`;
// ---- particles (points): 0 soft dot / sparkle, 1 star, 2 water drop, 3 puff
const VS_PT = `#version 300 es
layout(location=0) in vec3 aPos; layout(location=1) in vec4 aCol; layout(location=2) in vec2 aSz;
uniform mat4 uVP, uV; uniform float uScale;
out vec4 vCol; out float vShape;
void main() {
  vec4 w = vec4(aPos, 1.0);
  gl_Position = uVP * w;
  float z = max(0.3, -(uV * w).z);
  gl_PointSize = clamp(aSz.x * uScale / z, 1.0, 96.0);
  vCol = aCol; vShape = aSz.y;
}`;
const FS_PT = HEAD + `
in vec4 vCol; in float vShape; out vec4 frag;
void main() {
  vec2 q = gl_PointCoord * 2.0 - 1.0; float d = length(q), a;
  if (vShape < 0.5) a = 1.0 - smoothstep(0.2, 1.0, d);
  else if (vShape < 1.5) { float an = atan(q.y, q.x); float rr = 0.45 + 0.55 * pow(abs(cos(an * 2.5)), 6.0); a = 1.0 - smoothstep(rr - 0.12, rr, d); }
  else if (vShape < 2.5) a = 1.0 - smoothstep(0.75, 1.0, d);
  else a = (1.0 - smoothstep(0.1, 1.0, d)) * 0.8;
  if (a < 0.01) discard;
  frag = vec4(toSrgb(vCol.rgb), a * vCol.a);
}`;

// ================================================================ meshes
const C = (h, a = 1) => { const c = hex(h); c[3] = a; return c; };
/** Procedural props (Basic, and the first seconds elsewhere): the TV's MgMesh pine, candy cane, gift and snowman at the layout's places. */
function buildShoreGeo(L, n, propsToo) {
  const g = new Geo();
  // the snow bank (lathe); alpha 1 marks the surfaces that take the snow photo
  const SN = ['A9D2F2', 'D6E9FB', 'EAF4FF', 'DCEBFA', 'CFE3F8', 'BBD6F1'].map((h) => C(h, 1));
  g.lathe(L.profile, SN, 72);
  // a wide snow field far out (no seam with the sky)
  g.lathe([[L.rs + 30, -1.2], [L.rs + 140, -1.6]], [C('BBD6F1', 1), C('B4CFEA', 1)], 48);
  if (!propsToo) return g;
  for (const t of L.trees) {
    const green = C(t.deep ? '147A47' : '27B36A');
    g.cyl(0.12, 0.16, 0.6, [t.pos[0], t.pos[1] + 0.3, t.pos[2]], C('8E5A3C'), 8);
    for (let j = 0; j < 3; j++) {
      const hh = t.h * (0.5 - j * 0.08), rr = t.r * (1 - j * 0.25);
      g.cyl(0.02, rr, hh, [t.pos[0], t.pos[1] + 0.45 + t.h * 0.22 * j + hh / 2, t.pos[2]], green, 10);
    }
    g.cyl(0.02, t.r * 0.35, t.h * 0.15, [t.pos[0], t.pos[1] + t.h * 0.93, t.pos[2]], C('FFFFFF'), 10);
  }
  for (const c of L.canes) {
    const [x, y, z] = c.pos;
    for (let k = 0; k < 6; k++) g.cyl(0.11, 0.11, c.h / 6, [x, y + c.h * (k + 0.5) / 6, z], C(k % 2 ? 'FFFFFF' : 'F2364B'), 8);
    g.sphere(0.12, [x, y + c.h, z], C('F2364B'), [1, 1, 1], 8);
  }
  for (const b of L.gifts) {
    const [x, y, z] = b.pos;
    g.box(b.size, [x, y + b.size[1] / 2, z], C(b.box), [0, b.yaw * 180 / Math.PI, 0]);
    g.box([b.size[0] * 1.02, b.size[1] * 1.02, 0.12], [x, y + b.size[1] / 2, z], C(b.ribbon), [0, b.yaw * 180 / Math.PI, 0]);
    g.box([0.12, b.size[1] * 1.02, b.size[2] * 1.02], [x, y + b.size[1] / 2, z], C(b.ribbon), [0, b.yaw * 180 / Math.PI, 0]);
  }
  for (const s of L.snowmen) {
    const [x, y, z] = s.pos, cx = Math.sin(s.yaw), cz = Math.cos(s.yaw);
    g.sphere(0.55, [x, y + 0.45, z], C('FFFFFF'), [1, 1, 1], 12).sphere(0.4, [x, y + 1.15, z], C('FFFFFF'), [1, 1, 1], 12).sphere(0.3, [x, y + 1.7, z], C('FFFFFF'), [1, 1, 1], 10);
    g.cyl(0.0, 0.07, 0.3, [x + cx * 0.38, y + 1.7, z + cz * 0.38], C('FF8A1F'), 8, [90, s.yaw * 180 / Math.PI, 0]);
    g.cyl(0.2, 0.22, 0.3, [x, y + 2.1, z], C('F2364B'), 10).cyl(0.32, 0.32, 0.05, [x, y + 1.96, z], C('B81F3A'), 10);
  }
  void n;
  return g;
}
function bulbsGeo(L) {
  const g = new Geo();
  for (const b of L.bulbs) g.sphere(0.11, b.pos, C(b.col, 2), [1, 1, 1], 6);
  // the string between the canes (a thin dark line through the hanging bulbs)
  const strings = L.bulbs.filter((b) => b.string);
  for (let i = 0; i + 1 < strings.length; i++) {
    const a = strings[i].pos, b = strings[i + 1].pos, d = Math.hypot(b[0] - a[0], b[2] - a[2]);
    if (d > 3) continue;
    const mid = [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2 + 0.1, (a[2] + b[2]) / 2];
    const yaw = Math.atan2(b[0] - a[0], b[2] - a[2]) * 180 / Math.PI, pitch = -Math.atan2(b[1] - a[1], d) * 180 / Math.PI;
    g.box([0.025, 0.025, d], mid, C('2E3A2E'), [pitch, yaw, 0]);
  }
  return g;
}
function wallGeo() {
  // BumperView: the ice sheet's side wall, a lathe of radius 1 scaled to the rim
  return new Geo().lathe([[0.86, WATER_Y - 0.3], [0.97, WATER_Y + 0.1], [1, -0.12], [1, 0]], [C('4F9BE0'), C('6FB8F2'), C('8FD0FF'), C('EAF4FF')], 72);
}
function postGeo() {
  const g = new Geo();
  for (let k = 0; k < 4; k++) g.cyl(0.13, 0.13, 0.14, [0, 0.07 + k * 0.14, 0], C(k % 2 === 0 ? 'F2364B' : 'FFFFFF'), 10);
  return g.sphere(0.17, [0, 0.66, 0], C('FFC93C'), [1, 1, 1], 10);
}
function shardGeo() {
  // a frosty wedge (the TV's PrismMesh 0.7 x 0.5 x 0.3, LeftToRight 0.3)
  const g = new Geo(), c = C('BFE6FF');
  const P = [[-0.35, -0.25, -0.15], [0.35, -0.25, -0.15], [-0.14, 0.25, -0.15], [-0.35, -0.25, 0.15], [0.35, -0.25, 0.15], [-0.14, 0.25, 0.15]];
  const tri = (a, b, d) => {
    const u = [P[b][0] - P[a][0], P[b][1] - P[a][1], P[b][2] - P[a][2]], v = [P[d][0] - P[a][0], P[d][1] - P[a][1], P[d][2] - P[a][2]];
    const n = [u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]], l = Math.hypot(...n) || 1;
    g.add([...P[a], ...P[b], ...P[d]], [n[0] / l, n[1] / l, n[2] / l, n[0] / l, n[1] / l, n[2] / l, n[0] / l, n[1] / l, n[2] / l], [0, 1, 2], undefined, undefined, undefined, c);
  };
  tri(0, 2, 1); tri(3, 4, 5); tri(0, 1, 4); tri(0, 4, 3); tri(1, 2, 5); tri(1, 5, 4); tri(2, 0, 3); tri(2, 3, 5);
  return g;
}
/** The Basic avatar: a chibi blob in the slot's second colour (body, big head, a hat in the slot colour); origin between the feet. */
function blobGeo() {
  const g = new Geo();
  g.capsule(0.2, 0.5, [0, 0.3, 0], [1, 1, 1, 1]);
  g.sphere(0.27, [0, 0.72, 0], C('F2C9A0'), [1, 1, 1], 12);
  g.sphere(0.05, [-0.09, 0.75, 0.24], C('3A2348'), [1, 1, 1], 6).sphere(0.05, [0.09, 0.75, 0.24], C('3A2348'), [1, 1, 1], 6);
  g.cyl(0.03, 0.25, 0.3, [0, 1.0, 0], [1, 1, 1, 1], 10);
  return g;
}

// ================================================================ the view
export function createBumper3D(opts = {}) {
  const canvas = document.createElement('canvas');
  canvas.className = 'bb3d';
  const over = document.createElement('canvas');
  over.className = 'bb3d-over';
  const el = document.createElement('div');
  el.className = 'bb3d-wrap';
  el.append(canvas, over);
  const octx = over.getContext('2d');
  const gl = canvas.getContext('webgl2', { antialias: !isIOSDevice(), alpha: false, depth: true, stencil: false, powerPreference: 'low-power', preserveDrawingBuffer: !!globalThis.__peShots });
  if (!gl) throw new Error('no WebGL2');
  const log = opts.log || ((m) => console.info('[bumper3d]', m));
  const spectator = !!opts.spectator;
  // the phone sits closer than the TV (smaller screen, the HUD over the top); the TV view keeps the TV's framing
  const zoom = opts.zoom ?? (spectator ? 1 : 0.88);
  let ownId = opts.ownId ?? null;
  let predictHook = null;
  const avatarOf = opts.avatarOf || (() => null), slotOf = opts.slotOf || ((id) => id), nameOf = opts.nameOf || (() => '');

  const P = {
    toon: compile(gl, VS_TOON, FS_TOON), ice: compile(gl, VS_ICE, FS_ICE), water: compile(gl, VS_WATER, FS_WATER), sky: compile(gl, VS_SKY, FS_SKY),
    ball: compile(gl, VS_BALL, FS_BALL), quad: compile(gl, VS_QUAD, FS_QUAD), pt: compile(gl, VS_PT, FS_PT),
  };
  // the TV's glb models where this phone draws them (null: Basic)
  const full = opts.models === 'light' ? null : createFullModels(gl, { game: 'bumper', mode: opts.models, log, onDemote: () => { lowerDpr(); level = 'low'; }, onSlow: opts.onSlow });
  let level = full ? (full.lite ? 'low' : full.decision.tex === 1024 ? 'high' : 'standard') : 'light';
  const textured = level === 'high' || level === 'standard';
  const look = LOOK;

  // ---- state
  const stream = new BumperStream({ delayMs: opts.delayMs ?? 125 });
  const events = new EventQueue();
  let r0 = null, n = 0, practice = false, built = false, destroyed = false, lost = false;
  const balls = new Map();            // id -> view state (rotation, squash, charge, float...)
  let posts = null, lastStepR = -1, rateSm = 0, endAt = -1, winners = null;
  const camSt = {};
  let shards = [], ripples = [], rings = [], parts = [], pops = [];
  let meshes = {}, scenery = null, props = null, snowTex = null, iceTex = null;
  canvas.addEventListener('webglcontextlost', (e) => { e.preventDefault(); lost = true; if (opts.onLost) opts.onLost(); });

  // ---- buffers
  const mk = (g) => { const m = geoMesh(gl, g); m.vc = g.count; return m; };
  const quadBuf = gl.createBuffer();
  gl.bindBuffer(gl.ARRAY_BUFFER, quadBuf);
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 0, 1, -1, 0, 1, 1, 0, -1, -1, 0, 1, 1, 0, -1, 1, 0]), gl.STATIC_DRAW);
  const skyBuf = gl.createBuffer();
  gl.bindBuffer(gl.ARRAY_BUFFER, skyBuf);
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 0, 3, -1, 0, -1, 3, 0]), gl.STATIC_DRAW);
  const ptBuf = gl.createBuffer();
  const MAX_PT = level === 'light' || level === 'low' ? 420 : 700;
  const ptData = new Float32Array(MAX_PT * 9);
  meshes.ball = mk(new Geo().sphere(BALL_R, [0, 0, 0], [1, 1, 1, 1], [1, 1, 1], level === 'low' || level === 'light' ? 20 : 28));
  meshes.wall = mk(wallGeo());
  meshes.post = mk(postGeo());
  meshes.shard = mk(shardGeo());
  meshes.blob = mk(blobGeo());

  let enabled = new Set();
  function bind(m) {
    const now = new Set();
    for (const a of m.attrs) { gl.bindBuffer(gl.ARRAY_BUFFER, a.buf); gl.enableVertexAttribArray(a.loc); gl.vertexAttribPointer(a.loc, a.size, a.type, false, 0, 0); now.add(a.loc); }
    for (const l of enabled) if (!now.has(l)) gl.disableVertexAttribArray(l);
    enabled = now;
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, m.ib);
  }
  const seen = { draws: 0 };
  const draw = (m) => { bind(m); gl.drawElements(gl.TRIANGLES, m.count, m.type, 0); seen.draws++; };
  const attrOnly = (buf, loc, size) => {
    for (const l of enabled) gl.disableVertexAttribArray(l);
    enabled = new Set([loc]);
    gl.bindBuffer(gl.ARRAY_BUFFER, buf); gl.enableVertexAttribArray(loc); gl.vertexAttribPointer(loc, size, gl.FLOAT, false, 0, 0);
  };

  // ---- photo textures (Standard / High): the CC0 ice and snow of the TV's library (LOOK)
  if (textured) {
    const tex = level === 'high' ? 1024 : 512;
    loadTiledTexture(gl, LIB(look.ice.file), { srgb: true, texSize: tex }).then((t) => { iceTex = t; }).catch((e) => log('ice texture: ' + e.message));
    loadTiledTexture(gl, LIB(look.snow.file), { srgb: true, texSize: tex }).then((t) => { snowTex = t; }).catch((e) => log('snow texture: ' + e.message));
  }

  function build(view) {
    r0 = view.r0 ?? startRadius(view.balls.size);
    n = view.balls.size;
    practice = !!view.pr;
    const L = shoreLayout(r0, n);
    const glbProps = !!full && opts.scenery !== false;
    meshes.shore = mk(buildShoreGeo(L, n, false));
    meshes.propsLight = mk(buildShoreGeo({ ...L, profile: [[0, -9], [0, -9]] }, n, true));
    meshes.bulbs = mk(bulbsGeo(L));
    meshes.ice = mk(new Geo().cyl(r0 + 0.05, r0 + 0.05, 0.02, [0, -0.01, 0], [1, 1, 1, 1], 96));
    meshes.water = mk(new Geo().box([600, 0.01, 600], [0, WATER_Y, 0], [1, 1, 1, 1]));
    posts = new RimPosts(r0);
    lastStepR = -1;
    if (glbProps) scenery = loadScenery(L);
    if (full) loadPostModel();
    built = true;
  }

  // ---- astra's phone kit on the shore (pop phone kit glbs, baked per texture set) and the Bumper props pack (rim posts)
  function loadScenery(L) {
    const st = { ready: false, bake: null, models: [] };
    const small = level !== 'high';
    const texUri = small ? (u) => (/_512\.webp$/.test(u) || !/\.webp$/.test(u) ? u : u.replace(/\.webp$/, '_512.webp')) : undefined;
    (async () => {
      const kit = await (await fetch(KIT('kit.json'))).json();
      const file = (alias) => Object.values(kit.props || {}).filter((p) => p.alias === alias).map((p) => p.file);
      const want = { pine: file('pine'), smallFir: file('smallFir'), candyCane: file('candyCane'), snowman: file('snowman'), gift: [...file('giftBoxA'), ...file('giftBoxB'), ...file('giftBoxC')], present: file('present') };
      const models = {};
      for (const [k, files] of Object.entries(want)) {
        models[k] = [];
        for (const f of files) {
          if (destroyed) return;
          try { const m = await loadGlb(gl, KIT(f), { cpu: true, texUri, texSize: small ? 512 : 1024 }); models[k].push(m); st.models.push(m); } catch (e) { log(`kit ${f}: ${e.message}`); }
        }
      }
      if (destroyed || gl.isContextLost()) return;
      const fitH = (m, h) => h / Math.max(0.01, m.bounds.size[1]);
      const at = (m, pos, yaw, s) => mMul(new Float32Array(16), mTRS(new Float32Array(16), pos, qAxis(0, 1, 0, yaw), s), mTRS(new Float32Array(16), [-m.bounds.center[0], -m.bounds.min[1], -m.bounds.center[2]], [0, 0, 0, 1], 1));
      const list = [];
      const pickOf = (arr, i) => arr.length ? arr[i % arr.length] : null;
      L.trees.forEach((t, i) => { const m = pickOf(t.h < 3.2 && models.smallFir.length ? models.smallFir : models.pine, i); if (m) list.push({ model: m, M: at(m, t.pos, t.yaw, fitH(m, t.h + 0.6)) }); });
      L.canes.forEach((c, i) => { const m = pickOf(models.candyCane, i); if (m) list.push({ model: m, M: at(m, c.pos, c.yaw, fitH(m, 1.75)) }); });
      L.gifts.forEach((g, i) => { const m = pickOf(i % 3 === 2 ? models.present : models.gift, i); if (m) list.push({ model: m, M: at(m, g.pos, g.yaw, fitH(m, g.size[1] * 1.3)) }); });
      L.snowmen.forEach((s, i) => { const m = pickOf(models.snowman, i); if (m) list.push({ model: m, M: at(m, s.pos, s.yaw, fitH(m, 2.4)) }); });
      if (!list.length) throw new Error('no kit models');
      st.bake = bakeStatic(gl, list, { cell: 20 });
      for (const m of st.models) for (const b of m.batches) b.cpu = null;
      st.ready = true;
      log(`scenery (${level}): ${list.length} kit props, ${st.bake.stats.tris} tris in ${st.bake.stats.draws} batches`);
    })().catch((e) => log('scenery failed: ' + (e && e.message)));
    return st;
  }
  function loadPostModel() {
    props = { ready: false, post: null };
    loadGlb(gl, PROPS('bumper_phone_props.glb'), { split: ['rim_post', 'ice_shard', 'ice_slab', 'bulb', 'light_post'], texSize: level === 'high' ? 1024 : 512 })
      .then((m) => {
        if (destroyed) { m.destroy(); return; }
        props.model = m;
        props.post = m.partByName.get('rim_post') ? 'rim_post' : null;
        props.hide = new Set(['ice_shard', 'ice_slab', 'bulb', 'light_post']);
        props.ready = !!props.post;
        log('bumper props: ' + m.tris + ' tris');
      })
      .catch((e) => log('bumper props: ' + e.message));
  }

  // ---- size
  let W = 0, H = 0, cssW = 0, cssH = 0, dpr = 1, dprCap = level === 'low' ? LOW_DPR : 2;
  function resize() {
    const w = canvas.clientWidth, h = canvas.clientHeight;
    if (!w || !h) return;
    dpr = renderDpr(dprCap, 1);
    const pw = Math.max(2, Math.round(w * dpr)), ph = Math.max(2, Math.round(h * dpr));
    if (pw !== W || ph !== H) { W = pw; H = ph; canvas.width = pw; canvas.height = ph; }
    const od = Math.min(isIOSDevice() ? 1.25 : 2, window.devicePixelRatio || 1);
    if (cssW !== w || cssH !== h || over.width !== Math.round(w * od)) { cssW = w; cssH = h; over.width = Math.round(w * od); over.height = Math.round(h * od); }
  }
  function lowerDpr() { if (dprCap > LOW_DPR) { dprCap = LOW_DPR; resize(); } }
  const ro = typeof ResizeObserver === 'function' ? new ResizeObserver(() => resize()) : null;
  if (ro) ro.observe(canvas);
  const offRes = onResolutionChange(() => resize());
  const offGfx = onGraphicsChange(() => { if (opts.onGraphics) opts.onGraphics(); });

  // ---- per-ball view state
  const slotCache = new Map();
  const colorsOf = (id) => { let c = slotCache.get(id); if (!c) { const s = slotColors(slotOf(id) || 1); c = { a: s.c, b: s.c2, tone: s.tone, srgb: s }; slotCache.set(id, c); } return c; };
  function ballOf(id) {
    let b = balls.get(id);
    if (!b) {
      b = { id, q: [0, 0, 0, 1], w: [0, 0, 0], yaw: Math.PI, glow: 0, charge: 0, peak: 0, power: 0.5, fullT: 0, full: false, squashA: 0, squashT: 0, popApex: 0, whee: false,
        floating: false, float: null, seen: false, fade: 0, splashed: false, lastY: BALL_R, x: 0, y: BALL_R, z: 0, s: 0, vx: 0, vz: 0, d: 1, c: 0, out: false };
      balls.set(id, b);
    }
    return b;
  }

  // ---- effects
  const rnd = (a, b) => a + Math.random() * (b - a);
  const crowd = () => n > 20;
  function emit(x, y, z, vx, vy, vz, col, life, size, grav = 0, shape = 0, drag = 0) {
    if (parts.length >= MAX_PT) parts.shift();
    parts.push({ x, y, z, vx, vy, vz, col, life, age: 0, size, grav, shape, drag });
  }
  const ringFx = (x, z, col, life, size, alpha = 0.85, y = ICE_Y) => rings.push({ x, y, z, col, life, size, alpha, age: 0 });
  const GOLD = hex('FFC93C'), WHITE = [1, 1, 1, 1], WATER_C = hex('9ED8F5');
  function stars(x, y, z, k, count) {
    for (let i = 0; i < count; i++) {
      const a = rnd(0, Math.PI * 2), up = rnd(0.25, 1), sp = rnd(2.4, 4.2) * (1 + 0.4 * k);
      emit(x, y, z, Math.cos(a) * sp, up * sp, Math.sin(a) * sp, GOLD, 0.45 + 0.3 * Math.random(), 0.32 + 0.12 * k, 6, 1, 1.5);
    }
  }
  function bump(x, y, z, k, col) {
    ringFx(x, z, WHITE, 0.3 + 0.15 * k, 2.4 + 3.6 * k, 0.9);
    if (k > 0.45) ringFx(x, z, col, 0.45, 3 + 4 * k, 0.75);
    emit(x, Math.max(BALL_R, y), z, 0, 0, 0, WHITE, 0.16 + 0.06 * k, 1.4 + 1.4 * k, 0, 0);
    stars(x, Math.max(BALL_R, y), z, k, (crowd() ? 3 : 4) + Math.floor(k * 4));
    if (k >= 0.75 && n <= 16) comic(x, BALL_R * 4.2, z, 'bonk', k > 0.9 ? '#F2364B' : '#FFC93C');
  }
  function splash(x, z, k, sound) {
    k = Math.min(1, Math.max(0, k));
    const wy = WATER_Y + 0.05, cn = (crowd() ? 12 : 18) + Math.floor(k * (crowd() ? 10 : 18));
    for (let i = 0; i < cn; i++) {
      const a = (Math.PI * 2 * (i + rnd(0, 0.6))) / cn, up = rnd(2.4, 3.4) + 3.4 * k, out = rnd(1, 1.8) + 1.8 * k;
      emit(x + Math.cos(a) * (0.25 + 0.3 * k), wy, z + Math.sin(a) * (0.25 + 0.3 * k), Math.cos(a) * out, up, Math.sin(a) * out, WATER_C, (2 * up) / 13, 0.17 + 0.1 * k, 13, 2);
    }
    ringFx(x, z, hex('F2FBFF'), 0.5 + 0.3 * k, 1.8 + 1.8 * k, 0.7, wy + 0.02);
    for (let i = 0; i < (crowd() ? 2 : 4); i++) emit(x + rnd(-0.3, 0.3), wy + 0.3, z + rnd(-0.3, 0.3), rnd(-0.4, 0.4), rnd(0.4, 1.0), rnd(-0.4, 0.4), hex('EEF9FF'), 0.9, 1.0 + k, -0.2, 3);
    ripples.push({ x, z, t: clock, amp: 0.35 + 0.9 * k });
    if (ripples.length > 8) ripples.shift();
    void sound;
  }
  function puff(x, y, z, size, count, col = hex('F2FBFF')) {
    for (let i = 0; i < count; i++) emit(x + rnd(-0.2, 0.2), y + rnd(0, 0.2), z + rnd(-0.2, 0.2), rnd(-0.6, 0.6), rnd(0.2, 0.9), rnd(-0.6, 0.6), col, rnd(0.5, 0.9), size * rnd(0.6, 1), -0.1, 3, 1.5);
  }
  function comic(x, y, z, kind, color) {
    pops.push({ x, y, z, kind, color, age: 0 });
    if (pops.length > 3) pops.shift();
  }

  function onEvent(e) {
    const b = balls.get(e.p);
    switch (e.k) {
      case 'hit': {
        if (!b) break;
        let o = null, best = 9;
        for (const x of balls.values()) {
          if (x === b || x.out || !(x.s === 0 || x.s === 1 || x.s === 4)) continue;
          const d2 = (x.x - b.x) ** 2 + (x.y - b.y) ** 2 + (x.z - b.z) ** 2;
          if (d2 < best) { best = d2; o = x; }
        }
        const speed = Math.hypot(b.vx, b.vz);
        let hk = Math.min(1, Math.max(0, (speed - 4) / 8));
        if (o && o.s === 1) hk = Math.max(hk, o.power);
        const cx = o ? (b.x + o.x) / 2 : b.x, cy = o ? (b.y + o.y) / 2 : b.y, cz = o ? (b.z + o.z) / 2 : b.z;
        bump(cx, cy, cz, hk, colorsOf(o ? o.id : b.id).a);
        b.glow = 1;
        if (speed > 8.5) shake = Math.max(shake, 0.5 + 0.5 * hk);
        break;
      }
      case 'dash': {
        if (!b) break;
        const pw = Math.min(1, Math.max(b.peak, b.charge, 0.15));
        b.power = pw; b.peak = 0; b.glow = Math.max(b.glow, 0.6 + 0.4 * pw);
        const col = colorsOf(b.id).a;
        ringFx(b.x, b.z, col, 0.3 + 0.2 * pw, 2.4 + 3.2 * pw, 0.85);
        if (pw > 0.5) ringFx(b.x, b.z, WHITE, 0.4, 1.8 + 3.5 * pw, 0.7);
        break;
      }
      case 'pop': {
        if (!b) break;
        const apex = e.v ?? 0.1;
        b.popApex = apex;
        ringFx(b.x, b.z, WHITE, 0.25, 1.6 + 1.5 * Math.min(apex, 1), 0.45 + 0.3 * Math.min(apex, 1));
        if (apex >= POP_BIG) puff(b.x, 0.15, b.z, 0.6 + 0.5 * Math.min(apex, 1), crowd() ? 3 : 6);
        break;
      }
      case 'land': {
        if (!b) break;
        const sp = e.v ?? 1, k = Math.min(1, Math.max(0, sp / 6));
        b.squashA = Math.min(0.34, 0.06 + 0.3 * k); b.squashT = 0;
        if (sp > 2.2) { ringFx(b.x, b.z, WHITE, 0.3, 2 + 2 * k, 0.6); puff(b.x, 0.12, b.z, 0.5 + 0.5 * k, crowd() ? 2 : 4); }
        b.popApex = 0; b.whee = false;
        break;
      }
      case 'fell': if (b) b.fellAt = clock; break;
      case 'spawn': if (b) { b.floating = false; b.splashed = false; b.whee = false; b.seen = false; b.out = false; } break;
      case 'end': if (endAt < 0) endAt = clock; break;
      default: break;
    }
  }

  // ---- feed
  let views = 0;
  function feed(m) {
    const v = parseBumperView(m);
    if (!v) return;
    if (v.k == null) v.k = stream.newest ? stream.newest.k + 4 : 0;
    const restarted = stream.newest && v.k < stream.newest.k - 120;
    if (!built || restarted || (v.r0 != null && r0 != null && Math.abs(v.r0 - r0) > 0.01) || (v.pr != null && v.pr !== practice)) {
      if (built) reset();
      if (!built && v.r0 == null && opts.needFull) return;
      build(v);
    }
    if (!stream.push(v, performance.now())) return;
    events.add(v.ev);
    views++;
  }
  function reset() {
    stream.reset(); events.reset(); balls.clear(); shards = []; ripples = []; rings = []; parts = []; pops = []; endAt = -1; winners = null;
    for (const k of ['shore', 'propsLight', 'bulbs', 'ice', 'water']) if (meshes[k]) { gl.deleteBuffer(meshes[k].ib); meshes[k] = null; }
    if (scenery && scenery.bake) scenery.bake.destroy();
    scenery = null; built = false;
  }

  // ---- matrices
  const VP = new Float32Array(16), V = new Float32Array(16), PR = new Float32Array(16), M = new Float32Array(16), MR = new Float32Array(16), I4 = mIdent();
  const planes = new Float32Array(24);
  let cam = [0, 20, 30], camAt = [0, 0, 0], camRight = [1, 0, 0], camUp = [0, 1, 0], fovY = 35 * DEG, shake = 0;
  const sun = (() => { const s = look.sun.dir, l = Math.hypot(...s); return [s[0] / l, s[1] / l, s[2] / l]; })();
  const FOGC = hex(look.fog.color), SKY_TOP = hex(look.sky.top), SKY_HOR = hex(look.sky.horizon), SUN_C = hex(look.sun.color);
  let fogR = [60, 160];

  function project(x, y, z) {
    const cx = VP[0] * x + VP[4] * y + VP[8] * z + VP[12], cy = VP[1] * x + VP[5] * y + VP[9] * z + VP[13], cw = VP[3] * x + VP[7] * y + VP[11] * z + VP[15];
    if (cw <= 0.05) return null;
    return [((cx / cw) * 0.5 + 0.5) * cssW, (1 - ((cy / cw) * 0.5 + 0.5)) * cssH, cw];
  }

  // ---- frame
  let clock = 0, lastT = 0, raf = 0, frames = 0, fpsT = 0, fps = 0, hidden = false;
  const onVis = () => { hidden = document.visibilityState === 'hidden'; };
  document.addEventListener('visibilitychange', onVis);
  function loop(now) {
    raf = requestAnimationFrame(loop);
    if (hidden || lost || destroyed) return;
    const dt = lastT ? Math.min(0.1, (now - lastT) / 1000) : 1 / 60;
    lastT = now;
    frame(now, dt);
  }
  function frame(now, dt) {
    clock += dt;
    frames++; fpsT += dt; if (fpsT >= 1) { fps = frames / fpsT; frames = 0; fpsT = 0; }
    resize();
    if (!W || !H) return;
    gl.viewport(0, 0, W, H);
    gl.clearColor(FOGC[0], FOGC[1], FOGC[2], 1);
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
    const rink = built ? stream.at(now) : null;
    if (rink) for (const e of events.take(rink.k)) onEvent(e);
    const radius = rink ? rink.r : r0 ?? 8;
    if (rink) rateSm += (rink.rate - rateSm) * (1 - Math.exp(-2 * dt));
    // balls: interpolated state + view-side extras
    const list = [];
    if (rink) for (let s of rink.balls) {
      if (predictHook && s.id === ownId) { const o = predictHook.own(now, s); if (o) s = { ...s, ...o }; }
      const b = ballOf(s.id);
      updateBall(b, s, dt, radius);
      list.push(b);
    }
    for (const b of balls.values()) if (b.floating) updateFloat(b, dt);
    // camera (the TV's), the finale on the winners
    if (endAt < 0 && rink && !practice && n >= 2 && rink.al <= 1 && rink.ko.length >= n - 1) endAt = clock;
    if (endAt >= 0 && !winners) winners = list.filter((b) => !b.out && (b.s === 0 || b.s === 1 || b.s === 4));
    const cs = bumperCamera(camSt, list.filter((b) => !b.out), radius, dt, !camSt.cen, winners, endAt >= 0 ? clock - endAt : 0, zoom);
    shake = Math.max(0, shake - dt * 2.5);
    const sh = shake * 0.06 * cs.dist;
    cam = [cs.eye[0] + Math.sin(clock * 47) * sh * 0.3, cs.eye[1] + Math.sin(clock * 53) * sh * 0.2, cs.eye[2]];
    camAt = cs.at;
    const aspect = W / H;
    // the TV's 35 degree vertical field on 16:9 and wider screens; narrower ones (an upright phone) keep the TV's horizontal field instead
    fovY = Math.min(100 * DEG, Math.max(35 * DEG, 2 * Math.atan(Math.tan(TV_HFOV / 2) / aspect)));
    mPersp(PR, fovY, aspect, 0.4, 600);
    mLookAt(V, cam, camAt, [0, 1, 0]);
    mMul(VP, PR, V);
    frustumPlanes(VP, planes);
    camRight = [V[0], V[4], V[8]]; camUp = [V[1], V[5], V[9]];
    fogR = [cs.dist * 2.0, cs.dist * 5.0];
    // the glb models' light as Pop's (a bright snowy sky and ground for the ambient term)
    const gframe = { VP, cam, sun, sunCol: SUN_C.slice(0, 3), sky: FOGC.slice(0, 3), ground: hex('EAF4FF').slice(0, 3).map((v) => v * 0.85), amb: look.ambient, fog: FOGC.slice(0, 3), fogR };
    if (full) full.frame(gframe, dt, clock);
    if (full) full.resetStats();
    seen.draws = 0;

    drawSky();
    if (built) {
      drawWater(radius);
      drawShore();
      drawIce(radius, rink);
      drawPosts(radius, dt);
      updateShards(dt, radius);
      drawShards();
      if (!dbg.includes('ground')) drawGround(list);
      if (!dbg.includes('avatars')) drawAvatars(list);
      if (!dbg.includes('shells')) drawShells(list);
      drawAuras(list, dt);
      drawRings(dt);
      drawParticles(dt, radius);
    }
    drawOverlay(list, dt);
  }
  const dbg = String(opts.debug || '');

  function updateBall(b, s, dt, radius) {
    const prevS = b.s;
    if (s.s === 3) {
      if (!b.out) {
        b.out = true;
        if (!b.splashed && prevS === 2 && b.seen && !b.floating) startFloat(b, b.x, b.z, 5);
      }
      b.s = 3;
      return;
    }
    if (b.out && s.s !== 3) { b.out = false; b.floating = false; b.splashed = false; b.seen = false; }
    if (b.floating && (s.s === 0 || s.s === 1 || s.s === 4)) b.floating = false;
    if (b.floating) { b.s = s.s; return; }
    b.s = s.s; b.d = s.d; b.vx = s.vx; b.vz = s.vz;
    if (!b.seen) { b.seen = true; b.fade = 0; puff(s.x, s.y, s.z, 1.2, 8); }
    b.lastY = b.y;
    b.x = s.x; b.y = s.y; b.z = s.z;
    b.fade = Math.min(1, b.fade + dt * 4);
    // charge: smoothed toward the sim's (rises over ~1 s, drops at once on release); the peak is the released power
    const tgt = s.s < 2 ? s.c : 0;
    b.charge += Math.sign(tgt - b.charge) * Math.min(Math.abs(tgt - b.charge), dt * (tgt < b.charge ? 12 : 5));
    if (tgt > b.peak) b.peak = tgt;
    b.chargeTarget = tgt;
    // spin from the roll (w = up x v / R); airborne keeps its spin
    if (s.s === 0 || s.s === 1) { b.w = [s.vz / BALL_R, 0, -s.vx / BALL_R]; }
    const wl = Math.hypot(b.w[0], b.w[1], b.w[2]);
    if (wl > 0.01) b.q = qNorm(qMul(qAxis(b.w[0] / wl, b.w[1] / wl, b.w[2] / wl, wl * dt), b.q));
    const sp = Math.hypot(s.vx, s.vz);
    if (endAt >= 0 && winners && winners.includes(b)) b.yaw = turnTo(b.yaw, Math.atan2(cam[0] - b.x, -(cam[2] - b.z)), dt, 6);
    else if (sp > 0.6 && (s.s === 0 || s.s === 1)) b.yaw = turnTo(b.yaw, Math.atan2(s.vx, -s.vz), dt, 12);
    if (b.squashA > 0) { b.squashT += dt; if (b.squashT > 0.8) b.squashA = 0; }
    if (b.glow > 0) b.glow = Math.max(0, b.glow - dt * 3);
    // the dash trail
    if (s.s === 1 && sp > 1) {
      const bx = -s.vx / sp, bz = -s.vz / sp, pw = b.power, tc = colorsOf(b.id).b;
      const nn = 1 + (pw > 0.6 && !crowd() ? 1 : 0);
      for (let k = 0; k < nn; k++) emit(b.x + bx * (0.5 + 0.4 * k) + rnd(-0.3, 0.3), b.y + rnd(-0.3, 0.3), b.z + bz * (0.5 + 0.4 * k) + rnd(-0.3, 0.3), bx * (1.2 + 1.5 * pw), 0, bz * (1.2 + 1.5 * pw), tc, 0.25 + 0.3 * pw, 0.12 + 0.12 * pw, 0, 0);
      if (Math.random() < 0.2 + 0.4 * pw) emit(b.x + bx * 0.4, b.y, b.z + bz * 0.4, bx * 2, 1.5, bz * 2, GOLD, 0.35 + 0.3 * pw, 0.16 + 0.12 * pw, 4, 1);
      b.glow = Math.max(b.glow, 0.3 + 0.4 * pw);
    }
    if (s.s === 4 && b.popApex >= POP_BIG && Math.random() < dt * (crowd() ? 10 : 20)) emit(b.x + rnd(-0.35, 0.35), b.y + rnd(-0.35, 0.35), b.z + rnd(-0.35, 0.35), 0, -0.5, 0, colorsOf(b.id).b, 0.35, 0.12, 0, 0);
    // launched over the rim: WHEE! once per flight
    if (s.s === 4 && Math.hypot(b.x, b.z) > radius + 0.05 && !b.whee) { b.whee = true; comic(b.x, b.y + BALL_R * 3.8, b.z, 'whee', '#' + 'FFE59A'); }
    // falling: into the lake (splash + float) or onto the shore
    if (s.s === 2 && !b.splashed) {
      const d = Math.hypot(b.x, b.z);
      if (d > lakeRadius(r0) + 0.2 && b.y <= shoreHeight(r0, d) + BALL_R) { b.splashed = true; startShore(b); }
      else if (b.y < WATER_Y + 0.2) {
        b.splashed = true;
        const vy = dt > 0 ? Math.max(0, (b.lastY - b.y) / dt) : 5;
        splash(b.x, b.z, Math.min(1, Math.max(0.3, (vy - 2.5) / 6)), true);
        startFloat(b, b.x, b.z, vy);
      }
    }
  }
  const turnTo = (a, goal, dt, rate) => { let d = goal - a; d = Math.atan2(Math.sin(d), Math.cos(d)); return a + d * (1 - Math.exp(-rate * dt)); };
  function startFloat(b, x, z, fallSpeed) {
    const d = Math.hypot(x, z) || 1;
    b.floating = true; b.splashed = true;
    b.float = { t: 0, y: WATER_Y + 0.05, vy: -Math.min(9, Math.max(2, fallSpeed)) * 0.6, x, z, vx: (x / d) * rnd(0.35, 0.6) + b.vx * 0.15, vz: (z / d) * rnd(0.35, 0.6) + b.vz * 0.15, spin: rnd(-0.6, 0.6), wake: 0, shore: false };
  }
  function startShore(b) {
    const d = Math.hypot(b.x, b.z);
    puff(b.x, shoreHeight(r0, d) + 0.15, b.z, 1.2, crowd() ? 4 : 7, [1, 1, 1, 1]);
    b.floating = true;
    b.float = { t: 0, y: shoreHeight(r0, d) + BALL_R, vy: 1.5, x: b.x, z: b.z, vx: b.vx * 0.3, vz: b.vz * 0.3, spin: rnd(-0.4, 0.4), wake: 0, shore: true };
  }
  function updateFloat(b, dt) {
    const f = b.float;
    f.t += dt;
    if (f.shore) {
      f.vy -= 9.8 * dt; f.y += f.vy * dt;
      const g = shoreHeight(r0, Math.hypot(f.x, f.z)) + BALL_R;
      if (f.y < g) { f.y = g; f.vy = f.vy < -1.2 ? -f.vy * 0.35 : 0; }
      f.vx *= 1 - 1.6 * dt; f.vz *= 1 - 1.6 * dt;
    } else {
      const rest = WATER_Y + BALL_R * 0.45;
      f.vy += (-38 * (f.y - rest) - 4.2 * f.vy) * dt; f.y = Math.max(WATER_Y - BALL_R * 0.85, f.y + f.vy * dt);
      f.vx *= 1 - 0.12 * dt; f.vz *= 1 - 0.12 * dt;
      if ((f.wake -= dt) <= 0 && f.t < 6) { f.wake = 0.7 + Math.random() * 0.3; ripples.push({ x: f.x, z: f.z, t: clock, amp: f.t < 1.2 ? 0.3 : 0.14 }); if (ripples.length > 8) ripples.shift(); }
    }
    f.x += f.vx * dt; f.z += f.vz * dt;
    b.x = f.x; b.z = f.z; b.y = f.y + (f.shore ? 0 : 0.04 * Math.sin(f.t * 2.3));
    b.yaw += f.spin * dt * 0.5;
    b.q = qNorm(qMul(qAxis(0, 1, 0, f.spin * dt), b.q));
    b.floatFade = Math.min(1, Math.max(0, ((f.shore ? 8 : 7.5) - f.t) / 1.2));
    if (b.floatFade <= 0) { b.floating = false; b.gone = true; }
  }

  // ---- passes
  function useToon(tint = [1, 1, 1], alpha = 1, emit = 0) {
    const u = P.toon.u;
    gl.useProgram(P.toon.p);
    gl.uniformMatrix4fv(u.uVP, false, VP);
    gl.uniform3f(u.uSun, sun[0], sun[1], sun[2]);
    gl.uniform3f(u.uFog, FOGC[0], FOGC[1], FOGC[2]); gl.uniform2f(u.uFogR, fogR[0], fogR[1]); gl.uniform3f(u.uCam, cam[0], cam[1], cam[2]);
    gl.uniform3f(u.uTint, tint[0], tint[1], tint[2]); gl.uniform1f(u.uAlpha, alpha); gl.uniform1f(u.uEmit, emit); gl.uniform1f(u.uTime, clock);
    gl.uniform1f(u.uSnowOn, snowTex ? 1 : 0); gl.uniform1f(u.uSnowTile, look.snow.tile); gl.uniform1f(u.uSnowK, look.snow.strength);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, snowTex ? snowTex.tex : null); gl.uniform1i(u.tSnow, 0);
    return u;
  }
  const model = (u, m) => gl.uniformMatrix4fv(u.uModel, false, m);
  function drawSky() {
    const inv = mInvert(new Float32Array(16), VP);
    if (!inv) return;
    gl.disable(gl.DEPTH_TEST);
    gl.useProgram(P.sky.p);
    const u = P.sky.u;
    gl.uniformMatrix4fv(u.uInv, false, inv);
    gl.uniform3f(u.uTop, SKY_TOP[0], SKY_TOP[1], SKY_TOP[2]); gl.uniform3f(u.uHor, SKY_HOR[0], SKY_HOR[1], SKY_HOR[2]);
    gl.uniform3f(u.uSun, sun[0], sun[1], sun[2]); gl.uniform3f(u.uSunC, SUN_C[0], SUN_C[1], SUN_C[2]);
    attrOnly(skyBuf, 0, 3);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    gl.enable(gl.DEPTH_TEST);
  }
  function drawWater(radius) {
    gl.useProgram(P.water.p);
    const u = P.water.u;
    gl.uniformMatrix4fv(u.uVP, false, VP);
    gl.uniform3f(u.uFog, FOGC[0], FOGC[1], FOGC[2]); gl.uniform2f(u.uFogR, fogR[0], fogR[1]); gl.uniform3f(u.uCam, cam[0], cam[1], cam[2]);
    gl.uniform1f(u.uHole, radius); gl.uniform1f(u.uTime, clock);
    const wn = hex(look.water.near), wf = hex(look.water.far);
    gl.uniform3f(u.uNear, wn[0], wn[1], wn[2]); gl.uniform3f(u.uFar, wf[0], wf[1], wf[2]); gl.uniform3f(u.uSun, sun[0], sun[1], sun[2]);
    const rp = new Float32Array(32);
    ripples.forEach((r, i) => { if (i < 8) rp.set([r.x, r.z, r.t, r.amp], i * 4); });
    gl.uniform4fv(u.uRip, rp);
    draw(meshes.water);
  }
  function drawShore() {
    const u = useToon();
    model(u, I4);
    draw(meshes.shore);
    gl.uniform1f(u.uSnowOn, 0);
    const kit = scenery && scenery.ready;
    if (!kit) draw(meshes.propsLight);
    draw(meshes.bulbs);
    if (kit) {
      const r = full.renderer, prog = gl.getParameter(gl.CURRENT_PROGRAM);
      r.begin();
      scenery.bake.draw(r, { planes, cam, maxDist: fogR[1] + 20 });
      r.end(prog);
      enabled = new Set([0, 1, 2, 3, 4, 5, 6, 7]);
    }
  }
  function drawIce(radius, rink) {
    // the side wall (scaled to the rim), then the sheet
    const u = useToon();
    mTRS(M, [0, 0, 0], [0, 0, 0, 1], [radius, 1, radius]);
    model(u, M);
    if (radius > 0.05) draw(meshes.wall);
    gl.useProgram(P.ice.p);
    const v = P.ice.u;
    gl.uniformMatrix4fv(v.uVP, false, VP);
    gl.uniform3f(v.uFog, FOGC[0], FOGC[1], FOGC[2]); gl.uniform2f(v.uFogR, fogR[0], fogR[1]); gl.uniform3f(v.uCam, cam[0], cam[1], cam[2]);
    gl.uniform3f(v.uSun, sun[0], sun[1], sun[2]);
    const next = Math.max(0.2, radius - Math.min(1.4, Math.max(0.4, rateSm * 4)));
    gl.uniform1f(v.uR, radius); gl.uniform1f(v.uNext, rateSm > 0.01 ? next : radius + 1); gl.uniform1f(v.uR0, r0); gl.uniform1f(v.uTime, clock);
    const ia = hex(look.ice.a), ib = hex(look.ice.b);
    gl.uniform3f(v.uIceA, ia[0], ia[1], ia[2]); gl.uniform3f(v.uIceB, ib[0], ib[1], ib[2]);
    gl.uniform1f(v.uTexOn, iceTex ? 1 : 0); gl.uniform1f(v.uTexK, look.ice.strength); gl.uniform1f(v.uTile, look.ice.tile);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, iceTex ? iceTex.tex : null); gl.uniform1i(v.tIce, 0);
    if (radius > 0.02) draw(meshes.ice);
    void rink;
    // a band broke away: shards and the posts on it may go
    if (lastStepR < 0) lastStepR = radius;
    if (lastStepR - radius >= SHARD_STEP) { spawnShards(lastStepR); posts.crumble(radius); lastStepR = radius; }
    else if (radius > lastStepR) lastStepR = radius;
  }
  function drawPosts(radius, dt) {
    const { posts: list } = posts.step(radius, rateSm, dt);
    const glbPost = props && props.ready;
    let u = glbPost ? null : useToon();
    const r = glbPost ? full.renderer : null, prog = glbPost ? gl.getParameter(gl.CURRENT_PROGRAM) : null;
    if (glbPost) r.begin();
    for (const p of list) {
      if (p.splash) splash(p.x, p.z, 0.3, false);
      if (!sphereVis(p.x, p.y + 0.4, p.z, 1)) continue;
      // tip outward: about the tangent; ride the rim
      const ox = Math.cos(p.a), oz = Math.sin(p.a), tangent = [Math.sin(p.a), 0, -Math.cos(p.a)];
      const q = qAxis(tangent[0], tangent[1], tangent[2], -p.tip);
      const s = Math.max(0.001, p.sink);
      mTRS(M, [p.x, p.y, p.z], q, s);
      if (glbPost) r.draw(props.model, M, { hide: props.hide });
      else { model(u, M); draw(meshes.post); }
      void ox; void oz;
    }
    if (glbPost) { r.end(prog); enabled = new Set([0, 1, 2, 3, 4, 5, 6, 7]); }
  }
  const sphereVis = (x, y, z, rr) => { for (let i = 0; i < 24; i += 4) if (planes[i] * x + planes[i + 1] * y + planes[i + 2] * z + planes[i + 3] < -rr) return false; return true; };
  function spawnShards(r) {
    const cnt = Math.min(44, Math.max(6, Math.floor((Math.PI * 2 * r) / 1.3))), off = rnd(0, Math.PI * 2);
    for (let k = 0; k < cnt && shards.length < 160; k++) {
      const a = off + (Math.PI * 2 * k) / cnt + rnd(-0.08, 0.08), dx = Math.cos(a), dz = Math.sin(a);
      shards.push({ x: dx * (r - 0.15), y: -0.1, z: dz * (r - 0.15), vx: dx * rnd(0.6, 1.6), vy: rnd(1.2, 3), vz: dz * rnd(0.6, 1.6), ax: [rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)], ang: 0, spin: rnd(-5, 5), s: rnd(0.7, 1.4), fl: false, ft: 0 });
    }
  }
  function updateShards(dt) {
    for (const s of shards) {
      if (s.fl) { s.ft += dt; s.x += s.vx * dt; s.z += s.vz * dt; continue; }
      s.vy -= 11 * dt; s.x += s.vx * dt; s.y += s.vy * dt; s.z += s.vz * dt; s.ang += s.spin * dt;
      if (s.y < WATER_Y) {
        s.fl = true; s.ft = 0; const d = Math.hypot(s.x, s.z) || 1; s.vx = (s.x / d) * rnd(0.15, 0.35); s.vz = (s.z / d) * rnd(0.15, 0.35);
        if (Math.random() < 0.25) splash(s.x, s.z, 0.12, false);
        else for (let q = 0; q < 2; q++) emit(s.x, WATER_Y + 0.05, s.z, rnd(-0.8, 0.8), rnd(1.5, 2.5), rnd(-0.8, 0.8), hex('DDF3FF'), 0.35, 0.1, 12, 2);
      }
    }
    shards = shards.filter((s) => !s.fl || s.ft < 3.2);
  }
  function drawShards() {
    if (!shards.length) return;
    const u = useToon([1, 1, 1], 1, 0.15);
    for (const s of shards) {
      const l = Math.hypot(...s.ax) || 1, melt = s.fl ? Math.max(0.001, 1 - s.ft / 3.2) : 1;
      const q = qAxis(s.ax[0] / l, s.ax[1] / l, s.ax[2] / l, s.fl ? s.ang * 0.2 : s.ang);
      mTRS(M, [s.x, s.fl ? WATER_Y + 0.04 + 0.04 * Math.sin(s.ft * 3) : s.y, s.z], q, s.fl ? [s.s * melt, s.s * 0.5 * melt, s.s * melt] : s.s);
      model(u, M);
      draw(meshes.shard);
    }
  }
  function drawGround(list) {
    gl.useProgram(P.quad.p);
    const u = P.quad.u;
    gl.uniformMatrix4fv(u.uVP, false, VP); gl.uniform1f(u.uViewH, H); gl.uniform1f(u.uTime, clock);
    attrOnly(quadBuf, 0, 3);
    gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    gl.enable(gl.POLYGON_OFFSET_FILL); gl.polygonOffset(-1, -2);
    for (const b of list) {
      if (b.out || b.floating || !(b.s === 0 || b.s === 1 || b.s === 4)) continue;
      const overWater = Math.hypot(b.x, b.z) > stream.last.r + 0.05;
      const gy = overWater ? WATER_Y + 0.04 : 0.03, h = Math.max(0, b.y - BALL_R), hk = Math.min(1, h / 3);
      gl.uniform1f(u.uMode, 0); gl.uniform3f(u.uAt, b.x, gy, b.z); gl.uniform1f(u.uSize, 1.5 * (1 - 0.55 * Math.sqrt(hk)));
      gl.uniform4f(u.uColor, INK[0], INK[1], INK[2], look.shadow * (1 - 0.7 * hk));
      gl.drawArrays(gl.TRIANGLES, 0, 6);
      let pulse = b.d >= 1 ? 1.75 + 0.06 * Math.sin(clock * 6 + b.id) : 1.3 + 0.35 * b.d;
      if (b.charge > 0.04) pulse += b.charge * (0.6 + 0.25 * Math.sin(b.fullT));
      pulse *= 1 - 0.35 * hk;
      const c = colorsOf(b.id).a;
      gl.uniform1f(u.uMode, 1); gl.uniform3f(u.uAt, b.x, gy + 0.01, b.z); gl.uniform1f(u.uSize, pulse);
      gl.uniform4f(u.uColor, c[0], c[1], c[2], 1);
      gl.drawArrays(gl.TRIANGLES, 0, 6);
      seen.draws += 2;
    }
    gl.disable(gl.POLYGON_OFFSET_FILL);
    gl.depthMask(true); gl.disable(gl.BLEND);
  }
  function ballMatrix(b, out) {
    let sq = 0;
    if (b.squashA > 0) sq = b.squashA * Math.exp(-7 * b.squashT) * Math.cos(20 * b.squashT);
    const sy = 1 - sq, sxz = 1 + 0.5 * sq, base = (0.6 + 0.4 * easeOutBack(b.fade)) * (b.floating ? b.floatFade ?? 1 : 1);
    return { sy, sxz, base, y: b.y - (1 - sy) * BALL_R * base };
  }
  const easeOutBack = (t) => { const c1 = 1.70158, c3 = c1 + 1; return 1 + c3 * (t - 1) ** 3 + c1 * (t - 1) ** 2; };
  function drawAvatars(list) {
    const all = [...list.filter((b) => !b.out && b.s !== 3), ...[...balls.values()].filter((b) => b.floating && !b.gone)];
    let blobU = null;
    for (const b of all) {
      const bm = ballMatrix(b);
      // rivals' avatars are a few dozen pixels tall: in a big field they take the decimated LODs (~54 KB each instead of ~150 KB), your own stays full
      const own = b.id === ownId;
      const seat = { x: b.x, y: bm.y - (BALL_R - 0.07) * bm.base, z: b.z, low: !own && n > 8, own };
      if (!sphereVis(b.x, b.y, b.z, 1.2)) continue;
      if (full && full.avatar(avatarOf(b.id), seat, b.yaw, 0, 0)) { enabled = new Set([0, 1, 2, 3, 4, 5, 6, 7]); continue; }
      if (!blobU) blobU = useToon();
      const c = colorsOf(b.id);
      gl.uniform3f(blobU.uTint, c.b[0], c.b[1], c.b[2]);
      mTRS(M, [seat.x, seat.y, seat.z], qAxis(0, 1, 0, -b.yaw), 0.95 * bm.base);
      model(blobU, M);
      draw(meshes.blob);
    }
  }
  function drawShells(list) {
    const all = [...list.filter((b) => !b.out && b.s !== 3), ...[...balls.values()].filter((b) => b.floating && !b.gone)];
    all.sort((a, b) => ((b.x - cam[0]) ** 2 + (b.y - cam[1]) ** 2 + (b.z - cam[2]) ** 2) - ((a.x - cam[0]) ** 2 + (a.y - cam[1]) ** 2 + (a.z - cam[2]) ** 2));
    gl.useProgram(P.ball.p);
    const u = P.ball.u;
    gl.uniformMatrix4fv(u.uVP, false, VP); gl.uniform3f(u.uCam, cam[0], cam[1], cam[2]); gl.uniform3f(u.uSun, sun[0], sun[1], sun[2]);
    gl.uniform3f(u.uTop, SKY_TOP[0], SKY_TOP[1], SKY_TOP[2]); gl.uniform3f(u.uHor, SKY_HOR[0], SKY_HOR[1], SKY_HOR[2]);
    gl.uniform1f(u.uViewH, H); gl.uniform1f(u.uRefl, textured ? look.ball.reflect : 0); gl.uniform1f(u.uRimL, level === 'light' ? 0 : look.ball.rimLight);
    gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    for (const b of all) {
      if (!sphereVis(b.x, b.y, b.z, 1)) continue;
      const bm = ballMatrix(b), c = colorsOf(b.id);
      // world = T(pos) * S(squash, in world axes) * R(spin)
      mTRS(M, [b.x, bm.y, b.z], [0, 0, 0, 1], [bm.sxz * bm.base, bm.sy * bm.base, bm.sxz * bm.base]);
      mMul(M, M, mTRS(MR, [0, 0, 0], b.q, 1));
      gl.uniformMatrix4fv(u.uModel, false, M);
      gl.uniform3f(u.uColor, c.a[0], c.a[1], c.a[2]); gl.uniform3f(u.uColor2, c.b[0], c.b[1], c.b[2]); gl.uniform1f(u.uPattern, c.tone);
      gl.uniform1f(u.uGlow, b.glow); gl.uniform1f(u.uFade, b.floating ? b.floatFade ?? 1 : 1);
      bind(meshes.ball);
      // back faces first, then the front (the far side of the shell shows faintly through); Geo.sphere winds clockwise seen from outside
      gl.frontFace(gl.CW);
      gl.enable(gl.CULL_FACE); gl.cullFace(gl.FRONT); gl.drawElements(gl.TRIANGLES, meshes.ball.count, meshes.ball.type, 0);
      gl.cullFace(gl.BACK); gl.drawElements(gl.TRIANGLES, meshes.ball.count, meshes.ball.type, 0);
      gl.disable(gl.CULL_FACE); gl.frontFace(gl.CCW);
      seen.draws += 2;
    }
    gl.depthMask(true); gl.disable(gl.BLEND);
  }
  function drawAuras(list, dt) {
    gl.useProgram(P.quad.p);
    const u = P.quad.u;
    gl.uniformMatrix4fv(u.uVP, false, VP); gl.uniform1f(u.uTime, clock); gl.uniform1f(u.uViewH, H);
    gl.uniform3f(u.uRight, camRight[0], camRight[1], camRight[2]); gl.uniform3f(u.uUp, camUp[0], camUp[1], camUp[2]);
    attrOnly(quadBuf, 0, 3);
    gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false); gl.disable(gl.DEPTH_TEST);
    gl.uniform1f(u.uMode, 2);
    for (const b of list) {
      const charging = b.charge > 0.04 && b.s === 0 && !b.out;
      if (!charging) { if (b.charge <= 0.04) b.full = false; continue; }
      const ch = b.charge, col = colorsOf(b.id).a;
      if (ch >= 0.97 && !b.full) {
        b.full = true;
        for (let k = 0; k < (crowd() ? 5 : 9); k++) { const a = rnd(0, Math.PI * 2), up = rnd(0, 1); emit(b.x + Math.cos(a) * BALL_R, b.y + up * BALL_R, b.z + Math.sin(a) * BALL_R, Math.cos(a) * 2, up * 2, Math.sin(a) * 2, colorsOf(b.id).b, 0.4, 0.18, 0, 0); }
        emit(b.x, b.y + BALL_R + 0.3, b.z, 0, 1.2, 0, GOLD, 0.5, 0.45, 0, 1);
      }
      b.fullT += dt * (3 + 11 * ch * ch);
      const pulse = 0.5 + 0.5 * Math.sin(b.fullT);
      const size = BALL_R * 2 * (1.15 + 0.75 * ch + 0.12 * pulse * (0.4 + ch)), a = (0.35 + 0.55 * ch) * (0.75 + 0.25 * pulse);
      gl.uniform3f(u.uAt, b.x, b.y, b.z); gl.uniform1f(u.uSize, size);
      gl.uniform4f(u.uColor, Math.min(1, col[0] * 1.15), Math.min(1, col[1] * 1.15), Math.min(1, col[2] * 1.15), a);
      gl.drawArrays(gl.TRIANGLES, 0, 6);
      b.glow = Math.max(b.glow, 0.25 + 0.5 * ch * pulse);
      if (!crowd() && Math.random() < dt * (4 + 14 * ch)) { const a2 = rnd(0, Math.PI * 2), up = rnd(0, 0.6); const dx = Math.cos(a2), dz = Math.sin(a2); emit(b.x + dx * BALL_R * 2.2, b.y + up * BALL_R * 2.2, b.z + dz * BALL_R * 2.2, -dx * 2.2, -up * 2.2, -dz * 2.2, colorsOf(b.id).b, 0.35, 0.1, 0, 0); }
    }
    gl.enable(gl.DEPTH_TEST); gl.depthMask(true); gl.disable(gl.BLEND);
  }
  function drawRings(dt) {
    if (!rings.length) return;
    gl.useProgram(P.quad.p);
    const u = P.quad.u;
    gl.uniformMatrix4fv(u.uVP, false, VP); gl.uniform1f(u.uMode, 3);
    attrOnly(quadBuf, 0, 3);
    gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    gl.enable(gl.POLYGON_OFFSET_FILL); gl.polygonOffset(-2, -4);
    for (const r of rings) {
      r.age += dt;
      const k = Math.min(1, r.age / r.life);
      gl.uniform3f(u.uAt, r.x, r.y, r.z); gl.uniform1f(u.uSize, r.size * (0.25 + 0.75 * (1 - (1 - k) * (1 - k))) * 2); gl.uniform1f(u.uK, k);
      gl.uniform4f(u.uColor, r.col[0], r.col[1], r.col[2], r.alpha);
      gl.drawArrays(gl.TRIANGLES, 0, 6);
    }
    rings = rings.filter((r) => r.age < r.life);
    gl.disable(gl.POLYGON_OFFSET_FILL); gl.depthMask(true); gl.disable(gl.BLEND);
  }
  let snowAcc = 0;
  function drawParticles(dt, radius) {
    // the TV's light snowfall over the rink
    snowAcc += dt * (level === 'light' || level === 'low' ? 14 : 26);
    const half = (r0 || 8) + 6;
    while (snowAcc >= 1) { snowAcc--; emit(rnd(-half, half), rnd(3, 11), rnd(-half, half), rnd(-0.2, 0.2), -1.6, rnd(-0.2, 0.2), [1, 1, 1, 0.9], 7, 0.14, 0, 0); }
    void radius;
    let nn = 0;
    for (const p of parts) {
      p.age += dt;
      if (p.age >= p.life) continue;
      p.vy -= p.grav * dt;
      if (p.drag) { const k = Math.exp(-p.drag * dt); p.vx *= k; p.vy *= k; p.vz *= k; }
      p.x += p.vx * dt; p.y += p.vy * dt; p.z += p.vz * dt;
      if (nn >= MAX_PT) continue;
      const f = 1 - p.age / p.life, o = nn * 9;
      ptData[o] = p.x; ptData[o + 1] = p.y; ptData[o + 2] = p.z;
      ptData[o + 3] = p.col[0]; ptData[o + 4] = p.col[1]; ptData[o + 5] = p.col[2]; ptData[o + 6] = (p.col[3] ?? 1) * Math.min(1, f * 2.5);
      ptData[o + 7] = p.size * (p.shape === 3 ? 1 + (1 - f) : 1); ptData[o + 8] = p.shape;
      nn++;
    }
    parts = parts.filter((p) => p.age < p.life);
    if (!nn) return;
    gl.useProgram(P.pt.p);
    const u = P.pt.u;
    gl.uniformMatrix4fv(u.uVP, false, VP); gl.uniformMatrix4fv(u.uV, false, V); gl.uniform1f(u.uScale, H / (2 * Math.tan(fovY / 2)));
    for (const l of enabled) gl.disableVertexAttribArray(l);
    enabled = new Set([0, 1, 2]);
    gl.bindBuffer(gl.ARRAY_BUFFER, ptBuf);
    gl.bufferData(gl.ARRAY_BUFFER, ptData.subarray(0, nn * 9), gl.DYNAMIC_DRAW);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 36, 0);
    gl.enableVertexAttribArray(1); gl.vertexAttribPointer(1, 4, gl.FLOAT, false, 36, 12);
    gl.enableVertexAttribArray(2); gl.vertexAttribPointer(2, 2, gl.FLOAT, false, 36, 28);
    gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    gl.drawArrays(gl.POINTS, 0, nn);
    gl.depthMask(true); gl.disable(gl.BLEND);
    seen.draws++;
  }

  // ---- 2D overlay: name tags (own one marked), comic pops
  function drawOverlay(list, dt) {
    const od = over.width / Math.max(1, cssW);
    octx.setTransform(1, 0, 0, 1, 0, 0);
    octx.clearRect(0, 0, over.width, over.height);
    if (!built) return;
    octx.setTransform(od, 0, 0, od, 0, 0);
    const big = n > 16;
    const tags = [];
    for (const b of list) {
      if (b.out || b.floating || b.s === 3 || b.s === 2) continue;
      const p = project(b.x, b.y + BALL_R + 0.45, b.z);
      if (!p) continue;
      tags.push({ b, p, own: b.id === ownId });
    }
    tags.sort((a, b) => (a.own - b.own) || b.p[2] - a.p[2]);
    for (const tg of tags) {
      const px = tg.own ? 13 : big ? 9.5 : 11;
      drawNameLabel(octx, tg.p[0], tg.p[1], nameOf(tg.b.id), slotOf(tg.b.id), px, tg.own ? 1 : 0.88, 120);
      if (tg.own && !spectator) {
        // a bobbing arrow over your own tag
        const y = tg.p[1] - px * 1.7 - 4 + Math.sin(clock * 5) * 2.5, x = tg.p[0];
        octx.beginPath(); octx.moveTo(x - 7, y - 8); octx.lineTo(x + 7, y - 8); octx.lineTo(x, y); octx.closePath();
        octx.fillStyle = '#FFC93C'; octx.strokeStyle = '#3A2348'; octx.lineWidth = 2.5; octx.fill(); octx.stroke();
      }
    }
    for (const pp of pops) {
      pp.age += dt;
      const p = project(pp.x, pp.y, pp.z);
      if (!p || pp.age > 0.9) continue;
      const k = pp.age < 0.15 ? easeOutBack(pp.age / 0.15) : 1, a = pp.age > 0.65 ? 1 - (pp.age - 0.65) / 0.25 : 1;
      const text = (opts.text && opts.text(pp.kind)) || (pp.kind === 'bonk' ? 'BONK!' : 'WHEE!');
      const fs = Math.max(16, Math.min(34, 700 / Math.max(6, p[2]))) * k;
      octx.save();
      octx.globalAlpha = Math.max(0, a);
      octx.translate(p[0], p[1]); octx.rotate(-0.12);
      octx.font = `900 ${fs.toFixed(1)}px Fredoka, system-ui, sans-serif`;
      octx.textAlign = 'center'; octx.textBaseline = 'middle';
      octx.lineJoin = 'round'; octx.lineWidth = fs * 0.22; octx.strokeStyle = '#3A2348'; octx.strokeText(text, 0, 0);
      octx.fillStyle = pp.color; octx.fillText(text, 0, 0);
      octx.restore();
    }
    pops = pops.filter((p) => p.age <= 0.9);
  }

  raf = requestAnimationFrame(loop);
  if (gl.isContextLost()) throw new Error('context lost');
  return {
    el, canvas, gl,
    get level() { return level; },
    feed,
    setOwn(id) { ownId = id; },
    /** Own-avatar prediction hook (bumperpredict.js): own(now, streamBall) returns the own ball's fields to draw instead of the stream's. */
    setPredict(hook) { predictHook = hook || null; },
    /** One frame now (tests / screenshots without waiting for the animation frame). */
    frameNow(dtMs = 16.7) { const now = performance.now(); lastT = now; frame(now, dtMs / 1000); },
    stats() {
      return { level, views, fps: Math.round(fps), draws: seen.draws, balls: balls.size, built, r0, n, practice, scenery: !!(scenery && scenery.ready), posts: !!(props && props.ready),
        iceTex: !!iceTex, snowTex: !!snowTex, models: full ? full.stats() : null, w: W, h: H };
    },
    destroy() {
      destroyed = true;
      cancelAnimationFrame(raf);
      document.removeEventListener('visibilitychange', onVis);
      if (ro) ro.disconnect();
      offRes(); offGfx();
      if (scenery && scenery.bake) scenery.bake.destroy();
      if (scenery) for (const m of scenery.models) m.destroy();
      if (props && props.model) props.model.destroy();
      if (full) full.destroy();
      const x = gl.getExtension('WEBGL_lose_context');
      if (x) x.loseContext();
      el.remove();
    },
  };
}
