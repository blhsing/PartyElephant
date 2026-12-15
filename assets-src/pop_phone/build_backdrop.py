"""Render the TV landscape into a transparent, elevation-linear cylindrical strip."""
import argparse
import json
import math
from pathlib import Path
import random
import sys
import tempfile

import bpy
from mathutils import Vector
import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.dont_write_bytecode = True
from build_ground import ROOT, POP, encode, pixels, linear, srgb
from build_kit import RALLY, GLB, texcoords, bleed

TAU = math.tau
SUN = math.atan2(-.83, .49)
VILLAGE = -.62
ELEV = (-2, 14)
SKY = dict(zenith="#3868A3", upper="#87B4DE", horizon="#FFE2C5",
           sunGlow="#FFCC87", haze="#DCE4F0",
           sunAzimuthRad=SUN, sunElevationDeg=8.0,
           stopsDeg={"horizon": 0, "upper": 22, "zenith": 90},
           notes="Interpolate in linear light. Add a warm soft 16 degree halo and a 0.55 degree disc.")


def angle_delta(a, b):
    return (a-b+math.pi)%TAU-math.pi


def rise(a):
    return math.exp(-.5*(angle_delta(a, VILLAGE)/.245)**2)


def hill(a, r):
    return (-9.0 + (r-88)*.113 + rise(a)*(11.8-abs(r-159)*.115)
            + 2.2*math.cos(a*5+.4) + 1.45*math.sin(a*13-r*.021)
            + .58*math.cos(a*26+r*.064) + .35*math.sin(a*53-r*.03))


def ridge(a, r, far):
    # Sloping spurs, asymmetrical glacial bowls, broken ridgelines.
    k = 1. if far else 2.3
    u = a+.00064*(r-(210 if far else 119))+.026*math.sin(a*8+k)
    crest = (8.45 + 2.04*math.cos(a-.2) + 1.25*math.sin(5*u+k)
             + 1.38*(1-abs(math.sin(9*u+k))*1.65) + .58*math.cos(24*u)
             + .32*math.sin(51*a+k) + .21*math.sin(116*u) + .085*math.cos(279*a)
             - 2.05*math.exp(-.5*(angle_delta(a, SUN)/.2)**2))
    # Keep two narrow northern summits and open the rest of the sky above the ring.
    crest = (.69*crest+.12 + 1.53*math.exp(-.5*(angle_delta(a, -.18)/.09)**2)
             + 1.4*math.exp(-.5*(angle_delta(a, .86)/.12)**2))
    radius = (900 if far else 520)+34*math.sin(4*a+k)+16*math.sin(11*a)
    slope = (.58+.15*math.sin(14*u)+.16*math.cos(31*u+k))
    error = abs(r-radius)
    z = radius*math.tan(math.radians(min(10.84, crest if far else crest*.68)))
    return z-error*slope+1.9*math.sin(u*74+r*.045)+.84*math.sin(155*u+r*.16)


def point(a, r, z):
    return (math.sin(a)*r, math.cos(a)*r, z)


def new_material(name, fog, glow=None):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes, link = mat.node_tree.nodes, mat.node_tree.links.new
    nodes.clear()
    out = nodes.new("ShaderNodeOutputMaterial")
    diffuse = nodes.new("ShaderNodeBsdfDiffuse")
    diffuse.inputs["Roughness"].default_value = .68
    emission = nodes.new("ShaderNodeEmission")
    haze = linear(np.array([220, 228, 240], "f")/255)
    emission.inputs["Color"].default_value = (*haze, 1)
    # Fog is mixed as light, so even the deepest recesses carry sky colour.
    mix = nodes.new("ShaderNodeMixShader")
    mix.inputs[0].default_value = fog
    link(diffuse.outputs[0], mix.inputs[1])
    link(emission.outputs[0], mix.inputs[2])
    final = mix.outputs[0]
    if glow is not None and max(glow) > 0:
        lamp = nodes.new("ShaderNodeEmission")
        lamp.inputs[0].default_value = (*glow, 1)
        lamp.inputs[1].default_value = 2.2
        add = nodes.new("ShaderNodeAddShader")
        link(final, add.inputs[0])
        link(lamp.outputs[0], add.inputs[1])
        final = add.outputs[0]
    link(final, out.inputs[0])
    return mat, nodes, link, diffuse, out


