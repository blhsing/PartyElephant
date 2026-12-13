"""Realism pass 3 kit: image-textured materials from textures/real (CC0 photo sets and Blender-rendered cards), a small mesh builder
with real UVs and custom normals, and the shared builders (spruce, snow, candy cane, bulbs, impostor LODs).

Asset scripts that use this kit set TEXTURES = False (the generic box-projection pass of rally_texture.py would replace these materials).
Every material is glTF-safe: image textures -> Principled inputs only. Alpha-tested cards use Math GREATER_THAN 0.5 on the albedo alpha,
which the exporter writes as alphaMode MASK (Godot: alpha scissor, RallyGlb keeps the texture). Emissive bulbs stay flat (twinkle shader).

MODE switches every material at once: 'pbr' (export), 'albedo' and 'normal' (emission-only twins used to render impostor maps).
"""
import os, math, random
import bpy
from mathutils import Vector, Matrix, noise

HERE = os.path.dirname(os.path.abspath(__file__))
TEXREAL = os.path.join(HERE, "textures", "real")
TEXLIB = os.path.join(HERE, "textures", "512")
MODE = 'pbr'
_mats = {}
_imgs = {}


def reset_cache():
    _mats.clear(); _imgs.clear()


def srgb(h):
    h = h.lstrip('#')
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4 for x in c)


def image(path, data=False):
    k = (path, data)
    im = _imgs.get(k)
    if im is None or im.name not in bpy.data.images:
        im = bpy.data.images.load(path, check_existing=True)
        if data:
            im.colorspace_settings.name = 'Non-Color'
        if path.endswith('.png'):
            im.alpha_mode = 'STRAIGHT'
        _imgs[k] = im
    return im


def texpath(name, kind):
    for d in (TEXREAL, TEXLIB):
        for ext in ('.png', '.jpg'):
            p = os.path.join(d, "%s_%s%s" % (name, kind, ext))
            if os.path.exists(p):
                return p
    return None


def _emission_twin(m, nt, col_socket, alpha_socket, ao_min=.68):
    """Replace the BSDF by emission (albedo x AO) or the camera-space normal, for impostor renders."""
    out = nt.nodes['Material Output']
    em = nt.nodes.new('ShaderNodeEmission')
    tr = nt.nodes.new('ShaderNodeBsdfTransparent')
    mix = nt.nodes.new('ShaderNodeMixShader')
    nt.links.new(tr.outputs[0], mix.inputs[1]); nt.links.new(em.outputs[0], mix.inputs[2]); nt.links.new(mix.outputs[0], out.inputs[0])
    if alpha_socket is not None:
        nt.links.new(alpha_socket, mix.inputs[0])
    else:
        mix.inputs[0].default_value = 1.0
    bsdf = nt.nodes.get('Principled BSDF')
    if MODE == 'normal':
        if bsdf is not None and bsdf.inputs['Normal'].is_linked:
            nv = bsdf.inputs['Normal'].links[0].from_socket
        else:
            nv = nt.nodes.new('ShaderNodeNewGeometry').outputs['Normal']
        vt = nt.nodes.new('ShaderNodeVectorTransform'); vt.vector_type = 'NORMAL'; vt.convert_from = 'WORLD'; vt.convert_to = 'CAMERA'
        nt.links.new(nv, vt.inputs[0])
        ma = nt.nodes.new('ShaderNodeVectorMath'); ma.operation = 'MULTIPLY_ADD'
        ma.inputs[1].default_value = (.5, .5, .5); ma.inputs[2].default_value = (.5, .5, .5)
        nt.links.new(vt.outputs[0], ma.inputs[0]); nt.links.new(ma.outputs[0], em.inputs['Color'])
    else:
        ao = nt.nodes.new('ShaderNodeAmbientOcclusion'); ao.inputs['Distance'].default_value = .35; ao.samples = 16
        mr = nt.nodes.new('ShaderNodeMapRange'); mr.inputs['To Min'].default_value = ao_min
        nt.links.new(ao.outputs['AO'], mr.inputs['Value'])
        cc = nt.nodes.new('ShaderNodeCombineColor')
        for i in range(3):
            nt.links.new(mr.outputs[0], cc.inputs[i])
        mul = nt.nodes.new('ShaderNodeMix'); mul.data_type = 'RGBA'; mul.blend_type = 'MULTIPLY'; mul.inputs[0].default_value = 1
        if isinstance(col_socket, tuple):
            mul.inputs[6].default_value = col_socket
        else:
            nt.links.new(col_socket, mul.inputs[6])
        nt.links.new(cc.outputs[0], mul.inputs[7])
        nt.links.new(mul.outputs[2], em.inputs['Color'])
    if bsdf is not None:
        nt.nodes.remove(bsdf)


