"""Frosted 20 cm pond cell. Place root at z=.8 for the 1 m driving surface."""
import math
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_pond_tile"
BUDGET = 240
SIZE = 4
TOP = .20
c.define("GlobePondDeep", "0772B9", rough=.24, coat=.86)
c.define("GlobePondBlue", "00B3E5", rough=.33, coat=.75)
c.define("GlobeHoarfrost", "BEF4FF", rough=.64, coat=.33, glow=.15)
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


def build():
    root = c.new_root(ASSET)
    ice = c.Mesh()
    ice.stack([[(x, y, z) for x, y in c.rounded(w, w, 0)]
               for z, w in ((0, SIZE-.068), (.036, SIZE), (.126, SIZE), (.149, SIZE-.013),
                            (.15, SIZE-.291), (.158, SIZE-.42))],
              ["GlobePondDeep", "GlobePondDeep", "GlobeHoarfrost", "Powder", "GlobePondBlue"], caps=False)
    ice.colors[-1] = "GlobePondBlue"
    # A flat, continuous clear lid over submerged fissures and trapped air.
    ice.stack([[(x, y, z) for x, y in c.rounded(w, w, 0)]
               for z, w in ((.118, SIZE-.009), (.184, SIZE), (TOP, SIZE-.032))],
              "IceGlass", caps=False)
    ice.emit("Trim_Ice", root)
    marks = c.Mesh()
    for i, line in enumerate(FISSURES):
        width = .049 if not i else .028
        fracture(marks, [(x+.023, y-.027) for x, y in line], width, .163+i*.001, "GlobePondDeep")
        fracture(marks, line, width*.72, .177+i*.001, "GlobeHoarfrost")
    for x, y, r in ((-1.38, 1.25, .12), (1.3, .85, .162), (.09, -1.35, .108)):
        g.star(marks, (x, y, .193), r, "Sparkle")
        g.decal(marks, (x-.189, y-.103, .181),
                [(u*r*.47, v*r*.39) for u, v in c.circle(6)], "IceGlass")
    marks.emit("Trim_Reflections", root)
