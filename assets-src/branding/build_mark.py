# Party Elephant - mascot mark "Pao" (派派): a baby party elephant with a Santa hat, holding a gift in its trunk.
# Built from primitives in Blender (no AI image generation), toon shaded like the avatars, rendered with a
# transparent background.  Run through tools\run_blender.ps1:
#   run_blender.ps1 -b --factory-startup --python assets-src\branding\build_mark.py
# Output: assets-src/branding/_build/mark_1024.png (head mark) ; compose.py turns it into the logo and the icons.
import bpy, math, os, sys
from mathutils import Vector, Euler, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '_build')
os.makedirs(OUT, exist_ok=True)
for coll in (bpy.data.objects, bpy.data.meshes, bpy.data.materials, bpy.data.lights, bpy.data.cameras):
    for x in list(coll):
        coll.remove(x)
sc = bpy.context.scene
KEY = Vector((-0.42, -0.62, 0.66)).normalized()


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
    mp = nt.nodes.new('ShaderNodeMapRange')          # dot -1..1 -> 0..1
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
    em.inputs['Color'].default_value = hexc('#3A2348')
    nt.links.new(em.outputs[0], out.inputs['Surface'])
    o.use_backface_culling = True
    return o


def finish(ob, col, outline=0.03, shade=None, thr=0.0, smooth=True):
    ob.data.materials.append(toon(col, shade, thr))
    if smooth:
        for p in ob.data.polygons:
            p.use_smooth = True
    if outline:
        ob.data.materials.append(ink())
        s = ob.modifiers.new('ol', 'SOLIDIFY')
        s.thickness = outline
        s.offset = 1.0
        s.use_flip_normals = True
        s.material_offset = 1
        s.use_rim = False
    return ob


def ball(loc, scale, col, rot=(0, 0, 0), outline=0.03, seg=48, **k):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=seg // 2, radius=1, location=loc)
    ob = bpy.context.object
    ob.scale = scale
    ob.rotation_euler = Euler([math.radians(a) for a in rot])
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return finish(ob, col, outline, **k)


def tube(pts, radii, col, outline=0.03, seg=20, **k):
    """swept round tube through pts with per-point radii (rounded end cap)."""
    verts, faces = [], []
    n = len(pts)
    pts = [Vector(p) for p in pts]
    prev = None
    for j, p in enumerate(pts):
        t = (pts[min(j + 1, n - 1)] - pts[max(j - 1, 0)]).normalized()
        nn = prev if prev is not None else Vector((1, 0, 0))
        nn = (nn - t * nn.dot(t)).normalized()
        prev = nn
        b = t.cross(nn)
        for i in range(seg):
            a = i / seg * math.tau
            verts.append(p + (nn * math.cos(a) + b * math.sin(a)) * radii[j])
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
    # make normals consistent / outward
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    return finish(ob, col, outline, **k)


def box(loc, scale, col, rot=(0, 0, 0), outline=0.03, bevel=0.06):
    bpy.ops.mesh.primitive_cube_add(size=2, location=loc)
    ob = bpy.context.object
    ob.scale = scale
    ob.rotation_euler = Euler([math.radians(a) for a in rot])
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bevel:
        bv = ob.modifiers.new('bv', 'BEVEL')
        bv.width = bevel
        bv.segments = 3
    return finish(ob, col, outline, smooth=False)


def bez(p0, p1, p2, p3, n):
    out = []
    for i in range(n + 1):
        t = i / n
        u = 1 - t
        out.append(tuple(u ** 3 * p0[k] + 3 * u * u * t * p1[k] + 3 * u * t * t * p2[k] + t ** 3 * p3[k] for k in range(3)))
    return out


BLUE, BLUE_S = '#8FD0FF', '#5E9BE6'
PINK = '#FF9EC0'
RED, WHITE, GOLD, GREEN = '#F2364B', '#FFFFFF', '#FFC93C', '#27B36A'

# ---- head (front = -Y)
ball((0, 0, 0), (1.0, 0.88, 0.92), BLUE, shade=BLUE_S)
# cheeks volume
for sx in (-1, 1):
    ball((sx * 0.50, -0.50, -0.38), (0.36, 0.30, 0.30), BLUE, shade=BLUE_S, outline=0)
    # ears: big round discs, tilted
    ball((sx * 1.22, 0.16, 0.10), (0.74, 0.16, 0.80), BLUE, rot=(0, sx * -8, sx * -18), shade=BLUE_S)
    ball((sx * 1.26, 0.04, 0.08), (0.50, 0.10, 0.56), PINK, rot=(0, sx * -8, sx * -18), outline=0)
    # eyes: tall glossy ovals with highlights
    ball((sx * 0.40, -0.80, 0.08), (0.135, 0.07, 0.20), '#3A2348', outline=0, shade='#3A2348')
    ball((sx * 0.40 - 0.045, -0.86, 0.16), (0.055, 0.03, 0.07), WHITE, outline=0, shade=WHITE)
    ball((sx * 0.40 + 0.05, -0.86, 0.0), (0.028, 0.02, 0.034), WHITE, outline=0, shade=WHITE)
    # blush
    ball((sx * 0.66, -0.66, -0.22), (0.17, 0.05, 0.10), PINK, outline=0, shade=PINK)
    # brows
    ball((sx * 0.40, -0.80, 0.40), (0.12, 0.04, 0.035), '#3A2348', rot=(0, sx * 14, 0), outline=0, shade='#3A2348')
