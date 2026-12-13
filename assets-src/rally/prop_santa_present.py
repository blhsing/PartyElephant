"""Santa's present (the parcels he drops under the ribbon parachute): a box wrapped in red tartan paper with folded, taped end flaps and
softly rounded edges, a crossed red satin ribbon, a gold satin bow (four loops, a knot and two notched tails), and a kraft-paper gift
tag with a reinforced eyelet, hung on a loop of jute twine from the knot and lying against the front. No game icon: the item boxes
(wk_gift_box_*) keep their chevron badges; this parcel is only the sky present. Origin at the centre of the base; about 0.6 m wide.
SantaFlyover scales it to its present size."""
import math
import bpy
from mathutils import Vector
import rally_real as rr
from rally_real import Geo, sweep, tex, flat

ASSET = "prop_santa_present"
BUDGET = 6000
TEXTURES = False

S = .6          # box edge
H = .5          # box height
R = .018        # edge round-off


def rounded_box(g, mat, sx, sy, sz, r):
    """A box with rounded edges and corners, base at z = 0: a cube grid whose points outside the inner box (shrunk by r) are pulled to
    distance r from it. UVs box-projected by the material tile."""
    hx, hy, hz = sx / 2, sy / 2, sz / 2
    idx = {}

    def ax(size):
        # normalised coordinates, dense over the rounded edge (the last r of each side)
        e = [0, .004, .01, .016, r, r * 2.5]
        lo = [-1 + 2 * d / size for d in e]
        mid = [-1 + 2 * (r * 2.5 + (size - r * 5) * k / 4) / size for k in range(1, 4)]
        return lo + mid + [-x for x in reversed(lo)]
    AX, AY, AZ = ax(sx), ax(sy), ax(sz)
    N = len(AX) - 1

    def vid(i, j, k):
        key = (i, j, k)
        if key not in idx:
            p = Vector((AX[i], AY[j], AZ[k]))
            # round the corners: move points inside the inner box outward by r along the offset direction
            inner = Vector((max(-1 + 2 * r / sx, min(1 - 2 * r / sx, p.x)), max(-1 + 2 * r / sy, min(1 - 2 * r / sy, p.y)),
                            max(-1 + 2 * r / sz, min(1 - 2 * r / sz, p.z))))
            q = Vector((inner.x * hx, inner.y * hy, inner.z * hz + hz))
            d = Vector(((p.x - inner.x) * hx, (p.y - inner.y) * hy, (p.z - inner.z) * hz))
            if d.length > 1e-6:
                q = q + d.normalized() * r
            idx[key] = g.vert(q)
        return idx[key]
    faces = []
    for a in range(N):
        for b in range(N):
            faces.append([(0, a, b), (0, a, b + 1), (0, a + 1, b + 1), (0, a + 1, b)])            # -X
            faces.append([(N, a, b), (N, a + 1, b), (N, a + 1, b + 1), (N, a, b + 1)])            # +X
            faces.append([(a, 0, b), (a + 1, 0, b), (a + 1, 0, b + 1), (a, 0, b + 1)])            # -Y
            faces.append([(a, N, b), (a, N, b + 1), (a + 1, N, b + 1), (a + 1, N, b)])            # +Y
            faces.append([(a, b, 0), (a, b + 1, 0), (a + 1, b + 1, 0), (a + 1, b, 0)])            # -Z
            faces.append([(a, b, N), (a + 1, b, N), (a + 1, b + 1, N), (a, b + 1, N)])            # +Z
    for f in faces:
        g.face([vid(*k) for k in f], mat)


