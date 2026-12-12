"""Frosted 20 cm pond cell. Place root at z=.8 for the 1 m driving surface."""
import math
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_pond_tile"
BUDGET = 300
SIZE = 4
TOP = .20
c.define("GlobePondDeep", "002C79", rough=.23, coat=.68)
c.define("GlobeBlueIce", "007ED7", rough=.105, coat=.97, alpha=.61)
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
    g.decal(m, (x, y, .193), [(length*(co*u-si*v), length*(si*u+co*v))
                             for u, v in leaf], "GlobeHoarfrost")


def build():
    root = c.new_root(ASSET)
    ice = c.Mesh()
    # Deep blue bed and a single translucent volume. Leave the sides exposed.
    ice.prism(c.rounded(SIZE-.056, SIZE-.056, 0), 0, .032, "GlobePondDeep", 'Z')
    ice.stack([[(x, y, z) for x, y in c.rounded(w, w, 0)]
               for z, w in ((.023, SIZE-.04), (.061, SIZE), (.13, SIZE),
                            (.196, SIZE-.163))], "GlobeBlueIce", caps=False)
    # A bevel of frost and irregular packed snow, never above the 20 cm plane.
    border = [(2, 2), (.61, 2), (-.93, 2), (-2, 2), (-2, .82), (-2, -.57),
              (-2, -2), (-.79, -2), (.48, -2), (2, -2), (2, -.31), (2, .95)]
    widths = (.81, .93, .91, .86, .915, .947, .824, .944, .912, .867, .92, .953)
    ice.stack([[(x*r, y*r, z) for (x, y), w in zip(border, widths)
                for r in [w if inner else scale]]
               for z, scale, inner in ((.131, 1, False), (.182, .985, False),
                                       (TOP, .97, False), (TOP, 1, True))],
              ["GlobeHoarfrost", "Powder", "Powder"])
    # Remove the two closures of the rim so the transparent centre stays open.
    for data in (ice.faces, ice.colors, ice.smooth):
        del data[-2:]
    ice.emit("Trim_Ice", root)
    marks = c.Mesh()
    for i, line in enumerate(FISSURES):
        width = .082 if not i else .052
        if i < 2:
            fracture(marks, [(x+.044, y-.046) for x, y in line], width, .111+i*.003, "GlobePondDeep")
        fracture(marks, line, width*.68, .183+i*.002, "Sparkle")
    fern(marks, -1.75, 1.55, -.78, 1.10)
    fern(marks, 1.77, 1.40, -2.49, .958)
    fern(marks, -.65, -1.79, 1.27, .784)
    for x, y, r in ((-1.319, -.586, .165), (1.406, .403, .202), (.16, 1.498, .092)):
        g.star(marks, (x, y, .199), r, "Sparkle")
    for x, y, z, r in ((-.23, .261, .116, .086), (-.062, .415, .081, .049),
                       (.924, -1.484, .122, .091), (.687, -1.423, .084, .059),
                       (-1.49, -.948, .129, .069)):
        marks.ball((x, y, z), (r, r, r*.59), "GlobePearl", 6, 1)
    marks.emit("Trim_Reflections", root)
