"""Build Trapdoor Twirl assets in Blender 5.2. All modelling dimensions are metres."""
import argparse
import json
import math
import os
import random
import struct
import sys

import bpy
import numpy as np
from PIL import Image
from mathutils import Vector, Matrix
from math import sin, cos, pi, radians, tau

V = Vector
Z = V((0, 0, 1))
X = V((1, 0, 0))
Y = V((0, 1, 0))
O = V((0, 0, 0))
RI = 2.2
LIMITS = dict(pillar=9000, star=500, box=4500, post=300,
              island_a=2200, island_b=2200, island_c=2200)
SETS = dict(lacquer="real", goldleaf="real", spruce_card="real",
            house_candy="real", wood="1024", snowpack="real",
            ice="1024", wrap_foil_silver="1024")
LOOK = {
    "units": "metres, seconds, Y up. Decode sRGB hex before shading or mixing.",
    "floor": {
        "set": "wood", "repeat": 2.4, "tiles": 24,
        "uv": "Rotate world XZ into tile tangent and radius. Use the same UV on both halves of a tile.",
        "tints": ["#FFE1AF", "#CE885C"], "seam": "#512337", "seamWidth": .032,
        "ringPositions": [.465, .535], "ringWidth": .045, "ring": "#B57836",
        "starPosition": .75, "starRadius": .19, "starInnerRatio": .46,
        "star": "#FFDF83", "starOutline": "#743B2C", "outlineWidth": .022,
        "inner": "#A51D32", "innerWidth": .15, "gold": "#F8BD50",
        "outerGoldWidth": .16, "ink": "#301C37", "outerInkWidth": .065,
        "layout": "Positions are fractions across RO-RI. Widths are metres. Gold touches the outer ink line. Point stars outwards. Antialias with fwidth."
    },
    "danger": {
        "sweep": {"colors": ["#FF580C", "#FFAC25"], "pulseHz": 1.5, "safeGain": .8},
        "countdown": {"colors": ["#C6072C", "#FF3822"], "pulseHz": 3.6, "safeGain": .55},
        "stripeAngleDeg": 45, "period": .64, "mix": .78, "pulseAdd": [.12, .42],
        "borderWidth": .15, "border": ["#35172B", "#FFF1AC"], "marchMps": 1.2,
        "majority": {"aboveFraction": .5, "safe": "#098659", "edge": "#74FFC6",
                     "safeMix": .66, "safeAdd": .36, "dangerGain": .70},
        "shader": "Stripe in wedge-local metres. Mix lit floor with stripe, add stripe times sinusoidal pulse. March border along radial cuts. Apply safeGain to unmarked floor. Above half, attenuate danger and replace safe dim with pine mix plus green emission and mint border."
    },
    "flaps": {"thickness": .2, "underside": "wood", "repeat": 2.4, "tint": "#552039",
              "edge": "goldleaf", "edgeRepeat": 1., "edgeTint": "#E2A34D",
              "top": "Lock closed-floor UV and polar coordinates to each door."},
    "skyDome": {"stopsY": [[-1, "#493965"], [0, "#FF9978"], [.18, "#AE608F"],
                           [.52, "#513782"], [1, "#122351"]],
                "aurora": "#54E9CA", "mix": .24,
                "shader": "Smoothstep between stops by ray.y. Gaussian ribbon exp(-((y-.36-.075*sin(3*azimuth+.12*t))/.065)^2)."},
    "clouds": {"height": -9, "base": "#8477B0", "puff": "#FFE0D7", "far": "#DE9BC1",
               "scales": [7, 2.8, 1.12], "weights": [.6, .28, .12], "farRange": [28, 65],
               "shader": "Mix base to puff by smoothstep(.28,.78,weighted value noise in world XZ), then fade to far by distance."},
    "lighting": {"sun": [-.6, .48, .64], "sunCol": "#FFDAAA", "sky": "#BCCFFF",
                 "ground": "#B16B89", "amb": .64, "fog": "#C491BB", "fogR": [36, 75],
                 "shader": "Sun points toward source. Hemispheric ambient with normal.y. Smoothstep distance fog."},
    "string": {"colors": ["#FFE099", "#FF4152", "#56FFCD", "#85B9FF", "#FFCA52"],
               "strength": 5, "sag": .16, "perSpan": 6, "radius": .058},
    "snowfall": "#E7F6FF"
}
IMAGES = {}
SPECS = {}
PROPS = {}
ANCHORS = {}
PARTS = {}
COL = None


def rgb(h):
    if not isinstance(h, str):
        return tuple(h)
    a = [int(h[i:i+2], 16) / 255 for i in (1, 3, 5)]
    return tuple(x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4 for x in a)


def rgba(h):
    return (*rgb(h), 1.)


def radial(a):
    return V((cos(a), sin(a), 0))


def pos(r, a, z):
    return radial(a)*r + Z*z


def prepare_maps(root, out):
    for name, directory in SETS.items():
        for suffix in ("d", "n", "orm"):
            stem = name + "_" + suffix
            base = os.path.join(root, directory, stem)
            path = next((base + ext for ext in (".png", ".jpg", ".jpeg")
                         if os.path.isfile(base + ext)), None)
            if path is None and suffix == "orm":
                # card sets ship no ORM: a flat one (AO 1, roughness 0.8, not metal) at the base map's size
                with Image.open(next(os.path.join(root, directory, name + "_d" + e) for e in (".png", ".jpg")
                                     if os.path.isfile(os.path.join(root, directory, name + "_d" + e)))) as d:
                    size = d.size
                os.makedirs(os.path.join(out, "_gen"), exist_ok=True)
                path = os.path.join(out, "_gen", stem + ".png")
                Image.new("RGB", size, (255, 204, 0)).save(path)
            if path is None:
                raise FileNotFoundError(base)
            im = bpy.data.images.load(path, check_existing=False)
            im.name = stem
            im.colorspace_settings.name = 'sRGB' if suffix == "d" else 'Non-Color'
            IMAGES[name, suffix] = im
            with Image.open(path) as src:
                card = name == "spruce_card" and suffix == "d"
                if card and 'A' not in src.getbands() and 'transparency' not in src.info:
                    raise ValueError("Missing spruce alpha in " + path)
                source = src.convert("RGBA" if card else "RGB")
                scale = min(1., 1024 / max(source.size))
                for tag, k in (("", scale), ("_512", scale/2)):
                    size = tuple(max(1, round(x*k)) for x in source.size)
                    dst = source.resize(size, Image.Resampling.LANCZOS)
                    if suffix == "n" and size != source.size:
                        n = np.asarray(dst, dtype=np.float32)/127.5 - 1.
                        n /= np.maximum(.0001, np.linalg.norm(n, axis=2, keepdims=True))
                        dst = Image.fromarray(np.clip(127.5*(n+1)+.5, 0, 255).astype(np.uint8))
                    file = os.path.join(out, "td_" + stem + tag + ".webp")
                    dst.save(file, "WEBP", quality=85 if suffix == "d" else 95,
                             lossless=suffix != "d", method=5, exact=True)
                    with Image.open(file) as check:
                        assert check.size == size and (not card or "A" in check.getbands())


