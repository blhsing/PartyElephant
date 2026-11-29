"""Generates the installer's placeholder art (replaceable by the art team at any time; keep the file names and sizes).

    uv run --no-project --with pillow python -I installer\\make_art.py [out_dir]

Writes into out_dir (default: this script's folder):
  wizard-large.bmp   410x785  left-hand image of the Welcome / Finished pages (aspect 164:314, Inno Setup scales it)
  wizard-small.bmp   160x160  header image of the inner pages (Inno Setup scales it down to 58..159 px)
  placeholder.ico    16..256  stand-in app icon, used only by `tools\\build.ps1 -AllowMissingIcon` when
                              game\\assets\\branding\\app.ico does not exist yet

Everything is drawn from shapes (no external art): a festive night-sky gradient with string lights, confetti,
balloons, a gift box and a cartoon elephant in a party hat. Deterministic (fixed random seed).
"""
import math
import os
import random
import sys

from PIL import Image, ImageDraw, ImageFilter, ImageFont

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.dirname(os.path.abspath(__file__))
os.makedirs(OUT, exist_ok=True)
SS = 3  # supersampling factor for smooth edges

GOLD = (255, 205, 64)
RED = (230, 57, 70)
GREEN = (46, 196, 120)
PINK = (255, 112, 166)
CYAN = (72, 202, 228)
PURPLE = (155, 93, 229)
WHITE = (255, 255, 255)
ELE = (176, 186, 214)       # elephant body
ELE_DARK = (138, 148, 182)
ELE_EAR = (232, 176, 196)
CONFETTI = [GOLD, RED, GREEN, PINK, CYAN, PURPLE, WHITE]


def font(size, bold=True, cjk=True):
    for name in (["msjhbd.ttc", "msjh.ttc"] if cjk else []) + ["seguibl.ttf", "segoeuib.ttf", "arialbd.ttf"]:
        p = os.path.join(os.environ.get("WINDIR", r"C:\Windows"), "Fonts", name)
        if os.path.exists(p):
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()


def gradient(w, h, top, bottom):
    img = Image.new("RGB", (w, h))
    d = ImageDraw.Draw(img)
    for y in range(h):
        t = y / max(1, h - 1)
        d.line((0, y, w, y), fill=tuple(int(a + (b - a) * t) for a, b in zip(top, bottom)))
    return img


def glow_dot(layer, x, y, r, color):
    d = ImageDraw.Draw(layer)
    d.ellipse((x - r, y - r, x + r, y + r), fill=color + (255,))


def confetti(d, rng, w, h, n, scale, y_range=(0.0, 1.0)):
    for _ in range(n):
        x = rng.uniform(0, w)
        y = rng.uniform(h * y_range[0], h * y_range[1])
        c = rng.choice(CONFETTI)
        kind = rng.random()
        s = rng.uniform(2.0, 5.0) * scale
        if kind < 0.45:  # tilted strip
            a = rng.uniform(0, math.pi)
            dx, dy = math.cos(a) * s * 1.6, math.sin(a) * s * 1.6
            d.line((x - dx, y - dy, x + dx, y + dy), fill=c, width=max(1, int(s * 0.9)))
        elif kind < 0.8:  # dot
            d.ellipse((x - s * 0.7, y - s * 0.7, x + s * 0.7, y + s * 0.7), fill=c)
        else:  # star
            pts = []
            for k in range(10):
                rr = s * (1.5 if k % 2 == 0 else 0.6)
                ang = -math.pi / 2 + k * math.pi / 5
                pts.append((x + rr * math.cos(ang), y + rr * math.sin(ang)))
            d.polygon(pts, fill=c)


