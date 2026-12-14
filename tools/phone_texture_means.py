# The flat colours of the phones' "Low" graphics (web/play/js/glb.js `flat`, docs/PHONE_MODELS.md): every shared CC0 model texture in
# game/assets/minigames/rally/textures/lib/ reduced to its mean, so the karts and props can be drawn untextured in about the same colours.
#   *_d_*  (base colour, sRGB): mean linear RGBA (alpha-weighted RGB for cut-out cards)
#   *_orm_* (occlusion, roughness, metallic): mean of each channel
#   *_n_*  (normal maps): left out (the Low tier drops normal mapping)
# Writes textures/flat_colors.json ({ "<file>": [r, g, b, a] | [ao, rough, metal] }). Re-run after textures/lib changes.
#   "C:\Program Files\Blender Foundation\Blender 5.2\5.2\python\bin\python.exe" -I tools\phone_texture_means.py
# Pillow: C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs (the cp313 build, as assets-src/characters/post.py uses).
import json, os, sys
sys.path.append(r'C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs')
from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..'))
LIB = os.path.join(ROOT, 'game', 'assets', 'minigames', 'rally', 'textures', 'lib')
OUT = os.path.join(ROOT, 'game', 'assets', 'minigames', 'rally', 'textures', 'flat_colors.json')


def lin(c):
    c /= 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def main():
    out = {}
    for f in sorted(os.listdir(LIB)):
        ext = f.rsplit('.', 1)[-1].lower()
        if ext not in ('jpg', 'png', 'webp') or '_n_' in f:
            continue
        img = Image.open(os.path.join(LIB, f)).convert('RGBA').resize((64, 64), Image.BOX)
        px = list(img.get_flattened_data() if hasattr(img, 'get_flattened_data') else img.getdata())
        if '_orm_' in f:
            n = len(px)
            out[f] = [round(sum(p[k] for p in px) / n / 255.0, 3) for k in range(3)]
            continue
        # base colour (and anything else, e.g. the alpha cards): linear, alpha-weighted
        wa = sum(p[3] for p in px) or 1
        rgb = [sum(lin(float(p[k])) * p[3] for p in px) / wa for k in range(3)]
        out[f] = [round(v, 3) for v in rgb] + [round(wa / len(px) / 255.0, 3)]
    with open(OUT, 'w', newline='\n') as fh:
        json.dump(out, fh, separators=(',', ':'), sort_keys=True)
        fh.write('\n')
    print('texture means: %d -> %s (%d bytes)' % (len(out), OUT, os.path.getsize(OUT)))


main()
