"""Review helper (Pillow, run with Blender's python through the wrapper, or any python with Pillow):
builds a phone-scale silhouette / colour line-up of the six cars from the preview renders.

    blender -b --factory-startup --python rally_lineup.py -- [previews_dir]

Output: <previews_dir>/cars_lineup.png  (rows: side view, top view; columns: the six cars; each also as a 64 px
silhouette strip, which is roughly how big a kart is on a phone).
"""
import os, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.append(r"C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs")
from PIL import Image, ImageDraw

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
prev = os.path.abspath(argv[0]) if argv else os.path.abspath(os.path.join(HERE, '..', '..', '.local', 'astra', 'rally_previews'))
CARS = ['dasher', 'gingersnap', 'snowplow', 'comet_sled', 'windup', 'big_stocking']
BG = (205, 212, 230)


def crop(im):
    px = im.convert('RGB')
    bg = px.getpixel((2, 2))
    mask = Image.eval(Image.new('L', px.size), lambda v: 0)
    data = px.load(); m = mask.load()
    for y in range(px.size[1]):
        for x in range(px.size[0]):
            p = data[x, y]
            if sum(abs(p[i] - bg[i]) for i in range(3)) > 24:
                m[x, y] = 255
    bb = mask.getbbox()
    return (px.crop(bb), mask.crop(bb)) if bb else (px, mask)


def fit(im, w, h):
    s = min(w / im.size[0], h / im.size[1])
    return im.resize((max(1, int(im.size[0] * s)), max(1, int(im.size[1] * s))), Image.LANCZOS)


cell = 220
out = Image.new('RGB', (cell * 6, cell * 4), BG)
dr = ImageDraw.Draw(out)
for i, c in enumerate(CARS):
    for row, view in enumerate(['side', 'top']):
        f = os.path.join(prev, f'car_{c}_{view}.png')
        if not os.path.exists(f):
            continue
        col, mask = crop(Image.open(f))
        # same scale for all cars would hide small ones; use a common scale from the 2.4 m footprint: 1 px per 1 cm * 0.09
        big = fit(col, cell - 20, cell - 40)
        out.paste(big, (i * cell + 10, row * cell + 30))
        # phone-scale silhouette: 64 px wide, flat plum
        sm = fit(mask, 64, 64)
        sil = Image.new('RGB', sm.size, (58, 35, 72))
        out.paste(sil, (i * cell + 10, (2 + row) * cell + 30), sm)
        smc = fit(col, 64, 64)
        out.paste(smc, (i * cell + 100, (2 + row) * cell + 30))
    dr.text((i * cell + 8, 8), c, fill=(58, 35, 72))
out.save(os.path.join(prev, 'cars_lineup.png'))
print('lineup written')
