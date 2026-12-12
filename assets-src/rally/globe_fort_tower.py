"""Gingerbread turret with icing courses and a peppermint-striped cap."""
import rally_common as c

ASSET = "globe_fort_tower"
BUDGET = 700
SIDES = 12
CROWN = 5.443
STRIPES = ("Cream", "Red")


def build():
    root = c.new_root(ASSET)
    tower = c.Mesh()
    tower.profile((0, 0, 0), [(0, 1.822), (.249, 1.912), (.513, 1.912),
                  (.713, 1.665), (3.248, 1.665), (3.454, 1.722), (3.599, 1.722),
                  (4.956, 1.722), (5.23, 1.922), (CROWN, 1.922)],
                  ["Red", "Red", "Cream", "Caramel", "Snow", "Snow",
                   "Caramel", "Cream", "Snow"], SIDES)
    tower.emit("Trim_Tower", root, c.PROP_INK, floor=0)
    roof = c.Mesh()
    roof.profile((0, 0, 0), [(5.386, 1.846), (5.521, 2), (5.699, 2),
                 (5.862, 1.717), (7.643, .213)], "Gold", SIDES)
    for i in range(2*SIDES, 4*SIDES):
        roof.colors[i] = STRIPES[(i//2) % 2]
    roof.ball((0, 0, 7.715), (.28, .28, .285), "Gold", 10, 3)
    roof.emit("Trim_Turret", root)
    lights = c.Mesh()
    for s in (-1, 1):
        for axis in ('X', 'Y'):
            for t, w, h, color in ((1.712, .835, 1.26, "Gold"),
                                    (1.763, .602, 1.025, "Midnight")):
                lights.prism([(u, v+4.334) for u, v in c.rounded(w, h, .284, 1)],
                             s*(t-.061), s*(t+.061), color, axis)
    lights.emit("Trim_Lancets", root)
