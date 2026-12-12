"""Fractured lake floe. Drop any shard independently from its bottom centre."""
import math
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_ice_plate"
BUDGET = 700
THICKNESS = .20
SPARKLE_SCALE = 1.30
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
         ((1.103, .374), (.673, .601), (.685, .835), (.22, 1.206)),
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
    for t, w, h in ((.087, .021, .011), (.23, .069, .037),
                    (.52, .091, .052), (.945, .026, .012)):
        rows.append([point(t, .112+.985*w*u, h*v-.003) for u, v in c.circle(4)])
    m.stack(rows, "Powder")
    for t, inset, r in ((.252, .251, .158), (.505, .202, .132), (.726, .284, .193)):
        m.glint(point(t, inset, .245*r), r*SPARKLE_SCALE, "IceFlash", 'Z', height=.48/SPARKLE_SCALE)


def build():
    c.define("DeepIce", "0050AC", rough=.14, metal=.19, coat=1, alpha=.93)
    c.define("LakeIce", "139EFA", rough=.085, coat=1, alpha=.72)
    c.define("Rime", "BCF6FF", rough=.18, coat=1, glow=.52, alpha=.92)
    c.define("IceFlash", "E1FFFF", rough=.12, glow=7)
    c.define("IceUnderlight", "0088FF", rough=.17, glow=3.6, coat=.32)
    root = c.new_root(ASSET)
    for i, edge in enumerate(CRACKS):
        boundary = edge[::-1]+CORNERS[i]+CRACKS[(i+1) % 4][:-1]
        x0 = sum(x for x, y in boundary)/len(boundary)
        y0 = sum(y for x, y in boundary)/len(boundary)
        shard = Mesh()
        rows = []
        for z, inset in ((0, .012), (.073, 0), (THICKNESS-.041, 0), (THICKNESS, .054)):
            rows.append([(x, y, z) for x, y in inset_ring(boundary, GAP+inset)])
        shard.stack(rows, ["DeepIce", "LakeIce", "Rime"], caps=False)
        shard.colors[-2:] = ["DeepIce", "LakeIce"]
        for j in range(3, 4+len(CORNERS[i])):
            # Illuminate the outward lower bevel only, keeping cracks dark.
            shard.colors[j] = "IceUnderlight"
            dress_rim(shard, boundary[j], boundary[j+1])
        vein = VEINS[i]
        for j, (a, b) in enumerate(zip(vein, vein[1:])):
            shard.rod((*a, THICKNESS), (*b, THICKNESS), .022-.006*j, "Rime", 4, .015-.006*j)
        x, y = vein[1]
        shard.rod((x, y, THICKNESS), ((x+vein[3][0])/2, y+.164*(-1)**(i+1), THICKNESS),
                  .013, "Sparkle", 4, .002)
        x, y = vein[2]
        u, v = vein[3]
        shard.rod((x, y, THICKNESS), (x+.41*(u-x)-.22*(v-y),
                  y+.41*(v-y)+.22*(u-x), THICKNESS), .011, "Rime", 4, .002)
        shard.verts = [(x-x0, y-y0, z) for x, y, z in shard.verts]
        shard.emit("Shard_"+str(i+1), root, pos=(x0, y0, 0))
