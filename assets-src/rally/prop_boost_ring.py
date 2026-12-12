"""Jump gate centred at the flight origin. Each light rail can pulse separately."""
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_boost_ring"
BUDGET = 1900
RADIUS = 2.598
BULBS = 12
SIDES = 36
# Axial position, offset from the hoop centreline, finish to next station.
SECTION = (
    (-.299, .176, "GoldMetal"), (-.236, .296, "GoldMetal"),
    (-.072, .372, "GoldMetal"), (.072, .372, "GoldMetal"),
    (.236, .296, "GoldMetal"), (.299, .176, "Bottle"),
    (.299, -.112, "GoldMetal"), (.26, -.238, "BoostTrail"),
    (.127, -.357, "Brass"), (.073, -.372, "Brass"),
    (-.073, -.372, "BoostLead"), (-.127, -.357, "BoostLead"),
    (-.26, -.238, "GoldMetal"), (-.299, -.112, "Bottle"))


def build():
    root = c.new_root(ASSET)
    c.define("BoostLead", "FFF198", rough=.14, coat=.8, glow=5.8)
    c.define("BoostTrail", "FF8E14", rough=.18, coat=.8, glow=4.6)
    hoop = Mesh()
    hoop.profile((0, 0, 0), [(y, RADIUS+r) for y, r, key in SECTION],
                 [key for y, r, key in SECTION], SIDES, 'Y', loop=True)
    hoop.emit("Trim_Hoop", root)
    m = Mesh()
    for x, z in c.circle(BULBS, c.PI/BULBS):
        # On both faces the arrows run up from the feet to the crown.
        sign = 1 if x > 0 else -1
        for s in (-1, 1):
            arrow = [(x*(RADIUS+.03+r)-z*t*sign,
                      z*(RADIUS+.03+r)+x*t*sign)
                     for r, t in ((-.14, -.235), (0, .03), (.14, -.235),
                                  (.14, .025), (0, .29), (-.14, .025))]
            m.prism(arrow, s*.29, s*.344, "Honey")
    m.emit("Trim_Arrows", root)

    lamps = Mesh()
    for x, z in c.circle(BULBS):
        lamps.ball((x*(RADIUS+.342), 0, z*(RADIUS+.342)), (.174,)*3, "Bulb", 8, 3)
        for s in (-1, 1):
            lamps.bead((x*RADIUS, s*.317, z*RADIUS), .139, "Bulb", 7, 'Y', .115)
    lamps.emit("Trim_Pearls", root)
    feet = Mesh()
    for s in (-1, 1):
        x = s*1.42
        feet.box((x, 0, -3.013), (1.23, 1.48, .244), "Gunmetal", .061)
        feet.box((x, 0, -2.876), (1.12, 1.36, .118), "GoldMetal", 0, .143)
        feet.prism([(s*a, b) for a, b in ((1, -2.85), (1.924, -2.85),
                    (1.877, -2.158), (1.164, -2.503))], -.255, .255, "Brass")
        for y in (-.536, .536):
            for dx in (-.37, .37):
                feet.rod((x+dx, y, -2.836), (x+dx, y, -2.765), .081, "Steel")
    feet.emit("Trim_Shoes", root)
