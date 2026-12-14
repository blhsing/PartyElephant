"""Wrapping-paper albedos of the Jingle Rally item boxes (rally_itembox_*.py), drawn by script (no photos, no AI imagery).

Run with Blender's bundled Python (not Blender itself; Pillow from the shared pylibs folder):
  "C:\\Program Files\\Blender Foundation\\Blender 5.2\\5.2\\python\\bin\\python.exe" -I assets-src\\rally\\textures\\build_itembox_textures.py
Output: assets-src/rally/textures/itembox/itembox_<style>_d.jpg (1024 px, seamless, full colour print on paper fibre). The paper's normal and
ORM maps are the library's CC0 paper set (textures/1024/paper_n.jpg, paper_orm.jpg); the ribbons use textures/real/silk_*.
Style order = RallyTrackScene.BoxStyles (0..6) and 7 = the red/white risky box of the shortcuts.
"""
import math
import os
import random
import sys

sys.path.append(r"C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs")
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "itembox")
S = 1024
SS = 2  # supersampling


def noise(size, cell, seed):
    rng = np.random.RandomState(seed)
    n = max(2, size // cell)
    small = rng.rand(n, n).astype(np.float32)
    # tile the small grid so the bicubic upscale stays seamless
    big = np.tile(small, (3, 3))
    im = Image.fromarray((big * 255).astype(np.uint8)).resize((size * 3, size * 3), Image.BICUBIC)
    a = np.asarray(im, np.float32)[size:2 * size, size:2 * size] / 255.0
    return a


def wrapped(draw_fn, size):
    """Calls draw_fn(dx, dy) for the 9 tile offsets so shapes crossing an edge come back on the other side."""
    for dx in (-size, 0, size):
        for dy in (-size, 0, size):
            draw_fn(dx, dy)


def star_points(cx, cy, r, points=5, inner=.45, rot=-math.pi / 2):
    pts = []
    for i in range(points * 2):
        rr = r if i % 2 == 0 else r * inner
        a = rot + i * math.pi / points
        pts.append((cx + math.cos(a) * rr, cy + math.sin(a) * rr))
    return pts


def snowflake(dr, x, y, r, col, w):
    for k in range(6):
        a = k * math.pi / 3
        ex, ey = x + math.cos(a) * r, y + math.sin(a) * r
        dr.line([(x, y), (ex, ey)], fill=col, width=w)
        for t, ln in ((.45, .32), (.72, .22)):
            bx, by = x + math.cos(a) * r * t, y + math.sin(a) * r * t
            for s in (-1, 1):
                b = a + s * math.pi / 3.2
                dr.line([(bx, by), (bx + math.cos(b) * r * ln, by + math.sin(b) * r * ln)], fill=col, width=max(1, int(w * .8)))
    dr.ellipse([x - w, y - w, x + w, y + w], fill=col)


def paint(style):
    Z = S * SS
    rng = random.Random(11 + style)
    if style == 0:      # red with gold stars
        base, ink = (176, 22, 34), (236, 186, 74)
    elif style == 1:    # green with red holly berries
        base, ink = (24, 112, 62), (214, 34, 40)
    elif style == 2:    # blue with silver snowflakes
        base, ink = (34, 84, 184), (236, 242, 252)
    elif style == 3:    # purple with pink dots
        base, ink = (118, 58, 178), (255, 160, 204)
    elif style == 4:    # candy stripes
        base, ink = (246, 240, 226), (206, 30, 42)
    elif style == 5:    # orange with blue dots
        base, ink = (236, 122, 30), (34, 92, 186)
    elif style == 6:    # teal with gold stripes
        base, ink = (18, 146, 138), (240, 196, 78)
    else:               # risky: red with white question marks
        base, ink = (224, 30, 52), (255, 255, 255)
    im = Image.new("RGB", (Z, Z), base)
    dr = ImageDraw.Draw(im, "RGBA")
    P = Z // 4          # one pattern cell = a quarter tile (about 22 cm on a 0.9 m face)
    if style == 0:
        for i in range(4):
            for j in range(4):
                ox = (j % 2) * P // 2
                cx, cy = i * P + ox + P // 4, j * P + P // 4
                wrapped(lambda dx, dy: dr.polygon(star_points(cx + dx, cy + dy, P * .16, rot=-math.pi / 2 + rng.uniform(-.25, .25)), fill=ink + (255,)), Z)
                # tiny dots between the stars
                for (u, v) in ((.5, .5), (.0, .5)):
                    x, y = cx + P * u - P * .25, cy + P * v
                    wrapped(lambda dx, dy: dr.ellipse([x + dx - P * .025, y + dy - P * .025, x + dx + P * .025, y + dy + P * .025], fill=ink + (230,)), Z)
    elif style == 1:
        leaf = (18, 70, 40)
        for i in range(4):
            for j in range(4):
                ox = (j % 2) * P // 2
                cx, cy = i * P + ox + P // 4, j * P + P // 3
                rot = rng.uniform(0, math.pi)
                def holly(dx, dy, cx=cx, cy=cy, rot=rot):
                    for s in (-1, 1):
                        a = rot + s * .6
                        lx, ly = cx + dx + math.cos(a) * P * .17, cy + dy + math.sin(a) * P * .17
                        pts = []
                        for k in range(16):
                            t = k / 15
                            w = math.sin(t * math.pi) * P * .07 * (1 + .25 * math.cos(t * 6 * math.pi))
                            px = cx + dx + math.cos(a) * P * .34 * t - math.sin(a) * w
                            py = cy + dy + math.sin(a) * P * .34 * t + math.cos(a) * w
                            pts.append((px, py))
                        for k in range(15, -1, -1):
                            t = k / 15
                            w = math.sin(t * math.pi) * P * .07 * (1 + .25 * math.cos(t * 6 * math.pi))
                            pts.append((cx + dx + math.cos(a) * P * .34 * t + math.sin(a) * w, cy + dy + math.sin(a) * P * .34 * t - math.cos(a) * w))
                        dr.polygon(pts, fill=leaf + (255,))
                        dr.line([(cx + dx, cy + dy), (lx + math.cos(a) * P * .17, ly + math.sin(a) * P * .17)], fill=(60, 130, 80, 200), width=SS * 2)
                    for k in range(3):
                        a = rot + math.pi + (k - 1) * .9
                        bx, by = cx + dx + math.cos(a) * P * .055, cy + dy + math.sin(a) * P * .055
                        r = P * .05
                        dr.ellipse([bx - r, by - r, bx + r, by + r], fill=ink + (255,))
                        dr.ellipse([bx - r * .45 + r * .2, by - r * .55, bx - r * .05 + r * .2, by - r * .15], fill=(255, 220, 220, 180))
                wrapped(holly, Z)
                # gold sprinkles
                x, y = cx + P * .5, cy + P * .45
                wrapped(lambda dx, dy: dr.ellipse([x + dx - P * .02, y + dy - P * .02, x + dx + P * .02, y + dy + P * .02], fill=(236, 196, 90, 255)), Z)
    elif style == 2:
        for i in range(4):
            for j in range(4):
                ox = (j % 2) * P // 2
                cx, cy = i * P + ox + P // 4 + rng.uniform(-P * .05, P * .05), j * P + P // 4 + rng.uniform(-P * .05, P * .05)
                r = P * rng.uniform(.17, .22)
                wrapped(lambda dx, dy: snowflake(dr, cx + dx, cy + dy, r, ink + (255,), SS * 5), Z)
                x, y = cx + P * .5, cy + P * .5
                wrapped(lambda dx, dy: snowflake(dr, x + dx, y + dy, P * .07, ink + (200,), SS * 3), Z)
    elif style in (3, 5):
        for i in range(8):
            for j in range(8):
                ox = (j % 2) * Z // 16
                cx, cy = i * Z // 8 + ox + Z // 32, j * Z // 8 + Z // 32
                r = Z * (.03 if style == 3 else .028)
                wrapped(lambda dx, dy: dr.ellipse([cx + dx - r, cy + dy - r, cx + dx + r, cy + dy + r], fill=ink + (255,)), Z)
                if style == 3:
                    x, y = cx + Z // 16, cy + Z // 16 - Z // 32
                    rr = r * .35
                    wrapped(lambda dx, dy: dr.ellipse([x + dx - rr, y + dy - rr, x + dx + rr, y + dy + rr], fill=(255, 236, 246, 255)), Z)
                else:
                    rr = r * .45
                    x, y = cx + Z // 16, cy + Z // 16 - Z // 32
                    wrapped(lambda dx, dy: dr.ellipse([x + dx - rr, y + dy - rr, x + dx + rr, y + dy + rr], fill=(255, 244, 222, 255)), Z)
    elif style == 4:
        per = Z / 6
        for k in range(-8, 16):
            o = k * per
            def band(dx, dy, o=o, w=per * .42, col=ink + (255,)):
                dr.polygon([(o + dx, dy), (o + w + dx, dy), (o + w - Z + dx, Z + dy), (o - Z + dx, Z + dy)], fill=col)
            band(0, 0)
            band(0, 0, o + per * .55, per * .06, (226, 176, 70, 255))   # a thin gold pinstripe
    elif style == 6:
        per = Z / 6
        for k in range(6):
            x0 = k * per
            dr.rectangle([x0, 0, x0 + per * .22, Z], fill=ink + (255,))
            dr.rectangle([x0 + per * .32, 0, x0 + per * .36, Z], fill=(250, 248, 236, 255))
            dr.rectangle([x0 + per * .62, 0, x0 + per * .66, Z], fill=(250, 248, 236, 255))
    else:
        font = None
        for f in ("C:/Windows/Fonts/arialbd.ttf", "C:/Windows/Fonts/segoeuib.ttf"):
            if os.path.exists(f):
                font = ImageFont.truetype(f, int(P * .62))
                break
        for i in range(4):
            for j in range(4):
                ox = (j % 2) * P // 2
                cx, cy = i * P + ox + P // 4, j * P + P // 4
                rot = rng.uniform(-20, 20)
                glyph = Image.new("L", (P, P), 0)
                gd = ImageDraw.Draw(glyph)
                gd.text((P / 2, P / 2), "?", fill=255, font=font, anchor="mm")
                glyph = glyph.rotate(rot, resample=Image.BICUBIC)
                for dx in (-Z, 0, Z):
                    for dy in (-Z, 0, Z):
                        im.paste(Image.new("RGB", (P, P), ink), (int(cx - P / 2 + dx), int(cy - P / 2 + dy)), glyph)
                x, y = cx + P * .5, cy + P * .5
                r = P * .05
                wrapped(lambda dx, dy: dr.ellipse([x + dx - r, y + dy - r, x + dx + r, y + dy + r], fill=ink + (255,)), Z)
    im = im.resize((S, S), Image.LANCZOS).filter(ImageFilter.GaussianBlur(.6))   # a soft printed edge
    a = np.asarray(im, np.float32)
    fib = noise(S, 3, 1 + style) * .5 + noise(S, 24, 7 + style) * .5
    a = a * (.93 + .1 * fib[..., None])
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))


NAMES = ["red_gold", "green_holly", "blue_snow", "purple_dots", "candy", "orange_dots", "teal_stripes", "risky"]

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for i, n in enumerate(NAMES):
        p = os.path.join(OUT, "itembox_%s_d.jpg" % n)
        paint(i).save(p, quality=90)
        print("wrote", p)
