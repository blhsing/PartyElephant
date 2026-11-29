# Party Elephant - UI decoration sprites (host screens): gift boxes, bows, baubles, candy cane, holly, star, bell, tree.
# Built from primitives in Blender (no AI image generation), toon shaded + inverted-hull ink like the mascot, rendered
# transparent, then given a white die-cut "sticker" edge with numpy.  Run through tools\run_blender.ps1:
#   run_blender.ps1 -b --factory-startup --python assets-src\ui\build_props.py [-- name1 name2]
# Output: game/assets/ui/props/<name>.png (512 px).
import bpy, math, os, sys
import numpy as np
from mathutils import Vector, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, '..', '..', 'game', 'assets', 'ui', 'props'))
os.makedirs(OUT, exist_ok=True)
ONLY = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
sc = bpy.context.scene
KEY = Vector((-0.42, -0.62, 0.66)).normalized()
INK = '#3A2348'
RED, BERRY, WHITE, GOLD, CARAMEL = '#F2364B', '#B81F3A', '#FFFFFF', '#FFC93C', '#E08A1E'
PINE, DPINE, ICE, PINK, GRAPE, CREAM = '#27B36A', '#147A47', '#38B6FF', '#FF6FA3', '#8A5CF6', '#FFF6E5'


def clear():
    for coll in (bpy.data.objects, bpy.data.meshes, bpy.data.materials, bpy.data.cameras):
        for x in list(coll):
            coll.remove(x)
    _mats.clear()


def hexc(h):
    h = h.lstrip('#')
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c) + (1,)


_mats = {}


def toon(col, shade=None, thr=0.0):
    key = (col, shade, thr)
    if key in _mats:
        return _mats[key]
    m = bpy.data.materials.new('toon_' + col)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    em = nt.nodes.new('ShaderNodeEmission')
    geo = nt.nodes.new('ShaderNodeNewGeometry')
    dot = nt.nodes.new('ShaderNodeVectorMath')
    dot.operation = 'DOT_PRODUCT'
    dot.inputs[1].default_value = KEY
    ramp = nt.nodes.new('ShaderNodeValToRGB')
    ramp.color_ramp.interpolation = 'CONSTANT'
    c = hexc(col)
    s = hexc(shade) if shade else (c[0] * .62, c[1] * .52, c[2] * .70, 1)
    ramp.color_ramp.elements[0].color = s
    ramp.color_ramp.elements[1].color = c
    ramp.color_ramp.elements[1].position = 0.5 + thr * 0.5
    mp = nt.nodes.new('ShaderNodeMapRange')
    mp.inputs[1].default_value = -1
    mp.inputs[2].default_value = 1
    nt.links.new(geo.outputs['Normal'], dot.inputs[0])
    nt.links.new(dot.outputs['Value'], mp.inputs[0])
    nt.links.new(mp.outputs[0], ramp.inputs['Fac'])
    nt.links.new(ramp.outputs['Color'], em.inputs['Color'])
    nt.links.new(em.outputs[0], out.inputs['Surface'])
    _mats[key] = m
    return m


def ink():
    if 'ink' in bpy.data.materials:
        return bpy.data.materials['ink']
    o = bpy.data.materials.new('ink')
    o.use_nodes = True
    nt = o.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    em = nt.nodes.new('ShaderNodeEmission')
    em.inputs['Color'].default_value = hexc(INK)
    nt.links.new(em.outputs[0], out.inputs['Surface'])
    o.use_backface_culling = True
    return o


def finish(ob, col, outline=0.04, shade=None, thr=0.0, smooth=True):
    ob.data.materials.append(toon(col, shade, thr))
    for p in ob.data.polygons:
        p.use_smooth = smooth
    if outline:
        ob.data.materials.append(ink())
        s = ob.modifiers.new('ol', 'SOLIDIFY')
        s.thickness = outline
        s.offset = 1.0
        s.use_flip_normals = True
        s.material_offset = 1
        s.use_rim = False
    return ob


