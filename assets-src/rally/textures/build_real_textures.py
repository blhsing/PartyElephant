"""Builds the 'real' texture set of the realism pass (polish 3) into assets-src/rally/textures/real/.

Run through the throttled wrapper (never blender.exe directly):
  tools\\run_blender.ps1 -A @('-b','--factory-startup','--python','assets-src\\rally\\textures\\build_real_textures.py','--','<downloads root>')
<downloads root> holds the raw CC0 downloads (see textures/LICENSES.md, section "Realism pass 3"):
  fir_tree_01/        Poly Haven fir_tree_01 1k JPG maps (twig_diff, twig_alpha, twig_nor_gl, bark_diff, bark_nor_gl, bark_arm)
  Snow006/ Snow010A/  ambientCG 1K-JPG sets      Fabric068/ Fabric032/ Fabric084/   ambientCG 1K-JPG sets
Outputs (every map is an image file, nothing procedural survives into the GLBs):
  photo sets   <name>_d.jpg (albedo), <name>_n.jpg (OpenGL normal), <name>_orm.jpg (R occlusion, G roughness, B metal)
  spruce_card[_snow]_d.png (RGBA, alpha-tested) + _n.jpg : a full spruce branch rendered top-down in Cycles from the CC0 twig sprigs
  candy_d/_n/_orm (stripes), carrot_d/_n/_orm : drawn with numpy (no AI imagery)
"""
import sys, os, math, random
import numpy as np
sys.path.append(r"C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs")
from PIL import Image, ImageFilter
import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "real")
SRC = os.path.abspath(sys.argv[sys.argv.index('--') + 1]) if '--' in sys.argv else r"C:\source\PartyElephant\.local\tex_polish3"
os.makedirs(OUT, exist_ok=True)
RES = 512


def find(*names):
    for n in names:
        for root in (SRC, os.path.join(SRC, '..', 'tex_dl'), os.path.join(SRC, '..', 'tex_pop_dl')):
            p = os.path.join(root, n)
            if os.path.exists(p):
                return p
    raise FileNotFoundError(names)


def load(p, mode="RGB", size=None):
    im = Image.open(p).convert(mode)
    if size:
        im = im.resize(size, Image.LANCZOS)
    return np.asarray(im, dtype=np.float32) / 255.0


def save(a, name, q=92):
    a = np.clip(a * 255 + .5, 0, 255).astype(np.uint8)
    im = Image.fromarray(a)
    p = os.path.join(OUT, name)
    if name.endswith('.jpg'):
        im.convert('RGB').save(p, quality=q)
    else:
        im.save(p)
    print("wrote", p, im.size)


def lum(c):
    return c @ np.array([.2126, .7152, .0722], np.float32)


def normal_strength(n, k):
    v = n * 2 - 1
    v[..., :2] *= k
    v /= np.linalg.norm(v, axis=-1, keepdims=True) + 1e-6
    return v * .5 + .5


def photo(name, cid, grey=False, contrast=1.0, rough=(.6, .9), nk=1.0, tint=None, res=RES):
    s = (res, res)
    base = os.path.join(cid, cid + "_1K-JPG_")
    col = load(find(base + "Color.jpg"), size=s)
    nor = load(find(base + "NormalGL.jpg"), size=s)
    try:
        ao = load(find(base + "AmbientOcclusion.jpg"), "L", s)
    except FileNotFoundError:
        ao = np.ones(s, np.float32)
    r = load(find(base + "Roughness.jpg"), "L", s)
    if grey:
        l = lum(col)
        hi = np.percentile(l, 97)
        d = np.clip(l / max(hi, 1e-3), 0, 1)
        d = 1 - contrast * (1 - d)
        d = np.repeat(d[..., None], 3, -1)
    else:
        d = col
        if tint is not None:
            d = d * np.array(tint, np.float32)
    save(d, name + "_d.jpg")
    save(normal_strength(nor, nk), name + "_n.jpg")
    rr = rough[0] + (rough[1] - rough[0]) * r
    save(np.stack([ao, rr, np.zeros_like(rr)], -1), name + "_orm.jpg")