# trunk: S-curve out of the face, curling up to the (viewer's) right, holding a gift
tr = bez((0, -0.78, -0.22), (0, -1.45, -0.55), (0.75, -1.25, -0.75), (0.98, -1.05, -0.18), 22)
rad = [0.30 - 0.14 * (i / 22) for i in range(23)]
tube(tr, rad, BLUE, shade=BLUE_S)
for i in (6, 10, 14):          # trunk wrinkles
    p = Vector(tr[i])
    d = (Vector(tr[i + 1]) - Vector(tr[i - 1])).normalized()
    bpy.ops.mesh.primitive_torus_add(major_radius=rad[i] * 1.0, minor_radius=0.022, location=p, major_segments=32,
                                     minor_segments=8)
    ob = bpy.context.object
    ob.rotation_euler = Vector((0, 0, 1)).rotation_difference(d).to_euler()
    finish(ob, BLUE_S, outline=0, shade=BLUE_S)
# smile under the trunk
ball((-0.26, -0.74, -0.52), (0.13, 0.05, 0.035), '#3A2348', rot=(0, -20, 0), outline=0, shade='#3A2348')
# gift on the trunk tip
g = Vector((1.02, -1.05, 0.22))
box(g, (0.27, 0.27, 0.24), RED, rot=(0, 10, 14))
box(g + Vector((0, 0, 0.0)), (0.285, 0.07, 0.25), GOLD, rot=(0, 10, 14), outline=0, bevel=0)
box(g + Vector((0, 0, 0.0)), (0.07, 0.285, 0.25), GOLD, rot=(0, 10, 14), outline=0, bevel=0)
for sx in (-1, 1):
    ball(g + Vector((sx * 0.13 + 0.04, 0, 0.33)), (0.14, 0.07, 0.09), GOLD, rot=(0, sx * -28 + 10, 14), outline=0.02)
ball(g + Vector((0.04, -0.02, 0.29)), (0.06, 0.06, 0.06), GOLD, outline=0)
# santa hat, tilted to the viewer's left
hat = bez((-0.18, 0.02, 0.62), (-0.30, 0.05, 1.45), (-0.95, 0.08, 1.62), (-1.30, 0.05, 1.02), 18)
hr = [0.74 - 0.60 * (i / 18) ** 0.8 for i in range(19)]
tube(hat, hr, RED)
bpy.ops.mesh.primitive_torus_add(major_radius=0.78, minor_radius=0.17, location=(-0.14, 0.02, 0.62), major_segments=48,
                                 minor_segments=16)
ob = bpy.context.object
ob.rotation_euler = Euler((math.radians(-6), math.radians(-12), 0))
ob.scale = (1.0, 0.92, 1.0)
finish(ob, WHITE, shade='#D5DDF5')
ball((-1.32, 0.03, 0.98), (0.20, 0.20, 0.20), WHITE, shade='#D5DDF5')
# holly on the hat band
for a in (-30, 35):
    ball((0.42, -0.66, 0.66), (0.09, 0.03, 0.17), GREEN, rot=(0, a + 20, 0), outline=0.015)
for dx, dz in ((0, 0), (0.09, -0.04), (-0.05, -0.08)):
    ball((0.42 + dx, -0.72, 0.62 + dz), (0.055, 0.055, 0.055), RED, outline=0)

# ---- render
sc.render.engine = 'BLENDER_EEVEE'
sc.render.film_transparent = True
sc.render.resolution_x = sc.render.resolution_y = 1024
sc.render.image_settings.file_format = 'PNG'
sc.render.image_settings.color_mode = 'RGBA'
sc.view_settings.view_transform = 'Standard'
try:
    sc.eevee.taa_render_samples = 64
except Exception:
    pass
cam = bpy.data.cameras.new('cam')
cam.type = 'ORTHO'
cam.ortho_scale = 3.7
co = bpy.data.objects.new('cam', cam)
sc.collection.objects.link(co)
sc.camera = co
target = Vector((-0.08, 0, 0.28))
a, e = math.radians(8), math.radians(4)
pos = target + Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e))) * 12
co.location = pos
co.rotation_euler = (target - pos).to_track_quat('-Z', 'Y').to_euler()
sc.render.filepath = os.path.join(OUT, 'mark_1024.png')
bpy.ops.render.render(write_still=True)
print('MARK DONE')
