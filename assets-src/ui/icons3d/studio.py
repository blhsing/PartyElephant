"""The shared Party Elephant miniature studio. All dimensions in metres.

X = screen right. The camera looks from -Y, 27 degrees above the equator.
New meshes use the Rally UV kit and checked-in CC0 maps (rally/textures/LICENSES.md).
"""
from functools import lru_cache
from math import sin, cos, radians
from pathlib import Path
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[3]
RALLY = ROOT / "game/assets/minigames/rally"
OUT = ROOT / "game/assets/ui/icons3d"
KIT = ROOT / "assets-src/rally"
TEX = KIT / "textures"
sys.path.insert(0, str(KIT))
from itkit_items import Part, X, Y, Z, O, bow, circle

ELEV = radians(27)
UP = Y * sin(ELEV) + Z * cos(ELEV)
EYE = -Y * cos(ELEV) + Z * sin(ELEV)
VIEW = Matrix((X, UP, EYE)).to_4x4()


def place(x=0, z=0, depth=0):
    """Camera-plane layout. Positive depth brings a piece toward the lens."""
    return X*x + UP*z + EYE*depth


def pose(yaw=0, pitch=0, roll=0):
    return (Matrix.Rotation(radians(roll), 4, EYE)
            @ Matrix.Rotation(radians(yaw), 4, 'Z')
            @ Matrix.Rotation(radians(pitch), 4, 'X'))


def group(name, parent=None, matrix=None):
    obj = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(obj)
    obj.parent = parent
    if matrix is not None:
        obj.matrix_basis = matrix
    return obj


def glb(name, parent=None, matrix=None):
    """Keep glTF parenting, native PBR and the exact pivots of moving parts."""
    path = RALLY / (name + ".glb")
    if not path.is_file():
        raise FileNotFoundError(path)
    before = set(bpy.data.objects)
    result = bpy.ops.import_scene.gltf(filepath=str(path), import_pack_images=False)
    if 'FINISHED' not in result:
        raise RuntimeError(f"Import failed: {path}")
    imported = set(bpy.data.objects) - before
    root = group(name + "_pose", parent, matrix)
    for obj in imported:
        if obj.parent is None:
            obj.parent = root
        if obj.type == 'MESH':
            for mat in obj.data.materials:
                if mat and mat.node_tree:
                    for node in mat.node_tree.nodes:
                        if node.type == 'TEX_IMAGE' and (not node.image or not node.image.size[0]):
                            raise FileNotFoundError(f"{path}: {mat.name} lost its map")
    return root


def part(root, name):
    return next(o for o in root.children_recursive if o.name.partition('.')[0] == name)


# Diffuse, shared finish (normal + packed ORM). Use the baked derivatives
# directly so icon generation never invokes the raw scanner/rebake path.
FINISH = {
    "metal": "gilt brass steel chrome iron",
    "enamel": "lacquer teal ivory ink navy berry rose eye",
    "cloth": "velvet paper pine",
    "satin": "silk",
    "snow": "packed rime mallows",
    "leaf": "holly sage vein",
    "ice": "glaze glacier",
    "cake": "pudding dust",
    "sugar": "cream custard pearl ruby cocoa peel raisin peppermint",
}
SURFACE = {key: finish for finish, keys in FINISH.items() for key in keys.split()}


def linear(h):
    c = (int(h[i:i+2], 16)/255 for i in (0, 2, 4))
    return tuple(v/12.92 if v <= .04045 else ((v+.055)/1.055)**2.4 for v in c)