def polyhaven(name, stem, res=RES, rough=(.8, 1.0)):
    s = (res, res)
    d = load(os.path.join(SRC, "fir_tree_01", stem + "_diff_1k.jpg"), size=s)
    n = load(os.path.join(SRC, "fir_tree_01", stem + "_nor_gl_1k.jpg"), size=s)
    arm = load(os.path.join(SRC, "fir_tree_01", stem + "_arm_1k.jpg"), size=s)
    save(d, name + "_d.jpg")
    save(n, name + "_n.jpg")
    save(np.stack([arm[..., 0], rough[0] + (rough[1] - rough[0]) * arm[..., 1], arm[..., 2] * 0], -1), name + "_orm.jpg")


def box(a, r):
    """Box blur of a float array (2-D) with radius r (edge-clamped), numpy only."""
    p = np.pad(a, r + 1, mode='edge')
    c = np.cumsum(np.cumsum(p, 0), 1)
    k = 2 * r + 1
    h, w = a.shape
    s = c[k:k + h, k:k + w] - c[0:h, k:k + w] - c[k:k + h, 0:w] + c[0:h, 0:w]
    return s / (k * k)


def blur(a, r):
    return box(box(a, max(1, int(r))), max(1, int(r)))


def dilate(rgb, alpha, passes=8):
    """Bleeds colour into transparent texels (no dark fringes when the card is mip-mapped)."""
    w = (alpha > .02).astype(np.float32)
    c = rgb * w[..., None]
    out = rgb.copy()
    filled = w.copy()
    ci, wi = c, w
    for k in range(passes):
        r = 2 ** k
        ker = (2 * r + 1)
        cb = np.stack([box(ci[..., j], r) for j in range(3)], -1)
        wb = box(wi, r)
        m = (filled < .5) & (wb > 1e-4)
        out[m] = cb[m] / wb[m][..., None]
        filled = np.maximum(filled, m.astype(np.float32))
    return out


# ---------------------------------------------------------------------------- numpy-drawn sets

def candy():
    n = 512
    u, v = np.meshgrid(np.linspace(0, 1, n, endpoint=False), np.linspace(0, 1, n, endpoint=False))
    # u wraps once around the cane, v runs 1 m along it: three helical red bands with a thin pinstripe beside each
    t = (u + v * 2.0) * 3.0
    f = t - np.floor(t)
    red = np.array([.78, .04, .07]); white = np.array([.93, .91, .88]); pin = np.array([.55, .05, .08])
    d = np.empty((n, n, 3), np.float32)
    d[:] = white
    band = (f < .36)
    pinm = (f > .48) & (f < .53)
    edge = np.clip(np.minimum(np.abs(f - .36), np.abs(f)) / .012, 0, 1)[..., None]
    d[band] = red
    d[pinm] = pin
    d = d * (.85 + .15 * edge)
    rng = np.random.default_rng(3)
    d *= (1 - .03 * rng.random((n, n, 1)))
    save(d, "candy_d.jpg")
    nn = np.zeros((n, n, 3), np.float32); nn[..., 2] = 1
    save(nn * .5 + .5, "candy_n.jpg")
    save(np.stack([np.ones((n, n)), np.full((n, n), .18), np.zeros((n, n))], -1), "candy_orm.jpg")


