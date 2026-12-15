# Writes the phone's copies of Jingle Rally's ground surfaces (the TV's CC0 ambientCG sets, game/assets/minigames/rally/textures/LICENSES.md):
# one vertical strip per map with the 11 layers stacked top to bottom (the layout WebGL2 texImage3D reads as a texture array), in the TV's layer order
#   0 snow, 1 packed snow, 2 ice, 3 planks, 4 cobbles, 5 steel plate, 6 gingerbread, 7 asphalt (surf_*.webp, 4 x 2 slices of 1024 px)
#   8 rock (rock_*.jpg), 9 dirt, 10 gravel (trail_*.webp, 2 x 1 slices)
# Output in game/assets/minigames/rally/phone/: surf_albedo_256.jpg (Standard), surf_albedo_512.jpg and surf_normal_512.jpg (High), surf_means.json
# (the mean linear colour of each albedo layer: the shader divides by it, so a texture adds detail around the vertex colour as on the TV).
# Run with any Python 3 that has Pillow, e.g. Blender's Python 3.13 with a Pillow folder on PYTHONPATH:
#   $env:PYTHONPATH = "<pillow dir>"; & "C:\Program Files\Blender Foundation\Blender 5.2\5.2\python\bin\python.exe" tools\phone_surface_textures.py
import json
import os
import sys
from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..'))
TEX = os.path.join(ROOT, 'game', 'assets', 'minigames', 'rally', 'textures')
OUT = os.path.join(ROOT, 'game', 'assets', 'minigames', 'rally', 'phone')
NAMES = ['snow', 'packed', 'ice', 'planks', 'cobbles', 'steel', 'gingerbread', 'asphalt', 'rock', 'dirt', 'gravel']


def layers(kind):
    """The 11 layers of one map ('albedo' or 'normal') at full size."""
    surf = Image.open(os.path.join(TEX, f'surf_{kind}.webp')).convert('RGB')
    s = surf.width // 4
    out = [surf.crop(((i % 4) * s, (i // 4) * s, (i % 4 + 1) * s, (i // 4 + 1) * s)) for i in range(8)]
    out.append(Image.open(os.path.join(TEX, 'rock_d.jpg' if kind == 'albedo' else 'rock_n.jpg')).convert('RGB'))
    trail = Image.open(os.path.join(TEX, f'trail_{kind}.webp')).convert('RGB')
    t = trail.height
    out += [trail.crop((i * t, 0, (i + 1) * t, t)) for i in range(2)]
    return out


def strip(imgs, size):
    st = Image.new('RGB', (size, size * len(imgs)))
    for i, im in enumerate(imgs):
        st.paste(im.resize((size, size), Image.LANCZOS), (0, i * size))
    return st


def lin(c):
    c /= 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def main():
    os.makedirs(OUT, exist_ok=True)
    alb = layers('albedo')
    nrm = layers('normal')
    sizes = {}
    for size, q in ((256, 82), (512, 84)):
        p = os.path.join(OUT, f'surf_albedo_{size}.jpg')
        strip(alb, size).save(p, quality=q, optimize=True, progressive=False)
        sizes[os.path.basename(p)] = os.path.getsize(p)
    p = os.path.join(OUT, 'surf_normal_512.jpg')
    strip(nrm, 512).save(p, quality=88, optimize=True)
    sizes[os.path.basename(p)] = os.path.getsize(p)
    means = []
    for im in alb:
        small = im.resize((64, 64), Image.BOX)
        b = small.tobytes()
        n = len(b) // 3
        means.append([round(sum(lin(float(b[i * 3 + k])) for i in range(n)) / n, 4) for k in range(3)])
    with open(os.path.join(OUT, 'surf_means.json'), 'w') as f:
        json.dump({'layers': NAMES, 'means': means}, f, indent=1)
    for k, v in sizes.items():
        print(f'{k}: {v // 1024} KB')


if __name__ == '__main__':
    sys.exit(main())
