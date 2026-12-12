"""Toyland Circuit modelling conventions.

One Blender unit is one metre. +Z is up. Front/travel is -Y (glTF +Z).
From the driver's seat LEFT is +X (FL/RL), RIGHT is -X (FR/RR).
Each asset is a single hierarchy under its ASSET Empty. Ground is z=0 at
the footprint centre except for the boost ring (centre of hoop) and
bauble and avalanche bell (top pivot, hanging down -Z). All child coordinates
are local. The dome sector uses the globe centre for radial instancing.
Globe modules run along Y, with -Y uphill and forward. Walls span X.

Body alone carries SLOT_BODY. The game supplies the slot tint and pattern.
Trim_* meshes use TRIM_* materials. Seat is the driver's hip, Exhaust the
rear boost socket. Reserve at least 0.60 x 0.50 m of open cockpit.
Wheel_* origins are at their hubs, z=radius. Spin wheels on local X and
steer their Steer_FL/FR parents on Z. The Wind-Up Key spins on local Z.
All meshes have unit scale. *_Outline children are inverted, culled plum
hulls. Rounded edges are built into the profiles, so no modifier or
subdivision settings need to be synchronized for preview and export.
"""
import math
import bpy

PI = math.pi
TAU = math.tau
CAR_INK = .026
PROP_INK = .014
PALETTE = {
    "Plum": "3A2348", "Midnight": "2E2656", "Snow": "FFFFFF",
    "Frost": "EAF4FF", "Cream": "FFF6E5", "Red": "F2364B",
    "Pine": "27B36A", "Gold": "FFC93C", "Caramel": "E08A1E",
    "Ice": "38B6FF",
    # Polish pass: more saturated toy colours (names are free to use in any script).
    "Orange": "FF7A1A", "Pink": "FF5FA2", "Teal": "12C2B0", "Purple": "8B4DFF",
    "Lime": "9BE02B", "Sky": "6EC8FF", "Navy": "1F3FA8", "Brown": "7A4524",
    "Tan": "D9A066", "Charcoal": "2B2B36", "Blush": "FFB3C7", "Mint": "9FF0CF",
    "DeepRed": "B3162C", "Forest": "13803F", "Lemon": "FFE45C",
    "Fir": "1E5B34", "FirDark": "123D24", "Bark": "4A3020", "Wax": "FFF1D6", "Berry": "C8102E",
    "Ginger": "A8602A", "Icing": "FFFAF0", "Brass": "C99A3C", "Burgundy": "7A1022", "Steel": "8A93A3",
}
# Finish of every palette key: (roughness, metallic, clearcoat weight). Fixed trim is glossy painted plastic.
FINISH_DEFAULT = (.34, 0, .55)
FINISH = {
    "Plum": (.5, 0, .2), "Midnight": (.42, 0, .3), "Snow": (.4, 0, .5), "Frost": (.35, 0, .6),
    "Cream": (.4, 0, .5), "Charcoal": (.5, 0, .3),
    "Fir": (.88, 0, 0), "FirDark": (.9, 0, 0), "Bark": (.92, 0, 0), "Wax": (.55, 0, 0), "Berry": (.25, 0, .8),
    "Ginger": (.78, 0, 0), "Icing": (.5, 0, .2), "Brass": (.32, .9, 0), "Steel": (.35, .9, 0),
}
# Material name, hex, roughness, emission strength, metallic, clearcoat
SPECIAL = {
    "Slot": ("SLOT_BODY", "F2364B", .26, 0, 0, 1.0),
    "Ink": ("OUTLINE", PALETTE["Plum"], .75, 0, 0, 0),
    "Lamp": ("TRIM_Lamp", "FFF3C4", .12, .9, 0, 1.0),
    "Glow": ("TRIM_Glow", PALETTE["Gold"], .50, 2.0, 0, 0),
    "Satin": ("TRIM_Satin", PALETTE["Red"], .30, 0, 0, .8),
    "Window": ("EMIT_WINDOW", PALETTE["Gold"], .54, 1.35, 0, 0),
    "Enamel": ("TRIM_Enamel", PALETTE["Red"], .22, 0, 0, 1.0),
    "Glass": ("TRIM_Glass", "8FD0FF", .08, 0, 0, 1.0),
    "Paper": ("PAPER", PALETTE["Pine"], .70, 0, 0, 0),
    # Metals and tyres. Metallic and clear coat survive glTF (metallicFactor, KHR_materials_clearcoat).
    "Chrome": ("TRIM_Chrome", "E6EAF2", .12, 0, 1.0, 0),
    "Silver": ("TRIM_Silver", "C9CED8", .22, 0, 1.0, 0),
    "GoldMetal": ("TRIM_GoldMetal", "FFC93C", .20, 0, 1.0, 0),
    "Rubber": ("TRIM_Rubber", "26262E", .78, 0, 0, 0),
    "Tinsel": ("TRIM_Tinsel", "FFD86B", .16, .0, 1.0, 0),
    "Sparkle": ("TRIM_Sparkle", "FFFFFF", .30, 1.2, 0, 0),
    "Candle": ("TRIM_Candle", "FFF6E5", .55, 0, 0, 0),
    # Realistic set (PBR factors only, no textures). Alpha materials export as glTF BLEND.
    "Powder": ("TRIM_Powder", "F4F8FF", .92, 0, 0, 0),
    "IceGlass": ("TRIM_IceGlass", "8FD2FF", .05, 0, 0, 1.0, .55),
    "GlassClear": ("TRIM_GlassClear", "BFE3FF", .03, 0, 0, 1.0, .35),
    "Bulb": ("TRIM_Bulb", "FFE9B0", .10, 2.2, 0, 0),
    "BulbRed": ("TRIM_BulbRed", "FF3040", .10, 2.0, 0, 0),
    "BulbGreen": ("TRIM_BulbGreen", "30FF70", .10, 2.0, 0, 0),
    "BulbBlue": ("TRIM_BulbBlue", "4090FF", .10, 2.0, 0, 0),
    "Fabric": ("TRIM_Fabric", "B3162C", 1.0, 0, 0, 0),
    "Flame": ("TRIM_Flame", "FFB347", .5, 3.0, 0, 0),
}
CUSTOM = {}


