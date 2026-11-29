# Party Elephant - post-processing of the Blender renders (Pillow only, no Blender needed):
#   web/play/avatars/<id>.webp                    384x384 portrait on a decorated tile (DESIGN.md "avatar tile")
#   web/play/avatars/full/<id>.webp               384x512 full body, transparent, white sticker edge
#   game/assets/characters/portraits/<id>.webp    same portrait for the TV UI
#   data/avatars.json                             [{id, sex, style, nameZh, nameEn, color}]
#   assets-src/_review/*.png                      labelled contact sheets
import sys, os, json, importlib.util
sys.path.append(r'C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs')
from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageChops

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
spec = importlib.util.spec_from_file_location('chibi_defs', os.path.join(HERE, 'chibi_defs.py'))
defs = importlib.util.module_from_spec(spec)
spec.loader.exec_module(defs)


def hx(h):
    h = h.lstrip('#')
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def mix(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(3))


def sticker(im, px=5, col=(255, 255, 255)):
    """white die-cut edge + soft drop shadow around a transparent render."""
    a = im.getchannel('A')
    big = a.filter(ImageFilter.MaxFilter(px * 2 + 1)).filter(ImageFilter.GaussianBlur(0.8))
    edge = Image.new('RGBA', im.size, col + (0,))
    edge.putalpha(big)
    sh = Image.new('RGBA', im.size, (40, 20, 60, 0))
    sh.putalpha(big.filter(ImageFilter.GaussianBlur(6)).point(lambda v: int(v * 0.35)))
    out = Image.new('RGBA', im.size, (0, 0, 0, 0))
    out.alpha_composite(sh, (0, 6))
    out.alpha_composite(edge)
    out.alpha_composite(im)
    return out


