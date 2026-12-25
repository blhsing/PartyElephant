// Party Elephant phone page: picks the graphics level of this phone's 3D views with no question to the player. docs/PHONE_MODELS.md has the
// reasoning behind the numbers. Levels (levelOf):
//   high      the TV's textured glb models (glb.js / models3d.js), 1024 px textures, the players' avatars in the karts
//   standard  the same with the 512 px texture copies
//   low       the same karts and avatar drivers, reduced: the TV's far-LOD cars and decimated, pre-posed avatars, untextured (flat colours
//             from textures/flat_colors.json), a cheaper shader and a lower pixel ratio. The automatic floor: every "too weak / too slow" ends here.
//   light     the procedural meshes built in code (box karts, blob drivers): ONLY when the player picks it (Basic), or without WebGL2.
//
//  0. The player's own Graphics choice in the settings sheet (graphicsPref: auto | high | standard | low | light, localStorage `pe.gfx`): anything
//     but auto skips 2.-5. (FrameWatch then only reports "slow" so the view can show a hint; it never overrides a manual choice).
//  1. `?models=full|low|light` overrides everything (debug); `?models=auto` forgets the stored decision.
//  2. A stored decision (localStorage `pe.models`) is used while fresh: 14 days for a probe result, then the probe runs again; a "too slow while
//     playing" demotion is retried after 3 days, doubling with each repeat (max 30).
//  3. Static checks: WebGL2 (without it: light, the one automatic way to light), then MAX_TEXTURE_SIZE >= 4096, navigator.deviceMemory >= 4 GB
//     when the browser tells, hardwareConcurrency >= 4 when it tells, and the unmasked GPU name (WEBGL_debug_renderer_info) not on the short
//     list of known weak or software GPUs. Any of those failing: low.
//  4. A GPU benchmark (probeModels, run once after the page loads, i.e. while joining): ~0.9 M fragments of a PBR-like shader in 160 draws,
//     4 frames back to back, timed to the readPixels that waits for them. Standard / High when a frame takes at most BENCH_MAX_MS, else low.
//  5. While playing (FrameWatch in the views): when High / Standard runs under ~30 fps for 5 s the view switches to low in place and the
//     demotion is stored. Low itself is never demoted further (the view only lowers its pixel ratio and shows the hint).
//
//  6. Texture size: the 512 px copies of the model textures (a third of the download) unless the phone has 8 GB or more (or does not say) and
//     the benchmark took at most TEX1K_MAX_MS: then the 1024 px originals. `?tex=512|1024` overrides.
//
//   modelsMode()  -> { mode: 'full'|'light', lite: bool (low), why, tex: 512|1024 }   (sync: stored / static; never waits for the benchmark)
//   await probeModels()   (once per page; stores the result)        demoteModels('slow')        new FrameWatch()
export const BENCH_MAX_MS = 12, TEX1K_MAX_MS = 4, TEX1K_MIN_MEMORY_GB = 8;
export const MIN_TEXTURE = 4096, MIN_MEMORY_GB = 4, MIN_CORES = 4;
export const WATCH_FPS = 30, WATCH_SECONDS = 5;       // the full models stay as long as the phone sustains 30 fps
const KEY = 'pe.models', VERSION = 3;          // 3: stored modes are 'full' | 'low' (v2 stored 'light': discarded, the probe runs again)
const DAY = 86400000;
/** iOS Safari kills the WebContent process under GPU memory pressure ("A problem repeatedly occurred", page reload loop,
 *  seen on iPhone in Jingle Rally 2026-12-18 even after resize damping). Every iOS device therefore gets the reduced
 *  models, 512 px textures, no MSAA and a hard render-DPR cap, whatever the benchmark or manual choice says
 *  (?models= debug still overrides). Android/desktop unchanged. */
export const IOS_DPR_CAP = 1.25;
export function isIOSDevice() {
  if (typeof navigator === 'undefined') return false;
  const ua = navigator.userAgent || '';
  return /iPhone|iPad|iPod/.test(ua) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
}

/** GPUs that run the full models too slowly (or software rasterisers). Matched against the unmasked renderer string. */
export const WEAK_GPUS = [
  /swiftshader|llvmpipe|softpipe|software|basic render|microsoft basic/i,
  /mali-(4\d\d|t[6-8]\d\d|g31|g51|g52)\b/i,
  /adreno[^0-9]*(3\d\d|4\d\d|50\d|51\d|60[0-9]|61[0-2])\b/i,
  /powervr (sgx|rogue g[ex]|ge8\d+)|\bge8\d{3}\b|img bxe|bxm-4/i,
  /intel.*hd graphics (2000|2500|3000|4000|4[2-6]00|5[0-5]00)\b/i,
  /vivante|videocore|tegra [234]\b/i,
];

