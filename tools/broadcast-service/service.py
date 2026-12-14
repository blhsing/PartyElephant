#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Party Elephant broadcast speech service (plan section 4.9 / 4.11).

A small HTTP front for vLLM-Omni running Qwen3-TTS 1.7B. At runtime only the **Base (clone) model server** is needed: every
line is a clone of a reference clip that ships with the repo (refs/, rendered once with the VoiceDesign model, synthetic voices).
A VoiceDesign server is optional: it is only used for mode=design, to render a missing/changed reference, and by `render-refs`.
Dependencies: aiohttp (already present in a vLLM venv). Spoken Chinese is converted from Taiwan Traditional to Simplified with
OpenCC (tw2s: Qwen3-TTS pronounces Simplified more accurately): the opencc package if installed, else opencc_tw2s.py with
OpenCC's own dictionaries in opencc_dicts/ (pure Python, no install); /health says which ("t2s_engine").

  GET  /health   JSON: models ready, voices, references, version, warm-up state          (open, no key)
  GET  /voices   JSON: the approved entries of voices.json
  POST /speak    {voice, lang: zh|en, level: calm|lively|shouting|dramatic, text, seed?, sample?, mode?}
                 -> streams raw PCM s16le mono (chunked). Headers: X-Sample-Rate, X-Voice, X-Mode, X-Seed, X-Ref-Source, X-Ref-Ms
                 ?mode=clone (default) | design (needs a VoiceDesign server).  sample:true uses a fresh random seed.
  POST /warm     load every reference and run dummy requests through the Base model so the first real line is not cold
                 (body optional: {wait, render}; render:true also renders missing references through VoiceDesign); GET /warm = state

References: refs/manifest.json lists one entry per (voice, lang, level): file, ref_text, sha256 of the instruction text
(description + delivery phrase from voices.json) it was rendered from. They are loaded at start. A reference whose catalogue text
changed since is "stale": still used (and reported in /health) unless a VoiceDesign server is configured, which re-renders it into the
cache. A missing reference is rendered only if a VoiceDesign server is configured, otherwise /speak answers 503 with the fix.
Make or extend references with:   python service.py render-refs [--out refs] [--voices id,id | --all-voices] [--force]

