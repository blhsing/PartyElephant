// Party Elephant phone page: the rotation podium's winners as their real 3D avatars (online mode, js/online/podium.js). One transparent
// WebGL canvas over the podium stage draws each winner into its own `.tv-winner-body` box (one viewport per box, read from the page every
// frame, so an avatar follows its box through the TV's reveal animation, pe-tv-winner): feet on the gift-box step, the TV's moods
// (PodiumScreen.cs Reveal: a squash-jump, then the place's cheer; the winner's victory loop). The avatars, clips and cel shader are
// Sizzle's (sizzle3d.js Avatar, loadShared, loadAvatar, AVATAR_SHADERS), as the TV view's Sizzle cells and the Trapdoor view use them.
//
//   const v = await createPodium3D({ host, level: 'high' | 'standard' | 'low' });   // rejects without WebGL
//   v.set(rank, { avatarId, box });   // box: the element whose rectangle the avatar fills; avatarId null removes it
//   v.reveal(rank);                   // the jump and the cheer
//   v.destroy();
import { mMul, mTRS, mPersp, mLookAt, qAxis, compile } from './gl3d.js';
import { renderDpr, isIOSDevice } from './gpucaps.js';
import { Avatar, loadShared, loadAvatar, resolveAvatar, styleOf, AVATAR_SHADERS } from './sizzle3d.js';

const FPS_CAP = 30;
const AV_H = 1.18;          // an avatar's height (ears and hair included; the meshes are 1.15 tall, feet at y = 0)
const FOV = 20 * Math.PI / 180;

