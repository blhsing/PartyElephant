# Party Elephant - procedural anime face + colour atlas (512x512) for one chibi avatar.
# Pure drawing code (Pillow). Runs under Blender's bundled Python (3.13) with the Pillow in AshenAbyssTools\pylibs.
# No AI image generation anywhere: every pixel comes from the shapes below.
#
# Atlas layout (pixels, origin top-left):
#   face   : x 0..512, y 0..384   angular map of the head front: az -60..+60 deg -> x, el +30..-60 deg -> y
#   strips : y 384..512, 64 px wide, v runs root->tip / top->bottom
#            x 0   hair      x 64  top garment      x 128 bottom garment
#   cells  : 64x64 flat colours
#            (192,384) skin   (256,384) shoe   (320,384) accent1  (384,384) accent2  (448,384) white
#            (192,448) dark   (256,448) gold   (320,448) hair2    (384,448) extra    (448,448) sock strip (v-mapped)
import math, sys
PYLIBS = r'C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs'
if PYLIBS not in sys.path:
    sys.path.append(PYLIBS)
from PIL import Image, ImageDraw, ImageFilter, ImageChops

W = 512
FACE_H = 384
AZ_SPAN = 60.0          # +-60 deg
EL_TOP, EL_BOT = 30.0, -60.0
PPD = W / (2 * AZ_SPAN)  # pixels per degree (4.267)
SS = 4                   # supersampling


def hx(h):
    h = h.lstrip('#')
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def mix(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(3))


def dark(c, t):
    return mix(c, (0, 0, 0), t)


def light(c, t):
    return mix(c, (255, 255, 255), t)


def sat_shadow(c, t=0.35):
    """anime shadow colour: darker and shifted toward a warm/cool saturated tone rather than grey."""
    r, g, b = c
    return (int(r * (1 - t * 0.75)), int(g * (1 - t)), int(b * (1 - t * 0.8)))


def bez(p0, p1, p2, p3, n=40):
    out = []
    for i in range(n + 1):
        t = i / n
        u = 1 - t
        out.append((u * u * u * p0[0] + 3 * u * u * t * p1[0] + 3 * u * t * t * p2[0] + t * t * t * p3[0],
                    u * u * u * p0[1] + 3 * u * u * t * p1[1] + 3 * u * t * t * p2[1] + t * t * t * p3[1]))
    return out


class Canvas:
    """RGBA layer canvas in supersampled pixels; coordinates given in face degrees (az right+, el up+)."""

    def __init__(self, bg):
        self.img = Image.new('RGBA', (W * SS, FACE_H * SS), (bg + (255,)) if bg else (0, 0, 0, 0))

    xf = None

    def P(self, az, el):
        if self.xf:
            k, y0 = self.xf
            az, el = az * k, y0 + (el - y0) * k
        return ((az + AZ_SPAN) * PPD * SS, (EL_TOP - el) * PPD * SS)

    def layer(self):
        return Image.new('RGBA', self.img.size, (0, 0, 0, 0))

    def comp(self, layer, mask=None):
        if mask is not None:
            a = ImageChops.multiply(layer.getchannel('A'), mask)
            layer.putalpha(a)
        self.img = Image.alpha_composite(self.img, layer)

    def poly(self, pts, fill, mask=None, blur=0):
        L = self.layer()
        ImageDraw.Draw(L).polygon([self.P(*p) for p in pts], fill=fill)
        if blur:
            L = L.filter(ImageFilter.GaussianBlur(blur * PPD * SS))
        self.comp(L, mask)

    def ellipse(self, c, rx, ry, fill, mask=None, blur=0, rot=0):
        pts = []
        cr, sr = math.cos(math.radians(rot)), math.sin(math.radians(rot))
        for i in range(48):
            a = i / 48 * math.tau
            x, y = rx * math.cos(a), ry * math.sin(a)
            pts.append((c[0] + x * cr - y * sr, c[1] + x * sr + y * cr))
        self.poly(pts, fill, mask, blur)

    def stroke(self, pts, w0, w1, fill, mask=None, wmid=None):
        """tapered stroke along a polyline: width w0 at start, w1 at end (degrees), optional wmid at the middle."""
        n = len(pts)
        left, right = [], []
        for i, p in enumerate(pts):
            a = pts[max(i - 1, 0)]
            b = pts[min(i + 1, n - 1)]
            dx, dy = b[0] - a[0], b[1] - a[1]
            d = math.hypot(dx, dy) or 1
            nx, ny = -dy / d, dx / d
            t = i / (n - 1)
            if wmid is None:
                w = w0 + (w1 - w0) * t
            else:
                w = (w0 + (wmid - w0) * t * 2) if t < .5 else (wmid + (w1 - wmid) * (t - .5) * 2)
            left.append((p[0] + nx * w / 2, p[1] + ny * w / 2))
            right.append((p[0] - nx * w / 2, p[1] - ny * w / 2))
        self.poly(left + right[::-1], fill, mask)

    def mask_poly(self, pts):
        m = Image.new('L', self.img.size, 0)
        ImageDraw.Draw(m).polygon([self.P(*p) for p in pts], fill=255)
        return m

    def done(self):
        return self.img.resize((W, FACE_H), Image.LANCZOS)


