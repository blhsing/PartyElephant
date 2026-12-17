// Party Elephant phone page: the "full models" of the Rally and Pop views — the TV's own textured Blender glb files (cars with turning
// wheels, Santa's sleigh team with its fly_loop, presents, gift and item boxes, the Pop train) drawn with glb.js's PBR program in place of
// the procedural meshes, on every phone with WebGL2 unless the player picked the Basic level (gpucaps.js). Two variants of every model:
//   full  the TV's glb with its textures (High: 1024 px, Standard: the 512 px copies) and the avatars posed from their skinned glb
//   low   (key suffix '@low') the TV's far-LOD glb where there is one (cars, sleigh), the decimated pre-posed avatars (characters/lod/), all
//         drawn untextured in their textures' mean colours (textures/flat_colors.json) with glb.js's cheaper lite program
// The Low graphics level draws only the low variant; High and Standard draw it for rivals beyond KART_FULL_RANGE and while a full model
// loads. A view that runs too slowly on High / Standard switches to low in place (stored). The procedural mesh is drawn only for a
// model that is not on the GPU yet in either variant (the first seconds) or failed to load.
//
// Placement follows the procedural meshes and the TV (ModelRegistry / KartWheelModels / SantaFlyover): a model is fitted by MODEL_SPECS
// (height or box, anchored at its bottom or centre, the glb's +Z front turned to the scene's -Z) and then drawn with the exact transform the
// view gives its own mesh (sim position, yaw, pitch, roll, scale), so nothing moves relative to the light version.
//
//   const fm = createFullModels(gl, { game: 'rally' });     // null when this phone uses the light meshes
//   per frame: fm.frame({ VP, cam, sun, ... }, dt, t);  fm.kart(...) / fm.fit(key, ...) return false when the view must draw its own mesh
import { mIdent, mMul, mTRS, qAxis, qMul, Geo, hex } from './gl3d.js';
import { loadGlb, prepareGlb, uploadGlb, uploadGlbQueued, glbRenderer, mTranslate, glbStats } from './glb.js';
import { modelCache } from './modelcache.js';
import { modelsMode, demoteModels, FrameWatch } from './gpucaps.js';
import { wheelLift, groundNormal } from './kartfx.js';

const DIR = (f) => new URL('../models/rally/' + f, import.meta.url).href;
/** The TV's avatar models (game/assets/characters/<id>.glb, served at /models/characters/). */
const AVATAR_DIR = (id) => new URL('../models/characters/' + id + '.glb', import.meta.url).href;
/** The low variant of an avatar: posed in hold_loop's first frame, decimated to ~2k triangles, 256 px atlas (assets-src/characters/phone_lod.py). */
const AVATAR_LOD_DIR = (id) => new URL('../models/characters/lod/' + id + '.glb', import.meta.url).href;
/** Mean colour / ORM of every library texture (tools/phone_texture_means.py): the low variant's flat colours. */
const FLAT_URL = DIR('textures/flat_colors.json');
let flatColors = null;
function loadFlatColors() {
  return (flatColors ||= fetch(FLAT_URL).then((r) => (r.ok ? r.json() : {})).catch(() => ({})));
}
const AVATAR_ID = /^[fm]-(cool|cute|evil)-\d\d$/;
/**
 * The avatar in the driver's seat (the avatar's +Z front turned to the car's front), posed once in the TV's "hold" clip (hands on the wheel), as on
 * the TV (KartFit, game/src/Minigames/Common/Logic/KartFit.cs): scale DRIVER_SCALE (the avatar's own ~1 m), its origin (between the feet) above the
 * car's DriverSeat at DRIVER_RIM[car] + 0.05 - 0.45 x scale, so the shoulders stand 5 cm above the cockpit rim and the big chibi head clears the car.
 * DRIVER_RIM: the cockpit rim beside the hips of each car (m above the road), measured from the glb files (web/test/kart-fit-test.mjs checks it).
 */