def ball(loc, scale, col, rot=(0, 0, 0), outline=0.04, seg=48, **k):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=seg // 2, radius=1, location=loc)
    ob = bpy.context.object
    ob.scale = scale
    ob.rotation_euler = Euler([math.radians(a) for a in rot])
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return finish(ob, col, outline, **k)


def tube(pts, radii, col, outline=0.04, seg=24, flat=1.0, **k):
    verts, faces = [], []
    n = len(pts)
    pts = [Vector(p) for p in pts]
    prev = None
    for j, p in enumerate(pts):
        t = (pts[min(j + 1, n - 1)] - pts[max(j - 1, 0)]).normalized()
        nn = prev if prev is not None else Vector((0, 1, 0))
        nn = (nn - t * nn.dot(t)).normalized()
        prev = nn
        b = t.cross(nn)
        for i in range(seg):
            a = i / seg * math.tau
            verts.append(p + (nn * math.cos(a) * flat + b * math.sin(a)) * radii[j])
    for j in range(n - 1):
        for i in range(seg):
            i2 = (i + 1) % seg
            faces.append((j * seg + i, j * seg + i2, (j + 1) * seg + i2, (j + 1) * seg + i))
    faces.append(tuple(range(seg))[::-1])
    faces.append(tuple(range((n - 1) * seg, n * seg)))
    me = bpy.data.meshes.new('tube')
    me.from_pydata([tuple(v) for v in verts], [], faces)
    me.update()
    ob = bpy.data.objects.new('tube', me)
    sc.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    return finish(ob, col, outline, **k)


def box(loc, scale, col, rot=(0, 0, 0), outline=0.04, bevel=0.06, **k):
    bpy.ops.mesh.primitive_cube_add(size=2, location=loc)
    ob = bpy.context.object
    ob.scale = scale
    ob.rotation_euler = Euler([math.radians(a) for a in rot])
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bevel:
        bv = ob.modifiers.new('bv', 'BEVEL')
        bv.width = bevel
        bv.segments = 3
    return finish(ob, col, outline, smooth=False, **k)


def torus(loc, R, r, col, rot=(0, 0, 0), outline=0.0, scale=(1, 1, 1), **k):
    bpy.ops.mesh.primitive_torus_add(major_radius=R, minor_radius=r, location=loc, major_segments=48, minor_segments=12)
    ob = bpy.context.object
    ob.rotation_euler = Euler([math.radians(a) for a in rot])
    ob.scale = scale
    return finish(ob, col, outline, **k)


def cone(loc, r1, r2, depth, col, outline=0.04, verts=40, **k):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2, depth=depth, location=loc)
    return finish(bpy.context.object, col, outline, **k)


def star(loc, R, r, h, col, rot=(90, 0, 0), outline=0.04, **k):
    v = []
    for i in range(10):
        a = math.pi / 2 + i * math.pi / 5
        rr = R if i % 2 == 0 else r
        v.append((rr * math.cos(a), rr * math.sin(a), 0))
    v += [(0, 0, h), (0, 0, -h)]
    f = []
    for i in range(10):
        j = (i + 1) % 10
        f.append((i, j, 10))
        f.append((j, i, 11))
    me = bpy.data.meshes.new('star')
    me.from_pydata(v, [], f)
    me.update()
    ob = bpy.data.objects.new('star', me)
    sc.collection.objects.link(ob)
    ob.location = loc
    ob.rotation_euler = Euler([math.radians(a) for a in rot])
    return finish(ob, col, outline, smooth=False, **k)


def bez(p0, p1, p2, p3, n):
    out = []
    for i in range(n + 1):
        t = i / n
        u = 1 - t
        out.append(tuple(u ** 3 * p0[k] + 3 * u * u * t * p1[k] + 3 * u * t * t * p2[k] + t ** 3 * p3[k] for k in range(3)))
    return out