/** The old low-end heuristic (Sizzle's pixel-ratio cap): 3 GB of memory or less, or 4 cores or fewer, when the browser tells. */
export function weakDevice() {
  const n = typeof navigator !== 'undefined' ? navigator : {};
  return !!((n.deviceMemory && n.deviceMemory <= 3) || (n.hardwareConcurrency && n.hardwareConcurrency <= 4));
}

/** Sizzle's 3D view (no glb models): pixel-ratio cap and shader detail for the Graphics choice ('auto': the weak-device heuristic). */
export function sizzleQuality(pref = graphicsPref()) {
  if (pref === 'light') return { dprCap: 1, detail: 0 };
  if (pref === 'low') return { dprCap: 1.25, detail: 1 };
  if (pref === 'standard') return { dprCap: 1.5, detail: 1 };
  if (pref === 'high') return { dprCap: 2, detail: 1 };
  return { dprCap: isIOSDevice() ? IOS_DPR_CAP : weakDevice() ? 1.5 : 2, detail: 1 };
}

const qs = () => (typeof location !== 'undefined' ? new URLSearchParams(location.search) : new URLSearchParams());
function readStore() { try { const v = JSON.parse(localStorage.getItem(KEY) || 'null'); return v && v.v === VERSION ? v : null; } catch { return null; } }
function writeStore(v) { try { localStorage.setItem(KEY, JSON.stringify({ ...v, v: VERSION })); } catch { /* private mode */ } }

let staticCache = null;
/** WebGL2, texture size, memory, cores and the GPU name (one throwaway context). */
export function staticCaps() {
  if (staticCache) return staticCache;
  const r = { webgl2: false, maxTex: 0, gpu: '', memory: (typeof navigator !== 'undefined' && navigator.deviceMemory) || null, cores: (typeof navigator !== 'undefined' && navigator.hardwareConcurrency) || null, ok: false, why: '' };
  try {
    const c = document.createElement('canvas');
    const gl = c.getContext('webgl2', { antialias: false, depth: false, powerPreference: 'low-power', failIfMajorPerformanceCaveat: true });
    if (gl) {
      r.webgl2 = true;
      r.maxTex = gl.getParameter(gl.MAX_TEXTURE_SIZE) | 0;
      const dbg = gl.getExtension('WEBGL_debug_renderer_info');
      r.gpu = String(dbg ? gl.getParameter(dbg.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER) || '');
      const lose = gl.getExtension('WEBGL_lose_context'); if (lose) lose.loseContext();
    }
  } catch { /* no canvas (tests) */ }
  if (!r.webgl2) r.why = 'no webgl2';
  else if (r.maxTex < MIN_TEXTURE) r.why = 'max texture ' + r.maxTex;
  else if (r.memory != null && r.memory < MIN_MEMORY_GB) r.why = 'memory ' + r.memory + ' GB';
  else if (r.cores != null && r.cores < MIN_CORES) r.why = 'cores ' + r.cores;
  else if (WEAK_GPUS.some((re) => re.test(r.gpu))) r.why = 'weak gpu ' + r.gpu;
  else r.ok = true;
  staticCache = r;
  return r;
}

/** Texture size of the full mode (see 6. above). */
function texSize(memory, ms) {
  const q = Number(qs().get('tex'));
  if (q === 512 || q === 1024) return q;
  return (memory == null || memory >= TEX1K_MIN_MEMORY_GB) && ms != null && ms <= TEX1K_MAX_MS ? 1024 : 512;
}

