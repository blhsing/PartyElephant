# Party Elephant - expression sheets for the chibi avatars (Pillow, runs under Blender's bundled Python; no Blender).
#   <blender python> -I assets-src/characters/face_expr.py [ids...]
# Writes into game/assets/characters/faces/:
#   <id>.webp     1024x1296  per avatar: faceless base (skin + blush + marks) and 9 eye states + the "over" layer
#                            (glasses / eye-patch / scar), all in the avatar's own eye shape, colours and lashes
#   _shared.webp  2048x2048  shared by all avatars: face overlays, mouths, special eyes, brows, emote stickers
#   faces.json               the layout of both sheets, the expression table and per-avatar face data
# and assets-src/_review/expressions_*.png (2D preview composed the same way chibi_toon.gdshader does it).
# Every layer is drawn on the 512x384 face canvas of face_tex.py and cropped, so the shader only needs offsets.
import sys, os, json, math, importlib.util
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))


def _load(name):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, name + '.py'))
    m = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(m)
    return m


ft = _load('face_tex')
defs = _load('chibi_defs')
from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageChops

OUT = os.path.join(ROOT, 'game', 'assets', 'characters', 'faces')
LINE = ft.LINE
PPD = ft.PPD
EX, EY = 27.5, -12.5

# ---- layout ------------------------------------------------------------------------------------------------------
EYE_CELL = (512, 216)
EYE_DST_Y = 60                      # eye cells cover face rows 60..276
EYE_STATES = ['open', 'half', 'wide', 'side', 'sparkle', 'teary', 'narrow', 'happy', 'closed', 'over']
EYE_POS = {n: ((512, i * 216) if i < 6 else (0, 432 + (i - 6) * 216)) for i, n in enumerate(EYE_STATES)}
FACE_SIZE = (1024, 1296)
SHARED_SIZE = (2048, 2048)
FX = ['tears', 'cry', 'blush', 'gloom', 'sweat', 'shade', 'effort', 'sparkle']
FX_POS = {n: ((i % 4) * 512, (i // 4) * 384) for i, n in enumerate(FX)}
MOUTHS = ['smile', 'bigsmile', 'flat', 'pout', 'o', 'cat', 'open', 'fang', 'tongue', 'laugh', 'smirk', 'grin', 'wavy',
          'tooth', 'frown', 'wail', 'grit', 'gasp', 'hmph']
MOUTH_CELL = (256, 128)
MOUTH_DST = (128, 252)
MOUTH_POS = {n: ((i % 8) * 256, 768 + (i // 8) * 128) for i, n in enumerate(MOUTHS)}
SHARED_EYES = ['squeeze', 'dizzy', 'hearts', 'dot']
SHARED_EYE_POS = {n: (i * 512, 1152) for i, n in enumerate(SHARED_EYES)}
BROWS = ['soft', 'flat', 'angry', 'worried', 'arch', 'smug', 'one_up']
BROW_CELL = (512, 80)
BROW_REF_EL = 10.0                  # brows are drawn around el=10 and cropped from row 45
BROW_CROP_Y = 45
BROW_POS = {n: ((i % 4) * 512, 1368 + (i // 4) * 80) for i, n in enumerate(BROWS)}
EMOTES = ['anger', 'sweat', 'sparkle', 'heart', 'zzz', 'exclaim', 'question', 'dizzy', 'note', 'tear', 'bulb', 'gloom',
          'fire', 'star', 'dots', 'steam']
EMOTE_CELL = 256
EMOTE_POS = {n: ((i % 8) * 256, 1536 + (i // 8) * 256) for i, n in enumerate(EMOTES)}

EYE_ST = {
    'open': {}, 'half': dict(lid=.42), 'wide': dict(scale=1.06, iris=.66, noshade=True), 'side': dict(shift=.24),
    'sparkle': dict(sparkle=True, iris=1.05), 'teary': dict(teary=True, lid=.90, lid_in=.92),
    'narrow': dict(lid=.62, lid_in=.72, low=.80),
}
# expression -> layers. brows/mouth None = the avatar's own. browDy in degrees (up +). emote = sticker shown above the
# head when the expression starts (None = none).
EXPRESSIONS = {
    'neutral':      dict(eyes='open',    brows=None,      browDy=0,   mouth=None,       fx=None,      emote=None),
    'happy':        dict(eyes='open',    brows='soft',    browDy=1,   mouth='open',     fx=None,      emote=None),
    'cheering':     dict(eyes='sparkle', brows='arch',    browDy=2,   mouth='laugh',    fx='sparkle', emote='sparkle'),
    'laughing':     dict(eyes='happy',   brows='arch',    browDy=1,   mouth='laugh',    fx=None,      emote='note'),
    'effort':       dict(eyes='squeeze', brows='angry',   browDy=-2,  mouth='grit',     fx='effort',  emote=None),
    'focused':      dict(eyes='narrow',  brows='angry',   browDy=-3,  mouth='flat',     fx=None,      emote='fire'),
    'surprised':    dict(eyes='wide',    brows='arch',    browDy=4,   mouth='gasp',     fx=None,      emote='exclaim'),
    'nervous':      dict(eyes='open',    brows='worried', browDy=1,   mouth='wavy',     fx='sweat',   emote=None),
    'disappointed': dict(eyes='half',    brows='worried', browDy=-1,  mouth='frown',    fx='gloom',   emote='gloom'),
    'crying':       dict(eyes='teary',   brows='worried', browDy=0,   mouth='wail',     fx='cry',     emote='tear'),
    'pouty':        dict(eyes='narrow',  brows='angry',   browDy=-3,  mouth='hmph',     fx='blush',   emote='anger'),
    'smug':         dict(eyes='half',    brows='one_up',  browDy=0,   mouth='smirk',    fx=None,      emote=None),
    'dizzy':        dict(eyes='dizzy',   brows='worried', browDy=1,   mouth='wavy',     fx=None,      emote='dizzy'),
    'sleepy':       dict(eyes='closed',  brows='soft',    browDy=-1,  mouth='o',        fx=None,      emote='zzz'),
    'lovestruck':   dict(eyes='hearts',  brows='arch',    browDy=2,   mouth='cat',      fx='blush',   emote='heart'),
}


def cropface(img, box):
    return img.crop(box)


def face_layer(f, skin, parts):
    return ft.draw_face(f, skin, parts=parts, transparent=True)


# ---- per avatar ---------------------------------------------------------------------------------------------------
def brow_y_of(f):
    e = ft.EYES.get(f.get('eye', 'round'), ft.EYES['round'])
    return EY + e['h'] * f.get('eye_scale', 1.0) * 1.24 + f.get('brow_dy', 4.5)


def avatar_sheet(av):
    f0, skin = av['face'], av['colors']['skin']
    sheet = Image.new('RGBA', FACE_SIZE, (0, 0, 0, 0))
    sheet.paste(ft.draw_face(f0, skin, parts=('base',)), (0, 0))
    for st in EYE_STATES:
        f = dict(f0)
        if st == 'over':
            img = face_layer(f, skin, ('over',))
        else:
            if st in ('happy', 'closed'):
                f['eye'] = 'happy'
                f['_down'] = st == 'closed'
                f.pop('wink', None)
            elif st != 'open':
                f.pop('wink', None)
                if f.get('eye') == 'happy':
                    f['eye'] = 'round'
                f['_st'] = EYE_ST[st]
            img = face_layer(f, skin, ('eyes',))
        sheet.paste(img.crop((0, EYE_DST_Y, 512, EYE_DST_Y + EYE_CELL[1])), EYE_POS[st])
    return sheet


def avatar_meta(av):
    f = av['face']
    over = any(x in ft.OVER_EXTRAS for x in f.get('extras', ()))
    by = brow_y_of(f)
    return dict(brow=f.get('brow', 'soft'), mouth=f.get('mouth', 'smile'),
                browTop=round((30 - by) * PPD - ((30 - BROW_REF_EL) * PPD - BROW_CROP_Y), 2), over=over,
                nameZh=av['nameZh'], nameEn=av['nameEn'], color=av['color'], sex=av['sex'], style=av['style'])


# ---- shared: mouths, brows, special eyes ---------------------------------------------------------------------------
def draw_mouth2(cv, kind, y, f):
    line = LINE
    inside, tongue = (168, 60, 76), (255, 138, 148)
    if kind == 'frown':
        cv.stroke(ft.bez((-5.2, y - 2.4), (-2.6, y + 1.3), (2.6, y + 1.3), (5.2, y - 2.4), n=24), .35, .35, line + (255,),
                  wmid=1.15)
    elif kind == 'hmph':
        cv.stroke([(-4.6, y - 2.0), (-2.2, y + .6), (0, y + 1.7), (2.2, y + .6), (4.6, y - 2.0)], .5, .5, line + (255,),
                  wmid=1.2)
    elif kind == 'gasp':
        cv.ellipse((0, y - 1.5), 3.4, 4.6, line + (255,))
        cv.ellipse((0, y - 1.6), 2.6, 3.8, inside + (255,))
        cv.ellipse((0, y - 3.6), 1.7, 1.4, tongue + (255,))
    elif kind == 'wail':
        w = 7.6
        top = ft.bez((-w, y - 1.8), (-w * .5, y + 4.2), (w * .5, y + 4.2), (w, y - 1.8), n=16)
        bot = ft.bez((w, y - 1.8), (w * .95, y - 9.5), (-w * .95, y - 9.5), (-w, y - 1.8), n=24)
        shape = top + bot
        m = cv.mask_poly(shape)
        cv.poly(shape, inside + (255,))
        cv.ellipse((0, y - 7.6), w * .6, 2.6, tongue + (255,), mask=m)
        cv.poly([(-w, y + 4.5), (w, y + 4.5), (w, y + 1.6), (-w, y + 1.6)], (255, 255, 255, 255), mask=m)
        cv.stroke(shape + [shape[0]], .7, .7, line + (255,))
    elif kind == 'grit':
        w, h = 6.4, 2.9
        box = [(-w, y + h * .2), (-w * .8, y + h), (w * .8, y + h), (w, y + h * .2), (w * .8, y - h), (-w * .8, y - h)]
        m = cv.mask_poly(box)
        cv.poly(box, (255, 255, 255, 255))
        for i in range(-2, 3):
            cv.stroke([(i * 2.5 + 1.25, y + 4), (i * 2.5 + 1.25, y - 4)], .35, .35, (150, 140, 160, 255), mask=m)
        cv.stroke([(-w, y), (w, y)], .35, .35, (150, 140, 160, 255), mask=m)
        cv.stroke(box + [box[0]], .75, .75, line + (255,))
    elif kind == 'wavy':
        pts = [(x / 4, y + math.sin(x * .82) * 1.25) for x in range(-19, 20)]
        cv.stroke(pts, .45, .45, line + (255,), wmid=.95)
    else:
        ft.draw_mouth(cv, kind, y, f)


def mouth_cell(kind):
    cv = ft.Canvas(None)
    f = dict(_skin=(255, 220, 196))
    cv.xf = (1.6, -44.0)
    draw_mouth2(cv, kind, -44.0, f)
    cv.xf = None
    return cv.done().crop((MOUTH_DST[0], MOUTH_DST[1], MOUTH_DST[0] + MOUTH_CELL[0], MOUTH_DST[1] + MOUTH_CELL[1]))


def brow_cell(kind):
    cv = ft.Canvas(None)
    for s in (-1, 1):
        k, dy = kind, 0.0
        if kind == 'one_up':
            k, dy = ('arch', 2.2) if s < 0 else ('smug', -1.6)
        ft.draw_brow(cv, s, s * (EX + .5), BROW_REF_EL + dy, k, LINE, 1.0)
    return cv.done().crop((0, BROW_CROP_Y, 512, BROW_CROP_Y + BROW_CELL[1]))


def heart_pts(cx, cy, r):
    pts = []
    for i in range(48):
        a = i / 48 * math.tau
        x = 16 * math.sin(a) ** 3
        y = 13 * math.cos(a) - 5 * math.cos(2 * a) - 2 * math.cos(3 * a) - math.cos(4 * a)
        pts.append((cx + x / 17 * r, cy + (y + 2) / 17 * r))
    return pts


def shared_eye_cell(kind):
    cv = ft.Canvas(None)
    for s in (-1, 1):
        cx = s * EX
        if kind == 'squeeze':     # > <
            w, h = 10.5, 8.5
            cv.stroke([(cx + s * w, EY + h), (cx - s * w * .55, EY), (cx + s * w, EY - h)], 2.0, 2.0, LINE + (255,),
                      wmid=3.4)
        elif kind == 'dizzy':
            pts = []
            for i in range(90):
                t = i / 89
                a = t * math.tau * 2.6 * s + 1.0
                r = 1.0 + 11.5 * t
                pts.append((cx + r * math.cos(a), EY + r * math.sin(a)))
            cv.stroke(pts, 2.0, 2.6, LINE + (255,))
        elif kind == 'hearts':
            cv.poly(heart_pts(cx, EY, 16.5), LINE + (255,))
            cv.poly(heart_pts(cx, EY + .2, 14.0), (255, 79, 139, 255))
            cv.poly(heart_pts(cx, EY - 1.8, 9.5), (255, 122, 170, 255))
            cv.ellipse((cx - 5.2, EY + 6.4), 3.2, 2.2, (255, 255, 255, 255), rot=-25)
            cv.ellipse((cx + 5.6, EY + 1.5), 1.2, 1.0, (255, 255, 255, 235))
        elif kind == 'dot':
            cv.ellipse((cx, EY), 3.6, 4.4, LINE + (255,))
            cv.ellipse((cx - 1.0, EY + 1.6), 1.0, 1.1, (255, 255, 255, 255))
    return cv.done().crop((0, EYE_DST_Y, 512, EYE_DST_Y + EYE_CELL[1]))


def drop(cv, cx, cy, r, col=(170, 222, 255), edge=(86, 160, 226)):
    """tear / sweat drop pointing up."""
    def shape(k):
        pts = [(cx, cy + r * 1.9 * k)]
        for i in range(25):
            a = math.pi * (-.12 + 1.24 * i / 24)
            pts.append((cx + math.cos(a) * r * k, cy - .15 * r - math.sin(a) * r * k * 1.0 + 0))
        return pts
    pts_o = [(cx, cy + r * 1.9)] + [(cx + r * math.cos(math.radians(a)), cy - r * math.sin(math.radians(a)) * 1.0)
                                    for a in range(-25, 206, 10)]
    cv.poly([(cx + (x - cx) * 1.22, cy + (y - cy) * 1.16) for x, y in pts_o], edge + (255,))
    cv.poly(pts_o, col + (255,))
    cv.ellipse((cx - r * .32, cy - r * .1), r * .22, r * .34, (255, 255, 255, 235), rot=20)


def spark(cv, cx, cy, r, col=(255, 255, 255), edge=(255, 196, 60)):
    for k, c in ((1.25, edge), (1.0, col)):
        pts = []
        for i in range(8):
            a = i * math.pi / 4
            rr = r * k if i % 2 == 0 else r * k * .30
            pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a)))
        cv.poly(pts, c + (255,))


def fx_cell(kind):
    cv = ft.Canvas(None)
    blue, edge = (170, 222, 255), (86, 160, 226)
    if kind in ('tears', 'cry'):
        for s in (-1, 1):
            if kind == 'tears':
                a = [(s * (EX + 4), -28), (s * (EX + 5.5), -40), (s * (EX + 5), -52)]
                cv.stroke(a, 4.6, 5.4, edge + (255,))
                cv.stroke(a, 3.2, 4.0, blue + (255,))
                cv.stroke([(s * (EX + 4) - .8, -30), (s * (EX + 5.5) - .8, -44)], .9, .9, (255, 255, 255, 230))
                drop(cv, s * (EX + 5), -55, 2.8)
            else:   # comic fountains
                a = ft.bez((s * (EX + 2), -27), (s * (EX + 6), -30), (s * (EX + 13), -40), (s * (EX + 12), -60), n=20)
                cv.stroke(a, 8.5, 12.0, edge + (255,))
                cv.stroke(a, 6.8, 10.2, blue + (255,))
                cv.stroke(ft.bez((s * (EX + 1.5), -29), (s * (EX + 5), -32), (s * (EX + 10.5), -42), (s * (EX + 9.5), -57),
                                 n=20), 1.4, 1.8, (255, 255, 255, 235))
                drop(cv, s * (EX + 21), -24, 2.6)
                drop(cv, s * (EX + 24), -36, 2.0)
    elif kind in ('blush', 'effort'):
        col = (255, 96, 120) if kind == 'blush' else (255, 84, 84)
        for s in (-1, 1):
            cv.ellipse((s * (EX + 8.5), EY - 21.5), 11.5, 6.2, col + (175,), blur=1.5)
            for k in (-1, 0, 1):
                x = s * (EX + 8.5) + k * 3.6
                cv.stroke([(x + 1.1, EY - 19.0), (x - 1.1, EY - 24.0)], .6, .6, (226, 52, 84, 235))
        cv.ellipse((0, EY - 20.5), 22, 3.6, col + (70,), blur=1.6)
        if kind == 'effort':
            drop(cv, 47, 2, 3.4)
            drop(cv, -45, -30, 2.4)
            drop(cv, 52, -12, 2.0)
    elif kind == 'gloom':
        L = cv.layer()
        d = ImageDraw.Draw(L)
        H = L.size[1]
        for y in range(0, int(H * .50)):
            a = int(105 * (1 - y / (H * .50)) ** 1.5)
            d.line([0, y, L.size[0], y], fill=(70, 80, 150, a))
        cv.comp(L)
        for i, x in enumerate((22, 28, 34, 40, 46)):
            cv.stroke([(x, 30), (x, 12 - (i % 2) * 5)], .9, .5, (52, 56, 120, 235))
    elif kind == 'sweat':
        drop(cv, 47, 4, 4.2)
        drop(cv, -46, -28, 2.6)
    elif kind == 'shade':
        L = cv.layer()
        d = ImageDraw.Draw(L)
        H = L.size[1]
        for y in range(0, int(H * .56)):
            a = int(185 * (1 - y / (H * .56)) ** .9)
            d.line([0, y, L.size[0], y], fill=(46, 28, 72, a))
        cv.comp(L)
    elif kind == 'sparkle':
        spark(cv, 49, 6, 5.0)
        spark(cv, -50, 2, 3.6)
        spark(cv, 44, -36, 3.0)
        spark(cv, -42, -38, 4.2)
    return cv.done()


# ---- emote stickers (256x256, ink outline + white die-cut edge) ----------------------------------------------------
class Em:
    S = 4

    def __init__(self):
        self.img = Image.new('RGBA', (256 * self.S, 256 * self.S), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.img)

    def p(self, pts):
        return [(x * self.S, y * self.S) for x, y in pts]

    def poly(self, pts, col):
        self.d.polygon(self.p(pts), fill=col + (255,))

    def ell(self, cx, cy, rx, ry, col):
        self.d.ellipse([(cx - rx) * self.S, (cy - ry) * self.S, (cx + rx) * self.S, (cy + ry) * self.S], fill=col + (255,))

    def line(self, pts, w, col):
        self.d.line(self.p(pts), fill=col + (255,), width=int(w * self.S), joint='curve')
        for x, y in (pts[0], pts[-1]):
            self.ell(x, y, w / 2, w / 2, col)

    def done(self):
        im = self.img.resize((256, 256), Image.LANCZOS)
        a = im.getchannel('A')
        ink = a.filter(ImageFilter.MaxFilter(11)).filter(ImageFilter.GaussianBlur(.7))
        white = ink.filter(ImageFilter.MaxFilter(11)).filter(ImageFilter.GaussianBlur(.7))
        out = Image.new('RGBA', (256, 256), (255, 255, 255, 0))
        w = Image.new('RGBA', (256, 256), (255, 255, 255, 0))
        w.putalpha(white)
        k = Image.new('RGBA', (256, 256), (58, 35, 72, 0))
        k.putalpha(ink)
        out.alpha_composite(w)
        out.alpha_composite(k)
        out.alpha_composite(im)
        return out


def star_pts(cx, cy, r, n=5, inner=.45, rot=-math.pi / 2):
    return [(cx + (r if i % 2 == 0 else r * inner) * math.cos(rot + i * math.pi / n),
             cy + (r if i % 2 == 0 else r * inner) * math.sin(rot + i * math.pi / n)) for i in range(n * 2)]


def emote(kind):
    e = Em()
    RED, GOLD, BLUE, PINK, WHITE, PURPLE = (242, 54, 75), (255, 201, 60), (130, 205, 255), (255, 111, 163), (255, 255, 255), (138, 92, 246)
    if kind == 'anger':
        for qx, qy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            pts = [(128 + qx * 74, 128 + qy * 30), (128 + qx * 34, 128 + qy * 34), (128 + qx * 30, 128 + qy * 74)]
            e.line(pts, 22, RED)
    elif kind in ('sweat', 'tear'):
        def dr(cx, cy, r, c):
            e.poly([(cx, cy - r * 2.0)] + [(cx + r * math.cos(math.radians(a)), cy + r * math.sin(math.radians(a)))
                                           for a in range(-25, 206, 8)], c)
            e.ell(cx - r * .3, cy + r * .1, r * .2, r * .34, WHITE)
        if kind == 'sweat':
            dr(128, 150, 58, BLUE)
        else:
            dr(92, 170, 40, BLUE)
            dr(176, 130, 30, BLUE)
            dr(196, 204, 20, BLUE)
    elif kind == 'sparkle':
        e.poly(star_pts(110, 136, 84, 4, .28, 0), GOLD)
        e.poly(star_pts(196, 70, 40, 4, .28, 0), WHITE)
        e.poly(star_pts(200, 196, 28, 4, .28, 0), GOLD)
    elif kind == 'heart':
        e.poly([(x, 256 - y) for x, y in heart_pts(128, 132, 92)], PINK)
        e.ell(92, 92, 20, 13, WHITE)
    elif kind == 'zzz':
        for (x, y, s) in ((60, 190, 40), (118, 132, 54), (190, 66, 66)):
            h = s * .5
            e.line([(x - h, y - h), (x + h, y - h), (x - h, y + h), (x + h, y + h)], s * .30, BLUE)
    elif kind == 'exclaim':
        e.poly([(96, 30), (160, 30), (146, 160), (110, 160)], RED)
        e.ell(128, 206, 24, 24, RED)
    elif kind == 'question':
        pts = [(128 + 48 * math.cos(math.radians(a)), 92 + 48 * math.sin(math.radians(a))) for a in range(180, 421, 10)]
        e.line(pts + [(128, 150), (128, 166)], 30, PURPLE)
        e.ell(128, 214, 20, 20, PURPLE)
    elif kind == 'dizzy':
        pts = [(128 + (8 + 78 * i / 70) * math.cos(i / 70 * math.tau * 2.4), 128 + (8 + 78 * i / 70) * math.sin(i / 70 * math.tau * 2.4))
               for i in range(71)]
        e.line(pts, 18, GOLD)
        e.poly(star_pts(204, 52, 34), WHITE)
        e.poly(star_pts(48, 206, 26), WHITE)
    elif kind == 'note':
        e.ell(84, 196, 36, 28, PURPLE)
        e.ell(182, 174, 36, 28, PURPLE)
        e.line([(112, 196), (112, 70), (210, 48), (210, 174)], 18, PURPLE)
        e.line([(112, 92), (210, 70)], 26, PURPLE)
    elif kind == 'bulb':
        e.ell(128, 106, 72, 72, GOLD)
        e.poly([(96, 160), (160, 160), (152, 214), (104, 214)], (200, 208, 226))
        e.ell(104, 84, 16, 22, WHITE)
    elif kind == 'gloom':
        for x in (60, 106, 152, 198):
            e.line([(x, 46), (x - 10, 110), (x + 8, 160), (x - 6, 214)], 18, (92, 98, 170))
    elif kind == 'fire':
        e.poly([(128, 20), (176, 92), (196, 70), (214, 150), (128, 236), (42, 150), (66, 96), (92, 118)], (255, 106, 40))
        e.poly([(128, 104), (160, 160), (128, 220), (96, 160)], GOLD)
    elif kind == 'star':
        e.poly(star_pts(128, 134, 104), GOLD)
        e.ell(98, 108, 14, 10, WHITE)
    elif kind == 'dots':
        for x in (58, 128, 198):
            e.ell(x, 128, 26, 26, (120, 110, 150))
    elif kind == 'steam':
        for cx, cy, r in ((90, 150, 46), (150, 118, 54), (176, 170, 40), (120, 190, 36)):
            e.ell(cx, cy, r, r, WHITE)
        e.ell(120, 136, 8, 8, (200, 208, 226))
    return e.done()


def shared_sheet():
    sh = Image.new('RGBA', SHARED_SIZE, (0, 0, 0, 0))
    for n in FX:
        sh.paste(fx_cell(n), FX_POS[n])
    for n in MOUTHS:
        sh.paste(mouth_cell(n), MOUTH_POS[n])
    for n in SHARED_EYES:
        sh.paste(shared_eye_cell(n), SHARED_EYE_POS[n])
    for n in BROWS:
        sh.paste(brow_cell(n), BROW_POS[n])
    for n in EMOTES:
        sh.paste(emote(n), EMOTE_POS[n])
    return sh


# ---- 2D preview (same compositing as the shader) -------------------------------------------------------------------
def compose(av, sheet, shared, meta, expr, blink=False):
    x = EXPRESSIONS[expr]
    face = sheet.crop((0, 0, 512, 384)).convert('RGBA')
    eyes = 'closed' if blink else x['eyes']
    if eyes in EYE_POS:
        px, py = EYE_POS[eyes]
        cell = sheet.crop((px, py, px + 512, py + 216))
    else:
        px, py = SHARED_EYE_POS[eyes]
        cell = shared.crop((px, py, px + 512, py + 216))
    face.alpha_composite(cell, (0, EYE_DST_Y))
    if meta['over']:
        px, py = EYE_POS['over']
        face.alpha_composite(sheet.crop((px, py, px + 512, py + 216)), (0, EYE_DST_Y))
    bx, by = BROW_POS[x['brows'] or meta['brow']]
    top = int(round(meta['browTop'] - x['browDy'] * PPD))
    face.alpha_composite(shared.crop((bx, by, bx + 512, by + 80)), (0, max(0, top)))
    mx, my = MOUTH_POS[x['mouth'] or meta['mouth']]
    face.alpha_composite(shared.crop((mx, my, mx + 256, my + 128)), MOUTH_DST)
    if x['fx']:
        fx, fy = FX_POS[x['fx']]
        face.alpha_composite(shared.crop((fx, fy, fx + 512, fy + 384)))
    return face


def review(avs, sheets, shared, metas, path):
    font = ImageFont.truetype(r'C:\Windows\Fonts\arialbd.ttf', 18)
    names = list(EXPRESSIONS)
    cw, ch = 256, 192
    im = Image.new('RGB', (cw * len(names) + 110, (ch + 4) * len(avs) + 30), (244, 247, 252))
    d = ImageDraw.Draw(im)
    for j, n in enumerate(names):
        d.text((110 + j * cw + 6, 4), n, fill=(40, 34, 60), font=font)
    for i, av in enumerate(avs):
        d.text((4, 30 + i * (ch + 4) + 80), av['id'], fill=(40, 34, 60), font=font)
        for j, n in enumerate(names):
            f = compose(av, sheets[av['id']], shared, metas[av['id']], n).resize((cw, ch), Image.LANCZOS)
            im.paste(f.convert('RGB'), (110 + j * cw, 30 + i * (ch + 4)))
    im.save(path)


def main():
    os.makedirs(OUT, exist_ok=True)
    ids = sys.argv[1:]
    shared = shared_sheet()
    shared.save(os.path.join(OUT, '_shared.webp'), lossless=True, method=6, exact=True)
    metas, sheets = {}, {}
    for av in defs.AVATARS:
        metas[av['id']] = avatar_meta(av)
        if ids and av['id'] not in ids:
            continue
        s = avatar_sheet(av)
        s.save(os.path.join(OUT, av['id'] + '.webp'), quality=90, alpha_quality=100, method=6, exact=True)
        sheets[av['id']] = s
    table = dict(faceSize=FACE_SIZE, sharedSize=SHARED_SIZE, eyeCell=EYE_CELL, eyeDstY=EYE_DST_Y, eyes=EYE_POS,
                 sharedEyes=SHARED_EYE_POS, browCell=BROW_CELL, brows=BROW_POS, mouthCell=MOUTH_CELL, mouthDst=MOUTH_DST,
                 mouths=MOUTH_POS, fx=FX_POS, emoteCell=EMOTE_CELL, emotes=EMOTE_POS, pxPerDegree=PPD,
                 expressions=EXPRESSIONS, avatars=metas)
    with open(os.path.join(OUT, 'faces.json'), 'w', encoding='utf-8', newline='\n') as fh:
        json.dump(table, fh, ensure_ascii=False, indent=1)
        fh.write('\n')
    rev = os.path.join(ROOT, 'assets-src', '_review')
    pick = [a for a in defs.AVATARS if a['id'] in sheets]
    if ids:
        review(pick, sheets, shared, metas, os.path.join(rev, 'expressions_2d_test.png'))
    else:
        for g in ('f-cute', 'f-cool', 'f-evil', 'm-cute', 'm-cool', 'm-evil'):
            review([a for a in pick if a['id'].startswith(g)][:6], sheets, shared, metas,
                   os.path.join(rev, 'expressions_2d_%s.png' % g))
    shared.resize((1024, 1024), Image.LANCZOS).save(os.path.join(rev, 'face_shared_sheet.png'))
    print('faces done', len(sheets))


if __name__ == '__main__':
    main()
