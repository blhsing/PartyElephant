"""Kart fire and smoke flipbooks: Blender Mantaflow gas simulations rendered (Cycles) to 8 x 8 sprite sheets.

Run through the throttled wrapper (tools\\run_blender.ps1), never Blender directly:
    blender -b --factory-startup --python assets-src/fx/build_flipbooks.py -- <out dir> [name ...]
Out dir: game/assets/minigames/fx. Each effect writes <name>.png (RGBA, 1024 x 1024, 64 frames of 128 px, row-major from the top left).

Sheets (KartFireSmoke.cs uses them):
  fire_boost   boost exhaust flame puff: blue-white core burning into orange, then gone. RGB = glow on black (drawn additively), A = 1.
  fire_burst   backfire / explosion fireball: orange-yellow ball rolling up, glow on black (A = 1); its smoke is drawn with smoke_dark.
  smoke_light  light exhaust smoke: thin pale wisp (lit in game; tinted by the particle colour).
  smoke_dark   thick dark damage / crash smoke: dense billowing black-grey puff.
  smoke_tyre   burnout tyre smoke: dense white plume rolling low and wide.
Everything is simulated and rendered here; no image generation, no downloaded imagery.
"""
import bpy, os, sys, math, shutil, tempfile
import numpy as np

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = os.path.abspath(argv[0] if argv else '.')
ONLY = set(argv[1:])
CELL, GRID = 128, 8
SAMPLES = 32

EFFECTS = {
    # size: domain edge (m); res: voxels along it (x2 with noise); inflow: last emitting frame; vel: initial velocity (m/s);
    # frames: simulated frame range spread over the 64 cells
    'fire_boost': dict(size=1.3, res=64, flow='FIRE', inflow=3, vel=(0, 0, 1.0), r=.13, fuel=1.4, temp=2.2, burn=.8, flame_smoke=.0,
                       vort=.4, beta=1.3, alpha=0.0, dissolve=0, frames=(1, 40), ts=.5, fire=True, ramp='boost', smoke=False, emit=2.2),
    'fire_burst': dict(size=2.6, res=88, flow='BOTH', inflow=4, vel=(0, 0, .9), r=.22, fuel=2.0, temp=2.4, burn=.55, flame_smoke=1.6,
                       vort=.5, beta=.8, alpha=-.1, dissolve=20, frames=(1, 56), ts=.6, fire=True, ramp='burst', smoke=True, smoke_col=(.06, .05, .045), dens_k=40, emit=14.0),
    'smoke_light': dict(size=2.0, res=72, flow='SMOKE', inflow=4, vel=(0, 0, .6), r=.16, density=.6, temp=.5,
                        vort=.45, beta=.4, alpha=.2, dissolve=34, frames=(1, 56), ts=.8, fire=False, smoke=True, smoke_col=(.92, .92, .93), dens_k=14),
    'smoke_dark': dict(size=2.4, res=80, flow='SMOKE', inflow=6, vel=(0, 0, .7), r=.22, density=1.0, temp=.9,
                       vort=.6, beta=.55, alpha=.1, dissolve=46, frames=(1, 64), ts=.8, fire=False, smoke=True, smoke_col=(.07, .065, .06), dens_k=45),
    'smoke_tyre': dict(size=1.6, res=64, flow='SMOKE', inflow=6, vel=(1.2, 0, .2), r=.16, density=1.0, temp=.3, center=(-.4, 0, -.25),
                       vort=.5, beta=.25, alpha=.05, dissolve=50, frames=(1, 64), ts=.8, fire=False, smoke=True, smoke_col=(.95, .95, .96), dens_k=20),
}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def node(nt, kind, **kw):
    n = nt.nodes.new(kind)
    for k, v in kw.items():
        setattr(n, k, v)
    return n


def domain_material(e):
    m = bpy.data.materials.new('Gas')
    m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = node(nt, 'ShaderNodeOutputMaterial')
    pv = node(nt, 'ShaderNodeVolumePrincipled')
    nt.links.new(pv.outputs[0], out.inputs['Volume'])
    pv.inputs['Density Attribute'].default_value = 'density'
    if e.get('smoke'):
        col = e.get('smoke_col', (.9, .9, .9))
        pv.inputs['Color'].default_value = (*col, 1)
        pv.inputs['Absorption Color'].default_value = (*[c * .5 for c in col], 1)
        pv.inputs['Density'].default_value = e.get('dens_k', 16)
        pv.inputs['Anisotropy'].default_value = .25
    else:
        pv.inputs['Density'].default_value = 0.0
    if e.get('fire'):
        fl = node(nt, 'ShaderNodeAttribute', attribute_name='flame')
        ramp = node(nt, 'ShaderNodeValToRGB')
        el = ramp.color_ramp.elements
        if e['ramp'] == 'boost':
            stops = [(0.0, (0, 0, 0, 1)), (.1, (.5, .06, .0, 1)), (.3, (1.0, .3, .02, 1)), (.5, (1.0, .65, .2, 1)), (.68, (.8, .85, 1.0, 1)), (1.0, (.3, .5, 1.0, 1))]
        else:
            stops = [(0.0, (0, 0, 0, 1)), (.15, (.45, .05, .0, 1)), (.4, (1.0, .3, .02, 1)), (.75, (1.0, .7, .2, 1)), (1.0, (1.0, .95, .75, 1))]
        el[0].position, el[0].color = stops[0]
        el[1].position, el[1].color = stops[-1]
        for p, c in stops[1:-1]:
            x = el.new(p); x.color = c
        nt.links.new(fl.outputs['Fac'], ramp.inputs['Fac'])
        nt.links.new(ramp.outputs['Color'], pv.inputs['Emission Color'])
        k = node(nt, 'ShaderNodeMath', operation='MULTIPLY')
        k.inputs[1].default_value = e.get('emit', 5.0)
        nt.links.new(fl.outputs['Fac'], k.inputs[0])
        nt.links.new(k.outputs[0], pv.inputs['Emission Strength'])
    return m


