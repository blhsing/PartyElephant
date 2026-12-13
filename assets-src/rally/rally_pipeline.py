"""Rally asset pipeline runner (Blender side). Run only through tools\\run_blender.ps1 (see build.ps1).

    blender -b --factory-startup --python rally_pipeline.py -- [--no-render] [--outdir DIR] [--previews DIR] script1.py script2.py ...

Contract for an asset script (assets-src/rally/<name>.py):
    ASSET  = "car_dasher"        # output base name; also the name of the root Empty
    BUDGET = 2500                # max vertices (see README for how they are counted)
    def build(): ...             # builds into the current (empty) scene; every object must end up under the root Empty
                                 # named ASSET (use rally_common.new_root(ASSET) and parent to it)
For each script this runner: resets to an empty scene, calls build(), saves <outdir>/<ASSET>.blend, exports
<outdir>/<ASSET>.glb (modifiers applied, glTF +Y up), counts vertices and renders front / side / top / 3-quarter previews
(Workbench, flat light, plain background) plus a 2x2 contact sheet into the previews folder.
The last line per asset is machine readable:  RESULT {json}
"""
import sys, os, json, struct, importlib.util, traceback, math

import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
PYLIBS = r"C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs"
if os.path.isdir(PYLIBS):
    sys.path.append(PYLIBS)


def parse_args():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    o = {'render': True, 'outdir': os.path.join(HERE, '_build'),
         'previews': os.path.abspath(os.path.join(HERE, '..', '..', '.local', 'astra', 'rally_previews')), 'scripts': [],
         'views': None, 'res': (960, 720), 'samples': 48, 'outline': False, 'tint': None, 'suffix': '', 'tints': [], 'textures': True}
    i = 0
    while i < len(argv):
        a = argv[i]
        if a == '--no-render':
            o['render'] = False
        elif a == '--outdir':
            i += 1; o['outdir'] = os.path.abspath(argv[i])
        elif a == '--views':
            i += 1; o['views'] = argv[i].split(',')
        elif a == '--res':
            i += 1; o['res'] = tuple(int(t) for t in argv[i].split('x'))
        elif a == '--samples':
            i += 1; o['samples'] = int(argv[i])
        elif a == '--no-textures':
            o['textures'] = False
        elif a == '--outline':
            o['outline'] = True
        elif a == '--tints':
            i += 1; o['tints'] = argv[i].split(',')
        elif a == '--tint':
            i += 1; o['tint'] = argv[i]
        elif a == '--suffix':
            i += 1; o['suffix'] = argv[i]
        elif a == '--previews':
            i += 1; o['previews'] = os.path.abspath(argv[i])
        else:
            o['scripts'].append(os.path.abspath(a))
        i += 1
    return o


def load_module(path):
    name = 'rallyasset_' + os.path.splitext(os.path.basename(path))[0]
    spec = importlib.util.spec_from_file_location(name, path)
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def mesh_objects():
    return [o for o in bpy.context.scene.objects if o.type == 'MESH']


def count_verts():
    dg = bpy.context.evaluated_depsgraph_get()
    total, per = 0, {}
    for o in mesh_objects():
        e = o.evaluated_get(dg)
        m = e.to_mesh()
        n = len(m.vertices)
        e.to_mesh_clear()
        per[o.name] = n
        total += n
    return total, per


def glb_vert_count(path):
    with open(path, 'rb') as f:
        data = f.read()
    jlen = struct.unpack_from('<I', data, 12)[0]
    js = json.loads(data[20:20 + jlen].decode('utf8'))
    n = 0
    for me in js.get('meshes', []):
        for pr in me['primitives']:
            n += js['accessors'][pr['attributes']['POSITION']]['count']
    return n


def world_bounds():
    dg = bpy.context.evaluated_depsgraph_get()
    mn = Vector((1e9, 1e9, 1e9)); mx = Vector((-1e9, -1e9, -1e9))
    for o in mesh_objects():
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            for k in range(3):
                mn[k] = min(mn[k], w[k]); mx[k] = max(mx[k], w[k])
    return mn, mx


def sync_display_colors():
    """Workbench 'material' colour mode reads Material.diffuse_color, so copy it from the Principled base colour."""
    for m in bpy.data.materials:
        if m.use_nodes and m.node_tree:
            for n in m.node_tree.nodes:
                if n.type == 'BSDF_PRINCIPLED':
                    m.diffuse_color = tuple(n.inputs['Base Color'].default_value)
                    break
                if n.type == 'EMISSION':
                    m.diffuse_color = tuple(n.inputs['Color'].default_value)


