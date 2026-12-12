"""Twin-faced luminous gate. Flight origin at the centre, forward along -Y."""
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_boost_ring"
BUDGET = 1900
BULBS = 10
SIDES = 4*BULBS
BORE = 2.218
FACE = .515
# Axial position, radius and finish to next station. Each side has a flat
# 0.81 m luminous annulus so all three rails face the approaching driver.
SECTION = (
    (-FACE, 3.066, "GoldMetal"), (-.497, 3.271, "GoldMetal"),
    (-.301, 3.409, "GoldMetal"), (.301, 3.409, "GoldMetal"),
    (.497, 3.271, "GoldMetal"), (FACE, 3.066, "BoostLead"),
    (FACE, 2.704, "BoostTrail"), (FACE, 2.392, "BoostWhite"),
    (FACE, 2.256, "BoostWhite"), (.448, BORE, "BoostTrail"),
    (-.448, BORE, "BoostWhite"), (-FACE, 2.256, "BoostWhite"),
    (-FACE, 2.392, "BoostTrail"), (-FACE, 2.704, "BoostLead"))


def build():
    root = c.new_root(ASSET)
    c.define("BoostLead", "FFAE00", rough=.4, coat=0, glow=2.7)
    c.define("BoostTrail", "FF4100", rough=.46, coat=0, glow=2.4)
    c.define("BoostWhite", "FFFBE5", rough=.33, coat=.1, glow=4.5)
    c.define("BoostPearl", "FFF5C2", rough=.105, coat=1, glow=10)
    c.define("BoostHalo", "FFB82C", rough=.31, coat=.2, glow=3.6)
    hoop = Mesh()
    hoop.profile((0, 0, 0), [(y, r) for y, r, key in SECTION],
                 [key for y, r, key in SECTION], SIDES, 'Y', loop=True)
    hoop.emit("Trim_Hoop", root)

    halo = Mesh()
    halo.ring((0, 0, 0), 3.445, .107, "BoostHalo", 'Y', SIDES, 6)
    halo.emit("Trim_Halo", root)

    arrows = Mesh()
    # Follow the same facets as the bore. Only a fine white inlay projects
    # into the opening, with the leading point of each V towards -Y.
    circle = c.circle(SIDES)
    for i in range(BULBS):
        rows = []
        for k in (-1, 0, 1):
            x, z = circle[4*i+k]
            y = -.351 if k == 0 else .086
            rows.append([(x*(BORE+offset), y+d, z*(BORE+offset))
                         for d, offset in ((0, -.009), (.227, -.009),
                                           (.227, .016), (0, .016))])
        arrows.stack(rows, "BoostWhite")
    arrows.emit("Trim_Arrows", root)

    lamps = Mesh()
    for x, z in c.circle(BULBS, c.PI/BULBS):
        for s in (-1, 1):
            lamps.ball((x*3.195, s*.507, z*3.195), (.146, .158, .146), "BoostPearl", 7, 3)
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
