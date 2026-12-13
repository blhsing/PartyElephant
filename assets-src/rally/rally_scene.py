"""Composite hero renders from the exported GLBs (Blender, run through tools\\run_blender.ps1 via scene.ps1).

  blender -b --factory-startup --python rally_scene.py -- <scene> <out.png> [WxH] [samples]
Scenes: santa (the Santa landmark assembled from its pieces, seen from the approach), pack (36 karts on a road, six models x six slot colours,
with firs and presents), roadside (bakery, drawbridge area, lodge, trees, terrain pieces). GLBs come from assets-src/rally/_build.
"""
import sys, os, math, random
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
BUILD = os.path.join(HERE, "_build")
sys.path.insert(0, HERE)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def set_tint(m, tint):
    """Multiply the body base colour (texture) by the team tint, through a TintMix node (made if the importer folded it away)."""
    from rally_common import linear
    nt = m.node_tree
    b = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    col = list(linear(tint))
    mix = nt.nodes.get("TintMix")
    if mix is None:   # the glTF importer folds baseColorFactor into a multiply Mix node: reuse it and overwrite its colour
        lk = next((l for l in nt.links if l.to_socket == b.inputs['Base Color']), None)
        if lk is not None and lk.from_node.type in ('MIX', 'MIX_RGB'):
            node = lk.from_node
            free = [s for s in (node.inputs[6], node.inputs[7]) if not s.is_linked] if node.type == 'MIX' else [s for s in (node.inputs[1], node.inputs[2]) if not s.is_linked]
            if free:
                free[0].default_value = col
                return
    if mix is None:
        link = next((l for l in nt.links if l.to_socket == b.inputs['Base Color']), None)
        src = link.from_socket if link else None
        base = list(b.inputs['Base Color'].default_value)
        mix = nt.nodes.new('ShaderNodeMix'); mix.name = "TintMix"; mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'
        mix.inputs[0].default_value = 1.0
        if src is not None:
            nt.links.new(src, mix.inputs[6])
        else:
            mix.inputs[6].default_value = base
        nt.links.new(mix.outputs[2], b.inputs['Base Color'])
        mix.inputs[7].default_value = col
    else:
        mix.inputs[7].default_value = col


