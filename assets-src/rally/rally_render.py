"""Jingle Rally beauty renders (Blender Cycles, CPU). Imported by rally_pipeline.py; also usable on its own.

One consistent studio for every asset: a neutral lilac-grey floor that fades to the edge, a big soft key softbox (front
left, high), a cool rim light behind, a low warm fill, an even sky for ambient. Cycles gives real glossy highlights,
soft contact shadows and clear coat, which the old Workbench previews could not show. Outline hulls (*_Outline) are
hidden by default (they are an inverted hull that the game draws with front-face culling).

Views: hero (front-left three-quarter, the standard), rear (rear-right three-quarter), side, front, top.
"""
import math
import bpy
from mathutils import Vector

VIEWS = {  # name: (direction from the centre to the camera, orthographic?)
    'hero': (Vector((0.78, -1.0, 0.52)), False),
    'rear': (Vector((-0.8, 1.0, 0.5)), False),
    'side': (Vector((1.0, 0.0, 0.10)), True),
    'front': (Vector((0.0, -1.0, 0.12)), True),
    'top': (Vector((0.0, 0.0, 1.0)), True),
}
SAMPLES = 48


def _bounds(root_filter=None):
    mn = Vector((1e9, 1e9, 1e9)); mx = Vector((-1e9, -1e9, -1e9))
    for o in bpy.context.scene.objects:
        if o.type != 'MESH' or o.name.endswith('_Outline') or o.get('studio'):
            continue
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            for k in range(3):
                mn[k] = min(mn[k], w[k]); mx[k] = max(mx[k], w[k])
    return mn, mx


def _node_floor(mat, rad):
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bs = nt.nodes.new("ShaderNodeBsdfPrincipled")
    tc = nt.nodes.new("ShaderNodeTexCoord")
    ln = nt.nodes.new("ShaderNodeVectorMath"); ln.operation = "LENGTH"
    mt = nt.nodes.new("ShaderNodeMath"); mt.operation = "MULTIPLY"
    mt.inputs[1].default_value = rad * 40
    mp = nt.nodes.new("ShaderNodeMapRange")
    mp.inputs["From Min"].default_value = rad * 1.2
    mp.inputs["From Max"].default_value = rad * 7.0
    cr = nt.nodes.new("ShaderNodeMix"); cr.data_type = "RGBA"
    cr.inputs["A"].default_value = (0.58, 0.60, 0.72, 1)
    cr.inputs["B"].default_value = (0.20, 0.20, 0.30, 1)
    nt.links.new(tc.outputs["Object"], ln.inputs[0])
    nt.links.new(ln.outputs["Value"], mt.inputs[0])
    nt.links.new(mt.outputs["Value"], mp.inputs["Value"])
    nt.links.new(mp.outputs["Result"], cr.inputs["Factor"])
    nt.links.new(cr.outputs["Result"], bs.inputs["Base Color"])
    bs.inputs["Roughness"].default_value = 0.55
    nt.links.new(bs.outputs["BSDF"], out.inputs["Surface"])


