// Party Elephant phone page: Jingle Rally's radial speed lines while my kart boosts (rallyscreen.js draws them on its 2D overlay, under the HUD).
// The lines are the TV's (RallySpeedLines): a polar strip rendered in Blender (assets-src/fx/fx_boost.py -> img/rally_speedlines.webp, u = angle,
// v = centre .. screen edge) unwrapped once per overlay size into a small canvas, then drawn stretched with a stepped flip so they flicker
// like wind. Strong as the boost fires, a light veil while it lasts, fading out as it ends. Nothing is drawn (or built) until the first boost.
//   const lines = createSpeedLines();  per frame: lines.draw(ctx, W, H, boosting, power, nowMs)
const URL_LINES = new URL('../img/rally_speedlines.webp', import.meta.url).href;

export function createSpeedLines() {
  let strip = null, loading = false, cache = null, onAt = -1e9, offAt = -1e9, was = false, step = 0, stepAt = 0;
  function load() {
    if (loading) return;
    loading = true;
    const img = new Image();
    img.onload = () => {
      const c = document.createElement('canvas'); c.width = img.width; c.height = img.height;
      const x = c.getContext('2d', { willReadFrequently: true }); x.drawImage(img, 0, 0);
      strip = { w: c.width, h: c.height, d: x.getImageData(0, 0, c.width, c.height).data };
    };
    img.src = URL_LINES;
  }
  // the lines for one overlay shape, at about a third of its resolution (they are soft streaks: stretched up they look the same)
  function build(W, H) {
    const w = Math.max(64, Math.min(480, Math.round(W / 3))), h = Math.max(36, Math.round(w * H / W)), aspect = W / H;
    const c = document.createElement('canvas'); c.width = w; c.height = h;
    const x = c.getContext('2d'), img = x.createImageData(w, h), o = img.data, s = strip;
    for (let j = 0; j < h; j++) {
      const dy = ((j + 0.5) / h) * 2 - 1;
      for (let i = 0; i < w; i++) {
        const dx = ((i + 0.5) / w) * 2 - 1, v = Math.max(Math.abs(dx), Math.abs(dy));
        let u = Math.atan2(dy, dx * aspect) / (Math.PI * 2); u -= Math.floor(u);
        const su = Math.min(s.w - 1, (u * s.w) | 0), sv = Math.min(s.h - 1, (v * s.h) | 0);
        const k = (j * w + i) * 4;
        o[k] = o[k + 1] = o[k + 2] = 255; o[k + 3] = s.d[(sv * s.w + su) * 4];
      }
    }
    x.putImageData(img, 0, 0);
    return { W, H, c };
  }
  return {
    draw(ctx, W, H, on, power, now) {
      if (on && !was) onAt = now;
      if (!on && was) offAt = now;
      was = on;
      const since = (now - onAt) / 1000, off = (now - offAt) / 1000;
      const a = on ? Math.min(1, since / 0.06) * (0.28 + 0.22 * Math.max(0, 1 - since / 0.45) * power) : off < 0.25 ? 0.28 * (1 - off / 0.25) : 0;
      if (a < 0.004) return;
      if (!strip) { load(); return; }
      if (!cache || cache.W !== W || cache.H !== H) cache = build(W, H);
      if (now - stepAt > 66) { stepAt = now; step = (step + 1 + ((Math.random() * 3) | 0)) % 4; }
      ctx.save();
      ctx.globalAlpha = Math.min(1, a);             // the TV's strengths (RallySpeedLines.Drive)
      ctx.translate(step & 1 ? W : 0, step & 2 ? H : 0);
      ctx.scale(step & 1 ? -1 : 1, step & 2 ? -1 : 1);
      ctx.drawImage(cache.c, 0, 0, W, H);
      ctx.restore();
    },
  };
}
