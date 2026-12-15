"""Jingle Rally boost flipbooks. Run in Blender 5.2 with factory settings.

blender -b --factory-startup --python assets-src/fx/fx_boost.py -- OUT [boost_fx speedlines review_boost]

Names accept .png too. Review alone reuses the two PNGs if present. All source
art is Cycles geometry. Only optical filtering, encoding and proofing operate
on pixels. Coordinates below are in texels with +Y along the jet.
"""
import math
import random
import struct
import sys
import tempfile
import time
import zlib
from math import cos, sin, pi, tau, sqrt
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from fx_particles import studio

# Core, shoulder, falloff in sRGB, then intensity. Sample in linear light.
PALETTES = {
    "strip":     ("F7FFDA", "91FF49", "00AD73", .88),
    "ring":      ("F1FFFF", "45F3FF", "4761FF", .89),
    "pad":       ("FFFAFF", "C999FF", "7433FF", .94),
    "drift1":    ("E5F8FF", "49AAFF", "1645D9", .74),
    "drift2":    ("FFFFDE", "FFD238", "FF740E", .85),
    "drift3":    ("FFF2CB", "FF5035", "CD073F", .97),
    "cocoa":     ("FFF5D6", "FFAB56", "B84423", .85),
    "sugar":     ("FFF4FC", "FF79CE", "AE24DD", .90),
    "slingshot": ("F5FFFE", "63FFD3", "008CAB", .82),
    "generic":   ("FFFFFF", "B3DEFF", "607FCA", .76),
}
TILE = 256
SEED = 17023


def png(path, pixels):
    """Stream straight uint8 scanlines, top first, without a second proof buffer."""
    h, w, channels = pixels.shape
    assert pixels.dtype == np.uint8 and channels in (3, 4)
    with path.open("wb") as f:
        def chunk(tag, data):
            f.write(struct.pack(">I", len(data)))
            f.write(tag)
            f.write(data)
            f.write(struct.pack(">I", zlib.crc32(tag + data)))

        f.write(b"\x89PNG\r\n\x1a\n")
        chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6 if channels == 4 else 2, 0, 0, 0))
        enc = zlib.compressobj(5)
        for row in pixels:
            # Sub filter for the large areas of constant background.
            delta = row.copy()
            delta[1:] -= row[:-1]
            data = enc.compress(b"\x01" + delta.tobytes())
            if data:
                chunk(b"IDAT", data)
        chunk(b"IDAT", enc.flush())
        chunk(b"IEND", b"")
    print("Wrote", path, w, h, flush=True)


def read_pixels(path, width, height, raw=False):
    im = bpy.data.images.load(str(path), check_existing=False)
    try:
        if raw:
            im.colorspace_settings.name = "Non-Color"
            im.alpha_mode = 'CHANNEL_PACKED'
        if tuple(im.size) != (width, height):
            raise ValueError("Unexpected dimensions for " + str(path))
        data = np.empty(width * height * 4, dtype=np.float32)
        im.pixels.foreach_get(data)
        return data.reshape(height, width, 4)[::-1]
    finally:
        bpy.data.images.remove(im)


def light_material(turbulent):
    # The transparent lobe passes the light of all deeper layers. On black
    # film this gives a linear optical sum, independent of ribbon ordering.
    mat = bpy.data.materials.new("Advect" if turbulent else "Light")
    mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    nodes.clear()
    new = nodes.new

    def attr(name, socket):
        a = new("ShaderNodeAttribute")
        a.attribute_name = name
        return a.outputs[socket]

    def math_node(op, x, y):
        n = new("ShaderNodeMath")
        n.operation = op
        links.new(x, n.inputs[0])
        if isinstance(y, float):
            n.inputs[1].default_value = y
        else:
            links.new(y, n.inputs[1])
        return n.outputs[0]

    energy = attr("energy", "Fac")
    if turbulent:
        noise = new("ShaderNodeTexNoise")
        noise.noise_dimensions = '3D'
        for name, value in (("Scale", 1.), ("Detail", 4.), ("Roughness", .58), ("Distortion", .38)):
            noise.inputs[name].default_value = value
        links.new(attr("advection", "Vector"), noise.inputs["Vector"])
        # High contrast rolling pockets of hot gas, with a soft floor.
        n = math_node('SUBTRACT', noise.outputs['Fac'], .475)
        n = math_node('ADD', math_node('MULTIPLY', n, 5.6), .88)
        energy = math_node('MULTIPLY', energy, math_node('MAXIMUM', n, .06))
    emit = new("ShaderNodeEmission")
    links.new(energy, emit.inputs['Strength'])
    add = new("ShaderNodeAddShader")
    links.new(emit.outputs[0], add.inputs[0])
    links.new(new("ShaderNodeBsdfTransparent").outputs[0], add.inputs[1])
    links.new(add.outputs[0], new("ShaderNodeOutputMaterial").inputs["Surface"])
    return mat