// ---------------------------------------------------------------- the player's own choice (settings sheet "Graphics")
// 'auto' (the detection above, default) | 'high' (full models, 1024 px textures where memory allows) | 'standard' (full models, 512 px)
// | 'low' (the reduced models: untextured LODs) | 'light' (the procedural box karts; shown as "Basic"). A manual choice wins over the static
// checks, the benchmark and the FrameWatch demotion (which then only offers a hint); only `?models=` (debug) and a phone without WebGL2 (no
// glb models possible at all) override it.
export const GRAPHICS = ['auto', 'high', 'standard', 'low', 'light'];
const GFX_KEY = 'pe.gfx';
let gfxMem = null;                                         // private mode: the choice lasts for the page
const gfxListeners = new Set();
export function graphicsPref() {
  let v = gfxMem;
  try { v = localStorage.getItem(GFX_KEY) || gfxMem; } catch { /* */ }
  return GRAPHICS.includes(v) ? v : 'auto';
}
/** Stores the choice and tells the running views (onGraphicsChange) so they rebuild with it. */
export function setGraphicsPref(v) {
  if (!GRAPHICS.includes(v) || v === graphicsPref()) return;
  gfxMem = v;
  try { localStorage.setItem(GFX_KEY, v); } catch { /* */ }
  for (const f of [...gfxListeners]) { try { f(v); } catch (e) { console.warn('graphics listener', e); } }
}
/** Subscribe to graphics changes; returns the unsubscribe function. */
export function onGraphicsChange(f) { gfxListeners.add(f); return () => gfxListeners.delete(f); }

// ---------------------------------------------------------------- the player's resolution choice (settings sheet "Resolution", localStorage pe.res)
// 'auto' (default: the Graphics level's pixel-ratio cap, lowered on its own while frames run slow) | 'native' (every pixel of the screen,
// fixed) | '75' | '50' (that share of the screen's pixels in each direction, fixed). Applies at once to the running 3D view.
export const RESOLUTIONS = ['auto', 'native', '75', '50'];
const RES_KEY = 'pe.res';
let resMem = null;
const resListeners = new Set();
export function resolutionPref() {
  let v = resMem;
  try { v = localStorage.getItem(RES_KEY) || resMem; } catch { /* */ }
  return RESOLUTIONS.includes(v) ? v : 'auto';
}
export function setResolutionPref(v) {
  if (!RESOLUTIONS.includes(v) || v === resolutionPref()) return;
  resMem = v;
  try { localStorage.setItem(RES_KEY, v); } catch { /* */ }
  for (const f of [...resListeners]) { try { f(v); } catch (e) { console.warn('resolution listener', e); } }
}
/** Subscribe to resolution changes; returns the unsubscribe function. The 3D views resize their canvas here, so it also fires when the
 *  viewport changed (viewportChanged below): every view re-reads its canvas's layout size and sets its buffer and camera aspect from it. */
export function onResolutionChange(f) { resListeners.add(f); return () => resListeners.delete(f); }
/**
 * The viewport changed: a resize, an orientation change, the address bar showing or hiding (visualViewport), the device pixel ratio, or
 * the turn prompt going away (turnprompt.js). Each view's ResizeObserver already follows its canvas's layout box; this is the second net
 * for what it cannot see (a turned layout of the same size, a pixel-ratio change) and a pass one frame later, once the layout has settled.
 */
let vpTimer = 0;
export function viewportChanged() {
  // Coalesce: Safari fires resize/visualViewport storms while its toolbar animates and the phone turns; running every
  // listener per event reallocates every 3D canvas repeatedly (GPU churn, WebContent crash on iPhone). One pass 150 ms
  // after the last event; ResizeObservers still follow layout boxes live.
  if (typeof setTimeout !== 'function') return;
  clearTimeout(vpTimer);
  vpTimer = setTimeout(() => { vpTimer = 0; for (const f of [...resListeners]) { try { f(resolutionPref()); } catch (e) { console.warn('resolution listener', e); } } }, 150);
}
if (typeof window !== 'undefined' && window.addEventListener) {
  addEventListener('resize', viewportChanged);
  addEventListener('orientationchange', viewportChanged);
  if (window.visualViewport) visualViewport.addEventListener('resize', viewportChanged);
  if (window.screen && screen.orientation && screen.orientation.addEventListener) screen.orientation.addEventListener('change', viewportChanged);
  // the device pixel ratio (a zoom, a display change): a media query on the current ratio, renewed after each change
  const watchDpr = () => { if (!window.matchMedia) return; const m = matchMedia(`(resolution: ${window.devicePixelRatio || 1}dppx)`); const on = () => { m.removeEventListener('change', on); viewportChanged(); watchDpr(); }; if (m.addEventListener) m.addEventListener('change', on); };
  watchDpr();
}
/**
 * Holds a canvas's buffer through a phone browser's toolbar animation (only the height changes, by less than 18 %, over and over: giving a WebGL
 * canvas a new buffer each time crashed Safari), then `apply`s once the wanted size has stayed the same for `ms`. `hold` is asked every frame:
 * it must not start the wait again for the size it is already waiting for, or a view that keeps drawing never gets its size (and stays stretched).
 */