def material(key, tex=None, tint="#FFFFFF", rough=.3, metal=0., glow=None,
             power=1., normal=.65, double=False, tile=1.):
    m = bpy.data.materials.new("TD_" + key)
    m.use_nodes = True
    card = tex == "spruce_card"
    m.use_backface_culling = not (double or card)
    nodes = m.node_tree.nodes
    link = m.node_tree.links.new
    bs = nodes.get("Principled BSDF")
    bs.inputs["Metallic"].default_value = metal
    bs.inputs["Roughness"].default_value = rough
    vc = nodes.new("ShaderNodeVertexColor")
    vc.layer_name = "Tint"

    def mul(src, other=None):
        mix = nodes.new("ShaderNodeMixRGB")
        mix.blend_type = "MULTIPLY"
        mix.inputs[0].default_value = 1
        link(src, mix.inputs[1])
        if other is None:
            mix.inputs[2].default_value = rgba(tint)
        else:
            link(other, mix.inputs[2])
        return mix.outputs[0]

    color = vc.outputs["Color"]
    if tex:
        def sample(k):
            t = nodes.new("ShaderNodeTexImage")
            t.image = IMAGES[tex, k]
            return t.outputs
        d = sample("d")
        color = mul(mul(d[0]), color)
        if card:
            test = nodes.new("ShaderNodeMath")
            test.operation = 'GREATER_THAN'
            test.inputs[1].default_value = .49999
            link(d["Alpha"], test.inputs[0])
            link(test.outputs[0], bs.inputs["Alpha"])
        nm = nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = normal
        link(sample("n")[0], nm.inputs["Color"])
        link(nm.outputs[0], bs.inputs["Normal"])
        sep = nodes.new("ShaderNodeSeparateColor")
        link(sample("orm")[0], sep.inputs[0])
        link(sep.outputs[1], bs.inputs["Roughness"])
        link(sep.outputs[2], bs.inputs["Metallic"])
        grp = bpy.data.node_groups.get("glTF Material Output")
        if grp is None:
            grp = bpy.data.node_groups.new("glTF Material Output", 'ShaderNodeTree')
            grp.interface.new_socket(name="Occlusion", in_out='INPUT', socket_type="NodeSocketFloat")
        ao = nodes.new("ShaderNodeGroup")
        ao.node_tree = grp
        link(sep.outputs[0], ao.inputs["Occlusion"])
    else:
        color = mul(color)
    link(color, bs.inputs["Base Color"])
    if glow:
        bs.inputs["Emission Color"].default_value = rgba(glow)
        bs.inputs["Emission Strength"].default_value = power
    SPECS[key] = dict(mat=m, tex=tex, tint=tint, rough=rough, metal=metal, glow=glow,
                      power=power, normal=normal, double=double or card, tile=tile)


def palette():
    material("enamel", "lacquer", normal=.32, tile=1.55)
    material("gilt", "goldleaf", normal=.43, tile=1.1)
    material("grain", "wood", normal=.52, tile=2.4)
    material("needles", "spruce_card", normal=.55)
    material("candy", "house_candy", tile=.69)
    material("snow", "snowpack", tile=1.55)
    material("ice", "ice", tile=1.8)
    material("parcel", "wrap_foil_silver", normal=.55, tile=.85)
    material("jewels", metal=.58, rough=.16)
    material("wick", glow="#FFD279", power=5, rough=.2)
    material("amber", glow="#FF831D", power=1.55, metal=.58, rough=.26)
    material("rose", glow="#EC245A", power=.68)
    material("dusk", glow="#652596", power=.44)


class Batch:
    def __init__(self, key):
        self.key = key
        self.tile = SPECS[key]["tile"]
        self.vertices, self.normals, self.colors, self.uv, self.faces = [], [], [], [], []

    def face(self, points, color="#FFFFFF", uv=None, normals=None):
        points = list(map(V, points))
        n = (points[1]-points[0]).cross(points[2]-points[0]).normalized()
        if n.length < .5:
            raise ValueError("Degenerate face in " + self.key)
        if uv is None:
            u = (points[1]-points[0]).normalized()
            v = n.cross(u)
            uv = [(p.dot(u)/self.tile, p.dot(v)/self.tile) for p in points]
        off = len(self.vertices)
        self.vertices.extend(points)
        self.normals.extend(normals if normals is not None else [n]*len(points))
        self.colors.extend([rgba(color)]*len(points))
        self.uv.extend(uv)
        self.faces.append(tuple(range(off, off+len(points))))

    def finish(self, collection):
        mesh = bpy.data.meshes.new(collection.name + "_" + self.key)
        mesh.from_pydata(self.vertices, [], self.faces)
        mesh.update()
        layer = mesh.uv_layers.new(name="UVMap")
        layer.uv.foreach_set("vector", np.asarray(self.uv, np.float32).ravel())
        col = mesh.color_attributes.new(name="Tint", type='FLOAT_COLOR', domain='POINT')
        col.data.foreach_set("color", np.asarray(self.colors, np.float32).ravel())
        mesh.color_attributes.active_color_index = 0
        mesh.polygons.foreach_set("use_smooth", np.ones(len(self.faces), dtype=np.bool_))
        mesh.normals_split_custom_set_from_vertices([tuple(v) for v in self.normals])
        mesh.materials.append(SPECS[self.key]["mat"])
        ob = bpy.data.objects.new(mesh.name, mesh)
        collection.objects.link(ob)
        return ob


def begin(name):
    global COL
    PARTS.clear()
    COL = bpy.data.collections.new("td_" + name)
    bpy.context.scene.collection.children.link(COL)
    return COL


def batch(key):
    if key not in PARTS:
        PARTS[key] = Batch(key)
    return PARTS[key]


def finish():
    for b in PARTS.values():
        b.finish(COL)
    bpy.context.view_layer.update()


def anchor(name, h):
    empty = bpy.data.objects.new(name, None)
    empty.location.z = h
    empty.empty_display_size = .12
    COL.objects.link(empty)
    ANCHORS[name] = dict(file=COL.name + ".glb", position=[0, h, 0])


