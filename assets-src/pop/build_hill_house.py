"""Gingerbread Hill • Blender 5.2. All coordinates and texture scales are in metres."""
import argparse
import json
import math
import os
import sys

import bpy
from mathutils import Vector
import numpy as np

parser = argparse.ArgumentParser()
parser.add_argument("--tex", required=True)
parser.add_argument("--out", required=True)
parser.add_argument("--previews")
parser.add_argument("--samples", type=int, default=48)
args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
os.makedirs(args.out, exist_ok=True)
if args.previews:
    os.makedirs(args.previews, exist_ok=True)
scene = bpy.context.scene
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)

pi, tau, sin, cos, rad = math.pi, math.tau, math.sin, math.cos, math.radians
V = Vector
X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))
WORLD = (V((0, 0, 0)), X, Y, Z)
STACK = (V((3.5, 9.5, 0)), X, Y, Z)
WALL = 6.22
DECK = 4.519
NAME = "pop_hill_house"


def path(a):
    rel = (a - pi / 2) % tau
    return 4.5 * rel / 4.4 if rel <= 4.4 else 0.0


ANCHORS = {"DoorAnchor": (0, -6.40, path(pi)), "SmokeAnchor": (3.5, 9.5, 7.5)}


def polar(a, r=1.0, z=0.0):
    return V((r * sin(a), r * cos(a), z))


def front(a):
    return (WORLD[0], V((-cos(a), sin(a), 0)), Z, polar(a))


def at(f, x, y, d):
    return f[0] + x * f[1] + y * f[2] + d * f[3]


def shifted(f, xyz):
    return (at(f, *xyz), *f[1:])


def circle(n):
    return [(cos(tau*i/n), sin(tau*i/n)) for i in range(n)]


def linear(hexcode):
    rgb = [int(hexcode[i:i+2], 16) / 255 for i in (0, 2, 4)]
    return tuple(c/12.92 if c <= .04045 else ((c+.055)/1.055)**2.4 for c in rgb)


# Shared image nodes, including the exporter convention for packed occlusion.
materials, tiles, sets, images, factors = {}, {}, {}, {}, {}
occlusion = bpy.data.node_groups.new("glTF Material Output", 'ShaderNodeTree')
occlusion.interface.new_socket(name="Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
occlusion.nodes.new("NodeGroupInput")
occlusion.nodes.new("NodeGroupOutput")


def material(name, texture=None, tile=1., tint=(1., 1., 1.), color=None,
             gloss=.22, metal=0., glow=0.):
    m = bpy.data.materials.new(name)
    materials[name], tiles[name], sets[name] = m, tile, texture
    if not m.node_tree:
        m.use_nodes = True
    m.use_backface_culling = True
    nodes, link = m.node_tree.nodes, m.node_tree.links.new
    bs = next(n for n in nodes if n.bl_idname == 'ShaderNodeBsdfPrincipled')
    if texture is None:
        rgb = linear(color)
        bs.inputs["Base Color"].default_value = (*rgb, 1)
        bs.inputs["Roughness"].default_value = gloss
        bs.inputs["Metallic"].default_value = metal
        if glow:
            bs.inputs["Emission Color"].default_value = (*rgb, 1)
            bs.inputs["Emission Strength"].default_value = glow
        m.diffuse_color = (*rgb, 1)
        return name
    factors[name] = list(tint) + [1.]
    def photo(suffix, y):
        stem = texture + "_" + suffix
        if stem not in images:
            folder = "1024" if texture == "stone" else "real"
            filename = os.path.abspath(os.path.join(args.tex, folder, stem + ".jpg"))
            img = bpy.data.images.load(filename, check_existing=True)
            img.name = stem
            img.colorspace_settings.name = "sRGB" if suffix == "d" else "Non-Color"
            images[stem] = img
        tex = nodes.new("ShaderNodeTexImage")
        tex.location = (-960, y)
        tex.image = images[stem]
        return tex.outputs["Color"]
    base = photo("d", 420)
    if tint != (1., 1., 1.):
        mix = nodes.new("ShaderNodeMixRGB")
        mix.blend_type = 'MULTIPLY'
        mix.location = (-570, 420)
        mix.inputs[0].default_value = 1.
        mix.inputs[2].default_value = (*tint, 1)
        link(base, mix.inputs[1])
        base = mix.outputs[0]
    link(base, bs.inputs["Base Color"])
    normal = nodes.new("ShaderNodeNormalMap")
    normal.location = (-520, -310)
    normal.inputs["Strength"].default_value = .69
    link(photo("n", -330), normal.inputs["Color"])
    link(normal.outputs[0], bs.inputs["Normal"])
    sep = nodes.new("ShaderNodeSeparateColor")
    sep.location = (-570, 60)
    link(photo("orm", 50), sep.inputs[0])
    link(sep.outputs[1], bs.inputs["Roughness"])
    link(sep.outputs[2], bs.inputs["Metallic"])
    occ = nodes.new("ShaderNodeGroup")
    occ.node_tree = occlusion
    occ.location = (-310, -600)
    link(sep.outputs[0], occ.inputs["Occlusion"])
    return name


COOKIE = material("Ginger snap", "house_cookie", 1.2)
HONEY = material("Honey crust", "house_cookie", 1.2, (1., .84, .61))
SPICE = material("Cinnamon", "house_cookie", 1.2, (.71, .53, .46))
EDGE = material("Toasted edges", "house_cookie", 1.2, (.41, .29, .24))
DARK = material("Black treacle", "house_cookie", 1.2, (.18, .115, .095))
ICE = material("Royal icing", "house_icing", .8)
CANE = material("Candy cane", "house_candy", .56)
SNOW = material("Snow crust", "snowpack", 1.55)
DUST = material("Powder sugar", "powder", 1.3)
ROCK = material("Granite", "stone", 1.65)
RED = material("Cherry drop", color="CA132C", gloss=.18)
MINT = material("Holly drop", color="008452", gloss=.20)
LEMON = material("Citrus drop", color="FFA610", gloss=.22)
SUGAR = material("Mint swirl", color="FFF3D9", gloss=.18)
GOLD = material("Gold dragee", color="F7B745", gloss=.19, metal=.72)
GLASS = material("Amber sugar glass", color="FFB45A", gloss=.21, glow=2.75)
LIGHT = material("Lantern", color="FFD184", gloss=.20, glow=4.0)


class Batch:
    """Indexed primitives share normals within a curved patch. UVs split at loops."""
    def __init__(self):
        self.points, self.faces, self.uv, self.slots, self.indices, self.shading = [], [], [], [], [], []

    def add(self, points):
        first = len(self.points)
        self.points.extend(points)
        return list(range(first, len(self.points)))

    def face(self, mat, ids, uv, smooth=False):
        if mat not in self.slots:
            self.slots.append(mat)
        self.indices.append(self.slots.index(mat))
        self.faces.append(ids)
        self.shading.append(smooth)
        scale = tiles[mat]
        self.uv.extend((u/scale, v/scale) for u, v in uv)

    def finish(self, name, collection, parent):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.points, [], self.faces)
        for m in self.slots:
            mesh.materials.append(materials[m])
        mesh.polygons.foreach_set("material_index", np.asarray(self.indices, dtype=np.int32))
        mesh.polygons.foreach_set("use_smooth", np.asarray(self.shading, dtype=np.bool_))
        uv = mesh.uv_layers.new(name="UVMap")
        uv.uv.foreach_set("vector", np.asarray(self.uv, dtype=np.float32).ravel())
        mesh.update()
        obj = bpy.data.objects.new(name, mesh)
        collection.objects.link(obj)
        obj.parent = parent
        return obj