class Plate:
    """A single mesh per render. Sweep a luminous profile along a spine."""
    def __init__(self):
        self.verts, self.faces, self.power, self.coord, self.material = [], [], [], [], []
        self.offset = 0
        self.layer = 0

    def sweep(self, sections, flow=None, sharp=2):
        # Each section gives the centre, vector to one edge, and peak light.
        # Close knots at the spine preserve fine highlights after downsampling.
        knots = (-1., -.72, -.44, -.22, 0., .22, .44, .72, 1.)
        profile = [(1. - u*u)**sharp for u in knots]
        count = len(knots)
        z = self.layer * .037
        self.layer += 1
        for i, (x, y, dx, dy, power) in enumerate(sections):
            start = len(self.verts)
            for j, u in enumerate(knots):
                px, py = x + dx*u, y + dy*u
                self.verts.append((self.offset + px, py, z))
                self.power.append(max(0., power) * profile[j])
                if flow:
                    sx, sy, travel, phase = flow
                    self.coord.append((px/sx, (py-travel)/sy, phase))
                else:
                    self.coord.append((0., 0., 0.))
                if i and j:
                    k = start + j
                    self.faces.append((k-count-1, k-count, k, k-1))
                    self.material.append(int(flow is not None))

    def ray(self, x, y, ex, ey, width, power, *, bend=0., peak=.5, flow=None, steps=12):
        vx, vy = ex-x, ey-y
        size = math.hypot(vx, vy)
        if size < .01 or power < .001:
            return
        nx, ny = -vy/size, vx/size
        def rows():
            for i in range(steps+1):
                t = i / steps
                p = (t/peak if t < peak else (1.-t)/(1.-peak))
                shape = max(0., sin(p*pi*.5))
                r = width * (.045 + .955*sqrt(shape))
                d = bend*4*t*(1-t)
                yield (x+vx*t+nx*d, y+vy*t+ny*d, nx*r, ny*r, power*shape**.85)
        self.sweep(rows(), flow)

    def puff(self, x, y, rx, ry, power, flow=None, angle=0.):
        # Soft ellipsoid, with optional 3D noise in a travelling coordinate frame.
        c, s = cos(angle), sin(angle)
        def rows():
            for i in range(17):
                u = i/8.-1.
                r = rx*sqrt(max(.0001, 1-u*u))
                yield x-s*ry*u, y+c*ry*u, c*r, s*r, power*(1-u*u)**2
        self.sweep(rows(), flow)

    def mesh(self, materials):
        mesh = bpy.data.meshes.new("Radiance")
        mesh.from_pydata(self.verts, [], self.faces)
        for mat in materials:
            mesh.materials.append(mat)
        mesh.polygons.foreach_set("material_index", np.asarray(self.material, dtype=np.int32))
        a = mesh.attributes.new("energy", 'FLOAT', 'POINT')
        a.data.foreach_set("value", np.asarray(self.power, dtype=np.float32))
        a = mesh.attributes.new("advection", 'FLOAT_VECTOR', 'POINT')
        a.data.foreach_set("vector", np.asarray(self.coord, dtype=np.float32).ravel())
        mesh.update()
        return mesh


