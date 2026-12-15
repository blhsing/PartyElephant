"""Blender background build. See -- after the script path for project options.

Geometry is shared with the phone. Make both detail levels in Blender, bake the
library's photographic maps into one atlas per model and inspect exported GLBs.
"""
from pathlib import Path
import argparse
import json
import math
import re
import struct
import subprocess
import sys

import bpy
import numpy as np

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
RALLY = ROOT / 'game/assets/minigames/rally'
LIBRARIES = [RALLY / 'textures/lib', HERE / 'textures']
RIGS = json.loads((HERE / 'critter_anims.json').read_text(encoding='utf-8-sig'))

parser = argparse.ArgumentParser()
parser.add_argument('--out', type=Path, default=RALLY / 'critters')
parser.add_argument('--node', default='node')
parser.add_argument('--only', nargs='+', choices=sorted(RIGS))
parser.add_argument('--photos', type=Path, help='Optional JSON mapping photo family to base-color file')
parser.add_argument('--lod-suffix', default='_lod')
parser.add_argument('--prefix', default='')
parser.add_argument('--blend', action='store_true', help='Also save packed Blender sources next to this script')
args = parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
args.out.mkdir(exist_ok=True, parents=True)
if not args.lod_suffix:
    raise ValueError('The two detail levels need different names')
DATA = json.loads(subprocess.check_output(
    [args.node, str(HERE / 'prepare_critters.mjs'), '--json'], cwd=str(ROOT)))
SWATCHES = DATA['swatches']

# Only select local maps in the two approved CC0 photo libraries. Prefer a
# matching material family, with a neutral micrograin fallback for scarce maps.
FAMILIES = {
    'cloth': ('wool', 'felt', 'cloth', 'fabric', 'linen', 'canvas', 'cotton', 'denim', 'leather'),
    'fur': ('fur', 'fleece', 'wool', 'felt', 'carpet', 'fabric', 'cloth', 'leather'),
    'leather': ('leather', 'rubber', 'fabric', 'cloth', 'wood'),
    'metal': ('brushed', 'steel', 'metal', 'aluminium', 'aluminum', 'brass', 'copper', 'iron', 'plastic'),
    'wood': ('wood', 'oak', 'pine', 'walnut', 'plank', 'timber', 'bark'),
    'snow': ('snow', 'frost', 'ice', 'plaster', 'powder', 'fabric'),
}
CHANNEL = re.compile(r'(?i)(?:^|[_. -])(base[ _-]?colou?r|albedo|diffuse|diff|colou?r|col|'
                     r'normal(?:gl|dx)?|nor(?:_gl|_dx)?|nrm|roughness|rough|rgh|ao|'
                     r'disp(?:lacement)?|height|metal(?:lic|ness)?|arm|orm|opacity|specular|bump)(?=$|[_. -])')
EXT = {'.png', '.jpg', '.jpeg', '.tif', '.tiff', '.exr', '.webp'}


def classify(path):
    match = list(CHANNEL.finditer(path.stem))
    if not match:
        return 'plain', path.stem.lower()
    match = match[-1]
    name = match.group(1).lower()
    key = (path.stem[:match.start()] + path.stem[match.end():]).lower().strip('_-. ')
    if name.startswith(('base', 'albedo', 'diff', 'col')):
        return 'color', key
    if name.startswith(('nor', 'nrm')):
        return ('dx' if name.endswith('dx') else 'normal'), key
    if name.startswith(('rough', 'rgh')):
        return 'rough', key
    return name, key


def source_sets():
    groups = {}
    for root in LIBRARIES:
        for file in sorted(root.rglob('*')):
            if file.suffix.lower() not in EXT or not file.is_file():
                continue
            key = str(file.relative_to(root)).lower()
            if re.search(r'preview|thumbnail|render|license|swatch|_thumb|_mask|_logo', key):
                continue
            channel, stem = classify(file)
            groups.setdefault((file.parent, stem), {})[channel] = file
    overrides = json.loads(args.photos.read_text(encoding='utf-8-sig')) if args.photos else {}
    result = {}
    for family, words in FAMILIES.items():
        choices = []
        for (parent, stem), group in groups.items():
            color = group.get('color', group.get('plain'))
            if color is None:
                continue
            rel = str(color.relative_to(ROOT)).lower().split('textures')[-1]
            if family in overrides:
                if color.resolve() != (ROOT / overrides[family]).resolve():
                    continue
                rank = 0
            else:
                rank = next((i for i, word in enumerate(words) if word in rel), None)
                if rank is None:
                    continue
            score = (rank, 'color' not in group, 'normal' not in group, 'rough' not in group, len(rel), rel)
            choices.append((score, dict(group, color=color)))
        if choices:
            result[family] = min(choices, key=lambda a: a[0])[1]
        elif family in overrides:
            raise RuntimeError('Unmatched CC0 photo selection: ' + family)
    if not result:
        raise RuntimeError('No matching CC0 photo maps in ' + str(LIBRARIES) + '. Use --photos.')
    for family in FAMILIES:
        if family not in result:
            fallback = next(k for k in ('cloth', 'leather', 'wood', 'fur', 'snow', 'metal') if k in result)
            print('Missing', family, 'using neutralized', fallback, 'microtexture')
            result[family] = result[fallback]
        print(family, result[family]['color'])
    return result


