"""Jingle Rally critters (animated beings and moving obstacles on the road): shared kit.

Built on rally_real (image-textured materials, Geo builder) and rally_real_santa (metaball sculpting, Cycles atlas bakes, hair cards).
Conventions (see README "Critters"): 1 unit = 1 m, Z up, the front faces Blender -Y (glTF +Z), origin on the ground at the footprint centre
unless stated. Every ANIMATED part is a separate object, a DIRECT child of the root Empty, named exactly as the game expects, with its origin
at its pivot, modelled in its rest pose (RallyGlb flattens a named part's subtree into one mesh around that node's origin; nested parts are
not supported). Hair cards use per-material tints only (the game ignores glTF vertex colours), alpha MASK, one-sided.
Baked atlases go to textures/real/critter_<name>_{d,n,orm}.jpg (never the Santa atlases).
"""
import math, random
import bpy
from mathutils import Vector, Matrix, noise
from mathutils.bvhtree import BVHTree
import rally_real as rr
import rally_real_santa as rs
from rally_real import Geo, lathe, sweep, blob, icos, sphere_prof, flat, tex
from rally_real_santa import mball, src, color_attr, sample_surface, Cards, join, geo_obj, ss, mix, lin

V = Vector


# ---------------------------------------------------------------------------- generic helpers

def flat_uv(o):
    """Faces whose material has no image texture get one constant UV, so box-projection seams do not split their vertices in the glb."""
    me = o.data
    if not me.uv_layers:
        return
    plain = [not (m and m.use_nodes and any(n.type == 'TEX_IMAGE' for n in m.node_tree.nodes)) for m in me.materials]
    uvl = me.uv_layers[0].data
    for p in me.polygons:
        if p.material_index < len(plain) and plain[p.material_index]:
            for li in p.loop_indices:
                uvl[li].uv = (0.0, 0.0)


def as_part(o, name, pivot, parent):
    """Turn a world-space mesh object into an animated part: data moved so the origin is the pivot, direct child of the root."""
    flat_uv(o)
    pivot = V(pivot)
    o.data.transform(Matrix.Translation(-pivot))
    o.name = name
    o.data.name = name
    o.parent = parent
    o.location = pivot
    return o


def as_static(o, name, parent):
    flat_uv(o)
    o.name = name
    o.data.name = name
    o.parent = parent
    return o


def xform_objs(objs, M):
    """Apply a matrix to mesh data of world-space objects (uniform scale + translation keep custom normals valid)."""
    for o in objs:
        o.data.transform(M)
        o.data.update()


def card_mat(name, tint, texset="furcard", rough=.6, thr=.3):
    """Alpha-tested one-sided hair card material with a flat tint (linear RGB, already multiplied by the swatch gain)."""
    m = tex(name, texset, tint=tint, rough=rough, cutout=True, nstr=1.0)
    for n in m.node_tree.nodes:
        if n.type == 'MATH' and n.operation == 'GREATER_THAN':
            n.inputs[1].default_value = thr
    m.use_backface_culling = True
    return m


def palette_cards(C, samples, palette, colour, flow, size, rng, **kw):
    """Add hair cards, each with the palette material whose colour is nearest to colour(p, n). palette: [(mat, rgb)]."""
    buckets = {i: [] for i in range(len(palette))}
    for p, n in samples:
        c = colour(p, n)
        best = min(range(len(palette)), key=lambda i: sum((math.log(max(c[k], 1e-3)) - math.log(max(palette[i][1][k], 1e-3))) ** 2 for k in range(3)))
        buckets[best].append((p, n))
    for i, s in buckets.items():
        if s:
            C.add(s, palette[i][0], flow, size, rng, lambda p, n: (1, 1, 1), **kw)


def sparse_tips(g, v0):
    """Remap the card UVs to v in [v0, 1]: the card shows the loose strand tips of the swatch (gaps between strands), not its dense
    root band, so a few cards read as wisps of hair instead of solid flakes."""
    for i, uv in enumerate(g.fuv):
        if uv is not None:
            g.fuv[i] = [(u, v0 + (1 - v0) * v) for u, v in uv]


def unwrap(objs, angle=72):
    """Smart-UV the bake objects with a wide angle limit: fewer islands = fewer seam-split vertices in the glb."""
    for o in objs:
        if not o.data.uv_layers:
            o.data.uv_layers.new(name="UVMap")
    rs.select(objs)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=.004, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode='OBJECT')


def strip_col(o):
    """Remove the 'Col' attribute (bake helper) so nothing exports COLOR_0."""
    if o is None:
        return
    ca = o.data.color_attributes.get("Col")
    if ca is not None:
        o.data.color_attributes.remove(ca)


def eye_highlight(g, c, r):
    """A tiny emissive catch-light (eyes must read 'alive' under any light)."""
    icos(g, c, r, flat("EyeCatchLight", "FFFFFF", rough=.2, emit=1.5), 1)


def brass():
    return flat("Brass", "C89B3C", rough=.24, metal=1.0)


def jingle_bell(g, c, r, lod=False, mat=None):
    """A sleigh bell: brass sphere, dark slot, loop on top."""
    c = V(c)
    mb = mat or brass()
    lathe(g, sphere_prof(r, 5 if lod else 6), mb, n=7 if lod else 9, c=c)
    if not lod:
        sweep(g, [c + V((-r * .7, -r * .62, -r * .25)), c + V((0, -r * .98, -r * .32)), c + V((r * .7, -r * .62, -r * .25))], [r * .13] * 3,
              flat("BellSlot", "1A1208", rough=.6), sides=4, cap=False)
        lathe(g, [(.0, r * .88), (r * .32, r * .9), (r * .28, r * 1.22), (.0, r * 1.24)], mb, n=6, c=c)


def holly_leaf(g, M, L, W, mat, spiky=True):
    """A spiky holly leaf in its own XY plane (base at the origin, tip along +X), folded along the midrib; M places it."""
    s = len(g.v)
    pts = []
    k = 5
    for i in range(k + 1):
        t = i / k
        w = W * .5 * math.sin(math.pi * t) ** .8
        pts.append((t * L, w))
    outline = []
    for i in range(k + 1):
        x, w = pts[i]
        outline.append(V((x, w, 0)))
        if 0 < i < k and spiky:
            # spike between this station and the next
            xm = (pts[i][0] + pts[i + 1][0]) / 2
            outline.append(V((xm, (pts[i][1] + pts[i + 1][1]) / 2 * .62, 0)))
    right = [V((p.x, -p.y, 0)) for p in reversed(outline[1:-1])]
    ring = outline + right
    mid = [g.vert(V((t * L, 0, W * .12 * math.sin(math.pi * t)))) for t in (.0, .5, 1.0)]
    vs = [g.vert(V((p.x, p.y, -abs(p.y) * .25))) for p in ring]
    n = len(vs)
    for i in range(n):
        a, b = vs[i], vs[(i + 1) % n]
        x = (V(g.v[a]).x + V(g.v[b]).x) / 2
        m = mid[0] if x < L * .3 else (mid[1] if x < L * .75 else mid[2])
        g.face((a, b, m), mat, smooth=True)
    g.transform(M, s)


def holly(g, c, s=1.0, yaw=0.0, tilt=0.0, leaves=3, berries=3, lod=False):
    """A holly sprig: glossy spiky leaves fanned out and a cluster of red berries, centred at c, facing -Y."""
    leaf = flat("Holly", "1C5A2A", rough=.3, coat=.6)
    berry = flat("HollyBerry", "C0141E", rough=.2, coat=.9)
    base = Matrix.Translation(V(c)) @ Matrix.Rotation(yaw, 4, 'Z') @ Matrix.Rotation(tilt, 4, 'X')
    for i in range(leaves):
        ang = [-.5, .6, 2.6, -2.4, 1.6][i % 5]
        M = base @ Matrix.Rotation(ang, 4, 'Y') @ Matrix.Rotation(math.radians(90), 4, 'X') @ Matrix.Scale(s, 4)
        holly_leaf(g, M, .11, .055, leaf)
    for b in range(berries):
        a = 2 * math.pi * b / berries
        icos(g, base @ V((math.cos(a) * .014 * s, -.012 * s, math.sin(a) * .014 * s)), .016 * s, berry, 0 if lod else 1)


def ray_drape(bvh, centre, d, lift):
    """Cast from outside toward centre along -d; returns the surface point pushed out by lift (or None)."""
    o = centre + d * 2.0
    hit = bvh.ray_cast(o, -d, 4.0)
    if hit[0] is None:
        return None
    return hit[0] + d * lift


def bvh_of(o):
    me = o.data
    return BVHTree.FromPolygons([tuple(o.matrix_world @ v.co) for v in me.vertices], [tuple(p.vertices) for p in me.polygons])


# ---------------------------------------------------------------------------- reindeer (from the Santa team template, re-proportioned)

DEER_LEGS = {"FL": (.16, -.45, True), "FR": (-.16, -.45, True), "RL": (.15, .52, False), "RR": (-.15, .52, False)}
DEER_NECK = V((0, -.6, 1.32))
DEER_TAIL = V((0, .7, 1.33))
DEER_SCALE = .87
DEER_GROUND = .05            # hoof bottom in template space


def _deer_knee(x, y, front):
    return V((x, y + (.02 if front else .1), .6))


def _deer_foot(knee, front):
    return knee + V((0, -.04 if front else .04, -.48))


def deer_colour(p, n, mname):
    if "Antler" in mname:
        t = ss(1.95, 2.45, p.z)
        return mix(mix(lin("3A2A1C"), lin("7E664C"), ss(0, .45, t)), lin("CFC2A6"), ss(.45, 1, t))
    if "Fur" not in mname:
        return (1, 1, 1)
    c = lin("4C3224")
    c = mix(c, lin("6E5038"), ss(.1, -.45, n.z) * ss(1.2, .98, p.z) * .7)                          # warm lower flanks
    c = mix(c, lin("2A1D15"), ss(.2, .8, n.z) * ss(1.05, 1.3, p.z) * (1 if p.z < 1.75 else 0))   # dark back and withers
    c = mix(c, lin("C4B293"), ss(-.3, -.8, n.z) * ss(1.12, .95, p.z) * ss(.72, .82, p.z))        # cream belly
    d = (p - V((0, .72, 1.22))).length
    c = mix(c, lin("ECE4D6"), ss(.3, .14, d) * ss(-.3, .25, n.y))                                  # white rump
    if p.y > .66 and p.z > 1.1:
        c = mix(c, lin("F2ECE0"), ss(.66, .74, p.y))                                                # white tail
    d = (p - V((0, -.74, 1.36))).length
    c = mix(c, lin("D2C2A6"), ss(.32, .1, d) * ss(.3, -.4, n.y + n.z * .3) * .95)                   # pale chest ruff
    if p.z > 1.55:
        c = mix(c, lin("75604E"), ss(-.8, -.95, p.y))                                              # grey-brown face
        c = mix(c, lin("3A2D26"), ss(-1.03, -1.13, p.y))                                           # dark muzzle
        c = mix(c, lin("DCD0BC"), ss(-.93, -1.0, p.y) * ss(-.3, -.75, n.z))                        # pale chin
        de = min((p - V((sx * .085, -1.0, 1.885))).length for sx in (-1, 1))
        c = mix(c, lin("CDBCA4"), ss(.05, .03, de) * .7)                                           # pale eye rings
    c = mix(c, lin("4A3527"), ss(.78, .52, p.z))                                                   # dark legs
    c = mix(c, lin("E2D8C6"), ss(.27, .2, p.z) * ss(.08, .14, p.z))                                # pale socks above the hooves
    k = 1 + .12 * noise.noise(p * 5.0) + .05 * noise.noise(p * 17.0)
    return tuple(x * k for x in c)