def carrot():
    n = 256
    u, v = np.meshgrid(np.linspace(0, 1, n, endpoint=False), np.linspace(0, 1, n, endpoint=False))
    rng = np.random.default_rng(7)
    rings = np.zeros((n, n), np.float32)
    ys = rng.uniform(0, 1, 26)
    for y in ys:
        w = rng.uniform(.004, .012)
        seg = (np.abs(((v - y + .5) % 1) - .5) < w) & (np.abs(((u - rng.uniform(0, 1) + .5) % 1) - .5) < rng.uniform(.15, .45))
        rings += seg
    rings = blur(np.clip(rings, 0, 1), 1)
    noise = blur(rng.random((n, n)).astype(np.float32), 2)
    noise = (noise - noise.min()) / (np.ptp(noise) + 1e-6)
    base = np.array([.93, .38, .05], np.float32)
    d = base * (0.9 + .2 * noise[..., None]) * (1 - .35 * rings[..., None])
    save(d, "carrot_d.jpg")
    h = -rings * 1.0
    gy, gx = np.gradient(h)
    nv = np.stack([-gx * 6, -gy * 6, np.ones_like(h)], -1)
    nv /= np.linalg.norm(nv, axis=-1, keepdims=True)
    save(nv * .5 + .5, "carrot_n.jpg")
    save(np.stack([1 - .4 * rings, .55 + .2 * noise, np.zeros_like(noise)], -1), "carrot_orm.jpg")


# ---------------------------------------------------------------------------- the spruce branch card (Cycles, top-down)

SPRIGS = [  # pixel boxes of the twig sprigs in fir_tree_01_twig_*.jpg (x0, y0, x1, y1), stem at the bottom
    (315, 405, 660, 800), (648, 455, 985, 855), (190, 40, 445, 325), (665, 35, 965, 385), (395, 290, 475, 395), (505, 260, 650, 410)]


def tight_boxes():
    a = load(os.path.join(SRC, "fir_tree_01", "fir_tree_01_twig_alpha_1k.jpg"), "L")
    out = []
    for x0, y0, x1, y1 in SPRIGS:
        sub = a[y0:y1, x0:x1] > .5
        ys, xs = np.nonzero(sub)
        bx0, bx1, by0, by1 = x0 + xs.min(), x0 + xs.max(), y0 + ys.min(), y0 + ys.max()
        # stem: lowest opaque pixels
        low = ys > ys.max() - 6
        sx = x0 + xs[low].mean()
        out.append((bx0, by0, bx1, by1, sx))
    return out


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = 48
    sc.cycles.use_denoising = False
    sc.cycles.transparent_max_bounces = 128
    sc.cycles.max_bounces = 128
    sc.render.film_transparent = True
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA'
    sc.render.image_settings.color_depth = '8'
    sc.display_settings.display_device = 'sRGB'
    sc.view_settings.look = 'None'
    if sc.world is None:
        sc.world = bpy.data.worlds.new("W")
    sc.world.color = (0, 0, 0)
    return sc


def twig_images():
    d = bpy.data.images.load(os.path.join(SRC, "fir_tree_01", "fir_tree_01_twig_diff_1k.jpg"))
    a = bpy.data.images.load(os.path.join(SRC, "fir_tree_01", "fir_tree_01_twig_alpha_1k.jpg"))
    n = bpy.data.images.load(os.path.join(SRC, "fir_tree_01", "fir_tree_01_twig_nor_gl_1k.jpg"))
    a.colorspace_settings.name = 'Non-Color'; n.colorspace_settings.name = 'Non-Color'
    s = bpy.data.images.load(find(os.path.join("Snow010A", "Snow010A_1K-JPG_Color.jpg")))
    return d, a, n, s


