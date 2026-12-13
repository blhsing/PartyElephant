"""Deck-side gift line. Face the display (-Y) toward traffic.
Reel_1 turns around local Y at (-2.54,0,4.33). Piston descends 0.36 m
along -Z from (0,0,3.76). Gear turns around Y at (-2.91,-1.23,0.72).
"""
import rally_common as c
import rally_deco_kit as d
import wkkit_factory as k

ASSET = "wk_wrapping_machine"
BUDGET = 4000
MANIFEST = {
    "size": [9, 5.8, 2.99],
    "attach": "On the deck beside the road, long side parallel to traffic, display faces -Y.",
    "animated": {
        "Reel_1": "Paper turns freely on local Y at (-2.54,0,4.33).",
        "Piston": "Bow head at (0,0,3.76), translate local Z from 0 to -0.36 m.",
        "Gear": "Drive wheel turns freely on local Y at (-2.91,-1.23,0.72).",
    },
    "notes": "Side display, no traffic through the press. Fixed belt shows three packing stages.",
}


def toys(m):
    # A jointed wooden bear peeking over the lip of a half-packed carton.
    x = -2.87
    m.box((x, 0, 1.884), (1.661, 1.39, .655), "Bottle", .048)
    m.box((x, 0, 2.163), (1.727, 1.462, .135), "GiltSilk", .032)
    m.ball((x, 0, 2.306), (.529, .438, .644), "Beech", 9, 4)
    m.ball((x, -.073, 2.929), (.58, .456, .527), "Tan", 10, 5)
    for s in (-1, 1):
        m.ball((x+s*.434, -.05, 3.315), (.205, .141, .21), "Beech", 7, 3)
        m.bead((x+s*.191, -.504, 3.019), .069, "WorksBlue")
        m.ball((x+s*.557, -.614, 2.283), (.202, .249, .212), "Beech", 7, 3)
    m.ball((x, -.492, 2.801), (.273, .145, .186), "Cream", 8, 3)
    m.bead((x, -.643, 2.87), .082, "Bark")
    d.bow(m, (x, -.546, 2.499), .304)
    k.gift(m, (0, 0, 1.56), 1.662, 1.258, "ClaretTin", "GiltSilk", bow=False)
    k.gift(m, (3.04, 0, 1.56), 1.518, 1.405, "PeacockGlass", "RubySilk", .09)
    m.glint((3.314, -.705, 2.284), .266, "StarGold", 'Y', 5)