def setup(width=960, height=720, samples=SAMPLES, outline=False):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = samples
    sc.cycles.use_denoising = True
    try:
        sc.cycles.denoiser = 'OPENIMAGEDENOISE'
    except Exception:
        pass
    sc.cycles.max_bounces = 6
    sc.cycles.glossy_bounces = 4
    sc.cycles.sample_clamp_indirect = 8
    sc.render.resolution_x, sc.render.resolution_y = width, height
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = False
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGB'
    sc.display_settings.display_device = 'sRGB'
    try:
        sc.view_settings.view_transform = 'Khronos PBR Neutral'
        sc.view_settings.look = 'None'
    except Exception:
        try:
            sc.view_settings.view_transform = 'Filmic'
        except Exception:
            pass
    # world: soft sky, slightly warm below
    w = bpy.data.worlds.new('Studio')
    w.use_nodes = True
    nt = w.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputWorld')
    bg = nt.nodes.new('ShaderNodeBackground')
    tc = nt.nodes.new('ShaderNodeTexCoord')
    sep = nt.nodes.new('ShaderNodeSeparateXYZ')
    mp = nt.nodes.new('ShaderNodeMapRange')
    mp.inputs['From Min'].default_value = -0.3; mp.inputs['From Max'].default_value = 0.9
    mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'
    mix.inputs['A'].default_value = (0.62, 0.58, 0.66, 1)
    mix.inputs['B'].default_value = (0.70, 0.82, 1.0, 1)
    nt.links.new(tc.outputs['Generated'], sep.inputs[0])
    nt.links.new(sep.outputs['Z'], mp.inputs['Value'])
    nt.links.new(mp.outputs['Result'], mix.inputs['Factor'])
    nt.links.new(mix.outputs['Result'], bg.inputs['Color'])
    bg.inputs['Strength'].default_value = 0.6
    nt.links.new(bg.outputs['Background'], out.inputs['Surface'])
    sc.world = w
    # floor
    mn, mx = _bounds()
    ctr = (mn + mx) / 2
    rad = max((mx - mn).length / 2, 0.05)
    bpy.ops.mesh.primitive_plane_add(size=1, location=(ctr.x, ctr.y, mn.z - 0.001))
    fl = bpy.context.active_object
    fl.name = 'StudioFloor'; fl['studio'] = True
    fl.scale = (rad * 40, rad * 40, 1)
    fm = bpy.data.materials.new('StudioFloor'); fm.use_nodes = True
    _node_floor(fm, rad)
    fl.data.materials.append(fm)
    # lights
    def area(name, loc, size, energy, color, shape='RECTANGLE', size_y=None):
        ld = bpy.data.lights.new(name, 'AREA')
        ld.shape = shape
        ld.size = size
        if size_y is not None:
            ld.size_y = size_y
        ld.energy = energy
        ld.color = color
        lo = bpy.data.objects.new(name, ld)
        lo['studio'] = True
        sc.collection.objects.link(lo)
        lo.location = ctr + Vector(loc) * rad
        lo.rotation_euler = (ctr - lo.location).to_track_quat('-Z', 'Y').to_euler()
        return lo
    k = rad * rad
    area('Key', (-3.0, -3.6, 4.2), rad * 3.2, 620 * k, (1.0, 0.95, 0.88), size_y=rad * 2.0)
    area('Rim', (3.4, 3.6, 2.4), rad * 1.4, 800 * k, (0.75, 0.88, 1.0), size_y=rad * 2.6)
    area('Fill', (3.6, -3.0, 1.2), rad * 3.0, 110 * k, (1.0, 0.86, 0.80))
    area('Top', (0.0, 0.2, 5.5), rad * 2.5, 170 * k, (1.0, 1.0, 1.0))
    for o in bpy.context.scene.objects:
        if o.name.endswith('_Outline'):
            o.hide_render = not outline


def tint_slot(hex_rgb):
    from rally_common import linear, _paint, SPECIAL
    mat = bpy.data.materials.get('SLOT_BODY')
    if mat is not None:
        mix = mat.node_tree.nodes.get('TintMix') if mat.use_nodes else None
        if mix is not None:
            mix.inputs[7].default_value = linear(hex_rgb)
        else:
            _paint(mat, hex_rgb, *SPECIAL['Slot'][2:])


def render(name, prevdir, views, suffix=''):
    import os
    os.makedirs(prevdir, exist_ok=True)
    sc = bpy.context.scene
    mn, mx = _bounds()
    ctr = (mn + mx) / 2
    size = mx - mn
    rad = max(size.length / 2, 0.05)
    cam_data = bpy.data.cameras.new('cam')
    cam = bpy.data.objects.new('cam', cam_data)
    sc.collection.objects.link(cam)
    sc.camera = cam
    files = []
    aspect = sc.render.resolution_x / sc.render.resolution_y
    for v in views:
        d, ortho = VIEWS[v]
        d = d.normalized()
        cam_data.clip_start = 0.01
        cam_data.clip_end = rad * 60 + 50
        if ortho:
            cam_data.type = 'ORTHO'
            cam.location = ctr + d * rad * 8
            ext = {'side': (size.y, size.z), 'front': (size.x, size.z), 'top': (size.x, size.y)}[v]
            cam_data.ortho_scale = max(ext[0], ext[1] * aspect, 0.05) * 1.2
            if v == 'top':
                cam.rotation_euler = (0, 0, 0)
                cam.location = ctr + Vector((0, 0, rad * 8))
            else:
                cam.rotation_euler = (ctr - cam.location).normalized().to_track_quat('-Z', 'Y').to_euler()
        else:
            cam_data.type = 'PERSP'
            cam_data.lens = 55
            cam_data.sensor_width = 36
            vfov = 2 * math.atan(18 / 55 / aspect)
            dist = rad / math.sin(min(vfov, 2 * math.atan(18 / 55)) / 2) * 1.02
            cam.location = ctr + d * dist
            cam.rotation_euler = (ctr - cam.location).normalized().to_track_quat('-Z', 'Y').to_euler()
        fp = os.path.join(prevdir, f'{name}_{v}{suffix}.png')
        sc.render.filepath = fp
        bpy.ops.render.render(write_still=True)
        files.append(fp)
    bpy.data.objects.remove(cam)
    return files
