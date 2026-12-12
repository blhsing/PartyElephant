"""Sunburst jump gate. Flight origin at the centre, forward along -Y."""
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_boost_ring"
BUDGET = 1900
RADIUS = 2.776
TUBE = .558
BULBS = 12
SIDES = 36
# Axial and radial offsets in tube radii. The light rails flare onto both faces.
SECTION = (
    (-.884, .462, "GoldMetal"), (-.524, .874, "GoldMetal"),
    (0, 1, "GoldMetal"), (.524, .874, "GoldMetal"),
    (.884, .462, "GoldMetal"), (.942, .12, "BoostTrail"),
    (.795, -.441, "BoostLead"), (.436, -.852, "BoostWhite"),
    (.205, -1, "BoostWhite"), (-.205, -1, "BoostWhite"),
    (-.436, -.852, "BoostTrail"), (-.795, -.441, "BoostLead"),
    (-.942, .12, "GoldMetal"))


def build():
    root = c.new_root(ASSET)
    c.define("BoostLead", "FFAD07", rough=.16, coat=.8, glow=3.1)
    c.define("BoostTrail", "FF4600", rough=.16, coat=.8, glow=2.8)
    c.define("BoostWhite", "FFF9D9", rough=.1, coat=1, glow=6.4)
    c.define("SunRays", "FFAB15", rough=.22, metal=.74, coat=.57, glow=.83)
    hoop = Mesh()
    hoop.profile((0, 0, 0), [(y*TUBE, RADIUS+r*TUBE) for y, r, key in SECTION],
                 [key for y, r, key in SECTION], SIDES, 'Y', loop=True)
    hoop.emit("Trim_Hoop", root)

    halo = Mesh()
    # Fluted gilt sun disc behind the casing, alternating long and short rays.
    rows = []
    for i, (x, z) in enumerate(c.circle(4*BULBS)):
        tip = RADIUS+(.993 if i % 4 == 0 else .816 if i % 2 == 0 else .554)
        if z < -.84:
            tip = min(tip, -3.405/z)
        rows.append([(x*r, y, z*r) for r, y in ((RADIUS+.26, .263), (tip, .392),
                     (tip-.055, .479), (RADIUS+.26, .448))])
    halo.stack(rows, "SunRays", loop=True)
    halo.emit("Trim_Sunburst", root)

    arrows = Mesh()
    for x, z in c.circle(BULBS, c.PI/BULBS):
        # Arrowheads wrap the inside wall and point along the direction of travel.
        # The dark enamel contrasts with the three luminous bands behind them.
        rows = []
        for t in (-.321, 0, .321):
            y = -.326 if t == 0 else .102
            rows.append([(x*r-z*t, y+d, z*r+x*t)
                         for d, r in ((0, 2.175), (.19, 2.175), (.19, 2.385), (0, 2.385))])
        arrows.stack(rows, "Gunmetal")
        # A second set on the lips stays legible in a head-on approach.
        sign = 1 if x > 0 else -1
        for s in (-1, 1):
            chevron = [(x*(RADIUS+r)-z*t*sign, z*(RADIUS+r)+x*t*sign)
                       for r, t in ((.019, -.31), (.178, -.052), (.337, -.31),
                                    (.337, -.016), (.178, .281), (.019, -.016))]
            arrows.prism(chevron, s*.42, s*.553, "BoostWhite")
    arrows.emit("Trim_Arrows", root)

    lamps = Mesh()
    for x, z in c.circle(BULBS):
        for s in (-1, 1):
            lamps.ball((x*(RADIUS+.322), s*.404, z*(RADIUS+.322)),
                       (.162, .147, .162), "BoostWhite", 7, 2)
    lamps.emit("Trim_Pearls", root)

    feet = Mesh()
    feet.box((0, 0, -3.476), (4.76, 1.761, .304), "Gunmetal", .084)
    feet.box((0, 0, -3.348), (4.618, 1.798, .113), "GoldMetal", 0, .119)
    for s in (-1, 1):
        feet.prism([(s*x, z) for x, z in ((.68, -3.306), (2.196, -3.306),
                    (2.103, -2.483), (1.29, -2.97))], -.478, .478, "Brass")
        for dx in (-.468, .468):
            for y in (-.683, .683):
                x = s*1.52+dx
                feet.rod((x, y, -3.323), (x, y, -3.216), .108, "Silver")
    feet.emit("Trim_Shoes", root)
