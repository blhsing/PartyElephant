"""The Jingle Pop holiday steam train (Snow Globe arena hazard): a 2-6-0 steam locomotive, its tender, an open gift wagon and a lit passenger
coach, each sized to one car slot of the sim (carLength 7 m, gap 1.2 m, track gauge 3.1 m: rails at x = +-1.55 m).

Conventions (as every rally/globe asset): 1 unit = 1 m, Z up, Blender -Y is the front (glTF +Z). The origin is on the RAIL TOP (z = 0) at the
car's centre; the body spans y = -3.3..3.3 (the loco's pilot reaches -3.8), buffers reach +-3.85 (the next car's buffers are 8.2 m away).

Node names the game uses (PopTrain.cs):
  Body                 empty: every static mesh of the car is under it
  Wheel_1..n           wheelsets (both wheels + axle), origin at the axle centre, spin about local X (forward roll = +X rotation)
  Rod_L / Rod_R        loco coupling rods, origin at the middle driver's crank pin at rest; they translate with the pin
  MainRod_L / _R       loco connecting rods, origin at the crank pin, mesh pointing forward (-Y) horizontally; the game aims them at the crosshead
  Cross_L / Cross_R    loco crossheads (+ piston rods), origin at the crosshead centre at rest; they slide along Y
  Smoke                empty at the chimney mouth (smoke puffs), Lamp: empty at the headlamp lens
Quartering: the left crank pins are on top at rest (phase 0), the right ones 90 degrees ahead (forward).

Materials: CC0 photo sets repacked by textures/build_train_textures.py (ambientCG PaintedMetal004 worn enamel, Metal027 iron, Planks037A
weathered planks) plus the shared library (wrapping papers, spruce cards, snowpack). Every paint colour shares the train_paint set and every
metal (iron, steel, brass) the train_metal set, so the game draws each as ONE surface with per-vertex tints. lod=True builds the far model:
the same silhouette from flat (vertex-coded) materials and low segment counts, wheels and rods merged into the body.
"""
import math, random
import bpy
from mathutils import Vector, Matrix
import rally_real as rr
from rally_real import Geo, lathe, sweep, blob, icos, sphere_prof, flat, tex

GAUGE_X = 1.55          # wheel tread centre (rail centre line)
HALF = 3.3              # body half length
BUF_Y = 3.85            # buffer face
CRANK = .30             # loco crank radius
DRV_R = .80             # driver radius
DRV_Y = (-1.05, .62, 2.29)
PONY_R, PONY_Y = .42, -2.72
CYL_Z, CYL_X, CYL_Y = 1.24, 1.92, -2.72
CAR_R = .46             # carriage wheel radius
BOGIE_Y, BOGIE_HALF = 2.1, .72
_LOD = [False]          # set by each builder: the far model draws plain boxes and skips the small trim


def lin(h):
    return rr.srgb(h)


def empty(name, parent, loc=(0, 0, 0)):
    o = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(o)
    o.parent = parent
    o.location = loc
    return o


# ---------------------------------------------------------------------------- materials

class Mats:
    def __init__(self, lod):
        self.lod = lod
        P = lambda nm, h: (flat("F_Paint" + nm, h, rough=.32, coat=.5) if lod else
                           tex("Paint" + nm, "train_paint", tint=lin(h), tile=1.0, coat=.45, nstr=.6))
        Mt = lambda nm, h, rough=.45: (flat("F_" + nm, h, rough=rough, metal=1.0) if lod else
                                       tex(nm, "train_metal", tint=lin(h), tile=1.0, nstr=.9))
        self.red = P("Crimson", "8E0E18")
        self.redhi = P("Scarlet", "B3141F")
        self.green = P("Pine", "0F3D26")
        self.cream = P("Cream", "E9DDC0")
        self.black = P("Black", "1C1B1D")
        self.roof = P("Roof", "2A2628")
        self.iron = Mt("Iron", "4A4643", .55)
        self.steel = Mt("Steel", "C4C7CC", .3)
        self.brass = Mt("Brass", "E8B65A", .28)
        self.copper = Mt("Copper", "D68A55", .3)
        self.planks = flat("F_Planks", "6E5038", rough=.8) if lod else tex("Planks", "train_planks", tile=2.2, nstr=1.1)
        self.coal = flat("Coal", "151416", rough=.55, metal=.2)
        self.snow = flat("F_Snow", "EEF3FA", rough=.7) if lod else rr.snowpack()
        self.glass = flat("Glass", "AFC8D8", rough=.04, alpha=.32)
        self.glow = flat("WindowGlow", "FFC878", rough=.5, emit=2.2)
        self.fire = flat("FireGlow", "FF7A22", rough=.5, emit=4.0)
        self.lens = flat("LampLens", "FFF3CF", rough=.1, emit=6.0)
        self.redlamp = flat("TailLamp", "FF2A1E", rough=.2, emit=4.0)
        self.ribbon = flat("Ribbon", "C3101C", rough=.35, coat=.6)
        self.goldribbon = flat("RibbonGold", "E7BE4E", rough=.3, metal=.7)
        self.needles = flat("F_Garland", "1E4A2C", rough=.8) if lod else rr.needles()
        self.berry = flat("Berry", "B0101A", rough=.2, coat=.8)
        self.wraps = ([flat("F_WrapRed", "B71C24", rough=.4), flat("F_WrapGreen", "1F6B3A", rough=.4), flat("F_WrapGold", "D8A73C", rough=.3, metal=.6),
                       flat("F_WrapBlue", "2A4F9A", rough=.4)] if lod else
                      [tex("WrapRed", "wrap_dots_red", tile=.6), tex("WrapGreen", "wrap_plaid_green", tile=.6), tex("WrapGold", "wrap_foil_gold", tile=.6, rough=.3, metal=.8),
                       tex("WrapNavy", "wrap_snow_navy", tile=.6), tex("WrapStripe", "wrap_stripe_red", tile=.6)])
        bulbs = ["FFE2A8", "FF4B5C", "FFC93C", "46E08A", "5CC8FF"]
        self.bulbs = [flat("Bulb_" + c, c, rough=.3, emit=4.0) for c in bulbs]


# ---------------------------------------------------------------------------- shape helpers

def rbox(g, c, size, r, mat, k=1):
    """Rounded box (cube-sphere corners): centre c, full size, corner radius r, k bevel steps per 45 degrees. Smooth custom normals.
    In the far model (_LOD) a plain box (24 vertices); boxes thinner than 3 cm are left out there."""
    if _LOD[0]:
        if min(size) < .03:
            return
        h = Vector(size) / 2
        c = Vector(c)
        for n in range(3):
            u, v = (n + 1) % 3, (n + 2) % 3
            for sg in (-1, 1):
                q = []
                for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                    d = [0, 0, 0]; d[n] = sg * h[n]; d[u] = a * h[u]; d[v] = b * h[v]
                    q.append(g.vert(c + Vector(d)))
                g.face(q if sg > 0 else q[::-1], mat, None, False)
        return
    h = [size[0] / 2, size[1] / 2, size[2] / 2]
    r = max(1e-4, min(r, h[0] * .98, h[1] * .98, h[2] * .98))
    inner = [h[0] - r, h[1] - r, h[2] - r]
    s = [math.tan(math.radians(45) * i / k) for i in range(k + 1)]
    seq = [(-1, -x) for x in reversed(s)] + [(1, x) for x in s]
    c = Vector(c)
    for n in range(3):
        u, v = (n + 1) % 3, (n + 2) % 3
        for sg in (-1, 1):
            grid = []
            for su, au in seq:
                row = []
                for sv, av in seq:
                    d = [0, 0, 0]; inn = [0, 0, 0]
                    d[n] = sg; d[u] = au; d[v] = av
                    inn[n] = sg * inner[n]; inn[u] = su * inner[u]; inn[v] = sv * inner[v]
                    dv = Vector(d).normalized()
                    row.append(g.vert(c + Vector(inn) + dv * r, dv))
                grid.append(row)
            m = len(seq)
            for i in range(m - 1):
                for j in range(m - 1):
                    q = (grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1])
                    g.face(q if sg > 0 else q[::-1], mat)


def xf(g, start, M):
    g.transform(M, start)


def lathe_ax(g, prof, mat, n, c, axis='Y', cap=False, phase=0.0, scale=(1, 1)):
    """lathe() about another axis through c: 'Y' (profile z runs toward -Y, the front), 'X' (toward +X) or 'Z'."""
    s = len(g.v)
    rows = lathe(g, prof, mat, n=n, c=(0, 0, 0), cap=cap, phase=phase, scale=scale)
    R = {'Y': Matrix.Rotation(math.radians(90), 4, 'X'), 'X': Matrix.Rotation(math.radians(90), 4, 'Y'), 'Z': Matrix.Identity(4),
         '-Y': Matrix.Rotation(math.radians(-90), 4, 'X'), '-X': Matrix.Rotation(math.radians(-90), 4, 'Y')}[axis]
    g.transform(Matrix.Translation(Vector(c)) @ R, s)
    return rows


def tube(g, pts, r, mat, sides=8, cap=True):
    sweep(g, [Vector(p) for p in pts], [r] * len(pts) if not isinstance(r, (list, tuple)) else list(r), mat, sides=sides, cap=cap)


def catenary(a, b, sag, n):
    a, b = Vector(a), Vector(b)
    return [a.lerp(b, i / n) - Vector((0, 0, sag * 4 * (i / n) * (1 - i / n))) for i in range(n + 1)]


def rivets(g, pts, r, mat, lod):
    if lod:
        return
    for p in pts:
        icos(g, p, r, mat, 0)