def tex(name, texset, tint=(1, 1, 1), rough=None, metal=0.0, cutout=False, tile=1.0, nstr=1.0, coat=0.0):
    """Material with the image set <texset>_d/_n/_orm (textures/real first, then the shared 512 library). tint is linear RGB."""
    key = name
    if key in _mats:
        return _mats[key]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes['Principled BSDF']
    m["tile"] = tile
    dp, np_, op = texpath(texset, 'd'), texpath(texset, 'n'), texpath(texset, 'orm')
    uv = nt.nodes.new('ShaderNodeUVMap'); uv.uv_map = "UVMap"
    d = nt.nodes.new('ShaderNodeTexImage'); d.image = image(dp)
    nt.links.new(uv.outputs['UV'], d.inputs['Vector'])
    mix = nt.nodes.new('ShaderNodeMix'); mix.name = mix.label = "TintMix"
    mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'; mix.inputs[0].default_value = 1.0
    mix.inputs[7].default_value = tuple(tint) + (1,)
    nt.links.new(d.outputs['Color'], mix.inputs[6])
    nt.links.new(mix.outputs[2], bsdf.inputs['Base Color'])
    alpha = None
    if cutout:
        gt = nt.nodes.new('ShaderNodeMath'); gt.operation = 'GREATER_THAN'; gt.inputs[1].default_value = .5
        nt.links.new(d.outputs['Alpha'], gt.inputs[0]); nt.links.new(gt.outputs[0], bsdf.inputs['Alpha'])
        alpha = gt.outputs[0]
        m.use_backface_culling = False
        for attr, val in (('blend_method', 'CLIP'), ('surface_render_method', 'DITHERED')):
            try:
                setattr(m, attr, val)
            except Exception:
                pass
    if op and not cutout:
        o = nt.nodes.new('ShaderNodeTexImage'); o.image = image(op, True)
        nt.links.new(uv.outputs['UV'], o.inputs['Vector'])
        sep = nt.nodes.new('ShaderNodeSeparateColor')
        nt.links.new(o.outputs['Color'], sep.inputs['Color'])
        nt.links.new(sep.outputs['Green'], bsdf.inputs['Roughness'])
        nt.links.new(sep.outputs['Blue'], bsdf.inputs['Metallic'])
    else:
        bsdf.inputs['Roughness'].default_value = rough if rough is not None else .85
        bsdf.inputs['Metallic'].default_value = metal
    if coat > 0:
        bsdf.inputs['Coat Weight'].default_value = coat
        bsdf.inputs['Coat Roughness'].default_value = .08
    if np_:
        n = nt.nodes.new('ShaderNodeTexImage'); n.image = image(np_, True)
        nt.links.new(uv.outputs['UV'], n.inputs['Vector'])
        nm = nt.nodes.new('ShaderNodeNormalMap'); nm.uv_map = "UVMap"; nm.inputs['Strength'].default_value = nstr
        nt.links.new(n.outputs['Color'], nm.inputs['Color'])
        nt.links.new(nm.outputs['Normal'], bsdf.inputs['Normal'])
    m.diffuse_color = tuple(tint) + (1,)
    if MODE != 'pbr':
        _emission_twin(m, nt, mix.outputs[2], alpha)
    _mats[key] = m
    return m


