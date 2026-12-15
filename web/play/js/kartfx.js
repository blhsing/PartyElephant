// Party Elephant phone page: cheap kart effects shared by the Rally and Pop renderers (plain WebGL, gl3d.js).
//  - WheelTracker: a spin angle per kart id, advanced by the speed measured along the kart's heading (no velocity needed
//    for rivals: it is taken from the change in position), so the wheels turn at the road speed and reverse when backing up.
//  - SnowSpray: one pooled point-sprite draw (a single drawArrays) for snow thrown up by the wheels, by speed, surface and
//    slip. The pool is capped (default 160 particles); emitters beyond it are dropped, so 36 racers cost the same as 6.
//  - SoftShadows: the karts' contact shadows, soft ovals a little larger than the footprint with a radial falloff (no texture: the falloff is
//    computed per pixel), lighter and wider as a kart rises off the ground, gone 4 m up. One draw for all of them.
import { compile } from './gl3d.js';

/** The most a wheel moves away from its modelled place (m), up or down (KartFit.MaxTravel). */
export const WHEEL_TRAVEL = 0.75;
/**
 * KartFit.WheelLift (game/src/Minigames/Common/Logic/KartFit.cs): the world-space height to add to a wheel so its tyre touches the ground.
 * hubY: the posed wheel centre's height; a: its unit spin axis [x, y, z] in world space; radius: its rolling radius; groundY: the ground under the
 * hub; n: the ground's unit normal (groundNormal); halfWidth: how far the tyre reaches from its hub along the axle (a tilted tyre rests on one
 * edge). The pose's pitch and
 * roll (the suspension's lean included) turn the whole car about its origin, which pushes some tyres into the road and lifts others.
 */
export function wheelLift(hubY, a, radius, groundY, n = [0, 1, 0], halfWidth = 0) {
  const na = n[0] * a[0] + n[1] * a[1] + n[2] * a[2];
  const reach = radius * Math.hypot(n[0] - na * a[0], n[1] - na * a[1], n[2] - na * a[2]) + halfWidth * Math.abs(na);
  return Math.max(-WHEEL_TRAVEL, Math.min(WHEEL_TRAVEL, groundY - hubY + reach / Math.max(0.2, n[1])));
}

/**
 * KartFit.GroundNormal: the ground's unit normal under a kart, fitted through contacts [[x, groundY, z], ...] (the ground under each hub, any
 * order; a null groundY is left out). Straight up with fewer than three.
 */
export function groundNormal(contacts) {
  const p = contacts.filter((c) => c[1] != null && !Number.isNaN(c[1]));
  if (p.length < 3) return [0, 1, 0];
  let cx = 0, cz = 0;
  for (const c of p) { cx += c[0]; cz += c[2]; }
  cx /= p.length; cz /= p.length;
  p.sort((a, b) => Math.atan2(a[2] - cz, a[0] - cx) - Math.atan2(b[2] - cz, b[0] - cx));
  let nx = 0, ny = 0, nz = 0;
  for (let i = 0; i < p.length; i++) {
    const a = p[i], b = p[(i + 1) % p.length];
    nx += (a[1] - b[1]) * (a[2] + b[2]); ny += (a[2] - b[2]) * (a[0] + b[0]); nz += (a[0] - b[0]) * (a[1] + b[1]);
  }
  if (ny < 0) { nx = -nx; ny = -ny; nz = -nz; }
  const l = Math.hypot(nx, ny, nz);
  return ny > 1e-6 ? [nx / l, ny / l, nz / l] : [0, 1, 0];
}

export class WheelTracker {
  constructor() { this.m = new Map(); }
  /** Advance and return {spin, speed} for a kart; id -1 is the own kart. dt in seconds. */
  step(id, x, z, heading, dt, radius) {
    let w = this.m.get(id);
    if (!w) { w = { x, z, h: heading, yr: 0, steer: 0, spin: 0, v: 0, seen: 0 }; this.m.set(id, w); }
    if (dt > 0) {
      let dh = heading - w.h; dh = Math.atan2(Math.sin(dh), Math.cos(dh));
      w.yr += (dh / dt - w.yr) * Math.min(1, dt * 10);
      w.steer = Math.max(-0.5, Math.min(0.5, w.yr * 0.18)) * (w.v < 0 ? -1 : 1);
      const dx = x - w.x, dz = z - w.z;
      const along = dx * Math.sin(heading) - dz * Math.cos(heading);              // heading 0 = north (-z)
      const v = Math.abs(dx) + Math.abs(dz) > 20 ? 0 : along / dt;                  // a teleport (respawn) is not speed
      w.v += (v - w.v) * Math.min(1, dt * 12);
      w.spin += (w.v / Math.max(0.2, radius)) * dt;
      if (w.spin > 1e4 || w.spin < -1e4) w.spin %= Math.PI * 2;
    }
    w.x = x; w.z = z; w.h = heading; w.seen = 1;
    return w;
  }
  /** Forget karts not stepped since the last sweep (call once a second or so). */
  sweep() { for (const [k, w] of this.m) { if (!w.seen) this.m.delete(k); else w.seen = 0; } }
}

