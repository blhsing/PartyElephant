# One-off editor used on 2026-11-29 to add the expression hooks to face_tex.py (kept for the record; idempotent).
import io, os
p = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'face_tex.py')
s = open(p, encoding='utf-8').read()
if "f.get('_st')" in s:
    print('already patched')
    raise SystemExit


def rep(a, b):
    global s
    assert a in s, a
    s = s.replace(a, b, 1)


rep("""    def __init__(self, bg):
        self.img = Image.new('RGBA', (W * SS, FACE_H * SS), bg + (255,))""",
    """    def __init__(self, bg):
        self.img = Image.new('RGBA', (W * SS, FACE_H * SS), (bg + (255,)) if bg else (0, 0, 0, 0))""")
rep("""    e = EYES[spec]
    w, h = e['w'] * f.get('eye_scale', 1.0) * 1.24, e['h'] * f.get('eye_scale', 1.0) * 1.24
""", """    e = EYES[spec]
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
""")
rep("""    icx, icy = cx + side * 0.02 * w, cy + e['iy'] * h
""", """    icx, icy = cx + side * 0.02 * w + st.get('shift', 0.0) * w, cy + (e['iy'] + st.get('dy', 0.0)) * h
""")
rep("""    cv.poly(up + sh[::-1], (196, 204, 232, 255), mask=m)
""", """    if not st.get('noshade'):
        cv.poly(up + sh[::-1], (196, 204, 232, 255), mask=m)
""")
rep("""    # eyeshadow
    if f.get('shadow'):""", """    if st.get('sparkle'):       # excited: bigger catch-lights and a four-point star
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
    if f.get('shadow'):""")
# draw_face: selectable parts
rep('''def draw_face(f, skin):
    """f: face spec dict. returns RGBA 512x384."""
    skin = hx(skin) if isinstance(skin, str) else skin
    f = dict(f)
    f['_skin'] = skin
    cv = Canvas(skin)''', '''OVER_EXTRAS = ('scar', 'eyepatch', 'glasses', 'roundglasses')     # drawn above the eyes (own layer for expressions)


def draw_face(f, skin, parts=('base', 'eyes', 'brows', 'mouth', 'over'), transparent=False):
    """f: face spec dict. returns RGBA 512x384. parts selects layers (face_expr.py builds the expression sheets)."""
    skin = hx(skin) if isinstance(skin, str) else skin
    f = dict(f)
    f['_skin'] = skin
    cv = Canvas(None if transparent else skin)''')
rep("""    b = f.get('blush', 1)
    bc = hx(f.get('blush_col', '#FF7A8A'))
    if b:""", """    b = f.get('blush', 1) if 'base' in parts else 0
    bc = hx(f.get('blush_col', '#FF7A8A'))
    if b:""")
rep("""    kind = f.get('eye', 'round')
    for s in (-1, 1):
        k = kind""", """    kind = f.get('eye', 'round')
    for s in ((-1, 1) if 'eyes' in parts else ()):
        k = kind""")
rep("""    for s in (-1, 1):
        draw_brow(cv, s, s * (ex + .5), by, f.get('brow', 'soft'), bcol, f.get('brow_thick', 1.0))
    # nose: tiny soft mark
    cv.ellipse((0.6, ey - 20.5), .8, .55, sat_shadow(skin, .45) + (200,))
    # mouth
    cv.xf = (f.get('mouth_scale', 1.6), f.get('mouth_y', -44.0))
    draw_mouth(cv, f.get('mouth', 'smile'), f.get('mouth_y', -44.0), f)
    cv.xf = None""", """    for s in ((-1, 1) if 'brows' in parts else ()):
        draw_brow(cv, s, s * (ex + .5), by, f.get('brow', 'soft'), bcol, f.get('brow_thick', 1.0))
    # nose: tiny soft mark
    if 'base' in parts:
        cv.ellipse((0.6, ey - 20.5), .8, .55, sat_shadow(skin, .45) + (200,))
    # mouth
    if 'mouth' in parts:
        cv.xf = (f.get('mouth_scale', 1.6), f.get('mouth_y', -44.0))
        draw_mouth(cv, f.get('mouth', 'smile'), f.get('mouth_y', -44.0), f)
        cv.xf = None""")
rep("""    for x in f.get('extras', ()):
        if x == 'freckles':""", """    for x in f.get('extras', ()):
        if ('over' if x in OVER_EXTRAS else 'base') not in parts:
            continue
        if x == 'freckles':""")
rep("""        elif kind == 'happy':
            draw_closed_eye(cv, s, s * ex, ey, f, happy=True)""", """        elif kind == 'happy':
            draw_closed_eye(cv, s, s * ex, ey, f, happy=not f.get('_down'))""")
# scar stays inside the eye band used by the expression sheets
rep("cv.stroke([(ex - 3, ey + 24), (ex + 1.5, ey - 25)], .5, .5, sat_shadow(skin, .5) + (255,), wmid=2.0)",
    "cv.stroke([(ex - 3, ey + 24), (ex + 1.2, ey - 21)], .5, .5, sat_shadow(skin, .5) + (255,), wmid=2.0)")
open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('patched')
