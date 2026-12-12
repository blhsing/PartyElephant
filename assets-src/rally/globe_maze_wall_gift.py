"""Three chunky presents, wrapped on both faces. Paper alone is tintable."""
import rally_common as c

ASSET = "globe_maze_wall_gift"
BUDGET = 350
PACKS = [(-.904, 0, 2.192, 1.317, "Gold"), (-.904, 1.317, 2.192, 1.683, "Red"),
         (1.096, 0, 1.808, 3, "Red")]
DEPTH = 1


def build():
    root = c.new_root(ASSET)
    paper = c.Mesh()
    trims = c.Mesh()
    for x, z, w, h, ribbon in PACKS:
        middle = z+h*.5
        paper.box((x, 0, middle), (w, .858, h), "Paper", .086, .106)
        # The wide band and bow are visible from either alley.
        tie = z+h*.596
        trims.box((x, 0, middle), (.281, .907, h-.007), ribbon, 0, .036)
        trims.box((x, 0, tie), (w-.018, .926, .245), ribbon, 0, .037)
        for s in (-1, 1):
            trims.prism([(x+s*u, tie+v) for u, v in (
                (.055, .011), (.505, -.083), (.596, .117), (.479, .399), (.288, .323))],
                -.474, .474, ribbon)
        trims.prism([(x+u, tie+v) for u, v in c.rounded(.291, .349, .065)],
                    -DEPTH/2, DEPTH/2, "Gold" if ribbon == "Red" else "Red")
    paper.emit("Trim_Parcels", root)
    trims.emit("Trim_Ribbons", root)
