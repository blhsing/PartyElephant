// Party Elephant phone page: Jingle Rally's time of day (docs/RALLY.md "Time of day"). The sunset run's light `dk` (0..255 in the view,
// 0 afternoon, about 128 golden hour, 255 night; it never goes back) picks a blend of four looks, the same key points as the TV
// (RallyAtmosphere.cs): afternoon = the day look, golden hour (low warm sun, orange and pink sky, warm fog), blue hour, night = the night look.
// No real lights on the phone: lamp posts, lanterns and kart headlights are additive glow sprites (LampGlow, one draw call) that fade in
// as the lights come on (the night variant: always on).
import { hex, compile } from './gl3d.js';

/** Blend at which the lamps start to come on / are fully on (JingleRally.LightsOnAt / LightsFullAt). */
export const LIGHTS_ON = 0.72, LIGHTS_FULL = 0.92;
const smooth = (a, b, x) => { const t = Math.max(0, Math.min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t); };
/** Share of the night lights on at blend d (0..1). */
export const lampLevel = (d) => smooth(LIGHTS_ON, LIGHTS_FULL, d);
/** Headlights come on a little before the lamps (as on the TV). */
export const headLevel = (d) => smooth(0.6, 0.82, d);

const norm = (v) => { const l = Math.hypot(v[0], v[1], v[2]) || 1; return [v[0] / l, v[1] / l, v[2] / l]; };
// colours are linear (gl3d hex); fog doubles as the sky (the clear colour)
const KEYS = [
  { d: 0, fog: hex('CFE6FF'), light: norm([0.45, 0.85, 0.35]), sunCol: [1, 0.97, 0.92], tint: [1, 1, 1], amb: 0.6, ground: hex('DCEBFA'), spray: [0.97, 0.99, 1] },
  { d: 0.5, fog: hex('F2BC93'), light: norm([0.78, 0.3, 0.46]), sunCol: [1, 0.74, 0.46], tint: [1.06, 0.88, 0.74], amb: 0.55, ground: hex('F0D3C4'), spray: [1, 0.9, 0.82] },
  { d: 0.78, fog: hex('5E5288'), light: norm([0.72, 0.14, 0.5]), sunCol: [0.8, 0.64, 0.8], tint: [0.9, 0.85, 0.98], amb: 0.5, ground: hex('5C5890'), spray: [0.72, 0.7, 0.86] },
  { d: 1, fog: hex('1B1840'), light: norm([-0.3, 0.8, 0.5]), sunCol: [0.75, 0.8, 1], tint: [1, 1, 1], amb: 0.5, ground: hex('242B52'), spray: [0.55, 0.6, 0.8] },
];
const lerp = (a, b, t) => a + (b - a) * t;
const lerpV = (a, b, t) => a.map((x, i) => lerp(x, b[i], t));

/**
 * The look at blend d (0 afternoon .. 1 night): { fog, light (unit, toward the sun), sunCol, tint (multiplies the lit colour of the light meshes),
 * amb, ground, spray, lamps, head, d }. duskLook(0) is exactly the day variant, duskLook(1) the night variant.
 */
export function duskLook(d) {
  d = Math.max(0, Math.min(1, Number.isFinite(d) ? d : 0));
  let i = 0; while (i < KEYS.length - 2 && d > KEYS[i + 1].d) i++;
  const a = KEYS[i], b = KEYS[i + 1];
  let t = (d - a.d) / (b.d - a.d); t = t * t * (3 - 2 * t);
  return {
    d, fog: lerpV(a.fog, b.fog, t), light: norm(lerpV(a.light, b.light, t)), sunCol: lerpV(a.sunCol, b.sunCol, t), tint: lerpV(a.tint, b.tint, t),
    amb: lerp(a.amb, b.amb, t), ground: lerpV(a.ground, b.ground, t), spray: lerpV(a.spray, b.spray, t), lamps: lampLevel(d), head: headLevel(d),
  };
}

/**
 * The light shown, eased toward the server's (never backwards, at most 0.12 a second; a big jump, e.g. joining late, is taken at once).
 * step(target 0..1 or null, dt) returns the blend to draw.
 */
export class DuskEase {
  constructor() { this.v = -1; }
  step(target, dt) {
    if (target == null || !Number.isFinite(target)) return Math.max(0, this.v);
    if (this.v < 0 || target - this.v > 0.25) this.v = target;
    else if (target > this.v) this.v = Math.min(target, this.v + 0.12 * Math.max(0, dt));
    return this.v;
  }
}

