"""Lacquered wind-up nutcracker. All four joints swing about their local X."""
import math
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_walker"
BUDGET = 1625
SHOULDER = (.251, 0, 1.128)
HIP = (.148, 0, .655)
TUNIC = "ClaretTin"
BRAID = "GoldMetal"
BOOTS = "Patent"
FACE = "PaintedMaple"


def uniform(root):
    m = Mesh()
    m.profile((0, 0, 0), [(.577, .237), (.619, .266), (.723, .234),
              (.796, .228), (1.094, .264), (1.16, .245), (1.183, .186), (1.23, .186)],
              [TUNIC, TUNIC, BOOTS, TUNIC, TUNIC, TUNIC, BRAID], 16)
    m.box((0, -.238, .755), (.152, .043, .103), BRAID, .013)
    m.box((0, -.263, .755), (.092, .012, .051), BOOTS, 0, .004)
    for i in range(3):
        z = .864+i*.102
        m.sweep([(u, -.247-.012*i+abs(u)*.24, z+abs(u)*.225)
                 for u in (-.149, -.086, 0, .086, .149)], c.rounded(.024, .022, 0), BRAID)
        for s in (-1, 1):
            m.bead((s*.146, -.205-.012*i, z+.031), .043, "Brass", 7)
    m.rod((0, .199, .954), (0, .369, .954), .045, "Brass")
    for s in (-1, 1):
        m.ring((s*.087, .378, .954), .085, .026, BRAID, n=8, sides=4)
    m.emit("Trim_Tunic", root)


def head(root):
    m = Mesh()
    m.profile((0, 0, 0), [(1.204, .196), (1.243, .235), (1.512, .235),
              (1.553, .214)], FACE, 16)
    for i in range(-2, 3):
        m.ball((.055*i, -.243+.011*i*i, 1.196+.014*i*i),
               (.062, .068, .103-.008*i*i), "Powder", 6, 2)
    m.box((0, -.265, 1.282), (.144, .069, .022), TUNIC, 0, .008)
    for s in (-1, 1):
        m.ball((s*.232, .01, 1.341), (.065, .137, .196), "Cream", 7, 3)
        m.ball((s*.091, -.216, 1.433), (.031, .024, .044), BOOTS, 6, 2)
        m.bead((s*.088, -.238, 1.45), .01, "Snow", 4)
        m.rod((s*.047, -.233, 1.469), (s*.147, -.185, 1.498), .017, BOOTS, 4, .011)
        m.ball((s*.152, -.172, 1.359), (.048, .028, .046), "Blush", 6, 2)
        m.sweep([(s*x, y, z) for x, y, z in
                 ((.002, -.255, 1.337), (.064, -.262, 1.329),
                  (.131, -.237, 1.305), (.192, -.184, 1.344))],
                [(a*.029, b*.025) for a, b in c.circle(5)], BOOTS)
    m.rod((0, -.231, 1.431), (0, -.289, 1.356), .018, FACE, 7, .04)
    m.emit("Trim_Portrait", root)

    hat = Mesh()
    hat.profile((0, 0, 0), [(1.503, .258), (1.537, .269), (1.82, .291),
                (1.86, .291), (1.884, .262)], [BRAID, "Gunmetal", BRAID, TUNIC], 16)
    hat.ball((0, -.193, 1.513), (.226, .157, .029), BOOTS, 10, 2)
    hat.glint((0, -.284, 1.706), .116, BRAID, points=5)
    hat.sweep([(x*.26, -.286*math.sqrt(1-x*x), 1.561+.09*x*x)
               for x in (-1, -.8, -.51, 0, .51, .8, 1)],
              c.rounded(.024, .025, 0), BRAID)
    hat.ball((0, 0, 1.947), (.088, .088, .113), TUNIC, 8, 3)
    hat.emit("Trim_Shako", root)


def build():
    root = c.new_root(ASSET)
    c.define(BOOTS, "151423", rough=.23, coat=.95)
    c.define(FACE, "F4B482", rough=.36, coat=.61)
    uniform(root)
    head(root)
    for s, side in ((1, "L"), (-1, "R")):
        arm = Mesh()
        arm.profile((s*.113, 0, 0), [(-.417, .099), (-.391, .102), (-.332, .102),
                    (-.307, .097), (-.032, .11), (.021, .134), (.079, .128), (.114, .072)],
                    [BRAID, "Bottle", BRAID, TUNIC, BRAID, BRAID, BRAID], 10)
        arm.rod((0, 0, .016), (s*.251, 0, .016), .049, "Brass", 8)
        arm.ball((s*.113, 0, -.474), (.103, .104, .106), "Cream", 8, 3)
        arm.emit("Arm_"+side, root, pos=(s*SHOULDER[0], 0, SHOULDER[2]))

        leg = Mesh()
        leg.profile((0, 0, 0), [(-.581, .116), (-.305, .115), (-.289, .133),
                    (-.238, .133), (-.228, .11), (.028, .117)],
                    [BOOTS, BOOTS, BRAID, BOOTS, "Bottle"], 10)
        leg.box((0, -.062, -.57), (.253, .396, .167), BOOTS, .052, .103)
        leg.box((0, -.061, -.636), (.262, .404, .038), "Rubber", 0, .083)
        leg.box((0, -.119, -.401), (.091, .026, .057), BRAID, 0, .009)
        leg.emit("Leg_"+side, root, pos=(s*HIP[0], 0, HIP[2]))
