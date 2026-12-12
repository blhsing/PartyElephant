"""Draw a Jingle Rally course. Usage: python render_map.py track.json out.png [--mirror]."""
import argparse
import json
import math
import re
import sys
from bisect import bisect_right
from functools import lru_cache
from pathlib import Path

sys.path.insert(0, r"C:\Users\blhsi\AppData\Local\Packages\Claude_pzs8sxrjxfjjc"
                   r"\LocalCache\Local\AshenAbyssTools\pylibs")
from PIL import Image, ImageDraw, ImageFont

INK, NIGHT, GOLD, PINE = "#3A2348", "#2E2656", "#FFC93C", "#087747"
PAPER, RED, TEAL, LILAC = "#F4F2FA", "#C52244", "#006E89", "#8753B3"
SURFACES = dict(road="#FFF6E5", ice="#72CDFF", icing="#FFFFFF", snow="#DBEBFC",
                deepSnow="#B6C9EA", boost="#69E7BD", ramp=GOLD, gap=NIGHT)
MARKS = dict(gingerbreadCrossing=("G", "Walker"), railSwitch=("S", "Switch"),
             icePlate=("I", "Ice plate"), trainCrossing=("T", "Train"),
             boostRing=("R", "Ring"), snowman=("M", "Snowman"),
             snowball=("O", "Snowball"), bell=("B", "Bell"), bauble=("P", "Pendulum"),
             ribbonArch=("A", "Arch"), grandstand=("H", "Stand"))


def load_track(path):
    # Keep // and commas inside quoted notes intact.
    token = r'"(?:\\.|[^"\\])*"|//[^\n]*'
    raw = re.sub(token, lambda m: m[0] if m[0][0] == '"' else "",
                 path.read_text(encoding="utf-8-sig"))
    return json.loads(re.sub(r'"(?:\\.|[^"\\])*"|,(?=\s*[\]}])',
                             lambda m: m[0].rstrip(","), raw))


class Course:
    """Chord-scaled Hermite in XZ, at the model's 24 subdivisions per span."""
    fine = 24

    def __init__(self, data):
        pts = data["points"]
        p = [complex(a["x"], a["z"]) for a in pts]
        w = [a.get("w", 12) / 2 for a in pts]
        tangents = [p[(i+1) % len(p)] - p[i-1] for i in range(len(p))]
        t = [v / abs(v) if v else 0j for v in tangents]
        self.xy, self.half, self.s = [], [], [0.]
        for i, a in enumerate(p):
            j = (i+1) % len(p)
            chord = abs(p[j] - a)
            for k in range(self.fine):
                f = k / self.fine
                b = f*f*(3-2*f)
                slope = f*(1-f)*((1-f)*t[i] - f*t[j])
                self.xy.append(a + b*(p[j]-a) + chord*slope)
                self.half.append(w[i] + b*(w[j]-w[i]))
        self.xy.append(p[0])
        self.half.append(w[0])
        for a, b in zip(self.xy, self.xy[1:]):
            self.s.append(self.s[-1] + abs(b-a))
        self.length = self.s[-1]
        self.start = self.at(self.s, data["startU"])

    def at(self, values, u):
        f = u*self.fine
        i = min(int(f), len(values)-2)
        return values[i] + (f-i)*(values[i+1]-values[i])

    def u(self, metres):
        s = (metres + self.start) % self.length
        i = bisect_right(self.s, s)-1
        return (i + (s-self.s[i])/(self.s[i+1]-self.s[i])) / self.fine

    def point(self, u, lat=0, extra=0):
        # A quarter turn clockwise in screen coordinates points to the driver's right.
        n = (len(self.xy)-1)/self.fine
        d = self.at(self.xy, (u+.04) % n) - self.at(self.xy, (u-.04) % n)
        return self.at(self.xy, u) + 1j*d/abs(d)*(lat*self.at(self.half, u)+extra)


@lru_cache(None)
def font(size):
    for name in ("arialbd.ttf", "DejaVuSans-Bold.ttf", "LiberationSans-Bold.ttf"):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    return ImageFont.load_default(size=size)


