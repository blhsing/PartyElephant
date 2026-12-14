// Party Elephant phone page: the Jingle Pop arena model (no DOM: runs under node for the parity test). A JavaScript port of
// PopArenaModel.cs + PopGeom (src/PartyElephant.Core/Minigames/Pop): the arena data filtered by the player count, the 4 m cell index
// of the walkable surfaces, GroundAt / SurfaceAt / BlockedBelow, the pose of spinning solids, item boxes, and the element records
// (the pure functions of the element clock are the ones in rallyelements.js: the element record here carries the same field names).
// The arena JSON is `data/pop/<id>.json` (written by tools/pop-phone: all defaults filled in, notes and materials stripped).
// Numbers are copies of the C# ones: change both.
import { SURF } from './rallytrack.js';

/** PopArenaModel.StepUp, DropOff, MaxClimbGrade, LandReach, KartRoof (change both): the tallest step a kart drives up, the drop it drives off
 *  (and flies), the steepest ramp it climbs (rise over run), how far below a top a flying kart lands on it, its roof (higher surfaces are overhead). */
export const STEP_UP = 0.42, DROP_OFF = 0.35, MAX_CLIMB_GRADE = 0.78, LAND_REACH = 0.3, KART_ROOF = 1.1;
export const CELL = 4;
/** PopScenery.cs constants (change both). */
export const SCENERY = { skirt: 0.7, spiralSegments: 24, tunnelScale: 1.55, jambOffset: 3.05, jambHalfX: 0.95, jambHalfZ: 2.0, jambHeight: 6, bankMargin: 2.6, bankBelowTop: 1.9, kartTop: 1.1 };
/** PopDecorKind (C#): the kinds of the dressing in the arena JSON's `decor` table. */
export const DECOR_KINDS = ['fir', 'pine', 'boulder', 'giftStack', 'snowman', 'candyCane', 'cottage', 'bakery'];
const TAU = Math.PI * 2;
const fr = (x) => x - Math.floor(x);
export const wrap = (a) => { a %= TAU; if (a > Math.PI) a -= TAU; else if (a < -Math.PI) a += TAU; return a; };

/** PopGeom.Contains: a point in a disc, rect (x z hx hz heading) or ring (r0..r1), grown by `pad`. */
/** The natural outline of round ice (PopOutline.cs): radius multiplier 1 + k * (lobes in -1.06..1.06) at angle `a` (0 north, clockwise:
 * x + sin a * r, z - cos a * r). k = 0.085 (within 9 %) for the plates and the rink, which stay sim discs; OUTLINE_ZONE_K for the ice zones. */
const OUT_F = [2, 3, 5, 7, 11], OUT_A = [0.42, 0.28, 0.18, 0.12, 0.06];
export const OUTLINE_ZONE_K = 0.19;
export function popOutline(seed, a, k = 0.085) {
  let s = 0;
  for (let i = 0; i < 5; i++) { const h = Math.sin(seed * 12.9898 + i * 78.233) * 43758.5453; s += OUT_A[i] * Math.sin(OUT_F[i] * a + (h - Math.floor(h)) * Math.PI * 2); }
  return 1 + k * s;
}
export const popOutlineSeed = (x, z) => x * 0.173 + z * 0.311 + 0.5;
/** PopOutline.ZoneContains: an ice disc zone has the lobed outline; every other zone is its plain shape. */
export function zoneContains(z0, x, z) {
  if (z0.surface !== 'ice' || z0.shape !== 'disc') return contains(z0, x, z);
  const dx = x - z0.x, dz = z - z0.z, r = z0.r * popOutline(popOutlineSeed(z0.x, z0.z), Math.atan2(dx, -dz), OUTLINE_ZONE_K);
  return dx * dx + dz * dz <= r * r;
}
export function contains(a, x, z, pad = 0) {
  const dx = x - a.x, dz = z - a.z;
  if (a.shape === 'rect') {
    const s = Math.sin(a.heading), c = Math.cos(a.heading), u = dx * c + dz * s, v = dx * s - dz * c;
    return Math.abs(u) <= a.hx + pad && Math.abs(v) <= a.hz + pad;
  }
  if (a.shape === 'ring') { const d2 = dx * dx + dz * dz, o = a.r1 + pad, i = Math.max(0, a.r0 - pad); return d2 <= o * o && d2 >= i * i; }
  const r = a.r + pad; return dx * dx + dz * dz <= r * r;
}
/** PopGeom.Bounds: [minX, minZ, maxX, maxZ]. */
export function bounds(a) {
  let ex, ez;
  if (a.shape === 'rect') { const s = Math.abs(Math.sin(a.heading)), c = Math.abs(Math.cos(a.heading)); ex = a.hx * c + a.hz * s; ez = a.hx * s + a.hz * c; }
  else if (a.shape === 'ring') ex = ez = a.r1;
  else ex = ez = a.r;
  return [a.x - ex, a.z - ez, a.x + ex, a.z + ez];
}

