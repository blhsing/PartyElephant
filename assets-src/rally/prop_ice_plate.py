"""Fractured lake floe. Drop any shard independently from its bottom centre."""
import math
import rally_common as c

ASSET = "prop_ice_plate"
BUDGET = 280
THICKNESS = .40
GAP = .028
# Every crack is shared by its neighbours in reverse order.
CORE = (.17, -.128)
A, B, C, D, E, F = [(-1.965, -.639), (-.911, -1.779), (1.276, -1.571),
                   (2.037, .38), (.502, 1.811), (-1.412, 1.387)]
CRACKS = [(A, (-1.05, -.248), (-.72, -.447), CORE),
          (C, (.816, -.712), (.689, -.85), CORE),
          (D, (1.33, .166), (1.08, .337), CORE),
          (F, (-.602, .651), (-.357, .742), CORE)]
CORNERS = [(B,), (), (E,), ()]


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


def build():
    root = c.new_root(ASSET)
    for i, edge in enumerate(CRACKS):
        boundary = edge[::-1]+CORNERS[i]+CRACKS[(i+1) % 4][:-1]
        x0 = sum(x for x, y in boundary)/len(boundary)
        y0 = sum(y for x, y in boundary)/len(boundary)
        shard = c.Mesh()
        rows = []
        for z, inset in ((0, .017), (THICKNESS-.119, 0), (THICKNESS, .039)):
            rows.append([(x-x0, y-y0, z) for x, y in inset_ring(boundary, GAP+inset)])
        shard.stack(rows, ["Ice", "Frost"])
        shard.colors[-1] = "Ice"
        shard.emit("Shard_"+str(i+1), root, .009, (x0, y0, 0), 0)