export function sizeHolder(apply, ms = 500) {
  let want = '', timer = 0;
  const clear = () => { clearTimeout(timer); timer = 0; want = ''; };
  return {
    clear,
    /** True: keep the buffer of W x H for now, w x h comes later. False: take w x h at once (another width, a turn, the first size). */
    hold(W, H, w, h) {
      if (!W || !H || Math.abs(w - W) > 2 || Math.abs(h - H) >= H * 0.18) { clear(); return false; }
      const k = w + 'x' + h;
      if (k !== want) { clear(); want = k; timer = setTimeout(() => { clear(); apply(); }, ms); }
      return true;
    },
  };
}
/** A 3D view's canvas pixel ratio: Auto = min(devicePixelRatio, cap) x the view's adaptive scale; otherwise the fixed choice. */
export function renderDpr(cap, adaptive = 1) {
  const d = (typeof window !== 'undefined' && window.devicePixelRatio) || 1, p = resolutionPref();
  const r = p === 'auto' ? Math.min(d, cap) * adaptive : p === 'native' ? d : d * (+p / 100);
  return isIOSDevice() ? Math.min(r, IOS_DPR_CAP) : r;   // iPhone DPR is 3: cap the buffer, not just the choice
}

/** The level a decision amounts to: 'high' | 'standard' | 'low' | 'light'. */
export const levelOf = (d) => (d.mode !== 'full' ? 'light' : d.lite ? 'low' : d.tex === 1024 ? 'high' : 'standard');

/** For the settings sheet: the choice, the effective level and why ({ k: reason key, ...args } for the phone's i18n). */
export function graphicsStatus() {
  const pref = graphicsPref(), d = modelsMode();
  return { pref, level: levelOf(d), manual: !!d.manual, why: whyOf(d), decision: d };
}
function whyOf(d) {
  const w = String(d.why || '');
  let m;
  if (w === 'manual') return { k: 'manual' };
  if (w === 'query') return { k: 'query' };
  if (w === 'slow') return { k: 'slow' };
  if ((m = /^benchmark ([\d.]+) ms$/.exec(w))) return { k: 'bench', ms: Math.round(+m[1]) };
  if (w === 'benchmark failed') return { k: 'benchFailed' };
  if (/pending/.test(w)) return { k: 'pending' };
  if (w === 'no webgl2') return { k: 'noWebgl2' };
  if ((m = /^memory ([\d.]+) GB$/.exec(w))) return { k: 'memory', gb: m[1] };
  if ((m = /^cores (\d+)$/.exec(w))) return { k: 'cores', n: m[1] };
  if (/^max texture/.test(w)) return { k: 'texture' };
  if (/^weak gpu/.test(w)) return { k: 'weakGpu' };
  return { k: 'other', text: w };
}