def flat(name, hexcol, rough=.5, metal=0.0, emit=0.0, coat=0.0, alpha=1.0):
    if name in _mats:
        return _mats[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes['Principled BSDF']
    c = srgb(hexcol) + (1,)
    b.inputs['Base Color'].default_value = c
    b.inputs['Roughness'].default_value = rough
    b.inputs['Metallic'].default_value = metal
    if coat:
        b.inputs['Coat Weight'].default_value = coat
        b.inputs['Coat Roughness'].default_value = .06
    if emit:
        b.inputs['Emission Color'].default_value = c
        b.inputs['Emission Strength'].default_value = emit
    if alpha < 1:
        b.inputs['Alpha'].default_value = alpha
        try:
            m.surface_render_method = 'BLENDED'
        except Exception:
            m.blend_method = 'BLEND'
    m.diffuse_color = c
    m["tile"] = 1.0
    if MODE != 'pbr':
        col = tuple(min(1, x * (1 + emit)) for x in c[:3]) + (1,)
        _emission_twin(m, m.node_tree, col, None, ao_min=.6 if not emit else 1)
    _mats[name] = m
    return m


# ---------------------------------------------------------------------------- mesh builder

class Geo:
    """Vertices, faces with a material and optional per-corner UVs (otherwise box-projected by the material's tile), optional custom normals."""

    def __init__(self):
        self.v, self.vn, self.f, self.fm, self.fuv, self.fs = [], [], [], [], [], []

    def vert(self, p, n=None):
        self.v.append(tuple(p)); self.vn.append(tuple(n) if n is not None else None)
        return len(self.v) - 1

    def face(self, idx, mat, uvs=None, smooth=True):
        self.f.append(tuple(idx)); self.fm.append(mat); self.fuv.append(uvs); self.fs.append(smooth)

    def extend(self, other):
        off = len(self.v)
        self.v += other.v; self.vn += other.vn
        for f, m, u, s in zip(other.f, other.fm, other.fuv, other.fs):
            self.face([i + off for i in f], m, u, s)

    def transform(self, mat4, start=0):
        rot = mat4.to_3x3()
        for i in range(start, len(self.v)):
            self.v[i] = tuple(mat4 @ Vector(self.v[i]))
            if self.vn[i] is not None:
                self.vn[i] = tuple((rot @ Vector(self.vn[i])).normalized())

    def emit(self, name, parent, loc=(0, 0, 0)):
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.v, [], self.f)
        mats = []
        for m in self.fm:
            if m not in mats:
                mats.append(m)
        for m in mats:
            me.materials.append(m)
        uvl = me.uv_layers.new(name="UVMap")
        for i, poly in enumerate(me.polygons):
            m = self.fm[i]
            poly.material_index = mats.index(m)
            poly.use_smooth = self.fs[i]
            uvs = self.fuv[i]
            if uvs is None:
                tile = float(m.get("tile", 1.0))
                fn = poly.normal
                ax = max(range(3), key=lambda k: abs(fn[k]))
                sg = 1 if fn[ax] >= 0 else -1
                for li in poly.loop_indices:
                    p = me.vertices[me.loops[li].vertex_index].co
                    u, v = ((p.y * -sg, p.z) if ax == 0 else (p.x * sg, p.z) if ax == 1 else (p.x, p.y * sg))
                    uvl.data[li].uv = (u / tile, v / tile)
            else:
                for k, li in enumerate(poly.loop_indices):
                    uvl.data[li].uv = uvs[k]
        me.update()
        if any(n is not None for n in self.vn):
            ns = [self.vn[i] if self.vn[i] is not None else tuple(me.vertices[i].normal) for i in range(len(self.v))]
            me.normals_split_custom_set_from_vertices(ns)
        o = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(o)
        o.parent = parent
        o.location = loc
        return o


def frame(t):
    t = Vector(t).normalized()
    a = Vector((0, 0, 1)) if abs(t.z) < .95 else Vector((1, 0, 0))
    u = t.cross(a).normalized()
    return u, t.cross(u).normalized()


def lathe(g, prof, mat, n=12, c=(0, 0, 0), tile=None, warp=None, cap=False, phase=0.0, scale=(1, 1)):
    """Surface of revolution about Z through c. prof: [(radius, z)] bottom to top. UV u around (seam duplicated), v = arc length."""
    tile = tile or float(mat.get("tile", 1.0))
    c = Vector(c)
    rows = []
    arc = [0.0]
    for i in range(1, len(prof)):
        arc.append(arc[-1] + math.hypot(prof[i][0] - prof[i - 1][0], prof[i][1] - prof[i - 1][1]))
    rmax = max(p[0] for p in prof)
    ucount = max(1, round(2 * math.pi * rmax / tile))
    for i, (r, z) in enumerate(prof):
        row = []
        for j in range(n + 1):
            a = phase + 2 * math.pi * j / n
            d = Vector((math.cos(a) * scale[0], math.sin(a) * scale[1], 0))
            p = c + Vector((d.x * r, d.y * r, z))
            if warp:
                p = Vector(warp(p, d, i, j % n))
            row.append(g.vert(p))
        rows.append(row)
    for i in range(len(prof) - 1):
        for j in range(n):
            a, b, cc, dd = rows[i][j], rows[i][j + 1], rows[i + 1][j + 1], rows[i + 1][j]
            uv = [(ucount * j / n, arc[i] / tile), (ucount * (j + 1) / n, arc[i] / tile), (ucount * (j + 1) / n, arc[i + 1] / tile), (ucount * j / n, arc[i + 1] / tile)]
            g.face((a, b, cc, dd), mat, uv)
    if cap:
        for ri, top in ((0, False), (len(rows) - 1, True)):
            if prof[ri][0] < 1e-4:
                continue
            ring = rows[ri][:n]
            ctr = g.vert(c + Vector((0, 0, prof[ri][1])))
            for j in range(n):
                f = (ring[j], ring[(j + 1) % n], ctr) if top else (ring[(j + 1) % n], ring[j], ctr)
                g.face(f, mat)
    return rows


