"""A grounded, matte gift box with cross-wrapped fabric and open bow."""
import math
import rally_common as c

ASSET = "prop_present"
BUDGET = 480
SIZE = 3.0
ROLL = .145
STRAP = .416
BOW = 1.106
RIBBON = "Satin"


def build():
    root = c.new_root(ASSET)
    paper = c.Mesh()
    # Quarter-round edge, sampled at 0, 45 and 90 degrees.
    k = ROLL*(1-math.sqrt(.5))
    layers = [(0, ROLL), (k, k), (ROLL, 0), (SIZE-ROLL, 0),
              (SIZE-k, k), (SIZE, ROLL)]
    paper.stack([[(x, y, z) for x, y in c.rounded(SIZE-2*d, SIZE-2*d, .203-d, 2)]
                 for z, d in layers], "Paper")
    paper.emit("Trim_Wrapping", root, c.PROP_INK, floor=0)

    straps = c.Mesh()
    for i in range(2):
        rows = []
        for x, z in c.rounded(SIZE+.048, SIZE+.024+i*.032, .14):
            row = []
            for d, w in c.rounded(.046, STRAP, 0):
                a = x + math.copysign(1, x)*d
                b = max(.002, SIZE/2+.012+i*.016+z+math.copysign(1, z)*d)
                row.append((a, w, b) if i else (w, a, b))
            rows.append(row)
        straps.stack(rows, RIBBON, loop=True)
    straps.emit("Trim_Ribbon", root)
    c.bow(root, (0, 0, SIZE+.248), BOW, RIBBON)
