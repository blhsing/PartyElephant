// Party Elephant phone page: Jingle Pop's latex balloons on Standard and High (pop3d.js; Low and Basic keep the light faceted bunch). The TV's
// look (PopBalloons.cs, PopKartRig.UpdateBalloons, shaders/pop_balloon.gdshader) on a phone budget:
//   - the TV's balloon: a smooth lathe teardrop with its tied knot and neck (origin at the knot, 1.0 wide, about 1.4 tall), drawn 0.62 m wide
//   - latex: darker and deeper where it is thick (facing the viewer), lighter and glowing at grazing angles where light passes through (fake
//     translucency), a soft window reflection upper left and a small dot lower right (view space, as the TV's), a sharp specular lobe, the sun
//   - each balloon on a spring toward its place in a tight bunch about 1.3 m above the anchor behind the seat, bobbing, swaying and trailing a
//     little at speed, pushed apart from its neighbours; a cream string from the anchor with a sag
//   - a lost balloon stretches for a blink and bursts into curled shreds of its rubber that flutter down; a new one blows up with an overshoot
// All balloons are one instanced draw, all shreds another, all strings a third (thin camera-facing ribbons, CPU-built). WebGL2 only (the full
// models' levels are).
//   const pb = createPopBalloons(gl);  per frame: pb.begin(); pb.kart(key, kart, colour, count, now, dt); ... pb.draw(VP, view, cam, light)
import { compile } from './gl3d.js';

/** Balloon size (the mesh is 1.0 wide: about 0.62 x 0.87 m) and string length (PopKartRig.BalloonScale / BalloonString). */
export const BALLOON_SCALE = 0.62, BALLOON_STRING = 1.3;
const MAXB = 5, MAX_INST = 48 * MAXB, MAX_SHREDS = 160;
/** Beyond this camera distance (m) a kart's balloons take the far mesh and no string (they are never hidden: they are the score). */
export const FAR = 60;

/** The TV's balloon profile (PopBalloonMeshes.Balloon): the knot, the neck, a slightly pear-shaped body; [radius, height] bottom to top. */
export function balloonProfile(steps = 14) {
  const p = [[0, -0.02], [0.05, 0], [0.075, 0.035], [0.05, 0.075], [0.03, 0.11], [0.05, 0.17]];
  for (let i = 1; i <= steps; i++) {
    const t = i / steps, phi = -Math.PI / 2 + t * Math.PI;
    const y = 0.78 + Math.sin(phi) * 0.62;
    let rx = 0.5 * Math.cos(phi) * (1 - 0.1 * Math.sin(phi));
    if (i === steps) rx = 0;
    p.push([Math.max(rx, 0), y]);
  }
  const clean = [];
  for (const q of p) if (!clean.length || q[1] > clean[clean.length - 1][1] + 0.002) clean.push(q);
  return clean;
}
/** A lathe of the profile around Y with smooth normals: { pos, nrm, idx } (PopBalloonMeshes.Lathe). */
export function latheMesh(prof, segs) {
  const pos = [], nrm = [], idx = [], m = prof.length;
  for (let i = 0; i < m; i++) {
    const a = prof[Math.max(0, i - 1)], b = prof[Math.min(m - 1, i + 1)];
    let tx = b[0] - a[0], ty = b[1] - a[1]; const tl = Math.hypot(tx, ty) || 1; tx /= tl; ty /= tl;
    const nx = ty, ny = -tx;
    for (let s = 0; s <= segs; s++) {
      const ang = (Math.PI * 2 * s) / segs, c = Math.cos(ang), sn = Math.sin(ang);
      pos.push(prof[i][0] * c, prof[i][1], prof[i][0] * sn);
      const l = Math.hypot(nx * c, ny, nx * sn) || 1;
      nrm.push((nx * c) / l, ny / l, (nx * sn) / l);
    }
  }
  for (let i = 0; i < m - 1; i++) for (let s = 0; s < segs; s++) { const a = i * (segs + 1) + s, b = a + 1, c = a + segs + 1, d = c + 1; idx.push(a, b, c, b, d, c); }
  return { pos, nrm, idx };
}
/** One curled piece of torn rubber (PopBalloonMeshes.Shard): double sided, 0.3 x 0.2, bent along its length. */
function shardMesh() {
  const pos = [], nrm = [], idx = [], cols = 4;
  for (let i = 0; i <= cols; i++) {
    const t = (i / cols) * 2 - 1, w = 0.1 * (1 - 0.55 * t * t) + 0.015, bend = t * t * 0.07;
    pos.push(t * 0.15, bend, -w, t * 0.15, bend, w);
    const l = Math.hypot(-t * 0.5, 1); nrm.push(-t * 0.5 / l, 1 / l, 0, -t * 0.5 / l, 1 / l, 0);
  }
  for (let i = 0; i < cols; i++) { const a = i * 2; idx.push(a, a + 1, a + 2, a + 1, a + 3, a + 2); }
  return { pos, nrm, idx };
}