def sphere_prof(r, rings=8, squash=1.0, z0=0.0, top=1.0, bottom=-1.0):
    out = []
    for i in range(rings + 1):
        a = -math.pi / 2 + math.pi * i / rings
        s = math.sin(a)
        if s < bottom - 1e-6 or s > top + 1e-6:
            continue
        out.append((max(r * math.cos(a), r * .002), z0 + r * s * squash))
    return out


def sweep(g, pts, radii, mat, sides=8, tile=None, cap=True, flat_y=1.0, twist=0.0):
    """Tube along a polyline (parallel transport frames). radii: one per point. UV u around, v along by length."""
    tile = tile or float(mat.get("tile", 1.0))
    pts = [Vector(p) for p in pts]
    tans = []
    for i in range(len(pts)):
        a = pts[max(0, i - 1)]; b = pts[min(len(pts) - 1, i + 1)]
        tans.append((b - a).normalized())
    u, v = frame(tans[0])
    rows = []
    L = [0.0]
    for i in range(1, len(pts)):
        L.append(L[-1] + (pts[i] - pts[i - 1]).length)
    circ = 2 * math.pi * max(radii)
    uc = max(1, round(circ / tile))
    for i, p in enumerate(pts):
        if i > 0:
            # parallel transport
            t0, t1 = tans[i - 1], tans[i]
            ax = t0.cross(t1)
            if ax.length > 1e-6:
                ang = t0.angle(t1)
                R = Matrix.Rotation(ang, 3, ax.normalized())
                u = (R @ u).normalized(); v = (R @ v).normalized()
        row = []
        for j in range(sides + 1):
            a = 2 * math.pi * j / sides + twist * i
            d = u * math.cos(a) + v * math.sin(a) * flat_y
            row.append(g.vert(p + d * radii[i]))
        rows.append(row)
    for i in range(len(pts) - 1):
        for j in range(sides):
            uv = [(uc * j / sides, L[i] / tile), (uc * (j + 1) / sides, L[i] / tile), (uc * (j + 1) / sides, L[i + 1] / tile), (uc * j / sides, L[i + 1] / tile)]
            g.face((rows[i][j], rows[i][j + 1], rows[i + 1][j + 1], rows[i + 1][j]), mat, uv)
    if cap:
        for ri, end in ((0, False), (len(rows) - 1, True)):
            if radii[ri] < 1e-4:
                continue
            c = g.vert(pts[ri])
            ring = rows[ri][:sides]
            for j in range(sides):
                f = (ring[j], ring[(j + 1) % sides], c) if end else (ring[(j + 1) % sides], ring[j], c)
                g.face(f, mat)
    return rows


def blob(g, c, radii, mat, subdiv=2, amp=.12, freq=2.2, seed=0, flatten_below=None, smooth=True):
    """Lumpy ellipsoid from an icosphere: noise along the normal (amp relative to the radius)."""
    import bmesh
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    c = Vector(c)
    off = Vector((seed * 7.31, seed * 3.17, seed * 5.53))
    base = len(g.v)
    idx = {}
    for vtx in bm.verts:
        d = vtx.co.normalized()
        k = 1 + amp * noise.fractal(d * freq + off, .5, 2.0, 3)
        p = Vector((d.x * radii[0] * k, d.y * radii[1] * k, d.z * radii[2] * k))
        if flatten_below is not None and p.z < flatten_below:
            p.z = flatten_below + (p.z - flatten_below) * .15
        idx[vtx.index] = g.vert(c + p)
    for f in bm.faces:
        g.face([idx[v.index] for v in f.verts], mat, None, smooth)
    bm.free()
    return base