const VS = `
attribute vec3 aPos; attribute vec4 aCol;
uniform mat4 uVP; uniform float uScale; uniform vec2 uFogR;
varying vec4 vC;
void main() {
  vec4 p = uVP * vec4(aPos, 1.0);
  gl_Position = p;
  gl_PointSize = clamp(aCol.a * uScale / max(p.w, 0.5), 2.0, 72.0);
  float f = clamp((p.w - uFogR.x) / (uFogR.y - uFogR.x), 0.0, 1.0);
  vC = vec4(aCol.rgb * (1.0 - f * f), 1.0);
}`;
const FS = `
precision mediump float;
uniform float uLevel;
varying vec4 vC;
void main() {
  vec2 d = gl_PointCoord - 0.5;
  float r = length(d) * 2.0;
  if (r > 1.0) discard;
  float a = (1.0 - r) * (1.0 - r) + 0.6 * max(0.0, 1.0 - r * 4.0);
  gl_FragColor = vec4(vC.rgb * a * uLevel, 1.0);
}`;

const LAMP = [1, 0.78, 0.42], HEAD = [1, 0.95, 0.8];

/**
 * Glow sprites: the lamps of the track (obstacles kind 3 lamp post and 4 lantern, at their tops) plus up to `maxDyn` moving ones per frame
 * (kart headlights). One additive point draw. Positions within `range` of the camera only.
 */
export class LampGlow {
  constructor(gl, obstacles, maxDyn = 32) {
    this.gl = gl;
    const lamps = [];
    for (const o of (obstacles && obstacles.items) || []) {
      if (o.kind !== 3 && o.kind !== 4) continue;
      lamps.push([o.x, o.y + (o.height || 3) * 0.95, o.z, o.kind === 3 ? 4.2 : 3.2]);
    }
    this.lamps = lamps;
    this.max = lamps.length + maxDyn * 2;
    this.data = new Float32Array(this.max * 7);
    this.n = 0; this.drawn = 0;
    this.prog = compile(gl, VS, FS);
    this.buf = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, this.buf);
    gl.bufferData(gl.ARRAY_BUFFER, this.data.byteLength, gl.DYNAMIC_DRAW);
  }
  /** Starts a frame: the lamps near (cx, cz) at `lamps` 0..1. */
  begin(cx, cz, range, lamps) {
    this.n = 0;
    if (lamps <= 0.005) return;
    const r2 = range * range, d = this.data;
    for (const l of this.lamps) {
      if ((l[0] - cx) ** 2 + (l[2] - cz) ** 2 > r2) continue;
      const o = this.n++ * 7;
      d[o] = l[0]; d[o + 1] = l[1]; d[o + 2] = l[2]; d[o + 3] = LAMP[0] * lamps; d[o + 4] = LAMP[1] * lamps; d[o + 5] = LAMP[2] * lamps; d[o + 6] = l[3];
    }
  }
  /** The two headlights of a kart at (x, y, z) heading h (0 = north, clockwise), pitch p, at brightness k. */
  headlights(x, y, z, h, k, halfW = 0.7, halfL = 1.25) {
    if (k <= 0.005 || this.n + 2 > this.max) return;
    const fx = Math.sin(h), fz = -Math.cos(h), rx = Math.cos(h), rz = Math.sin(h), d = this.data;
    for (const s of [-1, 1]) {
      const o = this.n++ * 7;
      d[o] = x + fx * halfL + rx * s * halfW; d[o + 1] = y + 0.55; d[o + 2] = z + fz * halfL + rz * s * halfW;
      d[o + 3] = HEAD[0] * k; d[o + 4] = HEAD[1] * k; d[o + 5] = HEAD[2] * k; d[o + 6] = 1.6;
    }
  }
  /** One draw (additive, depth tested, no depth writes). canvasH scales the sprite size; fogR fades them out with the fog. */
  draw(vp, canvasH, fogR) {
    const gl = this.gl, n = this.n;
    this.drawn = n;
    if (!n) return;
    gl.useProgram(this.prog.p);
    gl.uniformMatrix4fv(this.prog.u.uVP, false, vp);
    gl.uniform1f(this.prog.u.uScale, canvasH * 1.1);
    gl.uniform2f(this.prog.u.uFogR, fogR[0], fogR[1]);
    gl.uniform1f(this.prog.u.uLevel, 1);
    gl.bindBuffer(gl.ARRAY_BUFFER, this.buf);
    gl.bufferSubData(gl.ARRAY_BUFFER, 0, this.data.subarray(0, n * 7));
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 28, 0);
    gl.enableVertexAttribArray(2); gl.vertexAttribPointer(2, 4, gl.FLOAT, false, 28, 12);
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE); gl.depthMask(false);
    gl.drawArrays(gl.POINTS, 0, n);
    gl.depthMask(true); gl.disable(gl.BLEND);
    gl.disableVertexAttribArray(2);
  }
}