def reindeer(name, lod=False):
    """critter_reindeer[_lod]: parts Head (head, neck, antlers, collar), Leg_FL/FR/RL/RR (whole leg, pivot at the shoulder / hip joint),
    Tail; static Body (torso, harness, plaid blanket, bells, holly)."""
    rr.reset_cache()
    q = .23 if lod else 1.0
    r0 = .03 if lod else .013
    fur = src("DeerFur", "deerfur", tile=.07, attr=True, bump=.6, rough_add=.05, contrast=.7, blend=.12)
    antler = src("DeerAntler", None, attr=True, rough=.55, bump=.35, grain=90)
    hoof = src("DeerHoof", None, tint=lin("2E2822"), rough=.45, grain=60, bump=.25)
    eye = src("DeerEye", None, tint=lin("120A06"), rough=.03)
    lid = src("DeerLid", None, tint=lin("1C1612"), rough=.45, grain=200, bump=.1)
    nose = src("DeerNose", None, tint=lin("2A2220"), rough=.32, grain=140, bump=.3)
    objs = {}
    # torso (no tail: the tail is its own part)
    E = [('E', (0, -.36, 1.11), (.27, .3, .33)), ('E', (0, .02, 1.1), (.27, .4, .3)), ('E', (0, .45, 1.15), (.25, .26, .28)),
         ('E', (0, -.42, 1.33), (.13, .22, .11)), ('E', (0, .3, 1.32), (.15, .3, .08)), ('E', (0, -.05, .93), (.18, .4, .1)),
         ('E', (0, -.62, 1.02), (.15, .1, .18))]
    for sx in (-1, 1):
        E += [('E', (sx * .13, -.42, 1.04), (.1, .17, .24), (0, sx * .1, 0)), ('E', (sx * .12, .48, 1.02), (.12, .22, .26)),
              ('E', (sx * .15, .02, 1.12), (.1, .3, .2))]
    objs['Body'] = mball("DeerBody", E, r0 * 1.3, fur, int(1250 * q))
    # tail: a short upturned white flag
    E = [('E', (0, .74, 1.3), (.065, .075, .12), (-.7, 0, 0)), ('B', (0, .7, 1.33), .07)]
    for i in range(5):
        a = (i - 2) * .35
        E.append(('E', (math.sin(a) * .04, .78, 1.34 + .02 * math.cos(a)), (.028, .03, .09), (-.9, a * .6, 0)))
    objs['Tail'] = mball("DeerTail", E, r0 * .6, fur, int(240 * q))
    # neck and head
    E = [('C', (0, -.5, 1.22), (0, -.66, 1.46), .21), ('C', (0, -.66, 1.46), (0, -.8, 1.68), .16),
         ('E', (0, -.7, 1.33), (.14, .15, .23), (-.4, 0, 0)), ('E', (0, -.77, 1.24), (.09, .1, .13)), ('E', (0, -.9, 1.86), (.12, .13, .115)),
         ('C', (0, -.97, 1.83), (0, -1.09, 1.76), .092), ('E', (0, -1.11, 1.74), (.1, .075, .078)),
         ('E', (0, -1.0, 1.77), (.095, .12, .07)), ('E', (0, -.84, 1.74), (.135, .1, .13))]
    for sx in (-1, 1):
        E += [('E', (sx * .07, -.95, 1.84), (.045, .07, .045)), ('E', (sx * .075, -.975, 1.89), (.03, .04, .03)),
              ('E', (sx * .15, -.84, 1.97), (.085, .02, .034), (.35, -sx * .35, -sx * .3))]
    # the shaggy pale mane under the throat and over the chest: hanging locks
    rl = random.Random(12)
    for i in range(6 if lod else 12):
        t = rl.random()
        x = rl.uniform(-.11, .11) * (1 - .4 * t)
        y = -.72 - .12 * t + rl.uniform(-.02, .02)
        z = 1.5 - .3 * t + rl.uniform(-.03, .03)
        E.append(('E', (x, y, z), (.032, .026, .065), (rl.uniform(-.5, -.2), rl.uniform(-.3, .3), 0)))
    head = mball("DeerHead", E, r0 * .8, fur, int(950 * q))
    g = Geo()
    for sx in (-1, 1):
        blob(g, (sx * .105, -.985, 1.89), (.011, .021, .014), eye, subdiv=0 if lod else 2, amp=.0, seed=8)
        if not lod:
            blob(g, (sx * .1, -.985, 1.896), (.01, .026, .016), lid, subdiv=1, amp=.0, seed=9)
        # antlers: main beam up, out and back, brow tine forward, three points (a little shorter than the flying team's)
        b0 = V((sx * .055, -.87, 1.95))
        beam = [b0, b0 + V((sx * .05, .05, .12)), b0 + V((sx * .14, .13, .23)), b0 + V((sx * .22, .25, .31)),
                b0 + V((sx * .24, .37, .42)), b0 + V((sx * .18, .41, .52))]
        a_, r_ = rs._spline(beam, [.026, .023, .02, .016, .011, .004], 1 if lod else 2)
        sweep(g, a_, r_, antler, sides=5 if lod else 7)
        tines = ((1, V((sx * .0, -.17, .06))), (2, V((sx * .08, -.12, .14))), (3, V((-sx * .03, -.1, .15))),
                 (4, V((sx * .07, -.02, .12))))
        for k, off in (tines if not lod else tines[:2]):
            a_, r_ = rs._spline([beam[k], beam[k] + off * .5 + V((0, 0, .025)), beam[k] + off], [.014, .01, .003], 1 if lod else 2)
            sweep(g, a_, r_, antler, sides=4 if lod else 5)
    blob(g, (0, -1.184, 1.742), (.05, .022, .03), nose, subdiv=0 if lod else 2, amp=.05, seed=2)
    objs['Head'] = join([head, geo_obj(g, "DeerHeadGeo")])
    for key, (x, y, front) in DEER_LEGS.items():
        knee = _deer_knee(x, y, front)
        foot = _deer_foot(knee, front)
        if front:
            E = [('E', (x, y + .01, .9), (.08, .095, .19)), ('C', (x, y + .01, .82), (x, knee.y, .63), .052), ('B', (x, knee.y, .61), .058),
                 ('E', (x, y, 1.06), (.09, .13, .13))]
        else:
            E = [('E', (x, y + .04, .9), (.09, .12, .2), (.25, 0, 0)), ('C', (x, y + .06, .8), (x, knee.y, .62), .053),
                 ('B', (x, knee.y + .01, .6), .06), ('E', (x, y, 1.04), (.1, .15, .14))]
        fet = foot + V((0, 0, .08))
        E += [('C', knee, fet + V((0, 0, .02)), .038), ('B', knee + V((0, 0, -.02)), .05), ('B', fet, .05),
              ('C', fet, foot + V((0, -.015, -.02)), .043)]
        if not front:
            E += [('C', knee + V((0, .04, .02)), knee + V((0, .02, -.12)), .03)]       # point of the hock
        leg = mball("DeerLeg" + key, E, r0 * .55, fur, int(480 * q))
        g = Geo()
        lathe(g, [(.0, -.07), (.07, -.07), (.068, -.035), (.058, .015), (.048, .04)], hoof, n=6 if lod else 12, c=foot + V((0, -.02, 0)), scale=(1.1, 1.3))
        objs['Leg_' + key] = join([leg, geo_obj(g, "DeerHoof" + key)])
    for o in objs.values():
        color_attr(o, deer_colour)
    cards = {} if lod else _deer_cards(objs)       # only the long pale mane (coat cards read as paper flakes at this budget)
    allo = list(objs.values())
    unwrap(allo)
    rs.bake(allo, "critter_deer_lod" if lod else "critter_deer", 512 if lod else 1024, ao_dist=.2)
    for o in allo:
        strip_col(o)
    # ---- tack (after the bake: its own leather, brass, plaid and holly materials)
    strap = tex("CritterHarness", "harness", tint=(1.15, .9, .9), tile=.3, nstr=1.0)
    plaid = tex("CritterBlanket", "wrap_plaid_red", tile=.5, nstr=.6)
    gold = tex("GoldLeaf", "goldleaf", tile=.25, nstr=.8)
    bvh = bvh_of(objs['Body'])
    g = Geo()
    sides = 4 if lod else 6
    # saddle blanket: a plaid drape over the back, cast onto the coat, gold-braid trim along its edges
    if True:
        ys = [-.4 + .52 * i / (2 if lod else 7) for i in range((2 if lod else 7) + 1)]
        th = [math.radians(-98 + 196 * j / (4 if lod else 10)) for j in range((4 if lod else 10) + 1)]
        grid = []
        for y in ys:
            row = []
            for a in th:
                d = V((math.sin(a), 0, math.cos(a)))
                p = ray_drape(bvh, V((0, y, 1.12)), d, .035 if not lod else .02)
                if p is None:
                    p = V((0, y, 1.12)) + d * .3
                if abs(a) > math.radians(70):
                    p += V((0, 0, -.015))       # the hem hangs a little
                row.append(p)
            grid.append(row)
        idx = [[g.vert(p) for p in row] for row in grid]
        for i in range(len(ys) - 1):
            for j in range(len(th) - 1):
                uv = [(j / (len(th) - 1) * 1.6, i / (len(ys) - 1)), ((j + 1) / (len(th) - 1) * 1.6, i / (len(ys) - 1)),
                      ((j + 1) / (len(th) - 1) * 1.6, (i + 1) / (len(ys) - 1)), (j / (len(th) - 1) * 1.6, (i + 1) / (len(ys) - 1))]
                g.face((idx[i][j], idx[i][j + 1], idx[i + 1][j + 1], idx[i + 1][j]), plaid, uv)
        if not lod:
            edge = [grid[0][j] for j in range(len(th))]
            sweep(g, edge, [.014] * len(edge), gold, sides=sides, cap=False)
            edge = [grid[-1][j] for j in range(len(th))]
            sweep(g, edge, [.014] * len(edge), gold, sides=sides, cap=False)
        for j in (0, len(th) - 1):
            edge = [grid[i][j] for i in range(len(ys))]
            sweep(g, edge, [.016] * len(edge), gold, sides=sides, cap=False)
            if not lod:
                # tassels at the corners
                for i in (0, len(ys) - 1):
                    p = grid[i][j]
                    sweep(g, [p, p + V((0, 0, -.06)), p + V((0, 0, -.1))], [.012, .016, .004], gold, sides=5)
    # girth strap with brass buckles and bells, over the blanket
    band = []
    for i in range(17):
        a = -math.pi + 2 * math.pi * i / 16
        d = V((math.sin(a), 0, math.cos(a)))
        p = ray_drape(bvh, V((0, -.14, 1.12)), d, .045 if abs(a) < math.radians(100) else .02)
        band.append(p if p is not None else V((0, -.14, 1.12)) + d * .32)
    sweep(g, band, [.038] * len(band), strap, sides=sides, cap=False, flat_y=.22)
    for sx in (-1, 1):
        p = ray_drape(bvh, V((0, -.14, 1.12)), V((sx, 0, 0)), .06)
        if not lod:
            lathe(g, [(.0, -.014), (.05, -.014), (.05, .014), (.0, .014)], gold, n=10, c=p, scale=(1, 1))
            for k, a in enumerate((64,)):
                aa = math.radians(a) * sx
                d = V((math.sin(aa), 0, math.cos(aa)))
                c = ray_drape(bvh, V((0, -.14, 1.12)), d, .09)
                if c is not None:
                    jingle_bell(g, c + V((0, -.02, -.02)), .034, lod)
    body = objs['Body']
    tack = geo_obj(g, "DeerTack")
    objs['Body'] = join([body, tack])
    # collar with bells and a holly sprig (moves with the head)
    g2 = Geo()
    hb = bvh_of(objs['Head'])
    collar = []
    for i in range(21):
        a = 2 * math.pi * i / 20
        d = V((math.cos(a), math.sin(a) * .45, math.sin(a) * .89)).normalized()
        p = ray_drape(hb, V((0, -.66, 1.42)), d, .03)
        collar.append(p if p is not None else V((0, -.66, 1.42)) + d * .2)
    sweep(g2, collar, [.036] * 21, strap, sides=sides, cap=False, flat_y=.35)
    for a in ([1.3, 1.7] if lod else [1.22, 1.36, 1.64, 1.78]):
        a *= math.pi
        d = V((math.cos(a), math.sin(a) * .45, math.sin(a) * .89)).normalized()
        p = ray_drape(hb, V((0, -.66, 1.42)), d, .065)
        if p is not None:
            jingle_bell(g2, p + V((0, 0, -.035)), .038, lod)
    # holly on the collar, at the front of the chest
    d = V((0, -.45, -.89)).normalized()
    p = ray_drape(hb, V((0, -.66, 1.42)), d, .055)
    if p is not None and not lod:
        holly(g2, p + V((0, -.015, .03)), 1.7, tilt=math.radians(15), lod=lod)
    if not lod:
        for sx in (-1, 1):
            eye_highlight(g2, V((sx * .116, -.99, 1.897)), .0045)
    objs['Head'] = join([objs['Head'], geo_obj(g2, "DeerCollar")])
    for k, c in cards.items():
        strip_col(c)
        objs[k] = join([objs[k], c])
    # ---- final scale (re-proportioned to the critter brief), ground the hooves, parts
    S = DEER_SCALE
    M = Matrix.Translation((0, 0, -DEER_GROUND * S)) @ Matrix.Scale(S, 4)
    xform_objs(objs.values(), M)
    root = rr.root(name)
    as_static(objs['Body'], "Body", root)
    as_part(objs['Head'], "Head", M @ DEER_NECK, root)
    as_part(objs['Tail'], "Tail", M @ DEER_TAIL, root)
    for key, (x, y, front) in DEER_LEGS.items():
        as_part(objs['Leg_' + key], "Leg_" + key, M @ V((x, y, 1.05)), root)
    return root


def _deer_cards(objs):
    """Guard-hair cards (tinted per zone from a small palette): coat on the back, neck and legs, a long pale mane on the throat, the tail."""
    rng = random.Random(31)
    gf, gm = rs.card_gain("furcard"), rs.card_gain("beardcard")
    pal = []
    for i, hx in enumerate(("33241A", "57392A", "7A5A3E", "C4B293", "ECE4D6", "4A3527")):
        c = lin(hx)
        pal.append((card_mat("DeerCard%d" % i, tuple(x * gf for x in c)), c))
    mane_pal = [(card_mat("DeerMane%d" % i, tuple(x * gm for x in lin(hx)), texset="beardcard", rough=.55), lin(hx)) for i, hx in enumerate(("D2C2A6", "ECE4D6"))]
    furry = lambda mn: 1.0 if "Fur" in mn else 0.0
    col = lambda p, n: deer_colour(p, n, "Fur")

    def ruff(p, n):
        d = (p - V((0, -.76, 1.34))).length
        return ss(.34, .14, d) * ss(.45, -.2, n.y + n.z * .5)

    def blanket(p):
        return -.45 < p.y < .17 and p.z > .98

    def flow_body(p, n):
        if p.z > 1.62:
            return (0, 1, .35)
        if p.y < -.45:
            return (0, .25, -1)
        return (0, 1, -.45)
    out = {}
    for k, o in objs.items():
        C = Cards()
        if k == 'Head':
            # the long pale mane hanging from the throat and chest
            S = sample_surface(o, 72, lambda p, n, mn: furry(mn) * ruff(p, n), rng)
            palette_cards(C, S, mane_pal, col, lambda p, n: (0, -.2, -1), lambda p, n: (.05, .2), rng, lift=.3, droop=.75, segs=2, uspan=.35)
        elif k == 'Tail':
            S = sample_surface(o, 22, lambda p, n, mn: furry(mn) * (n.y > -.3), rng)
            palette_cards(C, S, mane_pal, col, lambda p, n: (0, .4, .7), lambda p, n: (.04, .1), rng, lift=.35, segs=2, uspan=.4)
        sparse_tips(C.g, .3)
        c = C.emit("DeerCards" + k)
        if c is not None:
            out[k] = c
    return out


# ---------------------------------------------------------------------------- snowman and rolling snowball

