// Party Elephant phone page: the "full models" of the Rally and Pop views — the TV's own textured Blender glb files (cars with turning
// wheels, Santa's sleigh team with its fly_loop, presents, gift and item boxes, the Pop train) drawn with glb.js's PBR program in place of
// the procedural meshes, on phones that gpucaps.js finds capable. The light meshes stay the fallback: a model is drawn only once it has
// loaded (until then, and when anything fails, the view draws its own mesh), and a view that runs too slowly drops back to light for good.
//
// Placement follows the procedural meshes and the TV (ModelRegistry / KartWheelModels / SantaFlyover): a model is fitted by MODEL_SPECS
// (height or box, anchored at its bottom or centre, the glb's +Z front turned to the scene's -Z) and then drawn with the exact transform the
// view gives its own mesh (sim position, yaw, pitch, roll, scale), so nothing moves relative to the light version.
//
//   const fm = createFullModels(gl, { game: 'rally' });     // null when this phone uses the light meshes
//   per frame: fm.frame({ VP, cam, sun, ... }, dt, t);  fm.kart(...) / fm.fit(key, ...) return false when the view must draw its own mesh
import { mIdent, mMul, mTRS, qAxis, qMul, Geo, hex } from './gl3d.js';
import { loadGlb, glbRenderer, mTranslate, glbStats } from './glb.js';
import { modelsMode, demoteModels, FrameWatch } from './gpucaps.js';

const DIR = (f) => new URL('../models/rally/' + f, import.meta.url).href;
/** The TV's avatar models (game/assets/characters/<id>.glb, served at /models/characters/). */
const AVATAR_DIR = (id) => new URL('../models/characters/' + id + '.glb', import.meta.url).href;
const AVATAR_ID = /^[fm]-(cool|cute|evil)-\d\d$/;
/**
 * The avatar in the driver's seat (origin on the car's DriverSeat, the avatar's +Z front turned to the car's front), posed once in the TV's "hold"
 * clip (hands on the wheel). Larger than on the TV (Rally 0.5, Pop 0.8 with the legs sunk into the hull): the phone's chase camera sits low behind
 * the car, where a TV-sized driver hides behind the seat back; at 0.85 the head and hair clear it, as the simple driver's head does.
 */
export const AVATAR_SEAT = { rally: { scale: 0.85, lift: -0.15 }, pop: { scale: 0.85, lift: -0.15 } };
const CAR_FILES = ['car_dasher', 'car_gingersnap', 'car_snowplow', 'car_comet_sled', 'car_windup', 'car_big_stocking'];
const WHEELS = ['Wheel_FL', 'Wheel_FR', 'Wheel_RL', 'Wheel_RR'];
/** Beyond this distance (m) a rival kart is drawn light (the fog is near; ~ the TV's 38 m near range plus margin). */
export const KART_FULL_RANGE = 55;

/**
 * Model specs. url: the glb (null: no model yet, the light mesh is kept — the Pop train wagon until its model lands; set `url` and it plugs in).
 * height: uniform scale to this height (m) | fit: [x, y, z] box | scale: plain factor; anchor: 'bottom' (origin on the ground) or 'center';
 * yaw: turn of the glb (default half a turn: glb +Z front -> scene -Z); split / root / opaqueGlass: glb.js load options.
 */
