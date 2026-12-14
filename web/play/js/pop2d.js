// Party Elephant phone page: Jingle Pop 2D fallback view (no WebGL, or `?no3d`): a top-down canvas, heading up, centred on the player's kart.
// Same interface as pop3d.js. The arena floors, ramps, spirals and the moving hazards are drawn flat; karts carry their balloon count.
import { drawSanta2D } from './santa.js';
import { slotInfo, slotMarkerImage } from './widgets.js';
import { tagOfSlot } from './store.js';
import { SURF } from './rallytrack.js';
import { armEndOf, trainCarAngles, pressStamping, popOutline, popOutlineSeed, OUTLINE_ZONE_K } from './popmodel.js';

const SURF_COL = ['#3E4149', '#F4F9FF', '#CFE3F4', '#8FD8FF', '#FF9FC4', '#FFC93C', '#F4F9FF', '#8A6A4A', '#C9D6DC', '#2E2A3A', '#FF7BAC'];
const EL_COL = { rotatingDisc: '#8E5CF2', icePlate: '#BFEFFF', spinBlade: '#F2364B', swingArm: '#F2364B', snowballCannon: '#2A2433', icicle: '#8FD8FF', press: '#B7C2D6', conveyor: '#5B5470', launchPad: '#FF8A1F', drum: '#F2364B', boostStrip: '#FFC93C', slowStrip: '#9A6A3C', giftBox: '#38B6FF', switchPlate: '#FFC93C', trapdoor: '#8B5A34', train: '#D8483A' };
const M_PER_PX = 4.2;
const surf = (s) => (typeof s === 'number' ? s : SURF[s] ?? 0);