def render(data, mirror):
    c = Course(data)
    xs, zs = [p.real for p in c.xy], [p.imag for p in c.xy]
    width, height = 1800, 3000
    scale = min(850/max(1, max(xs)-min(xs)), 2190/max(1, max(zs)-min(zs)))
    centre = complex(max(xs)+min(xs), max(zs)+min(zs))/2
    im = Image.new("RGB", (width, height), PAPER)
    draw = ImageDraw.Draw(im)

    def pos(u, lat=0, extra=0):
        # Reflect the final world point, including its lateral offset, exactly once.
        v = (c.point(u, lat, extra)-centre)*scale
        return (900 + (-v.real if mirror else v.real), 1360 + v.imag)

    def label(x, y, text, size=24, fill=INK, anchor="mm", halo=0):
        draw.text((x, y), text, font=font(size), fill=fill, anchor=anchor,
                  stroke_width=halo, stroke_fill=PAPER)

    def patch(r, colour, border=None):
        a, b = r["u0"], r["u1"]
        steps = max(1, math.ceil((b-a)*c.fine))
        path = [a + (b-a)*i/steps for i in range(steps+1)]
        lo, hi = r.get("latMin", -1), r.get("latMax", 1)
        left, right = [[pos(u, k) for u in path] for k in (lo, hi)]
        draw.polygon(left + right[::-1], fill=colour)
        if border:
            draw.line(left + right[::-1] + [left[0]], border, 2)

    def badge(x, y, mark, colour=RED):
        draw.ellipse((x-14, y-14, x+14, y+14), colour, "white", 2)
        label(x, y-1, mark, 16, "white")

    def gift(x, y, risky):
        fill = PINE if risky else "#DE3152"
        draw.rectangle((x-6, y-6, x+6, y+6), fill, INK)
        draw.line((x, y-5, x, y+5), GOLD, 2)
        draw.line((x-5, y, x+5, y), GOLD, 2)

    def spawn(x, y):
        draw.ellipse((x-7, y-7, x+7, y+7), "white", TEAL, 4)

    def dashed(a, b):
        count = max(1, round(math.dist(a, b)/21))
        for i in range(count):
            ends = [tuple(x+(y-x)*f/count for x, y in zip(a, b)) for f in (i, i+.64)]
            draw.line(ends, "white", 8)
            draw.line(ends, PINE, 5)

    draw.rectangle((0, 0, width, 155), NIGHT)
    label(64, 74, data["nameEn"], 64, "white", "lm")
    variant = "MIRROR" if mirror else "STANDARD"
    label(1736, 78, f"JINGLE RALLY     /     {variant}     /     {c.length:,.1f} m", 30, GOLD, "rm")
    label(1690, 223, "N", 26)
    draw.polygon([(1690, 248), (1670, 305), (1690, 292), (1710, 305)], INK)
    draw.line((68, 2540, 68+50*scale, 2540), INK, 6)
    for m in (0, 25, 50):
        x = 68 + m*scale
        draw.line((x, 2530, x, 2550), INK, 4)
        label(x, 2507, f"{m} m", 19)

    # Leader lines stop at the nearer kerb. Each side has its own label column.
    sides = {-1: [], 1: []}
    for i, sec in enumerate(data["sections"], 1):
        a, b = sec["u0"], sec["u1"]
        u = (a+b)/2
        x, y = pos(u)
        side = -1 if x < 900 else 1
        # The return leg bends across the centre of the map. Label it from the train side.
        if sec["id"] in ("avalanche", "skiJump"):
            side = -1 if mirror else 1
        edge = max([pos(u, -1), pos(u, 1)], key=lambda p: side*p[0])
        metres = c.at(c.s, b)-c.at(c.s, a)
        sides[side].append((edge[1], edge, i, sec["nameEn"], metres))
    for side, entries in sides.items():
        last = 130
        for y, edge, i, name, metres in sorted(entries):
            y = min(2420, max(last+120, y))
            last = y
            x = 60 if side < 0 else 1740
            anchor = "lm" if side < 0 else "rm"
            draw.line([edge, (900+side*420, y), (x, y)], "#B6A8C9", 3)
            label(x, y-30, name, 31, INK, anchor)
            label(x, y+27, f"{i:02d}    /    {metres:.0f} m", 23, TEAL, anchor)

    for sec in data["sections"]:
        patch(sec, SURFACES[sec.get("surface", "road")])
    for zone in data.get("surfaceZones", []):
        patch(zone, SURFACES[zone["surface"]], "#9996BD")
    for kind in ("ramp", "gap"):
        for r in data.get(kind+"s", []):
            patch(r, SURFACES[kind], INK)
    for sec in data["sections"]:
        a, b = sec["u0"], sec["u1"]
        for sign, key in [(-1, "leftEdge"), (1, "rightEdge")]:
            edge = sec.get(key, "wall")
            pts = [pos(a+(b-a)*i/200, sign) for i in range(201)]
            if edge == "open":
                for i in range(0, 200, 6):
                    draw.line(pts[i:i+4], RED, 5)
            else:
                draw.line(pts, INK if edge == "wall" else "#8D7DA8", 4)
        draw.line([pos(a, -1), pos(a, 1)], INK, 3)

    for cp in data["checkpoints"]:
        draw.line([pos(cp["u"], -1, -2), pos(cp["u"], 1, 2)], LILAC, 4)
    grid = data.get("grid", {})
    cols = grid.get("columns", 3)
    for slot in range(36):
        row, col = divmod(slot, cols)
        u = c.u(-grid.get("firstRowGap", 6) - (row+.5*(col % 2))*grid.get("rowSpacing", 7.5))
        x, y = pos(u, 0, (col-(cols-1)/2)*grid.get("columnSpacing", 5.5))
        draw.rectangle((x-5, y-8, x+5, y+8), "white", INK, 2)
    start = data["startU"]
    for k in range(12):
        draw.line([pos(start, k/6-1), pos(start, (k+1)/6-1)], INK if k % 2 else "white", 10)
    x, y = pos(start, -1, -7)
    label(x, y, "START", 20, RED, "lm" if mirror else "rm", 3)

    for metres in range(100, math.ceil(c.length), 100):
        u = c.u(metres)
        # Place ticks to the outside of the course, clear of the two close straights.
        sign = max((-1, 1), key=lambda k: abs(c.point(u, k)-centre))
        x, y = pos(u, sign, 9*sign)
        draw.line([pos(u, sign), pos(u, sign, 5*sign)], TEAL, 3)
        tip = pos(c.u(metres+2.5), sign, 3*sign)
        draw.polygon([pos(u, sign, sign), tip, pos(u, sign, 5*sign)], TEAL)
        label(x, y, str(metres), 21, TEAL, "lm" if x >= pos(u)[0] else "rm", 3)

    for f in data.get("features", []):
        a, b, kind = f["u0"], f["u1"], f["kind"]
        lo, hi = f.get("latMin", -1), f.get("latMax", 1)
        mid = (lo+hi)/2
        if kind == "shortcut":
            dashed(pos(a, mid), pos(b, mid))
            continue
        if kind == "grandstand":
            draw.line([pos(a, mid, mid*5), pos(b, mid, mid*5)], RED, 8)
        if kind == "ribbonArch":
            draw.line([pos(a, -1), pos(a, 1)], RED, 3)
        if kind == "railSwitch":
            draw.line([pos(b, 0), pos(b, 1)], RED, 6)
        if kind == "icePlate":
            patch(f, "#A187F2", INK)
        mark = MARKS.get(kind, ("?", ""))[0]
        u = a if kind == "railSwitch" else (a+b)/2
        if kind in ("grandstand", "ribbonArch", "snowman"):
            side = -1 if mid < 0 else 1
            xy = pos(u, side, side*5)
        else:
            xy = pos(u, mid)
        badge(*xy, mark, TEAL if kind in ("boostRing", "ribbonArch", "grandstand") else RED)
    for b in data.get("itemBoxes", []):
        gift(*pos(b["u"], b.get("lateral", 0)), b.get("risky", False))
    for r in data["respawns"]:
        spawn(*pos(r["u"], r.get("lateral", 0)))

    draw.rectangle((0, 2590, width, height), "white")
    label(60, 2635, "COURSE KEY", 27, INK, "lm")
    label(1740, 2635, "Distances in metres from the start line   /   North up", 23, TEAL, "rm")
    for i, key in enumerate(["road", "ice", "icing", "snow", "boost", "ramp", "gap"]):
        x = 60 + 244*i
        draw.rectangle((x, 2681, x+44, 2709), SURFACES[key], INK, 2)
        label(x+58, 2695, key.title(), 24, INK, "lm")
    for i, name in enumerate(["Checkpoint", "Open edge", "Shortcut", "Item", "Risky item", "Respawn", "Grid"]):
        x, y = 82+244*i, 2760
        if i < 2:
            draw.line((x-22, y, x+22, y), [LILAC, RED][i], 5)
        elif i == 2:
            dashed((x-22, y), (x+22, y))
        elif i < 5:
            gift(x, y, i == 4)
        elif i == 5:
            spawn(x, y)
        else:
            draw.rectangle((x-5, y-8, x+5, y+8), "white", INK, 2)
        label(x+36, y, name, 22, INK, "lm")
    for i, (mark, name) in enumerate(MARKS.values()):
        x, y = 82+285*(i % 6), 2840+68*(i//6)
        badge(x, y, mark, TEAL if mark in "RAH" else RED)
        label(x+30, y, name, 23, INK, "lm")
    return im


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("track", type=Path)
    parser.add_argument("out", type=Path)
    parser.add_argument("--mirror", action="store_true")
    args = parser.parse_args()
    render(load_track(args.track), args.mirror).save(args.out, "PNG")
