"""Build mobile meshes and a shared pair of photo material atlases, inside Blender."""
import argparse
import base64
import gzip
import hashlib
import io
import json
import math
from pathlib import Path
import re
import struct
import sys
from urllib.parse import unquote

import bpy
import bmesh
import numpy as np
from PIL import Image, ImageFilter

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.dont_write_bytecode = True
from build_ground import ROOT, POP, encode, linear, pixels, resize, srgb, unit

RALLY = POP.parent / "rally"
# id, ModelRegistry alias, full-resolution TV source, budget, TV placement
MODELS = [
    ("firLargeB", "firTree", "wk_fir_large_b", 980, 8.4),
    ("firLargeC", "firTree", "wk_fir_large_c", 980, 8.4),
    ("firMediumC", "pine", "wk_fir_medium_c", 700, 5.4),
    ("firMediumB", "pine", "wk_fir_medium_b", 700, 5.4),
    ("smallFir", "smallFir", "wk_fir_small_b", 450, 2.6),
    ("candyCane", "candyCane", "prop_candy_cane_tree", 950, 3.4),
    ("snowman", "snowman", "prop_snowman", 490, 3.4),
    ("present", "present", "prop_present", 290, 2.4),
    ("giftBoxA", "giftBoxA", "wk_gift_box_boost", 244, "TV mound box dimensions"),
    ("giftBoxB", "giftBoxB", "wk_gift_box_spin", 244, "TV mound box dimensions"),
    ("giftBoxC", "giftBoxC", "wk_gift_box_sticky", 244, "TV mound box dimensions"),
    ("giftWall", "giftWall", "globe_maze_wall_gift", 296, [4, 3, 1]),
    ("cardboardWall", "cardboardWall", "globe_maze_wall_cardboard", 196, [4, 3, .5]),
    ("boulder", "boulder", "deco_snow_rock", 248, [2.1, 1.45, 2]),
    ("cottage", "cottage", "deco_cottage_lit", 920, [6.8, None, 5.5]),
    ("bakery", "bakery", "wk_gingerbread_bakery", 1760, [10.5, None, 7.5]),
    ("christmasTree", "christmasTree", "wk_christmas_tree", 9000, 24.5),
    ("trainTunnel", "trainTunnel", "globe_train_tunnel", 680, "native, centre on track"),
    ("workshop", "workshop", "wk_lake_lodge", 1760, 6.6),
    *[("train"+s.title(), "train"+s.title(), "globe_train_"+s, 2450, "native, TV carriage scale")
      for s in ("loco", "tender", "gifts", "coach")],
    ("lantern", "lantern", "deco_lantern", 194, "native, hang by top"),
]
SIZES = {"atlas": 2048, "cards": 1024}
PAD = 16
FORMATS = {5120: "i1", 5121: "u1", 5122: "<i2", 5123: "<u2", 5125: "<u4", 5126: "<f4"}
WIDTH = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}
WHITE = np.ones(4, "f")


def stream(uri, folder):
    if uri.startswith("data:"):
        return base64.b64decode(uri.split(",", 1)[1])
    return (folder / unquote(uri)).read_bytes()


class GLB:
    """Read just the static glTF 2 subset. Keep glTF Y up, top-left UVs and unmodified factors."""
    def __init__(self, path):
        self.path = path
        raw = path.read_bytes()
        magic, version, size = struct.unpack_from("<4sII", raw)
        if magic != b"glTF" or version != 2 or size != len(raw):
            raise ValueError(f"Bad GLB {path}")
        length, kind = struct.unpack_from("<II", raw, 12)
        self.doc = json.loads(raw[20:20+length].decode().rstrip("\x00 "))
        self.buffers = [stream(b["uri"], path.parent) if "uri" in b else raw[28+length:]
                        for b in self.doc.get("buffers", [])]
        self.cache = {}

    def view(self, i):
        v = self.doc["bufferViews"][i]
        off = v.get("byteOffset", 0)
        return memoryview(self.buffers[v["buffer"]])[off:off+v["byteLength"]]

    def array(self, i):
        if i in self.cache:
            return self.cache[i]
        a = self.doc["accessors"][i]
        if "sparse" in a or "bufferView" not in a:
            raise ValueError(f"{self.path}: expected dense uncompressed TV accessors")
        width = WIDTH[a["type"]]
        dt = np.dtype(FORMATS[a["componentType"]])
        v = self.doc["bufferViews"][a["bufferView"]]
        arr = np.ndarray((a["count"], width), dt, self.view(a["bufferView"]),
                         a.get("byteOffset", 0), (v.get("byteStride", width*dt.itemsize), dt.itemsize))
        if a.get("normalized"):
            arr = np.maximum(-1., arr.astype("f") / np.iinfo(dt).max)
        self.cache[i] = arr
        return arr

    def texture(self, info, images):
        if not info:
            return ""
        tex = self.doc["textures"][info["index"]]
        im = self.doc["images"][tex["source"]]
        if "uri" in im and not im["uri"].startswith("data:"):
            key = unquote(im["uri"])
            images[key] = self.path.parent / key
        else:
            data = (stream(im["uri"], self.path.parent) if "uri" in im
                    else bytes(self.view(im["bufferView"])))
            key = "embedded_"+hashlib.sha256(data).hexdigest()[:24]
            images[key] = data
        return key

    def parts(self):
        from mathutils import Matrix, Quaternion, Vector
        doc = self.doc

        def visit(index, parent):
            node = doc["nodes"][index]
            if "matrix" in node:
                local = np.array(node["matrix"]).reshape(4, 4).T
            else:
                x, y, z, w = node.get("rotation", (0, 0, 0, 1))
                local = np.array(Matrix.LocRotScale(Vector(node.get("translation", (0,)*3)),
                                 Quaternion((w, x, y, z)), Vector(node.get("scale", (1,)*3))))
            mat = parent @ local
            for child in node.get("children", []):
                yield from visit(child, mat)
            if "mesh" not in node:
                return
            for p in doc["meshes"][node["mesh"]]["primitives"]:
                if p.get("mode", 4) != 4:
                    raise ValueError(f"{self.path}: expected triangles")
                attrs = p["attributes"]
                m = doc["materials"][p["material"]] if "material" in p else {}
                pos = self.array(attrs["POSITION"]) @ mat[:3, :3].T + mat[:3, 3]
                idx = (self.array(p["indices"]).reshape(-1, 3) if "indices" in p
                       else np.arange(len(pos)).reshape(-1, 3))
                if np.linalg.det(mat[:3, :3]) < 0:
                    idx = idx[:, ::-1]
                c = np.ones((len(pos), 4), "f")
                if "COLOR_0" in attrs:
                    a = self.array(attrs["COLOR_0"])
                    c[:, :a.shape[1]] = a
                c *= m.get("pbrMetallicRoughness", {}).get("baseColorFactor", WHITE)
                uv = {k: self.array(v) for k, v in attrs.items() if k.startswith("TEXCOORD_")}
                normal = None
                if "NORMAL" in attrs:
                    normal = unit(self.array(attrs["NORMAL"]) @ np.linalg.inv(mat[:3, :3]))
                yield m, pos.astype("f"), idx.astype("i"), uv, c, normal
        for index in doc["scenes"][doc.get("scene", 0)]["nodes"]:
            yield from visit(index, np.eye(4))


def texcoords(info, coords, pos):
    t = info.get("extensions", {}).get("KHR_texture_transform", {})
    name = "TEXCOORD_"+str(t.get("texCoord", info.get("texCoord", 0)))
    uv = coords.get(name)
    if uv is None or np.ptp(uv, axis=0).max() < 1.e-6:
        uv = np.column_stack((pos[:, 0]+pos[:, 2]*.51, -pos[:, 1]+pos[:, 2]*.43))
    a = t.get("rotation", 0)
    c, s = np.cos(a), np.sin(a)
    return ((uv*t.get("scale", [1, 1])) @ np.array([[c, s], [-s, c]]) +
            t.get("offset", [0, 0])).astype("f")


def surface(glb, m, images, pop):
    p = m.get("pbrMetallicRoughness", {})
    infos = [p.get("baseColorTexture"), m.get("normalTexture"), p.get("metallicRoughnessTexture"),
             m.get("occlusionTexture"), m.get("emissiveTexture")]
    d, n, mr, ao, e = [glb.texture(info, images) for info in infos]
    label = (m.get("name", "")+" "+d).lower()
    cut = any(s in label for s in ("spruce_card", "needle", "foliage", "fir_card", "pine_card"))
    cut |= m.get("alphaMode", "OPAQUE") != "OPAQUE" and any(
        s in label for s in ("spruce", "fir", "pine", "branch", "leaf", "bough", "card", "tree"))
    cut |= m.get("alphaMode") == "MASK" and bool(d)
    grain = not d
    if grain:
        stem = next((s for pattern, s in [
            ("snow|powder|icing|frost", "snow006"), ("metal|iron|steel|bell", "metal032"),
            ("stone|rock", "rock030"), ("wood|log|plank", "wood035"),
            ("window|glass|ice", "ice002"), ("bark|trunk", "bark014")]
            if re.search(pattern, label)), "cardboard002")
        d = stem+"_color.jpg"
        images[d] = pop / "textures" / d
        if not n:
            n = stem+"_normal.jpg"
            images[n] = pop / "textures" / n
    gain = m.get("extensions", {}).get("KHR_materials_emissive_strength", {}).get("emissiveStrength", 1)
    emission = np.array(m.get("emissiveFactor", [0, 0, 0]))*gain
    # Only group actual material variants. Base tints live on the mesh.
    desc = dict(group="cards" if cut else "atlas", d=d, n=n, mr=mr, ao=ao, e=e,
                grain=grain, emission=np.minimum(1., emission).tolist(),
                rough=p.get("roughnessFactor", 1), metal=p.get("metallicFactor", 1),
                strength=(infos[3] or {}).get("strength", 1), scale=(infos[1] or {}).get("scale", 1))
    key = hashlib.sha256(json.dumps(desc, sort_keys=True).encode()).hexdigest()[:20]
    return key, desc, label, next((i for i in infos if i), {})