export const MODEL_SPECS = {
  car: { files: CAR_FILES, split: WHEELS, root: 'exhaust', opaqueGlass: true, skip: ['Outline'] },
  // a player's avatar (key 'av:<avatar id>'): the TV's skinned chibi baked in the first frame of hold_loop; High quality only (opts.avatars)
  avatar: { skinPose: { clip: 'hold_loop', t: 0 }, yaw: Math.PI },
  // SantaFlyover: the sleigh glb at 1.7 (Rally) / 1.3 (Pop) scale, origin at the sleigh, the team ahead along glTF +Z, clip fly_loop
  // the 512 px tier takes the TV's far LOD (same nodes and fly_loop; ~45k drawn triangles instead of ~174k with the reindeer instanced)
  // the static Harness is its own part so the team can hide it: the reindeer pairs follow the curve one by one (fitTeam) and the straps are drawn between them
  sleigh: { url: DIR('sky_santa_sleigh.glb'), lite: DIR('sky_santa_sleigh_lod.glb'), scale: { rally: 1.7, pop: 1.3 }, yaw: Math.PI, clip: 'fly_loop', split: ['Harness'] },
  // SantaFlyover.Present: the boost gift box fitted to 1.3 m (largest side), footprint centred, bottom on the origin
  present: { url: DIR('wk_gift_box_boost.glb'), maxSide: 1.3, anchor: 'bottom', center: true, yaw: Math.PI },
  // item boxes (Pop TV: ModelRegistry itemBox = wk_gift_box_boost) and the gift-box elements (wk_gift_box_spin / boost / sticky, by index):
  // unit size (1 m tall, centred) so the view's own scale (1.3 m item box, 1.2 m Pop gift) applies as it does to its cube
  itemBox: { url: DIR('wk_gift_box_boost.glb'), height: 1, anchor: 'center', center: true, yaw: Math.PI },
  gift0: { url: DIR('wk_gift_box_spin.glb'), height: 1, anchor: 'center', center: true, yaw: Math.PI },
  gift1: { url: DIR('wk_gift_box_boost.glb'), height: 1, anchor: 'center', center: true, yaw: Math.PI },
  gift2: { url: DIR('wk_gift_box_sticky.glb'), height: 1, anchor: 'center', center: true, yaw: Math.PI },
  // the Pop train (PopElementsScene.BuildTrain / ModelRegistry trainLoco: 4.6 m tall, 0.3 m above the track): wagons keep their light box until a model is set
  trainLoco: { url: DIR('prop_locomotive.glb'), height: 4.6, anchor: 'bottom', yaw: Math.PI },
  trainWagon: { url: null, height: 4.0, anchor: 'bottom', yaw: Math.PI },
  // the gift parachute (SantaFlyover.MakeGift): prop_gift_chute.glb as exported (attach point at its origin), 1.25 m above the present's root
  chute: { url: DIR('prop_gift_chute.glb'), yaw: 0, offset: [0, 1.25, 0] },
};

/** The driver drawn on a full car (the light kart's simplified driver, in the slot's second colour; origin on the car's DriverSeat). */
export function buildDriverGeo() {
  const g = new Geo(), T2 = [1, 1, 1, 0.7], T1 = [1, 1, 1, 0.4], skin = hex('F2C9A0'), red = hex('F2364B'), white = hex('FFF6E5');
  g.box([0.5, 0.55, 0.38], [0, 0.32, 0.02], T2);
  g.sphere(0.27, [0, 0.82, 0], [skin[0], skin[1], skin[2], 1], [1, 1, 1], 10);
  g.cyl(0.02, 0.27, 0.42, [0, 1.2, 0.03], [red[0], red[1], red[2], 1], 8, [-8, 0, 0]);
  g.sphere(0.08, [0, 1.44, 0.1], [white[0], white[1], white[2], 1], [1, 1, 1], 6);
  g.box([0.5, 0.1, 0.1], [0, 1.02, -0.2], T1);
  return g;
}

const M1 = new Float32Array(16), M2 = new Float32Array(16), M3 = new Float32Array(16);

/**
 * The full-model set of one view, or null when this phone draws the light meshes (gpucaps.modelsMode, `opts.mode` to force).
 * opts: { game: 'rally'|'pop', mode, log(msg) }
 */
