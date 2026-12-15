// Jingle Pop on the phone: the screen-space cues of the items and talents that land on the player's own kart, drawn on the HUD overlay canvas
// (popscreen.js, and the item harness web/test/pop-items.html). The TV's moments, seen from the driver's seat:
//   hit          a red vignette that snaps in and fades (a balloon popped)
//   soot         Soot Cloud: the picture goes dark, smudged with soot from the edges, for as long as the view's `so` lasts
//   love         Group Hug: a pink glow round the edges with hearts drifting up
//   towed        Tow Hook: gold streaks pulling in from the edges (the hook bit)
//   shieldOn     Bauble Shield: a pale blue edge glow; shieldBreak: a white flash and cracks (it took a hit)
//   mirrorOn / hollyOn / talent: a short glow in the item's or the talent's colour
// popFxEvents(me, prev) finds them from two views (pure, tested in web/test/pop-test.mjs); PopScreenFx keeps their timers and paints them.
// Everything is a few gradient fills a frame, and nothing at all while no cue is live.

import { FX } from './popdrive.js';

/** Talent colours, KartTalents order (as the TV's TalentArt). */
export const TALENT_COL = ['#FF8A1F', '#FF6FA3', '#8FD8FF', '#C98A4B', '#6E6880', '#8A5CF6'];

const on = (v) => (v ?? 0) > 0;

/**
 * The cue events between two of the player's own views (`me`, `prev`: parsePopView's me): 'hit', 'soot', 'love', 'towed', 'shieldOn',
 * 'shieldBreak', 'mirrorOn', 'hollyOn', 'talent'. A shield that vanishes with time left (more than 0.3 s) while no balloon was lost broke on a hit.
 */
export function popFxEvents(me, prev) {
  if (!me || !prev) return [];
  const ev = [], fx = me.fx | 0, pf = prev.fx | 0, alive = (me.s ?? 0) <= 2;
  if ((me.b ?? 0) < (prev.b ?? 0) && (prev.s ?? 0) <= 4) ev.push('hit');
  if (!alive) return ev;
  if (on(me.so) && !on(prev.so)) ev.push('soot');
  if (on(me.lv) && !on(prev.lv)) ev.push('love');
  if ((fx & FX.towed) && !(pf & FX.towed)) ev.push('towed');
  if (on(me.sh) && !on(prev.sh)) ev.push('shieldOn');
  else if (!on(me.sh) && (prev.sh ?? 0) > 0.3 && (me.b ?? 0) >= (prev.b ?? 0)) ev.push('shieldBreak');
  if (on(me.mi) && !on(prev.mi)) ev.push('mirrorOn');
  if (on(me.ho) && !on(prev.ho)) ev.push('hollyOn');
  if ((me.tc ?? 0) > (prev.tc ?? 0) + 20 && (prev.tc ?? 0) <= 0.1) ev.push('talent');
  return ev;
}

/** A small deterministic random stream (the same soot every frame of one cloud). */
function rng(seed) { let s = (seed | 0) || 1; return () => { s = Math.imul(s ^ (s >>> 15), 2246822507) ^ Math.imul(s ^ (s >>> 13), 3266489909); s ^= s >>> 16; return ((s >>> 0) % 100000) / 100000; }; }

/** The smudges of one soot cloud in units of the screen height (x 0..aspect): mostly round the edges, two big ones reaching in. */
export function sootBlobs(seed, aspect = 2, n = 14) {
  const R = rng(seed * 4099 + 7), out = [];
  for (let i = 0; i < n; i++) {
    const edge = i % 4;                   // left, right, top, bottom
    const t = R();
    let x = edge === 0 ? R() * 0.18 : edge === 1 ? aspect - R() * 0.18 : t * aspect;
    let y = edge === 2 ? R() * 0.15 : edge === 3 ? 1 - R() * 0.12 : t;
    const big = i < 2;
    if (big) { x = aspect * (0.15 + 0.7 * R()); y = 0.15 + 0.2 * R(); }
    out.push({ x, y, r: big ? 0.2 + R() * 0.08 : 0.1 + R() * 0.12, a: 0.55 + R() * 0.35, ph: R() * 6.28 });
  }
  return out;
}

const DUR = { hit: 0.45, towed: 0.55, shieldOn: 0.4, shieldBreak: 0.55, glow: 0.4 };

export class PopScreenFx {
  constructor() { this.reset(); }

  reset() {
    this.hitAt = -1e9; this.towAt = -1e9; this.shieldAt = -1e9; this.breakAt = -1e9; this.glowAt = -1e9; this.glowCol = '#FFC93C';
    this.soot = 0; this.sootIn = 0; this.sootBlobs = null; this.sootSeed = 1;
    this.love = 0; this.loveIn = 0;
  }

