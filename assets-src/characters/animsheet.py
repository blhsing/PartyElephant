# python animsheet.py <id> <out.png>   - rows = animations, 4 frames each (from _build/anim)
import sys, os
sys.path.append(r'C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs')
from PIL import Image, ImageDraw, ImageFont
here = os.path.dirname(os.path.abspath(__file__))
id_, out = sys.argv[1], sys.argv[2]
names = ['idle_loop', 'run_loop', 'jump', 'fall_loop', 'win_loop', 'lose_loop', 'hit', 'glide_loop', 'hold_loop', 'wave_loop']
T = 300
sheet = Image.new('RGB', (T * 8 + 20, (T + 24) * 5), (236, 240, 248))
d = ImageDraw.Draw(sheet)
font = ImageFont.truetype(r'C:\Windows\Fonts\arialbd.ttf', 18)
for i, n in enumerate(names):
    x0, y0 = (i % 2) * (T * 4 + 20), (i // 2) * (T + 24)
    for k in range(4):
        im = Image.open(os.path.join(here, '_build', 'anim', '%s_%s_%d.png' % (id_, n, k))).convert('RGBA')
        sheet.paste(im, (x0 + k * T, y0), im)
    d.text((x0 + 8, y0 + T), n, fill=(40, 40, 60), font=font)
sheet.save(out)
