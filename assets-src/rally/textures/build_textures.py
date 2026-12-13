"""Builds the shared texture library for the rally assets from CC0 ambientCG photo/PBR sets (see LICENSES.md).

Run through the throttled wrapper:
  tools\\run_blender.ps1 -A -b --factory-startup --python assets-src\\rally\\textures\\build_textures.py -- <download dir>
Output: assets-src/rally/textures/<res>/<class>_d.jpg (greyscale DETAIL albedo, the material colour multiplies it, so the palette colours and the
player tint still work), <class>_n.jpg (tangent-space normal, OpenGL / glTF convention), <class>_orm.jpg (R ambient occlusion, G roughness remapped
to the class range, B metallic). Classes are chosen per material in rally_texture.py.
"""
import sys, os
import numpy as np
sys.path.append(r"C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs")
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.abspath(sys.argv[sys.argv.index('--') + 1])
# class: (ambientCG id, rough lo, rough hi, metal 0/1/'src', detail contrast, normal strength 0..1, extra ambient occlusion weight)
CLASSES = {
    "snow": ("Snow015", .78, .92, 0, .12, .18, .0),
    "brick": ("Bricks105", .70, .92, 0, .75, 1.0, .5),
    "wood": ("WoodFloor043", .45, .80, 0, .75, .9, .3),
    "fabric": ("Fabric085", .82, 1.0, 0, .75, 1.0, .3),
    "felt": ("Fabric034", .85, 1.0, 0, .70, .9, .0),
    "knit": ("Carpet016", .85, 1.0, 0, .75, 1.0, .3),
    "leather": ("Leather037", .32, .60, 0, .70, .9, .0),
    "metal": ("Metal051A", .22, .50, 1, .60, .5, .0),
    "rust": ("Metal064", .45, .85, 'src', .85, 1.0, .0),
    "paint": ("PaintedMetal016", .24, .46, 0, .22, .15, .0),
    "rubber": ("Rubber004", .70, .92, 0, .70, 1.0, .0),
    "paper": ("Paper006", .55, .80, 0, .60, .7, .0),
    "cardboard": ("Cardboard002", .75, .95, 0, .70, 1.0, .0),
    "ice": ("Ice002", .12, .35, 0, .30, .4, .0),
    "plaster": ("PaintedPlaster017", .55, .78, 0, .50, .6, .0),
    "ginger": ("Plaster007", .70, .92, 0, .70, 1.0, .3),
    "bark": ("Bark016", .85, 1.0, 0, .80, 1.0, .5),
    "stone": ("Concrete034", .75, .95, 0, .65, 1.0, .0),
    "plate": ("DiamondPlate009", .30, .60, 1, .65, 1.0, .5),
    "wicker": ("Wicker013", .75, .95, 0, .75, 1.0, .4),
}


def load(cid, kind):
    for suf in (kind,):
        p = os.path.join(SRC, cid, "%s_1K-JPG_%s.jpg" % (cid, suf))
        if os.path.exists(p):
            return np.asarray(Image.open(p).convert("RGB"), dtype=np.float32) / 255.0
    return None