def prism(g, poly, x0, x1, mat):
    """Extrudes a convex (y, z) polygon along X from x0 to x1 (faces flat shaded by duplicated vertices)."""
    n = len(poly)
    A = [g.vert((x0, y, z)) for y, z in poly]
    B = [g.vert((x1, y, z)) for y, z in poly]
    g.face(A[::-1], mat, None, False)
    g.face(B, mat, None, False)
    for i in range(n):
        j = (i + 1) % n
        a0 = g.vert((x0,) + tuple(poly[i])); a1 = g.vert((x0,) + tuple(poly[j]))
        b0 = g.vert((x1,) + tuple(poly[i])); b1 = g.vert((x1,) + tuple(poly[j]))
        g.face((a0, a1, b1, b0), mat, None, False)


def snow_patch(g, x0, x1, zf, y0, y1, th, mat, seed, nx=18, ny=16, lod=False):
    """Snow lying on a roof: a lumpy sheet over x0..x1 (roof top height zf(x)), thickest in the middle, feathered to nothing at its edges."""
    from mathutils import noise as mn
    if lod:
        nx, ny = 6, 4
    rows = []
    for j in range(ny + 1):
        v = j / ny
        y = y0 + (y1 - y0) * v
        ey = min(1, min(v, 1 - v) * (y1 - y0) / .35)
        row = []
        for i in range(nx + 1):
            u = i / nx
            x = x0 + (x1 - x0) * u
            ex = (1 - (2 * u - 1) ** 2) ** .55
            nz = 1 + (0 if lod else .45 * mn.noise(Vector((x * 1.7 + seed, y * 1.3, seed * .7))))
            hgt = th * ex * (ey ** .6) * max(.2, nz)
            row.append(g.vert((x, y, zf(x) + .012 + hgt)))
        rows.append(row)
    for j in range(ny):
        for i in range(nx):
            g.face((rows[j][i], rows[j][i + 1], rows[j + 1][i + 1], rows[j + 1][i]), mat)


# ---------------------------------------------------------------------------- festive decoration

def garland(g, pts, M, lod, rng, thick=.16, bulbs=True, bulb_every=.34):
    """A fir garland along a polyline: bottle-brush rings of crossed spruce cards, fairy lights wound through it."""
    P = [Vector(p) for p in pts]
    if lod:
        sweep(g, P, [thick * .8] * len(P), M.needles, sides=5, cap=True)
        return
    L = sum((P[i + 1] - P[i]).length for i in range(len(P) - 1))
    step = .11
    n = max(2, int(L / step))
    seg = [(P[i], P[i + 1]) for i in range(len(P) - 1)]
    lens = [(b - a).length for a, b in seg]

    def at(d):
        for (a, b), l in zip(seg, lens):
            if d <= l or l == lens[-1] and (a, b) == seg[-1]:
                t = min(1, d / max(l, 1e-6))
                return a.lerp(b, t), (b - a).normalized()
            d -= l
        return P[-1], (P[-1] - P[-2]).normalized()
    for i in range(n + 1):
        p, t = at(L * i / n)
        u, v = rr.frame(t)
        for k in range(3):
            a = rng.uniform(0, math.pi) + k * math.pi / 3
            dvec = u * math.cos(a) + v * math.sin(a)
            w = thick * rng.uniform(1.6, 2.1)
            ln = thick * rng.uniform(1.5, 1.9)
            c0 = p - t * ln * .5
            c1 = p + t * ln * .5
            q = [c0 - dvec * w / 2, c0 + dvec * w / 2, c1 + dvec * w / 2, c1 - dvec * w / 2]
            nrm = (u * math.cos(a + math.pi / 2) + v * math.sin(a + math.pi / 2))
            idx = [g.vert(x, (nrm * .4 + Vector((0, 0, .9))).normalized()) for x in q]
            g.face(idx, M.needles, [(0, 0), (0, 1), (1, 1), (1, 0)])
    if bulbs:
        nb = max(1, int(L / bulb_every))
        for i in range(nb):
            p, t = at(L * (i + .5) / nb)
            u, v = rr.frame(t)
            a = i * 2.2
            icos(g, p + (u * math.cos(a) + v * math.sin(a)) * thick * .75, .035, M.bulbs[i % len(M.bulbs)], 1)


def bow(g, c, M, s=1.0, facing=Vector((0, -1, 0)), mat=None, lod=False):
    """A satin bow: two loops, a knot and two tails, facing +-Y or +-X (the face it sits on)."""
    mat = mat or M.ribbon
    if lod or _LOD[0]:
        return
    c = Vector(c)
    f = Vector(facing).normalized()
    side = Vector((0, 0, 1)).cross(f).normalized()
    up = Vector((0, 0, 1))
    sides = 4 if lod else 7
    for sg in (-1, 1):
        pts = []
        for i in range(9):
            a = 2 * math.pi * i / 8
            pts.append(c + side * sg * (.13 + .12 * math.cos(a + math.pi)) * s + up * (.07 * math.sin(a)) * s + f * .03 * s + side * sg * .12 * s)
        sweep(g, pts, [.045 * s] * len(pts), mat, sides=sides, cap=False, flat_y=.55)
        tail = [c + f * .02 * s, c + side * sg * .07 * s - up * .14 * s + f * .03 * s, c + side * sg * .12 * s - up * .3 * s + f * .02 * s]
        sweep(g, tail, [.045 * s, .04 * s, .03 * s], mat, sides=4, cap=True, flat_y=.35)
    icos(g, c + f * .03 * s, .06 * s, mat, 1)


def wreath(g, c, r, M, lod, rng, facing=Vector((0, -1, 0))):
    """A fir wreath ring facing outward (facing = its normal), berries and a bow at the bottom."""
    f = Vector(facing).normalized()
    u = Vector((0, 0, 1))
    side = u.cross(f).normalized()
    n = 18 if not lod else 10
    pts = [Vector(c) + (side * math.cos(2 * math.pi * i / n) + u * math.sin(2 * math.pi * i / n)) * r for i in range(n + 1)]
    garland(g, pts, M, lod, rng, thick=r * .22, bulbs=not lod, bulb_every=r * .9)
    if not lod:
        for i in range(7):
            a = rng.uniform(0, 2 * math.pi)
            icos(g, Vector(c) + (side * math.cos(a) + u * math.sin(a)) * r * rng.uniform(.85, 1.1) + f * r * .18, r * .06, M.berry, 1)
    bow(g, Vector(c) - u * r * .95 + f * r * .15, M, s=r * 1.6, facing=f, lod=lod)


def gift(g, c, size, yaw, M, mat, lod, ribbon=None, bowtop=True):
    """A wrapped present: rounded box, crossed ribbon bands, a bow on top."""
    s = len(g.v)
    w, d, h = size
    rbox(g, (0, 0, h / 2), (w, d, h), min(w, d, h) * .06, mat, 1)
    rib = ribbon or M.goldribbon
    t = .045 + .02 * min(w, d)
    rbox(g, (0, 0, h / 2), (t, d + .012, h + .012), .01, rib, 1)
    rbox(g, (0, 0, h / 2), (w + .012, t, h + .012), .01, rib, 1)
    if bowtop:
        bow(g, (0, 0, h + .02), M, s=min(w, d) * 1.1, facing=Vector((0, 0, 1)) if False else Vector((0, -1, 0)), mat=rib, lod=lod)
    xf(g, s, Matrix.Translation(Vector(c)) @ Matrix.Rotation(yaw, 4, 'Z'))


# ---------------------------------------------------------------------------- running gear

def wheel(g, xc, r, M, spokes, lod, tyre_mat=None, centre_mat=None, flange_in=True, boss=True, counter=None, pin=None):
    """One wheel in its wheelset's frame (axle along X at the origin), tread centre at x = xc (flange on the inner side).
    counter: angle (rad, 0 = up) of the counterweight's centre; pin: (angle, crank radius) of a crank pin on the outside."""
    sg = 1 if xc > 0 else -1
    w = .15
    tyre_mat = tyre_mat or M.steel
    centre_mat = centre_mat or M.red
    n = 14 if lod else 36
    # tyre: flange on the inner side, coned tread, chamfered outer face (profile in (radius, x along +X from inner to outer))
    xi, xo = xc - sg * w / 2, xc + sg * w / 2
    prof = [(r * .84, xi), (r + .05, xi), (r + .055, xi + sg * .02), (r + .01, xi + sg * .05), (r, xi + sg * .06), (r * .985, xo - sg * .01),
            (r * .965, xo), (r * .9, xo), (r * .88, xo - sg * .015), (r * .84, xo - sg * .015), (r * .84, xi)]
    if sg < 0:
        prof = [(a, -b) for a, b in prof]
        lathe_ax(g, [(a, b) for a, b in prof], tyre_mat, n, (0, 0, 0), axis='-X')
    else:
        lathe_ax(g, prof, tyre_mat, n, (0, 0, 0), axis='X')
    # centre: spokes (loco) or a dished plate (carriages)
    hub_r = r * .26
    xs = xc + sg * .01
    if spokes and not lod:
        for k in range(spokes):
            a = 2 * math.pi * k / spokes
            d = Vector((0, -math.sin(a), math.cos(a)))
            p0 = Vector((xs, 0, 0)) + d * hub_r * .8
            p1 = Vector((xs, 0, 0)) + d * r * .86
            sweep(g, [p0, p0.lerp(p1, .5), p1], [.045 * r / .8, .036 * r / .8, .04 * r / .8], centre_mat, sides=6, cap=False, flat_y=.7)
        # rim ring the spokes run into
        lathe_ax(g, [(r * .84, xs - .03), (r * .86, xs - .03), (r * .86, xs + .03), (r * .82, xs + .03), (r * .82, xs - .03)], centre_mat, n, (0, 0, 0), axis='X')
    else:
        dish = [(r * .84, xs - .02), (r * .8, xs + sg * .01), (r * .5, xs + sg * .035), (hub_r * 1.2, xs + sg * .02), (hub_r * 1.2, xs - sg * .03),
                (r * .5, xs - sg * .015), (r * .84, xs - sg * .04)]
        if sg < 0:
            lathe_ax(g, [(a, -b) for a, b in dish], centre_mat, n, (0, 0, 0), axis='-X')
        else:
            lathe_ax(g, dish, centre_mat, n, (0, 0, 0), axis='X')
    # hub boss and axle-end cap
    hb = [(hub_r * .9, xc - sg * .07), (hub_r * 1.05, xc - sg * .05), (hub_r, xc + sg * .06), (hub_r * .7, xc + sg * .11), (hub_r * .55, xc + sg * .14), (0.001, xc + sg * .14)]
    if sg < 0:
        lathe_ax(g, [(a, -b) for a, b in hb], centre_mat, 10 if lod else 20, (0, 0, 0), axis='-X')
    else:
        lathe_ax(g, hb, centre_mat, 10 if lod else 20, (0, 0, 0), axis='X')
    if counter is not None:
        # counterweight: a crescent between the spokes, opposite the crank
        ca = counter
        poly = []
        for i in range(9):
            a = ca - math.radians(55) + math.radians(110) * i / 8
            poly.append((-math.sin(a) * r * .83, math.cos(a) * r * .83))
        for i in range(9):
            a = ca + math.radians(50) - math.radians(100) * i / 8
            poly.append((-math.sin(a) * r * .42, math.cos(a) * r * .42))
        s = len(g.v)
        _poly_extrude(g, poly, xs - .035, xs + sg * .05, centre_mat)
    if pin is not None:
        a, rc = pin
        d = Vector((0, -math.sin(a), math.cos(a)))
        pc = d * rc
        # crank boss and pin (outside the wheel)
        cyl_x(g, pc, xc + sg * .03, xc + sg * .3, .065, M.steel, 12)
        cyl_x(g, pc, xc + sg * .02, xc + sg * .1, .11, centre_mat, 14)