/** Fills the defaults of the C# records (the exporter writes them already; hand-made data may lack them). */
const D = (o, d) => { for (const k of Object.keys(d)) if (o[k] === undefined) o[k] = d[k]; return o; };
const surf = (s) => (typeof s === 'number' ? s : SURF[s] ?? 0);
const area = (a) => D(a, { id: '', shape: 'disc', x: 0, z: 0, r: 0, r0: 0, r1: 0, hx: 0, hz: 0, heading: 0, minPlayers: 1 });

/** The state the sim keeps for the arena: element clock, broken ice plates, smashed solids, shut gates. */
export class PopDyn {
  constructor(m) { this.t = 0; this.plateBroken = new Array(m.elements.length).fill(false); this.solidGone = new Array(m.solids.length).fill(false); this.gateShut = new Array(m.gates.length).fill(false); }
  /** Replaces the lists with the view's (index arrays). A smash the own kart predicted stays until the server's list has it. */
  setLists(br, sg, gs) {
    this.plateBroken.fill(false); this.gateShut.fill(false);
    if (br) for (const i of br) if (i < this.plateBroken.length) this.plateBroken[i] = true;
    if (gs) for (const i of gs) if (i < this.gateShut.length) this.gateShut[i] = true;
    if (sg) for (const i of sg) if (i < this.solidGone.length) this.solidGone[i] = true;
  }
}

export const PE = { other: 0, conveyor: 1, disc: 2, pad: 3, drum: 4, boost: 5, slow: 6, switch: 7, ice: 8, blade: 9, arm: 10, cannon: 11, icicle: 12, train: 13, press: 14, gift: 15 };
const PE_OF = { conveyor: 1, rotatingDisc: 2, launchPad: 3, drum: 4, boostStrip: 5, slowStrip: 6, switchPlate: 7, icePlate: 8, spinBlade: 9, swingArm: 10, snowballCannon: 11, icicle: 12, train: 13, press: 14, giftBox: 15 };