def photo(path, size, color=False):
    img = bpy.data.images.load(str(path), check_existing=False)
    try:
        if not color:
            img.colorspace_settings.name = 'Non-Color'
        img.scale(size, size)
        pixels = np.empty(size*size*4, np.float32)
        img.pixels.foreach_get(pixels)
        return pixels.reshape(size, size, 4)[:, :, :3].copy()
    finally:
        bpy.data.images.remove(img)


def read_family(group, size):
    source = photo(group['color'], size, True)
    gray = source @ np.array([.2126, .7152, .0722], np.float32)
    normalized = np.clip((gray - gray.mean()) / max(.018, float(gray.std())), -2.3, 2.3)
    if 'rough' in group:
        rough = photo(group['rough'], size)[:, :, 0]
        rough = rough - rough.mean()
    else:
        rough = -.056 * normalized
    if 'normal' in group or 'dx' in group:
        normal = photo(group.get('normal') or group['dx'], size) * 2 - 1
        if 'normal' not in group:
            normal[:, :, 1] *= -1
        normal[:, :, :2] *= .46
    else:
        # Derive the fine relief directly from the photograph's luminance.
        y, x = np.gradient(normalized)
        normal = np.stack((-.16*x, -.16*y, np.ones_like(y)), axis=-1)
    normal /= np.maximum(np.linalg.norm(normal, axis=2, keepdims=True), .001)
    return normalized, rough, .5+.5*normal


def linear(hex_code):
    x = np.array(list(bytes.fromhex(hex_code)), np.float32) / 255
    return np.where(x <= .04045, x/12.92, ((x+.055)/1.055)**2.4)