def _poly_extrude(g, poly, x0, x1, mat):
    """Extrudes a simple (possibly concave crescent) (y, z) polygon along X; caps triangulated as a strip between its two arcs."""
    n = len(poly) // 2
    A0 = [g.vert((x0, y, z)) for y, z in poly]
    A1 = [g.vert((x1, y, z)) for y, z in poly]
    outer = list(range(n)); inner = list(range(n, 2 * n))[::-1]
    for i in range(n - 1):
        g.face((A0[outer[i]], A0[inner[i]], A0[inner[i + 1]], A0[outer[i + 1]]), mat, None, False)
        g.face((A1[outer[i]], A1[outer[i + 1]], A1[inner[i + 1]], A1[inner[i]]), mat, None, False)
    m = len(poly)
    for i in range(m):
        j = (i + 1) % m
        a0 = g.vert((x0,) + tuple(poly[i])); a1 = g.vert((x0,) + tuple(poly[j]))
        b0 = g.vert((x1,) + tuple(poly[i])); b1 = g.vert((x1,) + tuple(poly[j]))
        g.face((a0, b0, b1, a1), mat, None, False)


def cyl_x(g, c, x0, x1, r, mat, n=12):
    """Cylinder along X from x0 to x1 at (y, z) of c, chamfered caps."""
    if x1 < x0:
        x0, x1 = x1, x0
    ch = min(r * .25, (x1 - x0) * .25)
    prof = [(0.001, x0), (r - ch, x0), (r, x0 + ch), (r, x1 - ch), (r - ch, x1), (0.001, x1)]
    lathe_ax(g, prof, mat, n, (0, c[1], c[2]), axis='X')


def cyl_y(g, c, y0, y1, r, mat, n=12, ch=None):
    """Cylinder along Y from y0 to y1 at (x, z) of c, chamfered caps."""
    if y1 < y0:
        y0, y1 = y1, y0
    ch = ch if ch is not None else min(r * .2, (y1 - y0) * .25)
    prof = [(0.001, -y1), (r - ch, -y1), (r, -y1 + ch), (r, -y0 - ch), (r - ch, -y0), (0.001, -y0)]
    lathe_ax(g, prof, mat, n, (c[0], 0, c[2]), axis='Y')


def cyl_z(g, c, z0, z1, r, mat, n=12):
    ch = min(r * .2, (z1 - z0) * .25)
    lathe(g, [(0.001, z0), (r - ch, z0), (r, z0 + ch), (r, z1 - ch), (r - ch, z1), (0.001, z1)], mat, n=n, c=(c[0], c[1], 0))


def wheelset(parent, name, y, r, M, lod, spokes=0, pins=False, counter=False, centre_mat=None, tyre_mat=None):
    """Both wheels and the axle as one object, origin at the axle centre (y, z = r). Left crank on top, right 90 degrees ahead."""
    g = Geo()
    for sg in (-1, 1):
        ang = 0.0 if sg > 0 else math.radians(90)
        wheel(g, sg * GAUGE_X, r, M, spokes, lod, tyre_mat=tyre_mat, centre_mat=centre_mat,
              counter=(ang + math.pi) if counter else None, pin=(ang, CRANK) if pins else None)
    cyl_x(g, (0, 0, 0), -GAUGE_X + .05, GAUGE_X - .05, r * .16, M.iron, 10)
    return g.emit(name, parent, loc=(0, y, r))


def buffers(g, y_face, z, M, lod, xs=(-1.0, 1.0)):
    """Two sprung buffers (stock, plunger and a slightly convex head) on a buffer beam whose face is at |y| = HALF."""
    sg = 1 if y_face > 0 else -1
    for x in xs:
        y0 = sg * (HALF + .02)
        y1 = sg * BUF_Y
        cyl_y(g, (x, 0, z), y0, y0 + sg * .26, .13, M.iron, 10 if lod else 16)
        cyl_y(g, (x, 0, z), y0 + sg * .2, y1 - sg * .05, .075, M.steel, 8 if lod else 12)
        prof = [(0.001, 0), (.2, 0), (.215, .015), (.2, .045), (.1, .06), (0.001, .062)]
        # head: profile z runs along -Y with axis 'Y'; flip for the rear end
        lathe_ax(g, prof, M.steel, 10 if lod else 20, (x, y1 - sg * .05, z), axis='-Y' if sg > 0 else 'Y')
        if not lod:
            rbox(g, (x, y0 + sg * .02, z), (.42, .05, .36), .02, M.iron, 1)
            rivets(g, [(x + dx, y0 + sg * .05, z + dz) for dx in (-.15, .15) for dz in (-.13, .13)], .022, M.iron, lod)


def coupler(g, y_face, z, M, lod):
    sg = 1 if y_face > 0 else -1
    y0 = sg * (HALF + .02)
    rbox(g, (0, y0 + sg * .18, z), (.16, .38, .2), .04, M.iron, 1)
    if not lod:
        # hook and two chain links hanging toward the neighbour
        tube(g, [(0, y0 + sg * .36, z), (0, y0 + sg * .46, z + .02), (0, y0 + sg * .5, z + .1)], .03, M.iron, 6)
        for i in range(2):
            yc = y0 + sg * (.48 + i * .13)
            pts = [(.0 if i % 2 == 0 else .045 * math.sin(2 * math.pi * k / 10), yc + sg * .07 * math.cos(2 * math.pi * k / 10), z - .03 + (.045 * math.sin(2 * math.pi * k / 10) if i % 2 == 0 else 0)) for k in range(11)]
            sweep(g, [Vector(p) for p in pts], [.016] * 11, M.iron, sides=5, cap=False)


def underframe(g, M, lod, beam_mat=None, z=1.0, top=1.24):
    """Solebars, headstocks (buffer beams) with buffers, coupler hooks, rivet rows, steps at the corners."""
    beam_mat = beam_mat or M.red
    for sx in (-1, 1):
        rbox(g, (sx * 1.38, 0, (z + top) / 2), (.16, 2 * HALF - .2, top - z), .03, M.black, 1)
        rivets(g, [(sx * 1.47, y, top - .05) for y in [-3.0 + .3 * i for i in range(21)]], .018, M.iron, lod)
        rivets(g, [(sx * 1.47, y, z + .05) for y in [-3.0 + .3 * i for i in range(21)]], .018, M.iron, lod)
    for sy in (-1, 1):
        rbox(g, (0, sy * (HALF - .08), (z - .06 + top) / 2), (3.2, .16, top - z + .06), .03, beam_mat, 1)
        buffers(g, sy, (z + top) / 2 - .02, M, lod)
        coupler(g, sy, (z + top) / 2 - .04, M, lod)
        if not lod:
            for sx in (-1, 1):
                # corner step
                tube(g, [(sx * 1.5, sy * (HALF - .25), z), (sx * 1.5, sy * (HALF - .25), z - .38)], .02, M.iron, 5, cap=False)
                tube(g, [(sx * 1.5, sy * (HALF - .6), z), (sx * 1.5, sy * (HALF - .6), z - .38)], .02, M.iron, 5, cap=False)
                rbox(g, (sx * 1.5, sy * (HALF - .42), z - .4), (.26, .46, .04), .015, M.iron, 1)
    # cross members
    for y in (-1.3, 0, 1.3):
        rbox(g, (0, y, z + .08), (2.6, .12, .16), .02, M.black, 1)