def lathe(key, profile, sides, col="#FFFFFF", at=O, axis=Z, phase=0., panels=None):
    """Boundary runs bottom to top on outside, top to bottom on inside."""
    b = batch(key)
    axis = V(axis).normalized()
    u = axis.orthogonal().normalized() if abs(axis.x) > .99 else (X - axis*axis.x).normalized()
    v = axis.cross(u)
    dirs = [u*cos(phase+tau*i/sides)+v*sin(phase+tau*i/sides) for i in range(sides)]
    height = 0.
    for (r, z), (s, w) in zip(profile, profile[1:]):
        dh = math.hypot(s-r, w-z)
        for i, d in enumerate(dirs):
            e = dirs[(i+1) % sides]
            pts = [at+d*r+axis*z, at+e*r+axis*z, at+e*s+axis*w, at+d*s+axis*w]
            ns = [(q*(w-z)+axis*(r-s)).normalized() for q in (d, e, e, d)]
            step = tau * (r+s)*.5 / sides
            # Scale the slanted hems locally to avoid stretching a whole panel near a tip.
            uv = [(i*step, height), ((i+1)*step, height),
                  ((i+1)*step, height+dh), (i*step, height+dh)]
            if abs(w-z) < .000001 or not r or not s:
                uv = [(p.dot(u), p.dot(v)) for p in pts]
            elif max(r,s) > 1.22*min(r,s):
                width = sin(pi/sides)
                uv = [(-r*width,height),(r*width,height),(s*width,height+dh),(-s*width,height+dh)]
            if r == 0 or s == 0:
                j = 1 if not r else 3
                for a in (pts, ns, uv):
                    a.pop(j)
            b.face(pts, panels[i % len(panels)] if panels else col,
                   [(a/b.tile, c/b.tile) for a, c in uv], ns)
        height += dh


def ball(key, center, r, color="#FFFFFF", n=8, k=4, stretch=1.):
    rings = [[V(center)-Z*r*stretch]*n]
    for j in range(1, k):
        a = pi*(j/k-.5)
        rings.append([V(center)+pos(r*cos(a), tau*i/n, r*stretch*sin(a)) for i in range(n)])
    rings.append([V(center)+Z*r*stretch]*n)
    b = batch(key)
    for j in range(k):
        for i in range(n):
            ix = [(j,i), (j,i+1), (j+1,i+1), (j+1,i)]
            if j == 0:
                ix.pop(0)
            if j == k-1:
                ix.pop()
            pts = [rings[h][l%n] for h,l in ix]
            ns = [p-V(center) for p in pts]
            for normal in ns:
                normal.z /= stretch**2
                normal.normalize()
            b.face(pts, color, [(l/n*tau*r/b.tile, h/k*pi*r/b.tile) for h,l in ix], ns)


def block(key, center, dims, col="#FFFFFF", angle=0., frame=None):
    axes = frame or (radial(angle), radial(angle+pi/2), Z)
    a, b, c = (p*d*.5 for p,d in zip(axes, dims))
    for x,y,z in ((a,b,c),(b,c,a),(c,a,b)):
        for sign in (1,-1):
            p = V(center)+z*sign
            batch(key).face([p-x-y*sign,p+x-y*sign,p+x+y*sign,p-x+y*sign], col)


def cord(key, points, radius, col="#FFFFFF", n=5):
    """Parallel transport an open tube. Ends terminate inside neighbouring solids."""
    b = batch(key)
    pts = list(map(V, points))
    rings = []
    arc = [0.]
    for i,p in enumerate(pts):
        t = (pts[min(i+1,len(pts)-1)]-pts[max(0,i-1)]).normalized()
        if i:
            arc.append(arc[-1]+(p-pts[i-1]).length)
            u = (u-t*u.dot(t)).normalized()
        else:
            u = t.orthogonal().normalized()
        v = t.cross(u)
        rings.append([u*cos(tau*l/n)+v*sin(tau*l/n) for l in range(n)])
    for i in range(len(pts)-1):
        for j in range(n):
            ij = [(i,j),(i,j+1),(i+1,j+1),(i+1,j)]
            ns = [rings[a][l%n] for a,l in ij]
            b.face([pts[a]+q*radius for (a,l),q in zip(ij,ns)], col,
                   [(tau*radius*l/n/b.tile, arc[a]/b.tile) for a,l in ij], ns)


# The lower hems overlap. Each tip is a little higher on one side of its bough.
TIERS = [(2.00,.88,2.42,64), (1.71,1.61,3.01,56), (1.38,2.32,3.64,48),
         (1.04,3.00,4.19,40), (.715,3.64,4.73,32)]


def skirt(key, p, radius, h, n, phase, colors):
    b = batch(key)
    rows = []
    for ratio, lift, ripple in ((.84,.035,.6), (1.,0.,1.), (.63,.41,.5)):
        row = []
        for i in range(n):
            tooth = (i % 2) + .14*sin(i*6*pi/n)
            row.append(p + pos(radius*ratio*(1.-.105*tooth*ripple),
                               phase+i*tau/n, h*(lift+.104*tooth*ripple)))
        rows.append(row)
    for i in range(n):
        j = (i+1)%n
        a,c,d = (row[i] for row in rows)
        e,f,g = (row[j] for row in rows)
        b.face([p+Z*.16*h,e,a], colors[0])
        b.face([a,e,f,c], colors[0])
        b.face([c,f,g,d], colors[1+i%2])
        b.face([d,g,p+Z*h], colors[2])


def pillar():
    anchor("StarAnchor", 5.02)
    lathe("enamel", [(0,0),(2.2,0),(2.2,.62),(0,.62)], 64, "#EB1834")
    lathe("gilt", [(2.19,.55),(2.245,.59),(2.245,.665),(2.16,.735),
                    (1.89,.78),(1.70,.86),(0,.86)], 64)
    lathe("gilt", [(2.195,.025),(2.225,.052),(2.225,.132),(2.195,.155)], 64)
    for i in range(24):
        a = tau*i/24
        ball("gilt",pos(2.19,a,.355),.116,n=6,k=3)
        if i%2 == 0:
            ball("wick",pos(2.195,a+pi/24,.355),.052,n=4,k=2)
    # Gilded scallops connect alternating pairs of brass bosses.
    for j in range(12):
        points = [pos(2.212, tau*(j+i/6)/12, .36-.155*sin(pi*i/6)) for i in range(7)]
        cord("gilt",points,.023,n=3)
    rng = random.Random(923)
    for j,(r,z,top,n) in enumerate(TIERS):
        phase = j*.51
        skirt("grain", Z*z, r, top-z, n, phase,
              ["#083128","#127458","#258B62"])
        # Two ranks of branches pitch out and down. The branch tips clear the skirt.
        for row in (0,1):
            count = n//2 if not row else n//2-3
            for i in range(count):
                a = phase+tau*(i+.5*row)/count + rng.uniform(-.035,.035)
                tang = radial(a+pi/2)
                t = row*.29 + rng.uniform(-.025,.045)
                tip = pos(r*(1.04-t),a,z+t*(top-z)-.09)
                root = pos(r*(.59-t),a,z+(t+.49)*(top-z))
                w = (.36 if not row else .32)*(.55+.225*r)
                v = (tang + Z*rng.uniform(-.34,.34)).normalized()*w
                batch("needles").face([tip-v,tip+v,root+v,root-v],
                                       "#FFFFFF", [(0,0),(1,0),(1,1),(0,1)])
    # Climb one turn per tier. The last few samples curl onto the next
    # ledge, so the strand remains continuous across the changing radius.
    path = []
    for j,(r,z,top,n) in enumerate(TIERS):
        for i in range(28):
            t = i/28
            a = 1.4+tau*(j+t)
            u = .095+.365*t-.055*sin(3*tau*t)
            h = z+u*(top-z)
            reach = r*(1-u)+.107
            if j < 4:
                rr,zz,tt,_ = TIERS[j+1]
                blend = max(0.,(t-.75)*4.)
                reach += (rr*.905+.107-reach)*blend
                h += (zz+.095*(tt-zz)-h)*blend
            path.append(pos(reach,a,h))
        count = [15,12,10,8,6][j]
        for i in range(count):
            p = path[28*j+int(28*i/count)]
            ball("wick",p+V((p.x,p.y,0)).normalized()*.045, .066 if j<3 else .054,n=5,k=2)
        start = 1.4+j*1.75
        for i in range([11,9,8,6,4][j]):
            a = start+tau*i/[11,9,8,6,4][j]
            u = .085+.045*sin(i*1.7)
            size = [.171,.158,.141,.122,.10][j]*(1.+rng.uniform(-.08,.08))
            p = pos(r*(1-u)+.061,a,z+u*(top-z))
            key, tint = [("jewels","#FF1231"),("gilt","#FFEA97"),
                         ("jewels","#307EFF"),("jewels","#FCFCFF"),
                         ("jewels","#EF1638")][(i+j*2)%5]
            ball(key,p,size,tint,n=8,k=4)
            lathe("gilt",[(size*.32,size*.86),(size*.32,size*1.21),(0,size*1.21)],5,at=p)
    path.append(pos(.32,1.4,4.32))
    cord("gilt",path,.049,n=5)
    ball("wick",path[-1],.065,n=5,k=2)
    lathe("gilt",[(.068,4.56),(.046,4.94),(0,4.94)],10)