def areas(tris):
    return np.linalg.norm(np.cross(tris[:, 1]-tris[:, 0], tris[:, 2]-tris[:, 0]), axis=1)*.5


def thin_cards(rows, budget):
    """Pick whole card components with a spatially stratified, area-weighted sample."""
    groups = []
    for k, (p, f, uv, col, norm, slot, weight) in enumerate(rows):
        parent = np.arange(len(p))
        def find(i):
            while parent[i] != i:
                parent[i] = parent[parent[i]]
                i = parent[i]
            return i
        same = {}
        for i, v in enumerate(np.round(p, 5)):
            parent[i] = same.setdefault(tuple(v), i)
        for a, b, c in f:
            parent[find(b)] = find(a)
            parent[find(c)] = find(a)
        sets = {}
        for j, i in enumerate(f[:, 0]):
            sets.setdefault(find(i), []).append(j)
        for ids in sets.values():
            tri = p[f[ids]]
            groups.append((k, ids, tri.mean(axis=(0, 1)), areas(tri).sum()))
    if not groups or sum(len(g[1]) for g in groups) <= budget:
        return rows
    if max(len(g[1]) for g in groups) > budget//2:
        return rows  # a continuous leaf mesh, use collapse instead
    xyz = np.array([g[2] for g in groups])
    size = np.sqrt(np.array([g[3] for g in groups]))
    dist = np.linalg.norm(xyz-xyz.mean(axis=0), axis=1)
    selected = [[] for row in rows]
    cost = np.array([len(g[1]) for g in groups])
    while np.any(cost <= budget):
        j = int(np.argmax(np.where(cost <= budget, (dist+.002)*size, -1)))
        k, ids, centre, _ = groups[j]
        selected[k].extend(ids)
        budget -= len(ids)
        cost[j] = 1 << 30
        delta = np.linalg.norm(xyz-centre, axis=1)
        dist = delta if sum(map(len, selected)) == len(ids) else np.minimum(dist, delta)
    return [(r[0], r[1][sorted(sel)], *r[2:]) for r, sel in zip(rows, selected) if sel]


