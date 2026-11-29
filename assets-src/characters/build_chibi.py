# Party Elephant - procedural anime chibi builder (Blender 5.2, background mode, run through tools\run_blender.ps1).
#
#   run_blender.ps1 -b --factory-startup --python assets-src\characters\build_chibi.py -- [--ids a,b,c | --all]
#        [--no-glb] [--no-render] [--size 512] [--outdir <dir>]
#
# For every avatar in chibi_defs.AVATARS it
#   1. draws the 512x512 face/colour atlas (face_tex.py, Pillow),
#   2. builds ONE skinned mesh (head, face, hair, outfit, accessories) on the shared 17-bone skeleton,
#   3. adds the shared animation set as NLA tracks and exports game/assets/characters/<id>.glb,
#   4. renders a toon-shaded portrait and a full-body picture (transparent PNG) into assets-src/characters/_build/.
# Facing: Blender -Y  (= +Z in glTF / Godot).  Height about 1.0 unit.  Origin between the feet.
import bpy, bmesh, math, sys, os, json, importlib.util
from mathutils import Vector, Matrix, Quaternion, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))


def _load(name):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, name + '.py'))
    m = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(m)
    return m


face_tex = _load('face_tex')
defs = _load('chibi_defs')
gest = _load('gestures')

TEX = 512.0
PPD = face_tex.PPD
HEAD = Vector((0, 0, 0.70))
HRX, HRY, HRZ = 0.235, 0.218, 0.215


def rad(a):
    return math.radians(a)


def lerp(a, b, t):
    return a + (b - a) * t


def clamp(x, a, b):
    return max(a, min(b, x))


def smooth(a, b, x):
    t = clamp((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def tri(x):
    x = x % 2.0
    return x if x <= 1 else 2 - x


def px(x, y):
    return (x / TEX, 1 - y / TEX)


CELLS = {'skin': (224, 416), 'shoe': (288, 416), 'accent': (352, 416), 'accent2': (416, 416), 'white': (480, 416),
         'dark': (224, 480), 'gold': (288, 480), 'hair2': (352, 480), 'extra': (416, 480)}
STRIPS = {'hair': 0, 'top': 64, 'bottom': 128}


def cuv(name):
    """uv function for a flat colour cell / the middle of a strip."""
    if name in CELLS:
        u = px(*CELLS[name])
        return lambda *a, **k: u
    if name == 'sock':
        return lambda t=0.5, a=0.0, **k: px(452 + tri(a) * 56, 450 + clamp(t, 0, 1) * 60)
    return suv(name)


def suv(name, v0=0.0, v1=1.0, ku=1.0):
    x0 = STRIPS[name]
    return lambda t=0.5, a=0.0, **k: px(x0 + 4 + tri(a * ku) * 56, 386 + clamp(lerp(v0, v1, t), 0, 1) * 124)


def hdir(az, el):
    a, e = rad(az), rad(el)
    return Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e)))


def head_pt(az, el, k=1.0):
    d = hdir(az, el)
    x, y, z = d.x * HRX, d.y * HRY, d.z * HRZ
    if d.z < 0:
        t = -d.z
        x *= 1 - 0.17 * t * t
        y *= 1 - 0.10 * t * t
        if d.y < 0:
            y *= 1 + 0.05 * math.sin(t * math.pi)     # a little cheek / mouth volume
    return HEAD + Vector((x, y, z)) * k


def catmull(pts, n=6):
    pts = [Vector(p) for p in pts]
    P = [pts[0] + (pts[0] - pts[1])] + pts + [pts[-1] + (pts[-1] - pts[-2])]
    out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for j in range(n):
            t = j / n
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t +
                              (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t))
    out.append(pts[-1])
    return out


def interp(vals, t):
    """piecewise-linear sample of a list at t in 0..1"""
    if len(vals) == 1:
        return vals[0]
    x = clamp(t, 0, 1) * (len(vals) - 1)
    i = min(int(x), len(vals) - 2)
    return lerp(vals[i], vals[i + 1], x - i)


def W(*a):
    """W('head') or W('hips', .5, 'spine', .5)"""
    if len(a) == 1:
        return {a[0]: 1.0}
    return {a[i]: a[i + 1] for i in range(0, len(a), 2)}


# ---------------------------------------------------------------------------------------------- mesh accumulator
class MB:
    def __init__(self):
        self.v, self.uv, self.w, self.f, self.fuv = [], [], [], [], []
        self.M = [Matrix.Identity(4)]
        self._s = None

    def push(self, M):
        self.M.append(self.M[-1] @ M)

    def pop(self):
        self.M.pop()

    def begin(self):
        self._s = (len(self.v), len(self.f))

    def vert(self, co, uv, w):
        self.v.append(self.M[-1] @ Vector(co))
        self.uv.append(uv)
        self.w.append(w)
        return len(self.v) - 1

    def face(self, idx, uvs=None):
        idx = [i for k, i in enumerate(idx) if i != idx[k - 1]]
        if len(idx) < 3:
            return
        self.f.append(tuple(idx))
        self.fuv.append(uvs)

    def end(self, ref=None, inward=False):
        """make the faces added since begin() point away from ref (default: centroid of the part)."""
        v0, f0 = self._s
        if len(self.v) == v0:
            return
        ref = Vector(ref) if ref is not None else None
        if ref is None:
            ref = sum(self.v[v0:], Vector()) / (len(self.v) - v0)
        tot = 0.0
        for f in self.f[f0:]:
            p = [self.v[i] for i in f]
            n = Vector()
            for i in range(1, len(p) - 1):
                n += (p[i] - p[0]).cross(p[i + 1] - p[0])
            c = sum(p, Vector()) / len(p)
            tot += n.dot(c - ref)
        if (tot < 0) != inward:
            for i in range(f0, len(self.f)):
                self.f[i] = tuple(reversed(self.f[i]))
                if self.fuv[i]:
                    self.fuv[i] = list(reversed(self.fuv[i]))

    # ---- primitives
    def ellipsoid(self, c, r, uvf, wf, nu=16, nv=10, deform=None, zmin=None, el0=-90, el1=90):
        self.begin()
        c = Vector(c)
        rows = []
        for j in range(nv + 1):
            el = lerp(el0, el1, j / nv)
            row = []
            pole = abs(abs(el) - 90) < 1e-6
            for i in range(nu):
                az = i / nu * 360
                d = hdir(az, el)
                p = Vector((d.x * r[0], d.y * r[1], d.z * r[2]))
                if deform:
                    p = deform(p, az, el)
                p = c + p
                if zmin is not None and p.z < zmin:
                    p.z = zmin
                if pole and i > 0:
                    row.append(row[0])
                else:
                    row.append(self.vert(p, uvf(t=j / nv, a=i / nu * 8), wf(p) if callable(wf) else wf))
            rows.append(row)
        for j in range(nv):
            for i in range(nu):
                a, b = rows[j][i], rows[j][(i + 1) % nu]
                c2, d2 = rows[j + 1][(i + 1) % nu], rows[j + 1][i]
                self.face([a, b, c2, d2])
        if el0 > -90:
            self.face(rows[0][::-1])
        if el1 < 90:
            self.face(rows[-1])
        self.end()

    def lathe(self, prof, uvf, wf, cx=0.0, cy=0.0, sx=1.0, sy=1.0, segs=20, mod=None, caps=(True, True), ku=8):
        """prof: [(r, z)], bottom->top or any order."""
        self.begin()
        rows = []
        n = len(prof)
        for j, (r, z) in enumerate(prof):
            row = []
            for i in range(segs):
                a = i / segs * math.tau
                m = mod(i / segs, j / (n - 1)) if mod else 1.0
                p = Vector((cx + math.sin(a) * r * m * sx, cy - math.cos(a) * r * m * sy, z))
                row.append(self.vert(p, uvf(t=j / (n - 1), a=i / segs * ku), wf(p) if callable(wf) else wf))
            rows.append(row)
        for j in range(n - 1):
            for i in range(segs):
                self.face([rows[j][i], rows[j][(i + 1) % segs], rows[j + 1][(i + 1) % segs], rows[j + 1][i]])
        if caps[0]:
            self.face(rows[0][::-1])
        if caps[1]:
            self.face(rows[-1])
        self.end()

    def tube(self, pts, radii, uvf, wf, segs=8, flat=1.0, ref=None, twist=0.0):
        """swept tube. radii: list sampled along the path; flat: thickness ratio along the 'normal' (away from ref)."""
        self.begin()
        pts = [Vector(p) for p in pts]
        n = len(pts)
        rows = []
        prev_n = None
        for j, p in enumerate(pts):
            t = (pts[min(j + 1, n - 1)] - pts[max(j - 1, 0)]).normalized()
            if ref is not None:
                nn = p - Vector(ref)
            elif prev_n is not None:
                nn = prev_n
            else:
                nn = Vector((0, -1, 0)) if abs(t.y) < 0.9 else Vector((0, 0, 1))
            nn = nn - t * nn.dot(t)
            if nn.length < 1e-6:
                nn = prev_n if prev_n is not None else t.orthogonal()
            nn.normalize()
            prev_n = nn
            b = t.cross(nn)
            r = interp(radii, j / (n - 1))
            fl = interp(flat, j / (n - 1)) if isinstance(flat, (list, tuple)) else flat
            row = []
            tw = twist * j / (n - 1)
            for i in range(segs):
                a = i / segs * math.tau + tw
                q = p + b * math.cos(a) * r + nn * math.sin(a) * r * fl
                row.append(self.vert(q, uvf(t=j / (n - 1), a=i / segs * 2),
                                     wf(q, j / (n - 1)) if callable(wf) else wf))
            rows.append(row)
        for j in range(n - 1):
            for i in range(segs):
                self.face([rows[j][i], rows[j][(i + 1) % segs], rows[j + 1][(i + 1) % segs], rows[j + 1][i]])
        self.face(rows[0][::-1])
        self.face(rows[-1])
        self.end()

    def grid(self, P, UV, wf, closed=False, ref=None, inward=False, standalone=True):
        if standalone:
            self.begin()
        ids = [[self.vert(p, uv, wf(p) if callable(wf) else wf) for p, uv in zip(pr, ur)] for pr, ur in zip(P, UV)]
        nc = len(ids[0])
        for j in range(len(ids) - 1):
            for i in range(nc if closed else nc - 1):
                i2 = (i + 1) % nc
                self.face([ids[j][i], ids[j][i2], ids[j + 1][i2], ids[j + 1][i]])
        if standalone:
            self.end(ref, inward)
        return ids

    def slab(self, Po, Pi, UV, wf, closed=False, ref=None):
        """closed thick sheet from an outer and an inner point grid (same topology)."""
        self.begin()
        a = self.grid(Po, UV, wf, closed, standalone=False)
        b = self.grid(Pi, UV, wf, closed, standalone=False)
        # flip inner grid faces
        nfaces_inner = (len(Pi) - 1) * (len(Pi[0]) if closed else len(Pi[0]) - 1)
        for i in range(len(self.f) - nfaces_inner, len(self.f)):
            self.f[i] = tuple(reversed(self.f[i]))
        nr, nc = len(a), len(a[0])
        for i in range(nc if closed else nc - 1):          # bottom + top edge walls
            i2 = (i + 1) % nc
            self.face([a[nr - 1][i2], a[nr - 1][i], b[nr - 1][i], b[nr - 1][i2]])
            self.face([a[0][i], a[0][i2], b[0][i2], b[0][i]])
        if not closed:
            for j in range(nr - 1):
                self.face([a[j][0], a[j + 1][0], b[j + 1][0], b[j][0]])
                self.face([a[j + 1][nc - 1], a[j][nc - 1], b[j][nc - 1], b[j + 1][nc - 1]])
        # orientation: decide with the outer grid only
        v0, f0 = self._s
        nfo = (nr - 1) * (nc if closed else nc - 1)
        ref = Vector(ref) if ref is not None else None
        if ref is None:
            ref = sum(self.v[v0:], Vector()) / (len(self.v) - v0)
        tot = 0.0
        for f in self.f[f0:f0 + nfo]:
            p = [self.v[i] for i in f]
            n = (p[1] - p[0]).cross(p[2] - p[0]) + (p[2] - p[0]).cross(p[-1] - p[0])
            tot += n.dot(sum(p, Vector()) / len(p) - ref)
        if tot < 0:
            for i in range(f0, len(self.f)):
                self.f[i] = tuple(reversed(self.f[i]))

    def torus(self, c, R, r, uvf, wf, sx=1.0, sy=1.0, segs=24, rsegs=8, rot=None, flat=1.0, arc=(0, 360)):
        M = Matrix.Translation(Vector(c)) @ (rot.to_4x4() if rot is not None else Matrix.Identity(4))
        self.push(M)
        full = arc[1] - arc[0] >= 360
        pts = []
        ns = segs if full else segs + 1
        for i in range(ns):
            a = rad(lerp(arc[0], arc[1], i / segs))
            pts.append(Vector((math.sin(a) * R * sx, -math.cos(a) * R * sy, 0)))
        self.begin()
        rows = []
        for i, p in enumerate(pts):
            a = rad(lerp(arc[0], arc[1], i / segs))
            out = Vector((math.sin(a) * sx, -math.cos(a) * sy, 0)).normalized()
            row = []
            for k in range(rsegs):
                b = k / rsegs * math.tau
                q = p + out * math.cos(b) * r + Vector((0, 0, 1)) * math.sin(b) * r * flat
                row.append(self.vert(q, uvf(t=i / segs, a=k / rsegs * 2), wf))
            rows.append(row)
        for i in range(ns if full else ns - 1):
            i2 = (i + 1) % ns
            for k in range(rsegs):
                k2 = (k + 1) % rsegs
                self.face([rows[i][k], rows[i2][k], rows[i2][k2], rows[i][k2]])
        if not full:
            self.face(rows[0])
            self.face(rows[-1][::-1])
        self.end()
        self.pop()

    def star(self, c, r, depth, uvf, wf, rot=None, n=5, inner=0.45):
        M = Matrix.Translation(Vector(c)) @ (rot.to_4x4() if rot is not None else Matrix.Identity(4))
        self.push(M)
        self.begin()
        ring = []
        for i in range(n * 2):
            a = math.pi / 2 + i * math.pi / n
            rr = r if i % 2 == 0 else r * inner
            ring.append(Vector((rr * math.cos(a), 0, rr * math.sin(a))))
        f = self.vert((0, -depth, 0), uvf(), wf)
        b = self.vert((0, depth, 0), uvf(), wf)
        ids = [self.vert(p, uvf(), wf) for p in ring]
        for i in range(n * 2):
            self.face([f, ids[i], ids[(i + 1) % (n * 2)]])
            self.face([b, ids[(i + 1) % (n * 2)], ids[i]])
        self.end()
        self.pop()

    def bow(self, c, size, uvf, wf, rot=None, knot_uv=None, tails=False):
        """ribbon bow in the local XZ plane (facing -Y)."""
        M = Matrix.Translation(Vector(c)) @ (rot.to_4x4() if rot is not None else Matrix.Identity(4))
        self.push(M)
        s = size
        for sx in (-1, 1):
            def dfm(p, az, el, sx=sx):
                k = 0.35 + 0.65 * smooth(-s * .9, s * .5, p.x * sx)   # pinched toward the knot
                return Vector((p.x, p.y * k, p.z * k))
            self.ellipsoid((sx * s * .95, 0, 0), (s, s * .42, s * .72), uvf, wf, nu=10, nv=6, deform=dfm)
            if tails:
                self.tube([(sx * s * .15, 0, -s * .1), (sx * s * .55, 0, -s * .9), (sx * s * .75, 0, -s * 1.6)],
                          [s * .22, s * .30, s * .34], uvf, wf, segs=6, flat=.3, ref=(0, 1, 0))
        self.ellipsoid((0, -s * .08, 0), (s * .34, s * .34, s * .38), knot_uv or uvf, wf, nu=8, nv=5)
        self.pop()

    def build(self, name):
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(v) for v in self.v], [], self.f)
        me.update()
        uvl = me.uv_layers.new(name='UVMap')
        li = 0
        for pi, poly in enumerate(me.polygons):
            fu = self.fuv[pi]
            for k, vi in enumerate(poly.vertices):
                uvl.data[poly.loop_start + k].uv = fu[k] if fu else self.uv[vi]
        for p in me.polygons:
            p.use_smooth = True
        ob = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(ob)
        groups = {}
        for i, w in enumerate(self.w):
            for b, x in w.items():
                if x <= 0:
                    continue
                if b not in groups:
                    groups[b] = ob.vertex_groups.new(name=b)
                groups[b].add([i], x, 'REPLACE')
        return ob


