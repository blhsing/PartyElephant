# Party Elephant - logo, wordmark and app icon from the Blender mascot render (Pillow only).
#   <blender python> -I assets-src/branding/compose.py
# Outputs (game/assets/branding): logo.png (2400 wide, transparent), logo_mark.png (1024), app_icon_256.png,
#   app.ico (via icon_small.py: 16-256) + assets-src/_review/branding.png
import sys, os, math
sys.path.append(r'C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs')
from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageChops

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(ROOT, 'game', 'assets', 'branding')
FONTS = os.path.join(ROOT, 'game', 'assets', 'fonts')
os.makedirs(OUT, exist_ok=True)
INK = (58, 35, 72)
RED, GREEN, GOLD, BLUE, PINK = (242, 54, 75), (39, 179, 106), (255, 201, 60), (56, 182, 255), (255, 111, 163)


def trim(im, pad=0):
    bb = im.getchannel('A').point(lambda v: 255 if v > 8 else 0).getbbox()
    im = im.crop(bb)
    if pad:
        o = Image.new('RGBA', (im.width + pad * 2, im.height + pad * 2), (0, 0, 0, 0))
        o.alpha_composite(im, (pad, pad))
        im = o
    return im


def grow(alpha, px):
    return alpha.filter(ImageFilter.MaxFilter(px * 2 + 1)) if px > 0 else alpha


def sticker(im, edge, col=(255, 255, 255), shadow=True):
    pad = edge + 24
    o = Image.new('RGBA', (im.width + pad * 2, im.height + pad * 2), (0, 0, 0, 0))
    o.alpha_composite(im, (pad, pad))
    a = o.getchannel('A')
    big = a
    for _ in range(max(1, edge // 8)):          # MaxFilter is slow for big kernels: iterate
        big = grow(big, min(8, edge))
    big = big.filter(ImageFilter.GaussianBlur(1.2))
    res = Image.new('RGBA', o.size, (0, 0, 0, 0))
    if shadow:
        sh = Image.new('RGBA', o.size, INK + (0,))
        sh.putalpha(big.filter(ImageFilter.GaussianBlur(8)).point(lambda v: int(v * .45)))
        res.alpha_composite(sh, (0, 10))
    e = Image.new('RGBA', o.size, col + (0,))
    e.putalpha(big)
    res.alpha_composite(e)
    res.alpha_composite(o)
    return res


def glyph(ch, font, fill, size_pad=60, ink_w=14, white_w=0, angle=0, shine=True):
    """one chunky toy letter: fill + top shine + ink outline (+ optional white outer ring)."""
    bb = font.getbbox(ch)
    w, h = bb[2] - bb[0] + size_pad * 2, bb[3] - bb[1] + size_pad * 2
    m = Image.new('L', (w, h), 0)
    ImageDraw.Draw(m).text((size_pad - bb[0], size_pad - bb[1]), ch, font=font, fill=255, stroke_width=3, stroke_fill=255)
    out = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    if white_w:
        ring = Image.new('RGBA', (w, h), (255, 255, 255, 0))
        ring.putalpha(grow(grow(m, ink_w), white_w).filter(ImageFilter.GaussianBlur(1)))
        out.alpha_composite(ring)
    inkl = Image.new('RGBA', (w, h), INK + (0,))
    inkl.putalpha(grow(m, ink_w).filter(ImageFilter.GaussianBlur(1)))
    out.alpha_composite(inkl, (0, 6))            # ink drops a little: toy-block depth
    out.alpha_composite(inkl)
    body = Image.new('RGBA', (w, h), fill + (0,))
    # vertical gradient: lighter top
    g = Image.new('RGBA', (w, h))
    gd = ImageDraw.Draw(g)
    for y in range(h):
        t = y / h
        c = tuple(int(fill[i] + (255 - fill[i]) * max(0, .42 - t * .9)) for i in range(3))
        c = tuple(int(c[i] * (1 - max(0, t - .62) * .45)) for i in range(3))
        gd.line([0, y, w, y], fill=c + (255,))
    g.putalpha(m)
    out.alpha_composite(g)
    if shine:
        s = Image.new('L', (w, h), 0)
        ImageDraw.Draw(s).ellipse([w * .12, size_pad * .9, w * .88, size_pad + (h - 2 * size_pad) * .40], fill=110)
        sh = Image.new('RGBA', (w, h), (255, 255, 255, 0))
        sh.putalpha(ImageChops.multiply(s, grow(m, -0) if False else m.filter(ImageFilter.MinFilter(9))))
        out.alpha_composite(sh)
    if angle:
        out = out.rotate(angle, resample=Image.BICUBIC, expand=True)
    return out, bb


def wordmark():
    zh = ImageFont.truetype(os.path.join(FONTS, 'jf-openhuninn-2.1.ttf'), 380)
    en = ImageFont.truetype(os.path.join(FONTS, 'Fredoka-Variable.ttf'), 150)
    en.set_variation_by_name('Bold')
    cols = [RED, GOLD, GREEN, BLUE]
    angs = [-5, 4, -3, 5]
    dys = [10, -14, 8, -10]
    W, H = 1900, 760
    im = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    x = 0
    for i, ch in enumerate('派對大象'):
        g, bb = glyph(ch, zh, cols[i], ink_w=16, white_w=12, angle=angs[i])
        im.alpha_composite(g, (x, 20 + dys[i] + 0))
        x += 400
    # english line: letters alternate red / green with ink outline, on a slight arc
    text = 'PARTY ELEPHANT'
    x = 60
    for i, ch in enumerate(text):
        if ch == ' ':
            x += 60
            continue
        g, bb = glyph(ch, en, (255, 255, 255), size_pad=30, ink_w=10, white_w=0, angle=0, shine=False)
        t = (i - (len(text) - 1) / 2) / (len(text) / 2)
        im.alpha_composite(g, (x, int(520 + 18 * t * t) + bb[1] - 30))
        x += (bb[2] - bb[0]) + 26
    return trim(im)


def snow(d, cx, cy, r, col=(255, 255, 255, 255), w=6):
    for k in range(6):
        a = k * math.pi / 3
        x2, y2 = cx + math.cos(a) * r, cy + math.sin(a) * r
        d.line([cx, cy, x2, y2], fill=col, width=w)
        for s in (-1, 1):
            bx, by = cx + math.cos(a) * r * .6, cy + math.sin(a) * r * .6
            d.line([bx, by, bx + math.cos(a + s * .9) * r * .32, by + math.sin(a + s * .9) * r * .32], fill=col, width=w)


def star(d, cx, cy, r, col):
    pts = []
    for i in range(10):
        a = -math.pi / 2 + i * math.pi / 5
        rr = r if i % 2 == 0 else r * .45
        pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a)))
    d.polygon(pts, fill=col, outline=INK + (255,), width=5)


