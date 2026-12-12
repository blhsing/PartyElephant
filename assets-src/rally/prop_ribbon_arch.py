"""Processional satin arch, wired fir swags and gift plinths."""
import math
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_ribbon_arch"
BUDGET = 1800
SPAN = 13.34
RISE = 2.80
APEX = 7.65
WIDTH = 2.08
DEPTH = .348
STEPS = 18
BOW = 3.252


def build():
    root = c.new_root(ASSET)
    c.define("FestivalBulb", "FFCB4B", rough=.13, glow=8, coat=1)
    c.define("FestivalPearl", "FFF2C5", rough=.13, glow=6, coat=1)
    half = SPAN/2
    path = [(-half, 0, 1.4)]
    path += [(-half*math.cos(c.PI*i/STEPS), 0, APEX-RISE+RISE*math.sin(c.PI*i/STEPS))
             for i in range(STEPS+1)]
    path.append((half, 0, 1.4))
    arch = Mesh()
    arch.sweep(path, c.rounded(WIDTH, DEPTH, .065), "RubySilk")
    for s in (-1, 1):
        arch.sweep(path, [(u+s*(WIDTH/2-.093), v-DEPTH/2) for u, v in c.rounded(.163, .071, 0)],
                   "GoldMetal")
        x = s*half
        arch.box((x, 0, .826), (2.32, 1.92, 1.652), "Bottle", 0, .097)
        arch.box((x, 0, 1.596), (2.464, 2.07, .365), "ClaretTin", 0, .068)
        for w, d in ((.374, 2.118), (2.51, .374)):
            arch.box((x, 0, .908), (w, d, 1.798), "GiltSilk", 0, .038)
        arch.box((x, 0, .133), (2.385, 1.987, .187), "GoldMetal", 0, .094)
        arch.glint((x, -1.07, .884), .437, "GoldMetal", points=5)
    arch.emit("Trim_Arch", root)

    pine = Mesh()
    # Two drooping swags brought up under the bow, with short vertical returns.
    for s in (-1, 1):
        wire = [(s*x, -.414, z) for x, z in (
            (.06, 8.05), (.95, 7.61), (1.91, 7.19), (2.85, 6.96), (3.8, 6.92),
            (4.64, 7.01), (5.46, 6.69), (6.11, 6.06), (6.61, 5.19),
            (6.8, 4.35), (6.49, 3.52), (6.72, 2.71), (6.68, 1.78))]
        pine.sweep(wire, [(u*.384, v*.299) for u, v in c.circle(5)], "FirDark")
        for i, (a, b) in enumerate(zip(wire, wire[1:])):
            x, y, z = a
            dx, dz = b[0]-x, b[2]-z
            for k in (-1, 1):
                pine.rod(a, (x+.92*dx+k*.506*dz, y-.19, z+.92*dz-k*.506*dx),
                         .303, "Fir" if (i+k) % 3 else "Forest", 4, .028)
            pine.ball((x+.49*dx, -.815, z+.49*dz), (.226,)*3,
                      "FestivalBulb" if i % 2 else "FestivalPearl", 6, 1)
            # Offset the ornaments across the wire so vertical runs leave
            # the alternating lights visible as the garland turns down.
            scale = (.364 if i % 3 == 0 else .226)/math.hypot(dx, dz)
            bauble = (x+s*dz*scale, -.727, z-s*dx*scale)
            if i % 3 == 0 and i:
                pine.ball(bauble, (.298, .298, .339),
                          "ClaretTin" if i == 6 else "GoldMetal", 6, 2)
            if i % 3:
                pine.ball(bauble, (.334,)*3,
                          "GoldMetal" if i % 3 == 1 else "Enamel", 6, 2)
            else:
                for offset in (-.127, .127):
                    pine.bead((x+offset, -.764, z), .15, "Berry", 5)
    pine.emit("Trim_Garland", root)
    bow = Mesh()
    bow.bow((0, -.948, APEX+.695), BOW)
    bow.glint((0, -2.14, APEX+.826), .481, "GoldMetal", points=5)
    bow.emit("Trim_Bow", root)
