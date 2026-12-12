"""Dasher | pressed-tin roadster with a raked bonnet and swept rear deck."""
import rally_common as c

ASSET = "car_dasher"
BUDGET = 2500
FRONT = (-.72, .64, .315, .235)
REAR = (.72, .64, .355, .265)
HIP = (.105, .525)
STRIPE = "Red"
HOOD = [
    (-1.10, .472, .66, .19, .082), (-1.03, .485, .81, .296, .13),
    (-.77, .513, .94, .347, .14), (-.32, .56, .974, .402, .14),
    (-.198, .544, .922, .345, .12),
]


def build():
    root = c.new_root(ASSET)
    c.wheels(root, FRONT, REAR)
    c.cockpit(root, HIP, (1.20, .395), STRIPE, .307)
    lower = c.Mesh()
    lower.box((0, 0, .335), (.92, 2.09, .19), "Plum", .06, .15)
    lower.box((0, -1.09, .34), (1.006, .18, .16), "Frost", .05)
    lower.box((0, 1.04, .38), (.968, .15, .135), "Frost")
    lower.emit("Trim_Bumpers", root, c.CAR_INK)

    shell = c.Mesh().loft(HOOD, "Slot", 2)
    shell.loft([(.387, .597, .834, .426, .118), (.502, .628, .969, .493, .163),
                (.767, .59, .974, .408, .134), (1.036, .542, .915, .328, .103),
                (1.107, .524, .744, .205, .079)], "Slot", 2)
    for s in (-1, 1):
        shell.box((s*.408, .09, .51), (.18, .82, .349), "Slot", .06, .09)
    shell.emit("Body", root, c.CAR_INK)

    tin = c.Mesh()
    # Keep the entire bonnet clear for player paint. Paired flashes sit
    # below the sill line, visible from the side and three-quarter view.
    for s in (-1, 1):
        tin.stack([[(s*(.5+u), y, z+v) for u, v in c.rounded(.024, h, .009)]
                   for y, z, h in ((-.222, .481, .034), (.118, .513, .076),
                                   (.316, .567, .069))], STRIPE)
    tin.box((0, -1.106, .48), (.42, .045, .135), "Midnight", .02)
    for s in (-1, 1):
        tin.cyl((s*.377, -1.003, .559), .141, .196, "Gold", 'Y', 12, .024)
        tin.cyl((s*.377, -1.111, .559), .105, .045, "Lamp", 'Y', 12)
        tin.box((s*.312, 1.10, .592), (.18, .045, .105), "Red", .02)
    tin.cyl((0, 1.128, .395), .12, .144, "Plum", 'Y')
    tin.cyl((0, 1.20, .395), .081, .012, "Caramel", 'Y')
    tin.emit("Trim_Tinwork", root)
