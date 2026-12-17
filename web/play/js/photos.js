// Party Elephant phone page: gift photos — download over the game connection (getPhoto), capture and upload.
import { h, t, sleep } from './base.js';
import { btn, sheet, toast, icon } from './widgets.js';

let sendFn = () => false;
export function initPhotos(send) { sendFn = send; }

// ---------------------------------------------------------------- download
const cache = new Map();    // "giftId|size|version" → Promise<string|null> (blob URL)
const pending = new Map();  // "giftId|size" → {chunks, resolve, timer}
const queue = [];
let active = 0;
const MAX_ACTIVE = 2;

function pump() {
  while (active < MAX_ACTIVE && queue.length) {
    const job = queue.shift();
    const key = job.giftId + '|' + job.size;
    if (pending.has(key)) { pending.get(key).waiters.push(job.resolve); continue; }
    active++;
    const p = { chunks: [], waiters: [job.resolve], timer: setTimeout(() => finish(key, null), 20000) };
    pending.set(key, p);
    sendFn({ t: 'getPhoto', giftId: job.giftId, size: job.size });
  }
}
function finish(key, url) {
  const p = pending.get(key);
  if (!p) return;
  pending.delete(key);
  clearTimeout(p.timer);
  active--;
  p.waiters.forEach((r) => r(url));
  pump();
}
/** Server → phone `photo` chunk. */
export function onPhotoChunk(m) {
  const key = m.giftId + '|' + m.size;
  const p = pending.get(key);
  if (!p) return;
  if (m.missing) { finish(key, null); return; }
  p.chunks[m.seq] = m.data;
  if (!m.last) return;
  try {
    const bin = atob(p.chunks.join(''));
    const bytes = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
    finish(key, URL.createObjectURL(new Blob([bytes], { type: 'image/jpeg' })));
  } catch { finish(key, null); }
}
/** Promise of a blob URL for a gift photo (null when missing). Cached per photoVersion. */
export function getPhoto(giftId, size = 'thumb', version = 0) {
  const ck = giftId + '|' + size + '|' + version;
  if (cache.has(ck)) return cache.get(ck);
  const pr = new Promise((resolve) => { queue.push({ giftId, size, resolve }); pump(); })
    .then((url) => { if (!url) cache.delete(ck); return url; });
  cache.set(ck, pr);
  return pr;
}
/** The connection dropped: fail what was in flight so it is asked again later. */
export function resetPhotoTransfers() { for (const key of [...pending.keys()]) finish(key, null); }

const io = 'IntersectionObserver' in globalThis ? new IntersectionObserver((entries) => {
  for (const e of entries) if (e.isIntersecting) { io.unobserve(e.target); e.target._load && e.target._load(); }
}, { rootMargin: '200px' }) : null;
/** <div class="photo"> that loads its thumbnail when scrolled into view. */
export function photoThumb(gift) {
  const el = h('div.photo.loading');
  el._load = async () => {
    const url = await getPhoto(gift.giftId, 'thumb', gift.photoVersion);
    el.classList.remove('loading');
    if (url) el.append(h('img', { src: url, alt: '', draggable: false }));
    else el.classList.add('missing');
  };
  if (io) io.observe(el); else el._load();
  return el;
}

// ---------------------------------------------------------------- upload
const acks = new Map(); // upId → resolve
export function onPhotoAck(m) { const r = acks.get(m.upId); if (r) { acks.delete(m.upId); r(m); } }