def batch(m):
    return batches.setdefault(override or m, Batch())


def patch(m, rows, closed=True, smooth=True, uv=None, flip=False):
    # Rows run around a section, then along the extrusion. Use arc length on both axes.
    b = batch(m)
    ids = [b.add(row) for row in rows]
    n = len(rows[0])
    length = n if closed else n-1
    if uv is None:
        uv, depths = [], [0.] * n
        for j, row in enumerate(rows):
            if j:
                depths = [v + (p-q).length for v, p, q in zip(depths, row, rows[j-1])]
            line = [(0., depths[0])]
            for i in range(length):
                k = (i+1) % n
                line.append((line[-1][0] + (row[k]-row[i]).length, depths[k]))
            uv.append(line)
    for j in range(len(rows)-1):
        for i in range(length):
            k = (i+1) % n
            face = [ids[j][i], ids[j][k], ids[j+1][k], ids[j+1][i]]
            tex = [uv[j][i], uv[j][i+1], uv[j+1][i+1], uv[j+1][i]]
            b.face(m, face[::-1] if flip else face, tex[::-1] if flip else tex, smooth)


def slab(m, f, xy, d, thick=0., side=None, back=False, offset=(0., 0.)):
    # Counterclockwise polygon in a right-handed local plane.
    top = [at(f, x, y, d) for x, y in xy]
    uv = [(x+offset[0], y+offset[1]) for x, y in xy]
    b = batch(m)
    b.face(m, b.add(top), uv)
    if thick:
        low = [p - thick*f[3] for p in top]
        patch(side or m, [low, top], smooth=False)
        if back:
            b.face(m, b.add(low[::-1]), uv[::-1])


def rect(m, f, x, y, w, h, d, thick=0., **kw):
    l, r, a, c = x-w/2, x+w/2, y-h/2, y+h/2
    slab(m, f, [(l,a), (r,a), (r,c), (l,c)], d, thick, **kw)


def disc(m, f, radius, d, n, thick=0., **kw):
    slab(m, f, [(x*radius, y*radius) for x,y in circle(n)], d, thick, **kw)


def tube(m, pts, r, ref, n=7, caps=False):
    rows = []
    length = 0.
    uv = []
    for i,p in enumerate(pts):
        tangent = (pts[min(i+1, len(pts)-1)] - pts[max(0,i-1)]).normalized()
        a = ref.cross(tangent).normalized()
        c = tangent.cross(a)
        if i:
            length += (p-pts[i-1]).length
        radius = r if isinstance(r, (float,int)) else r[i]
        rows.append([p + radius*(x*a+y*c) for x,y in circle(n)])
        uv.append([(tau*radius*k/n, length) for k in range(n+1)])
    patch(m, rows, uv=uv)
    if caps:
        for j,order in [(0,-1),(-1,1)]:
            radius = r if isinstance(r, (float,int)) else r[j]
            b = batch(m)
            b.face(m,b.add(rows[j][::order]), [(x*radius,y*radius) for x,y in circle(n)[::order]])


def drop(m, f, xyz, size, n=7, levels=4, smooth=True):
    """Ellipsoid with shared poles and metric longitude/latitude UVs."""
    b = batch(m)
    rx,ry,rz = size if isinstance(size,tuple) else (size,)*3
    center = at(f,*xyz)
    ids = []
    for j in range(levels+1):
        h = pi*(j/levels-.5)
        if j in (0,levels):
            ids.append(b.add([center+rz*sin(h)*f[3]])*n)
        else:
            ids.append(b.add([center + cos(h)*(rx*x*f[1]+ry*y*f[2])+rz*sin(h)*f[3]
                              for x,y in circle(n)]))
    for j in range(levels):
        for i in range(n):
            k = (i+1)%n
            face = [ids[j][i], ids[j][k], ids[j+1][k], ids[j+1][i]]
            if j == 0:
                del face[1]
            elif j == levels-1:
                del face[3]
            if sets[m] and rx > 1.5*rz:
                uv = [((b.points[t]-center).dot(f[1]), (b.points[t]-center).dot(f[2])) for t in face]
            else:
                u, v = tau*(rx+ry)*.5/n, pi*(ry+rz)*.5/levels
                uv = [(u*i,v*j),(u*(i+1),v*j),(u*(i+1),v*(j+1)),(u*i,v*(j+1))]
                if j == 0:
                    del uv[1]
                elif j == levels-1:
                    del uv[3]
            b.face(m,face,uv,smooth)