def icos(g, c, r, mat, subdiv=0):
    import bmesh
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=r)
    idx = {v.index: g.vert(Vector(c) + v.co) for v in bm.verts}
    for f in bm.faces:
        g.face([idx[v.index] for v in f.verts], mat, None, True)
    bm.free()


def root(name):
    o = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(o)
    return o


# ---------------------------------------------------------------------------- materials used across assets

def needles(snow=False, shade=1.0):
    tint = (shade, shade, shade)
    return tex("NeedlesSnow" if snow else ("Needles" if shade == 1.0 else "NeedlesDeep"), "spruce_card_snow" if snow else "spruce_card",
               tint=tint, rough=.82, cutout=True, nstr=1.0)


def powder():
    return tex("Powder", "powder", tint=(.86, .9, .96), tile=.9, nstr=1.4)


def snowpack():
    return tex("SnowPack", "snowpack", tint=(.95, .97, 1.0), tile=1.3, nstr=1.2)


def bark():
    return tex("BarkFir", "bark_fir", tint=(.9, .85, .8), tile=.9)


# ---------------------------------------------------------------------------- spruce

def branch_card(g, base, az, length, pitch, droop, width, mat, rng, lift=.12, centre=None):
    """One drooping branch card: 5 stations x 3 (left edge, raised spine, right edge). Normals lean outward from the tree axis (soft volume)."""
    ca, sa = math.cos(az), math.sin(az)
    out = Vector((ca, sa, 0)); side = Vector((-sa, ca, 0))
    centre = Vector(centre if centre is not None else (0, 0, base[2]))
    rows = []
    for i in range(5):
        t = i / 4
        h = t * length * math.cos(pitch)
        z = max(.04 + .02 * t, base[2] + t * length * math.sin(pitch) - droop * length * t * t + droop * .35 * length * t ** 3)
        spine = Vector((base[0], base[1], 0)) + out * h + Vector((0, 0, z))
        w = width * (.75 + .25 * math.sin(math.pi * min(1, t * 1.4)))
        row = []
        for s in (-1, 0, 1):
            p = spine + side * (s * w * .5) + Vector((0, 0, lift * w * (0 if s == 0 else -1) + (rng.uniform(-.02, .02) * w if s else 0)))
            rad = (p - Vector((centre.x, centre.y, p.z)))
            rad = rad.normalized() if rad.length > 1e-4 else out
            n = (rad * .62 + Vector((0, 0, .78))).normalized()
            row.append(g.vert(p, n))
        rows.append(row)
    for i in range(4):
        u0, u1 = i / 4, (i + 1) / 4
        for k in range(2):
            v0, v1 = k * .5, (k + 1) * .5
            g.face((rows[i][k], rows[i + 1][k], rows[i + 1][k + 1], rows[i][k + 1]), mat, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)])
    return [r[1] for r in rows]


def snow_pillow(g, spine_idx, g_v, width, height, mat, rng, t0=.12, t1=.72):
    """Puffy powder lying along a branch spine: a lumpy half-round loaf from t0 to t1, feathered ends."""
    sp = [Vector(g_v[i]) for i in spine_idx]

    def at(t):
        x = t * 4
        i = min(3, int(x)); f = x - i
        return sp[i].lerp(sp[i + 1], f)
    n_st = 6
    pts = [at(t0 + (t1 - t0) * k / (n_st - 1)) for k in range(n_st)]
    rows = []
    seed = rng.uniform(0, 100)
    for k, p in enumerate(pts):
        tt = k / (n_st - 1)
        env = math.sin(math.pi * (.08 + .84 * tt)) ** .6
        fwd = (pts[min(n_st - 1, k + 1)] - pts[max(0, k - 1)]).normalized()
        side = fwd.cross(Vector((0, 0, 1))).normalized()
        row = []
        for j in range(6):
            a = math.pi * j / 5
            lump = 1 + .45 * noise.noise(Vector((k * 1.3, j * 1.1, seed)))
            q = p + side * math.cos(a) * width * .5 * env * lump + Vector((0, 0, (math.sin(a) ** .7) * height * env * lump - .015))
            row.append(g.vert(q))
        rows.append(row)
    for k in range(n_st - 1):
        for j in range(5):
            g.face((rows[k][j], rows[k + 1][j], rows[k + 1][j + 1], rows[k][j + 1]), mat)


