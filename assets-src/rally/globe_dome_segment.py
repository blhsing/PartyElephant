"""One 15-degree sector centred on +Y. All 24 roots coincide at the globe centre."""
import math
import rally_common as c

ASSET = "globe_dome_segment"
BUDGET = 500
SECTORS = 24
STEPS = 7
OUTER = 40
# The last stations face the playing area. Project the brass towards
# the centre so it remains visible below the snow shelf from kart height.
CROSS = [(36, 0, "Plum"), (39.76, 0, "Plum"), (OUTER, .178, "Caramel"),
         (OUTER, .514, "Gold"), (39.81, .654, "Caramel"), (39.81, 1.21, "Gold"),
         (OUTER, 1.304, "Gold"), (OUTER, 1.579, "Frost"), (39.702, 1.922, "Frost"),
         (39.332, 2, "Frost"), (37.734, 2, "Frost"), (36.302, 1.848, "Snow"),
         (36.008, 1.567, "Caramel"), (36.131, 1.457, "Caramel"),
         (36.131, 1.261, "Gold"), (36, 1.195, "Gold"), (36, .876, "Gold"),
         (36.128, .788, "Caramel"), (36.128, .309, "Plum"), (36, .209, "Plum")]
GLASS = [(38.318, 1.946, "Ice"), (38.726, 1.946, "Glass"),
         (38.635, 3.368, "Frost"), (38.516, 3.5, "Frost"), (38.313, 3.5, "Glass"),
         (38.213, 3.399, "Glass"), (38.24, 3.111, "Snow"),
         (38.247, 3.034, "Glass"), (38.302, 2.182, "Ice")]


def build():
    root = c.new_root(ASSET)
    for name, profile in (("Base", CROSS), ("GlassLip", GLASS)):
        rim = c.Mesh()
        rows = []
        for j in range(STEPS+1):
            angle = (j/STEPS-.5)*c.TAU/SECTORS
            rows.append([(math.sin(angle)*r, math.cos(angle)*r, z) for r, z, _ in profile])
        rim.stack(rows, profile[0][2], caps=False)
        rim.colors[:-2] = [mat for _, _, mat in profile]*STEPS
        rim.emit("Trim_"+name, root)
    badge = c.Mesh()
    badge.star((0, 35.973, 1.029), .395, .116, "Cream")
    badge.emit("Trim_Inlay", root)
