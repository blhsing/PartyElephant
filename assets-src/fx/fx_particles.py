"""Jingle Rally, Cycles sprite stage. Render pass 3.
blender -b --factory-startup --python assets-src/fx/fx_particles.py -- OUT [puff star ...]
An optional selection patches whole runs in OUT/items_atlas.png (empty cells
on the first partial build). The sibling fx_shells.py shares this studio.
"""
import math
from functools import lru_cache
import os
import random
import re
import struct
import sys
import tempfile
import time
import zlib
from math import cos, sin, pi, tau, sqrt, exp
from pathlib import Path

import bpy
import bmesh
import numpy as np
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
BACKGROUNDS = ((44, 45, 49), (233, 241, 246), (48, 105, 167))


def options(choices, aliases=None):
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if not args:
        raise SystemExit("Expected -- OUTPUT_DIRECTORY [names...]")
    out = Path(args[0]).expanduser().resolve()
    out.mkdir(exist_ok=True, parents=True)
    names = {Path(s).stem.lower().replace("-", "_").replace(" ", "_") for s in args[1:]}
    names = {(aliases or {}).get(s, s) for s in names}
    if not names or "all" in names:
        names = set(choices)
    if names - set(choices):
        raise ValueError("Choose from " + ", ".join(choices))
    return out, names


def clip(x):
    return np.clip(x, 0., 1.)


def linear(x):
    x = np.asarray(x, np.float32) / 255
    return np.where(x < .04045, x / 12.92, ((x + .055) / 1.055) ** 2.4)


def srgb(x):
    x = clip(x)
    return np.rint(255 * np.where(x < .0031308, x * 12.92, 1.055 * x ** (1/2.4) - .055)).astype('u1')


def rgba(rgb, a):
    data = np.empty((*a.shape, 4), 'u1')
    data[..., :3] = srgb(rgb)
    data[..., 3] = np.rint(255 * clip(a)).astype('u1')
    return data


def png(path, data):
    # Explicit straight/sRGB or raw data bytes. Never put a normal map
    # or a second copy of the sparkle intensity through a view transform.
    h, w, n = data.shape
    assert n in (3, 4) and data.dtype == np.uint8
    def chunk(tag, payload):
        return struct.pack(">I", len(payload)) + tag + payload + struct.pack(">I", zlib.crc32(tag + payload))
    tmp = path.with_suffix(".part")
    with tmp.open("wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n")
        # PNG IHDR stores bit depth before colour type (RGB 2, RGBA 6).
        f.write(chunk(b'IHDR', struct.pack(">IIBBBBB", w, h, 8, 6 if n == 4 else 2, 0, 0, 0)))
        f.write(chunk(b'IDAT', zlib.compress(b''.join(b'\0' + row.tobytes() for row in data), 4)))
        f.write(chunk(b'IEND', b''))
    os.replace(tmp, path)
    print("Wrote", path, flush=True)


def read_atlas(path):
    # Lossless patch of a previous run, including hidden RGB.
    data = path.read_bytes()
    parts, k = [], 8
    while k + 12 <= len(data):
        size, tag = struct.unpack_from(">I4s", data, k)
        if tag == b'IDAT':
            parts.append(data[k+8:k+8+size])
        k += size + 12
    a = np.frombuffer(zlib.decompress(b''.join(parts)), 'u1').reshape(2048, 8193)
    if a[:, 0].any():
        raise ValueError("Partial builds need an unmodified fx_particles atlas. Run a full build.")
    return a[:, 1:].reshape(2048, 2048, 4).copy()