# eye shape presets, in eye-local units (x: -1 nose side .. +1 temple side, y up; scaled by half-width / half-height)
# upper lid: (p0, c1, c2, p3)   lower lid: (p0, c1, c2, p3)   plus  w,h (deg), iris scale, iris y offset
EYES = {
    'round': dict(w=13.0, h=15.5, up=[(-1, -.10), (-.80, 1.05), (.45, 1.25), (1, .12)],
                  lo=[(-1, -.10), (-.62, -1.02), (.66, -1.08), (1, .12)], ir=(.66, .92), iy=-.02),
    'tare': dict(w=13.5, h=15.0, up=[(-1, .08), (-.70, 1.12), (.50, 1.12), (1.02, -.18)],
                 lo=[(-1, .08), (-.60, -.95), (.60, -1.12), (1.02, -.18)], ir=(.66, .92), iy=-.04),
    'tsuri': dict(w=14.0, h=12.5, up=[(-1, -.38), (-.62, .80), (.35, 1.18), (1.06, .62)],
                  lo=[(-1, -.38), (-.45, -1.00), (.72, -.95), (1.06, .62)], ir=(.60, .98), iy=.02),
    'sharp': dict(w=14.5, h=10.5, up=[(-1, -.30), (-.55, .78), (.40, 1.05), (1.08, .70)],
                  lo=[(-1, -.30), (-.40, -.95), (.75, -.85), (1.08, .70)], ir=(.52, 1.02), iy=.05),
    'half': dict(w=13.5, h=11.0, up=[(-1, .10), (-.55, .66), (.50, .70), (1.03, .18)],
                 lo=[(-1, .10), (-.60, -1.15), (.62, -1.20), (1.03, .18)], ir=(.62, 1.15), iy=.0),
    'big': dict(w=14.0, h=17.0, up=[(-1, -.05), (-.82, 1.10), (.50, 1.22), (1, .05)],
                lo=[(-1, -.05), (-.66, -1.05), (.66, -1.10), (1, .05)], ir=(.70, .93), iy=-.02),
}

LINE = (52, 34, 44)


