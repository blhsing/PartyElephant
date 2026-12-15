"""Build the shared Rally roadside atlas and phone GLB in Blender 5.2.

blender -b --factory-startup --python assets-src/rally/phone_props_pack.py -- [outdir=...] [sheet=...]
Relative paths start at the repo root. PE_OUT receives a flat copy of the deliverables.
"""
from collections import Counter, defaultdict
from pathlib import Path
from math import ceil, sqrt, radians, cos, sin, tau
from random import Random
from mathutils import Vector, Matrix
import json
import os
import re
import shutil
import struct
import sys

import bpy
import bmesh
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
SRC = ROOT / "game/assets/minigames/rally"
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OPTIONS = dict(s.split("=", 1) for s in ARGS if "=" in s)
OUT = (ROOT / OPTIONS.get("outdir", SRC / "phone")).resolve()
SHEET = (ROOT / OPTIONS.get("sheet", ".local/shots/phone_props_sheet.png")).resolve()
RETURN_DIR = (ROOT / os.environ["PE_OUT"]).resolve() if os.environ.get("PE_OUT") else None
STEM = "rally_phone_props"
N, PAD, SS = 1024, 4, 2
# Key, TV file, maximum triangles, relative projected area in the atlas.
PLAN = [
    ("fir_large", "wk_fir_large_c", 1600, 16),
    ("fir_large_b", "wk_fir_large_b", 1600, 16),
    ("fir_medium", "wk_fir_medium_c", 1100, 12),
    ("fir_medium_b", "wk_fir_medium_b", 1100, 12),
    ("fir_small", "wk_fir_small_c", 700, 9),
    ("fir_small_b", "wk_fir_small_b", 700, 9),
    ("fir_large_far", "wk_fir_large_lod", 6, 8),
    ("fir_medium_far", "wk_fir_medium_lod", 6, 7),
    ("fir_small_far", "wk_fir_small_lod", 6, 6),
    ("snowman", "prop_snowman", 600, 6),
    ("lamp_post", "deco_lamp_post", 400, 4),
    ("lantern", "deco_lantern", 250, 3),
    ("banner_pole", "deco_banner_pole", 300, 4),
    ("present_pile", "deco_present_pile", 600, 4),
    ("present", "prop_present", 300, 4),
    ("candy_cane_tree", "prop_candy_cane_tree", 900, 9),
    ("snow_rock", "deco_snow_rock", 400, 5),
    ("snow_mound", "fx_snow_mound", 150, 2),
    ("snowbank", "deco_snowbank_long", 400, 5),
    ("cottage", "deco_cottage_lit", 800, 7),
    ("trail_fence", "wk_trail_fence", 300, 4),
    ("trail_marker", "wk_trail_marker", 120, 3),
    ("trail_stones", "wk_trail_stones", 250, 3),
]
SC = bpy.context.scene
UV = "PhoneAtlas"
SOURCE = "TV_UV"
CARDS, GLOW = set(), set()
TINTS = {}


def log(*a):
    print("[phone]", *a, flush=True)


def deliver(*paths):
    if RETURN_DIR is None:
        return
    RETURN_DIR.mkdir(parents=True, exist_ok=True)
    for path in paths:
        dest = RETURN_DIR / path.name
        if dest.exists() and path.samefile(dest):
            continue
        shutil.copy2(path, dest)
        log("copied", dest)


def activate(o):
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    bpy.context.view_layer.objects.active = o


def shader(m):
    return next((n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)


def classify(key, m, spec):
    desc = spec.get("pbrMetallicRoughness", {})
    TINTS[m] = desc.get("baseColorFactor", [1., 1., 1., 1.])[:3]
    nt = m.node_tree
    p = shader(m)
    image = next((n for n in nt.nodes if n.type == 'TEX_IMAGE' and n.image
                  and not n.image.colorspace_settings.is_data), None)
    if not p:
        # KHR_materials_unlit billboards can import as an emission graph.
        p = nt.nodes.new("ShaderNodeBsdfPrincipled")
        desc = spec.get("pbrMetallicRoughness", {})
        rgba = desc.get("baseColorFactor", [1, 1, 1, 1])
        p.inputs["Base Color"].default_value = rgba
        p.inputs["Alpha"].default_value = rgba[3]
        if image:
            tint = nt.nodes.new("ShaderNodeMixRGB")
            tint.blend_type = 'MULTIPLY'
            tint.inputs[0].default_value = 1
            tint.inputs[1].default_value = rgba
            nt.links.new(image.outputs["Color"], tint.inputs[2])
            nt.links.new(tint.outputs[0], p.inputs["Base Color"])
        out = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL' and n.is_active_output)
        nt.links.new(p.outputs[0], out.inputs["Surface"])
    a = p.inputs["Alpha"]
    if key.startswith("fir_") and (key.endswith("_far") or
            spec.get("alphaMode", "OPAQUE") != "OPAQUE" or a.is_linked or a.default_value < .99
            or (image and re.search("needle|frond|foliage|cutout|impost", m.name.lower()))):
        if image and not a.is_linked:
            nt.links.new(image.outputs["Alpha"], a)
        CARDS.add(m)
    if key in ("lantern", "lamp_post", "cottage"):
        em = p.inputs["Emission Color"]
        active = (em.is_linked or max(em.default_value[:3]) > .001) and (
            p.inputs["Emission Strength"].default_value > 0 or p.inputs["Emission Strength"].is_linked)
        name = re.sub(r"\.\d+$", "", m.name.lower())
        if active or re.search("flame|glow|emit|emiss|bulb|window|pane|glass|light_core", name):
            GLOW.add(m)
    for n in m.node_tree.nodes:
        if n.type == 'TEX_IMAGE' and (not n.image or not n.image.size[0]):
            log("WARNING missing texture", key, m.name, n.image and n.image.filepath)


def read_prop(key, path):
    with path.open("rb") as f:
        f.seek(12)
        length, kind = struct.unpack("<II", f.read(8))
        assert kind == 0x4E4F534A, path
        specs = {v.get("name", ""): v for v in json.loads(f.read(length)).get("materials", [])}
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(path), import_pack_images=False, merge_vertices=False)
    bpy.context.view_layer.update()
    new = [o for o in bpy.data.objects if o not in before]
    parts = [o for o in new if o.type == 'MESH' and len(o.data.polygons)]
    if not parts:
        raise RuntimeError(f"No meshes in {path}")
    # Keep node transforms including the glTF basis conversion, without recentering.
    matrices = [o.matrix_world.copy() for o in parts]
    for o, world in zip(parts, matrices):
        o.parent = None
        if o.data.users > 1:
            o.data = o.data.copy()
        o.data.transform(world)
        o.matrix_world = Matrix.Identity(4)
        if world.to_3x3().determinant() < 0:
            o.data.flip_normals()
        if not o.data.materials:
            mat = bpy.data.materials.new("Default")
            mat.use_nodes = True
            o.data.materials.append(mat)
        if o.data.uv_layers:
            o.data.uv_layers[0].name = SOURCE
        else:
            o.data.uv_layers.new(name=SOURCE)
        for m in o.data.materials:
            if m:
                classify(key, m, specs.get(m.name, specs.get(re.sub(r"\.\d+$", "", m.name), {})))
    for o in new:
        if o not in parts:
            bpy.data.objects.remove(o, do_unlink=True)
    obj = parts[0]
    activate(obj)
    if len(parts) > 1:
        for o in parts:
            o.select_set(True)
        bpy.ops.object.join()
    obj.name = key
    obj.data.name = key
    if obj.data.has_custom_normals:
        if "custom_normal" in obj.data.attributes:
            obj.data.attributes.remove(obj.data.attributes["custom_normal"])
        elif hasattr(bpy.ops.mesh, "customdata_custom_splitnormals_clear"):
            bpy.ops.mesh.customdata_custom_splitnormals_clear()
    return obj