@lru_cache(None)
def material(key, tint=None, gloss=False):
    """A Rally item finish, or a tinted scan (Rubber004, Fabric085, etc.)."""
    m = bpy.data.materials.new("Studio_" + key + (tint or ""))
    m.use_nodes = True
    nodes = m.node_tree.nodes
    link = m.node_tree.links.new
    bs = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
    diffuse = TEX / ("real/item_" + key if not tint else "512/" + key)
    finish = TEX / ("real/item_" + SURFACE[key] if not tint else "512/" + key)

    def image(stem, channel):
        image = bpy.data.images.load(str(stem) + "_" + channel + ".jpg", check_existing=True)
        image.colorspace_settings.name = 'sRGB' if channel == 'd' else 'Non-Color'
        node = nodes.new('ShaderNodeTexImage')
        node.image = image
        return node.outputs[0]

    color = image(diffuse, 'd')
    if tint:
        if key == "rubber":
            # Stretch the scan over inflated latex. Keep its grain, but suppress
            # the large dark flecks of the original tyre-rubber albedo.
            stretch = nodes.new('ShaderNodeMixRGB')
            stretch.inputs[0].default_value = .26
            stretch.inputs[1].default_value = (.69,.69,.69,1)
            link(color,stretch.inputs[2])
            color = stretch.outputs[0]
        mix = nodes.new('ShaderNodeMixRGB')
        mix.blend_type = 'MULTIPLY'
        mix.inputs[0].default_value = 1
        link(color, mix.inputs[1])
        mix.inputs[2].default_value = (*linear(tint), 1)
        color = mix.outputs[0]
    link(color, bs.inputs['Base Color'])
    nm = nodes.new('ShaderNodeNormalMap')
    nm.inputs['Strength'].default_value = .075 if gloss else .65
    link(image(finish, 'n'), nm.inputs['Color'])
    link(nm.outputs[0], bs.inputs['Normal'])
    split = nodes.new('ShaderNodeSeparateColor')
    link(image(finish, 'orm'), split.inputs[0])
    rough = split.outputs[1]
    if gloss:
        scale = nodes.new('ShaderNodeMath')
        scale.operation = 'MULTIPLY_ADD'
        link(rough, scale.inputs[0])
        scale.inputs[1].default_value = .22
        scale.inputs[2].default_value = .085
        rough = scale.outputs[0]
        bs.inputs['Coat Weight'].default_value = .42
        bs.inputs['Coat Roughness'].default_value = .18
    link(rough, bs.inputs['Roughness'])
    link(split.outputs[2], bs.inputs['Metallic'])
    return m


def emit(mesh, parent=None, matrix=None):
    mesh.slots = [material(s) if isinstance(s, str) else s for s in mesh.slots]
    obj = mesh.emit(parent)
    if matrix is not None:
        obj.matrix_basis = matrix @ obj.matrix_basis
    return obj


def projected(root, view=VIEW):
    """Vertices in the supplied camera basis, including all posed submeshes."""
    bpy.context.view_layer.update()
    for ob in [root, *root.children_recursive]:
        if ob.type != 'MESH' or ob.hide_render or not ob.data.vertices:
            continue
        p = np.empty(len(ob.data.vertices)*3, dtype=np.float32)
        ob.data.vertices.foreach_get('co', p)
        m = np.array(view @ ob.matrix_world)
        yield p.reshape(-1, 3) @ m[:3, :3].T + m[:3, 3]


def bounds(root, view=VIEW):
    lo, hi = np.full(3, np.inf), np.full(3, -np.inf)
    for q in projected(root,view):
        lo = np.minimum(lo, q.min(axis=0))
        hi = np.maximum(hi, q.max(axis=0))
    if not np.isfinite(lo).all() or max((hi-lo)[:2]) < 1e-6:
        raise ValueError("Empty icon: " + root.name)
    return Vector(lo.tolist()), Vector(hi.tolist())


def fit(root, size=2, center=(0, 0, 0)):
    """Scale the longest projected dimension, then centre in all three axes."""
    a, b = bounds(root)
    k = size / max(b.x-a.x, b.y-a.y)
    offset = place(*center) - place(*((a+b)*.5))*k
    root.matrix_world = Matrix.Translation(offset) @ Matrix.Scale(k, 4) @ root.matrix_world
    return root


def start(pick=False):
    material.cache_clear()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    render = scene.render
    render.engine = 'CYCLES'
    render.resolution_x = render.resolution_y = 512
    render.resolution_percentage = 100
    render.film_transparent = True
    render.image_settings.file_format = 'PNG'
    render.image_settings.color_mode = 'RGBA'
    render.image_settings.color_depth = '8'
    render.image_settings.compression = 30
    scene.display_settings.display_device = 'sRGB'
    scene.view_settings.view_transform = 'Standard'
    scene.view_settings.look = 'None'
    scene.view_settings.exposure = 0
    scene.view_settings.gamma = 1
    c = scene.cycles
    c.device = 'CPU'
    c.samples = 16
    c.use_adaptive_sampling = True
    c.adaptive_threshold = .045
    c.adaptive_min_samples = 4
    c.use_denoising = True
    c.denoiser = 'OPENIMAGEDENOISE'
    c.max_bounces = 3
    c.diffuse_bounces = 1
    c.glossy_bounces = 2
    c.sample_clamp_indirect = 3
    c.seed = 61
    scene.world = bpy.data.worlds.new("Pearl bounce")
    scene.world.use_nodes = True
    bg = next(n for n in scene.world.node_tree.nodes if n.type == 'BACKGROUND')
    bg.inputs['Color'].default_value = (.85, .9, 1, 1)
    bg.inputs['Strength'].default_value = .42
    camera = bpy.data.cameras.new("Orthographic 27")
    camera.type = 'ORTHO'
    camera.ortho_scale = 2/.84
    scene.camera = obj = bpy.data.objects.new("Studio camera", camera)
    scene.collection.objects.link(obj)
    obj.matrix_world = Matrix.Translation(EYE*8) @ VIEW.transposed()
    if pick:
        return group("Pick")

    def softbox(name, xyz, watts, width, height, rgb):
        light = bpy.data.lights.new(name, 'AREA')
        light.shape = 'RECTANGLE'
        light.size, light.size_y = width, height
        light.energy = watts
        light.color = linear(rgb)
        ob = bpy.data.objects.new(name, light)
        scene.collection.objects.link(ob)
        ob.location = xyz
        ob.rotation_euler = (-Vector(xyz)).to_track_quat('-Z', 'Y').to_euler()

    softbox("Warm silk", (-3.3, -4, 5.3), 560, 3.8, 3.1, "FFF1DD")
    softbox("Ice fill", (4, -3.4, 1.7), 265, 3.1, 4.2, "DBEBFF")
    softbox("Strip rim", (1.1, 3.4, 3), 650, 3.5, 1.15, "FFFAEB")
    return group("Icon")