def draw_eye(cv, side, cx, cy, spec, f):
    e = EYES[spec]
    st = f.get('_st') or {}      # expression state (face_expr.py): lid, lid_in, low, iris, scale, shift, sparkle, teary
    if st:
        e = dict(e)
        c0, c3 = e['up'][0][1], e['up'][3][1]

        def LID(p, k, t):
            base = c0 + (c3 - c0) * t
            return (p[0], base + (p[1] - base) * k)
        lid, lid_in, low = st.get('lid', 1.0), st.get('lid_in', 1.0), st.get('low', 1.0)
        e['up'] = [e['up'][0], LID(e['up'][1], lid * lid_in, .3), LID(e['up'][2], lid, .7), e['up'][3]]
        e['lo'] = [e['lo'][0], LID(e['lo'][1], low, .3), LID(e['lo'][2], low, .7), e['lo'][3]]
        e['ir'] = (e['ir'][0] * st.get('iris', 1.0), e['ir'][1] * st.get('iris', 1.0))
    w, h = e['w'] * f.get('eye_scale', 1.0) * 1.24, e['h'] * f.get('eye_scale', 1.0) * 1.24
    w, h = w * st.get('scale', 1.0), h * st.get('scale', 1.0)

    def T(p):
        return (cx + side * p[0] * w, cy + p[1] * h)
    up = [T(p) for p in bez(*e['up'])]
    lo = [T(p) for p in bez(*e['lo'])]
    outline = up + lo[::-1]
    line = f.get('line', LINE)
    lash = f.get('lash', 1)
    female = lash >= 2
    # sclera
    m = cv.mask_poly(outline)
    cv.poly(outline, (255, 255, 255, 255))
    # sclera top shadow
    sh = [(p[0], p[1] - h * 0.42) for p in up]
    if not st.get('noshade'):
        cv.poly(up + sh[::-1], (196, 204, 232, 255), mask=m)
    # iris
    top, bot = hx(f['iris'][0]), hx(f['iris'][1])
    irx, iry = e['ir'][0] * w, e['ir'][1] * h
    icx, icy = cx + side * 0.02 * w + st.get('shift', 0.0) * w, cy + (e['iy'] + st.get('dy', 0.0)) * h
    L = cv.layer()
    d = ImageDraw.Draw(L)
    x0, y0 = cv.P(icx - irx, icy + iry)
    x1, y1 = cv.P(icx + irx, icy - iry)
    steps = 48
    for i in range(steps):   # vertical gradient, drawn as clipped bands
        t = i / (steps - 1)
        c = mix(top, bot, t ** 1.3)
        ya, yb = y0 + (y1 - y0) * i / steps, y0 + (y1 - y0) * (i + 1) / steps + 1
        d.rectangle([x0, ya, x1, yb], fill=c + (255,))
    im = Image.new('L', cv.img.size, 0)
    ImageDraw.Draw(im).ellipse([x0, y0, x1, y1], fill=255)
    cv.comp(L, ImageChops.multiply(im, m))
    # iris rim (dark ring) and inner glow crescent
    rim = cv.layer()
    rd = ImageDraw.Draw(rim)
    rw = max(2, int(irx * 0.13 * PPD * SS))
    rd.ellipse([x0, y0, x1, y1], outline=dark(top, .45) + (255,), width=rw)
    cv.comp(rim, m)
    cv.ellipse((icx, icy - iry * .52), irx * .62, iry * .30, light(bot, .45) + (150,), mask=ImageChops.multiply(im, m),
               blur=0.5)
    # pupil
    pup = f.get('pupil', 'round')
    pc = dark(top, .70)
    pm = ImageChops.multiply(im, m)
    if pup == 'slit':
        cv.ellipse((icx, icy), irx * .16, iry * .78, pc + (255,), mask=pm)
    elif pup == 'star':
        pts = []
        for i in range(10):
            a = math.pi / 2 + i * math.pi / 5
            r = (iry * .50) if i % 2 == 0 else (iry * .22)
            pts.append((icx + r * math.cos(a) * irx / iry * 1.25, icy + r * math.sin(a)))
        cv.poly(pts, light(bot, .65) + (255,), mask=pm)
    elif pup == 'heart':
        pts = []
        for i in range(40):
            a = i / 40 * math.tau
            x = 16 * math.sin(a) ** 3
            y = 13 * math.cos(a) - 5 * math.cos(2 * a) - 2 * math.cos(3 * a) - math.cos(4 * a)
            pts.append((icx + x / 17 * irx * .52, icy + y / 17 * iry * .45))
        cv.poly(pts, light(bot, .7) + (255,), mask=pm)
    else:
        cv.ellipse((icx, icy + iry * .06), irx * .42, iry * .44, pc + (255,), mask=pm)
    # upper-lid shadow on the iris
    cv.poly(up + [(p[0], p[1] - h * 0.30) for p in up][::-1], dark(top, .55) + (120,), mask=pm)
    # highlights (same side on both eyes: light from the upper left of the picture)
    cv.ellipse((icx - irx * .36, icy + iry * .40), irx * .34, iry * .26, (255, 255, 255, 255), mask=m, rot=-20)
    cv.ellipse((icx + irx * .42, icy - iry * .42), irx * .16, iry * .12, (255, 255, 255, 235), mask=m)
    if f.get('sparkle'):
        cv.ellipse((icx + irx * .05, icy - iry * .62), irx * .10, iry * .07, (255, 255, 255, 220), mask=m)
    if st.get('sparkle'):       # excited: bigger catch-lights and a four-point star
        cv.ellipse((icx - irx * .30, icy + iry * .36), irx * .46, iry * .36, (255, 255, 255, 255), mask=m, rot=-20)
        sx_, sy_, sr = icx + irx * .36, icy - iry * .28, iry * .40
        pts = []
        for i in range(8):
            a = i * math.pi / 4
            r = sr if i % 2 == 0 else sr * .28
            pts.append((sx_ + r * math.cos(a) * irx / iry * 1.2, sy_ + r * math.sin(a)))
        cv.poly(pts, (255, 255, 255, 255), mask=m)
        cv.ellipse((icx - irx * .5, icy - iry * .5), irx * .10, iry * .08, (255, 255, 255, 235), mask=m)
    if st.get('teary'):         # watery: light pool at the bottom of the iris, wobbly lights, a bead on the lower lid
        cv.ellipse((icx, icy - iry * .74), irx * .85, iry * .24, light(bot, .78) + (215,), mask=pm, blur=0.35)
        cv.ellipse((icx + irx * .26, icy + iry * .12), irx * .22, iry * .17, (255, 255, 255, 255), mask=m)
        cv.ellipse((icx - irx * .46, icy - iry * .30), irx * .14, iry * .11, (255, 255, 255, 240), mask=m)
        bx, by = lo[int(len(lo) * .74)]
        cv.ellipse((bx, by - 1.2), 2.9, 3.3, (120, 190, 240, 255))
        cv.ellipse((bx, by - 1.2), 2.2, 2.6, (190, 232, 255, 255))
        cv.ellipse((bx - .7, by - .4), .8, .9, (255, 255, 255, 255))
    # eyeshadow
    if f.get('shadow'):
        sc = hx(f['shadow'])
        ring = [(p[0], p[1] + h * .30) for p in up]
        cv.poly(up + ring[::-1], sc + (120,), blur=0.6)
    # lower lid line (outer part only)
    k = len(lo)
    cv.stroke(lo[int(k * .45):], 0.25, 0.75, line + (230,))
    # upper lash: thick tapered stroke along the lid + outer wing
    thick = (1.9, 3.6, 2.6)[min(lash, 2)] if True else 0
    base_w = [2.0, 2.6, 3.2][min(lash, 2)]
    cv.stroke([(p[0], p[1] + h * 0.02) for p in up], base_w * .55, base_w * 1.05, line + (255,), wmid=base_w * 1.25)
    ox, oy = up[-1]
    px_, py_ = up[-4]
    dx, dy = ox - px_, oy - py_
    dl = math.hypot(dx, dy) or 1
    dx, dy = dx / dl, dy / dl
    wing = f.get('wing', 1.0)
    # wing: a pointed triangle continuing the lid
    cv.poly([(ox - dx * 2.2 - dy * base_w * .5, oy - dy * 2.2 + dx * base_w * .5 * side),
             (ox + side * 0 + dx * 2.6 * wing + side * 0.0, oy + dy * 2.6 * wing + 1.4 * wing),
             (ox - dx * 2.0 + dy * base_w * .5, oy - dy * 2.0 - dx * base_w * .5 * side)], line + (255,))
    if female:
        for j, (tpos, ln) in enumerate(((.80, 3.0), (.90, 3.4))):
            bx, by = up[int(len(up) * tpos)]
            cv.stroke([(bx, by), (bx + side * ln * .62, by + ln * .55), (bx + side * ln, by + ln * .72)], 1.3, 0.1,
                      line + (255,))
    # crease
    if f.get('crease', True):
        cr = [(p[0], p[1] + h * (0.26 if not female else 0.30)) for p in up[int(len(up) * .30):int(len(up) * .86)]]
        cv.stroke(cr, 0.15, 0.15, mix(f['_skin'], line, .55) + (200,), wmid=0.55)
    return up