def bow(c, s, col, outline=0.03):
    """bow at c (front -Y), size s"""
    c = Vector(c)
    for sx in (-1, 1):
        ball(c + Vector((sx * 0.52 * s, 0, 0.10 * s)), (0.46 * s, 0.20 * s, 0.30 * s), col, rot=(0, sx * -22, 0), outline=outline)
        ball(c + Vector((sx * 0.50 * s, -0.17 * s, 0.10 * s)), (0.22 * s, 0.06 * s, 0.13 * s), col, rot=(0, sx * -22, 0), outline=0,
             shade=None, thr=1.0)
        tail = bez(c, c + Vector((sx * 0.2 * s, 0, -0.3 * s)), c + Vector((sx * 0.55 * s, 0, -0.45 * s)), c + Vector((sx * 0.62 * s, 0, -0.85 * s)), 10)
        tube(tail, [0.13 * s + 0.05 * s * i / 10 for i in range(11)], col, outline=outline, flat=0.35)
    ball(c + Vector((0, -0.05 * s, 0.04 * s)), (0.20 * s, 0.20 * s, 0.19 * s), col, outline=outline)


def gift(body, ribbon, lid=None):
    lid = lid or body
    box((0, 0, 0), (1.0, 1.0, 0.78), body)
    box((0, 0, 0.86), (1.1, 1.1, 0.2), lid)
    for sc_ in ((1.02, 0.2, 0.80), (0.2, 1.02, 0.80)):
        box((0, 0, 0), sc_, ribbon, outline=0, bevel=0)
    for sc_ in ((1.12, 0.2, 0.215), (0.2, 1.12, 0.215)):
        box((0, 0, 0.86), sc_, ribbon, outline=0, bevel=0)
    # 3D bow on the lid
    for a in (0, 180):
        ball((math.cos(math.radians(a + 20)) * 0.42, math.sin(math.radians(a + 20)) * 0.42, 1.28), (0.42, 0.2, 0.26), ribbon,
             rot=(0, -25 if a == 0 else 25, a + 20), outline=0.035)
    ball((0, 0, 1.2), (0.17, 0.17, 0.17), ribbon, outline=0.035)


def bauble(col, band):
    ball((0, 0, 0), (1, 1, 1), col)
    torus((0, 0, 0.05), 0.985, 0.07, band, scale=(1, 1, 1.6))
    ball((-0.42, -0.80, 0.42), (0.16, 0.05, 0.24), WHITE, rot=(0, -30, 0), outline=0, shade=WHITE)
    ball((-0.62, -0.72, 0.10), (0.06, 0.04, 0.08), WHITE, outline=0, shade=WHITE)
    cone((0, 0, 1.06), 0.30, 0.26, 0.26, GOLD, verts=24)
    torus((0, 0, 1.32), 0.16, 0.045, GOLD, rot=(90, 0, 0), outline=0.03)


def render(name, scale, target=(0, 0, 0), az=0, el=0, res=512, edge=9):
    cam = bpy.data.cameras.new('cam')
    cam.type = 'ORTHO'
    cam.ortho_scale = scale
    co = bpy.data.objects.new('cam', cam)
    sc.collection.objects.link(co)
    sc.camera = co
    target = Vector(target)
    a, e = math.radians(az), math.radians(el)
    pos = target + Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e))) * 12
    co.location = pos
    co.rotation_euler = (target - pos).to_track_quat('-Z', 'Y').to_euler()
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.film_transparent = True
    sc.render.resolution_x = sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA'
    sc.view_settings.view_transform = 'Standard'
    try:
        sc.eevee.taa_render_samples = 48
    except Exception:
        pass
    path = os.path.join(OUT, name + '.png')
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    if edge:
        sticker(path, edge)
    print('PROP', name)


