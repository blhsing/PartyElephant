# Party Elephant - pixel-hinted small app icons + app.ico (Pillow only).
#   <blender python> -I assets-src/branding/icon_small.py
# The detailed Blender art (gold tile, whole mascot with gift) is unreadable in a taskbar, so the sizes Windows uses
# for the taskbar / title bar / Alt-Tab (16-96) are a flat redraw of the same mascot head: big ears, Santa hat with
# pompom, eyes, curled trunk, thick ink outline, few flat colours, no shadows. Each size is drawn at 8x and box-filtered
# down (exact pixel coverage, no soft resampling); outline width and details are chosen per size.
# 128 and 256 stay the detailed art (from _build/app_icon_1024.png, made by compose.py).
# Outputs: game/assets/branding/app.ico, assets-src/branding/_build/icon_<n>.png,
#          assets-src/_review/icon_sizes.png (contact sheet: 1:1 and x4 on light and dark).
import sys, os, math, struct, io
sys.path.append(r'C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs')
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(ROOT, 'game', 'assets', 'branding')
BUILD = os.path.join(HERE, '_build')
REVIEW = os.path.join(ROOT, 'assets-src', '_review')

INK = (52, 30, 70)
BLUE = (138, 200, 250)
BLUE_D = (96, 160, 232)
PINK = (255, 150, 190)
RED = (238, 48, 70)
RED_D = (196, 30, 58)
WHITE = (255, 255, 255)
SNOW = (226, 234, 248)

SIZES = [16, 20, 24, 30, 32, 36, 40, 48, 64, 72, 80, 96, 128, 256]
FLAT_MAX = 96          # sizes up to this use the flat redraw
SS = 8                 # supersampling factor


def catmull(pts, n=10, closed=False):
    """smooth curve through pts (Catmull-Rom)."""
    P = list(pts)
    if closed:
        P = [P[-1]] + P + [P[0], P[1]]
    else:
        P = [P[0]] + P + [P[-1]]
    out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for k in range(n):
            t = k / n
            t2, t3 = t * t, t * t * t
            out.append(tuple(.5 * ((2 * p1[j]) + (-p0[j] + p2[j]) * t + (2 * p0[j] - 5 * p1[j] + 4 * p2[j] - p3[j]) * t2
                                   + (-p0[j] + 3 * p1[j] - 3 * p2[j] + p3[j]) * t3) for j in range(2)))
    if not closed:
        out.append(P[-2])
    return out


class Canvas:
    def __init__(self, n):
        self.n = n
        self.S = n * SS
        self.im = Image.new('RGBA', (self.S, self.S), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.im)

    def u(self, v):                     # unit -> supersampled px
        return v * self.S

    def px(self, v):                    # target px -> supersampled px
        return v * SS

    def ellipse(self, cx, cy, rx, ry, col, grow=0.0):
        g = self.px(grow)
        self.d.ellipse([self.u(cx - rx) - g, self.u(cy - ry) - g, self.u(cx + rx) + g, self.u(cy + ry) + g], fill=col)

    def poly(self, pts, col, grow=0.0):
        P = [(self.u(x), self.u(y)) for x, y in pts]
        self.d.polygon(P, fill=col)
        if grow > 0:
            g = self.px(grow)
            self.d.line(P + [P[0]], fill=col, width=int(round(2 * g)), joint='curve')
            for x, y in P:
                self.d.ellipse([x - g, y - g, x + g, y + g], fill=col)

    def stroke(self, pts, width, col, grow=0.0):
        """thick round-capped line; width in units, grow in target px."""
        P = [(self.u(x), self.u(y)) for x, y in pts]
        w = self.u(width) + 2 * self.px(grow)
        self.d.line(P, fill=col, width=int(round(w)), joint='curve')
        for x, y in (P[0], P[-1]):
            self.d.ellipse([x - w / 2, y - w / 2, x + w / 2, y + w / 2], fill=col)

    def result(self):
        return self.im.resize((self.n, self.n), Image.BOX)


