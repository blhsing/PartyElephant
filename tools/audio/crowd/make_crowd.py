#!/usr/bin/env python3
"""
Builds the crowd samples of the live broadcast (docs/KART_BROADCAST_PLAN.md 4.10) from CC0 Freesound recordings.

  python -I tools/audio/crowd/make_crowd.py <downloads-dir> [<downloads-dir> ...]

Each downloads dir holds <freesound id>.mp3 files (the site's high-quality preview, which is what can be fetched without
an account) and the _meta.json written by fetch_crowd.py. Nothing in the downloads is executed: the files are only
decoded by ffmpeg. Output:
  game/assets/audio/crowd/*.wav      mono 44.1 kHz 16 bit (beds: -23 LUFS loops; one-shots: levelled by kind, peak <= -1.5 dBFS)
  game/assets/audio/crowd/crowd.json the list the game loads (beds, takes per kind, gain trims)
  tools/audio/crowd/report.md        measured loudness / peak / length of every file and its source (used for docs/AUDIO.md)

Cut points are chosen by the script from the audio itself (flattest window for a bed, loudest windows for the big
one-shots), so a run is deterministic. Needs only ffmpeg (CapCut's bundled one is enough: no encoder but PCM is used).
"""
import array, json, math, os, re, subprocess, sys, tempfile

FF = os.environ.get("FFMPEG", r"C:\Program Files\CapCut\Apps\3.7.0.1379\ffmpeg.exe")
SR = 44100
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT = os.path.join(ROOT, "game", "assets", "audio", "crowd")

# ---- what to build ----------------------------------------------------------------------------------------------
# bed: source id, loop length (s), crossfade (s); the flattest window of the source is used
BEDS = {
    "murmur":  dict(src="870659", length=20.0, fade=2.0, name="bed_murmur"),
    "lively":  dict(src="870658", length=20.0, fade=2.0, name="bed_lively"),
    "roaring": dict(src="649156", length=18.0, fade=2.5, name="bed_roaring"),
}
BED_LUFS = -23.0

# one-shots: kind -> (target LUFS, [takes]); a take is dict(src=..., [window=seconds -> loudest window of that length, nth=n -> the nth loudest non overlapping one], [start,end])
SHOTS = {
    "cheer":    (-19, [dict(src="870655"), dict(src="870656"), dict(src="267248"), dict(src="651646", start=0.0, end=4.5), dict(src="870624", start=0.0, end=3.5)]),
    "roar":     (-17, [dict(src="730908", window=4.5, nth=0), dict(src="730908", window=4.5, nth=1), dict(src="649156", window=4.5, nth=0), dict(src="130568", window=4.5, nth=0)]),
    "gasp":     (-21, [dict(src="870626"), dict(src="870627"), dict(src="870628"), dict(src="870629")]),
    "ooh":      (-21, [dict(src="870650"), dict(src="870651"), dict(src="870652"), dict(src="870653"), dict(src="870654")]),
    "laugh":    (-21, [dict(src="870635"), dict(src="870637"), dict(src="870639"), dict(src="870640"), dict(src="870642")]),
    "groan":    (-21, [dict(src="870630"), dict(src="870631"), dict(src="870634")]),
    "boo":      (-20, [dict(src="870620"), dict(src="870621"), dict(src="870622")]),
    "applause": (-21, [dict(src="583130", window=5.0, nth=0), dict(src="858309"), dict(src="884133"), dict(src="138111", window=5.0, nth=0), dict(src="859009")]),
    "chant":    (-22, []),     # filled from the file chants.json next to this script (see there)
}
PEAK_LIMIT = 0.841  # -1.5 dBFS


def run(args, **kw):
    return subprocess.run(args, capture_output=True, **kw)


def decode(path):
    r = run([FF, "-v", "error", "-i", path, "-ac", "1", "-ar", str(SR), "-f", "f32le", "-"])
    if r.returncode != 0:
        raise SystemExit("decode failed: " + path + " " + r.stderr.decode("utf8", "replace"))
    a = array.array("f"); a.frombytes(r.stdout)
    return a