/** Downscale to ≤1600 px on the long side and re-encode as JPEG q 0.8. Accepts a Blob/File or a canvas source. */
async function toJpeg(source, sw, sh) {
  const scale = Math.min(1, 1600 / Math.max(sw, sh));
  const w = Math.max(1, Math.round(sw * scale)), hh = Math.max(1, Math.round(sh * scale));
  const c = document.createElement('canvas');
  c.width = w; c.height = hh;
  const g = c.getContext('2d');
  g.fillStyle = '#fff'; g.fillRect(0, 0, w, hh);
  g.drawImage(source, 0, 0, w, hh);
  const blob = await new Promise((r) => c.toBlob(r, 'image/jpeg', 0.8));
  if (!blob) throw new Error('encode');
  return blob;
}
async function fileToJpeg(file) {
  let bmp = null;
  if (globalThis.createImageBitmap) {
    try { bmp = await createImageBitmap(file, { imageOrientation: 'from-image' }); } catch { bmp = null; }
  }
  if (bmp) { const b = await toJpeg(bmp, bmp.width, bmp.height); bmp.close && bmp.close(); return b; }
  const url = URL.createObjectURL(file);
  try {
    const img = new Image();
    await new Promise((ok, no) => { img.onload = ok; img.onerror = no; img.src = url; });
    return await toJpeg(img, img.naturalWidth, img.naturalHeight);
  } finally { URL.revokeObjectURL(url); }
}
async function blobToBase64(blob) {
  const buf = new Uint8Array(await blob.arrayBuffer());
  let s = '';
  for (let i = 0; i < buf.length; i += 0x8000) s += String.fromCharCode.apply(null, buf.subarray(i, i + 0x8000));
  return btoa(s);
}
/** Chunked upload (PROTOCOL §2.1 `photo`). onProgress(0..1). Resolves to the photoAck. */
export async function uploadPhoto(blob, onProgress) {
  const b64 = await blobToBase64(blob);
  const upId = (crypto.randomUUID ? crypto.randomUUID() : String(Date.now()) + Math.random().toString(36).slice(2));
  const N = 48 * 1024;
  const total = Math.ceil(b64.length / N) || 1;
  const ack = new Promise((resolve) => {
    acks.set(upId, resolve);
    setTimeout(() => { if (acks.delete(upId)) resolve({ ok: false, error: 'timeout' }); }, 45000);
  });
  for (let i = 0; i < total; i++) {
    sendFn({ t: 'photo', upId, seq: i, last: i === total - 1, data: b64.slice(i * N, (i + 1) * N) });
    onProgress && onProgress((i + 1) / total);
    if (i % 3 === 2) await sleep(30); // let other messages through on slow links
  }
  return ack;
}

// ---------------------------------------------------------------- capture UI
let captureOpen = null;
export const isCapturing = () => !!captureOpen;
/**
 * Camera sheet: live viewfinder (getUserMedia) with a shutter, or the system camera through <input capture>.
 * opts: {title, onBusy(bool)} — onBusy(true) while the system camera may hide the page (no `vis:false` then).
 */
export function openCapture(opts = {}) {
  if (captureOpen) return captureOpen.done;
  let stream = null, finished = false, resolveDone;
  const done = new Promise((r) => { resolveDone = r; });
  const video = h('video.cam', { playsInline: true, muted: true, autoplay: true });
  video.setAttribute('playsinline', '');
  const stage = h('div.cam-stage', video, h('div.cam-frame'));
  const status = h('p.cam-status');
  const bar = h('div.bar', h('i'));
  const fileIn = h('input', { type: 'file', accept: 'image/*', capture: 'environment', hidden: true });
  const stop = () => { if (stream) { stream.getTracks().forEach((x) => x.stop()); stream = null; } };
  const end = (result) => { if (finished) return; finished = true; stop(); captureOpen = null; opts.onBusy && opts.onBusy(false); s.close(); resolveDone(result); };

  const send = async (blobPromise) => {
    shutter.setDisabled(true); pick.setDisabled(true);
    status.textContent = t('photo.sending');
    s.body.classList.add('sending');
    try {
      const blob = await blobPromise;
      const ack = await uploadPhoto(blob, (p) => { bar.firstChild.style.width = Math.round(p * 100) + '%'; });
      if (ack.ok) { toast(t('photo.sent'), 'good'); end(true); return; }
      status.textContent = t('photo.err.' + (ack.error || 'failed'));
    } catch { status.textContent = t('photo.err.failed'); }
    s.body.classList.remove('sending');
    shutter.setDisabled(!stream); pick.setDisabled(false);
  };
  const shutter = btn({
    label: t('photo.shoot'), icon: 'camera', kind: 'red', onclick: () => {
      if (!stream || !video.videoWidth) return;
      stage.classList.add('snap');
      send(toJpeg(video, video.videoWidth, video.videoHeight));
    },
  });
  const pick = btn({ label: t('photo.useCamera'), icon: 'phone', kind: 'cream', small: true, onclick: () => { opts.onBusy && opts.onBusy(true); fileIn.click(); } });
  fileIn.addEventListener('change', () => {
    opts.onBusy && opts.onBusy(false);
    const f = fileIn.files && fileIn.files[0];
    fileIn.value = '';
    if (f) send(fileToJpeg(f));
  });
  const s = sheet([h('p.sheet-text', opts.text || t('photo.prompt')), stage, status, bar, shutter, pick, fileIn],
    { title: opts.title || t('photo.title'), tab: 'ice', cls: 'camsheet', onClose: () => end(false) });
  captureOpen = { done, close: () => end(false) };

  (async () => {
    if (!(navigator.mediaDevices && navigator.mediaDevices.getUserMedia)) throw new Error('nocam');
    stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: 'environment' }, width: { ideal: 1920 }, height: { ideal: 1080 } }, audio: false });
    if (finished) { stop(); return; }
    video.srcObject = stream;
    await video.play().catch(() => { });
  })().catch((e) => {
    if (e && e.message !== 'nocam') console.warn('camera unavailable:', e.name || e);
    // No in-page camera (sign-in popup, permission denied, desktop): the system camera / picker still works.
    stage.classList.add('nocam');
    stage.replaceChildren(h('div.cam-none', icon('camera'), h('span', t('photo.noLive'))));
    shutter.hidden = true;
    pick.classList.remove('small', 'cream'); pick.classList.add('red');
  });
  return done;
}
export function closeCapture() { if (captureOpen) captureOpen.close(); }

