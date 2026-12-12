"""Processional satin arch, wired fir swags and gift plinths."""
import math
import rally_common as c
from rally_props_kit import Mesh, LIGHTS

ASSET = "prop_ribbon_arch"
BUDGET = 1800
SPAN = 13.34
RISE = 2.80
APEX = 7.65
WIDTH = 1.26
DEPTH = .705
STEPS = 18
BOW = 2.54


def build():
    root = c.new_root(ASSET)
    half = SPAN/2
    path = [(-half, 0, 1.4)]
    path += [(-half*math.cos(c.PI*i/STEPS), 0, APEX-RISE+RISE*math.sin(c.PI*i/STEPS))
             for i in range(STEPS+1)]
    path.append((half, 0, 1.4))
    arch = Mesh()
    arch.sweep(path, c.rounded(WIDTH, DEPTH, .119), "RubySilk")
    for s in (-1, 1):
        arch.sweep(path, [(u+s*.493, v-.345) for u, v in c.rounded(.099, .054, 0)],
                   "GiltSilk")
        x = s*half
        arch.box((x, 0, .826), (2.04, 1.92, 1.652), "Bottle", 0, .097)
        arch.box((x, 0, 1.596), (2.184, 2.07, .365), "ClaretTin", 0, .068)
        for w, d in ((.374, 2.118), (2.23, .374)):
            arch.box((x, 0, .908), (w, d, 1.798), "GiltSilk", 0, .038)
        arch.box((x, 0, .133), (2.105, 1.987, .187), "GoldMetal", 0, .094)
        arch.glint((x, -1.07, .884), .437, "GoldMetal", points=5)
    arch.emit("Trim_Arch", root)

    pine = Mesh()
    # Two drooping swags brought up under the bow, with short vertical returns.
    for s in (-1, 1):
        wire = [(s*x, -.49, z) for x, z in (
            (.06, 8.05), (.95, 7.61), (1.91, 7.19), (2.85, 6.96), (3.8, 6.92),
            (4.64, 7.01), (5.46, 6.69), (6.11, 6.06), (6.61, 5.19),
            (6.8, 4.35), (6.49, 3.52), (6.72, 2.71), (6.68, 1.78))]
        pine.sweep(wire, [(u*.225, v*.179) for u, v in c.circle(5)], "FirDark")
        for i, (a, b) in enumerate(zip(wire, wire[1:])):
            x, y, z = a
            dx, dz = b[0]-x, b[2]-z
            for k in (-1, 1):
                pine.rod(a, (x+.87*dx+k*.32*dz, y-.135, z+.87*dz-k*.32*dx),
                         .204, "Fir" if (i+k) % 3 else "Forest", 4, .028)
            pine.ball((x+.49*dx, -.733, z+.49*dz), (.145,)*3, LIGHTS[i % 5], 6, 1)
            if i % 2:
                pine.ball((x, -.68, z-.201), (.226,)*3,
                          "GoldMetal" if i % 4 == 1 else "Enamel", 7, 2)
            else:
                for offset in (-.087, .087):
                    pine.bead((x+offset, -.686, z), .105, "Berry", 5)
    pine.emit("Trim_Garland", root)
    bow = Mesh()
    bow.bow((0, -.946, APEX+.53), BOW)
    bow.glint((0, -1.885, APEX+.63), .377, "GoldMetal", points=5)
    bow.emit("Trim_Bow", root)
