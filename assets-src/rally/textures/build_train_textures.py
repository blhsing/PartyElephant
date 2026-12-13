"""Builds the Jingle Pop holiday train's texture sets into assets-src/rally/textures/real/ (train_paint, train_metal, train_planks).

Plain CPython with numpy + Pillow (no Blender needed):
  uv run --no-project --with pillow --with numpy python assets-src/rally/textures/build_train_textures.py <downloads root>
<downloads root> holds the raw CC0 ambientCG 1K-JPG sets (kept outside the repo, see textures/LICENSES.md):
  PaintedMetal004/ (worn, scratched red paint), Metal027/ (dark rough iron), Planks037A/ (old weathered planks; also in .local/tex_pop_dl)
Outputs, 1024 px: <name>_d.jpg (albedo), <name>_n.jpg (OpenGL normal), <name>_orm.jpg (R occlusion, G roughness, B metal).
  train_paint   greyscale paint with the photo's scratches, chips and wear (paint ~0.82, bare chips darker), tinted per material in
                Blender (crimson, pine green, cream, black): every paint colour shares ONE texture set, so the game merges them into one surface
  train_metal   greyscale iron (normalised to ~0.75), tinted dark for iron and gold for brass; metal = 1
  train_planks  the weathered plank photo as is (gondola sides and floors, cab floor)
"""
import os, sys
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "real")
SRC = [os.path.abspath(a) for a in sys.argv[1:]] or [r"C:\source\PartyElephant\.local\tex_train", r"C:\source\PartyElephant\.local\tex_pop_dl"]
RES = 1024
os.makedirs(OUT, exist_ok=True)


def find(cid, kind):
    for root in SRC:
        p = os.path.join(root, cid, "%s_1K-JPG_%s.jpg" % (cid, kind))
        if os.path.exists(p):
            return p
    return None


def load(p, mode="RGB"):
    im = Image.open(p).convert(mode)
    if im.size != (RES, RES):
        im = im.resize((RES, RES), Image.LANCZOS)
    return np.asarray(im, dtype=np.float32) / 255.0


def save(a, name):
    a = np.clip(a * 255 + .5, 0, 255).astype(np.uint8)
    Image.fromarray(a).convert('RGB').save(os.path.join(OUT, name), quality=92)
    print("wrote", name)


def normal_strength(n, k):
    v = n * 2 - 1
    v[..., :2] *= k
    v /= np.linalg.norm(v, axis=-1, keepdims=True) + 1e-6
    return v * .5 + .5


def lum(c):
    return c @ np.array([.2126, .7152, .0722], np.float32)


def paint():
    cid = "PaintedMetal004"
    col = load(find(cid, "Color"))
    mx, mn = col.max(-1), col.min(-1)
    sat = (mx - mn) / np.maximum(mx, 1e-3)
    paintmask = np.clip((sat - .25) / .35, 0, 1)                      # 1 = paint, 0 = bare chip / scratch
    v = mx
    shade = .82 + .18 * (v - v.mean()) / max(v.std() * 4, 1e-3)       # subtle mottling of the paint itself
    chip = .62 + .12 * lum(col)                                       # bare metal / primer: a little darker under the tint
    d = paintmask * shade + (1 - paintmask) * chip
    d = np.repeat(np.clip(d, 0, 1)[..., None], 3, -1)
    save(d, "train_paint_d.jpg")
    save(normal_strength(load(find(cid, "NormalGL")), 1.0), "train_paint_n.jpg")
    r = load(find(cid, "Roughness"), "L")
    rr = .22 + .55 * r                                                # glossy enamel, rough chips
    met = (1 - paintmask) * .25
    save(np.stack([np.ones_like(rr), rr, met], -1), "train_paint_orm.jpg")


def metal():
    cid = "Metal027"
    col = load(find(cid, "Color"))
    l = lum(col)
    d = np.clip(.75 * l / max(np.percentile(l, 60), 1e-3), 0, 1)
    save(np.repeat(d[..., None], 3, -1), "train_metal_d.jpg")
    save(normal_strength(load(find(cid, "NormalGL")), 1.0), "train_metal_n.jpg")
    r = load(find(cid, "Roughness"), "L")
    rr = .28 + .45 * (r - r.min()) / max(r.max() - r.min(), 1e-3)
    save(np.stack([np.ones_like(rr), rr, np.ones_like(rr)], -1), "train_metal_orm.jpg")


def planks():
    cid = "Planks037A"
    col = load(find(cid, "Color"))
    save(np.clip(col * 1.35, 0, 1), "train_planks_d.jpg")              # the scan is dark; lift it a little toward weathered pine
    save(normal_strength(load(find(cid, "NormalGL")), 1.2), "train_planks_n.jpg")
    aop = find(cid, "AmbientOcclusion")
    ao = load(aop, "L") if aop else np.ones((RES, RES), np.float32)
    r = load(find(cid, "Roughness"), "L")
    save(np.stack([ao, .55 + .4 * r, np.zeros_like(r)], -1), "train_planks_orm.jpg")


paint(); metal(); planks()