export function createPop2D(opts) {
  const { model, dyn } = opts;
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
    const dpr = Math.min(window.devicePixelRatio || 1, 1.5), w = Math.round(r.width * dpr), h = Math.round(r.height * dpr);
    if (w !== W || h !== H) { W = w; H = h; canvas.width = w; canvas.height = h; }
  }
  const dot = (c, x, y, r, slot, b) => {
    const s = slotInfo(slot);
    c.fillStyle = s.color; c.strokeStyle = '#3A2348'; c.lineWidth = Math.max(2, r * 0.22);
    // the slot marker with the player's tag (as on the TV); a plain disc with the tag until the image has loaded
    const im = slotMarkerImage(slot);
    if (im.complete && im.naturalWidth) { const d = r * 2.5; c.drawImage(im, x - d / 2, y - d / 2, d, d); }
    else { c.beginPath(); c.arc(x, y, r, 0, Math.PI * 2); c.fill(); c.stroke();
      c.fillStyle = s.textOn; c.font = `700 ${Math.round(r * 1.1)}px sans-serif`; c.textAlign = 'center'; c.textBaseline = 'middle'; c.fillText(String(tagOfSlot(slot) ?? s.n), x, y + 1); }
    for (let i = 0; i < Math.min(5, b | 0); i++) { c.fillStyle = s.color; c.beginPath(); c.arc(x - (Math.min(5, b) - 1) * r * 0.35 + i * r * 0.7, y - r * 1.5, r * 0.34, 0, Math.PI * 2); c.fill(); c.stroke(); }
  };
  function render(state) {
    const t0 = performance.now();
    resize();
    if (!W) return;
    const me = state.me, t = state.eclock ?? state.t, sc = (W / 844) * 1.2, px = M_PER_PX * sc, cx = W / 2, cy = H * 0.68, a = me.psi;
    const toScr = (x, z) => { const dx = x - me.x, dz = z - me.z, fwd = dx * Math.sin(a) - dz * Math.cos(a), rgt = dx * Math.cos(a) + dz * Math.sin(a); return [cx + rgt * px, cy - fwd * px]; };
    const poly = (pts, fill, stroke) => { ctx.beginPath(); pts.forEach((p, i) => { const [x, y] = toScr(p[0], p[1]); if (i) ctx.lineTo(x, y); else ctx.moveTo(x, y); }); ctx.closePath(); if (fill) { ctx.fillStyle = fill; ctx.fill(); } if (stroke) { ctx.strokeStyle = stroke; ctx.lineWidth = 2 * sc; ctx.stroke(); } };
    const circ = (x, z, r, fill, stroke, al = 1) => { const [sx, sy] = toScr(x, z); ctx.globalAlpha = al; ctx.beginPath(); ctx.arc(sx, sy, r * px, 0, Math.PI * 2); if (fill) { ctx.fillStyle = fill; ctx.fill(); } if (stroke) { ctx.strokeStyle = stroke; ctx.lineWidth = 2 * sc; ctx.stroke(); } ctx.globalAlpha = 1; };
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.fillStyle = '#232A52'; ctx.fillRect(0, 0, W, H);
    // stable horizon: the whole picture turns back by the phone's wheel angle about the screen centre (as the 3D view's camera roll)
    const roll = state.horizon === false ? 0 : Math.max(-Math.PI, Math.min(Math.PI, state.roll || 0));
    if (roll) { ctx.translate(W / 2, H / 2); ctx.rotate(-roll); ctx.translate(-W / 2, -H / 2); }
    // floors, lowest first (a higher deck is drawn over the one below)
    const floors = model.floors.map((f, i) => ({ f, y: f.liftPeriod > 0 ? model.floorY(i, t) : f.y })).sort((p, q) => p.y - q.y);
    for (const { f } of floors) {
      const fill = SURF_COL[surf(f.surface)];
      if (f.shape === 'rect') { const s = Math.sin(f.heading), c = Math.cos(f.heading), pt = (u, v) => [f.x + u * c + v * s, f.z + u * s - v * c]; poly([pt(-f.hx, -f.hz), pt(f.hx, -f.hz), pt(f.hx, f.hz), pt(-f.hx, f.hz)], fill, '#3A3552'); }
      else {
        const [sx, sy] = toScr(f.x, f.z); ctx.beginPath(); ctx.arc(sx, sy, (f.shape === 'ring' ? f.r1 : f.r) * px, 0, Math.PI * 2);
        if (f.shape === 'ring') { ctx.arc(sx, sy, f.r0 * px, 0, Math.PI * 2, true); }
        ctx.fillStyle = fill; ctx.fill('evenodd'); ctx.strokeStyle = '#3A3552'; ctx.lineWidth = 2 * sc; ctx.stroke();
      }
    }
    for (const r of model.ramps) { const s = Math.sin(r.heading), c = Math.cos(r.heading), hw = r.width / 2, pt = (v, u) => [r.x + v * s + u * c, r.z - v * c + u * s]; poly([pt(0, -hw), pt(r.length, -hw), pt(r.length, hw), pt(0, hw)], '#E8D9A8', '#3A3552'); }
    for (const z of model.zones) {
      if (z.id === 'drift') continue;
      const c = SURF_COL[surf(z.surface)];
      if (z.shape === 'disc' && z.surface === 'ice') {     // the ice zones' natural lobed outline (the sim uses it too)
        const sd = popOutlineSeed(z.x, z.z); ctx.globalAlpha = 0.55; ctx.beginPath();
        for (let i = 0; i < 48; i++) { const a = (i / 48) * Math.PI * 2, r = z.r * popOutline(sd, a, OUTLINE_ZONE_K), [qx, qy] = toScr(z.x + Math.sin(a) * r, z.z - Math.cos(a) * r); if (i) ctx.lineTo(qx, qy); else ctx.moveTo(qx, qy); }
        ctx.closePath(); ctx.fillStyle = c; ctx.fill(); ctx.globalAlpha = 1;
      } else if (z.shape === 'disc') circ(z.x, z.z, z.r, c, null, 0.55);
      else if (z.shape === 'ring') { const [sx, sy] = toScr(z.x, z.z); ctx.beginPath(); ctx.arc(sx, sy, z.r1 * px, 0, Math.PI * 2); ctx.arc(sx, sy, z.r0 * px, 0, Math.PI * 2, true); ctx.globalAlpha = 0.5; ctx.fillStyle = c; ctx.fill('evenodd'); ctx.globalAlpha = 1; }
    }
    for (const sp of model.spirals) { ctx.strokeStyle = '#E8D9A8'; ctx.lineWidth = sp.width * px; ctx.beginPath(); const [sx, sy] = toScr(sp.cx, sp.cz), a0 = sp.a0; const n = 24; for (let i = 0; i <= n; i++) { const an = a0 + (sp.sweep * i) / n, [qx, qy] = toScr(sp.cx + Math.sin(an) * sp.radius, sp.cz - Math.cos(an) * sp.radius); if (i) ctx.lineTo(qx, qy); else ctx.moveTo(qx, qy); } void sx; void sy; ctx.stroke(); }
    // solids and elements
    for (const s of model.solids) {
      if (dyn.solidGone[model.solids.indexOf(s)]) continue;
      const [px2, pz2, ph] = model.solidPose(s, t);
      if (s.shape === 'rect') { const sn = Math.sin(ph), c = Math.cos(ph), pt = (u, v) => [px2 + u * c + v * sn, pz2 + u * sn - v * c]; poly([pt(-s.hx, -s.hz), pt(s.hx, -s.hz), pt(s.hx, s.hz), pt(-s.hx, s.hz)], s.breakable ? '#FF9F43' : '#C98A5A', '#3A2348'); }
      else circ(px2, pz2, s.r, '#7A4B2B', '#3A2348');
    }
    model.elements.forEach((p, i) => {
      const e = p.data;
      if (Math.abs(p.cx - me.x) > 140 || Math.abs(p.cz - me.z) > 140) return;
      const col = EL_COL[e.kind] || '#FFFFFF';
      if (e.kind === 'icePlate') circ(p.cx, p.cz, e.r || 4, dyn.plateBroken[i] ? '#DCEBF5' : col, '#3A2348', 0.9);
      else if (e.kind === 'spinBlade' || e.kind === 'swingArm') { const [sx, sy] = toScr(p.cx, p.cz); ctx.strokeStyle = col; ctx.lineWidth = 3 * sc * 2; for (let k = 0; k < p.arms; k++) { const [ex, ez] = armEndOf(p, t, k), [qx, qy] = toScr(ex, ez); ctx.beginPath(); ctx.moveTo(sx, sy); ctx.lineTo(qx, qy); ctx.stroke(); } }
      else if (e.kind === 'train') { for (const an of trainCarAngles(e, t)) circ(Math.sin(an) * (e.values.radius ?? 50), -Math.cos(an) * (e.values.radius ?? 50), 3.2, col, '#3A2348'); }
      else if (e.kind === 'icicle') circ(p.cx, p.cz, p.radius, col, null, 0.35);
      else if (e.kind === 'press') { const st = pressStamping(p, t); circ(p.cx, p.cz, 3, st.on ? '#F2364B' : col, '#3A2348', 0.8); }
      else if (e.shape === 'rect') {
        let fill = col;
        if (e.kind === 'trapdoor') { const f = (((t / Math.max(p.period, 0.05) + p.phase) % 1) + 1) % 1; fill = f < p.open ? '#15122E' : f > 1 - 0.6 / Math.max(p.period, 0.05) ? '#FF5A36' : col; }
        const s = Math.sin(e.heading), c = Math.cos(e.heading), pt = (u, v) => [e.x + u * c + v * s, e.z + u * s - v * c]; poly([pt(-e.hx, -e.hz), pt(e.hx, -e.hz), pt(e.hx, e.hz), pt(-e.hx, e.hz)], fill, null);
      }
      else circ(p.cx, p.cz, e.r || 1.4, col, '#3A2348', 0.8);
    });
    model.boxes.forEach((b, i) => { if (state.bd && (state.bd[(i / 30) | 0] & (1 << i % 30))) return; const [bx, bz] = model.boxPos(b, t); circ(bx, bz, 1, '#FF7BAC', '#FFC93C'); });
    if (state.zr > 0 && state.zr < model.rimRadius - 0.5) { const [sx, sy] = toScr(0, 0); ctx.beginPath(); ctx.arc(sx, sy, model.rimRadius * px, 0, Math.PI * 2); ctx.arc(sx, sy, state.zr * px, 0, Math.PI * 2, true); ctx.globalAlpha = 0.55; ctx.fillStyle = '#5A3A28'; ctx.fill('evenodd'); ctx.globalAlpha = 1; }
    for (const p of state.pj || []) circ(p.x, p.z, p.ty === 9 ? 7.5 : 0.7, p.ty === 9 ? '#8FD8FF' : '#FFFFFF', '#3A2348', p.ty === 9 ? 0.4 : 1);
    drawSanta2D(ctx, state.santa, toScr, px, sc);
    tags.length = 0;
    for (const o of state.others) { if (o.s >= 5 && o.s !== 7) continue; const [sx, sy] = toScr(o.x, o.z); if (Math.hypot(sx - W / 2, sy - H / 2) > Math.hypot(W, H) / 2 + 20) continue; dot(ctx, sx, sy, 11 * sc, o.slot, o.b); }
    ctx.save(); ctx.translate(cx, cy);
    ctx.fillStyle = '#FFC93C'; ctx.strokeStyle = '#3A2348'; ctx.lineWidth = 3 * sc;
    ctx.beginPath(); ctx.moveTo(0, -16 * sc); ctx.lineTo(11 * sc, 12 * sc); ctx.lineTo(0, 6 * sc); ctx.lineTo(-11 * sc, 12 * sc); ctx.closePath(); ctx.fill(); ctx.stroke();
    ctx.restore();
    drawMs = performance.now() - t0; frames++;
  }
  return { el: canvas, tags, kind: '2d', render, resetCamera() { }, setDetail() { }, stats: () => ({ w: W, h: H, drawMs: +drawMs.toFixed(2), jsMs: +drawMs.toFixed(2), frames, draws: 0, verts: 0 }), destroy() { if (ro) ro.disconnect(); } };
}