export class PopModel {
  /** @param data the arena JSON, @param players the player count of the game (the full view's `pc`) */
  constructor(data, players = 1) {
    this.data = data; this.players = Math.max(1, players | 0);
    const ok = (o) => (o.minPlayers ?? 1) <= this.players;
    const rings = data.rings || [];
    this.radius = rings.filter((r) => (r.minPlayers ?? 1) <= this.players).reduce((a, r) => Math.max(a, r.r), 0) || Math.max(...rings.map((r) => r.r));
    this.floors = (data.floors || []).filter(ok).map((f) => D(area(f), { y: 0, surface: 'road', block: false, liftY: 0, liftPeriod: 0, liftPhase: 0, liftDwell: 0.2, trapPeriod: 0, trapOpen: 0.35, trapPhase: 0, level: '', support: '' }));
    this.ramps = (data.ramps || []).filter(ok).map((r) => D(r, { x: 0, z: 0, heading: 0, length: 20, width: 8, y0: 0, y1: 0, surface: 'road', support: '' }));
    this.spirals = (data.spirals || []).filter(ok).map((r) => D(r, { cx: 0, cz: 0, radius: 10, width: 7, a0: 0, sweep: 4.5, y0: 0, y1: 0, surface: 'road', support: '' }));
    this.solids = (data.solids || []).filter(ok).map((s) => D(area(s), { y0: 0, y1: 2.5, breakable: false, spin: 0, gate: '' }));
    for (const s of this.solids) { const [a, b, c, d] = bounds(s); s._br = Math.hypot((c - a) / 2, (d - b) / 2); }
    this.zones = (data.surfaceZones || []).filter(ok).map((z) => D(area(z), { surface: 'road', yMin: -1, yMax: 1 }));
    this.boxes = (data.itemBoxes || []).filter(ok).map((b) => D(b, { x: 0, z: 0, y: 0, spin: 0, risky: false }));
    this.closings = (data.closings || []).filter((c) => (c.minPlayers ?? 1) <= this.players && this.players <= (c.maxPlayers ?? 99) && c.r < this.radius - 0.5).sort((a, b) => a.at - b.at);
    this.rim = D(data.rim || {}, { kind: 'open', radius: 0, height: 6 });
    this.rimRadius = this.rim.radius > 0 ? this.rim.radius : this.radius;
    this.spawnY = data.spawnY ?? 0; this.timeLimit = data.timeLimit || 210; this.shakes = data.shakes || []; this.shakeSeconds = data.shakeSeconds ?? 5;
    const els = (data.elements || []).filter(ok).map((e) => D(area(e), { kind: '', values: {} }));
    this.gates = [...new Set([...this.solids.filter((s) => s.gate !== '').map((s) => s.gate), ...els.filter((e) => e.kind === 'switchPlate').map((e) => e.id)])];
    this.elements = els.map((e, i) => ({ data: e, index: i, kind: e.kind, x: e.x, z: e.z, y: 0, code: PE_OF[e.kind] ?? 0, gate: e.kind === 'switchPlate' ? this.gates.indexOf(e.id) : -1 }));
    for (const s of this.solids) s._gi = s.gate === '' ? -1 : this.gates.indexOf(s.gate);
    this.minY = this.floors.length === 0 ? 0 : Math.min(...this.floors.map((f) => Math.min(f.y, f.liftY > 0 || f.liftPeriod > 0 ? f.liftY : f.y)));
    this._index();
    const plates = [];
    for (const rt of this.elements) {
      const e = rt.data, g = this.groundAt(e.x, e.z, (e.y ?? 50) + STEP_UP, null);
      rt.y = e.y ?? (g.has ? g.y : 0);
      this._makeRt(rt);
      rt.reach = this._reachOf(rt);
      if (e.kind === 'icePlate') plates.push({ x: e.x, z: e.z, r: e.r > 0 ? e.r : 4, y: rt.y, el: rt.index });
    }
    this._plates = plates;
    this._traps = this.elements.filter((e) => e.kind === 'trapdoor').map((e) => e.index);
    // the dressing the sim places (PopDecor.cs, computed by tools/pop-phone per player-count band): {kind, x, z, yaw, s, shade, lantern, y, hx, hz, r, top}
    const band = (data.decor || []).filter((b) => (b.minPlayers ?? 1) <= this.players).reduce((a, b) => (!a || b.minPlayers > a.minPlayers ? b : a), null);
    this.decor = band ? band.items.map(([k, x, z, yaw, s, shade, lantern, y, hx, hz, r, top]) => ({ kind: DECOR_KINDS[k], x, z, yaw, s, shade, lantern: !!lantern, y, hx, hz, r, top })) : [];
    this._scenery();
  }