def draw_closed_eye(cv, side, cx, cy, f, happy=True):
    w, h = 15.0, 7.0
    line = f.get('line', LINE)
    if happy:
        pts = bez((cx - side * w, cy - h * .6), (cx - side * w * .5, cy + h * 1.3), (cx + side * w * .5, cy + h * 1.3),
                  (cx + side * w, cy - h * .6))
    else:
        pts = bez((cx - side * w, cy + h * .3), (cx - side * w * .5, cy - h * .9), (cx + side * w * .5, cy - h * .9),
                  (cx + side * w, cy + h * .3))
    cv.stroke(pts, 1.4, 1.4, line + (255,), wmid=3.0)
    if f.get('lash', 1) >= 2:
        ox, oy = pts[-1]
        cv.stroke([(ox - side * 1, oy + .5), (ox + side * 2.6, oy + 1.2)], 1.4, .1, line + (255,))


def draw_brow(cv, side, cx, cy, kind, col, thick=1.0):
    w = 11.5
    shapes = {
        'soft': [(-1, -.6), (-.3, 1.6), (.5, 1.6), (1, 0.0)],
        'flat': [(-1, .3), (-.3, .9), (.5, .8), (1, .5)],
        'angry': [(-1, -2.6), (-.4, -.8), (.4, 1.6), (1, 2.6)],
        'worried': [(-1, 2.4), (-.4, 2.4), (.4, .6), (1, -1.6)],
        'arch': [(-1, -1.2), (-.4, 2.6), (.5, 2.6), (1, .6)],
        'smug': [(-1, -1.4), (-.3, .4), (.5, 1.8), (1, 1.6)],
    }
    s = shapes[kind]
    pts = bez(*[(cx + side * p[0] * w, cy + p[1]) for p in s], n=24)
    cv.stroke(pts, 1.5 * thick, 0.5 * thick, col + (255,), wmid=1.9 * thick)