# ---------------------------------------------------------------------------------------------- skeleton
SHOULDER_A = 38.0
ARM_U, ARM_L = 0.095, 0.085
BONES = [  # name, parent, head, tail
    ('root', None, (0, 0, 0), (0, 0, 0.10)),
    ('hips', 'root', (0, 0, 0.26), (0, 0, 0.33)),
    ('spine', 'hips', (0, 0, 0.33), (0, 0, 0.40)),
    ('chest', 'spine', (0, 0, 0.40), (0, 0, 0.49)),
    ('head', 'chest', (0, 0, 0.50), (0, 0, 0.92)),
]


def _arm_pts(sx):
    s = Vector((sx * 0.098, 0, 0.452))
    d = Vector((sx * math.sin(rad(SHOULDER_A)), 0, -math.cos(rad(SHOULDER_A))))
    return s, d


for _sx, _n in ((1, 'L'), (-1, 'R')):
    _s, _d = _arm_pts(_sx)
    _e = _s + _d * ARM_U
    _w = _e + _d * ARM_L
    BONES += [('arm_upper_' + _n, 'chest', tuple(_s), tuple(_e)), ('arm_lower_' + _n, 'arm_upper_' + _n, tuple(_e), tuple(_w)),
              ('hand_' + _n, 'arm_lower_' + _n, tuple(_w), tuple(_w + _d * 0.06)),
              ('leg_upper_' + _n, 'hips', (_sx * 0.054, 0, 0.25), (_sx * 0.054, 0, 0.15)),
              ('leg_lower_' + _n, 'leg_upper_' + _n, (_sx * 0.054, 0, 0.15), (_sx * 0.054, 0, 0.055)),
              ('foot_' + _n, 'leg_lower_' + _n, (_sx * 0.054, 0, 0.055), (_sx * 0.054, -0.08, 0.02))]


def make_armature():
    ad = bpy.data.armatures.new('Chibi')
    ob = bpy.data.objects.new('Chibi', ad)
    bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode='EDIT')
    eb = {}
    for name, parent, h, t in BONES:
        b = ad.edit_bones.new(name)
        b.head, b.tail = h, t
        b.roll = 0
        if parent:
            b.parent = eb[parent]
        eb[name] = b
    bpy.ops.object.mode_set(mode='OBJECT')
    return ob


# ---------------------------------------------------------------------------------------------- body
def build_head(mb):
    nu, nv = 36, 22
    mb.begin()
    rows = []
    skin = px(*CELLS['skin'])

    def fuv(az, el):
        a = az if az <= 180 else az - 360
        x = clamp((a + 60) * PPD, 1.5, 510.5)
        y = clamp((30 - el) * PPD, 1.5, 382.5)
        return px(x, y)
    azs = [(-180 + i * 360 / nu) for i in range(nu)]
    for j in range(nv + 1):
        el = -90 + 180 * j / nv
        row = []
        for i, az in enumerate(azs):
            if (j == 0 or j == nv) and i > 0:
                row.append(row[0])
            else:
                row.append(mb.vert(head_pt(az, el), skin, W('head')))
        rows.append(row)
    for j in range(nv):
        e0, e1 = -90 + 180 * j / nv, -90 + 180 * (j + 1) / nv
        for i in range(nu):
            i2 = (i + 1) % nu
            a0, a1 = azs[i], azs[i] + 360 / nu
            idx = [rows[j][i], rows[j][i2], rows[j + 1][i2], rows[j + 1][i]]
            if a0 >= -90 - 1e-6 and a1 <= 90 + 1e-6:
                uvs = [fuv(a0, e0), fuv(a1, e0), fuv(a1, e1), fuv(a0, e1)]
            else:
                uvs = [skin] * 4
            # keep uvs aligned with the de-duplicated polygon
            ded = [(v, u) for k, (v, u) in enumerate(zip(idx, uvs)) if v != idx[k - 1]]
            if len(ded) >= 3:
                mb.f.append(tuple(v for v, _ in ded))
                mb.fuv.append([u for _, u in ded])
    mb.end()
    for sx in (-1, 1):   # ears
        c = head_pt(sx * 90, -10, 0.97)
        mb.ellipsoid(c, (0.022, 0.034, 0.046), cuv('skin'), W('head'), nu=8, nv=6)
    # neck
    mb.lathe([(0.040, 0.455), (0.038, 0.53)], cuv('skin'), W('chest', .5, 'head', .5), segs=10)


def torso_w(p):
    z = p.z
    if z < 0.27:
        return W('hips')
    if z < 0.35:
        t = (z - 0.27) / 0.08
        return W('hips', 1 - t, 'spine', t)
    if z < 0.43:
        t = (z - 0.35) / 0.08
        return W('spine', 1 - t, 'chest', t)
    return W('chest')


def skirt_w(p):
    if p.z > 0.33:
        return torso_w(p)
    t = smooth(0.33, 0.16, p.z) * 0.35
    leg = 'leg_upper_L' if p.x > 0 else 'leg_upper_R'
    side = smooth(0.0, 0.05, abs(p.x))
    return W('hips', 1 - t * side, leg, t * side)


def build_body(mb, av):
    o = av['outfit']
    kind = o.get('kind', 'top_pants')
    sleeves = o.get('sleeves', 'long')
    legs = o.get('legs', 'skin')
    top_uv_name = 'top'
    # ---- torso (top garment)
    prof = [(0.030, 0.205), (0.078, 0.215), (0.094, 0.26), (0.096, 0.31), (0.088, 0.37), (0.082, 0.42), (0.074, 0.455),
            (0.052, 0.485), (0.036, 0.50)]
    if o.get('chubby'):
        prof = [(r * (1.0 + 0.10 * math.sin(clamp((z - .2) / .3, 0, 1) * math.pi)), z) for r, z in prof]
    waist = 0.30 if kind in ('top_pants', 'top_shorts', 'overalls') else 0.33

    def torso_uv(t=0.5, a=0.0, **k):
        return suv('top')(t=1 - t, a=a)
    if kind == 'overalls':
        # lower torso in bottom colour up to the chest, top colour above
        cut = 5
        mb.lathe(prof[:cut + 1], lambda t=0, a=0, **k: suv('bottom')(t=.2, a=a), torso_w, sx=1.0, sy=0.80, segs=20)
        mb.lathe(prof[cut:], lambda t=0, a=0, **k: suv('top')(t=lerp(.45, 0, t), a=a), torso_w, sx=1.0, sy=0.80, segs=20)
        for sx in (-1, 1):   # straps
            mb.tube([(sx * .045, -.066, .37), (sx * .05, -.062, .44), (sx * .05, 0, .478), (sx * .05, .06, .44),
                     (sx * .045, .066, .37)], [.014], cuv('bottom'), W('chest'), segs=6, flat=.4, ref=(0, 0, .40))
            mb.ellipsoid((sx * .045, -.075, .372), (.012, .008, .012), cuv('gold'), W('chest'), nu=8, nv=4)
    else:
        mb.lathe(prof, torso_uv, torso_w, sx=1.0, sy=0.80, segs=20)
    if kind in ('top_pants', 'top_shorts', 'overalls'):
        # hips block in bottom colour
        mb.lathe([(0.030, 0.20), (0.082, 0.212), (0.098, 0.25), (0.099, 0.29), (0.094, 0.305)],
                 lambda t=0, a=0, **k: suv('bottom')(t=.1, a=a), torso_w, sx=1.0, sy=0.82, segs=20)
        if o.get('belt'):
            mb.torus((0, 0, 0.305), 0.094, 0.012, cuv('dark'), W('hips', .5, 'spine', .5), sy=.82, segs=20, rsegs=6)
            mb.ellipsoid((0, -0.08, 0.305), (.018, .008, .016), cuv('gold'), W('hips', .5, 'spine', .5), nu=8, nv=4)
    # ---- skirt / dress / coat flare
    if kind in ('dress', 'top_skirt', 'coat', 'robe'):
        hem = {'dress': 0.165, 'top_skirt': 0.185, 'coat': 0.15, 'robe': 0.075}[kind]
        hem = o.get('hem', hem)
        rh = o.get('flare', {'dress': 0.185, 'top_skirt': 0.175, 'coat': 0.16, 'robe': 0.15}[kind])
        strip_name = 'bottom' if kind == 'top_skirt' else 'top'
        z0 = 0.375 if kind != 'top_skirt' else 0.335
        n = 7
        prof2 = []
        for j in range(n + 1):
            t = j / n
            z = lerp(z0, hem, t)
            r = lerp(0.090, rh, t ** (0.8 if kind != 'robe' else 1.2))
            prof2.append((r, z))
        prof2.append((rh * 0.80, hem + 0.004))
        prof2.append((0.02, hem + 0.02))
        pleats = o.get('pleats', 10 if kind in ('dress', 'top_skirt') else 0)

        def mod(u, t):
            if not pleats:
                return 1.0
            return 1.0 + 0.055 * smooth(0.15, 1.0, t) * (tri(u * pleats * 2) - 0.5)
        v0, v1 = (0.0, 1.0) if strip_name == 'bottom' else (0.50, 1.0)
        mb.lathe(prof2, lambda t=0, a=0, **k: suv(strip_name)(t=lerp(v0, v1, min(1, t * (n + 2) / n)), a=a),
                 skirt_w, sx=1.0, sy=0.88, segs=40 if pleats else 24, mod=mod, caps=(False, True), ku=8)
        if o.get('fur'):
            mb.torus((0, 0, hem + 0.008), rh * 0.99, 0.02, cuv('white'), W('hips'), sy=.88, segs=24, rsegs=6)
        if kind == 'top_skirt' and o.get('belt', True):
            mb.torus((0, 0, 0.335), 0.092, 0.011, cuv('accent'), W('hips', .4, 'spine', .6), sy=.82, segs=20, rsegs=6)
    # ---- arms
    for sx, n in ((1, 'L'), (-1, 'R')):
        s, d = _arm_pts(sx)
        L = ARM_U + ARM_L
        pts = [s + d * (L * t) for t in (0, .15, .3, .45, .55, .7, .85, 1.0)]
        up, lo, hand = 'arm_upper_' + n, 'arm_lower_' + n, 'hand_' + n

        def aw(p, t, up=up, lo=lo):
            k = smooth(0.40, 0.62, t)
            if t < 0.12:
                return W('chest', 0.35 * (1 - t / 0.12), up, 1 - 0.35 * (1 - t / 0.12))
            return W(up, 1 - k, lo, k)
        if sleeves not in ('long', 'wide'):
            mb.tube(pts, [0.040, 0.039, 0.036, 0.033], cuv('skin'), aw, segs=10)
        hand_uv = cuv(o.get('gloves')) if o.get('gloves') else cuv('skin')
        hc = s + d * (L + 0.022)
        mb.ellipsoid(hc, (0.040, 0.040, 0.042), hand_uv, W(hand), nu=10, nv=7)
        # thumb nub (front)
        mb.ellipsoid(hc + Vector((-sx * 0.012, -0.03, 0.006)), (0.016, 0.02, 0.016), hand_uv, W(hand), nu=8, nv=5)
        if sleeves != 'none':
            tl = {'long': 0.96, 'short': 0.42, 'puff': 0.30, 'mid': 0.68, 'wide': 0.98}[sleeves]
            k = [0, .15, .3, .45, .55, .7, .85, 1.0]
            spts = [s + d * (L * tl * t) for t in k]
            if sleeves == 'wide':      # bell sleeves (robes, kimono-ish)
                rr = [0.048, 0.048, 0.052, 0.060, 0.072]
            elif sleeves == 'puff':
                rr = [0.046, 0.062, 0.060, 0.044]
            else:
                rr = [0.047, 0.046, 0.043, 0.041, 0.042]
            mb.tube(spts, rr, lambda t=0, a=0, **kw: suv('top')(t=0.12 + t * .1, a=a), lambda p, t, aw=aw, tl=tl: aw(p, t * tl),
                    segs=10)
            if o.get('cuffs') and sleeves in ('long', 'wide', 'mid'):
                cp = s + d * (L * tl)
                rotm = Vector((0, 0, 1)).rotation_difference(d).to_matrix()
                mb.torus(cp, rr[-1], 0.012, cuv(o['cuffs']), W(lo), segs=12, rsegs=6, rot=rotm)
    # ---- legs
    for sx, n in ((1, 'L'), (-1, 'R')):
        up, lo, foot = 'leg_upper_' + n, 'leg_lower_' + n, 'foot_' + n
        x = sx * 0.054

        def lw(p, t=0, up=up, lo=lo):
            z = p.z
            if z > 0.225:
                return W('hips', 0.5, up, 0.5)
            k = smooth(0.17, 0.13, z)
            return W(up, 1 - k, lo, k)
        zs = [0.26, 0.22, 0.18, 0.15, 0.12, 0.09, 0.055]
        has_bottom = legs in ('pants', 'shorts') or kind in ('top_pants', 'top_shorts', 'overalls')
        long = has_bottom and ((legs == 'pants') or kind in ('top_pants',) or (kind == 'overalls' and legs != 'shorts'))
        if legs == 'shorts' or kind == 'top_shorts':
            long = False
        if not long and o.get('socks') != 'tights':
            mb.tube([(x, 0, z) for z in zs], [0.050, 0.048, 0.044, 0.040, 0.038], cuv('skin'), lw, segs=10)
        if has_bottom:
            zz = [0.27, 0.23, 0.19, 0.15, 0.11, 0.075] if long else [0.27, 0.24, 0.21, 0.185]
            rr = [0.056, 0.054, 0.050, 0.047, 0.047] if long else [0.056, 0.057, 0.058]
            mb.tube([(x, 0, z) for z in zz], rr, lambda t=0, a=0, **kw: suv('bottom')(t=.1 + t * .8, a=a), lw, segs=10)
        sock = o.get('socks')        # None | 'low' | 'knee' | 'thigh' | 'tights'
        if sock:
            top = {'low': 0.095, 'knee': 0.15, 'thigh': 0.205, 'tights': 0.26}[sock]
            zz = [top - (top - 0.05) * t for t in (0, .25, .5, .75, 1)]
            mb.tube([(x, 0, z) for z in zz], [0.0445 + (0.004 if top > .16 else 0), 0.043, 0.042],
                    lambda t=0, a=0, **kw: cuv('sock')(t=t, a=a), lw, segs=10)
        boots = o.get('boots')
        shoe_uv = cuv('shoe')
        if boots:
            mb.tube([(x, 0, z) for z in (0.125, 0.10, 0.07, 0.045)], [0.050, 0.047, 0.046], shoe_uv, W(lo), segs=10)
            if boots == 'fur':
                mb.torus((x, 0, 0.125), 0.046, 0.014, cuv('white'), W(lo), segs=12, rsegs=6)
        # foot / shoe
        mb.ellipsoid((x, -0.024, 0.036), (0.050, 0.076, 0.040), shoe_uv, W(foot), nu=12, nv=8, zmin=0.0)
        mb.ellipsoid((x, -0.020, 0.012), (0.052, 0.080, 0.014), cuv(o.get('sole', 'white')), W(foot), nu=12, nv=4, zmin=0.0)
    # ---- outfit extras
    for ex in o.get('extras', ()):
        nm, p = (ex, {}) if isinstance(ex, str) else ex
        OUTFIT_EXTRAS[nm](mb, av, **p)