def spruce(parent, H=8.0, R=2.2, seed=1, slim=1.0, snow=.55, whorl_gap=.48, per=(5, 7), lit=False, deco=None, inner=True,
           trunk_r=None, pillows=True, top_cards=True):
    """A snowy spruce: bark trunk, whorls of drooping branch cards (snowy cards on the upper faces), a sparse darker inner layer,
    puffy powder pillows on some branches, a crossed-card leader. Returns the Geo (already emitted as objects under parent)."""
    rng = random.Random(seed)
    g = Geo()
    nd, ns, ndeep = needles(False), needles(True), needles(False, .62)
    pw = powder()
    hb = H * .06
    R *= slim

    def rad(h):
        x = max(0.0, (h - hb) / (H - hb))
        return R * (1 - x) ** .92 * (1 + .06 * math.sin(h * 2.3 + seed)) + .05

    # trunk
    tr = trunk_r or max(.05, H * .018)
    prof = [(tr * 1.7, -.05), (tr * 1.25, .12), (tr, .45), (tr * .8, H * .35), (tr * .45, H * .7), (tr * .12, H * .93)]
    lathe(g, prof, bark(), n=8, warp=lambda p, d, i, j: p + d * (.012 * noise.noise(p * 6)))
    # whorls
    h = hb + rng.uniform(0, whorl_gap * .5)
    k = 0
    spines = []
    while h < H * .9:
        r = rad(h)
        x = (h - hb) / (H - hb)
        cnt = max(3, round(rng.randint(*per) * (1 - .35 * x)))
        az0 = k * 2.39996 + rng.uniform(-.3, .3)
        for b in range(cnt):
            az = az0 + 2 * math.pi * b / cnt + rng.uniform(-.25, .25)
            L = r * rng.uniform(.88, 1.12)
            pitch = math.radians(rng.uniform(-18, 6) + 14 * x)
            droop = rng.uniform(.10, .22) * (1 - .4 * x)
            w = max(.24, L * .62)
            snowy = rng.random() < snow * (.55 + .6 * x)
            st = (math.cos(az) * tr * .5, math.sin(az) * tr * .5, h)
            sp = branch_card(g, st, az, L, pitch, droop, w, ns if snowy else nd, rng)
            if pillows and snowy and rng.random() < .72 and L > .3:
                spines.append((sp, w, L))
            # a second, shorter card under the first fills the branch (crossed slightly in yaw)
            if L > .5:
                branch_card(g, (st[0], st[1], h - .06 * L), az + rng.uniform(-.35, .35), L * rng.uniform(.68, .82), pitch - math.radians(10),
                            droop * 1.2, w * .9, nd, rng, lift=.18)
        if inner and r > .25:
            # the sparse darker inner layer between whorls (no solid core: cards with gaps)
            hi = h + whorl_gap * .5
            for b in range(max(2, cnt - 2)):
                az = az0 + math.pi / cnt + 2 * math.pi * b / max(2, cnt - 2)
                L = rad(hi) * .62
                branch_card(g, (0, 0, hi), az, L, math.radians(rng.uniform(-30, -12)), .15, max(.2, L * .55), ndeep, rng, lift=.2)
        h += whorl_gap * rng.uniform(.82, 1.18) * (1 - .25 * x)
        k += 1
    # leader: crossed vertical cards at the top
    if top_cards:
        top0 = H * .86
        Ltop = H - top0 + .05
        for a in (0, math.pi / 2):
            ca, sa = math.cos(a), math.sin(a)
            w = Ltop * .45
            vs = [g.vert((ca * -w / 2, sa * -w / 2, top0)), g.vert((ca * w / 2, sa * w / 2, top0)),
                  g.vert((ca * w / 2 * .6, sa * w / 2 * .6, top0 + Ltop)), g.vert((ca * -w / 2 * .6, sa * -w / 2 * .6, top0 + Ltop))]
            g.face(vs, nd, [(0, 0), (0, 1), (1, 1), (1, 0)])
        # a little cap of powder below the leader
        blob(g, (0, 0, top0 - .02), (rad(top0) * .7, rad(top0) * .7, .07 * H / 8), pw, subdiv=1, amp=.25, seed=seed)
    gv = g.v
    for sp, w, L in spines:
        snow_pillow(g, sp, gv, w * .3, w * .3 * rng.uniform(.38, .55), pw, rng, t0=rng.uniform(.08, .2), t1=rng.uniform(.5, .72))
    obj = g.emit("Spruce", parent)
    if lit or deco:
        decorate(parent, H, rad, hb, seed, lit, deco)
    return obj