export const DRIVER_SCALE = 1.0;
export const DRIVER_RIM = [0.72, 0.68, 0.78, 0.73, 0.74, 0.79];
export const driverFeet = (car) => DRIVER_RIM[Math.max(0, Math.min(DRIVER_RIM.length - 1, car | 0))] + 0.05 - 0.45 * DRIVER_SCALE;
export const CAR_FILES = ['car_dasher', 'car_gingersnap', 'car_snowplow', 'car_comet_sled', 'car_windup', 'car_big_stocking'];
const WHEELS = ['Wheel_FL', 'Wheel_FR', 'Wheel_RL', 'Wheel_RR'];
/** Beyond this distance (m) a rival kart and its driver are drawn in the low variant (the fog is near; ~ the TV's 38 m near range plus margin). */
export const KART_FULL_RANGE = 55;
/** The pixel-ratio cap of the views on the Low level (High / Standard: 2). */
export const LOW_DPR = 1.5;

/**
 * The moving parts of the item models (their own nodes in the glb, the TV's RallyItemArt.Rig / PopItemArt.Part): each is drawn about its node's
 * origin and posed by the view (fit(..., { pose(name) -> 4x4 about the pivot, in the glb's own axes })): wings flap, the jack's lid, crank,
 * spring and head, the bell's clapper.
 */
export const ITEM_PARTS = {
  itRobin: ['WingL', 'WingR'], itOwl: ['WingL', 'WingR'], itJack: ['Lid', 'Crank', 'Spring', 'Head'], itBell: ['Clapper'],
  popRobin: ['Wing_L', 'Wing_R'], popJack: ['Lid', 'Head'],
};

const PM = new Float32Array(16), Q0 = [0, 0, 0, 1], O0 = [0, 0, 0];
/** A part's pose for fit(..., { pose }): the quaternion q about its pivot, then moved by off (m) and scaled by s (number or [x, y, z]). The
 *  matrix is reused: glb.js uses it at once. */
export const partMatrix = (q = Q0, off = O0, s = 1) => mTRS(PM, off, q, s);
/** A rotation of `a` rad about the glb's own X, Y or Z axis (quaternion). */
export const qX = (a) => qAxis(1, 0, 0, a), qY = (a) => qAxis(0, 1, 0, a), qZ = (a) => qAxis(0, 0, 1, a);

/**
 * Model specs. url: the glb (null: no model yet, the light mesh is kept — the Pop train wagon until its model lands; set `url` and it plugs in).
 * height: uniform scale to this height (m) | fit: [x, y, z] box | scale: plain factor; anchor: 'bottom' (origin on the ground) or 'center';
 * yaw: turn of the glb (default half a turn: glb +Z front -> scene -Z); split / root / opaqueGlass: glb.js load options.
 */
