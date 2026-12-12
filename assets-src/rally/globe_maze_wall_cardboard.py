"""Split kraft skins, exposed concertina core and three replaceable tape strips."""
import rally_common as c

ASSET = "globe_maze_wall_cardboard"
BUDGET = 250
SEAM = [(.052, 0), (-.169, .742), (.088, 1.276), (-.129, 1.799),
        (.156, 2.141), (.02, 2.376)]
# The torn sheet and the exposed flute tips follow different silhouettes.
TEARS = [[(-2, 2.811), (-1.584, 2.497), (-1.313, 2.725), (-.901, 2.24),
          (-.664, 2.474), (-.346, 2.159)],
         [(2, 2.385), (1.653, 2.536), (1.228, 2.264), (.919, 2.69),
          (.718, 2.394), (.447, 2.698)]]
TIPS = [2.946, 2.91, 2.814, 2.97, 2.867, 2.652, 2.835, 2.476, 2.653,
        2.859, 2.992, 2.814, 3, 2.777, 2.836, 2.91, 2.664]


def build():
    root = c.new_root(ASSET)
    wall = c.Mesh()
    for s, tear in zip((-1, 1), TEARS):
        outline = [(s*2, 0)]+tear+[(x+s*.046, z) for x, z in SEAM[::-1]]
        wall.stack([[(x, y, z) for x, z in outline] for y in (-.225, .225)],
                   "Caramel", caps=False)
    # Zigzag folds peek out above the torn edge and down the split.
    rows = []
    for i, high in enumerate(TIPS):
        x = -2+4*i/(len(TIPS)-1)
        y = .159 if i % 2 else -.159
        rows.append([(x, y+v, z) for v, z in
                     ((-.036, .024), (.036, .024), (.036, high), (-.036, high))])
    first = len(wall.faces)
    wall.stack(rows, "Caramel")
    for i in range(len(TIPS)-1):
        wall.colors[first+4*i+2] = "Cream"
    wall.emit("Trim_Corrugated", root)

    tape = c.Mesh()
    for z, tilt in ((.622, -.193), (1.268, .17), (1.924, -.205)):
        torn = [(-.837, -.133), (.816, -.133), (.731, .019),
                (.792, .138), (-.794, .138), (-.718, .026)]
        tape.prism([(x, z+v+x*tilt) for x, v in torn], -.253, .253, "Cream")
    tape.emit("Tape", root)