def string_lights(img, w, y0, sag, scale, rng):
    d = ImageDraw.Draw(img)
    pts = [(x, y0 + sag * math.sin(math.pi * x / w)) for x in range(0, w + 1, max(1, w // 60))]
    d.line(pts, fill=(40, 52, 40), width=max(1, int(1.5 * scale)))
    glow = Image.new("RGBA", img.size, (0, 0, 0, 0))
    bulbs = Image.new("RGBA", img.size, (0, 0, 0, 0))
    n = 9
    for i in range(n):
        x = w * (i + 0.5) / n
        y = y0 + sag * math.sin(math.pi * x / w) + 5 * scale
        c = [GOLD, RED, GREEN, CYAN, PINK][i % 5]
        glow_dot(glow, x, y, 9 * scale, c)
        glow_dot(bulbs, x, y, 3.6 * scale, c)
        ImageDraw.Draw(bulbs).ellipse((x - 1.2 * scale, y - 2.4 * scale, x + 0.4 * scale, y - 0.8 * scale),
                                      fill=(255, 255, 255, 200))
    glow = glow.filter(ImageFilter.GaussianBlur(6 * scale))
    glow.putalpha(glow.getchannel("A").point(lambda a: a * 6 // 10))
    img.paste(glow, (0, 0), glow)
    img.paste(bulbs, (0, 0), bulbs)


def balloon(img, cx, cy, r, color):
    d = ImageDraw.Draw(img)
    # string
    pts = [(cx + math.sin(t / 6.0) * r * 0.15, cy + r * 1.15 + t * r * 0.12) for t in range(0, 26)]
    d.line(pts, fill=(235, 235, 245), width=max(1, int(r * 0.05)))
    d.ellipse((cx - r * 0.85, cy - r, cx + r * 0.85, cy + r * 1.1), fill=color)
    d.polygon([(cx, cy + r * 1.05), (cx - r * 0.13, cy + r * 1.25), (cx + r * 0.13, cy + r * 1.25)], fill=color)
    hl = tuple(min(255, v + 70) for v in color)
    d.ellipse((cx - r * 0.5, cy - r * 0.65, cx - r * 0.18, cy - r * 0.15), fill=hl)


def gift(img, x, y, s, box, ribbon):
    d = ImageDraw.Draw(img)
    d.rectangle((x, y + s * 0.25, x + s, y + s), fill=box)
    d.rectangle((x - s * 0.06, y + s * 0.1, x + s * 1.06, y + s * 0.32), fill=tuple(max(0, v - 25) for v in box))
    d.rectangle((x + s * 0.42, y + s * 0.1, x + s * 0.58, y + s), fill=ribbon)
    d.ellipse((x + s * 0.12, y - s * 0.16, x + s * 0.5, y + s * 0.14), outline=ribbon, width=max(2, int(s * 0.08)))
    d.ellipse((x + s * 0.5, y - s * 0.16, x + s * 0.88, y + s * 0.14), outline=ribbon, width=max(2, int(s * 0.08)))


def elephant(img, cx, cy, s):
    """Cartoon elephant facing right, centred near (cx, cy); s = body radius."""
    d = ImageDraw.Draw(img)
    # legs
    for lx in (-0.55, -0.15, 0.3, 0.65):
        d.rounded_rectangle((cx + lx * s - s * 0.17, cy + s * 0.35, cx + lx * s + s * 0.17, cy + s * 1.05),
                            radius=s * 0.12, fill=ELE_DARK if lx in (-0.15, 0.65) else ELE)
        d.ellipse((cx + lx * s - s * 0.17, cy + s * 0.93, cx + lx * s + s * 0.17, cy + s * 1.08), fill=(220, 225, 240))
    # tail
    d.line((cx - s * 1.0, cy - s * 0.05, cx - s * 1.25, cy + s * 0.3), fill=ELE_DARK, width=max(2, int(s * 0.07)))
    # body
    d.ellipse((cx - s * 1.05, cy - s * 0.65, cx + s * 0.95, cy + s * 0.75), fill=ELE)
    # head
    hx, hy, hr = cx + s * 0.85, cy - s * 0.45, s * 0.62
    # ear (behind head)
    d.ellipse((hx - hr * 1.15, hy - hr * 0.75, hx + hr * 0.15, hy + hr * 0.85), fill=ELE_DARK)
    d.ellipse((hx - hr * 1.0, hy - hr * 0.6, hx + hr * 0.02, hy + hr * 0.7), fill=ELE_EAR)
    d.ellipse((hx - hr * 0.55, hy - hr, hx + hr, hy + hr * 0.95), fill=ELE)
    # trunk: a raised, curling trunk (party trumpet!)
    pts = []
    for k in range(0, 41):
        t = k / 40.0
        pts.append((hx + hr * (0.75 + 0.55 * t), hy + hr * (0.25 - 1.05 * t * t)))
    for i in range(len(pts) - 1):
        wdt = int(hr * (0.42 - 0.22 * i / len(pts)))
        d.line((pts[i], pts[i + 1]), fill=ELE, width=max(2, wdt))
    tx, ty = pts[-1]
    d.ellipse((tx - hr * 0.13, ty - hr * 0.13, tx + hr * 0.13, ty + hr * 0.13), fill=ELE_DARK)
    # party horn coming out of the trunk
    d.polygon([(tx + hr * 0.05, ty - hr * 0.08), (tx + hr * 0.62, ty - hr * 0.42), (tx + hr * 0.7, ty - hr * 0.1)],
              fill=GOLD)
    # eye + blush + smile
    ex, ey = hx + hr * 0.35, hy - hr * 0.15
    d.ellipse((ex - hr * 0.11, ey - hr * 0.15, ex + hr * 0.11, ey + hr * 0.15), fill=(40, 40, 60))
    d.ellipse((ex - hr * 0.03, ey - hr * 0.1, ex + hr * 0.04, ey - hr * 0.02), fill=WHITE)
    d.ellipse((hx + hr * 0.15, hy + hr * 0.2, hx + hr * 0.45, hy + hr * 0.38), fill=(255, 150, 175))
    d.arc((hx + hr * 0.3, hy + hr * 0.2, hx + hr * 0.75, hy + hr * 0.62), 60, 150, fill=(70, 60, 90),
          width=max(1, int(hr * 0.05)))
    # party hat
    top = (hx + hr * 0.05, hy - hr * 1.95)
    base_l, base_r = (hx - hr * 0.42, hy - hr * 0.72), (hx + hr * 0.5, hy - hr * 0.92)
    d.polygon([top, base_l, base_r], fill=RED)
    for k in (0.35, 0.65):
        a = (top[0] + (base_l[0] - top[0]) * k, top[1] + (base_l[1] - top[1]) * k)
        b = (top[0] + (base_r[0] - top[0]) * k, top[1] + (base_r[1] - top[1]) * k)
        d.line((a, b), fill=GOLD, width=max(2, int(hr * 0.1)))
    d.ellipse((top[0] - hr * 0.16, top[1] - hr * 0.16, top[0] + hr * 0.16, top[1] + hr * 0.16), fill=GOLD)


def text_centered(d, cx, y, s, f, fill, shadow=(30, 10, 40)):
    w = d.textlength(s, font=f)
    off = max(2, f.size // 18)
    d.text((cx - w / 2 + off, y + off), s, font=f, fill=shadow)
    d.text((cx - w / 2, y), s, font=f, fill=fill)


def wizard_large(path, W=410, H=785):
    w, h = W * SS, H * SS
    rng = random.Random(7)
    img = gradient(w, h, (24, 22, 72), (150, 32, 92))
    d = ImageDraw.Draw(img)
    # soft spotlight behind the elephant
    spot = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    ImageDraw.Draw(spot).ellipse((-w * 0.2, h * 0.38, w * 1.2, h * 0.95), fill=(255, 190, 120, 70))
    spot = spot.filter(ImageFilter.GaussianBlur(40 * SS))
    img.paste(spot, (0, 0), spot)
    # stars in the sky
    for _ in range(70):
        x, y = rng.uniform(0, w), rng.uniform(0, h * 0.45)
        r = rng.uniform(0.6, 1.8) * SS
        d.ellipse((x - r, y - r, x + r, y + r), fill=(255, 255, 230))
    string_lights(img, w, 18 * SS, 46 * SS, SS, rng)
    # balloons
    balloon(img, w * 0.17, h * 0.30, 34 * SS, RED)
    balloon(img, w * 0.82, h * 0.25, 30 * SS, CYAN)
    balloon(img, w * 0.66, h * 0.36, 24 * SS, GOLD)
    d = ImageDraw.Draw(img)
    confetti(d, rng, w, h, 170, SS)
    # title
    text_centered(d, w / 2, h * 0.115, "派對大象", font(64 * SS), WHITE)
    text_centered(d, w / 2, h * 0.215, "Party Elephant", font(32 * SS, cjk=False), GOLD)
    # floor
    d.ellipse((-w * 0.1, h * 0.86, w * 1.1, h * 1.12), fill=(92, 22, 66))
    elephant(img, w * 0.40, h * 0.69, 92 * SS)
    gift(img, w * 0.70, h * 0.77, 62 * SS, GREEN, RED)
    gift(img, w * 0.06, h * 0.82, 46 * SS, PURPLE, GOLD)
    d = ImageDraw.Draw(img)
    confetti(d, rng, w, h, 40, SS, (0.85, 1.0))
    img = img.resize((W, H), Image.LANCZOS)
    img.save(path)


def badge(n, with_bg=True):
    """Square badge: party-hat elephant head on a round festive background (used for small image and icon)."""
    s = n * SS
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    if with_bg:
        circle = gradient(s, s, (230, 57, 70), (155, 32, 110)).convert("RGBA")
        mask = Image.new("L", (s, s), 0)
        ImageDraw.Draw(mask).ellipse((s * 0.02, s * 0.02, s * 0.98, s * 0.98), fill=255)
        img.paste(circle, (0, 0), mask)
        rng = random.Random(3)
        dd = ImageDraw.Draw(img)
        for _ in range(14):
            a, rr = rng.uniform(0, 2 * math.pi), rng.uniform(0.25, 0.43) * s
            x, y = s / 2 + rr * math.cos(a), s / 2 + rr * math.sin(a)
            r = s * 0.018
            dd.ellipse((x - r, y - r, x + r, y + r), fill=rng.choice([GOLD, WHITE, CYAN, GREEN]))
    # elephant head, front view
    cx, cy, r = s * 0.5, s * 0.56, s * 0.24
    d.ellipse((cx - r * 1.95, cy - r * 0.95, cx - r * 0.35, cy + r * 0.85), fill=ELE_DARK)
    d.ellipse((cx + r * 0.35, cy - r * 0.95, cx + r * 1.95, cy + r * 0.85), fill=ELE_DARK)
    d.ellipse((cx - r * 1.75, cy - r * 0.78, cx - r * 0.5, cy + r * 0.68), fill=ELE_EAR)
    d.ellipse((cx + r * 0.5, cy - r * 0.78, cx + r * 1.75, cy + r * 0.68), fill=ELE_EAR)
    d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=ELE)
    d.rounded_rectangle((cx - r * 0.24, cy + r * 0.2, cx + r * 0.24, cy + r * 1.55), radius=r * 0.24, fill=ELE)
    d.ellipse((cx - r * 0.5, cy - r * 0.3, cx - r * 0.24, cy + r * 0.02), fill=(40, 40, 60))
    d.ellipse((cx + r * 0.24, cy - r * 0.3, cx + r * 0.5, cy + r * 0.02), fill=(40, 40, 60))
    d.ellipse((cx - r * 0.8, cy + r * 0.12, cx - r * 0.45, cy + r * 0.34), fill=(255, 150, 175))
    d.ellipse((cx + r * 0.45, cy + r * 0.12, cx + r * 0.8, cy + r * 0.34), fill=(255, 150, 175))
    top = (cx + r * 0.1, cy - r * 2.05)
    d.polygon([top, (cx - r * 0.55, cy - r * 0.82), (cx + r * 0.6, cy - r * 0.8)], fill=GOLD)
    d.line(((cx - r * 0.33, cy - r * 1.22), (cx + r * 0.41, cy - r * 1.2)), fill=RED, width=max(2, int(r * 0.14)))
    d.ellipse((top[0] - r * 0.17, top[1] - r * 0.17, top[0] + r * 0.17, top[1] + r * 0.17), fill=RED)
    return img.resize((n, n), Image.LANCZOS)


def wizard_small(path, n=160):
    bg = Image.new("RGBA", (n, n), (255, 255, 255, 255))
    bg.alpha_composite(badge(n))
    bg.convert("RGB").save(path)


def placeholder_icon(path):
    big = badge(256)
    big.save(path, sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128),
                          (256, 256)])


if __name__ == "__main__":
    wizard_large(os.path.join(OUT, "wizard-large.bmp"))
    wizard_small(os.path.join(OUT, "wizard-small.bmp"))
    placeholder_icon(os.path.join(OUT, "placeholder.ico"))
    print("ok", OUT)