def ox_scarf(mb, av, col='accent', end='front', pat=False):
    uv = cuv(col)
    mb.torus((0, 0, 0.505), 0.062, 0.034, uv, W('chest', .6, 'head', .4), sx=1.15, sy=1.0, segs=20, rsegs=8, flat=.85)
    if end == 'front':
        mb.tube([(0.045, -0.06, 0.50), (0.06, -0.085, 0.45), (0.062, -0.088, 0.36)], [.030, .034, .036], uv, W('chest'),
                segs=8, flat=.35, ref=(0, 0.1, 0.4))
        mb.tube([(0.062, -0.089, 0.365), (0.062, -0.089, 0.345)], [.036, .034], cuv('accent2'), W('chest'), segs=8,
                flat=.36, ref=(0, 0.1, 0.4))
    else:   # flying behind
        mb.tube([(0.03, 0.06, 0.50), (0.07, 0.14, 0.50), (0.10, 0.22, 0.46), (0.11, 0.30, 0.47)], [.03, .034, .036, .03],
                uv, W('chest'), segs=8, flat=.3, ref=(0, 0.2, 1.4))


def ox_bowtie(mb, av, col='accent', size=0.036, z=0.468):
    mb.bow((0, -0.072, z), size, cuv(col), W('chest'), knot_uv=cuv('accent2'))


def ox_ribbon(mb, av, col='accent', size=0.05):
    mb.bow((0, -0.074, 0.462), size, cuv(col), W('chest'), knot_uv=cuv('gold'), tails=True)


def ox_tie(mb, av, col='accent'):
    mb.tube([(0, -0.064, 0.478), (0, -0.078, 0.44), (0, -0.082, 0.39), (0, -0.08, 0.36)], [.012, .016, .022, .004],
            cuv(col), W('chest', .6, 'spine', .4), segs=6, flat=.3, ref=(0, .2, .42))
    mb.ellipsoid((0, -0.066, 0.478), (.016, .012, .014), cuv(col), W('chest'), nu=8, nv=5)


def ox_collar(mb, av, col='white', big=False):
    r = 0.062 if not big else 0.075
    for sx in (-1, 1):
        mb.ellipsoid((sx * 0.034, -0.045, 0.478), (0.038 if not big else .05, 0.03, 0.016), cuv(col), W('chest'), nu=10,
                     nv=5)
    mb.torus((0, 0.005, 0.487), 0.048, 0.014, cuv(col), W('chest'), segs=16, rsegs=6)


def ox_buttons(mb, av, col='gold', n=3):
    for i in range(n):
        z = 0.44 - i * 0.045
        y = -0.070 - 0.008 * math.sin((z - .26) / .2 * math.pi)
        mb.ellipsoid((0, y, z), (.011, .007, .011), cuv(col), torso_w, nu=8, nv=4)


def ox_fur_collar(mb, av, col='white'):
    mb.torus((0, 0, 0.482), 0.068, 0.028, cuv(col), W('chest'), sx=1.15, segs=20, rsegs=8)


def ox_pom(mb, av, col='white'):
    for z in (0.43, 0.37):
        mb.ellipsoid((0, -0.078, z), (.018, .014, .018), cuv(col), torso_w, nu=8, nv=5)


def ox_cape(mb, av, col='accent', length=0.36, lining='extra', collar=True, jag=False):
    cols = list(range(70, 291, 10))
    n = 7
    Po, Pi, UV = [], [], []
    for j in range(n + 1):
        t = j / n
        ro, ri, uu = [], [], []
        for ci, az in enumerate(cols):
            zb = 0.47 - length * (1 + (0.10 * (tri(ci / 2.0 * 2) - .5) if jag else 0))
            z = lerp(0.47, zb, t)
            r = lerp(0.085, 0.085 + length * 0.42, t ** 0.85) * (1 + 0.06 * (tri(ci) - .5) * t)
            a = rad(az)
            back = max(0, -math.cos(a))
            p = Vector((math.sin(a) * r * 1.12, -math.cos(a) * r * (0.9 + 0.5 * back * t), z))
            ro.append(p)
            ri.append(Vector((p.x * 0.93, p.y * 0.93, z + 0.003)))
            uu.append(cuv(col)())
        Po.append(ro)
        Pi.append(ri)
        UV.append(uu)
    wf = lambda p: W('chest', 1 - smooth(.4, .15, p.z) * .4, 'hips', smooth(.4, .15, p.z) * .4)
    mb.slab(Po, Pi, UV, wf, ref=(0, 0, 0.3))
    if collar:
        # tall flared collar behind the head
        cc = list(range(60, 301, 12))
        Po, Pi, UV = [], [], []
        for j in range(4):
            t = j / 3
            ro, ri, uu = [], [], []
            for az in cc:
                a = rad(az)
                r = lerp(0.075, 0.125, t)
                hgt = 0.11 * (0.45 + 0.55 * max(0, -math.cos(a)))
                p = Vector((math.sin(a) * r * 1.1, -math.cos(a) * r, 0.47 + hgt * t))
                ro.append(p)
                ri.append(Vector((p.x * .9, p.y * .9, p.z)))
                uu.append(cuv(col)())
            Po.append(ro)
            Pi.append(ri)
            UV.append(uu)
        mb.slab(Po, Pi, UV, W('chest'), ref=(0, 0, 0.5))
    mb.ellipsoid((0, -0.072, 0.468), (.02, .012, .02), cuv('gold'), W('chest'), nu=8, nv=5)


def ox_wings(mb, av, kind='bat', col='dark', size=1.0):
    for sx in (-1, 1):
        root = Vector((sx * 0.03, 0.075, 0.42))
        if kind == 'bat':
            tips = [(0.20, 0.06, 0.20), (0.26, 0.07, 0.04), (0.19, 0.06, -0.08), (0.10, 0.05, -0.10)]
            pts = [root] + [root + Vector((sx * x, y, z)) * size for x, y, z in tips]
            mb.begin()
            th = Vector((0, 0.008, 0))
            ids_f = [mb.vert(p - th, cuv(col)(), W('chest')) for p in pts]
            ids_b = [mb.vert(p + th, cuv(col)(), W('chest')) for p in pts]
            # scalloped membrane: fan with mid points pulled in
            ring = [0]
            mids = []
            for k in range(1, len(pts) - 1):
                m = (pts[k] + pts[k + 1]) / 2
                m = lerp(m, root, 0.28)
                mids.append((mb.vert(m - th, cuv(col)(), W('chest')), mb.vert(m + th, cuv(col)(), W('chest'))))
            for k in range(1, len(pts) - 1):
                mf, mbk = mids[k - 1]
                mb.face([ids_f[0], ids_f[k], mf])
                mb.face([ids_f[0], mf, ids_f[k + 1]])
                mb.face([ids_b[0], mbk, ids_b[k]])
                mb.face([ids_b[0], ids_b[k + 1], mbk])
                mb.face([ids_f[k], ids_b[k], mbk, mf])
                mb.face([mf, mbk, ids_b[k + 1], ids_f[k + 1]])
            mb.face([ids_f[0], ids_b[0], ids_b[1], ids_f[1]])
            mb.face([ids_f[-1], ids_b[-1], ids_b[0], ids_f[0]])
            mb.end()
            for k in range(1, len(pts)):   # wing bones
                mb.tube([root, pts[k]], [0.011, 0.004], cuv('accent'), W('chest'), segs=5)
        else:   # angel / fairy feathers
            for k, (ang, ln) in enumerate(((55, .20), (25, .23), (-5, .19), (-32, .13))):
                d = Vector((sx * math.cos(rad(ang)), 0.25, math.sin(rad(ang)))).normalized()
                c = root + d * ln * size * .55
                rotm = Vector((1, 0, 0)).rotation_difference(d).to_matrix()
                mb.push(Matrix.Translation(c) @ rotm.to_4x4())
                mb.ellipsoid((0, 0, 0), (ln * size * .6, 0.012, 0.042 * size), cuv(col), W('chest'), nu=10, nv=6)
                mb.pop()


def ox_tail(mb, av, kind='devil', col='dark'):
    if kind == 'devil':
        pts = catmull([(0, 0.07, 0.24), (0.05, 0.16, 0.19), (0.13, 0.22, 0.24), (0.17, 0.21, 0.34), (0.14, 0.18, 0.41)], 5)
        mb.tube(pts, [.012, .010, .009, .008], cuv(col), W('hips'), segs=6)
        tip = Vector(pts[-1])
        d = (Vector(pts[-1]) - Vector(pts[-3])).normalized()
        rotm = Vector((0, 0, 1)).rotation_difference(d).to_matrix()
        mb.push(Matrix.Translation(tip) @ rotm.to_4x4())
        mb.lathe([(0.001, 0.07), (0.034, 0.012), (0.012, 0.0), (0.001, -0.004)], cuv('extra'), W('hips'), segs=8, sy=.35)
        mb.pop()
    elif kind == 'cat':
        pts = catmull([(0, 0.07, 0.24), (0.03, 0.15, 0.22), (0.07, 0.20, 0.30), (0.05, 0.19, 0.40), (0.0, 0.17, 0.44)], 5)
        mb.tube(pts, [.018, .019, .019, .017, .012], suv('hair', .2, .9), W('hips'), segs=8)
    elif kind == 'fox':
        pts = catmull([(0, 0.07, 0.25), (0.0, 0.17, 0.26), (0.0, 0.25, 0.36), (0.0, 0.25, 0.48)], 5)
        mb.tube(pts, [.02, .05, .065, .05, .012], suv('hair', .0, 1.0), W('hips'), segs=10)
    elif kind == 'bunny':
        mb.ellipsoid((0, 0.085, 0.25), (.034, .034, .034), cuv('white'), W('hips'), nu=10, nv=6)


def ox_hood(mb, av, col='top'):
    uv = (lambda t=0, a=0, **k: suv('top')(t=.12, a=a)) if col == 'top' else cuv(col)
    mb.ellipsoid((0, 0.062, 0.475), (0.10, 0.065, 0.05), uv, W('chest'), nu=12, nv=6)
    for sx in (-1, 1):   # drawstrings
        mb.tube([(sx * .022, -.066, .478), (sx * .026, -.08, .44), (sx * .026, -.082, .41)], [.005], cuv('white'),
                W('chest'), segs=5)


def ox_pocket(mb, av):
    mb.ellipsoid((0, -0.07, 0.30), (0.05, 0.016, 0.03), lambda t=0, a=0, **k: suv('top')(t=.95, a=0), torso_w, nu=10, nv=5)


def ox_bell(mb, av):
    mb.ellipsoid((0, -0.076, 0.455), (.02, .018, .02), cuv('gold'), W('chest'), nu=10, nv=6)
    mb.torus((0, 0, 0.482), 0.052, 0.011, cuv('extra'), W('chest'), segs=16, rsegs=6)


def ox_gem(mb, av, col='extra'):
    mb.ellipsoid((0, -0.074, 0.45), (.018, .012, .022), cuv(col), W('chest'), nu=8, nv=5)
    mb.torus((0, 0, 0.486), 0.05, 0.008, cuv('gold'), W('chest'), segs=16, rsegs=5)


def ox_apron(mb, av, col='white'):
    cols = list(range(-50, 51, 10))
    Po, Pi, UV = [], [], []
    for j in range(5):
        t = j / 4
        z = lerp(0.36, 0.19, t)
        ro, ri, uu = [], [], []
        for az in cols:
            a = rad(az)
            r = lerp(0.097, 0.185, t ** 0.8) * 1.04
            ro.append(Vector((math.sin(a) * r, -math.cos(a) * r * .9, z)))
            ri.append(Vector((math.sin(a) * r * .97, -math.cos(a) * r * .87, z)))
            uu.append(cuv(col)())
        Po.append(ro), Pi.append(ri), UV.append(uu)
    mb.slab(Po, Pi, UV, skirt_w, ref=(0, 0, .28))


def ox_backpack(mb, av, col='accent'):
    mb.ellipsoid((0, 0.095, 0.37), (.075, .045, .085), cuv(col), W('chest', .5, 'spine', .5), nu=12, nv=8)
    mb.ellipsoid((0, 0.135, 0.35), (.045, .02, .04), cuv('accent2'), W('chest', .5, 'spine', .5), nu=10, nv=6)


OUTFIT_EXTRAS = dict(scarf=ox_scarf, bowtie=ox_bowtie, ribbon=ox_ribbon, tie=ox_tie, collar=ox_collar, buttons=ox_buttons,
                     fur_collar=ox_fur_collar, pom=ox_pom, cape=ox_cape, wings=ox_wings, tail=ox_tail, hood=ox_hood,
                     pocket=ox_pocket, bell=ox_bell, gem=ox_gem, apron=ox_apron, backpack=ox_backpack)