def strip(g, mat, pts, sides, w, th=.0015, tile=.06):
    """A flat satin ribbon along pts: width w along the given side vectors, a little thickness, both faces (u across, v along)."""
    pts = [Vector(p) for p in pts]
    ws = w if isinstance(w, (list, tuple)) else [w] * len(pts)
    L = [0.0]
    for i in range(1, len(pts)):
        L.append(L[-1] + (pts[i] - pts[i - 1]).length)
    rows = []
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        sd = Vector(sides[i] if isinstance(sides, list) else sides).normalized()
        n = t.cross(sd).normalized()
        a, b = p - sd * ws[i] / 2, p + sd * ws[i] / 2
        rows.append([g.vert(a + n * th), g.vert(b + n * th), g.vert(b - n * th), g.vert(a - n * th)])
    for i in range(len(pts) - 1):
        v0, v1 = L[i] / tile, L[i + 1] / tile
        r0, r1 = rows[i], rows[i + 1]
        g.face((r0[0], r0[1], r1[1], r1[0]), mat, uvs=[(0, v0), (1, v0), (1, v1), (0, v1)])
        g.face((r0[2], r0[3], r1[3], r1[2]), mat, uvs=[(1, v0), (0, v0), (0, v1), (1, v1)])
        g.face((r0[1], r0[2], r1[2], r1[1]), mat, uvs=[(0, v0), (.05, v0), (.05, v1), (0, v1)])
        g.face((r0[3], r0[0], r1[0], r1[3]), mat, uvs=[(0, v0), (.05, v0), (.05, v1), (0, v1)])


def ribbon_band(g, mat, w, axis):
    """A satin band around the box (axis 'x' runs along X over the top and under the base), just proud of the paper, edges rounded."""
    e = .0035
    hx, z0, z1 = S / 2 + e, -e, H + e
    rc = R + e
    pts = []
    for cx, cz, a0 in ((hx - rc, z1 - rc, 0), (-hx + rc, z1 - rc, 90), (-hx + rc, z0 + rc, 180), (hx - rc, z0 + rc, 270)):
        for k in range(5):
            a = math.radians(a0 + 90 * k / 4)
            pts.append((cx + math.cos(a) * rc, cz + math.sin(a) * rc))
    pts.append(pts[0])
    P = [Vector((u, 0, z)) if axis == 'x' else Vector((0, u, z)) for u, z in pts]
    strip(g, mat, P, (0, 1, 0) if axis == 'x' else (1, 0, 0), w)