def edge_tone(mat, face, edge, add=False):
    """Shade grazing faces in the material, preserving the photo UVs and alpha."""
    nt = mat.node_tree
    nodes, link = nt.nodes, nt.links.new
    bs = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
    base = bs.inputs['Base Color']
    geo = nodes.new('ShaderNodeNewGeometry')
    dot = nodes.new('ShaderNodeVectorMath')
    dot.operation = 'DOT_PRODUCT'
    link(geo.outputs['Incoming'],dot.inputs[0])
    link(geo.outputs['Normal'],dot.inputs[1])
    ramp = nodes.new('ShaderNodeMapRange')
    ramp.interpolation_type = 'SMOOTHSTEP'
    ramp.inputs['From Min'].default_value = .08
    ramp.inputs['From Max'].default_value = .55
    link(dot.outputs['Value'],ramp.inputs[0])
    grade = nodes.new('ShaderNodeMixRGB')
    grade.inputs[1].default_value = (*edge,1)
    grade.inputs[2].default_value = (*face,1)
    link(ramp.outputs[0],grade.inputs[0])
    mix = nodes.new('ShaderNodeMixRGB')
    mix.blend_type = 'ADD' if add else 'MULTIPLY'
    mix.inputs[0].default_value = 1
    if base.is_linked:
        link(base.links[0].from_socket,mix.inputs[1])
    else:
        mix.inputs[1].default_value = base.default_value
    link(grade.outputs[0],mix.inputs[2])
    link(mix.outputs[0],base)


def icon_finishes(root):
    # Only the thumbnail imports. Multiple cups or snowballs can share a material.
    mats = {m for o in root.children_recursive if o.type == 'MESH' and not o.hide_render
            for m in o.data.materials if m and m.node_tree}
    for m in mats:
        name = m.name.partition('.')[0]
        if name == "Item_coal":
            edge_tone(m,(.005,.007,.011),(.105,.152,.214),add=True)
        elif name in ("Item_packed","Item_rime","Item_owl","Item_mantle",
                      "Item_down","Item_barred"):
            edge_tone(m,(.76,.82,.89),(.32,.48,.66))
        elif name in ("Item_glacier","Item_glaze"):
            edge_tone(m,(.44,.71,.90),(.23,.46,.68))
        elif name in ("Item_cream","Item_mallows"):
            edge_tone(m,(.81,.76,.70),(.61,.49,.40))
        elif name == "SLOT_BODY":
            # Large softboxes reflected in the flat bonnet were obscuring the livery.
            bs = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
            bs.inputs["Coat Weight"].default_value = .46
            bs.inputs["Coat Roughness"].default_value = .26


def save(root, key):
    icon_finishes(root)
    fit(root)
    if key.startswith("badge/"):
        # Leave just a 1% antialiasing gutter all around the circular setting.
        bpy.context.scene.camera.data.ortho_scale = 2/.98
    render_png(key)


def render_png(key):
    path = OUT / (key + ".png")
    path.parent.mkdir(parents=True, exist_ok=True)
    bpy.context.scene.render.filepath = str(path)
    # Blender's PNG writer unpremultiplies Render Result for straight alpha.
    if 'FINISHED' not in bpy.ops.render.render(write_still=True):
        raise RuntimeError("Render failed: " + key)
