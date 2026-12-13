"""Flying Santa sleigh team for the skies over Jingle Rally and the Jingle Pop arena (realism pass 4: sculpted and baked).

Santa (red velvet suit, fluffy white fur trim, a full wavy beard and moustache, rosy skin, black leather belt with a gold-leaf buckle,
leather boots and gloves, a burlap sack of wrapped presents) in a carved sleigh of lacquered red wood with gold-leaf scrolls, tufted
velvet upholstery and gilded runners, pulled by nine reindeer (four harnessed pairs and red-nosed Rudolph) on a leather gangline with
stitched harness straps, brass buckles and sleigh bells.

The organic forms are sculpted, not tubed: every reindeer part (torso, neck and head, upper legs, shins) and Santa's body are metaball
anatomy (ribcage, barrel, rump, withers, shoulder and haunch muscle, forearm and gaskin, knee, hock, fetlock, skull, muzzle, jaw; belly,
chest, shoulders, thighs, beard locks, cheeks...), polygonised, decimated and smooth shaded. Their textures are baked with Cycles into
one atlas per figure (smart UV): the reindeer coat from the Blender-hair fur swatch (textures/real/deerfur) tinted by body zone (dark
back, warm flanks, cream belly, white rump and tail, pale chest ruff, dark legs with pale socks, grey-brown face, dark muzzle), bone
antlers darkening to the base, glossy hooves and eyes; Santa from the velvet, fur-trim and beard swatches, leather and skin. Albedo x
baked AO, tangent normal (hair bump) and roughness -> textures/real/santa_deer*, santa_body* (the LOD bakes its own 512 atlases).

Animated in Blender as one glTF animation 'fly_loop' (0.8 s, seamless): gallop of every reindeer (upper and lower legs, body bob, head
bob, each pair a little out of phase) and Santa waving. Root motion is zero: the team flies in place around the origin, which is the centre
of the sleigh's floor; the game moves the root along its sky path. Forward = Blender -Y (glTF +Z). 'Trail' (empty) sits behind the sleigh
for the sparkle trail. The far LOD (sky_santa_sleigh_lod) has the same part names and animation with lighter meshes.
"""
import math, random
import bpy
import numpy as np
from mathutils import Vector, Matrix, Euler, noise
import rally_real as rr
from rally_real import Geo, lathe, sweep, blob, icos, sphere_prof, flat, tex

FPS = 25
FRAMES = 20                      # one loop = 20 frames = 0.8 s
W = 2 * math.pi / FRAMES
K = math.sqrt(1 - (0.6 / 2.0) ** (1 / 3))      # metaball surface radius / element radius (threshold .6, stiffness 2)


def lin(h):
    return rr.srgb(h)