# ---------------------------------------------------------------------------------------------- hair
BANGS = {
    'jagged': [(-62, 22), (-49, 1), (-36, 24), (-21, 3), (-8, 26), (4, -3), (18, 25), (32, 4), (46, 23), (58, 0), (68, 20)],
    'parted': [(-62, 4), (-50, -8), (-38, 14), (-26, 4), (-13, 30), (0, 46), (13, 30), (26, 4), (38, 14), (50, -8), (62, 4)],
    'side': [(-66, 8), (-54, -6), (-41, 16), (-29, 0), (-15, 20), (-1, 4), (13, 26), (27, 12), (40, 36), (52, 26), (64, 34)],
    'short': [(-62, 30), (-49, 20), (-36, 33), (-22, 22), (-8, 35), (6, 23), (20, 34), (34, 22), (48, 32), (60, 22)],
    'up': [(-60, 40), (-45, 46), (-30, 52), (-15, 50), (0, 56), (15, 50), (30, 52), (45, 46), (60, 40)],
    'm': [(-60, 14), (-46, -2), (-32, 22), (-17, 38), (0, 6), (17, 38), (32, 22), (46, -2), (60, 14)],
    'emo': [(-64, 4), (-51, -24), (-37, -4), (-23, -30), (-9, -4), (5, 12), (19, 2), (33, 24), (47, 12), (60, 30)],
    'sweep': [(-64, 30), (-50, 20), (-36, 32), (-22, 14), (-8, 24), (6, 4), (20, 16), (34, -4), (48, 8), (62, -12)],
    'center': [(-64, -6), (-52, 10), (-40, -2), (-27, 16), (-14, 6), (0, 18), (14, 6), (27, 16), (40, -2), (52, 10), (64, -6)],
}
BANGS['straight'] = [(a, 12 if i % 2 == 0 else 15.5) for i, a in enumerate(range(-64, 65, 8))]
BANGS['wispy'] = [(a, (5, 21, 8, 23, 3, 22)[i % 6] if i % 2 == 0 else (20, 23, 21)[i % 3]) for i, a in
                  enumerate(range(-63, 64, 7))]
SIDES = {   # + side (mirrored for the other), az 72..112
    'short': [(74, 8), (84, 14), (92, 4), (101, 10), (110, -10)],
    'ear': [(74, 4), (82, -12), (90, 8), (100, 2), (110, -14)],
    'cover': [(74, -8), (80, -34), (88, -20), (97, -40), (106, -30)],
    'lock': [(73, 0), (79, -62), (87, -22), (97, -42), (106, -32)],
    'bob': [(74, -30), (80, -52), (90, -50), (100, -54), (108, -50)],
    'long': [(74, -20), (80, -46), (90, -40), (100, -44), (108, -40)],
}
BACKS = {   # az 116..180
    'nape': [(118, -44), (130, -34), (142, -50), (154, -38), (166, -52), (180, -42)],
    'short': [(118, -20), (130, -30), (142, -20), (154, -32), (166, -22), (180, -32)],
    'under': [(118, -6), (130, -14), (142, -4), (154, -14), (166, -6), (180, -14)],
    'full': [(118, -44), (140, -46), (160, -46), (180, -46)],
    'spiky': [(118, -30), (130, -10), (142, -36), (154, -12), (166, -38), (180, -14)],
}


def hair_boundary(h):
    b = list(BANGS[h.get('bangs', 'jagged')])
    if h.get('flip'):
        b = [(-a, e) for a, e in b][::-1]
    s = SIDES[h.get('side', 'cover')]
    k = BACKS[h.get('back', 'nape')]
    right = s + k                      # + side
    left = [(-a, e) for a, e in right if a < 180][::-1]
    pts = [(-180, k[-1][1])] + left + b + right
    # (az, el, tooth flag g) with subdivisions
    out = []
    for i in range(len(pts) - 1):
        (a0, e0), (a1, e1) = pts[i], pts[i + 1]
        n = max(1, int(math.ceil((a1 - a0) / 6.0)))
        for j in range(n):
            t = j / n
            out.append((lerp(a0, a1, t), lerp(e0, e1, t)))
    return out   # covers -180 .. just before 180 (closed)


def hair_uv(t, az):
    return suv('hair')(t=t, a=az / 45.0)


def build_hair_cap(mb, h):
    bd = hair_boundary(h)
    puff, back, top = h.get('puff', 0.10), h.get('puff_back', 0.05), h.get('puff_top', 0.03)
    edge, flick, groove = h.get('edge', 0.045), h.get('flick', 0.0), h.get('groove', 0.035)
    flick_bangs = h.get('flick_bangs', 0.0)
    # tooth phase for grooves: local minima of el are tips
    n = len(bd)
    els = [e for _, e in bd]
    nr = 9
    P, UV = [], []
    for j in range(nr + 1):
        s = j / nr
        rp, ru = [], []
        for i, (az, eb) in enumerate(bd):
            el = 90 - s * (90 - eb)
            a = rad(az)
            bk = max(0.0, -math.cos(a))
            pf = puff + back * bk * math.cos(rad(el)) + top * max(0, math.sin(rad(el)))
            # groove: darker crease lines running from crown to the notches (local maxima of the boundary)
            is_notch = els[i] > els[i - 1] and els[i] >= els[(i + 1) % n]
            is_tip = els[i] < els[i - 1] and els[i] <= els[(i + 1) % n]
            g = (-1.0 if is_notch else (0.6 if is_tip else 0.0)) * groove * smooth(0.25, 0.9, s)
            fl = flick if abs(az) > 70 else flick_bangs
            e = smooth(0.62, 1.0, s)
            k = 1 + lerp(pf + g, edge + (fl if is_tip else fl * .3), e) + (fl * 0.6 * (s ** 3) if is_tip else 0)
            p = head_pt(az, el, k)
            rp.append(p)
            ru.append(hair_uv(s * 0.60, az))
        P.append(rp)
        UV.append(ru)
    # wall into the head
    P.append([head_pt(az, 90 - (90 - eb) * 0.98, 0.90) for az, eb in bd])
    UV.append([hair_uv(0.62, az) for az, _ in bd])
    mb.grid(P, UV, W('head'), closed=True, ref=HEAD)


def strand_uv(v0, v1):
    return lambda t=0, a=0, **k: suv('hair')(t=lerp(v0, v1, t), a=0.5 + a * .25)


def hp_curtain(mb, h, length=0.34, shape='straight', a0=98, thick=0.03, jag=0.035, lift=0.0, wave=0.0):
    """back hair hanging from the head. length = how far below the head centre it reaches."""
    cols = []
    a = a0
    while a <= 360 - a0 + 0.01:
        cols.append(a)
        a += (360 - 2 * a0) / 22.0
    n = 9
    z_top = HEAD.z + 0.06
    Po, Pi, UV = [], [], []
    puff = h.get('puff', 0.10) + h.get('puff_back', 0.05)
    for j in range(n + 1):
        t = j / n
        ro, ri, uu = [], [], []
        for ci, az in enumerate(cols):
            ar = rad(az)
            edge_fade = min(1.0, min(az - a0, 360 - a0 - az) / 25.0)
            zb = HEAD.z - length * (0.80 + 0.20 * edge_fade) - jag * (tri(ci * 1.0) - .5)
            z = lerp(z_top, zb, t)
            zz = (z_top - z) / max(0.01, (z_top - (HEAD.z - length)))    # 0..1 measure down the length
            if shape == 'bob':
                r = lerp(1.0 + puff, 1.0 + puff + 0.10, math.sin(min(1, zz * 1.1) * math.pi) ** 0.8) - 0.22 * smooth(.65, 1, zz)
            elif shape == 'flare':
                r = 1.0 + puff + 0.02 + 0.30 * zz ** 1.6
            elif shape == 'curl':
                r = 1.0 + puff + 0.05 * zz + 0.14 * smooth(.7, 1, zz)
            else:
                r = 1.0 + puff + 0.02 + 0.06 * zz - 0.10 * smooth(.75, 1, zz)
            r += wave * math.sin(zz * 9 + ci * 1.2) * zz
            r += 0.02 * (tri(ci) - .5) * smooth(.2, 1, zz)        # strand ridges
            d = Vector((math.sin(ar) * HRX, -math.cos(ar) * HRY, 0))
            p = Vector((HEAD.x, HEAD.y + lift * zz, z)) + d * r
            th = thick * (1 - 0.75 * t)
            ro.append(p)
            ri.append(p - d.normalized() * th * (1 if j > 0 else 1.5))
            uu.append(hair_uv(lerp(0.30, 1.0, t), az))
        Po.append(ro), Pi.append(ri), UV.append(uu)
    mb.slab(Po, Pi, UV, W('head'), ref=(0, 0, HEAD.z - length / 2))


def hp_tail(mb, anchor, pts_rel, radii, flat=0.8, tie=None, tie_r=0.035, v=(0.25, 1.0), segs=10, twist=0.0):
    pts = catmull([anchor + Vector(p) for p in pts_rel], 6)
    mb.tube(pts, radii, strand_uv(*v), W('head'), segs=segs, flat=flat, twist=twist)
    if tie:
        d = (pts[2] - pts[0]).normalized()
        c = anchor + d * 0.012
        if tie == 'bow':
            pass
        else:
            mb.ellipsoid(c, (tie_r, tie_r, tie_r * .8), cuv(tie), W('head'), nu=10, nv=6)


def hp_twintails(mb, h, length=0.34, spread=0.10, el=30, az=100, r=0.052, tie='accent', drill=False, low=False, curl=0.0):
    for sx in (-1, 1):
        if low:
            A = head_pt(sx * 112, -28, 1.06)
            rel = [(0, 0, 0), (sx * 0.035, 0.01, -0.07), (sx * spread * .7, 0.0, -length * .55),
                   (sx * (spread * .6 - curl), -0.02, -length)]
        else:
            A = head_pt(sx * az, el, 1.10)
            rel = [(0, 0, 0), (sx * 0.085, 0.02, 0.02), (sx * (0.10 + spread), 0.03, -length * .45),
                   (sx * (0.08 + spread * (1 - curl * 4)), 0.02, -length)]
        if drill:
            base = catmull([A + Vector(p) for p in rel], 8)
            pts = []
            nn = len(base)
            for i, p in enumerate(base):
                t = i / (nn - 1)
                ang = t * math.tau * 3.2
                rr = 0.032 * math.sin(min(1, t * 4) * math.pi / 2) * (1 - t * .55)
                pts.append(p + Vector((math.cos(ang) * rr, math.sin(ang) * rr, 0)))
            mb.tube(pts, [r * .65, r * .8, r * .7, r * .5, r * .1], strand_uv(.2, 1), W('head'), segs=8)
        else:
            mb.tube(catmull([A + Vector(p) for p in rel], 6), [r * .55, r * 1.0, r * 1.05, r * .8, r * .12],
                    strand_uv(.25, 1), W('head'), segs=10, flat=.8)
        if tie == 'bow':
            rotz = Matrix.Rotation(rad(-sx * 62), 3, 'Z')
            mb.bow(A + Vector((sx * 0.012, 0, 0.012)), 0.045, cuv('accent'), W('head'), rot=rotz, knot_uv=cuv('accent2'))
        elif tie:
            mb.ellipsoid(A + Vector((sx * 0.02, 0.004, 0.004)), (.03, .03, .03), cuv(tie), W('head'), nu=10, nv=6)


def hp_ponytail(mb, h, length=0.36, high=True, side=0, r=0.06, tie='accent', curl=0.03):
    if side:
        A = head_pt(side * 105, 40, 1.10)
        rel = [(0, 0, 0), (side * 0.09, 0.02, 0.03), (side * 0.15, 0.03, -length * .45), (side * 0.11, 0.0, -length)]
    elif high:
        A = head_pt(180, 42, 1.12)
        rel = [(0, 0, 0), (0, 0.08, 0.05), (0, 0.15, -length * .35), (0, 0.13 - curl, -length * .75), (0, 0.08 - curl * 2, -length)]
    else:
        A = head_pt(180, -25, 1.08)
        rel = [(0, 0, 0), (0, 0.04, -0.05), (0, 0.06, -length * .6), (0, 0.035, -length)]
    mb.tube(catmull([A + Vector(p) for p in rel], 6), [r * .55, r * 1.0, r * 1.05, r * .85, r * .12], strand_uv(.25, 1),
            W('head'), segs=10, flat=.8)
    if tie == 'bow':
        rot = Matrix.Rotation(rad(180), 3, 'Z') if not side else Matrix.Rotation(rad(-side * 70), 3, 'Z')
        mb.bow(A + Vector((0, 0.012, 0.012)), 0.055, cuv('accent'), W('head'), rot=rot, knot_uv=cuv('accent2'))
    elif tie:
        mb.ellipsoid(A + Vector(rel[1]) * .25, (.033, .033, .033), cuv(tie), W('head'), nu=10, nv=6)


def hp_buns(mb, h, r=0.068, el=42, az=62, n=2, tie=None, cover=False):
    sides = (-1, 1) if n == 2 else (0,)
    for sx in sides:
        c = head_pt(sx * az, el, 1.24) if n == 2 else head_pt(180, 62, 1.22)

        def uvf(t=0, a=0, **k):
            return suv('hair')(t=lerp(.08, .48, t), a=a * .5)
        mb.ellipsoid(c, (r, r, r * .92), uvf, W('head'), nu=14, nv=9)
        if tie:
            d = (c - HEAD).normalized()
            rotm = Vector((0, 0, 1)).rotation_difference(d).to_matrix()
            mb.torus(c - d * r * .72, r * .62, 0.014, cuv(tie), W('head'), rot=rotm, segs=14, rsegs=6)
        if cover:   # bun covers (odango caps) with ribbon tails
            d = (c - HEAD).normalized()
            mb.ellipsoid(c + d * r * .35, (r * .9, r * .9, r * .8), cuv('accent'), W('head'), nu=12, nv=7)


def hp_braids(mb, h, length=0.30, twin=True, r=0.04, tie='accent', front=False):
    sides = (-1, 1) if twin else (0,)
    for sx in sides:
        if twin:
            A = head_pt(sx * (100 if not front else 82), -34, 1.05)
            dirv = Vector((sx * 0.02, -0.035 if front else 0.0, -1)).normalized()
        else:
            A = head_pt(180, -30, 1.08)
            dirv = Vector((0, 0.1, -1)).normalized()
        nseg = max(3, int(length / (r * 1.25)))
        for i in range(nseg):
            t = i / (nseg - 1)
            c = A + dirv * (i * r * 1.25) + Vector((sx * 0.006 * (1 if i % 2 else -1), 0, 0))
            rr = r * (1 - 0.3 * t)
            mb.ellipsoid(c, (rr, rr * .9, rr * .86), strand_uv(.3 + .5 * t, .4 + .5 * t), W('head'), nu=10, nv=6)
        c = A + dirv * (nseg * r * 1.25 - r * .3)
        if tie:
            mb.ellipsoid(c, (r * .6, r * .6, r * .5), cuv(tie), W('head'), nu=8, nv=5)
        mb.tube([c, c + dirv * r * 1.6], [r * .55, r * .7, r * .1], strand_uv(.85, 1), W('head'), segs=8)