def load(name, loc=(0, 0, 0), rot=0.0, scale=1.0, tint=None):
    """Import _build/<name>.glb; returns the list of new objects (glTF import: Y up converted to Z up by the importer)."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(BUILD, name + ".glb"))
    new = [o for o in bpy.data.objects if o not in before]
    roots = [o for o in new if o.parent is None]
    holder = bpy.data.objects.new("H_" + name, None)
    bpy.context.scene.collection.objects.link(holder)
    for r in roots:
        r.parent = holder
    holder.location = loc
    holder.rotation_euler = (0, 0, rot)
    holder.scale = (scale,) * 3
    if tint:
        for o in new:
            if o.type == 'MESH':
                for i, s in enumerate(o.material_slots):
                    if s.material and s.material.name.startswith("SLOT_BODY"):
                        m = s.material.copy(); m.name = "SLOT_BODY." + tint
                        set_tint(m, tint)
                        o.material_slots[i].material = m
    return holder, new


def world(sun_deg=(52, 0, 35), energy=3.5, sky=(0.62, 0.72, 0.9)):
    sc = bpy.context.scene
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
    bg = w.node_tree.nodes["Background"]; bg.inputs[0].default_value = sky + (1,); bg.inputs[1].default_value = 1.0
    sun = bpy.data.lights.new("sun", 'SUN'); sun.energy = energy; sun.angle = math.radians(3)
    so = bpy.data.objects.new("sun", sun); sc.collection.objects.link(so)
    so.rotation_euler = tuple(math.radians(a) for a in sun_deg)
    fill = bpy.data.lights.new("fill", 'SUN'); fill.energy = 0.8; fill.color = (1.0, 0.8, 0.6)
    fo = bpy.data.objects.new("fill", fill); sc.collection.objects.link(fo); fo.rotation_euler = (math.radians(60), 0, math.radians(-120))


def ground(size=600, colour=(0.82, 0.86, 0.95), road=None):
    bpy.ops.mesh.primitive_plane_add(size=size, location=(0, 0, -0.02))
    g = bpy.context.object; m = bpy.data.materials.new("Snow"); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value = colour + (1,); b.inputs["Roughness"].default_value = .9
    g.data.materials.append(m)
    if road:
        w, l = road
        bpy.ops.mesh.primitive_plane_add(size=1, location=(0, 0, 0)); r = bpy.context.object; r.scale = (w, l, 1)
        rm = bpy.data.materials.new("Road"); rm.use_nodes = True
        rb = rm.node_tree.nodes["Principled BSDF"]; rb.inputs["Base Color"].default_value = (0.09, 0.09, 0.11, 1); rb.inputs["Roughness"].default_value = .8
        r.data.materials.append(rm)


def camera(loc, target, lens=40):
    cd = bpy.data.cameras.new("cam"); cd.lens = lens; cd.clip_end = 3000
    co = bpy.data.objects.new("cam", cd); bpy.context.scene.collection.objects.link(co)
    co.location = loc
    co.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.scene.camera = co


def setup_render(w, h, samples):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = samples; sc.cycles.use_denoising = True
    sc.render.resolution_x = w; sc.render.resolution_y = h; sc.render.film_transparent = False
    try:
        sc.view_settings.view_transform = 'Khronos PBR Neutral'
    except Exception:
        pass


def scene_santa():
    for n in ("wk_santa_body", "wk_santa_boots", "wk_santa_belt_ramp", "wk_santa_sack_tunnel", "wk_santa_chimney", "wk_santa_wave_arm", "wk_santa_sleeve_arm"):
        if os.path.exists(os.path.join(BUILD, n + ".glb")):
            load(n)
    ground(1200)
    world((45, 0, 30))
    camera((-75, -170, 38), (0, -25, 22), 34)


def scene_pack():
    rng = random.Random(4)
    cars = ["car_dasher", "car_gingersnap", "car_snowplow", "car_comet_sled", "car_windup", "car_big_stocking"]
    import colorsys
    cols = []
    for h in range(36):
        r, g, bl = colorsys.hsv_to_rgb((h * 0.618034) % 1.0, 0.85 if h % 3 else 0.55, 1.0 if h % 2 else 0.85)
        cols.append("%02X%02X%02X" % (int(r * 255), int(g * 255), int(bl * 255)))
    ground(400, road=(30, 260))
    for i in range(36):
        row, col = divmod(i, 4)
        x = -4.5 + col * 3.0 + rng.uniform(-.25, .25) - (1.2 if row % 2 else 0)
        y = -row * 5.2 + rng.uniform(-.5, .5)
        load(cars[i % 6], (x, y, 0), rot=math.pi + rng.uniform(-.06, .06), tint=cols[i])
    for k in range(10):
        n = ["deco_fir_large", "deco_fir_medium", "wk_fir_large_b", "wk_fir_large_c"][k % 4]
        for sgn in (-1, 1):
            if os.path.exists(os.path.join(BUILD, n + ".glb")):
                load(n, (sgn * rng.uniform(18, 24), -k * 5.2 - rng.uniform(0, 3), 0), rot=rng.uniform(0, 6.28), scale=rng.uniform(1.4, 2.2))
    if os.path.exists(os.path.join(BUILD, "deco_present_pile.glb")):
        load("deco_present_pile", (-13, 2, 0), scale=1.6); load("deco_present_pile", (13, -25, 0), rot=1.0, scale=1.6)
    world((40, 0, 40))
    camera((0, 30, 10), (0, -14, 0.5), 48)


def scene_roadside():
    ground(500, road=(16, 200))
    spec = [("wk_gingerbread_bakery", (-34, -10, 0), -1.57, 1), ("wk_lake_lodge", (34, -40, 0), 1.57, 1), ("wk_toy_factory", (-70, -70, 0), -1.4, 1),
            ("wk_drawbridge", (0, -8, 0), 0, 1), ("wk_sign_fork_oven_express", (-11, 20, 0), 0.2, 1), ("wk_cliff_face", (40, 30, 0), 1.57, 1.3),
            ("wk_embankment_snow", (-14, 30, 0), 0, 1), ("wk_fir_large_lit", (-20, 12, 0), 0, 2.0), ("wk_fir_large_b", (-24, 22, 0), 1, 2.4),
            ("wk_fir_large_c", (22, 12, 0), 2, 2.2), ("deco_fir_large", (26, 24, 0), 3, 2.5), ("wk_portal_oven", (0, -60, 0), 0, 1), ("wk_trestle_bridge", (0, -90, 0), 0, 1)]
    for n, loc, rot, s in spec:
        if os.path.exists(os.path.join(BUILD, n + ".glb")):
            load(n, loc, rot, s)
    for i in range(4):
        load("car_" + ["dasher", "snowplow", "comet_sled", "windup"][i], (-3 + (i % 2) * 5, 6 - i * 6, 0), rot=math.pi, tint=["F2364B", "FFC93C", "38B6FF", "8B4DFF"][i])
    world((42, 0, 50)); camera((-40, 70, 28), (0, -30, 6), 40)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:]
    scene, out = argv[0], os.path.abspath(argv[1])
    w, h = (int(v) for v in (argv[2] if len(argv) > 2 else "1600x900").split("x"))
    samples = int(argv[3]) if len(argv) > 3 else 48
    reset()
    globals()["scene_" + scene]()
    setup_render(w, h, samples)
    bpy.context.scene.render.filepath = out
    bpy.ops.render.render(write_still=True)
    print("RENDERED", out)


main()