def draw_mouth(cv, kind, y, f):
    line = f.get('line', LINE)
    inside = (168, 60, 76)
    tongue = (255, 138, 148)
    c = (0, y)

    def arc(w, d, wmid=1.0, x=0.0, yy=None):
        yy = y if yy is None else yy
        pts = bez((x - w, yy + d * .4), (x - w * .5, yy - d), (x + w * .5, yy - d), (x + w, yy + d * .4), n=24)
        cv.stroke(pts, .35, .35, line + (255,), wmid=wmid)
        return pts
    if kind == 'smile':
        arc(5.0, 2.6, 1.1)
    elif kind == 'bigsmile':
        arc(7.5, 3.8, 1.2)
    elif kind == 'flat':
        cv.stroke([(-3.2, y), (3.2, y)], .5, .5, line + (255,), wmid=1.0)
    elif kind == 'pout':
        cv.stroke(bez((-2.2, y - .6), (-1, y + 1.0), (1, y + 1.0), (2.2, y - .6), n=12), .4, .4, line + (255,), wmid=1.0)
    elif kind == 'o':
        cv.ellipse((0, y - .5), 2.0, 2.4, line + (255,))
        cv.ellipse((0, y - .6), 1.25, 1.6, inside + (255,))
    elif kind == 'cat':
        a = bez((-6.0, y + 1.4), (-5.0, y - 2.6), (-1.0, y - 2.6), (0, y + .8), n=16)
        b = bez((0, y + .8), (1.0, y - 2.6), (5.0, y - 2.6), (6.0, y + 1.4), n=16)
        cv.stroke(a, .4, .8, line + (255,), wmid=1.05)
        cv.stroke(b, .8, .4, line + (255,), wmid=1.05)
    elif kind in ('open', 'fang', 'tongue', 'laugh'):
        w = 6.2 if kind != 'laugh' else 7.5
        top = bez((-w, y + 1.6), (-w * .5, y + 2.4), (w * .5, y + 2.4), (w, y + 1.6), n=16)
        bot = bez((w, y + 1.6), (w * .85, y - 7.0), (-w * .85, y - 7.0), (-w, y + 1.6), n=24)
        shape = top + bot
        m = cv.mask_poly(shape)
        cv.poly(shape, inside + (255,))
        cv.ellipse((0, y - 5.6), w * .62, 2.8, tongue + (255,), mask=m)
        if kind == 'fang':
            cv.poly([(-w * .62, y + 2.4), (-w * .22, y + 2.4), (-w * .42, y - 1.6)], (255, 255, 255, 255), mask=m)
        if kind == 'laugh':
            cv.poly([(-w, y + 2.6), (w, y + 2.6), (w, y + .2), (-w, y + .2)], (255, 255, 255, 255), mask=m)
        cv.stroke(shape + [shape[0]], .7, .7, line + (255,))
    elif kind == 'smirk':
        pts = bez((-4.5, y - .3), (-1.5, y - 1.8), (2.5, y - 1.6), (5.8, y + 2.2), n=20)
        cv.stroke(pts, .4, .5, line + (255,), wmid=1.15)
    elif kind == 'grin':   # wide toothy villain grin
        w = 8.0
        top = bez((-w, y + 2.6), (-w * .4, y + .6), (w * .4, y + .6), (w, y + 2.6), n=16)
        bot = bez((w, y + 2.6), (w * .6, y - 4.6), (-w * .6, y - 4.6), (-w, y + 2.6), n=20)
        shape = top + bot
        m = cv.mask_poly(shape)
        cv.poly(shape, (255, 255, 255, 255))
        for i in range(-2, 3):   # tooth gaps
            cv.stroke([(i * 2.9 + 1.45, y + 3), (i * 2.9 + 1.45, y - 5)], .3, .3, (200, 190, 205, 255), mask=m)
        cv.poly([(-w * .78, y + 2.2), (-w * .50, y + 1.4), (-w * .66, y - 1.6)], (255, 255, 255, 255))
        cv.stroke(shape + [shape[0]], .7, .7, line + (255,))
    elif kind == 'wavy':
        pts = [(x / 4, y + math.sin(x * 1.25) * .9) for x in range(-18, 19)]
        cv.stroke(pts, .5, .5, line + (255,), wmid=1.0)
    elif kind == 'tooth':   # smile with one little fang peeking out
        pts = arc(5.6, 2.8, 1.1)
        cv.poly([(2.0, y - 1.5), (3.9, y - .8), (3.0, y - 3.6)], (255, 255, 255, 255))
        cv.stroke([(2.0, y - 1.5), (3.0, y - 3.6), (3.9, y - .8)], .45, .45, line + (255,))


OVER_EXTRAS = ('scar', 'eyepatch', 'glasses', 'roundglasses')     # drawn above the eyes (own layer for expressions)