def tile_bg(size, color, style):
    """decorated avatar tile: gift-wrap pattern per style, rounded corners, ink border + inner light ring."""
    S = size * 2
    c = hx(color)
    top, bot = mix(c, (255, 255, 255), .45), mix(c, (255, 255, 255), .08)
    bg = Image.new('RGB', (S, S))
    d = ImageDraw.Draw(bg)
    for y in range(S):
        d.line([0, y, S, y], fill=mix(top, bot, y / S))
    pat = Image.new('RGBA', (S, S), (0, 0, 0, 0))
    pd = ImageDraw.Draw(pat)
    hi = (255, 255, 255, 70)
    if style == 'cute':        # polka dots
        step = S // 6
        for j in range(8):
            for i in range(8):
                x = i * step + (step // 2 if j % 2 else 0)
                y = j * step
                pd.ellipse([x - 22, y - 22, x + 22, y + 22], fill=hi)
    elif style == 'cool':      # diagonal candy stripes
        for k in range(-S, S * 2, 96):
            pd.polygon([(k, 0), (k + 40, 0), (k + 40 - S, S), (k - S, S)], fill=hi)
    else:                      # evil: harlequin diamonds
        step = S // 5
        h2 = step // 2
        for j in range(-1, 12):
            for i in range(-1, 7):
                x = i * step + (h2 if j % 2 else 0)
                y = j * h2
                pd.polygon([(x, y - h2 + 8), (x + h2 - 8, y), (x, y + h2 - 8), (x - h2 + 8, y)],
                           fill=(255, 255, 255, 46) if j % 2 else (30, 10, 50, 40))
    bg = Image.alpha_composite(bg.convert('RGBA'), pat)
    glow = Image.new('RGBA', (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(glow).ellipse([S * .12, S * .10, S * .88, S * .86], fill=(255, 255, 255, 120))
    bg = Image.alpha_composite(bg, glow.filter(ImageFilter.GaussianBlur(S * .08)))
    mask = Image.new('L', (S, S), 0)
    r = int(S * .16)
    ImageDraw.Draw(mask).rounded_rectangle([4, 4, S - 5, S - 5], radius=r, fill=255)
    d = ImageDraw.Draw(bg)
    d.rounded_rectangle([4, 4, S - 5, S - 5], radius=r, outline=mix(c, (40, 20, 60), .55) + (255,), width=14)
    d.rounded_rectangle([18, 18, S - 19, S - 19], radius=r - 12, outline=(255, 255, 255, 200), width=6)
    bg.putalpha(mask)
    return bg.resize((size, size), Image.LANCZOS)


def portrait(av, size=384):
    src = Image.open(os.path.join(HERE, '_build', 'portrait', av['id'] + '.png')).convert('RGBA')
    src = src.resize((size, size), Image.LANCZOS)
    bg = tile_bg(size, av['color'], av['style'])
    fig = sticker(src, 4)
    inner = Image.new('L', (size, size), 0)       # keep the figure inside the tile border
    ImageDraw.Draw(inner).rounded_rectangle([9, 9, size - 10, size - 10], radius=int(size * .16) - 6, fill=255)
    fig.putalpha(ImageChops.multiply(fig.getchannel('A'), inner))
    out = bg.copy()
    out.alpha_composite(fig)
    return out


def full(av, h=512):
    src = Image.open(os.path.join(HERE, '_build', 'full', av['id'] + '.png')).convert('RGBA')
    src = src.resize((int(h * src.width / src.height), h), Image.LANCZOS)
    return sticker(src, 4)


def sheet(items, tile_w, tile_h, cols, path, bgc=(244, 247, 252)):
    font = ImageFont.truetype(r'C:\Windows\Fonts\msjhbd.ttc', 20 if tile_w >= 340 else 16)
    rows = (len(items) + cols - 1) // cols
    lab = 36
    sh = Image.new('RGB', (cols * (tile_w + 12) + 12, rows * (tile_h + lab + 12) + 12), bgc)
    d = ImageDraw.Draw(sh)
    for i, (av, im) in enumerate(items):
        x, y = 12 + (i % cols) * (tile_w + 12), 12 + (i // cols) * (tile_h + lab + 12)
        if im.size != (tile_w, tile_h):
            im = im.resize((tile_w, tile_h), Image.LANCZOS)
        sh.paste(im, (x, y), im)
        d.text((x + 4, y + tile_h + 4), '%s  %s %s' % (av['id'], av['nameZh'], av['nameEn']), fill=(40, 34, 60), font=font)
        d.ellipse([x + tile_w - 28, y + tile_h + 6, x + tile_w - 6, y + tile_h + 28], fill=hx(av['color']),
                  outline=(40, 34, 60))
    sh.save(path)


def main():
    web = os.path.join(ROOT, 'web', 'play', 'avatars')
    gp = os.path.join(ROOT, 'game', 'assets', 'characters', 'portraits')
    rev = os.path.join(ROOT, 'assets-src', '_review')
    for p in (web, os.path.join(web, 'full'), gp, rev, os.path.join(ROOT, 'data')):
        os.makedirs(p, exist_ok=True)
    ports, fulls = [], []
    for av in defs.AVATARS:
        p = portrait(av)
        p.save(os.path.join(web, av['id'] + '.webp'), quality=88, method=6)
        p.save(os.path.join(gp, av['id'] + '.webp'), quality=88, method=6)
        f = full(av)
        f.save(os.path.join(web, 'full', av['id'] + '.webp'), quality=88, method=6)
        ports.append((av, p))
        fulls.append((av, f))
    meta = [dict(id=a['id'], sex=a['sex'], style=a['style'], nameZh=a['nameZh'], nameEn=a['nameEn'], color=a['color'])
            for a in defs.AVATARS]
    with open(os.path.join(ROOT, 'data', 'avatars.json'), 'w', encoding='utf-8', newline='\n') as fh:
        json.dump(meta, fh, ensure_ascii=False, indent=1)
        fh.write('\n')
    for g in ('f-cute', 'f-cool', 'f-evil', 'm-cute', 'm-cool', 'm-evil'):
        sheet([x for x in ports if x[0]['id'].startswith(g)], 384, 384, 6, os.path.join(rev, 'portraits_%s.png' % g))
        sheet([x for x in fulls if x[0]['id'].startswith(g)], 384, 512, 6, os.path.join(rev, 'fullbody_%s.png' % g))
    sheet(ports, 300, 300, 12, os.path.join(rev, 'all72_portraits.png'))
    print('post done', len(meta))


if __name__ == '__main__':
    main()
