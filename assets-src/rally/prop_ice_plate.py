"""Fractured lake floe. Drop any shard independently from its bottom centre."""
import math
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_ice_plate"
BUDGET = 700
THICKNESS = .136
GAP = .011
# Every crack is shared by its neighbours in reverse order.
CORE = (.17, -.128)
A, B, C, D, E, F = [(-1.965, -.639), (-.911, -1.779), (1.276, -1.571),
                   (2.037, .38), (.502, 1.811), (-1.412, 1.387)]
CRACKS = [(A, (-1.05, -.248), (-.72, -.447), CORE),
          (C, (.816, -.712), (.689, -.85), CORE),
          (D, (1.33, .166), (1.08, .337), CORE),
          (F, (-.602, .651), (-.357, .742), CORE)]
CORNERS = [(B,), (), (E,), ()]
# Thin splinter cracks start at a break and feather into the driving face.
VEINS = (((-.72, -.469), (-.52, -.888), (-.233, -.917), (.025, -1.453)),
         ((.835, -.715), (1.121, -.555), (1.116, -.38), (1.575, -.237)),
         ((1.09, .349), (.673, .601), (.685, .835), (.22, 1.206)),
         ((-.617, .64), (-.982, .381), (-1.177, .466), (-1.548, .18)))


def inset_ring(points, distance):
    """Offset neighbouring edges equally so the crack stays open at bends."""
    def normal(a, b):
        dx, dy = b[0]-a[0], b[1]-a[1]
        length = math.hypot(dx, dy)
        return -dy/length, dx/length

    for i, p in enumerate(points):
        a, b = normal(points[i-1], p)
        u, v = normal(p, points[(i+1) % len(points)])
        scale = distance/(1+a*u+b*v)
        yield p[0]+scale*(a+u), p[1]+scale*(b+v)


def dress_rim(m, a, b):
    dx, dy = b[0]-a[0], b[1]-a[1]
    length = math.hypot(dx, dy)

    def point(t, inset, z):
        return a[0]+t*dx-dy*inset/length, a[1]+t*dy+dx*inset/length, THICKNESS+z

    # Low ridges of windblown powder with small flecks beyond the drift.
    rows = []
    for t, w, h in ((.083, .011, .004), (.23, .069, .037),
                    (.52, .091, .052), (.683, .027, .021), (.811, .006, .002)):
        rows.append([point(t, .082+w*u, h*v-.005) for u, v in c.circle(5)])
    m.stack(rows, "Powder")
    m.glint(point(.81, .137, .023), .092, "Sparkle", 'Z')
    m.glint(point(.271, .198, .013), .054, "Sparkle", 'Z')
    m.bead(point(.694, .16, .006), .029, "Powder", 5)


def build():
    c.define("Rime", "BCF1FF", rough=.31, coat=.72, glow=.33, alpha=.78)
    c.define("BlueEdge", "2FBAF3", rough=.16, coat=1, glow=.61, alpha=.82)
    root = c.new_root(ASSET)
    for i, edge in enumerate(CRACKS):
        boundary = edge[::-1]+CORNERS[i]+CRACKS[(i+1) % 4][:-1]
        x0 = sum(x for x, y in boundary)/len(boundary)
        y0 = sum(y for x, y in boundary)/len(boundary)
        shard = Mesh()
        rows = []
        for z, inset in ((0, .018), (.022, 0), (THICKNESS-.035, 0), (THICKNESS, .031)):
            rows.append([(x, y, z) for x, y in inset_ring(boundary, GAP+inset)])
        shard.stack(rows, ["BlueEdge", "IceGlass", "Rime"], caps=False)
        shard.colors[-2:] = ["Rime", "IceGlass"]
        for j in range(3, 4+len(CORNERS[i])):
            dress_rim(shard, boundary[j], boundary[j+1])
        vein = VEINS[i]
        for j, (a, b) in enumerate(zip(vein, vein[1:])):
            shard.rod((*a, THICKNESS), (*b, THICKNESS), .016-.005*j, "Rime", 4, .011-.005*j)
        x, y = vein[1]
        shard.rod((x, y, THICKNESS), ((x+vein[3][0])/2, y+.164*(-1)**(i+1), THICKNESS),
                  .01, "Sparkle", 4, .001)
        shard.verts = [(x-x0, y-y0, z) for x, y, z in shard.verts]
        shard.emit("Shard_"+str(i+1), root, pos=(x0, y0, 0))