def draw_face(f, skin, parts=('base', 'eyes', 'brows', 'mouth', 'over'), transparent=False):
    """f: face spec dict. returns RGBA 512x384. parts selects layers (face_expr.py builds the expression sheets)."""
    skin = hx(skin) if isinstance(skin, str) else skin
    f = dict(f)
    f['_skin'] = skin
    cv = Canvas(None if transparent else skin)
    ey = f.get('eye_y', -12.5)
    ex = f.get('eye_x', 27.5)
    # soft face shading: warm tone toward chin / cheeks
    # blush
    b = f.get('blush', 1) if 'base' in parts else 0
    bc = hx(f.get('blush_col', '#FF7A8A'))
    if b:
        for s in (-1, 1):
            cv.ellipse((s * (ex + 9.5), ey - 21.5), 9.0, 4.8, bc + (120 if b == 1 else 150,), blur=1.6)
            if b == 2:
                for k in (-1, 0, 1):
                    x = s * (ex + 9.5) + k * 3.2
                    cv.stroke([(x + .9, ey - 19.6), (x - .9, ey - 23.4)], .5, .5, mix(bc, (220, 60, 80), .5) + (220,))
    # eyes
    kind = f.get('eye', 'round')
    for s in ((-1, 1) if 'eyes' in parts else ()):
        k = kind
        if f.get('wink') and s == f.get('wink'):
            draw_closed_eye(cv, s, s * ex, ey, f, happy=True)
        elif kind == 'happy':
            draw_closed_eye(cv, s, s * ex, ey, f, happy=not f.get('_down'))
        else:
            draw_eye(cv, s, s * ex, ey, k, f)
    # brows
    bcol = hx(f['brow_col']) if 'brow_col' in f else LINE
    e = EYES.get(kind, EYES['round'])
    by = ey + e['h'] * f.get('eye_scale', 1.0) * 1.24 + f.get('brow_dy', 4.5)
    for s in ((-1, 1) if 'brows' in parts else ()):
        draw_brow(cv, s, s * (ex + .5), by, f.get('brow', 'soft'), bcol, f.get('brow_thick', 1.0))
    # nose: tiny soft mark
    if 'base' in parts:
        cv.ellipse((0.6, ey - 20.5), .8, .55, sat_shadow(skin, .45) + (200,))
    # mouth
    if 'mouth' in parts:
        cv.xf = (f.get('mouth_scale', 1.6), f.get('mouth_y', -44.0))
        draw_mouth(cv, f.get('mouth', 'smile'), f.get('mouth_y', -44.0), f)
        cv.xf = None
    # extras
    for x in f.get('extras', ()):
        if ('over' if x in OVER_EXTRAS else 'base') not in parts:
            continue
        if x == 'freckles':
            for s in (-1, 1):
                for dx, dy in ((0, 0), (3, 1.2), (-3, 1.0), (1.5, -1.6), (-1.6, -1.4)):
                    cv.ellipse((s * (ex + 8) + dx, ey - 15.5 + dy), .6, .6, sat_shadow(skin, .5) + (220,))
        elif x == 'mole':
            cv.ellipse((ex + 9, ey - 21), .75, .75, LINE + (255,))
        elif x == 'bandaid':
            cx_, cy_ = -(ex + 11), ey - 20
            pts = [(-4.2, -1.5), (4.2, -1.5), (4.2, 1.5), (-4.2, 1.5)]
            cr, sr = math.cos(.35), math.sin(.35)
            cv.poly([(cx_ + x_ * cr - y_ * sr, cy_ + x_ * sr + y_ * cr) for x_, y_ in pts], (250, 226, 190, 255))
            cv.ellipse((cx_, cy_), 1.5, 1.4, (232, 196, 150, 255))
        elif x == 'scar':
            cv.stroke([(ex - 3, ey + 24), (ex + 1.2, ey - 21)], .5, .5, sat_shadow(skin, .5) + (255,), wmid=2.0)
        elif x == 'whiskers':
            for s in (-1, 1):
                for k in (-1, 0, 1):
                    cv.stroke([(s * (ex + 5), ey - 19 + k * 2.6), (s * (ex + 15), ey - 18 + k * 4.2)], .7, .2,
                              LINE + (230,))
        elif x == 'star':
            pts = []
            for i in range(10):
                a = math.pi / 2 + i * math.pi / 5
                r = 3.4 if i % 2 == 0 else 1.45
                pts.append((ex + 10 + r * math.cos(a), ey - 19 + r * math.sin(a)))
            cv.poly(pts, hx(f.get('mark_col', '#FFD23F')) + (255,))
        elif x == 'heart':
            pts = []
            for i in range(40):
                a = i / 40 * math.tau
                x_ = 16 * math.sin(a) ** 3
                y_ = 13 * math.cos(a) - 5 * math.cos(2 * a) - 2 * math.cos(3 * a) - math.cos(4 * a)
                pts.append((ex + 10 + x_ / 17 * 3.0, ey - 19 + y_ / 17 * 3.0))
            cv.poly(pts, hx(f.get('mark_col', '#FF4F7B')) + (255,))
        elif x == 'tear':   # villain teardrop / diamond mark under the eye
            c0 = (-(ex + 2), ey - 21)
            cv.poly([(c0[0], c0[1] + 3.4), (c0[0] + 1.7, c0[1]), (c0[0], c0[1] - 3.4), (c0[0] - 1.7, c0[1])],
                    hx(f.get('mark_col', '#7C4DFF')) + (255,))
        elif x == 'stripes':   # war-paint
            for s in (-1, 1):
                for k in (0, 1):
                    cv.stroke([(s * (ex + 4 + k * 5), ey - 16.5), (s * (ex + 7 + k * 5), ey - 21.5)], 1.5, 1.5,
                              hx(f.get('mark_col', '#FF3B5C')) + (235,))
        elif x == 'eyepatch':
            cxp = -ex
            cv.stroke([(-60, ey + 26), (60, ey - 4)], 1.6, 1.6, (40, 34, 48, 255))
            cv.ellipse((cxp, ey), 15.5, 16.5, (40, 34, 48, 255))
            cv.ellipse((cxp - 3, ey + 4), 9, 9, (64, 56, 76, 255), blur=1.5)
        elif x == 'glasses':
            col = hx(f.get('mark_col', '#3A2E4A'))
            L = cv.layer()
            d = ImageDraw.Draw(L)
            for s in (-1, 1):
                x0, y0 = cv.P(s * ex - 16.5, ey + 16.5)
                x1, y1 = cv.P(s * ex + 16.5, ey - 16.5)
                d.rounded_rectangle([x0, y0, x1, y1], radius=int(8 * PPD * SS), outline=col + (255,),
                                    width=int(1.5 * PPD * SS), fill=(255, 255, 255, 34))
            cv.comp(L)
            cv.stroke([(-(ex - 16.5), ey + 3), (ex - 16.5, ey + 3)], 1.4, 1.4, col + (255,))
            for s in (-1, 1):
                cv.stroke([(s * (ex + 16.5), ey + 3), (s * 62, ey + 6)], 1.4, 1.4, col + (255,))
        elif x == 'roundglasses':
            col = hx(f.get('mark_col', '#C9963A'))
            L = cv.layer()
            d = ImageDraw.Draw(L)
            for s in (-1, 1):
                x0, y0 = cv.P(s * ex - 17, ey + 17.5)
                x1, y1 = cv.P(s * ex + 17, ey - 17.5)
                d.ellipse([x0, y0, x1, y1], outline=col + (255,), width=int(1.3 * PPD * SS), fill=(255, 255, 255, 30))
            cv.comp(L)
            cv.stroke([(-(ex - 17), ey + 2), (ex - 17, ey + 2)], 1.2, 1.2, col + (255,))
            for s in (-1, 1):
                cv.stroke([(s * (ex + 17), ey + 3), (s * 62, ey + 6)], 1.2, 1.2, col + (255,))
    return cv.done()