def build(name, e, cache):
    reset()
    sc = bpy.context.scene
    S = e['size']
    bpy.ops.mesh.primitive_cube_add(size=S, location=(0, 0, S * .2))
    dom = bpy.context.object
    dom.name = 'Domain'
    md = dom.modifiers.new('Fluid', 'FLUID'); md.fluid_type = 'DOMAIN'
    ds = md.domain_settings
    ds.domain_type = 'GAS'
    ds.resolution_max = e['res']
    ds.cache_directory = cache
    ds.cache_type = 'ALL'
    f0, f1 = e['frames']
    ds.cache_frame_start, ds.cache_frame_end = 1, f1 + 1
    ds.vorticity = e['vort']
    ds.time_scale = e.get('ts', 1.0)
    ds.beta = e['beta']
    ds.alpha = e['alpha']
    ds.use_adaptive_domain = False
    ds.use_noise = True
    ds.noise_scale = 2
    ds.noise_strength = 1.4
    for side in ('front', 'back', 'right', 'left', 'top', 'bottom'):
        setattr(ds, 'use_collision_border_' + side, False)
    if e.get('dissolve'):
        ds.use_dissolve_smoke = True
        ds.dissolve_speed = e['dissolve']
        ds.use_dissolve_smoke_log = True
    if e['flow'] in ('FIRE', 'BOTH'):
        ds.burning_rate = e['burn']
        ds.flame_smoke = e['flame_smoke']
        ds.flame_vorticity = .6
        ds.flame_max_temp = 3.0
        ds.flame_smoke_color = e.get('smoke_col', (.1, .1, .1))
    c = e.get('center', (0, 0, -.28 * S))
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=3, radius=e['r'], location=(c[0], c[1], dom.location.z + c[2]))
    fo = bpy.context.object
    mf = fo.modifiers.new('Fluid', 'FLUID'); mf.fluid_type = 'FLOW'
    fs = mf.flow_settings
    fs.flow_type = e['flow']
    fs.flow_behavior = 'INFLOW'
    fs.flow_source = 'MESH'
    fs.surface_distance = .6
    fs.volume_density = 1.0
    fs.subframes = 2
    if e['flow'] in ('FIRE', 'BOTH'):
        fs.fuel_amount = e['fuel']
    if e['flow'] in ('SMOKE', 'BOTH'):
        fs.density = e.get('density', 1.0)
        fs.smoke_color = e.get('smoke_col', (.9, .9, .9))
    fs.temperature = e['temp']
    fs.use_initial_velocity = True
    fs.velocity_coord = e['vel']
    fs.velocity_normal = .8
    fs.velocity_random = .3
    fs.use_inflow = True
    fs.keyframe_insert('use_inflow', frame=e['inflow'])
    fs.use_inflow = False
    fs.keyframe_insert('use_inflow', frame=e['inflow'] + 1)
    fo.hide_render = True
    sc.frame_start, sc.frame_end = 1, f1 + 1
    with bpy.context.temp_override(scene=sc, object=dom, active_object=dom, selected_objects=[dom], selected_editable_objects=[dom]):
        bpy.ops.fluid.bake_all()
    print('BAKED', name, ds.has_cache_baked_data, ds.has_cache_baked_noise, len(os.listdir(cache)) if os.path.isdir(cache) else -1)
    dom.data.materials.append(domain_material(e))
    # render setup: orthographic side view of the domain, transparent film
    cam = bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam'))
    sc.collection.objects.link(cam)
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = S
    cam.location = (0, -6, dom.location.z)
    cam.rotation_euler = (math.radians(90), 0, 0)
    sc.camera = cam
    sun = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN'))
    sc.collection.objects.link(sun)
    sun.data.energy = 3.0
    sun.rotation_euler = (math.radians(35), math.radians(-25), 0)
    w = bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs[0].default_value = (.55, .6, .7, 1)
    w.node_tree.nodes['Background'].inputs[1].default_value = .9 if e.get('smoke') and not e.get('fire') else 0.0
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = SAMPLES
    sc.cycles.use_denoising = True
    sc.cycles.volume_bounces = 2
    sc.cycles.transparent_max_bounces = 8
    sc.render.film_transparent = True
    sc.render.resolution_x = sc.render.resolution_y = 256
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'OPEN_EXR'
    sc.render.image_settings.color_mode = 'RGBA'
    sc.render.image_settings.color_depth = '16'
    sc.view_settings.view_transform = 'Standard'
    sc.view_settings.look = 'None'
    tmp = tempfile.mkdtemp(prefix='fb_')
    # render every simulated frame, then keep the active stretch (content above 3 % of the peak) and frame it tightly
    tiles = []
    for fr in range(1, f1 + 1):
        sc.frame_set(fr)
        p = os.path.join(tmp, '%03d.exr' % fr)
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(p)
        a = np.array(im.pixels[:], dtype=np.float32).reshape(im.size[1], im.size[0], 4)[::-1]
        bpy.data.images.remove(im)
        tiles.append(a)
    fire = bool(e.get('fire'))
    def mask(t):
        m = t[..., 3]
        if fire:
            m = np.maximum(m, np.clip(t[..., :3].max(axis=2), 0, 1))
        return m
    energy = np.array([mask(t).sum() for t in tiles])
    act = np.nonzero(energy > energy.max() * .03)[0]
    first, last = int(act[0]), int(act[-1])
    pick = np.linspace(first, last, GRID * GRID).round().astype(int)
    union = np.zeros(tiles[0].shape[:2], bool)
    for i in pick:
        union |= mask(tiles[i]) > .02
    ys, xs = np.nonzero(union)
    cy, cx = (ys.min() + ys.max()) / 2, (xs.min() + xs.max()) / 2
    half = max(ys.max() - ys.min(), xs.max() - xs.min()) / 2 * 1.08 + 2
    H = tiles[0].shape[0]
    y0, x0 = int(max(0, cy - half)), int(max(0, cx - half))
    y1, x1 = int(min(H, cy + half)), int(min(H, cx + half))
    print('RANGE', name, first + 1, last + 1, 'crop', y0, y1, x0, x1)
    try:
        sys.path.append(r"C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs")
        from PIL import Image
        def rs(ch):
            return np.asarray(Image.fromarray(ch.astype(np.float32), 'F').resize((CELL, CELL), Image.LANCZOS))
    except Exception:
        def rs(ch):
            iy = np.linspace(0, ch.shape[0] - 1, CELL).round().astype(int); ix = np.linspace(0, ch.shape[1] - 1, CELL).round().astype(int)
            return ch[iy][:, ix]
    sheet = np.zeros((GRID * CELL, GRID * CELL, 4), np.float32)
    yy, xx = np.mgrid[0:CELL, 0:CELL] / (CELL - 1) * 2 - 1
    edge = np.clip((1 - np.maximum(abs(xx), abs(yy))) / .1, 0, 1)
    for k, i in enumerate(pick):
        r, cidx = divmod(k, GRID)
        c = tiles[i][y0:y1, x0:x1]
        a = np.dstack([rs(c[..., j]) for j in range(4)])
        al = np.clip(a[..., 3], 0, 1)
        if fire:
            # glow on black (additive), soft tone curve keeps the hot core coloured
            rgb = 1 - np.exp(-np.clip(a[..., :3], 0, None) * 1.6)
            rgb = np.clip(rgb, 0, 1) ** (1 / 2.2)
            o = np.dstack([rgb * edge[..., None], np.ones_like(al)])   # opaque: drawn additively (an all-transparent PNG loses its colour on import)
        else:
            # straight alpha for lit smoke: un-premultiply the colour
            rgb = np.clip(a[..., :3] / np.maximum(al[..., None], 1e-4), 0, 1) ** (1 / 2.2)
            o = np.dstack([rgb, al * edge])
        sheet[r * CELL:(r + 1) * CELL, cidx * CELL:(cidx + 1) * CELL] = np.clip(o, 0, 1)
    shutil.rmtree(tmp, ignore_errors=True)
    os.makedirs(OUT, exist_ok=True)
    img = bpy.data.images.new(name, GRID * CELL, GRID * CELL, alpha=True)
    img.pixels = sheet[::-1].ravel()
    img.filepath_raw = os.path.join(OUT, name + '.png')
    img.file_format = 'PNG'
    img.save()
    print('FLIPBOOK', name, img.filepath_raw)


for name, e in EFFECTS.items():
    if ONLY and name not in ONLY:
        continue
    cache = tempfile.mkdtemp(prefix='manta_' + name + '_')
    try:
        build(name, e, cache)
    finally:
        shutil.rmtree(cache, ignore_errors=True)
