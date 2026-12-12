"""Draw a Jingle Rally track from the dump of tools/rally_check: a plan view and a side-height chart.
Usage:  rally_check dump <track.json|id> dump.json ; python render_track.py dump.json out_prefix
Writes out_prefix_plan.png and out_prefix_height.png.  (Python 3.12 standalone + Pillow; see CLAUDE.md for the paths.)"""
import json
import math
import sys
from pathlib import Path

sys.path.insert(0, r"C:\Users\blhsi\AppData\Local\Packages\Claude_pzs8sxrjxfjjc\LocalCache\Local\AshenAbyssTools\pylibs")
from PIL import Image, ImageDraw, ImageFont

INK, PAPER, GOLD = "#3A2348", "#F4F2FA", "#FFC93C"
SURF = dict(Road="#FFF6E5", Snow="#DBEBFC", DeepSnow="#B6C9EA", Ice="#72CDFF", Icing="#FFFFFF", Boost="#69E7BD", Verge="#EEF3FA",
            Mud="#8B5E3C", Slush="#B7C3D0", Oil="#2B2B33", Jelly="#E0509A")
ROUTE_COL = ["#C52244", "#006E89", "#8753B3", "#E07A1F", "#2E8B57", "#B8860B"]
EL_MARK = dict(launchPad="L", boostRing="R", conveyor="C", rotatingDisc="D", movingPlatform="P", drawbridge="B", trapdoor="T", spinBlade="S",
               swingArm="A", snowballCannon="N", icicle="I", giftBox="G")


def font(sz):
    for f in ("arial.ttf", "segoeui.ttf", "DejaVuSans.ttf"):
        try:
            return ImageFont.truetype(f, sz)
        except OSError:
            pass
    return ImageFont.load_default()


def interp_s(piece, s):
    """index/fraction in the sample arrays for arc length s."""
    S = piece["s"]
    lo, hi = 0, len(S) - 1
    while hi - lo > 1:
        mid = (lo + hi) // 2
        if S[mid] <= s:
            lo = mid
        else:
            hi = mid
    span = S[hi] - S[lo]
    t = (s - S[lo]) / span if span > 1e-6 else 0
    return lo, hi, min(1, max(0, t))


def pos_at(piece, s):
    lo, hi, t = interp_s(piece, s)
    return (piece["x"][lo] + (piece["x"][hi] - piece["x"][lo]) * t, piece["z"][lo] + (piece["z"][hi] - piece["z"][lo]) * t,
            piece["y"][lo] + (piece["y"][hi] - piece["y"][lo]) * t)


def zone_at(piece, s):
    surf = "Road"
    for sec in piece["sections"]:
        if sec["s0"] <= s <= sec["s1"] + 1e-3:
            surf = sec["surface"]
            break
    for z in piece["zones"]:
        if z["s0"] <= s <= z["s1"] and (z["latMax"] - z["latMin"]) > 1.0:
            surf = z["surface"]
    return surf