def islands(bm):
    # Use topology here. Two intersecting branches need independent reduction.
    bm.faces.index_update()
    seen = set()
    for start in bm.faces:
        if start in seen:
            continue
        group = [start]
        seen.add(start)
        for f in group:
            for e in f.edges:
                for other in e.link_faces:
                    if other not in seen:
                        group.append(other)
                        seen.add(other)
        yield group


def trim(bm, keep):
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f not in keep], context='FACES')
    loose = [v for v in bm.verts if not v.link_faces]
    if loose:
        bmesh.ops.delete(bm, geom=loose, context='VERTS')


def thin_cards(bm, budget):
    # glTF may split the diagonal of a quad at a vertex attribute seam.
    # Only weld single triangles sharing the same edge, material and UVs.
    groups = list(islands(bm))
    uv = bm.loops.layers.uv.get(SOURCE)
    if uv and any(len(g) == 1 for g in groups):
        edges = {}
        pairs = {}
        used = set()
        for group in groups:
            if len(group) != 1:
                continue
            f = group[0]
            for loop in f.loops:
                ends = [(tuple(l.vert.co) + tuple(l[uv].uv), l.vert)
                        for l in (loop, loop.link_loop_next)]
                ends.sort(key=lambda item: item[0])
                signature = (f.material_index, ends[0][0], ends[1][0])
                if signature in edges:
                    other, prev = edges[signature]
                    if other not in used and other.normal.dot(f.normal) > .5:
                        for (_, a), (_, b) in zip(ends, prev):
                            if a != b:
                                pairs[a] = b
                        used.update((other, f))
                        break
                else:
                    edges[signature] = f, ends
        if pairs:
            bmesh.ops.weld_verts(bm, targetmap=pairs)
            bm.normal_update()
            groups = list(islands(bm))
    if len(bm.faces) <= budget:
        return
    # Farthest-point sampling in position and direction space. Seed the envelope,
    # then fill gaps between tiers. Retain both triangles and UVs of each card.
    centers, directions, area = [], [], []
    for group in groups:
        centers.append(tuple(sum((f.calc_center_median() for f in group), Vector()) / len(group)))
        directions.append(tuple(group[0].normal))
        area.append(sum(f.calc_area() for f in group))
    pos = np.asarray(centers)
    span = np.maximum(np.ptp(pos, axis=0), .001)
    pts = np.column_stack((pos / span, np.array(directions) * .13))
    pts[:, 2] *= 1.65
    cost = np.array([len(g) for g in groups])
    priority = np.maximum(np.array(area) / cost, 1e-10) ** .35
    distance = np.full(len(groups), np.inf)
    keep = set()
    seeds = list(pos.argmax(axis=0)) + list(pos.argmin(axis=0))
    while np.any((cost <= budget) & (distance >= 0)):
        if seeds:
            i = seeds.pop()
            if cost[i] > budget or distance[i] < 0:
                continue
        else:
            i = int(np.argmax(np.where(cost <= budget, distance * priority, -1e30)))
        keep.update(groups[i])
        budget -= int(cost[i])
        distance = np.minimum(distance, np.sum((pts - pts[i]) ** 2, axis=1))
        distance[i] = -1
    if not keep:
        raise RuntimeError("No whole card fits. Check source topology.")
    log("  cards", len(bm.faces), "->", len(keep), "triangles in", sum(distance < 0), "pieces")
    trim(bm, keep)


def decimate(obj, bm, target):
    # Weld the solid UV splits only. Blender keeps original per-corner UVs.
    if len(bm.faces) <= target:
        return
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-5)
    bm.normal_update()
    bm.to_mesh(obj.data)
    obj.data.update()
    activate(obj)
    mod = obj.modifiers.new("Solid LOD", 'DECIMATE')
    mod.use_collapse_triangulate = True
    dg = bpy.context.evaluated_depsgraph_get()
    lo, hi = 0., 1.
    ratio = min(1., target / max(1, len(bm.faces)))
    best = None
    for _ in range(9):
        mod.ratio = ratio
        bpy.context.view_layer.update()
        candidate = obj.evaluated_get(dg).data
        count = len(candidate.loop_triangles)
        if count and (best is None or
                      (count <= target, -abs(count - target)) > (best[0] <= target, -abs(best[0] - target))):
            if best:
                best[1].free()
            temp = bmesh.new()
            temp.from_mesh(candidate)
            best = count, temp
        if target * .96 <= count <= target:
            break
        if count > target:
            hi = ratio
        else:
            lo = ratio
        ratio = (lo + hi) * .5
    obj.modifiers.remove(mod)
    if not best:
        raise RuntimeError("Empty solid LOD for " + obj.name)
    temp = best[1]
    bmesh.ops.triangulate(temp, faces=list(temp.faces))
    if len(temp.faces) > target:
        # Some disconnected ornaments cannot collapse any further.
        groups = list(islands(temp))
        def salience(group):
            boost = 20 if any(obj.data.materials[f.material_index] in GLOW for f in group) else 1
            return boost * sum(f.calc_area() for f in group) / sqrt(len(group))
        keep = set()
        for group in sorted(groups, key=salience, reverse=True):
            if len(group) + len(keep) <= target:
                keep.update(group)
        if not keep:
            raise RuntimeError("Cannot fit solid LOD for " + obj.name)
        log("  trimmed disconnected detail", len(temp.faces), "->", len(keep))
        trim(temp, keep)
    temp.to_mesh(obj.data)
    temp.free()
    bm.clear()
    bm.from_mesh(obj.data)


def bounds(mesh):
    xyz = np.array([tuple(v.co) for v in mesh.vertices])
    return xyz.min(axis=0), xyz.max(axis=0)


def branch_maps(cards, materials):
    """Find the original branch UV rectangles and their stem-to-tip direction."""
    uv = cards.loops.layers.uv[SOURCE]
    best = {}
    for group in islands(cards):
        by_material = defaultdict(list)
        for f in group:
            by_material[f.material_index].extend(f.loops)
        for index, loops in by_material.items():
            coords = np.array([tuple(l[uv].uv) for l in loops])
            span = np.ptp(coords, axis=0)
            if min(span) < 1e-5:
                continue
            xyz = np.array([tuple(l.vert.co) for l in loops])
            radius = np.linalg.norm(xyz[:, :2], axis=1)
            # Prefer a broad lateral bough over a little vertical leader.
            score = np.ptp(radius) * sqrt(span[0] * span[1])
            if index in best and best[index][0] >= score:
                continue
            unit = (coords - coords.min(axis=0)) / span
            slope = (unit - .5).T @ (radius - radius.mean())
            axis = int(np.argmax(abs(slope)))
            best[index] = (score, (index, coords.min(axis=0), span, axis,
                                   slope[axis] < 0, loops[0]))
    maps = [entry[1] for entry in best.values()]
    snowy, green = [], []
    for item in maps:
        m = materials[item[0]]
        names = [m.name] + [n.image.name for n in m.node_tree.nodes
                            if n.type == 'TEX_IMAGE' and n.image]
        dest = snowy if re.search("snow|frost|icecap|powder", " ".join(names).lower()) else green
        dest.append(item)
    return green or maps, snowy or maps