export async function createPodium3D(opts = {}) {
  const host = opts.host;
  const level = opts.level || 'standard';
  const canvas = document.createElement('canvas');
  canvas.className = 'ol-tvpod-3d';
  canvas.setAttribute('aria-hidden', 'true');
  const ctxOpts = { antialias: !isIOSDevice(), alpha: true, premultipliedAlpha: true, depth: true, stencil: false, powerPreference: 'low-power', preserveDrawingBuffer: !!globalThis.__peShots };
  const gl = canvas.getContext('webgl2', ctxOpts) || canvas.getContext('webgl', ctxOpts);
  if (!gl) throw new Error('no WebGL');
  const sh = await loadShared();
  const { VS_SKIN, FS_SKIN } = AVATAR_SHADERS;
  const skin = compile(gl, VS_SKIN, FS_SKIN);
  const outline = level !== 'low';
  host.append(canvas);

  const slots = new Map();   // rank → { id, box, av, seed, jumpT, revealed }
  let dead = false, raf = 0, last = 0, W = 0, H = 0, dpr = 1;
  const VP = new Float32Array(16), P = new Float32Array(16), V = new Float32Array(16), model = new Float32Array(16);

  let enabled = new Set();
  function bindMesh(m) {
    const now = new Set();
    for (const a of m.attrs) {
      gl.bindBuffer(gl.ARRAY_BUFFER, a.buf);
      gl.enableVertexAttribArray(a.loc);
      gl.vertexAttribPointer(a.loc, a.size, a.type, !!a.norm, a.stride || 0, a.off || 0);
      now.add(a.loc);
    }
    for (const l of enabled) if (!now.has(l)) gl.disableVertexAttribArray(l);
    enabled = now;
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, m.ib);
  }

  function set(rank, { avatarId, box } = {}) {
    const old = slots.get(rank);
    if (!avatarId) { slots.delete(rank); return; }
    const id = resolveAvatar(avatarId);
    if (old && old.id === id) { old.box = box; return; }
    const s = { id, box, av: null, jumpT: -1, revealed: false, rank };
    slots.set(rank, s);
    loadAvatar(id).then((data) => {
      if (dead || slots.get(rank) !== s) return;
      s.av = new Avatar(gl, data, sh, (rank * 2654435761) >>> 0, styleOf(id));
      s.av.setMood('neutral');
      if (s.revealed) cheer(s, false);
      if (opts.onReady) opts.onReady(rank);
    }).catch((e) => console.warn('[podium3d] avatar', id, e));
  }
  function cheer(s, jump) {
    const av = s.av;
    if (!av) return;
    if (jump) s.jumpT = 0;
    if (s.rank === 1) { av.setMood('victory'); av.reactTo('victory', 1.8); }
    else { av.setMood('neutral'); av.setFace(av.moodFace('cheer'), 0); av.reactTo('cheer', 1.6); }
  }
  /** The place shows: a squash-jump (jump: false for a place already shown, e.g. a late join) and the cheer. */
  function reveal(rank, jump = true) {
    const s = slots.get(rank);
    if (!s || s.revealed) return;
    s.revealed = true;
    cheer(s, jump);
  }
  /** Is this rank drawn in 3D yet (its avatar loaded)? */
  const ready = (rank) => !!(slots.get(rank) && slots.get(rank).av);

  function resize() {
    const r = canvas.getBoundingClientRect();
    dpr = renderDpr(2);
    const w = Math.max(1, Math.round(r.width * dpr)), h = Math.max(1, Math.round(r.height * dpr));
    if (w !== W || h !== H) { W = w; H = h; canvas.width = w; canvas.height = h; }
    return r;
  }
  function drawSlot(s, cr, dt) {
    const av = s.av;
    av.update(dt);
    const b = s.box && s.box.getBoundingClientRect();
    if (!b || b.width < 4 || b.height < 4) return;
    // the box in canvas pixels (GL: y up); the world height the box shows is AV_H plus a little headroom
    const bx = (b.left - cr.left) * dpr, bw = b.width * dpr, bh = b.height * dpr;
    const bottom = H - (b.bottom - cr.top) * dpr;
    const k = Math.max(AV_H * 1.04 / bh, 0.86 / bw);              // world units per pixel: the height fits, the arms fit sideways
    // the viewport: the box widened and raised (the jump's stretch and a cheering arm are never cut), feet 2 % into the step's lid
    const padX = bw * 0.35, padT = bh * 0.5, sink = bh * 0.02;
    const vx = bx - padX, vy = bottom - sink, vw = bw + padX * 2, vh = bh + padT + sink;
    gl.viewport(Math.round(vx), Math.round(vy), Math.max(1, Math.round(vw)), Math.max(1, Math.round(vh)));
    const ext = k * vh, dist = ext / 2 / Math.tan(FOV / 2);
    const cy = ext / 2 - sink * k;                                   // the world y at the viewport's centre (feet at y = 0)
    mPersp(P, FOV, vw / vh, Math.max(0.1, dist - 3), dist + 3);
    mLookAt(V, [0, cy + 0.04, dist], [0, cy, 0], [0, 1, 0]);
    mMul(VP, P, V);
    // the reveal's squash-jump (PodiumScreen.cs: y-scale 1.42 in 0.12 s, back to 1 with an overshoot in 0.3 s), a small hop with it
    let sy = 1, sxz = 1, hop = 0;
    if (s.jumpT >= 0) {
      s.jumpT += dt;
      const t = s.jumpT;
      if (t < 0.12) { const e = 1 - (1 - t / 0.12) ** 2; sy = 1 + 0.32 * e; sxz = 1 - 0.1 * e; hop = 0.12 * e; }
      else if (t < 0.42) { const u = (t - 0.12) / 0.3, c = 1.70158, e = 1 + (c + 1) * (u - 1) ** 3 + c * (u - 1) ** 2; sy = 1.32 - 0.32 * e; sxz = 0.9 + 0.1 * e; hop = 0.12 * (1 - e); }
      else s.jumpT = -1;
    }
    const sc = 1;
    mTRS(model, [0, hop, 0], qAxis(0, 1, 0, 0), [sc * sxz, sc * sy, sc * sxz]);
    const su = skin.u;
    gl.useProgram(skin.p);
    gl.uniformMatrix4fv(su.uVP, false, VP);
    gl.uniformMatrix4fv(su.uModel, false, model);
    gl.uniformMatrix4fv(su.uBones, false, av.bones);
    gl.uniform3fv(su.uPosMin, av.meta.posMin);
    gl.uniform3fv(su.uPosScale, av.meta.posScale);
    gl.uniform2f(su.uViewport, vw, vh);
    gl.uniform4f(su.uTint, 0, 0, 0, 0);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, av.tex); gl.uniform1i(su.uTex, 0);
    gl.uniform2fv(su.uFace, av.faceCell());
    gl.uniform1f(su.uOutline, 0);
    bindMesh(av.mesh);
    gl.drawElements(gl.TRIANGLES, av.mesh.count, av.mesh.type, 0);
    if (outline) {
      gl.enable(gl.CULL_FACE); gl.cullFace(gl.FRONT);
      gl.uniform1f(su.uOutline, 0.0065);
      gl.uniform1f(su.uOutlinePx, 1.3 * dpr);
      gl.drawElements(gl.TRIANGLES, av.mesh.count, av.mesh.type, 0);
      gl.disable(gl.CULL_FACE);
    }
  }
  function frame(now) {
    if (dead) return;
    raf = requestAnimationFrame(frame);
    if (now - last < 1000 / FPS_CAP - 2) return;
    const dt = last ? Math.min(0.1, (now - last) / 1000) : 1 / FPS_CAP;
    last = now;
    if (gl.isContextLost()) return;
    const cr = resize();
    gl.viewport(0, 0, W, H);
    gl.clearColor(0, 0, 0, 0);
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
    gl.enable(gl.DEPTH_TEST);
    for (const s of slots.values()) {
      if (!s.av) continue;
      // hidden until its reveal (the TV's data-revealed="0": visibility hidden) — the clock still runs
      const art = s.box && s.box.closest('.tv-winner');
      if (!s.box || !s.box.isConnected || (art && art.dataset.revealed !== '1')) { s.av.update(dt); continue; }
      gl.clear(gl.DEPTH_BUFFER_BIT);
      drawSlot(s, cr, dt);
    }
  }
  raf = requestAnimationFrame(frame);
  const stats = () => ({ level, outline, avatars: [...slots.values()].filter((s) => s.av).map((s) => ({ rank: s.rank, id: s.id, revealed: s.revealed, clip: s.av.cur && s.av.cur.name })), W, H });
  return {
    el: canvas, set, reveal, ready, stats,
    destroy() {
      dead = true; cancelAnimationFrame(raf); canvas.remove();
      const ext = gl.getExtension('WEBGL_lose_context'); if (ext) ext.loseContext();
    },
  };
}