def define(key, hex_rgb, rough=.34, metal=0, coat=.55, glow=0, alpha=1.0):
    """Register a new fixed-trim material TRIM_<key> (or reuse a palette key name for a recolour)."""
    CUSTOM[key] = ("TRIM_" + key, hex_rgb, rough, glow, metal, coat, alpha)


def set_slot(hex_rgb):
    """Default colour of SLOT_BODY (the game overrides it with the player's slot colour). Call before emitting Body."""
    SPECIAL["Slot"] = SPECIAL["Slot"][:1] + (hex_rgb,) + SPECIAL["Slot"][2:]
    mat = bpy.data.materials.get("SLOT_BODY")
    if mat:
        _paint(mat, hex_rgb, *SPECIAL["Slot"][2:])


def linear(hex_rgb):
    def channel(v):
        x = int(v, 16) / 255
        return x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4
    h = hex_rgb.lstrip("#")
    return tuple(channel(h[i:i+2]) for i in (0, 2, 4)) + (1.0,)


def _paint(mat, color, rough, glow, metal, coat, alpha=1.0):
    mat.diffuse_color = linear(color)
    mat.roughness = rough
    mat.metallic = metal
    bsdf = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    bsdf.inputs['Base Color'].default_value = linear(color)
    bsdf.inputs['Roughness'].default_value = rough
    bsdf.inputs['Metallic'].default_value = metal
    for name, val in (('Coat Weight', coat), ('Coat Roughness', .06)):
        if name in bsdf.inputs:
            bsdf.inputs[name].default_value = val
    if alpha < 1:
        bsdf.inputs['Alpha'].default_value = alpha
        mat.surface_render_method = 'BLENDED'
    if glow:
        bsdf.inputs['Emission Color'].default_value = linear(color)
        bsdf.inputs['Emission Strength'].default_value = glow


def material(key):
    if key in CUSTOM:
        name, color, rough, glow, metal, coat, alpha = (CUSTOM[key] + (1.0,))[:7]
    elif key in SPECIAL:
        name, color, rough, glow, metal, coat, alpha = (SPECIAL[key] + (1.0,))[:7]
    else:
        r, m, ct = FINISH.get(key, FINISH_DEFAULT)
        name, color, rough, glow, metal, coat, alpha = "TRIM_" + key, PALETTE[key], r, 0, m, ct, 1.0
    # Factory reset invalidates RNA references between assets.
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name)
        mat.use_nodes = True
        _paint(mat, color, rough, glow, metal, coat, alpha)
        if key == "Ink":
            mat.use_backface_culling = True
    return mat