BULB_COLS = ["FFE2A8", "FF4B5C", "FFC93C", "46E08A", "5CC8FF", "FF8AC2"]


def decorate(parent, H, rad, hb, seed, lit=True, deco=None):
    """Fairy lights on a spiral and glossy baubles hung on the outer branches."""
    rng = random.Random(seed * 3 + 1)
    g = Geo()
    if lit:
        turns = 4.5 if H > 6 else 3.5
        nb = int(56 * H / 8) + 14
        for i in range(nb):
            t = i / nb
            h = hb + (H * .86 - hb) * t
            a = t * turns * 2 * math.pi
            r = rad(h) * .9 + .05
            col = BULB_COLS[i % len(BULB_COLS)] if (deco or {}).get('multi', True) else "FFD9A0"
            icos(g, (math.cos(a) * r, math.sin(a) * r, h - .05), .045 * max(1, H / 8) ** .5, flat("Bulb_" + col, col, rough=.3, emit=4.0))
    nbau = (deco or {}).get('baubles', 10 if lit else 0)
    cols = (deco or {}).get('colours', ["B3121E", "D4A62A", "C9CED6", "B3121E", "1F5FA8"])
    for i in range(nbau):
        h = hb + .4 + (H * .78 - hb - .4) * rng.random()
        a = rng.uniform(0, 2 * math.pi)
        r = rad(h) * .82
        c = (math.cos(a) * r, math.sin(a) * r, h - .12)
        col = cols[i % len(cols)]
        rr = (deco or {}).get('bauble_r', .09) * max(1, H / 8) ** .5
        lathe(g, sphere_prof(rr, 6), flat("Bauble_" + col, col, rough=.16, metal=.85, coat=.6), n=8, c=c)
        lathe(g, [(rr * .3, rr * .9), (rr * .32, rr * 1.2), (0.002, rr * 1.25)], flat("Cap_Gold", "C9A13A", rough=.3, metal=1), n=6, c=c)
    if g.v:
        g.emit("Lights", parent)


# ---------------------------------------------------------------------------- impostor LODs

def render_impostor(name, build_fn, size, res=(512, 1024)):
    """Builds the near model twice (albedo and normal emission twins) and renders it orthographically from the front (-Y),
    transparent film, into textures/real/<name>_d.png and _n.jpg. Returns nothing; the caller builds the crossed planes."""
    import numpy as np
    import sys
    sys.path.append(r"C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs")
    from PIL import Image
    global MODE
    w, h = size
    shots = {}
    for mode in ('albedo', 'normal'):
        for o in list(bpy.data.objects):
            bpy.data.objects.remove(o, do_unlink=True)
        for m in list(bpy.data.materials):
            bpy.data.materials.remove(m)
        reset_cache()
        MODE = mode
        r = root("imp")
        build_fn(r)
        sc = bpy.context.scene
        sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 32 if mode == 'albedo' else 8
        sc.cycles.use_denoising = False; sc.cycles.transparent_max_bounces = 128; sc.cycles.max_bounces = 128
        sc.render.film_transparent = True
        sc.render.resolution_x, sc.render.resolution_y = res
        sc.render.image_settings.file_format = 'PNG'; sc.render.image_settings.color_mode = 'RGBA'
        sc.view_settings.view_transform = 'Raw' if mode == 'normal' else 'Standard'
        sc.view_settings.look = 'None'
        if sc.world is None:
            sc.world = bpy.data.worlds.new("W")
        sc.world.color = (1, 1, 1)
        S = max(h, w * res[1] / res[0])
        cd = bpy.data.cameras.new("impcam"); cd.type = 'ORTHO'; cd.ortho_scale = S
        cam = bpy.data.objects.new("impcam", cd); bpy.context.scene.collection.objects.link(cam)
        cam.location = (0, -50, S / 2); cam.rotation_euler = (math.pi / 2, 0, 0)
        cd.clip_end = 200
        sc.camera = cam
        p = os.path.join(TEXREAL, "_imp_%s_%s.png" % (name, mode))
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        shots[mode] = np.asarray(Image.open(p).convert("RGBA"), dtype=np.float32) / 255
        os.remove(p)
    MODE = 'pbr'
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for m in list(bpy.data.materials):
        bpy.data.materials.remove(m)
    reset_cache()
    a = shots['albedo'][..., 3]
    rgb = np.clip(shots['albedo'][..., :3] / np.maximum(a[..., None], 1e-3), 0, 1)
    nrm = np.clip(shots['normal'][..., :3] / np.maximum(shots['normal'][..., 3:4], 1e-3), 0, 1)
    nv = nrm * 2 - 1
    nv[..., 2] += .9                     # lean the impostor normals toward the viewer: soft volume instead of 'all up'
    nv /= np.linalg.norm(nv, axis=-1, keepdims=True) + 1e-6
    nrm = nv * .5 + .5
    sys.path.insert(0, os.path.join(HERE, "textures"))
    rgb = _dilate(rgb, a); nrm = _dilate(nrm, shots['normal'][..., 3])
    Image.fromarray((np.concatenate([rgb, a[..., None]], -1) * 255 + .5).astype(np.uint8)).save(os.path.join(TEXREAL, name + "_d.png"))
    Image.fromarray((nrm * 255 + .5).astype(np.uint8)).convert("RGB").save(os.path.join(TEXREAL, name + "_n.jpg"), quality=92)