def star():
    # Faces of the folded star are mirrored across Blender Y.
    def ring(r, depth):
        return [V((cos(a)*r*s, depth, sin(a)*r*s))
                for i in range(10) for a,s in [(pi/2+i*pi/5, .485 if i%2 else 1.)]]
    for sign in (-1,1):
        edge, bevel, inset = [ring(r,sign*y) for r,y in ((.656,.064),(.594,.111),(.31,.174))]
        for i in range(10):
            j = (i+1)%10
            def facet(k, vertices, color="#FFFFFF"):
                batch(k).face(vertices if sign == -1 else vertices[::-1], color)
            facet("gilt",[edge[i],edge[j],bevel[j],bevel[i]])
            facet("gilt",[bevel[i],bevel[j],inset[j],inset[i]],"#FFE486" if i%2 else "#FFFFFF")
            facet("wick",[inset[i],inset[j],Y*sign*.208])
            if not i%2:
                ball("wick",bevel[i]*.76+Y*sign*.061,.036,n=5,k=2)
    f,b = ring(.656,-.064),ring(.656,.064)
    for i in range(10):
        j = (i+1)%10
        batch("gilt").face([f[i],b[i],b[j],f[j]],"#FFBD57")


def post():
    anchor("BulbAnchor",.63)
    lathe("gilt",[(0,0),(.15,0),(.15,.073),(.11,.113),(.09,.115)],10)
    lathe("candy",[(.098,.09),(.098,.641)],12)
    lathe("gilt",[(.099,.565),(.128,.588),(.128,.64),(.074,.678)],10)
    ball("gilt",Z*.757,.151,n=10,k=5)
    ball("wick",Z*.903,.042,n=5,k=2)


def gear(center, radius, teeth, phase):
    # Raised teeth and gilt wheel on a luminous bearing.
    lathe("gilt",[(radius,-.155),(radius,0),(radius*.38,0)],teeth,at=center,phase=phase)
    lathe("amber",[(radius*.39,-.05),(radius*.39,.047),(0,.047)],8,at=center)
    lathe("gilt",[(radius*.25,-2.3),(radius*.25,-.05)],8,at=center)
    for i in range(teeth):
        a = phase+tau*i/teeth
        block("amber",center+pos(radius*1.015,a,-.065),
              (radius*.235, radius*.265, .13), "#FFBD33", a)


def box():
    # 48 facets, alternating scarlet staves and inlaid longitudinal ribs.
    reds = ["#D91233","#D91233","#9C1334","#9C1334"]
    lathe("enamel",[(7.72,-2.5),(8.16,-.77),(8.16,-.08)],48,panels=reds)
    lathe("gilt",[(8.12,-.24),(8.42,-.13),(8.42,.025),(8.34,.08),
                  (8.03,.08),(8.,.025),(8.,-.32)],48)
    lathe("gilt",[(8.07,-.91),(8.235,-.81),(8.235,-.675),(8.14,-.59)],48)
    lathe("gilt",[(7.62,-2.7),(7.85,-2.52),(7.85,-2.35),(7.73,-2.29)],48)
    lathe("enamel",[(5.46,-7.58),(7.18,-4.92),(7.72,-2.5)],48,
          panels=["#702356","#702356","#982047","#982047"])
    lathe("enamel",[(.43,-12.13),(3.24,-10.2),(5.46,-7.58)],48,
          panels=["#281D54","#281D54","#412264","#412264"])
    lathe("gilt",[(5.31,-7.78),(5.55,-7.6),(5.54,-7.45)],48)
    lathe("gilt",[(0,-12.6),(.55,-12.16),(.61,-11.99),(.46,-11.96)],24)
    for j in range(12):
        a = j*tau/12
        path = [(8.17,-.78),(7.735,-2.5),(7.20,-4.92),(5.48,-7.58),
                (3.26,-10.2),(.44,-12.13)]
        for (r,z),(s,w) in zip(path,path[1:]):
            batch("gilt").face([pos(s,a-.011,w),pos(s,a+.011,w),pos(r,a+.011,z),pos(r,a-.011,z)])
        # Lozenges on the neck band.
        ball("gilt",pos(8.15,a+pi/12,-.419),.168,n=5,k=2)
    # Pit shell winds inward. Full surface coverage even without scene lighting.
    lathe("amber",[(8.,-.32),(7.93,-.88)],48,"#DF811B")
    lathe("rose",[(7.93,-.88),(7.47,-2.45),(6.94,-4.9)],48,"#921238")
    lathe("dusk",[(6.94,-4.9),(5.26,-7.36),(1.86,-7.36)],48,"#321953")
    lathe("rose",[(5.15,-7.34),(4.91,-7.34)],40)
    lathe("grain",[(1.90,-7.36),(2.14,-.008),(0,-.008)],32,"#542039")
    lathe("amber",[(1.98,-6.83),(2.08,-6.62),(2.08,-6.45)],32)
    lathe("rose",[(2.115,-2.74),(2.115,-2.49)],32)
    # Pinned barrel across the near chord. The long teeth project toward the viewer.
    c = V((0,-4.46,-4.75))
    lathe("gilt",[(0,-2.66),(.73,-2.66),(.73,2.66),(0,2.66)],16,at=c,axis=X)
    for offset in (-2.44,-1.47,0,1.47,2.44):
        lathe("amber",[(.78,offset-.064),(.78,offset+.064)],12,at=c,axis=X)
    for i in range(15):
        angle = (i*5%9-4)*.29
        p = c + X*((i-7)*.301)+V((0,.79*sin(angle),.79*cos(angle)))
        block("amber",p,(.117,.14,.203),"#FFC451",frame=(X,Y*cos(angle)-Z*sin(angle),Z*cos(angle)+Y*sin(angle)))
    block("gilt",(0,-5.93,-4.26),(4.92,.36,.34))
    for i in range(13):
        block("amber" if i%3==0 else "gilt", ((i-6)*.342,-5.38,-4.04),
              (.215,1.26-.029*i,.113))
    # Recessed axle supports and the deep fixed bed below the comb.
    block("enamel",(0,-4.73,-6.54),(4.55,1.71,1.62),"#651637")
    for x in (-2.4,2.4):
        block("gilt",(x,-4.51,-5.87),(.32,1.19,2.6))
    gear(V((.3,4.46,-5.65)),1.48,12,.1)
    gear(V((-4.47,.13,-5.18)),1.36,10,.22)
    gear(V((4.43,-.24,-5.42)),1.43,10,.13)


