// Party Elephant phone page: Jingle Rally 2D fallback view (no WebGL): a top-down canvas, heading up, centred on the
// player's kart. Same interface as rally3d.js; the screen says "2D view" on it (like the Sizzle 3D diagnostic line).
import { slotInfo } from './widgets.js';

const SURF = ['#6B6784', '#EEF6FF', '#CFE3F4', '#8FD8FF', '#FF9FC4', '#FFC93C'];
const M_PER_PX = 4.2;          // pixels per metre at 1x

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
    const r = canvas.getBoundingClientRect();
    if (!r.width || !r.height) return;
    const dpr = Math.min(window.devicePixelRatio || 1, 1.5);
    const w = Math.round(r.width * dpr), h = Math.round(r.height * dpr);
    if (w !== W || h !== H) { W = w; H = h; canvas.width = w; canvas.height = h; }
  }
  const dotShape = (c, x, y, r, slot) => {
    const s = slotInfo(slot);
    c.fillStyle = s.color; c.strokeStyle = '#3A2348'; c.lineWidth = Math.max(2, r * 0.22);
    c.beginPath(); c.arc(x, y, r, 0, Math.PI * 2); c.fill(); c.stroke();
    c.fillStyle = s.textOn; c.font = `700 ${Math.round(r * 1.1)}px sans-serif`; c.textAlign = 'center'; c.textBaseline = 'middle';
    c.fillText(String(s.n), x, y + 1);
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
    const M = model.count, range = 130;
    const k0 = model.project(me.x, me.z, -1).seg;
    const span = Math.ceil(range / (model.length / M));
    const gaps = model.data.gaps;
    const inGap = (u) => gaps.some((q) => u > q.u0 && u < q.u1);
    for (let i = -span; i <= span; i++) {
      const k = (k0 + i + M) % M, k2 = (k + 1) % M;
      if (inGap(model.U[k])) continue;
      const hl = model.Half[k], h2 = model.Half[k2];
      const L1 = toScr(model.X[k] + model.Tz[k] * hl, model.Z[k] - model.Tx[k] * hl), R1 = toScr(model.X[k] - model.Tz[k] * hl, model.Z[k] + model.Tx[k] * hl);
      const L2 = toScr(model.X[k2] + model.Tz[k2] * h2, model.Z[k2] - model.Tx[k2] * h2), R2 = toScr(model.X[k2] - model.Tz[k2] * h2, model.Z[k2] + model.Tx[k2] * h2);
      const sec = model.data.sections[model.section[k]];
      for (const sgn of [-1, 1]) {        // the soft verge beside the road, out to the limit where the ground ends
        if ((sgn < 0 ? sec.leftEdge : sec.rightEdge) !== 'verge') continue;
        const l1 = model.vergeLimit(model.section[k], hl), l2 = model.vergeLimit(model.section[k2], h2);
        const P = (kk, d) => toScr(model.X[kk] - model.Tz[kk] * d, model.Z[kk] + model.Tx[kk] * d);
        const a = P(k, sgn * hl), b = P(k, sgn * l1), c = P(k2, sgn * l2), d2 = P(k2, sgn * h2);
        ctx.fillStyle = '#F4F9FF'; ctx.beginPath(); ctx.moveTo(a[0], a[1]); ctx.lineTo(b[0], b[1]); ctx.lineTo(c[0], c[1]); ctx.lineTo(d2[0], d2[1]); ctx.closePath(); ctx.fill();
        ctx.strokeStyle = '#3A3552'; ctx.lineWidth = 2 * sc; ctx.beginPath(); ctx.moveTo(b[0], b[1]); ctx.lineTo(c[0], c[1]); ctx.stroke();
      }
      const surf = model.surfaceAt({ d: 0, half: hl, u: model.U[k], section: model.section[k] });
      ctx.fillStyle = SURF[surf] || SURF[0];
      ctx.beginPath(); ctx.moveTo(L1[0], L1[1]); ctx.lineTo(R1[0], R1[1]); ctx.lineTo(R2[0], R2[1]); ctx.lineTo(L2[0], L2[1]); ctx.closePath(); ctx.fill();
      ctx.strokeStyle = (k >> 1) % 2 ? '#F2364B' : '#FFF6E5'; ctx.lineWidth = 3 * sc;
      ctx.beginPath(); ctx.moveTo(L1[0], L1[1]); ctx.lineTo(L2[0], L2[1]); ctx.moveTo(R1[0], R1[1]); ctx.lineTo(R2[0], R2[1]); ctx.stroke();
    }
    tags.length = 0;
    for (const o of state.others) {
      const [sx, sy] = toScr(o.x, o.z);
      if (sx < -20 || sx > W + 20 || sy < -20 || sy > H + 20) continue;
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