def photo_surface(folder, stem, period, fog, tint, extra=0):
    mat, nodes, link, diffuse, out = new_material(stem, fog)
    coords = nodes.new("ShaderNodeTexCoord")
    scale = nodes.new("ShaderNodeVectorMath")
    scale.operation = "SCALE"
    scale.inputs["Scale"].default_value = 1/period
    link(coords.outputs["Object"], scale.inputs[0])
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(folder/(stem+"_color.jpg")), check_existing=True)
    tex.projection = "BOX"
    tex.projection_blend = .28
    link(scale.outputs[0], tex.inputs["Vector"])
    tone = nodes.new("ShaderNodeMixRGB")
    tone.blend_type = "MULTIPLY"
    tone.inputs[0].default_value = 1.
    tone.inputs[2].default_value = (*tint, 1)
    link(tex.outputs["Color"], tone.inputs[1])
    link(tone.outputs[0], diffuse.inputs["Color"])
    bump = nodes.new("ShaderNodeBump")
    bump.inputs["Distance"].default_value = .085+extra
    bump.inputs["Strength"].default_value = .32
    link(tex.outputs["Color"], bump.inputs["Height"])
    link(bump.outputs[0], diffuse.inputs["Normal"])
    return mat


def landscape(folder):
    for band, start, end, rows, cols, fog in [
            ("far", 500, 1010, 68, 1216, .58),
            ("near", 274, 610, 48, 960, .39),
            ("hills", 82, 297, 32, 640, .13)]:
        low = band == "hills"
        rock = photo_surface(folder, "rock030", 5 if low else 17, fog, (.58, .65, .76), .13)
        snow = photo_surface(folder, "snow006", 4 if low else 12, fog, (.91, .95, 1.))
        verts, faces = [], []
        for i in range(rows+1):
            r = start + i*(end-start)/rows
            for j in range(cols):
                a = TAU*j/cols
                z = hill(a, r) if low else ridge(a, r, band == "far")
                verts.append(point(a, r, z))
                if i:
                    p, q = (i-1)*cols+j, (i-1)*cols+(j+1)%cols
                    faces.extend(((p, q, q+cols), (p, q+cols, p+cols)))
        mesh = bpy.data.meshes.new(band)
        mesh.from_pydata(verts, [], faces)
        mesh.materials.append(rock)
        mesh.materials.append(snow)
        mesh.update()
        xyz = np.array(verts)[np.array(faces)]
        centre = xyz.mean(axis=1)
        fn = np.cross(xyz[:, 1]-xyz[:, 0], xyz[:, 2]-xyz[:, 0])
        slope = fn[:, 2]/np.maximum(1.e-8, np.linalg.norm(fn, axis=1))
        # Thin, exposed ribs alternate with snow-filled gullies.
        snowline = (50 if band == "far" else 19) + 5*np.sin(centre[:, 0]*.14)
        cover = (slope + np.clip((centre[:, 2]-snowline)*.006, -.18, .13)
                 + .055*np.sin(centre[:, 1]*.5)) > .78
        if low:
            cover = slope > .7
        mesh.polygons.foreach_set("material_index", cover.astype("i"))
        mesh.polygons.foreach_set("use_smooth", np.ones(len(faces), dtype=bool))
        obj = bpy.data.objects.new(band, mesh)
        bpy.context.collection.objects.link(obj)