def dress_fir(cards, solids, materials, key, limit, low, high):
    """Staggered whorls of bent, banked boughs with a second hanging spray."""
    green, snow = branch_maps(cards, materials)
    if not green:
        log("WARNING", key, "no usable branch UVs, keeping original card selection")
        return False
    rng = Random("Rally/" + key)
    pick = rng.uniform
    uv = cards.loops.layers.uv[SOURCE]
    fresh = set()
    height = float(high[2] - low[2])
    foot = float(low[2])
    radius = float(max(high[0] - low[0], high[1] - low[1])) * .5
    vertex_colors = [layer for family in (cards.verts.layers.color, cards.verts.layers.float_color)
                     for layer in family.values()]
    corner_colors = [layer for family in (cards.loops.layers.color, cards.loops.layers.float_color)
                     for layer in family.values()]
    layers = {"large": 16, "medium": 13, "small": 10}[key.split("_")[1]]
    phase = pick(0, tau)

    def ribbon(rows, source):
        # Each row is a left/right pair. Preserve the TV alpha and tint data.
        mat, origin, span, axis, reverse, example = source
        coords = {}
        pairs = []
        for t, left, right in rows:
            pair = []
            for s, co in enumerate((left, right)):
                v = cards.verts.new(co)
                for layer in vertex_colors:
                    v[layer] = example.vert[layer]
                st = [float(s), float(s)]
                st[axis] = 1-t if reverse else t
                coords[v] = tuple(origin + span * st)
                pair.append(v)
            pairs.append(pair)
        for (a, b), (c, d) in zip(pairs, pairs[1:]):
            for triangle in ((a, c, d), (a, d, b)):
                f = cards.faces.new(triangle)
                f.material_index = mat
                fresh.add(f)
                for l in f.loops:
                    for layer in corner_colors:
                        l[layer] = example[layer]
                    l[uv].uv = coords[l.vert]

    # Six tapering bark panels. Prefer source bark, then the most central solid.
    bark = {}
    for f in solids.faces:
        mat = f.material_index
        name = materials[mat].name.lower()
        priority = int(bool(re.search("trunk|bark|stem|wood", name)))
        verts = [v.co for v in f.verts]
        score = (priority, -min(v.x*v.x + v.y*v.y for v in verts))
        if mat not in bark or score > bark[mat][0]:
            bark[mat] = score, f
    if bark:
        _, f = max(bark.values(), key=lambda item: item[0])
        for j in range(6):
            corners = []
            for t, width in ((0., .068), (1., .012)):
                corners.append((t, *[(radius*width*cos(a), radius*width*sin(a),
                                      foot+height*t*.94)
                                     for a in (tau*(j+1)/6, tau*j/6)]))
            # The bark uses its own solid material and gets a regular atlas chart.
            ribbon(corners, (f.material_index, np.array([j/6, 0.]), np.array([1/6, 3.]),
                             1, False, green[0][-1]))

    # Leave room for five tip sprays and the six-triangle interior silhouette.
    arms = (limit - len(fresh) - 10 - 6) // 6
    density = np.linspace(1.22, .68, layers)
    ends = np.rint(np.cumsum(density) * arms / sum(density)).astype(int)
    start = 0
    for level, end in enumerate(ends):
        count = int(end) - start
        start = int(end)
        t = level / (layers - 1)
        # Profile is widest a little above the foot. The crown narrows slowly
        # through its middle and carries short snowy sprays right up to the tip.
        breadth = (1 - .91*t)**.94 * (.89 if level == 0 else 1.)
        phase += 2.399963 + pick(-.12, .12)
        for j in range(count):
            angle = phase + tau * (j + pick(-.23, .23)) / count
            outward = Vector((cos(angle), sin(angle), 0))
            across = Vector((-sin(angle), cos(angle), 0))
            up = Vector((0, 0, 1))
            reach = radius * breadth * pick(.84, 1.03)
            root = foot + height * (.239 + .716*t + pick(-.015, .015))
            drop = height * (.059 + .094*breadth) * pick(.83, 1.13)
            width = reach * max(.245, 4.65/count) * pick(.9, 1.17)
            twist = pick(-.37, .37)
            lean = pick(-.34, .34) * width

            def row(s, distance, sag, half, bank, side=0.):
                mid = (outward * (reach * distance) + across * (lean * distance + side)
                       + up * (root - drop * sag))
                wing = (across * cos(bank) + up * sin(bank)) * (width * half)
                # Keep the lowest spray clear of the snow and let the stem
                # define the bottom bound even on the broad small firs.
                mid.z = max(mid.z, foot + height*.029 + abs(wing.z))
                return s, mid - wing, mid + wing

            # Upper surface catches snow, with a kink halfway along the spray.
            mat = rng.choice(snow if rng.random() < .58 else green)
            ribbon([row(0., .035, 0., .32, twist),
                    row(.52, .54, .32, 1., twist*.62),
                    row(1., 1., 1., .80, twist)], mat)
            # A steeper secondary plane keeps needles visible from road height.
            bank = pick(.79, 1.22) * (-1 if (level+j) % 2 else 1)
            offset = width * pick(-.22, .22)
            ribbon([row(0., .17, .13, .43, bank, offset),
                    row(1., .94, 1.07, .86, bank, offset)], rng.choice(green))

    for j in range(5):
        a = phase + tau * j / 5
        u = Vector((cos(a), sin(a), 0))
        v = Vector((-sin(a), cos(a), 0))
        base = Vector((0, 0, low[2] + .87*height)) + u*(radius*.016)
        tip = Vector((0, 0, high[2] - height*.009*j)) + u*(radius*.017*j)
        ribbon([(0., base-v*(radius*.069), base+v*(radius*.069)),
                (1., tip-v*(radius*.019), tip+v*(radius*.019))], rng.choice(green))
    trim(cards, fresh)
    cards.normal_update()
    log(" ", key, layers, "tiers,", arms, "boughs,", len(fresh), "tris before core",
        "green/snow", [materials[m[0]].name for m in green], [materials[m[0]].name for m in snow])
    return True


def add_fir_cores(objects):
    # Use the existing baked impostor UVs for an inset silhouette. These
    # interior cards cost no new atlas space and never occlude the AO bake.
    for key, _, limit, _ in PLAN:
        if key not in objects or not key.startswith("fir_") or key.endswith("_far"):
            continue
        o = objects[key]
        far = objects.get(key.removesuffix("_b") + "_far")
        if not far or len(o.data.loop_triangles) + len(far.data.loop_triangles) > limit:
            log("WARNING", key, "no inset core")
            continue
        a, b = bounds(o.data)
        c, d = bounds(far.data)
        scale = (b-a) / np.maximum(d-c, 1e-6)
        scale[:2] *= .85
        scale[2] *= .97
        offset = ((a+b) - (c+d)*scale) * .5
        bm = bmesh.new()
        bm.from_mesh(o.data)
        layer = bm.loops.layers.uv[UV]
        source = far.data.uv_layers[UV].uv
        verts = [bm.verts.new(tuple(np.array(tuple(v.co))*scale + offset))
                 for v in far.data.vertices]
        for p in far.data.polygons:
            f = bm.faces.new([verts[i] for i in p.vertices])
            f.material_index = 0  # All fir surfaces use atlas.
            for l, i in zip(f.loops, p.loop_indices):
                l[layer].uv = source[i].vector
        bm.normal_update()
        bm.to_mesh(o.data)
        bm.free()
        o.data.update()
        assert len(o.data.loop_triangles) <= limit
        log(" ", key, len(o.data.loop_triangles), "/", limit, "tris including inset core")