// ---------------------------------------------------------------- full-screen viewer with pinch zoom
/** extra: an element shown above the footer (the AI price receipt), or null. */
export function openViewer(gift, footer, extra = null) {
  const img = h('img.viewer-img', { alt: '', draggable: false });
  const stage = h('div.viewer-stage.loading', img);
  let scale = 1, tx = 0, ty = 0;
  const pts = new Map();
  let startDist = 0, startScale = 1, last = null, lastTap = 0;
  const apply = () => {
    const r = stage.getBoundingClientRect();
    const maxX = Math.max(0, (r.width * scale - r.width) / 2), maxY = Math.max(0, (r.height * scale - r.height) / 2);
    tx = Math.min(maxX, Math.max(-maxX, tx)); ty = Math.min(maxY, Math.max(-maxY, ty));
    img.style.transform = `translate3d(${tx}px,${ty}px,0) scale(${scale})`;
  };
  stage.addEventListener('pointerdown', (e) => {
    try { stage.setPointerCapture(e.pointerId); } catch { }
    pts.set(e.pointerId, e);
    if (pts.size === 2) { const [a, b] = [...pts.values()]; startDist = Math.hypot(a.clientX - b.clientX, a.clientY - b.clientY); startScale = scale; }
    last = { x: e.clientX, y: e.clientY };
    const now = performance.now();
    if (pts.size === 1 && now - lastTap < 300) { scale = scale > 1.2 ? 1 : 2.5; if (scale === 1) { tx = 0; ty = 0; } img.classList.add('smooth'); apply(); setTimeout(() => img.classList.remove('smooth'), 220); }
    lastTap = now;
  });
  stage.addEventListener('pointermove', (e) => {
    if (!pts.has(e.pointerId)) return;
    pts.set(e.pointerId, e);
    if (pts.size >= 2) {
      const [a, b] = [...pts.values()];
      const d = Math.hypot(a.clientX - b.clientX, a.clientY - b.clientY);
      if (startDist > 0) scale = Math.min(5, Math.max(1, startScale * d / startDist));
    } else if (last && scale > 1) { tx += e.clientX - last.x; ty += e.clientY - last.y; }
    last = { x: e.clientX, y: e.clientY };
    apply();
  });
  const up = (e) => { pts.delete(e.pointerId); if (pts.size < 2) startDist = 0; if (scale <= 1.02) { scale = 1; tx = 0; ty = 0; apply(); } const rest = [...pts.values()][0]; last = rest ? { x: rest.clientX, y: rest.clientY } : null; };
  stage.addEventListener('pointerup', up); stage.addEventListener('pointercancel', up);
  stage.addEventListener('wheel', (e) => { e.preventDefault(); scale = Math.min(5, Math.max(1, scale * (e.deltaY < 0 ? 1.15 : 0.87))); apply(); }, { passive: false });

  const close = () => { wrap.classList.add('out'); setTimeout(() => wrap.remove(), 160); };
  const wrap = h('div.viewer', stage,
    h('div.viewer-top', h('span.viewer-no', '#' + gift.number), h('span.viewer-tip', t('we.zoomTip')), btn({ icon: 'close', kind: 'cream', block: false, cls: 'round', onclick: close, aria: t('common.close') })),
    extra, footer && h('div.viewer-foot', footer(close)));
  document.getElementById('sheets').append(wrap);
  // Show the thumbnail at once, then swap in the full photo.
  getPhoto(gift.giftId, 'thumb', gift.photoVersion).then((u) => { if (u && !img.src) img.src = u; });
  getPhoto(gift.giftId, 'full', gift.photoVersion).then((u) => { stage.classList.remove('loading'); if (u) img.src = u; else if (!img.src) stage.classList.add('missing'); });
  return { close };
}