def tv_mesh(folder, source, scratch):
    """One linked Blender mesh per TV asset, including colour multipliers and cutout UVs."""
    glb = GLB(folder/(source+".glb"))
    images, materials, vertices, faces, slots, uvs, colours = {}, [], [], [], [], [], []
    for m, p, f, coords, c, n in glb.parts():
        pbr = m.get("pbrMetallicRoughness", {})
        base = pbr.get("baseColorTexture", {})
        texname = glb.texture(base, images)
        glow = np.array(m.get("emissiveFactor", [0, 0, 0]))
        if "window" in m.get("name", "").lower() and not glow.any():
            glow = np.array([1, .43, .09])
        mat, nodes, link, diffuse, out = new_material(source, .12, glow)
        vc = nodes.new("ShaderNodeVertexColor")
        vc.layer_name = "tint"
        colour = vc.outputs["Color"]
        if texname:
            src = images[texname]
            if isinstance(src, bytes):
                path = scratch/(texname+".png")
                path.write_bytes(src)
                src = path
            tex = nodes.new("ShaderNodeTexImage")
            tex.image = bpy.data.images.load(str(src), check_existing=True)
            mult = nodes.new("ShaderNodeMixRGB")
            mult.blend_type = "MULTIPLY"
            mult.inputs[0].default_value = 1.
            link(tex.outputs["Color"], mult.inputs[1])
            link(colour, mult.inputs[2])
            colour = mult.outputs[0]
            if m.get("alphaMode") in ("MASK", "BLEND") or "_lod" in source:
                mix = nodes.new("ShaderNodeMixShader")
                link(tex.outputs["Alpha"], mix.inputs[0])
                link(nodes.new("ShaderNodeBsdfTransparent").outputs[0], mix.inputs[1])
                link(out.inputs[0].links[0].from_socket, mix.inputs[2])
                link(mix.outputs[0], out.inputs[0])
        link(colour, diffuse.inputs[0])
        uv = texcoords(base, coords, p)
        uv[:, 1] = 1-uv[:, 1]
        uvs.append(uv[f])
        colours.append(c[f])
        faces.extend((f+len(vertices)).tolist())
        vertices.extend(np.column_stack((p[:, 0], -p[:, 2], p[:, 1])).tolist())
        slots.extend([len(materials)]*len(f))
        materials.append(mat)
    v = np.array(vertices)
    lo, hi = v.min(axis=0), v.max(axis=0)
    v -= [(lo[0]+hi[0])*.5, (lo[1]+hi[1])*.5, lo[2]]
    mesh = bpy.data.meshes.new(source)
    mesh.from_pydata(v.tolist(), [], faces)
    for mat in materials:
        mesh.materials.append(mat)
    mesh.polygons.foreach_set("material_index", np.array(slots, "i"))
    mesh.uv_layers.new(name="UV").uv.foreach_set("vector", np.concatenate(uvs).astype("f").ravel())
    mesh.color_attributes.new(name="tint", type="FLOAT_COLOR", domain="CORNER").data.foreach_set(
        "color", np.concatenate(colours).astype("f").ravel())
    mesh.update()
    return mesh, hi[2]-lo[2]


