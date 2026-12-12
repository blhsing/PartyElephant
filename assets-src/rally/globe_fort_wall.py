"""A four-metre gingerbread battlement. End half-merlons meet at tile seams."""
import rally_common as c

ASSET = "globe_fort_wall"
BUDGET = 350
WIDTH = 4
BISCUIT = "Caramel"
CAPS = [(-1.723, .554), (0, 1.108), (1.723, .554)]


def build():
    root = c.new_root(ASSET)
    wall = c.Mesh()
    wall.box((0, 0, .977), (WIDTH, .883, 1.954), BISCUIT, .056)
    wall.box((0, 0, 1.924), (WIDTH, .995, .152), "Snow", .055)
    wall.box((0, 0, .176), (WIDTH, 1, .288), "Red", 0, .063)
    for x, w in CAPS:
        wall.box((x, 0, 2.418), (w, .871, .936), BISCUIT, .068)
        wall.box((x, 0, 2.899), (w, .997, .202), "Snow", .062)
    wall.emit("Trim_Battlement", root)
    marks = c.Mesh()
    for x in (-1.071, 0, 1.071):
        marks.prism([(x-.24, 1.104), (x, 1.432), (x+.24, 1.104), (x, .776)],
                    -.493, .493, "Gold" if x == 0 else "Cream")
    marks.emit("Trim_Sugar", root, .006)