  /** PopScenery.cs: what a kart body meets besides karts and the train (solids, the sides of raised ground with the terrain's skirt, landmark
   *  footprints, the dressing: tree trunks and snowmen as discs, boulders, gift stacks and houses as boxes turned by their yaw).
   *  Items: {solid, ground, x, z, psi, hl, hw, r, y0, top, slope, run, bound}. */
  _scenery() {
    const S = SCENERY, l = [], low = this.minY - 50;
    const item = (solid, ground, x, z, psi, hl, hw, r, y0, top, slope, run) => ({ solid, ground, x, z, psi, hl, hw, r, y0, top, slope, run, bound: r > 0 && hl === 0 ? r : Math.hypot(hl, hw) });
    this.solids.forEach((s, n) => l.push(s.shape === 'rect' ? item(n, false, s.x, s.z, s.heading, s.hz, s.hx, 0, s.y0, s.y1, 0, 0) : item(n, false, s.x, s.z, 0, 0, 0, s.r, s.y0, s.y1, 0, 0)));
    for (const f of this.floors) {
      if (f.liftPeriod > 0 || f.trapPeriod > 0 || f.shape === 'ring') continue;
      if (!f.block && !['terrain', 'rock', 'stack'].includes(f.support)) continue;
      l.push(f.shape === 'rect' ? item(-1, true, f.x, f.z, f.heading, f.hz + S.skirt, f.hx + S.skirt, 0, low, f.y, 0, 0) : item(-1, true, f.x, f.z, 0, 0, 0, f.r + S.skirt, low, f.y, 0, 0));
      if (f.support === 'stack' && f.shape === 'rect') l.push(item(-1, false, f.x, f.z, f.heading, f.hz + S.bankMargin, f.hx + S.bankMargin, 0, low, Math.max(1.5, f.y - S.bankBelowTop), 0, 0));
    }
    for (const r of this.ramps) {
      const s = Math.sin(r.heading), c = Math.cos(r.heading), h = r.length * 0.5;
      l.push(item(-1, true, r.x + s * h, r.z - c * h, r.heading, h + S.skirt, r.width * 0.5 + S.skirt, 0, low, (r.y0 + r.y1) * 0.5, (r.y1 - r.y0) / r.length, h));
    }
    for (const sp of this.spirals) {
      const n = S.spiralSegments, da = sp.sweep / n, sg = sp.sweep >= 0 ? 1 : -1, hl = sp.radius * Math.sin(Math.abs(da) * 0.5), slope = (sp.y1 - sp.y0) / (Math.abs(sp.sweep) * sp.radius);
      for (let k = 0; k < n; k++) {
        const fm = (k + 0.5) / n, am = sp.a0 + sp.sweep * fm;
        l.push(item(-1, true, sp.cx + Math.sin(am) * sp.radius, sp.cz - Math.cos(am) * sp.radius, am + sg * Math.PI * 0.5, hl + 0.05, sp.width * 0.5 + S.skirt, 0, low, sp.y0 + (sp.y1 - sp.y0) * fm, slope, hl));
      }
    }
    const tr = this.elements.find((e) => e.code === PE.train);
    this.trainR = tr ? (tr.data.values.radius ?? 50) : 0; this.trainHalf = tr ? (tr.data.values.width ?? 5) * 0.5 + 0.3 : 0;
    for (const lm of this.data.landmarks || []) {
      if (lm.kind === 'trainTunnel' && tr) for (let sd = -1; sd <= 1; sd += 2) l.push(item(-1, false, (lm.x ?? 0) + sd * S.jambOffset * S.tunnelScale, lm.z ?? 0, 0, S.jambHalfZ * S.tunnelScale, S.jambHalfX * S.tunnelScale, 0, low, S.jambHeight * S.tunnelScale, 0, 0));
      else if (lm.kind === 'elfWorkshop' && this.radius >= 80) l.push(item(-1, false, (lm.x ?? 0) - 1, lm.z ?? 0, 0, 7.3, 3.3, 0, low, 10.8, 0, 0));
    }
    for (const d of this.decor) l.push(d.r > 0 ? item(-1, false, d.x, d.z, 0, 0, 0, d.r, low, d.top, 0, 0) : item(-1, false, d.x, d.z, -d.yaw, d.hz, d.hx, 0, low, d.top, 0, 0));
    this.scenery = l;
  }
  /** PopScenery.Item.TopAt */
  sceneryTop(it, x, z) { if (it.slope === 0) return it.top; const u = Math.min(it.run, Math.max(-it.run, (x - it.x) * Math.sin(it.psi) - (z - it.z) * Math.cos(it.psi))); return it.top + it.slope * u; }
  _inCutting(x, z) { return this.trainR > 0 && Math.abs(Math.hypot(x, z) - this.trainR) < this.trainHalf; }
  /** PopScenery.Stops: does the item stop a kart (centre kx kz, ground y) touching it at (x, z)? */
  sceneryStops(it, y, x, z, kx, kz) {
    if (it.ground) return !(this._inCutting(kx, kz) && this._inCutting(x, z)) && this.sceneryTop(it, x, z) > y + STEP_UP;
    return y + SCENERY.kartTop >= it.y0 && y <= it.top - 0.15;
  }