class Camera:
    def __init__(self, tmp):
        studio()
        sc = self.sc = bpy.context.scene
        for obj in sc.objects:
            obj.hide_render = True
        # World.color alone leaves the default node background at 0.05.
        # Its radiance would be encoded as opacity on every empty texel.
        world = bpy.data.worlds.new("Black stage")
        world.color = (0., 0., 0.)
        world.use_nodes = True
        tree = world.node_tree
        tree.nodes.clear()
        background = tree.nodes.new("ShaderNodeBackground")
        background.inputs["Color"].default_value = (0., 0., 0., 1.)
        background.inputs["Strength"].default_value = 0.
        output = tree.nodes.new("ShaderNodeOutputWorld")
        tree.links.new(background.outputs["Background"], output.inputs["Surface"])
        sc.world = world
        cam = bpy.data.cameras.new("Orthographic plate")
        cam.type = 'ORTHO'
        cam.sensor_fit = 'HORIZONTAL'
        cam.clip_end = 2000
        plate_camera = bpy.data.objects.new("Plate camera", cam)
        sc.collection.objects.link(plate_camera)
        sc.camera = plate_camera
        r = sc.render
        r.engine = 'CYCLES'
        r.film_transparent = False
        for option in ("use_compositing", "use_sequencer", "use_stamp", "use_motion_blur"):
            if hasattr(r, option):
                setattr(r, option, False)
        r.use_border = False
        r.resolution_percentage = 100
        r.pixel_aspect_x = r.pixel_aspect_y = 1
        r.image_settings.file_format = 'OPEN_EXR'
        r.image_settings.color_mode = 'RGBA'
        r.image_settings.color_depth = '16'
        r.filepath = str(Path(tmp) / "radiance.exr")
        cy = sc.cycles
        cy.device = 'CPU'
        cy.seed = SEED
        cy.use_animated_seed = False
        cy.use_denoising = False
        cy.use_adaptive_sampling = False
        cy.max_bounces = 2
        cy.transparent_max_bounces = 96
        cy.sample_clamp_direct = 0.
        self.materials = [light_material(False), light_material(True)]

    def expose(self, plate, width, height, samples=6, scale=1):
        sc = self.sc
        sc.camera.location = (width/2, height/2, 600)
        sc.camera.data.ortho_scale = width
        sc.cycles.samples = samples
        w, h = width*scale, height*scale
        sc.render.resolution_x, sc.render.resolution_y = w, h
        mesh = plate.mesh(self.materials)
        obj = bpy.data.objects.new("Boost", mesh)
        sc.collection.objects.link(obj)
        try:
            bpy.ops.render.render(write_still=True)
            rgb = read_pixels(sc.render.filepath, w, h)
            light = np.maximum(rgb[..., 0], 0.)
            if not np.isfinite(light).all() or light.max() < .01:
                raise RuntimeError("Empty or invalid Cycles plate")
            # The upper left is empty in every plate, including the polar strip.
            # Check the EXR before glare so world light cannot become a veil.
            if light[:4, :4].max() > 1.e-6:
                raise RuntimeError("Non-black Cycles background before glare")
            return light.reshape(height, scale, width, scale).mean(axis=(1, 3))
        finally:
            bpy.data.objects.remove(obj, do_unlink=True)
            bpy.data.meshes.remove(mesh)


def flame(p, frame):
    # Frames 3..10 form an exact eight-step cycle. The travelling noise's
    # phase follows a circle as well, so the join has no reset frame.
    length = (60, 129, 190, 222, 230, 223, 218, 226, 232, 224, 218,
              213, 190, 171, 145, 109)[frame]
    a = (frame-3)*tau/8
    end = max(0., (frame-10)/5.)
    lift = end**2 * 126
    gain = (1.-.82*end**2)
    widen = (.52, .78, .93)[frame] if frame < 3 else 1.+end*.5
    base = 5 + lift

    def centre(t):
        return t**1.3 * (10*sin(8*t-a) + 4*sin(17*t-2*a)) + 9*end*t

    def radius(t):
        # Pinch between exhaust shock cells, then flare into the shear layer.
        return (13 + 33*sin(t*pi)**.8 + 9*t) * (1.-.18*cos(6*pi*t-a)*sin(pi*t)) * widen

    def breakup(t, phase):
        if not end:
            return 1.
        # Shear the mantle and core apart instead of slicing every layer
        # at the same height. Drift pockets upwards during release.
        u = t - .32*end
        cut = .5 + .32*sin(13*u + phase*1.8) + .18*cos(23*u - phase)
        return max(0., 1.-end*1.95*cut)

    # Broad mantle, hot core, and a forked, windswept crown.
    for side, reach, width, power, power_law, phase in (
            (0, 1., 1.17, .65, .82, 0.), (0, .91, .79, 1.35, 1.1, 1.1),
            (0, .71, .48, 3.25, 1.5, 2.4), (-1, .84+.10*sin(a), .34, .92, 1., 3.6),
            (1, .84-.11*sin(a), .34, .85, 1., 4.8)):
        rows = []
        for j in range(73):
            u = j/72.
            t = u*reach
            r = radius(t)
            dx = side*r*(.68+.18*cos(10*t-a))
            wiggle = sin(27*t-2*a+phase)+.54*sin(45*t-3*a+phase)
            x = centre(t) + dx + t*4*wiggle
            w = width*r*(1.-u**2.5)**.68*(1.+.14*wiggle)
            light = power*gain*(1.-u)**power_law*breakup(t, phase)
            rows.append((x, base+length*t, max(.05, w), 0., light))
        p.sweep(rows, (14.+phase, 37., 24*sin(a+phase), phase+.66*cos(a+phase)))

    # Brilliant throat. Detached, progressively dimmer compression diamonds.
    if end < .5:
        p.puff(0, base+6, 17, 6, 4.2*(1.-end*2))
    for k in range(3):
        t = .12 + .18*k + .018*sin(a+k)
        x, y = centre(t), base+length*t
        p.ray(x, y-length*.108, x, y+length*.16, (15.-2*k)*widen,
              (3.2-.82*k)*gain*(1.-end)**2, peak=.38)

    # Fine torn-off filaments and entrained sparks, all on closed trajectories.
    rng = random.Random(SEED)
    for j in range(26):
        side = (-1, 1)[j % 2]
        t = (rng.random()+(frame-3)/8.) % 1
        x = centre(t)+side*radius(t)*rng.uniform(.54, 1.12)*(1-t**4)
        y = base+length*t
        span = min(rng.uniform(12, 79), (1-t)*length)
        w = rng.uniform(1.4, 7.) if j < 16 else rng.uniform(.65, 2.1)
        p.ray(x, y, x*(1.-.46*t)+5*sin(a+j), y+span, w,
              rng.uniform(.32, 1.45)*sin(pi*t)**.7*gain,
              bend=side*rng.uniform(1, 7), peak=.32, flow=(9., 20., y, j+.3))


