"""Peppermint tree. Plant the foot on the verge with +X pointing across the road."""
import math
import rally_common as c

ASSET = "prop_candy_cane_tree"
BUDGET = 520
RADIUS = .57
BEND = 2.45
STEM = 6.02
DROP = .597
SIDES = 8
BANDS = 13
STRIPE = ("Red", "Snow")
BRANCH_RADIUS = .316
BRANCH = [(0, 2.18), (.81, 2.524), (1.23, 3.196), (1.351, 3.957),
          (1.721, 4.407), (2.365, 4.45), (2.806, 4.05), (2.848, 3.523),
          (2.625, 3.226)]


def build():
    root = c.new_root(ASSET)
    length = STEM+c.PI*BEND+DROP

    def point(t, u, v):
        angle = min(c.PI, max(0, (t-STEM)/BEND))
        x = BEND-(BEND-u)*math.cos(angle)
        z = min(t, STEM)+(BEND-u)*math.sin(angle)-max(0, t-STEM-c.PI*BEND)
        return x, v, z

    # Spend the stripe boundaries on the curvature, especially at the crown.
    rows = []
    for i in range(BANDS+1):
        row = []
        for a, b in c.circle(SIDES):
            shift = .318*a if 0 < i < BANDS else 0
            row.append(point(i*length/BANDS+shift, RADIUS*a, RADIUS*b))
        rows.append(row)
    rows.append([point(length+.385, a*.332, b*.332) for a, b in c.circle(SIDES)])
    candy = c.Mesh()
    candy.stack(rows, [STRIPE[i % 2] for i in range(BANDS)]+[STRIPE[0]])
    candy.emit("Trim_Peppermint", root, c.PROP_INK, floor=0)

    branches = c.Mesh()
    for side in (-1, 1):
        branches.sweep([(side*x, 0, z) for x, z in BRANCH],
                       [(a*BRANCH_RADIUS, b*BRANCH_RADIUS) for a, b in c.circle(6)],
                       ["Red", "Red", "Snow", "Snow", "Red", "Red", "Snow", "Snow"])
    branches.emit("Trim_Hooks", root)
    base = c.Mesh()
    base.stack([[(a*r, b*r, z) for a, b in c.circle(8)]
                for z, r in ((0, .855), (.15, .924), (.388, .648))], "Frost")
    base.emit("Trim_SnowBoot", root)