  _index() {
    const ext = this.radius + 12;
    this._x0 = -ext; this._z0 = -ext; this._w = Math.ceil(2 * ext / CELL);
    const w = this._w, lists = new Array(w * w);
    const add = (code, minX, minZ, maxX, maxZ) => {
      const ax = Math.min(w - 1, Math.max(0, Math.floor((minX - this._x0) / CELL))), bx = Math.min(w - 1, Math.max(0, Math.floor((maxX - this._x0) / CELL)));
      const az = Math.min(w - 1, Math.max(0, Math.floor((minZ - this._z0) / CELL))), bz = Math.min(w - 1, Math.max(0, Math.floor((maxZ - this._z0) / CELL)));
      for (let cz = az; cz <= bz; cz++) for (let cx = ax; cx <= bx; cx++) (lists[cz * w + cx] || (lists[cz * w + cx] = [])).push(code);
    };
    this.floors.forEach((f, i) => { const [a, b, c, d] = bounds(f); add(i, a, b, c, d); });
    this.ramps.forEach((r, i) => {
      const s = Math.sin(r.heading), c = Math.cos(r.heading), ex = r.x + s * r.length, ez = r.z - c * r.length, hw = r.width * 0.5;
      add((1 << 20) | i, Math.min(r.x, ex) - hw - 0.5, Math.min(r.z, ez) - hw - 0.5, Math.max(r.x, ex) + hw + 0.5, Math.max(r.z, ez) + hw + 0.5);
    });
    this.spirals.forEach((sp, i) => { const o = sp.radius + sp.width * 0.5 + 0.5; add((2 << 20) | i, sp.cx - o, sp.cz - o, sp.cx + o, sp.cz + o); });
    this._cells = lists;
  }

  _makeRt(p) {
    const e = p.data, v = (k, d) => (typeof e.values[k] === 'number' ? e.values[k] : d), sw = e.kind === 'swingArm', cannon = e.kind === 'snowballCannon';
    p.cx = e.x; p.cz = e.z; p.cy = p.y; p.heading = e.heading; p.tx = Math.sin(e.heading); p.tz = -Math.cos(e.heading); p.half = e.hx > 0 ? e.hx : 4;
    p.period = v('period', 3); p.phase = v('phase', 0); p.radius = v('radius', e.r > 0 ? e.r : 1.3); p.length = v('length', 5); p.omega = v('omega', 2.2); p.amp = v('amp', 1);
    p.speed = v('speed', cannon ? 16 : 6); p.cross = v('cross', 0); p.warn = v('warn', 1.2); p.life = v('life', 1.6); p.vy = v('vy', 10); p.height = v('height', 3);
    p.clear = v('clear', 1.6); p.baseAngle = v('baseAngle', sw ? Math.PI / 2 : 0); p.side = v('side', 1) >= 0 ? 1 : -1; p.thick = v('thick', sw ? 1.1 : 0.6);
    p.arms = sw ? 1 : Math.round(v('arms', 2));
    // as PopArenaModel.MakeRt: the swing arm swings (armAngleOf tests the kind) and the trapdoor opens for the first `open` of each period
    p.armKind = e.kind; p.open = v('open', 0.35); p.down = v('down', 0.6);
    p.mult = v('mult', e.kind === 'boostStrip' ? 1.3 : 0.65); p.dir = v('dir', 1);
  }

  _reachOf(p) {
    const e = p.data;
    switch (e.kind) {
      case 'train': return 0;
      case 'spinBlade': case 'swingArm': return p.length + p.thick + 3;
      case 'snowballCannon': { const nx = -p.tz, nz = p.tx, off = p.half + 1.6, mx = p.cx + nx * p.side * off, mz = p.cz + nz * p.side * off; return Math.hypot(mx - e.x, mz - e.z) + p.life * p.speed + p.radius + 3; }
      case 'icicle': return p.radius + 3;
      default: { const [a, b, c, d] = bounds(e); const hx = Math.max(Math.abs(a - e.x), Math.abs(c - e.x)), hz = Math.max(Math.abs(b - e.z), Math.abs(d - e.z)); return Math.hypot(hx, hz) + 3; }
    }
  }