def snowman(name):
    """critter_snowman: packed-snow snowman. Parts Head (head ball, coal face, carrot, top hat with holly; pivot at the neck),
    Arm_L / Arm_R (twig arms, pivot at the shoulder on the middle ball, rest pose angled down and out). Static: the body balls, coal
    buttons, knitted scarf, the powder skirt."""
    import rally_real_props as rp
    rr.reset_cache()
    S = .93                                     # final uniform scale (hat top about 2.45 m, base radius about 0.75 m)
    snow = rr.snowpack(); pw = rr.powder()
    cm = rp.coal()
    g = Geo()
    s = len(g.v)
    lathe(g, [(1.08, -.05), (1.0, .0), (.9, .07), (.78, .14), (.6, .19)], pw, n=26)
    rp.displace(g, s, (0, 0, -.6), .8, 9, amp=.1)
    for k in range(5):
        a = k * 1.3 + .5
        blob(g, (math.cos(a) * .78, math.sin(a) * .78, .02), (.28, .22, .12), pw, subdiv=2, amp=.3, seed=k + 40, flatten_below=-.04)
    base = ((0, 0, .62), .8, .82)
    midb = ((0, -.02, 1.52), .52, .92)
    headb = ((0, -.03, 2.07), .31, 1.0)
    s = len(g.v)
    lathe(g, sphere_prof(base[1], 16, base[2], bottom=-.93), snow, n=28, c=base[0], phase=1)
    rp.displace(g, s, base[0], base[1], 1, amp=.045)
    rp.snowball(g, midb[0], midb[1], snow, 2, squash=midb[2])
    for z, r in ((1.2, .5), (1.93, .3)):
        s = len(g.v)
        lathe(g, [(r * .7, z - .08), (r, z - .03), (r * 1.02, z + .02), (r * .72, z + .08)], snow, n=16)
        rp.displace(g, s, (0, 0, z), r, int(z * 10), amp=.12)
    # coal buttons down the front of the middle and base balls
    mc = V(midb[0]); mr = midb[1]
    for k, el in enumerate((.42, .1, -.22)):
        d = V((0, -math.cos(el), math.sin(el) * midb[2]))
        blob(g, mc + d * mr * .985, (.06, .045, .06), cm, subdiv=1, amp=.2, seed=20 + k)
    bc = V(base[0]); br = base[1]
    for k, el in enumerate((.42, .1)):
        d = V((0, -math.cos(el), math.sin(el) * base[2]))
        blob(g, bc + d * br * .99, (.07, .05, .07), cm, subdiv=1, amp=.2, seed=30 + k)
    # knitted scarf: a thick wrap round the neck, one tail over the chest and one blowing back, striped, fringed
    red = rp.knit("ScarfKnit", (.62, .05, .06)); cream = rp.knit("ScarfStripe", (.85, .8, .7)); grn = rp.knit("ScarfGreen", (.05, .22, .09))
    ring = []
    for i in range(23):
        a = 2 * math.pi * i / 22
        ring.append((math.cos(a) * .33, -.03 + math.sin(a) * .32, 1.9 + .03 * math.sin(a * 2)))
    sweep(g, ring, [.075] * 23, red, sides=8, cap=False, flat_y=.6)
    for dz in (-.045, .045):
        ring2 = [(x * 1.03, (y + .03) * 1.03 - .03, z + dz) for x, y, z in ring]
        sweep(g, ring2, [.018] * 23, cream, sides=4, cap=False, flat_y=.5)

    def chest(x, z, lift=.06):
        q = mr * mr - x * x - ((z - mc.z) / midb[2]) ** 2
        return (x, mc.y - math.sqrt(max(q, 0.0)) - lift, z)
    tail = [(.12, -.33, 1.88), chest(.17, 1.76), chest(.2, 1.62), chest(.22, 1.5), chest(.235, 1.38)]
    sweep(g, tail, [.085] * len(tail), red, sides=8, flat_y=.28)
    for z0 in (1.6, 1.52, 1.44):
        sweep(g, [chest(.21, z0 + .02, .066), chest(.215, z0 - .02, .066)], [.088, .088], cream if z0 != 1.52 else grn, sides=8, flat_y=.3)
    for f in range(6):
        x = .19 + f * .016
        sweep(g, [chest(x, 1.33, .066), chest(x + .005, 1.25, .072)], [.01, .007], red, sides=4)
    back = [(-.2, .25, 1.9), (-.3, .37, 1.84), (-.38, .47, 1.74), (-.42, .53, 1.62)]
    sweep(g, back, [.08] * 4, red, sides=8, flat_y=.28)
    sweep(g, [(-.39, .49, 1.71), (-.41, .52, 1.66)], [.083, .083], cream, sides=8, flat_y=.3)
    # a string of warm fairy lights wound round the base ball
    wire = flat("LightWire", "1E3A22", rough=.5)
    pts = []
    for i in range(41):
        t = i / 40
        a = t * 2 * math.pi * 1.0 + .3
        z = .95 - .55 * t + .06 * math.sin(t * 2 * math.pi * 6)
        r = math.sqrt(max(base[1] ** 2 - ((z - base[0][2]) / base[2]) ** 2, .01)) + .02
        pts.append(V((math.cos(a) * r, math.sin(a) * r, z)))
    sweep(g, pts, [.008] * len(pts), wire, sides=4, cap=False)
    cols = ["FFE2A8", "FF4B5C", "FFC93C", "46E08A", "5CC8FF"]
    for i in range(2, 40, 3):
        p = pts[i]
        out = V((p.x, p.y, 0)).normalized()
        col = cols[(i // 3) % len(cols)]
        lathe(g, sphere_prof(.034, 4, 1.5), flat("Bulb_" + col, col, rough=.3, emit=4.0), n=6, c=p + out * .034 + V((0, 0, -.02)))
    body = g.emit("Body", None)
    # ---- head
    h = Geo()
    hc = V(headb[0]); hr = headb[1]
    rp.snowball(h, hc, hr, snow, 3, squash=1.0)

    def on_head(az, el, out=1.0):
        d = V((math.sin(az) * math.cos(el), -math.cos(az) * math.cos(el), math.sin(el)))
        return hc + d * (hr * out)
    for sx in (-1, 1):
        e = on_head(sx * .34, .22, 1.0)
        blob(h, e, (.042, .034, .048), cm, subdiv=2, amp=.2, seed=sx + 4)
        eye_highlight(h, on_head(sx * .34 - .07, .3, 1.12), .008)
        # coal eyebrows, a little raised: a friendly face
        for k in range(3):
            blob(h, on_head(sx * (.24 + .1 * k), .5 + .03 * (k == 1), 1.0), (.018, .014, .016), cm, subdiv=0, amp=.3, seed=k + sx * 7)
    for k in range(7):
        t = (k - 3) / 3
        blob(h, on_head(t * .42, -.2 - .12 * (1 - t * t), 1.0), (.024, .019, .022), cm, subdiv=0, amp=.3, seed=k + 10)
    s = len(h.v)
    lathe(h, [(.062, 0), (.058, .07), (.048, .15), (.035, .24), (.022, .31), (.01, .37), (.002, .41)], tex("Carrot", "carrot", tile=.1), n=10, cap=True)
    for i in range(s, len(h.v)):
        x, y, z = h.v[i]
        h.v[i] = (x, y - .05 * (z / .41) ** 2, z)
    h.transform(Matrix.Translation(on_head(0, .02, .92)) @ Matrix.Rotation(math.radians(97), 4, 'X'), s)
    # top hat with a red band, gold buckle and a holly sprig, tilted jauntily
    hf = rp.felt("HatFelt", (.04, .04, .05)); band = flat("HatBand", "A3121C", rough=.45, coat=.4)
    s = len(h.v)
    lathe(h, [(.0, .0), (.36, .0), (.38, .018), (.36, .04), (.23, .045), (.23, .08)], hf, n=22)
    lathe(h, [(.232, .08), (.232, .15)], band, n=22)
    lathe(h, [(.23, .15), (.24, .32), (.22, .335), (.0, .335)], hf, n=22)
    from rally_real_props import box
    box(h, (0, -.235, .115), (.08, .012, .06), tex("GoldLeaf", "goldleaf", tile=.25, nstr=.8))
    holly(h, (.1, -.21, .14), 1.0, yaw=math.radians(-20), tilt=0)
    h.transform(Matrix.Translation(hc + V((.02, .02, hr * .86))) @ Matrix.Rotation(math.radians(-10), 4, 'Y') @ Matrix.Rotation(math.radians(5), 4, 'X'), s)
    head = h.emit("Head", None)
    # ---- twig arms (rest pose: down and out), forked; a knitted mitten on the left hand
    tb = rp.twig_bark()
    mit = rp.knit("ScarfKnit", (.62, .05, .06))
    arms = {}
    for sx, nm in ((1, "Arm_L"), (-1, "Arm_R")):
        t = Geo()
        sh = mc + V((sx * mr * .9, 0, .14))
        d = V((sx * .82, -.08, -.34)).normalized()
        side = V((0, 0, 1)).cross(d).normalized()
        main = [sh - d * .08, sh + d * .3 + V((0, 0, .04)), sh + d * .62 + V((0, -.03, .0)), sh + d * .92 + V((0, .02, .05)), sh + d * 1.08 + V((0, 0, .03))]
        sweep(t, main, [.045, .038, .03, .022, .016], tb, sides=7)
        tip = main[-1]
        forks = ((1, d * .2 + V((0, -.03, .17))), (2, d * .16 + V((0, .03, -.13))), (3, d * .08 + V((0, -.05, .17))))
        for a, b in forks:
            p0 = main[a]
            sweep(t, [p0, p0 + b * .5 + V((0, 0, .01)), p0 + b], [.02, .013, .004], tb, sides=5)
        if sx > 0:
            # a red knitted mitten with a cream cuff on the left hand
            mc_ = tip + d * .08
            blob(t, mc_, (.08, .06, .1), mit, subdiv=2, amp=.06, seed=3)
            blob(t, mc_ + V((0, -.05, .06)) - d * .02, (.03, .028, .045), mit, subdiv=2, amp=.05, seed=4)
            sweep(t, [tip - d * .02, tip + d * .02], [.065, .068], rp.knit("ScarfStripe", (.85, .8, .7)), sides=8)
        else:
            for a in (-.5, 0, .5):
                f = (d + side * a * .7 + V((0, 0, .25 * a))).normalized()
                sweep(t, [tip, tip + f * .09, tip + f * .16], [.012, .008, .002], tb, sides=4)
        arms[nm] = (t.emit(nm, None), sh)
    objs = [body, head] + [o for o, _ in arms.values()]
    xform_objs(objs, Matrix.Scale(S, 4))
    root = rr.root(name)
    as_static(body, "Body", root)
    as_part(head, "Head", V((0, -.03, 1.86)) * S, root)
    for nm, (o, sh) in arms.items():
        as_part(o, nm, sh * S, root)
    return root


def snowball_roller(name):
    """critter_snowball: a big rolling ball of packed snow, radius 1.1 m, ORIGIN AT THE BALL CENTRE. Twigs, a fir sprig, dry leaves,
    a pine cone and clumps of powder are rolled into it so the spin reads."""
    import rally_real_props as rp
    rr.reset_cache()
    rng = random.Random(4)
    R = 1.1
    snow = rr.snowpack(); pw = rr.powder()
    g = Geo()
    s = len(g.v)
    lathe(g, sphere_prof(R, 14), snow, n=24, phase=.3)
    rp.displace(g, s, (0, 0, 0), R, 6, amp=.035)
    # clumps of fresh powder picked up while rolling (in bands, like a real rolled ball)
    for k in range(9):
        a = rng.uniform(0, 2 * math.pi); el = rng.uniform(-1.2, 1.2)
        d = V((math.cos(a) * math.cos(el), math.sin(a) * math.cos(el), math.sin(el)))
        s = len(g.v)
        blob(g, (0, 0, 0), (.3, .24, .13), snow, subdiv=1, amp=.3, seed=k)
        q = d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
        g.transform(Matrix.Translation(d * R * .965) @ q, s)
    tb = rp.twig_bark()
    dirs = []
    for k in range(9):
        a = k * 2.4 + .4; el = (k - 4) * .3
        dirs.append(V((math.cos(a) * math.cos(el), math.sin(a) * math.cos(el), math.sin(el))))
    # twigs sticking out
    for k, d in enumerate(dirs[:3] + dirs[6:8]):
        side = d.orthogonal().normalized()
        p0 = d * R * .8
        pts = [p0, p0 + d * .3 + side * .1, p0 + d * .55 + side * .06, p0 + d * .8 + side * .18]
        sweep(g, pts, [.045, .036, .024, .008], tb, sides=5)
        sweep(g, [pts[1], pts[1] + d * .16 - side * .16, pts[1] + d * .3 - side * .26], [.02, .013, .004], tb, sides=4)
        sweep(g, [pts[2], pts[2] + d * .12 + side * .14, pts[2] + d * .2 + side * .25], [.015, .01, .003], tb, sides=4)
    # dry oak-brown leaves pressed flat on the surface
    leaf = tex("DryLeaf", "paper", tint=lin("8A5A2A"), rough=.7, tile=.2)
    for k in range(8):
        a = k * 2.4 + 1.6; el = (k - 3.5) * .33
        d = V((math.cos(a) * math.cos(el), math.sin(a) * math.cos(el), math.sin(el)))
        q = d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
        M = Matrix.Translation(d * R * 1.035) @ q @ Matrix.Rotation(rng.uniform(0, 6.28), 4, 'Z') @ Matrix.Rotation(math.pi / 2, 4, 'X')
        holly_leaf(g, M @ Matrix.Rotation(-math.pi / 2, 4, 'X'), .34, .2, leaf, spiky=False)
    # a holly sprig and a pine cone
    for d in (dirs[3], dirs[8]):
        q = d.to_track_quat('-Y', 'Z').to_matrix().to_4x4()
        s = len(g.v)
        holly(g, (0, 0, 0), 3.2, lod=True)
        g.transform(Matrix.Translation(d * R * .98) @ q, s)
    d = dirs[4]
    cone = tex("Cone", "bark_fir", tint=(.55, .38, .25), tile=.1)
    s = len(g.v)
    prof = [(0, 0)]
    for k in range(1, 9):
        z = .32 * k / 8
        r = .11 * math.sin(math.pi * min(1, z / .32 * 1.05)) ** .7 * (1.18 if k % 2 else .82)
        prof.append((max(r, .004), z))
    prof.append((0, .33))
    lathe(g, prof, cone, n=10)
    q = d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    g.transform(Matrix.Translation(d * R * .9) @ q @ Matrix.Rotation(.6, 4, 'X'), s)
    # a fir sprig rolled in
    nd = rr.needles(False)
    for d in (dirs[2] * -1, dirs[5]):
      side = d.orthogonal().normalized()
      for k in range(2):
        rr.branch_card(g, tuple(d * R * .95), math.atan2(side.y, side.x) + k * .8, .75, math.radians(10), .05, .45, nd, rng, centre=(0, 0, 0))
    root = rr.root(name)
    as_static(g.emit("Ball", None), "Ball", root)
    return root


# ---------------------------------------------------------------------------- emperor penguin

PEN_NECK = V((0, -.01, .7))
PEN_SHOULDER = V((.165, -.01, .63))


def penguin_colour(p, n, mname):
    if "Plume" not in mname:
        return (1, 1, 1)
    back = lin("2B3036")
    white = lin("EEEDE6")
    c = back
    # white belly and breast: the front, below the throat; the emperor's black border runs down the side
    front = ss(-.05, -.45, n.y) * ss(.74, .64, p.z) * ss(.17, .1, abs(p.x) * (1 - .3 * ss(.3, .1, p.z)))
    c = mix(c, white, front)
    c = mix(c, lin("F2EEDF"), front * ss(.3, .6, p.z) * .5)
    # golden-yellow upper breast fading into the white
    yb = ss(.2, .06, (p - V((0, -.13, .65))).length) * ss(-.1, -.5, n.y) * ss(.735, .69, p.z)
    c = mix(c, lin("F4D88A"), yb * .85)
    # head and throat jet black, the ear patches orange-gold
    blk = ss(.66, .73, p.z) * (1 - yb)
    c = mix(c, lin("121418"), blk)
    for sx in (-1, 1):
        d = (p - V((sx * .09, .0, .79))).length
        c = mix(c, lin("F2A93B"), ss(.04, .018, d) * .95)
        d = (p - V((sx * .075, -.04, .745))).length
        c = mix(c, lin("F6C76A"), ss(.03, .012, d) * .6)
    # blue-grey sheen on the back
    c = mix(c, lin("47505C"), ss(.1, .6, n.y) * ss(.66, .4, p.z) * .55)
    if "Flip" in mname:
        c = mix(lin("23272D"), white, ss(.0, -.6, n.x * (1 if p.x > 0 else -1)) * ss(.6, .45, p.z) * .8)
    k = 1 + .06 * noise.noise(p * 30.0)
    return tuple(x * k for x in c)


def penguin(name, lod=False):
    """critter_penguin[_lod]: emperor penguin, 0.95 m to the crown (the Santa hat adds about 0.17 m). Parts Head (head, beak, hat; pivot at
    the neck), Flipper_L / Flipper_R (pivot at the shoulder). Static Body (body, feet, tail, knitted scarf). The game rocks the whole
    model for the waddle."""
    rr.reset_cache()
    q = .2 if lod else 1.0
    r0 = .016 if lod else .007
    plume = src("PlumeFeather", "deerfur", tile=.035, attr=True, bump=.5, rough_add=-.1, contrast=.6, blend=.2)
    flip = src("PlumeFlipper", "deerfur", tile=.025, attr=True, bump=.15, rough_add=-.15, contrast=.25, blend=.2)
    skin = src("PenFoot", None, tint=lin("2A2A2E"), rough=.5, grain=180, bump=.4)
    beakm = src("PenBeak", None, tint=lin("15161A"), rough=.25, grain=90, bump=.1)
    eye = src("PenEye", None, tint=lin("1A0E0A"), rough=.03)
    objs = {}
    E = [('E', (0, -.01, .3), (.205, .19, .28)), ('E', (0, .0, .5), (.16, .15, .2)), ('E', (0, -.02, .65), (.098, .1, .08)),
         ('E', (0, .02, .16), (.18, .16, .13)), ('E', (0, -.05, .36), (.16, .14, .2)),
         ('E', (0, .17, .1), (.05, .09, .025), (.5, 0, 0))]
    body = mball("PenBody", E, r0 * 1.4, plume, int(1300 * q))
    g = Geo()
    # feet: three broad toes poking out under the belly
    for sx in (-1, 1):
        for k, a in enumerate((0,) if lod else (-.35, 0, .35)):
            b = V((sx * .085, -.08, .03))
            d = V((math.sin(a) + sx * .15, -math.cos(a), 0)).normalized()
            pts = [b, b + d * .045 + V((0, 0, -.008)), b + d * .085 + V((0, 0, -.02))]
            sweep(g, pts, [.022, .016, .007], skin, sides=4 if lod else 6)
    objs['Body'] = join([body, geo_obj(g, "PenFeet")])
    E = [('E', (0, -.03, .81), (.1, .108, .095)), ('E', (0, -.01, .73), (.09, .09, .07)), ('E', (0, -.08, .8), (.065, .06, .055))]
    head = mball("PenHead", E, r0 * .9, plume, int(700 * q))
    g = Geo()
    # long, gently down-curved beak, dark with a pink-orange stripe on the lower mandible (added after the bake)
    pts = [V((0, -.115, .805)), V((0, -.17, .797)), V((0, -.22, .782)), V((0, -.265, .762))]
    sweep(g, pts, [.034, .024, .014, .004], beakm, sides=5 if lod else 8, flat_y=.7)
    hb = bvh_of(head)
    eyes = []
    for sx in (-1, 1):
        d = V((sx * .66, -.72, -.02)).normalized()
        p = ray_drape(hb, V((0, -.03, .82)), d, .0)
        eyes.append((p, d))
        blob(g, p - d * .004, (.015, .015, .015), eye, subdiv=1 if lod else 2, amp=0, seed=1)
    objs['Head'] = join([head, geo_obj(g, "PenBeak")])
    for sx, nm in ((1, 'Flipper_L'), (-1, 'Flipper_R')):
        sh = V((sx * PEN_SHOULDER.x, PEN_SHOULDER.y, PEN_SHOULDER.z))
        # a flat, stiff paddle hanging from the shoulder, its broad faces to the side
        g = Geo()
        st = 6 if lod else 11
        sd = 6 if lod else 10
        rows = []
        for i in range(st + 1):
            t = i / st
            c = sh + V((sx * (.035 * math.sin(math.pi * t * .9) + .02 * t), -.005 - .02 * t, -.36 * t))
            w = .03 + .045 * math.sin(math.pi * min(1, t * 1.15 + .08)) ** .8
            th = .026 * (1 - .55 * t)
            row = []
            for j in range(sd):
                a = 2 * math.pi * j / sd
                row.append(g.vert(c + V((sx * math.sin(a) * th, math.cos(a) * w, 0))))
            rows.append(row)
        for i in range(st):
            for j in range(sd):
                f = (rows[i][j], rows[i][(j + 1) % sd], rows[i + 1][(j + 1) % sd], rows[i + 1][j])
                g.face(f if sx > 0 else tuple(reversed(f)), flip)
        tipc = g.vert(sh + V((sx * .02, -.025, -.37)))
        for j in range(sd):
            f = (rows[-1][j], rows[-1][(j + 1) % sd], tipc)
            g.face(f if sx > 0 else tuple(reversed(f)), flip)
        objs[nm] = geo_obj(g, "PenFlip" + nm)
    for o in objs.values():
        color_attr(o, penguin_colour)
    allo = list(objs.values())
    unwrap(allo)
    rs.bake(allo, "critter_penguin_lod" if lod else "critter_penguin", 512 if lod else 1024, ao_dist=.12)
    for o in allo:
        strip_col(o)
    # ---- extras: beak stripe, eye catch-lights, Santa hat (head), knitted scarf (body)
    g = Geo()
    stripe = flat("BeakStripe", "F08A5A", rough=.35, coat=.4)
    sweep(g, [V((sx, -.11, .79)) for sx in (0,)] + [V((0, -.16, .781)), V((0, -.2, .77))], [.012, .009, .004], stripe, sides=4 if lod else 6, flat_y=.6)
    if not lod:
        for p, d in eyes:
            eye_highlight(g, p + d * .01 + V((0, -.005, .006)), .0042)
    vel = tex("HatVelvet", "velvet", tint=lin("B5121E"), tile=.05, nstr=.3)
    trim = tex("HatTrim", "furtrim", tint=(1.25, 1.22, 1.18), tile=.08)
    hc = V((0, -.015, .88))
    hat = [hc + V((0, 0, 0)), hc + V((0, .02, .08)), hc + V((0, .07, .15)), hc + V((0, .14, .17)), hc + V((0, .19, .12))]
    sweep(g, hat, [.1, .08, .052, .025, .01], vel, sides=6 if lod else 14)
    nr = 8 if lod else 16
    ring = [hc + V((math.cos(a) * .102, math.sin(a) * .106, -.005 + .012 * math.sin(a))) for a in [2 * math.pi * i / nr for i in range(nr + 1)]]
    sweep(g, ring, [.026] * (nr + 1), trim, sides=5 if lod else 8, cap=False)
    lathe(g, sphere_prof(.034, 4 if lod else 6), trim, n=7 if lod else 10, c=hat[-1] + V((0, .01, -.03)))
    objs['Head'] = join([objs['Head'], geo_obj(g, "PenHat")])
    g = Geo()
    red = tex("ScarfKnit", "knit", tint=(.62, .05, .06), tile=.12, nstr=1.3)
    grn = tex("ScarfGreen", "knit", tint=(.05, .22, .09), tile=.12, nstr=1.3)
    bvh = bvh_of(objs['Body'])
    ring = []
    for i in range(nr + 1):
        a = 2 * math.pi * i / nr
        d = V((math.cos(a), math.sin(a), 0))
        p = ray_drape(bvh, V((0, -.01, .685)), d, .014)
        ring.append(p if p is not None else V((0, -.01, .685)) + d * .11)
    sweep(g, ring, [.032] * (nr + 1), red, sides=4 if lod else 10, cap=False, flat_y=.8)
    tail = []
    p0 = ray_drape(bvh, V((0, -.01, .62)), V((.35, -.94, 0)).normalized(), .03)
    if p0 is not None:
        for k in range(4):
            p = ray_drape(bvh, V((0, -.01, .62 - .05 * k)), V((.38, -.92, 0)).normalized(), .03)
            tail.append(p if p is not None else p0)
        sweep(g, tail, [.04] * 4, red, sides=4 if lod else 8, flat_y=.42)
        if not lod:
            sweep(g, [tail[-1] + V((0, -.002, .01)), tail[-1] + V((0, -.002, -.02))], [.042, .042], grn, sides=8, flat_y=.44)
            side = (tail[-1] - tail[-2]).cross(V((0, 1, 0))).normalized()
            for f in range(5):
                b = tail[-1] + side * (f - 2) * .016 + V((0, -.004, -.02))
                sweep(g, [b, b + V((0, -.002, -.035))], [.005, .003], red, sides=3)
    objs['Body'] = join([objs['Body'], geo_obj(g, "PenScarf")])
    root = rr.root(name)
    as_static(objs['Body'], "Body", root)
    as_part(objs['Head'], "Head", PEN_NECK, root)
    for sx, nm in ((1, 'Flipper_L'), (-1, 'Flipper_R')):
        as_part(objs[nm], nm, V((sx * PEN_SHOULDER.x, PEN_SHOULDER.y, PEN_SHOULDER.z)), root)
    return root


# ---------------------------------------------------------------------------- painted wood (toy soldier, nutcracker style)

def ensure_paintwood():
    """textures/real/paintwood_{d,n,orm}: the lacquer set (ambientCG Wood066 grain under lacquer) made neutral, so any paint colour can tint
    it: albedo = the grain of the red channel around a light grey, normal and ORM copied. Built once, deterministic."""
    import os, shutil
    import numpy as np
    dst = os.path.join(rr.TEXREAL, "paintwood_d.jpg")
    if os.path.exists(dst):
        return
    im = bpy.data.images.load(os.path.join(rr.TEXREAL, "lacquer_d.jpg"))
    w, h = im.size
    px = np.empty(w * h * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    px = px.reshape(h, w, 4)
    r = px[..., 0]
    g = np.clip(.91 + (r - r.mean()) * 1.6, 0, 1)
    out = np.stack([g, g, g, np.ones_like(g)], -1)
    o = bpy.data.images.new("paintwood_d", w, h, alpha=False)
    o.pixels.foreach_set(out.astype(np.float32).ravel())
    o.filepath_raw = dst
    o.file_format = 'JPEG'
    o.save()
    bpy.data.images.remove(o)
    bpy.data.images.remove(im)
    for k in ("n", "orm"):
        shutil.copyfile(os.path.join(rr.TEXREAL, "lacquer_%s.jpg" % k), os.path.join(rr.TEXREAL, "paintwood_%s.jpg" % k))


def paint(name, hexcol, rough=None, coat=.85, metal=0.0, tile=.35):
    """Glossy enamel over wood: the neutral painted-wood set tinted to the paint colour, clear coat."""
    ensure_paintwood()
    return tex(name, "paintwood", tint=lin(hexcol), rough=rough, metal=metal, tile=tile, nstr=.35, coat=coat)


def toy_soldier(name, lod=False):
    """critter_toy_soldier[_lod]: a 1.75 m nutcracker-style wooden toy soldier in glossy enamel. Parts Leg_L / Leg_R (trouser leg and boot,
    pivot at the hip), Arm_L / Arm_R (sleeve, cuff, glove; pivot at the shoulder; the right arm holds the rifle upright). Static Body
    (tunic, belt, cross-belts, buttons, epaulettes, head with painted face and moustache, bearskin hat with gold plate and plume)."""
    from rally_real_props import box
    rr.reset_cache()
    N = 8 if lod else 16
    B = 1 if lod else 2                         # blob subdivision
    tunic = tex("TunicLacquer", "lacquer", tile=.4, coat=.9, nstr=.5)
    white = paint("PaintWhite", "F1ECE0")
    black = paint("PaintBlack", "141418", coat=1.0)
    blue = paint("PaintBlue", "1E3C86")
    skin = paint("PaintSkin", "F3C7A6", coat=.6)
    pink = flat("PaintCheek", "E6727C", rough=.3, coat=.6)
    gold = flat("GoldPaint", "D9AE45", rough=.22, metal=1.0)
    gloss_w = flat("GlossWhite", "F1ECE0", rough=.2, coat=.8)
    gloss_k = flat("GlossBlack", "111114", rough=.12, coat=1.0)
    fur = tex("Bearskin", "furtrim", tint=(.022, .02, .024), tile=.09, nstr=1.4)
    beard = tex("BeardWhite", "beard", tint=(1.15, 1.13, 1.1), tile=.1, nstr=1.0)
    wood = tex("RifleWood", "wood", tint=(.42, .22, .1), tile=.4, coat=.6)
    steel = flat("RifleSteel", "8A9096", rough=.25, metal=1.0)
    g = Geo()
    # torso: red tunic with a flared skirt, black belt with a gold buckle, gold collar
    lathe(g, [(.0, .7), (.215, .7), (.235, .72), (.228, .79), (.205, .86), (.192, .93), (.2, 1.0), (.21, 1.07), (.2, 1.14), (.15, 1.18),
              (.09, 1.2), (.0, 1.205)], tunic, n=N)
    lathe(g, [(.196, .845), (.21, .85), (.21, .905), (.196, .91)], black, n=N)
    box(g, (0, -.212, .877), (.075, .02, .062), gold)
    box(g, (0, -.222, .877), (.04, .01, .03), black)
    if not lod:
        lathe(g, [(.1, 1.15), (.112, 1.16), (.112, 1.2), (.09, 1.21)], gold, n=N)
    # gold braid along the skirt hem
    if not lod:
        lathe(g, [(.236, .7), (.242, .71), (.238, .725)], gold, n=N)

    prof = [(.235, .72), (.228, .79), (.205, .86), (.192, .93), (.2, 1.0), (.21, 1.07), (.2, 1.14), (.15, 1.18), (.09, 1.2)]

    def rad(z):
        for (r0, z0), (r1, z1) in zip(prof, prof[1:]):
            if z0 <= z <= z1:
                return r0 + (r1 - r0) * (z - z0) / (z1 - z0)
        return prof[0][0] if z < prof[0][1] else prof[-1][0]

    def on_torso(x, z, lift=.012):
        rz = rad(z)
        return V((x, -math.sqrt(max(rz * rz - x * x, .0004)) - lift, z))
    # white cross-belts with a gold plate where they cross
    for sx in (-1, 1):
        pts = [on_torso(sx * (.13 - .3 * t), 1.15 - .29 * t, .014) for t in [k / (3 if lod else 6) for k in range((3 if lod else 6) + 1)]]
        sweep(g, pts, [.032] * len(pts), white, sides=4, cap=True, flat_y=.25)
    lathe(g, [(.0, -.006), (.04, -.006), (.045, .0), (.04, .006), (.0, .006)], gold, n=N, c=(0, 0, 0)) if False else None
    s = len(g.v)
    lathe(g, [(.0, .0), (.035, .0), (.038, .008), (.03, .014), (.0, .016)], gold, n=6 if lod else 16)
    g.transform(Matrix.Translation(on_torso(0, 1.01, .026)) @ Matrix.Rotation(math.pi / 2, 4, 'X'), s)
    # gold buttons in two rows
    for sx in (-1, 1):
        for z in (() if lod else (.94, 1.0, 1.06, 1.12)):
            c = on_torso(sx * .085, z, 0.0)
            icos(g, c, .016, gold, 1)
    # epaulettes: gold boards with a bullion fringe
    for sx in (-1, 1):
        c = V((sx * .2, .0, 1.165))
        s = len(g.v)
        lathe(g, [(.0, -.012), (.075, -.012), (.082, .0), (.075, .012), (.0, .014)], gold, n=6 if lod else 16)
        g.transform(Matrix.Translation(c) @ Matrix.Rotation(sx * math.radians(-18), 4, 'Y') @ Matrix.Scale(1, 4), s)
        if not lod:
            for k in range(11):
                a = math.pi * (-.55 + 1.1 * k / 10)
                p = c + V((sx * math.cos(a) * .075, math.sin(a) * .07, -.01 - .022 * abs(math.cos(a)) * 0))
                p = V((sx * .2 + sx * math.cos(a) * .072 * math.cos(math.radians(18)), math.sin(a) * .072, 1.165 - math.cos(a) * .072 * math.sin(math.radians(18))))
                sweep(g, [p, p + V((sx * .01, 0, -.05))], [.009, .008], gold, sides=3)
    # head: big painted wooden head, white hair at the sides
    hz = 1.2
    lathe(g, [(.0, hz), (.12, hz + .005), (.148, hz + .04), (.155, hz + .1), (.152, hz + .16), (.145, hz + .2), (.0, hz + .21)], skin, n=N)
    blob(g, (0, -.168, hz + .085), (.034, .04, .036), flat("NoseSkin", "F0B898", rough=.25, coat=.6), subdiv=B + (0 if lod else 1), amp=0, seed=1)        # the round nose
    for sx in (-1, 1):
        e = V((sx * .055, -.145, hz + .125))
        blob(g, e, (.026, .012, .02), gloss_w, subdiv=B, amp=0, seed=3)
        blob(g, e + V((0, -.009, -.001)), (.014, .006, .014), flat("Iris", "2D5DA8", rough=.15, coat=1), subdiv=B, amp=0, seed=4)
        if not lod:
            blob(g, (sx * .095, -.12, hz + .065), (.034, .02, .026), pink, subdiv=2, amp=0, seed=2)         # rosy cheeks
            blob(g, e + V((0, -.0135, -.001)), (.007, .003, .007), flat("Pupil", "0A0A0C", rough=.1, coat=1), subdiv=1, amp=0, seed=5)
            eye_highlight(g, e + V((sx * -.004, -.017, .005)), .0035)
            # black painted brows, arched
            sweep(g, [e + V((-.025 * sx, -.008, .02)), e + V((0, -.012, .034)), e + V((.028 * sx, -.004, .026))], [.006, .008, .005], black, sides=4)
        # white hair tufts under the hat
        blob(g, (sx * .14, .02, hz + .13), (.05, .09, .07), beard, subdiv=B, amp=.2, seed=6 + sx)
    # nutcracker jaw: a red painted mouth with white teeth
    mouth = flat("MouthRed", "8E1A22", rough=.3, coat=.8)
    blob(g, (0, -.145, hz + .035), (.05, .015, .012), mouth, subdiv=B, amp=0, seed=7)
    if not lod:
        for k in range(5):
            box(g, (-.03 + .015 * k, -.158, hz + .041), (.011, .006, .01), gloss_w)
    # big white moustache curling out, and a beard under the chin
    for sx in (-1, 1):
        pts = [V((sx * .01, -.17, hz + .058)), V((sx * .06, -.165, hz + .05)), V((sx * .11, -.14, hz + .06)), V((sx * .135, -.11, hz + .085)),
               V((sx * .125, -.1, hz + .1))]
        sweep(g, pts if not lod else pts[::2], [.022, .024, .02, .013, .006] if not lod else [.022, .02, .006], beard, sides=4 if lod else 9)
    blob(g, (0, -.1, hz + .0), (.105, .07, .06), beard, subdiv=B, amp=.18, seed=8)
    # bearskin hat: a tall shaggy black busby, gold band, gold plate, red plume, chin strap
    s = len(g.v)
    lathe(g, [(.0, 1.36), (.172, 1.36), (.185, 1.42), (.188, 1.5), (.18, 1.6), (.16, 1.68), (.11, 1.735), (.05, 1.75), (.0, 1.75)] if not lod else
          [(.0, 1.36), (.18, 1.36), (.188, 1.5), (.16, 1.68), (.06, 1.75), (.0, 1.75)], fur, n=N,
          warp=lambda p, d, i, j: p + d * (.008 * noise.noise(p * 22) + .006 * noise.noise(p * 47)) if 0 < i < 8 else p)
    if not lod:
        lathe(g, [(.17, 1.355), (.18, 1.36), (.18, 1.39), (.17, 1.395)], gold, n=N)
    s = len(g.v)
    plate = []
    for k in range(9):
        a = math.pi * (-.1 + 1.2 * k / 8)
        plate.append((math.cos(a) * .07, math.sin(a) * .085))
    ctr = g.vert(V((0, -.198, 1.5)))
    ring = [g.vert(V((x, -.192, 1.48 + z))) for x, z in plate] + [g.vert(V((0, -.192, 1.415)))]
    for k in range(len(ring)):
        g.face((ring[k], ring[(k + 1) % len(ring)], ctr), gold, smooth=False)
    if not lod:
        icos(g, (0, -.2, 1.51), .022, flat("PlateGem", "B3121E", rough=.1, coat=1, emit=.3), 2)
    pl = [V((.15, -.06, 1.42)), V((.17, -.05, 1.55)), V((.175, -.03, 1.68)), V((.16, -.02, 1.8))]
    sweep(g, pl, [.03, .05, .042, .008], tex("Plume", "fleece", tint=lin("C0141E"), tile=.1), sides=4 if lod else 10)
    for sx in ((-1, 1) if not lod else ()):
        sweep(g, [V((sx * .175, -.01, 1.37)), V((sx * .15, -.08, hz + .06)), V((sx * .07, -.115, hz - .01)), V((0, -.12, hz - .02))],
              [.008] * 4, gold, sides=4, cap=False)
    body = g.emit("Body", None)
    # ---- legs
    legs = {}
    for sx, nm in ((1, "Leg_L"), (-1, "Leg_R")):
        t = Geo()
        x = sx * .1
        sweep(t, [V((x, 0, .84)), V((x, 0, .62)), V((x, -.005, .4))], [.09, .085, .08], blue, sides=6 if lod else 14)
        if not lod:
            sweep(t, [V((x + sx * .087, 0, .8)), V((x + sx * .082, 0, .62)), V((x + sx * .078, -.005, .43))], [.012, .012, .012], gold, sides=4)
        lathe(t, [(.0, .0), (.095, .0), (.1, .03), (.092, .2), (.094, .38), (.1, .42), (.088, .43), (.0, .43)] if not lod else
              [(.0, .0), (.098, .0), (.094, .4), (.0, .43)], black, n=8 if lod else 16, c=(x, 0, 0))
        blob(t, (x, -.08, .055), (.085, .13, .055), gloss_k, subdiv=B + (0 if lod else 1), amp=0, seed=1, flatten_below=.0)
        legs[nm] = (t.emit(nm, None), V((x, 0, .82)))
    # ---- arms (the right arm holds the rifle upright)
    arms = {}
    for sx, nm in ((1, "Arm_L"), (-1, "Arm_R")):
        t = Geo()
        sh = V((sx * .245, 0, 1.12))
        el = V((sx * .275, .005, .92)); wr = V((sx * .275, -.03, .74))
        sweep(t, [sh, sh.lerp(el, .5), el, wr] if not lod else [sh, el, wr], [.068, .064, .058, .052] if not lod else [.068, .058, .052], tunic,
              sides=6 if lod else 14)
        lathe(t, sphere_prof(.07, 4 if lod else 10), tunic, n=6 if lod else 14, c=sh)
        sweep(t, [wr + V((0, .004, .03)), wr - V((0, .004, .02))], [.062, .062], gold, sides=6 if lod else 14)
        hand = wr + V((0, -.02, -.07))
        blob(t, hand, (.052, .05, .06), gloss_w, subdiv=B + (0 if lod else 1), amp=.04, seed=3)
        if sx < 0:
            # rifle: walnut stock, steel barrel and bayonet, brass bands, held by the right fist
            rx, ry = hand.x, hand.y - .045
            sweep(t, [V((rx, ry + .01, .36)), V((rx, ry + .02, .5)), V((rx, ry, .68)), V((rx, ry, .95))], [.045, .035, .022, .02], wood,
                  sides=6 if lod else 8, flat_y=.5)
            sweep(t, [V((rx, ry, .9)), V((rx, ry, 1.38))], [.012, .011], steel, sides=6 if lod else 8)
            sweep(t, [V((rx, ry, 1.38)), V((rx, ry, 1.5))], [.007, .001], steel, sides=4)
            for z in ((.8,) if lod else (.8, .95)):
                sweep(t, [V((rx, ry, z - .01)), V((rx, ry, z + .01))], [.026, .026], gold, sides=6)
        arms[nm] = (t.emit(nm, None), sh)
    root = rr.root(name)
    as_static(body, "Body", root)
    for nm, (o, piv) in list(legs.items()) + list(arms.items()):
        as_part(o, nm, piv, root)
    return root


# ---------------------------------------------------------------------------- Christmas elf

ELF_NECK = V((0, 0, .7))


def elf_skin(p, n, mname):
    if "Skin" not in mname:
        return (1, 1, 1)
    c = lin("F1C3A2")
    for sx in (-1, 1):
        c = mix(c, lin("E8857E"), ss(.055, .015, (p - V((sx * .065, -.1, .785))).length) * .8)      # rosy cheeks
        c = mix(c, lin("EBA191"), ss(.05, .0, (p - V((sx * .2, .035, .94))).length) * .6)           # pink ear tips
    c = mix(c, lin("E79483"), ss(.025, .008, (p - V((0, -.145, .8))).length) * .8)                  # nose tip
    # freckles over the nose and cheeks
    f = noise.noise(p * 260.0)
    zone = ss(.08, .03, abs(p.z - .81)) * ss(-.3, -.8, n.y)
    c = mix(c, lin("C4865E"), (f > .38) * zone * .75)
    if "Hand" in mname:
        c = mix(lin("F1C3A2"), lin("E9A28F"), .25)
    return c


def elf(name):
    """critter_elf: a cheeky 1.1 m Christmas elf. Parts Head (sculpted baked head, ears, face, hat with bell; pivot at the neck), Arm_L /
    Arm_R (felt sleeve, gold cuff, hand; pivot at the shoulder; the right arm is the throwing arm). Static Body (tunic with zig-zag hem
    and gold trim, collar, belt, striped stockings, curly-toed shoes with bells). Origin at the feet."""
    from rally_real_props import box
    rr.reset_cache()
    skin = src("ElfSkin", None, attr=True, rough=.48, grain=380, bump=.25)
    lip = src("ElfSkinLip", None, attr=True, rough=.4, grain=300, bump=.15)
    # ---- sculpted head and hands (baked together)
    E = [('E', (0, .01, .84), (.13, .125, .135)), ('E', (0, -.06, .77), (.085, .07, .06)), ('E', (0, -.075, .745), (.05, .045, .035)),
         ('C', (0, .0, .66), (0, .0, .76), .045), ('E', (0, -.105, .86), (.075, .025, .02))]
    for sx in (-1, 1):
        E += [('E', (sx * .062, -.085, .79), (.048, .04, .04)), ('E', (sx * .045, -.11, .855), (.03, .012, .012)),
              ('C', (sx * .115, .005, .83), (sx * .165, .02, .875), .028), ('C', (sx * .165, .02, .875), (sx * .215, .04, .945), .013)]
    head = mball("ElfHeadM", E, .006, skin, 1350)
    N = [('E', (0, -.135, .805), (.024, .026, .022)), ('E', (0, -.12, .82), (.014, .02, .018))]
    nose = mball("ElfNoseM", N, .004, skin, 300)
    hands = {}
    for sx, nm in ((1, "Arm_L"), (-1, "Arm_R")):
        hc = V((sx * .2, -.03, .38))
        Hn = [('E', tuple(hc), (.038, .03, .045)), ('C', tuple(hc + V((-sx * .028, -.022, .005))), tuple(hc + V((-sx * .032, -.04, -.02))), .012)]
        for k in range(3):
            Hn.append(('C', tuple(hc + V((sx * (-.012 + .014 * k), -.01, -.03))), tuple(hc + V((sx * (-.014 + .016 * k), -.02, -.06))), .0105))
        hm = mball("ElfHandM" + nm, Hn, .004, skin, 240)
        hm.data.materials[0] = skin
        hands[nm] = hm
    objs = [head, nose] + list(hands.values())
    for o in objs:
        color_attr(o, lambda p, n, mn: elf_skin(p, n, "Skin" + ("Hand" if p.z < .5 else "")))
    unwrap(objs)
    rs.bake(objs, "critter_elf", 1024, ao_dist=.06)
    for o in objs:
        strip_col(o)
    head = join([head, nose])
    # ---- clothes
    green = tex("ElfFelt", "felt", tint=lin("2E8A3A"), tile=.18)
    red = tex("ElfRedFelt", "felt", tint=lin("C8202B"), tile=.18)
    gold = tex("GoldLeaf", "goldleaf", tile=.15, nstr=.8)
    gflat = flat("GoldBell", "D9AE45", rough=.2, metal=1.0)
    stripes = tex("ElfStocking", "candy", tile=.16, rough=.6, nstr=.4)
    leather = tex("ElfLeather", "leather", tint=lin("4A2A1A"), tile=.2)
    trim = tex("ElfFurTrim", "furtrim", tint=(1.4, 1.38, 1.34), tile=.07)
    belt = tex("ElfBelt", "leather", tint=lin("1C1414"), tile=.2)
    g = Geo()
    # tunic with a zig-zag hem
    prof = [(.205, .37), (.19, .42), (.16, .48), (.145, .53), (.15, .6), (.13, .66), (.09, .7), (.05, .715)]
    lathe(g, prof, green, n=16, warp=lambda p, d, i, j: p + V((0, 0, -.045 * (j % 2))) if i == 0 else p)
    # gold trim along the zig-zag
    hem = []
    for j in range(17):
        a = 2 * math.pi * j / 16
        hem.append(V((math.cos(a) * .208, math.sin(a) * .208, .37 - .045 * (j % 2) + .008)))
    sweep(g, hem, [.011] * 17, gold, sides=5, cap=False)
    # pointed felt collar petals
    for k in range(8):
        a = 2 * math.pi * k / 8 + math.pi / 8
        d = V((math.cos(a), math.sin(a), 0))
        side = V((-d.y, d.x, 0))
        b = V((0, 0, .712)) + d * .085
        vs = [g.vert(b - side * .05), g.vert(b + side * .05), g.vert(V((0, 0, .635)) + d * .158)]
        g.face(vs, red if k % 2 else gold, smooth=False)
    lathe(g, [(.152, .49), (.16, .5), (.16, .54), (.152, .55)], belt, n=16)
    box(g, (0, -.162, .52), (.05, .012, .045), gflat)
    box(g, (0, -.168, .52), (.028, .008, .024), belt)
    # two little jingle bells on the tunic front
    jingle_bell(g, (0, -.158, .6), .017)
    # striped stockings and curly-toed shoes with bells
    for sx in (-1, 1):
        x = sx * .075
        sweep(g, [V((x, 0, .42)), V((x, -.005, .25)), V((x, -.01, .08))], [.055, .048, .042], stripes, sides=12)
        toe = [V((x, .04, .045)), V((x, -.03, .05)), V((x + sx * .01, -.11, .045)), V((x + sx * .015, -.17, .07)), V((x + sx * .015, -.19, .12)),
               V((x + sx * .012, -.16, .15)), V((x + sx * .01, -.135, .125))]
        a_, r_ = rs._spline(toe, [.055, .058, .045, .03, .02, .014, .008], 2)
        sweep(g, a_, r_, red, sides=9, flat_y=.8)
        lathe(g, [(.05, .07), (.062, .085), (.058, .11), (.045, .115)], trim, n=12, c=(x, -.005, 0))
        jingle_bell(g, toe[-1] + V((0, -.004, -.03)), .02)
    body = g.emit("Body", None)
    # ---- head extras: eyes, brows, smile, hair, hat with bell
    h = Geo()
    hb = bvh_of(head)
    for sx in (-1, 1):
        d = V((sx * .36, -.92, .12)).normalized()
        p = ray_drape(hb, V((0, .0, .83)), d, .0)
        if p is None:
            p = V((sx * .045, -.115, .845))
        e = p - d * .006
        blob(h, e, (.024, .015, .026), flat("EyeWhite", "F6F3EE", rough=.1, coat=1), subdiv=2, amp=0, seed=1)
        blob(h, e + d * .011 + V((sx * .002, 0, -.002)), (.015, .008, .016), flat("ElfIris", "3A8A4A", rough=.1, coat=1), subdiv=2, amp=0, seed=2)
        blob(h, e + d * .016 + V((sx * .002, 0, -.002)), (.008, .004, .009), flat("Pupil", "0A0A0C", rough=.05, coat=1), subdiv=1, amp=0, seed=3)
        eye_highlight(h, e + d * .02 + V((sx * -.004, 0, .007)), .0038)
        # raised, mischievous brows
        bz = .88 + (.008 if sx > 0 else .0)
        sweep(h, [V((sx * .02, -.13, bz)), V((sx * .045, -.132, bz + .012 + (.006 if sx > 0 else 0))), V((sx * .072, -.118, bz + .006))], [.0055, .0065, .004],
              flat("Brow", "7A3A1E", rough=.6), sides=4)
    # a lopsided cheeky grin
    mouth = flat("Smile", "8A2630", rough=.4)
    pts = []
    for k in range(7):
        t = (k - 3) / 3
        x = t * .06
        d = V((x * 2.2, -1, -.35)).normalized()
        p = ray_drape(hb, V((0, .0, .78)), d, .002)
        if p is not None:
            pts.append(p + V((0, 0, .016 * t * t + .006 * t)))
    if len(pts) > 2:
        sweep(h, pts, [.006] * len(pts), mouth, sides=4)
    # auburn hair peeking under the hat
    hair = flat("ElfHair", "9A4A24", rough=.55)
    for k, (x, y, z, r) in enumerate(((-.05, -.115, .9, .03), (.0, -.125, .895, .028), (.05, -.115, .9, .03))):
        blob(h, (x, y, z - .005), (r * 1.2, r * .7, r), hair, subdiv=2, amp=.3, seed=k)
    for sx in (-1, 1):
        blob(h, (sx * .115, .02, .86), (.035, .07, .06), hair, subdiv=2, amp=.25, seed=20 + sx)
    blob(h, (0, .11, .86), (.1, .04, .06), hair, subdiv=2, amp=.25, seed=30)
    # felt hat: a tall cone that flops back, white fur brim, gold bell on the tip
    hat = [V((0, .015, .9)), V((0, .03, 1.0)), V((0, .06, 1.08)), V((0, .13, 1.12)), V((0, .2, 1.1)), V((0, .25, 1.05))]
    a_, r_ = rs._spline(hat, [.135, .1, .065, .035, .018, .006], 3)
    sweep(h, a_, r_, red, sides=11)
    ring = [V((math.cos(a) * .138, math.sin(a) * .13 + .015, .905 + .01 * math.sin(a))) for a in [2 * math.pi * i / 16 for i in range(17)]]
    sweep(h, ring, [.027] * 17, trim, sides=7, cap=False)
    jingle_bell(h, hat[-1] + V((0, .01, -.03)), .03)
    holly(h, (.1, -.08, .93), .9, yaw=math.radians(-30), tilt=math.radians(-20))
    head = join([head, h.emit("ElfHeadExtras", None)])
    # ---- arms: felt sleeves with a gold cuff, the baked hands
    arms = {}
    for sx, nm in ((1, "Arm_L"), (-1, "Arm_R")):
        sh = V((sx * .13, 0, .655))
        t = Geo()
        el = V((sx * .19, .0, .53)); wr = V((sx * .2, -.025, .425))
        sweep(t, [sh, el, wr], [.045, .04, .042], green, sides=10)
        lathe(t, sphere_prof(.048, 6), green, n=10, c=sh)
        sweep(t, [wr + V((0, .002, .012)), wr - V((0, .002, .014))], [.048, .048], gold, sides=10)
        arms[nm] = (join([t.emit(nm, None), hands[nm]]), sh)
    root = rr.root(name)
    as_static(body, "Body", root)
    as_part(head, "Head", ELF_NECK, root)
    for nm, (o, piv) in arms.items():
        as_part(o, nm, piv, root)
    return root


# ---------------------------------------------------------------------------- candy-cane gate post and the giant swinging bauble

def bow(g, c, s, vel, gold):
    """A velvet bow (loops, knot, two tails) facing -Y at c, scale s (1 = about 0.5 m wide), with a gold bell under the knot."""
    c = V(c)
    for sx in (-1, 1):
        loop = []
        for i in range(13):
            a = 2 * math.pi * i / 12
            loop.append(c + V((sx * (.06 + .2 * (1 - math.cos(a))), -.05 - .03 * math.sin(a), .1 * math.sin(a) * (1 + .3 * (1 - math.cos(a))))) * s)
        sweep(g, loop, [(.035 + .04 * math.sin(math.pi * i / 12)) * s for i in range(13)], vel, sides=7, flat_y=.32, cap=False)
        tail = [c + V(q) * s for q in ((sx * .03, -.06, -.04), (sx * .1, -.07, -.2), (sx * .14, -.05, -.38), (sx * .2, -.06, -.52))]
        sweep(g, tail, [.05 * s, .055 * s, .06 * s, .065 * s], vel, sides=6, flat_y=.18)
    lathe(g, sphere_prof(.055 * s, 6), vel, n=10, c=c + V((0, -.07 * s, 0)), scale=(1, .7))
    jingle_bell(g, c + V((0, -.08 * s, -.11 * s)), .05 * s, mat=gold)


def gate_post(name):
    """critter_gate_post: a 9 m candy-cane gantry post (0.6 m glossy red-white spiral pole) on a snowy stone plinth, wrapped in a lit fir
    garland, a big velvet bow near the top and a gold finial. Origin at the ground centre."""
    import rally_real_props as rp
    rr.reset_cache()
    rng = random.Random(8)
    g = Geo()
    stone = tex("PlinthStone", "stone", tint=(.26, .245, .24), tile=.9, nstr=1.4)
    snow = rr.snowpack(); pw = rr.powder()
    cane = tex("CandyCane", "candy", rough=.18, tile=1.9, coat=.9)
    gold = tex("GoldLeaf", "goldleaf", tile=.3, nstr=.8)
    gflat = flat("GoldFinial", "D9AE45", rough=.18, metal=1.0)
    # plinth: two stepped stone blocks (octagonal), snow on the ledges and banked round the foot
    lathe(g, [(.0, 0), (.82, 0), (.82, .38), (.76, .42), (.64, .44), (.6, .48), (.6, .86), (.66, .9), (.66, .96), (.0, .96)], stone, n=8, phase=math.pi / 8)
    s = len(g.v)
    lathe(g, [(.84, .38), (.86, .41), (.8, .46), (.64, .47)], snow, n=16)
    rp.displace(g, s, (0, 0, .2), .8, 3, amp=.05)
    s = len(g.v)
    lathe(g, [(.68, .95), (.7, .98), (.6, 1.04), (.33, 1.05)], snow, n=16)
    rp.displace(g, s, (0, 0, .8), .7, 4, amp=.06)
    for k in range(5):
        a = k * 1.26 + .3
        blob(g, (math.cos(a) * .8, math.sin(a) * .8, -.02), (.55, .42, .22), snow, subdiv=2, amp=.25, seed=k + 50, flatten_below=-.04)
    # the pole: glossy candy stripes spiralling up, a gold collar at the foot and under the finial
    lathe(g, [(.3, .95), (.3, 8.55)], cane, n=20)
    lathe(g, [(.0, .95), (.36, .95), (.37, 1.0), (.34, 1.08), (.31, 1.1)], gflat, n=20)
    lathe(g, [(.3, 8.52), (.35, 8.55), (.36, 8.62), (.3, 8.66), (.2, 8.7)], gflat, n=20)
    lathe(g, sphere_prof(.22, 8), gflat, n=16, c=(0, 0, 8.88))
    lathe(g, [(.0, 9.06), (.04, 9.08), (.012, 9.32), (.0, 9.34)], gflat, n=8)
    # fir garland spiralling up the pole, with warm bulbs and gold baubles
    nd = rr.needles(False); nds = rr.needles(True)
    turns, z0, z1 = 2.6, 1.3, 8.2
    M = 98
    cols = ["FFD27A", "FF6A3D", "FFE6B0", "FF4B5C", "46E08A"]
    for i in range(M):
        t = i / (M - 1)
        a = t * turns * 2 * math.pi
        z = z0 + (z1 - z0) * t
        d = V((math.cos(a), math.sin(a), 0))
        tang = V((-math.sin(a) * .3 * 2 * math.pi * turns, math.cos(a) * .3 * 2 * math.pi * turns, z1 - z0)).normalized()
        base = d * .32 + V((0, 0, z))
        for k in range(3):
            side = (d * math.cos(k * 2.1 + i) + V((0, 0, 1)) * math.sin(k * 2.1 + i)).normalized()
            out = (d * .7 + side * .5 - tang * .45).normalized()
            L = rng.uniform(.5, .66); w = L * .64
            sd = out.cross(tang).normalized()
            vs = []
            for tt in (0, 1):
                for sgn in (-1, 1):
                    p = base + out * L * tt + sd * sgn * w * .5
                    vs.append(g.vert(p, (d * .8 + V((0, 0, .5))).normalized()))
            g.face((vs[0], vs[2], vs[3], vs[1]), nds if (k == 0 and rng.random() < .35) else nd, [(0, 0), (1, 0), (1, 1), (0, 1)])
        if i % 6 == 3:
            col = cols[(i // 6) % len(cols)]
            icos(g, base + d * .2 + V((0, 0, -.06)), .055, flat("Bulb_" + col, col, rough=.3, emit=4.0), 1)
        if i % 14 == 9:
            col = ("B3121E", "D4A62A", "E9ECEF")[(i // 14) % 3]
            c = base + d * .26 + V((0, 0, -.16))
            lathe(g, sphere_prof(.1, 4), flat("Bauble_" + col, col, rough=.15, metal=.85, coat=.6), n=7, c=c)
    # a big red velvet bow near the top, on the front
    vel = tex("Velvet", "fleece", tint=(.3, .012, .025), tile=.25)
    bow(g, V((0, -.34, 7.75)), 2.6, vel, gflat)
    root = rr.root(name)
    as_static(g.emit("Post", None), "Post", root)
    return root


def bauble(name):
    """critter_bauble: a giant glossy Christmas bauble (wrecking-ball pendulum), radius 1.3 m. ORIGIN AT THE TOP OF THE HOOK (the rope
    attaches there); the bauble hangs down -Z with its centre 1.6 m below the origin. Opaque metallic glass look, gold filigree band with
    glitter, gold scroll work, ridged gold cap and wire hook."""
    rr.reset_cache()
    g = Geo()
    C = V((0, 0, -1.6)); R = 1.3
    red = flat("BaubleRed", "B0101C", rough=.1, metal=.55, coat=1.0)
    glitter = tex("BaubleGlitter", "goldleaf", tint=(1.1, .95, .7), tile=.12, nstr=1.4)
    gold = flat("BaubleGold", "D9AE45", rough=.18, metal=1.0, coat=.4)
    lathe(g, sphere_prof(R, 14), red, n=24, c=C)
    # glitter band round the equator with beaded edges
    band = []
    for i in range(9):
        t = -1 + 2 * i / 8
        z = t * .2
        band.append((math.sqrt(R * R - z * z) + .012, z))
    lathe(g, band, glitter, n=32, c=C)
    for z in (-.21, .21):
        rz = math.sqrt(R * R - z * z) + .014
        ring = [C + V((math.cos(a) * rz, math.sin(a) * rz, z)) for a in [2 * math.pi * k / 32 for k in range(33)]]
        sweep(g, ring, [.024] * 33, gold, sides=4, cap=False)
    # gold filigree: a diamond lattice of fine wire above and below the band, gold beads at the points
    def on_ball(az, el, lift=.012):
        return C + V((math.cos(az) * math.cos(el), math.sin(az) * math.cos(el), math.sin(el))) * (R + lift)
    NZ = 16
    for sgn in (-1, 1):
        for ph in (0, 1):
            pts = [on_ball(2 * math.pi * k / (2 * NZ), sgn * (.2 if (k + ph) % 2 == 0 else .62)) for k in range(2 * NZ + 1)]
            sweep(g, pts, [.012] * len(pts), gold, sides=4, cap=False)
        for k in range(0, 2 * NZ, 2):
            icos(g, on_ball(2 * math.pi * (k + 1) / (2 * NZ), sgn * .41, .02), .03, gold, 1)
    blob(g, C + V((0, 0, -R - .02)), (.09, .09, .06), gold, subdiv=2, amp=0)
    lathe(g, [(.0, -R - .2), (.03, -R - .17), (.06, -R - .08), (.0, -R - .03)], gold, n=8, c=C)
    # ridged gold cap, wire hook to the origin
    top = C.z + R
    prof = [(.0, top - .14), (.33, top - .14), (.35, top - .1)]
    for k in range(6):
        prof.append((.35 - .005 * k, top - .1 + .03 * k))
    prof += [(.3, top + .06), (.2, top + .1), (.09, top + .12), (.07, top + .16), (.0, top + .16)]
    lathe(g, prof, gold, n=16, warp=lambda p, d, i, j: p + d * (.012 * (j % 2)) if 2 < i < 9 else p)
    hook = [V((0, 0, top + .14))]
    for k in range(17):
        a = -math.pi / 2 + 2 * math.pi * k / 16
        hook.append(V((0, math.cos(a) * .12, -.13 + math.sin(a) * .13 + .0)))
    hook = [V((0, 0, top + .1)), V((0, 0, -.2))] + [V((math.sin(a) * .0, math.cos(a) * .1, -.1 + math.sin(a) * .1)) for a in [-math.pi / 2 + 2 * math.pi * k / 14 for k in range(15)]][1:]
    sweep(g, hook, [.025] * len(hook), gold, sides=8, cap=True)
    root = rr.root(name)
    as_static(g.emit("Bauble", None), "Bauble", root)
    return root


# ---------------------------------------------------------------------------- gingerbread windmill

def ensure_wafer():
    """textures/real/wafer_{d,n,orm}: a drawn (numpy) wafer biscuit, golden with a raised square grid and fine grain; 8 cells per tile."""
    import os
    import numpy as np
    if os.path.exists(os.path.join(rr.TEXREAL, "wafer_d.jpg")):
        return
    S = 512
    y, x = np.mgrid[0:S, 0:S].astype(np.float32)
    rng = np.random.default_rng(7)
    cell = S / 8

    def ridge(t):
        f = (t % cell) / cell
        return np.clip(1 - np.abs(f - .5) * 2 / .22, 0, 1) ** .7          # the ridge sits on the cell edge (f near 0/1) after the shift below
    hx = ridge(x + cell / 2); hy = ridge(y + cell / 2)
    h = np.maximum(hx, hy)
    # crisp baked grain: blurred noise at two scales
    n0 = rng.random((S // 8, S // 8)).astype(np.float32)
    n0 = np.kron(n0, np.ones((8, 8), np.float32))
    n1 = rng.random((S, S)).astype(np.float32)
    grain = .6 * n0 + .4 * n1
    hh = h * .8 + grain * .12
    base = np.array([.5, .3, .11], np.float32)           # linear golden biscuit: darker in the cells, pale on the ridges
    top = np.array([.86, .62, .3], np.float32)
    col = base[None, None] * (1 - h[..., None]) + top[None, None] * h[..., None]
    col *= (.9 + .18 * grain)[..., None]
    col = np.clip(col, 0, 1)
    srgb = np.where(col <= .0031308, col * 12.92, 1.055 * np.power(col, 1 / 2.4) - .055)
    gx = (np.roll(hh, -1, 1) - np.roll(hh, 1, 1)) * 2.5
    gy = (np.roll(hh, -1, 0) - np.roll(hh, 1, 0)) * 2.5
    nv = np.stack([-gx, -gy, np.ones_like(gx)], -1)
    nv /= np.linalg.norm(nv, axis=-1, keepdims=True)
    nrm = nv * .5 + .5
    ao = .72 + .28 * h
    orm = np.stack([ao, np.full_like(ao, .72) - .1 * h, np.zeros_like(ao)], -1)
    for nm, arr in (("d", srgb), ("n", nrm), ("orm", orm)):
        im = bpy.data.images.new("wafer_" + nm, S, S, alpha=False)
        if nm != "d":
            im.colorspace_settings.name = 'Non-Color'
        im.pixels.foreach_set(np.concatenate([arr, np.ones((S, S, 1), np.float32)], -1).astype(np.float32).ravel())
        im.filepath_raw = os.path.join(rr.TEXREAL, "wafer_%s.jpg" % nm)
        im.file_format = 'JPEG'
        im.save()
        bpy.data.images.remove(im)


WM_HUB = V((0, -2.45, 8.2))


def windmill(name):
    """critter_windmill: a gingerbread smock windmill. Octagonal tapered tower (4.5 m across at the base) of gingerbread with white icing
    piping, scalloped icing drips, gumdrops, glowing candy windows and a round peppermint door; an iced cap; the windshaft hub at 8.2 m on
    the FRONT (-Y). Part Sails (four wafer-and-gingerbread lattice sails reaching 7.6 m from the hub, about 1.4 m wide; pivot at the hub
    centre; they turn in the vertical XZ plane, i.e. about Blender Y = glTF Z)."""
    from rally_real_props import box
    rr.reset_cache()
    ensure_wafer()
    rng = random.Random(21)
    ginger = tex("Gingerbread", "ginger", tint=lin("B0662C"), tile=1.2, nstr=1.6)
    ginger_dk = tex("GingerbreadDark", "ginger", tint=lin("7E431C"), tile=1.0, nstr=1.6)
    icing = flat("Icing", "FBF8F2", rough=.35, coat=.3)
    wafer = tex("Wafer", "wafer", tile=.55, nstr=1.0)
    glass = flat("CandyWindow", "FFB54A", rough=.15, emit=3.0)
    gum_cols = ["D7263D", "2FA84F", "F2C12E", "7B3FA0", "F2711C", "1E88E5"]
    gums = [flat("Gumdrop_" + c, c, rough=.55, coat=.2) for c in gum_cols]
    mint_r = flat("MintRed", "C8102E", rough=.12, coat=1.0)
    mint_w = flat("MintWhite", "F6F2EA", rough=.12, coat=1.0)
    g = Geo()
    R0, R1, H = 2.25, 1.5, 7.4
    ph = math.pi / 8

    def rad(z):
        return R0 + (R1 - R0) * z / H

    def corner(k, z):
        a = ph + 2 * math.pi * k / 8
        r = rad(z)
        return V((math.cos(a) * r, math.sin(a) * r, z))

    def face_pt(k, u, z, out=0.0):
        """Point on octagon face k (between corners k and k+1), u in [0, 1] across, pushed out along the face normal."""
        a, b = corner(k, z), corner(k + 1, z)
        p = a.lerp(b, u)
        m = (a + b) / 2
        nrm = V((m.x, m.y, 0)).normalized()
        return p + nrm * out, nrm
    # base course (dark gingerbread), tower and a gallery ledge
    lathe(g, [(.0, 0), (R0 + .18, 0), (R0 + .18, .45), (R0 + .02, .5)], ginger_dk, n=8, phase=ph)
    lathe(g, [(R0, .45), (R1, H)], ginger, n=8, phase=ph)
    lathe(g, [(R1 + .3, H - .05), (R1 + .32, H + .08), (R1 - .1, H + .12)], ginger_dk, n=8, phase=ph)
    # icing piping up the eight corners (a wavy bead) and around the courses, with scalloped drips
    for k in range(8):
        pts = []
        for i in range(19):
            z = .5 + (H - .6) * i / 18
            c = corner(k, z)
            out = V((c.x, c.y, 0)).normalized()
            pts.append(c + out * (.05 + .02 * math.sin(i * 1.7)))
        sweep(g, pts, [.055] * 19, icing, sides=5, cap=True)
    for zc in (.5, 2.7, 5.0, H - .05):
        ring = []
        for i in range(41):
            k = i / 5
            kk = int(k) % 8
            p, nrm = face_pt(kk, k - int(k), zc, .06)
            ring.append(p + V((0, 0, .025 * math.sin(i * 2.5))))
        sweep(g, ring, [.06] * 41, icing, sides=5, cap=False)
        if zc < H - .1:
            for i in range(0, 40, 2):
                k = i / 5 + .1
                p, nrm = face_pt(int(k) % 8, k - int(k), zc - .05, .07)
                L = .12 + .1 * rng.random()
                lathe(g, [(.0, -L), (.035, -L + .03), (.04, -L * .4), (.045, 0)], icing, n=6, c=p)
    # gumdrops on the icing courses (sugar-coated domes)
    for zc in (.5, 2.7, 5.0):
        for k in range(8):
            for u in ((.5,) if zc > 1 else (.25, .75)):
                p, nrm = face_pt(k, u, zc + .02, .12)
                m = gums[(k * 2 + int(u * 2) + int(zc)) % len(gums)]
                lathe(g, [(.0, -.04), (.13, -.04), (.14, .03), (.11, .1), (.06, .14), (.0, .15)], m, n=8, c=p)
    # glowing candy windows with icing frames on the side and back faces, two floors
    for k in range(8):
        a = ph + 2 * math.pi * (k + .5) / 8
        front = math.cos(a - (-math.pi / 2)) > .9
        for zc in ((3.9,) if front else (1.6, 3.9) if k % 2 == 0 else (3.9, 6.1)):
            w, h_ = .42, .7
            p0, nrm = face_pt(k, .5, zc, .03)
            side = V((-nrm.y, nrm.x, 0))
            outline = []
            for j in range(9):
                t = j / 8
                if t < .25:
                    q = p0 + side * (-w / 2) + V((0, 0, -h_ / 2 + h_ * .8 * t / .25))
                elif t < .75:
                    aa = math.pi * (1 - (t - .25) / .5)
                    q = p0 + side * (math.cos(aa) * w / 2) + V((0, 0, h_ * .3 + math.sin(aa) * w / 2))
                else:
                    q = p0 + side * (w / 2) + V((0, 0, h_ * .3 - h_ * .8 * (t - .75) / .25))
                outline.append(q)
            ctr = g.vert(p0 + V((0, 0, .05)))
            ids = [g.vert(q) for q in outline]
            for j in range(len(ids) - 1):
                g.face((ids[j + 1], ids[j], ctr), glass)
            g.face((ids[0], ids[-1], ctr), glass)
            sweep(g, [q + nrm * .03 for q in outline] + [outline[0] + nrm * .03], [.04] * 10, icing, sides=5, cap=False)
            # muntin cross
            sweep(g, [p0 + nrm * .035 + V((0, 0, -h_ / 2)), p0 + nrm * .035 + V((0, 0, h_ * .3 + w / 2))], [.02, .02], icing, sides=4)
            sweep(g, [p0 + nrm * .035 - side * w / 2, p0 + nrm * .035 + side * w / 2], [.02, .02], icing, sides=4)
    # the round peppermint door on the front face, with an icing frame and a gold knob
    p0, nrm = face_pt(5, .5, 1.25, .04)
    side = V((-nrm.y, nrm.x, 0))
    up = V((0, 0, 1))
    Rd = .78
    ctr = g.vert(p0 + nrm * .06)
    rings = []
    for ring in (Rd * .5, Rd):
        row = []
        for j in range(24):
            a = 2 * math.pi * j / 24 + (ring / Rd) * .55
            row.append(g.vert(p0 + (side * math.cos(a) + up * math.sin(a)) * ring + nrm * (.04 * (1 - ring / Rd))))
        rings.append(row)
    for j in range(24):
        m = mint_r if (j // 2) % 2 == 0 else mint_w
        g.face((ctr, rings[0][j], rings[0][(j + 1) % 24]), m)
        g.face((rings[0][j], rings[1][j], rings[1][(j + 1) % 24], rings[0][(j + 1) % 24]), m)
    fr = [p0 + (side * math.cos(a) + up * math.sin(a)) * (Rd + .03) + nrm * .02 for a in [2 * math.pi * j / 24 for j in range(25)]]
    sweep(g, fr, [.06] * 25, icing, sides=6, cap=False)
    icos(g, p0 + nrm * .12, .07, flat("DoorKnob", "D9AE45", rough=.2, metal=1.0), 2)
    # cap: a gingerbread cone under thick snowy icing with drips at the eave
    lathe(g, [(.0, H + .1), (1.95, H + .1), (1.95, H + .3), (1.6, H + 1.0), (.9, H + 1.9), (.15, H + 2.5), (.0, H + 2.55)], ginger_dk, n=16)
    s = len(g.v)
    lathe(g, [(2.0, H + .32), (2.02, H + .4), (1.66, H + 1.06), (.95, H + 1.97), (.18, H + 2.58), (.0, H + 2.62)], icing, n=16,
          warp=lambda p, d, i, j: p + d * (.04 * math.sin(j * 2.3 + i)) + V((0, 0, .03 * math.sin(j * 1.7))))
    for j in range(20):
        a = 2 * math.pi * j / 20
        L = .15 + .2 * rng.random()
        c = V((math.cos(a) * 2.0, math.sin(a) * 2.0, H + .34))
        lathe(g, [(.0, -L), (.04, -L + .04), (.05, -L * .4), (.06, 0)], icing, n=6, c=c)
    lathe(g, sphere_prof(.22, 6), gums[0], n=10, c=(0, 0, H + 2.7))
    # windshaft from the cap to the hub
    sweep(g, [V((0, -1.5, WM_HUB.z)), V((0, WM_HUB.y + .1, WM_HUB.z))], [.28, .26], ginger_dk, sides=12)
    tower = g.emit("Tower", None)
    # ---- sails (one part): hub boss, four stocks with lattice frames, wafer panels and icing
    s_ = Geo()
    hub = V((0, 0, 0))
    lathe(s_, [(.0, .0), (.42, .0), (.46, -.1), (.38, -.22), (.2, -.3), (.0, -.32)], ginger_dk, n=14)
    s_.transform(Matrix.Rotation(math.pi / 2, 4, 'X'))         # boss axis along -Y
    lathe(s_, sphere_prof(.16, 6), gums[2], n=10, c=(0, -.33, 0))
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        d = V((math.cos(a), 0, math.sin(a)))
        side = V((-d.z, 0, d.x))
        L0, L1, W = 1.3, 7.6, 1.4
        # stock (the main spar) and the frame rails
        pts = [d * .3, d * L1]
        sweep(s_, [p + V((0, -.12, 0)) for p in pts], [.11, .08], ginger_dk, sides=6)
        for sgn in (-1, 1):
            off = side * sgn * W / 2
            sweep(s_, [d * L0 + off + V((0, -.16, 0)), d * (L1 - .05) + off * .96 + V((0, -.16, 0))], [.055, .05], ginger, sides=5)
            # icing bead along each rail
            sweep(s_, [d * L0 + off + V((0, -.215, 0)), d * (L1 - .05) + off * .96 + V((0, -.215, 0))], [.022, .02], icing, sides=4)
        nb = 11
        for i in range(nb):
            t = i / (nb - 1)
            c = d * (L0 + (L1 - .05 - L0) * t) + V((0, -.16, 0))
            w = W * (1 - .04 * t)
            sweep(s_, [c - side * w / 2, c + side * w / 2], [.04, .04], ginger, sides=4)
            if i < nb - 1:
                # wafer panel between this bar and the next, set back a little
                c2 = d * (L0 + (L1 - .05 - L0) * (i + 1) / (nb - 1)) + V((0, -.16, 0))
                w2 = W * (1 - .04 * (i + 1) / (nb - 1))
                q = [c - side * w / 2 * .94, c + side * w / 2 * .94, c2 + side * w2 / 2 * .94, c2 - side * w2 / 2 * .94]
                vs = [s_.vert(p + V((0, .09, 0))) for p in q]
                u0 = i * .5
                s_.face(vs, wafer, [(0, u0), (1.4 / .55, u0), (1.4 / .55, u0 + .5 * 1.0), (0, u0 + .5)])
                vs2 = [s_.vert(p + V((0, .092, 0))) for p in reversed(q)]
                s_.face(vs2, wafer, [(1.4 / .55, u0), (0, u0), (0, u0 + .5), (1.4 / .55, u0 + .5)])
        # a gumdrop on the sail tip
        lathe(s_, [(.0, -.04), (.1, -.04), (.11, .03), (.08, .09), (.0, .11)], gums[k % len(gums)], n=8, c=d * (L1 + .02) + V((0, -.16, 0)))
    s_.transform(Matrix.Translation(WM_HUB))
    sails = s_.emit("Sails", None)
    root = rr.root(name)
    as_static(tower, "Tower", root)
    as_part(sails, "Sails", WM_HUB, root)
    return root


# ---------------------------------------------------------------------------- yeti

YETI_NECK = V((0, -.12, 2.5))
YETI_SHOULDER = V((.74, .05, 2.36))


def yeti_colour(p, n, mname):
    if "Skin" in mname:
        c = lin("3C4659")
        c = mix(c, lin("57647A"), ss(.0, .6, n.z) * .5)
        if "Lip" in mname:
            c = mix(c, lin("2A2F3C"), .6)
        k = 1 + .08 * noise.noise(p * 14.0)
        return tuple(x * k for x in c)
    if "Fur" not in mname:
        return (1, 1, 1)
    c = lin("E4ECF4")
    c = mix(c, lin("B9CADC"), ss(.2, -.7, n.z) * .6)                  # bluer, shadowed under-sides
    c = mix(c, lin("F4F7FA"), ss(.3, .9, n.z) * .5)                    # sunlit tops
    c = mix(c, lin("C9D6E6"), ss(.1, .7, n.y) * .3)                    # the back a little bluer
    k = 1 + .07 * noise.noise(p * 3.0) + .04 * noise.noise(p * 11.0)
    return tuple(x * k for x in c)


def yeti(name):
    """critter_yeti: a 3.3 m friendly-scary yeti: shaggy white-blue fur (baked coat + alpha-MASK fur cards), dark slate face, hands and
    soles, open roaring mouth with teeth, heavy brows, a red knitted scarf. Parts Head (pivot at the neck), Arm_L / Arm_R (long arms with
    big fists, pivot at the shoulder). Static Body (torso, legs, feet, scarf). Origin at the feet."""
    rr.reset_cache()
    rng = random.Random(77)
    fur = src("YetiFur", "deerfur", tile=.16, attr=True, bump=.7, rough_add=.08, contrast=.6, blend=.15)
    skin = src("YetiSkin", None, attr=True, rough=.55, grain=70, bump=.45)
    lips = src("YetiSkinLip", None, attr=True, rough=.4, grain=90, bump=.3)
    objs = {}
    # body: pear-shaped torso, hunched shoulder hump, short thick legs, huge feet
    E = [('E', (0, .05, 1.55), (.72, .58, .62)), ('E', (0, -.08, 2.0), (.7, .55, .45)), ('E', (0, .12, 2.38), (.62, .45, .28)),
         ('E', (0, -.22, 1.35), (.55, .42, .45)), ('E', (0, .0, 2.5), (.36, .34, .22))]
    for sx in (-1, 1):
        E += [('C', (sx * .36, .02, 1.15), (sx * .4, -.02, .45), .3), ('C', (sx * .4, -.02, .45), (sx * .42, -.04, .2), .24),
              ('E', (sx * .43, -.2, .13), (.24, .36, .14)), ('E', (sx * .6, .08, 2.3), (.25, .3, .25))]
    body = mball("YetiBody", E, .03, fur, 1900)
    F = []
    for sx in (-1, 1):
        F += [('E', (sx * .43, -.24, .04), (.22, .32, .05))]                 # dark soles
        for k in range(4):
            F.append(('B', (sx * (.3 + .085 * k), -.52 + .02 * abs(k - 1.5), .08), .065))
    feet = mball("YetiSoles", F, .015, skin, 500)
    objs['Body'] = join([body, feet])
    # head: shaggy skull with a heavy brow, dark face, open roaring mouth
    E = [('E', (0, -.3, 2.78), (.38, .36, .36)), ('E', (0, -.15, 2.6), (.34, .3, .22)), ('E', (0, -.48, 2.95), (.33, .14, .1))]
    for sx in (-1, 1):
        E.append(('E', (sx * .3, -.33, 2.72), (.14, .16, .2)))
    headf = mball("YetiHead", E, .02, fur, 1100)
    S_ = [('E', (0, -.6, 2.8), (.27, .1, .19)), ('E', (0, -.68, 2.84), (.1, .07, .065)), ('E', (0, -.64, 2.67), (.22, .1, .06))]
    for sx in (-1, 1):
        S_ += [('E', (sx * .13, -.61, 2.9), (.12, .07, .055)), ('E', (sx * .17, -.6, 2.62), (.08, .08, .1))]
    face = mball("YetiFaceSkin", S_, .01, skin, 800)
    J = [('E', (0, -.6, 2.43), (.19, .12, .06)), ('E', (0, -.5, 2.42), (.22, .14, .08))]
    jaw = mball("YetiJawSkin", J, .01, lips, 350)
    allo = [objs['Body'], headf, face, jaw]
    arms = {}
    for sx, nm in ((1, "Arm_L"), (-1, "Arm_R")):
        sh = V((sx * YETI_SHOULDER.x, YETI_SHOULDER.y, YETI_SHOULDER.z))
        el = V((sx * .98, -.02, 1.75)); wr = V((sx * 1.02, -.2, 1.12)); fi = V((sx * 1.03, -.26, .86))
        A = [('C', tuple(sh), tuple(el), .27), ('C', tuple(el), tuple(wr), .23), ('E', tuple(sh + V((0, 0, .05))), (.3, .3, .3)),
             ('E', tuple(el.lerp(wr, .4)), (.26, .25, .32))]
        armf = mball("YetiArm" + nm, A, .02, fur, 750)
        Fi = [('E', tuple(fi), (.2, .19, .22))]
        for k in range(4):
            Fi.append(('B', tuple(fi + V((-.12 + .08 * k, -.16, -.06))), .07))         # knuckles
        Fi.append(('E', tuple(fi + V((-sx * .15, -.08, .06))), (.07, .1, .07)))
        fist = mball("YetiFistSkin" + nm, Fi, .01, skin, 500)
        arms[nm] = (armf, fist, sh)
        allo += [armf, fist]
    for o in allo:
        color_attr(o, lambda p, n, mn: yeti_colour(p, n, mn))
    # fur cards (pale blue-white, sparse tips so they read as shaggy hair)
    gf = rs.card_gain("furcard")
    pal = [(card_mat("YetiCard%d" % i, tuple(x * gf for x in lin(hx)), rough=.7), lin(hx)) for i, hx in enumerate(("E4ECF4", "C3D2E2", "F4F7FA"))]
    col = lambda p, n: yeti_colour(p, n, "Fur")
    furry = lambda mn: 1.0 if "Fur" in mn else 0.0
    cards = {}

    def add_cards(key, o, count, size, flow, keep=lambda p: True):
        C = Cards()
        S = sample_surface(o, count, lambda p, n, mn: furry(mn) * (1.0 if p.z > .35 and keep(p) else 0.0), rng)
        palette_cards(C, S, pal, col, flow, size, rng, lift=.35, droop=.5, segs=2, uspan=.33, twist=.4, sink=.15)
        sparse_tips(C.g, .25)
        cards[key] = C.emit("YetiCards" + key)
    down = lambda p, n: (0, .15, -1)
    add_cards('Body', objs['Body'], 255, lambda p, n: (.17, .36), down, keep=lambda p: not (p.z > 2.08 and abs(p.x) < .5 and p.y < .1))
    add_cards('Head', headf, 125, lambda p, n: (.13, .26), lambda p, n: (0, .4, -1) if p.z > 2.85 else (0, .1, -1), keep=lambda p: not (p.y < -.44 and p.z < 2.98 and abs(p.x) < .3))
    for nm, (armf, fist, sh) in arms.items():
        add_cards(nm, armf, 110, lambda p, n: (.15, .32), lambda p, n: (0, .2, -1))
    unwrap(allo)
    rs.bake(allo, "critter_yeti", 1024, ao_dist=.3)
    for o in allo:
        strip_col(o)
    # ---- mouth, teeth, tongue, eyes (after the bake), placed on the face surface by ray casts
    fb = [bvh_of(o) for o in (headf, face, jaw)]

    def front(x, z):
        ys = [h[0].y for h in (b.ray_cast(V((x, -2.0, z)), V((0, 1, 0)), 4.0) for b in fb) if h[0] is not None]
        return min(ys) if ys else -.6
    g = Geo()
    mz = 2.535
    fy = front(0, mz)
    blob(g, (0, fy + .012, mz), (.17, .05, .1), flat("YetiMouth", "3A0C18", rough=.5), subdiv=2, amp=0)
    blob(g, (0, fy - .02, mz - .05), (.1, .05, .035), flat("YetiTongue", "B8475A", rough=.35, coat=.3), subdiv=2, amp=.1, seed=3)
    tooth = flat("YetiTooth", "F3EEE2", rough=.25, coat=.6)
    for k in range(6):
        x = -.125 + .05 * k
        big = k in (0, 5)
        L = .1 if big else .055
        ty = fy - .025 + .05 * (x / .125) ** 2
        lathe(g, [(.0, -L), (.024 if big else .02, -.012), (.027 if big else .022, .0), (.0, .006)], tooth, n=6, c=(x, ty, mz + .075))
        if k not in (2, 3):
            lathe(g, [(.0, -.006), (.024 if big else .019, .0), (.016, L * .7), (.0, L * .8)], tooth, n=6, c=(x * .92, ty, mz - .07))
    ey = flat("YetiEye", "0E1016", rough=.04, coat=1.0)
    for sx in (-1, 1):
        ez = 2.835
        e = V((sx * .135, front(sx * .135, ez) + .004, ez))
        blob(g, e, (.042, .026, .036), ey, subdiv=2, amp=0)
        eye_highlight(g, e + V((-sx * .01, -.025, .013)), .008)
    objs['Head'] = join([headf, face, jaw, g.emit("YetiMouthParts", None)])
    hd = objs['Head']
    for v in hd.data.vertices:                                       # a bigger, more expressive head (scaled about the neck)
        v.co = YETI_NECK + (v.co - YETI_NECK) * 1.2
    # ---- red knitted scarf with white stripes, fringed tail over the chest
    g = Geo()
    red = tex("ScarfKnit", "knit", tint=(.62, .05, .06), tile=.35, nstr=1.3)
    cream = tex("ScarfStripe", "knit", tint=(.85, .8, .7), tile=.35, nstr=1.3)
    bvh = bvh_of(objs['Body'])
    sc = V((0, -.1, 2.27))
    lathe(g, [(.42, -.15), (.5, -.13), (.535, -.06), (.545, 0), (.535, .06), (.5, .13), (.42, .15)], red, n=18, c=sc, scale=(1, .9))
    for dz in (-.065, .055):
        lathe(g, [(.53, dz - .013), (.543, dz), (.53, dz + .013)], cream, n=18, c=sc, scale=(1, .9))
    tail = []
    for k in range(5):
        p = ray_drape(bvh, V((0, -.1, 2.2 - .2 * k)), V((.42, -.9, 0)).normalized(), .045)
        if p is not None:
            tail.append(p)
    if len(tail) > 2:
        sweep(g, tail, [.15] * len(tail), red, sides=8, flat_y=.3)
        end = tail[-1]
        side = (tail[-1] - tail[-2]).cross(V((0, 1, 0))).normalized()
        for f in range(7):
            b = end + side * (f - 3) * .04 + V((0, -.01, -.03))
            sweep(g, [b, b + V((0, -.01, -.12))], [.014, .008], red, sides=4)
    a = math.radians(-62)
    holly(g, sc + V((.56 * math.cos(a), .56 * .9 * math.sin(a), .07)), 3.0, tilt=math.radians(10))
    objs['Body'] = join([objs['Body'], g.emit("YetiScarf", None)])
    if cards.get('Body') is not None:
        strip_col(cards['Body'])
        objs['Body'] = join([objs['Body'], cards['Body']])
    if cards.get('Head') is not None:
        strip_col(cards['Head'])
        objs['Head'] = join([objs['Head'], cards['Head']])
    root = rr.root(name)
    as_static(objs['Body'], "Body", root)
    as_part(objs['Head'], "Head", YETI_NECK, root)
    for nm, (armf, fist, sh) in arms.items():
        parts = [armf, fist]
        if cards.get(nm) is not None:
            strip_col(cards[nm])
            parts.append(cards[nm])
        as_part(join(parts), nm, sh, root)
    return root