  /** One view of the own kart: returns its cue events (for haptics and sounds). `now` in ms. */
  feed(me, prev, now) {
    const ev = popFxEvents(me, prev);
    const s = now / 1000;
    for (const e of ev) {
      switch (e) {
        case 'hit': this.hitAt = s; break;
        case 'soot': this.sootSeed = ((now | 0) % 9973) + 1; this.sootBlobs = null; break;
        case 'towed': this.towAt = s; break;
        case 'shieldOn': this.shieldAt = s; break;
        case 'shieldBreak': this.breakAt = s; break;
        case 'mirrorOn': this.glowAt = s; this.glowCol = '#E6F2FF'; break;
        case 'hollyOn': this.glowAt = s; this.glowCol = '#3BC47A'; break;
        case 'talent': this.glowAt = s; this.glowCol = TALENT_COL[me.tal | 0] || '#FFC93C'; break;
        default: break;
      }
    }
    const alive = (me?.s ?? 0) <= 2;
    this.soot = alive ? Math.max(0, me?.so ?? 0) : 0;
    this.love = alive ? Math.max(0, me?.lv ?? 0) : 0;
    return ev;
  }

  /** True while something is drawn (the caller may skip the overlay work otherwise). */
  live(now) {
    const s = now / 1000;
    return this.soot > 0 || this.sootIn > 0.01 || this.love > 0 || this.loveIn > 0.01 || s - this.hitAt < DUR.hit || s - this.towAt < DUR.towed
      || s - this.shieldAt < DUR.shieldOn || s - this.breakAt < DUR.shieldBreak || s - this.glowAt < DUR.glow;
  }

  /** Paints the live cues on a 2D context of W x H pixels. `dt` (s) eases the soot and the hug in and out. */
  draw(ctx, W, H, now, dt = 1 / 30) {
    if (!W || !H) return;
    const s = now / 1000, m = Math.min(W, H);
    // ease the lasting ones: in fast, out over their last half second
    const ease = (cur, left) => { const want = Math.min(1, left / 0.5); return cur + (want - cur) * Math.min(1, dt * (want > cur ? 9 : 4)); };
    this.sootIn = ease(this.sootIn, this.soot);
    this.loveIn = ease(this.loveIn, this.love);
    if (!this.live(now)) return;
    ctx.save();
    if (this.sootIn > 0.01) this.drawSoot(ctx, W, H, s);
    if (this.loveIn > 0.01) this.drawLove(ctx, W, H, s, m);
    const glow = (col, a) => {             // a glow round the edges
      if (a <= 0.01) return;
      const g = ctx.createRadialGradient(W / 2, H / 2, m * 0.32, W / 2, H / 2, Math.hypot(W, H) * 0.55);
      g.addColorStop(0, 'rgba(0,0,0,0)'); g.addColorStop(1, col);
      ctx.globalAlpha = Math.min(1, a); ctx.fillStyle = g; ctx.fillRect(0, 0, W, H); ctx.globalAlpha = 1;
    };
    const k = (at, d) => Math.max(0, 1 - (s - at) / d);
    glow('#F2364B', k(this.hitAt, DUR.hit) ** 1.5 * 0.9);
    if (s - this.hitAt < 0.07) { ctx.globalAlpha = 0.22; ctx.fillStyle = '#FFFFFF'; ctx.fillRect(0, 0, W, H); ctx.globalAlpha = 1; }
    glow('#8FD8FF', k(this.shieldAt, DUR.shieldOn) * 0.7);
    glow(this.glowCol, k(this.glowAt, DUR.glow) * 0.65);
    const tw = k(this.towAt, DUR.towed);
    if (tw > 0) this.drawTow(ctx, W, H, tw, m);
    const br = k(this.breakAt, DUR.shieldBreak);
    if (br > 0) this.drawBreak(ctx, W, H, br, m);
    ctx.restore();
  }

  drawSoot(ctx, W, H, s) {
    const a = this.sootIn;
    // the whole picture darkens, more at the edges, and soot smudges hang over it
    ctx.globalAlpha = a;
    const g = ctx.createRadialGradient(W / 2, H * 0.55, Math.min(W, H) * 0.1, W / 2, H * 0.55, Math.hypot(W, H) * 0.6);
    g.addColorStop(0, 'rgba(24,21,20,0.38)'); g.addColorStop(1, 'rgba(18,16,15,0.86)');
    ctx.fillStyle = g; ctx.fillRect(0, 0, W, H);
    if (!this.sootBlobs) this.sootBlobs = sootBlobs(this.sootSeed, W / H);
    for (const b of this.sootBlobs) {
      const r = b.r * H * (1 + 0.04 * Math.sin(s * 1.3 + b.ph)), x = b.x * H + Math.sin(s * 0.7 + b.ph) * H * 0.01, y = b.y * H;
      const bg = ctx.createRadialGradient(x, y, 0, x, y, r);
      bg.addColorStop(0, `rgba(20,18,17,${(b.a * a).toFixed(3)})`); bg.addColorStop(0.6, `rgba(28,25,24,${(b.a * 0.7 * a).toFixed(3)})`); bg.addColorStop(1, 'rgba(30,27,26,0)');
      ctx.globalAlpha = 1; ctx.fillStyle = bg; ctx.beginPath(); ctx.arc(x, y, r, 0, Math.PI * 2); ctx.fill();
    }
    ctx.globalAlpha = 1;
  }