export function createFullModels(gl, opts = {}) {
  const decision = opts.mode ? { ...modelsMode(), mode: opts.mode, why: 'option' } : modelsMode();
  const isGl2 = typeof WebGL2RenderingContext !== 'undefined' && gl instanceof WebGL2RenderingContext;
  if (decision.mode !== 'full' || !isGl2) return null;
  const game = opts.game || 'rally';
  // the players' own avatars in the cars: on High (the 1024 px tier) unless the view says otherwise; Standard keeps the simple driver
  const avatarsOn = opts.avatars ?? decision.tex === 1024;
  const log = opts.log || ((m) => console.info('[models]', m));
  let r;
  try { r = glbRenderer(gl); } catch (e) { log('PBR program failed: ' + e.message); return null; }
  const models = new Map();        // key -> { state: 'queued'|'loading'|'ready'|'failed', model, fit }
  const queue = [];
  let busy = false, off = false, time = 0, frameSet = false, slowHinted = false;
  const watch = new FrameWatch(4);
  const t0 = performance.now();
  const loadLog = [];

  function pump() {
    if (busy || off) return;
    const key = queue.shift();
    if (!key) return;
    const e = models.get(key);
    busy = true; e.state = 'loading';
    const spec = specOf(key);
    const started = performance.now(), bytes0 = glbStats.bytes;
    loadGlb(gl, spec.url, { split: spec.split, root: spec.root, opaqueGlass: spec.opaqueGlass, skip: spec.skip, skinPose: spec.skinPose, texSize: decision.tex })
      .then((m) => {
        e.model = m; e.fit = fitMatrix(m, spec); e.state = 'ready';
        if (spec.split === WHEELS) e.car = carInfo(m);
        watch.hold(3);
        const kb = Math.round((glbStats.bytes - bytes0) / 1024);
        loadLog.push({ key, kb, ms: Math.round(performance.now() - started), tris: m.tris, draws: m.draws });
        log(`${key}: ${m.tris} tris in ${m.draws} draws, ${kb} KB new, ${Math.round(performance.now() - started)} ms`);
      })
      .catch((err) => { e.state = 'failed'; log(`${key} failed: ${err && err.message}`); })
      .finally(() => { busy = false; pump(); });
  }
  function specOf(key) {
    if (key.startsWith('car')) { const i = +key.slice(3); return { ...MODEL_SPECS.car, url: DIR(CAR_FILES[i] + '.glb') }; }
    if (key.startsWith('av:')) { const id = key.slice(3); return { ...MODEL_SPECS.avatar, url: AVATAR_ID.test(id) ? AVATAR_DIR(id) : null }; }
    const spec = MODEL_SPECS[key];
    return spec && spec.lite && decision.tex !== 1024 ? { ...spec, url: spec.lite } : spec;
  }
  /** The model of a key once it is on the GPU (null before; the first ask queues it, `first` puts it at the front). */
  function get(key, first = false) {
    if (off) return null;
    let e = models.get(key);
    if (!e) {
      const spec = specOf(key);
      e = { state: spec && spec.url ? 'queued' : 'failed', model: null, fit: null };
      models.set(key, e);
      if (e.state === 'queued') { if (first) queue.unshift(key); else queue.push(key); pump(); }
    }
    return e.state === 'ready' ? e : null;
  }

  /** Per-frame lighting (glbRenderer.setFrame) and the frame-time watch: too slow for WATCH_SECONDS -> light for good (stored). */
  function frame(f, dt, t) {
    time = t;
    r.setFrame(f); frameSet = true;
    if (!off && !slowHinted && watch.feed(dt)) {
      if (decision.manual) {
        // the player chose this level: keep it, only suggest a lower one (opts.onSlow shows a small hint)
        slowHinted = true;
        log(`slow (${(1000 / watch.avg).toFixed(0)} fps) with the chosen level: kept, hint shown`);
        if (opts.onSlow) opts.onSlow();
      } else {
        off = true;
        demoteModels('slow');
        log(`too slow (${(1000 / watch.avg).toFixed(0)} fps): light models from now on`);
        if (opts.onDemote) opts.onDemote();
      }
    }
  }

  const prevProg = () => gl.getParameter(gl.CURRENT_PROGRAM);
  /** Draws a model with world matrix W; restores the caller's program. */
  function drawModel(e, W, o) {
    if (!frameSet) return false;
    const prog = prevProg();
    r.begin();
    r.draw(e.model, W, o);
    r.end(prog);
    return true;
  }

  /** The view's transform (drawAt): T(t) * Ry(-yaw) * Rx(pitch) * Rz(roll) * S(scale). */
  function viewMatrix(out, t, yaw, pitch, scale, roll = 0) {
    let q = qAxis(0, 1, 0, -yaw);
    if (pitch) q = qMul(q, qAxis(1, 0, 0, pitch));
    if (roll) q = qMul(q, qAxis(0, 0, 1, roll));
    return mTRS(out, t, q, scale);
  }

  return {
    decision,
    get off() { return off; },
    get loaded() { return [...models.entries()].filter(([, e]) => e.state === 'ready').map(([k]) => k); },
    loadLog,
    get time() { return time; },
    renderer: r,
    frame,
    /** Starts loading the given keys in order (e.g. ['car0', 'sleigh']). */
    prefetch(keys) { for (const k of keys) get(k); },
    has(key) { return !!get(key); },
    /**
     * A model in place of the view's own mesh drawn with drawAt(mesh, t, yaw, pitch, scale, …, roll): false when it is not ready (the view
     * draws its mesh). o: glbRenderer options (alpha, fade, time, tint) plus `scaleOverride` (number: the spec's own scale wins).
     */
    fit(key, t, yaw, pitch, scale, o = {}) {
      const e = get(key);
      if (!e) return false;
      const spec = specOf(key);
      const s = typeof spec.scale === 'object' ? spec.scale[game] ?? 1 : spec.scale ?? (o.ownScale === false ? 1 : scale);
      viewMatrix(M1, t, yaw, pitch, s, o.roll || 0);
      mMul(M2, M1, e.fit);
      return drawModel(e, M2, { time: o.time ?? time, clip: spec.clip, ...o });
    },
    /** The spec's own scale of a key in this game (1 when it has none). */
    scaleOf(key) { const spec = specOf(key); return spec && typeof spec.scale === 'object' ? spec.scale[game] ?? 1 : spec?.scale ?? 1; },
    /**
     * Santa's team as a chain (santa3d.js teamPose): every part under a group's nodes (Deer1.., Rudolph) is drawn from that group's origin and
     * heading, the rest (sleigh, Santa, sack) from group 0; the static Harness is hidden (the view draws the straps). False when not ready.
     */
    fitTeam(key, team, o = {}) {
      const e = get(key);
      if (!e) return false;
      if (!e.groupOf) {
        // part index -> team group, from the nearest ancestor-or-self node named in the spec
        const A = e.model._anim, byNode = new Map();
        team.spec.groups.forEach((g, gi) => { for (const nm of g.nodes || []) A.nodes.forEach((n, i) => { if (n.name === nm) byNode.set(i, gi); }); });
        e.groupOf = new Int8Array(e.model.parts.length);
        for (const p of e.model.parts) { let g = 0; for (let i = p.node; i >= 0; i = A.parent[i]) if (byNode.has(i)) { g = byNode.get(i); break; } e.groupOf[p.index] = g; }
        e.groupM = team.spec.groups.map(() => new Float32Array(16));
        e.hide = new Set(['Harness']);
      }
      team.groups.forEach((g, i) => { viewMatrix(M1, g.origin, g.yaw, g.pitch, team.scale, g.roll); mMul(e.groupM[i], M1, e.fit); });
      const spec = specOf(key);
      return drawModel(e, e.groupM[0], { time: o.time ?? time, clip: spec.clip, hide: e.hide, partBase: (p) => e.groupM[e.groupOf[p.index]], ...o });
    },
    /**
     * A car: kt {x, y, z, h, car, id}, slot colours {a, b, tone}, pitch, roll; the wheels turn with the view's WheelTracker. Returns the driver seat
     * in world space ({x, y, z}) when drawn, else null (not loaded, too far, or light mode: the view draws its light kart).
     */
    kart(kt, colors, pitch, roll, wheels, own, wdt, camDist, o = {}) {
      if (!own && camDist > KART_FULL_RANGE) return null;
      const e = get('car' + (kt.car | 0), own);
      if (!e) return null;
      const c = e.car;
      const w = wheels.step(own ? -1 : kt.id, kt.x, kt.z, kt.h, wdt, c.radius);
      viewMatrix(M1, [kt.x, kt.y, kt.z], kt.h, pitch, 1, roll);
      mMul(M2, M1, e.fit);
      const steer = qAxis(0, 1, 0, -w.steer), spin = qAxis(1, 0, 0, -w.spin);
      const pose = (name, p) => mTRS(M3, [0, 0, 0], p.pivot[2] < c.midZ ? qMul(steer, spin) : spin, 1);
      if (!drawModel(e, M2, { tint: colors.a, tint2: colors.b, pattern: colors.tone || 0, pose, ...o })) return null;
      const s = c.seat;
      const x = M2[0] * s[0] + M2[4] * s[1] + M2[8] * s[2] + M2[12], y = M2[1] * s[0] + M2[5] * s[1] + M2[9] * s[2] + M2[13], z = M2[2] * s[0] + M2[6] * s[1] + M2[10] * s[2] + M2[14];
      return { x, y, z };
    },
    /** Whether this view draws the players' avatars (High quality). */
    get avatars() { return avatarsOn; },
    /**
     * A player's avatar in the seat that kart() returned (world space), turned and tilted with the car: false when avatars are off, the id has
     * no model or it is not loaded yet (the view draws its simple driver). o: glbRenderer options (alpha, fade).
     */
    avatar(avatarId, seat, yaw, pitch, roll, o = {}) {
      if (!avatarsOn || !avatarId) return false;
      const e = get('av:' + avatarId);
      if (!e) return false;
      const st = AVATAR_SEAT[game] || AVATAR_SEAT.rally;
      viewMatrix(M1, [seat.x, seat.y + st.lift, seat.z], yaw, pitch, st.scale, roll);
      mMul(M2, M1, e.fit);
      return drawModel(e, M2, o);
    },
    stats() {
      return { mode: 'full', why: decision.why, tex: decision.tex, off, loaded: this.loaded.length, queued: queue.length + (busy ? 1 : 0), draws: r.drawn, tris: Math.round(r.tris), kb: Math.round(glbStats.bytes / 1024), sinceMs: Math.round(performance.now() - t0) };
    },
    resetStats() { r.resetStats(); },
    destroy() { off = true; for (const e of models.values()) if (e.model) e.model.destroy(); models.clear(); },
  };
}

