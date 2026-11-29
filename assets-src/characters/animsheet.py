# python animsheet.py <id> <out.png> [base|gest]   - rows = clips, 4 frames each (from _build/anim, rendered by
# build.ps1 ... anims [gest])
import sys, os, importlib.util
sys.path.append(r'C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs')
from PIL import Image, ImageDraw, ImageFont
here = os.path.dirname(os.path.abspath(__file__))
id_, out = sys.argv[1], sys.argv[2]
which = sys.argv[3] if len(sys.argv) > 3 else 'base'
if which == 'gest':
    spec = importlib.util.spec_from_file_location('gestures', os.path.join(here, 'gestures.py'))
    g = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(g)
    names = list(g.GESTURES)
else:
    names = ['idle_loop', 'run_loop', 'jump', 'fall_loop', 'win_loop', 'lose_loop', 'hit', 'glide_loop', 'hold_loop', 'wave_loop']
T = 300
C = 210     # crop each 300 px frame to its middle 210 px so more fits
rows = (len(names) + 2) // 3
sheet = Image.new('RGB', ((C * 4 + 16) * 3, (T - 40 + 24) * rows), (236, 240, 248))
d = ImageDraw.Draw(sheet)
font = ImageFont.truetype(r'C:\Windows\Fonts\arialbd.ttf', 18)
for i, n in enumerate(names):
    x0, y0 = (i % 3) * (C * 4 + 16), (i // 3) * (T - 40 + 24)
    for k in range(4):
        im = Image.open(os.path.join(here, '_build', 'anim', '%s_%s_%d.png' % (id_, n, k))).convert('RGBA')
        im = im.crop(((T - C) // 2, 20, (T + C) // 2, T - 20))
        sheet.paste(im, (x0 + k * C, y0), im)
    d.text((x0 + 8, y0 + T - 40), n, fill=(40, 40, 60), font=font)
sheet.save(out)