def flat_icon(n):
    c = Canvas(n)
    # outline width in target pixels: whole pixels at the smallest sizes, ~1/24 of the icon above
    ink = {16: 1.0, 20: 1.0, 24: 1.25, 30: 1.5, 32: 1.5, 36: 1.5, 40: 1.75, 48: 2.0}.get(n, n / 24)
    detail = n >= 24          # inner ear, eye highlight
    rich = n >= 40            # blush, trunk ring, hat shading

    def shape(draw_fn, col, line=INK, w=None):
        draw_fn(line, ink if w is None else w)
        draw_fn(col, 0.0)

    # ears (behind the head)
    for s in (-1, 1):
        cx = .5 + s * .335
        shape(lambda col, g, cx=cx: c.ellipse(cx, .60, .165, .205, col, g), BLUE)
        if detail:
            c.ellipse(cx + s * .03, .615, .095, .135, PINK)
    # head
    shape(lambda col, g: c.ellipse(.5, .615, .275, .27, col, g), BLUE)
    if rich:   # blush
        for s in (-1, 1):
            c.ellipse(.5 + s * .175, .715, .05, .028, PINK)
    # trunk: from between the eyes down, curling up to the right
    trunk = catmull([(.5, .66), (.49, .80), (.53, .905), (.625, .91), (.68, .85)], 8)
    tw = .13 if n >= 32 else .15
    # inner trunk line: softer and thinner at the smallest sizes so it does not merge with the eyes
    shape(lambda col, g: c.stroke(trunk, tw, col, g), BLUE)
    if n < 32:   # repaint the upper half of the trunk outline (inside the face) in a soft blue
        up = [p for p in trunk if p[1] < .82]
        c.stroke(up, tw, BLUE_D, ink)
        c.stroke(up, tw, BLUE)
        c.stroke(trunk, tw, BLUE)
    c.ellipse(.5, .64, tw / 2 + ink / n * 1.2, tw / 2, BLUE)   # no outline cap where the trunk meets the face
    if rich:   # trunk ridges
        for t in (.80, .86):
            c.stroke([(.445, t), (.54, t + .015)], .012, BLUE_D)
    # eyes
    ey, erx, ery = .6, (.058 if n >= 32 else .065), (.078 if n >= 32 else .085)
    for s in (-1, 1):
        ex = .5 + s * .14
        c.ellipse(ex, ey, erx, ery, INK)
        if detail:
            c.ellipse(ex + .018, ey - .028, .024, .026, WHITE)
    # hat cone, tip flopping to the left
    cone = catmull([(.255, .425), (.29, .25), (.41, .115), (.56, .085), (.69, .17), (.755, .30), (.765, .425)], 8)
    cone += [(.51, .44)]
    shape(lambda col, g: c.poly(cone, col, g), RED)
    flop = catmull([(.40, .15), (.27, .19), (.175, .265)], 8)
    shape(lambda col, g: c.stroke(flop, .10, col, g), RED)
    c.poly(cone, RED)                          # cover the flop's inner outline
    if rich:   # shade on the right of the cone
        sh = catmull([(.62, .14), (.71, .22), (.75, .33), (.755, .41), (.68, .41), (.66, .26)], 8)
        c.poly(sh, RED_D)
    # brim
    brim = [(.235, .43), (.5, .405), (.765, .43)]
    brim = catmull(brim, 8)
    shape(lambda col, g: c.stroke(brim, .115, col, g), WHITE)
    if rich:
        c.stroke(catmull([(.27, .465), (.5, .44), (.73, .465)], 8), .03, SNOW)
    # pompom
    shape(lambda col, g: c.ellipse(.165, .265, .085, .085, col, g), WHITE)
    if rich:
        c.ellipse(.175, .29, .05, .04, SNOW)
        c.ellipse(.15, .245, .04, .035, WHITE)
    return hint(c.result(), n)