def hp_sidelocks(mb, h, length=0.26, r=0.034, az=76, curl=0.0):
    for sx in (-1, 1):
        A = head_pt(sx * az, 14, 1.07)
        B = head_pt(sx * (az + 2), -30, 1.10)
        end = Vector((B.x + sx * (0.012 - curl), B.y - 0.012, HEAD.z - length))
        mid = Vector((B.x + sx * 0.012, B.y - 0.005, lerp(B.z, end.z, .5)))
        mb.tube(catmull([A, B, mid, end], 6), [r * .7, r, r * .95, r * .7, r * .1], strand_uv(.3, 1), W('head'), segs=8,
                flat=.55, ref=(0, 0.05, HEAD.z - .1))


def hp_ahoge(mb, h, size=1.0, kind='curl'):
    A = head_pt(0, 86, 1.0 + h.get('puff', .1))
    if kind == 'curl':
        rel = [(0, 0, -0.01), (0.005, -0.02, 0.06), (0.04, -0.035, 0.105), (0.085, -0.03, 0.085), (0.10, -0.02, 0.05)]
    elif kind == 'double':
        rel = [(0, 0, -0.01), (-0.01, -0.02, 0.06), (-0.05, -0.03, 0.10), (-0.09, -0.025, 0.09)]
        mb.tube(catmull([A + Vector(p) * size for p in rel], 5), [.012, .014, .010, .002], strand_uv(.05, .3), W('head'),
                segs=6, flat=.6)
        rel = [(0, 0, -0.01), (0.01, -0.02, 0.05), (0.05, -0.03, 0.085), (0.085, -0.02, 0.07)]
    else:   # bolt / antenna
        rel = [(0, 0, -0.01), (0.0, -0.01, 0.07), (0.03, -0.02, 0.10), (0.01, -0.02, 0.14)]
    mb.tube(catmull([A + Vector(p) * size for p in rel], 5), [.013, .016, .012, .002], strand_uv(.05, .3), W('head'),
            segs=6, flat=.6)


def hp_spikes(mb, h, kind='crown', size=1.0):
    """chunky spikes sticking out of the cap."""
    puff = 1.0 + h.get('puff', .1)
    sets = {
        'crown': [(0, 70, .12, 0, 20), (-45, 62, .12, -20, 10), (45, 62, .12, 20, 10), (-95, 55, .12, -30, 0),
                  (95, 55, .12, 30, 0), (-150, 55, .13, -15, -10), (150, 55, .13, 15, -10), (180, 75, .12, 0, 0)],
        'back': [(-150, 20, .16, -25, -25), (150, 20, .16, 25, -25), (180, 40, .17, 0, -10), (-120, -5, .14, -35, -35),
                 (120, -5, .14, 35, -35), (180, 0, .16, 0, -40), (-165, -25, .13, -15, -50), (165, -25, .13, 15, -50)],
        'mohawk': [(0, 62, .13, 0, 25), (0, 82, .16, 0, 10), (180, 68, .16, 0, 0), (180, 46, .14, 0, -10),
                   (180, 24, .12, 0, -20)],
        'side': [(-100, 30, .15, -30, -10), (100, 30, .15, 30, -10), (-110, 0, .14, -35, -30), (110, 0, .14, 35, -30),
                 (-80, 50, .11, -30, 10), (80, 50, .11, 30, 10)],
        'messy': [(-30, 75, .10, -25, 15), (40, 70, .10, 30, 10), (-100, 50, .11, -30, 5), (110, 45, .11, 30, 0),
                  (170, 60, .12, 10, -5), (-150, 30, .12, -20, -20), (150, 25, .12, 20, -25), (0, 88, .09, 5, 0)],
        'horn': [(-50, 58, .15, -15, 5), (50, 58, .15, 15, 5)],
    }
    for az, el, ln, daz, d_el in sets[kind]:
        A = head_pt(az, el, puff * 0.94)
        tipd = hdir(az + daz, el + d_el)
        mid = A + (hdir(az, el) * .6 + tipd * .4) * ln * size * .5
        tip = A + tipd * ln * size
        w = ln * size * .42
        mb.tube(catmull([A, mid, tip], 4), [w, w * .75, w * .1], strand_uv(.1, .7), W('head'), segs=7, flat=.75,
                ref=HEAD)


def hp_tuft(mb, h, items=()):
    """free strands: items = [(az, el, length, width, daz, d_el)] lying over the cap (extra bang tufts / cowlicks)."""
    puff = 1.0 + h.get('puff', .1)
    for az, el, ln, w, daz, d_el in items:
        pts = []
        for i in range(5):
            t = i / 4
            pts.append(head_pt(az + daz * t, el + d_el * t, lerp(puff + .02, 1.07, t)))
        mb.tube(pts, [w, w * 1.05, w * .8, w * .08], strand_uv(.15, .65), W('head'), segs=6, flat=.45, ref=HEAD)


HAIR_PARTS = dict(curtain=hp_curtain, twintails=hp_twintails, ponytail=hp_ponytail, buns=hp_buns, braids=hp_braids,
                  sidelocks=hp_sidelocks, ahoge=hp_ahoge, spikes=hp_spikes, tuft=hp_tuft)


def build_hair(mb, av):
    h = av['hair']
    build_hair_cap(mb, h)
    for nm, p in h.get('parts', ()):
        HAIR_PARTS[nm](mb, h, **p)


# ---------------------------------------------------------------------------------------------- head accessories
def on_head(az, el, k=1.0, roll=0.0):
    """matrix placing local +Z along the head normal at (az, el), origin on the (puffed) surface."""
    p = head_pt(az, el, k)
    d = hdir(az, el)
    q = Vector((0, 0, 1)).rotation_difference(d)
    return Matrix.Translation(p) @ q.to_matrix().to_4x4() @ Matrix.Rotation(rad(roll), 4, 'Z')


def ac_santa_hat(mb, av, col='extra', tilt=1):
    k = 1.0 + av['hair'].get('puff', .1) + 0.02
    mb.push(Matrix.Translation(HEAD) @ Matrix.Rotation(rad(-10), 4, 'X') @ Matrix.Rotation(rad(6 * tilt), 4, 'Y'))
    zr = HRZ * k * math.sin(rad(28))
    rr = HRX * k * math.cos(rad(28)) * 1.02
    pts = catmull([(0, 0, zr), (0.01 * tilt, 0.01, zr + 0.10), (0.07 * tilt, 0.03, zr + 0.19), (0.17 * tilt, 0.05, zr + 0.20),
                   (0.25 * tilt, 0.06, zr + 0.12)], 5)
    mb.tube(pts, [rr, rr * .80, rr * .52, rr * .30, rr * .14], cuv(col), W('head'), segs=14)
    mb.torus((0, 0, zr), rr * 1.0, 0.036, cuv('white'), W('head'), sy=HRY / HRX, segs=24, rsegs=8)
    mb.ellipsoid(pts[-1], (.045, .045, .045), cuv('white'), W('head'), nu=10, nv=7)
    mb.pop()


def ac_beanie(mb, av, col='accent', pom=True, band='accent2'):
    k = 1.0 + av['hair'].get('puff', .1) + 0.035
    mb.push(Matrix.Translation(HEAD) @ Matrix.Rotation(rad(-14), 4, 'X'))
    mb.ellipsoid((0, 0, 0), (HRX * k, HRY * k, HRZ * k * 1.08), cuv(col), W('head'), nu=20, nv=7, el0=22, el1=90)
    zr = HRZ * k * math.sin(rad(22))
    mb.torus((0, 0, zr), HRX * k * math.cos(rad(22)), 0.032, cuv(band), W('head'), sy=HRY / HRX, segs=24, rsegs=8)
    if pom:
        mb.ellipsoid((0, 0, HRZ * k * 1.08 + 0.03), (.05, .05, .05), cuv('white'), W('head'), nu=10, nv=7)
    mb.pop()


def ac_cap(mb, av, col='accent', back=False, visor='accent2'):
    k = 1.0 + av['hair'].get('puff', .1) + 0.03
    mb.push(Matrix.Translation(HEAD) @ Matrix.Rotation(rad(180 if back else 0), 4, 'Z') @ Matrix.Rotation(rad(-12), 4, 'X'))
    mb.ellipsoid((0, 0, 0), (HRX * k, HRY * k, HRZ * k * 1.02), cuv(col), W('head'), nu=20, nv=7, el0=24, el1=90)
    z = HRZ * k * math.sin(rad(24))
    mb.ellipsoid((0, -HRY * k * 1.12, z + 0.004), (0.15, 0.13, 0.014), cuv(visor), W('head'), nu=14, nv=5)
    mb.ellipsoid((0, 0, HRZ * k * 1.02), (.018, .018, .01), cuv(visor), W('head'), nu=8, nv=4)
    mb.pop()


def ac_witch_hat(mb, av, col='dark', band='accent', tilt=1):
    k = 1.0 + av['hair'].get('puff', .1) + 0.02
    mb.push(Matrix.Translation(HEAD) @ Matrix.Rotation(rad(-12), 4, 'X') @ Matrix.Rotation(rad(8 * tilt), 4, 'Y'))
    zr = HRZ * k * math.sin(rad(30))
    rr = HRX * k * math.cos(rad(30))
    mb.lathe([(rr * 1.9, zr - 0.012), (rr * 1.95, zr), (rr * 1.0, zr + 0.022), (0.01, zr + 0.03)], cuv(col), W('head'),
             segs=24, sy=.95, mod=lambda u, t: 1 + .04 * math.sin(u * math.tau * 3))
    pts = catmull([(0, 0, zr), (0.0, 0.01, zr + 0.13), (0.05 * tilt, 0.04, zr + 0.25), (0.13 * tilt, 0.07, zr + 0.27)], 5)
    mb.tube(pts, [rr, rr * .62, rr * .30, rr * .04], cuv(col), W('head'), segs=14)
    mb.torus((0, 0, zr + 0.025), rr * .98, 0.02, cuv(band), W('head'), sy=.95, segs=24, rsegs=6)
    mb.ellipsoid((0, -rr * .98, zr + 0.03), (.03, .012, .026), cuv('gold'), W('head'), nu=8, nv=5)
    mb.pop()


def ac_crown(mb, av, col='gold', small=True, tilt=0):
    k = 1.0 + av['hair'].get('puff', .1)
    az, el = (25 * tilt, 68) if small else (0, 80)
    mb.push(on_head(az, el, k + 0.01))
    r = 0.062 if small else 0.10
    n = 5
    mb.lathe([(r * .92, -0.012), (r, 0.03), (r * 1.08, 0.085), (r * 1.0, 0.085), (r * .9, 0.03)], cuv(col), W('head'), segs=n * 4,
             mod=lambda u, t: 1.0, caps=(True, False))
    for i in range(n):
        a = (i + .5) / n * math.tau
        p = Vector((math.sin(a) * r * 1.08, -math.cos(a) * r * 1.08, 0.085))
        mb.tube([p, p + Vector((math.sin(a) * .006, -math.cos(a) * .006, 0.035))], [r * .30, r * .05], cuv(col), W('head'),
                segs=6)
        mb.ellipsoid(p + Vector((0, 0, 0.04)), (.011, .011, .011), cuv('extra'), W('head'), nu=6, nv=4)
    mb.torus((0, 0, 0.012), r * .97, 0.009, cuv('extra'), W('head'), segs=n * 4, rsegs=5)
    mb.pop()


def _ear_cone(mb, base_r, h, depth, uvo, uvi, lean=0.0):
    mb.lathe([(base_r, -0.02), (base_r * .92, h * .25), (base_r * .55, h * .7), (0.006, h)], uvo, W('head'), segs=12, sy=depth,
             mod=None)
    mb.lathe([(base_r * .62, 0.0), (base_r * .55, h * .25), (base_r * .30, h * .62), (0.004, h * .84)], uvi, W('head'), segs=10,
             sy=depth, cy=-base_r * depth * .52)


def ac_cat_ears(mb, av, col='hair', inner='extra', size=1.0, fox=False):
    k = 1.0 + av['hair'].get('puff', .1)
    uvo = suv('hair', .0, .5) if col == 'hair' else cuv(col)
    for sx in (-1, 1):
        mb.push(on_head(sx * 42, 52, k - 0.03, roll=0) @ Matrix.Rotation(rad(sx * 8), 4, 'Y'))
        _ear_cone(mb, 0.062 * size, (0.13 if not fox else 0.17) * size, 0.55, uvo, cuv(inner))
        mb.pop()


def ac_bunny_ears(mb, av, col='white', inner='extra', flop=False):
    k = 1.0 + av['hair'].get('puff', .1)
    uvo = suv('hair', .0, .5) if col == 'hair' else cuv(col)
    for sx in (-1, 1):
        mb.push(on_head(sx * 22, 70, k - 0.03) @ Matrix.Rotation(rad(sx * (6 if not (flop and sx > 0) else 6)), 4, 'Y'))
        if flop and sx > 0:
            pts = catmull([(0, 0, 0), (0, 0, 0.12), (0.03, -0.03, 0.19), (0.09, -0.07, 0.17)], 5)
        else:
            pts = catmull([(0, 0, 0), (0, 0, 0.12), (0, 0.005, 0.24)], 5)
        mb.tube(pts, [.036, .046, .042, .012], uvo, W('head'), segs=10, flat=.5, ref=None)
        mb.tube([p + Vector((0, -0.016, 0)) for p in pts[2:-1]], [.012, .026, .022, .004], cuv(inner), W('head'), segs=8,
                flat=.4)
        mb.pop()


def ac_bear_ears(mb, av, col='hair', inner='extra', size=1.0):
    k = 1.0 + av['hair'].get('puff', .1)
    uvo = suv('hair', .0, .4) if col == 'hair' else cuv(col)
    for sx in (-1, 1):
        mb.push(on_head(sx * 48, 52, k))
        mb.ellipsoid((0, 0, 0.012), (.066 * size, .034 * size, .066 * size), uvo, W('head'), nu=12, nv=8)
        mb.ellipsoid((0, -0.022 * size, 0.014), (.038 * size, .018 * size, .038 * size), cuv(inner), W('head'), nu=10, nv=6)
        mb.pop()