def card_material(name, imgs, kind, shade=1.0, normal_pass=False):
    """kind 'twig' (alpha card) or 'snow' (opaque blob) or 'stem'. Albedo pass: emission = albedo x AO x shade; normal pass: emission = world normal."""
    d, a, n, s = imgs
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    for x in list(nt.nodes):
        nt.nodes.remove(x)
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    em = nt.nodes.new('ShaderNodeEmission')
    tr = nt.nodes.new('ShaderNodeBsdfTransparent')
    mix = nt.nodes.new('ShaderNodeMixShader')
    nt.links.new(tr.outputs[0], mix.inputs[1]); nt.links.new(em.outputs[0], mix.inputs[2]); nt.links.new(mix.outputs[0], out.inputs[0])
    uv = nt.nodes.new('ShaderNodeTexCoord')
    if kind == 'twig':
        ta = nt.nodes.new('ShaderNodeTexImage'); ta.image = a
        nt.links.new(uv.outputs['UV'], ta.inputs[0])
        gt = nt.nodes.new('ShaderNodeMath'); gt.operation = 'GREATER_THAN'; gt.inputs[1].default_value = .5
        nt.links.new(ta.outputs['Color'], gt.inputs[0]); nt.links.new(gt.outputs[0], mix.inputs[0])
    else:
        mix.inputs[0].default_value = 1.0
    if normal_pass:
        if kind == 'twig':
            tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = n
            nt.links.new(uv.outputs['UV'], tn.inputs[0])
            nm = nt.nodes.new('ShaderNodeNormalMap'); nm.inputs['Strength'].default_value = .55
            nt.links.new(tn.outputs['Color'], nm.inputs['Color'])
            nv = nm.outputs['Normal']
        else:
            geo = nt.nodes.new('ShaderNodeNewGeometry')
            nv = geo.outputs['Normal']
        ma = nt.nodes.new('ShaderNodeVectorMath'); ma.operation = 'MULTIPLY_ADD'
        ma.inputs[1].default_value = (.5, .5, .5); ma.inputs[2].default_value = (.5, .5, .5)
        nt.links.new(nv, ma.inputs[0]); nt.links.new(ma.outputs[0], em.inputs['Color'])
        return m
    if kind == 'twig':
        td = nt.nodes.new('ShaderNodeTexImage'); td.image = d
        nt.links.new(uv.outputs['UV'], td.inputs[0])
        tm = nt.nodes.new('ShaderNodeMix'); tm.data_type = 'RGBA'; tm.blend_type = 'MULTIPLY'; tm.inputs[0].default_value = 1
        tm.inputs[7].default_value = (.46, .66, .56, 1)          # the photo sprigs are a yellow green; spruce is a deeper blue green
        nt.links.new(td.outputs['Color'], tm.inputs[6]); col = tm.outputs[2]
    elif kind == 'snow':
        ts = nt.nodes.new('ShaderNodeTexImage'); ts.image = s; ts.projection = 'BOX'
        nt.links.new(uv.outputs['Object'], ts.inputs[0])
        cm = nt.nodes.new('ShaderNodeMix'); cm.data_type = 'RGBA'; cm.blend_type = 'MULTIPLY'; cm.inputs[0].default_value = 1
        cm.inputs[7].default_value = (1.0, 1.02, 1.06, 1)
        nt.links.new(ts.outputs['Color'], cm.inputs[6]); col = cm.outputs[2]
    else:
        rgb = nt.nodes.new('ShaderNodeRGB'); rgb.outputs[0].default_value = (.12, .07, .04, 1); col = rgb.outputs[0]
    ao = nt.nodes.new('ShaderNodeAmbientOcclusion'); ao.inputs['Distance'].default_value = .08; ao.samples = 16
    am = nt.nodes.new('ShaderNodeMapRange'); am.inputs['To Min'].default_value = .45 if kind != 'snow' else .62
    nt.links.new(ao.outputs['AO'], am.inputs['Value'])
    mul = nt.nodes.new('ShaderNodeMix'); mul.data_type = 'RGBA'; mul.blend_type = 'MULTIPLY'; mul.inputs[0].default_value = 1
    nt.links.new(col, mul.inputs[6])
    sh = nt.nodes.new('ShaderNodeMath'); sh.operation = 'MULTIPLY'; sh.inputs[1].default_value = shade
    nt.links.new(am.outputs[0], sh.inputs[0])
    cc = nt.nodes.new('ShaderNodeCombineColor')
    for i in range(3):
        nt.links.new(sh.outputs[0], cc.inputs[i])
    nt.links.new(cc.outputs[0], mul.inputs[7])
    nt.links.new(mul.outputs[2], em.inputs['Color'])
    return m