def _box(a, r):
    import numpy as np
    p = np.pad(a, r + 1, mode='edge')
    c = np.cumsum(np.cumsum(p, 0), 1)
    k = 2 * r + 1
    h, w = a.shape
    return (c[k:k + h, k:k + w] - c[0:h, k:k + w] - c[k:k + h, 0:w] + c[0:h, 0:w]) / (k * k)


def _dilate(rgb, alpha, passes=7):
    import numpy as np
    w = (alpha > .02).astype(np.float32)
    out = rgb.copy(); filled = w.copy()
    c = rgb * w[..., None]
    for k in range(passes):
        r = 2 ** k
        cb = np.stack([_box(c[..., j], r) for j in range(3)], -1); wb = _box(w, r)
        m = (filled < .5) & (wb > 1e-4)
        out[m] = cb[m] / wb[m][..., None]
        filled = np.maximum(filled, m.astype(np.float32))
    return out


def impostor_planes(parent, name, size, planes=3, tint=(1, 1, 1)):
    """Crossed vertical planes carrying the impostor (12 vertices for 3 planes), origin on the ground centre."""
    S = max(size[1], size[0] * 2)
    w, h = S / 2, S
    g = Geo()
    m = tex("Imp_" + name, name, tint=tint, rough=.85, cutout=True)
    for i in range(planes):
        a = math.pi * i / planes
        ca, sa = math.cos(a), math.sin(a)
        n = (sa, -ca, 0)
        vs = [g.vert((-ca * w / 2, -sa * w / 2, 0), n), g.vert((ca * w / 2, sa * w / 2, 0), n),
              g.vert((ca * w / 2, sa * w / 2, h), n), g.vert((-ca * w / 2, -sa * w / 2, h), n)]
        g.face(vs, m, [(0, 0), (1, 0), (1, 1), (0, 1)], smooth=True)
    return g.emit("Impostor", parent)


# ---------------------------------------------------------------------------- the fir set (wk_fir_*): sizes match the old set

FIRS = {  # name: (H, R, seed, slim, whorl_gap, per, lit, snow)
    "large_b": (8.0, 1.85, 21, 1.0, .42, (7, 8), False, .78),
    "large_c": (8.0, 2.4, 22, 1.0, .42, (7, 9), False, .72),
    "large_lit": (8.0, 2.4, 23, 1.0, .42, (7, 9), True, .5),
    "medium_b": (4.5, 1.1, 31, 1.0, .3, (7, 9), False, .78),
    "medium_c": (4.5, 1.5, 32, 1.0, .3, (8, 9), False, .72),
    "medium_lit": (4.5, 1.45, 33, 1.0, .3, (8, 9), True, .5),
    "small_b": (2.5, .65, 41, 1.0, .2, (6, 8), False, .78),
    "small_c": (2.5, .85, 42, 1.0, .2, (7, 8), False, .72),
}


def fir(key, parent):
    H, R, seed, slim, gap, per, lit, snow = FIRS[key]
    spruce(parent, H=H, R=R, seed=seed, slim=slim, snow=snow, whorl_gap=gap, per=per, lit=lit, inner=True, trunk_r=max(.035, H * .016))


def fir_lod(size, asset):
    key = size + "_c"
    H, R = FIRS[key][0], FIRS[key][1]
    dims = (2 * R * 1.08 + .2, H + .15)
    render_impostor("imp_fir_" + size, lambda r: fir(key, r), dims)
    impostor_planes(root(asset), "imp_fir_" + size, dims)
