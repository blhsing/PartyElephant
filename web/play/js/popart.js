// Jingle Pop on the phone: astra's Blender-rendered effect art, as on the TV (PopDebris, PopFxArt), served from the TV's own files at
// /models/pop/fx/ (game/assets/minigames/pop/fx):
//   PopDebris  item debris from the 8 x 8 sprite sheet pop_debris.png (feathers, gift paper, crumbs and candied fruit, eggnog drops, cracker
//              paper, springs and toy stars, confetti, glass shards, ice and snow chunks, holly, hearts, soot; added sparks, glints, candy
//              sparkles): CPU-simulated point sprites, two draws a frame (cut-out, then added), at most MAX live pieces (a phone budget)
//   PopDecals  textured ground quads: the talent marks (tow, hug, soot), the mistletoe pull ring, the item-box glow and the ice rink (its clear
//              ice through its outline mask), one draw each
// Both return quietly while a texture loads (or fails): the view keeps its light shapes until `ready`.
import { compile } from './gl3d.js';

const FX_DIR = (f) => new URL('../models/pop/fx/' + f, import.meta.url).href;

function loadTex(gl, file, onReady) {
  const img = new Image();
  img.crossOrigin = 'anonymous';
  img.onload = () => {
    const t = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, t);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, img);
    gl.generateMipmap(gl.TEXTURE_2D);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    onReady(t);
  };
  img.onerror = () => {};
  img.src = FX_DIR(file);
}

/** Atlas cell ranges (8 x 8, row-major from the top left; astra's layout, as PopDebris.Kind on the TV). glow: drawn added. */
export const DEBRIS = {
  feather: [0, 3], paper: [4, 7], crumb: [8, 11], fruit: [12, 15], eggnog: [16, 19], crackerPaper: [20, 23], spring: [24, 25], toyStar: [26, 27],
  confetti: [28, 31], glass: [32, 35], ice: [36, 39], snow: [40, 43], holly: [44, 45], heart: [46, 47], soot: [48, 51],
  spark: [52, 55, 1], glint: [56, 59, 1], candy: [60, 63, 1],
};

const DVS = `
attribute vec3 aPos; attribute vec4 aCol;
uniform mat4 uVP; uniform float uScale;
varying vec3 vD;
void main() {
  vec4 p = uVP * vec4(aPos, 1.0);
  gl_Position = p;
  gl_PointSize = clamp(aCol.x * uScale / max(p.w, 0.5), 1.0, 96.0);
  vD = aCol.yzw;
}`;
const DFS = `
precision mediump float;
uniform sampler2D uTex; uniform float uGlow; uniform vec3 uLight;
varying vec3 vD;   // cell, angle, alpha
void main() {
  vec2 q = gl_PointCoord - 0.5;
  float c = cos(vD.y), s = sin(vD.y);
  vec2 r = vec2(c * q.x - s * q.y, s * q.x + c * q.y) + 0.5;
  if (r.x < 0.0 || r.y < 0.0 || r.x > 1.0 || r.y > 1.0) discard;
  float cell = floor(vD.x + 0.5);
  vec4 t = texture2D(uTex, (vec2(mod(cell, 8.0), floor(cell / 8.0)) + r) / 8.0);
  if (uGlow > 0.5) { gl_FragColor = vec4(t.rgb * t.a * vD.z * 1.6, 1.0); return; }
  if (t.a < 0.5) discard;
  gl_FragColor = vec4(t.rgb * uLight, vD.z);
}`;