def floe(seed):
    rng = random.Random(331+seed)
    n = 16
    def ring(r,h,dr,dz,phase):
        return [pos(r+rng.uniform(-dr,dr), tau*i/n+phase, h+rng.uniform(-dz,dz)) for i in range(n)]
    rings = [ring(.52,-1.79,.23,.28,.14),ring(1.26,-1.13,.24,.24,-.04),
             ring(1.67,-.48,.13,.12,.025),ring(1.81,-.29,.105,.13,0),
             ring(1.75,-.095,.09,.038,0),ring(1.54,0,.07,0,0)]
    for i in range(n):
        j = (i+1)%n
        tint = rng.choice(["#4586B9","#667DC6","#82CFEC","#9579CB"])
        batch("ice").face([V((.13,-.22,-2.31)),rings[0][j],rings[0][i]],tint)
        for k,(a,b) in enumerate(zip(rings,rings[1:])):
            key = "ice" if k<2 else "snow"
            color = tint if k<2 else ("#BCCEF9" if k==2 else "#FFFFFF")
            batch(key).face([a[i],a[j],b[j]],color)
            batch(key).face([a[i],b[j],b[i]],color)
        batch("snow").face([O,rings[-1][i],rings[-1][j]])
        if i%2:
            p = rings[3][i]
            lathe("ice", [(0,-rng.uniform(.42,.91)),(.13,-.035),(0,.06)],5,"#BCF6FF",p)
    # Broken rim of wind-packed snow.
    for i in range(7):
        a = tau*(i+.15*seed)/7
        ball("snow",pos(1.432,a,-.038),rng.uniform(.21,.33),n=7,k=4,stretch=.54)


def gift(p, size, angle, color, ribbon, bow=True):
    x,y = radial(angle),radial(angle+pi/2)
    w,d,h = size
    c = V(p)+Z*h*.5
    block("parcel",c,size,color,angle)
    block("parcel",c+Z*h*.414,(w*1.046,d*1.046,h*.189),color,angle)
    # Full wrap around the lid and down all four faces.
    for j,(a,b) in enumerate(((.16*w,1.055*d),(1.055*w,.16*d))):
        block("gilt",c+Z*(.005+.003*j),(a,b,h+.024),ribbon,angle)
    if not bow:
        return
    top = c+Z*(h*.5+.05)
    for sign in (-1,1):
        pts = [top + x*(w*sign*s)+Z*(w*t)
               for s,t in [(0,0),(.2,.019),(.315,.092),(.288,.195),(.165,.159),(0,.012)]]
        cord("gilt",pts,w*.043,ribbon,5)
    ball("gilt",top,w*.106,ribbon,n=6,k=3)
    for sign in (-1,1):
        tail = [top, top+(x*sign-y)*(.18*w), top+x*(sign*.255*w)-y*(.51*d),
                top+x*(sign*.26*w)-y*(.56*d)-Z*(h*.235)]
        cord("gilt",tail,.045*w,ribbon,n=4)


def island_a():
    floe(1)
    gift((0,.08,0),(1.61,1.32,.76),-.15,"#0C9F91","#FFF0B2",False)
    gift((-.12,.08,.78),(1.24,1.08,.72),.18,"#EE1036","#FFCE68",False)
    gift((0,.04,1.52),(.84,.76,.67),-.16,"#3671FE","#FFF4C7")
    # Bright little gilt stars on the master parcel's front ribbon.
    for i in (-1,1):
        p = V((0,.08,.37))+radial(-.15)*(.49*i)-radial(-.15+pi/2)*.669
        pts = [p+(radial(-.15)*sin(a)+Z*cos(a))*(.18 if j%2==0 else .083)
               for j in range(10) for a in [j*tau/10]]
        for j in range(10):
            batch("gilt").face([p,pts[(j+1)%10],pts[j]])
    # A leaning candy stick tucked into the stack.
    cord("candy",[V((x,-.65,z)) for x,z in [(.96,-.09),(1.21,1.52),(1.19,1.69),
         (1.09,1.79),(.92,1.8),(.78,1.69),(.77,1.55)]],.081,n=8)
    ball("candy",(.77,-.65,1.55),.081,n=8,k=3)


def island_b():
    floe(2)
    c = V((-.32,.31,0))
    lathe("gilt",[(.164,-.04),(.128,.58)],9,"#BD7C34",c)
    for i,(r,z,h,n) in enumerate([(1.09,.22,1.46,28),(.86,.94,1.26,24),(.62,1.61,1.26,20)]):
        skirt("ice",c+Z*z,r,h,n,.36*i,["#082A38","#096357","#167C72"])
        skirt("snow",c+Z*(z+.21),r*.933,h-.122,n,.36*i,
              ["#ADC9F1","#FEFFFF","#E7F4FF"])
        for j in range(6):
            ball("wick",c+pos(r*.926,j*tau/6+.36*i,z+.165),.059,n=4,k=2)
    gift((.59,-.72,0),(.79,.72,.74),-.18,"#FB1636","#FFE375")
    ball("gilt",c+Z*2.98,.159,n=8,k=4)