def link(name, data, parent, pos):
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    obj.parent = parent
    obj.location = pos
    return obj


def empty(name, parent, pos):
    obj = link(name, None, parent, pos)
    obj.empty_display_size = .10
    return obj


def new_root(name):
    # Workbench uses a scene-wide switch for culling inverted shells.
    shading = bpy.context.scene.display.shading
    if hasattr(shading, "show_backface_culling"):
        shading.show_backface_culling = True
    return empty(name, None, (0, 0, 0))


def circle(n, phase=0):
    return [(math.cos(phase + TAU*i/n), math.sin(phase + TAU*i/n))
            for i in range(n)]


def rounded(w, h, r, steps=1):
    """Counterclockwise rounded rectangle, full dimensions, centred at 0."""
    a, b = w/2, h/2
    if not r:
        return [(a, b), (-a, b), (-a, -b), (a, -b)]
    r = min(r, .98*a, .98*b)
    out = []
    for i, (sx, sy) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))):
        for j in range(steps + 1):
            t = (i + j/steps)*PI/2
            out.append((sx*(a-r) + r*math.cos(t), sy*(b-r) + r*math.sin(t)))
    return out


def axial(p, axis, d, u, v):
    x, y, z = p
    if axis == 'X':
        return x+d, y+u, z+v
    if axis == 'Y':
        return x+u, y+d, z+v
    return x+u, y+v, z+d


