# Party Elephant - phone copies of the 3D icons (build_icons.py output, game/assets/ui/icons3d/<set>/<id>.png, 512 px):
#   * every icon of the badge / event / talent / pop / rally sets as a 128 px WebP: web/play/img/icons3d/<set>/<id>.webp
#   * the Dasher fallback of the kart pick (pick/dasher_<paint>.png, 576 x 324): three 4 x 3 sheets of 288 x 162 tiles, one per tone,
#     hue h at column h % 4, row h / 4 (web/play/js/pickkart.js SHEET): web/play/img/pick/dasher_pick_{plain,dots,stripes}.webp
#   * the roster thumbnails (pickmini/<car>_<paint>.png, 384 x 216): one 12 x 3 sheet of 96 x 54 tiles per car: web/play/img/pick/mini_<car>.webp
# Needs Pillow; Blender's bundled Python has none, so run it with a Python 3.13 that has (the build machine's Pillow lives in pylibs):
#   python -I assets-src/ui/icons3d/export_web.py [--pylibs DIR]
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..', '..'))
if '--pylibs' in sys.argv:
    sys.path.insert(0, sys.argv[sys.argv.index('--pylibs') + 1])
from PIL import Image  # noqa: E402

SRC = os.path.join(ROOT, 'game', 'assets', 'ui', 'icons3d')
OUT = os.path.join(ROOT, 'web', 'play', 'img')
SETS = ['badge', 'event', 'talent', 'pop', 'rally']
ICON = 128
TILE = (288, 162)


def save_webp(im, path, quality):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    im.save(path, 'WEBP', quality=quality, method=6, alpha_quality=100, exact=False)


def premul_resize(im, size):
    """Resize in premultiplied alpha, so the transparent edges do not pick up the black of the empty pixels."""
    im = im.convert('RGBa').resize(size, Image.LANCZOS)
    return im.convert('RGBA')


def icons():
    n = 0
    for s in SETS:
        d = os.path.join(SRC, s)
        if not os.path.isdir(d):
            continue
        for f in sorted(os.listdir(d)):
            if not f.endswith('.png'):
                continue
            im = Image.open(os.path.join(d, f))
            save_webp(premul_resize(im, (ICON, ICON)), os.path.join(OUT, 'icons3d', s, f[:-4] + '.webp'), 86)
            n += 1
    return n


MINI = (96, 54)
CARS = ['dasher', 'gingersnap', 'snowplow', 'cometsled', 'windup', 'bigstocking']


def minis():
    """The roster thumbnails (pickmini set): per car one 12 x 3 sheet of 96 x 54 tiles, column = hue, row = tone (pickkart.js MINI)."""
    made = []
    for car in CARS:
        sheet = Image.new('RGBA', (MINI[0] * 12, MINI[1] * 3), (0, 0, 0, 0))
        for p in range(36):
            f = os.path.join(SRC, 'pickmini', f'{car}_{p}.png')
            if not os.path.exists(f):
                raise SystemExit('missing ' + f)
            sheet.paste(premul_resize(Image.open(f), MINI), ((p % 12) * MINI[0], (p // 12) * MINI[1]))
        path = os.path.join(OUT, 'pick', f'mini_{car}.webp')
        save_webp(sheet, path, 86)
        made.append((path, os.path.getsize(path)))
    return made


def sheets():
    made = []
    for tone, name in enumerate(['plain', 'dots', 'stripes']):
        sheet = Image.new('RGBA', (TILE[0] * 4, TILE[1] * 3), (0, 0, 0, 0))
        for hue in range(12):
            f = os.path.join(SRC, 'pick', f'dasher_{tone * 12 + hue}.png')
            if not os.path.exists(f):
                raise SystemExit('missing ' + f)
            sheet.paste(premul_resize(Image.open(f), TILE), ((hue % 4) * TILE[0], (hue // 4) * TILE[1]))
        p = os.path.join(OUT, 'pick', f'dasher_pick_{name}.webp')
        save_webp(sheet, p, 88)
        made.append((p, os.path.getsize(p)))
    return made


if __name__ == '__main__':
    print('icons:', icons())
    for p, b in sheets():
        print(p, b // 1024, 'KB')
    for p, b in minis():
        print(p, b // 1024, 'KB')