def burst(p, frame):
    rng = random.Random(1927)
    radius = (16, 35, 56, 73, 87, 98, 107, 114)[frame]
    gain = (1., 1., .95, .85, .69, .5, .32, .16)[frame]
    if frame < 4:
        k = (1., .73, .26, .06)[frame]
        p.puff(0, 128, 47, 47, 3.3*k)
        p.puff(0, 128, 105, 11, 2.7*k)
        p.puff(0, 128, 9, 65, 1.6*k)
        p.puff(0, 128, 88, 88, .49*k)
    # A fine bright shock front leads a much wider transparent wake. The
    # second ring opens into small arcs, leaving the kart visible in the eye.
    for band, (r, w, power) in enumerate((
            (radius-.8, 6.2-.51*frame, 2.5),
            (radius-5., 15.-.7*frame, .35),
            (radius*.81, 2.7, 1.13))):
        rows = []
        for i in range(193):
            a = tau*i/192
            wave = .53*sin(5*a+.18*frame)+.47*cos(11*a-.23*frame)
            d = r + (1.6 if band == 2 else .58)*wave
            strength = max(0., .84+.42*wave - max(0, frame-3)*.16)
            if band == 2:
                strength *= max(0., 1.7*cos(6*a+.7))
            rows.append((d*cos(a), 128+d*sin(a), w*cos(a), w*sin(a), strength*power*gain))
        p.sweep(rows)
    for j in range(43):
        a = (j+rng.uniform(-.4, .4))*tau/43
        r = min(121., radius*rng.uniform(.89, 1.27)+rng.uniform(3, 39))
        back = max(3., r-(1.-frame/8.)*rng.uniform(13, 82))
        width = rng.uniform(.7, 2.6) * (1.6 if j % 5 == 0 else 1.)
        p.ray(back*cos(a), 128+back*sin(a), r*cos(a), 128+r*sin(a),
              width, rng.uniform(.52, 2.4)*gain, peak=.73)
        if j % 4 == 0:
            p.puff(radius*cos(a), 128+radius*sin(a), 4., 4., 2.5*gain)


def streak(p, index):
    # Axial highlights, not ropes. A second edge is visible only on two cuts.
    bend = (0., 4., -3., 1.)[index]
    peak = (.35, .62, .24, .76)[index]
    width = (3.4, 2.3, 4.1, 1.8)[index]
    for w, energy in ((3.5*width, .26), (width, 1.95)):
        rows = []
        for j in range(65):
            t = j/64
            shape = sin(.5*pi*(t/peak if t < peak else (1-t)/(1-peak)))
            r = w*(.03+sqrt(max(0., shape)))
            x = bend*sin(pi*t) + .37*sin(14*t+index)
            rows.append((x, 6+244*t, r, 0., energy*shape*(.87+.13*cos(16*t+index))))
        p.sweep(rows)
    y = 6+244*peak
    p.puff(bend*sin(pi*peak), y, width*1.6, 21, 1.8)
    if index in (1, 2):
        p.ray(8, 43, 7, 212, 1.5, .7, bend=-bend*.85, peak=1.-peak)