class Mesh:
    """Accumulate closed pieces into one game object, with per-face trim."""

    def __init__(self):
        self.verts = []
        self.faces = []
        self.colors = []
        self.smooth = []

    def solid(self, verts, faces, colors, smooth):
        # Signed volume keeps mirrored sweeps and reversed axes outward too.
        volume = 0
        for f in faces:
            x, y, z = verts[f[0]]
            for i in range(1, len(f)-1):
                a, b, c = verts[f[i]]
                d, e, g = verts[f[i+1]]
                volume += x*(b*g-c*e) + y*(c*d-a*g) + z*(a*e-b*d)
        start = len(self.verts)
        self.verts.extend(verts)
        for f in faces:
            self.faces.append(tuple(start + i for i in (f if volume > 0 else f[::-1])))
        self.colors.extend(colors)
        self.smooth.extend(smooth)
        return self

    def stack(self, rows, color, loop=False, smooth=True, caps=None):
        """Bridge equal rings. Share cap normals unless a hard rim is requested."""
        n = len(rows[0])
        last = len(rows)-1
        faces, colors, shading = [], [], []
        bands = [color]*(last+1) if isinstance(color, str) else color
        for i in range(last + int(loop)):
            a, b = i*n, ((i+1) % len(rows))*n
            for j in range(n):
                k = (j+1) % n
                faces.append((a+j, a+k, b+k, b+j))
                colors.append(bands[i])
                shading.append(smooth)
        if not loop:
            faces.extend([tuple(reversed(range(n))), tuple(range(last*n, last*n+n))])
            colors.extend((bands[0], bands[-1]))
            cap_smooth = smooth if caps is None else caps
            shading.extend((cap_smooth, cap_smooth))
        return self.solid([v for row in rows for v in row], faces, colors, shading)

    def box(self, pos, size, color, bevel=.04, corner=None, steps=1):
        """Rounded XY corners with independently rolled top and bottom edges."""
        x, y, z = pos
        w, h, d = size
        r = bevel if corner is None else corner
        e = min(bevel, .45*d, .85*r, .4*w, .4*h)
        layers = [(-d/2, 0), (d/2, 0)]
        if e:
            layers = [(-d/2, e), (-d/2+e, 0), (d/2-e, 0), (d/2, e)]
        return self.stack([[(x+u, y+v, z+t)
                            for u, v in rounded(w-2*k, h-2*k, r-k, steps)]
                           for t, k in layers], color, smooth=bool(r))

    def loft(self, sections, color, steps=1):
        """Y stations as (y, centre height, width, height, corner radius)."""
        return self.stack([[(u, y, z+v) for u, v in rounded(w, h, r, steps)]
                           for y, z, w, h, r in sections], color)

    def cyl(self, pos, radius, depth, color, axis='Z', n=12, rim=0, end=None):
        outer = radius if end is None else end
        e = min(rim, depth*.4, radius*.5, outer*.5)
        profile = [(-depth/2, radius), (depth/2, outer)]
        if e:
            profile = [(-depth/2, radius-e), (-depth/2+e, radius),
                       (depth/2-e, outer), (depth/2, outer-e)]
        return self.stack([[axial(pos, axis, t, u*r, v*r) for u, v in circle(n)]
                           for t, r in profile], color, caps=bool(e))

    def profile(self, pos, stations, color, n=12, axis='Z', loop=False):
        """Turn (axial offset, radius) stations around a local axis."""
        return self.stack([[axial(pos, axis, t, u*r, v*r) for u, v in circle(n)]
                           for t, r in stations], color, loop=loop)

    def prism(self, polygon, start, stop, color, axis='Y'):
        """Extrude a polygon in XZ (Y), XY (Z) or YZ (X)."""
        return self.stack([[axial((0, 0, 0), axis, t, u, v) for u, v in polygon]
                           for t in (start, stop)], color)

    def star(self, pos, radius, thickness, color="Gold", axis='Y'):
        return self.stack([[axial(pos, axis, t, u*r, v*r)
                            for i, (u, v) in enumerate(circle(10, PI/2))
                            for r in [radius*(.50 if i % 2 else 1)]]
                           for t in (-thickness/2, thickness/2)], color)

    def ball(self, pos, radii, color, n=10, rings=5):
        x, y, z = pos
        rx, ry, rz = radii
        verts = [(x, y, z-rz)]
        faces, colors = [], []
        for i in range(1, rings+1):
            t = PI*i/(rings+1)
            verts.extend((x+rx*u*math.sin(t), y+ry*v*math.sin(t), z-rz*math.cos(t))
                         for u, v in circle(n))
        top = len(verts)
        verts.append((x, y, z+rz))
        for i in range(rings+1):
            for j in range(n):
                a, b = 1+(i-1)*n+j, 1+(i-1)*n+(j+1) % n
                faces.append((0, b+n, a+n) if not i else
                             (a, b, top) if i == rings else (a, b, b+n, a+n))
                colors.append(color if isinstance(color, str) else color[i])
        return self.solid(verts, faces, colors, [True]*len(faces))

    def ring(self, pos, radius, tube, color, axis='Y', n=16, sides=6):
        return self.stack([[axial(pos, axis, tube*v, a*(radius+tube*u),
                                  b*(radius+tube*u)) for u, v in circle(sides)]
                           for a, b in circle(n)], color, loop=True)

    def sweep(self, path, profile, color, loop=False, smooth=True):
        """Sweep a section normal to a path in XZ. Profile axes are radial and Y."""
        rows = []
        for i, (x, y, z) in enumerate(path):
            a = path[i-1] if i or loop else path[0]
            b = path[(i+1) % len(path)] if i+1 < len(path) or loop else path[-1]
            dx, dz = b[0]-a[0], b[2]-a[2]
            length = math.hypot(dx, dz)
            rows.append([(x+u*dz/length, y+v, z-u*dx/length) for u, v in profile])
        return self.stack(rows, color, loop, smooth)

    def emit(self, name, parent, ink=0, pos=(0, 0, 0), floor=None):
        data = bpy.data.meshes.new(name)
        data.from_pydata(self.verts, [], self.faces)
        keys = list(dict.fromkeys(self.colors))
        for key in keys:
            data.materials.append(material(key))
        for p, color, smooth in zip(data.polygons, self.colors, self.smooth):
            p.material_index = keys.index(color)
            p.use_smooth = smooth
        data.update()
        obj = link(name, data, parent, pos)
        if ink:
            outline(obj, ink, floor)
        return obj


def outline(obj, width, floor=None):
    """Push along vertex normals before reversing winding. Floor is local."""
    hull = Mesh()
    for v in obj.data.vertices:
        x, y, z = v.co + v.normal * width
        hull.verts.append((x, y, z if floor is None else max(floor, z)))
    hull.faces = [tuple(reversed(p.vertices[:])) for p in obj.data.polygons]
    hull.colors = ["Ink"]*len(hull.faces)
    hull.smooth = [True]*len(hull.faces)
    return hull.emit(obj.name + "_Outline", obj)


