// Dev harness: a tiny static server for checking the phone's 3D views in full and light model mode without a game (web/test/models-view.html).
//   node web/test/models-serve.mjs [port=47820]   then open http://127.0.0.1:47820/test/models-view.html?game=rally&models=full
// Serves web/play at /, game/assets/minigames at /models and game/assets/characters at /models/characters (as the cloud and dev servers do), web/test at /test and the git-ignored .local at /local
// (recorded test data such as the item play-test, web/test/pop-items.html).
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const repo = path.resolve(here, '..', '..');
const roots = [['/models/characters/', path.join(repo, 'game', 'assets', 'characters')], ['/models/', path.join(repo, 'game', 'assets', 'minigames')], ['/test/', here], ['/local/', path.join(repo, '.local')], ['/', path.join(repo, 'web', 'play')]];
const TYPES = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.json': 'application/json', '.css': 'text/css', '.glb': 'model/gltf-binary',
  '.jpg': 'image/jpeg', '.png': 'image/png', '.webp': 'image/webp', '.woff2': 'font/woff2', '.svg': 'image/svg+xml', '.bin': 'application/octet-stream', '.opus': 'audio/ogg', '.mp3': 'audio/mpeg' };
const port = Number(process.argv[2]) || 47820;

http.createServer((req, res) => {
  const url = new URL(req.url, 'http://x');
  const [prefix, dir] = roots.find(([p]) => url.pathname.startsWith(p));
  const file = path.join(dir, decodeURIComponent(url.pathname.slice(prefix.length)));
  if (!file.startsWith(dir) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) { res.writeHead(404); res.end(); return; }
  const ext = path.extname(file).toLowerCase(), type = TYPES[ext];
  if (!type) { res.writeHead(404); res.end(); return; }
  const headers = { 'Content-Type': type, 'Cache-Control': url.pathname.includes('/textures/lib') ? 'public, max-age=31536000, immutable' : 'no-cache' };
  let body = fs.readFileSync(file);
  if (ext === '.glb' && /\bbr\b/.test(req.headers['accept-encoding'] || '')) { body = zlib.brotliCompressSync(body, { params: { [zlib.constants.BROTLI_PARAM_QUALITY]: 4 } }); headers['Content-Encoding'] = 'br'; }
  res.writeHead(200, { ...headers, 'Content-Length': body.length });
  res.end(body);
}).listen(port, '127.0.0.1', () => console.log(`models harness on http://127.0.0.1:${port}/test/models-view.html`));