  drawLove(ctx, W, H, s, m) {
    const a = this.loveIn;
    const g = ctx.createRadialGradient(W / 2, H / 2, m * 0.35, W / 2, H / 2, Math.hypot(W, H) * 0.55);
    g.addColorStop(0, 'rgba(255,111,163,0)'); g.addColorStop(1, 'rgba(255,79,123,0.55)');
    ctx.globalAlpha = a; ctx.fillStyle = g; ctx.fillRect(0, 0, W, H);
    // hearts drifting up along both sides
    ctx.fillStyle = '#FF4F7B';
    for (let i = 0; i < 8; i++) {
      const side = i % 2, ph = (s * 0.45 + i * 0.27) % 1;
      const x = side ? W - m * (0.06 + 0.05 * ((i * 7) % 3)) : m * (0.06 + 0.05 * ((i * 5) % 3)), y = H * (1.05 - ph * 1.1), r = m * (0.03 + 0.012 * (i % 3));
      ctx.globalAlpha = a * Math.min(1, (1 - ph) * 3) * 0.9;
      heart(ctx, x + Math.sin(s * 2 + i) * m * 0.015, y, r);
    }
    ctx.globalAlpha = 1;
  }

  drawTow(ctx, W, H, k, m) {
    // gold streaks pulling in from the edges toward the middle
    ctx.strokeStyle = '#FFD45A'; ctx.lineCap = 'round';
    const n = 14, cx = W / 2, cy = H / 2, R = Math.hypot(W, H) * 0.55;
    for (let i = 0; i < n; i++) {
      const ang = (i / n) * Math.PI * 2 + i * 0.37, u = 1 - k;
      const r0 = R * (1 - 0.25 * u), r1 = R * (0.78 - 0.35 * u);
      ctx.globalAlpha = k * 0.85; ctx.lineWidth = m * 0.012 * (0.6 + (i % 3) * 0.3);
      ctx.beginPath(); ctx.moveTo(cx + Math.cos(ang) * r0, cy + Math.sin(ang) * r0); ctx.lineTo(cx + Math.cos(ang) * r1, cy + Math.sin(ang) * r1); ctx.stroke();
    }
    ctx.globalAlpha = 1;
  }

  drawBreak(ctx, W, H, k, m) {
    if (k > 0.85) { ctx.globalAlpha = (k - 0.85) / 0.15 * 0.5; ctx.fillStyle = '#FFFFFF'; ctx.fillRect(0, 0, W, H); }
    // glass cracks from a point high in the picture, and pale blue shards flying out
    const cx = W * 0.5, cy = H * 0.38, R = rng(11);
    ctx.strokeStyle = '#EAF8FF'; ctx.lineWidth = Math.max(1.5, m * 0.006); ctx.globalAlpha = k * 0.9;
    for (let i = 0; i < 9; i++) {
      let a = (i / 9) * Math.PI * 2 + R() * 0.4, x = cx, y = cy;
      ctx.beginPath(); ctx.moveTo(x, y);
      for (let j = 0; j < 3; j++) { a += (R() - 0.5) * 0.6; const l = m * (0.12 + R() * 0.12); x += Math.cos(a) * l; y += Math.sin(a) * l; ctx.lineTo(x, y); }
      ctx.stroke();
    }
    ctx.fillStyle = '#BFE8FF';
    const u = 1 - k;
    for (let i = 0; i < 12; i++) {
      const a = (i / 12) * Math.PI * 2 + R(), d = m * (0.1 + u * (0.5 + R() * 0.4)), x = cx + Math.cos(a) * d, y = cy + Math.sin(a) * d + u * u * m * 0.3, r = m * (0.012 + R() * 0.012);
      ctx.beginPath(); ctx.moveTo(x, y - r); ctx.lineTo(x + r, y); ctx.lineTo(x, y + r * 1.4); ctx.lineTo(x - r * 0.8, y); ctx.closePath(); ctx.fill();
    }
    ctx.globalAlpha = 1;
  }
}

function heart(ctx, x, y, r) {
  ctx.beginPath();
  ctx.moveTo(x, y + r * 0.9);
  ctx.bezierCurveTo(x - r * 1.4, y - r * 0.1, x - r * 0.7, y - r * 1.2, x, y - r * 0.45);
  ctx.bezierCurveTo(x + r * 0.7, y - r * 1.2, x + r * 1.4, y - r * 0.1, x, y + r * 0.9);
  ctx.fill();
}