def hint(im, n):
    """pixel hinting: at 16-20 px the silhouette edge is hard (no half-transparent grey fringe); at 24-32 px the edge alpha ramp is steepened so outlines stay one crisp pixel wide."""
    if n > 32:
        return im
    px = im.load()
    for y in range(n):
        for x in range(n):
            r, g, b, a = px[x, y]
            if n <= 20:
                if a < 110:
                    px[x, y] = (0, 0, 0, 0)
                    continue
                px[x, y] = (r, g, b, 255)
            else:
                a2 = max(0, min(255, int((a - 48) * 255 / 160)))
                px[x, y] = (r, g, b, a2)
    return im


def detailed(n):
    src = Image.open(os.path.join(BUILD, 'app_icon_1024.png')).convert('RGBA')
    return src.resize((n, n), Image.LANCZOS)


def write_ico(path, frames):
    """32-bit BGRA DIB entries (with AND mask) for < 256, PNG for 256."""
    entries, blobs = [], []
    for im in frames:
        n = im.width
        if n >= 256:
            b = io.BytesIO()
            im.save(b, 'PNG', optimize=True)
            data = b.getvalue()
        else:
            hdr = struct.pack('<IiiHHIIiiII', 40, n, n * 2, 1, 32, 0, 0, 0, 0, 0, 0)
            px = im.transpose(Image.FLIP_TOP_BOTTOM)
            r, g, bl, a = px.split()
            xor = Image.merge('RGBA', (bl, g, r, a)).tobytes()
            row = ((n + 31) // 32) * 4
            andm = bytearray()
            al = px.getchannel('A').tobytes()
            for y in range(n):
                bits = bytearray(row)
                for x in range(n):
                    if al[y * n + x] == 0:
                        bits[x // 8] |= 0x80 >> (x % 8)
                andm += bits
            data = hdr + xor + bytes(andm)
        blobs.append(data)
        entries.append((0 if n >= 256 else n, 0 if n >= 256 else n, len(data)))
    off = 6 + 16 * len(frames)
    out = struct.pack('<HHH', 0, 1, len(frames))
    for (w, h, ln) in entries:
        out += struct.pack('<BBBBHHII', w, h, 0, 0, 1, 32, ln, off)
        off += ln
    with open(path, 'wb') as f:
        f.write(out + b''.join(blobs))


def sheet(frames):
    pad = 16
    cols = [(244, 246, 250), (32, 32, 36), (0, 95, 184)]       # light taskbar, dark taskbar, accent
    flat = [f for f in frames if f.width <= 128]
    w1 = sum(f.width for f in flat) + pad * (len(flat) + 1)
    w4 = sum(f.width * 4 for f in flat if f.width <= 64) + pad * (len([f for f in flat if f.width <= 64]) + 1)
    rows = []
    for bg in cols:
        r1 = Image.new('RGB', (max(w1, w4) + 256 + pad, 128 + 2 * pad), bg)
        x = pad
        for f in flat:
            r1.paste(f, (x, pad + (128 - f.width) // 2), f)
            x += f.width + pad
        big = frames[-1]
        r1.paste(big.resize((128, 128), Image.LANCZOS), (x, pad), big.resize((128, 128), Image.LANCZOS))
        r4 = Image.new('RGB', (r1.width, 256 + 2 * pad), bg)
        x = pad
        for f in flat:
            if f.width > 64:
                continue
            m = f.resize((f.width * 4, f.height * 4), Image.NEAREST)
            r4.paste(m, (x, pad + (256 - m.height) // 2), m)
            x += m.width + pad
        rows += [r1, r4]
    H = sum(r.height for r in rows)
    out = Image.new('RGB', (rows[0].width, H))
    y = 0
    for r in rows:
        out.paste(r, (0, y))
        y += r.height
    os.makedirs(REVIEW, exist_ok=True)
    out.save(os.path.join(REVIEW, 'icon_sizes.png'))


def main():
    frames = []
    for n in SIZES:
        f = flat_icon(n) if n <= FLAT_MAX else detailed(n)
        f.save(os.path.join(BUILD, 'icon_%d.png' % n))
        frames.append(f)
    write_ico(os.path.join(OUT, 'app.ico'), frames)
    sheet(frames)
    print('icons done:', SIZES)


if __name__ == '__main__':
    main()