def wheels(root, front, rear, hub="Gold", chunky=False, sides=16):
    """Axle specs are (Y, half track, tyre radius, tyre width)."""
    axle_mesh = Mesh()
    for end, (y, track, r, w) in zip("FR", (front, rear)):
        axle_mesh.cyl((0, y, r), r*.28, 2*track, "Charcoal", 'X', 8)
        for s, side in ((1, "L"), (-1, "R")):
            tag = end + side
            pos = (s*track, y, r)
            parent = root
            if end == "F":
                parent = empty("Steer_" + tag, root, pos)
                pos = (0, 0, 0)
            n = 24 if chunky else sides
            tire = Mesh()
            # A scalloped tread gives the monster tyres a cog-like silhouette.
            rows = []
            for d, scale in ((-.5, .81), (-.34, 1), (.34, 1), (.5, .81)):
                row = []
                for i, (a, b) in enumerate(circle(n)):
                    radius = r*scale*(.90 if chunky and i % 3 == 1 else 1)
                    row.append((d*w, radius*a, radius*b))
                rows.append(row)
            tire.stack(rows, "Rubber")
            wheel = tire.emit("Wheel_" + tag, parent, min(.021, .085*r), pos, -r)
            # Stamp the button into one hub profile. A single tyre material
            # avoids a pair of export splits around the shoulders.
            rim = Mesh()
            rim.stack([[(s*(w/2+t*r), a*r*scale, b*r*scale) for a, b in circle(10)]
                       for t, scale in ((-.04, .625), (.048, .625), (.10, .49),
                                        (.102, .25), (.154, .18))], hub)
            rim.emit("Trim_Hub_" + tag, wheel)
    axle_mesh.emit("Trim_Axles", root)


def well(width, length, y, z, n, power=.42):
    """Superellipse sampled to match oval deck rings. Lower powers square the corners."""
    def curve(v):
        return math.copysign(abs(v)**power, v) if abs(v) > 1e-10 else 0
    return [(width*curve(u)/2, y+length*curve(v)/2, z) for u, v in circle(n)]


def cockpit(root, hip, exhaust, accent="Red", back=.40, cushion=.15):
    """Seat cushion surface is the hip reference. Dash sits ahead of the well."""
    y, z = hip
    empty("Seat", root, (0, y, z))
    empty("Exhaust", root, (0, exhaust[0], exhaust[1]))
    seat = Mesh()
    seat.box((0, y, z-.065), (.605, .55, .13), "Midnight", .045, cushion, 2)
    seat.box((0, y+.315, z+back/2-.04), (.57, .12, back+.08), "Plum", .048)
    seat.box((0, y+.30, z+back-.035), (.585, .145, .105), accent, .043)
    seat.emit("Trim_Seat", root)
    # The 0.51 m gap from the dash to the seat back stays open.
    dash = Mesh()
    dash.cyl((0, y-.37, z+.062), .038, .336, "Plum", n=8)
    dash.ring((0, y-.345, z+.22), .147, .031, "Midnight", n=12, sides=4)
    dash.box((0, y-.345, z+.22), (.30, .045, .045), "Gold", 0, .018)
    dash.cyl((0, y-.345, z+.22), .055, .075, accent, 'Y', 8)
    dash.emit("Trim_Steering", root)


def bow(parent, origin, scale, ribbon="Satin", button="Gold", ink=PROP_INK):
    """Pinched ribbon loops with real openings and a rounded centre knot."""
    loops = Mesh()
    for s in (-1, 1):
        path = [(s*x*scale, y*scale, z*scale) for x, y, z in (
            (.072, 0, .025), (.34, 0, .325), (.67, 0, .536), (.89, 0, .49),
            (1.0, 0, .294), (.98, 0, .066), (.82, 0, -.065), (.53, 0, -.10),
            (.27, 0, -.065))]
        loops.sweep(path, rounded(.201*scale, .415*scale, 0), ribbon, True)
    loops.box((0, -.02*scale, .015*scale), (.437*scale, .575*scale, .485*scale),
              button, .085*scale)
    return loops.emit("Trim_Bow", parent, ink, origin)