  // ---------------- ground ----------------
  _lift(f, t) {
    if (f.liftPeriod <= 0) return f.y;
    const c = fr(t / f.liftPeriod + f.liftPhase), tri = c < 0.5 ? c * 2 : (1 - c) * 2, d = Math.min(0.45, Math.max(0, f.liftDwell));
    let s = Math.min(1, Math.max(0, (tri - d) / (1 - 2 * d))); s = s * s * (3 - 2 * s);
    return f.y + (f.liftY - f.y) * s;
  }
  trapIsOpen(f, t) { return f.trapPeriod > 0 && fr(t / f.trapPeriod + f.trapPhase) < f.trapOpen; }
  floorY(i, t) { return this._lift(this.floors[i], t); }

  /** The highest surface at (x, z) that is not above yMax (a kart passes y + StepUp): {has, y, kind, index, surface}. The result object is reused. */
  groundAt(x, z, yMax, dyn) {
    const out = this._g || (this._g = { has: false, y: 0, kind: -1, index: -1, surface: 0 });
    out.has = false;
    const cx = Math.floor((x - this._x0) / CELL), cz = Math.floor((z - this._z0) / CELL), w = this._w;
    if (cx < 0 || cz < 0 || cx >= w || cz >= w) return out;
    const list = this._cells[cz * w + cx];
    if (!list) return out;
    let best = -Infinity, kind = -1, idx = -1, sf = 0;
    const t = dyn ? dyn.t : 0;
    for (let n = 0; n < list.length; n++) {
      const code = list[n], k = code >> 20, i = code & 0xFFFFF;
      let y, s;
      if (k === 0) {
        const f = this.floors[i];
        if (!contains(f, x, z)) continue;
        if (f.trapPeriod > 0 && this.trapIsOpen(f, t)) continue;
        y = this._lift(f, t); s = f.surface;
      } else if (k === 1) { const r = this.ramps[i]; y = this._rampY(r, x, z); if (y === null) continue; s = r.surface; }
      else { const sp = this.spirals[i]; y = this._spiralY(sp, x, z); if (y === null) continue; s = sp.surface; }
      if (y > yMax || y <= best) continue;
      best = y; kind = k; idx = i; sf = s;
    }
    if (kind < 0) return out;
    if (dyn && this._plates.length) {
      for (const p of this._plates) {
        // a broken plate is cracked, slippery ice, never a hole (PopArenaModel.GroundAt)
        if (!dyn.plateBroken[p.el] || Math.abs(best - p.y) > 0.6) continue;
        const dx = x - p.x, dz = z - p.z;
        if (dx * dx + dz * dz <= p.r * p.r) { sf = 'ice'; break; }
      }
    }
    if (dyn) for (const ti of this._traps) {
      const tr = this.elements[ti];
      if (Math.abs(best - tr.y) > 0.6 || !(fr(dyn.t / Math.max(tr.period, 0.05) + tr.phase) < tr.open) || !contains(tr.data, x, z)) continue;
      return out;
    }
    out.has = true; out.y = best; out.kind = kind; out.index = idx; out.surface = surf(sf);
    return out;
  }
  _rampY(r, x, z) {
    const s = Math.sin(r.heading), c = Math.cos(r.heading), dx = x - r.x, dz = z - r.z, v = dx * s - dz * c, u = dx * c + dz * s;
    if (v < 0 || v > r.length || Math.abs(u) > r.width * 0.5) return null;
    return r.y0 + (r.y1 - r.y0) * (v / r.length);
  }
  _spiralY(sp, x, z) {
    const dx = x - sp.cx, dz = z - sp.cz, rho = Math.sqrt(dx * dx + dz * dz);
    if (Math.abs(rho - sp.radius) > sp.width * 0.5) return null;
    const ang = Math.atan2(dx, -dz);
    let rel = sp.sweep >= 0 ? wrap(ang - sp.a0) : wrap(sp.a0 - ang);
    if (rel < 0) rel += TAU;
    const f = rel / Math.abs(sp.sweep);
    if (f > 1) return null;
    return sp.y0 + (sp.y1 - sp.y0) * f;
  }
  /** PopArenaModel.SurfaceIn: the lowest surface top at (x, z) in (yLo, yHi], null when there is none. */
  surfaceIn(x, z, yLo, yHi, dyn) {
    const cx = Math.floor((x - this._x0) / CELL), cz = Math.floor((z - this._z0) / CELL), w = this._w;
    if (cx < 0 || cz < 0 || cx >= w || cz >= w) return null;
    const list = this._cells[cz * w + cx];
    if (!list) return null;
    const t = dyn ? dyn.t : 0;
    let best = null;
    for (let n = 0; n < list.length; n++) {
      const code = list[n], k = code >> 20, i = code & 0xFFFFF;
      let y;
      if (k === 0) { const f = this.floors[i]; if (!contains(f, x, z) || (f.trapPeriod > 0 && this.trapIsOpen(f, t))) continue; y = this._lift(f, t); }
      else if (k === 1) { y = this._rampY(this.ramps[i], x, z); if (y === null) continue; }
      else { y = this._spiralY(this.spirals[i], x, z); if (y === null) continue; }
      if (y > yLo && y <= yHi && (best === null || y < best)) best = y;
    }
    return best;
  }
  /** PopArenaModel.GradeAt: rise per metre [along x, along z] of the ground g ({has, kind, index}) at (x, z). */
  gradeAt(g, x, z) {
    if (!g.has) return [0, 0];
    if (g.kind === 1) { const r = this.ramps[g.index], k = (r.y1 - r.y0) / r.length; return [k * Math.sin(r.heading), -k * Math.cos(r.heading)]; }
    if (g.kind === 2) {
      const sp = this.spirals[g.index], dx = x - sp.cx, dz = z - sp.cz, r2 = Math.max(dx * dx + dz * dz, 1);
      const k = (sp.y1 - sp.y0) / Math.abs(sp.sweep) * (sp.sweep >= 0 ? 1 : -1) / r2;
      return [-dz * k, dx * k];
    }
    return [0, 0];
  }
  /** PopArenaModel.Blocks: can a kart with its ground (flying: its wheels) at y not move from (x0, z0) to (x1, z1)? The side of a surface more than a
   *  step (flying: LAND_REACH) above it and below its roof that was not at the old spot, or, on the ground, a ramp rising along the move steeper than MAX_CLIMB_GRADE. */
  blocks(x0, z0, y, x1, z1, grounded, dyn) {
    const lo = y + (grounded ? STEP_UP : LAND_REACH), hi = y + KART_ROOF;
    if (this.surfaceIn(x1, z1, lo, hi, dyn) !== null && this.surfaceIn(x0, z0, lo, hi, dyn) === null) return true;
    if (!grounded) return false;
    const g = this.groundAt(x1, z1, y + STEP_UP, dyn);
    if (!g.has || g.kind === 0 || g.y <= y) return false;
    const [gx, gz] = this.gradeAt(g, x1, z1), dx = x1 - x0, dz = z1 - z0, l = Math.sqrt(dx * dx + dz * dz);
    return l > 1e-5 && (gx * dx + gz * dz) > MAX_CLIMB_GRADE * l;
  }
  /** True when a block floor above the kart covers this spot. */
  blockedBelow(x, z, y) {
    for (const f of this.floors) if (f.block && f.y > y + 0.8 && contains(f, x, z)) return true;
    return false;
  }
  /** The surface the kart drives on at (x, z, y): a zone that lies over it wins. */
  surfaceAt(x, z, y, g) {
    let s = g.has ? g.surface : 0;
    for (const z0 of this.zones) if (y >= z0.yMin && y <= z0.yMax && zoneContains(z0, x, z)) s = surf(z0.surface);
    return s;
  }
  solidPose(s, t) {
    if (s.spin === 0) return [s.x, s.z, s.heading];
    const a = s.spin * t, c = Math.cos(a), sn = Math.sin(a);
    return [s.x * c - s.z * sn, s.x * sn + s.z * c, s.heading + a];
  }
  boxPos(b, t) {
    if (b.spin === 0) return [b.x, b.z];
    const a = b.spin * t, c = Math.cos(a), s = Math.sin(a);
    return [b.x * c - b.z * s, b.x * s + b.z * c];
  }
  /** Radius of the open zone at the fraction of the time limit (the same rule the sim uses with ticks). */
  closedRadius(frac) { let r = this.radius; for (const c of this.closings) if (frac >= c.at) r = Math.min(r, c.r); return r; }
}