def line(m, f, p, q, width, d):
    dx,dy = q[0]-p[0],q[1]-p[1]
    l = math.hypot(dx,dy)
    a,c = -dy*width/(2*l),dx*width/(2*l)
    slab(m,f,[(p[0]-a,p[1]-c),(q[0]-a,q[1]-c),(q[0]+a,q[1]+c),(p[0]+a,p[1]+c)],d)


def mint(f, r, d=0., flat=False):
    """Curved red and ivory hard-candy sectors, with an inset gold sugar centre."""
    count = 6 if lod else 9
    rings = 1 if lod else 3
    if not flat:
        disc(RED, f, r*1.09, d-.004, 12 if lod else 24, r*.26, back=True)
    for j in range(2*count):
        m = RED if j%2 else SUGAR
        b = batch(m)
        def point(k, i):
            a = pi*i/count + .86*k/rings
            return at(f, r*k/rings*cos(a), r*k/rings*sin(a), d if flat else d+.16*r*(1-(k/rings)**2))
        for k in range(rings):
            verts = [point(k,j),point(k+1,j),point(k+1,j+1)]
            if k:
                verts.append(point(k,j+1))
            b.face(m,b.add(verts),[(p.x,p.y) for p in verts])
    if not lod and not flat:
        drop(GOLD, f, (0,0,d+r*.16), r*.13, 6,3)


