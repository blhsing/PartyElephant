"""Build the low-poly Bumper Bash phone prop library.

Run with Blender 5.2 in background mode.  The script deliberately uses only
Blender primitives and the CC0 images already in the repository.
"""
from __future__ import annotations

import json
import math
import os
import sys
from pathlib import Path

import bpy
from mathutils import Vector


SCRIPT_PATH = Path(__file__).resolve()
REPO_ROOT = SCRIPT_PATH.parents[2]
TEX_ROOT = REPO_ROOT / "game/assets/minigames/rally/textures/lib"


def parse_output_dir() -> Path:
    """Read PE_OUT or the optional --out argument after Blender's -- marker."""
    env_out = os.environ.get("PE_OUT")
    out_arg = None
    if "--" in sys.argv:
        args = sys.argv[sys.argv.index("--") + 1 :]
        for i, arg in enumerate(args):
            if arg == "--out" and i + 1 < len(args):
                out_arg = args[i + 1]
            elif arg.startswith("--out="):
                out_arg = arg.split("=", 1)[1]
    chosen = env_out or out_arg
    if chosen:
        path = Path(chosen).expanduser()
        if not path.is_absolute():
            path = Path.cwd() / path
        return path.resolve()
    return (REPO_ROOT / "game/assets/minigames/bumper/phone").resolve()


OUT_DIR = parse_output_dir()
OUT_DIR.mkdir(parents=True, exist_ok=True)


def image_path(filename: str) -> str:
    path = TEX_ROOT / filename
    if not path.exists():
        raise FileNotFoundError(f"Missing CC0 texture: {path}")
    return str(path)


def load_image(filename: str, non_color: bool = False):
    image = bpy.data.images.load(image_path(filename), check_existing=True)
    # the phone gets at most 512 px per embedded map (the GLB stays small)
    if max(image.size) > 512:
        w, h = image.size
        k = 512 / max(w, h)
        image.scale(max(1, round(w * k)), max(1, round(h * k)))
    if non_color:
        image.colorspace_settings.name = "Non-Color"
    else:
        image.colorspace_settings.name = "sRGB"
    return image


