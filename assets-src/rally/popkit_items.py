"""Jingle Pop projectile kit. Coordinates are metres, Z up, nose at -Y.

All paint, fabric and confectionery live in the photo-backed Blender bakes
below. Per-corner UVs select a swatch, so the trim costs one material slot
per animated part, with no colour attributes or runtime texture transforms.
"""
import math
from math import cos, sin, pi, tau
from pathlib import Path
import struct
import zlib

import bpy
import numpy as np
from mathutils import Vector

TEX = Path(__file__).resolve().parent / "textures"
X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)
O = (0, 0, 0)


def empty(name, parent=None, at=O):
    ob = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(ob)
    ob.parent = parent
    ob.location = at
    ob.empty_display_size = .035
    return ob


def frame(axis, right=None):
    w = Vector(axis).normalized()
    if right is None:
        right = X if abs(w.x) < .85 else Y
    v = w.cross(Vector(right)).normalized()
    return v.cross(w), v, w


class Geo:
    def __init__(self):
        self.points, self.faces, self.corners, self.paint, self.soft = [], [], [], [], []

    def vert(self, pos):
        self.points.append(tuple(pos))
        return len(self.points) - 1

    def face(self, ids, uv, paint, smooth=True):
        self.faces.append(tuple(ids))
        self.corners.extend(swatch(paint, u, v) for u, v in uv)
        self.paint.append(sheet(paint))
        self.soft.append(smooth)

    def finish(self, parent, name, pivot=O):
        mesh = bpy.data.meshes.new(name)
        p = Vector(pivot)
        mesh.from_pydata([Vector(q) - p for q in self.points], [], self.faces)
        mesh.update()
        uv = mesh.uv_layers.new(name="UVMap")
        uv.data.foreach_set("uv", np.asarray(self.corners, dtype=np.float32).ravel())
        slots = list(dict.fromkeys(self.paint))
        for key in slots:
            mesh.materials.append(material(key))
        for poly, key, soft in zip(mesh.polygons, self.paint, self.soft):
            poly.material_index = slots.index(key)
            poly.use_smooth = soft
        mesh.update()
        ob = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(ob)
        ob.parent = parent
        ob.location = pivot
        return ob

    def join(self, a, b, paint, v0, v1, repeat=1, smooth=True):
        # A single index at a pole keeps the silhouette closed without zero-area faces.
        n = max(len(a), len(b))
        for i in range(n):
            j = (i + 1) % n
            u, t = repeat * i / n, repeat * (i + 1) / n
            if len(a) == 1:
                ids, uv = [a[0], b[j], b[i]], [((u+t)/2, v0), (t, v1), (u, v1)]
            elif len(b) == 1:
                ids, uv = [a[i], a[j], b[0]], [(u, v0), (t, v0), ((u+t)/2, v1)]
            else:
                ids, uv = [a[i], a[j], b[j], b[i]], [(u, v0), (t, v0), (t, v1), (u, v1)]
            self.face(ids, uv, paint, smooth)

    def cap(self, row, paint, reverse=False):
        ids = list(reversed(row)) if reverse else row
        uv = [(.5+.5*cos(tau*i/len(row)), .5+.5*sin(tau*i/len(row))) for i in range(len(row))]
        self.face(ids, uv[::-1] if reverse else uv, paint, False)

    def turn(self, paint, center, profile, axis=Z, n=16, closed=True,
             repeat=1, ends=None, deform=None, right=None):
        """Profile in (axial distance, radius), start at the negative end."""
        a, b, w = frame(axis, right)
        prev = None
        for k, (z, r) in enumerate(profile):
            row = []
            for i in range(n if r else 1):
                t = tau*i/n
                h, rad = deform(k, t, z, r) if deform else (z, r)
                row.append(self.vert(Vector(center)+w*h+(a*cos(t)+b*sin(t))*rad))
            if prev is not None:
                self.join(prev, row, paint, (k-1)/(len(profile)-1), k/(len(profile)-1), repeat)
            elif closed and r:
                self.cap(row, ends or paint, True)
            prev = row
        if closed and len(prev) > 1:
            self.cap(prev, ends or paint)

    def rod(self, paint, start, end, r, n=12, bevel=0, **kwargs):
        d = Vector(end) - Vector(start)
        h, f = d.length/2, min(bevel, d.length*.42, r*.65)
        pr = [(-h, r-f), (-h+f, r), (h-f, r), (h, r-f)] if f else [(-h, r), (h, r)]
        self.turn(paint, Vector(start)+d*.5, pr, d, n, **kwargs)

    def oval(self, paint, center, radii, n=12, rings=7, axis=Z, right=None, shape=None):
        a, b, w = frame(axis, right)
        x, y, z = radii
        for j in range(rings+1):
            t = pi*(j/rings-.5)
            row = []
            for i in range(1 if j in (0, rings) else n):
                u = tau*i/n
                q = Vector((cos(u)*cos(t), sin(u)*cos(t), sin(t)))
                if shape:
                    q = Vector(shape(*q))
                row.append(self.vert(Vector(center)+a*(q.x*x)+b*(q.y*y)+w*(q.z*z)))
            if j:
                self.join(prev, row, paint, (j-1)/rings, j/rings)
            prev = row

    def tube(self, paint, path, radius, n=8, loop=False, right=None, caps=True):
        pts = [Vector(p) for p in path]
        for k, p in enumerate(pts):
            d = pts[(k+1) % len(pts) if loop else min(k+1,len(pts)-1)] - pts[k-1 if k or loop else 0]
            a, b, _ = frame(d, right)
            right = a
            r = radius[k] if isinstance(radius, (tuple, list)) else radius
            row = [self.vert(p + (a*cos(tau*i/n)+b*sin(tau*i/n))*r) for i in range(n)]
            if k:
                self.join(prev, row, paint, (k-1)/len(pts), k/len(pts))
            else:
                first = row
                if caps and not loop:
                    self.cap(first, paint, True)
            prev = row
        if loop:
            self.join(prev, first, paint, (len(pts)-1)/len(pts), 1.)
        elif caps:
            self.cap(prev, paint)

    def hoop(self, paint, center, axis, r, wire, n=20, sides=6):
        a, b, _ = frame(axis)
        self.tube(paint, [Vector(center)+(a*cos(tau*i/n)+b*sin(tau*i/n))*r
                          for i in range(n)], wire, sides, True, axis)

    def box(self, paint, center, size, bevel=0, axis=Z, right=X, panels=None):
        """Chamfered solid with flat broad faces, optional lithograph on its four walls."""
        a, b, w = frame(axis, right)
        x, y, z = [v/2 for v in size]
        f = min(bevel, x*.9, y*.9, z*.9)
        xy = [(-x+f,-y),(x-f,-y),(x,-y+f),(x,y-f),(x-f,y),(-x+f,y),(-x,y-f),(-x,-y+f)]
        if not f:
            xy = xy[::2]
        rings = [(-z,.72*f),(-z+f,0),(z-f,0),(z,.72*f)] if f else [(-z,0),(z,0)]
        for k, (h, inset) in enumerate(rings):
            row = [self.vert(Vector(center)+a*(u-math.copysign(inset,u))+b*(v-math.copysign(inset,v))+w*h)
                   for u, v in xy]
            if k in (0,len(rings)-1):
                order = 1 if k else -1
                self.face(row[::order], [(.5+.5*u/x,.5+.5*v/y) for u,v in xy[::order]], paint, False)
            if k:
                for i in range(len(row)):
                    j = (i+1)%len(row)
                    wall = panels and (not f or (k == 2 and i%2 == 0))
                    self.face([prev[i],prev[j],row[j],row[i]], [(0,0),(1,0),(1,1),(0,1)],
                              panels if wall else paint, False)
            prev = row