// ---------------- the element functions of Pop that are not in rallyelements.js ----------------
export const pressStamping = (e, t) => {
  const p = Math.max(e.period, 0.5), rel = t + e.phase * p, cycle = Math.floor(rel / p), c = rel - cycle * p;
  return { on: c >= e.warn && c < e.warn + 0.35, cycle, phase: c };
};
/** Angles (clockwise from north) of the train cars (JinglePop.TrainCarAngles). */
export function trainCarAngles(d, t) {
  const v = (k, df) => (typeof d.values[k] === 'number' ? d.values[k] : df);
  const R = v('radius', 50), head = v('omega', 0.16) * t, len = v('carLength', 7), gap = v('gap', 1.2), dir = v('omega', 0.16) >= 0 ? 1 : -1, cars = Math.trunc(v('cars', 6));
  const a = [];
  for (let c = 0; c < cars; c++) a.push(wrap(head - dir * c * (len + gap) / R - dir * (len * 0.5) / R));
  return a;
}
export function trainHits(d, t, x, z) {
  const v = (k, df) => (typeof d.values[k] === 'number' ? d.values[k] : df);
  const R = v('radius', 50), width = v('width', 5), rho = Math.sqrt(x * x + z * z);
  if (Math.abs(rho - R) > width * 0.5 + 0.7) return false;
  const ang = Math.atan2(x, -z), head = v('omega', 0.16) * t, cars = Math.trunc(v('cars', 6)), len = v('carLength', 7), gap = v('gap', 1.2), dir = v('omega', 0.16) >= 0 ? 1 : -1;
  for (let c = 0; c < cars; c++) {
    const centre = head - dir * c * (len + gap) / R - dir * (len * 0.5) / R;
    if (Math.abs(wrap(ang - centre)) < (len * 0.5 + 0.8) / R) return true;
  }
  return false;
}