def atlas(name, keys, textures, tile):
    side = math.ceil(math.sqrt(len(keys)))
    pad = max(4, tile//24)
    size = side * (tile+2*pad)
    images = {k: np.ones((size, size, 4), np.float32) for k in ('Color', 'Normal', 'MR', 'Glow')}
    uv = {}
    for i, key in enumerate(keys):
        hex_code, family, rough, metal, emission = SWATCHES[key]
        gray, grain, normal = textures[family]
        base = linear(hex_code)
        contrast = .068 if family == 'metal' else .132
        color = base[None,None,:]*(1+contrast*gray[:,:,None])
        mr = np.stack((np.ones_like(gray), rough+.64*grain, np.full_like(gray,metal)), axis=-1)
        values = {'Color': color, 'Normal': normal, 'MR': mr, 'Glow': color*emission/1.75}
        x, y = i%side*(tile+2*pad), i//side*(tile+2*pad)
        uv[key] = ((x+pad+.5)/size, (y+pad+.5)/size, (tile-1)/size)
        for channel, src in values.items():
            block = np.pad(np.clip(src, 0, 1), ((pad,pad),(pad,pad),(0,0)), mode='edge')
            images[channel][y:y+tile+2*pad, x:x+tile+2*pad, :3] = block
    mat = bpy.data.materials.new(name + '_PBR')
    mat.use_nodes = True
    tree = mat.node_tree
    bsdf = next(n for n in tree.nodes if n.type == 'BSDF_PRINCIPLED')
    nodes = {}
    for i,(channel, pixels) in enumerate(images.items()):
        is_data = channel in ('Normal', 'MR')
        img = bpy.data.images.new(name+'_'+channel, width=size, height=size, alpha=False, is_data=is_data)
        img.colorspace_settings.name = 'Non-Color' if is_data else 'sRGB'
        img.pixels.foreach_set(pixels.ravel())
        img.update()
        img.file_format = 'PNG'
        img.pack()
        tex = tree.nodes.new('ShaderNodeTexImage')
        tex.image = img
        tex.location = (-800, 420-310*i)
        nodes[channel] = tex.outputs['Color']
    tree.links.new(nodes['Color'], bsdf.inputs['Base Color'])
    tree.links.new(nodes['Glow'], bsdf.inputs['Emission Color'])
    bsdf.inputs['Emission Strength'].default_value = 1.75
    split = tree.nodes.new('ShaderNodeSeparateColor')
    split.location = (-420,-260)
    tree.links.new(nodes['MR'], split.inputs[0])
    tree.links.new(split.outputs[1], bsdf.inputs['Roughness'])
    tree.links.new(split.outputs[2], bsdf.inputs['Metallic'])
    nm = tree.nodes.new('ShaderNodeNormalMap')
    nm.location = (-420,100)
    tree.links.new(nodes['Normal'], nm.inputs['Color'])
    tree.links.new(nm.outputs['Normal'], bsdf.inputs['Normal'])
    return mat, uv


def blender_vectors(values):
    xyz = np.asarray(values, dtype=np.float32).reshape(-1, 3)
    return np.stack((xyz[:,0], -xyz[:,2], xyz[:,1]), axis=-1)


def make_part(root, name, pivot, data, mat, layout):
    mesh = bpy.data.meshes.new(name)
    verts = blender_vectors(data['positions'])
    tris = np.asarray(data['indices'], dtype=np.int32).reshape(-1, 3)
    mesh.from_pydata(verts.tolist(), [], tris.tolist())
    mesh.update()
    if mesh.validate(verbose=True):
        raise RuntimeError('Invalid geometry in ' + name)
    mesh.materials.append(mat)
    for poly in mesh.polygons:
        poly.use_smooth = True
    uv = mesh.uv_layers.new(name='UVMap')
    coords = np.asarray(data['uvs'], np.float32).reshape(-1, 2)[tris]
    regions = np.asarray([layout[k] for k in data['materials']], np.float32)
    mapped = regions[:, None, :2] + coords*regions[:, None, 2:3]
    uv.data.foreach_set('uv', mapped.ravel())
    mesh.normals_split_custom_set_from_vertices(blender_vectors(data['normals']).tolist())
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.parent = root
    obj.location = (pivot[0], -pivot[2], pivot[1])
    return obj


def inspect(path, pivots):
    with path.open('rb') as stream:
        magic, version, _, length, tag = struct.unpack('<4sIII4s', stream.read(20))
        if (magic,version,tag) != (b'glTF',2,b'JSON'):
            raise ValueError('Invalid GLB header ' + str(path))
        gltf = json.loads(stream.read(length))
    nodes = gltf['nodes']
    roots = gltf['scenes'][gltf.get('scene', 0)]['nodes']
    if len(roots)!=1 or gltf.get('skins') or gltf.get('animations'):
        raise ValueError('Expected one rigid root ' + str(path))
    root = nodes[roots[0]]
    children = {nodes[i]['name']:nodes[i] for i in root['children']}
    if set(children)!=set(pivots) or len(nodes)!=len(pivots)+1:
        raise ValueError(f'Unexpected part names: {list(children)}')
    total = 0
    for name, pos in pivots.items():
        node = children[name]
        if node.get('children') or 'matrix' in node or not np.allclose(node.get('translation',[0,0,0]),pos,atol=1e-5):
            raise ValueError(f'Bad exported pivot: {name} {node}')
        if not np.allclose(node.get('rotation',[0,0,0,1]),[0,0,0,1],atol=1e-5) or not np.allclose(node.get('scale',[1,1,1]),[1,1,1]):
            raise ValueError('Unexpected part transform ' + name)
        prims = gltf['meshes'][node['mesh']]['primitives']
        if len(prims)!=1 or 'TEXCOORD_0' not in prims[0]['attributes']:
            raise ValueError('Expected one textured primitive for ' + name)
        total += gltf['accessors'][prims[0]['attributes']['POSITION']]['count']
    for material in gltf['materials']:
        pbr = material['pbrMetallicRoughness']
        if 'baseColorTexture' not in pbr or 'metallicRoughnessTexture' not in pbr or 'normalTexture' not in material:
            raise ValueError('Missing exported texture: ' + str(material))
    print(path, len(children), 'parts,', total, 'vertices')


def build(kind, level, textures, tile):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    name = args.prefix+kind+(args.lod_suffix if level=='lod' else '')
    data = DATA['models'][level][kind]
    keys = sorted({key for m in data.values() for key in m['materials']})
    mat, layout = atlas(name, keys, textures, tile)
    parent = bpy.data.objects.new(kind, None)
    bpy.context.collection.objects.link(parent)
    pivots = RIGS[kind]['parts']
    for part,pivot in pivots.items():
        make_part(parent, part, pivot, data[part], mat, layout)
    bpy.context.view_layer.update()
    if args.blend:
        folder = HERE / 'critters'
        folder.mkdir(exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=str(folder / (name+'.blend')), copy=True)
    dest = args.out / (name+'.glb')
    staging = dest.with_name(name+'.pending.glb')
    result = bpy.ops.export_scene.gltf(
        filepath=str(staging), export_format='GLB', export_yup=True,
        export_animations=False, export_skins=False, export_apply=False,
        export_normals=True, export_texcoords=True, export_tangents=True,
        export_materials='EXPORT', export_image_format='AUTO')
    if 'FINISHED' not in result:
        raise RuntimeError('glTF export failed ' + str(staging))
    inspect(staging, pivots)
    staging.replace(dest)


def main():
    if not bpy.app.background:
        raise RuntimeError('Run with blender --background --factory-startup')
    groups = source_sets()
    for level,tile in [('tv',224),('lod',96)]:
        textures = {key:read_family(group,tile) for key,group in groups.items()}
        for kind in (args.only or list(RIGS)):
            print(kind, DATA['counts'][kind])
            build(kind,level,textures,tile)


if __name__ == '__main__':
    main()