const VS = `
attribute vec3 aPos; attribute vec4 aCol;
uniform mat4 uVP; uniform float uScale;
varying float vA;
void main() {
  vec4 p = uVP * vec4(aPos, 1.0);
  gl_Position = p;
  gl_PointSize = clamp(aCol.x * uScale / max(p.w, 0.5), 1.0, 40.0);
  vA = aCol.y;
}`;
const FS = `
precision mediump float;
uniform vec3 uCol;
varying float vA;
void main() {
  vec2 d = gl_PointCoord - 0.5;
  float r = length(d) * 2.0;
  if (r > 1.0) discard;
  float a = vA * (1.0 - r * r);
  gl_FragColor = vec4(uCol, a);
}`;

export class SnowSpray {
  constructor(gl, max = 160) {
    this.gl = gl; this.max = max; this.n = 0;
    this.px = new Float32Array(max); this.py = new Float32Array(max); this.pz = new Float32Array(max);
    this.vx = new Float32Array(max); this.vy = new Float32Array(max); this.vz = new Float32Array(max);
    this.age = new Float32Array(max); this.life = new Float32Array(max); this.size = new Float32Array(max);
    this.data = new Float32Array(max * 7);
    this.prog = compile(gl, VS, FS);
    this.buf = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, this.buf);
    gl.bufferData(gl.ARRAY_BUFFER, this.data.byteLength, gl.DYNAMIC_DRAW);
    this.carry = new Map();
    this.seed = 12345;
    this.drawn = 0;
  }
  rnd() { this.seed = (Math.imul(this.seed, 1664525) + 1013904223) >>> 0; return this.seed / 4294967296; }
  /**
   * Emit for one kart. (x,y,z) the kart's ground point, heading in rad (0 = north), speed in m/s (signed), slip 0..1 (drifting /
   * sliding sideways throws more), amount 0..1 (surface: snow 1, deep snow 1.4, road 0.15, ice 0.3), rear half width/offset in m.
   */
  emit(id, dt, x, y, z, heading, speed, slip, amount, halfW = 0.8, rear = 1.0) {
    const sp = Math.abs(speed);
    if (sp < 4 || amount <= 0) return;
    const rate = (6 + sp * 0.9) * amount * (1 + slip * 1.5);                     // particles per second per wheel pair
    let c = (this.carry.get(id) || 0) + rate * dt;
    const fx = Math.sin(heading), fz = -Math.cos(heading), rx = Math.cos(heading), rz = Math.sin(heading);
    const dir = speed >= 0 ? 1 : -1;
    while (c >= 1 && this.n < this.max) {
      c -= 1;
      const i = this.n++;
      const side = this.rnd() < 0.5 ? -1 : 1;
      this.px[i] = x - fx * rear * dir + rx * side * halfW; this.py[i] = y + 0.25; this.pz[i] = z - fz * rear * dir + rz * side * halfW;
      const back = 0.25 * sp + this.rnd() * 3, out = side * (0.8 + this.rnd() * 2.2 + slip * 3);
      this.vx[i] = -fx * back * dir + rx * out + fx * speed * 0.15; this.vz[i] = -fz * back * dir + rz * out + fz * speed * 0.15;
      this.vy[i] = 2.2 + this.rnd() * 2.8 + sp * 0.06;
      this.age[i] = 0; this.life[i] = 0.55 + this.rnd() * 0.45; this.size[i] = 22 + this.rnd() * 22;
    }
    this.carry.set(id, this.n >= this.max ? 0 : c);
  }
  update(dt) {
    let w = 0;
    for (let i = 0; i < this.n; i++) {
      this.age[i] += dt;
      if (this.age[i] >= this.life[i]) continue;
      this.vy[i] -= 11 * dt; this.vx[i] *= 1 - 1.4 * dt; this.vz[i] *= 1 - 1.4 * dt;
      this.px[i] += this.vx[i] * dt; this.py[i] += this.vy[i] * dt; this.pz[i] += this.vz[i] * dt;
      if (w !== i) {
        this.px[w] = this.px[i]; this.py[w] = this.py[i]; this.pz[w] = this.pz[i]; this.vx[w] = this.vx[i]; this.vy[w] = this.vy[i]; this.vz[w] = this.vz[i];
        this.age[w] = this.age[i]; this.life[w] = this.life[i]; this.size[w] = this.size[i];
      }
      w++;
    }
    this.n = w;
    if (this.carry.size > 64) this.carry.clear();
  }
  /** One draw call. fogRgb tints the particles (white in daylight, dim at night); canvasH scales the point size. */
  draw(vp, canvasH, rgb) {
    const gl = this.gl, n = this.n;
    this.drawn = n;
    if (!n) return;
    const d = this.data;
    for (let i = 0; i < n; i++) {
      const t = this.age[i] / this.life[i], o = i * 7;
      d[o] = this.px[i]; d[o + 1] = this.py[i]; d[o + 2] = this.pz[i];
      d[o + 3] = this.size[i] * (0.6 + t * 0.9); d[o + 4] = 0.7 * (1 - t); d[o + 5] = 0; d[o + 6] = 0;
    }
    gl.useProgram(this.prog.p);
    gl.uniformMatrix4fv(this.prog.u.uVP, false, vp);
    gl.uniform1f(this.prog.u.uScale, canvasH * 0.012);
    gl.uniform3f(this.prog.u.uCol, rgb[0], rgb[1], rgb[2]);
    gl.bindBuffer(gl.ARRAY_BUFFER, this.buf);
    gl.bufferSubData(gl.ARRAY_BUFFER, 0, d.subarray(0, n * 7));
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 28, 0);
    gl.enableVertexAttribArray(2); gl.vertexAttribPointer(2, 4, gl.FLOAT, false, 28, 12);
    gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    gl.drawArrays(gl.POINTS, 0, n);
    gl.depthMask(true); gl.disable(gl.BLEND);
    gl.disableVertexAttribArray(2);
  }
}