def build():
    root = rr.root(ASSET)
    paper = tex("WrapTartan", "wrap_plaid_red", tile=.17, nstr=.6, coat=.15)
    tape = flat("WrapTape", "E8E2D2", rough=.25, alpha=1.0)
    satin_r = tex("RibbonRed", "silk", tint=rr.srgb("B3121F"), tile=.06, nstr=.6)
    satin_g = tex("RibbonGold", "silk", tint=rr.srgb("D9A441"), tile=.06, nstr=.6)
    kraft = tex("TagKraft", "wrap_kraft", tile=.12, nstr=.5)
    eyelet = flat("TagEyelet", "C9B48A", rough=.5)
    twine = tex("TagTwine", "fabric", tint=rr.srgb("B08A58"), tile=.03)
    g = Geo()
    rounded_box(g, paper, S, S, H, R)
    # folded end flaps on the left and right faces: the paper overlap as thin raised triangles and a strip of tape
    for sx in (-1, 1):
        x = sx * (S / 2 + .002)
        for top in (1, -1):
            z0 = H if top > 0 else 0
            zt = H / 2 + top * .02
            vs = [g.vert((x, -S / 2 + R, z0 - top * R)), g.vert((x, S / 2 - R, z0 - top * R)), g.vert((x, 0, zt))]
            g.face(vs if (sx > 0) == (top > 0) else list(reversed(vs)), paper)
        vs = [g.vert((x + sx * .001, -.06, H / 2 - .035)), g.vert((x + sx * .001, .06, H / 2 - .035)), g.vert((x + sx * .001, .06, H / 2 + .035)),
              g.vert((x + sx * .001, -.06, H / 2 + .035))]
        g.face(vs if sx > 0 else list(reversed(vs)), tape)
    # crossed ribbon
    ribbon_band(g, satin_r, .07, 'x')
    ribbon_band(g, satin_r, .07, 'y')
    # the bow: four loops of gold satin around a knot, two notched tails lying on the lid
    top = Vector((0, 0, H + .006))
    up = Vector((0, 0, 1))
    for k in range(4):
        a = k * math.pi / 2 + math.pi / 4 + (.12 if k % 2 else -.1)
        d = Vector((math.cos(a), math.sin(a), 0))
        sd = Vector((-d.y, d.x, 0))
        L = .16 if k % 2 == 0 else .14
        pts = [top + up * .01, top + d * L * .3 + up * .075, top + d * L * .75 + up * .1, top + d * L + up * .055, top + d * L * .8 + up * .01,
               top + d * L * .35 + up * .004, top + up * .012]
        tilt = [sd + up * x for x in (0, .3, .45, .4, .2, .05, 0)]
        strip(g, satin_g, pts, tilt, [.05, .058, .062, .062, .06, .056, .05])
    sweep(g, [top + Vector((0, 0, -.002)), top + Vector((0, 0, .025)), top + Vector((0, 0, .05)), top + Vector((0, 0, .06))],
          [.028, .034, .032, .02], satin_g, sides=10)
    for sx in (-1, 1):
        d = Vector((sx * .55, -.83, 0)).normalized()
        sd = Vector((-d.y, d.x, 0))
        pts = [top + up * .01, top + d * .07 + up * .002, top + d * .15 + up * .003, top + d * .22 - up * .001]
        strip(g, satin_g, pts, [sd + up * .1 * sx, sd - up * .1 * sx, sd + up * .08 * sx, sd], .048)
        tip = pts[-1]
        side = sd * .024
        # the notched (fishtail) end
        vs = [g.vert(tip + side), g.vert(tip + d * .03 + side), g.vert(tip + d * .012), g.vert(tip + d * .03 - side), g.vert(tip - side)]
        g.face(vs if sx > 0 else list(reversed(vs)), satin_g, uvs=[(1, 0), (1, .5), (.5, .2), (0, .5), (0, 0)])
    # gift tag: a kraft card with clipped corners, front face toward -Y, leaning on the front of the box below the ribbon
    tc = Vector((.13, -S / 2 - .012, H * .55))
    tw, th = .09, .15
    lean = math.radians(8)
    outline = [(-tw / 2, -th / 2), (tw / 2, -th / 2), (tw / 2, th / 2 - .025), (tw / 2 - .025, th / 2), (-tw / 2 + .025, th / 2), (-tw / 2, th / 2 - .025)]
    rot = lambda u, v, y: tc + Vector((u, y - v * math.sin(lean), v * math.cos(lean)))
    front = [g.vert(rot(u, v, -.0015)) for u, v in outline]
    back = [g.vert(rot(u, v, .0015)) for u, v in outline]
    uv = [((u + tw / 2) / tw * .6, (v + th / 2) / th) for u, v in outline]
    g.face(front, kraft, uvs=uv)
    g.face(list(reversed(back)), kraft, uvs=list(reversed(uv)))
    for i in range(len(outline)):
        j = (i + 1) % len(outline)
        g.face((front[j], front[i], back[i], back[j]), kraft, uvs=[uv[j], uv[i], uv[i], uv[j]])
    # reinforced eyelet ring near the top and the twine loop up to the knot
    eye = rot(0, th / 2 - .022, -.0025)
    ring = [eye + Vector((math.cos(a) * .008, 0, math.sin(a) * .008)) for a in [2 * math.pi * k / 12 for k in range(13)]]
    sweep(g, ring, [.0028] * 13, eyelet, sides=4, cap=False)
    knot = top + Vector((.02, -.02, .01))
    edge_y = -S / 2 - .006
    pts = [eye, eye + Vector((-.01, -.004, .03)), Vector((.09, edge_y, H + .006)), Vector((.05, -.15, H + .012)), knot]
    sweep(g, pts, [.0022] * len(pts), twine, sides=4)
    pts = [eye, eye + Vector((.012, -.004, .028)), Vector((.12, edge_y, H + .006)), Vector((.07, -.13, H + .014)), knot + Vector((.01, 0, 0))]
    sweep(g, pts, [.0022] * len(pts), twine, sides=4)
    g.emit("Present", root)
