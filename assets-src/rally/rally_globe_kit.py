"""Small, texture-free details shared by the 4 m Snow Globe modules."""
import math
import rally_common as c

LIGHTS = ("BulbRed", "Bulb", "BulbGreen", "BulbBlue")
c.define("GlobeHollyRed", "CE112C", rough=.24, metal=.32, coat=1)
c.define("GlobeSpruce", "007966", rough=.38, coat=.48)
c.define("GlobeMarine", "123B69", rough=.27, metal=.34, coat=.8)
c.define("GlobeMaple", "D88A42", rough=.48, coat=.34)
c.define("GlobeCherryWood", "9F4224", rough=.45, coat=.4)
c.define("GlobeHeartwood", "732815", rough=.54, coat=.18)
c.define("GlobeSnowShade", "A6CFF0", rough=.73, coat=.06)
c.define("GlobeCandy", "F71D39", rough=.22, coat=.92)
c.define("GlobeGunmetal", "394457", rough=.34, metal=.84, coat=.15)
c.define("GlobeSignal", "FFB000", rough=.28, metal=.17, coat=.7)
c.define("GlobeGranite", "596784", rough=.86, coat=0)
c.define("GlobeAshlar", "9BA8BF", rough=.78, coat=0)
c.define("GlobeLimestone", "D9D4C9", rough=.8, coat=0)


def sheet(mesh, points, color, axis='Z', side=1):
    """Single planar inlay. Orient the visible face even on mirrored panels."""
    d = 'XYZ'.index(axis)
    u, v = (d+1) % 3, (d+2) % 3
    area = sum(a[u]*b[v]-b[u]*a[v] for a, b in zip(points, points[1:]+points[:1]))
    start = len(mesh.verts)
    mesh.verts.extend(points if area*side > 0 else points[::-1])
    mesh.faces.append(tuple(range(start, start+len(points))))
    mesh.colors.append(color)
    mesh.smooth.append(True)


def decal(mesh, center, outline, color, axis='Z', side=1):
    sheet(mesh, [c.axial(center, axis, 0, u, v) for u, v in outline], color, axis, side)


def star(mesh, center, r, mat="Tinsel", axis='Z', side=1, tips=4):
    decal(mesh, center, [(x*t, y*t) for i, (x, y) in enumerate(c.circle(2*tips, c.PI/2))
                        for t in [r*(.37 if i % 2 else 1)]], mat, axis, side)


def strip(mesh, rows, mat, smooth=True):
    """Open ribbon of paired vertices. Supply left/right pairs along the run."""
    start = len(mesh.verts)
    for a, b in rows:
        mesh.verts.extend((a, b))
    for i in range(len(rows)-1):
        j = start+2*i
        mesh.faces.append((j, j+1, j+3, j+2))
        mesh.colors.append(mat if isinstance(mat, str) else mat[i])
        mesh.smooth.append(smooth)


def bulb(mesh, pos, radius, mat, n=6):
    mesh.ball(pos, (radius, radius, radius*1.14), mat, n, 2)


def festoon(mesh, path, radius, colors=LIGHTS, wire="FirDark", n=5):
    """A round cord in the XZ plane with bulbs hanging from it."""
    mesh.sweep(path, [(u*radius*.24, v*radius*.24) for u, v in c.circle(4)], wire)
    for i, (x, y, z) in enumerate(path):
        bulb(mesh, (x, y, z-radius*.98), radius, colors[i % len(colors)], n)


def board(mesh, center, size, mat, axis='X', bevel=.036):
    """Chamfer the long edges of a timber and keep its end grain flat."""
    d = 'XYZ'.index(axis)
    w, h = [size[i] for i in ((1, 2), (0, 2), (0, 1))[d]]
    mesh.stack([[c.axial(center, axis, s*size[d]/2, u, v)
                 for u, v in c.rounded(w, h, bevel)] for s in (-1, 1)], mat, caps=False)


def grain(mesh, center, length, mat, axis='Z', side=1, width=.026):
    decal(mesh, center, [(-length*.5, 0), (-length*.19, width), (.10*length, 0),
                         (.5*length, width*.52), (.09*length, -width*.69)], mat, axis, side)


def snow_cap(mesh, x, y, top, width, depth, height):
    """Rolled powder edge with a shallow, uneven overhang."""
    mesh.stack([[(x+u, y+v, top-height*t)
                 for u, v in c.rounded(width-inset, depth-inset, r)]
                for t, inset, r in ((1, .085, .09), (.68, 0, .10),
                                    (.31, .014, .11), (0, .155, .115))], "Powder")


def snow_lip(mesh, side, stations, inner, edge):
    """Curled snow edge. Stations give y, driving height and depth of the drip."""
    run = stations if side > 0 else stations[::-1]
    rows = [((side*inner, y, z), (side*edge, y, z-.014), (side*edge, y, z-drop))
            for y, z, drop in run]
    strip(mesh, [(a, b) for a, b, _ in rows], "Powder")
    strip(mesh, [(b, c) for _, b, c in rows], "Powder")


def holly(mesh, x, y, z, side, r):
    """Pair of serrated leaves and a lacquered berry on a front or rear panel."""
    for d in (-1, 1):
        decal(mesh, (x, y, z), [(d*r*u, r*v) for u, v in (
              (0, 0), (.35, .49), (.42, .31), (.98, .41),
              (.71, -.12), (.85, -.21), (.36, -.27))], "Forest", 'Y', side)
    mesh.ball((x, y+side*r*.07, z), (r*.31, r*.27, r*.34), "Berry", 5, 1)


def polar(mesh, start, angle, radius=0):
    """Place a locally modelled ornament with its +X pointing out from the hub."""
    co, si = math.cos(angle), math.sin(angle)
    mesh.verts[start:] = [((radius+x)*co-y*si, (radius+x)*si+y*co, z)
                          for x, y, z in mesh.verts[start:]]


def brace(mesh, a, b, width, start, stop, mat, axis='X'):
    """Rectangular timber between two points in a side or end elevation."""
    u, v = a
    x, y = b
    scale = width*.5/math.hypot(x-u, y-v)
    du, dv = (v-y)*scale, (x-u)*scale
    mesh.prism([(u+du, v+dv), (x+du, y+dv), (x-du, y-dv), (u-du, v-dv)],
               start, stop, mat, axis)


def pennants(mesh, s, length, top, count):
    """Swallowtail satin flags tied to a brass cord under the bridge lip."""
    decal(mesh, (s*1.988, 0, top), c.rounded(length, .052, 0), "Brass", 'X', s)
    pitch = length/count
    for i in range(count):
        y = (i+.5)*pitch-length/2
        decal(mesh, (s*1.992, y, top-.014),
                [(u*pitch, z) for u, z in ((-.39, 0), (.39, 0), (.36, -.359),
                                           (0, -.226), (-.36, -.359))],
                ("Satin", "Tinsel", "GlobeSpruce")[i % 3], 'X', s)
