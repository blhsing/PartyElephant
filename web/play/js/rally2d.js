// Party Elephant phone page: Jingle Rally 2D fallback view (no WebGL): a top-down canvas, heading up, centred on the
// player's kart. Same interface as rally3d.js; the screen says "2D view" on it (like the Sizzle 3D diagnostic line).
import { drawSanta2D } from './santa.js';
import { slotInfo, slotMarkerImage } from './widgets.js';
import { tagOfSlot } from './store.js';
import { critterPhase, critterBeings, critterWorld, snowball, present, snowCover, isHerd, CR } from './rallycritters.js';

const SURF = ['#6B6784', '#EEF6FF', '#CFE3F4', '#8FD8FF', '#FF9FC4', '#FFC93C', '#F4F9FF', '#8A6A4A', '#C9D6DC', '#2E2A3A', '#FF7BAC'];
const EL_COL = { launchPad: '#FFC93C', boostRing: '#45D6FF', conveyor: '#7A7490', rotatingDisc: '#8E5CF2', movingPlatform: '#FF8A1F', drawbridge: '#9A6A3C', trapdoor: '#15121F', spinBlade: '#F2364B', swingArm: '#F2364B', snowballCannon: '#FFFFFF', icicle: '#BFE9FF', giftBox: '#2EC4B6', boostStrip: '#45D6FF', slowStrip: '#D0487A' };
const M_PER_PX = 4.2;          // pixels per metre at 1x
// critters (rallycritters.js): one dot per being in its colours, the snowball, the bauble, the present, the yeti's snow slide
const CRIT_COL = { reindeerCrossing: ['#8A5A36', '#D9C29A'], penguinParade: ['#1E1E26', '#F7F7F2'], toySoldiers: ['#D7262E', '#15151C'], snowmanRoller: ['#F3F8FF', '#2A2433'], elfThrower: ['#2E9E4F', '#F2364B'], yeti: ['#F4F7FB', '#7F93B4'], pendulumGate: ['#E0243A', '#FFC93C'] };
const _beings2d = [];
function drawCritter2D(ctx, pc, e, t, toScr, px, sc) {
  const c = e.critter, [fill, rim] = CRIT_COL[c.kind] || ['#FFFFFF', '#3A2348'];
  const dot = (x, z, r, f, s, a = 1) => { const [qx, qy] = toScr(x, z); ctx.globalAlpha = a; ctx.fillStyle = f; ctx.strokeStyle = s; ctx.lineWidth = 2 * sc; ctx.beginPath(); ctx.arc(qx, qy, Math.max(2, r * px), 0, Math.PI * 2); ctx.fill(); ctx.stroke(); ctx.globalAlpha = 1; };
  const cov = c.kind === 'yeti' ? snowCover(c, t) : 0;
  if (cov > 0) {                                     // the snow slide: from the yeti's edge across `cov` of the road
    ctx.beginPath();
    const n = Math.max(2, Math.ceil((c.s1 - c.s0) / 4));
    for (let i = 0; i <= 2 * n + 1; i++) {
      const up = i <= n, s = c.s0 + (c.s1 - c.s0) * (up ? i : 2 * n + 1 - i) / n, h = pc.positionAt(s, 0).half, p = pc.positionAt(s, c.side * (up ? h : h * (1 - 2 * cov)));
      const [qx, qy] = toScr(p.x, p.z); if (i) ctx.lineTo(qx, qy); else ctx.moveTo(qx, qy);
    }
    ctx.closePath(); ctx.fillStyle = '#F3F8FF'; ctx.globalAlpha = 0.9; ctx.fill(); ctx.globalAlpha = 1;
  }
  const warn = critterPhase(c, t)[0] === 1 && c.kind !== 'pendulumGate';
  for (const b of critterBeings(c, t, _beings2d)) dot(b.x, b.z, c.kind === 'pendulumGate' ? c.radius : isHerd(c.kind) ? 0.7 : 1.1, fill, warn && Math.sin(t * 14) > 0 ? '#FFC93C' : rim, c.kind === 'pendulumGate' && b.height - c.radius > CR.kartTop ? 0.45 : 1);
  const s = c.kind === 'snowmanRoller' ? snowball(c, t) : null;
  if (s) { const [x, z] = critterWorld(c, s.lat, s.along); dot(x, z, c.radius, '#FFFFFF', '#9AB0C8'); }
  if (c.kind === 'elfThrower') { const p = present(c, t); if (p.state) { const [x, z] = critterWorld(c, p.lat, p.along); dot(x, z, p.state === 1 ? c.radius * (0.4 + 0.6 * p.f) : c.radius * 0.8, p.state === 1 ? '#F2364B' : '#2EC4B6', '#FF7BAC', p.state === 1 ? 0.45 : p.state === 3 ? 1 - p.f : 1); } }
}
// items in play by type (1 snowball, 2 curling stone, 3 robin, 4 snow owl, 5 candy cane, 6 eggnog slick, 7 prank present, 8 jack-in-the-box)
const PJ_COL = [null, '#FFFFFF', '#8E8AA3', '#E8622C', '#ECEFF6', '#F2364B', '#F7E6B0', '#8A5CF6', '#2F6FD8'];