def build():
    root = c.new_root(ASSET)
    m = k.Mesh()
    m.box((0, 0, .172), (8.31, 2.43, .344), "WorksBlue", .071)
    m.box((0, 0, .763), (8.166, 2.348, 1.026), "WorksGreen", .087, .18)
    m.box((0, 0, 1.311), (9, 2.409, .179), "WorksGold", .04)
    m.box((0, 0, 1.463), (8.917, 2.174, .194), "DriveMat", .072)
    for j in range(15):
        x = (j-7)*.574
        m.profile((x, -1.093, 1.454), [(-.133, .09), (.089, .09)], "Brass", 7, 'Y')
        m.box((x, 0, 1.557), (.079, 2.096, .026), "Cleat", 0, .015)
    gear = k.Mesh()
    k.gear(gear, (0, 0, 0), .621)
    gear.emit("Gear", root, pos=(-2.91, -1.23, .72))
    k.gauge(m, (2.998, -1.18, .76), .517)
    k.swag(m, (0, -1.21, 1.177), 4.188, .432, 10, True)
    for s in (-1, 1):
        x = s*1.292
        m.box((x, .929, 3.084), (.489, .517, 3.386), "WorksPort", .064)
        m.cyl((x, -.927, 3.116), .117, 3.131, "GoldMetal", n=8)
        m.cyl((x, -.927, 1.889), .224, .667, "Bottle", n=8)
        m.cyl((x, -.927, 4.264), .224, .667, "Bottle", n=8)
        m.box((x, 0, 4.609), (.648, 2.336, .375), "WorksGreen", .066)
    m.box((-.856, 1.274, 4.365), (4.692, .438, .51), "WorksGold", .061)
    m.box((0, 0, 4.768), (3.696, 2.423, .614), "WorksPort", .114)
    m.box((0, 0, 5.079), (3.822, 2.48, .173), "Brass", .046)
    k.swag(m, (0, -1.24, 5.021), 3.51, .388, 8)
    d.bow(m, (0, -1.253, 4.918), .599)
    # Printing roll, apron and ribbon take-up arm.
    m.cyl((-2.54, 0, 4.33), .118, 2.488, "Steel", 'Y', 10)
    roll = k.Mesh()
    roll.cyl((0, 0, 0), .646, 1.702, "Paper", 'Y', 18, .04)
    for s in (-1, 1):
        roll.cyl((0, s*.876, 0), .718, .099, "WorksGold", 'Y', 18, .022)
        roll.star((0, s*.936, 0), .546, .049, "RubySilk")
        roll.cyl((0, s*.95, 0), .212, .12, "Brass", 'Y', 8)
    roll.emit("Reel_1", root, pos=(-2.54, 0, 4.33))
    d.strip(m, [[(x, y, z) for y in (-.799, .799)] for x, z in
                ((-2.46, 4.962), (-1.865, 4.554), (-1.491, 3.677), (-.79, 3.252))], "Paper")
    m.rod((1.299, .911, 3.228), (.079, .168, 4.398), .143, "Brass", 8)
    m.cyl((0, 0, 4.396), .388, .711, "Bottle", n=12)
    press = k.Mesh()
    press.cyl((0, 0, .362), .211, 1.064, "Chrome", n=10)
    press.box((0, 0, -.156), (1.477, 1.371, .296), "WorksGreen", .052)
    for s in (-1, 1):
        press.rod((.624*s, -.369, -.253), (.329*s, -.369, -.478), .081, "Brass")
    d.bow(press, (0, -.161, -.467), .51, "GiltSilk", tails=False)
    press.emit("Piston", root, pos=(0, 0, 3.76))
    for j in range(2):
        x = 1.042+j*.443
        m.profile((x, .622, 5.109), [(0, .148), (.409, .131), (.538, .19),
                  (.691, .19), (.691, .122), (.493, .106)], "WorksBlue", 8)
        m.cyl((x, .622, 5.647), .197, .084, "Brass", n=8)
    # Steam return, with a pair of banded elbows on the service side.
    for s in (-1, 1):
        d.cane(m, (s*3.843, .984, 1.489), .084, 2.151,
               angle=c.PI if s > 0 else 0, sides=6)
        m.cyl((s*3.843, .984, 1.699), .159, .334, "Brass", n=8)
        for j in range(3):
            m.box((s*3.813, -1.18, .544+.187*j), (.37, .058, .092),
                  "WorksBlue", 0, .022)
    # A second, narrow ribbon supply on the far cheek feeds the folding jaw.
    m.rod((1.428, .964, 4.662), (2.752, .964, 3.992), .177, "Brass", 8)
    m.cyl((2.752, .217, 3.992), .099, 1.641, "Chrome", 'Y', 8)
    m.cyl((2.752, 0, 3.992), .439, .775, "RubySilk", 'Y', 16)
    for s in (-1, 1):
        m.cyl((2.752, s*.415, 3.992), .534, .083, "WorksGold", 'Y', 16)
    m.glint((2.752, -.477, 3.992), .471, "Bottle", 'Y', 5, .138)
    d.strip(m, [[(x, y, z) for y in (-.25, .25)] for x, z in
                ((2.828, 4.421), (2.263, 4.379), (1.638, 3.615), (.364, 3.59))], "RubySilk")
    m.holly((.968, -1.295, 4.789), .549)
    m.holly((-.968, -1.295, 4.789), .549)
    toys(m)
    m.emit("ParcelLine", root)