def wick(g, path, r):
    g.tube("cord", path, r, 8)
    g.oval("coal", path[-1], (r*1.13,)*3, 8, 4)
    g.oval("ember", Vector(path[-1])+(Vector(path[-1])-Vector(path[-2])).normalized()*r,
           (r*.76,)*3, 8, 4)

# Colour targets are sRGB. Small metal/enamel/food accents share a 4x4 sheet.
# The last two numbers bias the photo roughness and metalness respectively.
TRIM = {
    "brass": ("metal", "edaf49", .28, .91), "coal": ("rubber", "29202a", .72, 0),
    "red": ("paper", "c61532", .25, .1), "ivory": ("paper", "fff1cc", .29, 0),
    "eye": ("metal", "160e18", .12, .03), "cord": ("fabric", "b79060", .73, 0),
    "steel": ("metal", "94a2b4", .26, .94), "ember": ("ice", "ff821c", .23, .08),
    "pine": ("paper", "097364", .32, .24), "navy": ("metal", "102f50", .27, .41),
    "ruby": ("ice", "c40725", .14, .02), "lime": ("ice", "78b536", .18, .01),
    "nut": ("wood", "eab16e", .51, 0), "pink": ("felt", "f47c7a", .45, 0),
    "plum": ("leather", "431835", .31, 0), "cuff": ("fabric", "a70929", .52, 0),
}
BIRD = {"mantle": "79513b", "bib": "ed4a13", "down": "f3e2bf", "flight": "48303a"}
SURFACE = {
    "wrap": ("paper", "af0929", .44, .06), "cracker": ("paper", "e31e22", .47, .07),
    "satin": ("fabric", "ffbc3c", .32, .37), "tin": ("metal", "135770", .35, .38),
    "tag": ("cardboard", "f7d890", .62, 0), "band": ("cardboard", "07584e", .58, 0),
    "cake": ("rubber", "853911", .55, 0), "ice": ("ice", "b1dcf7", .21, .01),
    "iron": ("metal", "344055", .36, .83), "custard": ("snow", "ffda86", .21, 0),
}


