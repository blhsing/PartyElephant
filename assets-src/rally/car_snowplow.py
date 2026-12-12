"""Snowplow | a stepped utility truck behind a rolled V blade."""
import rally_common as c

ASSET = "car_snowplow"
BUDGET = 2500
FRONT = (-.384, .635, .325, .265)
REAR = (.8, .635, .36, .28)
HIP = (.245, .63)
BLADE_HALF = .998
# Cross-section of the turned-over steel lip, from cutting edge to rear face.
BLADE = [(-1.16, .075), (-1.16, .16), (-1.02, .305), (-.965, .49),
         (-1.0, .65), (-1.075, .75), (-1.06, .804), (-.962, .804),
         (-.875, .655), (-.85, .49), (-.9, .25), (-1.065, .075)]
BANDS = ["Midnight", "Frost", "Ice", "Ice", "Ice", "Frost", "Gold",
         "Gold", "Caramel", "Caramel", "Midnight"]


def build():
    root = c.new_root(ASSET)
    c.wheels(root, FRONT, REAR, "Caramel")
    c.cockpit(root, HIP, (1.218, .43), "Gold")
    frame = c.Mesh()
    frame.box((0, .185, .357), (.93, 1.95, .238), "Plum", .045)
    frame.box((0, 1.126, .43), (.948, .19, .178), "Midnight", .04)
    for s in (-1, 1):
        frame.box((s*.28, -.795, .365), (.132, .47, .19), "Caramel", .03)
    frame.emit("Trim_Frame", root)
    body = c.Mesh()
    body.box((0, -.417, .876), (1.246, .708, .395), "Slot", .064, .088)
    body.box((0, .846, .895), (1.30, .644, .296), "Slot", .067, .095)
    # Tall, full-width cab back with a squared visor above the rear deck.
    body.box((0, .725, 1.13), (1.145, .362, .519), "Slot", .071, .097)
    for s in (-1, 1):
        body.box((s*.403, .215, .665), (.164, .84, .536), "Slot", .045)
    body.emit("Body", root, c.CAR_INK)

    blade = c.Mesh()
    blade.stack([[(x*BLADE_HALF, y-.115*(1-abs(x)), .055+1.265*(z-.075)) for y, z in BLADE]
                 for x in (-1, -.06, .06, 1)], "Ice")
    for i in range(3):
        a = len(BLADE)*i
        blade.colors[a:a+len(BLADE)] = BANDS + ["Midnight"]
    blade.emit("Trim_Plow", root, c.CAR_INK)

    trim = c.Mesh()
    trim.box((0, -.764, .846), (.69, .072, .206), "Midnight", .026)
    for i in (-1, 0, 1):
        trim.box((i*.172, -.806, .854), (.062, .022, .137), "Frost", 0, .01)
    for s in (-1, 1):
        trim.box((s*.45, -.662, 1.126), (.267, .177, .159), "Gold", .031)
        trim.box((s*.45, -.751, 1.131), (.202, .025, .092), "Lamp", .009)
        trim.box((s*.418, .72, 1.389), (.234, .25, .069), "Midnight", .032)
        trim.cyl((s*.418, .72, 1.467), .092, .143, "Gold", n=8, rim=.032)
        trim.cyl((s*.898, -.959, 1.028), .033, .383, "Midnight", n=8)
        trim.ball((s*.898, -.959, 1.219), (.065, .065, .065), "Red", 8, 3)
    trim.emit("Trim_WorkLights", root)