def make_pbr_material(name: str, base_file: str | None, normal_file: str | None,
                      orm_file: str | None, factor=(1.0, 1.0, 1.0, 1.0),
                      roughness=0.45, metallic=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    nodes.clear()
    out = nodes.new("ShaderNodeOutputMaterial")
    shader = nodes.new("ShaderNodeBsdfPrincipled")
    shader.inputs["Base Color"].default_value = factor
    shader.inputs["Roughness"].default_value = roughness
    shader.inputs["Metallic"].default_value = metallic
    links.new(shader.outputs["BSDF"], out.inputs["Surface"])
    if base_file:
        tex = nodes.new("ShaderNodeTexImage")
        tex.image = load_image(base_file)
        if tuple(factor[:3]) != (1.0, 1.0, 1.0):
            # the tint must survive the export: image x colour in a Multiply mix becomes the glTF baseColorFactor
            # (a factor typed into a linked Base Color socket is dropped)
            mix = nodes.new("ShaderNodeMix")
            mix.data_type = "RGBA"
            mix.blend_type = "MULTIPLY"
            mix.inputs["Factor"].default_value = 1.0
            mix.inputs["B"].default_value = factor
            links.new(tex.outputs["Color"], mix.inputs["A"])
            links.new(mix.outputs["Result"], shader.inputs["Base Color"])
        else:
            links.new(tex.outputs["Color"], shader.inputs["Base Color"])
    if normal_file:
        tex_n = nodes.new("ShaderNodeTexImage")
        tex_n.image = load_image(normal_file, non_color=True)
        normal = nodes.new("ShaderNodeNormalMap")
        links.new(tex_n.outputs["Color"], normal.inputs["Color"])
        links.new(normal.outputs["Normal"], shader.inputs["Normal"])
    if orm_file:
        tex_orm = nodes.new("ShaderNodeTexImage")
        tex_orm.image = load_image(orm_file, non_color=True)
        separate = nodes.new("ShaderNodeSeparateColor")
        links.new(tex_orm.outputs["Color"], separate.inputs["Color"])
        links.new(separate.outputs["Green"], shader.inputs["Roughness"])
        links.new(separate.outputs["Blue"], shader.inputs["Metallic"])
    return mat


def make_glass_material():
    mat = bpy.data.materials.new("Bulb_WhiteGlass")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (1.0, 1.0, 1.0, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.16
    bsdf.inputs["Metallic"].default_value = 0.0
    bsdf.inputs["Transmission Weight"].default_value = 0.28
    bsdf.inputs["Emission Color"].default_value = (1.0, 0.93, 0.78, 1.0)
    bsdf.inputs["Emission Strength"].default_value = 0.65
    return mat


def apply_object(obj):
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    obj.select_set(False)


def add_cylinder(radius, depth, z, material, vertices=16, name="part"):
    bpy.ops.mesh.primitive_cylinder_add(vertices=vertices, radius=radius,
                                        depth=depth, location=(0, 0, z))
    obj = bpy.context.object
    obj.name = name
    obj.data.materials.append(material)
    apply_object(obj)
    return obj


def add_uv_sphere(radius, location, material, segments=16, rings=8, name="part"):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings,
                                         radius=radius, location=location)
    obj = bpy.context.object
    obj.name = name
    obj.data.materials.append(material)
    apply_object(obj)
    return obj


def join_parts(parts, name, origin=(0.0, 0.0, 0.0)):
    bpy.ops.object.select_all(action="DESELECT")
    for part in parts:
        part.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    obj = parts[0]
    obj.name = name
    obj.data.name = name + "_Mesh"
    bpy.context.scene.cursor.location = origin
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    obj.select_set(False)
    return obj


def create_custom_mesh(name, verts, faces, materials, face_materials=None):
    mesh = bpy.data.meshes.new(name + "_Mesh")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for material in materials:
        mesh.materials.append(material)
    if face_materials:
        for poly, slot in zip(mesh.polygons, face_materials):
            poly.material_index = slot
    return obj


def build_rim_post(candy_red, candy_white, snow_mat, gold_mat):
    parts = []
    for i, mat in enumerate((candy_red, candy_white, candy_red, candy_white)):
        parts.append(add_cylinder(0.13, 0.14, 0.07 + i * 0.14, mat, 16,
                                  f"rim_band_{i}"))
    # A soft frosted collar hides the join with the rink.
    parts.append(add_cylinder(0.148, 0.035, 0.0175, snow_mat, 16, "frosted_collar"))
    parts.append(add_uv_sphere(0.17, (0.0, 0.0, 0.66), gold_mat, 16, 8, "gold_cap"))
    return join_parts(parts, "rim_post", (0.0, 0.0, 0.0))


def build_ice_shard(ice_mat):
    # An irregular eight-vertex wedge, with a slight top ridge.
    verts = [
        (-0.35, -0.23, -0.15), (0.31, -0.24, -0.15),
        (0.36, 0.18, -0.15), (-0.22, 0.25, -0.15),
        (-0.25, -0.17, 0.12), (0.23, -0.16, 0.18),
        (0.29, 0.14, 0.11), (-0.12, 0.19, 0.16),
    ]
    faces = [
        (0, 1, 2, 3), (4, 7, 6, 5),
        (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0),
    ]
    obj = create_custom_mesh("ice_shard", verts, faces, [ice_mat])
    bevel = obj.modifiers.new("small_frosted_edges", "BEVEL")
    bevel.width = 0.018
    bevel.segments = 1
    bevel.limit_method = "ANGLE"
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.modifier_apply(modifier=bevel.name)
    bpy.ops.object.origin_set(type="ORIGIN_GEOMETRY", center="BOUNDS")
    obj.select_set(False)
    return obj


def build_ice_slab(ice_mat, snow_mat):
    # A 60-degree arc, 1.2 m long, with a frosty vertical crust.
    n = 6
    inner_r, outer_r = 1.02, 1.40
    a0, a1 = math.radians(-25.5), math.radians(25.5)
    verts = []
    for z in (-0.125, 0.125):
        for radius in (inner_r, outer_r):
            for i in range(n):
                a = a0 + (a1 - a0) * i / (n - 1)
                verts.append((radius * math.cos(a), radius * math.sin(a), z))
    # indices: bottom inner 0, bottom outer n, top inner 2n, top outer 3n.
    faces, slots = [], []
    for i in range(n - 1):
        faces.append((2 * n + i, 2 * n + i + 1, 3 * n + i + 1, 3 * n + i))
        slots.append(0)  # cracked ice top
        faces.append((i + 1, i, 2 * n + i, 2 * n + i + 1))
        slots.append(1)
        faces.append((n + i, n + i + 1, 3 * n + i + 1, 3 * n + i))
        slots.append(1)
        faces.append((i, i + 1, n + i + 1, n + i))
        slots.append(1)
    faces.extend([(0, n, 2 * n, 3 * n), (n - 1, 3 * n - 1, 4 * n - 1, 2 * n - 1)])
    slots.extend((1, 1))
    obj = create_custom_mesh("ice_slab", verts, faces, [ice_mat, snow_mat], slots)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.origin_set(type="ORIGIN_GEOMETRY", center="BOUNDS")
    obj.select_set(False)
    return obj


def build_bulb(glass_mat, metal_mat):
    # Low-poly lathed C9 silhouette.  Eight sides keeps the complete prop under 80 triangles.
    sides = 8
    profile = [(-0.055, 0.035), (-0.030, 0.082), (0.020, 0.108), (0.065, 0.072), (0.080, 0.035)]
    verts = []
    for z, radius in profile:
        for i in range(sides):
            a = 2.0 * math.pi * i / sides
            verts.append((radius * math.cos(a), radius * math.sin(a), z))
    faces = []
    for ring in range(len(profile) - 1):
        for i in range(sides):
            j = (i + 1) % sides
            faces.append((ring * sides + i, ring * sides + j,
                          (ring + 1) * sides + j, (ring + 1) * sides + i))
    faces.append(tuple(range(sides - 1, -1, -1)))
    faces.append(tuple((len(profile) - 1) * sides + i for i in range(sides)))
    body = create_custom_mesh("bulb_body", verts, faces, [glass_mat])
    socket = add_cylinder(0.042, 0.038, 0.096, metal_mat, 8, "bulb_socket")
    obj = join_parts([body, socket], "bulb", (0.0, 0.0, 0.0))
    return obj


def build_light_post(candy_red, candy_white, metal_mat):
    parts = []
    band_h = 0.32
    for i in range(5):
        mat = candy_red if i % 2 == 0 else candy_white
        parts.append(add_cylinder(0.07, band_h, 0.16 + i * band_h, mat, 12,
                                  f"pole_band_{i}"))
    parts.append(add_cylinder(0.095, 0.045, 0.0225, metal_mat, 12, "pole_foot"))
    # A small torus is the hook that the light string sits on.
    bpy.ops.mesh.primitive_torus_add(major_segments=12, minor_segments=6,
                                     location=(0.0, 0.0, 1.68),
                                     major_radius=0.085, minor_radius=0.018,
                                     rotation=(math.pi / 2.0, 0.0, 0.0))
    hook = bpy.context.object
    hook.name = "pole_hook"
    hook.data.materials.append(metal_mat)
    apply_object(hook)
    parts.append(hook)
    parts.append(add_cylinder(0.025, 0.10, 1.60, metal_mat, 8, "hook_stem"))
    return join_parts(parts, "light_post", (0.0, 0.0, 0.0))


def clear_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    for datablocks in (bpy.data.meshes, bpy.data.curves, bpy.data.materials, bpy.data.cameras, bpy.data.lights):
        # Keep data removal conservative.  Images are intentionally retained for export.
        for datablock in list(datablocks):
            if datablock.users == 0:
                datablocks.remove(datablock)


def look_at(obj, target):
    direction = Vector(target) - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def render_qa(objects):
    """Render a simple three-quarter QA sheet.  A failure never blocks GLB export."""
    try:
        scene = bpy.context.scene
        engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
        scene.render.engine = next(e for e in ("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE", "CYCLES") if e in engines)
        if scene.render.engine == "CYCLES":
            scene.cycles.device = "CPU"
            scene.cycles.samples = 16
        scene.render.resolution_x = 1024
        scene.render.resolution_y = 512
        scene.render.resolution_percentage = 100
        scene.render.image_settings.file_format = "PNG"
        scene.render.filepath = str(OUT_DIR / "qa_sheet.png")
        world = scene.world or bpy.data.worlds.new("QA_World")
        scene.world = world
        world.use_nodes = True
        world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.055, 0.07, 0.10, 1.0)
        world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.35

        ground_mat = make_pbr_material("QA_Ground", None, None, None,
                                       (0.12, 0.14, 0.18, 1.0), 0.65, 0.0)
        bpy.ops.mesh.primitive_plane_add(size=20, location=(0, 0, -0.03))
        ground = bpy.context.object
        ground.data.materials.append(ground_mat)
        qa_copies = []
        offsets = (-2.4, -1.2, 0.0, 1.2, 2.4)
        for source, x in zip(objects, offsets):
            copy = source.copy()
            copy.data = source.data.copy()
            bpy.context.collection.objects.link(copy)
            copy.location = (x, 0.0, 0.0)
            qa_copies.append(copy)
        bpy.ops.object.camera_add(location=(5.8, -8.0, 4.0))
        camera = bpy.context.object
        look_at(camera, (0.0, 0.0, 0.65))
        scene.camera = camera
        bpy.ops.object.light_add(type="AREA", location=(1.5, -3.0, 6.0))
        key = bpy.context.object
        key.data.energy = 950
        key.data.shape = "DISK"
        key.data.size = 5.0
        look_at(key, (0.0, 0.0, 0.5))
        bpy.ops.object.light_add(type="AREA", location=(-4.0, 2.0, 2.5))
        fill = bpy.context.object
        fill.data.energy = 500
        fill.data.size = 4.0
        look_at(fill, (0.0, 0.0, 0.6))
        bpy.ops.render.render(write_still=True)
        # Remove temporary QA objects and materials.
        bpy.ops.object.select_all(action="DESELECT")
        for obj in qa_copies + [ground, camera, key, fill]:
            obj.select_set(True)
        bpy.ops.object.delete(use_global=False)
        if ground_mat.users == 0:
            bpy.data.materials.remove(ground_mat)
        return True
    except Exception as exc:  # pragma: no cover - renderer availability is environment-specific
        print(f"WARNING: QA render failed: {exc}")
        return False


