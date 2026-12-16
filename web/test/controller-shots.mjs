// Screenshots of the controller screens (web/test/controller-view.html) on landscape phones, at High graphics, with a thumb on the stick
// and one on the action button (stick games). Written to .local/shots/controllers/<label>/<game>-<phone>.png.
//   node web/test/controller-shots.mjs <label> [games...] [--phones=a,b]
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { PHONES, startBrowser, sleep } from './ctl-harness.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
const label = args.find((a) => !a.startsWith('--')) || 'now';
const GAMES = {
  'glide-tilt': '?game=glide&glide=tilt&motion=1',
  'glide-stick': '?game=glide&glide=stick',
  trapdoor: '?game=trapdoor',
  bumper: '?game=bumper',
  sizzle: '?game=sizzle&motion=1',
};
const games = args.filter((a) => !a.startsWith('--') && a !== label);
const phArg = args.find((a) => a.startsWith('--phones='));
const phones = phArg ? phArg.slice(9).split(',') : ['android', 'iphone', 'iphoneLocked90', 'iphoneLocked270', 'portrait'];
const out = path.resolve(here, '..', '..', '.local', 'shots', 'controllers', label);
const B = await startBrowser('shots');
if (!B) { console.log('controller-shots: SKIPPED (no Chrome / Edge)'); process.exit(0); }
for (const g of games.length ? games : Object.keys(GAMES)) for (const ph of phones) {
  const P = PHONES[ph];
  const page = await B.open(P, '/test/controller-view.html' + GAMES[g]);
  if (!page.ready) { console.log(`${g}/${ph}: not ready`); await page.close(); continue; }
  await page.holdSensors();
  await sleep(g === 'sizzle' ? 4000 : 900);
  // thumbs: the stick (from its resting place, pushed up and right) and the action button
  const at = await page.ev(`(() => { const c = (s) => { const e = [...document.querySelectorAll(s)].find((x) => x.getClientRects().length && x.offsetParent !== null); if (!e) return null; const r = e.getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; };
    return { stick: c('.stickpad .stick-base'), dash: c('.dash') }; })()`);
  const pts = [];
  if (at.stick && !g.includes('tilt') && g !== 'sizzle') pts.push({ x: at.stick.x, y: at.stick.y, id: 1 });
  if (at.dash) pts.push({ x: at.dash.x, y: at.dash.y, id: 2 });
  if (pts.length) {
    await page.touch('touchStart', pts); await sleep(60);
    const mv = pts.map((p) => (p.id === 1 ? { ...p, x: p.x + 26, y: p.y - 34 } : p));
    await page.touch('touchMove', mv); await sleep(250);
  }
  const file = path.join(out, `${g}-${ph}.png`);
  await page.shot(file);
  if (pts.length) await page.touch('touchEnd', []);
  console.log(file, page.errors.length ? 'errors: ' + page.errors.slice(0, 2).join(' | ') : '');
  await page.close();
}
B.close();
setTimeout(() => process.exit(0), 900);