def reduce_mesh(rows, budget, boxy, cards=False):
    if not rows:
        return np.empty((0, 3, 13), "f")
    if cards:
        rows = thin_cards(rows, budget)
    chunks, faces, slots, strengths = [], [], [], []
    offset = 0
    for p, f, uv, col, norm, slot, weight in rows:
        faces.append(f+offset)
        slots.extend([slot]*len(f))
        strengths.extend([weight]*len(p))
        chunks.append(np.column_stack((p, norm if norm is not None else p*0, uv, col)))
        offset += len(p)
    a, faces = np.concatenate(chunks), np.concatenate(faces)
    if cards and len(faces) <= budget:
        flat = a[faces]
        missing = np.linalg.norm(flat[:, 0, 3:6], axis=1) < .01
        t = flat[missing, :, :3]
        flat[missing, :, 3:6] = unit(np.cross(t[:, 1]-t[:, 0], t[:, 2]-t[:, 0]))[:, None, :]
        return np.concatenate((flat, np.broadcast_to(np.array(slots)[:, None, None],
                                                      (len(faces), 3, 1))), axis=2).astype("f")

    mesh = bpy.data.meshes.new("source")
    mesh.from_pydata(a[:, :3].tolist(), [], faces.tolist())
    obj = bpy.data.objects.new("reduce", mesh)
    bpy.context.collection.objects.link(obj)
    dummy = bpy.data.materials.get("slot") or bpy.data.materials.new("slot")
    for _ in range(max(slots)+1):
        mesh.materials.append(dummy)
    mesh.polygons.foreach_set("material_index", np.array(slots, dtype=np.int32))
    mesh.uv_layers.new(name="UV").uv.foreach_set("vector", a[faces, 6:8].astype("f").ravel())
    mesh.color_attributes.new(name="tint", type="FLOAT_COLOR", domain="CORNER").data.foreach_set(
        "color", a[faces, 8:12].astype("f").ravel())
    mesh.attributes.new("sourceN", "FLOAT_VECTOR", "CORNER").data.foreach_set(
        "vector", a[faces, 3:6].astype("f").ravel())
    group = obj.vertex_groups.new(name="detail")
    for weight in set(strengths):
        group.add(np.flatnonzero(np.array(strengths) == weight).tolist(), weight, "REPLACE")
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1.e-5)
    bm.normal_update()
    if not cards and len(bm.faces) > budget:
        bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(4 if boxy else 1.2),
                                 use_dissolve_boundaries=False, verts=list(bm.verts),
                                 edges=list(bm.edges), delimit={"MATERIAL", "UV", "SEAM", "SHARP"})
    bmesh.ops.triangulate(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    mod = obj.modifiers.new("budget", "DECIMATE")
    mod.decimate_type = "COLLAPSE"
    mod.use_collapse_triangulate = True
    mod.vertex_group = group.name
    mod.vertex_group_factor = 5
    # Low weights discourage collapsing small painted details. Leave a little headroom
    # for modifier rounding and retry when boundaries cause it to miss the count.
    ratio = min(1., (budget-1)/max(1, len(mesh.polygons)))
    for attempt in range(3):
        mod.ratio = ratio
        deps = bpy.context.evaluated_depsgraph_get()
        evaluated = obj.evaluated_get(deps)
        result = evaluated.to_mesh(preserve_all_data_layers=True, depsgraph=deps)
        result.calc_loop_triangles()
        count = len(result.loop_triangles)
        if count <= budget or attempt == 2:
            break
        evaluated.to_mesh_clear()
        ratio *= .97*budget/count
    def get(data, field, cols, dtype="f"):
        arr = np.empty(len(data)*cols, dtype=dtype)
        data.foreach_get(field, arr)
        return arr.reshape(-1, cols)
    lt = result.loop_triangles
    verts = get(lt, "vertices", 3, "i")
    loops = get(lt, "loops", 3, "i")
    p = get(result.vertices, "co", 3)[verts]
    n = unit(get(result.attributes["sourceN"].data, "vector", 3)[loops])
    fn = unit(np.cross(p[:, 1]-p[:, 0], p[:, 2]-p[:, 0]))[:, None, :]
    n = np.where((n*fn).sum(axis=-1, keepdims=True) > .32, n, fn)
    uv = get(result.uv_layers["UV"].uv, "vector", 2)[loops]
    c = get(result.color_attributes["tint"].data, "color", 4)[loops]
    slot = get(lt, "material_index", 1, "i")
    data = np.concatenate((p, n, uv, c, np.broadcast_to(slot[:, None], (count, 3, 1))), axis=2)
    data = data[areas(p) > 1.e-10].astype("f")
    evaluated.to_mesh_clear()
    bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.meshes.remove(mesh)
    return data



# Components of the TV mesh, before any welding or edge collapse. Corner layout is
# identical to reduce_mesh(): xyz / normal / uv / linear rgba / material slot.
FIRS = {"firLargeB", "firLargeC", "firMediumB", "firMediumC", "smallFir", "candyCane"}
BOXES = {"giftBoxA", "giftBoxB", "giftBoxC"}
RIGID = BOXES | {"trainLoco", "trainGifts", "boulder"}


def source_faces(row):
    p, f, uv, c, n, slot, _ = row
    xyz = p[f]
    normal = unit(np.cross(xyz[:, 1]-xyz[:, 0], xyz[:, 2]-xyz[:, 0]))
    corners = np.empty((len(f), 3, 13), "f")
    corners[:, :, :3] = xyz
    corners[:, :, 3:6] = n[f] if n is not None else normal[:, None, :]
    corners[:, :, 6:8] = uv[f]
    corners[:, :, 8:12] = c[f]
    corners[:, :, 12] = slot
    return corners[areas(xyz) > 1.e-10]


def components(row, card=False):
    """Join only shared edges. A common branch root must not join a whole tree."""
    t = source_faces(row)
    if not len(t):
        return
    positions = t[:, :, :3]
    weld = t[:, :, [0, 1, 2, 6, 7]] if card else positions
    ids = np.unique(np.round(weld.reshape(-1, weld.shape[2]), 5),
                    axis=0, return_inverse=True)[1].reshape(-1, 3)
    normals = unit(np.cross(positions[:, 1]-positions[:, 0], positions[:, 2]-positions[:, 0]))
    parent = list(range(len(t)))
    def root(k):
        while parent[k] != k:
            parent[k] = parent[parent[k]]
            k = parent[k]
        return k
    previous = {}
    for k, (a, b, c) in enumerate(ids.tolist()):
        for i, j in ((a, b), (b, c), (c, a)):
            edge = (min(i, j), max(i, j))
            other = previous.get(edge)
            if other is not None and (not card or normals[k] @ normals[other] > .58):
                parent[root(k)] = root(other)
            previous[edge] = k
    groups = {}
    for i in range(len(t)):
        groups.setdefault(root(i), []).append(i)
    for group in groups.values():
        yield t[group]


def face_vectors(xyz):
    return np.cross(xyz[:, 1]-xyz[:, 0], xyz[:, 2]-xyz[:, 0])


def support_shell(points, limit):
    """Convex support polytope of one TV solid. Never hull a whole train."""
    pts = np.unique(points.reshape(-1, 3), axis=0)
    centre = pts.mean(axis=0)
    extent = np.ptp(pts, axis=0)
    if len(pts) < 4 or min(extent) < 1.e-6:
        return None
    # Work in a unit box so thin snow caps and axles keep their cross section.
    local = (pts-centre)/extent
    if len(local) > limit:
        steps = np.arange(max(64, 4*limit))
        y = 1-(steps+.5)*2/len(steps)
        r = np.sqrt(1-y*y)
        a = steps*2.399963229728653
        dirs = np.vstack((np.eye(3), -np.eye(3), np.column_stack((r*np.cos(a), y, r*np.sin(a)))))
        ids = np.argmax(local @ dirs.T, axis=0)
        # Preserve extrema first, then cover the boundary evenly.
        chosen = list(dict.fromkeys(ids[:6].tolist()))
        pool = np.unique(ids)
        dist = np.full(len(pool), np.inf)
        for i in chosen:
            dist = np.minimum(dist, ((local[pool]-local[i])**2).sum(axis=1))
        while len(chosen) < limit and dist.max() > 1.e-10:
            i = pool[dist.argmax()]
            chosen.append(i)
            dist = np.minimum(dist, ((local[pool]-local[i])**2).sum(axis=1))
        local = local[chosen]
    if len(local) < 4 or np.linalg.matrix_rank(local-local.mean(axis=0), tol=1.e-5) < 3:
        return None
    bm = bmesh.new()
    try:
        verts = [bm.verts.new(tuple(q)) for q in local]
        bmesh.ops.convex_hull(bm, input=verts, use_existing_faces=False)
        bmesh.ops.triangulate(bm, faces=list(bm.faces))
        if not bm.faces or any(not e.is_manifold for e in bm.edges):
            return None
        xyz = np.array([[tuple(v.co) for v in f.verts] for f in bm.faces], "f")
        return xyz*extent+centre
    finally:
        bm.free()


def box_faces(lo, hi):
    corners = np.array([[x, y, z] for x in (lo[0], hi[0])
                        for y in (lo[1], hi[1]) for z in (lo[2], hi[2])], "f")
    return corners[np.array([[0, 1, 3], [0, 3, 2], [4, 6, 7], [4, 7, 5],
                             [0, 4, 5], [0, 5, 1], [2, 3, 7], [2, 7, 6],
                             [0, 2, 6], [0, 6, 4], [1, 5, 7], [1, 7, 3]])]


def solid_faces(xyz, src, smooth=False, stone=False):
    """Outward winding and local UVs on a rebuilt closed shell. Sample each face
    from a nearby source facet facing the same way, including its material tint."""
    xyz = np.array(xyz, "f", copy=True)
    old = src[:, :, :3]
    centre = xyz.reshape(-1, 3).mean(axis=0)
    reverse = np.sum(face_vectors(xyz)*(xyz.mean(axis=1)-centre), axis=1) < 0
    xyz[reverse] = xyz[reverse, ::-1]
    cross = face_vectors(xyz)
    fn = unit(cross)
    output = np.empty((len(xyz), 3, 13), "f")
    output[:, :, :3] = xyz
    output[:, :, 3:6] = fn[:, None]
    if smooth:
        _, ids = np.unique(xyz.reshape(-1, 3), axis=0, return_inverse=True)
        ids = ids.ravel()
        totals = np.zeros((ids.max()+1, 3), "f")
        np.add.at(totals, ids, np.repeat(cross, 3, axis=0))
        vn = unit(totals)[ids].reshape(xyz.shape)
        output[:, :, 3:6] = unit(.78*vn+.22*fn[:, None])
    old_fn = unit(face_vectors(old))
    centroids = old.mean(axis=1)
    ext = np.maximum(np.ptp(old.reshape(-1, 3), axis=0), .001)
    old_area = areas(old)
    quality = np.sqrt(old_area/max(old_area.max(), 1.e-8))
    for i, (face, normal) in enumerate(zip(xyz, fn)):
        distance = np.linalg.norm((centroids-face.mean(axis=0))/ext, axis=1)
        j = np.argmax(old_fn @ normal - .31*distance + .16*quality)
        output[i, :, 8:] = src[j, :, 8:].mean(axis=0)
        axis = int(np.abs(normal).argmax())
        axes = [(2, 1), (0, 2), (0, 1)][axis]
        planar = face[:, axes]*[1, -1]
        if stone:
            # Stable metre-space projection even on a nearly vertical cliff face.
            uv = planar/1.8
        else:
            edges = old[j, 1:]-old[j, 0]
            source_uv = src[j, :, 6:8]
            uv = source_uv[0] + (face-old[j, 0]) @ np.linalg.pinv(edges) @ (source_uv[1:]-source_uv[0])
            if (not np.isfinite(uv).all() or np.ptp(uv, axis=0).max() > 6 or
                    abs(np.linalg.det(uv[1:]-uv[0])) < 1.e-7):
                uv = planar/np.maximum(ext[list(axes)], .05)
        output[i, :, 6:8] = uv
    return output


def fitted_box(t):
    """Find the frame from broad faces, ignoring rounded bevel strips."""
    points = t[:, :, :3]
    cross = face_vectors(points)
    normal = unit(cross)
    sizes = np.linalg.norm(cross, axis=1)
    u = normal[sizes.argmax()]
    perpendicular = np.abs(normal @ u) < .035
    if not perpendicular.any():
        return None
    v = normal[(sizes*perpendicular).argmax()]
    w = unit(np.cross(u, v))
    basis = np.array([u, np.cross(w, u), w])
    local = points.reshape(-1, 3) @ basis.T
    lo, hi = local.min(axis=0), local.max(axis=0)
    dims = hi-lo
    if min(dims) < 1.e-5:
        return None
    alignment = np.max(np.abs(normal @ basis.T), axis=1)
    if sizes[alignment > .996].sum() < .76*sizes.sum():
        return None
    # Reject open brackets, rings and frames with a large empty interior.
    signed = (cross*(points[:, 0]-points.reshape(-1, 3).mean(axis=0))).sum()/6
    if abs(signed) < .78*np.prod(dims):
        return None
    return box_faces(lo, hi) @ basis


def round_part(t, cap):
    """Fit regular low-poly rims to complete axial cylinders on the TV train.
    Require rings at both ends so a chimney flare, bracket or partial arch
    cannot turn into a drum. Leave the end caps flat and smooth only the walls.
    """
    if cap < 20 or len(t) <= cap:
        return None
    xyz = t[:, :, :3].reshape(-1, 3)
    lo, hi = xyz.min(axis=0), xyz.max(axis=0)
    centre = (lo+hi)*.5
    half = (hi-lo)*.5
    if half.min() < 1.e-5:
        return None
    q = (xyz-centre)/half
    for axis in range(3):
        a, b = (axis+1)%3, (axis+2)%3
        if min(half[a], half[b]) < max(half[a], half[b])*.94:
            continue
        radius = np.hypot(q[:, a], q[:, b])
        if radius.max() > 1.075:
            continue
        angle = np.arctan2(q[:, b], q[:, a])
        def full_rim(sign):
            ring = np.sort(angle[(radius > .89) & (sign*q[:, axis] > .82)])
            return len(ring) >= 8 and np.diff(np.r_[ring, ring[0]+2*np.pi]).max() < .89
        if not (full_rim(1) and full_rim(-1)):
            continue
        count = min(16, (cap+4)//4)
        theta = np.arange(count)*2*np.pi/count
        ring = np.zeros((count, 3), "f")
        ring[:, a], ring[:, b] = np.cos(theta), np.sin(theta)
        low, high = ring.copy(), ring.copy()
        low[:, axis], high[:, axis] = -1, 1
        verts = np.concatenate((low, high))*half+centre
        faces = []
        for i in range(count):
            j = (i+1)%count
            faces.extend(((i, j, j+count), (i, j+count, i+count)))
        for i in range(1, count-1):
            faces.extend(((0, i+1, i), (count, count+i, count+i+1)))
        indices = np.array(faces)
        result = solid_faces(verts[indices], t)
        result[:2*count, :, 3:6] = ring[indices[:2*count] % count]
        return result
    return None


def rigid_piece(t, cap):
    if len(t) <= 12:
        return t
    box = fitted_box(t)
    if box is not None:
        return solid_faces(box, t)
    if len(t) <= cap:
        return t
    p = t[:, :, :3]
    # Avoid filling the interior of a long string of Christmas lights or a hoop.
    span = np.sort(np.ptp(p.reshape(-1, 3), axis=0))
    if areas(p).sum() < .32*span[1]*span[2]:
        return None
    shell = support_shell(p, max(8, (cap+4)//2))
    if shell is None:
        # A flat decal with many triangles can share the same two-sided plane.
        return t if len(t) <= 2*cap else None
    return solid_faces(shell, t)


def rigid_parts(rows, labels, budget, name):
    candidates = []
    for row in rows:
        label = labels[row[5]]
        for t in components(row):
            area = float(areas(t[:, :, :3]).sum())
            priority = 1.
            if re.search("wheel|tyre|boiler|stack|chimney|cab|plank|body|panel", label):
                priority = 1.6
            if re.search("garland|chain|wire|tinsel|bulb|light|rivet", label):
                priority = .38
            if name == "trainGifts" and re.search("wrap|gift|present|ribbon|bow", label):
                priority = 2.1
            candidates.append((priority*area, t))
    candidates.sort(key=lambda item: -item[0])
    remaining = budget
    result = []
    for rank, (score, t) in enumerate(candidates):
        if remaining < 2:
            break
        cap = 100 if rank < 6 else 56 if rank < 16 else 32 if rank < 36 else 16
        cap = min(cap, remaining)
        part = round_part(t, cap) if name.startswith("train") else None
        if part is None:
            part = rigid_piece(t, cap)
        if part is not None and len(part) <= remaining:
            result.append(part)
            remaining -= len(part)
    return np.concatenate(result) if result else np.empty((0, 3, 13), "f")


def parcel(rows, labels, budget):
    """Reassemble the gift mound cubes from their own wrapping and trim.
    Use a guaranteed six-sided core even when the TV faces were separate panels."""
    pieces = []
    for row in rows:
        label = labels[row[5]]
        for t in components(row):
            xyz = t[:, :, :3].reshape(-1, 3)
            pieces.append((float(areas(t[:, :, :3]).sum()), label, t, xyz.min(axis=0), xyz.max(axis=0)))
    pieces.sort(key=lambda q: -q[0])
    lo = np.min([q[3] for q in pieces], axis=0)
    hi = np.max([q[4] for q in pieces], axis=0)
    span = hi-lo
    wrap = [q for q in pieces if re.search("wrap|paper|parcel|box_body", q[1]) and
            not re.search("ribbon|bow|knot|strap|tape", q[1])]
    primary = next((q for q in wrap+pieces if np.min((q[4]-q[3])/span) > .53), None)
    if primary is not None:
        _, _, body, b0, b1 = primary
    else:
        body = (wrap or pieces)[0][2]
        b0, b1 = lo+.018*span, hi-.018*span
        # Detached lid, bow and corner protectors should protrude above the wrap.
        flats = [q[4][1] for q in pieces if q[4][1] > lo[1]+.61*span[1] and
                 np.min(((q[4]-q[3])/span)[[0, 2]]) > .69]
        if flats:
            b1[1] = min(flats)
    result = [solid_faces(box_faces(b0, b1), body)]
    remaining = budget-12
    trim = []
    for area, label, t, a, b in pieces:
        if t is body:
            continue
        size = (b-a)/span
        if np.min(size) > .55:
            continue
        if np.all(a > b0) and np.all(b < b1):
            continue
        # Ignore coincident wrap planes. Keep printed motifs and edge guards.
        if np.count_nonzero(size > .75) >= 2 and np.min(size) < .0001 and (
                np.all(a >= b0-.0001) and np.all(b <= b1+.0001)):
            continue
        factor = 2.8 if re.search("ribbon|bow|knot|tape|band|stripe", label) else 1.
        trim.append((area*factor, t))
    for _, t in sorted(trim, key=lambda q: -q[0]):
        if remaining < 2:
            break
        part = rigid_piece(t, min(32, remaining))
        if part is not None and len(part) <= remaining:
            result.append(part)
            remaining -= len(part)
    return np.concatenate(result)


def rock_photo(root, images, surfaces, keys):
    # Reserve a complete non-repeating tile for the roughly two-metre rock.
    for suffix in ("color", "normal", "rough"):
        filename = "rock030_"+suffix+".jpg"
        images[filename] = root/POP/"textures"/filename
    key = "pop_rock030_full"
    surfaces[key] = dict(group="atlas", d="rock030_color.jpg", n="rock030_normal.jpg",
                         rough_photo="rock030_rough.jpg", mr="", ao="", e="", grain=False,
                         emission=[0, 0, 0], rough=1., metal=0., strength=1., scale=1.28,
                         use=160.)
    keys.append(key)
    return len(keys)-1


def snow_rock(rows, labels, budget, stone_slot):
    stone, snow = [], []
    for row in rows:
        label = labels[row[5]]
        block = source_faces(row)
        if len(block):
            (snow if re.search("powder|snowpack|snow_|frost", label.split(" ")[-1])
             or ("snow" in label and not re.search("stone|rock", label)) else stone).append(block)
    if not stone:
        stone, snow = snow, []
    # One unbroken base under the drifts, with independent snow material and
    # geometry above it. Keep the source's most visible photo per layer.
    result = []
    for blocks, quota, rock in ((stone, int(budget*.68) if snow else budget, True),
                                (snow, int(budget*.32), False)):
        if not blocks:
            continue
        ref = max(blocks, key=lambda t: areas(t[:, :, :3]).sum())
        xyz = np.concatenate([t[:, :, :3] for t in blocks])
        if not rock:
            # Snow flecks low down the sides should not enclose the stone in snow.
            low = min(np.min(t[:, :, 1]) for t in stone)
            high = xyz[:, :, 1].max()
            keep = xyz[:, :, 1].mean(axis=1) > low+.45*(high-low)
            if keep.sum() >= 4:
                xyz = xyz[keep]
        shell = support_shell(xyz, (quota+4)//2)
        if shell is None:
            continue
        mesh = solid_faces(shell, ref, smooth=True, stone=True)
        # A consistent linear multiplier avoids accidental black triangles from
        # source corner AO projected onto a much larger facet.
        tint = np.percentile(ref[:, :, 8:11], 80, axis=(0, 1))
        mesh[:, :, 8:11] = np.maximum(tint, .42 if rock else .8)
        if rock:
            # Photo colour is already the albedo. Do not multiply by grey TV AO.
            mesh[:, :, 8:12] = 1.
            mesh[:, :, 12] = stone_slot
            extent = np.maximum(np.ptp(shell.reshape(-1, 3), axis=0), .001)
            local = (shell-shell.min(axis=(0, 1)))/extent
            for i, axis in enumerate(np.abs(face_vectors(shell)).argmax(axis=1)):
                u, v = [(2, 1), (0, 2), (0, 1)][axis]
                mesh[i, :, 6] = local[i, :, u]
                mesh[i, :, 7] = 1-local[i, :, v]
        result.append(mesh)
    if not result:
        raise ValueError("No solid TV boulder volume")
    return np.concatenate(result)


def fir_lining(root, name, lo, hi, images, surfaces, keys):
    """Inset six-triangle TV cross behind real 3D branches to retain optical density."""
    size = "large" if name.startswith("firLarge") else "small" if name == "smallFir" else "medium"
    glb = GLB(root/RALLY/("wk_fir_"+size+"_lod.glb"))
    panels = []
    for m, p, f, coords, c, n in glb.parts():
        key, desc, label, mapping = surface(glb, m, images, root/POP)
        if desc["grain"]:
            continue
        desc["group"] = "cards"
        key = "lining_"+key
        surfaces.setdefault(key, desc)
        slot = len(keys)
        keys.append(key)
        panels.append(source_faces((p, f, texcoords(mapping, coords, p), c, n, slot, 1.)))
    if not panels:
        print("WARNING", name, "TV LOD lacks a colour texture, using 3D cards alone")
        return np.empty((0, 3, 13), "f")
    result = np.concatenate(panels)
    p = result[:, :, :3]
    a, b = p.min(axis=(0, 1)), p.max(axis=(0, 1))
    extent = hi-lo
    target = extent*np.array([.89, .965, .89])
    if name == "candyCane":
        target = extent*np.array([.84, .93, .84])
    p[:] = (p-(a+b)*.5)*target/np.maximum(b-a, .0001)+(lo+hi)*.5
    result[:, :, 8:11] *= .88
    return result


def keep_panels(rows, budget, lo, hi):
    """Stratify on height and azimuth, retaining outer, broad, intact TV needle cards."""
    sectors = {}
    centre = (lo+hi)*.5
    span = np.maximum(.0001, hi-lo)
    for row in rows:
        for t in components(row, card=True):
            if len(t) > 4:
                # Rectangular subdivided grids can keep their original four corners.
                flat = t.reshape(-1, 13)
                uv = flat[:, 6:8]
                duv = np.ptp(uv, axis=0)
                if np.min(duv) > .001:
                    local = (uv-uv.min(axis=0))/duv
                    corners = np.array([[0, 0], [1, 0], [1, 1], [0, 1]])
                    dist = ((local[None]-corners[:, None])**2).sum(axis=2)
                    if dist.min(axis=1).max() < .001:
                        quad = flat[dist.argmin(axis=1)][[[0, 1, 2], [0, 2, 3]]]
                        ratio = areas(quad[:, :, :3]).sum()/areas(t[:, :, :3]).sum()
                        if .70 < ratio < 1.25:
                            if face_vectors(quad[:, :, :3])[0] @ face_vectors(t[:, :, :3])[0] < 0:
                                quad = quad[:, ::-1]
                            t = quad
            xyz = t[:, :, :3]
            loc = (xyz.mean(axis=(0, 1))-centre)/span
            angle = math.atan2(loc[2], loc[0])
            level = int((loc[1]+.5)*16)
            sector = (level, int((angle+math.pi)*14/(2*math.pi)))
            radius = math.hypot(loc[0], loc[2])
            score = (areas(xyz).sum()/len(t))**.58*(.25+radius*2.6)
            sectors.setdefault(sector, []).append((score, t))
    queue = []
    for key, pool in sectors.items():
        for j, (score, t) in enumerate(sorted(pool, key=lambda v: -v[0])):
            queue.append((j, -score, key, t))
    selected = []
    for _, _, _, t in sorted(queue, key=lambda v: v[:3]):
        if len(t) > budget:
            continue
        # Expand the retained panels slightly about their own midpoints. This
        # preserves the original UV rectangle, branch angle and alpha silhouette.
        t = t.copy()
        p = t[:, :, :3]
        mid = p.mean(axis=(0, 1))
        p[:] = np.clip(mid+(p-mid)*1.12, lo, hi)
        selected.append(t)
        budget -= len(t)
        if budget == 0:
            break
    return np.concatenate(selected) if selected else np.empty((0, 3, 13), "f")


def spruce(root, name, budget, solid, leaves, labels, lo, hi, images, surfaces, keys):
    core = fir_lining(root, name, lo, hi, images, surfaces, keys)
    # Keep the original striped spiral treatment on the candy tree. Reduce only
    # its non-card trim and trunk. No foliage enters Blender's collapse modifier.
    candy = name == "candyCane"
    opaque = int(budget*(.50 if candy else .20))
    cards = keep_panels(leaves, budget-opaque-len(core), lo, hi)
    opaque = max(opaque, budget-len(cards)-len(core))
    if candy:
        a = reduce_mesh(solid, opaque, False)
    else:
        a = rigid_parts(solid, labels, opaque, name)
    b = np.concatenate([cards, core])
    print(name, "retained panel tris", len(cards), "TV cross", len(core),
          "opaque", len(a), flush=True)
    return a, b


def landmark_spruce(root, images, surfaces, keys):
    """Use the TV's complete left-to-right spruce photo for the large outer boughs."""
    glb = GLB(root/RALLY/"wk_fir_large_b.glb")
    for m in glb.doc["materials"]:
        original_key, desc, label, _ = surface(glb, m, images, root/POP)
        if "spruce_card" in desc["d"].lower():
            break
    else:
        original_key = "landmark_green"
        lib = root/RALLY/"textures/lib"
        base = "spruce_card_d_5d33d919.png"
        images[base] = lib/base
        normal = next(iter(sorted(lib.glob("spruce_card_n_*"))), None)
        if normal:
            images[normal.name] = normal
        desc = dict(d=base, n=normal.name if normal else "", grain=False, scale=1.)
    images["snow010a_color.jpg"] = root/POP/"textures"/"snow010a_color.jpg"
    slots = []
    for snowy in (False, True):
        key = "landmark_snow" if snowy else original_key
        surfaces.setdefault(key, dict(desc, group="cards", use=65. if snowy else 25.,
                                      snow_photo="snow010a_color.jpg" if snowy else ""))
        slots.append(len(keys))
        keys.append(key)
    return slots


def tree_sprays(centre, bottom, top, radii, slots, budget):
    """Six interleaved whole needle panels per branch. Stagger the starts and
    tips in each whorl so there is foliage underneath when seen from a kart."""
    rng = np.random.default_rng(1225)
    up = np.array([0., 1., 0.])
    levels = 20
    count = budget//12
    weights = np.linspace(1., .31, levels)
    distribution = np.rint(np.cumsum(weights)*count/weights.sum()).astype(int)
    cuts = np.diff(np.r_[0, distribution])
    quads = []
    def spray(start, end, tilt, snowy):
        direction = end-start
        lateral = unit(np.cross(up, direction))
        width = lateral*math.cos(tilt) + unit(np.cross(direction, lateral))*math.sin(tilt)
        width *= np.linalg.norm(direction)*rng.uniform(.21, .285)
        quad = np.ones((4, 13), "f")
        quad[:, :3] = [start+width, end+width, end-width, start-width]
        # Soft radial normals keep the crossed sheets from reading as planes.
        outward = quad[:, :3]-centre
        outward[:, 1] = np.linalg.norm(outward[:, [0, 2]], axis=1)*.42
        quad[:, 3:6] = unit(outward)
        quad[:, 6:8] = [[0, 0], [1, 0], [1, 1], [0, 1]]
        shade = rng.uniform(.82, 1.)
        quad[:, 8:11] = [shade*.92, shade, shade*.98]
        quad[:, 12] = slots[int(snowy)]
        quads.append(quad)
    for level, branches in enumerate(cuts):
        t = (level+.46)/levels
        radius = np.interp(t, np.linspace(0, 1, len(radii)), radii)
        for k in range(branches):
            a = level*2.39996 + (k+rng.uniform(-.19, .19))*math.tau/branches
            radial = np.array([math.cos(a), 0., math.sin(a)])
            across = np.cross(up, radial)
            reach = radius*rng.uniform(.89, 1.035)
            y = bottom+(top-bottom)*(t+rng.uniform(-.013, .013))
            end = centre+radial*reach+up*y
            start = centre+radial*reach*.23+up*(y+reach*rng.uniform(.10, .23))
            half = start*.48+end*.52
            # A dark interior, two forks, a crossed tip and a tuft below it.
            spray(start, start*.17+end*.83, .31, False)
            spray(start, start*.15+end*.85, 1.28, False)
            for side in (-1, 1):
                tip = end-.12*reach*radial+side*across*.20*reach
                spray(.42*half+.58*start, tip, side*.58, rng.random() < .68)
            spray(half, end, 1.02, True)
            spray(half-up*reach*.048, end-up*reach*.05, -.48, rng.random() < .44)
    return np.asarray(quads, "f")[:, [[0, 1, 2], [0, 2, 3]]].reshape(-1, 3, 13)


def decoration_faces(points, normals, uv, indices, src):
    table = np.ones((len(points), 13), "f")
    table[:, :3] = points
    table[:, 3:6] = normals
    table[:, 6:8] = uv
    table[:, 8:12] = np.median(src[:, :, 8:12], axis=(0, 1))
    table[:, 12] = src[0, 0, 12]
    t = table[np.asarray(indices)]
    flip = (face_vectors(t[:, :, :3])*t[:, :, 3:6].mean(axis=1)).sum(axis=1) < 0
    t[flip] = t[flip, ::-1]
    return t


def bauble(src, pos, radius, small):
    sides, bands = (6, 3) if small else (8, 4)
    directions, uv, faces = [], [], []
    for i in range(bands+1):
        phi = math.pi*i/bands
        for j in range(sides+1):
            theta = math.tau*j/sides
            directions.append([math.cos(theta)*math.sin(phi), math.cos(phi),
                               math.sin(theta)*math.sin(phi)])
            uv.append([j/sides, i/bands])
            if i and j:
                b = i*(sides+1)+j
                a = b-sides-1
                if i > 1:
                    faces.append((a-1, a, b))
                if i < bands:
                    faces.append((a-1, b, b-1))
    n = np.asarray(directions)
    return decoration_faces(pos+n*radius, n, uv, faces, src)


def garland_fit(t, centre, height):
    """Recover the phase, handedness, pitch and taper of the TV spiral directly
    from its source points. Reject strands that don't make a coherent helix."""
    p = t[:, :, :3].reshape(-1, 3)-centre
    if len(p) < 30 or np.ptp(p[:, 1]) < .30*height:
        return None
    p = p[::max(1, len(p)//1800)]
    y0, y1 = p[:, 1].min(), p[:, 1].max()
    y = (p[:, 1]-y0)/(y1-y0)
    phases = np.arctan2(p[:, 2], p[:, 0])
    turns = np.arange(1., 12.01, .05)
    speeds = np.r_[-turns, turns]*math.tau
    coherence = np.exp(1j*(phases[None]-speeds[:, None]*y)).mean(axis=1)
    i = np.argmax(np.abs(coherence))
    if abs(coherence[i]) < .56:
        return None
    return float(abs(coherence[i])), float(speeds[i]), float(np.angle(coherence[i])), y0, y1, p


def garland_tube(fit, src, centre, height):
    _, speed, phase, y0, y1, p = fit
    steps = int(np.clip(math.ceil(abs(speed)*5), 88, 152))
    u = np.linspace(0, 1, steps+1)
    y = y0+(y1-y0)*u
    r = np.hypot(p[:, 0], p[:, 2])
    # Fit the cone slope without inheriting the TV ribbon's triangulation.
    slope, offset = np.polyfit(p[:, 1], r, 1)
    radius = np.maximum(.016*height, offset+slope*y)
    a = phase+speed*u
    radial = np.column_stack((np.cos(a), np.zeros_like(a), np.sin(a)))
    path = centre+radial*radius[:, None]
    path[:, 1] = y
    tangent = unit(np.gradient(path, axis=0))
    side = unit(np.cross(tangent, radial))
    out = unit(np.cross(side, tangent))
    points, normals, uv, faces = [], [], [], []
    thickness = np.clip(np.std(r-(offset+slope*p[:, 1])), .00245*height, .0041*height)
    for i in range(steps+1):
        for j in range(7):
            angle = math.tau*j/6
            n = math.cos(angle)*out[i]+math.sin(angle)*side[i]
            points.append(path[i]+n*thickness)
            normals.append(n)
            uv.append([i/12, j/6])
            if i and j:
                b = 7*i+j
                faces.extend(((b-8, b-7, b), (b-8, b, b-1)))
    return decoration_faces(points, normals, uv, faces, src)


def centre_tree(root, rows, labels, keys, surfaces, images, lo, hi, budget):
    """Use the TV landmark as the layout, ornament palette and dimension reference."""
    height = float(hi[1]-lo[1])
    centre = (lo+hi)*.5
    centre[1] = 0
    width = float(max((hi-lo)[0], (hi-lo)[2]))
    foliage, fittings, accents, balls, garlands = [], [], [], [], []
    gold = []
    for row in rows:
        slot = row[5]
        label = labels[slot]
        desc = surfaces[keys[slot]]
        t = source_faces(row)
        if not len(t):
            continue
        points = t[:, :, :3].reshape(-1, 3)
        ymin, ymax = (points[:, 1].min()-lo[1])/height, (points[:, 1].max()-lo[1])/height
        colour = np.median(row[3][:, :3], axis=0)
        glowing = max(desc["emission"]) > .01
        light = np.asarray(desc["emission"]) if glowing else colour
        if (re.search("garland|tinsel|ribbon", label) or
                glowing and light[0] >= .65*light[1] and light[1] > .45*light[0]
                and light[2] < .75*light[1]):
            gold.append(t)
        named = re.search("garland|bauble|ornament|light|star|bulb|bell|tinsel|ribbon", label)
        green = colour[1] > 1.25*max(colour[0], colour[2])
        if not glowing and not named and (
                desc["group"] == "cards" or green or
                re.search("spruce|bough|leaf|branch|powder|snow|needle|foliage", label)):
            foliage.append(points)
            continue
        if re.search("bark|trunk|stand|base_wood", label) or ymax < .135:
            fittings.append(row)
            continue
        for block in components(row):
            xyz = block[:, :, :3].reshape(-1, 3)
            a, b = xyz.min(axis=0), xyz.max(axis=0)
            pos = (a+b)*.5
            size = b-a
            level = (pos[1]-lo[1])/height
            distance = np.linalg.norm((pos-centre)[[0, 2]])
            # Fit only long connected strands. A row of individual lamps may
            # trace the same helix, and should retain its own round bulbs.
            if size[1] > .30*height and size[0] > width*.22:
                fit = garland_fit(block, centre, height)
                if fit is not None:
                    importance = 1+int(glowing)+int(bool(re.search("garland|ribbon|tinsel", label)))
                    garlands.append((importance*fit[0], fit, block))
                    continue
            if (level > .91 and distance < width*.13) or "star" in label and level > .83:
                accents.append(block)
            elif (size.max() < height*.069 and size.min() > size.max()*.31
                  and size.max() > .002*height and distance > .025*width):
                balls.append((float(np.median(size))*.5, pos, block, glowing))
            elif size.max() > .12*height and not named:
                foliage.append(xyz)

    # Preserve the TV tree's bottom clearance and measure the envelope in bands.
    # Reject isolated snowbanks at the foot of the trunk.
    canopy = np.concatenate(foliage) if foliage else np.empty((0, 3))
    bottom, top = lo[1]+height*.13, lo[1]+height*.935
    if len(canopy):
        q = np.percentile(canopy[:, 1], 3)
        bottom = np.clip(q, lo[1]+.09*height, lo[1]+.19*height)
    levels = np.linspace(0, 1, 17)
    radii = width*.5*(1-.93*levels)
    if len(canopy):
        radial = np.linalg.norm((canopy-centre)[:, [0, 2]], axis=1)
        for i, f in enumerate(levels):
            sample = radial[np.abs(canopy[:, 1]-(bottom+f*(top-bottom))) < height*.037]
            if len(sample) > 8:
                radii[i] = np.clip(np.percentile(sample, 96), .73*radii[i], 1.08*radii[i])
    opaque = []
    if fittings:
        opaque.append(rigid_parts(fittings, labels, 300, "christmasTree"))
    # Keep the source topper intact when possible. Only reduce the topper if it
    # exceeds its own allocation, independently of the garland and foliage.
    spare = 540
    for block in sorted(accents, key=lambda t: -areas(t[:, :, :3]).sum()):
        if spare < 4:
            break
        if len(block) > spare:
            flat = block.reshape(-1, 13)
            idx = np.arange(len(flat), dtype="i").reshape(-1, 3)
            row = (flat[:, :3], idx, flat[:, 6:8], flat[:, 8:12], flat[:, 3:6],
                   int(flat[0, 12]), 1.)
            block = reduce_mesh([row], spare, True)
        if len(block) <= spare:
            opaque.append(block)
            spare -= len(block)
    if not garlands and gold:
        # Some exports split the glowing strand by segment or group it with
        # lights. Exclude the star and trunk before fitting the joined segments.
        merged = np.concatenate(gold)
        p = merged[:, :, :3].mean(axis=1)-centre
        keep = ((p[:, 1] >= bottom-.04*height) & (p[:, 1] < top)
                & (np.hypot(p[:, 0], p[:, 2]) > width*.035))
        fit = garland_fit(merged[keep], centre, height)
        source = max(gold, key=lambda v: areas(v[:, :, :3]).sum())
        if fit is None:
            # Match the visible TV wrap on the measured canopy if the source
            # consists only of isolated highlights.
            ref = np.column_stack((radii*1.03, bottom+levels*(top-bottom), np.zeros_like(levels)))
            fit = (0., -math.tau*4.5, .0, bottom, top, ref)
            print("Christmas garland using canopy fit", flush=True)
        garlands.append((fit[0], fit, source))
    if garlands:
        _, fit, source = max(garlands, key=lambda v: v[0])
        ribbon = garland_tube(fit, source, centre, height)
        opaque.append(ribbon)
        print("Christmas garland", round(fit[1]/math.tau, 2), "turns,", len(ribbon), "tris")
        # Slight clearance around the outside coil keeps it readable in profile.
        y = bottom+levels*(top-bottom)
        slope, offset = np.polyfit(fit[5][:, 1], np.hypot(fit[5][:, 0], fit[5][:, 2]), 1)
        inside = (y >= fit[3]) & (y <= fit[4])
        radii[inside] = np.clip(.966*(slope*y[inside]+offset), radii[inside]*.84, radii[inside]*1.11)
    else:
        print("WARNING no continuous Christmas spiral detected in TV source", flush=True)
    # Distribute original ornaments around the tree before spending the remaining
    # vertices on a second ornament in the same angular/height bin.
    buckets = {}
    for radius, pos, block, lit in sorted(balls, key=lambda v: -v[0]):
        d = pos-centre
        key = (int((pos[1]-bottom)/(top-bottom)*7), int((math.atan2(d[2], d[0])+math.pi)*1.6))
        buckets.setdefault(key, []).append((radius, pos, block, lit))
    order = [(rank, -value[0], key, value) for key, group in buckets.items()
             for rank, value in enumerate(group)]
    available = min(2328, budget-4200-sum(map(len, opaque)))
    kept = 0
    for _, _, _, (radius, pos, block, lit) in sorted(order, key=lambda item: item[:3]):
        small = radius < height*.007
        cost = 24 if small else 48
        if cost > available:
            continue
        radius = np.clip(radius, height*(.0026 if lit else .0045), height*.016)
        sphere = bauble(block, pos, radius, small)
        opaque.append(sphere)
        kept += 1
        available -= len(sphere)
    liner_lo, liner_hi = lo.copy(), hi.copy()
    liner_lo[1], liner_hi[1] = bottom, top
    core = fir_lining(root, "firLargeB", liner_lo, liner_hi, images, surfaces, keys)
    slots = landmark_spruce(root, images, surfaces, keys)
    panels = tree_sprays(centre, bottom, top, radii, slots,
                         budget-len(core)-sum(map(len, opaque)))
    print("Christmas tree", len(panels)//2, "whole panels,", kept, "round ornaments,",
          len(core), "inner cross tris,", sum(map(len, opaque)), "solid tris", flush=True)
    solid = np.concatenate(opaque) if opaque else np.empty((0, 3, 13), "f")
    return solid, np.concatenate((core, panels))



def build_model(model, root, images, surfaces, layout):
    name, alias, source, budget, fit = model
    glb = GLB(root / RALLY / (source+".glb"))
    solid, leaves, keys, positions, labels = [], [], [], [], []
    for m, p, f, coords, col, n in glb.parts():
        key, info, label, mapping = surface(glb, m, images, root/POP)
        labels.append(label)
        if name in FIRS and info["group"] != "cards" and not info["grain"] and (
                m.get("alphaMode") == "BLEND" or
                re.search("spruce|bough|needle|foliage", label) and info["d"].lower().endswith(".png")):
            info["group"] = "cards"
            key = "spruce_"+key
        surfaces.setdefault(key, info)
        uv = texcoords(mapping, coords, p)
        card = info["group"] == "cards"
        if not card:
            col[:, 3] = 1
        detail = re.search("carrot|nose|eye|bow|ribbon|window|glass|lamp|star|light|headlamp", label)
        weight = .035 if detail or max(info["emission"]) else 1.
        (leaves if card else solid).append((p, f, uv, col, n, len(keys), weight))
        keys.append(key)
        positions.append(p)
    raw = np.concatenate(positions)
    raw_lo, raw_hi = raw.min(axis=0), raw.max(axis=0)
    nl = sum(len(row[1]) for row in leaves)
    ns = sum(len(row[1]) for row in solid)
    fraction = .43 if name == "candyCane" else .54 if name == "christmasTree" else .72
    leaf_budget = min(nl, max(budget-ns, int(budget*fraction)))
    boxy = name.startswith(("train", "gift", "cardboard")) or name in (
        "workshop", "bakery", "cottage", "present", "lantern")
    opaque_budget = budget-leaf_budget
    focus = [row for row in solid if row[-1] < .5]
    body = [row for row in solid if row[-1] >= .5]
    # Keep small accents out of the competition with broad, high-error surfaces.
    if name == "christmasTree":
        a, b = centre_tree(root, solid+leaves, labels, keys, surfaces, images, raw_lo, raw_hi, budget)
    elif name in FIRS:
        a, b = spruce(root, name, budget, solid, leaves, labels, raw_lo, raw_hi,
                      images, surfaces, keys)
    elif name in RIGID:
        if name in BOXES:
            a = parcel(solid, labels, opaque_budget)
        elif name == "boulder":
            a = snow_rock(solid, labels, opaque_budget, rock_photo(root, images, surfaces, keys))
        else:
            a = rigid_parts(solid, labels, opaque_budget, name)
        b = keep_panels(leaves, budget-len(a), raw_lo, raw_hi)
    elif focus and body and opaque_budget >= 80:
        nf = sum(len(row[1]) for row in focus)
        detail_budget = min(nf, max(opaque_budget-(ns-nf),
                            round(opaque_budget*min(.39, .085+.55*nf/ns))))
        accent = reduce_mesh(focus, detail_budget, boxy)
        base = reduce_mesh(body, max(8, opaque_budget-len(accent)), boxy)
        a = np.concatenate((base, accent))
    else:
        a = reduce_mesh(solid, opaque_budget, boxy)
    if name != "christmasTree" and name not in FIRS and name not in RIGID:
        b = reduce_mesh(leaves, max(leaf_budget, budget-len(a)), False, True)
    data = np.concatenate((a, b))
    if not len(data) or not np.isfinite(data).all():
        raise ValueError("Invalid reduced geometry "+name)
    pos = data[:, :, :3]
    lo, hi = pos.min(axis=(0, 1)), pos.max(axis=(0, 1))
    # Recover the exact TV extents after collapse, then use a centred contact pivot.
    scale = (raw_hi-raw_lo)/np.maximum(hi-lo, 1.e-6)
    pos[:] = (pos-lo)*scale - (raw_hi-raw_lo)*[.5, 0, .5]
    data[:, :, 3:6] = unit(data[:, :, 3:6]/np.maximum(scale, 1.e-6))
    newlo, newhi = pos.min(axis=(0, 1)), pos.max(axis=(0, 1))
    info = dict(file="pop_phone_"+name+".glb", alias=alias, source=source,
                bounds={"min": newlo.tolist(), "max": newhi.tolist()},
                tris=len(data), target=budget, notes="Ground pivot, Y up, front -Z. Use source colours.")
    if isinstance(fit, float):
        info["height_m"] = fit
    else:
        info["fit"] = fit
    if name == "present":
        info["also"] = {"alias": "giftStack", "height_m": 2.5}
    if name == "bakery":
        info["notes"] += " Native dimensions, TV uniform scale 0.5."
    if name == "cardboardWall":
        info["notes"] += " Add taped lid in code."
    if name.startswith("train") and name != "trainTunnel":
        info["notes"] += " Place on rail head. Check source longitudinal axis against the TV path."
    weights = areas(pos)
    parts = {}
    unique = np.array(keys)[data[:, 0, 12].astype(int)]
    for key in sorted(set(unique.tolist())):
        mask = unique == key
        part = data[mask, :, :12].copy()
        parts[key] = part
        uv = part[:, :, 6:8]
        if layout is None:
            s = surfaces[key]
            s["use"] = s.get("use", 0.) + float(weights[mask].sum()/weights.sum())*math.sqrt(budget)
            if np.min(uv) < -.0001 or np.max(uv) > 1.0001:
                s["repeat"] = True
        elif key not in layout:
            raise ValueError(f"{name}: new material {key}. Run a full build for the new layout.")
    print(name, "input", nl+ns, "reduced", len(a), "+", len(b), "cards",
          "WARNING over target" if len(data) > budget else "", flush=True)
    return info, parts


def pack(surfaces, group):
    """Partition one sheet by visible area, with a reserved border on every side."""
    size = SIZES[group]
    weights = {k: (1.6+math.sqrt(s["use"]))*(1.55 if s.get("repeat") else 1)
               for k, s in surfaces.items() if s["group"] == group and "use" in s}
    layout = {}
    def split(keys, x, y, w, h):
        if not keys:
            return
        if len(keys) == 1:
            key = keys[0]
            if min(w, h) <= 2*PAD+4:
                raise ValueError(f"Too many {group} material variants. Small tile {w}x{h}.")
            layout[key] = dict(group=group, rect=[x+PAD, y+PAD, w-2*PAD, h-2*PAD],
                               repeat=3 if surfaces[key].get("repeat") else 1)
            return
        sums = np.cumsum([weights[k] for k in keys])
        i = int(np.argmin(abs(sums[:-1]-sums[-1]/2)))+1
        fraction = sums[i-1]/sums[-1]
        along = w >= h
        cut = 4*round((w if along else h)*fraction/4)
        if along:
            split(keys[:i], x, y, cut, h)
            split(keys[i:], x+cut, y, w-cut, h)
        else:
            split(keys[:i], x, y, w, cut)
            split(keys[i:], x, y+cut, w, h-cut)
    split(sorted(weights, key=lambda k: (-weights[k], k)), 0, 0, size, size)
    return layout


def atlas_uv(part, tile):
    uv = part[:, :, 6:8]
    count = tile["repeat"]
    if count > 1:
        # Rebase by *whole* repeats, never fract() the three corners separately.
        # For unusually long UV spans reduce frequency uniformly across the part.
        span = np.ptp(uv, axis=1).max()
        uv *= min(1., (count-1)/max(float(span), .0001))
        uv -= np.floor(uv.min(axis=1, keepdims=True)+.00001)
    x, y, w, h = tile["rect"]
    uv[:] = ([x+.5, y+.5] + np.clip(uv/count, 0, 1)*[w-1, h-1])/SIZES[tile["group"]]


def bleed(rgb, alpha):
    valid = alpha > .04
    for _ in range(12):
        if valid.all():
            break
        prev = valid.copy()
        for axis, step in ((0, -1), (0, 1), (1, -1), (1, 1)):
            mask = ~valid & np.roll(prev, step, axis=axis)
            rgb[mask] = np.roll(rgb, step, axis=axis)[mask]
            valid |= mask
    return rgb


def bake_tile(s, images, w, h, count):
    # Bake in linear light at each tier, before padding and compression.
    tw, th = max(1, round(w/count)), max(1, round(h/count))
    def read(key, mode="RGB"):
        src = images[key]
        with Image.open(io.BytesIO(src) if isinstance(src, bytes) else src) as im:
            return np.asarray(im.convert(mode), "f")/255
    def scaled(a):
        return resize(a, tw, th)
    def tile(a):
        a = pixels(a)
        if count == 1:
            return a
        im = Image.fromarray(np.tile(a, (count, count, 1)))
        return np.asarray(im.resize((w, h), Image.Resampling.BILINEAR))
    rgba = read(s["d"], "RGBA")
    card = s["group"] == "cards"
    rgb = linear(rgba[:, :, :3])
    if s.get("snow_photo"):
        # Deposit real powder colour along the upper, exposed needles. The source
        # alpha stays untouched, including the small gaps in each branch.
        ah, aw = rgb.shape[:2]
        alpha = Image.fromarray(pixels(rgba[:, :, 3]))
        blurred = np.asarray(alpha.filter(ImageFilter.GaussianBlur(max(1, ah*.025))), "f")/255
        step = max(1, ah//12)
        above = np.pad(blurred, ((step, 0), (0, 0)))[:ah]
        powder = resize(linear(read(s["snow_photo"])), aw, ah)
        grain = powder.mean(axis=2)
        grain = (grain-grain.mean())/max(.015, float(grain.std()))
        v = np.linspace(0, 1, ah)[:, None]
        coat = np.clip(.10 + (.43-v)*.94 + (blurred-above)*2.9 + grain*.16, 0, .93)
        coat = (coat**1.55)[..., None]
        rgb = rgb*(1-coat)+powder*coat
    if s.get("rough_photo"):
        # Keep fine fissures present after downsampling into the opaque sheet.
        rgb = np.clip(1.29*rgb + .32*(rgb-resize(resize(rgb, 64, 64), rgb.shape[1], rgb.shape[0])), 0, 1)
    if card:
        alpha = rgba[:, :, 3]
        coverage = np.mean(alpha >= .5)
        rgb = scaled(rgb*alpha[..., None])
        a = np.clip(scaled(alpha), 0, 1)
        rgb = bleed(rgb/np.maximum(a[..., None], .001), a)
        if 0 < coverage < 1:
            threshold = np.quantile(a, 1-coverage)
            a = np.clip(a*np.clip(.5/max(.01, threshold), .65, 2.5), 0, 1)
        result = {"d": tile(np.dstack((srgb(rgb), a)))}
    else:
        rgb = scaled(rgb)
        if s["grain"]:
            luma = rgb.mean(axis=2, keepdims=True)
            rgb = np.repeat(np.clip(.93+.26*(luma-luma.mean()), .65, 1), 3, axis=2)
        result = {"d": tile(srgb(rgb))}
    normal = np.zeros((th, tw, 3), "f")
    normal[..., 2] = 1.
    if s["n"]:
        normal = scaled(read(s["n"])*2-1)
        normal[..., :2] *= s["scale"]*(.32 if s["grain"] else 1.)
    result["n"] = tile(unit(normal)*.5+.5)
    if not card:
        orm = np.ones((th, tw, 3), "f")
        if s["mr"]:
            orm = scaled(read(s["mr"])).copy()
        if s["ao"] and s["ao"] != s["mr"]:
            orm[..., 0] = scaled(read(s["ao"])[..., 0])
        elif not s["ao"] and "orm" not in s["mr"].lower():
            orm[..., 0] = 1
        orm[..., 0] = 1 + (orm[..., 0]-1)*s["strength"]
        if s.get("rough_photo"):
            orm[..., 1] = .48+.49*scaled(read(s["rough_photo"], "L"))
        orm[..., 1] *= s["rough"]
        orm[..., 2] *= s["metal"]
        result["orm"] = tile(orm)
        e = np.ones((th, tw, 3), "f")
        if s["e"]:
            e = scaled(linear(read(s["e"])))
        result["e"] = tile(srgb(e*s["emission"]))
    return result


def write_atlases(out, surfaces, images, layout, mesh_transfer):
    entries = {}
    # Hold the uncompressed sheets for one bounded quality search per tier.
    tiers = {"": {}, "_512": {}}
    for group, edge in SIZES.items():
        for divisor, suffix in [(1, ""), (2, "_512")]:
            size = edge//divisor
            pad = PAD//divisor
            sheets = {}
            for key, t in layout.items():
                if t["group"] != group:
                    continue
                x, y, w, h = [v//divisor for v in t["rect"]]
                for kind, data in bake_tile(surfaces[key], images, w, h, t["repeat"]).items():
                    if kind not in sheets:
                        sheets[kind] = np.zeros((size, size, data.shape[2]), np.uint8)
                    sheets[kind][y-pad:y+h+pad, x-pad:x+w+pad] = np.pad(
                        data, ((pad, pad), (pad, pad), (0, 0)), mode="edge")
            for kind, sheet in sheets.items():
                filename = group+"_"+kind+suffix+".webp"
                tiers[suffix][filename] = (kind, sheet)
    for suffix, tier in tiers.items():
        budget = (1200000 if suffix else 3000000)-mesh_transfer
        quality = {"d": 81, "n": 82, "orm": 78, "e": 85}
        blobs = {}
        for drop in (0, 9, 19, 27):
            for filename, (kind, sheet) in tier.items():
                if kind == "e" and drop:
                    continue
                q = quality[kind]-drop
                blobs[filename] = encode(sheet, q, lossless=kind == "e")
            if sum(map(len, blobs.values())) <= budget:
                break
        for filename, blob in blobs.items():
            kind, sheet = tier[filename]
            size = sheet.shape[0]
            (out / filename).write_bytes(blob)
            entries[filename] = dict(width=size, height=size, bytes=len(blob),
                                     quality="lossless" if kind == "e" else quality[kind]-drop)
            print(filename, "0 tris", len(blob), "bytes", flush=True)
    return entries


def write_glb(out, info, parts, layout):
    doc = dict(asset={"version": "2.0", "generator": "Party Elephant / Pop phone"},
               scene=0, scenes=[{"nodes": [0]}], nodes=[{"mesh": 0}],
               meshes=[{"primitives": []}], materials=[], images=[], textures=[],
               accessors=[], bufferViews=[], buffers=[], samplers=[{"wrapS": 33071, "wrapT": 33071,
               "magFilter": 9729, "minFilter": 9987}])
    buf = bytearray()
    def add(array, component, kind, normalized=False, bounds=False):
        while len(buf)%4:
            buf.append(0)
        view = dict(buffer=0, byteOffset=len(buf), byteLength=array.nbytes,
                    target=34963 if kind == "SCALAR" else 34962)
        buf.extend(array.tobytes())
        acc = dict(bufferView=len(doc["bufferViews"]), componentType=component,
                   count=len(array), type=kind)
        if normalized:
            acc["normalized"] = True
        if bounds:
            acc.update(min=array.min(axis=0).tolist(), max=array.max(axis=0).tolist())
        doc["bufferViews"].append(view)
        doc["accessors"].append(acc)
        return len(doc["accessors"])-1
    def texture(name):
        index = len(doc["textures"])
        doc["images"].append({"uri": name+".webp"})
        # Plain source is required by the phone's lightweight GLB reader.
        doc["textures"].append(dict(source=index, sampler=0))
        return dict(index=index)
    for group in SIZES:
        batches = []
        for key, part in parts.items():
            tile = layout[key]
            if tile["group"] == group:
                atlas_uv(part, tile)
                batches.append(part)
        if not batches:
            continue
        data = np.concatenate(batches).reshape(-1, 12)
        data[:, 8:12] = pixels(data[:, 8:12])/255.
        # Float accessors for the phone, with a finite precision grid for HTTP compression.
        data[:, :3] = np.round(data[:, :3]*4096)/4096
        data[:, 3:6] = np.round(data[:, 3:6]*2048)/2048
        data[:, 6:8] = np.round(data[:, 6:8]*65536)/65536
        v, i = np.unique(data, axis=0, return_inverse=True)
        attrs = {
            "POSITION": add(v[:, :3].astype("<f4"), 5126, "VEC3", bounds=True),
            "NORMAL": add(v[:, 3:6].astype("<f4"), 5126, "VEC3"),
            "TEXCOORD_0": add(v[:, 6:8].astype("<f4"), 5126, "VEC2"),
            "COLOR_0": add(pixels(v[:, 8:12]), 5121, "VEC4", True),
        }
        indices = add(i.ravel().astype("<u2"), 5123, "SCALAR")
        pbr = dict(baseColorTexture=texture(group+"_d"))
        mat = dict(name=group, pbrMetallicRoughness=pbr, normalTexture=texture(group+"_n"))
        if group == "cards":
            pbr.update(metallicFactor=0., roughnessFactor=.86)
            mat.update(doubleSided=True, alphaMode="MASK", alphaCutoff=.5)
        else:
            orm = texture("atlas_orm")
            pbr.update(metallicRoughnessTexture=orm)
            mat.update(occlusionTexture=orm, emissiveTexture=texture("atlas_e"), emissiveFactor=[1, 1, 1])
        doc["meshes"][0]["primitives"].append(dict(attributes=attrs, indices=indices,
                                                   material=len(doc["materials"])))
        doc["materials"].append(mat)
    while len(buf)%4:
        buf.append(0)
    doc["buffers"].append({"byteLength": len(buf)})
    raw = json.dumps(doc, separators=(",", ":"), allow_nan=False).encode()
    raw += b" "*(-len(raw)%4)
    header = struct.pack("<4sIIII", b"glTF", 2, 28+len(raw)+len(buf), len(raw), 0x4E4F534A)
    blob = header + raw + struct.pack("<II", len(buf), 0x004E4942) + buf
    path = out / info["file"]
    path.write_bytes(blob)
    # Round-trip the actual binary before reporting it.
    actual = 0
    bounds = []
    for m, p, f, coords, col, n in GLB(path).parts():
        bounds.append(p)
        assert f.max() < len(p) and np.isfinite(p).all() and np.isfinite(n).all()
        assert coords["TEXCOORD_0"].min() >= 0 and coords["TEXCOORD_0"].max() <= 1
        actual += len(f)
    assert actual == info["tris"]
    vertices = np.concatenate(bounds)
    info["bounds"] = {"min": vertices.min(axis=0).tolist(), "max": vertices.max(axis=0).tolist()}
    info["bytes"] = len(blob)
    info["gzip_bytes"] = len(gzip.compress(blob, compresslevel=9, mtime=0))
    print(path.name, actual, "tris", len(blob), "bytes", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=ROOT)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--only", help="Comma-separated ids, TV stems or aliases")
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    out = args.out or args.root / POP / "phone"
    out.mkdir(parents=True, exist_ok=True)
    path = out / "kit.json"
    wanted = {s.strip() for s in args.only.split(",")} if args.only else set()
    if "giftStack" in wanted:
        wanted.remove("giftStack")
        wanted.add("present")
    unknown = wanted - {x for m in MODELS for x in m[:3]}
    if unknown:
        parser.error("Unknown --only: "+str(sorted(unknown)))
    reuse = bool(wanted and path.is_file())
    if reuse:
        kit = json.loads(path.read_text(encoding="utf8"))
        layout = kit["layout"]
        if kit["sizes"] != SIZES or not all((out / k).is_file() for k in kit["atlases"]):
            parser.error("Missing or incompatible atlas. Run once without --only.")
    else:
        kit = dict(sizes=SIZES, padding_px=[16, 8], props={}, atlases={},
                   coordinates="Y up, -Z forward, metres. Bounds at TV source size before instance scale.")
        layout = None
    images, surfaces, models = {}, {}, {}
    for m in MODELS:
        if wanted and wanted.isdisjoint(m[:3]):
            continue
        models[m[0]] = build_model(m, args.root, images, surfaces, layout)
    if not reuse:
        layout = {k: t for group in SIZES for k, t in pack(surfaces, group).items()}
        kit["layout"] = layout
    for name, (info, parts) in models.items():
        write_glb(out, info, parts, layout)
        kit["props"][name] = info
    props = kit["props"].values()
    mesh_bytes = sum(p["bytes"] for p in props)
    compressed = sum(p["gzip_bytes"] for p in props)
    if not reuse:
        kit["atlases"] = write_atlases(out, surfaces, images, layout, compressed)
    totals = dict(mesh_bytes=mesh_bytes, gzip_mesh_bytes=compressed, tris=sum(p["tris"] for p in props))
    for small, level in [(False, "High"), (True, "Standard")]:
        tex = sum(v["bytes"] for k, v in kit["atlases"].items() if ("_512" in k) == small)
        totals[level] = dict(texture_bytes=tex, bytes=mesh_bytes+tex, transfer_gzip=compressed+tex)
        limit = 1200000 if small else 3000000
        if compressed+tex > limit:
            print("WARNING", level, "estimated transfer exceeds", limit, "bytes by", compressed+tex-limit)
    kit["totals"] = totals
    payload = (json.dumps(kit, indent=2, sort_keys=True)+"\n").encode()
    path.write_bytes(payload)
    print("kit.json 0 tris", len(payload), "bytes. Library excl. manifest:", totals, flush=True)


if __name__ == "__main__":
    main()