// instance: iX, iY, iZ (the scaled basis), iP (position), iCol (rgb linear latex, a = flash)
const VS = `
attribute vec3 aPos; attribute vec3 aNrm;
attribute vec3 iX; attribute vec3 iY; attribute vec3 iZ; attribute vec3 iP; attribute vec4 iCol;
uniform mat4 uVP; uniform mat4 uView; uniform vec3 uCam;
varying vec3 vN; varying vec3 vV; varying vec3 vNv; varying vec4 vCol; varying vec3 vL;
void main() {
  vec3 w = iP + iX * aPos.x + iY * aPos.y + iZ * aPos.z;
  vec3 n = normalize(iX * aNrm.x + iY * aNrm.y + iZ * aNrm.z);
  vN = n; vV = uCam - w; vNv = mat3(uView) * n; vCol = iCol; vL = aPos;
  gl_Position = uVP * vec4(w, 1.0);
}`;
const FS = `
#ifdef GL_FRAGMENT_PRECISION_HIGH
precision highp float;
#else
precision mediump float;
#endif
uniform vec3 uLight; uniform vec3 uSunCol; uniform float uAmb; uniform vec3 uFog; uniform vec2 uFogR; uniform float uShred;
varying vec3 vN; varying vec3 vV; varying vec3 vNv; varying vec4 vCol; varying vec3 vL;
float hash21(vec2 p) { p = fract(p * vec2(233.34, 851.73)); p += dot(p, p + 23.45); return fract(p.x * p.y); }
void main() {
  vec3 n = normalize(vN);
  float dist = length(vV);
  vec3 v = vV / max(dist, 1e-4);
  if (dot(n, v) < 0.0) n = -n;                 // the shreds are double sided
  float ndv = clamp(dot(n, v), 0.0, 1.0);
  float edge = pow(1.0 - ndv, 2.2);
  vec3 latex = vCol.rgb;
  // pastel slot colours keep their hue (as the TV's shader): low-saturation colours get more chroma
  float lmax = max(latex.r, max(latex.g, latex.b)), lmin = min(latex.r, min(latex.g, latex.b));
  float sat = (lmax - lmin) / max(lmax, 1e-4);
  float lu = dot(latex, vec3(0.2126, 0.7152, 0.0722));
  latex = max(mix(vec3(lu), latex, 1.0 + 1.2 * clamp(1.0 - sat / 0.75, 0.0, 1.0)), vec3(0.0));
  float noise = hash21(floor(vL.xz * 90.0 + vL.y * 40.0)) * 0.03;
  vec3 thick = latex * (0.78 - noise);
  vec3 thin = mix(latex, vec3(1.0), 0.22) * 1.15;
  vec3 alb = mix(thick, thin, edge * 0.8);
  // the sun (soft wrap: thin latex lets light through) and a sharp glossy lobe
  float l = dot(n, uLight);
  float wrap = clamp((l + 0.35) / 1.35, 0.0, 1.0);
  vec3 h = normalize(uLight + v);
  float spec = pow(max(dot(n, h), 0.0), 90.0) * 0.9 * step(0.0, l);
  vec3 c = alb * (uAmb + (1.0 - uAmb) * wrap) * uSunCol;
  // light through the rubber at grazing angles (fake translucency), a cool sky rim
  c += latex * edge * 0.55 * 0.55 + vec3(0.75, 0.85, 1.0) * edge * 0.12;
  if (uShred < 0.5) {
    // the window reflection in view space, soft edged, upper left; a small dot lower right (the TV's)
    vec3 nv = normalize(vNv);
    vec2 q = nv.xy;
    vec2 w = abs(q - vec2(-0.36, 0.42)) - vec2(0.115, 0.17);
    float win = 1.0 - smoothstep(-0.03, 0.09, length(max(w, 0.0)) + min(max(w.x, w.y), 0.0));
    win *= smoothstep(0.1, 0.4, nv.z);
    float dotl = 1.0 - smoothstep(0.03, 0.07, length(q - vec2(0.42, -0.4)));
    c += vec3(1.0) * (win * 0.6 + dotl * 0.22);
  }
  c += vec3(spec) * uSunCol;
  c = mix(c, vec3(1.0), vCol.a);               // the flash of a balloon about to burst
  float f = clamp((dist - uFogR.x) / (uFogR.y - uFogR.x), 0.0, 1.0);
  c = mix(c, uFog, f * f);
  gl_FragColor = vec4(pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2)), 1.0);
}`;
const SVS = `
attribute vec3 aPos; uniform mat4 uVP;
void main() { gl_Position = uVP * vec4(aPos, 1.0); }`;
const SFS = `
precision mediump float;
uniform vec3 uCol;
void main() { gl_FragColor = vec4(uCol, 1.0); }`;