def write_wav(samples, path, gain=1.0):
    """16-bit mono PCM written by Python (ffmpeg's PCM writer drops the tail to a multiple of 1024 samples, which would break a loop)."""
    import wave
    out = array.array("h", (max(-32768, min(32767, int(round(v * gain * 32767)))) for v in samples))
    if sys.byteorder == "big":
        out.byteswap()
    with wave.open(path, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes(out.tobytes())


def limit(a, ceiling=PEAK_LIMIT, lookahead=0.008):
    """Look-ahead peak limiter: the gain needed per sample, min-filtered over the look-ahead and smoothed with a box, so no sample exceeds the ceiling."""
    from collections import deque
    n, w = len(a), int(lookahead * SR)
    need = [min(1.0, ceiling / abs(v)) if abs(v) > ceiling else 1.0 for v in a]
    if min(need) >= 1.0:
        return a
    mins, dq = [1.0] * n, deque()
    for i in range(n + w):                      # min over [i-w, i+w]
        if i < n:
            while dq and need[dq[-1]] >= need[i]:
                dq.pop()
            dq.append(i)
        c = i - w
        if c >= 0:
            while dq and dq[0] < c - w:
                dq.popleft()
            mins[c] = need[dq[0]]
    acc, out, box = 0.0, array.array("f", a), 2 * w + 1
    pre = [0.0]
    for v in mins:
        pre.append(pre[-1] + v)
    for i in range(n):
        lo, hi = max(0, i - w), min(n, i + w + 1)
        out[i] = a[i] * ((pre[hi] - pre[lo]) / (hi - lo))
    return out


def measure(path):
    r = run([FF, "-hide_banner", "-nostats", "-i", path, "-af", "ebur128=peak=true", "-f", "null", "-"])
    t = r.stderr.decode("utf8", "replace")
    i = re.findall(r"\bI:\s+(-?[\d.]+) LUFS", t); p = re.findall(r"Peak:\s+(-?[\d.]+) dBFS", t)
    return (float(i[-1]) if i else -70.0), (float(p[-1]) if p else 0.0)


def block_rms(a, block):
    out = []
    for s in range(0, len(a) - block + 1, block):
        acc = 0.0
        for v in a[s:s + block]:
            acc += v * v
        out.append(math.sqrt(acc / block))
    return out


def db(x):
    return 20 * math.log10(max(x, 1e-9))


def flattest_window(a, length, blocksec=0.5):
    """Start index of the window whose block loudness varies least (and has no loud outliers)."""
    block = int(blocksec * SR); n = int(length * SR)
    rms = [db(x) for x in block_rms(a, block)]
    k = int(length / blocksec); best, at = 1e9, 0
    for s in range(0, len(rms) - k + 1):
        w = rms[s:s + k]
        m = sum(w) / k
        spread = max(w) - min(w) + math.sqrt(sum((x - m) ** 2 for x in w) / k)
        if spread < best:
            best, at = spread, s
    return at * block, best


def loudest_windows(a, length, count):
    block = int(0.1 * SR); k = int(length / 0.1)
    rms = block_rms(a, block)
    sq = [x * x for x in rms]
    scores = [(sum(sq[s:s + k]), s) for s in range(0, len(sq) - k + 1)]
    scores.sort(reverse=True)
    chosen = []
    for sc, s in scores:
        if all(abs(s - c) >= k for c in chosen):
            chosen.append(s)
        if len(chosen) >= count:
            break
    return [c * block for c in chosen]


def trim_silence(a, floor_db=-50.0, margin=0.03):
    peak = max(abs(v) for v in a) or 1e-9
    thr = peak * (10 ** (floor_db / 20))
    lo = next((i for i, v in enumerate(a) if abs(v) > thr), 0)
    hi = next((i for i in range(len(a) - 1, -1, -1) if abs(a[i]) > thr), len(a) - 1)
    m = int(margin * SR)
    return a[max(0, lo - m):min(len(a), hi + m)]


def fade(a, fin, fout):
    n = len(a)
    fi, fo = int(fin * SR), int(fout * SR)
    for i in range(min(fi, n)):
        a[i] *= 0.5 - 0.5 * math.cos(math.pi * i / fi)
    for i in range(min(fo, n)):
        a[n - 1 - i] *= 0.5 - 0.5 * math.cos(math.pi * i / fo)
    return a


def finish(a, target_lufs, out_path, extra_gain_db=0.0, peak_limit=True):
    """Writes a, levels it to target_lufs (integrated), limits the peak; returns (lufs, peak dBFS, seconds)."""
    with tempfile.TemporaryDirectory() as td:
        tmp = os.path.join(td, "t.wav")
        write_wav(a, tmp)
        lufs, _ = measure(tmp)
    gain = 10 ** ((target_lufs - lufs + extra_gain_db) / 20)
    g = array.array("f", (v * gain for v in a))
    if peak_limit:
        g = limit(g)
    write_wav(g, out_path)
    l2, p2 = measure(out_path)
    return l2, p2, len(a) / SR


def make_bed(src_wavs, spec):
    a = src_wavs[spec["src"]]
    L, X = spec["length"], spec["fade"]
    start, spread = flattest_window(a, L + X)
    s0 = start; nL, nX = int(L * SR), int(X * SR)
    seg = a[s0:s0 + nL + nX]
    if len(seg) < nL + nX:
        raise SystemExit("bed source too short: " + spec["src"])
    out = array.array("f", seg[:nL])
    # loop seam: the head is a cross-fade from the continuation of the tail into the real head (equal power), so the end
    # of the file runs straight into the start
    for i in range(nX):
        t = i / nX
        w, c = math.sin(t * math.pi / 2), math.cos(t * math.pi / 2)
        out[i] = w * seg[i] + c * seg[nL + i]
    return out, dict(start=s0 / SR, spread=spread)


def main():
    if len(sys.argv) < 2:
        raise SystemExit(__doc__)
    dirs = sys.argv[1:]
    meta, files = {}, {}
    for d in dirs:
        m = json.load(open(os.path.join(d, "_meta.json")))
        for k, v in m.items():
            meta[k] = v; files[k] = os.path.join(d, k + ".mp3")
    here = os.path.dirname(os.path.abspath(__file__))
    chants = os.path.join(here, "chants.json")
    shots = {k: (t, list(v)) for k, (t, v) in SHOTS.items()}
    if os.path.exists(chants):
        shots["chant"] = (shots["chant"][0], json.load(open(chants)))
    cache = {}

    def src(i):
        if i not in cache:
            cache[i] = decode(files[i])
        return cache[i]

    os.makedirs(OUT, exist_ok=True)
    for f in os.listdir(OUT):
        if f.endswith(".wav"):
            os.remove(os.path.join(OUT, f))
    manifest = dict(version=1, comment="Crowd samples for the live broadcast (docs/AUDIO.md, 'Crowd'). Paths relative to res://assets/audio/. Built by tools/audio/crowd/make_crowd.py.", beds={}, oneshots={})
    report = []
    used = set()

    beds_src = {spec["src"]: src(spec["src"]) for spec in BEDS.values()}
    for bid, spec in BEDS.items():
        a, info = make_bed(beds_src, spec)
        name = spec["name"] + ".wav"
        l, p, secs = finish(a, BED_LUFS, os.path.join(OUT, name), peak_limit=False)
        manifest["beds"][bid] = dict(file="crowd/" + name, gain_db=0.0, loop=True, length=round(secs, 3))
        used.add(spec["src"])
        report.append((name, "bed " + bid, spec["src"], f"window from {info['start']:.1f} s, loop {secs:.1f} s with {spec['fade']} s seam fade", l, p, secs))
        print(name, f"{l:.1f} LUFS {p:.1f} dBFS {secs:.1f}s")

    for kind, (target, takes) in shots.items():
        manifest["oneshots"][kind] = []
        for n, t in enumerate(takes, 1):
            a = src(t["src"])
            note = "whole file, silence trimmed"
            if "window" in t:
                starts = loudest_windows(a, t["window"], t.get("nth", 0) + 1)
                s0 = starts[min(t.get("nth", 0), len(starts) - 1)]
                seg = array.array("f", a[s0:s0 + int(t["window"] * SR)])
                fin, fout = 0.12, 0.6
                note = f"loudest window #{t.get('nth', 0) + 1} of {t['window']} s (from {s0 / SR:.1f} s)"
            elif "start" in t:
                seg = array.array("f", a[int(t["start"] * SR):int(t["end"] * SR)])
                seg = trim_silence(seg)
                fin, fout = 0.01, 0.3
                note = f"{t['start']:.1f} to {t['end']:.1f} s, silence trimmed"
            else:
                seg = trim_silence(a)
                fin, fout = 0.008, 0.12
                if len(seg) > 8 * SR:
                    seg = array.array("f", seg[:int(8 * SR)]); fout = 0.4; note = "first 8 s, silence trimmed"
            fade(seg, fin, fout)
            name = f"{kind}_{n}.wav"
            l, p, secs = finish(seg, target, os.path.join(OUT, name))
            manifest["oneshots"][kind].append(dict(file="crowd/" + name, gain_db=0.0, length=round(secs, 3)))
            used.add(t["src"])
            report.append((name, kind, t["src"], note, l, p, secs))
            print(name, f"{l:.1f} LUFS {p:.1f} dBFS {secs:.1f}s")

    json.dump(manifest, open(os.path.join(OUT, "crowd.json"), "w"), indent=2)
    with open(os.path.join(here, "report.md"), "w", encoding="utf8") as f:
        f.write("| file | what | Freesound id | author | licence | cut | LUFS | peak dBFS | length |\n|---|---|---|---|---|---|---|---|---|\n")
        for name, what, sid, note, l, p, secs in report:
            m = meta[sid]
            f.write(f"| `{name}` | {what} | [{sid}]({m['page']}) | {m['user']} | CC0 1.0 | {note} | {l:.1f} | {p:.1f} | {secs:.1f} s |\n")
        f.write("\nSources used:\n\n")
        for sid in sorted(used):
            m = meta[sid]
            f.write(f"- {sid}: \"{m['title']}\" by {m['user']}, {m['page']}, licence {m['license_url']}, retrieved {m['retrieved']}\n")
    print("done:", len(report), "files from", len(used), "sources")


if __name__ == "__main__":
    main()
