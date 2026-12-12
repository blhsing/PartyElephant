"""A -Y conveyor. Gold arrowheads move with Belt between fixed red guards."""
import rally_common as c

ASSET = "globe_conveyor"
BUDGET = 450
PITCH = 2
LENGTH = 8
BELT = "Midnight"


def build():
    root = c.new_root(ASSET)
    frame = c.Mesh()
    frame.box((0, 0, .339), (3.946, LENGTH, .678), "Plum", .093)
    for s in (-1, 1):
        frame.box((s*1.801, 0, .849), (.398, LENGTH, .698), "Red", .057)
        frame.box((s*1.805, 0, 1.202), (.363, LENGTH, .093), "Gold", 0, .052)
        for y in (-3.158, 0, 3.158):
            frame.profile((0, y, .648), [(s*1.943, .212), (s*2, .193)], "Gold", 8, 'X')
    frame.emit("Trim_Rails", root)
    belt = c.Mesh()
    belt.prism([(y, z-.5) for y, z in ((-4, .72), (-3.91, .573), (3.91, .573),
                (4, .72), (4, .91), (3.98, 1), (-3.98, 1), (-4, .91))], -1.641, 1.641, BELT, 'X')
    for j in range(4):
        centre = (j-1.5)*PITCH
        arrow = [(-1.146, .218), (0, -.587), (1.146, .218), (1.146, .662),
                 (0, -.115), (-1.146, .662)]
        belt.prism([(x, centre+y) for x, y in arrow], .461, .505, "Gold", 'Z')
        for s in (-1, 1):
            belt.box((s*1.432, centre, .477), (.067, 1.721, .05), "Ice", 0, .024)
    belt.emit("Belt", root, pos=(0, 0, .5))