def icon_base(S=1024):
    """rounded-square gift-wrap tile: warm gold, candy stripes, ink + white frame."""
    bg = Image.new('RGBA', (S, S), (0, 0, 0, 0))
    g = Image.new('RGBA', (S, S))
    gd = ImageDraw.Draw(g)
    top, bot = (255, 226, 110), (255, 160, 46)
    for y in range(S):
        t = y / S
        gd.line([0, y, S, y], fill=tuple(int(top[i] + (bot[i] - top[i]) * t) for i in range(3)) + (255,))
    st = Image.new('RGBA', (S, S), (0, 0, 0, 0))
    sd = ImageDraw.Draw(st)
    for k in range(-S, S * 2, 150):
        sd.polygon([(k, 0), (k + 64, 0), (k + 64 - S, S), (k - S, S)], fill=(255, 255, 255, 60))
    g = Image.alpha_composite(g, st)
    glow = Image.new('RGBA', (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(glow).ellipse([S * .1, S * .1, S * .9, S * .9], fill=(255, 255, 255, 150))
    g = Image.alpha_composite(g, glow.filter(ImageFilter.GaussianBlur(S * .09)))
    m = Image.new('L', (S, S), 0)
    r = int(S * .23)
    ImageDraw.Draw(m).rounded_rectangle([8, 8, S - 9, S - 9], radius=r, fill=255)
    g.putalpha(m)
    bg.alpha_composite(g)
    d = ImageDraw.Draw(bg)
    d.rounded_rectangle([8, 8, S - 9, S - 9], radius=r, outline=INK + (255,), width=30)
    d.rounded_rectangle([40, 40, S - 41, S - 41], radius=r - 30, outline=(255, 255, 255, 235), width=14)
    return bg, m


def icon(mark, S=1024, zoom=1.0, fit=False):
    """fit=True: the whole mascot (both ears, sticker edge) stays inside the tile's white frame."""
    bg, m = icon_base(S)
    mk = trim(mark)
    w = int(S * 0.90 * zoom)
    if fit:
        room = S - 2 * 62 - 2 * 14
        w = int(min(room, room * mk.width / mk.height))
    mk = mk.resize((w, int(mk.height * w / mk.width)), Image.LANCZOS)
    mk = sticker(mk, 14, shadow=True)
    layer = Image.new('RGBA', (S, S), (0, 0, 0, 0))
    layer.alpha_composite(mk, ((S - mk.width) // 2, (S - mk.height) // 2 + int(S * .02)))
    inner = Image.new('L', (S, S), 0)
    ImageDraw.Draw(inner).rounded_rectangle([24, 24, S - 25, S - 25], radius=int(S * .23) - 16, fill=255)
    layer.putalpha(ImageChops.multiply(layer.getchannel('A'), inner))
    bg.alpha_composite(layer)
    return bg


def main():
    mark = Image.open(os.path.join(HERE, '_build', 'mark_1024.png')).convert('RGBA')
    mk = trim(mark)
    mk_s = sticker(mk, 16)
    lm = Image.new('RGBA', (1024, 1024), (0, 0, 0, 0))
    k = min(1000 / mk_s.width, 1000 / mk_s.height)
    r = mk_s.resize((int(mk_s.width * k), int(mk_s.height * k)), Image.LANCZOS)
    lm.alpha_composite(r, ((1024 - r.width) // 2, (1024 - r.height) // 2))
    lm.save(os.path.join(OUT, 'logo_mark.png'))
    # logo: mark on the left overlapping the wordmark, sparkles around
    wm = wordmark()
    mh = 900
    mk2 = r.resize((int(r.width * mh / r.height), mh), Image.LANCZOS)
    W = 2400
    scale = (W - mk2.width - 20) / wm.width
    wm = wm.resize((int(wm.width * scale), int(wm.height * scale)), Image.LANCZOS)
    H = max(mh, wm.height) + 80
    logo = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(logo)
    logo.alpha_composite(wm, (mk2.width + 10, (H - wm.height) // 2 + 10))
    logo.alpha_composite(mk2, (0, (H - mh) // 2))
    d = ImageDraw.Draw(logo)
    for (x, y, rr) in ((W - 70, 70, 44), (mk2.width + 30, 40, 30)):
        snow(d, x, y, rr, (255, 255, 255, 255), 9)
        snow(d, x, y, rr, (143, 208, 255, 255), 5)
    star(d, W - 150, H - 70, 40, GOLD + (255,))
    star(d, mk2.width + 40, H - 50, 28, PINK + (255,))
    logo.save(os.path.join(OUT, 'logo.png'))
    # icons: big sizes show the whole mascot; small sizes zoom on the face
    big = icon(mark, 1024, fit=True)
    small = icon(mark, 1024, 1.5)
    big.resize((256, 256), Image.LANCZOS).save(os.path.join(OUT, 'app_icon_256.png'))
    big.save(os.path.join(HERE, '_build', 'app_icon_1024.png'))
    sizes = [16, 24, 32, 48, 64, 128, 256]
    frames = []
    for s in sizes:
        src = small if s <= 32 else big
        f = src.resize((s, s), Image.LANCZOS)
        if s <= 32:
            f = f.filter(ImageFilter.UnsharpMask(radius=0.6, percent=90, threshold=0))
        frames.append(f)
    # app.ico: pixel-hinted flat redraw for 16-96, this detailed art for 128/256 (see icon_small.py)
    sys.path.insert(0, HERE)
    import icon_small
    icon_small.main()
    # review sheet
    rev = Image.new('RGB', (2500, 1500), (46, 38, 86))
    rev.paste((244, 247, 252), (0, 750, 2500, 1500))
    rev.paste(logo.resize((1200, int(H * 1200 / W))), (30, 60), logo.resize((1200, int(H * 1200 / W))))
    l2 = logo.resize((1200, int(H * 1200 / W)))
    rev.paste(l2, (30, 820), l2)
    x = 1300
    for s, f in zip(sizes[::-1], frames[::-1]):
        rev.paste(f, (x, 80), f)
        rev.paste(f, (x, 840), f)
        x += s + 24
    l3 = lm.resize((420, 420))
    rev.paste(l3, (1300, 380), l3)
    rev.paste(l3, (1300, 1060), l3)
    up = frames[0].resize((128, 128), Image.NEAREST)
    rev.paste(up, (1800, 400), up)
    up = frames[2].resize((256, 256), Image.NEAREST)
    rev.paste(up, (1960, 400), up)
    rev.save(os.path.join(ROOT, 'assets-src', '_review', 'branding.png'))
    print('branding done')


if __name__ == '__main__':
    main()