/** The decision for this device now: never blocks (the benchmark result is used once probeModels has stored it). */
export function modelsMode() {
  const q = qs().get('models');
  const st = staticCaps();
  const s = readStore();
  if (q === 'full' || q === 'light') return { mode: q, lite: false, why: 'query', tex: texSize(st.memory, s && s.ms), gpu: st.gpu };
  if (q === 'low' || q === 'lite') return { mode: 'full', lite: true, why: 'query', tex: 512, gpu: st.gpu };
  if (q === 'auto') { try { localStorage.removeItem(KEY); } catch { /* */ } }
  const pref = graphicsPref();
  // iOS auto = Light (procedural meshes, no glb/texture downloads): Rally crashed Safari on page load alone, no motion tap.
  // An explicit Graphics choice is respected, but textures stay 512 and renderDpr/MSAA caps still apply.
  if (isIOSDevice()) {
    if (pref === 'auto' || pref === 'light' || !st.webgl2) return { mode: 'light', lite: false, why: 'ios', tex: 512, gpu: st.gpu };
    if (pref === 'low') return { mode: 'full', lite: true, why: 'ios', manual: true, tex: 512, gpu: st.gpu };
    return { mode: 'full', lite: false, why: 'ios', manual: true, tex: 512, gpu: st.gpu };
  }
  // no WebGL2: nothing but the procedural meshes can run here (the glb renderer needs it), whatever was chosen
  if (!st.webgl2) return { mode: 'light', lite: false, why: 'no webgl2', manual: pref !== 'auto', tex: 512, gpu: st.gpu };
  if (pref !== 'auto') {
    if (pref === 'light') return { mode: 'light', lite: false, why: 'manual', manual: true, tex: 512, gpu: st.gpu };
    if (pref === 'low') return { mode: 'full', lite: true, why: 'manual', manual: true, tex: 512, gpu: st.gpu, ms: s && s.ms };
    const qt = Number(qs().get('tex'));
    // High: the 1024 px originals unless the browser says the phone has under 4 GB (the 1024 set is ~3x the texture memory)
    const tex = qt === 512 || qt === 1024 ? qt : pref === 'high' && (st.memory == null || st.memory >= MIN_MEMORY_GB) ? 1024 : 512;
    return { mode: 'full', lite: false, why: 'manual', manual: true, tex, gpu: st.gpu, ms: s && s.ms };
  }
  // automatic: never the box karts; a weak or slow phone gets the reduced models (low)
  if (!st.ok) return { mode: 'full', lite: true, why: st.why, tex: 512, gpu: st.gpu };
  if (s && s.gpu === st.gpu && !stale(s)) {
    const lite = s.mode !== 'full';
    return { mode: 'full', lite, why: s.why, tex: lite ? 512 : texSize(st.memory, s.ms), gpu: st.gpu, ms: s.ms };
  }
  // no benchmark yet: the static checks passed
  return { mode: 'full', lite: false, why: 'static (benchmark pending)', tex: 512, gpu: st.gpu, pending: true };
}

function stale(s) {
  const age = Date.now() - (s.at || 0);
  if (s.why === 'slow') return age > Math.min(30, 3 * 2 ** Math.max(0, (s.demotions || 1) - 1)) * DAY;
  return age > 14 * DAY;
}

/** Stores a "too slow while playing" demotion to low (the views call this through FrameWatch). */
export function demoteModels(why = 'slow') {
  const st = staticCaps(), s = readStore();
  writeStore({ mode: 'low', why, at: Date.now(), gpu: st.gpu, demotions: (s && s.why === 'slow' ? s.demotions || 1 : 0) + 1 });
}

let probing = null;
/** Runs the benchmark when the stored decision is missing or stale (once per page) and stores the result. */
export function probeModels(force = false) {
  if (probing) return probing;
  probing = (async () => {
    if (isIOSDevice()) return modelsMode();   // no benchmark on iOS: the probe itself is GPU load on every reload
    const st = staticCaps();
    if (!st.ok) { writeStore({ mode: 'low', why: st.why, at: Date.now(), gpu: st.gpu }); return modelsMode(); }
    const s = readStore();
    if (!force && s && s.gpu === st.gpu && !stale(s)) return modelsMode();
    const ms = await benchmark();
    const prevDemotions = s && s.why === 'slow' ? s.demotions || 1 : 0;
    const full = ms != null && ms <= BENCH_MAX_MS;
    writeStore({ mode: full ? 'full' : 'low', why: ms == null ? 'benchmark failed' : `benchmark ${ms.toFixed(1)} ms`, ms, at: Date.now(), gpu: st.gpu, demotions: full ? prevDemotions : 0 });
    return modelsMode();
  })();
  return probing;
}

// ---------------------------------------------------------------- the benchmark
const BVS = `#version 300 es
layout(location=0) in vec2 aP; uniform vec4 uRect;
out vec2 vUv; out vec3 vN;
void main() { vUv = aP * 0.5 + 0.5; vN = normalize(vec3(aP * 0.6, 1.0)); gl_Position = vec4(uRect.xy + aP * uRect.zw, 0.5, 1.0); }`;
const BFS = `#version 300 es
precision highp float;
uniform sampler2D uT; uniform float uK;
in vec2 vUv; in vec3 vN; out vec4 o;
void main() {
  vec3 c = vec3(0.0), n = normalize(vN);
  for (int i = 0; i < 6; i++) {                 // ~ a PBR fragment and a half: three samples, GGX, Fresnel, fog
    vec2 uv = vUv * (1.0 + float(i) * 0.37) + uK;
    vec4 a = texture(uT, uv), b = texture(uT, uv.yx * 1.7), d = texture(uT, uv * 0.5 + 0.25);
    vec3 nn = normalize(n + (b.xyz * 2.0 - 1.0) * 0.5), l = normalize(vec3(0.4, 0.8, 0.3 + float(i) * 0.1)), v = vec3(0.0, 0.0, 1.0), h = normalize(l + v);
    float r = 0.2 + d.g * 0.7, a2 = r * r * r * r, nh = max(dot(nn, h), 0.0), dd = nh * nh * (a2 - 1.0) + 1.0;
    float D = a2 / (3.14159 * dd * dd), F = 0.04 + 0.96 * pow(1.0 - max(dot(v, h), 0.0), 5.0);
    c += a.rgb * max(dot(nn, l), 0.0) + D * F * 0.1 + pow(a.rgb, vec3(2.2)) * exp(-float(i));
  }
  o = vec4(c / 6.0, 1.0);
}`;

