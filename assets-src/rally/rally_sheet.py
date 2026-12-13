"""Contact sheets from the Cycles previews (run with any Python that has Pillow, not Blender):

    python rally_sheet.py [previews_dir] [out_dir]

Writes sheet_cars.png (hero of the six cars, 3x2), sheet_cars_views.png (hero, rear, side, front per car), sheet_props.png,
sheet_deco.png, sheet_globe.png and sheet_all.png (every asset, hero view) into out_dir (default: previews_dir).
"""
import os, sys, glob
sys.path.insert(0, r"C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs")
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:]
prev = os.path.abspath(ARGS[0]) if len(ARGS) > 0 else os.path.abspath(os.path.join(HERE, '..', '..', '.local', 'astra', 'polish_prev'))
out = os.path.abspath(ARGS[1]) if len(ARGS) > 1 else prev
try:
    FONT = ImageFont.truetype("arialbd.ttf", 22)
    SMALL = ImageFont.truetype("arial.ttf", 16)
except Exception:
    FONT = SMALL = ImageFont.load_default()
BG = (30, 28, 44)


def grid(files, cols, cell, title, labels=None, name=None):
    rows = (len(files) + cols - 1) // cols
    head = 44
    sheet = Image.new('RGB', (cols * cell[0], rows * cell[1] + head), BG)
    d = ImageDraw.Draw(sheet)
    d.text((12, 8), title, fill=(255, 226, 150), font=FONT)
    for i, f in enumerate(files):
        im = Image.open(f).convert('RGB').resize(cell, Image.LANCZOS)
        x, y = (i % cols) * cell[0], head + (i // cols) * cell[1]
        sheet.paste(im, (x, y))
        lab = (labels[i] if labels else os.path.basename(f).replace('.png', ''))
        d.rectangle([x, y, x + 8 + 9 * len(lab), y + 24], fill=(30, 28, 44))
        d.text((x + 5, y + 3), lab, fill=(255, 255, 255), font=SMALL)
    return sheet


def hero(prefix):
    return sorted(glob.glob(os.path.join(prev, prefix + '*_hero.png')))


def main():
    os.makedirs(out, exist_ok=True)
    note = "REALISTIC DIRECTION: PBR paint, glass, chrome, decorations; no guardrails"
    sets = {'cars': hero('car_'), 'props': hero('prop_'), 'deco': hero('deco_'), 'globe': hero('globe_')}
    wk = hero('wk_')
    groups = {'santa': [f for f in wk if '_santa_' in f], 'workshop': [f for f in wk if any(k in f for k in ('toy_factory', 'conveyor', 'sorting', 'platform', 'launch_pad', 'reel', 'reject', 'wrapping'))],
              'hazards': [f for f in wk if any(k in f for k in ('spin_blade', 'swing_arm', 'snowball', 'icicle', 'gift_box', 'drawbridge', 'trapdoor', 'surface', 'cliff_lip', 'ramp_lip', '_pit'))],
              'buildings': [f for f in wk if any(k in f for k in ('rocket', 'lodge', 'bakery', 'sign_fork', 'portal', 'ground_arrow'))],
              'terrain': [f for f in wk if any(k in f for k in ('cliff_face', 'embankment', 'ice_cave', 'trestle', 'stone_arch', 'log_ramp', 'frozen_waterfall'))],
              'trees': [f for f in wk if 'fir_' in f or 'christmas_tree' in f]}
    for k, fs in groups.items():
        if fs:
            grid(fs, 4, (440, 330), f'Jingle Rally new props: {k}').save(os.path.join(out, f'sheet_wk_{k}.png'))
    allwk = [f for fs in groups.values() for f in fs]
    if allwk:
        grid(allwk, 8, (300, 225), f'Santa Workshop Run new props, all {len(allwk)}').save(os.path.join(out, 'sheet_wk_all.png'))
    for k, fs in sets.items():
        if fs:
            cols = 3 if k == 'cars' else 4
            cell = (560, 420) if k == 'cars' else (440, 330)
            grid(fs, cols, cell, f"Jingle Rally {k} | {note}").save(os.path.join(out, f'sheet_{k}.png'))
    allf = [f for fs in sets.values() for f in fs]
    if allf:
        grid(allf, 8, (300, 225), f"Jingle Rally, all {len(allf)} assets | {note}").save(os.path.join(out, 'sheet_all.png'))
    cars = sorted(glob.glob(os.path.join(prev, 'car_*_hero.png')))
    files = []
    for c in cars:
        base = c[:-len('_hero.png')]
        files += [base + s + '.png' for s in ('_hero', '_rear', '_side', '_front') if os.path.exists(base + s + '.png')]
    if files:
        grid(files, 4, (420, 315), "Jingle Rally cars: hero / rear / side / front").save(os.path.join(out, 'sheet_cars_views.png'))
    print('sheets in', out)


main()


def pack():
    """6 cars x the player colours as small tiles: checks that the livery reads on any slot colour (36 colours = 12 hues x 3 tones)."""
    rows = []
    for c in sorted(glob.glob(os.path.join(prev, 'car_*_hero.png'))):
        base = c[:-len('_hero.png')]
        ts = sorted(glob.glob(base + '_hero_tint*.png'))
        if ts:
            rows.append(ts)
    if not rows:
        return
    cols = max(len(r) for r in rows)
    cell = (230, 172)
    sheet = Image.new('RGB', (cols * cell[0], len(rows) * cell[1]), BG)
    for y, r in enumerate(rows):
        for x, f in enumerate(r):
            sheet.paste(Image.open(f).convert('RGB').resize(cell, Image.LANCZOS), (x * cell[0], y * cell[1]))
    sheet.save(os.path.join(out, 'sheet_cars_pack.png'))


pack()
