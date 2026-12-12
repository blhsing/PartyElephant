"""A tall satin gateway with raised welts, forked tails and an open bow."""
import math
import rally_common as c

ASSET = "prop_ribbon_arch"
BUDGET = 720
SPAN = 13.34         # centre to centre
RISE = 2.80
APEX = 7.65
WIDTH = 1.26
DEPTH = .705
STEPS = 12
BOW = 3.024
RED = "Satin"


def build():
    root = c.new_root(ASSET)
    half = SPAN/2
    path = [(-half, 0, 0)]
    path += [(-half*math.cos(c.PI*i/STEPS), 0, APEX-RISE+RISE*math.sin(c.PI*i/STEPS))
             for i in range(STEPS+1)]
    path.append((half, 0, 0))
    arch = c.Mesh()
    arch.sweep(path, c.rounded(WIDTH, DEPTH, .087), RED)
    arch.emit("Trim_Arch", root, c.PROP_INK, floor=0)
    # Two raised gold borders stay legible at the approach to the gate.
    edge = c.Mesh()
    tails = c.Mesh()
    for s in (-1, 1):
        edge.sweep([(x, -DEPTH/2, z) for x, y, z in path],
                   [(u+s*.421, v) for u, v in c.rounded(.141, .068, 0)], "Gold")
        fold = [(.067, 8.43), (.376, 8.84), (2.326, 8.024), (3.651, 7.127),
                (2.716, 7.366), (2.779, 6.841), (1.855, 7.388)]
        tails.stack([[(s*x, y, z) for x, z in fold] for y in (-.576, -.336)], RED)
        tails.box((s*half, 0, .302), (1.307, .836, .604), "Gold", 0, .097)
    edge.emit("Trim_Selvedge", root)
    tails.emit("Trim_Tails", root, c.PROP_INK, floor=0)
    c.bow(root, (0, -.437, APEX+1.16), BOW, RED, "Gold", .022)
