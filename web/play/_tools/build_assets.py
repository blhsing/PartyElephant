# Regenerates the phone page's derived assets. Not needed at runtime (the page has no build step); run it again
# after changing i18n/zh-TW.json (new Chinese characters need to be in the font subset) or the avatar list:
#
#   uv run --no-project --with fonttools --with brotli --with pillow python web/play/_tools/build_assets.py
#
# Outputs: fonts/fredoka-latin.woff2, fonts/huninn-ui.woff2, img/pao.webp, img/icon-192.png, data/avatars.json
import json
import os
import shutil

from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
PLAY = os.path.dirname(HERE)
ROOT = os.path.dirname(os.path.dirname(PLAY))
FONTS = os.path.join(ROOT, 'game', 'assets', 'fonts')
for d in ('fonts', 'img', 'data'):
    os.makedirs(os.path.join(PLAY, d), exist_ok=True)


def save_subset(font, text, out, unicodes=()):
    opts = subset.Options()
    opts.flavor = 'woff2'
    opts.layout_features = ['kern', 'liga', 'locl', 'ccmp', 'mark', 'mkmk']
    opts.name_IDs = [1, 2, 4, 6, 13, 14]
    opts.notdef_outline = True
    opts.desubroutinize = True
    s = subset.Subsetter(opts)
    s.populate(text=text, unicodes=list(unicodes))
    s.subset(font)
    font.flavor = 'woff2'
    font.save(out)
    print(f'{os.path.relpath(out, PLAY)}: {os.path.getsize(out) / 1024:.1f} KB')


# --- Fredoka: Latin, digits, punctuation; width axis fixed, weight 400..700 kept variable
latin = list(range(0x20, 0x7F)) + list(range(0xA0, 0x100)) + [0x2011, 0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2026, 0x20AC, 0x2190, 0x2192, 0x2605, 0x00B7]
fredoka = os.path.join(PLAY, 'fonts', 'fredoka-latin.woff2')
save_subset(TTFont(os.path.join(FONTS, 'Fredoka-Variable.ttf')), '', fredoka, latin)
f = TTFont(fredoka)
limits = {'wght': (400, 700)}
if 'wdth' in {a.axisTag for a in f['fvar'].axes}:
    limits['wdth'] = 100
f = instancer.instantiateVariableFont(f, limits)
f.flavor = 'woff2'
f.save(fredoka)
print(f'fonts/fredoka-latin.woff2 (width fixed): {os.path.getsize(fredoka) / 1024:.1f} KB')

# --- jf open 粉圓: only the characters the UI strings and avatar names use (player names fall back to system fonts)
with open(os.path.join(PLAY, 'i18n', 'zh-TW.json'), encoding='utf-8') as fh:
    zh = json.load(fh)
with open(os.path.join(ROOT, 'data', 'avatars.json'), encoding='utf-8') as fh:
    avatars = json.load(fh)
text = ''.join(zh.values()) + ''.join(a['nameZh'] for a in avatars) + '派對大象繁體中文，。！？：；、（）「」『』…—·～％＋－／０１２３４５６７８９'
cjk = ''.join(sorted({c for c in text if ord(c) > 0x2E7F or c in '，。！？：；、（）「」…—·'}))
print(f'huninn characters: {len(cjk)}')
save_subset(TTFont(os.path.join(FONTS, 'jf-openhuninn-2.1.ttf')), cjk, os.path.join(PLAY, 'fonts', 'huninn-ui.woff2'))

# --- mascot + icon
mark = Image.open(os.path.join(ROOT, 'game', 'assets', 'branding', 'logo_mark.png')).convert('RGBA')
mark = mark.crop(mark.getbbox())
side = max(mark.size)
sq = Image.new('RGBA', (side, side), (0, 0, 0, 0))
sq.paste(mark, ((side - mark.width) // 2, (side - mark.height) // 2))
sq.resize((320, 320), Image.LANCZOS).save(os.path.join(PLAY, 'img', 'pao.webp'), quality=88, method=6)
icon = Image.new('RGBA', (192, 192), (255, 246, 229, 255))
small = sq.resize((168, 168), Image.LANCZOS)
icon.paste(small, (12, 12), small)
icon.convert('RGB').save(os.path.join(PLAY, 'img', 'icon-192.png'), optimize=True)
for n in ('pao.webp', 'icon-192.png'):
    print(f'img/{n}: {os.path.getsize(os.path.join(PLAY, "img", n)) / 1024:.1f} KB')

# --- avatar metadata next to the page (the Azure app serves web/play only)
slim = [{k: a[k] for k in ('id', 'sex', 'style', 'nameZh', 'nameEn', 'color')} for a in avatars]
with open(os.path.join(PLAY, 'data', 'avatars.json'), 'w', encoding='utf-8') as fh:
    json.dump(slim, fh, ensure_ascii=False, separators=(',', ':'))
print(f'data/avatars.json: {len(slim)} avatars')
shutil.copy(os.path.join(FONTS, 'OFL-Fredoka.txt'), os.path.join(PLAY, 'fonts', 'OFL-Fredoka.txt'))
shutil.copy(os.path.join(FONTS, 'OFL-jf-openhuninn.txt'), os.path.join(PLAY, 'fonts', 'OFL-jf-openhuninn.txt'))