def bogie(parent, body_g, y, M, lod, n0):
    """A diamond-frame bogie: two wheelsets (separate objects Wheel_n0, n0+1), side frames with axle boxes and leaf springs, bolster."""
    for k, dy in enumerate((-BOGIE_HALF, BOGIE_HALF)):
        if lod:
            pass
        else:
            wheelset(parent, "Wheel_%d" % (n0 + k), y + dy, CAR_R, M, lod, centre_mat=M.iron, tyre_mat=M.steel)
    g = body_g
    z = CAR_R
    for sx in (-1, 1):
        x = sx * (GAUGE_X + .2)
        # arch-bar side frame
        top = [(x, y - BOGIE_HALF - .3, z + .02), (x, y - .4, z + .32), (x, y + .4, z + .32), (x, y + BOGIE_HALF + .3, z + .02)]
        bot = [(x, y - BOGIE_HALF - .2, z - .08), (x, y - .35, z - .2), (x, y + .35, z - .2), (x, y + BOGIE_HALF + .2, z - .08)]
        tube(g, top, .055, M.iron, 6)
        tube(g, bot, .045, M.iron, 6)
        for dy in (-BOGIE_HALF, BOGIE_HALF):
            rbox(g, (x, y + dy, z), (.18, .28, .3), .04, M.iron, 1)          # axle box
            if not lod:
                lathe_ax(g, [(.075, 0), (.075, .09), (.07, .1), (0.001, .1)], M.brass, 12, (x + sx * 0, y + dy, z), axis='X' if sx > 0 else '-X')
        # leaf spring under the bolster
        for i in range(4 if not lod else 1):
            w = .7 - i * .12
            rbox(g, (x, y, z + .2 - i * .045), (.12, w, .04), .015, M.steel if i == 0 else M.iron, 1)
        rbox(g, (x, y, z + .3), (.2, .3, .2), .03, M.iron, 1)
    rbox(g, (0, y, z + .45), (2.9, .36, .2), .04, M.black, 1)              # bolster
    if lod:
        # far model: static wheels inside the body mesh
        for dy in (-BOGIE_HALF, BOGIE_HALF):
            for sg in (-1, 1):
                cyl_x(g, (0, y + dy, z), sg * (GAUGE_X - .08), sg * (GAUGE_X + .08), z, M.iron, 12)


# ---------------------------------------------------------------------------- the locomotive