def main():
    for res in (1024, 512):
        os.makedirs(os.path.join(HERE, str(res)), exist_ok=True)
    for name, (cid, rlo, rhi, metal, contrast, nstr, ao_w) in CLASSES.items():
        col, nor, rough = load(cid, "Color"), load(cid, "NormalGL"), load(cid, "Roughness")
        ao, met = load(cid, "AmbientOcclusion"), load(cid, "Metalness")
        lum = col @ np.array([.2126, .7152, .0722], np.float32)
        hi = np.percentile(lum, 96)
        d = np.clip(lum / max(hi, 1e-3), 0, 1)
        d = 1 - contrast * (1 - d)
        if ao is not None and ao_w > 0:
            d = d * (1 - ao_w * (1 - ao[..., 0]) * .6)
        d = np.clip(d, 0, 1)
        n = nor.copy()
        n[..., :2] = .5 + (n[..., :2] - .5) * nstr
        r = rough[..., 0]
        r = (r - r.min()) / max(r.max() - r.min(), 1e-3)
        g = rlo + (rhi - rlo) * r
        if metal == 'src':
            b = (met[..., 0] > .5).astype(np.float32) if met is not None else np.zeros_like(g)
        else:
            b = np.full_like(g, float(metal))
        a = ao[..., 0] if ao is not None else np.ones_like(g)
        orm = np.stack([a, g, b], -1)
        for res in (1024, 512):
            def save(arr, suffix, grey=False):
                im = Image.fromarray((np.clip(arr, 0, 1) * 255 + .5).astype(np.uint8))
                if im.size[0] != res:
                    im = im.resize((res, res), Image.LANCZOS)
                im.convert("RGB").save(os.path.join(HERE, str(res), "%s_%s.jpg" % (name, suffix)), quality=88 if suffix != 'n' else 92)
            save(np.stack([d, d, d], -1), "d")
            save(n, "n")
            save(orm, "orm")
        print("class", name, cid)


main()


# ---------------------------------------------------------------- procedural cards and wrapping papers (drawn by script, no AI imagery)
import math, random


