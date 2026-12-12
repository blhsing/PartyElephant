"""A 20 cm slab. Place the root at z=.8 for a 1 m driving surface."""
import rally_common as c

ASSET = "globe_pond_tile"
BUDGET = 120
SIZE = 4
TOP = .20


def build():
    root = c.new_root(ASSET)
    ice = c.Mesh()
    ice.stack([[(x, y, z) for x, y in c.rounded(w, w, 0)]
               for z, w in ((0, SIZE), (TOP-.067, SIZE), (TOP+.035, SIZE),
                            (TOP+.035, 3.858), (TOP, 3.777))],
              ["Ice", "Frost", "Frost", "Frost"])
    ice.colors[-1] = "Ice"
    ice.emit("Trim_Ice", root)
    # Inlaid highlights sit low enough for 4 m cells to read as one lake.
    marks = c.Mesh()
    for x, y, length in ((-.994, .419, .793), (-.867, .09, .491)):
        marks.prism([(x+u*length, y+u*.455*length+v)
                     for u, v in ((-1, 0), (-.555, -.064), (1, 0), (.548, .064))],
                    TOP-.012, TOP+.005, "Glass", 'Z')
    marks.emit("Trim_Reflections", root)