def setup_render(w, h):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.render.resolution_x, sc.render.resolution_y = w, h
    sc.render.film_transparent = False
    sc.display_settings.display_device = 'sRGB'
    try:
        sc.view_settings.view_transform = 'Standard'
    except Exception:
        pass
    sh = sc.display.shading
    sh.light = 'STUDIO'
    sh.studio_light = 'Default'
    sh.color_type = 'MATERIAL'
    sh.show_cavity = False
    sh.show_shadows = False
    sh.show_object_outline = True
    sh.object_outline_color = (0.23, 0.14, 0.28)
    sh.background_type = 'WORLD' if hasattr(sh, 'background_type') else None
    sc.display.render_aa = '8'
    if sc.world is None:
        sc.world = bpy.data.worlds.new('W')
    sc.world.color = (0.80, 0.83, 0.90)
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGB'


VIEWS = {  # name: (direction from centre to camera, ortho?)
    'front': (Vector((0, -1, 0)), True),
    'side': (Vector((1, 0, 0)), True),
    'top': (Vector((0, 0, 1)), True),
    '3q': (Vector((-0.75, -0.9, 0.55)), False),
}


def render_views(name, prevdir):
    os.makedirs(prevdir, exist_ok=True)
    sc = bpy.context.scene
    mn, mx = world_bounds()
    ctr = (mn + mx) / 2
    size = mx - mn
    rad = max(size.length / 2, 0.01)
    cam_data = bpy.data.cameras.new('cam')
    cam = bpy.data.objects.new('cam', cam_data)
    sc.collection.objects.link(cam)
    sc.camera = cam
    files = []
    for vname, (d, ortho) in VIEWS.items():
        d = d.normalized()
        cam.location = ctr + d * rad * 6
        look = (ctr - cam.location).normalized()
        up = Vector((0, 1, 0)) if abs(look.z) > 0.99 else Vector((0, 0, 1))
        cam.rotation_euler = look.to_track_quat('-Z', 'Y').to_euler()
        if abs(look.z) > 0.99:  # top view: keep +Y up in the image
            cam.rotation_euler = (0, 0, 0)
            cam.location = ctr + Vector((0, 0, rad * 6))
        if ortho:
            cam_data.type = 'ORTHO'
            ext = {'front': max(size.x, size.z * 4 / 3), 'side': max(size.y, size.z * 4 / 3), 'top': max(size.x, size.y * 4 / 3)}[vname]
            cam_data.ortho_scale = max(ext, 0.05) * 1.25
        else:
            cam_data.type = 'PERSP'
            cam_data.lens = 50
            cam_data.sensor_width = 36
            dist = rad * 3.2
            cam.location = ctr + d * dist
            cam.rotation_euler = (ctr - cam.location).normalized().to_track_quat('-Z', 'Y').to_euler()
        cam_data.clip_start = 0.01
        cam_data.clip_end = rad * 40 + 50
        fp = os.path.join(prevdir, f'{name}_{vname}.png')
        sc.render.filepath = fp
        bpy.ops.render.render(write_still=True)
        files.append(fp)
    bpy.data.objects.remove(cam)
    # contact sheet
    sheet = os.path.join(prevdir, f'{name}_sheet.png')
    try:
        from PIL import Image, ImageDraw
        ims = [Image.open(f) for f in files]
        w, h = ims[0].size
        out = Image.new('RGB', (w * 2, h * 2), (205, 212, 230))
        for i, im in enumerate(ims):
            out.paste(im, ((i % 2) * w, (i // 2) * h))
        dr = ImageDraw.Draw(out)
        for i, v in enumerate(VIEWS):
            dr.text(((i % 2) * w + 8, (i // 2) * h + 6), v, fill=(58, 35, 72))
        out.save(sheet)
    except Exception as e:
        print('contact sheet failed:', e)
        sheet = None
    return files, sheet


def process(path, o):
    res = {'script': os.path.basename(path), 'ok': False}
    try:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        mod = load_module(path)
        name, budget = mod.ASSET, int(mod.BUDGET)
        res.update(asset=name, budget=budget)
        mod.build()
        root = bpy.data.objects.get(name)
        if root is None or root.type != 'EMPTY':
            raise RuntimeError(f'no root Empty named {name}')
        orphans = [x.name for x in bpy.context.scene.objects if x is not root and x.parent is None]
        if orphans:
            raise RuntimeError(f'objects not parented under the root: {orphans}')
        if o['textures'] and getattr(mod, 'TEXTURES', True):
            import rally_texture
            res['tex_classes'] = sorted(set(rally_texture.texturize(getattr(mod, 'TEX_RES', 1024 if name.startswith(('car_', 'wk_santa', 'wk_toy', 'wk_christmas')) else 512)).values()))
        sync_display_colors()
        total, per = count_verts()
        res.update(verts=total, per_object=per)
        os.makedirs(o['outdir'], exist_ok=True)
        blend = os.path.join(o['outdir'], name + '.blend')
        glb = os.path.join(o['outdir'], name + '.glb')
        bpy.ops.wm.save_as_mainfile(filepath=blend)
        bpy.ops.object.select_all(action='DESELECT')
        for x in bpy.context.scene.objects:
            x.select_set(True)
        anim = bool(getattr(mod, 'ANIMATED', False))
        extra = {}
        if anim:
            # one looping clip named after the scene (a "_loop" suffix makes Godot import it looping)
            bpy.context.scene.name = getattr(mod, 'CLIP', 'fly_loop')
            extra = dict(export_animation_mode='SCENE', export_anim_scene_split_object=False, export_force_sampling=True, export_frame_range=True,
                         export_optimize_animation_size=True)
        bpy.ops.export_scene.gltf(filepath=glb, export_format='GLB', use_selection=True, export_apply=True,
                                  export_yup=True, export_materials='EXPORT', export_cameras=False, export_lights=False,
                                  export_animations=anim, export_extras=False, export_attributes=False,
                                  export_image_format='AUTO', **extra)
        res['glb_verts'] = glb_vert_count(glb)
        res['glb_bytes'] = os.path.getsize(glb)
        mn, mx = world_bounds()
        res['bbox_min'] = [round(v, 3) for v in mn]
        res['bbox_max'] = [round(v, 3) for v in mx]
        res['objects'] = sorted(x.name for x in bpy.context.scene.objects)
        res['materials'] = sorted(m.name for m in bpy.data.materials)
        res['budget_ok'] = total <= budget
        missing = [o.name for o in mesh_objects() if not o.data.materials or any(s.material is None for s in o.material_slots)]
        res['missing_materials'] = missing
        res['glb_ok'] = res['glb_verts'] <= res['budget']
        res['valid'] = bool(res['budget_ok'] and res['glb_ok'] and not missing)
        man = dict(getattr(mod, 'MANIFEST', {}) or {})
        man.update({'asset': name, 'glb': name + '.glb', 'vertices': res['glb_verts'], 'budget': budget,
                    'measured_min': res['bbox_min'], 'measured_max': res['bbox_max'],
                    'measured_size': [round(res['bbox_max'][i] - res['bbox_min'][i], 3) for i in range(3)],
                    'animated_objects': sorted(x.name for x in bpy.context.scene.objects if x.type == 'MESH' and x.name.split('.')[0].split('_')[0] in
                                               ('Spin', 'Arm', 'Piston', 'Barrel', 'Lid', 'LeafL', 'LeafR', 'Leaf', 'Belt', 'Blade', 'Reel', 'Rotor', 'Platform', 'Pad', 'Gear', 'Clapper', 'Shard', 'ChainL', 'ChainR', 'Boot')),
                    'texture_classes': res.get('tex_classes', [])})
        wheels = {}
        for x in bpy.context.scene.objects:
            if x.type == 'MESH' and x.name.startswith('Wheel_'):
                d = x.dimensions
                wheels[x.name] = {'radius': round(max(d.y, d.z) / 2, 3), 'width': round(d.x, 3), 'origin_local_z': round(x.matrix_world.translation.z, 3)}
        if wheels:
            man['wheels'] = wheels
            man['wheel_radius'] = max(w['radius'] for w in wheels.values())
            man['wheel_note'] = 'Wheel_* objects: origin at the axle centre, spin about local X (glTF X); Steer_FL/FR empties are the steering pivots (rotate about Blender Z = glTF Y); brake calipers belong to the body.'
        man['sockets'] = sorted(x.name for x in bpy.context.scene.objects if x.type == 'EMPTY' and x.name in ('DriverSeat', 'SteeringGrip', 'Seat', 'Exhaust', 'Steer_FL', 'Steer_FR'))
        with open(os.path.join(o['outdir'], name + '.manifest.json'), 'w') as fh:
            json.dump(man, fh, indent=1)
        if o['render']:
            import rally_render
            rally_render.setup(o['res'][0], o['res'][1], o['samples'], o['outline'])
            if o['tint']:
                rally_render.tint_slot(o['tint'])
            views = o['views'] or (['hero', 'rear', 'side', 'front'] if name.startswith('car_') else ['hero', 'rear'])
            res['previews'] = rally_render.render(name, o['previews'], views, o['suffix'])
            for t in o['tints']:
                rally_render.tint_slot(t)
                rally_render.render(name, o['previews'], ['hero'], '_tint' + t)
        res['ok'] = True
    except Exception as e:
        res['error'] = f'{type(e).__name__}: {e}'
        traceback.print_exc()
    print('RESULT ' + json.dumps(res))
    sys.stdout.flush()
    return res


def main():
    o = parse_args()
    for p in o['scripts']:
        process(p, o)


main()