def loco(asset, lod=False):
    rr.reset_cache()
    _LOD[0] = lod
    M = Mats(lod)
    rng = random.Random(7)
    root = empty(asset, None)
    body = empty("Body", root)
    g = Geo()
    n = 12 if lod else 48
    # --- frames, running board, valance
    for sx in (-1, 1):
        rbox(g, (sx * 1.05, -.2, 1.15), (.1, 6.0, 1.1), .03, M.black, 1)                     # plate frames inside the wheels
    RB_Z = 1.74
    rbox(g, (0, -1.02, RB_Z), (3.66, 4.65, .06), .02, M.black, 1)                          # running board (front of the cab)
    for sx in (-1, 1):
        rbox(g, (sx * 1.8, -1.02, RB_Z - .12), (.07, 4.65, .2), .02, M.red, 1)          # valance
        rbox(g, (sx * 1.835, -1.02, RB_Z - .12), (.012, 4.6, .03), .005, M.brass, 1)     # gold lining
    # buffer beam, buffers, coupler, pilot (cowcatcher)
    rbox(g, (0, -HALF + .02, 1.36), (3.5, .2, .5), .04, M.red, 1)
    rbox(g, (0, -HALF - .085, 1.36), (3.3, .012, .03), .005, M.brass, 1)
    buffers(g, -1, 1.32, M, lod, xs=(-1.15, 1.15))
    coupler(g, -1, 1.26, M, lod)
    for sx, lc in ((-1, M.redlamp), (1, flat("MarkerGreen", "38E070", rough=.2, emit=4.0))):
        lp = Vector((sx * 1.45, -HALF - .02, 1.78))
        rbox(g, lp, (.2, .2, .26), .04, M.black, 1)
        lathe(g, [(.1, .13), (.11, .15), (.04, .2), (0.001, .21)], M.black, n=12 if not lod else 6, c=lp)
        lathe_ax(g, [(.075, 0), (.08, .02), (0.001, .035)], lc, 12 if not lod else 6, (lp.x, lp.y - .1, lp.z), axis='Y')
        tube(g, [(lp.x, lp.y, lp.z + .2), (lp.x, lp.y, lp.z + .3)], .015, M.brass, 5)
    tip_y, tip_z = -HALF - .48, .12
    nslat = 7 if lod else 13
    for i in range(nslat):
        x = -1.45 + 2.9 * i / (nslat - 1)
        p0 = Vector((x * .55, tip_y, tip_z))
        p1 = Vector((x, -HALF + .02, 1.12))
        tube(g, [p0, p1], .035, M.red if i % 2 else M.black, 5)
    tube(g, [(-1.5, -HALF + .02, 1.11), (-.8, tip_y + .02, tip_z + .02), (.8, tip_y + .02, tip_z + .02), (1.5, -HALF + .02, 1.11)], .05, M.black, 6)
    tube(g, [(-1.55, -HALF, 1.08), (1.55, -HALF, 1.08)], .05, M.black, 6)
    # --- cylinders with steam chests, saddle under the smokebox
    for sx in (-1, 1):
        x = sx * CYL_X
        cyl_y(g, (x, 0, CYL_Z), CYL_Y - .55, CYL_Y + .55, .36, M.black, n)
        for dy in (-.55, .55):
            lathe_ax(g, [(.4, 0), (.4, .06)], M.brass, n, (x, CYL_Y + dy - (.03 if dy > 0 else -.03), CYL_Z), axis='Y')
            cyl_y(g, (x, 0, CYL_Z), CYL_Y + dy - .04, CYL_Y + dy + .04, .395, M.brass, n)
        rbox(g, (x - sx * .05, CYL_Y, CYL_Z + .48), (.5, .95, .36), .08, M.black, 2)       # steam chest
        cyl_y(g, (x, 0, CYL_Z), CYL_Y - .62, CYL_Y - .56, .3, M.steel, n)                 # front cover
        if not lod:
            for k in range(10):
                a = 2 * math.pi * k / 10
                icos(g, (x + math.cos(a) * .25, CYL_Y - .63, CYL_Z + math.sin(a) * .25), .025, M.brass, 0)
        # slide bars (crosshead guides) behind the cylinder
        for dz in (-.17, .17):
            rbox(g, (x, (CYL_Y + .55 + -.85) / 2, CYL_Z + dz), (.08, (-.85) - (CYL_Y + .55), .05), .015, M.steel, 1)
        # cylinder drain cocks / steam pipe into the smokebox
        tube(g, [(x - sx * .12, CYL_Y, CYL_Z + .6), (sx * 1.1, CYL_Y + .05, 2.3), (sx * .9, CYL_Y + .1, 2.6)], .1, M.black, 8)
    rbox(g, (0, CYL_Y, 1.45), (2.6, 1.1, .55), .1, M.black, 2)                              # saddle
    # --- smokebox, boiler, firebox
    BR = 1.1
    BZ = RB_Z + BR + .03
    SBR = BR + .07                # smokebox radius
    kb = SBR / 1.02
    dz = BZ + SBR - 3.5           # the chimney and headlamp were drawn for a smokebox top at 3.5
    SB0, SB1 = -3.22, -2.0        # smokebox y range (front, back)
    lathe_ax(g, [(BR, 2.0), (SBR, 2.0), (SBR, 3.1), (SBR - .02, 3.16), (SBR - .07, 3.2), (SBR - .22, 3.235), (.55 * kb, 3.24), (0.001, 3.24)], M.black, n, (0, 0, BZ), axis='Y')
    # boiler barrel with brass bands, tapering slightly toward the smokebox
    lathe_ax(g, [(BR, -1.3), (BR, 2.0)], M.red, n, (0, 0, BZ), axis='Y')
    for yb in (-1.85, -.95, 0.0, .95):
        lathe_ax(g, [(BR, -yb - .05), (BR + .012, -yb - .045), (BR + .018, -yb - .03), (BR + .018, -yb + .03), (BR + .012, -yb + .045), (BR, -yb + .05)], M.brass, n, (0, 0, BZ), axis='Y')
    # firebox wrapper merging into the cab front
    rbox(g, (0, 1.0, BZ - .25), (2 * BR + .1, .9, 2 * BR - .2), .45, M.red, 2)
    # smokebox door: dished, hinge straps, dart handle, number disc, a wreath
    lathe_ax(g, [(.8 * kb, 3.23), (.78 * kb, 3.26), (.62 * kb, 3.3), (.25 * kb, 3.33), (0.001, 3.34)], M.black, n, (0, 0, BZ), axis='Y')
    lathe_ax(g, [(.8 * kb, 3.25), (.83 * kb, 3.25), (.83 * kb, 3.21)], M.steel, n, (0, 0, BZ), axis='Y')
    for hz in (-.35, .35):
        rbox(g, (-.25 * kb, -3.31, BZ + hz * kb), (.95 * kb, .04, .07), .015, M.steel, 1)
    cyl_y(g, (0, 0, BZ), -3.42, -3.33, .07, M.brass, 12)
    tube(g, [(0, -3.4, BZ), (0, -3.47, BZ)], .025, M.brass, 6)
    tube(g, [(-.12, -3.47, BZ), (.12, -3.47, BZ)], .02, M.brass, 6)
    tube(g, [(0, -3.45, BZ - .14), (0, -3.45, BZ + .14)], .02, M.brass, 6)
    rivets(g, [(math.cos(a) * (SBR - .03), -2.05, BZ + math.sin(a) * (SBR - .03)) for a in [2 * math.pi * i / 28 for i in range(28)]] +
           [(math.cos(a) * (SBR - .02), -3.12, BZ + math.sin(a) * (SBR - .02)) for a in [2 * math.pi * i / 28 for i in range(28)]], .024, M.iron, lod)
    wreath(g, (0, -3.45, BZ - .1), .42 * kb, M, lod, rng)
    # --- chimney (capped, flared), headlamp, domes, bell, whistle, safety valves, sand pipes
    ST_Y = -2.62
    st_prof = [(r, z + dz) for r, z in [(.42, 3.2), (.46, 3.32), (.4, 3.36), (.33, 3.45), (.3, 3.7), (.31, 4.1), (.34, 4.3), (.42, 4.42), (.47, 4.48),
               (.47, 4.55), (.43, 4.58), (.36, 4.56), (.33, 4.3)]]
    lathe(g, st_prof, M.black, n=n, c=(0, ST_Y, 0))
    lathe(g, [(.471, 4.47 + dz), (.476, 4.5 + dz), (.476, 4.53 + dz), (.471, 4.56 + dz)], M.brass, n=n, c=(0, ST_Y, 0))
    lathe(g, [(.33, 4.3 + dz), (0.001, 4.29 + dz)], M.coal, n=16 if not lod else 8, c=(0, ST_Y, 0))
    empty("Smoke", root, (0, ST_Y, 4.62 + dz))
    # headlamp on a bracket ahead of the chimney
    HL = Vector((0, -3.12, 3.72 + dz))
    rbox(g, HL, (.58, .52, .55), .09, M.black, 2)
    rbox(g, HL + Vector((0, 0, .33)), (.4, .38, .14), .05, M.black, 1)
    cyl_z(g, HL + Vector((0, 0, .38)), 0, .18, .07, M.black, 10)
    lathe_ax(g, [(.21, 0), (.235, 0), (.235, .05), (.2, .05)], M.brass, 24 if not lod else 10, (0, HL.y - .26, HL.z), axis='Y')
    lathe_ax(g, [(.2, .01), (.12, .035), (0.001, .04)], M.lens, 20 if not lod else 8, (0, HL.y - .27, HL.z), axis='Y')
    rbox(g, HL + Vector((0, .1, -.34)), (.3, .3, .16), .04, M.black, 1)
    empty("Lamp", root, (0, HL.y - .32, HL.z))
    if not lod:
        bow(g, HL + Vector((0, -.27, .31)), M, s=.9)
    # steam dome (brass) and sand dome (paint with a brass cap)
    for yd, mat, cap, k in ((-1.05, M.brass, None, 1.0), (.25, M.red, M.brass, .8)):
        prof = [(.5 * k, BR - .2), (.44 * k, BR + .0), (.38 * k, BR + .08), (.36 * k, BR + .1), (.355 * k, BR + .36 * k), (.32 * k, BR + .44 * k),
                (.24 * k, BR + .5 * k), (.12 * k, BR + .54 * k), (0.001, BR + .55 * k)]
        lathe(g, prof, mat, n=n, c=(0, yd, BZ))
        lathe(g, [(.37 * k, BR + .06), (.385 * k, BR + .075), (.385 * k, BR + .11), (.36 * k, BR + .125)], M.brass, n=n, c=(0, yd, BZ))
        if cap:
            lathe(g, [(.25 * k, BR + .49 * k), (.27 * k, BR + .51 * k), (.14 * k, BR + .58 * k), (0.001, BR + .59 * k)], cap, n=n, c=(0, yd, BZ))
    # bell in a yoke between the domes
    BY, BZb = -.4, BZ + BR + .45
    lathe(g, [(.17, .0), (.22, -.02), (.24, 0), (.2, .05), (.16, .2), (.14, .36), (.1, .42), (0.001, .42)], M.brass, n=24 if not lod else 10, c=(0, BY, BZb - .2))
    for sx in (-1, 1):
        tube(g, [(sx * .3, BY, BZ + BR - .05), (sx * .3, BY, BZb + .15), (0, BY, BZb + .3)], .03, M.brass, 6)
    # whistle and safety valves on the firebox top, in front of the cab
    lathe(g, [(.05, 0), (.06, .05), (.06, .35), (.075, .38), (.04, .45), (0.001, .46)], M.brass, n=14 if not lod else 8, c=(.35, 1.05, BZ + BR - .4))
    for sx in (-1, 1):
        lathe(g, [(.08, 0), (.07, .15), (.09, .18), (.05, .24), (0.001, .25)], M.brass, n=12 if not lod else 6, c=(sx * .18, 1.15, BZ + BR - .4))
    # handrails on stanchions along the boiler, sand pipes, injector pipes (copper)
    for sx in (-1, 1):
        rail = [(sx * (BR + .1), y, BZ + .32) for y in (-2.0, -1.0, 0.0, .8)]
        tube(g, rail, .022, M.brass, 6)
        for y in (-1.95, -1.0, 0.0, .78):
            tube(g, [(sx * (BR + .1), y, BZ + .32), (sx * (BR - .02), y, BZ + .28)], .018, M.brass, 5)
        tube(g, [(sx * .95, .6, 2.05), (sx * .95, -1.9, 2.05)], .035, M.copper, 6)
        for y in (-1.5, -.5, .5):
            icos(g, (sx * math.sqrt(BR * BR - .04), y, BZ - .2), .035, M.brass, 1)                                    # washout plugs
    # --- cab
    C0, C1 = 1.42, 3.28            # cab y range
    CZ0, CZ1 = RB_Z, 4.25          # floor to eaves
    CW = 1.55
    WIN_Z0, WIN_Z1 = 2.95, 3.8
    rbox(g, (0, (C0 + C1) / 2, RB_Z - .02), (3.3, C1 - C0, .08), .02, M.black, 1)               # cab floor plate
    for sx in (-1, 1):
        x = sx * CW
        # lower panel, window posts, upper strip (the window is an opening with glass)
        rbox(g, (x, (C0 + C1) / 2, (CZ0 + WIN_Z0) / 2), (.1, C1 - C0, WIN_Z0 - CZ0), .04, M.red, 2)
        rbox(g, (x, C0 + .18, (WIN_Z0 + WIN_Z1) / 2), (.1, .36, WIN_Z1 - WIN_Z0), .03, M.red, 1)
        rbox(g, (x, C1 - .35, (WIN_Z0 + WIN_Z1) / 2), (.1, .7, WIN_Z1 - WIN_Z0), .03, M.red, 1)
        rbox(g, (x, (C0 + C1) / 2, (WIN_Z1 + CZ1) / 2), (.1, C1 - C0, CZ1 - WIN_Z1), .03, M.red, 1)
        # window frame (brass), sash bar, glass
        wy0, wy1 = C0 + .36, C1 - .7
        for zz in (WIN_Z0, WIN_Z1):
            rbox(g, (x + sx * .055, (wy0 + wy1) / 2, zz), (.04, wy1 - wy0 + .06, .06), .015, M.brass, 1)
        for yy in (wy0, wy1, (wy0 + wy1) / 2):
            rbox(g, (x + sx * .055, yy, (WIN_Z0 + WIN_Z1) / 2), (.04, .06, WIN_Z1 - WIN_Z0), .015, M.brass, 1)
        rbox(g, (x, (wy0 + wy1) / 2, (WIN_Z0 + WIN_Z1) / 2), (.02, wy1 - wy0, WIN_Z1 - WIN_Z0), .005, M.glass, 1)
        # gold lining on the lower panel, brass number plate, a little wreath under the window
        for zz in (CZ0 + .18, WIN_Z0 - .12):
            rbox(g, (x + sx * .052, (C0 + C1) / 2, zz), (.012, C1 - C0 - .3, .025), .005, M.brass, 1)
        for yy in (C0 + .15, C1 - .15):
            rbox(g, (x + sx * .052, yy, (CZ0 + WIN_Z0) / 2 + .03), (.012, .025, WIN_Z0 - CZ0 - .27), .005, M.brass, 1)
        rbox(g, (x + sx * .06, (C0 + C1) / 2, (CZ0 + WIN_Z0) / 2 + .03), (.03, .7, .34), .1, M.brass, 2)
        rbox(g, (x + sx * .075, (C0 + C1) / 2, (CZ0 + WIN_Z0) / 2 + .03), (.01, .58, .24), .07, M.red, 1)
        # cab-side grab rails and steps
        tube(g, [(x + sx * .08, C1 - .04, RB_Z + .1), (x + sx * .08, C1 - .04, 3.44)], .022, M.brass, 6)
        tube(g, [(x + sx * .08, C0 + .05, RB_Z + .1), (x + sx * .08, C0 + .05, 3.44)], .022, M.brass, 6)
        if not lod:
            rbox(g, (sx * 1.75, C1 - .2, .95), (.36, .32, .04), .01, M.iron, 1)
            tube(g, [(sx * 1.62, C1 - .35, RB_Z - .04), (sx * 1.62, C1 - .35, .93)], .02, M.iron, 5, cap=False)
            tube(g, [(sx * 1.88, C1 - .35, RB_Z - .04), (sx * 1.88, C1 - .35, .93)], .02, M.iron, 5, cap=False)
    # front wall (spectacle plate) around the boiler with two round windows, rear wall with the door opening
    rbox(g, (0, C0, (CZ0 + CZ1) / 2), (2 * CW + .1, .1, CZ1 - CZ0), .04, M.red, 2)
    for sx in (-1, 1):
        lathe_ax(g, [(.2, 0), (.26, 0), (.27, .03), (.26, .07), (.2, .07)], M.brass, 24 if not lod else 10, (sx * 1.05, C0 - .09, 3.86), axis='Y')
        lathe_ax(g, [(.205, .0), (0.001, .0)], M.glass, 20 if not lod else 8, (sx * 1.05, C0 - .06, 3.86), axis='Y')
    for sx in (-1, 1):
        rbox(g, (sx * 1.05, C1, (CZ0 + CZ1) / 2), (1.0, .1, CZ1 - CZ0), .04, M.red, 2)
    rbox(g, (0, C1, CZ1 - .25), (1.2, .1, .5), .03, M.red, 1)
    # backhead seen through the windows: firebox door glowing, brass gauges, the water glass
    rbox(g, (0, C0 + .1, 2.6), (1.7, .06, 1.6), .1, M.black, 1)
    rbox(g, (0, C0 + .14, 2.2), (.5, .03, .36), .04, M.fire, 1)
    for gx in (-.35, .35):
        lathe_ax(g, [(.1, 0), (.11, .02), (.1, .04), (0.001, .045)], M.brass, 14 if not lod else 6, (gx, C0 + .14, 3.15), axis='-Y')
    # roof: an arched sheet with a rain strip, overhanging front and back, a snow cap on top
    RY0, RY1 = C0 - .15, C1 + .3
    arc = []
    na = 10 if lod else 18
    for i in range(na + 1):
        t = -1 + 2 * i / na
        x = t * (CW + .18)
        arc.append((x, CZ1 + .32 * (1 - t * t) + .02))
    rows = []
    for yy in (RY0, RY0 + .04, RY1 - .04, RY1):
        row_t, row_b = [], []
        for x, z in arc:
            inset = .0 if yy in (RY0 + .04, RY1 - .04) else .03
            row_t.append(g.vert((x * (1 - inset * .2), yy, z + .06 - inset)))
            row_b.append(g.vert((x * (1 - inset * .2), yy, z - .0 - inset * .3)))
        rows.append((row_t, row_b))
    for (at, ab), (bt, bb) in zip(rows[:-1], rows[1:]):
        for i in range(na):
            g.face((at[i], at[i + 1], bt[i + 1], bt[i]), M.roof)
            g.face((ab[i + 1], ab[i], bb[i], bb[i + 1]), M.roof)
    for (rt, rb), fl in ((rows[0], False), (rows[-1], True)):
        for i in range(na):
            f = (rt[i], rb[i], rb[i + 1], rt[i + 1])
            g.face(f[::-1] if fl else f, M.roof)
    for side in (0, na):
        for (at, ab), (bt, bb) in zip(rows[:-1], rows[1:]):
            f = (at[side], ab[side], bb[side], bt[side])
            g.face(f if side == na else f[::-1], M.roof)
    # snow on the roof: a soft lumpy pillow, thicker in the middle
    hwr = CW + .18
    snow_patch(g, -hwr * .94, hwr * .94, lambda x: CZ1 + .32 * (1 - (x / hwr) ** 2) + .08, RY0 + .08, RY1 - .08, .16, M.snow, 3, lod=lod)
    # --- festive: garland swags along the boiler handrails with bows at the stanchions, a garland over the cab windows
    for sx in (-1, 1):
        ys = (-1.95, -1.0, 0.0, .78)
        for a, b in zip(ys[:-1], ys[1:]):
            pa = (sx * (BR + .13), a, BZ + .3)
            pb = (sx * (BR + .13), b, BZ + .3)
            garland(g, catenary(pa, pb, .28, 8), M, lod, rng, thick=.12)
        for y in ys:
            bow(g, (sx * (BR + .16), y, BZ + .32), M, s=.75, facing=Vector((sx, 0, 0)), lod=lod)
        # cab: swag under the eaves and bows at the corners
        garland(g, catenary((sx * (CW + .1), C0 + .05, CZ1 + .05), (sx * (CW + .1), C1 - .05, CZ1 + .05), .3, 12), M, lod, rng, thick=.12)
        bow(g, (sx * (CW + .14), C0 + .03, CZ1 + .02), M, s=.9, facing=Vector((sx, 0, 0)), lod=lod)
        bow(g, (sx * (CW + .14), C1 - .03, CZ1 + .02), M, s=.9, facing=Vector((sx, 0, 0)), lod=lod)
    # along the buffer beam: lights strung across the front
    garland(g, catenary((-1.6, -HALF - .13, 1.56), (1.6, -HALF - .13, 1.56), .14, 14), M, lod, rng, thick=.1)
    # rear: drawbar and buffers to the tender
    rbox(g, (0, HALF - .05, 1.4), (3.2, .16, .7), .04, M.red, 1)
    buffers(g, 1, 1.15, M, lod, xs=(-1.05, 1.05))
    coupler(g, 1, 1.1, M, lod)
    g.emit("LocoBody", body)
    # --- running gear: pony truck, three coupled drivers, rods, crossheads
    if lod:
        wg = Geo()
        for yy, r in [(PONY_Y, PONY_R)] + [(y, DRV_R) for y in DRV_Y]:
            for sg in (-1, 1):
                cyl_x(wg, (0, yy, r), sg * (GAUGE_X - .08), sg * (GAUGE_X + .08), r, M.red if r > .5 else M.iron, 14)
                cyl_x(wg, (0, yy, r), sg * (GAUGE_X - .085), sg * (GAUGE_X + .085), r * .5, M.steel, 8)
        for sg in (-1, 1):
            rbox(wg, (sg * 1.73, (DRV_Y[0] + DRV_Y[2]) / 2, DRV_R + CRANK * (1 if sg > 0 else 0)), (.06, DRV_Y[2] - DRV_Y[0] + .3, .12), .03, M.steel, 1)
        wg.emit("Running", body)
        return root
    wheelset(root, "Wheel_1", PONY_Y, PONY_R, M, lod, spokes=8, centre_mat=M.red)
    for i, y in enumerate(DRV_Y):
        wheelset(root, "Wheel_%d" % (i + 2), y, DRV_R, M, lod, spokes=14, pins=True, counter=True, centre_mat=M.red)
    # pony truck frame (static)
    pg = Geo()
    for sx in (-1, 1):
        rbox(pg, (sx * 1.25, PONY_Y, PONY_R + .1), (.1, 1.0, .22), .03, M.black, 1)
        rbox(pg, (sx * 1.25, PONY_Y, PONY_R), (.2, .24, .26), .04, M.black, 1)
    g2 = pg
    g2.emit("PonyFrame", body)
    # coupling rods (one per side) through the three crank pins, origin at the middle pin
    for sg, side in ((1, "L"), (-1, "R")):
        ang = 0.0 if sg > 0 else math.radians(90)
        pin = Vector((0, -math.sin(ang) * CRANK, math.cos(ang) * CRANK))
        P0 = Vector((sg * 1.75, DRV_Y[1], DRV_R)) + pin
        rg = Geo()
        x = 0
        y0, y1 = DRV_Y[0] - DRV_Y[1], DRV_Y[2] - DRV_Y[1]
        # fish-bellied bar with bosses round each pin
        rbox(rg, (x, (y0 + y1) / 2, 0), (.06, y1 - y0, .12), .025, M.steel, 1)
        rbox(rg, (x, (y0 + y1) / 2, -.03), (.055, (y1 - y0) * .6, .1), .025, M.steel, 1)
        for yy in (y0, 0, y1):
            lathe_ax(rg, [(0.001, -.04), (.1, -.04), (.11, -.02), (.11, .02), (.1, .04), (0.001, .04)], M.steel, 16, (x, yy, 0), axis='X')
            lathe_ax(rg, [(.05, .0), (.05, .05), (0.001, .05)], M.brass, 10, (x, yy, 0), axis='X' if sg > 0 else '-X')
        rg.emit("Rod_" + side, root, loc=tuple(P0))
        # connecting rod: origin at the middle pin, pointing forward (-Y); the crosshead sits at CYL_Z ahead
        CX = Vector((sg * CYL_X, CYL_Y + .55 + .45, CYL_Z))   # crosshead centre at rest
        L = (CX - Vector((CX.x, P0.y, P0.z))).length
        mg = Geo()
        xm = sg * .1
        rbox(mg, (xm, -L / 2, 0), (.05, L - .1, .1), .025, M.steel, 1)
        rbox(mg, (xm, -L * .45, 0), (.045, L * .55, .13), .03, M.steel, 1)
        lathe_ax(mg, [(0.001, -.035), (.13, -.035), (.14, 0), (.13, .035), (0.001, .035)], M.steel, 16, (xm, 0, 0), axis='X')
        lathe_ax(mg, [(0.001, -.03), (.08, -.03), (.08, .03), (0.001, .03)], M.steel, 12, (xm, -L, 0), axis='X')
        mobj = mg.emit("MainRod_" + side, root, loc=tuple(Vector((P0.x, P0.y, P0.z))))
        dzr = CX.z - P0.z
        mobj.rotation_euler = (-math.asin(max(-1, min(1, dzr / L))), 0, 0)
        # crosshead block + piston rod into the cylinder, origin at the crosshead
        cg = Geo()
        rbox(cg, (0, 0, 0), (.16, .34, .26), .04, M.steel, 1)
        rbox(cg, (0, 0, 0), (.2, .22, .12), .03, M.brass, 1)
        cyl_y(cg, (0, 0, 0), -.95, 0, .05, M.steel, 10)
        cg.emit("Cross_" + side, root, loc=tuple(CX))
    return root


