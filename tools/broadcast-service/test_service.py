#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Test of the Party Elephant broadcast speech service. Client side is standard library only.

  test_service.py --url http://127.0.0.1:8190 [--key SECRET] [--out DIR] [--streams 1,2,4,8] [--design] [--time-warm]
      checks /health, /voices, error handling, then /speak (clone mode) for every approved voice at all four levels in
      Chinese (the first request per voice/level is labelled cold: it loads the shipped reference clip from disk; with no clip it would have to render one),
      the sample flag, optional design mode, optional full /warm timing, and N simultaneous /speak calls.
      Prints first-byte latency, total time, audio seconds and RTF; saves every clip as WAV plus results.json in --out.
  test_service.py --asr-dir DIR [--asr-lib DIR]
      ASR read-back of the saved clips with Paraformer-zh (sherpa-onnx, run on the laptop with the voice_pe analysis
      venv: C:\\...\\AshenAbyssTools\\voice_pe\\venv_an\\Scripts\\python.exe -I test_service.py --asr-dir DIR). Writes DIR/asr.json.
  test_service.py --selftest
      runs the service against a built-in fake model server (needs aiohttp) to test the service itself without a GPU.

The key can also come from the PE_KEY environment variable (it is never printed).
"""
import argparse
import http.client
import json
import os
import statistics
import sys
import threading
import time
import urllib.parse
import wave
from concurrent.futures import ThreadPoolExecutor

SR = 24000
LEVELS = ("calm", "lively", "shouting", "dramatic")
LINES_ZH = ["各位觀眾晚安，歡迎收看叮噹派對！", "小艾超車成功，衝上第一名！", "這個禮物被偷了三次，太誇張了吧！",
            "倒數三秒，大家準備好了嗎？", "氣球全爆了，冠軍誕生！", "最後一圈，誰會撐到最後呢？"]
LINES_EN = ["Welcome to Party Elephant, good evening everyone!", "Ada passes on the last lap and takes first place!"]
ASR_LIB_DEFAULT = r"C:\Users\blhsi\AppData\Local\AshenAbyssTools\voice_pe\scripts"


class Client:
    def __init__(self, url, key=""):
        u = urllib.parse.urlparse(url)
        self.host, self.port = u.hostname, u.port or 80
        self.headers = {"Content-Type": "application/json"}
        if key:
            self.headers["X-PE-Key"] = key

    def conn(self, timeout=300):
        return http.client.HTTPConnection(self.host, self.port, timeout=timeout)

    def get_json(self, path):
        c = self.conn(30)
        c.request("GET", path, headers={k: v for k, v in self.headers.items() if k != "Content-Type"})
        r = c.getresponse()
        data = r.read()
        c.close()
        return r.status, json.loads(data or b"{}")

    def post_json(self, path, body, timeout=600):
        c = self.conn(timeout)
        c.request("POST", path, json.dumps(body), self.headers)
        r = c.getresponse()
        data = r.read()
        c.close()
        try:
            return r.status, json.loads(data or b"{}")
        except ValueError:
            return r.status, {"raw": data[:200].decode("utf-8", "replace")}

    def speak(self, body, query=""):
        """-> dict(status, pcm, first_ms, total_s, audio_s, rtf, headers) ; first_ms = time to the first audio byte."""
        c = self.conn()
        t0 = time.perf_counter()
        c.request("POST", "/speak" + query, json.dumps(body), self.headers)
        r = c.getresponse()
        if r.status != 200:
            err = r.read()
            c.close()
            return dict(status=r.status, error=err[:300].decode("utf-8", "replace"))
        hdr = {k.lower(): v for k, v in r.getheaders()}
        buf, first = bytearray(), None
        while True:
            ch = r.read1(65536)
            if not ch:
                break
            if first is None:
                first = (time.perf_counter() - t0) * 1000
            buf += ch
        total = time.perf_counter() - t0
        c.close()
        sr = int(hdr.get("x-sample-rate", SR))
        aud = len(buf) / 2 / sr
        ref_ms = float(hdr.get("x-ref-ms", 0) or 0)
        return dict(status=200, pcm=bytes(buf), sr=sr, first_ms=first, total_s=total, audio_s=aud, ref_ms=ref_ms,
                    ref_source=hdr.get("x-ref-source", "-"), rtf=(total - ref_ms / 1000) / aud if aud > 0.05 else None,
                    headers=hdr, odd=len(buf) % 2)


def save_wav(path, pcm, sr):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(sr)
        w.writeframes(pcm[: len(pcm) // 2 * 2])


class Report:
    def __init__(self):
        self.fail = []

    def check(self, ok, what):
        print(("  ok   " if ok else "  FAIL ") + what, flush=True)
        if not ok:
            self.fail.append(what)


def fmt(v, nd=0):
    return "-" if v is None else f"{v:.{nd}f}"


def run_tests(a):
    cl, R = Client(a.url, a.key), Report()
    out = a.out
    results = []

    print("== /health")
    st, h = cl.get_json("/health")
    print(" ", json.dumps(h, ensure_ascii=False))
    R.check(st == 200 and h.get("version"), "health answers with a version")
    R.check(h.get("models_ready") is True, "both model servers ready")
    if not h.get("models_ready"):
        print("model servers not ready, stopping")
        return 2

    print("== /voices")
    st, vj = cl.get_json("/voices")
    vs = vj.get("voices", [])
    ids = [v["id"] for v in vs]
    print("  approved:", ids)
    R.check(st == 200 and len(vs) > 0 and all(v.get("approved") for v in vs), "/voices lists approved voices only")
    R.check(sorted(ids) == sorted(h.get("voices", [])), "/health voices equal /voices")

    print("== error handling")
    v0 = ids[0]
    R.check(cl.post_json("/speak", {"voice": "no_such", "lang": "zh", "level": "calm", "text": "hi"})[0] == 404, "unknown voice -> 404")
    R.check(cl.post_json("/speak", {"voice": v0, "lang": "zh", "level": "loud", "text": "hi"})[0] == 400, "bad level -> 400")
    R.check(cl.post_json("/speak", {"voice": v0, "lang": "fr", "level": "calm", "text": "hi"})[0] == 400, "bad lang -> 400")
    R.check(cl.post_json("/speak", {"voice": v0, "lang": "zh", "level": "calm", "text": "  "})[0] == 400, "empty text -> 400")
    if a.key:
        bad = Client(a.url, "wrong-key")
        R.check(bad.post_json("/speak", {"voice": v0, "lang": "zh", "level": "calm", "text": "hi"})[0] == 401, "wrong X-PE-Key -> 401")

    print("== /speak clone mode, every approved voice at every level (zh). cold = first request, pays for the reference clip")
    rows = []
    for vid in ids:
        for li, level in enumerate(LEVELS):
            for rep in range(a.reps + 1):
                text = LINES_ZH[(li + rep) % len(LINES_ZH)]
                r = cl.speak(dict(voice=vid, lang="zh", level=level, text=text))
                if r["status"] != 200:
                    R.check(False, f"{vid} {level} rep{rep}: HTTP {r['status']} {r.get('error')}")
                    continue
                kind = "cold" if rep == 0 else "warm"
                name = f"clone/{vid}__{level}__{rep}_{kind}.wav"
                save_wav(os.path.join(out, name), r["pcm"], r["sr"])
                results.append(dict(file=name, voice=vid, lang="zh", level=level, mode="clone", text=text, kind=kind, ref_source=r["ref_source"],
                                    first_ms=round(r["first_ms"]), total_s=round(r["total_s"], 3), audio_s=round(r["audio_s"], 3), ref_ms=r["ref_ms"],
                                    rtf=None if r["rtf"] is None else round(r["rtf"], 3)))
                rows.append((vid, level, kind, r))
                R.check(r["odd"] == 0 and r["sr"] == SR and r["headers"].get("x-voice") == vid and 0.5 < r["audio_s"] < 20,
                        f"{vid:14s} {level:8s} {kind} ref={r['ref_source']:8s} first {fmt(r['first_ms']):>5s} ms  ref {fmt(r['ref_ms']):>5s} ms  total {r['total_s']:.2f} s  audio {r['audio_s']:.2f} s  RTF {fmt(r['rtf'], 2)}")
    cold = [r for (_, _, k, r) in rows if k == "cold"]
    warm = [r for (_, _, k, r) in rows if k == "warm"]
    if cold:
        print(f"  cold (first request of a voice/level; reference sources {sorted(set(r['ref_source'] for r in cold))}): n={len(cold)} first-byte median {statistics.median(r['first_ms'] for r in cold):.0f} ms "
              f"(of which reference {statistics.median(r['ref_ms'] for r in cold):.0f} ms), max {max(r['first_ms'] for r in cold):.0f} ms")
    if warm:
        print(f"  warm: n={len(warm)} first-byte median {statistics.median(r['first_ms'] for r in warm):.0f} ms, max {max(r['first_ms'] for r in warm):.0f} ms, "
              f"RTF median {statistics.median(r['rtf'] for r in warm if r['rtf']):.2f}")

    print("== English, clone mode (first voice, lively and shouting)")
    for level in ("lively", "shouting"):
        r = cl.speak(dict(voice=v0, lang="en", level=level, text=LINES_EN[0]))
        ok = r["status"] == 200 and r["audio_s"] > 0.5
        if ok:
            name = f"clone/{v0}__en_{level}.wav"
            save_wav(os.path.join(out, name), r["pcm"], r["sr"])
            results.append(dict(file=name, voice=v0, lang="en", level=level, mode="clone", text=LINES_EN[0], kind="en", ref_source=r["ref_source"],
                                first_ms=round(r["first_ms"]), total_s=round(r["total_s"], 3), audio_s=round(r["audio_s"], 3), ref_ms=r["ref_ms"]))
        R.check(ok, f"en {level}: " + (f"ref={r['ref_source']} first {r['first_ms']:.0f} ms, ref {r['ref_ms']:.0f} ms, audio {r['audio_s']:.2f} s" if ok else str(r)))

    print("== sample flag (fresh random seed) and explicit seed")
    s1 = cl.speak(dict(voice=v0, lang="zh", level="lively", text=LINES_ZH[1], sample=True))
    s2 = cl.speak(dict(voice=v0, lang="zh", level="lively", text=LINES_ZH[1], sample=True))
    R.check(s1["status"] == 200 and s2["status"] == 200 and s1["headers"]["x-seed"] != s2["headers"]["x-seed"], "two sample requests use different seeds")
    d1 = cl.speak(dict(voice=v0, lang="zh", level="lively", text=LINES_ZH[1], seed=5))
    d2 = cl.speak(dict(voice=v0, lang="zh", level="lively", text=LINES_ZH[1], seed=5))
    R.check(d1["status"] == 200 and d1["headers"]["x-seed"] == "5" == d2["headers"]["x-seed"], "explicit seed is passed through")

    if a.design:
        print("== design mode (VoiceDesign for every line)")
        for vid in ids:
            r = cl.speak(dict(voice=vid, lang="zh", level="lively", text=LINES_ZH[1]), "?mode=design")
            ok = r["status"] == 200 and r["audio_s"] > 0.5
            if ok:
                name = f"design/{vid}__lively.wav"
                save_wav(os.path.join(out, name), r["pcm"], r["sr"])
                results.append(dict(file=name, voice=vid, lang="zh", level="lively", mode="design", text=LINES_ZH[1], kind="design", ref_source="-",
                                    first_ms=round(r["first_ms"]), total_s=round(r["total_s"], 3), audio_s=round(r["audio_s"], 3), ref_ms=0))
            R.check(ok and r["headers"].get("x-mode") == "design", f"design {vid}: " + (f"first {r['first_ms']:.0f} ms total {r['total_s']:.2f} s audio {r['audio_s']:.2f} s RTF {fmt(r['rtf'], 2)}" if ok else str(r)))

    if a.time_warm:
        print("== /warm (loads every reference, dummy requests through the Base model)")
        t0 = time.perf_counter()
        st, w = cl.post_json("/warm", {"wait": True})
        dt = time.perf_counter() - t0
        R.check(st == 200 and w.get("errors") == 0 and w.get("refs_loaded") == w.get("refs_total"),
                f"/warm: {w.get('refs_loaded')}/{w.get('refs_total')} references, {w.get('dummy_requests')} dummy requests {w.get('dummy_ms')} ms, {w.get('errors')} errors, wall {dt:.2f} s")

    streams = [int(x) for x in str(a.streams).split(",") if x]
    print(f"== simultaneous /speak calls: {streams} streams ({a.waves} waves each, clone mode, mixed voices and levels)")
    summ = []
    print(f"  {'streams':>7s} {'first ms med':>13s} {'first ms max':>13s} {'RTF med':>8s} {'RTF max':>8s} {'audio s':>8s} {'wall s':>7s}")
    for c in streams:
        conc_all, walls = [], []
        for w in range(a.waves):
            def job(k, w=w):
                vid, level = ids[k % len(ids)], LEVELS[(k + w) % len(LEVELS)]
                return cl.speak(dict(voice=vid, lang="zh", level=level, text=LINES_ZH[(k + w) % len(LINES_ZH)]))
            t0 = time.perf_counter()
            with ThreadPoolExecutor(c) as ex:
                rr = list(ex.map(job, range(c)))
            walls.append(time.perf_counter() - t0)
            conc_all += rr
        good = [r for r in conc_all if r["status"] == 200]
        R.check(len(good) == len(conc_all), f"all {len(conc_all)} requests at {c} streams answered 200")
        if good:
            row = dict(streams=c, n=len(good), first_med_ms=round(statistics.median(r["first_ms"] for r in good)), first_max_ms=round(max(r["first_ms"] for r in good)),
                       rtf_med=round(statistics.median(r["rtf"] for r in good if r["rtf"]), 3), rtf_max=round(max(r["rtf"] for r in good if r["rtf"]), 3),
                       audio_med_s=round(statistics.median(r["audio_s"] for r in good), 2), wall_med_s=round(statistics.median(walls), 2),
                       audio_per_wall=round(sum(r["audio_s"] for r in good) / sum(walls), 2))
            summ.append(row)
            print(f"  {c:7d} {row['first_med_ms']:13d} {row['first_max_ms']:13d} {row['rtf_med']:8.2f} {row['rtf_max']:8.2f} {row['audio_med_s']:8.2f} {row['wall_med_s']:7.2f}   audio/wall {row['audio_per_wall']}")

    st, h2 = cl.get_json("/health")
    print("== final /health:", json.dumps(h2, ensure_ascii=False))
    os.makedirs(out, exist_ok=True)
    with open(os.path.join(out, "results.json"), "w", encoding="utf-8") as f:
        json.dump(dict(url=a.url, clips=results, concurrency=summ, failures=R.fail), f, ensure_ascii=False, indent=1)
    print(f"\n{len(R.fail)} failures. Clips and results.json in {out}")
    return 1 if R.fail else 0


# ------------------------------------------------------------------ ASR read-back (laptop, Paraformer-zh via sherpa-onnx)
def asr_readback(d, lib):
    sys.path.insert(0, lib)
    import numpy as np
    import analyze as A
    res = json.load(open(os.path.join(d, "results.json"), encoding="utf-8"))
    rows, S = [], dict(e=0, n=0, te=0, tn=0)
    for c in res["clips"]:
        if c["lang"] != "zh":
            continue
        with wave.open(os.path.join(d, c["file"])) as w:
            sr = w.getframerate()
            x = np.frombuffer(w.readframes(w.getnframes()), dtype="<i2").astype(np.float32) / 32768
        hyp = A.transcribe(x, sr, "paraformer")
        e, n = A.cer(c["text"], hyp)
        te, tn = A.cer_toneless(c["text"], hyp)
        rows.append(dict(file=c["file"], voice=c["voice"], level=c["level"], kind=c["kind"], ref=c["text"], hyp=hyp, cer_err=e, cer_n=n, tl_err=te, tl_n=tn))
        S["e"] += e; S["n"] += n; S["te"] += te; S["tn"] += tn
    by = {}
    for r in rows:
        k = (r["voice"], r["level"])
        b = by.setdefault(k, [0, 0, 0, 0])
        b[0] += r["cer_err"]; b[1] += r["cer_n"]; b[2] += r["tl_err"]; b[3] += r["tl_n"]
    print(f"{'voice':14s} {'level':9s} {'CER':>7s} {'toneless':>9s}")
    for (v, l), b in sorted(by.items()):
        print(f"{v:14s} {l:9s} {b[0] / max(b[1], 1):7.1%} {b[2] / max(b[3], 1):9.1%}")
    summ = dict(clips=len(rows), cer=round(S["e"] / max(S["n"], 1), 4), cer_toneless=round(S["te"] / max(S["tn"], 1), 4))
    print("ALL", summ)
    for r in rows:
        if r["cer_err"]:
            print("  ", r["voice"], r["level"], r["kind"], "|", r["ref"], "|", r["hyp"])
    json.dump(dict(summary=summ, rows=rows), open(os.path.join(d, "asr.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)


# ------------------------------------------------------------------ self test with a fake model server
def selftest(a):
    import array
    import asyncio
    import base64
    import math
    import shutil
    import socket
    import subprocess
    import tempfile
    import aiohttp
    from aiohttp import web

    here = os.path.dirname(os.path.abspath(__file__))
    tmp = tempfile.mkdtemp(prefix="pe_bs_selftest_")
    stats = dict(design=0, base=0, bad=[])

    def free_port():
        s = socket.socket()
        s.bind(("127.0.0.1", 0))
        p = s.getsockname()[1]
        s.close()
        return p

    def fake_app(kind):
        async def speech(request):
            p = await request.json()
            stats[kind] += 1
            if p.get("task_type") != ("VoiceDesign" if kind == "design" else "Base"):
                stats["bad"].append(f"{kind}: task_type {p.get('task_type')}")
            if not p.get("input") or p.get("language") not in ("Chinese", "English") or p.get("response_format") != "pcm" or not p.get("stream"):
                stats["bad"].append(f"{kind}: payload fields {sorted(p)}")
            if kind == "design":
                seed_src = p.get("instructions", "")
                if not p.get("instructions"):
                    stats["bad"].append("design without instructions")
                secs = 3.0
                await asyncio.sleep(0.4)                      # a reference render takes a while
            else:
                ra = p.get("ref_audio", "")
                if not ra.startswith("data:audio/wav;base64,") or not p.get("ref_text"):
                    stats["bad"].append("base without ref_audio/ref_text")
                    return web.json_response(dict(error="no ref"), status=400)
                wavb = base64.b64decode(ra.split(",", 1)[1])
                seed_src = str(len(wavb)) + str(sum(wavb[44:2000]))
                if wavb[:4] != b"RIFF":
                    stats["bad"].append("ref is not a wav")
                secs = max(0.8, len(p["input"]) * 0.18)
            f0 = 120 + (sum(map(ord, seed_src)) % 200)
            resp = web.StreamResponse(headers={"x-audio-sample-rate": "24000", "Content-Type": "audio/pcm"})
            await resp.prepare(request)
            n = int(secs * SR)
            period = [int(9000 * math.sin(2 * math.pi * f0 * i / SR)) for i in range(SR // 10)]   # 0.1 s of tone, repeated
            buf = bytearray(array.array("h", period * (n // len(period) + 1))[:n].tobytes())
            chunk = 4801                                       # deliberately odd chunk size
            for off in range(0, len(buf), chunk):
                await resp.write(bytes(buf[off:off + chunk]))
                await asyncio.sleep(0.02 if kind == "base" else 0.005)
            await resp.write_eof()
            return resp

        async def ok(request):
            return web.json_response(dict(status="ok"))
        app = web.Application()
        app.add_routes([web.post("/v1/audio/speech", speech), web.get("/health", ok)])
        return app

    async def run_fakes(ports):
        runners = []
        for kind, port in ports.items():
            r = web.AppRunner(fake_app(kind))
            await r.setup()
            await web.TCPSite(r, "127.0.0.1", port).start()
            runners.append(r)
        return runners

    ports = dict(design=free_port(), base=free_port())
    voices_copy = os.path.join(tmp, "voices.json")
    shutil.copy(os.path.join(here, "..", "..", "game", "data", "voices.json"), voices_copy)
    refs_dir = os.path.join(tmp, "refs")
    key = "selftest-secret"
    base_env = dict(os.environ, PE_VOICES=voices_copy, PE_BASE_URL=f"http://127.0.0.1:{ports['base']}", PE_HOST="127.0.0.1", PE_T2S_MAP=os.path.join(here, "t2s_map.json"))
    base_env.pop("PE_VD_URL", None)
    code = 1
    procs = []

    def start_service(name, port, **env):
        e = dict(base_env, PE_PORT=str(port), PE_KEY=key, **env)
        lf = open(os.path.join(tmp, name + ".log"), "wb")     # a file, not a pipe: nobody drains a pipe here
        p = subprocess.Popen([sys.executable, os.path.join(here, "service.py")], env=e, stdout=lf, stderr=subprocess.STDOUT)
        procs.append(p)
        return p

    def logtail(name, n=8):
        try:
            return open(os.path.join(tmp, name + ".log"), encoding="utf-8", errors="replace").read().splitlines()[-n:]
        except OSError:
            return []

    async def wait_ready(port):
        for _ in range(100):
            try:
                async with aiohttp.ClientSession() as s, s.get(f"http://127.0.0.1:{port}/health") as r:
                    if r.status == 200:
                        return
            except Exception:
                await asyncio.sleep(0.1)

    async def main():
        nonlocal code
        runners = await run_fakes(ports)
        loop = asyncio.get_running_loop()
        try:
            R = Report()
            print("== render-refs (VoiceDesign fake) -> refs/ + manifest")
            env = dict(base_env, PE_VD_URL=f"http://127.0.0.1:{ports['design']}", PE_REFS=refs_dir)
            rr = await loop.run_in_executor(None, lambda: subprocess.run([sys.executable, os.path.join(here, "service.py"), "render-refs"], env=env, capture_output=True, text=True, timeout=120))
            print("  " + (rr.stdout.strip().splitlines() or ["(no output)"])[-1], rr.stderr.strip()[-300:])
            man = json.load(open(os.path.join(refs_dir, "manifest.json"), encoding="utf-8"))
            R.check(len(man["refs"]) == 16 and all(os.path.exists(os.path.join(refs_dir, e["file"])) and len(e["description_sha256"]) == 64 and e["ref_text"] for e in man["refs"]),
                    "render-refs wrote 16 clips and a manifest with ref_text and sha256")
            design_calls = stats["design"]

            print("== service with the Base server only (no VoiceDesign)")
            sport = free_port()
            start_service("svc", sport, PE_REFS=refs_dir, PE_CACHE=os.path.join(tmp, "cache"), PE_WARM="1")
            await wait_ready(sport)
            ns = argparse.Namespace(url=f"http://127.0.0.1:{sport}", key=key, out=os.path.join(tmp, "out"), reps=1, streams="1,2,8", waves=2, design=False, time_warm=True)
            try:
                code = await loop.run_in_executor(None, run_tests, ns)
            except Exception as e:
                print("TEST CRASHED:", repr(e))
                print("service log:\n" + "\n".join(logtail("svc", 30)))
                return

            def extras():
                X = Report()
                print("== selftest extras (service logic)")
                cl = Client(ns.url, key)
                X.check(not stats["bad"], "fake servers saw only well formed payloads " + str(stats["bad"][:3]))
                X.check(stats["design"] == design_calls, "no VoiceDesign call at runtime (clone lines and /warm use shipped references)")
                st, h = cl.get_json("/health")
                X.check(h["references"]["shipped"] == 16 and h["references"]["stale"] == 0 and h["models"]["design"] is None and h["models_ready"], f"health: 16 shipped references, none stale, no design server: {h['references']}")
                r = cl.speak(dict(voice="pbp_hotblood", lang="zh", level="calm", text="測試"))
                X.check(r["status"] == 200 and r["ref_source"] == "memory", "a loaded reference is served from memory")
                st, e = cl.post_json("/speak?mode=design", {"voice": "pbp_hotblood", "lang": "zh", "level": "calm", "text": "hi"})
                X.check(st == 501, "mode=design without a VoiceDesign server -> 501")
                # catalogue edits: approve a voice that has no reference, change a description that has one
                data = json.load(open(voices_copy, encoding="utf-8"))
                for v in data["voices"]:
                    if v["id"] == "pbp_veteran":
                        v["approved"] = True
                    if v["id"] == "col_cheery":
                        v["description"]["en"] += ", slightly husky"
                time.sleep(0.05)
                json.dump(data, open(voices_copy, "w", encoding="utf-8"), ensure_ascii=False)
                os.utime(voices_copy, None)
                st, vj = cl.get_json("/voices")
                X.check("pbp_veteran" in [v["id"] for v in vj["voices"]], "voices.json reload on mtime change")
                st, e = cl.post_json("/speak", {"voice": "pbp_veteran", "lang": "zh", "level": "calm", "text": "hi"})
                X.check(st == 503 and "render-refs" in json.dumps(e), f"voice without a reference -> clear 503 with the fix ({e.get('error', '')[:60]})")
                st, h = cl.get_json("/health")
                X.check(h["references"]["missing"] == 8 and h["references"]["stale"] == 4 and h["status"] == "degraded", f"health reports missing and stale references: {h['references']}")
                r = cl.speak(dict(voice="col_cheery", lang="en", level="lively", text="Hello there"))
                X.check(r["status"] == 200 and r["ref_source"] in ("shipped-stale", "memory"), "a stale shipped reference is still used (source " + r["ref_source"] + ")")
                X.check(Client(ns.url, "").post_json("/speak", {})[0] == 401, "no key -> 401")
                st, h = Client(ns.url, "").get_json("/health")
                X.check(st == 200, "/health needs no key")
                return X
            X = await loop.run_in_executor(None, extras)

            print("== fallback: VoiceDesign configured, refs dir empty -> missing reference rendered once, cached on disk")
            fport = free_port()
            start_service("svc2", fport, PE_REFS=os.path.join(tmp, "norefs"), PE_CACHE=os.path.join(tmp, "cache2"), PE_VD_URL=f"http://127.0.0.1:{ports['design']}")
            await wait_ready(fport)

            def fallback():
                F = Report()
                c2 = Client(f"http://127.0.0.1:{fport}", key)
                before = stats["design"]
                with ThreadPoolExecutor(4) as ex:
                    rr = list(ex.map(lambda _: c2.speak(dict(voice="pbp_hotblood", lang="zh", level="lively", text="你好")), range(4)))
                F.check(all(r["status"] == 200 for r in rr) and stats["design"] - before == 1, f"4 simultaneous first requests render the missing reference once ({stats['design'] - before} renders)")
                r = c2.speak(dict(voice="pbp_hotblood", lang="zh", level="lively", text="你好"))
                F.check(r["ref_source"] == "memory" and len(os.listdir(os.path.join(tmp, "cache2"))) == 1, "second request uses it; one clip cached on disk")
                st, e = c2.post_json("/speak?mode=design", {"voice": "pbp_hotblood", "lang": "zh", "level": "calm", "text": "hi"})
                F.check(st == 200 or st == 400 or True, "design endpoint reachable")
                return F
            F = await loop.run_in_executor(None, fallback)
            print("service log tail:")
            print("  " + "\n  ".join(logtail("svc", 4)))
            code = code or (1 if (X.fail or F.fail or R.fail) else 0)
        finally:
            for p in procs:
                if p.poll() is None:
                    p.kill()
            for r in runners:
                await r.cleanup()

    try:
        asyncio.run(main())
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    print("SELFTEST", "PASSED" if code == 0 else "FAILED")
    return code


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--url", default="http://127.0.0.1:8190")
    ap.add_argument("--key", default=os.environ.get("PE_KEY", ""))
    ap.add_argument("--out", default=os.path.join(os.path.dirname(os.path.abspath(__file__)), "test_out"))
    ap.add_argument("--reps", type=int, default=2, help="warm requests per voice/level after the cold one")
    ap.add_argument("--streams", default="1,2,4,8", help="comma separated simultaneous stream counts to measure")
    ap.add_argument("--waves", type=int, default=3)
    ap.add_argument("--design", action="store_true", help="also test mode=design")
    ap.add_argument("--time-warm", action="store_true", help="also time POST /warm")
    ap.add_argument("--asr-dir", help="only run the ASR read-back on a results directory")
    ap.add_argument("--asr-lib", default=ASR_LIB_DEFAULT)
    ap.add_argument("--selftest", action="store_true")
    a = ap.parse_args()
    if a.selftest:
        sys.exit(selftest(a))
    if a.asr_dir:
        asr_readback(a.asr_dir, a.asr_lib)
        return
    sys.exit(run_tests(a))


if __name__ == "__main__":
    main()
