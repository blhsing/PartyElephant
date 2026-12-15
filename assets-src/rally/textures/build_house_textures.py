"""Texture sets of the Gingerbread Hill house (Jingle Pop): CC0 ambientCG photo scans repacked to the library's _d / _n / _orm form.

  house_cookie   baked dough crust: a crop of the 3DBread011 scan (the plain crust of the left loaf, no flour), made seamless
                 (offset half and blended over a soft cross), shifted toward gingerbread brown
  house_icing    royal icing: Plaster007, lifted toward a warm sugar white, its fine pits kept in the normal map
  house_candy    peppermint: Candy001 (red and white twisted stripes), as scanned

Run with Blender's Python (numpy) and Pillow (pylibs):
  "C:\\Program Files\\Blender Foundation\\Blender 5.2\\5.2\\python\\bin\\python.exe" -I assets-src\\rally\\textures\\build_house_textures.py <extracted ambientCG root>
The root holds one folder per set as unzipped (3DBread011_HQ-2K-JPG, Plaster007_1K-JPG, Candy001_1K-JPG). Writes textures\\real\\house_*_{d,n,orm}.jpg (1024 px).
"""
import os
import sys

sys.path.append(r'C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs')
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, 'real')
SIZE = 1024


def load(path, mode='RGB'):
    return np.asarray(Image.open(path).convert(mode), dtype=np.float32) / 255.0


def save(a, name):
    a = np.clip(a, 0, 1)
    if a.ndim == 2:
        a = np.stack([a] * 3, -1)
    Image.fromarray((a * 255 + 0.5).astype(np.uint8)).save(os.path.join(OUT, name), quality=92)
    print('wrote', name)


def resize(a, n=SIZE):
    img = Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8))
    return np.asarray(img.resize((n, n), Image.LANCZOS), dtype=np.float32) / 255.0


def seamless(a):
    """Blend the image with itself shifted by half, weighted by a soft cross, so the borders match."""
    h, w = a.shape[:2]
    s = np.roll(np.roll(a, h // 2, 0), w // 2, 1)
    y = np.abs(np.linspace(-1, 1, h))[:, None]
    x = np.abs(np.linspace(-1, 1, w))[None, :]
    m = np.clip(np.maximum(x, y) * 1.6 - 0.6, 0, 1) ** 1.5      # 1 near the borders: take the shifted copy there
    if a.ndim == 3:
        m = m[..., None]
    return a * (1 - m) + s * m


def lin2srgb(c):
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(np.clip(c, 0, None), 1 / 2.4) - 0.055)


def srgb2lin(c):
    return np.where(c <= 0.04045, c / 12.92, np.power((c + 0.055) / 1.055, 2.4))


def renorm(n):
    v = n * 2 - 1
    v[..., 2] = np.clip(v[..., 2], 0.2, None)
    v /= np.linalg.norm(v, axis=-1, keepdims=True)
    return v * 0.5 + 0.5


def cookie(root):
    d = os.path.join(root, '3DBread011_HQ-2K-JPG')
    col, nrm, ao = (load(os.path.join(d, f'3DBread011_HQ-2K-JPG_{k}.jpg')) for k in ('Color', 'NormalGL', 'AmbientOcclusion'))
    x0, y0, s = 600, 1080, 360            # plain crust of the left loaf (2048 px atlas), clear of flour and of the atlas gutters
    crop = lambda a: a[y0:y0 + s, x0:x0 + s]
    c, n, o = crop(col), crop(nrm), crop(ao)[..., 0]
    # gingerbread: deeper and warmer than the bread crust, the scan's light/dark variation kept
    lc = srgb2lin(c)
    lum = (lc * [0.2126, 0.7152, 0.0722]).sum(-1, keepdims=True)
    lum = lum / max(lum.mean(), 1e-4)
    target = srgb2lin(np.array([0.50, 0.28, 0.13]))                 # sRGB #80472 1: baked gingerbread
    g = target * np.clip(lum, 0.35, 2.0) ** 1.15
    g = lin2srgb(g * 0.85 + lc * 0.15 * target / max(lc.mean(), 1e-4))
    save(resize(seamless(g)), 'house_cookie_d.jpg')
    save(renorm(resize(seamless(n))), 'house_cookie_n.jpg')
    rough = 0.72 + 0.12 * (1 - o)                                   # crevices drier and rougher, the crust a little glazed
    save(resize(seamless(np.stack([o, rough, np.zeros_like(o)], -1))), 'house_cookie_orm.jpg')


def icing(root):
    d = os.path.join(root, 'Plaster007_1K-JPG')
    col, nrm, ao, rg = (load(os.path.join(d, f'Plaster007_1K-JPG_{k}.jpg')) for k in ('Color', 'NormalGL', 'AmbientOcclusion', 'Roughness'))
    lum = (col * [0.2126, 0.7152, 0.0722]).sum(-1, keepdims=True)
    lum = lum / max(lum.mean(), 1e-4)
    sugar = np.array([0.965, 0.945, 0.915])                         # warm royal-icing white
    save(resize(np.clip(sugar * (0.9 + 0.1 * lum), 0, 1)), 'house_icing_d.jpg')
    # softer relief than the plaster: icing is smooth with fine pits
    n = nrm * 2 - 1
    n[..., :2] *= 0.55
    save(renorm(resize(n * 0.5 + 0.5)), 'house_icing_n.jpg')
    r = 0.42 + 0.25 * (rg[..., 0] - rg[..., 0].mean())
    save(resize(np.stack([ao[..., 0] * 0.4 + 0.6, r, np.zeros_like(r)], -1)), 'house_icing_orm.jpg')


def candy(root):
    d = os.path.join(root, 'Candy001_1K-JPG')
    col, nrm, rg = (load(os.path.join(d, f'Candy001_1K-JPG_{k}.jpg')) for k in ('Color', 'NormalGL', 'Roughness'))
    save(resize(col), 'house_candy_d.jpg')
    save(renorm(resize(nrm)), 'house_candy_n.jpg')
    r = np.clip(rg[..., 0] * 0.6 + 0.08, 0.08, 0.6)                 # hard boiled sugar: glossy
    save(resize(np.stack([np.ones_like(r), r, np.zeros_like(r)], -1)), 'house_candy_orm.jpg')


if __name__ == '__main__':
    root = sys.argv[1]
    os.makedirs(OUT, exist_ok=True)
    cookie(root)
    icing(root)
    candy(root)