# ---------------------------------------------------------------------------- the tender

def tender(asset, lod=False):
    rr.reset_cache()
    _LOD[0] = lod
    M = Mats(lod)
    rng = random.Random(11)
    root = empty(asset, None)
    body = empty("Body", root)
    g = Geo()
    underframe(g, M, lod, beam_mat=M.red, z=1.0, top=1.24)
    bogie(root, g, -BOGIE_Y, M, lod, 1)
    bogie(root, g, BOGIE_Y, M, lod, 3)
    # water tank: rounded, with a flared coal bunker on top; gold lining panels; rivet rows
    T0, T1 = 1.24, 2.85
    rbox(g, (0, 0, (T0 + T1) / 2), (3.0, 6.3, T1 - T0), .16, M.red, 2)
    for sx in (-1, 1):
        x = sx * 1.505
        for zz in (T0 + .2, T1 - .2):
            rbox(g, (x, 0, zz), (.012, 5.6, .03), .005, M.brass, 1)
        for yy in (-2.8, 2.8):
            rbox(g, (x, yy, (T0 + T1) / 2), (.012, .03, T1 - T0 - .37), .005, M.brass, 1)
        rivets(g, [(sx * 1.5, y, T1 - .06) for y in [-3.0 + .25 * i for i in range(25)]], .02, M.red, lod)
        # flare: an outward-leaning coal rail along the top
        s = len(g.v)
        rbox(g, (sx * 1.56, -.35, T1 + .25), (.08, 5.0, .5), .03, M.red, 1)
        xf(g, s, Matrix.Translation(Vector((sx * 1.56, -.35, T1))) @ Matrix.Rotation(-sx * math.radians(14), 4, 'Y') @ Matrix.Translation(Vector((-sx * 1.56, .35, -T1))))
        tube(g, [(sx * 1.66, -2.85, T1 + .48), (sx * 1.66, 2.15, T1 + .48)], .035, M.brass, 6)
        # step and grab rails at the front corners
        tube(g, [(sx * 1.55, -3.15, 1.3), (sx * 1.55, -3.15, 2.7)], .022, M.brass, 6)
    rbox(g, (0, -2.88, T1 + .2), (3.1, .1, .4), .03, M.red, 1)
    # coal: a heap of lumps under a blanket of snow
    from mathutils import noise as mn
    CY0, CY1 = -2.82, 1.3
    def heap(x, y):
        u = x / 1.48; v = (y - (CY0 + CY1) / 2) / ((CY1 - CY0) / 2)
        d = max(0.0, 1 - u * u) ** .7 * max(0.0, 1 - v ** 6) ** .5
        return T1 + .02 + .62 * d * (1 + .18 * mn.noise(Vector((x * 2.1, y * 2.1, 5))))
    snow_patch(g, -1.48, 1.48, lambda x: T1 + .02, CY0, CY1, 0.0, M.coal, 5, nx=1, ny=1)
    rows = []
    nx, ny = (8, 10) if lod else (26, 34)
    for j in range(ny + 1):
        y = CY0 + (CY1 - CY0) * j / ny
        rows.append([g.vert((-1.48 + 2.96 * i / nx, y, heap(-1.48 + 2.96 * i / nx, y))) for i in range(nx + 1)])
    for j in range(ny):
        for i in range(nx):
            g.face((rows[j][i], rows[j][i + 1], rows[j + 1][i + 1], rows[j + 1][i]), M.coal)
    if not lod:
        for i in range(70):
            x, y = rng.uniform(-1.35, 1.35), rng.uniform(CY0 + .1, CY1 - .1)
            blob(g, (x, y, heap(x, y) + .02), (rng.uniform(.07, .14),) * 3, M.coal, subdiv=1, amp=.4, freq=4, seed=i + 20)
    # the snow blanket: drifted over the top of the heap, coal showing at the flanks
    srows = []
    for j in range(ny + 1):
        v = j / ny
        y = CY0 + .25 + (CY1 - CY0 - .5) * v
        row = []
        for i in range(nx + 1):
            u = i / nx
            x = -1.25 + 2.5 * u
            e = (1 - (2 * u - 1) ** 2) ** .6 * min(1, min(v, 1 - v) * 6)
            t = .22 * e * (1 + (0 if lod else .6 * mn.noise(Vector((x * 1.6, y * 1.6, 9))))) - .05
            row.append(g.vert((x, y, heap(x, y) + max(-.06, t))))
        srows.append(row)
    for j in range(ny):
        for i in range(nx):
            g.face((srows[j][i], srows[j][i + 1], srows[j + 1][i + 1], srows[j + 1][i]), M.snow)
    # rear deck: water filler, tool boxes, ladder, tail lamps, a stack of presents
    cyl_z(g, (0, 2.5, 0), T1, T1 + .24, .36, M.black, 24 if not lod else 10)
    lathe(g, [(.38, T1 + .24), (.38, T1 + .28), (.3, T1 + .33), (0.001, T1 + .34)], M.black, n=24 if not lod else 10, c=(0, 2.5, 0))
    for sx in (-1, 1):
        rbox(g, (sx * 1.0, 2.55, T1 + .18), (.8, .5, .36), .05, M.black, 1)
        rbox(g, (sx * 1.25, HALF - .02, 2.55), (.2, .14, .24), .04, M.black, 1)
        lathe_ax(g, [(.08, 0), (.07, .015), (0.001, .02)], M.redlamp, 12, (sx * 1.25, HALF + .07, 2.55), axis='-Y')
    for sx in (-.45, .45):
        tube(g, [(sx, HALF + .06, 1.3), (sx, HALF + .06, T1 + .3)], .025, M.iron, 6)
    for k in range(6):
        tube(g, [(-.45, HALF + .06, 1.45 + k * .27), (.45, HALF + .06, 1.45 + k * .27)], .02, M.iron, 5)
    for i, (gx, gy, gz, w, d, h, a) in enumerate([(-.6, 1.62, 0, .7, .6, .5, .2), (.55, 1.68, 0, .55, .55, .62, -.3), (-.55, 1.62, .5, .45, .45, .4, .6),
                                                   (.5, 1.7, .62, .38, .38, .32, -.1)]):
        gift(g, (gx, gy, T1 + gz), (w, d, h), a, M, M.wraps[i % len(M.wraps)], lod, ribbon=M.ribbon if i % 2 else None)
    # festive: garland swags along both coal rails with bulbs, bows at the posts, a wreath on the rear
    for sx in (-1, 1):
        ys = (-2.8, -1.1, .6, 2.2)
        for a, b in zip(ys[:-1], ys[1:]):
            garland(g, catenary((sx * 1.7, a, T1 + .45), (sx * 1.7, b, T1 + .45), .4, 10), M, lod, rng, thick=.13)
        for y in ys:
            bow(g, (sx * 1.74, y, T1 + .45), M, s=.85, facing=Vector((sx, 0, 0)), lod=lod)
    wreath(g, (0, HALF + .08, 2.1), .4, M, lod, rng, facing=Vector((0, 1, 0)))
    g.emit("TenderBody", body)
    return root


