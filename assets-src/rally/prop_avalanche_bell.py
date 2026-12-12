"""A turned brass warning bell with an open mouth and independent striker."""
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_avalanche_bell"
BUDGET = 1550
PIVOT = (0, 0, -.91)
SIDES = 28
# Outer crown to rolled strike lip, then return up the shadowed inner wall.
PROFILE = ((-.47, .31), (-.565, .607), (-.724, .795), (-.87, .869),
           (-.923, .916), (-.977, .914), (-1.018, .879), (-1.335, .926),
           (-1.868, 1.018), (-1.92, 1.07), (-1.984, 1.056),
           (-2.064, 1.101), (-2.135, 1.148), (-2.345, 1.354),
           (-2.393, 1.411), (-2.429, 1.394), (-2.49, 1.463),
           (-2.571, 1.453), (-2.653, 1.329), (-2.598, 1.216),
           (-2.251, .979), (-1.918, .872), (-1.118, .774), (-.81, .543))


def build():
    root = c.new_root(ASSET)
    c.define("CastGold", "F5B94D", rough=.257, metal=.94, coat=.18)
    c.define("Patina", "77411E", rough=.41, metal=.79, coat=.08)
    m = Mesh()
    bands = ["CastGold"]*18+["Brass"]*5
    bands[5] = bands[9] = bands[14] = "Patina"
    bands[16] = "Honey"
    m.profile((0, 0, 0), PROFILE, bands, SIDES)
    m.emit("Trim_Brass", root)

    yoke = Mesh()
    yoke.box((0, 0, -.174), (1.893, .583, .348), "ClaretTin", .061)
    for s in (-1, 1):
        yoke.box((s*.778, 0, -.174), (.176, .635, .348), "Brass", 0, .044)
        yoke.rod((s*.778, -.366, -.174), (s*.778, .366, -.174), .092, "Chrome")
    yoke.profile((0, 0, 0), [(-.607, .473), (-.5, .474), (-.425, .311),
                             (-.332, .316), (-.303, .386)], "GoldMetal", 14)
    yoke.bow((0, -.948, -.937), .894)
    yoke.holly((0, -1.285, -.911), .488)
    for i, (x, y) in enumerate(c.circle(12)):
        yoke.bead((1.116*x, 1.116*y, -2.108), .061,
                  "SignalRed" if i % 2 else "GoldMetal", 6)
    yoke.emit("Trim_Yoke", root)

    striker = Mesh()
    striker.profile((0, 0, 0), [(-1.712, .135), (-1.54, .078), (-.197, .078),
                                (-.102, .157), (.146, .157)], "Gunmetal", 9)
    striker.ball((0, 0, -1.815), (.368,)*3, "Brass", 12, 6)
    striker.bead((0, 0, -2.146), .136, "Honey", 8)
    striker.emit("Clapper", root, pos=PIVOT)