def island_c():
    floe(3)
    p = V((-.2,.34,0))
    lathe("enamel",[(.31,0),(.31,.16),(.17,.32),(.091,1.75),(.34,1.93)],10,"#153954",p)
    lathe("gilt",[(.29,.14),(.31,.205),(.091,.384)],10,at=p)
    lathe("gilt",[(.12,1.66),(.39,1.87),(.39,1.99),(.32,2.)],8,at=p)
    lathe("wick",[(.27,1.98),(.351,2.71)],6,at=p)
    for j in range(6):
        a = tau*j/6
        cord("gilt",[p+pos(.281,a,1.97),p+pos(.371,a,2.72)],.041,n=5)
    lathe("enamel",[(0,2.67),(.54,2.67),(.54,2.76),(.105,3.08)],8,"#D31136",p)
    lathe("snow",[(.56,2.747),(.54,2.823),(0,3.172)],8,at=p)
    ball("gilt",p+Z*3.18,.109,n=8,k=4)
    gift((-.68,-.58,0),(.84,.88,.56),.26,"#DD1738","#FFFFA1")
    gift((.55,-.36,0),(.97,.83,.87),-.25,"#006CBF","#FFD682")


def parse_glb(path):
    with open(path, "rb") as f:
        data = f.read()
    magic, version, length = struct.unpack_from("<4sII",data)
    assert magic == b"glTF" and version == 2 and length == len(data)
    chunks = {}
    offset = 12
    while offset < length:
        n, name = struct.unpack_from("<I4s", data, offset)
        assert n % 4 == 0 and offset+8+n <= length
        chunks[name] = data[offset+8:offset+8+n]
        offset += 8+n
    return json.loads(chunks[b"JSON"]), chunks[b"BIN\0"]


def chunk(name, data, pad):
    data += pad*((-len(data))%4)
    return struct.pack("<I4s",len(data),name)+data


def externalize(path, keys):
    doc, raw = parse_glb(path)
    # Blender can bake node combinations to arbitrarily named intermediate images.
    # Rebuild textures from our material registry, never from exporter filename guesses.
    drop = {im["bufferView"] for im in doc.get("images",[]) if "bufferView" in im}
    new, remap, binary = [], {}, bytearray()
    for i, view in enumerate(doc["bufferViews"]):
        if i in drop:
            continue
        assert view["buffer"] == 0
        start, n = view.get("byteOffset",0), view["byteLength"]
        binary.extend(b"\0"*((-len(binary))%4))
        remap[i] = len(new)
        new.append(dict(view, byteOffset=len(binary)))
        binary.extend(raw[start:start+n])
    for a in doc["accessors"]:
        for ref in [a, *[a["sparse"][k] for k in ("indices","values") if "sparse" in a]]:
            if "bufferView" in ref:
                ref["bufferView"] = remap[ref["bufferView"]]
    doc["bufferViews"] = new
    doc["buffers"] = [{"byteLength":len(binary)}]
    doc.pop("samplers", None)
    doc["images"], doc["textures"] = [], []
    tex_ids = {}
    used = set()
    required = set()

    def texture(name, suffix):
        uri = "td_" + name + "_" + suffix + ".webp"
        if uri not in tex_ids:
            index = len(doc["images"])
            tex_ids[uri] = index
            doc["images"].append(dict(uri=uri, mimeType="image/webp"))
            doc["textures"].append({"extensions":{"EXT_texture_webp":{"source":index}}})
            required.add("EXT_texture_webp")
        return {"index":tex_ids[uri]}

    by_name = {SPECS[k]["mat"].name:k for k in keys}
    materials = []
    for src in doc["materials"]:
        key = by_name[src["name"]]
        spec = SPECS[key]
        pbr = {"baseColorFactor":rgba(spec["tint"])}
        mat = {"name":src["name"], "doubleSided":spec["double"], "pbrMetallicRoughness":pbr}
        name = spec["tex"]
        if name:
            used.add(name)
            pbr["baseColorTexture"] = texture(name,"d")
            pbr["metallicRoughnessTexture"] = texture(name,"orm")
            mat["occlusionTexture"] = texture(name,"orm")
            mat["normalTexture"] = dict(texture(name,"n"), scale=spec["normal"])
            if name == "spruce_card":
                mat.update(alphaMode="MASK",alphaCutoff=.5)
        else:
            pbr.update(metallicFactor=spec["metal"],roughnessFactor=spec["rough"])
        if spec["glow"]:
            mat["emissiveFactor"] = [v*min(1,spec["power"]) for v in rgb(spec["glow"])]
            if spec["power"] > 1:
                mat["extensions"] = {"KHR_materials_emissive_strength":{"emissiveStrength":spec["power"]}}
        materials.append(mat)
    doc["materials"] = materials
    if not used:
        doc.pop("textures")
        doc.pop("images")
    # All geometry is ordinary float attributes and unsigned integer indices.
    # There are no compressed geometry or scene extensions in this export.
    extensions = set(required)
    if any("extensions" in m for m in materials):
        extensions.add("KHR_materials_emissive_strength")
    doc["extensionsUsed"] = sorted(extensions)
    if required:
        doc["extensionsRequired"] = sorted(required)
    else:
        doc.pop("extensionsRequired",None)
    meta = json.dumps(doc,ensure_ascii=False,separators=(",",":"),allow_nan=False).encode("utf8")
    payload = chunk(b"JSON",meta,b" ")+chunk(b"BIN\0",bytes(binary),b"\0")
    with open(path,"wb") as f:
        f.write(struct.pack("<4sII",b"glTF",2,len(payload)+12))
        f.write(payload)
    return sorted(used)


def inspect_glb(path, name, sets, expected):
    doc, binary = parse_glb(path)
    assert not any(k in doc for k in ("animations","cameras","skins"))
    assert len(doc["materials"]) == len(PARTS) <= 6
    for view in doc["bufferViews"]:
        assert view["byteOffset"]%4 == 0
        assert view["byteOffset"]+view["byteLength"] <= doc["buffers"][0]["byteLength"] <= len(binary)
    for im in doc["images"]:
        assert set(im) == {"uri","mimeType"} and im["mimeType"] == "image/webp"
        assert os.path.isfile(os.path.join(os.path.dirname(path),im["uri"]))
    nodes = {n["name"]:n for n in doc["nodes"] if "name" in n}
    for k,info in ANCHORS.items():
        if info["file"] == os.path.basename(path):
            assert np.allclose(nodes[k].get("translation",[0,0,0]),info["position"])
    for node in doc["nodes"]:
        if "mesh" in node:
            assert "matrix" not in node and np.allclose(node.get("translation",[0]*3),0)
            assert np.allclose(node.get("scale",[1]*3),1) and np.allclose(node.get("rotation",[0,0,0,1]),[0,0,0,1])
    tri, vert, lo, hi = 0,0,[],[]
    draws = set()
    for mesh in doc["meshes"]:
        for prim in mesh["primitives"]:
            assert prim.get("mode",4) == 4
            assert prim["material"] not in draws
            draws.add(prim["material"])
            attr = prim["attributes"]
            assert "COLOR_0" in attr and "NORMAL" in attr
            if "normalTexture" in doc["materials"][prim["material"]]:
                assert "TEXCOORD_0" in attr
            pos_acc = doc["accessors"][attr["POSITION"]]
            vert += pos_acc["count"]
            lo.append(pos_acc["min"])
            hi.append(pos_acc["max"])
            count = doc["accessors"][prim["indices"]]["count"] if "indices" in prim else pos_acc["count"]
            assert count%3 == 0
            tri += count//3
    if tri != expected or tri > LIMITS[name]:
        raise ValueError(f"{name}: {tri} triangles, expected {expected}, limit {LIMITS[name]}")
    return dict(file=os.path.basename(path),triangles=tri,vertices=vert,
                bounds={"min":np.min(lo,axis=0).round(5).tolist(),"max":np.max(hi,axis=0).round(5).tolist()},
                textureSets=sets, materials=len(draws))