def object_stats(objects):
    result = {}
    for obj in objects:
        tri_count = sum(max(0, len(poly.vertices) - 2) for poly in obj.data.polygons)
        dims = [round(float(v), 5) for v in obj.dimensions]
        result[obj.name] = {"tris": int(tri_count), "size": dims}
    return result


def main():
    clear_scene()
    candy_red = make_pbr_material("Candy_Red", "candy_d_15cf160d.jpg",
                                 "candy_n_7cef33f4.jpg", "candy_orm_aa4f11c7.jpg",
                                 (0.92, 0.055, 0.08, 1.0), 0.28, 0.0)
    candy_white = make_pbr_material("Candy_White", "candy_d_15cf160d.jpg",
                                   "candy_n_7cef33f4.jpg", "candy_orm_aa4f11c7.jpg",
                                   (1.0, 0.96, 0.96, 1.0), 0.30, 0.0)
    gold = make_pbr_material("Goldleaf", "goldleaf_d_c4f4c2af.jpg",
                             "goldleaf_n_cb7aeef4.jpg", "goldleaf_orm_3c0a8a58.jpg",
                             (1.0, 0.72, 0.18, 1.0), 0.24, 0.72)
    ice = make_pbr_material("Ice", "ice_d_5186e147.jpg", "ice_n_45da2ee2.jpg",
                            "ice_orm_a46b694a.jpg", (0.76, 0.92, 1.0, 1.0), 0.18, 0.0)
    snow = make_pbr_material("Snow", "snow_d_5a9f7522.jpg", "snow_n_2cf184f4.jpg",
                             "snow_orm_5749a41b.jpg", (0.98, 0.99, 1.0, 1.0), 0.72, 0.0)
    metal = make_pbr_material("SocketMetal", "metal_d_237de296.jpg",
                              "metal_n_6a0843db.jpg", "metal_orm_0a1573f7.jpg",
                              (0.10, 0.12, 0.15, 1.0), 0.34, 0.55)
    glass = make_glass_material()

    rim_post = build_rim_post(candy_red, candy_white, snow, gold)
    ice_shard = build_ice_shard(ice)
    ice_slab = build_ice_slab(ice, snow)
    bulb = build_bulb(glass, metal)
    light_post = build_light_post(candy_red, candy_white, metal)
    props = [rim_post, ice_shard, ice_slab, bulb, light_post]

    stats = object_stats(props)
    (OUT_DIR / "bumper_phone_props.json").write_text(json.dumps(stats, indent=2) + "\n", encoding="utf-8")

    bpy.ops.object.select_all(action="DESELECT")
    for obj in props:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = rim_post
    glb_path = OUT_DIR / "bumper_phone_props.glb"
    bpy.ops.export_scene.gltf(filepath=str(glb_path), export_format="GLB",
                               use_selection=True, export_yup=True,
                               export_image_format="JPEG", export_materials="EXPORT",
                               export_cameras=False, export_lights=False)
    render_qa(props)
    print(f"Wrote {glb_path}")
    print(f"Wrote {OUT_DIR / 'bumper_phone_props.json'}")


if __name__ == "__main__":
    main()