def sticker(path, r):
    img = bpy.data.images.load(path)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    a = px[..., 3]
    d = a.copy()
    for i in range(r):
        p = np.pad(d, 1)
        if i % 2 == 0:
            d = np.maximum.reduce([p[1:-1, 1:-1], p[:-2, 1:-1], p[2:, 1:-1], p[1:-1, :-2], p[1:-1, 2:]])
        else:
            d = np.maximum.reduce([p[i0:i0 + h, j0:j0 + w] for i0 in range(3) for j0 in range(3)])
    # soften the edge a little
    p = np.pad(d, 1)
    d = (p[1:-1, 1:-1] * 4 + p[:-2, 1:-1] + p[2:, 1:-1] + p[1:-1, :-2] + p[1:-1, 2:]) / 8
    out = np.empty_like(px)
    for k in range(3):
        out[..., k] = px[..., k] * a + 1.0 * (1 - a)
    out[..., 3] = np.maximum(a, d)
    img.pixels = out.ravel().tolist()
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


def want(name):
    return not ONLY or name in ONLY


GIFTS = {
    'gift_red': (RED, GOLD, None), 'gift_green': (PINE, RED, None), 'gift_blue': (ICE, WHITE, None),
    'gift_grape': (GRAPE, GOLD, None), 'gift_pink': (PINK, WHITE, None), 'gift_gold': (GOLD, RED, None),
    'gift_cream': (CREAM, PINE, None), 'gift_teal': ('#14C8B8', PINK, None),
}
for name, (b, r, l) in GIFTS.items():
    if want(name):
        clear()
        gift(b, r, l)
        render(name, 3.9, target=(0, 0, 0.32), az=32, el=24)

for name, col in (('bow_red', RED), ('bow_gold', GOLD), ('bow_grape', GRAPE), ('bow_pine', PINE)):
    if want(name):
        clear()
        bow((0, 0, 0), 1.0, col, outline=0.04)
        render(name, 2.5, target=(0, 0, -0.28))

for name, (col, band) in {'bauble_red': (RED, GOLD), 'bauble_gold': (GOLD, RED), 'bauble_blue': (ICE, WHITE),
                          'bauble_green': (PINE, GOLD), 'bauble_pink': (PINK, WHITE), 'bauble_grape': (GRAPE, GOLD)}.items():
    if want(name):
        clear()
        bauble(col, band)
        render(name, 3.0, target=(0, 0, 0.2))

if want('candy_cane'):
    clear()
    pts = [(0.45, 0, -1.3 + i * 0.2) for i in range(10)] + bez((0.45, 0, 0.7), (0.45, 0, 1.45), (-0.55, 0, 1.45), (-0.55, 0, 0.55), 14)
    tube(pts, [0.2] * len(pts), WHITE, shade='#D5DDF5', seg=28)
    for i in range(1, len(pts) - 1, 2):
        d = (Vector(pts[i + 1]) - Vector(pts[i - 1])).normalized()
        bpy.ops.mesh.primitive_cylinder_add(radius=0.222, depth=0.21, location=pts[i], vertices=28)
        ob = bpy.context.object
        ob.rotation_euler = (Vector((0, 0, 1)).rotation_difference(d).to_euler())
        ob.rotation_euler.rotate_axis('X', math.radians(28))
        finish(ob, RED, outline=0)
    render('candy_cane', 3.5, target=(0, 0, 0.05), az=0)

if want('holly'):
    clear()
    for a, dx in ((-55, -0.55), (55, 0.55), (0, 0)):
        ang = math.radians(a)
        c = (math.sin(ang) * 0.75, 0.05, math.cos(ang) * 0.75 - (0.2 if a == 0 else 0.35))
        ball(c, (0.32, 0.08, 0.72), PINE, rot=(0, a, 0), shade=DPINE)
        ball((c[0], c[1] - 0.07, c[2]), (0.03, 0.03, 0.55), DPINE, rot=(0, a, 0), outline=0, shade=DPINE)
    for dx, dz in ((0, -0.42), (0.26, -0.2), (-0.26, -0.2)):
        ball((dx, -0.2, dz), (0.24, 0.24, 0.24), RED)
        ball((dx - 0.08, -0.42, dz + 0.1), (0.06, 0.03, 0.07), WHITE, outline=0, shade=WHITE)
    render('holly', 2.6, target=(0, 0, 0.05))