def plan(doc, out, W=2000):
    pieces = doc["pieces"]
    xs = [x for p in pieces for x in p["x"]] + [l["x"] for l in doc["landmarks"]]
    zs = [z for p in pieces for z in p["z"]] + [l["z"] for l in doc["landmarks"]]
    pad = 60
    x0, x1, z0, z1 = min(xs) - pad, max(xs) + pad, min(zs) - pad, max(zs) + pad
    scale = (W - 80) / (x1 - x0)
    H = int((z1 - z0) * scale) + 160
    img = Image.new("RGB", (W, H), PAPER)
    d = ImageDraw.Draw(img, "RGBA")
    f12, f16, f22 = font(13), font(17), font(26)

    def P(x, z):
        return (40 + (x - x0) * scale, 90 + (z - z0) * scale)

    # sections tint labels, then roads
    ymin = min(y for p in pieces for y in p["y"]); ymax = max(y for p in pieces for y in p["y"])

    def shade(y):
        t = 0 if ymax - ymin < 0.1 else (y - ymin) / (ymax - ymin)
        return int(255 - 90 * t), int(255 - 60 * t), int(255 - 20 * t)

    # draw lower roads first so bridges overlay
    order = sorted(range(len(pieces)), key=lambda i: sum(pieces[i]["y"]) / len(pieces[i]["y"]))
    for pi in order:
        p = pieces[pi]
        n = len(p["x"])
        step = 1
        for k in range(0, n - 1, step):
            s = p["s"][k]
            left, right = [], []
            for kk in (k, k + 1):
                nx = p["x"][min(kk + 1, n - 1)] - p["x"][max(kk - 1, 0)]
                nz = p["z"][min(kk + 1, n - 1)] - p["z"][max(kk - 1, 0)]
                l = math.hypot(nx, nz) or 1
                rx, rz = -nz / l, nx / l  # right of travel (x right, z down)
                left.append(P(p["x"][kk] - rx * p["half"][kk], p["z"][kk] - rz * p["half"][kk]))
                right.append(P(p["x"][kk] + rx * p["half"][kk], p["z"][kk] + rz * p["half"][kk]))
            in_gap = any(g["s0"] < s < g["s1"] for g in p["gaps"])
            sec = next((q for q in p["sections"] if q["s0"] <= s <= q["s1"] + 1e-3), None)
            col = SURF.get(zone_at(p, s + 0.1), "#FFF6E5")
            if in_gap:
                col = "#2E2656"
            elif pi == 0 and not p["open"]:
                col = col
            if p["open"] and not in_gap and col == SURF["Road"]:
                col = ROUTE_COL[(pi - 1) % len(ROUTE_COL)] + "55"
                col = "#" + "".join(f"{int(0.55 * int(ROUTE_COL[(pi - 1) % len(ROUTE_COL)][i:i + 2], 16) + 0.45 * 255):02x}" for i in (1, 3, 5))
            d.polygon([left[0], left[1], right[1], right[0]], fill=col)
            if sec and sec["ceiling"] > 0 and not in_gap:
                d.polygon([left[0], left[1], right[1], right[0]], fill=(40, 30, 80, 70))
        # outline
        for side in (-1, 1):
            pts = []
            for k in range(n):
                nx = p["x"][min(k + 1, n - 1)] - p["x"][max(k - 1, 0)]
                nz = p["z"][min(k + 1, n - 1)] - p["z"][max(k - 1, 0)]
                l = math.hypot(nx, nz) or 1
                pts.append(P(p["x"][k] + side * (-nz / l) * p["half"][k], p["z"][k] + side * (nx / l) * p["half"][k]))
            d.line(pts, fill=INK, width=2)
        d.line([P(p["x"][k], p["z"][k]) for k in range(n)], fill=(58, 35, 72, 90), width=1)

    # ramps, gaps labels, elements, checkpoints
    for pi, p in enumerate(pieces):
        for r in p["ramps"]:
            for s in (r["s0"], r["s1"]):
                x, z, _ = pos_at(p, s)
                d.ellipse([P(x, z)[0] - 4, P(x, z)[1] - 4, P(x, z)[0] + 4, P(x, z)[1] + 4], fill=GOLD, outline=INK)
        for e in p["elements"]:
            x, y = P(e["x"], e["z"])
            m = EL_MARK.get(e["kind"], "?")
            d.ellipse([x - 9, y - 9, x + 9, y + 9], fill=(255, 255, 255, 230), outline=INK, width=2)
            d.text((x - 4, y - 8), m, fill=INK, font=f12)
            if e["kind"] in ("spinBlade", "swingArm"):
                d.ellipse([x - e["length"] * scale, y - e["length"] * scale, x + e["length"] * scale, y + e["length"] * scale], outline=(197, 34, 68, 120))
        for c in p["checkpoints"]:
            x, z, _ = pos_at(p, c)
            d.rectangle([P(x, z)[0] - 3, P(x, z)[1] - 3, P(x, z)[0] + 3, P(x, z)[1] + 3], fill="#087747")
    m0 = pieces[0]
    sx, sz, _ = pos_at(m0, doc["startS"])
    d.rectangle([P(sx, sz)[0] - 8, P(sx, sz)[1] - 8, P(sx, sz)[0] + 8, P(sx, sz)[1] + 8], fill=INK)
    d.text((P(sx, sz)[0] + 12, P(sx, sz)[1] - 8), "START", fill=INK, font=f16)
    # section labels along the main road
    for sec in m0["sections"]:
        sm = (sec["s0"] + sec["s1"]) / 2
        x, z, _ = pos_at(m0, sm)
        px, py = P(x, z)
        d.text((px + 6, py + 6), sec["nameEn"] or sec["id"], fill=INK, font=f12)
    for pi, p in enumerate(pieces[1:], 1):
        x, z, _ = pos_at(p, p["length"] * 0.5)
        px, py = P(x, z)
        d.text((px + 8, py - 18), f'{p["nameEn"] or p["id"]} (risk {p["risk"]:.2f})', fill=ROUTE_COL[(pi - 1) % len(ROUTE_COL)], font=f16)
    for l in doc["landmarks"]:
        px, py = P(l["x"], l["z"])
        r = max(6, l["height"] * scale * 0.35)
        d.ellipse([px - r, py - r, px + r, py + r], outline="#C52244", width=3)
        d.text((px - r, py + r + 2), f'{l["kind"]} {l["id"]} {l["height"]:.0f} m', fill="#C52244", font=f12)
    d.text((40, 20), f'{doc["nameEn"] or doc["id"]}: lap {doc["length"]:.0f} m, {len(pieces) - 1} shortcut(s). Letters: L launch pad, R ring, C conveyor, D disc, P platform, B drawbridge, T trapdoor, S blade, A arm, N cannon, I icicle, G gift. Green = checkpoint, gold = ramp ends, dark = gap, violet tint = tunnel.', fill=INK, font=f16)
    # compass and scale bar
    d.line([P(x0 + 20, z1 - 20), P(x0 + 120, z1 - 20)], fill=INK, width=4)
    d.text((P(x0 + 20, z1 - 20)[0], P(x0 + 20, z1 - 20)[1] + 6), "100 m", fill=INK, font=f12)
    d.text((W - 120, 20), "N (-Z) up", fill=INK, font=f16)
    img.save(out)