def chevron(p, index):
    # Symmetric, swept, double, and fractured. Bright leading facet on each.
    for copy in range(2 if index == 2 else 1):
        top = (194, 209, 211, 202)[index]-74*copy
        span = (91, 68, 84, 92)[index]
        drop = (89, 141, 77, 107)[index]
        for sign in (-1, 1):
            for halo, intensity in ((True, .38), (False, 2.25)):
                rows = []
                for j in range(41):
                    t = j/40
                    w = (48 if halo else 27)*(1.-t**2.7)+.1
                    cut = .08 if index == 3 and sign == 1 and .51 < t < .62 else 1.
                    rows.append((sign*span*t, top-drop*t, 0, w,
                                 intensity*(1.-t**4)*cut*(1.-.32*copy)))
                p.sweep(rows)
            p.ray(0, top+13, sign*span*.92, top-drop*.92+3, 3.8, 2.7, peak=.25)
            if index in (1, 3):
                p.ray(sign*span*.25, top-67, sign*span*.76, top-drop-19, 4, .95)
        p.puff(0, top, 16, 19, 1.62)


def powder(p, frame, steam):
    # Deterministic ballistic cohorts. Random draws are independent of which
    # particles are currently alive so the same knots travel between frames.
    rng = random.Random(1712 if steam else 5713)
    time = (frame+1)/8.47
    for i in range(33 if steam else 57):
        birth = rng.uniform(-.04, .44 if steam else .39)
        t = (time-birth)/(1.-birth)
        lane = rng.uniform(-1., 1.)
        speed = rng.uniform(.48, 1.)
        radius = rng.uniform(17, 39) if steam else rng.uniform(8, 26)
        phase = rng.uniform(0, tau)
        if not 0 < t < 1.:
            continue
        h = 1.-(1.-t)**1.42
        y = 6+speed*(189 if steam else 200)*h
        x = (47 if steam else 81)*lane*h
        if steam:
            x += 18*sin(6*t+phase)*h
        r = min(radius*(.16+1.08*h), y-3, (245-y)*.84)
        fade = min(1., (1.-t)*2.3)*min(1., t*11)
        p.puff(x, y, r, r*(1. if steam else 1.23), fade*(.22 if steam else .32),
               (13.+phase, 15.+phase, y, phase+.42*t), angle=-lane*.72)
    if steam:
        # Two curling convection trails below the detached head.
        for side in (-1, 1):
            rows = []
            for j in range(49):
                u = j/48
                y = 7 + 173*(.33+.67*time)*u+58*time**2
                x = side*(8+28*u)*sin(7*u-4*time+side)
                rows.append((x, y, 8+27*u, 0, .63*(1-time)*sin(pi*u)**.6))
            p.sweep(rows, (21., 28., 115*time, 2.+side))
    else:
        # Fast ice grains break the contour of the soft powder mass.
        for i in range(122):
            birth = rng.uniform(-.035, .31)
            t = (time-birth)/(1.-birth)
            dx = rng.triangular(-104, 104, 0)
            dy = rng.uniform(78, 231)
            size = rng.uniform(.9, 3.8)
            power = rng.uniform(.48, 2.2)
            if t <= 0:
                continue
            x, y = dx*t, 6+dy*t*(1.55-.55*t)
            k = min(t*.8, (.03+.05*(1-t))*(1.-.77*(i % 3 == 0)))
            p.ray(x-dx*k, y-dy*k, x, y, size, power*min(1., (1-t)*2.1), peak=.7)


def byte(x):
    return np.rint(np.clip(x, 0., 1.)*255.).astype(np.uint8)


def blur(light, radius, wrap=False):
    """Three separable box passes approximate an optical Gaussian in linear light."""
    for _ in range(3):
        for axis in (0, 1):
            v = np.swapaxes(light, axis, 0)
            pad = np.pad(v, ((radius+1, radius), (0, 0)),
                         mode='wrap' if wrap and axis == 1 else 'constant')
            s = np.cumsum(pad, axis=0, dtype=np.float64)
            d = 2*radius+1
            light = np.swapaxes(((s[d:]-s[:-d])/d).astype(np.float32), 0, axis)
    return light