export class PopDebris {
  constructor(gl, max = 220) {
    this.gl = gl; this.max = max; this.tex = null; this.drawn = 0;
    this.p = [];                       // { x, y, z, vx, vy, vz, age, life, size, cell, ang, spin, g, drag, glow }
    this.data = new Float32Array(max * 7);
    this.prog = compile(gl, DVS, DFS);
    this.buf = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, this.buf);
    gl.bufferData(gl.ARRAY_BUFFER, this.data.byteLength, gl.DYNAMIC_DRAW);
    this.seed = 777;
    loadTex(gl, 'pop_debris.png', (t) => { this.tex = t; });
  }
  get ready() { return !!this.tex; }
  rnd() { this.seed = (Math.imul(this.seed, 1664525) + 1013904223) >>> 0; return this.seed / 4294967296; }
  /** n pieces of `kind` (DEBRIS key) out of (x, y, z) at up to `speed` m/s, `size` m, `life` s; gravity g, drag; up: upward bias. */
  burst(kind, x, y, z, n, speed, size, life, up = 2, g = 9, drag = 0.6) {
    const k = DEBRIS[kind];
    if (!k || !this.tex) return;
    for (let i = 0; i < n && this.p.length < this.max; i++) {
      let dx = this.rnd() * 2 - 1, dy = this.rnd() * 2 - 1, dz = this.rnd() * 2 - 1;
      const l = Math.hypot(dx, dy, dz) || 1, v = speed * (0.5 + 0.5 * this.rnd());
      dx /= l; dy /= l; dz /= l;
      this.p.push({ x: x + dx * 0.2, y: y + dy * 0.2, z: z + dz * 0.2, vx: dx * v, vy: dy * v + up * (0.6 + 0.6 * this.rnd()), vz: dz * v, age: 0,
        life: life * (0.8 + 0.4 * this.rnd()), size: size * (0.75 + 0.5 * this.rnd()), cell: k[0] + Math.floor(this.rnd() * (k[1] - k[0] + 1)),
        ang: this.rnd() * 6.283, spin: (this.rnd() * 2 - 1) * (k[2] ? 3 : 9), g, drag, glow: !!k[2] });
    }
  }
  update(dt) {
    const p = this.p;
    let w = 0;
    for (let i = 0; i < p.length; i++) {
      const q = p[i];
      q.age += dt;
      if (q.age >= q.life) continue;
      q.vy -= q.g * dt;
      const d = Math.max(0, 1 - q.drag * dt);
      q.vx *= d; q.vy *= d; q.vz *= d;
      q.x += q.vx * dt; q.y += q.vy * dt; q.z += q.vz * dt; q.ang += q.spin * dt;
      p[w++] = q;
    }
    p.length = w;
  }
  /** Two draws (cut-out pieces, then the added glows). light: the scene's light colour on the lit pieces. */
  draw(vp, canvasH, light = [1, 1, 1]) {
    const gl = this.gl;
    this.drawn = 0;
    if (!this.tex || !this.p.length) return;
    gl.useProgram(this.prog.p);
    gl.uniformMatrix4fv(this.prog.u.uVP, false, vp);
    gl.uniform1f(this.prog.u.uScale, canvasH * 1.1);
    gl.uniform3f(this.prog.u.uLight, light[0], light[1], light[2]);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, this.tex); gl.uniform1i(this.prog.u.uTex, 0);
    gl.bindBuffer(gl.ARRAY_BUFFER, this.buf);
    gl.enableVertexAttribArray(0); gl.enableVertexAttribArray(2);
    for (const glow of [false, true]) {
      let n = 0;
      const d = this.data;
      for (const q of this.p) {
        if (q.glow !== glow) continue;
        const t = q.age / q.life, a = t < 0.75 ? 1 : 1 - (t - 0.75) / 0.25, o = n * 7;
        d[o] = q.x; d[o + 1] = q.y; d[o + 2] = q.z;
        d[o + 3] = q.size * Math.min(1, t / 0.08) * (glow ? 1 : 0.45 + 0.55 * a); d[o + 4] = q.cell; d[o + 5] = q.ang; d[o + 6] = a;
        n++;
      }
      if (!n) continue;
      gl.bufferSubData(gl.ARRAY_BUFFER, 0, d.subarray(0, n * 7));
      gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 28, 0);
      gl.vertexAttribPointer(2, 4, gl.FLOAT, false, 28, 12);
      gl.uniform1f(this.prog.u.uGlow, glow ? 1 : 0);
      if (glow) { gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE); gl.depthMask(false); }
      gl.drawArrays(gl.POINTS, 0, n);
      if (glow) { gl.depthMask(true); gl.disable(gl.BLEND); }
      this.drawn += n;
    }
    gl.disableVertexAttribArray(2);
  }
}