def ac_horns(mb, av, col='extra', kind='devil', size=1.0):
    k = 1.0 + av['hair'].get('puff', .1)
    for sx in (-1, 1):
        mb.push(on_head(sx * 50, 50, k - 0.02))
        if kind == 'devil':
            pts = catmull([(0, 0, 0), (sx * 0.03, 0, 0.055), (sx * 0.035, 0, 0.11), (sx * 0.0, 0, 0.155)], 5)
            mb.tube([Vector(p) * size for p in pts], [.034 * size, .028 * size, .018 * size, .003], cuv(col), W('head'), segs=8)
        elif kind == 'oni':
            mb.lathe([(0.03 * size, -0.01), (0.022 * size, 0.045 * size), (0.003, 0.11 * size)], cuv(col), W('head'), segs=8)
        elif kind == 'ram':
            pts = []
            for i in range(14):
                t = i / 13
                a = t * math.pi * 1.5
                pts.append(Vector((sx * (0.055 - 0.055 * math.cos(a)) * (1 - t * .3), 0.055 * math.sin(a) * (1 - t * .3) * -1,
                                   0.01 + 0.02 * t)) * size)
            mb.tube(pts, [.034 * size, .03 * size, .022 * size, .004], cuv(col), W('head'), segs=8)
        mb.pop()


def ac_halo(mb, av, col='gold'):
    mb.torus(HEAD + Vector((0, 0.01, 0.34)), 0.11, 0.014, cuv(col), W('head'), segs=24, rsegs=6,
             rot=Matrix.Rotation(rad(-12), 3, 'X'))


def ac_bow(mb, av, col='accent', where='top', size=0.07, tails=False):
    k = 1.0 + av['hair'].get('puff', .1)
    if where == 'top':
        mb.bow(head_pt(0, 72, k + 0.06), size, cuv(col), W('head'), rot=Matrix.Rotation(rad(-18), 3, 'X'),
               knot_uv=cuv('accent2'))
    elif where == 'side':
        M = Matrix.Rotation(rad(-50), 3, 'Z') @ Matrix.Rotation(rad(25), 3, 'Y')
        mb.bow(head_pt(52, 44, k + 0.05), size, cuv(col), W('head'), rot=M, knot_uv=cuv('accent2'))
    else:   # back
        mb.bow(head_pt(180, 20, k + 0.10), size * 1.5, cuv(col), W('head'), rot=Matrix.Rotation(rad(180), 3, 'Z'),
               knot_uv=cuv('accent2'), tails=True)


def ac_headband(mb, av, col='accent', deco=None):
    k = 1.0 + av['hair'].get('puff', .1) + 0.012
    rot = Matrix.Rotation(rad(90), 3, 'X') @ Matrix.Rotation(rad(90), 3, 'Z')
    mb.push(Matrix.Translation(HEAD) @ Matrix.Rotation(rad(-8), 4, 'X'))
    mb.torus((0, 0, 0), HRX * k, 0.014, cuv(col), W('head'), sy=HRZ / HRX * 1.02, segs=28, rsegs=6,
             rot=Matrix.Rotation(rad(-90), 3, 'X'), arc=(-100, 100), flat=1.6)
    if deco == 'star':
        mb.star((HRX * k * .62, -0.02, HRZ * k * .80), 0.05, 0.012, cuv('gold'), W('head'), rot=Matrix.Rotation(rad(-35), 3, 'Y'))
    elif deco == 'flower':
        _flower(mb, Vector((HRX * k * .66, -0.03, HRZ * k * .76)), 0.03)
    mb.pop()


def _flower(mb, c, r, petal='white', mid='gold'):
    for i in range(5):
        a = i / 5 * math.tau
        mb.ellipsoid(c + Vector((math.cos(a) * r, 0, math.sin(a) * r)), (r * .68, r * .4, r * .68), cuv(petal), W('head'),
                     nu=8, nv=5)
    mb.ellipsoid(c + Vector((0, -r * .3, 0)), (r * .5, r * .4, r * .5), cuv(mid), W('head'), nu=8, nv=5)


def ac_flower(mb, av, petal='white', mid='gold', side=1):
    k = 1.0 + av['hair'].get('puff', .1)
    p = head_pt(side * 62, 34, k + 0.035)
    mb.push(Matrix.Translation(p) @ Matrix.Rotation(rad(side * 55), 4, 'Z'))
    _flower(mb, Vector((0, 0, 0)), 0.034, petal, mid)
    mb.pop()


def ac_star_clip(mb, av, col='gold', side=1, size=0.045):
    k = 1.0 + av['hair'].get('puff', .1)
    p = head_pt(side * 58, 30, k + 0.03)
    mb.star(p, size, 0.012, cuv(col), W('head'), rot=Matrix.Rotation(rad(side * 52), 3, 'Z'))


def ac_headphones(mb, av, col='dark', cup='accent', muffs=False):
    k = 1.0 + av['hair'].get('puff', .1) + 0.02
    mb.push(Matrix.Translation(HEAD))
    mb.torus((0, 0, 0), HRX * k * 1.04, 0.016, cuv(col), W('head'), sy=HRZ / HRX * 1.04, segs=24, rsegs=6,
             rot=Matrix.Rotation(rad(-90), 3, 'X'), arc=(-80, 80), flat=1.5)
    for sx in (-1, 1):
        c = Vector((sx * HRX * (k + 0.03), 0, -0.02))
        if muffs:
            mb.ellipsoid(c, (.05, .072, .072), cuv(cup), W('head'), nu=12, nv=8)
        else:
            mb.ellipsoid(c, (.04, .066, .074), cuv(col), W('head'), nu=12, nv=8)
            mb.ellipsoid(c + Vector((sx * .025, 0, 0)), (.025, .046, .052), cuv(cup), W('head'), nu=10, nv=6)
    mb.pop()


def ac_antlers(mb, av, col='gold'):
    k = 1.0 + av['hair'].get('puff', .1)
    for sx in (-1, 1):
        mb.push(on_head(sx * 40, 60, k - 0.02))
        main = catmull([(0, 0, 0), (sx * .02, 0, .07), (sx * .06, 0, .13), (sx * .07, 0, .19)], 4)
        mb.tube(main, [.02, .017, .013, .008], cuv(col), W('head'), segs=6)
        mb.tube([main[5], Vector(main[5]) + Vector((-sx * .03, 0, .06))], [.013, .007], cuv(col), W('head'), segs=6)
        mb.tube([main[9], Vector(main[9]) + Vector((sx * .05, 0, .03))], [.012, .006], cuv(col), W('head'), segs=6)
        for p in (main[-1], Vector(main[5]) + Vector((-sx * .03, 0, .06)), Vector(main[9]) + Vector((sx * .05, 0, .03))):
            mb.ellipsoid(p, (.011, .011, .011), cuv(col), W('head'), nu=6, nv=4)
        mb.pop()


def ac_tophat(mb, av, col='dark', band='accent', tilt=1, size=1.0):
    k = 1.0 + av['hair'].get('puff', .1)
    mb.push(on_head(30 * tilt, 62, k - 0.005))
    r = 0.07 * size
    mb.lathe([(r * 1.6, -0.006), (r * 1.6, 0.006), (r * 1.0, 0.012), (r * .95, 0.07 * size), (r * 1.12, 0.13 * size)],
             cuv(col), W('head'), segs=18)
    mb.torus((0, 0, 0.022), r * 1.0, 0.012, cuv(band), W('head'), segs=18, rsegs=5)
    mb.pop()


def ac_goggles(mb, av, col='dark', lens='accent'):
    k = 1.0 + av['hair'].get('puff', .1) + 0.015
    mb.push(Matrix.Translation(HEAD) @ Matrix.Rotation(rad(-34), 4, 'X'))
    mb.torus((0, 0, 0), HRX * k, 0.014, cuv(col), W('head'), sy=HRY / HRX, segs=28, rsegs=6, flat=1.8)
    for sx in (-1, 1):
        c = Vector((sx * 0.07, -HRY * k * .95, 0))
        mb.ellipsoid(c, (.055, .024, .046), cuv(col), W('head'), nu=12, nv=6)
        mb.ellipsoid(c + Vector((0, -0.012, 0)), (.042, .018, .034), cuv(lens), W('head'), nu=12, nv=6)
    mb.pop()


def ac_elf_hat(mb, av, col='accent', trim='accent2'):
    k = 1.0 + av['hair'].get('puff', .1) + 0.02
    mb.push(Matrix.Translation(HEAD) @ Matrix.Rotation(rad(-12), 4, 'X'))
    zr = HRZ * k * math.sin(rad(34))
    rr = HRX * k * math.cos(rad(34))
    pts = catmull([(0, 0, zr), (0, 0.01, zr + 0.12), (0, 0.05, zr + 0.24), (0, 0.13, zr + 0.28)], 5)
    mb.tube(pts, [rr, rr * .66, rr * .30, rr * .06], cuv(col), W('head'), segs=14)
    # zig-zag brim
    n = 9
    for i in range(n):
        a = i / n * math.tau
        p = Vector((math.sin(a) * rr, -math.cos(a) * rr * HRY / HRX, zr))
        out = Vector((math.sin(a), -math.cos(a), 0))
        mb.tube([p + Vector((0, 0, 0.02)), p + out * 0.03 + Vector((0, 0, -0.035))], [.05, .006], cuv(trim), W('head'), segs=6,
                flat=.35, ref=(0, 0, zr))
    mb.ellipsoid(pts[-1], (.026, .026, .026), cuv('gold'), W('head'), nu=8, nv=5)
    mb.pop()


def ac_tiara(mb, av, col='gold', gem='extra'):
    k = 1.0 + av['hair'].get('puff', .1) + 0.012
    mb.push(Matrix.Translation(HEAD) @ Matrix.Rotation(rad(-52), 4, 'X'))
    mb.torus((0, 0, 0), HRX * k, 0.009, cuv(col), W('head'), sy=HRY / HRX, segs=28, rsegs=5, arc=(-70, 70))
    for i, (az, hgt) in enumerate(((0, .05), (-22, .032), (22, .032))):
        a = rad(az)
        p = Vector((math.sin(a) * HRX * k, -math.cos(a) * HRY * k, 0))
        mb.tube([p, p + Vector((0, 0, hgt))], [.016, .003], cuv(col), W('head'), segs=6, flat=.5, ref=(0, 0, 0))
        mb.ellipsoid(p + Vector((0, -0.006, hgt * .35)), (.009, .007, .011), cuv(gem), W('head'), nu=6, nv=4)
    mb.pop()


def ac_mask_up(mb, av, col='white'):   # festival / fox mask worn on the side of the head
    k = 1.0 + av['hair'].get('puff', .1) + 0.03
    mb.push(on_head(62, 40, k))
    mb.ellipsoid((0, 0, 0), (.075, .085, .022), cuv(col), W('head'), nu=14, nv=6)
    for sx in (-1, 1):
        mb.ellipsoid((sx * .03, -0.01, 0.018), (.018, .008, .008), cuv('dark'), W('head'), nu=8, nv=4)
        mb.lathe([(0.03, 0), (0.004, 0.06)], cuv(col), W('head'), cx=sx * .045, cy=-0.07, segs=6, sy=.5)
    mb.ellipsoid((0, 0.03, 0.02), (.012, .02, .008), cuv('extra'), W('head'), nu=8, nv=4)
    mb.pop()


def ac_bandana(mb, av, col='accent'):
    k = 1.0 + av['hair'].get('puff', .1) + 0.012
    mb.push(Matrix.Translation(HEAD) @ Matrix.Rotation(rad(-22), 4, 'X'))
    mb.torus((0, 0, HRZ * k * .30), HRX * k * .955, 0.016, cuv(col), W('head'), sy=HRY / HRX, segs=28, rsegs=6, flat=2.2)
    for d in (-1, 1):
        mb.tube([(0.03, HRY * k * .95, HRZ * k * .3), (0.05 + d * .03, HRY * k * 1.25, HRZ * k * .3 - 0.05 + d * .02)],
                [.02, .028, .004], cuv(col), W('head'), segs=6, flat=.3, ref=(0, 0, 0))
    mb.pop()


def ac_snowflake(mb, av, col='white', side=1):
    k = 1.0 + av['hair'].get('puff', .1)
    p = head_pt(side * 58, 34, k + 0.03)
    mb.star(p, 0.05, 0.008, cuv(col), W('head'), rot=Matrix.Rotation(rad(side * 52), 3, 'Z'), n=6, inner=.3)


def ac_holly(mb, av, side=1):
    k = 1.0 + av['hair'].get('puff', .1)
    p = head_pt(side * 55, 40, k + 0.03)
    mb.push(Matrix.Translation(p) @ Matrix.Rotation(rad(side * 50), 4, 'Z'))
    for a in (-35, 35):
        mb.push(Matrix.Rotation(rad(a), 4, 'Y'))
        mb.ellipsoid((0, 0, 0.04), (.024, .008, .045), cuv('accent2'), W('head'), nu=8, nv=6)
        mb.pop()
    for dx, dz in ((-.012, 0), (.012, 0), (0, .018)):
        mb.ellipsoid((dx, -0.012, dz), (.014, .014, .014), cuv('extra'), W('head'), nu=8, nv=5)
    mb.pop()


ACCESSORIES = dict(santa_hat=ac_santa_hat, beanie=ac_beanie, cap=ac_cap, witch_hat=ac_witch_hat, crown=ac_crown,
                   cat_ears=ac_cat_ears, bunny_ears=ac_bunny_ears, bear_ears=ac_bear_ears, horns=ac_horns, halo=ac_halo,
                   bow=ac_bow, headband=ac_headband, flower=ac_flower, star_clip=ac_star_clip, headphones=ac_headphones,
                   antlers=ac_antlers, tophat=ac_tophat, goggles=ac_goggles, elf_hat=ac_elf_hat, tiara=ac_tiara,
                   mask=ac_mask_up, bandana=ac_bandana, snowflake=ac_snowflake, holly=ac_holly)


# ---------------------------------------------------------------------------------------------- animation
def _rest(arm):
    return {b.name: b.matrix_local.to_3x3() for b in arm.data.bones}


def _expand(pose):
    """'arm_upper': (rx, ry, rz) applies to L and mirrored (ry, rz negated) to R; explicit _L/_R wins."""
    out = {}
    for k, v in pose.items():
        if k in ('loc', 'scale'):
            out[k] = v
        elif k.endswith('_L') or k.endswith('_R') or k in ('root', 'hips', 'spine', 'chest', 'head'):
            out[k] = v
    for k, v in pose.items():
        if k in ('arm_upper', 'arm_lower', 'hand', 'leg_upper', 'leg_lower', 'foot'):
            out.setdefault(k + '_L', v)
            out.setdefault(k + '_R', (v[0], -v[1], -v[2]))
    return out


