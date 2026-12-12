"""The Star Bakery. Door swings out towards -Y with negative local Z rotation."""
import math
import rally_common as c

ASSET = "prop_cottage"
BUDGET = 1400
WALL = "Caramel"
FRONT = -1.96
EAVES = 2.99
RIDGE = 4.82
LEAF = 1.48
HINGE = (-LEAF/2, FRONT-.069, .026)
SCALLOPS = 5


def arch(radius, spring, bottom):
    return [(-radius, bottom), (radius, bottom)] + [
        (radius*math.cos(i*c.PI/10), spring+radius*math.sin(i*c.PI/10))
        for i in range(11)]


def build():
    root = c.new_root(ASSET)
    house = c.Mesh()
    # A recessed opening in the front wall. Each jamb runs the full depth.
    for s in (-1, 1):
        house.box((s*1.745, 0, 1.49), (1.93, 3.92, 2.98), WALL, .08, .12)
    house.box((0, 1.812, 1.482), (1.788, .28, 2.964), WALL, .048)
    lintel = arch(.78, 1.72, 0)[2:] + [(-.78, EAVES), (.78, EAVES)]
    house.prism(lintel, FRONT, 1.92, WALL)
    house.smooth[-2:] = [False, False]
    house.prism([(-2.71, 2.88), (2.71, 2.88), (0, RIDGE)], FRONT+.01, 1.95, WALL)
    house.smooth[-2:] = [False, False]
    house.emit("Trim_Bakehouse", root)

    # Caramel biscuit under a separate piped layer of sugar. Keep the
    # broad roof planes flat so studio light cannot round them into a dome.
    roof = c.Mesh()
    roof.stack([[(x, y, z) for x, z in ((-3.14, 2.631), (0, 4.67), (3.14, 2.631),
                (3.14, 3.017), (0, 5.056), (-3.14, 3.017))]
                for y in (-2.31, 2.31)], WALL, smooth=False)
    roof.emit("Trim_SugarRoof", root, c.PROP_INK)
    frosting = c.Mesh()
    for s in (-1, 1):
        # Shared front and rear piping with rounded lobes hanging over the crust.
        hem = [(0, 5.154), (s*3.1, 3.14)]
        for i in range(4*SCALLOPS, -1, -1):
            x = 3.1*i/(4*SCALLOPS)
            drop = (0, .183, .239, .183)[i % 4]
            hem.append((s*x, 4.949-.65*x-drop))
        first = len(frosting.faces)
        frosting.stack([[(x, y, z) for x, z in hem] for y in (-2.373, 2.373)],
                       "Snow", caps=False)
        frosting.smooth[first] = False
        # A continuous cap on the eave. The drop sits outside the thick crust.
        edge = [(-2.282, 3.141), (2.282, 3.141)]
        for i in range(24, -1, -1):
            drop = (0, .184, .255, .184)[i % 4]
            edge.append((-2.282+4.564*i/24, 2.968-drop))
        frosting.prism(edge, s*3.008, s*3.191, "Snow", 'X')
        frosting.smooth[-1] = False
        for x, y, candy in ((.776, -1.156, "Pine"), (.776, .415, "Red"),
                            (2.168, -1.591, "Red"), (2.168, -.187, "Gold"),
                            (2.168, 1.483, "Pine")):
            frosting.ball((s*x, y, 5.20-.65*x), (.21, .222, .218), candy, 7, 2)
    frosting.emit("Trim_Icing", root)

    door = c.Mesh()
    # Both layers and hardware share the left jamb origin.
    for r, y, color in ((LEAF/2, .008, "Gold"), (.512, -.071, "Pine")):
        door.prism([(x+LEAF/2, z) for x, z in arch(r, 1.69, .235 if y < 0 else 0)],
                   y-.062, y+.062, color)
        door.smooth[-2] = False
    door.star((.74, -.134, 1.803), .337, .066)
    door.ball((1.067, -.136, .924), (.105, .119, .105), "Gold", 8, 3)
    door.emit("Door", root, pos=HINGE)

    trim = c.Mesh()
    trim.prism(arch(.845, 1.72, .012), -1.538, -1.476, "Midnight")
    # Luminous lozenges divided by stout icing mullions.
    for s in (-1, 1):
        x = s*1.748
        for y, w, h, mat in ((-1.992, 1.305, 1.496, "Cream"),
                              (-2.06, 1.089, 1.262, "Window")):
            trim.prism([(x+u, 1.502+v) for u, v in c.rounded(w, h, .206, 1)],
                       y-.059, y+.059, mat)
        trim.box((x, -2.134, 1.50), (1.144, .091, .099), "Snow", 0, .027)
        trim.box((x, -2.129, 1.50), (.096, .094, 1.335), "Snow", 0, .025)
        trim.box((x, -2.036, .735), (1.47, .338, .16), "Cream", .06)
    # Paired divided lights on each long wall. The rear of the recessed
    # doorway hides the through-pieces from the open door.
    for y in (-.714, .924):
        for d, w, h, mat in ((2.763, 1.192, 1.409, "Cream"), (2.802, .993, 1.203, "Window"),
                             (2.835, .084, 1.241, "Snow"), (2.842, 1.024, .088, "Snow")):
            trim.prism([(y+u, 1.506+v) for u, v in c.rounded(w, h, .159 if w > .9 and h > .9 else 0)],
                       -d, d, mat, 'X')
    trim.profile((0, -1.961, 3.436), [(-.136, .309), (-.109, .428), (.05, .428)],
                 ["Pine", "Gold"], 16, 'Y')
    trim.star((0, -2.123, 3.436), .28, .093)
    trim.emit("Trim_Bakery", root)
    stack = c.Mesh()
    stack.box((1.753, 1.014, 4.418), (.673, .699, 1.341), "Caramel", .08)
    stack.box((1.753, 1.014, 5.11), (.814, .832, .208), "Snow", .079)
    stack.emit("Trim_Chimney", root)
