"""Glitter glint flipbook for Santa's sparkle trail (game/assets/minigames/fx/glitter.png, 8 x 8 frames of 128 px).

A physically styled specular glint, computed (no painting, no AI): a flake catches the light for a moment, so each frame is a tight Airy-like
core with a soft halo, four long diffraction spikes from the camera's aperture blades plus two faint ones, and a slight dispersion fringe
(red outside, blue inside) on the halo. Over the life the flake flashes on fast, twinkles as it tumbles (seeded flicker) and dies out.
Stored like the fire sheets: glow on black, opaque RGB (the kart_fx fire shader turns luminance into coverage and HDR emission).

Run with any Python that has numpy and Pillow:  python -I build_glitter.py <out.png>
"""
import sys
import numpy as np
from PIL import Image

N, CELL = 8, 128
out = sys.argv[1] if len(sys.argv) > 1 else "glitter.png"
rng = np.random.default_rng(5)
yy, xx = np.mgrid[0:CELL, 0:CELL].astype(np.float32)
c = (CELL - 1) / 2
dx, dy = (xx - c) / c, (yy - c) / c
r = np.sqrt(dx * dx + dy * dy)
ang = np.arctan2(dy, dx)


def spikes(rot, n, width, length):
    """n-fold diffraction spikes: thin along each arm, falling off with distance."""
    a = (ang - rot) % (2 * np.pi / n) - np.pi / n
    across = np.abs(np.sin(a)) * r
    return np.exp(-(across / width) ** 2) * np.exp(-r / length)


def frame(t, k):
    # brightness over life: fast flash, tumbling twinkle, fade
    env = min(1.0, t / .08) * (1 - t) ** 1.3
    flick = .55 + .45 * np.sin(t * 38 + k * .7) ** 2 * (.6 + .4 * rng.random())
    b = env * (1.6 if t < .14 else flick)
    rot = .35 * t + .05 * np.sin(t * 20)
    core = np.exp(-(r / .045) ** 2) * 1.0
    ring = np.exp(-((r - .085) / .03) ** 2) * .12                    # first Airy ring
    halo = np.exp(-(r / .22) ** 2) * .22
    sp = spikes(rot, 4, .012 + .004 * b, .55) * 1.1 + spikes(rot + np.pi / 4, 4, .008, .3) * .35
    lum = (core + ring + halo + sp * min(1.0, b)) * b
    # dispersion: the halo edge leans red, the inner halo blue; spikes stay white
    rgb = np.stack([lum * (1 + .18 * np.clip((r - .12) / .2, 0, 1)), lum, lum * (1 + .18 * np.clip((.16 - r) / .16, 0, 1))], -1)
    edge = np.clip((1 - r) / .12, 0, 1)                                # no hard square at the cell border
    return np.clip(rgb * edge[..., None], 0, 1)


sheet = np.zeros((N * CELL, N * CELL, 3), np.float32)
for k in range(N * N):
    t = k / (N * N - 1)
    f = frame(t, k)
    gy, gx = divmod(k, N)
    sheet[gy * CELL:(gy + 1) * CELL, gx * CELL:(gx + 1) * CELL] = f
srgb = np.where(sheet <= .0031308, sheet * 12.92, 1.055 * sheet ** (1 / 2.4) - .055)
Image.fromarray((np.clip(srgb, 0, 1) * 255 + .5).astype(np.uint8), 'RGB').save(out)
print("GLITTER", out)