Config (environment, each can be overridden on the command line, see --help):
  PE_VOICES        path of voices.json                        (default: ./voices.json, else ../../game/data/voices.json)
  PE_REFS          shipped reference clips                    (default: ./refs)
  PE_CACHE         clips rendered at runtime                  (default: ./cache)
  PE_BASE_URL      Base (clone) vLLM-Omni server              (default http://127.0.0.1:8192)
  PE_VD_URL        VoiceDesign vLLM-Omni server, optional     (default: none)
  PE_UPSTREAM_KEY  bearer key of the model servers, if they were started with --api-key
  PE_KEY           shared secret; if set, every call except /health needs the header X-PE-Key: <secret>
  PE_HOST/PE_PORT  listen address                             (default 127.0.0.1:8190; use 0.0.0.0 only together with PE_KEY)
  PE_WARM=1        run the warm-up at startup (waits for the Base server first)
  PE_MAX_TEXT      longest accepted text in characters        (default 400)
  PE_VD_CONC       simultaneous reference renders              (default 2)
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

VERSION = "0.2.0"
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

_t2s, T2S_ENGINE = None, None
try:  # the OpenCC library, if installed
    from opencc import OpenCC
    _t2s, T2S_ENGINE = OpenCC("tw2s").convert, "opencc"
except Exception:  # pragma: no cover
    try:  # OpenCC's dictionaries beside the service (opencc_dicts/, or PE_OPENCC_DIR), pure Python
        sys.path.insert(0, HERE)
        from opencc_tw2s import Tw2s
        _t2s, T2S_ENGINE = Tw2s().convert, "opencc-dicts"
    except Exception as _e:
        logging.getLogger("broadcast").warning("traditional to simplified conversion unavailable: %s", _e)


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

    @property
    def has_vd(self):
        return bool(self.cfg.vd_url)

    def post(self, kind, payload):
        return self.session.post(self.url(kind) + "/v1/audio/speech", json=payload, headers=self._headers())

    async def ready(self, kind):
        """True if the model server answers (cached for 2 s); None if that server is not configured."""
        if kind == "design" and not self.has_vd:
            return None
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
        if not self.has_vd:
            raise HttpError(501, "no VoiceDesign server configured (PE_VD_URL)")
        async with self.vd_sem:
            async with self.post("design", payload) as r:
                if r.status != 200:
                    raise HttpError(502, "VoiceDesign server error", upstream_status=r.status, detail=(await r.text())[:300])
                sr = int(r.headers.get("x-audio-sample-rate") or SAMPLE_RATE)
                return await r.read(), sr


# ------------------------------------------------------------------ reference clips (shipped refs/ + runtime cache)
def sha256_text(t):
    return hashlib.sha256(t.encode("utf-8")).hexdigest()


def wav_info(wav):
    with wave.open(io.BytesIO(wav)) as w:
        return w.getnframes() / w.getframerate(), w.getframerate()


class References:
    def __init__(self, cfg, up):
        self.cfg, self.up = cfg, up
        self.refs_dir, self.cache_dir = cfg.refs, cfg.cache
        self.manifest = {}    # (voice, lang, level) -> manifest entry
        self.mem = {}         # (voice, lang, level) -> dict(sha, data_url, ref_text, seconds, source)
        self.inflight = {}
        self.load_manifest()

    def load_manifest(self):
        mp = os.path.join(self.refs_dir, "manifest.json")
        self.manifest = {}
        if not os.path.exists(mp):
            log.warning("no %s: references must be rendered (render-refs) or come from a VoiceDesign server", mp)
            return
        with open(mp, encoding="utf-8") as f:
            for e in json.load(f)["refs"]:
                self.manifest[(e["voice"], e["lang"], e["level"])] = e
        log.info("reference manifest: %d clips in %s", len(self.manifest), self.refs_dir)

    def _read(self, path, ref_text, sha, source):
        with open(path, "rb") as f:
            wav = f.read()
        secs, _ = wav_info(wav)
        return dict(sha=sha, ref_text=ref_text, seconds=secs, source=source, data_url="data:audio/wav;base64," + base64.b64encode(wav).decode())

    def cache_path(self, voice_id, lang, level, sha):
        return os.path.join(self.cache_dir, f"{voice_id}__{lang}__{level}__{sha[:10]}.wav")

    def status(self, catalogue):
        """counts for /health: shipped, stale (shipped but catalogue text changed), missing (approved voice without reference)"""
        shipped = stale = missing = 0
        for vid, v in catalogue.items():
            for lang in LANG_NAME:
                for level in LEVELS:
                    if lang not in v.get("description", {}) or level not in v.get("delivery", {}).get(lang, {}):
                        continue
                    m = self.manifest.get((vid, lang, level))
                    if not m:
                        if not os.path.exists(self.cache_path(vid, lang, level, sha256_text(instructions_for(v, lang, level)))):
                            missing += 1
                    else:
                        shipped += 1
                        if m["description_sha256"] != sha256_text(instructions_for(v, lang, level)):
                            stale += 1
        return dict(shipped=shipped, stale=stale, missing=missing, in_memory=len(self.mem))

    async def get(self, voice, lang, level, force=False):
        """-> (data_url, ref_text, source 'memory'|'shipped'|'shipped-stale'|'cache'|'rendered'|'shared', ms spent on the reference)."""
        t0 = time.perf_counter()
        k = (voice["id"], lang, level)
        instr = instructions_for(voice, lang, level)
        sha = sha256_text(instr)
        m = self.mem.get(k)
        if m and not force and (m["sha"] == sha or m["source"] == "shipped-stale" and not self.up.has_vd):
            return m["data_url"], m["ref_text"], "memory", 0
        if k in self.inflight:
            await asyncio.shield(self.inflight[k])
            m = self.mem[k]
            return m["data_url"], m["ref_text"], "shared", round((time.perf_counter() - t0) * 1000)
        fut = asyncio.get_running_loop().create_future()
        self.inflight[k] = fut
        try:
            ent = self.manifest.get(k)
            source = None
            if ent and not force and ent["description_sha256"] == sha:
                m, source = self._read(os.path.join(self.refs_dir, ent["file"]), ent["ref_text"], sha, "shipped"), "shipped"
            else:
                cp = self.cache_path(voice["id"], lang, level, sha)
                if not force and os.path.exists(cp):
                    m, source = self._read(cp, ref_text_for(voice, lang), sha, "cache"), "cache"
                elif self.up.has_vd:
                    rtext = ref_text_for(voice, lang)
                    await render_ref(self.up, voice, lang, level, instr, rtext, cp)
                    m, source = self._read(cp, rtext, sha, "rendered"), "rendered"
                elif ent:   # catalogue text changed since the shipped clip was rendered and nothing can re-render it
                    log.warning("reference %s/%s/%s is stale (catalogue text changed); using the shipped clip", *k)
                    m, source = self._read(os.path.join(self.refs_dir, ent["file"]), ent["ref_text"], ent["description_sha256"], "shipped-stale"), "shipped-stale"
                else:
                    raise HttpError(503, "no reference clip for this voice/lang/level and no VoiceDesign server configured",
                                    voice=voice["id"], lang=lang, level=level, fix="python service.py render-refs --voices " + voice["id"])
            self.mem[k] = m
            fut.set_result(True)
            ms = round((time.perf_counter() - t0) * 1000)
            if source == "rendered":
                log.info("reference rendered: %s %s %s %.1f s in %d ms", voice["id"], lang, level, m["seconds"], ms)
            return m["data_url"], m["ref_text"], source, ms
        except BaseException as e:
            fut.set_exception(e if isinstance(e, Exception) else RuntimeError("cancelled"))
            fut.exception()
            raise
        finally:
            self.inflight.pop(k, None)


async def render_ref(up, voice, lang, level, instr, rtext, path):
    """VoiceDesign render of one reference clip into `path` (wav, 24 kHz mono)."""
    last = None
    for attempt in range(2):                      # a runaway or empty reference would spoil every clone: try twice
        payload = dict(input=rtext, task_type="VoiceDesign", instructions=instr, language=LANG_NAME[lang],
                       stream=True, stream_format="audio", response_format="pcm", seed=REF_SEED + attempt)
        pcm, sr = await up.render_all(payload)
        secs = len(pcm) / 2 / sr
        if 0.8 <= secs <= 15:
            os.makedirs(os.path.dirname(path) or ".", exist_ok=True)
            tmp = path + f".tmp{os.getpid()}"
            with open(tmp, "wb") as f:
                f.write(pcm_to_wav(pcm[: len(pcm) // 2 * 2], sr))
            os.replace(tmp, path)
            return secs
        last = secs
        log.warning("reference for %s/%s/%s has %.1f s, retrying", voice["id"], lang, level, secs)
    raise HttpError(502, "reference render gave an unusable clip", seconds=round(last or 0, 2))


async def render_refs_cli(cfg, voice_ids, all_voices, force):
    """python service.py render-refs: renders refs/<voice>__<lang>__<level>.wav + manifest.json for the chosen voices."""
    up = Upstream(cfg)
    await up.start()
    cat = Catalogue(cfg.voices)
    pool = {v["id"]: v for v in cat.data.get("voices", [])} if (voice_ids or all_voices) else dict(cat.voices)
    chosen = [pool[i] for i in voice_ids] if voice_ids else list(pool.values())
    os.makedirs(cfg.refs, exist_ok=True)
    mp = os.path.join(cfg.refs, "manifest.json")
    man = json.load(open(mp, encoding="utf-8")) if os.path.exists(mp) else dict(version=1, sample_rate=SAMPLE_RATE, refs=[])
    have = {(e["voice"], e["lang"], e["level"]): e for e in man["refs"]}
    todo = []
    for v in chosen:
        for lang in LANG_NAME:
            for level in LEVELS:
                instr = instructions_for(v, lang, level)
                e = have.get((v["id"], lang, level))
                if force or not e or e["description_sha256"] != sha256_text(instr):
                    todo.append((v, lang, level, instr))

    async def one(v, lang, level, instr):
        rtext = ref_text_for(v, lang)
        fn = f"{v['id']}__{lang}__{level}.wav"
        t0 = time.perf_counter()
        secs = await render_ref(up, v, lang, level, instr, rtext, os.path.join(cfg.refs, fn))
        have[(v["id"], lang, level)] = dict(voice=v["id"], lang=lang, level=level, file=fn, ref_text=rtext, seconds=round(secs, 2), seed=REF_SEED,
                                            description_sha256=sha256_text(instr), instruction_text=instr, rendered_with=cat.data.get("model"))
        print(f"rendered {fn} {secs:.1f} s in {time.perf_counter() - t0:.1f} s", flush=True)
    try:
        await asyncio.gather(*[one(*t) for t in todo])
    finally:
        await up.close()
    man["refs"] = [have[k] for k in sorted(have)]
    man["note"] = "Synthetic voices rendered with Qwen3-TTS VoiceDesign from the catalogue text (no real person). sha256 is of instruction_text."
    with open(mp, "w", encoding="utf-8") as f:
        json.dump(man, f, ensure_ascii=False, indent=1)
    print(f"{len(todo)} rendered, manifest has {len(man['refs'])} references: {mp}")


# ------------------------------------------------------------------ warm-up
class Warmer:
    """Loads every reference of the approved voices into memory and sends dummy requests through the Base model
    (so lazy initialisation and any first-request cost is paid before a real line). render=True also renders missing references."""
    def __init__(self, app):
        self.app = app
        self.state = dict(running=False, refs_loaded=0, refs_total=0, errors=0, dummy_requests=0, dummy_ms=[], started=None, finished=None, seconds=None, items=[])
        self.task = None

    def start(self, render=False):
        if self.task and not self.task.done():
            return self.task
        self.state = dict(running=True, refs_loaded=0, refs_total=0, errors=0, dummy_requests=0, dummy_ms=[], started=time.time(), finished=None, seconds=None, items=[])
        self.task = asyncio.create_task(self._run(render))
        return self.task

    async def _run(self, render):
        app = self.app
        refs, up = app["refs"], app["up"]
        t0 = time.perf_counter()
        try:
            targets = [(v, lang, level) for v in app["cat"].refresh().values() for lang in LANG_NAME for level in LEVELS
                       if lang in v.get("description", {}) and level in v.get("delivery", {}).get(lang, {})]
            self.state["refs_total"] = len(targets)
            for v, lang, level in targets:
                try:
                    k = (v["id"], lang, level)
                    if k not in refs.manifest and not render and not os.path.exists(refs.cache_path(v["id"], lang, level, sha256_text(instructions_for(v, lang, level)))):
                        raise HttpError(503, "no reference clip")
                    _, _, source, ms = await refs.get(v, lang, level)
                    self.state["refs_loaded"] += 1
                    self.state["items"].append(dict(voice=v["id"], lang=lang, level=level, source=source, ms=ms))
                except Exception as e:
                    self.state["errors"] += 1
                    self.state["items"].append(dict(voice=v["id"], lang=lang, level=level, error=getattr(e, "message", str(e))[:120]))
            # dummy clone requests (short lines, one per language and level of the first voice with references): paid by the warm-up, not a player
            for v, lang, level in targets[:: max(1, len(targets) // 4)]:
                if (v["id"], lang, level) not in refs.mem:
                    continue
                data_url, rtext, _, _ = await refs.get(v, lang, level)
                text = to_simplified("好") if lang == "zh" else "Ok."
                payload = dict(input=text, language=LANG_NAME[lang], stream=True, stream_format="audio", response_format="pcm", seed=1,
                               task_type="Base", ref_audio=data_url, ref_text=rtext)
                t1 = time.perf_counter()
                try:
                    async with up.post("base", payload) as r:
                        body = await r.read()
                        if r.status != 200 or len(body) < 2000:
                            raise RuntimeError(f"HTTP {r.status}, {len(body)} bytes: {body[:120]!r}")
                    self.state["dummy_requests"] += 1
                    self.state["dummy_ms"].append(round((time.perf_counter() - t1) * 1000))
                except Exception as e:
                    self.state["errors"] += 1
                    log.warning("warm-up dummy request failed: %s", e)
        finally:
            self.state.update(running=False, finished=time.time(), seconds=round(time.perf_counter() - t0, 2))
            log.info("warm-up finished: %d/%d references, %d dummy requests %s ms, %d errors, %.1f s", self.state["refs_loaded"], self.state["refs_total"],
                     self.state["dummy_requests"], self.state["dummy_ms"], self.state["errors"], self.state["seconds"])


async def startup_warm(app):
    up = app["up"]
    for _ in range(600):                              # wait up to 20 min for the Base server (graph capture on first start is slow)
        if await up.ready("base"):
            break
        await asyncio.sleep(2)
    else:
        log.error("startup warm-up: Base server never became ready")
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
    refs = app["refs"].status(voices)
    return web.json_response(dict(
        status="ok" if (b and refs["missing"] == 0 and d is not False) else "degraded", version=VERSION,
        models=dict(base=b, design=d), models_ready=bool(b), voices=sorted(voices), voices_version=cat.data.get("version"),
        t2s=_t2s is not None, t2s_engine=T2S_ENGINE, levels=list(LEVELS), references=refs, active_streams=app["active"][0],
        warm=dict(running=w["running"], refs_loaded=w["refs_loaded"], refs_total=w["refs_total"], dummy_requests=w["dummy_requests"], errors=w["errors"]),
        auth=bool(app["cfg"].key)))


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
    task = w.start(render=bool(body.get("render")))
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
    if mode == "design" and not up.has_vd:
        raise HttpError(501, "mode=design needs a VoiceDesign server (PE_VD_URL); this instance runs clone mode only")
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
    ap.add_argument("command", nargs="?", choices=["serve", "render-refs"], default="serve")
    ap.add_argument("--host", default=e("PE_HOST", "127.0.0.1"))
    ap.add_argument("--port", type=int, default=int(e("PE_PORT", "8190")))
    ap.add_argument("--voices", default=e("PE_VOICES") or default_voices_path(), help="path of voices.json (for render-refs: use --only to choose voice ids)")
    ap.add_argument("--refs", default=e("PE_REFS") or os.path.join(HERE, "refs"))
    ap.add_argument("--cache", default=e("PE_CACHE") or os.path.join(HERE, "cache"))
    ap.add_argument("--base-url", default=e("PE_BASE_URL", "http://127.0.0.1:8192"))
    ap.add_argument("--vd-url", default=e("PE_VD_URL", ""), help="optional VoiceDesign server")
    ap.add_argument("--upstream-key", default=e("PE_UPSTREAM_KEY", ""))
    ap.add_argument("--key", default=e("PE_KEY", ""), help="shared secret for X-PE-Key (prefer the PE_KEY environment variable)")
    ap.add_argument("--warm", action="store_true", default=e("PE_WARM", "") == "1")
    ap.add_argument("--max-text", type=int, default=int(e("PE_MAX_TEXT", "400")))
    ap.add_argument("--vd-conc", type=int, default=int(e("PE_VD_CONC", "2")))
    ap.add_argument("--only", default="", help="render-refs: comma separated voice ids (also unapproved ones); default: the approved voices")
    ap.add_argument("--all-voices", action="store_true", help="render-refs: every voice of the catalogue")
    ap.add_argument("--force", action="store_true", help="render-refs: re-render even if the manifest is up to date")
    cfg = ap.parse_args(argv)
    cfg.vd_url, cfg.base_url = cfg.vd_url.rstrip("/"), cfg.base_url.rstrip("/")
    return cfg


def main():
    cfg = parse_args()
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s")
    if cfg.command == "render-refs":
        if not cfg.vd_url:
            sys.exit("render-refs needs --vd-url (PE_VD_URL), a VoiceDesign server")
        asyncio.run(render_refs_cli(cfg, [x for x in cfg.only.split(",") if x], cfg.all_voices, cfg.force))
        return
    if cfg.host not in ("127.0.0.1", "localhost", "::1") and not cfg.key:
        log.warning("listening on %s without PE_KEY: anyone on the network can use the GPU", cfg.host)
    if _t2s is None:
        log.warning("no OpenCC library and no opencc_dicts/ dictionaries: Chinese lines are sent as written")
    web.run_app(make_app(cfg), host=cfg.host, port=cfg.port, access_log=log if os.environ.get("PE_ACCESS_LOG") == "1" else None, print=lambda *_: None)


if __name__ == "__main__":
    main()