def deck():
    # Radial grid. Neighbouring biscuits meet at exactly the same points.
    n = 72 if lod else 144
    def ring(rs, z):
        return [polar(tau*i/n, r, z) for i,r in enumerate(rs)]
    def band(m, inner, outer, period=None, phase=0):
        # Orthographic UVs on the crust, de-correlated from one tile to the next.
        if period is None:
            uv = [[(p.x,p.y) for p in row+[row[0]]] for row in (inner,outer)]
            patch(m,[inner,outer],uv=uv,smooth=False)
        else:
            for start in range(phase,n+phase,period):
                num = (start-phase)//period
                mat = m[num%len(m)]
                rows = [[row[i%n] for i in range(start,start+period+1)] for row in (inner,outer)]
                a = 1.72*num
                uv = [[(cos(a)*p.x+sin(a)*p.y+.37*num,cos(a)*p.y-sin(a)*p.x) for p in row] for row in rows]
                patch(mat,rows,closed=False,smooth=False,uv=uv)
    previous = [1.64]*n
    row = ring(previous,DECK)
    disc(COOKIE,WORLD,1.64,DECK,n)
    for j,count in enumerate((12,18,18,24)):
        step = n//count
        phase = (0,step//2,0,step//2)[j]
        wave = [2.39 + 1.04*j + .36*(sin(pi*((i-phase)%step)/step)**.76) for i in range(n)]
        courses = ([(0.,DECK,ICE)] if lod else
                   [(-.045,4.528,ICE),(.009,4.528,ICE),(.034,DECK,ICE),(.092,DECK,EDGE)])
        low = -.094 if lod else -.071
        edge = ring([r+low for r in wave],DECK)
        palette = ((SPICE,COOKIE,SPICE,HONEY,COOKIE,SPICE) if j%2 else
                   (COOKIE,HONEY,COOKIE,SPICE,COOKIE,HONEY))
        band(palette,row,edge,step,phase)
        for i in range(phase,n,step):
            a = tau*i/n
            p,q = polar(a,previous[i]-.008),polar(a,wave[i]+low+.009)
            line(EDGE if lod else ICE,WORLD,p,q,.043 if lod else .049,4.525)
        for off,z,m in courses:
            previous = [r+off for r in wave]
            nxt = ring(previous,z)
            band(m,edge,nxt)
            edge = nxt
        row = edge
    band(SPICE,row,ring([6.445]*n,DECK))
    # The dark lower crust also closes the space above the panel corners.
    fascia = [(6.445,DECK),(6.445,4.185)] if lod else [
        (6.445,DECK),(6.445,4.32),(6.42,4.235),(6.35,4.185),(6.12,4.185)]
    for j,(a,b) in enumerate(zip(fascia,fascia[1:])):
        patch(EDGE if j else SPICE,[ring([r]*n,z) for r,z in (a,b)],smooth=False)
    if not lod:
        slab(DARK,WORLD,[(x*6.12,y*6.12) for x,y in circle(48)][::-1],4.185)

    # Six-fold iced snowflake in the central biscuit, completely level for wheels.
    for j in range(6):
        a = j*pi/3 + pi/6
        v,u = polar(a),polar(a+pi/2)
        line(ICE,WORLD,.32*v,1.95*v,.088,4.526)
        for h in ([1.13] if lod else [.8,1.26]):
            for s in (-1,1):
                line(ICE,WORLD,h*v,(h+.38)*v+s*.35*u,.076,4.527)
        if not lod:
            disc(ICE,shifted(WORLD,tuple(2*v)),.094,4.528,10)
            disc(GOLD,shifted(WORLD,tuple(1.65*polar(a+pi/6))),.081,4.526,9)
    disc(ICE,WORLD,.54,4.527,18 if lod else 40)
    mint(WORLD,.46,4.529,True)
    if not lod:
        for j in range(0,18,3):
            a = tau*(j+1)/18
            p = polar(a,3.12)
            disc(EDGE,shifted(WORLD,tuple(p)),.265,4.525,24)
            mint(shifted(WORLD,tuple(p)),.222,4.529,True)

    # A broad, inset landing with two lines of piping and short candy stitches.
    # Stop just inside the outer polygon so even the low-poly mesh is supported.
    def sill(m,lo,hi,r0,r1,z,k):
        rows = [[polar(rad(lo+(hi-lo)*i/k),r,z) for i in range(k+1)] for r in (r0,r1)]
        patch(m,rows,closed=False,smooth=False,uv=[[(p.x,p.y) for p in row] for row in rows])
    parts = 7 if lod else 20
    sill(HONEY,316.6,346.4,5.28,6.43,4.5285,parts)
    for r in (5.31,6.24):
        sill(ICE,316.6,346.4,r,r+.095,4.530,parts)
    for j in range(9):
        sill(RED if j%2 else ICE,317.3+3.25*j,318.95+3.25*j,5.66,5.99,4.530,1)


def rim():
    # The ribbon is intentionally open across the entire landing, including its end caps.
    n = 66 if lod else 297
    angles = [rad(-13+329*i/n) for i in range(n+1)]
    rows = [[] for _ in range(4 if lod else 8)]
    for a in angles:
        tw = sin(13*a+.7)*.035 + sin(23*a)*.025
        fall = (.145+.091*cos(11*a)+.065*sin(17*a))*(.5+.5*cos(49*a))**3
        tip = 4.31+tw-fall
        profile = ([(5.9,4.52),(6.49,4.645),(6.5,tip),(6.34,4.245)] if lod else
                   [(5.92+tw,4.517),(5.97+tw,4.607),(6.27,4.665+tw*.24),
                    (6.465,4.611),(6.527,4.49),(6.524,tip+.057),(6.4,tip),(6.31,4.26)])
        for row,(r,z) in zip(rows,profile):
            row.append(polar(a,r,z))
    patch(ICE,rows,closed=False)
    for idx,reverse in [(0,False),(-1,True)]:
        pts = [row[idx] for row in rows]
        # Top->outside->bottom is clockwise in (radius,z), i.e. faces decreasing phi.
        if reverse:
            pts.reverse()
        b = batch(ICE)
        b.face(ICE,b.add(pts),[(math.hypot(p.x,p.y),p.z) for p in pts])

    for j in range(23):
        a = rad(-7+14.35*j)
        r = 6.184
        color = (RED,MINT,LEMON,RED,MINT)[j%5]
        if j%4 == 1:
            # Peppermint buttons tilted out toward the course.
            u = front(a)[1]
            f = (polar(a,r,4.662),u,.36*Z-.933*polar(a),.933*Z+.36*polar(a))
            mint(f,.234)
        else:
            drop(color,WORLD,tuple(polar(a,r,4.622)),(.208,.208,.183),6 if lod else 10,2 if lod else 4)
        if not lod:
            for s in (-1,1):
                drop(GOLD,WORLD,tuple(polar(a+s*.060,r,4.658)),.081,6,3)
    if not lod:
        for j in (0,3,4,8,11,15,16,19,21):
            a = rad(.2+14.35*j)
            drop(DUST,front(a),(0,4.618,6.165),(.52,.115,.302),10,4)
        for j in range(25):
            a = rad(-9 + 13.29*j)
            # Tapered, individually rounded frosting fingers and frozen tips.
            h = .16+.144*(.5+.5*sin(12.4*j+.4))
            p = polar(a,6.456,4.39)
            tube(ICE,[p,p-Z*h*.66,p-Z*h,p-Z*(h+.068)],[.108,.073,.082,.028],polar(a),7,True)
            if j%3 == 0:
                tube(DUST,[p-Z*h,p-Z*(h+.15),p-Z*(h+.32)],[.065,.043,.005],polar(a),6)
    for deg in (314,349):
        p = polar(rad(deg),6.236,4.54)
        tube(CANE,[p,p+.208*Z],.132,X,6 if lod else 12,True)
        drop(GOLD,WORLD,tuple(p+.205*Z),(.135,.135,.068),6 if lod else 10,2 if lod else 4)


def arch(w, base, top, rise, steps):
    return [(-w,base),(w,base)] + [(w*cos(i*pi/steps),top-rise+rise*sin(i*pi/steps))
                                  for i in range(steps+1)]


def border(m,f,xy,d,width,steps=6):
    if lod:
        outward = []
        for j,p in enumerate(xy):
            before,after = xy[max(j-1,0)],xy[min(j+1,len(xy)-1)]
            dx,dy = after[0]-before[0],after[1]-before[1]
            k = width / math.hypot(dx,dy)
            outward.append((p[0]+dy*k,p[1]-dx*k))
        patch(m,[[at(f,x,y,d) for x,y in row] for row in (outward,xy)],closed=False,smooth=False)
    else:
        tube(m,[at(f,x,y,d) for x,y in xy],width,f[3],steps,True)


def shutters(f,w,b,t):
    h = t-b
    for s in (-1,1):
        x = s*(w+.256)
        rect(EDGE,f,x,b+h*.5,.304,h,6.277,0 if lod else .079)
        if lod:
            continue
        rect(SPICE,f,x,b+h*.5,.232,h-.113,6.296,.026)
        for z in (b+.12,t-.12):
            rect(HONEY,f,x,z,.32,.076,6.32,.03)
            drop(GOLD,f,(x,z,6.33),.037,5,2)
        mid = (b+t)*.5
        slab(ICE,f,[(x-.102,mid),(x,mid-.173),(x+.102,mid),(x,mid+.173)],6.315)
        drop(MINT,f,(x,mid,6.321),(.063,.09,.044),6,3)


def window(f,b,t,w,kind):
    h = t-b
    narrow = kind == "strip"
    rise = min(w,.43*h) if not narrow else .072
    steps = (3 if narrow else 5) if lod else (6 if narrow else 12)
    shape = arch(w,b,t,rise,steps)
    # Recess the panes behind a toasted reveal, then pipe the arch over it.
    if not lod:
        slab(EDGE,f,arch(w+.103,b-.062,t+.101,rise+.101,steps),6.265,.068)
    slab(GLASS,f,shape,6.282)
    border(ICE,f,shape[1:]+[shape[0]],6.30,.089 if lod else (.047 if narrow else .073))
    rect(ICE,f,0,b-.028,2*w+.34,.102 if narrow else .145,6.421,0 if lod else .242)
    if not lod:
        rect(SPICE,f,0,b-.105,2*w+.252,.078,6.36,.168)
        if not narrow:
            for s in (-1,1):
                drop(DUST,f,(s*w*.835,b+.038,6.383),(.193,.062,.093),8,3)
    bar = .049 if narrow else .065
    for x in ((-.228,.228) if narrow else (0,)):
        rect(EDGE,f,x,(b+t)*.5,bar,h,6.314,0 if lod else .041)
    if narrow:
        return
    cross = t-rise
    rect(EDGE,f,0,cross,2*w,bar,6.322,0 if lod else .042)
    if lod:
        drop(MINT if kind=="lower" else RED,f,(0,t+.048,6.355),.12,5,2)
    else:
        if h>1.72:
            rect(EDGE,f,0,(b+cross)*.5,2*w,bar,6.322,.042)
        for s in (-1,1):
            line(EDGE,f,(0,cross),(s*w*.71,cross+rise*.70),.041,6.311)
        drop(RED if kind != "lower" else MINT,f,(0,t+.039,6.352),(.123,.133,.089),8,4)
        for s in (-1,1):
            drop(GOLD,f,(s*.157,t+.028,6.352),.046,5,2)
    shutters(f,w,b+.02,cross+.078)


def door(f):
    sill = path(pi)
    top, spring, w = 3.846,3.126,.72
    curve = arch(w,sill-.16,top,w,7 if lod else 20)
    slab(DARK,f,curve,6.282,.104)
    if not lod:
        for j in range(8):
            left = -.712+j*.178
            right = left+.165
            def height(x):
                return spring+math.sqrt(w*w-x*x)
            slab((EDGE,DARK,EDGE,SPICE)[j%4],f,[(left,sill-.157),(right,sill-.157),
                 (right,height(right)),(left,height(left))],6.302,.025)
        for z in (sill+.456,sill+1.341):
            rect(DARK,f,-.465,z,.471,.085,6.324,.031)
            for x in (-.62,-.324):
                drop(GOLD,f,(x,z,6.342),.032,6,3)
    border(ICE,f,curve[1:]+[curve[0]],6.344,.116,9)
    for s in (-1,1):
        x = s*.878
        p,q = at(f,x,sill-.186,6.347),at(f,x,spring+.047,6.347)
        # Bend a continuous stripe over each crook, with a small icing cuff.
        steps = 4 if lod else 10
        bend = [at(f,x+s*.146*(1-cos(pi*k/steps)),spring+.047+.146*sin(pi*k/steps),6.347)
                for k in range(1,steps+1)]
        end = bend[-1]-.112*Z
        tube(CANE,[p,q]+bend+[end],[.117,.103]+[.079]*steps+[.078],f[3],6 if lod else 10,True)
        drop(ICE,f,(x+s*.292,spring-.067,6.347),.091,5 if lod else 7,2 if lod else 3)
        if not lod:
            for z in (sill+.233*s+.206,spring-.082):
                tube(GOLD,[at(f,x,z-.036,6.347),at(f,x,z+.036,6.347)],.128,f[3],9,True)
    # Three small treads follow the grade. The centre is exactly the game anchor.
    for j in (-1,0,1):
        h = sill-j*.083
        rect(EDGE,f,j*.562,h-.105,.561,.21,6.512,.32,back=True)
        if not lod:
            rect(ICE,f,j*.562,h-.032,.558,.053,6.529,.041)
    wreath = shifted(f,(0,2.985,6.368))
    disc(MINT,wreath,.401,-.012,12 if lod else 28,.067)
    mint(wreath,.308,.013)
    if not lod:
        for j,(x,y) in enumerate(circle(18)):
            drop(GOLD if j%3 else RED,wreath,(x*.374,y*.374,0),.051,6,3)
        for j in range(11):
            a = pi*j/10
            drop((RED,MINT,LEMON)[j%3],f,(.744*cos(a),spring+.744*sin(a),6.44),.073,7,3)
    drop(GOLD,f,(.482,2.364,6.383),.101,6 if lod else 10,2 if lod else 5)
    # A projecting sugar lantern with a short cap and three dark ribs.
    rect(DARK,f,0,4.082,.241,.374,6.40,.214)
    drop(LIGHT,f,(0,4.076,6.493),(.129,.162,.121),7 if lod else 10,3 if lod else 5)
    if not lod:
        for z,r in [(3.94,.096),(4.221,.143)]:
            p = at(f,0,z,6.482)
            tube(GOLD,[p-.024*Z,p+.027*Z],r,X,10,True)
        for x in (-.094,0,.094):
            rect(DARK,f,x,4.077,.016,.279,6.62-abs(x)*.36,.029)


def skirt(i,a,f):
    # Sample the path on the actual planar wall, not the circumcircle.
    def floor(x):
        return path(a-math.atan2(x,WALL))
    steps = 2 if lod else 7
    xs = [-1.236+2.472*j/steps for j in range(steps+1)]
    if i != 8:
        if lod:
            patch(ICE,[[at(f,x,floor(x)+h,6.282) for x in xs] for h in (.018,.185)],closed=False)
        else:
            tube(ICE,[at(f,x,floor(x)+.12,6.261) for x in xs],.088,f[3],6)
    if i == 8:
        locations = (-1.095,1.095)
    else:
        locations = (-.794,.54) if not lod else (-.43,)
    for j,x in enumerate(locations):
        w = .293 if i==8 else (.76 if lod else .602+.157*sin(i*17+j))
        rise = .176+.074*cos(i*11+j)
        drop(SNOW,f,(x,floor(x)+.018,6.29),(w,rise,.211),7 if lod else 10,2 if lod else 4)
        if not lod and i!=8:
            x2 = x+.27
            drop(ROCK,f,(x2,floor(x2)+.061,6.39),(.229,.155,.163),6,3,False)
            drop(DUST,f,(x2,floor(x2)+.165,6.383),(.218,.086,.158),7,3)


def walls():
    half = WALL*math.tan(pi/16)
    for i in range(16):
        a = i*pi/8
        f = front(a)
        # Dark biscuit core behind separate 14 cm slabs with chamfered seams.
        rect(EDGE,f,0,1.87,2*half,4.94,WALL-.126)
        rect(COOKIE if i%3 else HONEY,f,0,1.86,2*half-.073,4.92,WALL,.14,side=SPICE,
             offset=(i*.493,i*.277))
        if i < 14:
            skirt(i,a,f)
        if i <= 4:
            window(f,.575,1.996,.533,"lower")
            window(f,2.536,3.742,.486,"upper")
            rect(EDGE,f,0,2.266,2*half,.112,6.294,0 if lod else .084)
            if not lod:
                tube(ICE,[at(f,x,2.309,6.309) for x in (-half,half)],.046,f[3],6)
                for x in (-1.03,1.03):
                    drop(GOLD,f,(x,2.255,6.31),.069,6,3)
        elif i == 8:
            door(f)
        elif i in (5,6,7,9):
            window(f,path(a+.137)+.47,3.752,.566,"main")
        elif i in (10,11,12):
            window(f,path(a+.138)+.416,3.993,.677,"strip")

        # Pendant royal icing swags, spaced to leave the lantern and clerestories clear.
        if i < 10 and i!=8:
            n = 4 if lod else 14
            arc = [(half*(2*j/n-1),4.219-.241*sin(pi*j/n)) for j in range(n+1)]
            if lod:
                patch(ICE,[[at(f,x,y+h,6.316) for x,y in arc] for h in (-.05,.05)],closed=False)
            else:
                tube(ICE,[at(f,x,y,6.317) for x,y in arc],.059,f[3],6)
                for j in (3,11):
                    x,y = arc[j]
                    drop(ICE,f,(x,y-.092,6.31),.057,5,2)
        # Corner columns are cut to grade. Omit entirely at the landing.
        c = a-pi/16
        if i == 15:
            continue
        low = path(c)+.016
        if low >= 4.18:
            continue
        cf = front(c)
        if lod:
            rect(ICE,cf,0,(4.23+low)/2,.171,4.23-low,6.414)
        else:
            tube(ICE,[polar(c,6.333,low-.094),polar(c,6.333,4.255)],.102,polar(c),8)
            count = max(1,int((4.24-low)/.315))
            for k in range(count):
                z = low+(k+.5)*(4.24-low)/count
                drop(ICE,cf,(0,z,6.367),(.128,.163,.114),6,3)
                if k%4 == 2:
                    drop(RED if i%2 else MINT,cf,(0,z,6.471),.063,5,2)


def chimney():
    global override
    override = "Chimney"
    # Brickwork is laid around a dark core with staggered joints on all four sides.
    rect(EDGE,STACK,0,0,.855,.855,6.864,6.264,back=True)
    for side in range(4):
        f = front(side*pi/2)
        f = (STACK[0],*f[1:])
        if not lod:
            for j in range(14):
                z = 2.15+.342*j
                for k in range(2):
                    slot = (j+side)%2
                    x = (k-.5)*.456 + (.022 if slot else -.022)
                    rect((COOKIE,SPICE,HONEY,SPICE)[(k+j+side)%4],f,x,z,.438,.316,.478,.066,
                         offset=(j*.135,k*.29))
        else:
            rect(SPICE,f,0,4.41,.94,4.82,.478,.071)
        if not lod:
            for j in range(1,14,2):
                rect(ICE,f,0,1.979+.342*j,.94,.032,.482,.024)
            mint(shifted(f,(0,5.932,.491)),.187)
    for z,w,h,m in [(2.12,1.04,.24,EDGE),(2.265,1.054,.105,SNOW),
                    (5.331,.981,.124,ICE),(6.451,1.008,.16,HONEY),
                    (6.634,1.074,.222,EDGE),(6.801,1.091,.142,ICE)]:
        rect(m,STACK,0,0,w,w,z+h/2,h,back=True)
    for j in range(4):
        x,y = ((-.373,-.373),(.373,-.373),(.373,.373),(-.373,.373))[j]
        drop(SNOW,STACK,(x,y,6.865),(.171,.171,.085),6 if lod else 9,2 if lod else 4)
        drop(RED if j%2 else MINT,STACK,(x,y,6.944),.107,5 if lod else 8,2 if lod else 4)
    if not lod:
        for i in range(12):
            a = i*pi/6
            v = polar(a)
            r = .483/max(abs(v.x),abs(v.y))
            p = STACK[0]+v*r+Z*6.803
            tube(ICE,[p,p-Z*(.168+.08*sin(7*i)),p-Z*(.24+.08*sin(7*i))],[.062,.056,.015],v,6)
    def loop(r,z):
        return [at(STACK,r*x,r*y,z) for x,y in circle(8 if lod else 18)]
    for m,profile in [(SPICE,[(.34,6.82),(.281,7.235)]),
                      (EDGE,[(.281,7.235),(.376,7.27),(.376,7.402)]),
                      (SNOW,[(.376,7.402),(.343,7.5),(.224,7.5)]),
                      (DARK,[(.224,7.5),(.202,6.88)])]:
        patch(m,[loop(r,z) for r,z in profile])
    disc(DARK,STACK,.212,6.886,8 if lod else 18)
    override = None


def empty(name, collection, parent=None, position=(0,0,0)):
    obj = bpy.data.objects.new(name,None)
    collection.objects.link(obj)
    obj.parent = parent
    obj.location = position
    obj.empty_display_size = .32
    return obj


def make_house(phone):
    global lod,batches,override
    lod,batches,override = phone,{},None
    name = NAME + ("_lod" if phone else "")
    collection = bpy.data.collections.new(name + "_art")
    scene.collection.children.link(collection)
    root = empty(name,collection)
    for label,xyz in ANCHORS.items():
        empty(label,collection,root,xyz)
    deck()
    rim()
    walls()
    chimney()
    triangles = 0
    for key,b in batches.items():
        triangles += sum(len(face)-2 for face in b.faces)
        points = np.asarray(b.points, dtype=float)
        assert np.isfinite(points).all(), key
        if key == "Chimney":
            assert np.max(np.abs(points[:,0]-3.5)) <= .5751
            assert np.max(np.abs(points[:,1]-9.5)) <= .5501
        else:
            radii = np.linalg.norm(points[:,:2],axis=1)
            assert radii.max() <= 6.6501, (key,radii.max())
            assert points[:,2].max() <= 4.8201, (key,points[:,2].max())
            inner = (radii <= 5.8) & (points[:,2] >= 4.5)
            assert np.all(points[inner,2] <= 4.5301), key
            phi = np.degrees(np.arctan2(points[:,0],points[:,1])) % 360
            landing = (phi>=318) & (phi<=345)
            assert np.all(points[landing,2] <= 4.5301), key
        b.finish(key,collection,root)
    print(name,"source triangles",triangles,flush=True)
    bpy.context.view_layer.update()
    return collection,root


def inspect_glb(filename, phone):
    # Count the actual indexed payload, after hard normals and UV seams split vertices.
    with open(filename,"rb") as stream:
        header = stream.read(12)
        assert header[:4] == b'glTF'
        length = int.from_bytes(stream.read(4),"little")
        assert stream.read(4) == b'JSON'
        gltf = json.loads(stream.read(length))
        payload = stream.read()
    access = gltf["accessors"]
    triangles,vertices = 0,0
    for mesh in gltf["meshes"]:
        for prim in mesh["primitives"]:
            attrs = prim["attributes"]
            assert "COLOR_0" not in attrs
            count = access[attrs["POSITION"]]["count"]
            vertices += count
            triangles += (access[prim["indices"]]["count"] if "indices" in prim else count)//3
    names = {n.get("name") for n in gltf["nodes"]}
    assert {*ANCHORS, "Chimney", NAME + ("_lod" if phone else "")} <= names, names
    assert triangles <= (5000 if phone else 45000), triangles
    mapping, changed = {}, False
    for mat in gltf["materials"]:
        name = mat["name"]
        mapping[name] = sets[name]
        if not sets[name]:
            continue
        pbr = mat["pbrMetallicRoughness"]
        assert "baseColorTexture" in pbr and "metallicRoughnessTexture" in pbr, name
        assert "normalTexture" in mat, name
        # Retain the exact linear factors even if this exporter drops a MixRGB constant.
        if not np.allclose(pbr.get("baseColorFactor",[1]*4),factors[name]):
            pbr["baseColorFactor"] = factors[name]
            changed = True
        # The packed image uses R for AO, G for roughness and B for metallic.
        if "occlusionTexture" not in mat:
            mat["occlusionTexture"] = dict(pbr["metallicRoughnessTexture"])
            changed = True
    if changed:
        chunk = json.dumps(gltf,separators=(",",":")).encode("utf-8")
        chunk += b" " * (-len(chunk)%4)
        with open(filename,"wb") as stream:
            stream.write(header[:8]+(20+len(chunk)+len(payload)).to_bytes(4,"little"))
            stream.write(len(chunk).to_bytes(4,"little")+b"JSON"+chunk+payload)
    texture_sets = sorted(set(mapping.values())-{None})
    assert len(texture_sets) <= (4 if phone else 8)
    assert all("bufferView" in img for img in gltf.get("images",[]))
    return dict(triangles=triangles,vertices=vertices,materials=list(mapping),
                material_textures=mapping,texture_sets=texture_sets)


def export(collection,root,phone):
    filename = os.path.join(args.out,root.name+".glb")
    bpy.ops.object.select_all(action='DESELECT')
    for obj in collection.objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root
    options = dict(filepath=filename,export_format='GLB',use_selection=True,
                   export_yup=True,export_apply=True,export_materials='EXPORT',
                   export_image_format='AUTO',export_texcoords=True,export_normals=True,
                   export_cameras=False,export_lights=False,export_animations=False)
    if 'export_vertex_color' in bpy.ops.export_scene.gltf.get_rna_type().properties:
        options['export_vertex_color'] = 'NONE'
    bpy.ops.export_scene.gltf(**options)
    result = inspect_glb(filename,phone)
    pts = np.array([tuple(obj.matrix_world @ V(corner)) for obj in collection.objects
                    if obj.type=='MESH' for corner in obj.bound_box])
    result["bounds"] = {"min":pts.min(axis=0).round(5).tolist(),"max":pts.max(axis=0).round(5).tolist()}
    result["file"] = os.path.basename(filename)
    return result


def retire(collection):
    # Free the exact Blender names before building the other variant.
    for obj in list(collection.objects):
        obj.select_set(False)
        obj.name = "PreviewTV_" + obj.name
    collection.hide_render = True
    collection.hide_viewport = True


def preview_scene():
    global batches,override
    batches,override = {},"Arena preview"
    context = bpy.data.collections.new("Preview only")
    scene.collection.children.link(context)
    cliff = material("Mock blue rock",color="59647D",gloss=.84)
    asphalt = material("Mock paved crest",color="575A65",gloss=.78)
    plow = material("Mock plowed snow",color="D3DBE5",gloss=.76)
    pine = material("Mock fir",color="1D433E",gloss=.88)
    rect(asphalt,WORLD,0,0,24,18,0,4.5,side=cliff,back=True)
    rect(ROCK,WORLD,0,9.5,24,1.2,2,2)
    rect(SNOW,WORLD,0,0,240,240,-4.5)
    # The rising lane overlaps the plateau and ends exactly at rel=4.4.
    angles = [pi/2+4.4*i/220 for i in range(221)]
    inner,outer = [[polar(a,r,4.5*i/220) for i,a in enumerate(angles)] for r in (5.5,11.5)]
    patch(plow,[inner,outer],closed=False)
    for row,flip in ((outer,False),(inner,True)):
        patch(cliff,[row,[V((p.x,p.y,-4.49)) for p in row]],closed=False,flip=flip)
    b = batch(cliff)
    for j in (0,-1):
        p,q = inner[j],outer[j]
        verts = [p,q,V((q.x,q.y,-4.49)),V((p.x,p.y,-4.49))]
        b.face(cliff,b.add(verts if j==0 else verts[::-1]),[(0,0),(6,0),(6,6),(0,6)])
    for i,(x,y,h) in enumerate([(-16,8,9),(-19,13,6),(15,10,8),(17,14,10),
                                (-12,18,6),(9,21,8),(-23,2,8),(24,3,9),(-6,24,7)]):
        for j in range(3):
            base = V((x,y,-4.53+(.08+.21*j)*h))
            radius = h*(.21-.04*j)
            tube(pine,[base,base+Z*h*.48],[radius,.025],X,10,True)
            tube(SNOW,[base+.091*h*Z,base+Z*h*.505],[.859*radius,.016],X,10,True)
    for key,b in batches.items():
        b.finish(key,context,None)
    override = None
    def light(label,kind,location):
        data = bpy.data.lights.new(label,kind)
        obj = bpy.data.objects.new(label,data)
        context.objects.link(obj)
        obj.location = location
        return obj
    sun = light("Winter sun",'SUN',(-10,4,3))
    sun.rotation_euler = V((1,-.4,-math.tan(rad(15))*math.hypot(1,.4))).to_track_quat('-Z','Y').to_euler()
    sun.data.angle = rad(5)
    lamp = light("Porch spill",'POINT',(0,-6.87,4.03))
    lamp.data.color = (1.,.48,.16)
    lamp.data.shadow_soft_size = .28
    camera = bpy.data.objects.new("Hill cameras",bpy.data.cameras.new("Hill lens"))
    context.objects.link(camera)
    scene.camera = camera
    camera.data.lens = 35
    camera.data.sensor_width = 36
    camera.data.clip_start = .025
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = args.samples
    scene.cycles.use_denoising = True
    scene.render.resolution_x,scene.render.resolution_y = 1280,720
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGB'
    scene.render.film_transparent = False
    world = bpy.data.worlds.new("Alpine sky")
    scene.world = world
    if not world.node_tree:
        world.use_nodes = True
    sky = next(n for n in world.node_tree.nodes if n.bl_idname=='ShaderNodeBackground')
    overview = (0,-45,32)
    center = (0,0,3)
    for name,eye,target in [
        ("overview_day",overview,center),("overview_night",overview,center),
        ("front_day",(0,-16,6.5),center),("front_night",(0,-16,6.5),center),
        ("back_day",(12,12,6),(0,0,2.5)),("roof_day",(2,-4,5.6),(-1,4,4.4)),
        ("top",(0,0,32),center),("lod_overview",overview,center)]:
        phone = name=="lod_overview"
        tv_collection.hide_viewport = phone
        tv_collection.hide_render = phone
        phone_collection.hide_render = not phone
        night = name.endswith("night")
        sky.inputs["Color"].default_value = (.13,.24,.62,1) if night else (.61,.76,1.,1)
        sky.inputs["Strength"].default_value = .05 if night else .8
        sun.data.color = (.43,.59,1.) if night else (1.,.736,.461)
        sun.data.energy = .34 if night else 3.65
        lamp.data.energy = 23 if night else 4
        camera.data.type = 'ORTHO' if name=="top" else 'PERSP'
        camera.data.ortho_scale = 16
        camera.location = eye
        camera.rotation_euler = (V(target)-V(eye)).to_track_quat('-Z','Y').to_euler()
        scene.render.filepath = os.path.abspath(os.path.join(args.previews,"hh_"+name+".png"))
        bpy.context.view_layer.update()
        bpy.ops.render.render(write_still=True)


tv_collection,tv_root = make_house(False)
tv_stats = export(tv_collection,tv_root,False)
retire(tv_collection)
phone_collection,phone_root = make_house(True)
phone_stats = export(phone_collection,phone_root,True)
report = {"coordinates":"Blender XYZ, metres, Z up",
          "anchors":ANCHORS, "anchors_gltf":{key:[x,z,-y] for key,(x,y,z) in ANCHORS.items()},
          "tv":tv_stats,"lod":phone_stats}
with open(os.path.join(args.out,NAME+".json"),"w",encoding="utf-8") as output:
    json.dump(report,output,indent=2)
if args.previews:
    preview_scene()
print("RESULT "+json.dumps({key:{k:report[key][k] for k in ("triangles","vertices")}
                            for key in ("tv","lod")}),flush=True)
