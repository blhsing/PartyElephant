"""Hanging brass bell. Root at the yoke crown, Clapper swings from inside."""
import rally_common as c

ASSET = "prop_avalanche_bell"
BUDGET = 620
PIVOT = (0, 0, -.91)
SIDES = 16
# Roll out around the lip, then back up to the inside of the crown.
PROFILE = [(-.49, .347), (-.623, .686), (-.829, .86), (-1.168, .924),
           (-1.907, 1.014), (-2.173, 1.134), (-2.422, 1.391),
           (-2.571, 1.418), (-2.666, 1.312), (-2.619, 1.201),
           (-2.211, .981), (-1.121, .786), (-.808, .542)]


def build():
    root = c.new_root(ASSET)
    shell = c.Mesh()
    shell.profile((0, 0, 0), PROFILE, ["Gold", "Gold", "Caramel", "Gold",
                  "Gold", "Gold", "Gold", "Gold", "Caramel", "Caramel",
                  "Caramel", "Caramel"], SIDES)
    shell.emit("Trim_Brass", root, c.PROP_INK)
    yoke = c.Mesh()
    yoke.box((0, 0, -.174), (1.893, .583, .348), "Red", .069)
    yoke.profile((0, 0, 0), [(-.647, .418), (-.46, .334), (-.32, .301)], "Gold", 10)
    yoke.star((0, -.993, -1.57), .388, .128, "Cream")
    yoke.emit("Trim_Yoke", root)
    striker = c.Mesh()
    striker.profile((0, 0, 0), [(-1.769, .08), (.146, .094)], "Midnight", 6)
    striker.ball((0, 0, -1.815), (.368, .368, .368), "Caramel", 8, 3)
    striker.emit("Clapper", root, pos=PIVOT)
