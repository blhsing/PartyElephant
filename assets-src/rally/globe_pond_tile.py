"""Frosted 20 cm pond cell. Place root at z=.8 for the 1 m driving surface."""
import math
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_pond_tile"
BUDGET = 300
SIZE = 4
TOP = .20
c.define("GlobePondDeep", "227CB8", rough=.36, coat=.21)
c.define("GlobeBlueIce", "7FCBFF", rough=.14, coat=.82, alpha=.47)
c.define("GlobeFrostedIce", "A8DCFF", rough=.32, coat=.48, alpha=.54)
c.define("GlobeRime", "F6FDFF", rough=.65, coat=.1, alpha=.32)
c.define("GlobeHoarfrost", "C7FFFF", rough=.47, coat=.36, glow=.39)
c.define("GlobePearl", "9FF9FF", rough=.13, coat=.91, alpha=.74, glow=.27)
FISSURES = [
    [(-1.92, .18), (-1.39, .33), (-1.24, .16), (-.63, .13), (-.27, -.36),
     (.23, -.43), (.62, -.88), (1.19, -.94), (1.66, -1.57)],
    [(-.63, .13), (-.42, .63), (-.09, .78), (-.05, 1.13), (.64, 1.78)],
    [(-.27, -.36), (-.74, -.65), (-.71, -.93), (-1.27, -1.51)],
    [(.62, -.88), (.99, -.29), (1.29, -.31), (1.82, .17)],
    [(-.09, .78), (.62, .61), (.82, .32)],
]


def fracture(m, path, thickness, z, color):
    pairs = []
    for i, (x, y) in enumerate(path):
        a, b = path[max(i-1, 0)], path[min(i+1, len(path)-1)]
        dx, dy = b[0]-a[0], b[1]-a[1]
        t = thickness*(1-.95*i/(len(path)-1))/math.hypot(dx, dy)
        pairs.append(((x-dy*t, y+dx*t, z), (x+dy*t, y-dx*t, z)))
    g.strip(m, pairs, color)


def fern(m, x, y, angle, length):
    # White fern fronds crystallising inwards from the snow line.
    co, si = math.cos(angle), math.sin(angle)
    outline = [(0, -.045), (.217, -.059), (.12, -.284), (.43, -.093),
               (.36, -.269), (.649, -.078), (.61, -.203), (.834, -.052)]
    leaf = outline+[(1, 0)]+[(u, -v) for u, v in reversed(outline)]
    g.decal(m, (x, y, .157), [(length*(co*u-si*v), length*(si*u+co*v))
                             for u, v in leaf], "GlobeHoarfrost")


def build():
    root = c.new_root(ASSET)
    ice = c.Mesh()
    # Only the deep bed is opaque. Separate the frosted face from the clear bevel.
    ice.stack([[(x, y, z) for x, y in c.rounded(w, w, 0)]
               for z, w in ((0, SIZE-.056), (.084, SIZE), (.16, SIZE-.161))],
              "GlobeBlueIce", caps=False)
    ice.colors[-2:] = ["GlobePondDeep", "GlobeFrostedIce"]
    # A thin milky band under the scalloped snow edge leaves the centre clear.
    ice.stack([[(x, y, z) for x, y in c.rounded(w, w, r)]
               for w, r, z in ((3.802, .249, .1605), (2.946, .512, .161))], "GlobeRime")
    for data in (ice.faces, ice.colors, ice.smooth):
        del data[-2:]
    # Rolled banks with thick corners, soft hummocks and low saddles.
    # The outer edge and highest packed snow stay on the grid planes.
    border = [(2, 2), (1.1, 2), (.38, 2), (-.58, 2), (-1.34, 2),
              (-2, 2), (-2, .88), (-2, -.19), (-2, -.92),
              (-2, -2), (-1.18, -2), (-.23, -2), (.7, -2), (1.26, -2),
              (2, -2), (2, -1.11), (2, -.39), (2, .45), (2, 1.27)]
    widths = (.726, .87, .821, .911, .869, .755, .89, .828, .879,
              .737, .843, .908, .81, .876, .743, .837, .902, .812, .877)
    rings = [[], [], [], []]
    for i, ((x, y), w) in enumerate(zip(border, widths)):
        crest = TOP if w < .8 else TOP-(.004 if i % 2 else .024)
        for ring, (r, z) in zip(rings, ((1, .086), (.977, crest-.028),
                                         ((1+w)*.5, crest), (w, .153))):
            ring.append((x*r, y*r, z))
    ice.stack(rings, "Powder")
    # The dark core shows through the open middle.
    for data in (ice.faces, ice.colors, ice.smooth):
        del data[-2:]
    ice.emit("Trim_Ice", root)
    marks = c.Mesh()
    for i, line in enumerate(FISSURES):
        width = .082 if not i else .052
        if i < 2:
            fracture(marks, [(x+.044, y-.046) for x, y in line], width, .111+i*.003, "GlobePondDeep")
        fracture(marks, line, width*.68, .145+i*.002, "Sparkle")
    fern(marks, -1.75, 1.55, -.78, 1.10)
    fern(marks, 1.77, 1.40, -2.49, .958)
    fern(marks, -.65, -1.79, 1.27, .784)
    for x, y, r in ((-1.319, -.586, .165), (1.406, .403, .202), (.16, 1.498, .092)):
        g.star(marks, (x, y, .162), r, "Sparkle")
    for x, y, z, r in ((-.23, .261, .116, .086), (-.062, .415, .081, .049),
                       (.924, -1.484, .122, .091), (.687, -1.423, .084, .059),
                       (-1.49, -.948, .129, .069)):
        marks.ball((x, y, z-.016), (r, r, r*.47), "GlobePearl", 4, 1)
    marks.emit("Trim_Reflections", root)