def reduce_prop(obj, key, budget):
    me = obj.data
    low, high = bounds(me)
    solids = bmesh.new()
    solids.from_mesh(me)
    bmesh.ops.triangulate(solids, faces=list(solids.faces))
    solids.normal_update()
    original = len(solids.faces)
    cards = solids.copy()
    trim(cards, {f for f in cards.faces if me.materials[f.material_index] in CARDS})
    trim(solids, {f for f in solids.faces if me.materials[f.material_index] not in CARDS})
    if key.startswith("fir_") and not cards.faces:
        log("WARNING", key, "no cutout material detected", [m.name for m in me.materials])
    near = key.startswith("fir_") and not key.endswith("_far")
    if near and cards.faces and dress_fir(cards, solids, me.materials, key, budget, low, high):
        solids.free()
        solids = bmesh.new()
    elif cards.faces:
        reserve = min(len(solids.faces), max(28, int(budget * .18))) if solids.faces else 0
        thin_cards(cards, budget - reserve)
    if solids.faces:
        decimate(obj, solids, budget - len(cards.faces))
    if cards.faces:
        cards.to_mesh(me)
        solids.from_mesh(me)
    cards.free()
    flat = [f for f in solids.faces if f.calc_area() < 1e-12]
    if flat:
        log("  removed degenerate triangles", len(flat))
        trim(solids, set(solids.faces) - set(flat))
    solids.to_mesh(me)
    solids.free()
    me.update()
    # Restore the original bounds about the original pivot after edge collapses.
    a, b = bounds(me)
    factor = np.divide(high - low, b - a, out=np.ones(3), where=(b - a) > 1e-6)
    if np.any(np.abs(factor - 1) > .15):
        log("WARNING", key, "envelope correction", factor.round(3))
    for v in me.vertices:
        v.co = tuple(low + (np.asarray(v.co) - a) * factor)
    me.update()
    assert 0 < len(me.loop_triangles) <= budget, key
    if key.endswith("_far"):
        assert len(me.loop_triangles) == original, key
    if key in ("lamp_post", "lantern", "cottage"):
        names = sorted({me.materials[p.material_index].name for p in me.polygons
                        if me.materials[p.material_index] in GLOW})
        log("  emit", names or "WARNING no luminous material", [m.name for m in me.materials])
    return original