def develop(light, row):
    # Composite glare on isolated cells, not across atlas neighbours.
    powder_row = row in (4, 5)
    if powder_row:
        light = .76*light + .24*blur(light, 2)
        opacity = -np.expm1(-light*(1.35 if row == 4 else .98))
        value = np.ones_like(light)
    else:
        highlights = np.minimum(light, 3.)
        light = light + .39*blur(highlights, 4) + .34*blur(highlights, 13)
        value = np.clip(-np.expm1(-light*1.12), 0, 1)**.79
        opacity = -np.expm1(-light*2.1)
    # At least three clear texels on all sides for bilinear filtering.
    i = np.arange(TILE)
    guard = np.clip((np.minimum(i, TILE-1-i)-2.)/6., 0., 1.)
    opacity *= guard[:, None]*guard[None, :]
    out = np.empty((TILE, TILE, 4), np.uint8)
    out[..., :3] = byte(value)[..., None]
    out[..., 3] = byte(opacity)
    if out[..., 3].max() < 3:
        raise ValueError("Empty cell in row %d" % row)
    return out


def atlas(camera):
    out = np.zeros((2048, 2048, 4), np.uint8)
    for row in range(6):
        print("Boost row", row, flush=True)
        plate = Plate()
        for col in range(8):
            first = len(plate.verts)
            plate.offset = col*TILE + TILE//2
            if row < 2:
                flame(plate, 8*row+col)
            elif row == 2:
                burst(plate, col)
            elif row == 3:
                if col < 4:
                    streak(plate, col)
                else:
                    chevron(plate, col-4)
            else:
                powder(plate, col, row == 5)
            # A horizontal overrun here could expose a neighbouring cell.
            if any(abs(x-plate.offset) >= TILE/2 for x, _, _ in plate.verts[first:]):
                raise ValueError("Geometry outside column in cell %d" % (8*row+col))
        # Oversample narrow spark/streak edges before reducing to the atlas.
        light = camera.expose(plate, 2048, TILE, 4 if row in (2, 3) else 6,
                              2 if row in (2, 3) else 1)
        for col in range(8):
            x, y = col*TILE, row*TILE
            cell = develop(light[:, x:x+TILE], row)
            if row == 0 and not cell[-13:, 120:136, 3].any():
                raise ValueError("Nozzle missed the bottom centre. Check camera orientation.")
            out[y:y+TILE, x:x+TILE] = cell
    return out


def polar(camera):
    rng = random.Random(938)
    p = Plate()
    # Render the angular seam through a line. Duplicate any geometry crossing
    # it, then wrap the horizontal glare pass. +Y in the scene points inward.
    for i in range(84):
        x = (i+rng.uniform(-.39, .39))*2048/84 if i else 0.
        reach = rng.uniform(35., 81.) if i % 6 else rng.uniform(85., 116.)
        power = rng.uniform(.32, .97)
        width = rng.uniform(.82, 2.6)
        start = rng.uniform(-34, -9)
        for u in (x-2048, x, x+2048):
            if -12 < u < 2060:
                p.ray(u, start, u, reach, width, power, peak=.26)
                if i % 3 == 0:
                    p.ray(u+5, start, u+5, .62*reach, 1.2, power*.48, peak=.27)
    light = camera.expose(p, 2048, 256, 6, 2)
    alpha = byte(light+.22*blur(light, 2, wrap=True))
    assert alpha[:128].max() == 0 and alpha.max() > 0
    rgba = np.full((256, 2048, 4), 255, np.uint8)
    rgba[..., 3] = alpha
    return rgba


def linear(rgb):
    return np.where(rgb <= .04045, rgb/12.92, ((rgb+.055)/1.055)**2.4)


def srgb(x):
    x = np.clip(x, 0., 1.)
    return byte(np.where(x <= .0031308, 12.92*x, 1.055*x**(1./2.4)-.055))


def colour(code):
    return linear(np.array(list(bytes.fromhex(code)), dtype=np.float32)/255.)