export const MODEL_SPECS = {
  // the low variant: the TV's far LOD (car_<name>_lod.glb, ~2.1k triangles instead of ~6.5k, same Wheel_* / DriverSeat nodes)
  car: { files: CAR_FILES, split: WHEELS, root: 'exhaust', opaqueGlass: true, skip: ['Outline'] },
  // a player's avatar (key 'av:<avatar id>'): the TV's skinned chibi baked in the first frame of hold_loop, on every level (opts.avatars: false to hide)
  avatar: { skinPose: { clip: 'hold_loop', t: 0 }, yaw: Math.PI },
  // SantaFlyover: the sleigh glb at 1.7 (Rally) / 1.3 (Pop) scale, origin at the sleigh, the team ahead along glTF +Z, clip fly_loop
  // the 512 px tier and the low variant take the TV's far LOD (same nodes and fly_loop; ~45k drawn triangles instead of ~174k with the reindeer instanced)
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
  // Jingle Rally's item boxes (RallyItemBoxes.cs, rallyboxes.js): the seven wrapping styles and the red / white risky box of the shortcuts, at their
  // own size (0.92 m, 1.1 m with the bow), origin on the road at the footprint centre
  ...Object.fromEntries([0, 1, 2, 3, 4, 5, 6].map((i) => ['rallyBox' + i, { url: DIR(`rally_itembox_${i}.glb`), anchor: 'bottom', yaw: 0 }])),
  rallyBoxRisky: { url: DIR('rally_itembox_risky.glb'), anchor: 'bottom', yaw: 0 },
  // Jingle Rally's items and kart effects (RallyItemsLayer / RallyKartFx): the TV's textured Blender models at their own size (metres, the base on
  // the origin, the front along glTF +Z like the TV's rigs); rallyitems3d.js draws its light mesh while one loads or on the light level
  ...Object.fromEntries(Object.entries({ itSnowball: 'it_snowball', itCurling: 'it_curling_stone', itRobin: 'it_robin', itOwl: 'it_snow_owl', itCane: 'it_candy_cane',
    itJack: 'it_jack_box', itBell: 'it_golden_bell', itStar: 'it_star_lod', itMistletoe: 'it_mistletoe', itPudding: 'it_pudding', itPrankFace: 'it_prank_face' })
    .map(([k, f]) => [k, { url: DIR(f + '.glb'), yaw: Math.PI, split: ITEM_PARTS[k] }])),
  // Jingle Pop's items, guards and talent pieces (PopProjectiles / PopKartRig / PopItemArt, assets-src/rally/pop_*.py): the TV's textured Blender
  // models at their own size (metres, the front along glTF +Z); bottom-anchored ones stand on the origin, the rest are centred on it. pop3d.js draws
  // its light mesh while one loads or on the light level
  ...Object.fromEntries(Object.entries({ popSnowball: 'pop_snowball', popRobin: 'pop_robin', popFruitcake: 'pop_fruitcake', popCracker: 'pop_firecracker',
    popCannon: 'pop_cannonball', popStar: 'pop_mirror_star', popHeart: 'pop_heart', popMistletoe: 'pop_mistletoe', popKey: 'pop_windup_key', popHook: 'pop_tow_hook' })
    .map(([k, f]) => [k, { url: DIR(f + '.glb'), anchor: 'center', yaw: Math.PI, split: ITEM_PARTS[k] }])),
  ...Object.fromEntries(Object.entries({ popBomb: 'pop_present_bomb', popJack: 'pop_jack_box', popHolly: 'pop_holly_wreath', popCap: 'pop_bauble_cap' })
    .map(([k, f]) => [k, { url: DIR(f + '.glb'), anchor: 'bottom', yaw: Math.PI, split: ITEM_PARTS[k] }])),
  // the Pop train (PopElementsScene.BuildTrain / ModelRegistry trainLoco: 4.6 m tall, 0.3 m above the track): wagons keep their light box until a model is set
  trainLoco: { url: DIR('prop_locomotive.glb'), height: 4.6, anchor: 'bottom', yaw: Math.PI },
  trainWagon: { url: null, height: 4.0, anchor: 'bottom', yaw: Math.PI },
  // the gift parachute (SantaFlyover.MakeGift): prop_gift_chute.glb as exported (attach point at its origin), 1.25 m above the present's root
  chute: { url: DIR('prop_gift_chute.glb'), yaw: 0, offset: [0, 1.25, 0] },
  // the Pop gingerbread house in the hill crest (PopLandmarks.BuildGlbHillHouse): the phone LOD as exported, origin on the plateau at the
  // house centre, its front (+Z) toward the arena centre like the TV's
  hillHouse: { url: DIR('pop_hill_house_lod.glb'), yaw: 0 },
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
const LOW = '@low';
let instances = 0;

/**
 * The full-model set of one view, or null when this phone draws the light meshes (gpucaps.modelsMode, `opts.mode` to force).
 * opts: { game: 'rally'|'pop', mode, log(msg) }
 */
export function createFullModels(gl, opts = {}) {
  const base = opts.decision || modelsMode();          // opts.decision: a caller with its own graphics setting (the browser TV view, tv/gfx.js)
  const decision = opts.decision ? base : opts.mode === 'low' ? { ...base, mode: 'full', lite: true, tex: 512, why: 'option' } : opts.mode ? { ...base, mode: opts.mode, lite: false, why: 'option' } : base;
  const isGl2 = typeof WebGL2RenderingContext !== 'undefined' && gl instanceof WebGL2RenderingContext;
  if (decision.mode !== 'full' || !isGl2) return null;
  const game = opts.game || 'rally';
  // the players' own avatars in the cars, on every level (the low variant on Low and for far karts) unless the view says otherwise
  const avatarsOn = opts.avatars ?? true;
  const log = opts.log || ((m) => console.info('[models]', m));
  let lite = !!decision.lite;          // the Low level: every model in its low variant, the lite program
  let r;
  try { r = glbRenderer(gl, { lite }); } catch (e) { log('PBR program failed: ' + e.message); return null; }
  const models = new Map();        // key -> { state: 'queued'|'loading'|'ready'|'failed', model, fit }
  const queue = [];
  let busy = false, off = false, time = 0, frameSet = false, slowHinted = false;
  let watch = new FrameWatch(4);
  const t0 = performance.now();
  const loadLog = [];
  // what the last frame drew (tests set globalThis.__peKartLog to an array: one record per frame): karts as glb cars or as the view's light
  // kart (neither variant on the GPU yet), drivers as avatars or the simple driver (an avatar with a model that is not on the GPU yet)
  const drawn = { karts: 0, light: 0, avatars: 0, simple: 0 }, inst = ++instances;

  // the phone's drive views keep what they load in the kart game's cache (modelcache.js): a view rebuilt on a new context (the race on another
  // road or arena than the practice's, another graphics level) uploads those at once instead of loading them again. The browser TV view
  // (opts.decision) keeps its own. Records this level cannot use go: the full variants of another texture size (all of them on Low).
  const cache = opts.decision ? null : modelCache(game);
  const sigOf = (spec) => (spec.low ? 'low' : 'tex' + decision.tex);
  if (cache) {
    for (const [k, rec] of cache.records) if (!k.endsWith('|low') && (lite || !k.endsWith('|' + sigOf({ low: false })))) cache.records.delete(k);
    if ([...cache.records.values()].every((rec) => rec.cpu)) {
      const used = new Set();
      for (const rec of cache.records.values()) for (const t of rec.cpu.textures) used.add((t.url || t.key) + '|0');
      for (const k of cache.images.keys()) if (!used.has(k)) cache.images.delete(k);
    }
  }
  /** The cache record of a key ({ p: Promise<prepareGlb record>, cpu: the record once ready }); `make`: start loading it when there is none. */
  function record(key, spec, make) {
    const ck = key.replace(LOW, '') + '|' + sigOf(spec);
    let rec = cache.records.get(ck);
    if (!rec && make) {
      rec = { p: null, cpu: null };
      const c = cache;
      rec.p = (spec.low ? loadFlatColors() : Promise.resolve(null))
        .then((flat) => prepareGlb(spec.url, { split: spec.split, root: spec.root, opaqueGlass: spec.opaqueGlass, skip: spec.skip, skinPose: spec.skinPose,
          texSize: spec.low ? 512 : decision.tex, flat: flat || undefined, images: c.images }))
        .then((cpu) => (rec.cpu = cpu));
      rec.p.catch(() => { if (c.records.get(ck) === rec) c.records.delete(ck); });
      cache.records.set(ck, rec);
    }
    return rec || null;
  }
  /** A model just on the GPU: its fit, the car's wheels and seat; the frame watch forgives the upload. */
  function install(key, e, spec, m) {
    e.model = m; e.fit = fitMatrix(m, spec); e.state = 'ready';
    if (spec.split === WHEELS) e.car = carInfo(m);
    watch.hold(3);
    // Low after a demotion: the full variant this one replaces leaves the GPU
    if (spec.low && lite) { const fe = models.get(key.slice(0, -LOW.length)); if (fe && fe.model) { fe.model.destroy(); fe.model = null; fe.state = 'failed'; } }
  }

  function pump() {
    if (busy || off) return;
    const key = queue.shift();
    if (!key) return;
    const e = models.get(key);
    if (e.state !== 'queued') { pump(); return; }          // put on the GPU from the cache meanwhile
    busy = true; e.state = 'loading';
    const spec = specOf(key);
    const started = performance.now(), bytes0 = glbStats.bytes;
    const load = cache
      ? record(key, spec, true).p.then((cpu) => (off ? null : uploadGlbQueued(gl, cpu)))
      : (spec.low ? loadFlatColors() : Promise.resolve(null))
        .then((flat) => loadGlb(gl, spec.url, { split: spec.split, root: spec.root, opaqueGlass: spec.opaqueGlass, skip: spec.skip, skinPose: spec.skinPose,
          texSize: spec.low ? 512 : decision.tex, flat: flat || undefined }));
    load
      .then((m) => {
        if (!m) return;
        if (off) { m.destroy(); return; }
        install(key, e, spec, m);
        const kb = Math.round((glbStats.bytes - bytes0) / 1024);
        loadLog.push({ key, kb, ms: Math.round(performance.now() - started), tris: m.tris, draws: m.draws });
        log(`${key}: ${m.tris} tris in ${m.draws} draws, ${kb} KB new, ${Math.round(performance.now() - started)} ms`);
      })
      .catch((err) => { e.state = 'failed'; log(`${key} failed: ${err && err.message}`); })
      .finally(() => { busy = false; pump(); });
  }
  function specOf(key) {
    const low = key.endsWith(LOW), k = low ? key.slice(0, -LOW.length) : key;
    if (k.startsWith('car')) { const i = +k.slice(3); return { ...MODEL_SPECS.car, low, url: CAR_FILES[i] ? DIR(CAR_FILES[i] + (low ? '_lod.glb' : '.glb')) : null }; }
    if (k.startsWith('av:')) {
      const id = k.slice(3), ok = AVATAR_ID.test(id);
      return low ? { ...MODEL_SPECS.avatar, skinPose: undefined, low, url: ok ? AVATAR_LOD_DIR(id) : null } : { ...MODEL_SPECS.avatar, low, url: ok ? AVATAR_DIR(id) : null };
    }
    const spec = MODEL_SPECS[k];
    if (!spec) return spec;
    return spec.lite && (low || decision.tex !== 1024) ? { ...spec, low, url: spec.lite } : { ...spec, low };
  }
  /** A key's model put on the GPU now from the kart game's cache (an entry made for it when there is none): the entry, or null when the cache
   *  has no finished record of it. */
  function fromCache(key) {
    if (!cache || off) return null;
    let e = models.get(key);
    if (e && (e.state === 'ready' || e.state === 'failed' || e.state === 'loading')) return e.state === 'ready' ? e : null;
    const spec = specOf(key);
    const rec = spec && spec.url && record(key, spec, false);
    if (!rec || !rec.cpu) return null;
    if (!e) { e = { state: 'queued', model: null, fit: null }; models.set(key, e); }
    try { install(key, e, spec, uploadGlb(gl, rec.cpu)); loadLog.push({ key, kb: 0, ms: 0, tris: e.model.tris, draws: e.model.draws, cached: true }); } catch (err) { e.state = 'failed'; log(`${key} failed: ${err && err.message}`); return null; }
    return e;
  }
  /** The model of a key once it is on the GPU (null before; the first ask queues it, `first` puts it at the front). A key the kart game's
   *  cache holds is on the GPU at once. */
  function get(key, first = false) {
    if (off) return null;
    const c = fromCache(key);
    if (c) return c;
    let e = models.get(key);
    if (!e) {
      const spec = specOf(key);
      e = { state: spec && spec.url ? 'queued' : 'failed', model: null, fit: null };
      models.set(key, e);
      if (e.state === 'queued') { if (first) queue.unshift(key); else queue.push(key); pump(); }
    }
    return e.state === 'ready' ? e : null;
  }
  /**
   * The model to draw for a key: its low variant when `low` (the Low level or a far kart), else the full one; while the wanted variant loads
   * (or when it failed) the other one if that is on the GPU (or in the kart game's cache), so the procedural mesh only ever fills the first
   * seconds.
   */
  function pick(key, low = lite, first = false) {
    const want = low ? key + LOW : key, other = low ? key : key + LOW;
    const e = get(want, first);
    if (e) return e;
    const w = models.get(want);
    const o = (!lite || other.endsWith(LOW) ? fromCache(other) : null) || models.get(other);
    if (o && o.state === 'ready') return o;
    if (w && w.state === 'failed' && !o) get(other, first);     // a variant that cannot load: ask for the other one
    return null;
  }

  /** Per-frame lighting (glbRenderer.setFrame) and the frame-time watch: too slow for WATCH_SECONDS on High / Standard -> Low (stored). */
  function frame(f, dt, t) {
    time = t;
    const kl = globalThis.__peKartLog;
    if (kl && drawn.karts + drawn.light) kl.push({ game, inst, lite, ...drawn });
    drawn.karts = 0; drawn.light = 0; drawn.avatars = 0; drawn.simple = 0;
    r.setFrame(f); frameSet = true;
    if (!off && !slowHinted && watch.feed(dt)) {
      if (decision.manual || lite) {
        // the player chose this level, or it is already Low (automatic choices never go below): keep it, only suggest a lower one (opts.onSlow shows a small hint)
        slowHinted = true;
        log(`slow (${(1000 / watch.avg).toFixed(0)} fps) on ${lite ? 'Low' : 'the chosen level'}: kept, hint shown`);
        if (opts.onSlow) opts.onSlow();
      } else {
        // automatic High / Standard: the low variants from now on, swapped in place (each full model stays until its low one is on the GPU)
        log(`too slow (${(1000 / watch.avg).toFixed(0)} fps): Low from now on`);
        demoteModels('slow');
        lite = true;
        decision.lite = true; decision.tex = 512; decision.why = 'slow';
        try { r = glbRenderer(gl, { lite: true }); } catch (e) { log('lite program failed: ' + e.message); }
        r.setFrame(f);
        watch = new FrameWatch(6);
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
    /** The Low level (low variants, lite program): the views lower their pixel ratio. */
    get lite() { return lite; },
    get loaded() { return [...models.entries()].filter(([, e]) => e.state === 'ready').map(([k]) => k); },
    loadLog,
    get time() { return time; },
    get renderer() { return r; },
    frame,
    /** Starts loading the given keys in order (e.g. ['car0', 'sleigh']). */
    prefetch(keys) { for (const k of keys) pick(k); },
    /** A racer's car and avatar loaded ahead, in the variant a near kart draws (the views call it for every racer before the start, so the
     *  grid is drawn in full models from the first frame of the race); `own` goes first in the queue. */
    preloadKart(car, avatarId, own = false) {
      const v = lite ? LOW : '';
      get('car' + (car | 0) + v, own);
      if (avatarsOn && avatarId && AVATAR_ID.test(avatarId)) get('av:' + avatarId + v, own);
    },
    has(key) { return !!pick(key); },
    /**
     * A model in place of the view's own mesh drawn with drawAt(mesh, t, yaw, pitch, scale, …, roll): false when it is not ready (the view
     * draws its mesh). o: glbRenderer options (alpha, fade, time, tint) plus `scaleOverride` (number: the spec's own scale wins).
     */
    fit(key, t, yaw, pitch, scale, o = {}) {
      const e = pick(key);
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
      const e = pick(key);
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
     * A car: kt {x, y, z, h, car, id}, slot colours {a, b, tone}, pitch, roll; the wheels turn with the view's WheelTracker. Returns the driver's
     * place in world space ({x, y, z, low, own}: the avatar's origin, pass it to avatar()) when drawn, else null (neither variant loaded yet: the
     * view draws its light kart). Rivals beyond KART_FULL_RANGE take the low variant on every level. o.ground(x, z) -> the ground height there or
     * null: the tyres of a grounded kart are put on it (wheelLift).
     */
    kart(kt, colors, pitch, roll, wheels, own, wdt, camDist, o = {}) {
      const low = lite || (!own && camDist > KART_FULL_RANGE);
      const e = pick('car' + (kt.car | 0), low, own);
      if (!e) { drawn.light++; return null; }
      drawn.karts++;
      const c = e.car;
      const w = wheels.step(own ? -1 : kt.id, kt.x, kt.z, kt.h, wdt, c.radius);
      viewMatrix(M1, [kt.x, kt.y, kt.z], kt.h, pitch, 1, roll);
      mMul(M2, M1, e.fit);
      const steer = qAxis(0, 1, 0, -w.steer), spin = qAxis(1, 0, 0, -w.spin);
      const ground = o.ground, cs = Math.cos(w.steer), sn = Math.sin(w.steer);
      // the ground under each hub, and its normal fitted through the four (KartFit.GroundNormal)
      const hubAt = (pv) => [M2[0] * pv[0] + M2[4] * pv[1] + M2[8] * pv[2] + M2[12], M2[1] * pv[0] + M2[5] * pv[1] + M2[9] * pv[2] + M2[13], M2[2] * pv[0] + M2[6] * pv[1] + M2[10] * pv[2] + M2[14]];
      const under = new Map();
      let nrm = [0, 1, 0];
      if (ground) {
        for (const [name, pv] of c.pivots) { const h = hubAt(pv); under.set(name, ground(h[0], h[2])); }
        nrm = groundNormal([...c.pivots].map(([name, pv]) => { const h = hubAt(pv); return [h[0], under.get(name), h[2]]; }));
      }
      const pose = (name, p) => {
        const front = p.pivot[2] < c.midZ;
        let lift = 0;
        if (ground) {
          const hy = hubAt(p.pivot)[1];
          const g = under.has(name) ? under.get(name) : (() => { const h = hubAt(p.pivot); return ground(h[0], h[2]); })();
          // the spin axis: model X, turned by the steering (qAxis(0, 1, 0, -steer) takes X to (cos, 0, sin))
          const ax = front ? cs : 1, az = front ? sn : 0;
          if (g != null) lift = wheelLift(hy, [M2[0] * ax + M2[8] * az, M2[1] * ax + M2[9] * az, M2[2] * ax + M2[10] * az], c.radii.get(name) ?? c.radius, g, nrm, c.halfWidths.get(name) ?? 0.1);
        }
        // the world up in model space is the second row of the (rigid) model matrix
        return mTRS(M3, [M2[1] * lift, M2[5] * lift, M2[9] * lift], front ? qMul(steer, spin) : spin, 1);
      };
      const { ground: _g, ...drawOpts } = o;
      if (!drawModel(e, M2, { tint: colors.a, tint2: colors.b, pattern: colors.tone || 0, pose, ...drawOpts })) return null;
      const s = c.seat, sy = driverFeet(kt.car);
      const x = M2[0] * s[0] + M2[4] * sy + M2[8] * s[2] + M2[12], y = M2[1] * s[0] + M2[5] * sy + M2[9] * s[2] + M2[13], z = M2[2] * s[0] + M2[6] * sy + M2[10] * s[2] + M2[14];
      return { x, y, z, low, own: !!own };
    },
    /** Whether this view draws the players' avatars (every level unless opts.avatars is false). */
    get avatars() { return avatarsOn; },
    /**
     * A player's avatar in the seat that kart() returned (world space), turned and tilted with the car, in the seat's variant (low for Low and far
     * karts): false when avatars are off, the id has no model or neither variant is loaded yet (the view draws its simple driver). o: glbRenderer
     * options (alpha, fade).
     */
    avatar(avatarId, seat, yaw, pitch, roll, o = {}) {
      if (!avatarsOn || !avatarId) return false;
      const e = pick('av:' + avatarId, lite || !!seat.low, !!seat.own);
      if (!e) { if (AVATAR_ID.test(avatarId)) drawn.simple++; return false; }
      drawn.avatars++;
      viewMatrix(M1, [seat.x, seat.y, seat.z], yaw, pitch, DRIVER_SCALE, roll);
      mMul(M2, M1, e.fit);
      return drawModel(e, M2, o);
    },
    stats() {
      return { mode: 'full', level: lite ? 'low' : decision.tex === 1024 ? 'high' : 'standard', why: decision.why, tex: decision.tex, off, loaded: this.loaded.length, queued: queue.length + (busy ? 1 : 0), draws: r.drawn, tris: Math.round(r.tris), kb: Math.round(glbStats.bytes / 1024), sinceMs: Math.round(performance.now() - t0) };
    },
    resetStats() { r.resetStats(); },
    destroy() { off = true; for (const e of models.values()) if (e.model) e.model.destroy(); models.clear(); },
  };
}

/** Wheel radius, the front / rear split and the driver seat of a car glb. */
function carInfo(m) {
  let rsum = 0, n = 0, zs = [];
  const radii = new Map(), halfWidths = new Map(), pivots = new Map();
  for (const name of WHEELS) {
    const p = m.partByName.get(name);
    if (!p) continue;
    const r = Math.max(p.max[1] - p.min[1], p.max[2] - p.min[2]) / 2;
    // how far the tyre reaches from its hub along the axle (KartFit.SideReach; the part's bounds are about its pivot, the hub)
    radii.set(name, r); halfWidths.set(name, Math.max(p.max[0], -p.min[0], 0)); pivots.set(name, p.pivot); rsum += r; n++;
    zs.push(p.pivot[2]);
  }
  const seat = m.socket('DriverSeat') || m.socket('Seat') || [0, 0.45, 0.1];
  return { radius: n ? Math.max(0.15, rsum / n) : 0.35, radii, halfWidths, pivots, midZ: zs.length ? zs.reduce((a, b) => a + b, 0) / zs.length : 0, seat };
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