def export(name,out):
    finish()
    path = os.path.join(out,COL.name+".glb")
    bpy.ops.object.select_all(action='DESELECT')
    for ob in COL.objects:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = next(ob for ob in COL.objects if ob.type == "MESH")
    options = dict(filepath=path,export_format='GLB',use_selection=True,
                   export_yup=True,export_apply=True,export_texcoords=True,
                   export_normals=True,export_tangents=True,export_materials='EXPORT',
                   export_image_format='AUTO',export_cameras=False,export_lights=False,
                   export_animations=False, export_skins=False,export_morph=False,
                   export_vertex_color='ACTIVE', export_all_vertex_colors=False,
                   export_colors=True,export_draco_mesh_compression_enable=False,
                   export_unused_images=False,export_hierarchy_flatten_objs=False)
    props = bpy.ops.export_scene.gltf.get_rna_type().properties
    args = {k:v for k,v in options.items() if k in props}
    if 'export_vertex_color' in args and 'ACTIVE' not in props['export_vertex_color'].enum_items.keys():
        args.pop('export_vertex_color')
    result = bpy.ops.export_scene.gltf(**args)
    if 'FINISHED' not in result:
        raise RuntimeError("GLB export failed: " + path)
    sets = externalize(path, PARTS)
    expected = sum(len(face)-2 for b in PARTS.values() for face in b.faces)
    return inspect_glb(path,name,sets,expected)


def mock_floor(ro):
    spec = LOOK["floor"]
    for i in range(24):
        # The first six sectors form the near quarter. Each group of three
        # shares one transform, including the trim, stamps, seams and edges.
        a = -3*pi/4+i*pi/12
        step = pi/12
        mid = a+step/2
        rot = Matrix.Identity(3)
        if i < 6:
            rot = Matrix.Rotation(radians(-60 if i<3 else 60),3,
                                  radial(-3*pi/4 if i<3 else -pi/4))
        u,v = radial(mid+pi/2),radial(mid)

        def face(k, pts, color):
            uv = None
            if k=="grain":
                uv = [(p.dot(u)/2.4, p.dot(v)/2.4) for p in pts]
            batch(k).face([rot @ p for p in pts],color,uv)

        def band(k, r, s, z, color):
            for j in range(6):
                t = a+j*step/6
                w = t+step/6
                pts = [pos(r,t,z),pos(s,t,z),pos(s,w,z),pos(r,w,z)]
                face(k,pts if z>=0 else pts[::-1],color)

        band("grain",RI,ro,0,spec["tints"][i%2])
        band("grain",RI,ro,-.2,LOOK["flaps"]["tint"])
        for r,sign in ((RI,-1),(ro,1)):
            for j in range(6):
                t = a+j*step/6
                w = t+step/6
                face("gilt",[pos(r,t,-.2),pos(r,w,-.2),pos(r,w,0),pos(r,t,0)][::sign],
                     LOOK["flaps"]["edgeTint"])
        for t,sign in ((a,1),(a+step,-1)):
            face("gilt",[pos(RI,t,-.2),pos(ro,t,-.2),pos(ro,t,0),pos(RI,t,0)][::sign],
                 LOOK["flaps"]["edgeTint"])
            tangent = radial(t+pi/2)*sign*.016
            l,h = pos(RI,t,.006),pos(ro,t,.006)
            face("paint",[l,h,h+tangent,l+tangent][::sign],spec["seam"])
        band("enamel",RI,RI+.15,.003,spec["inner"])
        band("gilt",ro-.225,ro-.065,.003,spec["gold"])
        band("paint",ro-.065,ro,.003,spec["ink"])
        for frac in spec["ringPositions"]:
            r = RI+(ro-RI)*frac
            band("gilt",r-.0225,r+.0225,.004,spec["ring"])
        for k, radius, h, col in (("paint",.212,.005,spec["starOutline"]),("gilt",.19,.007,spec["star"])):
            p = pos(RI+.75*(ro-RI),mid,h)
            pts = [p+radial(mid+j*tau/10)*radius*(.46 if j%2 else 1.) for j in range(10)]
            for j in range(10):
                face(k,[p,pts[j],pts[(j+1)%10]],col)


def instance(name, p, angle=0., scale=1.):
    for ob in PROPS[name].objects:
        if ob.type=="MESH":
            clone = bpy.data.objects.new("preview_"+name,ob.data)
            clone.location = p
            clone.rotation_euler.z = angle
            clone.scale = (scale,)*3
            COL.objects.link(clone)


def mock():
    ro = 8.8
    for c in PROPS.values():
        c.hide_render = True
    begin("mock")
    material("paint",rough=.41)
    instance("box",O,scale=1.1)
    instance("pillar",O)
    instance("star",Z*ANCHORS["StarAnchor"]["position"][1])
    mock_floor(ro)
    for i in range(16):
        a = -pi/4+(i+.5)*1.5*pi/16
        p = pos([4.55,7.35,5.97,3.75,6.81][i%5],a,0)
        tint = ["#EA3899","#009BF1","#FFAD0D","#4BE24C","#892DFF","#FF5731"][i%6]
        lathe("paint",[(0,0),(.2,.03),(.305,.19),(.305,.91),(.23,1.04),(0,1.08)],12,tint,p)
        ball("paint",p+Z*1.095,.405,tint,n=16,k=8)
        for dx in (-.13,.13):
            ball("paint",p+V((dx,-.368,1.167)),.041,"#211B42",n=8,k=4,stretch=1.6)
    string = LOOK["string"]
    for i,col in enumerate(string["colors"]):
        material("lamp"+str(i),glow=col,power=string["strength"])
    count = round(tau*(ro+.24)/2.4)
    for i in range(count):
        p,q = (pos(ro+.24,tau*j/count,.63) for j in (i,i+1))
        instance("post",p-Z*.63)
        def sag(t):
            return p.lerp(q,t)-Z*(4*t*(1-t)*string["sag"])
        cord("paint",[sag(j/12) for j in range(13)],.017,"#23182C",n=5)
        for j in range(6):
            ball("lamp"+str((6*i+j)%5),sag((j+.5)/6),string["radius"],n=8,k=4)
    for i in range(7):
        a = radians([2,48,92,143,184,224,319][i])
        p = pos(ro+[5.3,7.2,9.8,6.3,5.7,7.6,7.1][i],a,-[3.6,3.2,4.7,3.5,3.1,5.2,4.7][i])
        instance("island_"+"abc"[i%3],p,a-pi/2,[1.03,1.21,.93,1.27,1.15,.86,1.09][i])
    finish()