if want('star'):
    clear()
    star((0, 0, 0), 1.0, 0.48, 0.32, GOLD, shade=CARAMEL)
    render('star', 2.5)

if want('bell'):
    clear()
    prof = [(0.0, 1.0), (0.3, 0.98), (0.5, 0.9), (0.62, 0.7), (0.68, 0.4), (0.72, 0.1), (0.8, -0.2), (0.98, -0.45), (1.1, -0.55)]
    pts = [(0, 0, z) for r, z in prof]
    tube(pts, [max(r, 0.02) for r, z in prof], GOLD, shade=CARAMEL, seg=40)
    torus((0, 0, -0.55), 1.08, 0.07, GOLD, outline=0.04, shade=CARAMEL)
    ball((0, 0, -0.72), (0.24, 0.24, 0.24), CARAMEL)
    torus((0, 0, 1.12), 0.17, 0.05, GOLD, rot=(90, 0, 0), outline=0.03)
    ball((-0.3, -0.62, 0.35), (0.09, 0.04, 0.26), WHITE, rot=(0, -12, 0), outline=0, shade=WHITE)
    bow((0, -0.5, 0.95), 0.55, RED, outline=0.03)
    render('bell', 3.1, target=(0, 0, 0.2), az=0, el=6)

if want('tree'):
    clear()
    cone((0, 0, -1.25), 0.22, 0.22, 0.5, '#B5733C', verts=20)
    for i, (z, r, d) in enumerate(((-0.55, 1.15, 1.0), (0.1, 0.92, 0.95), (0.72, 0.66, 0.9))):
        cone((0, 0, z), r, 0.12, d, PINE if i % 2 == 0 else '#2FC777', shade=DPINE)
        for k in range(5):  # snow dabs + baubles on the rim
            a = k / 5 * math.tau + i * 0.7
            x, y = math.cos(a) * r * 0.86, math.sin(a) * r * 0.86
            if y < 0.3:
                ball((x, y, z - d * 0.42), (0.11, 0.11, 0.11), (RED, GOLD, ICE, PINK)[(k + i) % 4], outline=0.03)
    star((0, -0.02, 1.42), 0.36, 0.17, 0.12, GOLD, shade=CARAMEL, outline=0.03)
    render('tree', 3.5, target=(0, 0, 0.1), el=10)

if want('snowman'):
    clear()
    ball((0, 0, -0.75), (0.85, 0.8, 0.78), WHITE, shade='#D5DDF5')
    ball((0, 0, 0.35), (0.6, 0.58, 0.56), WHITE, shade='#D5DDF5')
    for sx in (-1, 1):
        ball((sx * 0.22, -0.52, 0.48), (0.07, 0.04, 0.09), INK, outline=0, shade=INK)
        ball((sx * 0.38, -0.44, 0.26), (0.11, 0.04, 0.07), '#FF9EC0', outline=0, shade='#FF9EC0')
    cone((0, -0.72, 0.34), 0.09, 0.0, 0.4, '#FF8A1F', outline=0.025).rotation_euler = Euler((math.radians(90), 0, 0))
    torus((0, 0, -0.08), 0.5, 0.15, RED, outline=0.04)
    tube([(0.3, -0.45, -0.1), (0.4, -0.5, -0.5), (0.36, -0.5, -0.8)], [0.14, 0.15, 0.16], RED, flat=0.4)
    cone((0, 0, 1.12), 0.4, 0.36, 0.5, GRAPE)
    cone((0, 0, 0.86), 0.62, 0.62, 0.08, GRAPE)
    for z in (-0.5, -0.8):
        ball((0, -0.8, z), (0.07, 0.04, 0.07), INK, outline=0, shade=INK)
    render('snowman', 3.6, target=(0, 0, -0.08), az=-10, el=5)
print('ALL PROPS DONE')