def proof_cell(tile, row, name, background):
    core, mid, edge, gain = PALETTES[name]
    t = tile[..., :1].astype(np.float32)/255.
    a = tile[..., 3:].astype(np.float32)/255.
    if row in (4, 5):
        rgb = np.ones(3, np.float32) if row == 4 else colour(core)
        a *= .74 if row == 4 else .56
        return (1.-a)*background + rgb*a
    hot, warm, cool = map(colour, (core, mid, edge))
    colour_ramp = (cool + (warm-cool)*np.minimum(t*2., 1.) +
                   (hot-warm)*np.maximum(t*2.-1., 0.))
    # A luminous source with partial coverage retains the saturated shoulder
    # on white snow. Use ONE on the RGB source and ONE_MINUS_SRC_ALPHA on dst
    # with shader output vec4(ramp * a * gain, 0.72 * a * gain).
    return np.minimum(1., background*(1.-.72*a*gain) + colour_ramp*a*gain)


def radial(lines, strength):
    # u measures angle in physical pixels, v reaches one at each viewport edge.
    y, x = np.ogrid[:1152, :2048]
    dx, dy = x+.5-1024, y+.5-576
    u = np.arctan2(dy, dx)*(2048/tau)-.5
    v = np.maximum(abs(dx)/1024, abs(dy)/576)*256-.5
    x0, y0 = np.floor(u).astype(int), np.floor(v).astype(int)
    fu, fv = u-x0, v-y0
    a = lines[..., 3].astype(np.float32)/255.
    def lookup(j):
        j = np.clip(j, 0, 255)
        return a[j, x0 % 2048]*(1-fu) + a[j, (x0+1) % 2048]*fu
    alpha = (lookup(y0)*(1-fv) + lookup(y0+1)*fv)*strength
    return srgb(.16+.84*alpha)


def review(path, cells, lines):
    # Columns are charcoal, snow, blue. Bands are strip, cocoa and sugar.
    # The two narrow rows above each full atlas repeat all 64 cells at 64 px.
    # Header shows entry, sustain and exit on an identical neutral viewport.
    bgs = tuple(map(colour, ("262930", "EFF6FC", "4274AB")))
    band = 128+2048
    proof = np.empty((1152+3*band, 6144, 3), np.uint8)
    for column, strength in enumerate((.24, .14, .07)):
        x = column*2048
        proof[:1152, x:x+2048] = radial(lines, strength)[..., None]
        for k, name in enumerate(("strip", "cocoa", "sugar")):
            y = 1152+k*band
            for index in range(64):
                row, col = divmod(index, 8)
                a, b = row*TILE, col*TILE
                tile = cells[a:a+TILE, b:b+TILE]
                lit = proof_cell(tile, row, name, bgs[column])
                full = srgb(lit)
                small = srgb(lit.reshape(64, 4, 64, 4, 3).mean(axis=(1, 3)))
                for view in (full, small):
                    # A one-pixel rule in the transparent gutter marks blank cells.
                    view[0] = (view[0].astype(int)*7+128)//8
                    view[:, 0] = (view[:, 0].astype(int)*7+128)//8
                j, i = divmod(index, 32)
                sx, sy = x+i*64, y+j*64
                proof[sy:sy+64, sx:sx+64] = small
                proof[y+128+a:y+128+a+TILE, x+b:x+b+TILE] = full
    png(path, proof)


def main():
    args = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
    if not args:
        raise SystemExit("Expected -- OUT [boost_fx speedlines review_boost]")
    out = Path(args[0]).resolve()
    names = {"boost_fx", "speedlines", "review_boost"}
    selected = {Path(arg).stem for arg in args[1:]} or names
    if selected - names:
        raise SystemExit("Unknown target(s) " + ", ".join(sorted(selected - names)))
    out.mkdir(parents=True, exist_ok=True)
    start = time.monotonic()
    with tempfile.TemporaryDirectory(prefix="boost-", dir=out) as tmp:
        camera = None
        plates = {}
        for name, create, height in (("boost_fx", atlas, 2048), ("speedlines", polar, 256)):
            path = out / (name+".png")
            if name in selected or ("review_boost" in selected and not path.exists()):
                if camera is None:
                    camera = Camera(tmp)
                plates[name] = create(camera)
                png(path, plates[name])
            elif "review_boost" in selected:
                plates[name] = byte(read_pixels(path, 2048, height, raw=True))
        if "review_boost" in selected:
            review(out/"review_boost.png", plates["boost_fx"], plates["speedlines"])
    print("Boost plates in %.1f s" % (time.monotonic()-start), flush=True)


if __name__ == "__main__":
    main()