// Arms and blades as the sim computes them (RallyElementRt.ArmAngle): swing arms swing, blades spin.
export const armAngleOf = (e, t) => (e.armKind === 'swingArm'
  ? e.baseAngle + e.amp * Math.sin(TAU * (t / Math.max(e.period, 0.05) + e.phase))
  : e.baseAngle + e.omega * t + TAU * e.phase);
/** JinglePop.ArmRate: d armAngleOf / dt (rad/s). */
export const armRateOf = (e, t) => (e.armKind === 'swingArm'
  ? e.amp * TAU / Math.max(e.period, 0.05) * Math.cos(TAU * (t / Math.max(e.period, 0.05) + e.phase))
  : e.omega);
/** JinglePop.ArmRadius: the radius of an arm's capsule, half the drawn thickness max(0.5, 1.4 thick). */
export const armRadius = (thick) => Math.max(0.25, 0.7 * thick);
/** JinglePop.ArmCount: a blade has at least one arm (as drawn). */
export const armCount = (e) => Math.max(1, e.arms);
export function armEndOf(e, t, arm) {
  const a = e.heading + armAngleOf(e, t) + arm * TAU / Math.max(1, e.arms);
  return [e.cx + Math.sin(a) * e.length, e.cz - Math.cos(a) * e.length];
}
function distSeg(px, pz, ax, az, bx, bz) {
  const dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz, t = l2 > 1e-9 ? Math.min(1, Math.max(0, ((px - ax) * dx + (pz - az) * dz) / l2)) : 0;
  return Math.hypot(ax + dx * t - px, az + dz * t - pz);
}
export function armHitsOf(e, t, x, z) {
  const reach = e.thick + 0.85;
  for (let a = 0; a < e.arms; a++) { const [ex, ez] = armEndOf(e, t, a); if (distSeg(x, z, e.cx, e.cz, ex, ez) < reach) return true; }
  return false;
}
