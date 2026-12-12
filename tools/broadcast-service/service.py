#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Party Elephant broadcast speech service (plan section 4.9 / 4.11).

A small HTTP front for two vLLM-Omni servers that run Qwen3-TTS 1.7B (the VoiceDesign model and the Base/clone model).
Dependencies: aiohttp (already present in a vLLM venv) and, optionally, opencc (traditional -> simplified for spoken
lines; without it the text is sent unchanged and /health says "t2s": false). Everything else is the standard library.

  GET  /health   JSON: models ready, voices, version, warm-up state                      (open, no key)
  GET  /voices   JSON: the approved entries of voices.json
  POST /speak    {voice, lang: zh|en, level: calm|lively|shouting|dramatic, text, seed?, sample?, mode?}
                 -> streams raw PCM s16le mono (chunked). Headers: X-Sample-Rate, X-Voice, X-Mode, X-Seed, X-Ref-Source, X-Ref-Ms
                 ?mode=clone (default) | design.  sample:true uses a fresh random seed (a different take every time).
  POST /warm     pre-render the reference clips (body optional: {voices, langs, levels, wait, force}); GET /warm = progress

Clone mode: the first line for a (voice, lang, level) renders a short reference clip with VoiceDesign (voice description +
delivery phrase of that level, from voices.json), caches it on disk, and then every line is a Base-model clone of that
reference, so the voice stays the same from line to line. Design mode sends description + delivery to VoiceDesign for every line.

