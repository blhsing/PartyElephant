// The phone page's version stamp (web/play/_tools/stamp.mjs): index.html loads app.css and app.js with `?v=`, and its import map gives
// every module the same version. Fails when the map is malformed or misses a module of the stamped version's era is not detectable, so:
//   - fails: no import map, a malformed one, or the css / js entry without the map's version;
//   - warns (exit 0): the stamp is older than the code (run `node web/play/_tools/stamp.mjs` before a deploy).
//   node web/test/stamp-test.mjs
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { codeHash, modules, stamped } from '../play/_tools/stamp.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const html = fs.readFileSync(path.join(here, '../play/index.html'), 'utf8');
const m = html.match(/<script type="importmap" data-v="([0-9a-f]+)">([^<]*)<\/script>/);
assert.ok(m, 'index.html has the import map');
const v = m[1], map = JSON.parse(m[2]);
assert.ok(html.includes(`css/app.css?v=${v}`), 'app.css carries the version');
assert.ok(html.includes(`js/app.js?v=${v}`), 'app.js carries the version');
for (const [k, to] of Object.entries(map.imports)) assert.equal(to, k + '?v=' + v, k);
assert.ok(map.imports['./js/app.js'] && map.imports['./js/base.js'], 'the map lists the modules');
// the stamp is idempotent
assert.equal(stamped(stamped(html, v), v), stamped(html, v));
const missing = modules().filter((x) => !map.imports['./' + x]);
if (v !== codeHash() || missing.length) console.log(`stamp: WARNING index.html is stamped v=${v}, the code is v=${codeHash()}${missing.length ? ` (${missing.length} modules not in the map)` : ''}: run node web/play/_tools/stamp.mjs before deploying`);
console.log('stamp: ok');