def populate(folder, scratch):
    rng = random.Random(7214)
    pines = [tv_mesh(folder, "wk_fir_"+size+"_lod", scratch) for size in ("medium", "large")]
    house = tv_mesh(folder, "deco_cottage_lit", scratch)
    lodge = tv_mesh(folder, "wk_lake_lodge", scratch)
    def place(asset, a, r, h, yaw):
        mesh, height = asset
        obj = bpy.data.objects.new(mesh.name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.scale = (h/height,)*3
        obj.rotation_euler.z = yaw
        obj.location = point(a, r, hill(a, r)-.24)
    for i in range(2550):
        a = rng.uniform(-math.pi, math.pi)
        r = rng.uniform(116, 278)
        if abs(angle_delta(a, VILLAGE)) < .23 and r < 186:
            continue
        if math.sin(18*a+r*.11)+math.sin(7*a-r*.05) < -.75:
            continue
        h = rng.uniform(4.3, 10.5) * (.78 if r < 137 else 1)
        place(rng.choice(pines), a, r, h, rng.uniform(0, TAU))
    for j, (offset, r, h) in enumerate([(-.16, 163, 6.9), (-.104, 153, 6.3),
            (-.049, 170, 7.8), (.007, 158, 10.6), (.074, 174, 6.7),
            (.126, 150, 6.8), (.183, 161, 6.1)]):
        a = VILLAGE+offset
        place(lodge if j == 3 else house, a, r, h, math.pi-a+rng.uniform(-.3, .3))
    for da in (-.204, -.137, -.076, .051, .099, .16, .21):
        place(rng.choice(pines), VILLAGE+da, rng.uniform(143, 176),
              rng.uniform(4.8, 7.8), rng.uniform(0, TAU))


def setup(samples):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = samples
    scene.cycles.seed = 54
    scene.cycles.max_bounces = 2
    scene.cycles.transparent_max_bounces = 20
    scene.cycles.use_denoising = False
    scene.render.use_persistent_data = True
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.render.resolution_x = 640
    scene.render.resolution_y = 560
    scene.render.resolution_percentage = 100
    scene.render.dither_intensity = 0
    scene.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("Snow skylight")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (.54, .69, .94, 1.)
    bg.inputs[1].default_value = .85
    light = bpy.data.lights.new("Low sun", "SUN")
    light.energy = 4.35
    light.color = (1., .73, .48)
    light.angle = math.radians(2.)
    sun = bpy.data.objects.new("WNW", light)
    bpy.context.collection.objects.link(sun)
    ray = -Vector(point(SUN, 1, math.tan(math.radians(SKY["sunElevationDeg"]))))
    sun.rotation_euler = ray.to_track_quat("-Z", "Y").to_euler()
    camera = bpy.data.cameras.new("Band")
    camera.clip_end = 1500
    camera.sensor_fit = "HORIZONTAL"
    camera.angle = math.radians(24.)
    camera.shift_y = .25*560/640
    scene.camera = bpy.data.objects.new("View", camera)
    bpy.context.collection.objects.link(scene.camera)
    return scene


def unwrap(scene, scratch):
    # A single cylinder would distort elevation. Resample overlapping rectilinear
    # frusta at exact pixel centres, doing coverage interpolation in premultiplied light.
    width, height = 4096, 512
    segments, aa = 16, 2
    strip = width//segments
    band = np.zeros((height, width, 4), "f")
    rx, ry = scene.render.resolution_x, scene.render.resolution_y
    focal = rx/(2*math.tan(scene.camera.data.angle*.5))
    horizon = ry*.5+rx*scene.camera.data.shift_y
    da = ((np.arange(strip*aa)+.5)/(strip*aa)-.5)*TAU/segments
    elevation = np.radians(ELEV[1]-(np.arange(height*aa)+.5)/(height*aa)*(ELEV[1]-ELEV[0]))
    x = rx*.5 + focal*np.tan(da)-.5
    y = horizon-focal*np.tan(elevation[:, None])/np.cos(da)-.5
    assert x.min() >= 0 and x.max() < rx-1 and y.min() >= 0 and y.max() < ry-1
    i, j = x.astype(int), y.astype(int)
    sx, sy = (x-i)[..., None], (y-j)[..., None]
    path = scratch/"view.png"
    scene.render.filepath = str(path)
    for k in range(segments):
        a = TAU*(k+.5)/segments
        scene.camera.rotation_euler = (math.pi/2, 0, -a)
        bpy.ops.render.render(write_still=True)
        with Image.open(path) as im:
            raw = np.asarray(im.convert("RGBA"), "f")/255
        raw[..., :3] = linear(raw[..., :3])*raw[..., 3:]
        row0 = raw[j, i]*(1-sx)+raw[j, i+1]*sx
        row1 = raw[j+1, i]*(1-sx)+raw[j+1, i+1]*sx
        values = row0*(1-sy)+row1*sy
        band[:, k*strip:(k+1)*strip] = values.reshape(height, aa, strip, aa, 4).mean(axis=(1, 3))
        print("Panorama view", k+1, "/", segments, flush=True)
    if band[..., 3].max() < .5 or band[..., 3].min() > .5:
        raise ValueError("Band is empty or opaque. Check camera and background.")
    return band


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=ROOT)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--samples", type=int, default=6)
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    out = args.out or args.root / POP / "phone/backdrop"
    out.mkdir(parents=True, exist_ok=True)
    scene = setup(args.samples)
    with tempfile.TemporaryDirectory(dir=out) as tmp:
        scratch = Path(tmp).resolve()
        landscape(args.root / POP / "textures")
        populate(args.root / RALLY, scratch)
        band = unwrap(scene, scratch)
    tris = sum(len(ob.data.loop_triangles) for ob in scene.objects if ob.type == "MESH")
    print("Rendered landscape:", tris, "source tris")
    spec = dict(elevationDeg=list(ELEV), sky=SKY, villageAzimuthRad=VILLAGE,
                uv="Top-left. u=fract(atan2(dir.x,-dir.z)/(2*pi)), v=(14-degrees(asin(dir.y)))/16. "
                   "Normalise dir. Repeat U, clamp V. Composite straight sRGB alpha behind fogged geometry.",
                files={})
    for level, size in (("High", 4096), ("Standard", 2048)):
        view = band if size == 4096 else band.reshape(256, 2, 2048, 2, 4).mean(axis=(1, 3))
        a = view[..., 3]
        rgb = bleed(srgb(view[..., :3]/np.maximum(a[..., None], 1.e-5)), a)
        filename = f"backdrop_{size}.webp"
        data = encode(pixels(np.dstack((rgb, a))), 88)
        (out / filename).write_bytes(data)
        spec["files"][level] = dict(file=filename, width=size, height=size//8, bytes=len(data))
        print(filename, "0 mesh tris", len(data), "bytes")
    payload = (json.dumps(spec, indent=2)+"\n").encode()
    (out / "backdrop.json").write_bytes(payload)
    print("backdrop.json 0 tris", len(payload), "bytes")


if __name__ == "__main__":
    main()