def apply_pose(arm, rest, pose, frame=None):
    pose = _expand(pose)
    for pb in arm.pose.bones:
        pb.rotation_mode = 'QUATERNION'
        e = pose.get(pb.name, (0, 0, 0))
        R = Euler((rad(e[0]), rad(e[1]), rad(e[2])), 'XYZ').to_matrix()
        Mr = rest[pb.name]
        pb.rotation_quaternion = (Mr.inverted() @ R @ Mr).to_quaternion()
        if pb.name == 'hips':
            loc = Vector(pose.get('loc', (0, 0, 0)))
            pb.location = Mr.inverted() @ loc
        if pb.name == 'root':
            pb.scale = Vector(pose.get('scale', (1, 1, 1)))
        if frame is not None:
            pb.keyframe_insert('rotation_quaternion', frame=frame)
            if pb.name == 'hips':
                pb.keyframe_insert('location', frame=frame)
            if pb.name == 'root':
                pb.keyframe_insert('scale', frame=frame)


def P(**k):
    return k


# rotation convention (armature axes, degrees): X+ = pitch forward for the torso/head, swing BACK for limbs hanging
# down; Y = roll (arm raise: L arm raises with Y-); Z = yaw.
A_REST = dict(arm_upper=(0, 6, 0), arm_lower=(-8, 0, 0))
ANIMS = {
    # name: (length frames, loop, [(frame, pose)])
    'idle_loop': (60, True, [
        (0, P(loc=(0, 0, 0), spine=(1, 0, 0), head=(0, 0, 0), arm_upper=(0, 8, 0), arm_lower=(-10, 0, 0))),
        (15, P(loc=(0, 0, -0.006), spine=(2.5, 0, 0), chest=(1, 0, 0), head=(-1.5, 2, 2), arm_upper=(0, 4, 0), arm_lower=(-14, 0, 0),
               leg_upper=(-4, 0, 0), leg_lower=(8, 0, 0))),
        (30, P(loc=(0, 0, 0), spine=(1, 0, 0), head=(0, 0, 0), arm_upper=(0, 8, 0), arm_lower=(-10, 0, 0))),
        (45, P(loc=(0, 0, -0.006), spine=(2.5, 0, 0), chest=(1, 0, 0), head=(-1.5, -2, -2), arm_upper=(0, 4, 0), arm_lower=(-14, 0, 0),
               leg_upper=(-4, 0, 0), leg_lower=(8, 0, 0))),
    ]),
    'run_loop': (16, True, [
        (0, P(loc=(0, 0, -0.012), hips=(14, 0, 8), spine=(4, 0, -6), chest=(2, 0, -8), head=(-12, 0, 6),
              leg_upper_L=(-55, 0, 0), leg_lower_L=(20, 0, 0), leg_upper_R=(35, 0, 0), leg_lower_R=(70, 0, 0),
              arm_upper_L=(55, 12, 0), arm_lower_L=(-70, 0, 0), arm_upper_R=(-60, -12, 0), arm_lower_R=(-80, 0, 0))),
        (4, P(loc=(0, 0, 0.022), hips=(14, 0, 0), spine=(4, 0, 0), chest=(2, 0, 0), head=(-12, 0, 0),
              leg_upper_L=(-10, 0, 0), leg_lower_L=(15, 0, 0), leg_upper_R=(-20, 0, 0), leg_lower_R=(95, 0, 0),
              arm_upper_L=(5, 12, 0), arm_lower_L=(-75, 0, 0), arm_upper_R=(-5, -12, 0), arm_lower_R=(-75, 0, 0))),
        (8, P(loc=(0, 0, -0.012), hips=(14, 0, -8), spine=(4, 0, 6), chest=(2, 0, 8), head=(-12, 0, -6),
              leg_upper_R=(-55, 0, 0), leg_lower_R=(20, 0, 0), leg_upper_L=(35, 0, 0), leg_lower_L=(70, 0, 0),
              arm_upper_R=(55, -12, 0), arm_lower_R=(-70, 0, 0), arm_upper_L=(-60, 12, 0), arm_lower_L=(-80, 0, 0))),
        (12, P(loc=(0, 0, 0.022), hips=(14, 0, 0), spine=(4, 0, 0), chest=(2, 0, 0), head=(-12, 0, 0),
               leg_upper_R=(-10, 0, 0), leg_lower_R=(15, 0, 0), leg_upper_L=(-20, 0, 0), leg_lower_L=(95, 0, 0),
               arm_upper_R=(5, -12, 0), arm_lower_R=(-75, 0, 0), arm_upper_L=(-5, 12, 0), arm_lower_L=(-75, 0, 0))),
    ]),
    'jump': (12, False, [
        (0, P(loc=(0, 0, -0.05), hips=(10, 0, 0), spine=(8, 0, 0), head=(-8, 0, 0), leg_upper=(-55, 0, 0), leg_lower=(95, 0, 0),
              foot=(-30, 0, 0), arm_upper=(40, 10, 0), arm_lower=(-30, 0, 0), scale=(1.06, 1.06, 0.90))),
        (4, P(loc=(0, 0, 0.02), hips=(-4, 0, 0), spine=(-6, 0, 0), head=(-10, 0, 0), leg_upper=(8, 0, 0), leg_lower=(6, 0, 0),
              foot=(35, 0, 0), arm_upper=(-20, -105, 0), arm_lower=(-10, 0, 0), scale=(0.94, 0.94, 1.10))),
        (12, P(loc=(0, 0, 0.0), hips=(0, 0, 0), spine=(-3, 0, 0), head=(-6, 0, 0), leg_upper_L=(-40, 0, 0), leg_lower_L=(70, 0, 0),
               leg_upper_R=(-8, 0, 0), leg_lower_R=(35, 0, 0), arm_upper=(-10, -95, 0), arm_lower=(-20, 0, 0), scale=(1, 1, 1))),
    ]),
    'fall_loop': (12, True, [
        (0, P(hips=(-6, 0, 0), spine=(-4, 0, 0), head=(10, 0, 0), leg_upper_L=(-30, -10, 0), leg_lower_L=(50, 0, 0),
              leg_upper_R=(10, 10, 0), leg_lower_R=(40, 0, 0), arm_upper_L=(0, -98, 0), arm_upper_R=(0, 84, 0),
              arm_lower=(-25, 0, 0))),
        (6, P(hips=(-6, 0, 0), spine=(-4, 0, 0), head=(10, 0, 0), leg_upper_L=(10, -10, 0), leg_lower_L=(40, 0, 0),
              leg_upper_R=(-30, 10, 0), leg_lower_R=(50, 0, 0), arm_upper_L=(0, -84, 0), arm_upper_R=(0, 98, 0),
              arm_lower=(-25, 0, 0))),
    ]),
    'win_loop': (24, True, [
        (0, P(loc=(0, 0, -0.035), spine=(6, 0, 0), head=(-4, 0, 0), leg_upper=(-40, 0, 0), leg_lower=(75, 0, 0), foot=(-20, 0, 0),
              arm_upper=(-30, -40, 0), arm_lower=(-70, 0, 0), scale=(1.05, 1.05, 0.92))),
        (6, P(loc=(0, 0, 0.09), spine=(-8, 0, 0), head=(-14, 0, 6), leg_upper_L=(-50, -8, 0), leg_lower_L=(85, 0, 0),
              leg_upper_R=(15, 8, 0), leg_lower_R=(60, 0, 0), foot=(30, 0, 0), arm_upper_L=(-10, -125, 0),
              arm_upper_R=(-10, 110, 0), arm_lower=(-15, 0, 0), scale=(0.95, 0.95, 1.08))),
        (10, P(loc=(0, 0, 0.11), spine=(-8, 0, 0), head=(-14, 0, 6), leg_upper_L=(-50, -8, 0), leg_lower_L=(85, 0, 0),
               leg_upper_R=(15, 8, 0), leg_lower_R=(60, 0, 0), foot=(30, 0, 0), arm_upper_L=(-10, -130, 0),
               arm_upper_R=(-10, 115, 0), arm_lower=(-10, 0, 0))),
        (16, P(loc=(0, 0, -0.03), spine=(6, 0, 0), head=(-2, 0, 0), leg_upper=(-38, 0, 0), leg_lower=(72, 0, 0), foot=(-20, 0, 0),
               arm_upper=(-20, -60, 0), arm_lower=(-60, 0, 0), scale=(1.06, 1.06, 0.90))),
        (20, P(loc=(0, 0, -0.01), spine=(3, 0, 0), head=(-4, 0, -4), leg_upper=(-15, 0, 0), leg_lower=(30, 0, 0),
               arm_upper=(-25, -50, 0), arm_lower=(-80, 0, 0))),
    ]),
    'lose_loop': (60, True, [
        (0, P(loc=(0, 0, -0.012), hips=(6, 0, 0), spine=(10, 0, 0), chest=(8, 0, 0), head=(10, 0, 5), arm_upper=(-12, 28, 0),
              arm_lower=(-6, 0, 0), leg_upper=(-6, -4, 0), leg_lower=(12, 0, 0))),
        (20, P(loc=(0, 0, -0.018), hips=(6, 0, 0), spine=(12, 0, 0), chest=(9, 0, 0), head=(13, 0, 5), arm_upper=(-12, 30, 0),
               arm_lower=(-6, 0, 0), leg_upper=(-8, -4, 0), leg_lower=(16, 0, 0))),
        (26, P(loc=(0, 0, -0.010), hips=(6, 0, 0), spine=(9, 0, 0), chest=(7, 0, 0), head=(8, 0, 5), arm_upper=(-12, 24, 0),
               arm_lower=(-6, 0, 0), leg_upper=(-6, -4, 0), leg_lower=(12, 0, 0))),
        (32, P(loc=(0, 0, -0.018), hips=(6, 0, 0), spine=(12, 0, 0), chest=(9, 0, 0), head=(13, 0, 5), arm_upper=(-12, 30, 0),
               arm_lower=(-6, 0, 0), leg_upper=(-8, -4, 0), leg_lower=(16, 0, 0))),
    ]),
    'hit': (16, False, [
        (0, P(arm_upper=(0, 8, 0), arm_lower=(-10, 0, 0))),
        (3, P(loc=(0, 0.035, 0.03), hips=(-16, 0, 0), spine=(-12, 0, 0), head=(-22, 0, 8), arm_upper_L=(20, -80, 0),
              arm_upper_R=(20, 95, 0), arm_lower=(-20, 0, 0), leg_upper_L=(-50, 0, 0), leg_lower_L=(70, 0, 0),
              leg_upper_R=(-10, 0, 0), leg_lower_R=(20, 0, 0), scale=(1.08, 1.08, 0.88))),
        (8, P(loc=(0, 0.02, 0.0), hips=(-8, 0, 0), spine=(-6, 0, 0), head=(-10, 0, -6), arm_upper_L=(10, -50, 0),
              arm_upper_R=(10, 55, 0), arm_lower=(-30, 0, 0), leg_upper_L=(-20, 0, 0), leg_lower_L=(35, 0, 0),
              scale=(0.97, 0.97, 1.05))),
        (16, P(arm_upper=(0, 8, 0), arm_lower=(-10, 0, 0))),
    ]),
    'glide_loop': (40, True, [
        (0, P(loc=(0, 0, 0.0), hips=(72, 0, 0), spine=(-6, 0, 0), chest=(-8, 0, 0), head=(-52, 0, 0), arm_upper=(0, -50, -12),
              arm_lower=(0, -6, 0), leg_upper=(22, -10, 0), leg_lower=(10, 0, 0), foot=(40, 0, 0))),
        (10, P(loc=(0, 0, 0.012), hips=(72, 4, 0), spine=(-6, 0, 0), chest=(-8, 0, 0), head=(-52, 0, -3), arm_upper=(0, -56, -12),
               arm_lower=(0, -10, 0), leg_upper_L=(28, -10, 0), leg_upper_R=(16, 10, 0), leg_lower=(14, 0, 0), foot=(40, 0, 0))),
        (20, P(loc=(0, 0, 0.0), hips=(72, 0, 0), spine=(-6, 0, 0), chest=(-8, 0, 0), head=(-52, 0, 0), arm_upper=(0, -50, -12),
               arm_lower=(0, -6, 0), leg_upper=(22, -10, 0), leg_lower=(10, 0, 0), foot=(40, 0, 0))),
        (30, P(loc=(0, 0, 0.012), hips=(72, -4, 0), spine=(-6, 0, 0), chest=(-8, 0, 0), head=(-52, 0, 3), arm_upper=(0, -56, -12),
               arm_lower=(0, -10, 0), leg_upper_L=(16, -10, 0), leg_upper_R=(28, 10, 0), leg_lower=(14, 0, 0), foot=(40, 0, 0))),
    ]),
    'hold_loop': (30, True, [
        (0, P(spine=(4, 0, 0), head=(4, 0, 0), arm_upper=(-48, 22, 0), arm_lower=(-42, 0, 0), leg_upper=(-6, -3, 0),
              leg_lower=(12, 0, 0), loc=(0, 0, -0.008))),
        (15, P(spine=(6, 0, 0), head=(6, 0, 0), arm_upper=(-52, 22, 0), arm_lower=(-46, 0, 0), leg_upper=(-10, -3, 0),
               leg_lower=(20, 0, 0), loc=(0, 0, -0.014))),
    ]),
    'wave_loop': (24, True, [
        (0, P(spine=(0, -3, 0), head=(-4, -6, 0), arm_upper_L=(0, 8, 0), arm_lower_L=(-10, 0, 0), arm_upper_R=(-10, 118, 0),
              arm_lower_R=(0, 30, 0), hand_R=(0, 10, 0))),
        (6, P(spine=(0, -4, 0), head=(-4, -8, 0), arm_upper_L=(0, 8, 0), arm_lower_L=(-10, 0, 0), arm_upper_R=(-10, 124, 0),
              arm_lower_R=(0, -25, 0), hand_R=(0, -15, 0), loc=(0, 0, -0.004))),
        (12, P(spine=(0, -3, 0), head=(-4, -6, 0), arm_upper_L=(0, 8, 0), arm_lower_L=(-10, 0, 0), arm_upper_R=(-10, 118, 0),
               arm_lower_R=(0, 30, 0), hand_R=(0, 10, 0))),
        (18, P(spine=(0, -4, 0), head=(-4, -8, 0), arm_upper_L=(0, 8, 0), arm_lower_L=(-10, 0, 0), arm_upper_R=(-10, 124, 0),
               arm_lower_R=(0, -25, 0), hand_R=(0, -15, 0), loc=(0, 0, -0.004))),
    ]),
}


ALL_ANIMS = dict(ANIMS)
ALL_ANIMS.update(gest.GESTURES)       # base clips + shared gestures = anim_lib.glb