def preview(im, bg, width, add=False):
    rgb, a = linear(im[..., :3]), im[..., 3:4].astype('f') / 255
    out = linear(bg) + rgb if add else linear(bg) * (1-a) + rgb*a
    s = im.shape[1] // width
    if s > 1:
        out = out.reshape(len(im)//s, s, width, s, 3).mean(axis=(1, 3))
    return srgb(out)


def review(out, atlas):
    # Three panels. Each atlas row occupies two lines of four cells.
    sheet = np.empty((4096, 3840, 3), 'u1')
    for b, bg in enumerate(BACKGROUNDS):
        sheet[:, b*1280:b*1280+1280] = bg
        for i in range(64):
            y, x = i//4*256, b*1280 + i%4*320
            v, u = i//8*256, i%8*256
            im = atlas[v:v+256, u:u+256]
            for s in (256, 64):
                top = y+(256-s)//2
                sheet[top:top+s, x:x+s] = preview(im, bg, s, i//8 == 3)
                x += s
    png(out/"review_particles.png", sheet)


def reset(width, height, scale, samples, denoise=True):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    r = scene.render
    r.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = samples
    scene.cycles.seed = 1742
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.use_denoising = denoise
    if denoise:
        scene.cycles.denoiser = 'OPENIMAGEDENOISE'
    scene.cycles.max_bounces = 5
    scene.cycles.diffuse_bounces = 1
    scene.cycles.glossy_bounces = 2
    scene.cycles.transmission_bounces = 4
    scene.cycles.volume_bounces = 1
    scene.cycles.sample_clamp_indirect = 4.
    r.resolution_x, r.resolution_y, r.resolution_percentage = width, height, 100
    r.film_transparent = True
    r.image_settings.file_format = 'OPEN_EXR'
    r.image_settings.color_mode = 'RGBA'
    r.image_settings.color_depth = '32'
    cam = bpy.data.cameras.new("Long lens")
    cam.type, cam.ortho_scale = 'ORTHO', scale
    scene.camera = obj("Rostrum", cam)
    scene.camera.location = (0, 0, 12)
    scene.world = bpy.data.worlds.new("Bounce")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes.get('Background').inputs[0].default_value = (.32,.32,.32,1)
    return scene


def obj(name, data):
    ob = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def light(position, power, size, height):
    lamp = bpy.data.lights.new("Softbox", 'AREA')
    lamp.energy, lamp.shape, lamp.size, lamp.size_y = power, 'RECTANGLE', size, height
    ob = obj("Softbox", lamp)
    ob.location = position
    ob.rotation_euler = (-Vector(position)).to_track_quat('-Z','Y').to_euler()


def studio():
    light((-5, 5, 8), 850, 6, 3.2)
    light((6, 1, 3), 550, 1.2, 7)
    light((1, -5, 6), 190, 5, .75)


def render():
    with tempfile.TemporaryDirectory(prefix="rally_") as folder:
        filename = str(Path(folder)/"linear.exr")
        bpy.context.scene.render.filepath = filename
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(filename, check_existing=False)
        w, h = im.size
        a = np.empty((h,w,4), 'f')
        im.pixels.foreach_get(a.ravel())
        bpy.data.images.remove(im)
    return np.nan_to_num(a[::-1].copy())


def socket(tree, dst, value):
    if isinstance(value, bpy.types.NodeSocket):
        tree.links.new(value, dst)
    else:
        dst.default_value = value


def mathnode(tree, op, *args):
    n = tree.nodes.new("ShaderNodeMath")
    n.operation = op
    for dst, value in zip(n.inputs, args):
        socket(tree, dst, value)
    return n.outputs[0]


@lru_cache(maxsize=3)
def photo_path(kind):
    # Prefer the original photos. Also accept downsized project copies.
    raw = ROOT/".local"
    if ROOT.parent.name == "worktrees":
        raw = ROOT.parents[2]/".local"
    project = ROOT/"assets-src"/"rally"/"textures"
    roots = [raw/r for r in ("tex_items_dl","tex_dl","tex_pop_dl","tex_santa")]
    roots.extend(project/r for r in ("real","1024","512"))
    patterns = {"snow": ("snow013","snow010a","snow006","snow"),
                "paper": ("paper","cardboard"), "ice": ("ice002","ice")}
    found = []
    for rank, folder in enumerate(roots):
        if not folder.exists():
            continue
        for f in folder.rglob("*"):
            if f.suffix.lower() not in (".jpg",".png",".jpeg",".tif",".tiff",".webp"):
                continue
            name = str(f.relative_to(folder)).lower()
            if re.search("normal|rough|metal|mask|opacity|ambientocclusion|displace|height|_ao|preview|thumb|_orm", name):
                continue
            for p, word in enumerate(patterns[kind]):
                if word in name:
                    found.append((p, 0 if re.search("color|albedo|diffuse|basecol",name) else 1, rank, str(f)))
                    break
    if not found:
        raise FileNotFoundError(f"Missing CC0 {kind} photo in {roots}")
    chosen = min(found)[-1]
    print("CC0", kind, chosen, flush=True)
    return chosen


def material(name, tone=.8, metal=0., rough=.35, grain=.14, scale=48., photo=None, glass=0., uv=False):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    tree = m.node_tree
    p = tree.nodes.get('Principled BSDF')
    for key, value in (('Metallic',metal), ('Roughness',rough), ('IOR',1.32 if glass else 1.48),
                       ('Transmission Weight', glass)):
        p.inputs[key].default_value = value
    coords = tree.nodes.new("ShaderNodeTexCoord").outputs['Generated' if uv else 'Object']
    noise = tree.nodes.new("ShaderNodeTexNoise")
    socket(tree, noise.inputs['Vector'], coords)
    noise.inputs['Scale'].default_value = scale
    noise.inputs['Detail'].default_value = 3
    detail = noise.outputs['Fac']
    if photo:
        tx = tree.nodes.new("ShaderNodeTexImage")
        tx.image = bpy.data.images.load(photo_path(photo), check_existing=True)
        tx.projection = 'BOX'
        tx.projection_blend = .22
        socket(tree, tx.inputs['Vector'], coords)
        bw = tree.nodes.new('ShaderNodeRGBToBW')
        socket(tree, bw.inputs[0], tx.outputs[0])
        detail = mathnode(tree, 'MULTIPLY_ADD', detail, .24, bw.outputs[0])
    albedo = mathnode(tree,'MULTIPLY_ADD',detail, .48*tone, .73*tone)
    socket(tree, p.inputs['Base Color'], albedo)
    bump = tree.nodes.new("ShaderNodeBump")
    bump.inputs['Strength'].default_value = grain
    bump.inputs['Distance'].default_value = .047
    socket(tree, bump.inputs["Height"], detail)
    socket(tree, p.inputs['Normal'], bump.outputs[0])
    return m


class Mesh:
    def __init__(self):
        self.v, self.f = [], []

    def ring(self, points):
        start = len(self.v)
        self.v.extend(points)
        return list(range(start, len(self.v)))

    def bridge(self, a, b, closed=True):
        for j in range(0 if closed else 1, len(a)):
            self.f.append((a[j-1], a[j], b[j], b[j-1]))

    def bead(self, point, r, squash=1.):
        x,y,z = point
        a,b,c,d,e,f = self.ring([(x+r,y,z),(x,y+r,z),(x-r,y,z),(x,y-r,z),
                                  (x,y,z+r*squash),(x,y,z-r*squash)])
        for i,j in ((a,b),(b,c),(c,d),(d,a)):
            self.f.extend(((i,j,e),(i,f,j)))

    def stem(self, a, b, w, tip, depth=.55):
        dx,dy = b[0]-a[0], b[1]-a[1]
        length = max(1e-8, math.hypot(dx,dy))
        nx,ny = -dy/length, dx/length
        prev = None
        for (x,y,z), r in ((a,w),(b,tip)):
            ring = self.ring([(x+r*nx,y+r*ny,z),(x,y,z+r*depth),
                              (x-r*nx,y-r*ny,z),(x,y,z-r*depth)])
            if prev:
                self.bridge(prev,ring)
                self.f.extend([prev[::-1],ring])
            prev = ring

    def finish(self, mat, pos=(0,0,0), angles=(0,0,0), smooth=False, bevel=0, thickness=0):
        data = bpy.data.meshes.new(mat.name)
        data.from_pydata(self.v, [], self.f)
        data.materials.append(mat)
        data.update()
        if smooth:
            data.polygons.foreach_set("use_smooth", np.ones(len(data.polygons), dtype=bool))
        ob = obj(mat.name, data)
        ob.location, ob.rotation_euler = pos, angles
        if thickness:
            ob.modifiers.new("Edge", 'SOLIDIFY').thickness = thickness
        if bevel:
            b = ob.modifiers.new("Polished arris", 'BEVEL')
            b.width, b.segments = bevel, 3
        return ob


def star(i, pos, rng, mats):
    mesh, dust = Mesh(), Mesh()
    points = []
    for j in range(10):
        a = pi/2+j*pi/5
        r = .883 if j%2 == 0 else .423
        points.append((r*cos(a), r*sin(a)-.06, .046 if j%2 == 0 else 0))
    rim = mesh.ring(points)
    apex = Vector((0, -.06, .26))
    mesh.ring([tuple(apex)])
    # Rolled foil lip around the inset facets catches a narrow second
    # line of light along the silhouette, even on the shadowed points.
    def inset(s,h):
        return mesh.ring([(x*s,(y+.06)*s-.06,z*s+.26*(1-s)+h) for x,y,z in points])
    high = inset(.956,.015)
    inside = inset(.911,0)
    mesh.bridge(rim,high)
    mesh.bridge(high,inside)
    for j in range(10):
        mesh.f.append((inside[j-1], inside[j], 10))
        for _ in range(63):
            a, b = sorted((rng.random(),rng.random()))
            p = apex*a + Vector(mesh.v[inside[j-1]])*(b-a) + Vector(mesh.v[inside[j]])*(1-b)
            dust.bead(p, rng.uniform(.003, .012), .61)
    back = mesh.ring([(x,y,-.052) for x,y,z in points])
    mesh.bridge(back,rim)
    mesh.f.append(back[::-1])
    rot = (.31*sin(i*2.2), .45*cos(i*1.31), -.32+i*.099)
    mesh.finish(mats[0],pos,rot,bevel=.009)
    dust.finish(mats[1],pos,rot)


def paper(i, pos, rng, mats):
    m = Mesh()
    prev = None
    for j in range(73):
        t = j/36-1
        strip = []
        for k in range(13):
            u = k/6-1
            if i == 0:
                p = (.395*u, .678*t, .21*t*t+.16*u*t+.032*sin(4*u+2*t)+.09*abs(u-.55*t))
            elif i == 1:
                # Helical ribbon with a real reverse face on each turn.
                angle = t*5.65+.37
                p = ((.338+.034*u)*sin(angle), .633*t+.12*u+.089*cos(angle)-.12,
                     (.355+.034*u)*cos(angle)+.016*u)
            elif i == 2:
                p = (.549*u,.55*t,.124*u*t+.042*sin(4*t+u)+.016*sin(6*u+5*t))
            else:
                p = (.702*u*sqrt(1-.5*t*t), .702*t*sqrt(1-.5*u*u),
                     .169*(u*u-t*t)+.12*t*u+.06*sin(3.3*u-1.57*t))
            strip.append(p)
        row = m.ring(strip)
        if prev:
            m.bridge(prev,row,False)
        prev = row
    m.finish(mats[int(i == 2)],pos,(-.36 if i==1 else .17, -.12, (-.26,.27,.36,-.25)[i]),True,.007,.022)


def feather(i, pos, rng, mats):
    # Down at the base, paired zippered vanes above, and loose distal tips.
    plume, shaft = Mesh(), Mesh()
    bend = (.24,-.33,.115,-.19)[i]
    def axis(t):
        return Vector((bend*(t*t-.36), - .84+1.64*t, .085*sin(3.6*t)))
    for j in range(56):
        shaft.stem(axis(j/56),axis((j+1)/56),.027-.024*j/56,.027-.024*(j+1)/56)
    for sign in (-1,1):
        gaps = [rng.uniform(.29,.86) for _ in range(5)]
        for j in range(171):
            t = .102+j*.0052
            down = clip((.41-t)*4)
            width = (.341,.291,.39,.325)[i]*(1+.13*sign)
            width *= sin(pi*(t-.075)/.925)**.63 * (1.2-.51*t)
            width *= (1+rng.uniform(-.1,.086)*(.28+down))
            cut = max(exp(-((g-t)/.012)**2) for g in gaps)
            width *= 1-.45*cut
            reach = (.182+.05*cos(5*t)+rng.uniform(-.022,.025)*(.35+down))*(1-.44*cut)
            reach = min(reach,.984*(1-t))
            phase, fly = rng.uniform(0,tau), rng.uniform(-.082,.08)*down
            def path(u):
                p = axis(t+reach*(.42*u+.58*u*u))
                p.x += sign*(width*(1.36*u-.36*u*u)+fly*u*sin(5*u+phase))
                p.y += fly*.52*u*cos(6*u+phase)
                p.z += .065*u*sin(6*t)-.078*u*u+.009*sin(phase)*u
                return p
            prev = path(0)
            for k in range(1,9):
                end = path(k/8)
                w = (.0086-.0039*down)*(1-.42*cut)
                plume.stem(prev,end,w*(1-((k-1)/8)**4), w*(1-(k/8)**4)+.00025, .45)
                prev = end
    rot = (.08,-.12,(-.36,.25,-.17,.43)[i])
    plume.finish(mats[0],pos,rot,True)
    shaft.finish(mats[1],pos,rot,True)


def chunk(i, pos, rng, mats):
    m, grains = Mesh(), Mesh()
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=5, radius=1.)
    bm.verts.ensure_lookup_table()
    bm.verts.index_update()
    def surface(v):
        x,y,z = v
        r = .59+.053*sin(5*x+i)*cos(8*y+z)+.045*sin(6*y-3*z)+.028*sin(11*z+4*x)
        return Vector((x*(1+.09*sin(i*3)), y*(1-.14*cos(2*i)), z*.93))*r
    m.ring([surface(v.co)*rng.uniform(.973,1.037) for v in bm.verts])
    m.f = [tuple(v.index for v in face.verts) for face in bm.faces]
    bm.free()
    # Clusters with a few broken grains outside the packed core.
    for _ in range(166):
        v = Vector([rng.gauss(0,1) for j in range(3)]).normalized()
        p = surface(v)
        radius = rng.uniform(.022,.092)
        for k in range(17):
            q = p + Vector([rng.uniform(-1,1) for j in range(3)])*radius
            grains.bead(q, radius*rng.uniform(.17,.54))
    m.finish(mats[0],pos,smooth=True)
    grains.finish(mats[0],pos,smooth=True)


def shard(i, pos, rng, mats):
    m, cracks = Mesh(), Mesh()
    bm = bmesh.new()
    for j in range(16):
        a = j*tau/8+.19*(j//8)
        radius = rng.uniform(.63,.98)
        bm.verts.new(((.43,.63,.41,.54)[i]*radius*cos(a), .8*radius*sin(a),
                      (1 if j<8 else -1)*rng.uniform(.08,.36)))
    bm.verts.new((-.11,.843,.055))
    bm.verts.new((.12,-.794,-.018))
    bmesh.ops.convex_hull(bm,input=list(bm.verts))
    bm.verts.index_update()
    m.ring([tuple(v.co) for v in bm.verts])
    m.f = [tuple(v.index for v in f.verts) for f in bm.faces]
    bm.free()
    # Keep the inclusions in the central volume, including their tips.
    for k in range(8):
        p = Vector((rng.uniform(-.108,.108),rng.uniform(-.38,.16),rng.uniform(-.05,.051)))
        for j in range(6):
            q = p+Vector((rng.uniform(-.024,.024),.042,rng.uniform(-.009,.009)))
            cracks.stem(p,q,.004,.001)
            if rng.random() < .48:
                cracks.bead(q,rng.uniform(.005,.018))
            p = q
    rot = (.19*sin(i+1),.13,(-.41,.18,.47,-.22)[i])
    m.finish(mats[0],pos,rot,bevel=.021)
    cracks.finish(mats[1],pos,rot)


def dendrite(m, i):
    # Six sectors share a growth history. Side arms use the other two
    # hexagonal lattice directions, with alternating plates and needles.
    for j in range(6):
        theta = j*tau/6
        def at(x,y):
            return (x*cos(theta)-y*sin(theta), x*sin(theta)+y*cos(theta),0)
        m.stem(at(0,0),at(.871,0),.061,.017)
        m.stem(at(.126,0),at(.063,.109),.045,.036)
        for s in (-1,1):
            for k in range(5+i%2):
                x = .205+k*(.118-.014*(i%2))
                length = (.235+.075*cos(i*2+k*1.37))*(1-.09*k)
                w = (.035,.027,.046,.031)[i]*(1-.069*k)
                end = at(x+.5*length,s*.866*length)
                m.stem(at(x,0),end,w,.012)
                if k < 3:
                    m.stem(at(x+.28*length,s*.485*length),
                           at(x+.74*length,s*.485*length),w*.68,.006)
                if i in (1,2):
                    m.bead(end,.025)
            m.stem(at(.742,0),at(.805,.082*s),.033,.011)
        m.bead(at(.756,0),(.029,.045,.064,.035)[i])
    m.bead((0,0,0),.119,.56)


def flake(i, pos, rng, mats):
    m = Mesh()
    dendrite(m,i)
    # Distinct growth habits at 64 px. Keep these separate from the fine
    # etched bauble pattern, whose clearance is fixed by its latitude.
    for j in range(6):
        angle = j*tau/6
        def at(x,y,z):
            return (x*cos(angle)-y*sin(angle),x*sin(angle)+y*cos(angle),z)
        if i == 0:
            # A hollow hexagonal collar around the nucleus.
            m.stem(at(.254,0,.009),at(.127,.220,.009),.021,.021)
        elif i == 1:
            # Fernlike secondary needles on alternating sides.
            for sign in (-1,1):
                for k in range(9):
                    x = .278+.057*k
                    size = .176-.011*k
                    m.stem(at(x,0,.016),at(x+.5*size,sign*.866*size,.016),.012,.002)
        elif i == 2:
            # Broad facets collect at the six tips.
            plate = m.ring([at(.686+.156*cos(k*tau/6),.117*sin(k*tau/6),.01)
                            for k in range(6)])
            peak = m.ring([at(.686,0,.068)])[0]
            for k in range(6):
                m.f.append((plate[k-1],plate[k],peak))
            m.f.append(plate[::-1])
        else:
            # Forked sector ends with a gap between the two prongs.
            for sign in (-1,1):
                m.stem(at(.58,.112*sign,0),at(.785,.112*sign,.012),.028,.009)
    m.finish(mats[0],pos,(.13*sin(i),-.18*cos(i),.24*i))


def heart(i, pos, rng, mats):
    m = Mesh()
    prev = None
    for k in range(49):
        v = (k/48-.5)*pi*.999
        ring = []
        for j in range(96):
            t = -j*tau/96
            x = .795*sin(t)**3
            y = .047*(13*cos(t)-5*cos(2*t)-2*cos(3*t)-cos(4*t)+2.45)
            z = .416*sin(v)*(1-.26*exp(-35*x*x)*max(0,y)*cos(v))
            ring.append((x*cos(v), y*cos(v), z))
        row = m.ring(ring)
        if prev:
            m.bridge(prev,row)
        prev = row
    m.finish(mats[0],pos,(.24*sin(i*3),.41*cos(i*2),(.05,-.24,.22,-.12)[i]),True)


def puddle(i, pos, mat):
    # Coalescing cream droplets. Smooth unions of tapered trails have
    # round ends and form curved menisci where the streams rejoin.
    sprays = ([(.19,.59,.166),(.96,.45,.102),(1.53,.71,.064),(2.17,.42,.132),
               (2.93,.65,.11),(3.67,.438,.152),(4.16,.574,.114),(5.38,.497,.201)],
              [(.53,.649,.084),(1.37,.389,.106),(2.16,.615,.183),(2.68,.574,.103),
               (3.45,.485,.196),(4.31,.478,.153),(4.85,.708,.079),(5.37,.458,.09)])[i]
    # Trace the outermost contour on each ray. Blend towards a smooth
    # crown at the centre so there is no crease radiating from the pole.
    a = np.linspace(0,tau,320,endpoint=False)
    r = np.linspace(.24,.92,256)[:,None]
    x,y = r*np.cos(a),r*np.sin(a)
    field = np.hypot(x*(.93+.14*i),y*1.04)-.414
    for angle,length,radius in sprays:
        dx,dy = length*cos(angle),length*sin(angle)
        t = clip((x*dx+y*dy)/(length*length))
        dist = np.hypot(x-dx*t,y-dy*t)-(.231*(1-t)**2+radius*t)
        field = np.minimum(field,dist)-.031*clip(1-np.abs(field-dist)/.124)**2
    edge = np.max(np.where(field<0,r,0),axis=0)
    for _ in range(4):
        edge = (np.roll(edge,-1)+2*edge+np.roll(edge,1))*.25
    m = Mesh()
    prev = None
    for v in np.linspace(-pi/2+.001,pi/2-.001,57):
        q = cos(v)
        radius = q*(.325+(edge-.325)*q**1.8)
        z = .138*sin(v)+.052*np.exp(-((v-.43)/.334)**2)
        z = z+.046*sin(v)*(1-q*q)+.017*q*q*np.sin(3*a+v)
        row = m.ring(list(zip(radius*np.cos(a),radius*np.sin(a),z)))
        if prev:
            m.bridge(prev,row)
        else:
            m.f.append(row[::-1])
        prev = row
    m.f.append(prev)
    m.finish(mat,pos,smooth=True)
    beads = ([(.82,.22,.045),(.701,.29,.024),(-.24,.78,.034),(-.84,.094,.039),
              (-.49,-.61,.062),(-.41,-.716,.021),(.49,-.646,.044)],
             [(.66,.57,.05),(.54,.65,.023),(-.48,.71,.036),(-.812,-.312,.063),
              (.27,-.788,.031),(.764,-.233,.054)])[i]
    for x,y,radius in beads:
        bpy.ops.mesh.primitive_uv_sphere_add(segments=24,ring_count=12,radius=radius,
            location=Vector(pos)+Vector((x,y,0)))
        ob = bpy.context.object
        ob.scale = (1,.91,.67)
        ob.data.materials.append(mat)
        for f in ob.data.polygons:
            f.use_smooth = True


def liquid(i, pos, rng, mats, drop=False):
    if not drop:
        puddle(i,pos,mats[0])
        return
    m = Mesh()
    prev = None
    for k in range(49):
        v = (k/48-.5)*pi*.999
        ring = []
        for j in range(144):
            a = j*tau/144
            # The wide leading cap is at +Y, the pinched tail at -Y.
            t = sin(v)
            r = (.416+.057*i)*cos(v)*(.84+.59*t-.115*i*t*t)
            p = (r*cos(a)+.098*i*t*t,.814*t,-r*sin(a))
            ring.append(p)
        row = m.ring(ring)
        if prev:
            m.bridge(prev,row)
        prev = row
    m.f.extend([list(range(143,-1,-1)),prev])
    m.finish(mats[0],pos,smooth=True)


def solid_materials(name):
    if name == 'star':
        return [material('Stamped silver',.98,.78,.245,.11,91),material('Spangles',1,.91,.135)]
    if name == 'confetti':
        return [material('Cotton rag',.685,0,.55,.57,64,'paper'),
                material('Foil laminate',.97,.72,.23,.085,54,'paper')]
    if name == 'feather':
        return [material('Barbules',.864,.06,.46,.114,85),material('Quill',.97,.08,.26)]
    if name == 'dot':
        return [material('Packed snow',.84,.03,.545,.52,63,'snow')]
    if name == 'shard':
        return [material('Lake ice',.994,.032,.085,.034,14,'ice',.912),material('Air',.94,.22,.19)]
    if name == 'flake':
        return [material('Rime',1,.19,.244,.07,83,'ice',.16)]
    if name == 'heart':
        return [material('Pearl lacquer',.84,.255,.176,.026,44)]
    milk = material('Eggnog',.68,.012,.137,.009,19)
    p = milk.node_tree.nodes.get('Principled BSDF')
    p.inputs['Coat Weight'].default_value = .52
    p.inputs['Coat Roughness'].default_value = .102
    return [milk]


def sprites(raw):
    # Work in scene linear. Keep modelling in the midtones and compress
    # the softboxes into the top stop. White hidden RGB protects mip edges.
    a = clip(raw[...,3])
    lum = raw[...,:3].mean(axis=2)/np.maximum(a,.00001)
    col = np.where(a < .003, .88, 1-np.exp(-np.maximum(lum,0)*1.58))
    return rgba(col[...,None], a)


def reflection_cards(ice):
    # Softbox strips reflected through the rear facets. These are actual
    # luminous planes visible only to reflection and transmission rays.
    m = bpy.data.materials.new("Strip reflections")
    m.use_nodes = True
    tree = m.node_tree
    e = tree.nodes.new("ShaderNodeEmission")
    if ice:
        # Broad, graduated daylight across the rear faces. Narrow front
        # softboxes can still throw pin-white highlights along the chips.
        coords = tree.nodes.new('ShaderNodeTexCoord').outputs['Object']
        axes = tree.nodes.new('ShaderNodeSeparateXYZ')
        socket(tree,axes.inputs[0],coords)
        sweep = mathnode(tree,'MULTIPLY_ADD',axes.outputs['Y'],1.71,axes.outputs['X'])
        gradient = mathnode(tree,'SINE',sweep)
        socket(tree,e.inputs['Strength'],mathnode(tree,'MULTIPLY_ADD',gradient,.568,.878))
    else:
        e.inputs['Strength'].default_value = 3.4
    socket(tree,tree.nodes.get("Material Output").inputs[0],e.outputs[0])
    cards = Mesh()
    for j in range(-9,10):
        x = j*1.71
        half = (.104,.303,.48)[j%3]
        cards.f.append(cards.ring([(x-half-4,-9,-3),(x+half-4,-9,-3),
                                   (x+half+4,9,-3),(x-half+4,9,-3)]))
    ob = cards.finish(m)
    ob.visible_camera = False
    ob.visible_diffuse = False
    ob.visible_shadow = False


def item_lighting(name):
    if name in ('heart','feather'):
        studio()
        return
    bg = bpy.context.scene.world.node_tree.nodes.get('Background')
    bg.inputs['Strength'].default_value = .26 if name in ('shard','star') else .46
    light((-5,5,5),560,4.4,2.25)
    light((5,1,2.5),468,.73,5.45)
    light((1,-5,4),108,4,.47)
    if name in ('drop','splat'):
        light((-2,1,6),216,1.34,.75)
    if name in ('shard','flake'):
        reflection_cards(name == 'shard')
        light((-2,1,-4),312,.66,4.5)
    if name == 'confetti':
        light((1,-1,-4),145,2,3)


def solid_run(name, count):
    funcs = dict(star=star, confetti=paper, feather=feather, dot=chunk,
                 shard=shard, flake=flake, heart=heart, splat=liquid)
    # Four cells share a lighting setup, with the centre of each cell at
    # the exact centre of its two-unit square on the film.
    n = min(count,4)
    result = []
    for start in range(0,count,n):
        reset(1024,256*n,4,24 if name=='shard' else 10, name not in ('feather','flake','star','dot'))
        item_lighting(name)
        mats = solid_materials(name)
        for j in range(n):
            pos = (2*(j%2)-1, n/2-1-2*(j//2),0)
            args = (start+j,pos,random.Random(7441+start+j),mats)
            if name == 'drop':
                liquid(*args,drop=True)
            else:
                funcs[name](*args)
        sheet = sprites(reduce_film(render()))
        if name == 'shard':
            # Leave some paint/background visible through the middling
            # facets while protecting both dark cracks and hot reflections.
            contrast = np.abs(sheet[...,0].astype('f')/255-.61)
            sheet[...,3] = np.rint(sheet[...,3]*(.52+.48*clip(contrast/.37))).astype('u1')
        for j in range(n):
            x,y = j%2*256,j//2*256
            result.append(sheet[y:y+256,x:x+256])
    return result


def field(shape, frequency, seed):
    # Smooth value noise on a regular 3-D lattice, reproducible across frames.
    g = np.random.default_rng(seed)
    a = g.standard_normal((frequency+1,)*3).astype('f')
    for axis, count in enumerate(shape):
        u = np.linspace(0,frequency-.001,count,dtype='f')
        j = u.astype('i')
        f = (u-j).astype('f')
        f = (f*f*(3-2*f)).reshape(tuple(count if i==axis else 1 for i in range(3)))
        a = np.take(a,j,axis=axis)*(1-f)+np.take(a,j+1,axis=axis)*f
    return a


@lru_cache(maxsize=3)
def turbulence(shape, seed):
    return sum(field(shape,f,seed+f)*w for f,w in ((5,.58),(11,.30),(23,.17),(47,.11),(78,.07)))


def advect(sh, seed, rise):
    # Sample a moving window without wrapping unrelated noise into the plume.
    depth,h,w = sh
    a = turbulence((depth,h+32,w),seed)
    start = 32-rise
    k = int(start)
    if start == k:
        return a[:,k:k+h]
    return a[:,k:k+h]*(k+1-start)+a[:,k+1:k+h+1]*(start-k)


def roll(x,y,cx,cy,radius,turn):
    dx,dy = x-cx,y-cy
    angle = turn*np.exp(-(dx*dx+dy*dy)/(radius*radius))
    c,s = np.cos(angle),np.sin(angle)
    return cx+c*dx-s*dy,cy+s*dx+c*dy


def density(name, frame):
    # Z slices stay at 64 for the Cycles volume lookup. The transverse
    # resolution carries the spun sheets and the frayed leading edge.
    sh = (64,192,192)
    z,y,x = np.ogrid[-.59:.59:64j,-.995:.995:192j,-.995:.995:192j]
    x,y,z = x.astype('f'), y.astype('f'), z.astype('f')
    t = frame if name.endswith("ring") else frame/7
    rise = (28 if name == "smoke" else 9)*t
    n,m,d = (advect(sh,seed,rise*f) for seed,f in ((1201,1),(2173,.74),(3121,.53)))
    if name == "puff":
        # A single expanding mass. Fold the front back into the cloud,
        # then let the shear stretch it into torn, translucent sheets.
        s = .59+.41*(1-(1-t)**2)
        u = (x-.053*t)/s
        v = (y+.064-.135*t)/s
        u,v = roll(u,v,-.32,.18,.343,1.1+1.74*t)
        u,v = roll(u,v,.345,.086,.30,-1.34-1.62*t)
        u = u+(.104+.086*t)*n
        v = v+(.093+.09*t)*m
        w = z+.098*d
        q = (u/.52)**2+(v/.416)**2+(w/.362)**2
        # Unequal lobes are joined by a soft minimum. No necklace of
        # contracting spheres appears when the core disperses.
        for bx,by,bz,r in ((-.33,.12,.04,.32),(.09,.31,-.08,.25),
                           (.34,-.055,.11,.29),(-.164,-.246,-.08,.27)):
            lobe = ((u-bx)**2+(v-by)**2+(w-bz)**2)/r**2
            q = np.minimum(q,lobe)-.19*clip(1-np.abs(q-lobe)/.76)**2
        mass = np.exp(-1.56*np.maximum(q,0)**1.31)
        veil = np.exp(-.85*q)*np.exp(-((w+.132*n-.13*m)/.145)**2)
        breaks = clip(.84+.74*d-.34*m+.21*n-.56*t)
        rho = (mass*(1-.64*t)+veil*(.24+.83*t))*(.071+breaks**1.6)
        rho *= 12.4*(1-t)**1.34+1.18
    elif name == "smoke":
        # A rising stem entrains air on one side, then separates into
        # two fading plumes. Offset the curls in depth so they don't
        # project to a single, persistent spiral on the billboard.
        v = y+.133-.297*t
        u = (x+.065-.139*t-.235*v)/(.86+.37*t)
        u,v = roll(u,v,-.245+.17*z,.214,.208,1.49+.81*t)
        u,v = roll(u,v,.212,.045+.23*z,.194,-1.02-1.19*t)
        u,v = roll(u,v,-.098,-.23,.167,.93+.45*t)
        u = u+(.086+.097*t)*n+.055*d
        v = v+(.075+.061*t)*m
        w = z+.14*d+.063*n
        left = np.exp(-(((u+.126+.079*t)/.268)**2+((v-.202)/.316)**2+((w+.051)/.218)**2))
        right = np.exp(-(((u-.18)/.215)**2+((v-.116+.117*t)/.24)**2+((w-.072)/.191)**2))
        width = .052+.181*clip((v+.564)*1.33)
        stem = np.exp(-((u/width)**2+((v+.201)/.409)**2+(w/.196)**2))
        veil = np.exp(-((u+.112-.19*m)/.109)**2-(v/.47)**2-((w-.089)/.21)**2)
        breaks = clip(.671+.47*n-.38*m+.52*d-.39*t)
        rho = (.87*left+.72*right+stem*(.89-.56*t)+.51*veil)
        rho *= (.068+breaks**1.44)*(7.46*(1-t)**1.32+.87)
    else:
        ground = name == 'ground_ring'
        r = np.hypot(x,y)
        edge = r-(.568 if ground else .616)-.119*t
        if ground:
            # Turbulent wakes with a few longer jets of loose powder.
            a = np.arctan2(y,x)
            jets = np.zeros_like(r)
            rng = random.Random(580)
            for _ in range(16):
                widening = rng.uniform(.052,.183)
                jets += rng.uniform(.035,.146)*np.exp((np.cos(a-rng.random()*tau)-1)/widening**2)
            u = edge-.21*jets+.043*n+.026*m
            core = np.exp(-(u/(.051+.036*t))**2-((z+.057*d)/.127)**2)
            drift = np.exp(-((u-.43*jets+.045*m)/(.077+.39*jets))**2-(z/.155)**2)
            rho = (core+.57*drift)*(.12+clip(.49+.75*d-.48*m)**1.4)*(14-6*t)
        else:
            u = edge+.012*n
            front = np.exp(-(u/(.016+.012*t))**2-(z/.102)**2)
            wake = np.exp(-((u+.043+.033*m)/(.063+.035*t))**2-(z/.138)**2)
            rho = (front*13+wake*5.8*clip(.57+.69*d-.23*m))*(1-.55*t)
    fade = clip((.95-np.hypot(x,y))/.12)*clip((.57-np.abs(z))/.101)
    return (fade*rho).astype('f')


def volume_material(rho):
    # Texture atlas of 64 density slices, linearly interpolated along Z
    # in Cycles. This avoids external VDB libraries and simulation caches.
    depth,h,w = rho.shape
    tiles = rho.reshape(8,8,h,w).transpose(0,2,1,3).reshape(h*8,w*8)
    data = np.ones((h*8,w*8,4),'f')
    data[...,:3] = tiles[...,None]
    image = bpy.data.images.new("Extinction",width=w*8,height=h*8,float_buffer=True,alpha=True)
    image.colorspace_settings.name = 'Non-Color'
    image.pixels.foreach_set(data.ravel())
    image.update()
    mat = bpy.data.materials.new("Powder in air")
    mat.use_nodes = True
    if hasattr(getattr(mat,"cycles",None),'volume_step_rate'):
        mat.cycles.volume_step_rate = .22
    tree = mat.node_tree
    tree.nodes.clear()
    def calc(op,*args):
        return mathnode(tree,op,*args)
    sep = tree.nodes.new('ShaderNodeSeparateXYZ')
    socket(tree,sep.inputs[0],tree.nodes.new('ShaderNodeTexCoord').outputs['Generated'])
    x,y,z = sep.outputs[0],sep.outputs[1],sep.outputs[2]
    z = calc('MULTIPLY',z,depth-1)
    j = calc('FLOOR',z)
    def sample(k):
        ix = calc('MODULO',k,8)
        iy = calc('FLOOR',calc('DIVIDE',k,8))
        uv = tree.nodes.new('ShaderNodeCombineXYZ')
        for axis, coord, off, size in ((0,x,ix,w),(1,y,iy,h)):
            fract = calc('MULTIPLY_ADD',coord,(size-1)/size,.5/size)
            socket(tree,uv.inputs[axis],calc('DIVIDE',calc('ADD',off,fract),8))
        tex = tree.nodes.new('ShaderNodeTexImage')
        tex.image = image
        tex.interpolation = 'Linear'
        socket(tree,tex.inputs[0],uv.outputs[0])
        return tex.outputs[0]
    a,b = sample(j),sample(calc('ADD',j,1))
    rho_socket = calc('MULTIPLY_ADD',calc('SUBTRACT',b,a),calc('FRACT',z),a)
    volume = tree.nodes.new('ShaderNodeVolumeScatter')
    volume.inputs['Color'].default_value = (.985,.985,.985,1)
    volume.inputs['Anisotropy'].default_value = .145
    socket(tree,volume.inputs['Density'],rho_socket)
    socket(tree,tree.nodes.new('ShaderNodeOutputMaterial').inputs['Volume'],volume.outputs[0])
    return mat


def reduce_film(a):
    h,w,c = a.shape
    return a.reshape(h//2,2,w//2,2,c).mean(axis=(1,3))


def spindrift(name,t):
    # Project grains through the same lens. Launch directions, size and
    # drag belong to the individual crystal and persist across frames.
    reset(512,512,2,4,False)
    studio()
    rng = random.Random(2485)
    grains = Mesh()
    ground = name == "ground_ring"
    puff = name == "puff"
    for j in range(52 if puff else 93):
        theta = rng.random()*tau
        radius = rng.uniform(.19,.49) if puff else (.573 if ground else .618)
        speed = rng.uniform(.12,.419) if puff else .119
        radius += speed*(1-(1-t)**1.64)
        spread = .066 if puff else (.052 if ground else .013)
        radius += rng.gauss(0,spread*.8)
        for _ in range(rng.randint(4,14)):
            a = theta+rng.gauss(0,.042)
            r = radius+rng.gauss(0,spread*(1+.42*t))
            x,y = r*cos(a),r*sin(a)
            if puff:
                x += .053*t
                y = y*.886-.033+.19*t-.25*t*t
            sz = (.0023+.011*rng.random()**4)*(.68 if name=="ring" else 1)
            h = rng.uniform(.39,1.2)
            if x*x+y*y < .925**2:
                grains.bead((x,y,0),sz,h)
    grains.finish(material("Powder grains",.99,.15,.327,.14))
    return reduce_film(render())


def volume_run(name,count):
    result = []
    for frame in range(count):
        reset(512,512,2,12)
        light((-3,4,2),640,2.4,2)
        light((2,1,-3),280,3,2)
        rho = density(name,frame)
        bpy.ops.mesh.primitive_cube_add(size=2)
        box = bpy.context.object
        box.scale.z = .6
        box.data.materials.append(volume_material(rho))
        film = reduce_film(render())
        # Direct transmittance integration along this orthographic camera's
        # rays removes Monte Carlo noise in faint alpha without blurring wisps.
        tau_z = rho.sum(axis=0)[::-1]*1.2/64
        axis = (np.arange(rho.shape[1])+.5)*256/rho.shape[1]-.5
        tau_z = np.array([np.interp(np.arange(256),axis,r) for r in tau_z])
        tau_z = np.array([np.interp(np.arange(256),axis,r) for r in tau_z.T]).T
        a = -np.expm1(-tau_z)
        energy = film[...,:3].mean(axis=2)/np.maximum(.06,film[...,3])
        mid = np.median(energy[a>a.max()*.43])
        # Retain directional self-shadow on the snow background. Airy
        # edges keep their brightness even at low optical depth.
        lum = .116+.87*(1-np.exp(-.93*np.maximum(energy,0)/max(.03,mid)))
        lum = .71+(lum-.71)*clip(a/.122)
        if name.endswith("ring"):
            lum = .26+.74*lum
            a *= 1-.30*frame
        if name != "smoke":
            t = frame/(count-1)
            dust = spindrift(name,t)
            mix = (.92-.79*t) if name=="puff" else (.86-.34*t)
            ga = clip(dust[...,3])*mix
            gl = 1-np.exp(-2.04*np.maximum(0,dust[...,0])/np.maximum(.01,dust[...,3]))
            total = ga+(1-ga)*a
            lum = np.where(total>.001,(gl*ga+lum*a*(1-ga))/np.maximum(total,.001),.81)
            a = total
        result.append(rgba(lum[...,None],a))
    return result


def lens_glow(scene):
    # Render on black so the compositor retains energy outside the pin.
    scene.render.film_transparent = False
    scene.world.node_tree.nodes.get('Background').inputs['Strength'].default_value = 0
    scene.render.use_compositing = True
    if hasattr(scene, "compositing_node_group"):
        tree = bpy.data.node_groups.new("Diffusion", "CompositorNodeTree")
        scene.compositing_node_group = tree
        tree.interface.new_socket(name="Image", in_out="OUTPUT", socket_type="NodeSocketColor")
        output = tree.nodes.new("NodeGroupOutput")
    else:
        scene.use_nodes = True
        tree = scene.node_tree
        tree.nodes.clear()
        output = tree.nodes.new("CompositorNodeComposite")
    source = tree.nodes.new("CompositorNodeRLayers")
    glow = tree.nodes.new("CompositorNodeGlare")
    if hasattr(glow, "glare_type"):
        glow.glare_type = 'FOG_GLOW'
    else:
        mode = glow.inputs.get("Type") or glow.inputs.get("Glare Type")
        if mode is not None:
            for setting in ("Fog Glow", "FOG_GLOW"):
                try:
                    mode.default_value = setting
                    break
                except (ValueError, TypeError):
                    continue
    socket(tree, glow.inputs["Image"], source.outputs["Image"])
    socket(tree, output.inputs["Image"], glow.outputs["Image"])


def sparkle_run():
    # One HDR Cycles pin light. Convolve in linear light with a rotating
    # six-bladed iris response. Keep the fine rays separate from the bloom.
    lens_glow(reset(256,256,2,8,False))
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=3,radius=.021)
    m = bpy.data.materials.new("Arc")
    m.use_nodes = True
    tree = m.node_tree
    e = tree.nodes.new("ShaderNodeEmission")
    e.inputs['Strength'].default_value = 30
    socket(tree,tree.nodes.get('Material Output').inputs['Surface'],e.outputs[0])
    bpy.context.object.data.materials.append(m)
    core = render()[...,0].astype('d')
    core /= max(1.e-9,core.sum())
    source = np.fft.fft2(core)
    y,x = np.mgrid[-128:128,-128:128]
    r = np.hypot(x,y)
    for i,s in enumerate((.29,.57,.84,1.,.93,.79,.66,.52)):
        light_level = (.66,.85,1.,1.,.91,.52,.19,.048)[i]
        psf = 3.1*np.exp(-(r/(9*s))**2)+.43*np.exp(-r/(27*s))
        for k in range(3):
            theta = .18+.048*i+k*pi/3
            u,v = abs(x*cos(theta)+y*sin(theta)), abs(x*sin(theta)-y*cos(theta))
            psf += (2.3 if k==1 else 1.48)*np.exp(-u/(36*s)) / (1+(v/(1.03+1.18*s+.012*u))**2)
        glow = np.fft.ifft2(source*np.fft.fft2(np.fft.ifftshift(psf))).real
        falloff = clip((119*s-r)/(61*s))
        lum = clip(glow*light_level*falloff*falloff*(3-2*falloff))
        yield rgba(lum[...,None],lum)


RUNS = dict(puff=(0,8),smoke=(8,8),star=(16,8),sparkle=(24,8),
            confetti=(32,4),feather=(36,4),dot=(40,4),shard=(44,4),
            flake=(48,4),heart=(52,4),ring=(56,2),ground_ring=(58,2),
            drop=(60,2),splat=(62,2))


def main():
    out,names = options(RUNS,{"items_atlas":"all","groundring":"ground_ring"})
    for photo,uses in (("snow",{"dot"}),("paper",{"confetti"}),("ice",{"flake","shard"})):
        if names & uses:
            photo_path(photo)
    path = out/"items_atlas.png"
    atlas = read_atlas(path) if path.exists() and len(names)<len(RUNS) else np.zeros((2048,2048,4),'u1')
    start = time.perf_counter()
    for name,(offset,count) in RUNS.items():
        if name not in names:
            continue
        if name in ("smoke","puff","ring","ground_ring"):
            frames = volume_run(name,count)
        elif name=="sparkle":
            frames = sparkle_run()
        else:
            frames = solid_run(name,count)
        for i,img in enumerate(frames,offset):
            y,x = i//8*256,i%8*256
            if img[...,3].max() < 3:
                raise RuntimeError(f"Empty render at {name} {i-offset}")
            atlas[y:y+256,x:x+256] = img
        print(f"{name}: elapsed {time.perf_counter()-start:.1f}s",flush=True)
    png(path,atlas)
    review(out,atlas)


if __name__ == "__main__":
    main()