def quad(name, corners, uvs, mat):
    me = bpy.data.meshes.new(name)
    me.from_pydata(corners, [], [(0, 1, 2, 3)])
    uvl = me.uv_layers.new(name="UVMap")
    for i, uv in enumerate(uvs):
        uvl.data[i].uv = uv
    me.materials.append(mat)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def build_branch(snowy, imgs, normal_pass, seed=11, L=2.0, W=1.0):
    rng = random.Random(seed)
    boxes = tight_boxes()
    mats = {}

    def mat(kind, shade):
        k = (kind, round(shade, 2))
        if k not in mats:
            mats[k] = card_material("M_%s_%.2f" % k, imgs, kind, shade, normal_pass)
        return mats[k]

    def sprig(bx, base, ang, size, z, shade):
        x0, y0, x1, y1, sx = bx
        h = size; w = size * (x1 - x0) / (y1 - y0)
        left = (sx - x0) / (x1 - x0)                       # stem position across the sprig box
        ca, sa = math.cos(ang), math.sin(ang)
        fwd = (ca, sa); side = (sa, -ca)                    # sprig +V along fwd; +U to the right of it

        def P(u, v):
            du = (u - left) * w; dv = v * h
            return (base[0] + side[0] * du + fwd[0] * dv, base[1] + side[1] * du + fwd[1] * dv, z)
        uvs = [(x0 / 1024, 1 - y1 / 1024), (x1 / 1024, 1 - y1 / 1024), (x1 / 1024, 1 - y0 / 1024), (x0 / 1024, 1 - y0 / 1024)]
        quad("sprig", [P(0, -.02), P(1, -.02), P(1, 1), P(0, 1)], uvs, mat('twig', shade))

    # main stem
    me = bpy.data.meshes.new("stem")
    me.from_pydata([(0, -.012, -.075), (L * .97, -.004, -.075), (L * .97, .004, -.075), (0, .012, -.075)], [], [(0, 1, 2, 3)])
    me.uv_layers.new(name="UVMap"); me.materials.append(mat('stem', 1.0))
    o = bpy.data.objects.new("stem", me); bpy.context.scene.collection.objects.link(o)
    # three layers of sprigs: lower ones darker (inner shade), the top layer full
    for layer, (z, shade, dens) in enumerate(((-.06, .55, .16), (-.03, .78, .13), (0.0, 1.0, .11))):
        x = .04 + rng.uniform(0, dens)
        side = 1 if layer % 2 == 0 else -1
        while x < L * .86:
            t = x / L
            big = 1 - .55 * t
            for sgn in (side, -side) if layer == 0 else (side,):
                ang = sgn * math.radians(rng.uniform(32, 58))
                size = rng.uniform(.42, .6) * big * (1.15 if layer == 0 else 1.0)
                bx = boxes[rng.choice((0, 1, 0, 1, 2, 3))]
                aspect = (bx[2] - bx[0]) / (bx[3] - bx[1])
                lim = (W * .5 - .03) / max(.2, abs(math.sin(ang)) + aspect * .5 * abs(math.cos(ang)))
                sprig(bx, (x, sgn * rng.uniform(0, .02)), ang, min(size, lim), z + rng.uniform(-.004, .004), shade * rng.uniform(.9, 1.05))
            side = -side
            x += dens * rng.uniform(.75, 1.25)
    # the tip: a sprig pointing straight out, plus a smaller one
    sprig(boxes[0], (L * .66, 0), 0.0, L * .34, .01, 1.0)
    sprig(boxes[3], (L * .45, 0), math.radians(rng.choice((-12, 12))), L * .3, .005, .95)
    if snowy:
        # pillows of powder along the stem and on the inner halves of the side twigs: metaballs merged into one soft mass
        mb = bpy.data.metaballs.new("snow"); mb.resolution = .012; mb.render_resolution = .012; mb.threshold = .6
        for i in range(18):                                   # clumps sitting on the stem and where side twigs leave it
            t = rng.uniform(.03, .72)
            r = rng.uniform(.045, .08) * (1 - .4 * t)
            for j in range(rng.randint(2, 4)):                # each clump is a few merged lumps
                e = mb.elements.new()
                e.co = (t * L + rng.gauss(0, .035), rng.gauss(0, .045) * (1 - .4 * t), .02 + r * .3)
                e.radius = r * rng.uniform(.9, 1.3)
                e.type = 'ELLIPSOID'; e.size_x = rng.uniform(1.0, 1.5); e.size_y = rng.uniform(.8, 1.1); e.size_z = .55
        for i in range(10):                                   # small dabs out on the twigs
            t = rng.uniform(.1, .6); e = mb.elements.new()
            e.co = (t * L, rng.choice((-1, 1)) * rng.uniform(.1, .26) * (1 - .5 * t), .015)
            e.radius = rng.uniform(.025, .04); e.type = 'ELLIPSOID'; e.size_x = 1.4; e.size_y = .9; e.size_z = .5
        mo = bpy.data.objects.new("snow", mb); bpy.context.scene.collection.objects.link(mo)
        mb.materials.append(mat('snow', 1.0))
    # camera
    cd = bpy.data.cameras.new("cam"); cd.type = 'ORTHO'; cd.ortho_scale = L
    cam = bpy.data.objects.new("cam", cd); cam.location = (L / 2, 0, 5); bpy.context.scene.collection.objects.link(cam)
    bpy.context.scene.camera = cam