const QVS = `
attribute vec3 aPos;
uniform mat4 uVP; uniform vec4 uAt; uniform float uSpin;
varying vec2 vUv;
void main() {
  float c = cos(uSpin), s = sin(uSpin);
  vec2 q = vec2(c * aPos.x - s * aPos.z, s * aPos.x + c * aPos.z) * uAt.w;
  vUv = aPos.xz * 0.5 + 0.5;
  gl_Position = uVP * vec4(uAt.x + q.x, uAt.y, uAt.z + q.y, 1.0);
}`;
const QFS = `
precision mediump float;
uniform sampler2D uTex; uniform sampler2D uMask; uniform float uAlpha; uniform float uMode; uniform vec3 uLight;
varying vec2 vUv;
void main() {
  if (uMode > 1.5) {                      // ice rink: clear ice tiled twice, cut by its outline mask (r), frost at the rim (g)
    vec3 m = texture2D(uMask, vUv).rgb;
    if (m.r < 0.01) discard;
    vec3 ice = texture2D(uTex, vUv * 2.0).rgb * vec3(0.62, 0.8, 1.0);
    vec3 col = mix(ice, vec3(0.86, 0.95, 1.0), m.g) + 0.15 * m.b;
    gl_FragColor = vec4(col * uLight, m.r * uAlpha * mix(0.6, 0.93, m.g));
    return;
  }
  vec4 t = texture2D(uTex, vUv);
  // a soft round mask inside the quad (the TV's pop decal shaders): the rendered glows keep a faint halo to their corners, which showed a square
  float r = length(vUv - 0.5);
  if (uMode > 0.5) gl_FragColor = vec4(t.rgb * t.a * uAlpha * (1.0 - smoothstep(0.36, 0.48, r)), 1.0);   // added glow
  else gl_FragColor = vec4(t.rgb, t.a * uAlpha * (1.0 - smoothstep(0.40, 0.49, r)));
}`;

/** The decal files, by key. */
const DECALS = { tow: 'pop_mark_tow.png', hug: 'pop_mark_hug.png', soot: 'pop_mark_soot.png', pull: 'pop_pull_ring.png', box: 'pop_box_glow.png', rink: 'pop_rink_d.png', rinkMask: 'pop_rink_mask.png' };
/** The ring of a mark sits at this share of the quad's half width (astra's decals): a quad of half width r / 0.75 puts it at radius r. */
export const DECAL_RING = 0.75;

export class PopDecals {
  constructor(gl) {
    this.gl = gl; this.tex = {};
    this.prog = compile(gl, QVS, QFS);
    this.buf = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, this.buf);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, 0, -1, 1, 0, -1, 1, 0, 1, -1, 0, -1, 1, 0, 1, -1, 0, 1]), gl.STATIC_DRAW);
    for (const [k, f] of Object.entries(DECALS)) loadTex(gl, f, (t) => { this.tex[k] = t; });
    this.vp = null;
  }
  has(key) { return !!this.tex[key] && (key !== 'rink' || !!this.tex.rinkMask); }
  /** Call once a frame before draw(): the view-projection and the scene light. */
  frame(vp, light = [1, 1, 1]) { this.vp = vp; this.light = light; }
  /** A horizontal decal centred at (x, y, z), half width `half` m, turned by `spin`; mode 0 blended, 1 added, 2 the rink. False when not loaded. */
  draw(key, x, y, z, half, spin = 0, alpha = 1, mode = 0) {
    if (!this.has(key) || !this.vp) return false;
    const gl = this.gl, u = this.prog.u;
    gl.useProgram(this.prog.p);
    gl.uniformMatrix4fv(u.uVP, false, this.vp);
    gl.uniform4f(u.uAt, x, y, z, half); gl.uniform1f(u.uSpin, spin); gl.uniform1f(u.uAlpha, alpha); gl.uniform1f(u.uMode, mode);
    gl.uniform3f(u.uLight, this.light[0], this.light[1], this.light[2]);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, this.tex[key]); gl.uniform1i(u.uTex, 0);
    if (mode === 2) { gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, this.tex.rinkMask); gl.uniform1i(u.uMask, 1); gl.activeTexture(gl.TEXTURE0); }
    gl.bindBuffer(gl.ARRAY_BUFFER, this.buf);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 12, 0);
    gl.disableVertexAttribArray(1); gl.disableVertexAttribArray(2); gl.disableVertexAttribArray(3);
    gl.enable(gl.BLEND); if (mode === 1) gl.blendFunc(gl.ONE, gl.ONE); else gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);
    gl.depthMask(false); gl.enable(gl.POLYGON_OFFSET_FILL); gl.polygonOffset(-2, -2);
    gl.drawArrays(gl.TRIANGLES, 0, 6);
    gl.disable(gl.POLYGON_OFFSET_FILL); gl.depthMask(true); gl.disable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);
    return true;
  }
}