def gradient(nodes, stops):
    r = nodes.new("ShaderNodeValToRGB")
    ramp = r.color_ramp
    ramp.interpolation = "EASE"
    ramp.elements.remove(ramp.elements[1])
    for i,(v,h) in enumerate(stops):
        e = ramp.elements.new(v) if i else ramp.elements[0]
        e.position = v
        e.color = rgba(h)
    return r


def backdrop(scene):
    world = bpy.data.worlds.new("Christmas blue hour")
    scene.world = world
    world.use_nodes = True
    nodes = world.node_tree.nodes
    link = world.node_tree.links.new
    bg = nodes.get("Background")
    tc = nodes.new("ShaderNodeTexCoord")
    sep = nodes.new("ShaderNodeSeparateXYZ")
    link(tc.outputs["Normal"],sep.inputs[0])
    m = nodes.new("ShaderNodeMath")
    m.operation = 'MULTIPLY_ADD'
    m.inputs[1].default_value = -.5
    m.inputs[2].default_value = .5
    link(sep.outputs[2],m.inputs[0])
    ramp = gradient(nodes,[((y+1)/2,col) for y,col in LOOK["skyDome"]["stopsY"]])
    link(m.outputs[0],ramp.inputs[0])
    mix = nodes.new("ShaderNodeMixRGB")
    mix.inputs[1].default_value = rgba(LOOK["lighting"]["sky"])
    lightpath = nodes.new("ShaderNodeLightPath")
    link(lightpath.outputs["Is Camera Ray"],mix.inputs[0])
    link(ramp.outputs[0],mix.inputs[2])
    link(mix.outputs[0],bg.inputs[0])
    bg.inputs[1].default_value = .67

    clouds = LOOK["clouds"]
    mesh = bpy.data.meshes.new("Cloud plane")
    mesh.from_pydata([(x,y,-9) for x,y in [(-250,-250),(250,-250),(250,250),(-250,250)]],[],[(0,1,2,3)])
    ob = bpy.data.objects.new(mesh.name,mesh)
    COL.objects.link(ob)
    mat = bpy.data.materials.new("Cloud sea")
    mesh.materials.append(mat)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    link = mat.node_tree.links.new
    bs = nodes.get("Principled BSDF")
    noise = nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 1/7
    noise.inputs["Detail"].default_value = 2.
    noise.inputs["Roughness"].default_value = .48
    link(nodes.new("ShaderNodeNewGeometry").outputs["Position"],noise.inputs[0])
    ramp = gradient(nodes,[(.32,clouds["base"]),(.69,clouds["puff"])])
    link(noise.outputs["Fac"],ramp.inputs[0])
    fade = nodes.new("ShaderNodeMapRange")
    fade.inputs[1].default_value,fade.inputs[2].default_value = clouds["farRange"]
    link(nodes.new("ShaderNodeCameraData").outputs["View Distance"],fade.inputs[0])
    mix = nodes.new("ShaderNodeMixRGB")
    link(fade.outputs[0],mix.inputs[0])
    link(ramp.outputs[0],mix.inputs[1])
    mix.inputs[2].default_value = rgba(clouds["far"])
    link(mix.outputs[0],bs.inputs["Base Color"])
    link(mix.outputs[0],bs.inputs["Emission Color"])
    bs.inputs["Emission Strength"].default_value = .26
    bump = nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = .45
    bump.inputs["Distance"].default_value = 2.
    link(noise.outputs["Fac"],bump.inputs["Height"])
    link(bump.outputs[0],bs.inputs["Normal"])

    light = bpy.data.lights.new("Solstice",type='SUN')
    light.color = rgb(LOOK["lighting"]["sunCol"])
    light.energy = 3.3
    light.angle = radians(10)
    ob = bpy.data.objects.new(light.name,light)
    COL.objects.link(ob)
    x,y,z = LOOK["lighting"]["sun"]
    ob.rotation_euler = V((-x,z,-y)).to_track_quat('-Z','Y').to_euler()


def previews(folder, samples):
    os.makedirs(folder,exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 6
    scene.cycles.transparent_max_bounces = 16
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    mock()
    backdrop(scene)
    data = bpy.data.cameras.new("Stage cameras")
    camera = bpy.data.objects.new("Stage cameras",data)
    COL.objects.link(camera)
    scene.camera = camera
    data.sensor_fit = 'VERTICAL'
    data.sensor_height = 24.
    data.clip_end = 500.

    def render(name, eye, target, fov, h=720):
        camera.location = eye
        diff = V(target)-V(eye)
        camera.rotation_euler = (diff.to_track_quat('-Z','Y').to_euler()
                                 if diff.xy.length > .0001 else (0,0,0))
        data.lens = data.sensor_height/(2*math.tan(radians(fov*.5)))
        scene.render.resolution_x,scene.render.resolution_y = 1280,h
        scene.render.filepath = os.path.join(folder,"td_"+name+".png")
        bpy.ops.render.render(write_still=True)

    focus = V((0,-.59,.5))
    render("tv",focus+V((0,-cos(radians(44)),sin(radians(44))))*24.7,focus,35,608)
    render("close",(0,-9,4),(0,0,1.5),51)
    render("pit",(0,-5.35,6),(0,-5.35,0),68)
    render("islands",(14,-22,3),(0,0,-2),49)


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--tex",required=True)
    cli.add_argument("--out",required=True)
    cli.add_argument("--previews")
    cli.add_argument("--samples",type=int,default=32)
    opts = cli.parse_args(sys.argv[sys.argv.index("--")+1:])
    out = os.path.abspath(opts.out)
    os.makedirs(out,exist_ok=True)
    # Keep the existing scene and render device. Only remove factory objects.
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    assert len(SETS) <= 8
    prepare_maps(os.path.abspath(opts.tex),out)
    palette()
    props = {}
    for build in (pillar,star,box,post,island_a,island_b,island_c):
        name = build.__name__
        PROPS[name] = begin(name)
        build()
        props[name] = export(name,out)
    manifest = dict(props=props,anchors=ANCHORS,look=LOOK,textureSets=sorted(SETS),
                    coordinates="glTF metres, Y up, Z = -Blender Y")
    with open(os.path.join(out,"stage.json"),"w",encoding="utf8") as f:
        json.dump(manifest,f,indent=2,ensure_ascii=False,allow_nan=False)
        f.write("\n")
    if opts.previews:
        previews(os.path.abspath(opts.previews),opts.samples)
    result = dict(glbs=len(props),webp=6*len(SETS),textureSets=len(SETS),
                  previews=4 if opts.previews else 0,
                  triangles=sum(p["triangles"] for p in props.values()),
                  vertices=sum(p["vertices"] for p in props.values()),props=props)
    print("RESULT "+json.dumps(result,separators=(",",":")),flush=True)


if __name__=="__main__":
    main()
