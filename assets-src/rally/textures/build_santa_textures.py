"""Textures for Santa's flyover (sky_santa_sleigh, the gift parachute, the phone atlas): written to textures/real/<name>_{d,n,orm}.

Run with Blender through the throttled wrapper (tools\\run_blender.ps1), never directly:
    blender -b --factory-startup --python textures/build_santa_textures.py -- <downloads root> [name ...]

Hair swatches are Blender particle hair rendered top-down with Cycles (no image generation): an albedo render (strand colour x ambient
occlusion over the skin), a normal render (strand normals, tangent space = world space for the top-down camera, OpenGL +Y) and a coverage
render for roughness; then made tileable by a half-offset crossfade.
  deerfur   short combed reindeer coat, neutral (tinted per body zone when the reindeer is baked)
  furtrim   long fluffy curly white fur (Santa's trim, cuffs, hat bobble)
  beard     long wavy white strands combed along -V (beard, moustache, hair)
  velvet    very short dense pile with crushed patches (Santa's suit, the seat)
Drawn with numpy from CC0 sources or from scratch:
  lacquer   red lacquer over fine wood grain (ambientCG Wood066, CC0)
  goldleaf  gilding: gold leaf squares with fine seams and burnish variation
  harness   red-brown leather (ambientCG Leather037 via textures/512/leather) with two stitched rows
  burlap    coarse jute plain weave with slubs and gaps
  silk      satin-weave silk for the gift parachute (white; tinted per gore)
"""
import bpy, os, sys, math
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, 'real')
LIB = os.path.join(HERE, '512')
argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
DL = argv[0] if argv else r'C:\source\PartyElephant\.local\tex_santa'
ONLY = set(argv[1:])
RES = 1024


# ----------------------------------------------------------------------------- image helpers

def load(path):
    im = bpy.data.images.load(path)
    a = np.array(im.pixels[:], dtype=np.float32).reshape(im.size[1], im.size[0], im.channels)[::-1]
    bpy.data.images.remove(im)
    return a[..., :3] if a.shape[2] >= 3 else np.repeat(a, 3, axis=2)


def save(name, arr, kind):
    """arr HxWx3 in display space 0..1 (sRGB for albedo, raw for normal / ORM); jpg."""
    h, w = arr.shape[:2]
    img = bpy.data.images.new(f'{name}_{kind}', w, h, alpha=False)
    if kind != 'd':
        img.colorspace_settings.name = 'Non-Color'
    rgba = np.dstack([np.clip(arr, 0, 1), np.ones((h, w))]).astype(np.float32)
    img.pixels = rgba[::-1].ravel()
    img.filepath_raw = os.path.join(OUT, f'{name}_{kind}.jpg')
    img.file_format = 'JPEG'
    bpy.context.scene.render.image_settings.quality = 92
    img.save()
    bpy.data.images.remove(img)


def flatten(a, sigma=.08, mean=None):
    """a / (periodic Gaussian blur of a) x mean (or minus the blur plus `mean` when a mean value is given): keeps the strand detail,
    removes gradients across the tile. The blur wraps around, so the result still tiles."""
    h, w = a.shape[:2]
    fy = np.fft.fftfreq(h)[:, None]; fx = np.fft.fftfreq(w)[None, :]
    k = np.exp(-2 * (np.pi * sigma * h) ** 2 * (fy ** 2 + fx ** 2))
    out = np.empty_like(a)
    for c in range(a.shape[2]):
        bl = np.real(np.fft.ifft2(np.fft.fft2(a[..., c]) * k))
        if mean is None:
            out[..., c] = a[..., c] / np.maximum(bl, 1e-3) * a[..., c].mean()
        else:
            out[..., c] = a[..., c] - bl + mean
    return out