# ---------------------------------------------------------------------------- the gift wagon (open car)

def gifts(asset, lod=False):
    rr.reset_cache()
    _LOD[0] = lod
    M = Mats(lod)
    rng = random.Random(23)
    root = empty(asset, None)
    body = empty("Body", root)
    g = Geo()
    underframe(g, M, lod, beam_mat=M.green, z=1.0, top=1.24)
    bogie(root, g, -BOGIE_Y, M, lod, 1)
    bogie(root, g, BOGIE_Y, M, lod, 3)
    F = 1.24
    rbox(g, (0, 0, F + .04), (3.06, 6.5, .08), .02, M.planks, 1)                              # floor
    WZ = 2.35                                                                                # side top
    for sx in (-1, 1):
        rbox(g, (sx * 1.5, 0, (F + WZ) / 2), (.1, 6.5, WZ - F), .03, M.planks, 1)
    for sy in (-1, 1):
        rbox(g, (0, sy * 3.22, (F + WZ) / 2), (3.06, .1, WZ - F), .03, M.planks, 1)
    # iron stakes, corner posts and straps, a painted top rail
    for sx in (-1, 1):
        for y in (-3.2, -2.1, -1.05, 0, 1.05, 2.1, 3.2):
            rbox(g, (sx * 1.57, y, (F + WZ) / 2 - .02), (.07, .12, WZ - F + .06), .025, M.green, 1)
            rivets(g, [(sx * 1.61, y, zz) for zz in (F + .2, (F + WZ) / 2, WZ - .2)], .02, M.iron, lod)
        for zz in (F + .15, WZ - .1):
            rbox(g, (sx * 1.56, 0, zz), (.04, 6.5, .08), .015, M.iron, 1)
        rbox(g, (sx * 1.53, 0, WZ + .04), (.18, 6.62, .09), .03, M.green, 1)
        rbox(g, (sx * 1.625, 0, WZ + .04), (.01, 6.5, .02), .004, M.brass, 1)
    for sy in (-1, 1):
        rbox(g, (0, sy * 3.27, WZ + .04), (3.2, .16, .09), .03, M.green, 1)
        for zz in (F + .15, WZ - .1):
            rbox(g, (0, sy * 3.29, zz), (3.06, .04, .08), .015, M.iron, 1)
    # the load: a decorated fir in the middle, presents piled around it
    if not lod:
        t = empty("TreeRoot", body, (0, 0, F + .08))
        rr.spruce(t, H=2.4, R=.85, seed=4, snow=.35, whorl_gap=.32, per=(5, 6), lit=True, deco={'baubles': 9, 'bauble_r': .07, 'colours': ["B3121E", "D4A62A", "C9CED6"]}, inner=False, pillows=False)
        lathe(g, [(.32, 0), (.34, .3), (.3, .32), (0.001, .32)], M.red, n=16, c=(0, 0, F + .08))     # tree tub
        # star on top
        sg = Geo()
        pts = []
        for i in range(10):
            a = math.pi / 2 + i * math.pi / 5
            rad = .16 if i % 2 == 0 else .07
            pts.append((math.cos(a) * rad, math.sin(a) * rad))
        prism(sg, pts, -.025, .025, flat("Star", "FFD45A", rough=.25, metal=.8, emit=1.5))
        xf(sg, 0, Matrix.Translation(Vector((0, 0, F + 2.62))))
        g.extend(sg)
    else:
        lathe(g, [(.6, 0), (.75, .4), (.45, 1.1), (.25, 1.8), (0.001, 2.4)], M.needles, n=8, c=(0, 0, F + .08))
    sizes = []
    rng2 = random.Random(5)
    places = [(-1.0, -2.5), (.2, -2.6), (1.0, -2.2), (-.9, -1.5), (.9, -1.2), (-1.0, -.4), (1.05, .1), (-.95, .8), (.95, 1.2), (-.9, 1.9), (.4, 2.5),
              (-.4, 2.6), (1.0, 2.4), (.0, -1.75), (0, 1.7)]
    for i, (x, y) in enumerate(places):
        w = rng2.uniform(.6, .95); d = rng2.uniform(.55, .9); h = rng2.uniform(.45, .85)
        gift(g, (x, y, F + .08), (w, d, h), rng2.uniform(-.4, .4), M, M.wraps[i % len(M.wraps)], lod, ribbon=M.ribbon if i % 3 == 0 else None)
        if i % 3 == 1:
            w2, d2, h2 = w * .7, d * .7, rng2.uniform(.3, .45)
            gift(g, (x + rng2.uniform(-.1, .1), y + rng2.uniform(-.1, .1), F + .08 + h + .05), (w2, d2, h2), rng2.uniform(-.6, .6), M, M.wraps[(i + 2) % len(M.wraps)], lod,
                 ribbon=M.ribbon if i % 2 else None)
    # festive: garland along both top rails with bulbs, bows on the end posts
    for sx in (-1, 1):
        ys = (-3.2, -1.05, 1.05, 3.2)
        for a, b in zip(ys[:-1], ys[1:]):
            garland(g, catenary((sx * 1.64, a, WZ + .02), (sx * 1.64, b, WZ + .02), .42, 12), M, lod, rng, thick=.13)
        for y in ys:
            bow(g, (sx * 1.66, y, WZ + .06), M, s=.85, facing=Vector((sx, 0, 0)), lod=lod)
    for sy in (-1, 1):
        wreath(g, (0, sy * 3.36, 1.8), .36, M, lod, rng, facing=Vector((0, sy, 0)))
    g.emit("GiftsBody", body)
    return root