def make_animations(arm, anims=None):
    rest = _rest(arm)
    arm.animation_data_create()
    ad = arm.animation_data
    for name, (length, loop, keys) in (anims or ANIMS).items():
        act = bpy.data.actions.new(name)
        ad.action = act
        if loop:
            allk = []
            for off in (-length, 0, length):
                allk += [(f + off, p) for f, p in keys]
            allk.append((2 * length, keys[0][1]))
        else:
            allk = keys
        for f, pose in allk:
            apply_pose(arm, rest, pose, frame=f)
        tr = ad.nla_tracks.new()
        tr.name = name
        st = tr.strips.new(name, 0, act)
        st.action_frame_start, st.action_frame_end = 0, length
        st.frame_start, st.frame_end = 0, length
        st.name = name
        ad.action = None
        tr.mute = True
    apply_pose(arm, rest, {})
    return rest


# ---------------------------------------------------------------------------------------------- materials / render
def make_materials(img):
    # export material: plain principled with the atlas (Godot replaces the shader, see chibi_toon.gdshader)
    m = bpy.data.materials.new('chibi')
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes.get('Principled BSDF')
    tex = nt.nodes.new('ShaderNodeTexImage')
    tex.image = img
    nt.links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])
    bsdf.inputs['Roughness'].default_value = 0.9
    bsdf.inputs['Metallic'].default_value = 0.0
    # render material: 2-tone toon
    t = bpy.data.materials.new('chibi_toon')
    t.use_nodes = True
    nt = t.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    tex = nt.nodes.new('ShaderNodeTexImage')
    tex.image = img
    dif = nt.nodes.new('ShaderNodeBsdfDiffuse')
    dif.inputs['Color'].default_value = (1, 1, 1, 1)
    s2r = nt.nodes.new('ShaderNodeShaderToRGB')
    ramp = nt.nodes.new('ShaderNodeValToRGB')
    ramp.color_ramp.interpolation = 'CONSTANT'
    ramp.color_ramp.elements[0].position = 0.0
    ramp.color_ramp.elements[0].color = (0, 0, 0, 1)
    ramp.color_ramp.elements[1].position = 0.02
    ramp.color_ramp.elements[1].color = (1, 1, 1, 1)
    # shadow colour = texture * tint, a little more saturated
    hsv = nt.nodes.new('ShaderNodeHueSaturation')
    hsv.inputs['Saturation'].default_value = 1.18
    hsv.inputs['Value'].default_value = 0.80
    tint = nt.nodes.new('ShaderNodeMix')
    tint.data_type = 'RGBA'
    tint.blend_type = 'MULTIPLY'
    tint.inputs[0].default_value = 1.0
    tint.inputs[7].default_value = (0.90, 0.80, 0.95, 1)
    mixn = nt.nodes.new('ShaderNodeMix')
    mixn.data_type = 'RGBA'
    em = nt.nodes.new('ShaderNodeEmission')
    geo = nt.nodes.new('ShaderNodeNewGeometry')
    dot = nt.nodes.new('ShaderNodeVectorMath')
    dot.operation = 'DOT_PRODUCT'
    dot.inputs[1].default_value = Vector((-0.42, -0.62, 0.66)).normalized()
    addn = nt.nodes.new('ShaderNodeMath')
    addn.operation = 'ADD'
    addn.inputs[1].default_value = 0.12
    nt.links.new(geo.outputs['Normal'], dot.inputs[0])
    nt.links.new(dot.outputs['Value'], addn.inputs[0])
    # the painted face (atlas rows above v=0.25) is never shaded: anime faces stay flat and clean
    uvn = nt.nodes.new('ShaderNodeUVMap')
    sep = nt.nodes.new('ShaderNodeSeparateXYZ')
    gt = nt.nodes.new('ShaderNodeMath')
    gt.operation = 'GREATER_THAN'
    gt.inputs[1].default_value = 0.252
    mx = nt.nodes.new('ShaderNodeMath')
    mx.operation = 'MAXIMUM'
    nt.links.new(uvn.outputs[0], sep.inputs[0])
    nt.links.new(sep.outputs['Y'], gt.inputs[0])
    nt.links.new(addn.outputs[0], mx.inputs[0])
    nt.links.new(gt.outputs[0], mx.inputs[1])
    nt.links.new(mx.outputs[0], ramp.inputs['Fac'])
    nt.links.new(tex.outputs['Color'], hsv.inputs['Color'])
    nt.links.new(hsv.outputs['Color'], tint.inputs[6])
    nt.links.new(ramp.outputs['Color'], mixn.inputs[0])
    nt.links.new(tint.outputs[2], mixn.inputs[6])
    nt.links.new(tex.outputs['Color'], mixn.inputs[7])
    nt.links.new(mixn.outputs[2], em.inputs['Color'])
    nt.links.new(em.outputs[0], out.inputs['Surface'])
    # outline
    o = bpy.data.materials.new('chibi_outline')
    o.use_nodes = True
    nt = o.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    em = nt.nodes.new('ShaderNodeEmission')
    em.inputs['Color'].default_value = (0.045, 0.02, 0.05, 1)
    nt.links.new(em.outputs[0], out.inputs['Surface'])
    o.use_backface_culling = True
    return m, t, o


def setup_scene(size):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.film_transparent = True
    sc.render.resolution_x = sc.render.resolution_y = size
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA'
    sc.view_settings.view_transform = 'Standard'
    sc.view_settings.look = 'None'
    sc.render.fps = 30
    try:
        sc.eevee.taa_render_samples = 32
    except Exception:
        pass
    sun = bpy.data.lights.new('sun', 'SUN')
    sun.energy = 3.0
    sun.angle = 0.0
    sun.use_shadow = False
    so = bpy.data.objects.new('sun', sun)
    sc.collection.objects.link(so)
    so.rotation_euler = Euler((rad(70), rad(0), rad(-38)), 'XYZ')
    cam = bpy.data.cameras.new('cam')
    co = bpy.data.objects.new('cam', cam)
    sc.collection.objects.link(co)
    sc.camera = co
    w = bpy.data.worlds.new('w')
    sc.world = w
    w.use_nodes = True
    w.node_tree.nodes['Background'].inputs[0].default_value = (1, 1, 1, 1)
    w.node_tree.nodes['Background'].inputs[1].default_value = 0.0
    return co


def aim(cam_ob, target, az, el, dist, lens):
    a, e = rad(az), rad(el)
    pos = Vector(target) + Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e))) * dist
    cam_ob.location = pos
    cam_ob.rotation_euler = (Vector(target) - pos).to_track_quat('-Z', 'Y').to_euler()
    cam_ob.data.lens = lens


PORTRAIT_POSE = {
    'cute': P(head=(2, -5, 6), spine=(0, 0, 0), arm_upper=(0, 8, 0)),
    'cool': P(head=(-2, 4, -8), spine=(0, 0, -4), arm_upper=(0, 8, 0)),
    'evil': P(head=(8, -3, 8), spine=(2, 0, 4), arm_upper=(0, 8, 0)),
}
FULL_POSE = {
    'cute': P(loc=(0, 0, 0), spine=(0, -3, 0), head=(0, -8, 4), arm_upper_L=(0, 4, 0), arm_lower_L=(-20, 0, 0),
              arm_upper_R=(-20, 122, 0), arm_lower_R=(-10, -20, 0), leg_upper_L=(-14, -4, 0), leg_lower_L=(30, 0, 0)),
    'cool': P(spine=(0, 4, -6), head=(-2, -4, 10), arm_upper_L=(18, -18, 0), arm_lower_L=(-95, -20, 0), arm_upper_R=(0, -14, 0),
              arm_lower_R=(-12, 0, 0), leg_upper_L=(0, -8, 0), leg_upper_R=(0, 6, 0)),
    'evil': P(spine=(4, 0, 6), head=(8, 6, -8), arm_upper_L=(-30, -40, 0), arm_lower_L=(-95, 0, 0), hand_L=(0, 0, 0),
              arm_upper_R=(10, 30, 0), arm_lower_R=(-70, 30, 0), leg_upper=(0, -7, 0)),
}


# ---------------------------------------------------------------------------------------------- driver
def clear_scene():
    for coll in (bpy.data.objects, bpy.data.meshes, bpy.data.armatures, bpy.data.materials, bpy.data.images, bpy.data.actions,
                 bpy.data.lights, bpy.data.cameras, bpy.data.worlds):
        for x in list(coll):
            coll.remove(x)


def build_avatar(av, opts):
    clear_scene()
    bpy.context.scene.render.fps = 30          # animation sampling rate of the export
    bdir = os.path.join(HERE, '_build')
    os.makedirs(os.path.join(bdir, 'tex'), exist_ok=True)
    os.makedirs(os.path.join(bdir, 'portrait'), exist_ok=True)
    os.makedirs(os.path.join(bdir, 'full'), exist_ok=True)
    tpath = os.path.join(bdir, 'tex', av['id'] + '.png')
    face_tex.make_atlas(av).save(tpath, optimize=True)
    img = bpy.data.images.load(tpath)
    img.name = 'atlas_' + av['id']
    img.pack()
    mb = MB()
    build_head(mb)
    build_body(mb, av)
    build_hair(mb, av)
    for ac in av.get('acc', ()):
        nm, p = (ac, {}) if isinstance(ac, str) else ac
        ACCESSORIES[nm](mb, av, **p)
    ob = mb.build('body')
    m, toon, outline = make_materials(img)
    ob.data.materials.append(m)
    arm = make_armature()
    ob.parent = arm
    mod = ob.modifiers.new('Armature', 'ARMATURE')
    mod.object = arm
    rest = make_animations(arm, ALL_ANIMS if opts.get('gest') else ANIMS)
    stats = dict(verts=len(ob.data.vertices), faces=len(ob.data.polygons))
    if not opts['no_glb']:
        out = os.path.join(opts['glbdir'], av['id'] + '.glb')
        for o in bpy.context.scene.objects:
            o.select_set(o in (ob, arm))
        bpy.context.view_layer.objects.active = arm
        bpy.ops.export_scene.gltf(filepath=out, export_format='GLB', use_selection=True, export_animations=True,
                                  export_animation_mode='NLA_TRACKS', export_yup=True, export_apply=False,
                                  export_skins=True, export_image_format='AUTO', export_materials='EXPORT',
                                  export_optimize_animation_size=True, export_force_sampling=True,
                                  export_frame_step=2, export_cameras=False, export_lights=False,
                                  export_morph=False, export_tangents=False, export_attributes=False,
                                  export_extras=False)
        stats['glb'] = os.path.getsize(out)
    if not opts['no_render']:
        cam = setup_scene(opts['size'])
        ob.data.materials.clear()
        ob.data.materials.append(toon)
        ob.data.materials.append(outline)
        sol = ob.modifiers.new('outline', 'SOLIDIFY')
        sol.thickness = 0.0065
        sol.offset = 1.0
        sol.use_flip_normals = True
        sol.material_offset = 1
        sol.use_rim = False
        sol.use_quality_normals = True
        sc = bpy.context.scene
        if opts['anims']:
            os.makedirs(os.path.join(bdir, 'anim'), exist_ok=True)
            sc.render.resolution_x = sc.render.resolution_y = 300
            aim(cam, (0, 0, 0.52), 28, 8, 5.4, 105)
            for name, (length, loop, keys) in (gest.GESTURES if opts.get('gest') else ANIMS).items():
                arm.animation_data.action = bpy.data.actions[name]
                for k in range(4):
                    sc.frame_set(int(round(length * k / 4)) if loop else int(round(length * k / 3)))
                    sc.render.filepath = os.path.join(bdir, 'anim', '%s_%s_%d.png' % (av['id'], name, k))
                    bpy.ops.render.render(write_still=True)
            sc.render.resolution_x = sc.render.resolution_y = opts['size']
        arm.animation_data_clear()
        st = av['style']
        apply_pose(arm, rest, PORTRAIT_POSE[st])
        sc = bpy.context.scene
        aim(cam, (0, 0, 0.765), 14 if st != 'cool' else -14, 4, 3.6, 150)
        sc.render.filepath = os.path.join(bdir, 'portrait', av['id'] + '.png')
        bpy.ops.render.render(write_still=True)
        if not opts['no_full']:
            apply_pose(arm, rest, FULL_POSE[st])
            sc.render.resolution_x, sc.render.resolution_y = int(opts['size'] * 0.75), opts['size']
            aim(cam, (0, 0, 0.50), 16, 6, 5.4, 150)
            sc.render.filepath = os.path.join(bdir, 'full', av['id'] + '.png')
            bpy.ops.render.render(write_still=True)
    return stats


def build_lib(opts):
    """game/assets/characters/anim_lib.glb: the skeleton, a one-triangle skinned mesh (so Godot imports a Skeleton3D
    with the same node path as the avatars: Chibi/Skeleton3D) and every clip of ALL_ANIMS."""
    clear_scene()
    bpy.context.scene.render.fps = 30
    me = bpy.data.meshes.new('lib')
    me.from_pydata([(0, 0, 0), (0.001, 0, 0), (0, 0, 0.001)], [], [(0, 1, 2)])
    ob = bpy.data.objects.new('body', me)
    bpy.context.scene.collection.objects.link(ob)
    ob.vertex_groups.new(name='root').add([0, 1, 2], 1.0, 'REPLACE')
    arm = make_armature()
    ob.parent = arm
    ob.modifiers.new('Armature', 'ARMATURE').object = arm
    make_animations(arm, ALL_ANIMS)
    out = os.path.join(opts['glbdir'], 'anim_lib.glb')
    for o in bpy.context.scene.objects:
        o.select_set(o in (ob, arm))
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.gltf(filepath=out, export_format='GLB', use_selection=True, export_animations=True,
                              export_animation_mode='NLA_TRACKS', export_yup=True, export_apply=False, export_skins=True,
                              export_materials='NONE', export_optimize_animation_size=True, export_force_sampling=True,
                              export_frame_step=2, export_cameras=False, export_lights=False, export_morph=False,
                              export_tangents=False, export_attributes=False, export_extras=False)
    print('LIB', out, os.path.getsize(out), len(ALL_ANIMS))


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    opts = dict(no_glb='--no-glb' in argv, no_render='--no-render' in argv, no_full='--no-full' in argv, size=512,
                glbdir=os.path.join(ROOT, 'game', 'assets', 'characters'), anims='--anims' in argv)
    ids = None
    for i, a in enumerate(argv):
        if a == '--ids':
            ids = argv[i + 1].split(',')
        if a == '--size':
            opts['size'] = int(argv[i + 1])
        if a == '--outdir':
            opts['glbdir'] = argv[i + 1]
    opts['gest'] = '--gest' in argv
    if '--lib' in argv:
        os.makedirs(opts['glbdir'], exist_ok=True)
        build_lib(opts)
        return
    avs = [a for a in defs.AVATARS if ids is None or a['id'] in ids]
    os.makedirs(opts['glbdir'], exist_ok=True)
    for av in avs:
        st = build_avatar(av, opts)
        print('BUILT', av['id'], json.dumps(st))
    print('DONE', len(avs))


if __name__ == '__main__':
    try:
        main()
    except Exception:
        import traceback
        traceback.print_exc()
        sys.exit(1)
