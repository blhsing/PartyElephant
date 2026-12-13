"""Open crevasse. Place the root at road height over the centre of the gap.
Snow falls at runtime. The lower walls fade into a dark, unlit floor.
"""
from math import sin, cos
import rally_common as c
import rally_deco_kit as d
from wkkit_hazards import Mesh

ASSET = "wk_pit"
BUDGET = 3200
MANIFEST = {
    "size": [12, 6, 12],
    "attach": "At gap centre and road height, scale XY to span. All geometry is at or below grade.",
    "animated": {}, "notes": "Recessed shadow basin with snow shelves and hanging ice. Add snow particles in game."
}
c.define("WKAbyss", "070719", 1, coat=0)
c.define("WKChasmStone", "11132E", .93, coat=0)
c.define("WKRiftStone", "213558", .83, coat=0)


def build():
    root = c.new_root(ASSET)
    m = Mesh()
    # Continuous square rim with no radial seams at the corners. The shelves
    # fold in and back out before plunging to a much darker lower stratum.
    outline = []
    for j in range(4):
        for i in range(12):
            t = i-6
            outline.append(((6, t), (-t, 6), (-6, -t), (t, -6))[j])
    rows = []
    for z, r, dz, dr in ((-6, 1, 0, 0), (0, 1, 0, 0), (-.07, .948, .064, .021),
                         (-.53, .843, .257, .065), (-.638, .827, .232, .068),
                         (-1.181, .916, .269, .059), (-2.375, .793, .435, .103),
                         (-3.438, .802, .551, .112), (-5.94, .606, 0, .152)):
        row = []
        for i, (x, y) in enumerate(outline):
            w = r+dr*(.59*sin(i*2.138)+.41*cos(i*.774))
            row.append((x*w, y*w, z+dz*cos(i*1.453)))
        rows.append(row)
    m.stack(rows, ["WKChasmStone", "Powder", "Powder", "Powder", "WKDepth",
                   "WKRiftStone", "WKChasmStone", "WKAbyss"], caps=False)
    for j, (x, y) in enumerate(outline):
        if j % 3 != 0:
            continue
        r = .832+.03*sin(j*4.7)
        h = .943+1.315*cos(3.574*j)**2
        w = .126+.123*sin(j*6.741)**2
        ring = [(x*r+u*w, y*r+v*w, -.618) for u, v in c.circle(6, j)]
        # Grow a short neck back into the ledge behind each ice tooth.
        d.jewel(m, (x*r*.969, y*r*.969, -h), ring, (x*.951, y*.951, -.159),
                "WindHollow" if j % 2 else "Glacier", True)
    for j, (x, y) in enumerate(outline):
        w = .643+.109*cos(j*4.31)
        h = .412+.139*sin(j*1.84)
        x, y = x*.844, y*.844
        m.ball((x, y, -.57), (w, w, h), "Powder", 9, 4)
        if j % 6 == 1:
            # Small non-emissive crystals under the rolled lip.
            for i in range(5):
                t = (i-2)*.228
                u = -.69*(x*cos(t)-y*sin(t))/(x*x+y*y)**.5
                v = -.69*(y*cos(t)+x*sin(t))/(x*x+y*y)**.5
                m.bead((x+u*w, y+v*w, -.57+.704*h), .032+.011*(i % 2), "WKSnowCrystal", 5)
    m.emit("Crevasse", root)