def ss(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def mix(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def link(o):
    bpy.context.scene.collection.objects.link(o)
    return o


def empty(name, parent, loc):
    o = link(bpy.data.objects.new(name, None))
    o.parent = parent
    o.location = loc
    return o


def select(objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]


# ---------------------------------------------------------------------------- sculpting: metaballs -> mesh

_mbn = [0]


def mball(name, elems, res, mat, tris):
    """Polygonise metaball anatomy into a smooth-shaded mesh object of about `tris` triangles. elems:
    ('E', centre, (rx, ry, rz)[, euler]) ellipsoid with those surface semi-axes; ('C', a, b, r) capsule; ('B', c, r) ball."""
    _mbn[0] += 1
    mb = bpy.data.metaballs.new("mb%03d" % _mbn[0])
    mb.resolution = mb.render_resolution = res
    mb.threshold = .6
    for e in elems:
        if e[0] == 'C':
            a, b, r = Vector(e[1]), Vector(e[2]), e[3]
            el = mb.elements.new(type='CAPSULE')
            el.co = (a + b) / 2
            el.radius = r / K
            el.size_x = max((b - a).length / 2, 1e-3)
            el.rotation = Vector((1, 0, 0)).rotation_difference((b - a).normalized())
        elif e[0] == 'E':
            el = mb.elements.new(type='ELLIPSOID')
            el.co = e[1]
            el.radius = 1 / K
            el.size_x, el.size_y, el.size_z = e[2]
            if len(e) > 3:
                el.rotation = Euler(e[3]).to_quaternion()
        else:
            el = mb.elements.new(type='BALL')
            el.co = e[1]
            el.radius = e[2] / K
        el.stiffness = 2.0
    ob = link(bpy.data.objects.new("mbo%03d" % _mbn[0], mb))
    dg = bpy.context.evaluated_depsgraph_get()
    dg.update()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    bpy.data.objects.remove(ob)
    bpy.data.metaballs.remove(mb)
    me.name = name
    o = link(bpy.data.objects.new(name, me))
    me.materials.append(mat)
    decimate(o, tris)
    for p in o.data.polygons:
        p.use_smooth = True
    return o


def apply_mods(o):
    dg = bpy.context.evaluated_depsgraph_get()
    dg.update()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    old = o.data
    o.modifiers.clear()
    o.data = me
    bpy.data.meshes.remove(old)


def decimate(o, tris):
    n = sum(len(p.vertices) - 2 for p in o.data.polygons)
    if n > tris:
        m = o.modifiers.new("dec", 'DECIMATE')
        m.ratio = tris / n
        m.use_collapse_triangulate = True
        apply_mods(o)


def geo_obj(g, name):
    return g.emit(name, None)


def join(objs):
    objs = [o for o in objs if o is not None]
    if len(objs) > 1:
        with bpy.context.temp_override(active_object=objs[0], selected_editable_objects=objs, selected_objects=objs):
            bpy.ops.object.join()
    return objs[0]


# ---------------------------------------------------------------------------- bake sources and the atlas bake

_gain = {}


def tex_gain(texset):
    """1 / mean linear luminance of a swatch, so a zone tint is the average colour of the baked coat."""
    if texset not in _gain:
        im = rr.image(rr.texpath(texset, 'd'))
        px = np.empty(len(im.pixels), dtype=np.float32)
        im.pixels.foreach_get(px)
        rgb = px.reshape(-1, 4)[:, :3]
        lin_ = np.where(rgb <= .04045, rgb / 12.92, ((rgb + .055) / 1.055) ** 2.4)
        _gain[texset] = 1.0 / max(float(lin_.mean()), .02)
    return _gain[texset]


def src(name, texset=None, tile=.1, tint=(1, 1, 1), attr=False, rough=.6, bump=.4, grain=0.0, rough_add=0.0, contrast=1.0, blend=.35):
    """A bake-source material: the swatch box-projected in object space (no seams on the smart-UV islands), multiplied by the tint or by
    the zone colour attribute 'Col'; height bump from the swatch luminance (or procedural grain) for the baked tangent normal."""
    m = bpy.data.materials.new("src_" + name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    L = nt.links
    col = None
    height = None
    if texset and rr.texpath(texset, 'd'):
        tc = nt.nodes.new('ShaderNodeTexCoord')
        mp = nt.nodes.new('ShaderNodeMapping')
        mp.inputs['Scale'].default_value = (1 / tile, 1 / tile, 1 / tile)
        L.new(tc.outputs['Object'], mp.inputs['Vector'])
        d = nt.nodes.new('ShaderNodeTexImage')
        d.image = rr.image(rr.texpath(texset, 'd'))
        d.projection = 'BOX'
        d.projection_blend = blend
        L.new(mp.outputs[0], d.inputs['Vector'])
        gn = nt.nodes.new('ShaderNodeVectorMath'); gn.operation = 'SCALE'
        gn.inputs['Scale'].default_value = tex_gain(texset)
        L.new(d.outputs['Color'], gn.inputs[0])
        col = gn.outputs[0]
        if contrast < 1:
            # flatten the swatch toward its mean (fine strands crossing on the box-projection blends read as a weave)
            mx = nt.nodes.new('ShaderNodeMix'); mx.data_type = 'RGBA'
            mx.inputs[0].default_value = 1 - contrast
            mx.inputs[7].default_value = (1, 1, 1, 1)
            L.new(gn.outputs[0], mx.inputs[6])
            col = mx.outputs[2]
        bw = nt.nodes.new('ShaderNodeRGBToBW')
        L.new(d.outputs['Color'], bw.inputs[0])
        height = bw.outputs[0]
        op = rr.texpath(texset, 'orm')
        if op:
            o = nt.nodes.new('ShaderNodeTexImage')
            o.image = rr.image(op, True)
            o.projection = 'BOX'; o.projection_blend = blend
            L.new(mp.outputs[0], o.inputs['Vector'])
            sp = nt.nodes.new('ShaderNodeSeparateColor')
            L.new(o.outputs['Color'], sp.inputs['Color'])
            ad = nt.nodes.new('ShaderNodeMath'); ad.operation = 'ADD'; ad.use_clamp = True
            ad.inputs[1].default_value = rough_add
            L.new(sp.outputs['Green'], ad.inputs[0])
            L.new(ad.outputs[0], b.inputs['Roughness'])
        else:
            b.inputs['Roughness'].default_value = rough
    else:
        b.inputs['Roughness'].default_value = rough
    if grain > 0:
        tc = nt.nodes.new('ShaderNodeTexCoord')
        nz = nt.nodes.new('ShaderNodeTexNoise')
        nz.inputs['Scale'].default_value = grain
        nz.inputs['Detail'].default_value = 8
        L.new(tc.outputs['Object'], nz.inputs['Vector'])
        height = nz.outputs['Fac']
        if col is None:
            mr = nt.nodes.new('ShaderNodeMapRange')
            mr.inputs['To Min'].default_value = .82; mr.inputs['To Max'].default_value = 1.12
            L.new(nz.outputs['Fac'], mr.inputs['Value'])
            cc = nt.nodes.new('ShaderNodeCombineColor')
            for i in range(3):
                L.new(mr.outputs[0], cc.inputs[i])
            col = cc.outputs[0]
    tin = nt.nodes.new('ShaderNodeVectorMath'); tin.operation = 'MULTIPLY'
    if attr:
        ca = nt.nodes.new('ShaderNodeVertexColor'); ca.layer_name = "Col"
        L.new(ca.outputs['Color'], tin.inputs[1])
    else:
        tin.inputs[1].default_value = tuple(tint)
    if col is not None:
        L.new(col, tin.inputs[0])
    else:
        tin.inputs[0].default_value = (1, 1, 1)
    L.new(tin.outputs[0], b.inputs['Base Color'])
    if height is not None and bump > 0:
        bp = nt.nodes.new('ShaderNodeBump')
        bp.inputs['Strength'].default_value = bump
        bp.inputs['Distance'].default_value = .004
        L.new(height, bp.inputs['Height'])
        L.new(bp.outputs['Normal'], b.inputs['Normal'])
    return m


def unwrap(objs):
    for o in objs:
        if not o.data.uv_layers:
            o.data.uv_layers.new(name="UVMap")
    select(objs)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(58), island_margin=.004, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode='OBJECT')


def _save(img_name, arr, path, size):
    im = bpy.data.images.new(img_name, size, size, alpha=False)
    im.pixels.foreach_set(np.concatenate([arr, np.ones(arr.shape[:2] + (1,), np.float32)], axis=2).astype(np.float32).ravel())
    im.filepath_raw = path
    im.file_format = 'JPEG'
    try:
        im.save(filepath=path, quality=92)
    except TypeError:
        im.save()
    bpy.data.images.remove(im)


def bake(objs, name, size, ao_dist=.25):
    """Bake the source materials of objs (sharing one smart-UV layout) into textures/real/<name>_{d,n,orm}.jpg and swap in that material."""
    import os
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    if sc.world is None:
        sc.world = bpy.data.worlds.new("BakeWorld")
    sc.world.light_settings.distance = ao_dist
    sc.render.bake.margin = max(4, size // 128)
    sc.render.bake.margin_type = 'EXTEND'
    mats = []
    for o in objs:
        for s in o.material_slots:
            if s.material and s.material not in mats:
                mats.append(s.material)
    nodes = {}
    for m in mats:
        n = m.node_tree.nodes.new('ShaderNodeTexImage')
        nodes[m] = n
    out = {}
    select(objs)
    for kind, btype, samples, extra in (('d', 'DIFFUSE', 8, dict(pass_filter={'COLOR'})), ('n', 'NORMAL', 4, {}),
                                        ('r', 'ROUGHNESS', 1, {}), ('ao', 'AO', 32, {})):
        im = bpy.data.images.new("bake_%s_%s" % (name, kind), size, size, alpha=False)
        im.colorspace_settings.name = 'sRGB' if kind == 'd' else 'Non-Color'
        for m, n in nodes.items():
            n.image = im
            m.node_tree.nodes.active = n
        sc.cycles.samples = samples
        bpy.ops.object.bake(type=btype, margin=sc.render.bake.margin, use_clear=True, **extra)
        px = np.empty(size * size * 4, dtype=np.float32)
        im.pixels.foreach_get(px)
        out[kind] = px.reshape(size, size, 4)[..., :3].copy()
        bpy.data.images.remove(im)
    ao = out['ao'].mean(axis=2, keepdims=True)
    d = np.clip(out['d'] * (.5 + .5 * ao ** .8), 0, 1)
    orm = np.concatenate([ao, out['r'][..., :1], np.zeros_like(ao)], axis=2)
    for kind, arr in (('d', d), ('n', out['n']), ('orm', orm)):
        _save("%s_%s" % (name, kind), arr, os.path.join(rr.TEXREAL, "%s_%s.jpg" % (name, kind)), size)
    for m in mats:
        bpy.data.materials.remove(m)
    rr._imgs.clear()
    final = tex(name, name, rough=None, nstr=1.0)
    for o in objs:
        o.data.materials.clear()
        o.data.materials.append(final)
        for p in o.data.polygons:
            p.material_index = 0
    return final


def color_attr(o, fn):
    """Per-vertex colour attribute 'Col' from fn(position, normal, material name) (object space = figure space while baking)."""
    me = o.data
    ca = me.color_attributes.get("Col") or me.color_attributes.new("Col", 'FLOAT_COLOR', 'POINT')
    names = [m.name if m else "" for m in me.materials]
    vm = [""] * len(me.vertices)
    for p in me.polygons:
        for v in p.vertices:
            vm[v] = names[p.material_index]
    for i, v in enumerate(me.vertices):
        c = fn(Vector(v.co), Vector(v.normal), vm[i])
        ca.data[i].color = (c[0], c[1], c[2], 1.0)


# ---------------------------------------------------------------------------- hair cards (alpha-tested strand strips over the baked skin)

_cgain = {}


def card_gain(texset):
    """1 / alpha-weighted mean linear luminance of a hair-card albedo, so a card's vertex colour is the coat colour it shows."""
    if texset not in _cgain:
        im = rr.image(rr.texpath(texset, 'd'))
        px = np.empty(len(im.pixels), dtype=np.float32)
        im.pixels.foreach_get(px)
        px = px.reshape(-1, 4)
        a = px[:, 3]
        rgb = px[:, :3]
        lin_ = np.where(rgb <= .04045, rgb / 12.92, ((rgb + .055) / 1.055) ** 2.4).mean(axis=1)
        _cgain[texset] = 1.0 / max(float((lin_ * a).sum() / max(a.sum(), 1)), .05)
    return _cgain[texset]


def card_mat(name, texset, rough=.6):
    """Alpha-tested (MASK) two-sided hair-card material: the strand texture x the per-card vertex colour 'Col' (glTF COLOR_0)."""
    m = tex(name, texset, rough=rough, cutout=True, nstr=1.0)
    nt = m.node_tree
    if "CardCol" not in nt.nodes:
        ca = nt.nodes.new('ShaderNodeVertexColor')
        ca.name = "CardCol"
        ca.layer_name = "Col"
        nt.links.new(ca.outputs['Color'], nt.nodes['TintMix'].inputs[7])
        for n in nt.nodes:
            if n.type == 'MATH' and n.operation == 'GREATER_THAN':
                n.inputs[1].default_value = .3          # keep the thin strand tips
        m.use_backface_culling = True                   # one-sided: the face looks out of the coat (normal = surface normal)
    return m


def sample_surface(o, count, weight, rng):
    """count random points on mesh o (area x weight(p, n, material name) density), each with its smooth normal."""
    me = o.data
    me.calc_loop_triangles()
    names = [m.name if m else "" for m in me.materials]
    tris, w = [], []
    for lt in me.loop_triangles:
        vs = [me.vertices[i] for i in lt.vertices]
        c = (vs[0].co + vs[1].co + vs[2].co) / 3
        k = lt.area * weight(c, Vector(lt.normal), names[lt.material_index])
        if k > 0:
            tris.append(vs)
            w.append(k)
    if not tris:
        return []
    cw = np.cumsum(w)
    out = []
    for _ in range(count):
        vs = tris[int(np.searchsorted(cw, rng.random() * cw[-1]))]
        a, b = rng.random(), rng.random()
        if a + b > 1:
            a, b = 1 - a, 1 - b
        p = vs[0].co * (1 - a - b) + vs[1].co * a + vs[2].co * b
        n = (vs[0].normal * (1 - a - b) + vs[1].normal * a + vs[2].normal * b).normalized()
        out.append((Vector(p), n))
    return out


class Cards:
    """Hair cards: curved strips rooted just under the skin, leaning along the hair flow and curving back to the surface. Every vertex
    carries the surface normal (custom normals) so the strands shade like the coat; colour per card in the 'Col' attribute."""

    def __init__(self):
        self.g = Geo()
        self.cols = []

    def add(self, samples, mat, flow, size, rng, colour, lift=.35, droop=.5, segs=2, uspan=.33, twist=.35, sink=.2, jitter=.03):
        g = self.g
        for p, n in samples:
            f = Vector(flow(p, n))
            t = f - n * f.dot(n)
            if t.length < 1e-4:
                t = n.orthogonal()
            t = Matrix.Rotation(rng.uniform(-twist, twist), 3, n) @ t.normalized()
            w, l = size(p, n)
            k = rng.uniform(.8, 1.2)
            w, l = w * k, l * k
            s = t.cross(n).normalized() * w / 2
            lf = lift * rng.uniform(.6, 1.3)
            # the strip passes through the skin at `sink` of its length: the dense roots stay under the coat, the strands come out
            q = p - (t * math.cos(lf) + n * math.sin(lf)) * l * sink
            u0 = rng.uniform(0, 1 - uspan)
            ring = [(g.vert(q - s, n), g.vert(q + s, n))]
            for i in range(segs):
                a = lf * (1 - droop * (i + .5) / segs * 2) if segs > 1 else lf
                q = q + (t * math.cos(a) + n * math.sin(a)) * l / segs
                ring.append((g.vert(q - s * (1 - .15 * (i + 1) / segs), n), g.vert(q + s * (1 - .15 * (i + 1) / segs), n)))
            for i in range(segs):
                (a0, b0), (a1, b1) = ring[i], ring[i + 1]
                g.face((a0, b0, b1, a1), mat, uvs=[(u0, i / segs), (u0 + uspan, i / segs), (u0 + uspan, (i + 1) / segs), (u0, (i + 1) / segs)])
            c = colour(p, n)
            j = 1 + rng.uniform(-jitter, jitter)
            self.cols += [tuple(x * j for x in c)] * (2 * (segs + 1))

    def emit(self, name):
        if not self.g.f:
            return None
        o = self.g.emit(name, None)
        ca = o.data.color_attributes.new("Col", 'FLOAT_COLOR', 'POINT')
        for i, c in enumerate(self.cols):
            ca.data[i].color = (c[0], c[1], c[2], 1.0)
        return o


def white_col(o):
    """Neutral 'Col' on a baked part, so the attribute is harmless if a viewer multiplies vertex colours in."""
    ca = o.data.color_attributes.get("Col") or o.data.color_attributes.new("Col", 'FLOAT_COLOR', 'POINT')
    for d in ca.data:
        d.color = (1, 1, 1, 1)


# ---------------------------------------------------------------------------- reindeer

LEGS = {"FL": (.16, -.45, True), "FR": (-.16, -.45, True), "HL": (.15, .52, False), "HR": (-.15, .52, False)}
BODY_P = Vector((0, 0, 1.12))
NECK_P = Vector((0, -.6, 1.32))


def knee_of(x, y, front):
    return Vector((x, y + (.02 if front else .1), .6))


def foot_of(knee, front):
    return knee + Vector((0, -.04 if front else .04, -.48))


def deer_colour(p, n, mname):
    if "Antler" in mname:
        t = ss(1.95, 2.45, p.z)
        return mix(mix(lin("3A2A1C"), lin("7E664C"), ss(0, .45, t)), lin("CFC2A6"), ss(.45, 1, t))
    if "Fur" not in mname:
        return (1, 1, 1)
    c = lin("4E3324")
    c = mix(c, lin("6A4D34"), ss(.1, -.45, n.z) * ss(1.2, .98, p.z) * .7)                         # warm lower flanks
    c = mix(c, lin("2C1E16"), ss(.2, .8, n.z) * ss(1.05, 1.3, p.z) * (1 if p.z < 1.75 else 0))  # dark back and withers
    c = mix(c, lin("BBA889"), ss(-.3, -.8, n.z) * ss(1.12, .95, p.z) * ss(.72, .82, p.z))       # cream belly
    d = (p - Vector((0, .72, 1.2))).length
    c = mix(c, lin("E2D8C8"), ss(.3, .16, d) * ss(-.3, .25, n.y))                                 # white rump and tail
    d = (p - Vector((0, -.74, 1.36))).length
    c = mix(c, lin("C2B195"), ss(.3, .1, d) * ss(.3, -.4, n.y + n.z * .3) * .9)                      # pale chest ruff
    if p.z > 1.55:
        c = mix(c, lin("6E5847"), ss(-.8, -.95, p.y))                                             # grey-brown face
        c = mix(c, lin("3A2D26"), ss(-1.03, -1.13, p.y))                                          # dark muzzle
        c = mix(c, lin("D6CAB6"), ss(-.93, -1.0, p.y) * ss(-.3, -.75, n.z))                       # pale chin
        de = min((p - Vector((sx * .085, -1.0, 1.885))).length for sx in (-1, 1))
        c = mix(c, lin("C9B8A0"), ss(.05, .03, de) * .7)                                          # pale eye rings
    c = mix(c, lin("4A3527"), ss(.78, .52, p.z))                                                  # dark legs
    c = mix(c, lin("DDD2BF"), ss(.27, .2, p.z) * ss(.08, .14, p.z))                               # pale socks above the hooves
    k = 1 + .12 * noise.noise(p * 5.0) + .05 * noise.noise(p * 17.0)
    return tuple(x * k for x in c)


def deer_template(lod, M):
    """Sculpt, unwrap and bake one reindeer in its own space (feet at z ~ .06, facing -Y); returns {part: (mesh, pivot)} with each mesh
    moved to its pivot. Harness band, collar and bells are joined after the bake (their own leather and brass materials)."""
    q = .35 if lod else 1.0
    r0 = .028 if lod else .012
    fur = src("DeerFur", "deerfur", tile=.08, attr=True, bump=.35, rough_add=.05, contrast=.45, blend=.12)
    antler = src("DeerAntler", None, attr=True, rough=.55, bump=.35, grain=90)
    hoof = src("DeerHoof", None, tint=lin("2E2822"), rough=.5, grain=60, bump=.25)
    eye = src("DeerEye", None, tint=lin("140C08"), rough=.03)
    lid = src("DeerLid", None, tint=lin("1C1612"), rough=.45, grain=200, bump=.1)
    nose = src("DeerNose", None, tint=lin("2A2220"), rough=.32, grain=140, bump=.3)
    parts = {}
    # torso
    E = [('E', (0, -.36, 1.11), (.27, .3, .33)), ('E', (0, .02, 1.1), (.27, .4, .3)), ('E', (0, .45, 1.15), (.25, .26, .28)),
         ('E', (0, -.42, 1.33), (.13, .22, .11)), ('E', (0, .3, 1.32), (.15, .3, .08)), ('E', (0, -.05, .93), (.18, .4, .1)),
         ('E', (0, -.62, 1.02), (.15, .1, .18)), ('E', (0, .75, 1.3), (.055, .06, .1), (-.6, 0, 0))]
    for sx in (-1, 1):
        E += [('E', (sx * .13, -.42, 1.04), (.1, .17, .24), (0, sx * .1, 0)), ('E', (sx * .12, .48, 1.02), (.12, .22, .26)),
              ('E', (sx * .15, .02, 1.12), (.1, .3, .2))]
    parts['Body'] = (mball("DeerBody", E, r0 * 1.3, fur, int(3200 * q)), BODY_P)
    # neck and head
    E = [('C', (0, -.5, 1.22), (0, -.66, 1.46), .21), ('C', (0, -.66, 1.46), (0, -.8, 1.68), .16),
         ('E', (0, -.7, 1.33), (.14, .15, .23), (-.4, 0, 0)), ('E', (0, -.77, 1.24), (.09, .1, .13)), ('E', (0, -.9, 1.86), (.12, .13, .115)),
         ('C', (0, -.97, 1.83), (0, -1.09, 1.76), .092), ('E', (0, -1.11, 1.74), (.1, .075, .078)),
         ('E', (0, -1.0, 1.77), (.095, .12, .07)), ('E', (0, -.84, 1.74), (.135, .1, .13))]
    for sx in (-1, 1):
        E += [('E', (sx * .07, -.95, 1.84), (.045, .07, .045)), ('E', (sx * .075, -.975, 1.89), (.03, .04, .03)),
              ('E', (sx * .135, -.84, 1.97), (.075, .018, .03), (.35, -sx * .35, -sx * .3))]
    head = mball("DeerHead", E, r0 * .8, fur, int(2400 * q))
    g = Geo()
    sd = 6 if lod else 12
    for sx in (-1, 1):
        # ears: cupped leaves out to the side
        # almond eye under heavy lids, set into the head
        blob(g, (sx * .105, -.985, 1.89), (.009, .019, .012), eye, subdiv=1 if lod else 2, amp=.0, seed=8)
        if not lod:
            blob(g, (sx * .1, -.985, 1.893), (.009, .025, .017), lid, subdiv=2, amp=.0, seed=9)
        # antlers: main beam up, out and back, brow tine forward, three points, palmate tip
        b0 = Vector((sx * .055, -.87, 1.95))
        beam = [b0, b0 + Vector((sx * .05, .05, .13)), b0 + Vector((sx * .14, .14, .26)), b0 + Vector((sx * .22, .27, .36)),
                b0 + Vector((sx * .24, .4, .5)), b0 + Vector((sx * .18, .44, .62))]
        a_, r_ = _spline(beam, [.026, .023, .02, .016, .011, .004], 1 if lod else 3)
        sweep(g, a_, r_, antler, sides=6 if lod else 10)
        tines = ((1, Vector((sx * .0, -.17, .06))), (2, Vector((sx * .08, -.12, .15))), (3, Vector((-sx * .03, -.1, .16))),
                 (4, Vector((sx * .07, -.02, .13))))
        for k, off in (tines if not lod else tines[:2]):
            a_, r_ = _spline([beam[k], beam[k] + off * .5 + Vector((0, 0, .025)), beam[k] + off], [.014, .01, .003], 1 if lod else 3)
            sweep(g, a_, r_, antler, sides=5 if lod else 8)
    blob(g, (0, -1.184, 1.742), (.05, .022, .03), nose, subdiv=1 if lod else 2, amp=.05, seed=2)
    parts['Head'] = (join([head, geo_obj(g, "DeerHeadGeo")]), NECK_P)
    for key, (x, y, front) in LEGS.items():
        top = Vector((x, y, 1.05))
        knee = knee_of(x, y, front)
        foot = foot_of(knee, front)
        if front:
            E = [('E', (x, y + .01, .9), (.08, .095, .19)), ('C', (x, y + .01, .82), (x, knee.y, .63), .052), ('B', (x, knee.y, .61), .058),
                 ('E', (x, y, 1.06), (.09, .13, .13))]
        else:
            E = [('E', (x, y + .04, .9), (.09, .12, .2), (.25, 0, 0)), ('C', (x, y + .06, .8), (x, knee.y, .62), .053),
                 ('B', (x, knee.y + .01, .6), .06), ('E', (x, y, 1.04), (.1, .15, .14))]
        parts['Leg' + key] = (mball("DeerLeg" + key, E, r0 * .6, fur, int(560 * q)), top)
        fet = foot + Vector((0, 0, .08))
        E = [('C', knee, fet + Vector((0, 0, .02)), .038), ('B', knee + Vector((0, 0, -.02)), .05), ('B', fet, .05),
             ('C', fet, foot + Vector((0, -.015, -.02)), .043)]
        if not front:
            E += [('C', knee + Vector((0, .04, .02)), knee + Vector((0, .02, -.12)), .03)]       # point of the hock
        shin = mball("DeerShin" + key, E, r0 * .5, fur, int(520 * q))
        g = Geo()
        # broad splayed winter hooves (two toes) under a fetlock of long hair
        lathe(g, [(.0, -.07), (.07, -.07), (.068, -.035), (.058, .015), (.048, .04)], hoof, n=8 if lod else 16, c=foot + Vector((0, -.02, 0)), scale=(1.1, 1.3))
        if not lod:
            for sx in (-1, 1):
                blob(g, fet + Vector((sx * .03, .05, -.02)), (.016, .02, .022), hoof, subdiv=1, amp=.05, seed=4)   # dew claws
        parts['Shin' + key] = (join([shin, geo_obj(g, "DeerShinGeo" + key)]), knee)
    objs = [o for o, _ in parts.values()]
    for o in objs:
        color_attr(o, deer_colour)
    cards = {} if lod else deer_cards(parts)
    unwrap(objs)
    bake(objs, "santa_deer_lod" if lod else "santa_deer", 512 if lod else 2048, ao_dist=.2)
    # harness band with buckles on the body, collar with bells on the neck (after the bake: their own materials)
    g = Geo()
    sides = 4 if lod else 8
    band = [(math.cos(2 * math.pi * i / 20) * .3, -.12, 1.13 + math.sin(2 * math.pi * i / 20) * .33) for i in range(21)]
    sweep(g, [Vector(p) for p in band], [.04] * 21, M['strap'], sides=sides, cap=False, flat_y=.25)
    if not lod:
        for sx in (-1, 1):
            lathe(g, [(.0, -.012), (.045, -.012), (.045, .012), (.0, .012)], M['brass'], n=10, c=(sx * .31, -.12, 1.13))
    g2 = Geo()
    collar = [(math.cos(2 * math.pi * i / 20) * .2, -.64 + math.sin(2 * math.pi * i / 20) * .09, 1.4 + math.sin(2 * math.pi * i / 20) * .17)
              for i in range(21)]
    sweep(g2, [Vector(p) for p in collar], [.04] * 21, M['strap'], sides=sides, cap=False, flat_y=.35)
    for k in range(5 if not lod else 3):
        a = math.pi * (1.15 + .7 * k / (4 if not lod else 2))
        c = Vector((math.cos(a) * .22, -.64 + math.sin(a) * .1 - .02, 1.4 + math.sin(a) * .19 - .04))
        bell(g2, c, .036, M, lod)
    parts['Body'] = (join([parts['Body'][0], geo_obj(g, "DeerBand")]), BODY_P)
    parts['Head'] = (join([parts['Head'][0], geo_obj(g2, "DeerCollar")]), NECK_P)
    for k, (o, piv) in list(parts.items()):
        white_col(o)
        if k in cards:
            parts[k] = (join([o, cards[k]]), piv)
    out = {}
    for k, (o, piv) in parts.items():
        o.data.transform(Matrix.Translation(-piv))
        out[k] = (o.data, piv)
        o.data.use_fake_user = False
        bpy.data.objects.remove(o)
    return out


def deer_cards(parts):
    """Sample the coat (fur only: not the antlers, eyes, nose or hooves) and build the hair cards per part, before the bake changes the
    materials. Guard hair lies back along the body and down the legs; long pale mane cards hang from the throat and chest ruff; the legs
    get a thick winter coat and long fetlock hair over the hooves."""
    rng = random.Random(31)
    fur = card_mat("DeerFurCard", "furcard", rough=.62)
    mane = card_mat("DeerManeCard", "beardcard", rough=.55)
    gf, gm = card_gain("furcard"), card_gain("beardcard")
    furry = lambda mn: 1.0 if "Fur" in mn else 0.0

    def col(gain, k=1.0):
        return lambda p, n: tuple(x * gain * k for x in deer_colour(p, n, "Fur"))

    def ruff(p, n):
        d = (p - Vector((0, -.76, 1.34))).length
        return ss(.34, .14, d) * ss(.45, -.2, n.y + n.z * .5)

    def flow_body(p, n):
        if p.z > 1.62:
            return (0, 1, .35)                       # face: from the nose back over the skull
        if p.y < -.45:
            return (0, .25, -1)                      # neck and chest: down toward the brisket
        return (0, 1, -.45)                          # barrel: back and down
    out = {}
    for k, (o, piv) in parts.items():
        C = Cards()
        if k == 'Body':
            S = sample_surface(o, 1700, lambda p, n, mn: furry(mn) * (1.5 if p.z > 1.05 else 1.0), rng)
            C.add(S, fur, flow_body, lambda p, n: (.055, .085), rng, col(gf), lift=.22, segs=1)
            S = sample_surface(o, 50, lambda p, n, mn: furry(mn) * ss(.25, .05, (p - Vector((0, .74, 1.26))).length), rng)   # tail tuft
            C.add(S, mane, lambda p, n: (0, .3, -1), lambda p, n: (.05, .1), rng, col(gm), lift=.3, segs=3, uspan=.6)
        elif k == 'Head':
            # head and muzzle: short hair (smaller cards), none on the nose pad, eyes or antlers
            # short smooth hair on the face (the baked coat): cards on the neck, behind the eyes and over the poll only
            eyes = lambda p: min((p - Vector((sx * .1, -.985, 1.89))).length for sx in (-1, 1))
            S = sample_surface(o, 1100, lambda p, n, mn: furry(mn) * (not (p.z > 1.62 and p.y < -.86)) * (eyes(p) > .06), rng)
            C.add(S, fur, flow_body, lambda p, n: ((.034, .045) if p.z > 1.62 else (.055, .085)), rng, col(gf), lift=.2, segs=1)
            # the face: tiny cards lying almost flat (short hair texture), none on the nose pad or in the eyes
            S = sample_surface(o, 600, lambda p, n, mn: furry(mn) * (p.z > 1.62 and -1.14 < p.y < -.86) * (eyes(p) > .035), rng)
            C.add(S, fur, flow_body, lambda p, n: (.022, .028), rng, col(gf), lift=.1, segs=1, sink=.25)
            S = sample_surface(o, 200, lambda p, n, mn: furry(mn) * ruff(p, n), rng)
            C.add(S, mane, lambda p, n: (0, -.25, -1), lambda p, n: (.06, .17), rng, col(gm, 1.05), lift=.25, droop=.7, segs=3, uspan=.6)
        elif k.startswith('Leg'):
            S = sample_surface(o, 190, lambda p, n, mn: furry(mn), rng)
            C.add(S, fur, lambda p, n: (0, .15, -1), lambda p, n: (.05, .075), rng, col(gf), lift=.25, segs=1)
        else:
            S = sample_surface(o, 130, lambda p, n, mn: furry(mn) * (1.8 if p.z < .2 else 1.0), rng)
            C.add(S, fur, lambda p, n: (0, 0, -1), lambda p, n: ((.045, .075) if p.z < .2 else (.035, .05)), rng, col(gf), lift=.25, segs=1)
        c = C.emit("DeerCards" + k)
        if c is not None:
            out[k] = c
    return out


def bell(g, c, r, M, lod):
    """A sleigh bell: a brass sphere with the slot and a loop."""
    c = Vector(c)
    lathe(g, sphere_prof(r, 6 if lod else 10), M['brass'], n=8 if lod else 14, c=c)
    if not lod:
        sweep(g, [c + Vector((-r * .7, -r * .55, -r * .1)), c + Vector((0, -r * 1.0, -r * .2)), c + Vector((r * .7, -r * .55, -r * .1))], [r * .12] * 3,
              M['bellslot'], sides=5)
        lathe(g, [(.0, r * .9), (r * .35, r * .9), (r * .3, r * 1.25), (.0, r * 1.25)], M['brass'], n=8, c=c)


def reindeer(parent, name, at, T, M, lod, leader=False, phase=0.0):
    """One reindeer from the template meshes: Body (pivot mid-torso) > Head, Leg_FL.. (pivot at shoulder / hip) > Shin_FL.. (at the knee)."""
    root = empty(name, parent, at)

    def obj(nm, part, par, loc):
        o = link(bpy.data.objects.new(nm, T[part][0]))
        o.parent = par
        o.location = loc
        return o
    body = obj("Body_" + name, 'Body', root, BODY_P)
    head = obj("Head_" + name, 'Head', body, NECK_P - BODY_P)
    if leader:
        g = Geo()
        blob(g, Vector((0, -1.186, 1.742)) - NECK_P, (.052, .024, .031), M['rudolph'], subdiv=1 if lod else 3, amp=.05, seed=2)
        g.emit("RudolphNose", head)
    legs = {}
    for key, (x, y, front) in LEGS.items():
        top = Vector((x, y, 1.05))
        leg = obj("Leg%s_%s" % (key, name), 'Leg' + key, body, top - BODY_P)
        shin = obj("Shin%s_%s" % (key, name), 'Shin' + key, leg, knee_of(x, y, front) - top)
        legs[key] = (leg, shin, front)
    return dict(root=root, body=body, head=head, legs=legs, phase=phase)


# ---------------------------------------------------------------------------- Santa

HC = Vector((0, .42, 1.8))


def santa_template(lod, M):
    q = .35 if lod else 1.0
    r0 = .03 if lod else .013
    suit = src("SantaSuit", "velvet", tile=.03, tint=lin("A80E1B"), bump=.25, rough_add=.0)
    trim = src("SantaTrim", "furtrim", tile=.1, tint=lin("F4F1EA"), bump=.9)
    beard = src("SantaBeard", "beard", tile=.12, tint=lin("BDB8B0"), bump=.7)        # the shadowed core under the beard cards
    skin = src("SantaSkin", None, attr=True, rough=.45, grain=420, bump=.3)        # pores; tone from the 'Col' attribute (skin_colour)
    cheek = src("SantaCheek", None, attr=True, rough=.42, grain=420, bump=.25)
    leather = src("SantaLeather", "leather", tile=.25, tint=lin("2A2224"), rough=.35, bump=.3, rough_add=-.25)
    glove = src("SantaGlove", "leather", tile=.2, tint=lin("F0ECE4"), rough=.5, bump=.2)
    eye = src("SantaEye", None, tint=lin("E8E0D4"), rough=.04)
    iris = src("SantaIris", None, tint=lin("3B5068"), rough=.03)
    pupil = src("SantaPupil", None, tint=lin("050505"), rough=.03)
    # body: belly, chest, shoulders, seat, thighs and shins, neck, the left arm holding the reins
    E = [('E', (0, .44, 1.06), (.4, .37, .35)), ('E', (0, .5, 1.3), (.36, .3, .25)), ('E', (0, .52, 1.47), (.4, .24, .12)),
         ('E', (0, .5, .8), (.39, .36, .17)), ('C', (0, .45, 1.52), (0, .44, 1.64), .1),
         ('C', (.4, .5, 1.42), (.5, .24, 1.17), .095), ('C', (.5, .24, 1.17), (.28, -.08, 1.17), .08)]
    for sx in (-1, 1):
        E += [('C', (sx * .19, .38, .77), (sx * .21, -.14, .79), .155), ('C', (sx * .21, -.16, .74), (sx * .21, -.24, .44), .12),
              ('E', (sx * .2, -.15, .78), (.13, .12, .12))]
    body = mball("SantaSuitM", E, r0 * 1.2, suit, int(4200 * q))
    # boots: shaft and a long foot with a rounded toe
    B = []
    for sx in (-1, 1):
        B += [('C', (sx * .21, -.25, .46), (sx * .21, -.27, .16), .125), ('E', (sx * .21, -.36, .1), (.12, .2, .09)),
              ('E', (sx * .21, -.24, .07), (.11, .11, .07))]
    boots = mball("SantaBootsM", B, r0, leather, int(1400 * q))
    # head: skull and face, nose, cheeks, ears; eyes; hair, beard locks, moustache and brows
    H = [('E', HC, (.17, .17, .19)), ('E', HC + Vector((0, -.135, -.075)), (.09, .06, .07)),
         ('E', HC + Vector((0, -.15, .075)), (.11, .03, .03)),                        # brow ridge
         ('C', HC + Vector((0, -.17, .045)), HC + Vector((0, -.19, -.01)), .022)]     # nose bridge
    for sx in (-1, 1):
        H += [('E', HC + Vector((sx * .17, .0, -.01)), (.03, .05, .06)),              # ears
              ('E', HC + Vector((sx * .062, -.152, .043)), (.026, .012, .012)),        # upper eyelids
              ('E', HC + Vector((sx * .064, -.152, .013)), (.022, .01, .008)),         # lower lids
              ('E', HC + Vector((sx * .1, -.13, -.0)), (.035, .03, .025))]             # cheekbones
    face = mball("SantaFaceM", H, r0 * .6, skin, int(1500 * q))
    N = [("E", HC + Vector((0, -.185, -.025)), (.028, .032, .027))]
    for sx in (-1, 1):
        N += [('E', HC + Vector((sx * .08, -.12, -.03)), (.032, .022, .026))]
    nose = mball("SantaNoseM", N, r0 * .4, cheek, int(500 * q))
    rng = random.Random(7)
    Bd = [('E', HC + Vector((0, -.1, -.17)), (.19, .12, .19)), ('E', HC + Vector((0, -.13, -.33)), (.16, .1, .16)),
          ('E', HC + Vector((0, -.12, -.47)), (.1, .075, .1)), ('E', HC + Vector((0, -.1, -.56)), (.05, .05, .06)),
          ('E', HC + Vector((0, .07, -.04)), (.18, .12, .14))]
    for sx in (-1, 1):
        Bd += [('E', HC + Vector((sx * .155, -.03, -.06)), (.05, .08, .14))]
    for i in range(16 if not lod else 6):
        a = rng.uniform(-1.2, 1.2)
        z = rng.uniform(-.5, -.12)
        w = .17 * (1 - (abs(z) - .1) * .9)
        Bd.append(('E', HC + Vector((math.sin(a) * w, -.12 - math.cos(a) * .07, z)), (.045, .04, .09), (0, rng.uniform(-.4, .4), 0)))
    beardm = mball("SantaBeardM", Bd, r0 * .7, beard, int(2600 * q))
    Mo = []
    for sx in (-1, 1):
        Mo += [('E', HC + Vector((sx * .07, -.215, -.07)), (.085, .035, .03), (0, sx * .45, 0)),
               ('E', HC + Vector((sx * .15, -.2, -.1)), (.035, .025, .03)),
               ('E', HC + Vector((sx * .075, -.16, .06)), (.055, .02, .018), (0, -sx * .2, 0))]
    mous = mball("SantaMoustacheM", Mo, r0 * .35, beard, int(900 * q))
    g = Geo()
    for sx in (-1, 1):
        icos(g, HC + Vector((sx * .062, -.148, .028)), .017, eye, 1 if lod else 2)
        if not lod:
            icos(g, HC + Vector((sx * .061, -.161, .028)), .0075, iris, 2)
            icos(g, HC + Vector((sx * .061, -.1655, .028)), .0035, pupil, 1)
    eyes = geo_obj(g, "SantaEyes")
    # hat: a soft drooping cone of velvet with a fur band and a pom-pom
    g = Geo()
    hat = [HC + Vector((0, .02, .1)), HC + Vector((0, .04, .26)), HC + Vector((0, .12, .38)), HC + Vector((0, .26, .4)), HC + Vector((0, .36, .3))]
    sweep(g, hat, [.185, .15, .1, .05, .018], suit, sides=10 if lod else 20)
    hatg = geo_obj(g, "SantaHat")
    # fur trim: fluffy chains of balls (coat front, hem, cuffs, boot tops, hat band, pom-pom)
    T = []

    def chain(pts, r, n, jit=.18):
        P = [Vector(p) for p in pts]
        for i in range(n):
            t = i / (n - 1) * (len(P) - 1)
            k = min(int(t), len(P) - 2)
            p = P[k].lerp(P[k + 1], t - k)
            T.append(('B', tuple(p + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * r * jit), r * rng.uniform(.85, 1.1)))
    chain([(0, .07, .84), (0, .03, 1.02), (0, .08, 1.24), (0, .2, 1.46), (0, .3, 1.56)], .06, 16)
    ring = [(math.cos(a) * .41, .45 + math.sin(a) * .38, .74) for a in [math.pi * (1.05 + .9 * i / 8) for i in range(9)]]
    chain(ring, .055, 18)
    chain([(.22, -.13, 1.07), (.28, -.03, 1.27), (.37, -.02, 1.21), (.33, -.14, 1.04)], .055, 9)          # left cuff ring
    for sx in (-1, 1):
        chain([(sx * .21 - .12, -.27, .45), (sx * .21, -.4, .47), (sx * .21 + .12, -.27, .45), (sx * .21, -.14, .47), (sx * .21 - .12, -.27, .45)], .05, 12)
    band = [HC + Vector((math.cos(a) * .19, .02 + math.sin(a) * .19, .1)) for a in [2 * math.pi * i / 16 for i in range(17)]]
    chain(band, .06, 22)
    T.append(('B', tuple(hat[-1] + Vector((0, .03, -.07))), .085))
    trimm = mball("SantaTrimM", T, r0 * .7, trim, int(3000 * q))
    # glove on the reins hand
    G = [('E', (.25, -.12, 1.17), (.07, .085, .065)), ('C', (.22, -.18, 1.19), (.2, -.2, 1.13), .03)]
    glovem = mball("SantaGloveM", G, r0 * .4, glove, int(500 * q))
    # belt
    g = Geo()
    belt = [(math.cos(2 * math.pi * i / 28) * .415, .44 + math.sin(2 * math.pi * i / 28) * .385, 1.0) for i in range(29)]
    sweep(g, [Vector(p) for p in belt], [.06] * 29, leather, sides=4, cap=False, flat_y=.22)
    beltg = geo_obj(g, "SantaBelt")
    for o in (face, nose):
        color_attr(o, skin_colour)
    santa = join([body, boots, face, nose, beardm, mous, eyes, hatg, trimm, glovem, beltg])
    # the waving right arm (Santa's right = -X): its own part, pivot at the shoulder
    sh = Vector((-.42, .47, 1.42)); el = Vector((-.62, .42, 1.66)); hd = Vector((-.64, .37, 1.96))
    A = [('C', sh, el, .095), ('C', el, hd, .08), ('E', sh, (.11, .11, .11))]
    arm = mball("SantaArmM", A, r0, suit, int(1100 * q))
    T = []
    chain([hd + Vector((-.1, 0, -.03)), hd + Vector((0, -.1, -.03)), hd + Vector((.1, 0, -.03)), hd + Vector((0, .1, -.03)), hd + Vector((-.1, 0, -.03))], .05, 10)
    cuff = mball("SantaCuffM", T, r0 * .6, trim, int(700 * q))
    G = [('E', hd + Vector((0, 0, .08)), (.055, .032, .065)), ('C', hd + Vector((.05, -.01, .05)), hd + Vector((.085, -.03, .11)), .02)]
    for k in range(4):
        G.append(('C', hd + Vector((-.04 + .027 * k, 0, .13)), hd + Vector((-.045 + .03 * k, -.005, .2 - .015 * abs(k - 1.5))), .0145))
    hand = mball("SantaHandM", G, r0 * .35, glove, int(600 * q))
    arm = join([arm, cuff, hand])
    cards = None if lod else santa_cards(santa, arm)
    unwrap([santa, arm])
    bake([santa, arm], "santa_body_lod" if lod else "santa_body", 512 if lod else 2048, ao_dist=.15)
    # gold-leaf belt buckle (metal: kept out of the bake)
    g = Geo()
    from rally_real_props import box
    box(g, (0, .44 - .395, 1.0), (.2, .035, .16), M['gold'])
    box(g, (0, .44 - .41, 1.0), (.12, .02, .09), M['beltdark'])
    santa = join([santa, geo_obj(g, "SantaBuckle")])
    if cards:
        white_col(santa)
        white_col(arm)
        santa = join([santa, cards[0]])
        if cards[1] is not None:
            arm = join([arm, cards[1]])
    arm.data.transform(Matrix.Translation(-sh))
    return santa, arm, sh


def skin_colour(p, n, mname):
    """Weathered, ruddy skin: warm base, flushed nose and cheeks, a paler forehead, blotchy capillary mottling (linear RGB)."""
    q = p - HC
    c = lin("D9A08A")
    c = mix(c, lin("E6B9A3"), ss(.02, .1, q.z))                                          # paler forehead
    for sx in (-1, 1):
        c = mix(c, lin("C9776A"), ss(.06, .02, (q - Vector((sx * .085, -.125, -.03))).length) * .85)   # flushed cheeks
    c = mix(c, lin("C06A60"), ss(.045, .015, (q - Vector((0, -.185, -.025))).length))   # red nose tip
    c = mix(c, lin("B98A7C"), ss(.04, .015, min((q - Vector((sx * .062, -.15, .03))).length for sx in (-1, 1))) * .6)  # darker eye sockets
    m = noise.noise(p * 60.0) * .5 + noise.noise(p * 190.0) * .35
    c = mix(c, lin("BE6C62"), max(0.0, m) * .8)                                          # mottling, broken capillaries
    c = mix(c, lin("E2B9A0"), max(0.0, -noise.noise(p * 33.0)) * .4)                      # paler patches
    return c


def santa_cards(santa, arm):
    """Hair cards for Santa: a long wavy beard of strand cards over the shadowed core, moustache sweeping out and down, brows, hair
    below the hat, and curly fluffy cards over the white fur trim (coat, hem, cuffs, boot tops, hat band, pom-pom)."""
    rng = random.Random(41)
    bm = card_mat("SantaBeardCard", "beardcard", rough=.5)
    tm = card_mat("SantaTrimCard", "trimcard", rough=.7)
    gb, gt = card_gain("beardcard"), card_gain("trimcard")
    white = lambda gain, k: (lambda p, n: (gain * k * .98, gain * k * .97, gain * k * .95))
    C = Cards()
    S = sample_surface(santa, 520, lambda p, n, mn: ("Beard" in mn) * (p.z < HC.z - .02) * (n.y < .5), rng)
    C.add(S, bm, lambda p, n: (0, -.2, -1), lambda p, n: (.05, .13 + .1 * ss(HC.z - .1, HC.z - .5, p.z)), rng, white(gb, .9), lift=.14,
          droop=.65, segs=3, uspan=.6, twist=.25, jitter=.06)
    S = sample_surface(santa, 110, lambda p, n, mn: ("Moustache" in mn or "Beard" in mn) * (p.z < HC.z + .0) * (p.z > HC.z - .12)
                       * (p.y < HC.y - .17), rng)
    C.add(S, bm, lambda p, n: (1 if p.x > 0 else -1, -.3, -.7), lambda p, n: (.03, .085), rng, white(gb, .95), lift=.3, droop=.6, segs=3,
          uspan=.45, twist=.2)
    S = sample_surface(santa, 40, lambda p, n, mn: ("Beard" in mn or "Moustache" in mn) * (p.z > HC.z + .04) * (p.y < HC.y - .1), rng)
    C.add(S, bm, lambda p, n: (1 if p.x > 0 else -1, 0, .25), lambda p, n: (.02, .035), rng, white(gb, .95), lift=.35, segs=2, uspan=.3)
    S = sample_surface(santa, 160, lambda p, n, mn: ("Skin" in mn) * (abs(p.z - HC.z) < .1) * (p.y > HC.y - .03) * (abs(p.x - HC.x) > .08), rng)
    C.add(S, bm, lambda p, n: (0, .3, -1), lambda p, n: (.05, .11), rng, white(gb, .88), lift=.25, droop=.6, segs=3, uspan=.6)
    trim = lambda p, n, mn: 1.0 if "Trim" in mn else 0.0
    rnd = lambda p, n: (rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))
    S = sample_surface(santa, 1700, trim, rng)
    C.add(S, tm, rnd, lambda p, n: (.032, .036), rng, white(gt, .93), lift=.3, droop=.45, segs=2, uspan=.3, twist=3.1, sink=.25)
    A = Cards()
    S = sample_surface(arm, 220, trim, rng)
    A.add(S, tm, rnd, lambda p, n: (.032, .036), rng, white(gt, .93), lift=.3, droop=.45, segs=2, uspan=.3, twist=3.1, sink=.25)
    return C.emit("SantaCards"), A.emit("SantaArmCards")


# ---------------------------------------------------------------------------- sleigh

SIDE = [(1.3, .35), (.4, .3), (-.6, .3), (-1.1, .38), (-1.38, .55), (-1.52, .82), (-1.48, 1.08), (-1.32, 1.2), (-1.17, 1.12), (-1.15, .98),
        (-.95, .92), (-.4, .86), (.3, .9), (.85, 1.12), (1.2, 1.36), (1.38, 1.3), (1.4, .9)]


def smooth_outline(pts, steps):
    """Closed Catmull-Rom resampling of the side outline (round curves instead of a polygon)."""
    P = [Vector((0, y, z)) for y, z in pts]
    n = len(P)
    out = []
    for i in range(n):
        p0, p1, p2, p3 = P[(i - 1) % n], P[i], P[(i + 1) % n], P[(i + 2) % n]
        for k in range(steps):
            t = k / steps
            t2, t3 = t * t, t * t * t
            q = .5 * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3)
            out.append((q.y, q.z))
    return out


def sleigh(parent, M, lod):
    g = Geo()
    hw = .72
    side = smooth_outline(SIDE, 2 if lod else 5)
    n = len(side)
    # side panels (outer, inner) with a rounded rim between them
    for sx in (-1, 1):
        outer = [g.vert((sx * hw, y, z)) for y, z in side]
        inner = [g.vert((sx * (hw - .07), y, z)) for y, z in side]
        g.face(outer if sx > 0 else list(reversed(outer)), M['lacquer'])
        g.face(list(reversed(inner)) if sx > 0 else inner, M['lacquer'])
        for i in range(n):
            j = (i + 1) % n
            g.face((outer[i], outer[j], inner[j], inner[i]) if sx > 0 else (outer[j], outer[i], inner[i], inner[j]), M['lacquer'])
    # hull between the sides along the bottom and the front sweep
    hull = [p for p in side[:len(side) * 9 // 17 + 1]]
    L = [g.vert((hw - .035, y, z)) for y, z in hull]
    R = [g.vert((-hw + .035, y, z)) for y, z in hull]
    for i in range(len(hull) - 1):
        g.face((L[i], R[i], R[i + 1], L[i + 1]), M['lacquer'])
    bk = [g.vert((hw - .03, 1.4, .9)), g.vert((-hw + .03, 1.4, .9)), g.vert((-hw + .03, 1.3, .35)), g.vert((hw - .03, 1.3, .35))]
    g.face(bk, M['lacquer'])
    hb = [g.vert((hw - .03, 1.38, 1.3)), g.vert((-hw + .03, 1.38, 1.3)), g.vert((-hw + .03, 1.4, .9)), g.vert((hw - .03, 1.4, .9))]
    g.face(hb, M['lacquer'])
    # gilded moulding along the top outline, a carved band along the bottom, scrolls and the front curl
    sd = 6 if lod else 10
    for sx in (-1, 1):
        top = [Vector((sx * (hw + .012), y, z)) for y, z in side[len(side) * 9 // 17:]] + [Vector((sx * (hw + .012), side[0][0], side[0][1]))]
        sweep(g, top, [.03] * len(top), M['gold'], sides=sd)
        if not lod:
            bottom = [Vector((sx * (hw + .012), y, z + .05)) for y, z in side[:len(side) * 6 // 17]]
            sweep(g, bottom, [.022] * len(bottom), M['gold'], sides=8)
            for cy, cz, r0, turns in ((.35, .62, .17, 2.4), (-.45, .58, .15, 2.4), (.95, .78, .12, 2.0)):
                for mirror in (1, -1):
                    pts, rad = [], []
                    for k in range(28):
                        t = k / 27
                        a = t * turns * math.pi
                        r = r0 * (1 - .82 * t)
                        pts.append(Vector((sx * (hw + .014), cy + mirror * math.cos(a) * r * 1.5, cz + math.sin(a) * r)))
                        rad.append(.016 * (1 - .6 * t) + .004)
                    sweep(g, pts, rad, M['gold'], sides=7)
                # acanthus leaves between the scrolls
                for k in range(3):
                    blob(g, (sx * (hw + .02), cy + (k - 1) * .09, cz + .18 + .03 * (k == 1)), (.012, .05, .025), M['gold'], subdiv=2, amp=.2, seed=k + 3)
            pts = [Vector((sx * (hw + .014), -1.3 + .13 * math.cos(a) * (1 - a / 9), 1.0 + .11 * math.sin(a) * (1 - a / 9))) for a in [k * .3 for k in range(24)]]
            sweep(g, pts, [.022 * (1 - k / 30) for k in range(24)], M['gold'], sides=7)
    # runners (gilded steel) with curled noses and struts
    for sx in (-1, 1):
        x = sx * .62
        run = [Vector((x, 1.55, .1)), Vector((x, 1.0, .02)), Vector((x, 0, 0)), Vector((x, -1.0, .02)), Vector((x, -1.55, .12)), Vector((x, -1.85, .35)),
               Vector((x, -1.9, .6)), Vector((x, -1.78, .72)), Vector((x, -1.66, .62)), Vector((x, -1.7, .54))]
        pts, rad = _spline(run, [.036] * 8 + [.03, .02], 2 if lod else 4)
        sweep(g, pts, rad, M['gold'], sides=6 if lod else 10)
        for y in (-.8, 0, .9):
            sweep(g, [Vector((x, y, .02)), Vector((x * 1.08, y, .2)), Vector((x * 1.12, y, .33))], [.026, .022, .026], M['gold'], sides=5 if lod else 8)
    # tufted velvet seat and backrest with buttons
    seat = blob(g, (0, .45, .72), (.64, .42, .12), M['velvet'], subdiv=2 if lod else 4, amp=.03, seed=2)
    back = blob(g, (0, .97, 1.0), (.62, .14, .3), M['velvet'], subdiv=2 if lod else 4, amp=.03, seed=3)
    if not lod:
        for i in range(len(g.v)):
            if i < seat:
                continue
            p = Vector(g.v[i])
            if p.z > .78 and abs(p.y - .45) < .36 and i < back:
                tuft = math.cos(p.x * 2 * math.pi / .3) * math.cos((p.y - .45) * 2 * math.pi / .3)
                g.v[i] = tuple(p + Vector((0, 0, -.025 * max(0, tuft) ** 6)))
            elif i >= back and p.y < .9:
                tuft = math.cos(p.x * 2 * math.pi / .3) * math.cos((p.z - 1.0) * 2 * math.pi / .25)
                g.v[i] = tuple(p + Vector((0, .025 * max(0, tuft) ** 6, 0)))
        for bx in range(-2, 3):
            for by in (-1, 0, 1):
                icos(g, (bx * .3, .45 + by * .3, .845), .016, M['gold'], 1)
            for bz in (-1, 0, 1):
                icos(g, (bx * .3, .83, 1.0 + bz * .25), .016, M['gold'], 1)
    # carriage lanterns on gilded brackets at the front corners: brass frame, glowing glass, chimney cap and ring
    for sx in (-1, 1):
        c = Vector((sx * (hw + .11), -1.05, 1.0))
        sweep(g, [Vector((sx * (hw + .01), -1.05, .9)), Vector((sx * (hw + .08), -1.05, .92)), c + Vector((0, 0, -.11))], [.014, .012, .012],
              M['gold'], sides=5 if lod else 8)
        lathe(g, [(.0, -.12), (.05, -.12), (.055, -.1), (.045, -.085)], M['brass'], n=8 if lod else 12, c=c)
        lathe(g, [(.042, -.085), (.048, -.04), (.05, .02), (.046, .06)], M['lantern'], n=8 if lod else 12, c=c)
        lathe(g, [(.05, .06), (.058, .075), (.04, .1), (.022, .12), (.026, .15), (.0, .16)], M['brass'], n=8 if lod else 12, c=c)
        if not lod:
            for k in range(4):
                a = k * math.pi / 2 + math.pi / 4
                sweep(g, [c + Vector((math.cos(a) * .05, math.sin(a) * .05, -.088)), c + Vector((math.cos(a) * .053, math.sin(a) * .053, .065))],
                      [.004, .004], M['brass'], sides=4)
            sweep(g, [c + Vector((0, -.03, .155)), c + Vector((0, 0, .2)), c + Vector((0, .03, .155))], [.004] * 3, M['brass'], sides=4)
    return g.emit("Sleigh", parent)


def _spline(pts, radii, steps=3):
    """Catmull-Rom resampling of a polyline and its radii (steps sub-segments per segment)."""
    P = [Vector(p) for p in pts]
    P2 = [P[0] * 2 - P[1]] + P + [P[-1] * 2 - P[-2]]
    R2 = [radii[0]] + list(radii) + [radii[-1]]
    out, rr_ = [], []
    for i in range(1, len(P2) - 2):
        p0, p1, p2, p3 = P2[i - 1], P2[i], P2[i + 1], P2[i + 2]
        r0, r1, r2, r3 = R2[i - 1], R2[i], R2[i + 1], R2[i + 2]
        for k in range(steps):
            t = k / steps
            t2, t3 = t * t, t * t * t
            f = lambda a, b, c, d: .5 * (2 * b + (-a + c) * t + (2 * a - 5 * b + 4 * c - d) * t2 + (-a + 3 * b - 3 * c + d) * t3)
            out.append(f(p0, p1, p2, p3))
            rr_.append(max(.0, f(r0, r1, r2, r3)))
    out.append(P[-1]); rr_.append(radii[-1])
    return out, rr_


def sack(parent, M, lod):
    g = Geo()
    # a slumped burlap sack: lumpy where the presents press, gathered at the neck under a rope tie
    blob(g, (0, 1.12, 1.4), (.5, .32, .46), M['burlap'], subdiv=2 if lod else 4, amp=.16, freq=2.4, seed=5)
    lathe(g, [(.3, 1.72), (.24, 1.8), (.2, 1.85), (.24, 1.92), (.31, 1.98), (.34, 2.0)], M['burlap'], n=8 if lod else 18, c=(0, 1.12, 0),
          warp=lambda p, d, i, j: p + Vector((0, 0, .03 * math.sin(j * 1.7) * (i > 2))))
    sweep(g, [Vector((math.cos(a) * .205, 1.12 + math.sin(a) * .205, 1.85)) for a in [2 * math.pi * k / 14 for k in range(15)]], [.022] * 15, M['rope'],
          sides=4 if lod else 6, cap=False)
    from rally_real_props import box
    for k, (x, y, z, s, m) in enumerate(((-.09, 1.1, 1.97, .26, 'wrap1'), (.12, 1.16, 1.95, .24, 'wrap2'), (.0, 1.05, 2.16, .2, 'wrap3'),
                                         (.42, 1.0, 1.62, .2, 'wrap1'))):
        if lod and k > 1:
            continue
        box(g, (x, y, z), (s, s, s), M[m])
        if not lod:
            rib = M['satin_gold'] if m != 'wrap3' else M['satin_red']
            sweep(g, [Vector((x - s / 2 - .006, y, z - s / 2)), Vector((x - s / 2 - .006, y, z + s / 2 + .006)), Vector((x + s / 2 + .006, y, z + s / 2 + .006)),
                      Vector((x + s / 2 + .006, y, z - s / 2))], [.022] * 4, rib, sides=4, flat_y=.18, cap=False)
            sweep(g, [Vector((x, y - s / 2 - .006, z - s / 2)), Vector((x, y - s / 2 - .006, z + s / 2 + .006)), Vector((x, y + s / 2 + .006, z + s / 2 + .006)),
                      Vector((x, y + s / 2 + .006, z - s / 2))], [.022] * 4, rib, sides=4, flat_y=.18, cap=False)
            for sx in (-1, 1):
                sweep(g, [Vector((x, y, z + s / 2 + .01)), Vector((x + sx * .05, y - .02, z + s / 2 + .05)), Vector((x + sx * .08, y, z + s / 2 + .02)),
                          Vector((x + sx * .03, y + .01, z + s / 2 + .015))], [.012, .02, .016, .01], rib, sides=6, flat_y=.3)
    return g.emit("Sack", parent)


# ---------------------------------------------------------------------------- materials (unbaked parts)

def mats():
    return dict(
        strap=tex("HarnessLeather", "harness", tile=.3, nstr=1.0),
        brass=flat("Brass", "C89B3C", rough=.24, metal=1.0),
        bellslot=flat("BellSlot", "1A1208", rough=.6),
        gold=tex("GoldLeaf", "goldleaf", tile=.25, nstr=.8),
        beltdark=flat("BuckleBelt", "1A1416", rough=.4),
        lantern=flat("LanternGlass", "FFC27A", rough=.1, emit=6.0),
        rudolph=flat("RudolphNose", "5E2421", rough=.38, coat=.2, emit=.2),     # a warm red, moist nose with a faint glow, not a bulb
        rope=tex("Rope", "fabric", tint=lin("C8A060"), tile=.15),
        lacquer=tex("SleighLacquer", "lacquer", tile=.7, coat=.9, nstr=.8),
        velvet=tex("SeatVelvet", "velvet", tint=lin("5E0A14"), tile=.06, nstr=.25),
        burlap=tex("Sack", "burlap", tile=.35, nstr=1.0),
        wrap1=tex("WrapRed", "wrap_dots_red", tile=.4),
        wrap2=tex("WrapGreen", "wrap_dots_green", tile=.4),
        wrap3=tex("WrapGold", "wrap_foil_gold", tile=.4),
        satin_gold=tex("SatinGold", "silk", tint=lin("E0B24A"), tile=.08, nstr=.6),
        satin_red=tex("SatinRed", "silk", tint=lin("B3121F"), tile=.08, nstr=.6),
    )


# ---------------------------------------------------------------------------- the whole team

PAIRS = [-4.3, -6.8, -9.3, -11.8]
LEAD = -14.3


def team(name, lod=False):
    rr.reset_cache()
    sc = bpy.context.scene
    sc.render.fps = FPS
    sc.frame_start, sc.frame_end = 1, FRAMES + 1
    M = mats()
    # the sculpted figures are baked first, alone in the scene (their AO sees only themselves)
    T = deer_template(lod, M)
    santa_o, arm_o, sh = santa_template(lod, M)
    root = rr.root(name)
    santa_o.parent = root
    santa_o.name = "Santa"
    arm_o.parent = root
    arm_o.location = sh
    arm_o.name = "WaveArm"
    sleigh(root, M, lod)
    sack(root, M, lod)
    deer = []
    k = 0
    for y in PAIRS:
        for x in (-.75, .75):
            deer.append(reindeer(root, "Deer%d" % (k + 1), (x, y, -.35), T, M, lod, phase=.45 * (k // 2) + (.25 if x > 0 else 0)))
            k += 1
    deer.append(reindeer(root, "Rudolph", (0, LEAD, -.35), T, M, lod, leader=True, phase=.45 * 4 + .1))
    # gangline, traces and reins (static): stitched leather
    g = Geo()
    sides = 4 if lod else 8
    sweep(g, [Vector((0, -1.75, .62)), Vector((0, LEAD + .2, .95))], [.026, .026], M['strap'], sides=sides, flat_y=.4)
    for y in PAIRS:
        for x in (-.75, .75):
            sweep(g, [Vector((0, y + .8, .78)), Vector((x * .9, y + .15, .82)), Vector((x, y - .45, 1.05))], [.02] * 3, M['strap'], sides=sides, flat_y=.4)
    for x in (-.75, .75):
        sweep(g, [Vector((.22, -.2, 1.18)), Vector((x * .5, -2.5, 1.2)), Vector((x, PAIRS[0] - .9, 1.5))], [.014] * 3, M['strap'], sides=sides, flat_y=.5)
    if not lod:
        for y in PAIRS:
            for k2 in range(3):
                bell(g, (0, y + .3 + k2 * .5, .74 + .003 * k2), .03, M, lod)
    g.emit("Harness", root)
    empty("Trail", root, (0, 1.85, .55))
    animate(deer, arm_o)
    return root


def key(obj, frame, rot=None, loc=None):
    if rot is not None:
        obj.rotation_euler = rot
        obj.keyframe_insert("rotation_euler", frame=frame)
    if loc is not None:
        obj.location = loc
        obj.keyframe_insert("location", frame=frame)


def animate(deer, arm):
    for f in range(FRAMES + 1):
        t = f * W
        fr = f + 1
        for d in deer:
            p = d['phase'] * 2 * math.pi / 1.8
            b = d['body']
            key(b, fr, rot=(.07 * math.sin(t + p + .6), 0, 0), loc=(b.location.x, b.location.y, 1.12 + .06 * math.sin(2 * t + p)))
            key(d['head'], fr, rot=(.14 * math.sin(t + p + 1.2), 0, 0))
            for k, (leg, shin, front) in d['legs'].items():
                side = .22 if k.endswith("L") else 0
                if front:
                    up = -.45 + .6 * math.sin(t + p + side)
                    lo = .55 + .55 * math.sin(t + p + side + 1.4)
                else:
                    up = .3 + .6 * math.sin(t + p + side + 2.7)
                    lo = -.45 - .45 * math.sin(t + p + side + 2.7 + 1.4)
                key(leg, fr, rot=(up, 0, 0))
                key(shin, fr, rot=(lo, 0, 0))
        key(arm, fr, rot=(0, .38 * math.sin(t), 0))
    for a in bpy.data.actions:
        for fc in _fcurves(a):
            for kp in fc.keyframe_points:
                kp.interpolation = 'LINEAR'


def _fcurves(action):
    if hasattr(action, "fcurves") and action.fcurves is not None:
        try:
            return list(action.fcurves)
        except Exception:
            pass
    out = []
    for layer in getattr(action, "layers", []):
        for strip in layer.strips:
            for bag in getattr(strip, "channelbags", []):
                out += list(bag.fcurves)
    return out