# ---------------------------------------------------------------------------- the passenger coach

def coach(asset, lod=False):
    rr.reset_cache()
    _LOD[0] = lod
    M = Mats(lod)
    rng = random.Random(31)
    root = empty(asset, None)
    body = empty("Body", root)
    g = Geo()
    underframe(g, M, lod, beam_mat=M.red, z=1.0, top=1.24)
    bogie(root, g, -BOGIE_Y, M, lod, 1)
    bogie(root, g, BOGIE_Y, M, lod, 3)
    B0, B1 = 1.24, 3.55            # body bottom, eaves
    EH = 2.85                      # body half length (end platforms beyond)
    W = 1.5
    WZ0, WZ1 = 2.2, 3.15           # window band
    nwin = 4
    # lower body (pine green), window band (cream) with lit windows, letter board (green)
    rbox(g, (0, 0, (B0 + WZ0) / 2), (2 * W, 2 * EH, WZ0 - B0), .1, M.green, 2)
    rbox(g, (0, 0, (WZ1 + B1) / 2), (2 * W, 2 * EH, B1 - WZ1), .06, M.green, 1)
    # window band: pillars between the windows (cream), recessed glowing panes with brass frames, curtains
    wins = []
    span = 2 * EH - .5
    pw = span / nwin
    for sx in (-1, 1):
        x = sx * (W - .05)
        for i in range(nwin + 1):
            y = -EH + .25 + i * pw
            wpost = .5 if i in (0, nwin) else .34
            rbox(g, (x, y, (WZ0 + WZ1) / 2), (.1, wpost, WZ1 - WZ0 + .02), .03, M.cream, 1)
        for i in range(nwin):
            y = -EH + .25 + (i + .5) * pw
            ww = pw - .34
            rbox(g, (x - sx * .04, y, (WZ0 + WZ1) / 2), (.04, ww + .02, WZ1 - WZ0), .01, M.glow, 1)
            # curtains tied back at both sides (dark red), frame
            for sy in (-1, 1):
                rbox(g, (x - sx * .02, y + sy * (ww / 2 - .09), (WZ0 + WZ1) / 2 + .05), (.03, .14, WZ1 - WZ0 - .12), .04, M.ribbon, 1)
            for zz in (WZ0 + .02, WZ1 - .02):
                rbox(g, (x + sx * .015, y, zz), (.035, ww, .045), .012, M.brass, 1)
            rbox(g, (x + sx * .015, y, (WZ0 + WZ1) / 2), (.03, .035, WZ1 - WZ0), .01, M.brass, 1)
            rbox(g, (x + sx * .01, y, (WZ0 + WZ1) / 2), (.012, ww, WZ1 - WZ0 - .04), .004, M.glass, 1)
            wins.append((x, y))
        # gold lines, panel mouldings and the coach crest on the lower body
        for zz in (B0 + .15, WZ0 - .08, WZ1 + .08):
            rbox(g, (sx * (W + .005), 0, zz), (.012, 2 * EH - .3, .025), .005, M.brass, 1)
        for i in range(nwin):
            y = -EH + .25 + (i + .5) * pw
            rbox(g, (sx * (W + .01), y, (B0 + WZ0) / 2 + .03), (.03, pw - .3, WZ0 - B0 - .42), .05, M.green, 1)
        rbox(g, (sx * (W + .03), 0, (B0 + WZ0) / 2 + .03), (.03, .55, .4), .18, M.brass, 2)
        rbox(g, (sx * (W + .045), 0, (B0 + WZ0) / 2 + .03), (.01, .45, .3), .14, M.red, 1)
    # ends: end walls with a door and window, platforms with railings and steps
    for sy in (-1, 1):
        y = sy * EH
        rbox(g, (0, y, (B0 + B1) / 2), (2 * W, .12, B1 - B0), .05, M.green, 1)
        rbox(g, (0, y + sy * .07, (B0 + B1) / 2 - .1), (.8, .04, 2.0), .04, M.planks, 1)                    # door
        rbox(g, (0, y + sy * .1, 2.75), (.5, .02, .55), .02, M.glow, 1)
        rbox(g, (0, y + sy * .11, 2.75), (.58, .03, .63), .03, M.brass, 1)
        lathe_ax(g, [(.04, 0), (.045, .02), (.03, .04), (0.001, .045)], M.brass, 10, (.3, y + sy * .1, 2.2), axis='-Y' if sy > 0 else 'Y')
        rbox(g, (0, sy * (EH + .25), B0 + .03), (2.9, .5, .07), .02, M.planks, 1)                         # platform
        for sx in (-1, 1):
            tube(g, [(sx * 1.4, sy * (EH + .45), B0 + .05), (sx * 1.4, sy * (EH + .45), B0 + 1.05), (sx * .5, sy * (EH + .45), B0 + 1.05)], .025, M.brass, 6)
            tube(g, [(sx * 1.4, sy * (EH + .05), B0 + 1.05), (sx * 1.4, sy * (EH + .45), B0 + 1.05)], .025, M.brass, 6)
            for k in range(3):
                tube(g, [(sx * (1.4 - k * .3), sy * (EH + .45), B0 + .05), (sx * (1.4 - k * .3), sy * (EH + .45), B0 + 1.05)], .015, M.brass, 5)
            rbox(g, (sx * 1.25, sy * (EH + .32), B0 - .3), (.4, .3, .04), .01, M.iron, 1)
        wreath(g, (0, y + sy * .13, 3.25), .3, M, lod, rng, facing=Vector((0, sy, 0)))
    # roof: an arched, overhanging roof with a raised clerestory, lamp tops, snow along the ridge
    na = 10 if lod else 20
    RY = EH + .5
    rows = []
    for yy in (-RY, -RY + .05, RY - .05, RY):
        top, bot = [], []
        e = .025 if abs(yy) > RY - .01 else 0
        for i in range(na + 1):
            t = -1 + 2 * i / na
            x = t * (W + .16)
            z = B1 + .42 * (1 - t * t) ** .8
            top.append(g.vert((x * (1 - e), yy, z + .06 - e)))
            bot.append(g.vert((x * (1 - e), yy, z - e * .3)))
        rows.append((top, bot))
    for (at, ab), (bt, bb) in zip(rows[:-1], rows[1:]):
        for i in range(na):
            g.face((at[i], at[i + 1], bt[i + 1], bt[i]), M.roof)
            g.face((ab[i + 1], ab[i], bb[i], bb[i + 1]), M.roof)
    for (rt, rb), fl in ((rows[0], False), (rows[-1], True)):
        for i in range(na):
            f = (rt[i], rb[i], rb[i + 1], rt[i + 1])
            g.face(f[::-1] if fl else f, M.roof)
    for side in (0, na):
        for (at, ab), (bt, bb) in zip(rows[:-1], rows[1:]):
            f = (at[side], ab[side], bb[side], bt[side])
            g.face(f if side == na else f[::-1], M.roof)
    rbox(g, (0, 0, B1 + .52), (1.5, 2 * EH - .6, .3), .08, M.roof, 2)                    # clerestory
    for sx in (-1, 1):
        for i in range(7):
            rbox(g, (sx * .755, -EH + .6 + i * (2 * EH - 1.2) / 6, B1 + .52), (.02, .35, .14), .01, M.glow, 1)
    for i in range(3):
        cyl_z(g, (0, -1.8 + i * 1.8, 0), B1 + .66, B1 + .8, .12, M.black, 12 if not lod else 6)
        lathe(g, [(.16, B1 + .8), (.16, B1 + .84), (.06, B1 + .9), (0.001, B1 + .91)], M.black, n=12 if not lod else 6, c=(0, -1.8 + i * 1.8, 0))
    hwr = W + .16
    rz = lambda x: B1 + .42 * max(0, 1 - (x / hwr) ** 2) ** .8 + .06
    for sx in (-1, 1):
        a, b = sorted((sx * .76, sx * hwr * .95))
        snow_patch(g, a, b, rz, -RY + .1, RY - .1, .13, M.snow, 12 + sx, nx=8, lod=lod)
    snow_patch(g, -.74, .74, lambda x: B1 + .67, -EH + .4, EH - .4, .12, M.snow, 15, nx=8, lod=lod)
    # festive: garland under the eaves with bulbs, bows at the pillars, wreaths on the crest panels
    for sx in (-1, 1):
        ys = [-EH + .25 + i * pw for i in range(nwin + 1)]
        for a, b in zip(ys[:-1], ys[1:]):
            garland(g, catenary((sx * (W + .1), a, B1 + .02), (sx * (W + .1), b, B1 + .02), .26, 9), M, lod, rng, thick=.11)
        for y in ys:
            bow(g, (sx * (W + .13), y, B1 + .02), M, s=.8, facing=Vector((sx, 0, 0)), lod=lod)
    g.emit("CoachBody", body)
    return root