def strip(draw, x0, spec, base, acc, acc2):
    """64x128 v-mapped strip at (x0,384). spec: 'flat' | 'stripes' | 'grad' | 'hem' | 'fairisle' | 'dots' | 'split' ..."""
    y0, h, w = 384, 128, 64
    kind = spec
    draw.rectangle([x0, y0, x0 + w - 1, y0 + h - 1], fill=base)
    if kind == 'stripes':
        for i in range(0, 8, 2):
            draw.rectangle([x0, y0 + i * 16 + 8, x0 + w - 1, y0 + i * 16 + 23], fill=acc)
    elif kind == 'thin':
        for i in range(8):
            draw.rectangle([x0, y0 + i * 16 + 6, x0 + w - 1, y0 + i * 16 + 10], fill=acc)
    elif kind == 'grad':
        for y in range(h):
            draw.line([x0, y0 + y, x0 + w - 1, y0 + y], fill=mix(base, acc, (y / (h - 1)) ** 1.2))
    elif kind == 'hem':
        draw.rectangle([x0, y0 + 100, x0 + w - 1, y0 + h - 1], fill=acc)
        draw.rectangle([x0, y0 + 92, x0 + w - 1, y0 + 96], fill=acc2)
    elif kind == 'chest':   # band across the chest
        draw.rectangle([x0, y0 + 34, x0 + w - 1, y0 + 58], fill=acc)
        draw.rectangle([x0, y0 + 62, x0 + w - 1, y0 + 66], fill=acc2)
    elif kind == 'fairisle':   # christmas-sweater rows
        draw.rectangle([x0, y0 + 30, x0 + w - 1, y0 + 34], fill=acc2)
        draw.rectangle([x0, y0 + 74, x0 + w - 1, y0 + 78], fill=acc2)
        for k in range(4):   # zig-zag (mirrored-u mapping makes it a continuous chevron row)
            xa = x0 + k * 16
            draw.polygon([(xa, y0 + 70), (xa + 8, y0 + 40), (xa + 16, y0 + 70)], fill=acc)
        for k in range(4):
            draw.ellipse([x0 + k * 16 + 5, y0 + 86, x0 + k * 16 + 11, y0 + 92], fill=acc)
        draw.rectangle([x0, y0 + 108, x0 + w - 1, y0 + h - 1], fill=acc)
    elif kind == 'dots':
        for j in range(6):
            for k in range(3):
                cx = x0 + 10 + k * 22 + (11 if j % 2 else 0)
                cy = y0 + 12 + j * 21
                draw.ellipse([cx - 5, cy - 5, cx + 5, cy + 5], fill=acc)
    elif kind == 'split':   # upper half base, lower half accent (two-tone)
        draw.rectangle([x0, y0 + 64, x0 + w - 1, y0 + h - 1], fill=acc)
    elif kind == 'plaid':
        for i in range(4):
            draw.rectangle([x0, y0 + i * 32 + 10, x0 + w - 1, y0 + i * 32 + 17], fill=acc)
        for k in range(2):
            draw.rectangle([x0 + k * 32 + 12, y0, x0 + k * 32 + 17, y0 + h - 1], fill=acc2)
    elif kind == 'flame':   # jagged two-tone hem
        pts = [(x0, y0 + h)]
        for k in range(5):
            pts += [(x0 + k * 16, y0 + 96), (x0 + k * 16 + 8, y0 + 62)]
        pts += [(x0 + w, y0 + h)]
        draw.polygon(pts, fill=acc)