def render_card(name, snowy):
    imgs = None
    outs = {}
    for normal_pass in (False, True):
        sc = reset()
        imgs = twig_images()
        sc.render.resolution_x, sc.render.resolution_y = 1024, 512
        sc.view_settings.view_transform = 'Raw' if normal_pass else 'Standard'
        if normal_pass:
            sc.cycles.samples = 16
        build_branch(snowy, imgs, normal_pass)
        p = os.path.join(OUT, "_tmp_%s_%d.png" % (name, normal_pass))
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        outs[normal_pass] = load(p, "RGBA")
        os.remove(p)
    alb, nor = outs[False], outs[True]
    a = alb[..., 3]
    rgb = np.where(a[..., None] > .01, alb[..., :3] / np.maximum(a[..., None], 1e-3), 0)
    rgb = np.clip(rgb, 0, 1)
    rgb = dilate(rgb, a)
    nrm = np.where(nor[..., 3:4] > .01, nor[..., :3] / np.maximum(nor[..., 3:4], 1e-3), np.array([.5, .5, 1.0]))
    nrm = dilate(np.clip(nrm, 0, 1), nor[..., 3])
    save(np.concatenate([rgb, a[..., None]], -1), name + "_d.png")
    save(nrm, name + "_n.jpg")


def main():
    what = sys.argv[sys.argv.index('--') + 2:] if '--' in sys.argv else []
    allw = not what
    if 'carrot' in what:
        carrot()
    if allw or 'photo' in what:
        photo("snowpack", "Snow006", rough=(.62, .9), nk=1.4)
        photo("powder", "Snow010A", rough=(.75, .95), nk=1.6)
        photo("knit", "Fabric068", grey=True, contrast=.8, rough=(.85, 1.0), nk=1.2)
        photo("nylon", "Fabric032", grey=True, contrast=.35, rough=(.42, .62), nk=.6)
        photo("fleece", "Fabric084", grey=True, contrast=.5, rough=(.9, 1.0), nk=1.0)
        polyhaven("bark_fir", "fir_tree_01_bark")
        candy(); carrot()
    if allw or 'cards' in what:
        render_card("spruce_card", False)
        render_card("spruce_card_snow", True)


main()