const SH_VS = `
attribute vec3 aPos; attribute vec2 aUv; attribute vec4 aCol;
uniform mat4 uVP;
varying vec2 vUv; varying float vA;
void main() { gl_Position = uVP * vec4(aPos, 1.0); vUv = aUv; vA = aCol.x; }`;
const SH_FS = `
precision mediump float;
uniform vec3 uCol;
varying vec2 vUv; varying float vA;
void main() {
  float r = length(vUv);
  if (r >= 1.0) discard;
  float k = 1.0 - r * r;
  gl_FragColor = vec4(uCol, vA * k * k * (0.55 + 0.45 * smoothstep(0.0, 0.6, 1.0 - r)));
}`;
/**
 * Soft oval contact shadows (one draw). Per frame: begin(), add(x, groundY, z, heading, halfWidth, halfLength, height above the ground, alpha),
 * draw(VP). heading: 0 = north (-z), as the karts. A kart in the air casts a fainter, wider shadow, none from 4 m up.
 */
export class SoftShadows {
  constructor(gl, max = 48) {
    this.gl = gl; this.max = max; this.n = 0; this.drawn = 0;
    this.data = new Float32Array(max * 4 * 6);
    this.prog = compile(gl, SH_VS, SH_FS);
    this.buf = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, this.buf); gl.bufferData(gl.ARRAY_BUFFER, this.data.byteLength, gl.DYNAMIC_DRAW);
    const idx = new Uint16Array(max * 6);
    for (let i = 0; i < max; i++) idx.set([i * 4, i * 4 + 1, i * 4 + 2, i * 4, i * 4 + 2, i * 4 + 3], i * 6);
    this.ib = gl.createBuffer(); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, this.ib); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, idx, gl.STATIC_DRAW);
  }
  begin() { this.n = 0; }
  add(x, y, z, heading, hw, hl, h = 0, alpha = 0.5) {
    if (this.n >= this.max) return;
    const up = Math.max(0, h), a = alpha * Math.max(0, 1 - up / 4);
    if (a < 0.01) return;
    const grow = 1 + Math.min(0.5, up * 0.12), w = hw * grow, l = hl * grow;
    const fx = Math.sin(heading), fz = -Math.cos(heading), rx = Math.cos(heading), rz = Math.sin(heading);
    const d = this.data, o = this.n * 24;
    const c = [[-1, -1], [1, -1], [1, 1], [-1, 1]];
    for (let i = 0; i < 4; i++) {
      const [u, v] = c[i], k = o + i * 6;
      d[k] = x + rx * u * w + fx * v * l; d[k + 1] = y; d[k + 2] = z + rz * u * w + fz * v * l;
      d[k + 3] = u; d[k + 4] = v; d[k + 5] = a;
    }
    this.n++;
  }
  /** Draws them (blended, no depth writes) and leaves the program and the attributes 2 and 3 unbound: the caller rebinds its own program. */
  draw(vp, col = [0.02, 0.02, 0.06]) {
    const gl = this.gl, n = this.n;
    this.drawn = n;
    if (!n) return;
    gl.useProgram(this.prog.p);
    gl.uniformMatrix4fv(this.prog.u.uVP, false, vp);
    gl.uniform3f(this.prog.u.uCol, col[0], col[1], col[2]);
    gl.bindBuffer(gl.ARRAY_BUFFER, this.buf); gl.bufferSubData(gl.ARRAY_BUFFER, 0, this.data.subarray(0, n * 24));
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, this.ib);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 24, 0);
    gl.enableVertexAttribArray(3); gl.vertexAttribPointer(3, 2, gl.FLOAT, false, 24, 12);
    gl.enableVertexAttribArray(2); gl.vertexAttribPointer(2, 1, gl.FLOAT, false, 24, 20);
    gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    gl.enable(gl.POLYGON_OFFSET_FILL); gl.polygonOffset(-1, -2);
    gl.drawElements(gl.TRIANGLES, n * 6, gl.UNSIGNED_SHORT, 0);
    gl.disable(gl.POLYGON_OFFSET_FILL);
    gl.depthMask(true); gl.disable(gl.BLEND);
    gl.disableVertexAttribArray(2); gl.disableVertexAttribArray(3);
  }
}