def _noise(size, scale, seed):
    rng = np.random.RandomState(seed)
    small = rng.rand(max(2, size // scale), max(2, size // scale)).astype(np.float32)
    im = Image.fromarray((small * 255).astype(np.uint8)).resize((size, size), Image.BICUBIC)
    return np.asarray(im, np.float32) / 255.0


def fir_card(size=1024):
    """Alpha-clipped fir sprig card: a stem along +V (root at v=0 bottom) with two rows of short needles, colour varied, a few snow dabs."""
    from PIL import ImageDraw
    rng = random.Random(7)
    S = size * 2
    im = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    dr = ImageDraw.Draw(im)
    cx = S // 2
    dr.line([(cx, S - 6), (cx, 40)], fill=(70, 48, 30, 255), width=max(4, S // 150))
    n = 70
    for i in range(n):
        t = i / (n - 1)
        y = S - 40 - t * (S - 110)
        L = S * (.46 * (1 - .78 * t) + .03)
        for side in (-1, 1):
            for k in range(2):
                a = math.radians(rng.uniform(50, 72) + 18 * t) if k == 0 else math.radians(rng.uniform(35, 55))
                ln = L * rng.uniform(.8, 1.05) * (1 if k == 0 else .72)
                ex = cx + side * math.sin(a) * ln
                ey = y - math.cos(a) * ln * .55
                g = rng.randint(70, 130)
                col = (rng.randint(18, 36), g, rng.randint(30, 56), 255)
                dr.line([(cx, y), (ex, ey)], fill=(40, 70, 36, 255), width=max(2, S // 330))
                # needles along the twig
                m = 9
                for j in range(1, m + 1):
                    u = j / m
                    px, py = cx + (ex - cx) * u, y + (ey - y) * u
                    nl = S * .045 * (1 - .4 * u) * rng.uniform(.8, 1.2)
                    for ang in (-62, 62, -30, 30):
                        aa = math.atan2(ey - y, ex - cx) + math.radians(ang)
                        tx, ty = px + math.cos(aa) * nl, py + math.sin(aa) * nl
                        dr.line([(px, py), (tx, ty)], fill=col, width=max(2, S // 420))
    im = im.resize((size, size), Image.LANCZOS)
    return im


WRAP = {  # name: (base rgb, pattern rgb, kind)
    "plaid_red": ((178, 24, 40), (240, 232, 214), "plaid"), "plaid_green": ((18, 98, 58), (230, 204, 120), "plaid"),
    "stripe_red": ((196, 28, 44), (248, 242, 232), "stripe"), "stripe_green": ((22, 110, 64), (248, 242, 232), "stripe"),
    "stripe_blue": ((32, 70, 160), (255, 214, 96), "stripe"), "snow_navy": ((26, 44, 112), (240, 246, 255), "snow"),
    "snow_red": ((176, 22, 44), (255, 244, 240), "snow"), "kraft": ((176, 132, 84), (120, 82, 48), "kraft"),
    "foil_gold": ((222, 176, 64), (255, 232, 150), "foil"), "foil_silver": ((190, 198, 212), (245, 248, 255), "foil"),
    "dots_red": ((196, 30, 48), (255, 236, 200), "dots"), "dots_green": ((20, 100, 60), (255, 220, 120), "dots"),
}


def wrap_image(name, size=1024):
    from PIL import ImageDraw
    base, pat, kind = WRAP[name]
    im = Image.new("RGB", (size, size), base)
    dr = ImageDraw.Draw(im, "RGBA")
    P = size // 4
    if kind == "plaid":
        for i in range(4):
            dr.rectangle([i * P + P // 3, 0, i * P + P // 3 + P // 5, size], fill=pat + (150,))
            dr.rectangle([0, i * P + P // 3, size, i * P + P // 3 + P // 5], fill=pat + (150,))
            dr.rectangle([i * P + P // 8, 0, i * P + P // 8 + 6, size], fill=(0, 0, 0, 70))
            dr.rectangle([0, i * P + P // 8, size, i * P + P // 8 + 6], fill=(0, 0, 0, 70))
    elif kind == "stripe":
        for i in range(0, 8):
            dr.rectangle([i * size // 8, 0, i * size // 8 + size // 16, size], fill=pat + (255,))
    elif kind == "snow":
        rng = random.Random(3)
        for _ in range(26):
            x, y, r = rng.randint(0, size), rng.randint(0, size), rng.randint(size // 40, size // 18)
            for dx in (-size, 0, size):
                for dy in (-size, 0, size):
                    for k in range(6):
                        a = k * math.pi / 3
                        dr.line([(x + dx, y + dy), (x + dx + math.cos(a) * r, y + dy + math.sin(a) * r)], fill=pat + (255,), width=max(3, size // 160))
                        bx, by = x + dx + math.cos(a) * r * .6, y + dy + math.sin(a) * r * .6
                        for s in (-1, 1):
                            b = a + s * math.pi / 4
                            dr.line([(bx, by), (bx + math.cos(b) * r * .3, by + math.sin(b) * r * .3)], fill=pat + (255,), width=max(2, size // 220))
    elif kind == "dots":
        for i in range(8):
            for j in range(8):
                ox = (i % 2) * size // 16
                dr.ellipse([i * size // 8 + ox + size // 40, j * size // 8 + size // 40, i * size // 8 + ox + size // 14, j * size // 8 + size // 14], fill=pat + (255,))
    elif kind == "kraft":
        rng = np.random.RandomState(5)
        arr = np.asarray(im, np.float32)
        fib = _noise(size, 3, 1) * .5 + _noise(size, 12, 2) * .5
        arr = arr * (.82 + .3 * fib[..., None])
        im = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8))
    elif kind == "foil":
        arr = np.asarray(im, np.float32)
        crinkle = _noise(size, 20, 4) * .6 + _noise(size, 7, 5) * .4
        arr = arr * (.75 + .5 * crinkle[..., None])
        im = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8))
    return im


def write_cards():
    for res in (1024, 512):
        im = fir_card(res)
        im.save(os.path.join(HERE, str(res), "fir_card.png"))
        for name in WRAP:
            wrap_image(name, res).save(os.path.join(HERE, str(res), "wrap_%s_d.jpg" % name), quality=90)
    # wrapping papers reuse the paper normal/orm (creases, fibres); foil is smoother and metallic-ish
    for res in (1024, 512):
        for name in WRAP:
            for suf in ("n", "orm"):
                src = os.path.join(HERE, str(res), "paper_%s.jpg" % suf)
                im = Image.open(src)
                if suf == "orm" and WRAP[name][2] == "foil":
                    a = np.asarray(im, np.float32)
                    a[..., 1] = 255 * .22
                    a[..., 2] = 255 * .85
                    im = Image.fromarray(a.astype(np.uint8))
                im.save(os.path.join(HERE, str(res), "wrap_%s_%s.jpg" % (name, suf)), quality=90)
    print("cards written")


write_cards()