def height(doc, out, W=2400, H=900):
    pieces = doc["pieces"]
    L = doc["length"]
    m0 = pieces[0]
    img = Image.new("RGB", (W, H), PAPER)
    d = ImageDraw.Draw(img, "RGBA")
    f12, f16 = font(13), font(17)
    ys = [y for p in pieces for y in p["y"]]
    ymin, ymax = min(ys) - 2, max(ys) + 6
    left, right, top, bottom = 80, W - 30, 70, H - 120
    sx = lambda s: left + (s - doc["startS"]) % L / L * (right - left) if False else left + ((s - doc["startS"]) % L) / L * (right - left)
    sy = lambda y: bottom - (y - ymin) / (ymax - ymin) * (bottom - top)
    # grid
    for y in range(int(math.floor(ymin / 5) * 5), int(ymax) + 1, 5):
        d.line([(left, sy(y)), (right, sy(y))], fill=(58, 35, 72, 40))
        d.text((10, sy(y) - 8), f"{y} m", fill=INK, font=f12)
    for s in range(0, int(L), 100):
        d.line([(sx(doc["startS"] + s), bottom), (sx(doc["startS"] + s), bottom + 6)], fill=INK)
        d.text((sx(doc["startS"] + s) - 12, bottom + 8), f"{s}", fill=INK, font=f12)
    d.text((left, 20), f'{doc["nameEn"] or doc["id"]}: height along the lap (metres from the start line); main road in ink, shortcuts in colour at the progress they replace', fill=INK, font=f16)
    # section bands
    for i, sec in enumerate(m0["sections"]):
        a = sx(doc["startS"] + ((sec["s0"] - doc["startS"]) % L)) if False else sx(sec["s0"])
        b = sx(sec["s1"]) if sec["s1"] < L - 1e-3 or True else right
        if b <= a:
            b = right
        if sec["ceiling"] > 0:
            d.rectangle([a, top, b, bottom], fill=(40, 30, 80, 40))
        d.line([(a, top), (a, bottom)], fill=(58, 35, 72, 80))
        d.text((a + 3, bottom + 30 + (i % 3) * 16), sec["nameEn"] or sec["id"], fill=INK, font=f12)

    def poly(piece, mapper, col, w):
        pts = []
        segs = []
        for k in range(len(piece["x"])):
            s = piece["s"][k]
            in_gap = any(g["s0"] < s < g["s1"] for g in piece["gaps"])
            pt = (mapper(s), sy(piece["y"][k]))
            if in_gap:
                if pts:
                    segs.append(pts)
                pts = []
            else:
                pts.append(pt)
        if pts:
            segs.append(pts)
        for sg in segs:
            # draw, breaking where the lap wraps
            cur = [sg[0]]
            for a, b in zip(sg, sg[1:]):
                if b[0] < a[0] - 50:
                    d.line(cur, fill=col, width=w); cur = [b]
                else:
                    cur.append(b)
            if len(cur) > 1:
                d.line(cur, fill=col, width=w)

    poly(m0, lambda s: sx(s), INK, 4)
    for pi, p in enumerate(pieces[1:], 1):
        col = ROUTE_COL[(pi - 1) % len(ROUTE_COL)]
        poly(p, lambda s, p=p: sx(p["fromS"] + s / p["length"] * (p["toS"] - p["fromS"])), col, 3)
        a = sx(p["fromS"])
        d.text((a, top + 4 + 16 * ((pi - 1) % 4)), f'{p["nameEn"] or p["id"]} ({p["length"]:.0f} m for {p["toS"] - p["fromS"]:.0f} m)', fill=col, font=f12)
    for p in pieces:
        for r in p["ramps"]:
            x, z, y = pos_at(p, r["s1"])
            ms = p["fromS"] + r["s1"] / p["length"] * (p["toS"] - p["fromS"]) if p["open"] else r["s1"]
            d.text((sx(ms) - 12, sy(y) - 22), "ramp", fill="#B8860B", font=f12)
        for g in p["gaps"]:
            ms = p["fromS"] + g["s0"] / p["length"] * (p["toS"] - p["fromS"]) if p["open"] else g["s0"]
            x, z, y = pos_at(p, g["s0"])
            d.text((sx(ms), sy(y) + 6), f'gap {g["s1"] - g["s0"]:.0f} m', fill="#2E2656", font=f12)
        for e in p["elements"]:
            ms = p["fromS"] + e["s0"] / p["length"] * (p["toS"] - p["fromS"]) if p["open"] else e["s0"]
            d.text((sx(ms) - 4, sy(e["y"]) - 36), EL_MARK.get(e["kind"], "?"), fill="#C52244", font=f12)
    # grade labels on the main road every 60 m
    for s in range(0, int(L), 60):
        a = pos_at(m0, (doc["startS"] + s) % L); b = pos_at(m0, (doc["startS"] + s + 12) % L)
        dist = math.hypot(b[0] - a[0], b[1] - a[1])
        if dist > 1:
            g = (b[2] - a[2]) / dist * 100
            if abs(g) >= 4:
                d.text((sx(doc["startS"] + s), sy(a[2]) + 10), f"{g:+.0f}%", fill="#087747", font=f12)
    img.save(out)


if __name__ == "__main__":
    doc = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8"))
    prefix = sys.argv[2]
    plan(doc, prefix + "_plan.png")
    height(doc, prefix + "_height.png")
    print("wrote", prefix + "_plan.png", prefix + "_height.png")