def seamless(a, band=.14):
    """Hide what is left of the tile edges: blend in the half-shifted image near the borders (its own seam then sits in the middle,
    where the original is kept). Strands cross-fade in a narrow band only."""
    h, w = a.shape[:2]
    def ramp(n):
        x = np.abs(np.arange(n) + .5 - n / 2) / (n / 2)            # 0 centre .. 1 edge
        t = np.clip((x - (1 - 2 * band)) / (2 * band), 0, 1)
        return t * t * (3 - 2 * t)
    m = np.maximum(ramp(h)[:, None], ramp(w)[None, :])[..., None]
    r = np.roll(np.roll(a, h // 2, 0), w // 2, 1)
    return a * (1 - m) + r * m


def resize(a, n):
    iy = np.linspace(0, a.shape[0] - 1, n); ix = np.linspace(0, a.shape[1] - 1, n)
    y0 = np.floor(iy).astype(int); x0 = np.floor(ix).astype(int)
    y1 = np.minimum(y0 + 1, a.shape[0] - 1); x1 = np.minimum(x0 + 1, a.shape[1] - 1)
    fy = (iy - y0)[:, None, None]; fx = (ix - x0)[None, :, None]
    return (a[y0][:, x0] * (1 - fy) * (1 - fx) + a[y0][:, x1] * (1 - fy) * fx + a[y1][:, x0] * fy * (1 - fx) + a[y1][:, x1] * fy * fx)


def blur(a, r):
    if r <= 0:
        return a
    k = 2 * r + 1
    c = np.cumsum(np.pad(a, ((r + 1, r), (0, 0)) + ((0, 0),) * (a.ndim - 2), mode='wrap'), axis=0)
    a = (c[k:] - c[:-k]) / k
    c = np.cumsum(np.pad(a, ((0, 0), (r + 1, r)) + ((0, 0),) * (a.ndim - 2), mode='wrap'), axis=1)
    return (c[:, k:] - c[:, :-k]) / k


def noise2(n, scale, seed, octaves=4):
    rng = np.random.default_rng(seed)
    out = np.zeros((n, n))
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        g = max(2, int(scale * 2 ** o))
        base = rng.random((g, g))
        up = resize(np.tile(base, (2, 2))[:, :, None], 2 * n)[:n, :n, 0] if False else resize(base[:, :, None], n)[:, :, 0]
        out += amp * up; tot += amp; amp *= .5
    return out / tot


def tileable(a, frac=.5):
    """Half-offset crossfade: the seams of the original move to the middle where the offset copy covers them."""
    n = a.shape[0]
    sh = np.roll(np.roll(a, n // 2, 0), n // 2, 1)
    y = np.abs(np.linspace(-1, 1, n))
    w1 = np.clip((np.maximum(y[:, None], y[None, :]) - (1 - frac)) / frac, 0, 1)
    w1 = w1 * w1 * (3 - 2 * w1)
    w = w1[..., None] if a.ndim == 3 else w1
    return a * (1 - w) + sh * w


def normal_from_height(h, strength):
    gy, gx = np.gradient(h)
    n = np.dstack([-gx * strength, gy * strength, np.ones_like(h)])
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    return n * .5 + .5


def to_srgb(x):
    x = np.clip(x, 0, 1)
    return np.where(x <= .0031308, x * 12.92, 1.055 * x ** (1 / 2.4) - .055)


# ----------------------------------------------------------------------------- hair swatches (Cycles)

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def emission_mat(name, build):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    em = nt.nodes.new('ShaderNodeEmission')
    nt.links.new(em.outputs[0], out.inputs['Surface'])
    build(nt, em)
    return m


def hair_swatch(name, S, count, children, length, r_root, r_tip, normal_f, align, rand, col_root, col_tip, skin, kink=None, rough=(0, 0, 0), clump=0,
                var=.18, brown=0.0, seed=1, roughness=(.55, .82)):
    reset()
    sc = bpy.context.scene
    bpy.ops.mesh.primitive_plane_add(size=S)
    pl = bpy.context.object
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.subdivide(number_cuts=12); bpy.ops.object.mode_set(mode='OBJECT')
    mod = pl.modifiers.new('hair', 'PARTICLE_SYSTEM')
    ps = pl.particle_systems[0]
    ps.seed = seed
    st = ps.settings
    st.type = 'HAIR'
    st.count = count
    st.hair_length = length
    st.use_advanced_hair = True
    st.emit_from = 'FACE'
    st.distribution = 'RAND'
    st.normal_factor = normal_f
    st.object_align_factor = align
    st.factor_random = rand
    st.brownian_factor = brown
    st.hair_step = 6
    st.render_step = 4
    st.display_step = 3
    # SIMPLE children grow around their own parent: the nine copies then tile exactly (interpolated children only see the parents of
    # their own copy, which left a seam row at the tile edge)
    st.child_type = 'SIMPLE'
    st.child_radius = S * .04
    st.child_roundness = .5
    st.child_percent = children
    st.rendered_child_count = children
    st.child_length = 1.0
    st.clump_factor = clump
    st.roughness_1, st.roughness_2, st.roughness_endpoint = rough
    st.roughness_1_size = .4
    if kink:
        st.kink, st.kink_amplitude, st.kink_frequency = kink
    st.root_radius = r_root
    st.tip_radius = r_tip
    st.radius_scale = 1.0
    if hasattr(st, "use_close_tip"): st.use_close_tip = True
    pl.show_instancer_for_render = True
    # periodic: eight linked copies around the plane grow the same hair (same mesh, settings and seed), so strands cross the tile
    # edges exactly as they wrap and the swatch tiles without a cross-fade
    for ox in (-1, 0, 1):
        for oy in (-1, 0, 1):
            if ox or oy:
                cp = pl.copy()
                cp.location = (ox * S, oy * S, 0)
                sc.collection.objects.link(cp)
    # camera, render
    cam = bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam'))
    sc.collection.objects.link(cam)
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = S
    cam.location = (0, 0, 1.0); cam.rotation_euler = (0, 0, 0)
    cam.data.clip_end = 5
    sc.camera = cam
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = 24
    sc.cycles.use_denoising = False
    sc.render.resolution_x = sc.render.resolution_y = RES
    sc.render.film_transparent = False
    sc.view_settings.view_transform = 'Standard'
    w = bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs[0].default_value = (0, 0, 0, 1)
    sc.render.image_settings.file_format = 'OPEN_EXR'
    tmp = os.path.join(bpy.app.tempdir, name)

    def hair_albedo(nt, em):
        hi = nt.nodes.new('ShaderNodeHairInfo')
        mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'
        mix.inputs[6].default_value = col_root + (1,); mix.inputs[7].default_value = col_tip + (1,)
        pw = nt.nodes.new('ShaderNodeMath'); pw.operation = 'POWER'; pw.inputs[1].default_value = .6
        nt.links.new(hi.outputs['Intercept'], pw.inputs[0]); nt.links.new(pw.outputs[0], mix.inputs[0])
        rv = nt.nodes.new('ShaderNodeMapRange'); rv.inputs['To Min'].default_value = 1 - var; rv.inputs['To Max'].default_value = 1 + var * .6
        nt.links.new(hi.outputs['Random'], rv.inputs['Value'])
        ao = nt.nodes.new('ShaderNodeAmbientOcclusion'); ao.inputs['Distance'].default_value = length * .5; ao.samples = 12
        ar = nt.nodes.new('ShaderNodeMapRange'); ar.inputs['To Min'].default_value = .35
        nt.links.new(ao.outputs['AO'], ar.inputs['Value'])
        m1 = nt.nodes.new('ShaderNodeVectorMath'); m1.operation = 'SCALE'
        nt.links.new(mix.outputs[2], m1.inputs[0]); nt.links.new(rv.outputs[0], m1.inputs['Scale'])
        m2 = nt.nodes.new('ShaderNodeVectorMath'); m2.operation = 'SCALE'
        nt.links.new(m1.outputs[0], m2.inputs[0]); nt.links.new(ar.outputs[0], m2.inputs['Scale'])
        nt.links.new(m2.outputs[0], em.inputs['Color'])

    def skin_albedo(nt, em):
        ao = nt.nodes.new('ShaderNodeAmbientOcclusion'); ao.inputs['Distance'].default_value = length * .5; ao.samples = 12
        ar = nt.nodes.new('ShaderNodeMapRange'); ar.inputs['To Min'].default_value = .2
        nt.links.new(ao.outputs['AO'], ar.inputs['Value'])
        mv = nt.nodes.new('ShaderNodeVectorMath'); mv.operation = 'SCALE'; mv.inputs[0].default_value = skin
        nt.links.new(ar.outputs[0], mv.inputs['Scale']); nt.links.new(mv.outputs[0], em.inputs['Color'])

    def normal_pass(nt, em):
        g = nt.nodes.new('ShaderNodeNewGeometry')
        ma = nt.nodes.new('ShaderNodeVectorMath'); ma.operation = 'MULTIPLY_ADD'
        ma.inputs[1].default_value = (.5, .5, .5); ma.inputs[2].default_value = (.5, .5, .5)
        nt.links.new(g.outputs['Normal'], ma.inputs[0]); nt.links.new(ma.outputs[0], em.inputs['Color'])

    def flat_col(c):
        return lambda nt, em: setattr(em.inputs['Color'], 'default_value', c + (1,))

    passes = {}
    for kind, hm, sm in (('albedo', hair_albedo, skin_albedo), ('normal', normal_pass, flat_col((.5, .5, 1.0))), ('mask', flat_col((1, 1, 1)), flat_col((0, 0, 0)))):
        pl.data.materials.clear()
        pl.data.materials.append(emission_mat('skin_' + kind, sm))
        pl.data.materials.append(emission_mat('hair_' + kind, hm))
        st.material_slot = 'hair_' + kind
        sc.cycles.samples = 24 if kind == 'albedo' else 8
        sc.render.filepath = tmp + '_' + kind + '.exr'
        bpy.ops.render.render(write_still=True)
        passes[kind] = load(sc.render.filepath)
    # remove the low-frequency shading drift (AO, light falloff over the frame): with a periodic blur that keeps the tile edges matching,
    # a repeat of the swatch shows no seam or brightness step
    alb = seamless(flatten(passes['albedo']))
    nrm = passes['normal']
    nrm = seamless(np.dstack([flatten(nrm[..., :2], mean=.5), nrm[..., 2:]]))
    nv = nrm * 2 - 1
    nv /= np.maximum(np.linalg.norm(nv, axis=2, keepdims=True), 1e-4)
    nrm = nv * .5 + .5
    mask = seamless(passes['mask'][..., :1])[..., 0]
    rough = roughness[1] + (roughness[0] - roughness[1]) * mask
    ao = .55 + .45 * np.clip(alb.mean(axis=2) / max(alb.mean(axis=2).max(), 1e-3) * 1.6, 0, 1)
    save(name, to_srgb(alb), 'd')
    save(name, nrm, 'n')
    save(name, np.dstack([ao, rough, np.zeros_like(rough)]), 'orm')
    print('TEX', name)


def hair_card(name, W, H, count, length, r_root, r_tip, col_root, col_tip, rand=.15, kink=None, rough=(.05, .03, .02), clump=.4,
              brown=0.0, children=6, res=(1024, 512), seed=1, roughness=.6, spread=.25):
    """An alpha-tested hair card: a clump strip of strands grown straight up from a thin emitter, seen from the side (ortho, transparent film).
    u across the strip (cards pick a quarter), v from the root (0, opaque, darker) to the tips (1). Saves <name>_d.png (RGBA, straight
    alpha), <name>_n.jpg (card tangent space: x = u, y = v, z out of the card) and <name>_orm.jpg."""
    reset()
    sc = bpy.context.scene
    bpy.ops.mesh.primitive_plane_add(size=1)
    pl = bpy.context.object
    pl.scale = (W, .004, 1)
    bpy.ops.object.transform_apply(scale=True)
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.subdivide(number_cuts=24); bpy.ops.object.mode_set(mode='OBJECT')
    pl.modifiers.new('hair', 'PARTICLE_SYSTEM')
    ps = pl.particle_systems[0]; ps.seed = seed
    st = ps.settings
    st.type = 'HAIR'; st.count = count; st.hair_length = length; st.use_advanced_hair = False
    st.emit_from = 'FACE'; st.distribution = 'RAND'
    st.child_length = 1 - rand * 2.5; st.child_length_threshold = .35      # a share of the children stop short: ragged tips
    st.hair_step = 8; st.render_step = 5; st.display_step = 3
    st.child_type = 'SIMPLE'; st.child_percent = children; st.rendered_child_count = children
    st.child_radius = W * .035; st.clump_factor = clump; st.clump_shape = -.3
    st.brownian_factor = brown
    st.roughness_1, st.roughness_2, st.roughness_endpoint = rough
    st.roughness_1_size = .4
    if kink:
        st.kink, st.kink_amplitude, st.kink_frequency = kink
    st.root_radius = r_root; st.tip_radius = r_tip; st.radius_scale = 1.0
    if hasattr(st, "use_close_tip"): st.use_close_tip = True
    cam = bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam')); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = max(W, H)
    cam.location = (0, -1.0, H / 2 - H * .02); cam.rotation_euler = (math.pi / 2, 0, 0); cam.data.clip_end = 5
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.use_denoising = False
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.film_transparent = True
    sc.view_settings.view_transform = 'Standard'
    w = bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs[0].default_value = (0, 0, 0, 1)
    sc.render.image_settings.file_format = 'OPEN_EXR'; sc.render.image_settings.color_mode = 'RGBA'
    tmp = os.path.join(bpy.app.tempdir, name)

    def alb(nt, em):
        hi = nt.nodes.new('ShaderNodeHairInfo')
        mix = nt.nodes.new('ShaderNodeValToRGB')
        e = mix.color_ramp.elements
        e[0].position = 0.0; e[0].color = col_root + (1,)
        e[1].position = 0.75; e[1].color = col_tip + (1,)
        nt.links.new(hi.outputs['Intercept'], mix.inputs[0])
        rv = nt.nodes.new('ShaderNodeMapRange'); rv.inputs['To Min'].default_value = .8; rv.inputs['To Max'].default_value = 1.12
        nt.links.new(hi.outputs['Random'], rv.inputs['Value'])
        m1 = nt.nodes.new('ShaderNodeVectorMath'); m1.operation = 'SCALE'
        nt.links.new(mix.outputs['Color'], m1.inputs[0]); nt.links.new(rv.outputs[0], m1.inputs['Scale'])
        nt.links.new(m1.outputs[0], em.inputs['Color'])

    def nrm(nt, em):
        g = nt.nodes.new('ShaderNodeNewGeometry')
        sp = nt.nodes.new('ShaderNodeSeparateXYZ'); nt.links.new(g.outputs['Normal'], sp.inputs[0])
        neg = nt.nodes.new('ShaderNodeMath'); neg.operation = 'MULTIPLY'; neg.inputs[1].default_value = -1
        nt.links.new(sp.outputs['Y'], neg.inputs[0])
        cb = nt.nodes.new('ShaderNodeCombineXYZ')
        nt.links.new(sp.outputs['X'], cb.inputs[0]); nt.links.new(sp.outputs['Z'], cb.inputs[1]); nt.links.new(neg.outputs[0], cb.inputs[2])
        ma = nt.nodes.new('ShaderNodeVectorMath'); ma.operation = 'MULTIPLY_ADD'
        ma.inputs[1].default_value = (.5, .5, .5); ma.inputs[2].default_value = (.5, .5, .5)
        nt.links.new(cb.outputs[0], ma.inputs[0]); nt.links.new(ma.outputs[0], em.inputs['Color'])

    out = {}
    for kind, fn in (('albedo', alb), ('normal', nrm)):
        pl.data.materials.clear()
        pl.data.materials.append(emission_mat('skin_' + kind, lambda nt, em: setattr(em.inputs['Color'], 'default_value', (0, 0, 0, 1))))
        pl.data.materials.append(emission_mat('hair_' + kind, fn))
        st.material_slot = 'hair_' + kind
        pl.show_instancer_for_render = False
        sc.cycles.samples = 32 if kind == 'albedo' else 16
        sc.render.filepath = tmp + '_' + kind + '.exr'
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(sc.render.filepath)
        a = np.array(im.pixels[:], dtype=np.float32).reshape(im.size[1], im.size[0], 4)[::-1]
        bpy.data.images.remove(im)
        out[kind] = a
    a = out['albedo']
    alpha = np.clip(a[..., 3], 0, 1)
    rgb = a[..., :3] / np.maximum(alpha[..., None], 1e-3)          # straight colour
    na = out['normal'][..., 3:4]
    nv = out['normal'][..., :3] / np.maximum(na, 1e-3)
    nv = np.where(na > .1, nv, np.array([.5, .5, 1.0]))
    h, w_ = alpha.shape
    # dilate colour into the transparent texels (no dark fringes under mipmapping)
    for _ in range(12):
        m = alpha > .02
        acc = np.zeros_like(rgb); cnt = np.zeros(alpha.shape)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            acc += np.roll(np.roll(rgb * m[..., None], dy, 0), dx, 1); cnt += np.roll(np.roll(m, dy, 0), dx, 1)
        fill = (~m) & (cnt > 0)
        rgb[fill] = acc[fill] / cnt[fill][:, None]
        alpha = np.where(fill, .021, alpha)
    alpha = np.clip(a[..., 3], 0, 1)
    # ragged root: fade the dense root band per strand column (noise along u), so where a card leaves the skin there is no straight edge
    rng = np.random.default_rng(seed)
    cols = np.convolve(rng.random(w_ + 16), np.ones(5) / 5, 'same')[8:8 + w_]
    v = 1 - (np.arange(h)[:, None] + .5) / h                       # rows run top (tips) to bottom (roots): v = 0 at the roots
    start = .04 + .22 * cols[None, :]
    alpha = alpha * np.clip((v - start) / .08, 0, 1)
    img = bpy.data.images.new(name + '_d', w_, h, alpha=True)
    img.pixels = np.dstack([to_srgb(rgb), alpha]).astype(np.float32)[::-1].ravel()
    img.filepath_raw = os.path.join(OUT, name + '_d.png'); img.file_format = 'PNG'; img.alpha_mode = 'STRAIGHT'
    img.save(); bpy.data.images.remove(img)
    save(name, nv, 'n')
    save(name, np.dstack([np.ones(alpha.shape), np.full(alpha.shape, roughness), np.zeros(alpha.shape)]), 'orm')
    print('TEX', name)


def lin(h):
    h = h.lstrip('#')
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4 for x in c)


SWATCHES = {
    # reindeer coat: neutral warm grey-brown; dense, short, combed toward +V (the tube UVs run V along limbs and the spine)
    'deerfur': lambda: hair_swatch('deerfur', S=.08, count=2600, children=14, length=.011, r_root=.00018, r_tip=.00004, normal_f=.25,
                                   align=(0, .9, 0), rand=.12, col_root=(.16, .13, .11), col_tip=(.62, .55, .47), skin=(.05, .04, .035),
                                   rough=(.06, .03, .02), clump=.25, var=.22, seed=3),
    'furtrim': lambda: hair_swatch('furtrim', S=.1, count=1800, children=18, length=.022, r_root=.00028, r_tip=.00008, normal_f=.6,
                                   align=(0, .25, 0), rand=.35, col_root=(.62, .6, .58), col_tip=(.97, .96, .94), skin=(.35, .33, .31),
                                   kink=('CURL', .004, 3.0), rough=(.15, .1, .05), clump=.4, var=.08, brown=.004, seed=5),
    'beard': lambda: hair_swatch('beard', S=.12, count=1400, children=16, length=.07, r_root=.00028, r_tip=.00006, normal_f=.05,
                                 align=(0, -.95, 0), rand=.08, col_root=(.66, .64, .62), col_tip=(.97, .97, .96), skin=(.5, .48, .46),
                                 kink=('WAVE', .004, 2.2), rough=(.03, .02, .01), clump=.55, var=.07, seed=7, roughness=(.45, .7)),
    'velvet': lambda: hair_swatch('velvet', S=.03, count=2600, children=10, length=.0012, r_root=.00006, r_tip=.00003, normal_f=1.0,
                                  align=(0, .0, 0), rand=.6, col_root=(.45, .45, .45), col_tip=(.95, .95, .95), skin=(.2, .2, .2),
                                  rough=(.2, .1, .1), clump=.1, var=.25, brown=.0004, seed=9, roughness=(.72, .9)),
}


# ----------------------------------------------------------------------------- drawn sets

def lacquer():
    p = os.path.join(DL, 'Wood066', 'Wood066_1K-JPG_Color.jpg')
    wood = load(p)
    g = wood.mean(axis=2)
    g = (g - g.min()) / max(g.max() - g.min(), 1e-3)
    red = np.array(lin('8E0A16'))
    deep = np.array(lin('4A040B'))
    col = deep[None, None] * (1 - g[..., None] * .9) + red[None, None] * g[..., None]
    col = col * (.85 + .3 * noise2(RES, 3, 11, 3)[..., None])
    nm = load(os.path.join(DL, 'Wood066', 'Wood066_1K-JPG_NormalGL.jpg'))
    nm = (nm - .5) * .35 + .5                        # the lacquer fills most of the grain
    nm[..., 2] = np.maximum(nm[..., 2], .9)
    rough = .14 + .1 * noise2(RES, 4, 12, 3) + .05 * (1 - g)
    save('lacquer', to_srgb(col), 'd'); save('lacquer', nm, 'n')
    save('lacquer', np.dstack([np.ones_like(rough), rough, np.zeros_like(rough)]), 'orm')
    print('TEX lacquer')


def goldleaf():
    n = RES
    rng = np.random.default_rng(21)
    yy, xx = np.mgrid[0:n, 0:n]
    cell = n // 8
    seam = np.zeros((n, n))
    shade = np.zeros((n, n))
    for row in range(9):
        off = rng.integers(0, cell) if row % 2 else 0
        y0 = row * cell + rng.integers(-6, 6)
        seam += np.exp(-((yy - y0) ** 2) / 3.0)
        for c in range(9):
            x0 = (c * cell + off + rng.integers(-5, 5)) % n
            band = (yy >= y0) & (yy < y0 + cell)
            seam += band * np.exp(-((xx - x0) ** 2) / 3.0)
            shade += band * ((xx - x0) % n < cell) * rng.uniform(-.08, .08)
    seam = np.clip(seam, 0, 1)
    burn = noise2(n, 5, 22, 4)
    gold = np.array(lin('E2B04A')); dark = np.array(lin('8A5A1A'))
    col = gold[None, None] * (1 + shade[..., None]) * (1 - seam[..., None] * .35) * (.9 + .2 * burn[..., None])
    col = col * (1 - .25 * (blur(burn, 6) < .35)[..., None]) + dark[None, None] * .0
    rough = .16 + .16 * burn + .2 * seam
    h = -seam * .6 + burn * .2
    save('goldleaf', to_srgb(col), 'd'); save('goldleaf', normal_from_height(blur(h, 1), 6), 'n')
    save('goldleaf', np.dstack([np.ones_like(rough), rough, np.ones_like(rough)]), 'orm')
    print('TEX goldleaf')


def harness():
    base = load(os.path.join(LIB, 'leather_d.jpg'))
    base = resize(base, RES)
    g = base.mean(axis=2); g = (g - g.min()) / max(g.max() - g.min(), 1e-3)
    col = np.array(lin('5E1410'))[None, None] * (.65 + .55 * g[..., None])
    n = RES
    yy, xx = np.mgrid[0:n, 0:n] / n
    stitch = np.zeros((n, n))
    for u0 in (.12, .38, .62, .88):
        line = np.exp(-((xx - u0) * n) ** 2 / 6.0)
        dash = (np.mod(yy * 48, 1) < .62).astype(float)
        stitch = np.maximum(stitch, line * dash)
    groove = np.zeros((n, n))
    for u0 in (.12, .38, .62, .88):
        groove = np.maximum(groove, np.exp(-((xx - u0) * n) ** 2 / 40.0))
    thread = np.array(lin('D8C9A8'))
    col = col * (1 - .25 * groove[..., None]) * (1 - stitch[..., None]) + thread[None, None] * stitch[..., None] * .9
    nm = load(os.path.join(LIB, 'leather_n.jpg')); nm = resize(nm, n)
    h = stitch * .8 - groove * .5
    hn = normal_from_height(blur(h, 1), 5) * 2 - 1
    ln = nm * 2 - 1
    comb = ln + hn * np.array([1, 1, 0])
    comb /= np.linalg.norm(comb, axis=2, keepdims=True)
    rough = .42 + .2 * (1 - g) + .2 * stitch
    save('harness', to_srgb(col), 'd'); save('harness', comb * .5 + .5, 'n')
    save('harness', np.dstack([np.ones_like(rough), rough, np.zeros_like(rough)]), 'orm')
    print('TEX harness')


def burlap():
    n = RES
    rng = np.random.default_rng(31)
    k = 26                                   # threads per tile each way
    yy, xx = np.mgrid[0:n, 0:n] / n * k
    # slubby thread widths and wobble
    wob_x = noise2(n, 6, 32, 3) * .35; wob_y = noise2(n, 6, 33, 3) * .35
    thick_x = .55 + .3 * np.repeat(rng.random(k), n // k + 1)[:n][None, :] * np.ones((n, 1))
    thick_y = .55 + .3 * np.repeat(rng.random(k), n // k + 1)[:n][:, None] * np.ones((1, n))
    fx = np.abs(np.mod(xx + wob_x, 1) - .5) * 2
    fy = np.abs(np.mod(yy + wob_y, 1) - .5) * 2
    warp = np.clip(1 - fx / thick_x, 0, 1) ** .6
    weft = np.clip(1 - fy / thick_y, 0, 1) ** .6
    over = (np.floor(xx + wob_x) + np.floor(yy + wob_y)) % 2
    h = np.where(over > 0, np.maximum(warp, weft * .6), np.maximum(weft, warp * .6))
    fibres = noise2(n, 60, 34, 2)
    h = h * (.8 + .4 * fibres)
    gap = (warp < .05) & (weft < .05)
    jute = np.array(lin('A07A4C')); dark = np.array(lin('3A2A1A'))
    col = jute[None, None] * (.6 + .5 * h[..., None]) * (.85 + .3 * noise2(n, 3, 35, 3)[..., None])
    col = np.where(gap[..., None], dark[None, None], col)
    rough = .85 + .1 * fibres
    save('burlap', to_srgb(col), 'd'); save('burlap', normal_from_height(blur(h, 1), 5), 'n')
    save('burlap', np.dstack([.7 + .3 * h, rough, np.zeros_like(rough)]), 'orm')
    print('TEX burlap')


def silk():
    n = RES
    yy, xx = np.mgrid[0:n, 0:n] / n
    k = 160
    # 5-harness satin: long warp floats with offset interlacings
    fx = np.floor(xx * k); fy = np.floor(yy * k)
    inter = ((fx * 2 + fy) % 5 == 0).astype(float)
    float_h = np.abs(np.mod(xx * k, 1) - .5) * 2
    h = (1 - float_h ** 2) * (1 - inter * .7)
    sheen = blur(noise2(n, 2, 41, 3), 3)
    col = np.ones((n, n, 3)) * (.86 + .1 * h[..., None] + .06 * sheen[..., None])
    rough = .22 + .15 * inter + .05 * sheen
    save('silk', to_srgb(col * np.array(lin('FFFFFF'))[None, None]), 'd'); save('silk', normal_from_height(blur(h, 0), 1.2), 'n')
    save('silk', np.dstack([np.ones_like(rough), rough, np.zeros_like(rough)]), 'orm')
    print('TEX silk')


CARDS = {
    # reindeer guard hair: neutral (tinted per coat zone), dense short clumps lying back along the body
    'furcard': lambda: hair_card('furcard', W=.12, H=.06, count=210, length=.048, r_root=.00045, r_tip=.00006, col_root=(.52, .49, .45),
                                 col_tip=(.72, .69, .64), rand=.2, rough=(.03, .015, .012), clump=.7, children=7, seed=11, roughness=.62),
    # long wavy strands: Santa's beard and moustache, the reindeer's neck mane
    'beardcard': lambda: hair_card('beardcard', W=.08, H=.16, count=90, length=.145, r_root=.00045, r_tip=.0001, col_root=(.72, .7, .67),
                                   col_tip=(.97, .97, .95), rand=.08, kink=('WAVE', .006, 2.6), rough=(.03, .02, .01), clump=.6, children=6,
                                   res=(512, 1024), seed=12, roughness=.5),
    # fluffy curly white fur for Santa's trim
    'trimcard': lambda: hair_card('trimcard', W=.12, H=.05, count=260, length=.032, r_root=.0004, r_tip=.0001, col_root=(.7, .68, .65),
                                  col_tip=(.98, .97, .95), rand=.3, kink=('CURL', .003, 4.0), rough=(.05, .03, .02), clump=.3, children=8,
                                  brown=.001, seed=13, roughness=.7),
}

DRAWN = {'lacquer': lacquer, 'goldleaf': goldleaf, 'harness': harness, 'burlap': burlap, 'silk': silk}

os.makedirs(OUT, exist_ok=True)
for name, fn in list(SWATCHES.items()) + list(CARDS.items()) + list(DRAWN.items()):
    if ONLY and name not in ONLY:
        continue
    fn()