export function createRally2D(opts) {
  const { model } = opts;
  const canvas = document.createElement('canvas');
  canvas.className = 'ra3d ra2d';
  const ctx = canvas.getContext('2d', { alpha: false });
  if (!ctx) throw new Error('no 2D canvas');
  const tags = [];
  let W = 0, H = 0, drawMs = 0, frames = 0;
  const ro = typeof ResizeObserver === 'function' ? new ResizeObserver(() => resize()) : null;
  if (ro) ro.observe(canvas);
  function resize() {
    // layout size (before the drive screen's CSS rotation of its landscape UI; a bounding rect would be turned)
    const r = { width: canvas.clientWidth, height: canvas.clientHeight };
    if (!r.width || !r.height) return;
    const dpr = Math.min(window.devicePixelRatio || 1, 1.5);
    const w = Math.round(r.width * dpr), h = Math.round(r.height * dpr);
    if (w !== W || h !== H) { W = w; H = h; canvas.width = w; canvas.height = h; }
  }
  const dotShape = (c, x, y, r, slot) => {
    // the slot marker with the player's tag (as on the TV); a plain disc with the tag until the image has loaded
    const im = slotMarkerImage(slot);
    if (im.complete && im.naturalWidth) { const d = r * 2.5; c.drawImage(im, x - d / 2, y - d / 2, d, d); return; }
    const s = slotInfo(slot);
    c.fillStyle = s.color; c.strokeStyle = '#3A2348'; c.lineWidth = Math.max(2, r * 0.22);
    c.beginPath(); c.arc(x, y, r, 0, Math.PI * 2); c.fill(); c.stroke();
    c.fillStyle = s.textOn; c.font = `700 ${Math.round(r * 1.1)}px sans-serif`; c.textAlign = 'center'; c.textBaseline = 'middle';
    c.fillText(String(tagOfSlot(slot) ?? s.n), x, y + 1);
  };
  function render(state) {
    const t0 = performance.now();
    resize();
    if (!W) return;
    const me = state.me, sc = (W / 844) * 1.2 * (opts.zoom || 1), px = M_PER_PX * sc;
    const cx = W / 2, cy = H * 0.68;
    const a = me.psi;
    const toScr = (x, z) => {
      const dx = x - me.x, dz = z - me.z;
      // heading-up: forward (sin a, -cos a) maps to screen up
      const fwd = dx * Math.sin(a) - dz * Math.cos(a), rgt = dx * Math.cos(a) + dz * Math.sin(a);
      return [cx + rgt * px, cy - fwd * px];
    };
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.fillStyle = '#DCEBFA'; ctx.fillRect(0, 0, W, H);
    // stable horizon: the whole picture turns back by the phone's wheel angle about the screen centre (as the 3D view's camera roll)
    const roll = state.horizon === false ? 0 : Math.max(-Math.PI, Math.min(Math.PI, state.roll || 0));
    if (roll) { ctx.translate(W / 2, H / 2); ctx.rotate(-roll); ctx.translate(-W / 2, -H / 2); }
    const range = 130, jobs = [];
    // every road piece (main loop and shortcuts) near the kart, as segment jobs sorted by height so a higher deck is drawn over the one below
    for (const pc of model.pieces) {
      const M = pc.count, tp0 = pc.project(me.x, me.z, -1, me.y);
      if (tp0.dist > range + pc.maxVerge) continue;
      const k0 = tp0.seg, span = Math.ceil(range / (pc.length / M)), gaps = pc.data.gaps;
      const inGap = (u) => gaps.some((q) => u > q.u0 && u < q.u1);
      for (let i = -span; i <= span; i++) {
        let k = k0 + i; if (pc.isOpen) { if (k < 0 || k >= M - 1) continue; } else k = (k + M) % M;
        const k2 = pc._nx(k);
        if (inGap(pc.U[k])) continue;
        if (Math.hypot(pc.X[k] - me.x, pc.Z[k] - me.z) > range * 1.2) continue;
        jobs.push({ y: pc.Y[k], pc, k, k2 });
      }
    }
    jobs.sort((p, q) => p.y - q.y);
    for (const { pc, k, k2 } of jobs) {
      const hl = pc.Half[k], h2 = pc.Half[k2];
      const L1 = toScr(pc.X[k] + pc.Tz[k] * hl, pc.Z[k] - pc.Tx[k] * hl), R1 = toScr(pc.X[k] - pc.Tz[k] * hl, pc.Z[k] + pc.Tx[k] * hl);
      const L2 = toScr(pc.X[k2] + pc.Tz[k2] * h2, pc.Z[k2] - pc.Tx[k2] * h2), R2 = toScr(pc.X[k2] - pc.Tz[k2] * h2, pc.Z[k2] + pc.Tx[k2] * h2);
      const sec = pc.data.sections[pc.section[k]];
      for (const sgn of [-1, 1]) {        // the soft verge beside the road, out to the limit where the ground ends
        if ((sgn < 0 ? sec.leftEdge : sec.rightEdge) !== 'verge') continue;
        const l1 = pc.groundLimitAt(k, sgn), l2 = pc.groundLimitAt(k2, sgn);      // with the land beyond the verge (RallyLand)
        const P = (kk, d) => toScr(pc.X[kk] - pc.Tz[kk] * d, pc.Z[kk] + pc.Tx[kk] * d);
        const a = P(k, sgn * hl), b = P(k, sgn * l1), c = P(k2, sgn * l2), d2 = P(k2, sgn * h2);
        ctx.fillStyle = '#F4F9FF'; ctx.beginPath(); ctx.moveTo(a[0], a[1]); ctx.lineTo(b[0], b[1]); ctx.lineTo(c[0], c[1]); ctx.lineTo(d2[0], d2[1]); ctx.closePath(); ctx.fill();
        ctx.strokeStyle = '#3A3552'; ctx.lineWidth = 2 * sc; ctx.beginPath(); ctx.moveTo(b[0], b[1]); ctx.lineTo(c[0], c[1]); ctx.stroke();
      }
      const surf = pc.surfaceAt({ d: 0, half: hl, u: pc.U[k], section: pc.section[k] });
      ctx.fillStyle = SURF[surf] || SURF[0];
      ctx.beginPath(); ctx.moveTo(L1[0], L1[1]); ctx.lineTo(R1[0], R1[1]); ctx.lineTo(R2[0], R2[1]); ctx.lineTo(L2[0], L2[1]); ctx.closePath(); ctx.fill();
      if (sec.ceiling > 0) { ctx.fillStyle = 'rgba(40,34,70,.35)'; ctx.fill(); }          // under a roof
      ctx.strokeStyle = (k >> 1) % 2 ? '#F2364B' : '#FFF6E5'; ctx.lineWidth = 3 * sc;
      ctx.beginPath(); ctx.moveTo(L1[0], L1[1]); ctx.lineTo(L2[0], L2[1]); ctx.moveTo(R1[0], R1[1]); ctx.lineTo(R2[0], R2[1]); ctx.stroke();
    }
    // the elements as coloured spots
    for (const pc of model.pieces) for (const e of pc.elements) {
      if (Math.abs(e.cx - me.x) > range || Math.abs(e.cz - me.z) > range) continue;
      if (e.kind === 'boostStrip' || e.kind === 'slowStrip') {           // speed strips: the patch of road itself
        ctx.beginPath();
        const n = Math.max(2, Math.ceil((e.s1 - e.s0) / 4));
        for (let i = 0; i <= 2 * n + 1; i++) {
          const up = i <= n, s = e.s0 + (e.s1 - e.s0) * (up ? i : 2 * n + 1 - i) / n, c = pc.positionAt(s, 0), p = pc.positionAt(s, (up ? e.latMin : e.latMax) * c.half);
          const [qx, qy] = toScr(p.x, p.z); if (i) ctx.lineTo(qx, qy); else ctx.moveTo(qx, qy);
        }
        ctx.closePath(); ctx.fillStyle = EL_COL[e.kind]; ctx.globalAlpha = 0.75; ctx.fill(); ctx.globalAlpha = 1;
        continue;
      }
      if (e.critter) { drawCritter2D(ctx, pc, e, state.eclock ?? state.t, toScr, px, sc); continue; }
      const [sx, sy] = toScr(e.cx, e.cz);
      ctx.fillStyle = EL_COL[e.kind] || '#FFFFFF'; ctx.strokeStyle = '#3A2348'; ctx.lineWidth = 2 * sc;
      ctx.beginPath(); ctx.arc(sx, sy, (e.kind === 'rotatingDisc' ? e.radius : e.kind === 'spinBlade' ? e.length : 2.2) * px, 0, Math.PI * 2); ctx.globalAlpha = 0.7; ctx.fill(); ctx.globalAlpha = 1; ctx.stroke();
    }
    drawSanta2D(ctx, state.santa, toScr, px, sc);
    // the race items in play (rallyitems.js PJ): the eggnog slick as its spin area, everything else a dot in the item's colour
    for (const p of state.pj || []) {
      if (Math.abs(p.x - me.x) > range || Math.abs(p.z - me.z) > range) continue;
      const [sx, sy] = toScr(p.x, p.z), big = p.ty === 4;
      ctx.fillStyle = PJ_COL[p.ty] || '#FFFFFF'; ctx.strokeStyle = '#3A2348'; ctx.lineWidth = 2 * sc;
      ctx.beginPath(); ctx.arc(sx, sy, p.ty === 6 ? 2.3 * px : (big ? 7 : 4.5) * sc, 0, Math.PI * 2);
      if (p.ty === 6) { ctx.globalAlpha = 0.75; ctx.fill(); ctx.globalAlpha = 1; } else { ctx.fill(); ctx.stroke(); }
    }
    tags.length = 0;
    for (const o of state.others) {
      const [sx, sy] = toScr(o.x, o.z);
      if (Math.hypot(sx - W / 2, sy - H / 2) > Math.hypot(W, H) / 2 + 20) continue;
      dotShape(ctx, sx, sy, 11 * sc, o.slot);
    }
    ctx.save(); ctx.translate(cx, cy);
    ctx.fillStyle = '#FFC93C'; ctx.strokeStyle = '#3A2348'; ctx.lineWidth = 3 * sc;
    ctx.beginPath(); ctx.moveTo(0, -16 * sc); ctx.lineTo(11 * sc, 12 * sc); ctx.lineTo(0, 6 * sc); ctx.lineTo(-11 * sc, 12 * sc); ctx.closePath(); ctx.fill(); ctx.stroke();
    ctx.restore();
    drawMs = performance.now() - t0; frames++;
  }
  return {
    el: canvas, tags, kind: '2d', render, resetCamera() { }, setDetail() { },
    stats: () => ({ w: W, h: H, drawMs: +drawMs.toFixed(2), frames }),
    destroy() { if (ro) ro.disconnect(); },
  };
}