def sheet(key):
    return "trim" if key in TRIM else "feather" if key in BIRD else key


def swatch(key, u, v):
    if key in TRIM or key in BIRD:
        table, n = (TRIM, 4) if key in TRIM else (BIRD, 2)
        i = list(table).index(key)
        return ((i%n+.05+.90*u)/n, (i//n+.05+.90*v)/n)
    return (u, v)


def rgb(code):
    return np.array(tuple(bytes.fromhex(code)), dtype=np.float32)/255


def sat(x):
    return np.clip(x, 0., 1.)


def png(path, pixels):
    # Blender pixel arrays run bottom-to-top. Store bytes directly to keep
    # display transforms off tangent normals, packed data and painted sRGB.
    def chunk(tag, buf):
        return struct.pack(">I", len(buf))+tag+buf+struct.pack(">I", zlib.crc32(tag+buf))
    h, w = pixels.shape[:2]
    rows = np.uint8(sat(pixels[::-1])*255+.5)
    buf = b"".join(b"\0"+row.tobytes() for row in rows)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" +
                     chunk(b"IHDR", struct.pack(">2I5B", w, h, 8, 2, 0, 0, 0)) +
                     chunk(b"IDAT", zlib.compress(buf, 6)) + chunk(b"IEND", b""))


def sources(src):
    folder = "real" if src == "snowpack" or not (TEX / "512" / (src+"_d.jpg")).exists() else "512"
    return [TEX / folder / (src+"_"+kind+".jpg") for kind in ("d", "n", "orm")]


def photo(src, n):
    out = []
    for path in sources(src):
        img = bpy.data.images.load(str(path), check_existing=False)
        try:
            img.colorspace_settings.name = "Non-Color"
            w, h = img.size
            buf = np.empty(w*h*4, np.float32)
            img.pixels.foreach_get(buf)
            # Crop the library's microdetail at native resolution on atlas tiles.
            out.append(buf.reshape(h,w,4)[:n,:n,:3].copy())
        finally:
            bpy.data.images.remove(img)
    return out


def star(x, y, points=5, inner=.46):
    # Signed angular sectors of a regular concave star. One tip points up.
    a = pi/points
    t = abs((np.arctan2(x,y)+a)%(2*a)-a)
    return np.hypot(x,y)*(np.cos(t)+np.sin(t)*(1/inner-cos(a))/sin(a))


def bake_tile(key, n):
    if key in TRIM:
        src, hue, rough, metal = TRIM[key]
    elif key in BIRD:
        src, hue, rough, metal = "felt", BIRD[key], .66, 0
    else:
        src, hue, rough, metal = SURFACE[key]
    d, normal, orm = photo(src, n)
    y, x = (np.indices((n,n), dtype=np.float32)+.5)/n
    u, v = x-.5, y-.5
    rng = np.random.default_rng(157+sum(map(ord,key)))
    grain = d.mean(axis=2)
    light = np.clip(1+(grain-grain.mean())*1.75, .35, 1.28)
    colour = np.full_like(d, rgb(hue))
    orm[:,:,1] = sat(rough+(orm[:,:,1]-orm[:,:,1].mean())*.58)
    orm[:,:,2] = sat(metal + (orm[:,:,2]-orm[:,:,2].mean())*.14)
    relief = np.zeros_like(x)
    strength = .42

    def print_ink(mask, ink, lift=0, foil=False):
        m = sat(np.asarray(mask, dtype=np.float32))
        colour[:] += (rgb(ink)-colour)*m[:,:,None]
        relief[:] += lift*m
        if foil:
            orm[:,:,1] += (.27-orm[:,:,1])*m
            orm[:,:,2] += (.78-orm[:,:,2])*m

    if key in BIRD:
        # Scalloped coverts, staggered rows with a rachis and curved pennaceous barbs.
        count = 5 if key == "flight" else 9
        b = y*(4 if key == "flight" else 8)
        a = (x*count+.5*np.floor(b))%1-.5
        h = b%1
        a = np.where(h < 1.5*a*a, (a+1)%1-.5, a)
        h = (h-1.5*a*a)%1
        vein = np.exp(-abs(a)*47)
        barb = np.sin(tau*(h*12-abs(a)*6+3*a*a))
        light *= .76+.32*(1-h)+.13*vein+.065*barb-.21*np.exp(-h*20)
        relief += .28*vein+.08*barb+.6*(1-h)
        strength = .7
    elif key in ("wrap","cracker","band"):
        # Foil-stamped paper. The cracker gets larger eight-point flashes.
        nx, ny = {"wrap":(4,4), "cracker":(3,3), "band":(4,1)}[key]
        a = (x*nx+.5*np.floor(y*ny))%1-.5
        b = (y*ny)%1-.5
        r = star(a,b, 8 if key=="cracker" else 6, .42)
        print_ink(r<.32, "ffd470", .38, True)
        print_ink(r<.21, "8e1322" if key!="band" else "073f43", -.32)
        print_ink(r<.145, "fff2bc", .17)
        print_ink(np.hypot(abs(a)-.37,b)<.038, "fff2bc", .25)
        if key != "wrap":
            print_ink((abs(v)>.39) & (abs(v)<.46), "fdcc65", .32, True)
            print_ink(abs(abs(v)-.355)<.009, "ffe9a0", .15)
        else:
            # Ash spatters cluster at the socket on the top face.
            ash = sat((.24-np.hypot(u,v))*6+rng.normal(0,.085,x.shape))
            print_ink(ash**2, "291220")
    elif key == "satin":
        light *= .92+.075*np.sin(52*tau*x)+.14*np.cos(tau*x*2)
        print_ink(abs(u)>.42, "a44215", .28)
        print_ink(abs(abs(u)-.395)<.014, "fff398", .24, True)
        strength = .21
    elif key == "tin":
        # Chromolithograph: radial pinwheel, stepped brass cartouche, star and diamonds.
        r = np.hypot(u,v*.85)
        print_ink(np.sin(16*np.arctan2(u,v))>0, "197b83")
        print_ink((abs(u)>.41)|(abs(v)>.38), "961736")
        for t in (.02,.092):
            print_ink((abs(abs(u)-(.5-t))<.008)|(abs(abs(v)-(.5-1.23*t))<.009),
                      "ffcf63", .24, True)
        print_ink((abs((x*12)%1-.5)+abs(abs(v)-.44)*10)<.37,"ffe3a2")
        print_ink(r<.313, "ffcc60", .4, True)
        print_ink(r<.293, "122b4a", -.3)
        print_ink(r<.264, "bc173c", .12)
        print_ink(star(u,v*.85)<.249, "fff1af", .3)
        print_ink(star(u,v*.85)<.17, "e99827", .25, True)
        wear = sat((.014-np.minimum(.5-abs(u),.5-abs(v)))*35+rng.normal(0,.16,x.shape))
        print_ink(wear**3, "abbaac", -.33, True)
    elif key == "tag":
        print_ink(np.maximum(abs(u),abs(v))>.435,"992128")
        print_ink((v<.302-abs(u)*1.56)&(v>-.284), "92232a")
        print_ink(((abs(u)<.038+.04*v)&(v<.12)&(v>-.1))|(np.hypot(u,v+.19)<.04),"fff0be")
    elif key == "cake":
        # Cut pudding: raisin skins, cherries, pistachios, citrus and small pores.
        light = np.clip(1+(grain-grain.mean())*3.9, .38, 1.6)
        strength = .87
        for i in range(620):
            cx, cy = rng.random(2)
            r = rng.uniform(.011,.046) if i<105 else rng.uniform(.002,.011)
            sl = np.s_[max(0,int((cy-r*1.6)*n)):int((cy+r*1.6)*n+1),
                       max(0,int((cx-r*1.6)*n)):int((cx+r*1.6)*n+1)]
            dx, dy = x[sl]-cx, y[sl]-cy
            f = np.hypot(dx+.33*dy,dy*rng.uniform(.85,1.7))/r
            m = sat((1-f)*9)
            ink = rng.choice(["f99b1c","5c1422","370e17","c91525","d8a257","87a834"]) if i<105 else "3c1209"
            colour[sl] += (rgb(ink)-colour[sl])*m[:,:,None]
            relief[sl] += m*(.7 if i<105 else -.6)
            light[sl] *= 1-.35*np.exp(-((f-1)*7)**2)
            if i<105:
                orm[sl][:,:,1] *= 1-.54*m
    elif key == "iron":
        pits = photo("stone",n)
        light *= 1+(pits[0][:,:,0]-pits[0][:,:,0].mean())*3
        normal += (pits[1]-.5)*.55
        strength = .83
    elif key == "custard":
        # Air bubbles with a tiny raised meniscus, grated nutmeg and cinnamon.
        strength = .13
        for i in range(410):
            cx, cy = rng.random(2)
            r = rng.uniform(.003,.013)
            sl = np.s_[max(0,int((cy-2*r)*n)):int((cy+2*r)*n+1),
                       max(0,int((cx-2*r)*n)):int((cx+2*r)*n+1)]
            dx, dy = x[sl]-cx, y[sl]-cy
            if i < 165:
                f = np.hypot(dx,dy)/r
                relief[sl] += .64*np.exp(-((f-1)*3)**2)-.49*sat(1-f)
                light[sl] += .25*np.exp(-((f-1)*3)**2)
            else:
                f = np.hypot(dx+dy,dy*2.3)/r
                m = sat((.83-f)*4)
                colour[sl] += (rgb("90401c")-colour[sl])*m[:,:,None]
                relief[sl] += .46*m
    elif key == "cord":
        twist = np.sin(tau*(x*3+y*7))
        light *= .84+.19*twist
        relief += twist*.52
    elif key in ("brass","steel","eye","navy"):
        light *= .97+.032*rng.normal(size=x.shape)+.035*np.sin(70*pi*y)
        strength = .22

    dy, dx = np.gradient(relief)
    nn = normal*2-1
    nn[:,:,0] = strength*nn[:,:,0]-dx
    nn[:,:,1] = strength*nn[:,:,1]-dy
    nn[:,:,2] = np.maximum(.55, nn[:,:,2])
    nn /= np.linalg.norm(nn, axis=2, keepdims=True)
    return colour*light[:,:,None], .5+.5*nn, orm


# Additional kits register Blender pixel recipes by material name.
EXTRA_BAKES = {}


def maps(key):
    if key == "snowpack":
        return sources(key)
    folder = TEX / "pop"
    folder.mkdir(exist_ok=True)
    paths = [folder/("pop_"+key+"_"+k+".png") for k in ("d","n","orm")]
    if key in EXTRA_BAKES:
        for p, pixels in zip(paths, EXTRA_BAKES[key]()):
            png(p, pixels)
        return paths
    if all(p.exists() and p.stat().st_mtime >= Path(__file__).stat().st_mtime for p in paths):
        return paths
    table, n = (TRIM,4) if key=="trim" else (BIRD,2) if key=="feather" else ([key],1)
    size = 512//n
    data = np.empty((3,512,512,3), np.float32)
    for i, tile in enumerate(table):
        x, y = (i%n)*size, (i//n)*size
        data[:,y:y+size,x:x+size] = bake_tile(tile,size)
    for p, pixels in zip(paths, data):
        png(p, pixels)
    return paths


def material(key):
    name = "pop_"+key
    prior = bpy.data.materials.get(name)
    if prior is not None:
        return prior
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    tree = mat.node_tree
    nodes, link = tree.nodes, tree.links.new
    p = next(q for q in nodes if q.type == "BSDF_PRINCIPLED")
    textures = []
    for i, path in enumerate(maps(key)):
        t = nodes.new("ShaderNodeTexImage")
        t.location = (-850,400-i*360)
        t.image = bpy.data.images.load(str(path), check_existing=True)
        t.image.colorspace_settings.name = "Non-Color" if i else "sRGB"
        textures.append(t.outputs["Color"])
    link(textures[0],p.inputs["Base Color"])
    normal = nodes.new("ShaderNodeNormalMap")
    normal.location = (-490,40)
    link(textures[1],normal.inputs["Color"])
    link(normal.outputs["Normal"],p.inputs["Normal"])
    sep = nodes.new("ShaderNodeSeparateColor")
    sep.location = (-490,-320)
    link(textures[2],sep.inputs["Color"])
    link(sep.outputs[1],p.inputs["Roughness"])
    link(sep.outputs[2],p.inputs["Metallic"])
    group = bpy.data.node_groups.get("glTF Material Output")
    if group is None:
        group = bpy.data.node_groups.new("glTF Material Output","ShaderNodeTree")
        group.interface.new_socket(name="Occlusion", in_out="INPUT", socket_type="NodeSocketFloat")
    ao = nodes.new("ShaderNodeGroup")
    ao.node_tree = group
    ao.location = (-230,-500)
    link(sep.outputs[0],ao.inputs["Occlusion"])
    return mat
