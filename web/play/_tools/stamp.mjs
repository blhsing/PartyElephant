// Party Elephant phone page: stamps index.html with a version of the page's code, so a browser that kept an old copy of a script or of
// the stylesheet (a captive-portal WebView, Brave, an old heuristic cache) cannot mix it with a new page: app.css and app.js get `?v=<hash>`,
// and an import map gives every module under js/ the same `?v=` (the modules import each other by relative path; the map turns the
// resolved URL into the versioned one; browsers without import maps just load the plain URLs, revalidated by their ETag as before).
// The hash is over every js / css file, so it changes exactly when the code does. Run before a deploy (web/test/stamp-test.mjs checks it):
//   node web/play/_tools/stamp.mjs [--check]
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';

const play = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const walk = (dir) => fs.readdirSync(dir, { withFileTypes: true }).flatMap((e) => (e.isDirectory() ? walk(path.join(dir, e.name)) : [path.join(dir, e.name)]));
export function modules() {
  return walk(path.join(play, 'js')).filter((f) => f.endsWith('.js')).map((f) => path.relative(play, f).split(path.sep).join('/')).sort();
}
/** Every stylesheet under css/ (app.css, and tv.css that the browser TV view loads with the same version). */
export function styles() {
  return fs.readdirSync(path.join(play, 'css')).filter((f) => f.endsWith('.css')).map((f) => 'css/' + f).sort();
}
export function codeHash() {
  const h = crypto.createHash('sha1');
  for (const rel of [...modules(), ...styles()]) { h.update(rel); h.update(fs.readFileSync(path.join(play, rel)).toString('utf8').replace(/\r\n/g, '\n')); }
  return h.digest('hex').slice(0, 10);
}
export function stamped(html, v = codeHash()) {
  const map = { imports: Object.fromEntries(modules().map((m) => ['./' + m, './' + m + '?v=' + v])) };
  const nl = html.includes('\r\n') ? '\r\n' : '\n';
  html = html.replace(/<link rel="stylesheet" href="css\/app\.css(\?v=[^"]*)?">/, `<link rel="stylesheet" href="css/app.css?v=${v}">`);
  html = html.replace(/<script type="importmap"[^>]*>[\s\S]*?<\/script>\r?\n/, '');
  // the main script keeps whatever attributes follow its src (the boot status's onerror hook)
  html = html.replace(/<script type="module" src="js\/app\.js(\?v=[^"]*)?"([^>]*)><\/script>/,
    (m, q, rest) => `<script type="importmap" data-v="${v}">${JSON.stringify(map)}</script>${nl}<script type="module" src="js/app.js?v=${v}"${rest}></script>`);
  return html;
}
if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const file = path.join(play, 'index.html');
  const html = fs.readFileSync(file, 'utf8'), next = stamped(html);
  if (process.argv.includes('--check')) { console.log(html === next ? 'index.html is stamped with the current code' : 'index.html is NOT stamped with the current code: run node web/play/_tools/stamp.mjs'); process.exit(html === next ? 0 : 1); }
  fs.writeFileSync(file, next);
  console.log('stamped index.html: v=' + codeHash() + ', ' + modules().length + ' modules');
}