Config (environment, each can be overridden on the command line, see --help):
  PE_VOICES        path of voices.json                        (default: ./voices.json, else ../../game/data/voices.json)
  PE_CACHE         reference clip cache directory             (default: ./cache)
  PE_VD_URL        VoiceDesign vLLM-Omni server               (default http://127.0.0.1:8191)
  PE_BASE_URL      Base (clone) vLLM-Omni server              (default http://127.0.0.1:8192)
  PE_UPSTREAM_KEY  bearer key of the two model servers, if they were started with --api-key
  PE_KEY           shared secret; if set, every call except /health needs the header X-PE-Key: <secret>
  PE_HOST/PE_PORT  listen address                             (default 127.0.0.1:8190; use 0.0.0.0 only together with PE_KEY)
  PE_WARM=1        render all missing references at startup (waits for the VoiceDesign server first)
  PE_MAX_TEXT      longest accepted text in characters        (default 400)
  PE_VD_CONC       simultaneous reference renders              (default 4)
"""
import argparse
import asyncio
import base64
import hashlib
import hmac
import io
import json
import logging
import os
import random
import sys
import time
import wave

import aiohttp
from aiohttp import web

VERSION = "0.1.0"
SAMPLE_RATE = 24000
LEVELS = ("calm", "lively", "shouting", "dramatic")
LANG_NAME = {"zh": "Chinese", "en": "English"}
# Reference sentences (Simplified Chinese as sent to the model, same sentence as the earlier voice tests).
REF_TEXT = {
    "zh": "各位观众晚安，欢迎收看叮当派对，今天的比赛一定会非常精彩，请大家坐稳了。",
    "en": "Good evening everyone, welcome to the show. Today's race is going to be a great one, so hold on tight.",
}
REF_SEED = 7
HERE = os.path.dirname(os.path.abspath(__file__))
log = logging.getLogger("broadcast")

try:  # optional
    from opencc import OpenCC
    _t2s = OpenCC("t2s").convert
except Exception:  # pragma: no cover
    _t2s = None
    # fallback without opencc: a character table (t2s_map.json beside the service or PE_T2S_MAP), single characters only
    _map_path = os.environ.get("PE_T2S_MAP") or os.path.join(HERE, "t2s_map.json")
    if os.path.exists(_map_path):
        try:
            with open(_map_path, encoding="utf-8") as _f:
                _tbl = str.maketrans(json.load(_f))
            _t2s = lambda s: s.translate(_tbl)  # noqa: E731
        except Exception:
            pass


def to_simplified(text):
    return _t2s(text) if _t2s else text


class HttpError(Exception):
    def __init__(self, status, message, **extra):
        super().__init__(message)
        self.status, self.message, self.extra = status, message, extra

    def response(self):
        return web.json_response(dict(error=self.message, **self.extra), status=self.status)


# ------------------------------------------------------------------ voice catalogue (reloaded when the file changes)
class Catalogue:
    def __init__(self, path):
        self.path = path
        self._mtime = None
        self.data = {}
        self.voices = {}
        self.refresh()

    def refresh(self):
        try:
            st = os.stat(self.path)
        except OSError as e:
            if self._mtime is not None:
                log.warning("voices.json not readable (%s), keeping the last version", e)
            return self.voices
        if st.st_mtime_ns == self._mtime:
            return self.voices
        try:
            with open(self.path, encoding="utf-8") as f:
                data = json.load(f)
            voices = {v["id"]: v for v in data["voices"] if v.get("approved")}
        except Exception as e:
            log.error("voices.json is invalid (%s), keeping the last version", e)
            self._mtime = st.st_mtime_ns  # do not retry until it changes again
            return self.voices
        self._mtime, self.data, self.voices = st.st_mtime_ns, data, voices
        log.info("voices.json loaded: v%s, approved voices: %s", data.get("version"), ", ".join(voices) or "none")
        return self.voices

    def get(self, vid):
        v = self.refresh().get(vid)
        if v is None:
            raise HttpError(404, "unknown or unapproved voice", voice=vid, voices=sorted(self.voices))
        return v


def instructions_for(voice, lang, level):
    """VoiceDesign instruction text: description + delivery phrase of the level (Simplified for zh)."""
    try:
        desc, delivery = voice["description"][lang], voice["delivery"][lang][level]
    except KeyError:
        raise HttpError(400, f"voice {voice['id']} has no {lang}/{level} text")
    text = desc + "，" + delivery if lang == "zh" else desc + ". " + delivery
    return to_simplified(text) if lang == "zh" else text


def ref_text_for(voice, lang):
    own = (voice.get("ref_text") or {}).get(lang)
    return to_simplified(own) if (own and lang == "zh") else (own or REF_TEXT[lang])


def pcm_to_wav(pcm, sr):
    buf = io.BytesIO()
    with wave.open(buf, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(sr)
        w.writeframes(pcm)
    return buf.getvalue()


# ------------------------------------------------------------------ upstream (vLLM-Omni) access
class Upstream:
    def __init__(self, cfg):
        self.cfg = cfg
        self.session = None
        self.vd_sem = asyncio.Semaphore(cfg.vd_conc)
        self._ready = {}

    async def start(self):
        self.session = aiohttp.ClientSession(
            connector=aiohttp.TCPConnector(limit=0),
            timeout=aiohttp.ClientTimeout(total=None, sock_connect=5, sock_read=180))

    async def close(self):
        if self.session:
            await self.session.close()

    def _headers(self):
        return {"Authorization": "Bearer " + self.cfg.upstream_key} if self.cfg.upstream_key else {}

    def url(self, kind):
        return self.cfg.vd_url if kind == "design" else self.cfg.base_url

    def post(self, kind, payload):
        return self.session.post(self.url(kind) + "/v1/audio/speech", json=payload, headers=self._headers())

    async def ready(self, kind):
        """True if the model server answers (cached for 2 s)."""
        now = time.monotonic()
        hit = self._ready.get(kind)
        if hit and now - hit[0] < 2:
            return hit[1]
        ok = False
        for path in ("/health", "/v1/models"):
            try:
                async with self.session.get(self.url(kind) + path, headers=self._headers(), timeout=aiohttp.ClientTimeout(total=2)) as r:
                    if r.status == 200:
                        ok = True
                        break
            except Exception:
                pass
        self._ready[kind] = (now, ok)
        return ok

    async def render_all(self, payload):
        """Collect a whole VoiceDesign render. Returns (pcm bytes, sample rate)."""
        async with self.vd_sem:
            async with self.post("design", payload) as r:
                if r.status != 200:
                    raise HttpError(502, "VoiceDesign server error", upstream_status=r.status, detail=(await r.text())[:300])
                sr = int(r.headers.get("x-audio-sample-rate") or SAMPLE_RATE)
                return await r.read(), sr


# ------------------------------------------------------------------ reference clips (cache on disk + in memory)
class References:
    def __init__(self, cfg, up):
        self.dir, self.up = cfg.cache, up
        os.makedirs(self.dir, exist_ok=True)
        self.mem = {}        # (voice, lang, level) -> dict(hash, data_url, seconds, ms)
        self.inflight = {}   # (voice, lang, level) -> Future of the render

    @staticmethod
    def key_hash(instr, ref_text, lang):
        return hashlib.sha1(f"{lang}|{REF_SEED}|{instr}|{ref_text}".encode("utf-8")).hexdigest()[:10]

    def path_for(self, voice, lang, level, h):
        return os.path.join(self.dir, f"{voice['id']}__{lang}__{level}__{h}.wav")

    def is_cached(self, voice, lang, level):
        h = self.key_hash(instructions_for(voice, lang, level), ref_text_for(voice, lang), lang)
        k = (voice["id"], lang, level)
        return (k in self.mem and self.mem[k]["hash"] == h) or os.path.exists(self.path_for(voice, lang, level, h))

    async def get(self, voice, lang, level, force=False):
        """-> (data_url, ref_text, source 'memory'|'disk'|'rendered', ms spent on the reference)."""
        t0 = time.perf_counter()
        instr = instructions_for(voice, lang, level)
        rtext = ref_text_for(voice, lang)
        h = self.key_hash(instr, rtext, lang)
        k = (voice["id"], lang, level)
        m = self.mem.get(k)
        if m and m["hash"] == h and not force:
            return m["data_url"], rtext, "memory", 0
        if k in self.inflight:                       # several first requests share one render
            fut = self.inflight[k]
            await asyncio.shield(fut)
            return self.mem[k]["data_url"], rtext, "shared", round((time.perf_counter() - t0) * 1000)
        fut = asyncio.get_running_loop().create_future()
        self.inflight[k] = fut
        try:
            path = self.path_for(voice, lang, level, h)
            source = "disk"
            if force or not os.path.exists(path):
                source = "rendered"
                await self._render(voice, lang, level, instr, rtext, h, path)
            with open(path, "rb") as f:
                wav = f.read()
            with wave.open(io.BytesIO(wav)) as w:
                secs = w.getnframes() / w.getframerate()
            self.mem[k] = dict(hash=h, data_url="data:audio/wav;base64," + base64.b64encode(wav).decode(), seconds=secs)
            fut.set_result(True)
            ms = round((time.perf_counter() - t0) * 1000)
            if source == "rendered":
                log.info("reference rendered: %s %s %s %.1f s in %d ms", voice["id"], lang, level, secs, ms)
            return self.mem[k]["data_url"], rtext, source, ms
        except BaseException as e:
            fut.set_exception(e if isinstance(e, Exception) else RuntimeError("cancelled"))
            fut.exception()  # mark retrieved (no 'never retrieved' warning)
            raise
        finally:
            self.inflight.pop(k, None)

    async def _render(self, voice, lang, level, instr, rtext, h, path):
        last = None
        for attempt in range(2):                      # a runaway or empty reference would spoil every clone: try twice
            payload = dict(input=rtext, task_type="VoiceDesign", instructions=instr, language=LANG_NAME[lang],
                           stream=True, stream_format="audio", response_format="pcm", seed=REF_SEED + attempt)
            pcm, sr = await self.up.render_all(payload)
            secs = len(pcm) / 2 / sr
            if 0.8 <= secs <= 15:
                for old in os.listdir(self.dir):      # drop stale references of this voice/lang/level
                    if old.startswith(f"{voice['id']}__{lang}__{level}__") and old != os.path.basename(path):
                        try:
                            os.remove(os.path.join(self.dir, old))
                        except OSError:
                            pass
                tmp = path + f".tmp{os.getpid()}"
                with open(tmp, "wb") as f:
                    f.write(pcm_to_wav(pcm[: len(pcm) // 2 * 2], sr))
                os.replace(tmp, path)
                return
            last = secs
            log.warning("reference for %s/%s/%s has %.1f s, retrying", voice["id"], lang, level, secs)
        raise HttpError(502, "reference render gave an unusable clip", seconds=round(last or 0, 2))


# ------------------------------------------------------------------ warm-up
class Warmer:
    def __init__(self, app):
        self.app = app
        self.state = dict(running=False, total=0, done=0, errors=0, started=None, finished=None, items=[])
        self.task = None

    def targets(self, voices=None, langs=None, levels=None):
        cat = self.app["cat"]
        out = []
        for vid, v in sorted(cat.refresh().items()):
            if voices and vid not in voices:
                continue
            for lang in (langs or LANG_NAME):
                for level in (levels or LEVELS):
                    if lang in v.get("description", {}) and level in v.get("delivery", {}).get(lang, {}):
                        out.append((v, lang, level))
        return out

    def start(self, voices=None, langs=None, levels=None, force=False):
        if self.task and not self.task.done():
            return self.task
        targets = self.targets(voices, langs, levels)
        self.state = dict(running=True, total=len(targets), done=0, errors=0, started=time.time(), finished=None, items=[])
        self.task = asyncio.create_task(self._run(targets, force))
        return self.task

    async def _run(self, targets, force):
        refs = self.app["refs"]
        t0 = time.perf_counter()

        async def one(v, lang, level):
            try:
                _, _, source, ms = await refs.get(v, lang, level, force=force)
                item = dict(voice=v["id"], lang=lang, level=level, source=source, ms=ms)
            except Exception as e:
                self.state["errors"] += 1
                item = dict(voice=v["id"], lang=lang, level=level, error=str(e)[:200])
            self.state["items"].append(item)
            self.state["done"] += 1
        try:
            await asyncio.gather(*[one(*t) for t in targets])
        finally:
            self.state.update(running=False, finished=time.time(), seconds=round(time.perf_counter() - t0, 2))
            log.info("warm-up finished: %d refs, %d errors, %.1f s", self.state["done"], self.state["errors"], self.state["seconds"])


async def startup_warm(app):
    up = app["up"]
    for _ in range(300):                              # wait up to 10 min for the VoiceDesign server
        if await up.ready("design"):
            break
        await asyncio.sleep(2)
    else:
        log.error("startup warm-up: VoiceDesign server never became ready")
        return
    app["warmer"].start()


# ------------------------------------------------------------------ handlers
@web.middleware
async def guard(request, handler):
    key = request.app["cfg"].key
    if key and request.path != "/health":
        if not hmac.compare_digest(request.headers.get("X-PE-Key", "").encode(), key.encode()):
            return web.json_response(dict(error="missing or wrong X-PE-Key"), status=401)
    try:
        return await handler(request)
    except HttpError as e:
        return e.response()


async def health(request):
    app = request.app
    up, cat = app["up"], app["cat"]
    voices = cat.refresh()
    d, b = await asyncio.gather(up.ready("design"), up.ready("base"))
    w = app["warmer"].state
    return web.json_response(dict(
        status="ok" if (d and b) else "degraded", version=VERSION, models=dict(design=d, base=b), models_ready=bool(d and b),
        voices=sorted(voices), voices_version=cat.data.get("version"), t2s=_t2s is not None, levels=list(LEVELS),
        refs_cached=len(app["refs"].mem), active_streams=app["active"][0],
        warm=dict(running=w["running"], done=w["done"], total=w["total"], errors=w["errors"]), auth=bool(app["cfg"].key)))


async def voices(request):
    cat = request.app["cat"]
    vs = cat.refresh()
    return web.json_response(dict(version=cat.data.get("version"), model=cat.data.get("model"), delivery_levels=cat.data.get("delivery_levels", list(LEVELS)),
                                  defaults=cat.data.get("defaults"), voices=[vs[k] for k in vs]))


async def warm(request):
    w = request.app["warmer"]
    if request.method == "GET":
        return web.json_response(w.state)
    try:
        body = await request.json() if request.can_read_body else {}
    except Exception:
        raise HttpError(400, "body must be JSON")
    body = body or {}
    task = w.start(voices=body.get("voices"), langs=body.get("langs"), levels=body.get("levels"), force=bool(body.get("force")))
    if body.get("wait") or request.query.get("wait") == "1":
        await asyncio.shield(task)
        return web.json_response(w.state)
    return web.json_response(w.state, status=202)


async def speak(request):
    app = request.app
    cfg, cat, refs, up = app["cfg"], app["cat"], app["refs"], app["up"]
    try:
        body = await request.json()
        assert isinstance(body, dict)
    except Exception:
        raise HttpError(400, "body must be a JSON object")
    voice = cat.get(str(body.get("voice", "")))
    lang = body.get("lang", "zh")
    level = body.get("level", "lively")
    text = str(body.get("text", "")).strip()
    mode = request.query.get("mode") or body.get("mode") or "clone"
    if lang not in LANG_NAME:
        raise HttpError(400, "lang must be zh or en")
    if level not in LEVELS:
        raise HttpError(400, "level must be one of " + ", ".join(LEVELS))
    if mode not in ("clone", "design"):
        raise HttpError(400, "mode must be clone or design")
    if not text or len(text) > cfg.max_text:
        raise HttpError(400, f"text must be 1 to {cfg.max_text} characters")
    if body.get("sample"):
        seed = random.randrange(1, 2 ** 31)
    elif body.get("seed") is not None:
        seed = int(body["seed"])
    else:  # reproducible default: the same line renders the same way
        seed = int(hashlib.sha1(f"{voice['id']}|{lang}|{level}|{text}".encode("utf-8")).hexdigest()[:8], 16) & 0x7FFFFFFF
    spoken = to_simplified(text) if lang == "zh" else text
    t0 = time.perf_counter()
    ref_source, ref_ms = "-", 0
    common = dict(input=spoken, language=LANG_NAME[lang], stream=True, stream_format="audio", response_format="pcm", seed=seed)
    if mode == "clone":
        data_url, rtext, ref_source, ref_ms = await refs.get(voice, lang, level)
        payload = dict(common, task_type="Base", ref_audio=data_url, ref_text=rtext)
        kind = "base"
    else:
        payload = dict(common, task_type="VoiceDesign", instructions=instructions_for(voice, lang, level))
        kind = "design"
    app["active"][0] += 1
    resp = None
    first_ms, nbytes, carry = None, 0, b""
    try:
        try:
            ctx = up.post(kind, payload)
            r = await ctx.__aenter__()
        except (aiohttp.ClientError, asyncio.TimeoutError) as e:
            raise HttpError(502, "model server not reachable", detail=str(e)[:200])
        try:
            if r.status != 200:
                raise HttpError(502, "model server error", upstream_status=r.status, detail=(await r.text())[:300])
            sr = int(r.headers.get("x-audio-sample-rate") or SAMPLE_RATE)
            async for chunk in r.content.iter_any():
                if not chunk:
                    continue
                chunk = carry + chunk                 # keep every written block a whole number of 16-bit samples
                carry = chunk[len(chunk) // 2 * 2:]
                chunk = chunk[: len(chunk) // 2 * 2]
                if not chunk:
                    continue
                if resp is None:                      # headers go out with the first audio, so an early upstream failure is still a clean 502
                    first_ms = (time.perf_counter() - t0) * 1000
                    resp = web.StreamResponse(status=200, headers={
                        "Content-Type": "application/octet-stream", "X-Audio-Format": "pcm_s16le;mono", "X-Sample-Rate": str(sr),
                        "X-Voice": voice["id"], "X-Mode": mode, "X-Seed": str(seed), "X-Ref-Source": ref_source, "X-Ref-Ms": str(ref_ms),
                        "Cache-Control": "no-store"})
                    await resp.prepare(request)
                try:
                    await resp.write(chunk)
                except (ConnectionResetError, ConnectionError):
                    log.info("client left during %s/%s", voice["id"], level)
                    return resp
                nbytes += len(chunk)
            if resp is None:
                raise HttpError(502, "model server returned no audio")
            await resp.write_eof()
        finally:
            await ctx.__aexit__(None, None, None)
    except (aiohttp.ClientError, asyncio.TimeoutError) as e:
        log.error("upstream broke during %s/%s: %s", voice["id"], level, e)
        if resp is not None and request.transport:
            request.transport.close()                 # the client sees an incomplete chunked body
            return resp
        raise HttpError(502, "model server connection broke", detail=str(e)[:200])
    finally:
        app["active"][0] -= 1
    tot = time.perf_counter() - t0
    aud = nbytes / 2 / sr
    log.info("speak %s %s/%s %s ref=%s(%d ms) first=%.0f ms total=%.2f s audio=%.2f s rtf=%.2f", voice["id"], lang, level, mode, ref_source, ref_ms,
             first_ms or 0, tot, aud, (tot - ref_ms / 1000) / aud if aud else 0)
    return resp


# ------------------------------------------------------------------ app
def default_voices_path():
    for p in (os.path.join(HERE, "voices.json"), os.path.join(HERE, "..", "..", "game", "data", "voices.json")):
        if os.path.exists(p):
            return os.path.abspath(p)
    return os.path.join(HERE, "voices.json")


def make_app(cfg):
    app = web.Application(middlewares=[guard])
    app["cfg"] = cfg
    app["cat"] = Catalogue(cfg.voices)
    app["up"] = Upstream(cfg)
    app["active"] = [0]

    async def on_start(app):
        await app["up"].start()
        app["refs"] = References(cfg, app["up"])
        app["warmer"] = Warmer(app)
        if cfg.warm:
            app["warm_boot"] = asyncio.create_task(startup_warm(app))

    async def on_stop(app):
        await app["up"].close()

    app.on_startup.append(on_start)
    app.on_cleanup.append(on_stop)
    app.add_routes([web.get("/health", health), web.get("/voices", voices), web.post("/speak", speak),
                    web.post("/warm", warm), web.get("/warm", warm)])
    return app


def parse_args(argv=None):
    e = os.environ.get
    ap = argparse.ArgumentParser(description="Party Elephant broadcast speech service")
    ap.add_argument("--host", default=e("PE_HOST", "127.0.0.1"))
    ap.add_argument("--port", type=int, default=int(e("PE_PORT", "8190")))
    ap.add_argument("--voices", default=e("PE_VOICES") or default_voices_path())
    ap.add_argument("--cache", default=e("PE_CACHE") or os.path.join(HERE, "cache"))
    ap.add_argument("--vd-url", default=e("PE_VD_URL", "http://127.0.0.1:8191"))
    ap.add_argument("--base-url", default=e("PE_BASE_URL", "http://127.0.0.1:8192"))
    ap.add_argument("--upstream-key", default=e("PE_UPSTREAM_KEY", ""))
    ap.add_argument("--key", default=e("PE_KEY", ""), help="shared secret for X-PE-Key (prefer the PE_KEY environment variable)")
    ap.add_argument("--warm", action="store_true", default=e("PE_WARM", "") == "1")
    ap.add_argument("--max-text", type=int, default=int(e("PE_MAX_TEXT", "400")))
    ap.add_argument("--vd-conc", type=int, default=int(e("PE_VD_CONC", "4")))
    cfg = ap.parse_args(argv)
    cfg.vd_url, cfg.base_url = cfg.vd_url.rstrip("/"), cfg.base_url.rstrip("/")
    return cfg


def main():
    cfg = parse_args()
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s")
    if cfg.host not in ("127.0.0.1", "localhost", "::1") and not cfg.key:
        log.warning("listening on %s without PE_KEY: anyone on the network can use the GPU", cfg.host)
    if _t2s is None:
        log.warning("opencc not installed: Chinese lines are sent as written (install opencc-python-reimplemented)")
    web.run_app(make_app(cfg), host=cfg.host, port=cfg.port, access_log=log if os.environ.get("PE_ACCESS_LOG") == "1" else None, print=lambda *_: None)


if __name__ == "__main__":
    main()