class Patch:
    """One unrotated chart. Repeated needle cards reuse their original UV footprint."""
    def __init__(self, obj, indexes, xy, weight, card=False):
        self.obj, self.card = obj, card
        # The LOD has been triangulated and every chart is material-homogeneous.
        face = obj.data.polygons[int(indexes[0]) // 3]
        self.material = obj.data.materials[face.material_index]
        self.indexes = np.asarray(indexes)
        xy = np.asarray(xy, dtype=float)
        self.span = np.maximum(np.ptp(xy, axis=0), 1e-8)
        self.xy = (xy - xy.min(axis=0)) / self.span
        if not card and len(indexes) == 3:
            # A near-collinear sliver can survive the mesh decimator but lose
            # its projected area at float precision. Give its three corners
            # distinct texel centres. The original TV sampling UVs stay intact.
            u, v = self.xy[1:] - self.xy[0]
            if abs(u[0]*v[1] - u[1]*v[0]) < .01:
                self.xy = np.array([[0., 0.], [1., 0.], [0., 1.]])
                self.span = np.ones(2)
        self.weight = weight
        self.copies = []

    def place(self, density):
        aspect = min(12., max(1/12, self.span[0] / self.span[1]))
        size = density * sqrt(self.weight)
        # Even bounds give the 512 version two complete guard texels per side.
        self.w = 2 * max(2, round(size * sqrt(aspect) / 2))
        self.h = 2 * max(2, round(size / sqrt(aspect) / 2))
        return self.w + PAD*2, self.h + PAD*2

    def write(self, buffers, baking):
        scale = np.array([self.w - 1, self.h - 1])
        origin = np.array([self.x, self.y]) + PAD + .5
        target = buffers[self.obj]
        target[self.indexes] = (origin + self.xy * scale) / N
        # Keep duplicate branches in the AO scene but out of the bake tile.
        for idx, xy in self.copies:
            target[idx] = -2 if baking else (origin + xy * scale) / N


def charts(o, weight):
    me = o.data
    me.uv_layers.new(name=UV, do_init=False)
    src = me.uv_layers[SOURCE].uv
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    bm.faces.index_update()
    solid, foliage = [], {}
    # Split by material before projection to keep paint and trim away from
    # neighbouring wood, metal or snow, including at the lower resolution.
    remaining = {f for f in bm.faces if me.materials[f.material_index] not in CARDS}
    for seed in sorted(remaining, key=lambda f: (-f.calc_area(), f.index)):
        if seed not in remaining:
            continue
        remaining.remove(seed)
        group = [seed]
        axis = seed.normal.copy()
        for f in group:
            for edge in f.edges:
                for g in edge.link_faces:
                    if (g in remaining and g.material_index == seed.material_index
                            and g.normal.dot(axis) > .60 and g.normal.dot(f.normal) > .60):
                        group.append(g)
                        remaining.remove(g)
        edge = max(seed.edges, key=lambda e: e.calc_length())
        u = (edge.verts[1].co - edge.verts[0].co).normalized()
        v = axis.cross(u)
        idx = [i for f in group for i in me.polygons[f.index].loop_indices]
        xy = [(u.dot(me.vertices[me.loops[i].vertex_index].co),
               v.dot(me.vertices[me.loops[i].vertex_index].co)) for i in idx]
        # Sublinear weighting keeps ribbons, cheeks, bulbs and rails legible.
        area = sum(f.calc_area() for f in group)
        solid.append(Patch(o, idx, xy, max(area, 1e-9) ** .77))
    for group in islands(bm):
        by_mat = defaultdict(list)
        for f in group:
            if me.materials[f.material_index] in CARDS:
                by_mat[f.material_index].extend(me.polygons[f.index].loop_indices)
        for mat, idx in by_mat.items():
            xy = np.array([tuple(src[i].vector) for i in idx])
            signature = (mat, tuple(sorted(map(tuple, xy.round(5)))))
            if signature in foliage:
                chart = foliage[signature]
                chart.copies.append((idx, (xy - xy.min(axis=0)) / chart.span))
            else:
                foliage[signature] = Patch(o, idx, xy, 1, True)
    bm.free()
    for p in foliage.values():
        p.weight = sqrt(1 + len(p.copies))
    fraction = .89 if solid and foliage else float(bool(foliage))
    for group, share in [(solid, 1 - fraction), (list(foliage.values()), fraction)]:
        total = sum(p.weight for p in group)
        for p in group:
            p.weight *= weight * share / total
            yield p


def pack(patches):
    # Best-fit shelves, tallest first. Binary search for the largest common
    # texel density that leaves the full gutter even around the smallest trim.
    def attempt(scale):
        boxes = [(p.place(scale), p) for p in patches]
        shelves = []
        bottom = 0
        for (w, h), p in sorted(boxes, key=lambda t: t[0][::-1], reverse=True):
            row = max((s for s in shelves if s[0] + w <= N), key=lambda s: s[0], default=None)
            if row is None:
                if w > N or bottom + h > N:
                    return False
                row = [0, bottom]
                shelves.append(row)
                bottom += h
            p.x, p.y = row
            row[0] += w
        return True
    low, high = 0, N
    if not attempt(0):
        raise RuntimeError(f"{len(patches)} islands exceed atlas space at 4px padding")
    for _ in range(16):
        mid = (low + high) / 2
        if attempt(mid):
            low = mid
        else:
            high = mid
    assert attempt(low)
    log(len(patches), "charts,", sum(len(p.copies) for p in patches), "shared card instances")


def assign_uv(objects, patches, baking):
    arrays = {o: np.zeros((len(o.data.loops), 2), dtype=np.float32) for o in objects}
    for p in patches:
        p.write(arrays, baking)
    for o, data in arrays.items():
        me = o.data
        me.uv_layers[UV].uv.foreach_set("vector", data.ravel())
        me.uv_layers.active = me.uv_layers[UV]
        me.uv_layers[UV].active_render = True
        me.update()


def make_bake_mesh(objects):
    # One bake job per pass. Separate the props so AO only sees local geometry.
    copies = []
    offset = 0.
    for o in objects:
        o.hide_render = True
        clone = o.copy()
        clone.data = o.data.copy()
        SC.collection.objects.link(clone)
        clone.hide_render = False
        clone.location.x = offset
        offset += 3 * max(1., max(o.dimensions)) + 10.
        copies.append(clone)
    activate(copies[0])
    for clone in copies:
        clone.select_set(True)
    if len(copies) > 1:
        bpy.ops.object.join()
    return copies[0]


def bind_source(m, target):
    nt = m.node_tree
    uv = nt.nodes.new("ShaderNodeUVMap")
    uv.uv_map = SOURCE
    # The source UV must stay explicit when the active render UV changes.
    for n in list(nt.nodes):
        if n.type == 'TEX_IMAGE' and not n.inputs["Vector"].is_linked:
            nt.links.new(uv.outputs[0], n.inputs["Vector"])
        if n.type == 'TEX_COORD':
            for link in list(n.outputs["UV"].links):
                nt.links.new(uv.outputs[0], link.to_socket)
        if n.type == 'UVMAP':
            n.uv_map = SOURCE
        if n.type == 'NORMAL_MAP':
            n.uv_map = SOURCE
    dest = nt.nodes.new("ShaderNodeTexImage")
    dest.image = target
    nt.nodes.active = dest
    return dest


def feed(nt, source, dest):
    if source.is_linked:
        nt.links.new(source.links[0].from_socket, dest)
    else:
        dest.default_value = source.default_value


def emission_pass(m, mask):
    nt = m.node_tree
    bs = shader(m)
    out = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL' and n.is_active_output)
    emission = nt.nodes.new("ShaderNodeEmission")
    nt.links.new(emission.outputs[0], out.inputs["Surface"])
    if mask:
        # G encodes coverage, even for a completely transparent needle texel.
        rgb = nt.nodes.new("ShaderNodeCombineColor")
        rgb.inputs[1].default_value = 1.
        feed(nt, bs.inputs["Alpha"], rgb.inputs[0])
        nt.links.new(rgb.outputs[0], emission.inputs[0])
        return
    color = bs.inputs["Base Color"]
    if m in GLOW:
        light = bs.inputs["Emission Color"]
        if light.is_linked or max(light.default_value[:3]) > .001:
            mix = nt.nodes.new("ShaderNodeMixRGB")
            mix.blend_type = 'LIGHTEN'
            mix.inputs[0].default_value = 1.
            feed(nt, color, mix.inputs[1])
            feed(nt, light, mix.inputs[2])
            nt.links.new(mix.outputs[0], emission.inputs[0])
        else:
            feed(nt, color, emission.inputs[0])
        return
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
    ao.inputs["Distance"].default_value = .55 if m in CARDS else .28
    ao.samples = 12
    mix = nt.nodes.new("ShaderNodeMixRGB")
    mix.blend_type = 'MULTIPLY'
    mix.inputs[0].default_value = .16 if m in CARDS else .23
    feed(nt, color, mix.inputs[1])
    nt.links.new(ao.outputs["AO"], mix.inputs[2])
    nt.links.new(mix.outputs[0], emission.inputs[0])


def inside(p, samples=SS):
    x, y = p.x + PAD, p.y + PAD
    return (slice(y*samples, (y+p.h)*samples), slice(x*samples, (x+p.w)*samples))


def retry_charts(obj, patches, maps, passes):
    """Enlarge missed UV charts on the temporary bake mesh, preserving the AO scene."""
    mask = maps[2]
    missed = [p for p in patches if not np.any(mask[inside(p)][:, :, 1] > .001)]
    if not missed:
        return
    log("coverage retry", len(missed), "of", len(patches), "charts",
        dict(Counter(p.obj.name for p in missed)))
    # Recover loop membership from the packed coordinates. Blender can reorder
    # faces when joining the objects. Hidden duplicate cards have negative UVs.
    layer = obj.data.uv_layers[UV].uv
    original = np.empty((len(layer), 2), dtype=np.float32)
    layer.foreach_get("vector", original.ravel())
    original *= N
    x, y = original.T
    enlarged = np.full_like(original, -2.)
    side = ceil(sqrt(len(missed)))
    cell = N // side
    tiles, overflow = [], []
    for i, p in enumerate(missed):
        scale = min(32, (cell-2) // max(p.w, p.h))
        if scale < 2 and len(missed) > 1:
            overflow.append(p)
            continue
        left, bottom = p.x + PAD, p.y + PAD
        use = (x >= left) & (x < left+p.w) & (y >= bottom) & (y < bottom+p.h)
        if not use.any():
            continue
        u, v = (i % side) * cell + 1, (i // side) * cell + 1
        enlarged[use] = ((original[use] - (left, bottom)) * scale + (u, v)) / N
        tiles.append((p, scale, u * SS, v * SS))
    # Give large misses a separate page instead of skipping them or shrinking
    # them to fit. Split a full overflow list so every recursive call shrinks.
    if overflow:
        page = max(1, len(missed) // 2)
        for start in range(0, len(overflow), page):
            retry_charts(obj, overflow[start:start+page], maps, passes)
    if not tiles:
        return
    layer = obj.data.uv_layers[UV].uv
    layer.foreach_set("vector", enlarged.ravel())
    obj.data.update()
    bpy.context.view_layer.update()
    retry = passes()
    obj.data.uv_layers[UV].uv.foreach_set("vector", (original / N).ravel())
    obj.data.update()
    recovered = 0
    for p, scale, u, v in tiles:
        h, w = p.h * SS, p.w * SS
        area = (slice(v, v+h*scale), slice(u, u+w*scale))
        coverage = np.clip(retry[2][area][:, :, 1:2], 0, 1)
        if not np.any(coverage > .001):
            continue
        def reduce_tile(a):
            return a.reshape(h, scale, w, scale, -1).sum(axis=(1, 3))
        hits = reduce_tile(coverage)
        # Average only hits. Keep coverage separate from the actual cutout.
        for dest, src in zip(maps, retry):
            dest[inside(p)] = reduce_tile(src[area] * coverage) / np.maximum(hits, 1e-8)
        mask[inside(p)][:, :, 1] = (hits[:, :, 0] > .001)
        recovered += 1
    log("coverage retry recovered", recovered, "/", len(tiles), "charts on this page")


def material_mean(m):
    """Linear base colour for a chart that Cycles could not rasterize twice."""
    socket = shader(m).inputs["Base Color"]
    if not socket.is_linked:
        return np.array(socket.default_value[:3])
    # Only follow Base Color links. A material may also have normal, AO and
    # roughness images whose channel averages would be meaningless here.
    todo = [socket.links[0].from_node]
    seen = set()
    factor = np.array(TINTS.get(m, (1., 1., 1.)))
    while todo:
        node = todo.pop()
        if node in seen:
            continue
        seen.add(node)
        if node.type == 'TEX_IMAGE':
            im = node.image
            if not im or not im.size[0] or not im.size[1]:
                continue
            buf = np.empty(len(im.pixels), dtype=np.float32)
            im.pixels.foreach_get(buf)
            texels = buf.reshape(im.size[0] * im.size[1], -1)
            rgb = texels[:, :3] if texels.shape[1] >= 3 else np.repeat(texels[:, :1], 3, axis=1)
            if not im.is_float and im.colorspace_settings.name == "sRGB":
                rgb = np.where(rgb <= .04045, rgb / 12.92, ((rgb + .055) / 1.055)**2.4)
            if texels.shape[1] == 4 and np.any(texels[:, 3] > 0):
                return factor * np.average(rgb, axis=0, weights=texels[:, 3])
            return factor * rgb.mean(axis=0, dtype=np.float64)
        todo.extend(link.from_node for inp in node.inputs for link in inp.links)
    return factor


def fill_missed(patches, color, mask, normal):
    means, counts = {}, Counter()
    for p in patches:
        area = inside(p)
        if np.any(mask[area][:, :, 1] > .001):
            continue
        m = p.material
        if m not in means:
            means[m] = material_mean(m)
        color[area] = (*means[m], 1.)
        mask[area] = (1., 1., 0., 1.)
        normal[area] = (.5, .5, 1., 1.)
        counts[p.obj.name, m.name] += 1
    for (key, name), count in counts.items():
        log("WARNING", key, count, "uncovered charts filled with source mean", name,
            "and neutral normal")
    log("coverage", len(patches) - sum(counts.values()), "baked,", sum(counts.values()),
        "filled,", len(patches), "total")


def bake(objects, patches):
    assign_uv(objects, patches, True)
    target = bpy.data.images.new("PhoneBake", N*SS, N*SS, alpha=True, float_buffer=True)
    target.colorspace_settings.name = "Non-Color"
    obj = make_bake_mesh(objects)
    mats = {m: bind_source(m, target) for m in obj.data.materials if m}
    SC.render.engine = 'CYCLES'
    SC.cycles.samples = 1
    SC.cycles.seed = 13
    SC.cycles.use_denoising = False

    def run(kind, label):
        log("Cycles", label, N * SS)
        for m, dest in mats.items():
            m.node_tree.nodes.active = dest
        status = bpy.ops.object.bake(type=kind, uv_layer=UV, use_clear=True,
                                    use_selected_to_active=False, margin=0,
                                    normal_space='TANGENT', normal_g='POS_Y')
        if 'FINISHED' not in status:
            raise RuntimeError(label + " failed")
        data = np.empty((N*SS, N*SS, 4), dtype=np.float32)
        target.pixels.foreach_get(data.ravel())
        return data

    # Save graph endpoints for the second normal pass if a retry is needed.
    surfaces = {}
    for m in mats:
        out = next(n for n in m.node_tree.nodes if n.type == 'OUTPUT_MATERIAL' and n.is_active_output)
        surface = out.inputs["Surface"]
        surfaces[m] = surface, surface.links[0].from_socket

    def passes():
        for m, (surface, original) in surfaces.items():
            if not surface.is_linked or surface.links[0].from_socket != original:
                m.node_tree.links.new(original, surface)
        normal = run('NORMAL', "tangent normals")
        for m in mats:
            emission_pass(m, False)
        color = run('EMIT', "albedo + local AO")
        for m in mats:
            emission_pass(m, True)
        mask = run('EMIT', "cutout + coverage")
        return normal, color, mask

    normal, color, mask = passes()
    retry_charts(obj, patches, (normal, color, mask), passes)
    if not np.any(mask[:, :, 1] > .001):
        raise RuntimeError("Entire coverage pass empty after retry")
    fill_missed(patches, color, mask, normal)
    bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.images.remove(target)
    for o in objects:
        o.hide_render = False
    assign_uv(objects, patches, False)
    return resolve(patches, color, mask, normal)


def half(a):
    h, w = a.shape[:2]
    return a.reshape(h//2, 2, w//2, 2, -1).mean(axis=(1, 3))


def filter_color(rgba):
    # Average in linear light, avoiding black fringes around the needle silhouettes.
    alpha = rgba[:, :, 3:]
    w = np.maximum(alpha, .001)
    return np.concatenate((half(rgba[:, :, :3] * w) / half(w), half(alpha)), axis=2)


def resolve(patches, color, mask, normal):
    cov = np.clip(mask[:, :, 1:2], 0, 1)
    if not np.any(cov):
        raise RuntimeError("Empty coverage pass")
    alpha = np.clip(mask[:, :, :1], 0, 1)
    w = np.maximum(alpha, .001) * cov
    base = np.concatenate((half(color[:, :, :3] * w) / np.maximum(half(w), 1e-8),
                           half(alpha * cov) / np.maximum(half(cov), 1e-8)), axis=2)
    n = half((normal[:, :, :3] * 2 - 1) * cov)
    length = np.linalg.norm(n, axis=2)
    n[length < 1e-6] = (0, 0, 1)
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    data = np.concatenate((base, n * .5 + .5), axis=2)
    owner = np.zeros((N, N), dtype=np.int32)
    for i, p in enumerate(patches, 1):
        owner[p.y:p.y+p.h+2*PAD, p.x:p.x+p.w+2*PAD] = i
    filled = (half(cov)[:, :, 0] > .001) & (owner != 0)
    # Any unsampled charts already have material-mean coverage from fill_missed().
    # Dilate inside each chart's rectangle only. Four pixels on either side of
    # the cut gives two pixels after the 2:1 box filter. Never cross a seam.
    for _ in range(PAD + 2):
        y, x = np.where((owner != 0) & ~filled)
        if not len(x):
            break
        for dy, dx in ((0,1), (0,-1), (1,0), (-1,0), (1,1), (1,-1), (-1,1), (-1,-1)):
            yy = np.clip(y + dy, 0, N-1)
            xx = np.clip(x + dx, 0, N-1)
            ok = filled[yy, xx] & (owner[y, x] == owner[yy, xx])
            data[y[ok], x[ok]] = data[yy[ok], xx[ok]]
            filled[y[ok], x[ok]] = True
            y, x = y[~ok], x[~ok]
    full = np.clip(data[:, :, :4], 0, 1)
    small = filter_color(full)
    # Preserve alpha-test coverage on thin branch tips at the phone resolution.
    for p in patches:
        if not p.card:
            continue
        x, y = p.x + PAD, p.y + PAD
        a = full[y:y+p.h, x:x+p.w, 3]
        b = small[y//2:(y+p.h)//2, x//2:(x+p.w)//2, 3]
        fraction = np.mean(a >= .5)
        if fraction < .005 or fraction > .995:
            log("WARNING", p.obj.name, "card alpha coverage", round(100*fraction, 1), "%")
        elif np.mean(b >= .5) < fraction - .01:
            threshold = float(np.quantile(b, 1 - fraction))
            rect = small[p.y//2:(y+p.h+PAD)//2, p.x//2:(x+p.w+PAD)//2, 3]
            rect[:] = np.minimum(1, rect * min(1.35, .5 / max(.01, threshold)))
    return full, small, data[:, :, 4:]


def write_atlas(full, small, normals):
    # Supply byte-encoded sRGB ourselves so neither AgX nor the display look
    # touches the albedo, mask or linear OpenGL normal channels.
    def save(name, pixels, fmt, ext):
        h, w, channels = pixels.shape
        raw = np.ones((h, w, 4), dtype=np.float32)
        raw[:, :, :channels] = pixels
        if channels == 4:
            c = raw[:, :, :3]
            c[:] = np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1/2.4) - .055)
        im = bpy.data.images.new(name, w, h, alpha=True, is_data=True)
        im.alpha_mode = 'CHANNEL_PACKED'
        im.pixels.foreach_set(raw.ravel())
        im.update()
        path = OUT / (name + ext)
        try:
            SC.render.image_settings.file_format = fmt
            SC.render.image_settings.color_mode = 'RGBA' if channels == 4 else 'RGB'
            SC.render.image_settings.color_depth = '8'
            SC.render.image_settings.quality = 100
            im.save_render(str(path), scene=SC)
            if not path.exists() or not path.stat().st_size:
                raise RuntimeError(f"No data written to {path}")
            log("wrote", path.name, w, "px", path.stat().st_size, "bytes")
        finally:
            bpy.data.images.remove(im)
        return path

    old = SC.view_settings.view_transform
    SC.view_settings.view_transform = 'Raw'
    try:
        for fmt, ext in [('WEBP', '.webp'), ('PNG', '.png')]:
            try:
                base = save(STEM, full, fmt, ext)
                preview = save(STEM + "_512", small, fmt, ext)
                normal = save(STEM + "_n", normals, fmt, ext)
            except (RuntimeError, ValueError, TypeError, OSError) as err:
                if fmt == 'PNG':
                    raise
                log("WARNING WebP unavailable, writing PNG for all three maps:", err)
                continue
            deliver(base, preview, normal)
            return base, normal
    finally:
        SC.view_settings.view_transform = old


def emit_indices(o):
    return {p.index for p in o.data.polygons if o.data.materials[p.material_index] in GLOW}


def primitive_arrays(o, luminous):
    me = o.data
    me.calc_tangents(uvmap=UV)
    atlas = me.uv_layers[UV].uv
    positions = np.array([tuple(v.co) for v in me.vertices])
    corners = me.corner_normals
    rows = []
    for loop in me.loops:
        i = loop.index
        x, y, z = positions[loop.vertex_index]
        u, v = atlas[i].vector
        a, b, c = corners[i].vector
        tx, ty, tz = loop.tangent
        # Z-up to glTF Y-up. Flipping V also flips the tangent basis sign.
        rows.append((x,z,-y, a,c,-b, u,1-v, tx,tz,-ty,-loop.bitangent_sign))
    me.free_tangents()
    rows = np.array(rows, dtype='<f4')
    if not np.isfinite(rows).all():
        raise RuntimeError("Non-finite vertex for " + o.name)
    for mat in (0, 1):
        loops = [i for p in me.polygons if (p.index in luminous) == bool(mat) for i in p.loop_indices]
        if not loops:
            continue
        vertices, ix = np.unique(rows[loops], axis=0, return_inverse=True)
        yield mat, vertices, ix.astype('<u2').reshape(-1)


def export(objects, base, normal):
    # Small explicit GLB writer to keep just two materials and URI references.
    # Images stay external even when the Blender exporter defaults to packing.
    doc = dict(asset={"version": "2.0", "generator": "Party Elephant Rally phone pack"},
               scene=0, scenes=[{"nodes": list(range(len(objects)))}], nodes=[], meshes=[],
               bufferViews=[], accessors=[], images=[{"uri": p.name} for p in (base, normal)])
    if base.suffix == ".webp":
        doc["extensionsRequired"] = doc["extensionsUsed"] = ["EXT_texture_webp"]
        doc["textures"] = [{"extensions": {"EXT_texture_webp": {"source": i}}} for i in (0, 1)]
    else:
        doc["textures"] = [{"source": i} for i in (0, 1)]
    common = {"doubleSided": True, "alphaMode": "MASK", "alphaCutoff": .5,
              "pbrMetallicRoughness": {"metallicFactor": 0., "roughnessFactor": .85,
                                      "baseColorTexture": {"index": 0}}}
    doc["materials"] = [
        dict(common, name="atlas", normalTexture={"index": 1}),
        dict(common, name="emit", emissiveTexture={"index": 0}, emissiveFactor=[1,1,1]),
    ]
    blob = bytearray()

    def accessor(array, pos=False):
        indices = array.ndim == 1
        raw = array.tobytes(order='C')
        item = {"bufferView": len(doc["bufferViews"]), "componentType": 5123 if indices else 5126,
                "count": len(array), "type": 'SCALAR' if indices else 'VEC' + str(array.shape[1])}
        if pos:
            item.update(min=array.min(axis=0).tolist(), max=array.max(axis=0).tolist())
        doc["bufferViews"].append({"buffer": 0, "byteOffset": len(blob), "byteLength": len(raw),
                                   "target": 34963 if indices else 34962})
        blob.extend(raw)
        blob.extend(b"\0" * (-len(blob) % 4))
        doc["accessors"].append(item)
        return len(doc["accessors"]) - 1

    stats = {}
    for key, o in objects.items():
        primitives = []
        for mat, v, ix in primitive_arrays(o, emit_indices(o)):
            attrs = {"POSITION": accessor(v[:, :3], True), "NORMAL": accessor(v[:, 3:6]),
                     "TEXCOORD_0": accessor(v[:, 6:8]), "TANGENT": accessor(v[:, 8:])}
            primitives.append({"attributes": attrs, "indices": accessor(ix), "material": mat})
        doc["nodes"].append({"name": key, "mesh": len(doc["meshes"])})
        doc["meshes"].append({"name": key, "primitives": primitives})
        a, b = bounds(o.data)
        radius = max((v.co.x**2 + v.co.y**2)**.5 for v in o.data.vertices)
        stats[key] = {"tris": len(o.data.loop_triangles), "size": (b-a)[[0,2,1]].round(5).tolist(),
                      "radius": round(radius, 5)}
    doc["buffers"] = [{"byteLength": len(blob)}]
    header = json.dumps(doc, separators=(',', ':'), allow_nan=False).encode()
    header += b" " * (-len(header) % 4)
    with (OUT / (STEM + ".glb")).open("wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, 28 + len(header) + len(blob)))
        f.write(struct.pack("<I4s", len(header), b"JSON"))
        f.write(header)
        f.write(struct.pack("<I4s", len(blob), b"BIN\0"))
        f.write(blob)
    (OUT / (STEM + ".json")).write_text(json.dumps(stats, indent=2) + "\n", encoding="utf8")
    deliver(OUT / (STEM + ".glb"), OUT / (STEM + ".json"))
    log("exported", len(stats), "meshes to", OUT)


def qa_materials(base, normal):
    albedo = bpy.data.images.load(str(base), check_existing=False)
    bump = bpy.data.images.load(str(normal), check_existing=False)
    bump.colorspace_settings.name = "Non-Color"
    mats = []
    for name in ("atlas", "emit"):
        m = bpy.data.materials.new("QA " + name)
        m.use_nodes = True
        nt, p = m.node_tree, shader(m)
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = albedo
        nt.links.new(tex.outputs["Color"], p.inputs["Base Color"])
        cut = nt.nodes.new("ShaderNodeMath")
        cut.operation = 'GREATER_THAN'
        cut.inputs[1].default_value = .49999
        nt.links.new(tex.outputs["Alpha"], cut.inputs[0])
        nt.links.new(cut.outputs[0], p.inputs["Alpha"])
        p.inputs["Roughness"].default_value = .85
        if name == "emit":
            nt.links.new(tex.outputs["Color"], p.inputs["Emission Color"])
            p.inputs["Emission Strength"].default_value = 1.
        else:
            n = nt.nodes.new("ShaderNodeTexImage")
            n.image = bump
            nm = nt.nodes.new("ShaderNodeNormalMap")
            nm.uv_map = UV
            nt.links.new(n.outputs["Color"], nm.inputs["Color"])
            nt.links.new(nm.outputs["Normal"], p.inputs["Normal"])
        mats.append(m)
    return mats


def sheet(objects, base, normal):
    # A level camera makes the ground datum and both height comparisons exact.
    materials = qa_materials(base, normal)
    width = max(12., len(objects) * 1.6)
    bpy.ops.object.camera_add(location=(0, -50, 0))
    cam = SC.camera = bpy.context.object
    cam.rotation_euler = (radians(90), 0, 0)
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = width
    label = bpy.data.materials.new("QA caption")
    label.use_nodes = True
    nt = label.node_tree
    ink = nt.nodes.new("ShaderNodeEmission")
    ink.inputs[0].default_value = (.9, .95, 1, 1)
    nt.links.new(ink.outputs[0], nt.nodes.get("Material Output").inputs[0])

    def caption(x, z, text, size, align='CENTER'):
        bpy.ops.object.text_add(location=(x, -20, z))
        obj = bpy.context.object
        obj.rotation_euler = cam.rotation_euler
        obj.data.body = text
        obj.data.align_x = align
        obj.data.align_y = 'TOP'
        obj.data.size = size
        obj.data.materials.append(label)

    def baseline(z):
        bpy.ops.mesh.primitive_cube_add(size=1., location=(0, 20, z))
        rule = bpy.context.object
        rule.scale = (width - .6, .008, .009)
        rule.data.materials.append(label)
        rule.visible_shadow = False

    entries = []
    for key, o in objects.items():
        glow = emit_indices(o)
        o.data.materials.clear()
        for m in materials:
            o.data.materials.append(m)
        for p in o.data.polygons:
            p.material_index = int(p.index in glow)
        o.rotation_euler.z = radians(-17)
        view = o.rotation_euler.to_matrix()
        points = np.array([tuple(view @ v.co) for v in o.data.vertices])
        a, b = points.min(axis=0), points.max(axis=0)
        entries.append((key, o, (a[0]+b[0])*.5, b[0]-a[0], a[2], b[2]))

    def row(top, equal):
        # Variable column widths leave room for the long snowbank and fence
        # without giving them a different height from the rest of the row.
        def layout(size):
            scales = [size / max(.001, b-a) if equal else size
                      for _, _, _, _, a, b in entries]
            cols = [max(1.02, span*s + .19)
                    for (_, _, _, span, _, _), s in zip(entries, scales)]
            return scales, cols

        lo, hi = 0., 4. if equal else 6. / max(.001, max(e[5]-e[4] for e in entries))
        for _ in range(24):
            mid = (lo + hi) / 2
            if sum(layout(mid)[1]) <= width - .6:
                lo = mid
            else:
                hi = mid
        scales, cols = layout(lo)
        spare = (width - .6 - sum(cols)) / len(cols)
        above = lo if equal else max(e[5] * lo for e in entries)
        below = 0 if equal else max(0., -min(e[4] * lo for e in entries))
        title = "02    EQUAL HEIGHT" if equal else "01    TRUE RELATIVE SIZE"
        caption(-width*.5+.3, top, title, .27, 'LEFT')
        ground = top - .48 - above
        baseline(ground)
        left = -width*.5 + .3
        for entry, scale, col in zip(entries, scales, cols):
            key, original, center, _, a, b = entry
            col += spare
            x = left + col*.5
            left += col
            if equal:
                o = original.copy()
                SC.collection.objects.link(o)
            else:
                o = original
            o.scale = (scale,) * 3
            o.location = (x-center*scale, 0, ground - (a*scale if equal else 0))
            detail = f"{len(o.data.loop_triangles)} tris" if equal else f"{b-a:.2f} m"
            caption(x, ground - below - .105, key.replace("_", "\n") + "\n" + detail, .168)
        return ground - below - .95

    bottom = row(row(-.22, False), True)
    cam.location.z = bottom * .5
    bpy.ops.object.light_add(type='SUN')
    sun = bpy.context.object
    sun.rotation_euler = (radians(32), radians(-27), radians(-22))
    sun.data.energy = 2.6
    sun.data.angle = radians(15)
    sun.data.color = (1., .88, .73)
    SC.world = bpy.data.worlds.new("Winter studio")
    SC.world.use_nodes = True
    world = SC.world.node_tree
    bg = next(n for n in world.nodes if n.type == 'BACKGROUND')
    rays = world.nodes.new("ShaderNodeLightPath")
    mix = world.nodes.new("ShaderNodeMixRGB")
    mix.inputs[1].default_value = (.48, .59, .78, 1)
    mix.inputs[2].default_value = (.075, .115, .18, 1)
    world.links.new(rays.outputs["Is Camera Ray"], mix.inputs[0])
    world.links.new(mix.outputs[0], bg.inputs["Color"])
    SC.render.resolution_x = 4608
    SC.render.resolution_y = ceil(4608 * (-bottom) / width)
    SC.render.resolution_percentage = 100
    SC.render.film_transparent = False
    SC.cycles.samples = 12
    SC.cycles.transparent_max_bounces = 24
    SC.cycles.max_bounces = 3
    SC.render.image_settings.file_format = 'PNG'
    SC.render.image_settings.color_mode = 'RGB'
    SC.render.filepath = str(SHEET)
    SC.render.use_file_extension = False
    bpy.ops.render.render(write_still=True)
    deliver(SHEET)
    log("QA", SHEET)


def main():
    log("repo", ROOT, "outdir", OUT, "sheet", SHEET, "PE_OUT", RETURN_DIR)
    OUT.mkdir(parents=True, exist_ok=True)
    SHEET.parent.mkdir(parents=True, exist_ok=True)
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    objects, counts, patches = {}, {}, []
    for key, stem, budget, weight in PLAN:
        path = SRC / (stem + ".glb")
        if not path.is_file():
            log("WARNING skipping missing", path)
            continue
        log("import", key, stem)
        o = objects[key] = read_prop(key, path)
        counts[key] = reduce_prop(o, key, budget)
        patches.extend(charts(o, weight))
        log(" ", key, counts[key], "->", len(o.data.loop_triangles), "/", budget, "tris")
    if not objects:
        raise RuntimeError("No Rally props found under " + str(SRC))
    pack(patches)
    for key, o in objects.items():
        share = sum((p.w + 2*PAD) * (p.h + 2*PAD) for p in patches if p.obj == o)
        log(f"{key:18} {counts[key]:5} -> {len(o.data.loop_triangles):4} tris  atlas {100*share/N**2:5.2f}% incl. padding")
    base, normal = write_atlas(*bake(list(objects.values()), patches))
    add_fir_cores(objects)
    export(objects, base, normal)
    sheet(objects, base, normal)
    log("DONE", len(objects), "/", len(PLAN), "props")


if __name__ == "__main__":
    main()
