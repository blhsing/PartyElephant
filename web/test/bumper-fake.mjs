// Dev harness: a small stand-in for the Bumper Bash sim that writes the server's phone view (BumperView, docs/PROTOCOL.md) at 15 Hz, so the
// landscape view (web/test/bumper-view.html) and the node test (web/test/bumper3d-test.mjs) run without a game. Not the real physics: balls
// wander and bump, a few dash, one charges, one pops up, the ice shrinks on the sim's schedule and balls over the rim fall in.
//   const f = new FakeBumper({ n: 12, seed: 3, t0: 0, practice: false });   f.step() (one 1/60 s tick)   f.view(full) -> the message
const START = (n) => 5 + 1.5 * Math.sqrt(Math.max(1, n));
export class FakeBumper {
  constructor({ n = 12, seed = 3, t0 = 0, practice = false, ids = null } = {}) {
    this.n = n; this.r0 = START(n); this.practice = practice; this.tick = Math.round(t0 * 60); this.ev = []; this.ko = [];
    let s = seed >>> 0 || 1;
    this.rnd = () => { s = (Math.imul(s, 1664525) + 1013904223) >>> 0; return s / 4294967296; };
    this.balls = Array.from({ length: n }, (_, i) => {
      const a = (Math.PI * 2 * i) / n, rr = n === 1 ? 0 : this.r0 * 0.6 * (0.5 + 0.5 * this.rnd());
      return { id: ids ? ids[i] : 101 + i, s: 0, x: Math.cos(a) * rr, z: Math.sin(a) * rr, y: 0, vx: 0, vz: 0, vy: 0, d: 1, c: 0, cd: 0, act: 0, fall: 0, wander: this.rnd() * 6.28, hold: 0, air: false };
    });
    this.radius = this.radiusAt(this.tick / 60);
  }
  radiusAt(t) {
    const r0 = this.r0, L = (a, b, k) => a + (b - a) * Math.min(1, Math.max(0, k));
    if (this.practice) return r0 * 0.85;
    if (t <= 5) return r0;
    if (t <= 65) return L(r0, 2.4, (t - 5) / 60);
    if (t <= 95) return L(2.4, 0.7, (t - 65) / 30);
    return L(0.7, 0, (t - 95) / 15);
  }
  emit(k, p, v) { this.ev.push({ t: this.tick, k, p, ...(v != null ? { v } : {}) }); }
  step() {
    this.tick++;
    const dt = 1 / 60, t = this.tick / 60;
    this.radius = this.radiusAt(t);
    this.ev = this.ev.filter((e) => e.t > this.tick - 20);
    const live = this.balls.filter((b) => b.s === 0 || b.s === 1 || b.s === 4);
    for (const b of this.balls) {
      if (b.s === 3) continue;
      if (b.s === 2) { b.vy -= 20 * dt; b.y += b.vy * dt; b.x += b.vx * dt; b.z += b.vz * dt; if (++b.fall >= 60) b.s = 3; continue; }
      if (b.cd > 0) b.cd--; if (b.act > 0) b.act--;
      if (b.air) { b.vy -= 9 * dt; b.y += b.vy * dt; if (b.y <= 0) { b.y = 0; b.air = false; this.emit('land', b.id, Math.round(-b.vy * 100) / 100); b.vy = 0; } }
      else {
        b.wander += (this.rnd() - 0.5) * 0.5;
        const d = Math.hypot(b.x, b.z) || 1, edge = Math.max(0, d - this.radius * 0.45), out = (b.x * b.vx + b.z * b.vz) / d;
        // bots brake hard when rolling outward near the rim (most of them stay on; a few still get knocked off)
        const pull = edge * 9 + (d > this.radius * 0.6 && out > 0 ? out * 6 : 0);
        const ax = Math.cos(b.wander) * 4.5 - (b.x / d) * pull, az = Math.sin(b.wander) * 4.5 - (b.z / d) * pull;
        b.vx += ax * dt * (b.hold ? 0.4 : 1); b.vz += az * dt * (b.hold ? 0.4 : 1);
        // charging: the first ball keeps winding up and letting go; others tap a dash now and then
        if (b.hold) { b.c = Math.min(1, ((++b.hold) / 60) ** 2); if (b.hold > 75) { this.dash(b, b.c); b.hold = 0; b.c = 0; } }
        else if (b.cd === 0 && d < this.radius * 0.6 && (b === this.balls[0] ? this.rnd() < 0.02 : this.rnd() < 0.004)) { if (b === this.balls[0]) b.hold = 1; else this.dash(b, 0.3 + 0.5 * this.rnd()); }
      }
      const k = Math.exp(-(b.air ? 0.2 : 1.4) * dt);
      b.vx *= k; b.vz *= k;
      b.x += b.vx * dt; b.z += b.vz * dt;
      b.d = b.cdLen ? 1 - b.cd / b.cdLen : 1;
      b.s = b.air ? 4 : b.act > 0 ? 1 : 0;
    }
    // bumps
    for (let i = 0; i < live.length; i++) for (let j = i + 1; j < live.length; j++) {
      const a = live[i], c = live[j], dx = c.x - a.x, dz = c.z - a.z, d = Math.hypot(dx, dz);
      if (d >= 1.2 || d < 1e-4) continue;
      const nx = dx / d, nz = dz / d, vn = (c.vx - a.vx) * nx + (c.vz - a.vz) * nz, pen = 1.2 - d;
      a.x -= nx * pen / 2; a.z -= nz * pen / 2; c.x += nx * pen / 2; c.z += nz * pen / 2;
      if (vn >= 0) continue;
      const j2 = -(1.9 * vn) / 2 + 1.5;
      a.vx -= nx * j2; a.vz -= nz * j2; c.vx += nx * j2; c.vz += nz * j2;
      if (j2 > 2.5) this.emit('hit', (a.act > 0 ? c : a).id);
      if (j2 > 5 && !c.air && this.rnd() < 0.5) { c.air = true; c.vy = 4 + 2 * this.rnd(); this.emit('pop', c.id, Math.round((c.vy * c.vy) / 18 * 100) / 100); }
    }
    // the rim
    for (const b of this.balls) {
      if (!(b.s === 0 || b.s === 1 || b.s === 4) || b.air) continue;
      if (Math.hypot(b.x, b.z) > this.radius) {
        b.s = 2; b.fall = 0; b.vy = 0; this.emit('fell', b.id);
        if (!this.practice) this.ko.push(b.id);
      }
    }
  }
  dash(b, c) {
    const sp = Math.hypot(b.vx, b.vz) || 1, dx = b.vx / sp, dz = b.vz / sp, v = 5 + 8 * c;
    b.vx += dx * v; b.vz += dz * v; b.cd = b.cdLen = Math.round((1 + 1.2 * c) * 60); b.act = Math.round((0.2 + 0.3 * c) * 60);
    this.emit('dash', b.id);
  }
  /** The message the phone gets (`t` and `k` as the server sends them). */
  view(full = false) {
    const cm = (v) => Math.round(v * 100);
    const b = this.balls.map((x) => (x.s === 3 ? [x.id, 3] : [x.id, x.s, cm(x.x), cm(x.y), cm(x.z), cm(x.vx), cm(x.vz), Math.round(x.d * 100), Math.round(x.c * 100)]));
    const al = this.balls.filter((x) => x.s === 0 || x.s === 1 || x.s === 4).length;
    const m = { t: 'view', k: this.tick, r: Math.round(this.radius * 100) / 100, tm: Math.round(this.tick / 60 * 100) / 100, al, b };
    if (this.ko.length) m.ko = this.ko.slice();
    if (this.ev.length) m.ev = this.ev.slice();
    if (full) { m.r0 = Math.round(this.r0 * 100) / 100; m.pr = this.practice ? 1 : 0; }
    return m;
  }
}