/** Milliseconds per benchmark frame (null when it cannot run). */
export async function benchmark() {
  let gl = null;
  try {
    const c = document.createElement('canvas');
    c.width = 512; c.height = 512;
    gl = c.getContext('webgl2', { antialias: false, depth: false, alpha: false, powerPreference: 'low-power', preserveDrawingBuffer: false });
    if (!gl) return null;
    const sh = (t, s) => { const x = gl.createShader(t); gl.shaderSource(x, s); gl.compileShader(x); if (!gl.getShaderParameter(x, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(x)); return x; };
    const p = gl.createProgram();
    gl.attachShader(p, sh(gl.VERTEX_SHADER, BVS)); gl.attachShader(p, sh(gl.FRAGMENT_SHADER, BFS)); gl.linkProgram(p);
    if (!gl.getProgramParameter(p, gl.LINK_STATUS)) return null;
    const vb = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, vb);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, -1, 1, 1, 1]), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
    const N = 256, px = new Uint8Array(N * N * 4);
    let seed = 1; for (let i = 0; i < px.length; i++) { seed = (seed * 1664525 + 1013904223) >>> 0; px[i] = seed >>> 24; }
    const t = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, t);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, N, N, 0, gl.RGBA, gl.UNSIGNED_BYTE, px); gl.generateMipmap(gl.TEXTURE_2D);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
    gl.useProgram(p);
    const uRect = gl.getUniformLocation(p, 'uRect'), uK = gl.getUniformLocation(p, 'uK');
    gl.viewport(0, 0, 512, 512);
    const one = new Uint8Array(4);
    const frame = (f) => {
      gl.uniform4f(uRect, 0, 0, 1, 1); gl.uniform1f(uK, f * 0.01); gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);      // one full-screen pass
      for (let i = 0; i < 160; i++) {                                                                          // 160 small draws of 64 x 64 px
        gl.uniform4f(uRect, ((i * 37) % 15) / 8 - 0.875, ((i * 11) % 15) / 8 - 0.875, 0.125, 0.125); gl.uniform1f(uK, i * 0.003 + f);
        gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);
      }
    };
    frame(0); gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, one);           // warm up (shader compile, upload)
    await new Promise((r) => setTimeout(r, 0));
    const t0 = performance.now();
    for (let f = 1; f <= 4; f++) frame(f);
    gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, one);
    const ms = (performance.now() - t0) / 4;
    return gl.isContextLost() ? null : ms;
  } catch (e) { console.warn('models benchmark', e); return null; }
  finally { const x = gl && gl.getExtension('WEBGL_lose_context'); if (x) x.loseContext(); }
}

// ---------------------------------------------------------------- while playing
/** Feeds on the view's frame intervals; `slow` turns true once the mean frame rate stays under WATCH_FPS for WATCH_SECONDS (after a grace period). */
export class FrameWatch {
  constructor(grace = 4) { this.grace = grace; this.avg = 1000 / 60; this.under = 0; this.slow = false; this.age = 0; }
  /** Restart the grace period (a model was just uploaded: one long frame is not the GPU's fault). */
  hold(s = 3) { this.grace = Math.max(this.grace, s); }
  feed(dtSec) {
    if (this.slow || !(dtSec > 0) || dtSec > 0.5) return this.slow;          // a hidden tab or a breakpoint is no frame
    this.age += dtSec;
    if (this.grace > 0) { this.grace -= dtSec; return false; }
    this.avg += (dtSec * 1000 - this.avg) * 0.08;
    if (this.avg > 1000 / WATCH_FPS) this.under += dtSec; else this.under = Math.max(0, this.under - dtSec * 2);
    if (this.under >= WATCH_SECONDS) this.slow = true;
    return this.slow;
  }
}