def hair_strip(img, x0, c, tip, style='ring'):
    """hair gradient strip: root (top) -> highlight band -> body -> tips."""
    y0, h, w = 384, 128, 64
    d = ImageDraw.Draw(img)
    c, tip = hx(c), hx(tip)
    hi = light(c, .42)
    for y in range(h):
        t = y / (h - 1)
        col = mix(dark(c, .10), c, min(1, t / .12)) if t < .12 else c
        if t > .55:
            col = mix(c, tip, min(1, (t - .55) / .40) ** 1.2)
        d.line([x0, y0 + y, x0 + w - 1, y0 + y], fill=col)
    # zig-zag highlight ring (u is mirror-mapped around the head, so the teeth join up)
    L = Image.new('RGBA', (w * 4, h * 4), (0, 0, 0, 0))
    ld = ImageDraw.Draw(L)
    ya, yb = 0.20 * h * 4, 0.33 * h * 4
    pts = []
    n = 4
    for k in range(n + 1):
        pts.append((k * w * 4 / n, ya + (0 if k % 2 == 0 else 5 * 4)))
    for k in range(n, -1, -1):
        pts.append((k * w * 4 / n, yb + (10 * 4 if k % 2 == 0 else 0)))
    ld.polygon(pts, fill=hi + (235,))
    L = L.resize((w, h), Image.LANCZOS)
    img.paste(L, (x0, y0), L)


def make_atlas(av):
    """av: avatar dict (see chibi_defs). returns RGB 512x512 atlas."""
    c = av['colors']
    img = Image.new('RGB', (W, W), hx(c['skin']))
    face = draw_face(av['face'], c['skin'])
    img.paste(face.convert('RGB'), (0, 0))
    d = ImageDraw.Draw(img)
    hair_strip(img, 0, c['hair'], c.get('hair2', None) or '#%02x%02x%02x' % dark(hx(c['hair']), .22))
    a1, a2 = hx(c['accent']), hx(c['accent2'])
    strip(d, 64, av.get('top_pat', 'flat'), hx(c['top']), a1, a2)
    strip(d, 128, av.get('bottom_pat', 'flat'), hx(c['bottom']), a1, a2)
    cells = {(192, 384): hx(c['skin']), (256, 384): hx(c['shoe']), (320, 384): a1, (384, 384): a2,
             (448, 384): (255, 255, 255), (192, 448): hx(c.get('dark', '#2E2638')), (256, 448): hx(c.get('gold', '#FFC93C')),
             (320, 448): hx(c.get('hair2', c['hair'])), (384, 448): hx(c.get('extra', '#FF4F6D'))}
    for (x, y), col in cells.items():
        d.rectangle([x, y, x + 63, y + 63], fill=col)
    # sock strip (448,448) 64x64: v-mapped
    sock = hx(c.get('sock', '#FFFFFF'))
    d.rectangle([448, 448, 511, 511], fill=sock)
    sp = av.get('sock_pat', 'flat')
    if sp == 'stripes':
        for i in range(0, 8, 2):
            d.rectangle([448, 448 + i * 8, 511, 448 + i * 8 + 7], fill=a1)
    elif sp == 'top':
        d.rectangle([448, 448, 511, 448 + 12], fill=a1)
    return img


if __name__ == '__main__':
    # quick visual test:  python face_tex.py out.png
    import importlib.util, os
    here = os.path.dirname(os.path.abspath(__file__))
    spec = importlib.util.spec_from_file_location('chibi_defs', os.path.join(here, 'chibi_defs.py'))
    defs = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(defs)
    ids = sys.argv[2:] or [a['id'] for a in defs.AVATARS][:12]
    avs = [a for a in defs.AVATARS if a['id'] in ids]
    sheet = Image.new('RGB', (512 * min(6, len(avs)), 384 * ((len(avs) + 5) // 6)), (40, 40, 40))
    for i, a in enumerate(avs):
        sheet.paste(make_atlas(a).crop((0, 0, 512, 384)), ((i % 6) * 512, (i // 6) * 384))
    sheet.save(sys.argv[1])
