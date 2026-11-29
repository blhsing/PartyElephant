# Contact sheets from _build renders.  python sheet.py <kind: portrait|full> <out.png> [tile] [ids...]
import sys, os
sys.path.append(r'C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs')
from PIL import Image, ImageDraw, ImageFont
here = os.path.dirname(os.path.abspath(__file__))
kind, out = sys.argv[1], sys.argv[2]
tile = int(sys.argv[3]) if len(sys.argv) > 3 else 320
ids = sys.argv[4:] or sorted(f[:-4] for f in os.listdir(os.path.join(here, '_build', kind)) if f.endswith('.png'))
cols = min(6, len(ids))
rows = (len(ids) + cols - 1) // cols
th = int(tile * (4 / 3 if kind == 'full' else 1))
sheet = Image.new('RGB', (cols * tile, rows * (th + 26)), (236, 240, 248))
d = ImageDraw.Draw(sheet)
font = ImageFont.truetype(r'C:\Windows\Fonts\arialbd.ttf', 18)
for i, id_ in enumerate(ids):
    im = Image.open(os.path.join(here, '_build', kind, id_ + '.png')).convert('RGBA').resize((tile, th), Image.LANCZOS)
    x, y = (i % cols) * tile, (i // cols) * (th + 26)
    sheet.paste(im, (x, y), im)
    d.text((x + 8, y + th + 2), id_, fill=(40, 40, 60), font=font)
sheet.save(out)