/** Wheel radius, the front / rear split and the driver seat of a car glb. */
function carInfo(m) {
  let rsum = 0, n = 0, zs = [];
  for (const name of WHEELS) {
    const p = m.partByName.get(name);
    if (!p) continue;
    rsum += Math.max(p.max[1] - p.min[1], p.max[2] - p.min[2]) / 2; n++;
    zs.push(p.pivot[2]);
  }
  const seat = m.socket('DriverSeat') || m.socket('Seat') || [0, 0.45, 0.1];
  return { radius: n ? Math.max(0.15, rsum / n) : 0.35, midZ: zs.length ? zs.reduce((a, b) => a + b, 0) / zs.length : 0, seat };
}

/** The local fit of a model (scale to its height / box / largest side, anchor, footprint centre, yaw), as a 4x4. Cars: lifted so the tyres rest on the road (RallyKartModels.Lift). */
function fitMatrix(m, spec) {
  const b = m.bounds;
  let s = [1, 1, 1];
  if (spec.fit) s = [spec.fit[0] / Math.max(0.01, b.size[0]), spec.fit[1] / Math.max(0.01, b.size[1]), spec.fit[2] / Math.max(0.01, b.size[2])];
  else if (spec.height) { const k = spec.height / Math.max(0.01, b.size[1]); s = [k, k, k]; }
  else if (spec.maxSide) { const k = spec.maxSide / Math.max(0.01, b.size[0], b.size[1], b.size[2]); s = [k, k, k]; }
  const cx = spec.center || spec.fit ? b.center[0] : 0, cz = spec.center || spec.fit ? b.center[2] : 0;
  let cy = 0;
  if (spec.anchor === 'bottom') cy = b.min[1];
  else if (spec.anchor === 'center') cy = b.center[1];
  else if (spec.split === WHEELS) cy = -Math.max(0, -b.min[1] - 0.05);   // a car: RallyKartModels.Lift
  const yaw = spec.yaw ?? 0;
  const R = mTRS(new Float32Array(16), spec.offset || [0, 0, 0], qAxis(0, 1, 0, yaw), s);
  return mMul(new Float32Array(16), R, mTranslate([-cx, -cy, -cz]));
}
void mIdent;