const LOC = { aPos: 0, aNrm: 1, iX: 2, iY: 3, iZ: 4, iP: 5, iCol: 6 };
function program(gl, vs, fs) {
  const p = compile(gl, vs, fs);
  for (const [n, l] of Object.entries(LOC)) gl.bindAttribLocation(p.p, l, n);
  gl.linkProgram(p.p);
  const u = {}; const nu = gl.getProgramParameter(p.p, gl.ACTIVE_UNIFORMS);
  for (let i = 0; i < nu; i++) { const info = gl.getActiveUniform(p.p, i); u[info.name] = gl.getUniformLocation(p.p, info.name); }
  p.u = u;
  return p;
}

export function createPopBalloons(gl) {
  const prog = program(gl, VS, FS), sprog = program(gl, SVS, SFS);
  const mkGeo = (g, max) => {
    const vao = gl.createVertexArray(); gl.bindVertexArray(vao);
    const vb = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, vb); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(g.pos), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 0, 0);
    const nb = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, nb); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(g.nrm), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(1); gl.vertexAttribPointer(1, 3, gl.FLOAT, false, 0, 0);
    const data = new Float32Array(max * 16), ib = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, ib); gl.bufferData(gl.ARRAY_BUFFER, data.byteLength, gl.DYNAMIC_DRAW);
    [[2, 3, 0], [3, 3, 3], [4, 3, 6], [5, 3, 9], [6, 4, 12]].forEach(([l, s, o]) => { gl.enableVertexAttribArray(l); gl.vertexAttribPointer(l, s, gl.FLOAT, false, 64, o * 4); gl.vertexAttribDivisor(l, 1); });
    const eb = gl.createBuffer(); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, eb); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint16Array(g.idx), gl.STATIC_DRAW);
    gl.bindVertexArray(null);
    return { vao, ib, data, count: g.idx.length, n: 0, max };
  };
  // near: the TV's 14-step profile, 16 sides (~500 triangles); far (beyond FAR m): 6 steps, 8 sides (~120), no string
  const bal = mkGeo(latheMesh(balloonProfile(14), 16), MAX_INST), balFar = mkGeo(latheMesh(balloonProfile(6), 8), MAX_INST), shr = mkGeo(shardMesh(), MAX_SHREDS);
  // strings: two segments a balloon, each a thin ribbon facing the camera (6 vertices)
  const sdata = new Float32Array(MAX_INST * 2 * 6 * 3), svao = gl.createVertexArray(), sbuf = gl.createBuffer();
  gl.bindVertexArray(svao); gl.bindBuffer(gl.ARRAY_BUFFER, sbuf); gl.bufferData(gl.ARRAY_BUFFER, sdata.byteLength, gl.DYNAMIC_DRAW);
  gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 0, 0); gl.bindVertexArray(null);
  let sn = 0;
  const segs = [];                 // [ax, ay, az, bx, by, bz] pending this frame
  const rigs = new Map(), shreds = [];
  let frameNo = 0, seed = 99;
  const R = (a, b) => { seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0; return a + (seed / 4294967296) * (b - a); };
  const easeOutBack = (x) => { const c1 = 1.70158, c3 = c1 + 1; return 1 + c3 * Math.pow(x - 1, 3) + c1 * Math.pow(x - 1, 2); };

  function putInst(g, x, y, z, ax, sc, col, flash) {
    if (g.n >= g.max) return;
    // basis: axis up the balloon, x across it (horizontal), z the third
    let xx, xy, xz;
    if (Math.abs(ax[1]) > 0.97) { xx = 1; xy = 0; xz = 0; } else { const l = Math.hypot(ax[2], ax[0]); xx = ax[2] / l; xy = 0; xz = -ax[0] / l; }      // up x axis
    const zx = xy * ax[2] - xz * ax[1], zy = xz * ax[0] - xx * ax[2], zz = xx * ax[1] - xy * ax[0];
    const d = g.data, o = g.n * 16;
    d[o] = xx * sc; d[o + 1] = xy * sc; d[o + 2] = xz * sc;
    d[o + 3] = ax[0] * sc; d[o + 4] = ax[1] * sc; d[o + 5] = ax[2] * sc;
    d[o + 6] = zx * sc; d[o + 7] = zy * sc; d[o + 8] = zz * sc;
    d[o + 9] = x; d[o + 10] = y; d[o + 11] = z;
    d[o + 12] = col[0]; d[o + 13] = col[1]; d[o + 14] = col[2]; d[o + 15] = flash;
    g.n++;
  }

  /**
   * One kart this frame. k: { x, y, z, h (heading), vx, vz (m/s), seatY, seatBack } (the anchor sits behind the seat); col: linear rgb latex;
   * n: balloons carried; now / dt in s. Keeps a spring per balloon (PopKartRig.UpdateBalloons).
   */
  function kart(key, k, col, n, now, dt, camDist = 0, flash = 0) {
    const g = camDist > FAR ? balFar : bal, strings = camDist <= FAR;
    n = Math.max(0, Math.min(MAXB, n | 0));
    let r = rigs.get(key);
    const fx = Math.sin(k.h), fz = -Math.cos(k.h), rx = Math.cos(k.h), rz = Math.sin(k.h);
    const ax = k.x - fx * (k.seatBack ?? 0.45), ay = k.y + (k.seatY ?? 0.95), az = k.z - fz * (k.seatBack ?? 0.45);
    const teleport = r && Math.hypot(ax - r.ax, az - r.az) > 12;
    if (!r || teleport) {
      r = { p: [], v: [], inf: [], count: n, ax, ay, az, seen: 0, squash: 0 };
      for (let i = 0; i < MAXB; i++) { r.p.push([ax, ay + 1.1, az]); r.v.push([0, 0, 0]); r.inf.push(i < n ? 1 : 0); }
      rigs.set(key, r);
    }
    r.ax = ax; r.ay = ay; r.az = az; r.seen = frameNo;
    if (n < r.count) {
      for (let i = n; i < r.count; i++) burst(r, i, col, now);
      r.squash = 1;
    } else if (n > r.count) for (let i = r.count; i < n; i++) { r.inf[i] = 0.001; r.p[i] = [ax, ay + 0.2, az]; r.v[i] = [0, 2, 0]; }
    r.count = n;
    const h = Math.min(dt, 0.05);
    const spread = n === 1 ? 0 : n === 2 ? 0.32 : n === 3 ? 0.37 : 0.44;
    const vx = k.vx || 0, vz = k.vz || 0, vl = Math.hypot(vx, vz), trail = vl > 1e-3 ? Math.min(0.7, vl * 0.06) / vl : 0;
    for (let i = 0; i < n; i++) {
      const ang = (i / Math.max(1, n)) * Math.PI * 2 + 0.5 + (n === 2 ? 1.2 : 0);
      const ox = Math.sin(ang) * spread, oz = Math.cos(ang) * spread;              // in the kart's frame: x right, z back
      const tx = ax + rx * ox - fx * oz - vx * trail + Math.sin(now * 1.3 + i) * 0.05;
      const ty = ay + BALLOON_STRING + 0.1 * Math.sin(now * 1.9 + i * 1.7);
      const tz = az + rz * ox - fz * oz - vz * trail + Math.cos(now * 1.1 + i * 2) * 0.05;
      const p = r.p[i], v = r.v[i];
      // integrate in a few sub-steps (the spring is stiff: 38 / s^2)
      const steps = Math.max(1, Math.ceil(h / 0.017)), hh = h / steps;
      for (let s = 0; s < steps; s++) {
        v[0] += ((tx - p[0]) * 38 - v[0] * 6.5) * hh; v[1] += ((ty - p[1]) * 38 - v[1] * 6.5) * hh; v[2] += ((tz - p[2]) * 38 - v[2] * 6.5) * hh;
        p[0] += v[0] * hh; p[1] += v[1] * hh; p[2] += v[2] * hh;
      }
    }
    // pushed apart from each other
    const gap = 0.95 * BALLOON_SCALE;
    for (let i = 0; i < n; i++) for (let j = i + 1; j < n; j++) {
      const a = r.p[i], b = r.p[j], dx = a[0] - b[0], dz = a[2] - b[2], l = Math.hypot(dx, dz);
      if (l < gap && l > 1e-4) { const ps = ((gap - l) * 0.5) / l; a[0] += dx * ps; a[2] += dz * ps; b[0] -= dx * ps; b[2] -= dz * ps; }
    }
    r.squash = Math.max(0, r.squash - h * 3);
    for (let i = 0; i < n; i++) {
      if (r.inf[i] < 1) r.inf[i] = Math.min(1, r.inf[i] + h * 2.2);
      const p = r.p[i];
      let dx = p[0] - ax, dy = p[1] - ay, dz = p[2] - az;
      const L = Math.hypot(dx, dy, dz), maxLen = BALLOON_STRING + 0.3;
      if (L > maxLen) { const s = maxLen / L; dx *= s; dy *= s; dz *= s; p[0] = ax + dx; p[1] = ay + dy; p[2] = az + dz; }
      let bx = dx, by = dy + 0.7, bz = dz; const bl = Math.hypot(bx, by, bz) || 1; bx /= bl; by /= bl; bz /= bl;
      const sc = Math.max(0.01, easeOutBack(r.inf[i]) * (1 + 0.06 * Math.sin(now * 3 + i) + 0.12 * r.squash * Math.sin(now * 40))) * BALLOON_SCALE;
      putInst(g, p[0], p[1], p[2], [bx, by, bz], sc, col, flash);
      // the string: the anchor to a sagging middle to the knot
      if (!strings) continue;
      const mx = (ax + p[0]) / 2 - vx * 0.012, my = (ay + p[1]) / 2 - 0.07, mz = (az + p[2]) / 2 - vz * 0.012;
      segs.push(ax, ay, az, mx, my, mz, mx, my, mz, p[0] + bx * 0.02, p[1] + by * 0.02, p[2] + bz * 0.02);
    }
    // the bursting ones: stretched and white for a blink, then gone
    if (r.popping) for (let i = r.popping.length - 1; i >= 0; i--) {
      const q = r.popping[i], f = (now - q.t0) / 0.07;
      if (f >= 1 || f < 0) { r.popping.splice(i, 1); continue; }
      putInst(bal, q.p[0], q.p[1], q.p[2], q.ax, BALLOON_SCALE * (1 + 0.25 * f), col, 0.6 * f);
    }
  }
  /** Balloon i of a rig bursts: a blink of stretching, then curled shreds of its rubber fly out and flutter down. */
  function burst(r, i, col, now) {
    const p = r.p[i].slice(), dx = p[0] - r.ax, dy = p[1] - r.ay + 0.7, dz = p[2] - r.az, l = Math.hypot(dx, dy, dz) || 1;
    const ax = [dx / l, dy / l, dz / l];
    (r.popping ||= []).push({ p, ax, t0: now });
    const c = [p[0] + ax[0] * 0.45, p[1] + ax[1] * 0.45, p[2] + ax[2] * 0.45];
    for (let j = 0; j < 9 && shreds.length < MAX_SHREDS; j++) {
      const a = R(0, Math.PI * 2), e = R(-0.5, 1), s = R(3, 6);
      shreds.push({ x: c[0], y: c[1], z: c[2], vx: Math.cos(a) * Math.cos(e) * s, vy: Math.sin(e) * s + 1.5, vz: Math.sin(a) * Math.cos(e) * s, t0: now + 0.05, life: R(0.9, 1.4),
        ax: [R(-1, 1), R(0.2, 1), R(-1, 1)], spin: R(6, 14), sc: R(0.8, 1.3) * BALLOON_SCALE * 1.4, col });
    }
  }

  function begin() { bal.n = 0; balFar.n = 0; shr.n = 0; segs.length = 0; frameNo++; }

  /** Draws everything posted this frame. f: { VP, view, cam, light, sunCol, amb, fog, fogR, now, dt, stringCol } */
  function draw(f) {
    const dt = Math.min(f.dt, 0.05);
    // shreds: fly, fall, flutter (air drag), turning
    for (let i = shreds.length - 1; i >= 0; i--) {
      const s = shreds[i], age = f.now - s.t0;
      if (age > s.life) { shreds.splice(i, 1); continue; }
      if (age < 0) continue;
      s.vy -= 7 * dt; const dr = Math.max(0, 1 - 2.2 * dt); s.vx *= dr; s.vy *= dr; s.vz *= dr;
      s.x += s.vx * dt; s.y += s.vy * dt; s.z += s.vz * dt;
      const a = age * s.spin, l = Math.hypot(...s.ax);
      const ax = [Math.sin(a) * s.ax[0] / l, Math.cos(a * 0.7) * 0.6 + 0.4, Math.cos(a) * s.ax[2] / l], al = Math.hypot(...ax);
      putInst(shr, s.x, s.y, s.z, ax.map((v) => v / al), s.sc * Math.min(1, (s.life - age) / 0.25), s.col, 0);
    }
    // forget karts not drawn for a while
    if (frameNo % 120 === 0) for (const [key, r] of rigs) if (frameNo - r.seen > 120) rigs.delete(key);
    if (!bal.n && !balFar.n && !shr.n && !segs.length) return;
    gl.useProgram(prog.p);
    const u = prog.u;
    gl.uniformMatrix4fv(u.uVP, false, f.VP); gl.uniformMatrix4fv(u.uView, false, f.view);
    gl.uniform3f(u.uCam, f.cam[0], f.cam[1], f.cam[2]); gl.uniform3f(u.uLight, f.light[0], f.light[1], f.light[2]);
    const sc = f.sunCol || [1, 1, 1]; gl.uniform3f(u.uSunCol, sc[0], sc[1], sc[2]); gl.uniform1f(u.uAmb, f.amb ?? 0.6);
    gl.uniform3f(u.uFog, f.fog[0], f.fog[1], f.fog[2]); gl.uniform2f(u.uFogR, f.fogR[0], f.fogR[1]);
    gl.enable(gl.DEPTH_TEST); gl.disable(gl.BLEND);
    for (const [g, shred] of [[bal, 0], [balFar, 0], [shr, 1]]) {
      if (!g.n) continue;
      gl.uniform1f(u.uShred, shred);
      gl.bindVertexArray(g.vao);
      gl.bindBuffer(gl.ARRAY_BUFFER, g.ib); gl.bufferSubData(gl.ARRAY_BUFFER, 0, g.data.subarray(0, g.n * 16));
      gl.drawElementsInstanced(gl.TRIANGLES, g.count, gl.UNSIGNED_SHORT, 0, g.n);
    }
    gl.disable(gl.CULL_FACE);
    // strings: thin cream ribbons turned to the camera (about 2 cm wide, never under a pixel's worth far away)
    if (segs.length) {
      sn = 0;
      const cam = f.cam, d = sdata;
      for (let i = 0; i < segs.length && sn < MAX_INST * 2; i += 6) {
        const ax = segs[i], ay = segs[i + 1], az = segs[i + 2], bx = segs[i + 3], by = segs[i + 4], bz = segs[i + 5];
        const ex = bx - ax, ey = by - ay, ez = bz - az, mx = (ax + bx) / 2 - cam[0], my = (ay + by) / 2 - cam[1], mz = (az + bz) / 2 - cam[2];
        let sx = ey * mz - ez * my, sy = ez * mx - ex * mz, sz = ex * my - ey * mx; const sl = Math.hypot(sx, sy, sz) || 1;
        const w = Math.max(0.009, Math.hypot(mx, my, mz) * 0.0011) / sl; sx *= w; sy *= w; sz *= w;
        const o = sn * 18;
        d.set([ax - sx, ay - sy, az - sz, ax + sx, ay + sy, az + sz, bx + sx, by + sy, bz + sz, ax - sx, ay - sy, az - sz, bx + sx, by + sy, bz + sz, bx - sx, by - sy, bz - sz], o);
        sn++;
      }
      gl.useProgram(sprog.p);
      gl.uniformMatrix4fv(sprog.u.uVP, false, f.VP);
      const scol = f.stringCol || [0.84, 0.79, 0.69]; gl.uniform3f(sprog.u.uCol, scol[0], scol[1], scol[2]);
      gl.bindVertexArray(svao); gl.bindBuffer(gl.ARRAY_BUFFER, sbuf); gl.bufferSubData(gl.ARRAY_BUFFER, 0, sdata.subarray(0, sn * 18));
      gl.drawArrays(gl.TRIANGLES, 0, sn * 6);
    }
    gl.bindVertexArray(null);
  }

  return { begin, kart, draw, stats: () => ({ balloons: bal.n, far: balFar.n, shreds: shr.n, strings: sn, karts: rigs.size }) };
}
