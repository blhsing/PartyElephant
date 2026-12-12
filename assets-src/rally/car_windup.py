"""Wind-Up | riveted, checkerboard tin racer with a butterfly clock key."""
import math
import rally_common as c
import rally_cars_kit as k

ASSET = "car_windup"
BUDGET = 2500
PAINT = "FFBD0F"
FRONT = (-.612, .597, .248, .182)
REAR = (.608, .607, .278, .203)
HIP = (.055, .46)
KEY_PIVOT = (0, .815, .69)
KEY_RADIUS = .187
HOOD = [(-.946, .488, .426, .451, .089), (-.865, .527, .526, .548, .113),
        (-.594, .536, .642, .61, .153), (-.355, .487, .867, .55, .126)]
TAIL = [(.383, .498, .881, .569, .158), (.488, .524, .91, .612, .169),
        (.692, .505, .768, .554, .148), (.868, .458, .534, .445, .118),
        (1.026, .409, .216, .253, .067)]


def winding_key(root, trim):
    trim.profile(KEY_PIVOT, [(-.075, .123), (.05, .126), (.083, .08)], "Steel", 10)
    key = k.Mesh()
    for s in k.SIDES:
        key.ring((s*.209, 0, 0), KEY_RADIUS, .057, "GoldMetal", n=12, sides=5)
    # Rake the handle, leaving the spindle and local animation axis vertical.
    key.verts = [(x, .94*y+.341*z, .594+.94*z-.341*y) for x, y, z in key.verts]
    key.profile((0, 0, 0), [(0, .062), (.524, .062), (.603, .094),
                            (.665, .052)], "GoldMetal", 8)
    key.emit("Key", root, pos=KEY_PIVOT)


def build():
    k.paint(PAINT)
    root = c.new_root(ASSET)
    k.wheels(root, FRONT, REAR, "brass")
    k.cockpit(root, HIP, "Claret", "Marine", "Enamel", "FirSilk")
    body, trim = k.Mesh(), k.Mesh()
    body.loft(HOOD, "Slot", 2)
    body.loft(TAIL, "Slot", 2)
    k.sills(body, trim, [(-.375, .446, .75), (-.202, .465, .713),
                         (.18, .465, .691), (.408, .451, .767)], .225, "Chrome")
    for axle in (FRONT, REAR):
        k.arches(body, axle, depth=.124, sweep=1.87, steps=10, lip=.066)
    k.screen(trim, -.411, .752, .919, .323, frame="GoldMetal")
    k.grille(trim, -.957, .49, .439, .512, "GoldMetal", 6)
    trim.block((0, -.875, .461), (1.228, .114, .083), "Steel")
    trim.block((0, -.984, .228), (1.032, .077, .079), "Chrome")
    trim.block((0, .965, .389), (.463, .069, .148), "Steel")
    trim.block((0, 1.008, .312), (.63, .076, .057), "Chrome")
    for s in k.SIDES:
        trim.block((s*.487, .008, .221), (.236, .732, .099), "Steel")
        # Two staggered enamel rows over the pressed metal skirt.
        for row in range(2):
            trim.strip([[(s*.47, -.298+i*.085, .294+(row+j)*.082)
                         for j in (0, 1)] for i in range(8)],
                       ["Tread" if (i+row) % 2 else "Cream" for i in range(7)],
                       reverse=s > 0)
        for i in range(4):
            trim.ball((s*.465, -.191+i*.127, .654), (.017, .02, .02), "Silver", 4, 1)
        # Stamp a toothed brass escutcheon around each race badge.
        trim.panel([(s*.472, y*.143*r, .52+z*.143*r)
                    for i, (y, z) in enumerate(c.circle(36))
                    for r in [1 if i % 4 in (1, 2) else .812]], "GoldMetal", s < 0)
        trim.badge((s*.473, 0, .52), .097, "GoldMetal", field="Marine")
    k.stripe(trim, [(y, z+h/2) for y, z, w, h, r in HOOD], .095, .04, "Tread")
    trim.badge((0, -.72, .828), .112, "Cream", 'Z', .146, "Marine")
    # Two ruby jewel bearings on the key pedestal.
    for s in k.SIDES:
        trim.ball((s*.113, .815, .724), (.038, .038, .038), "Berry", 6, 2)
    winding_key(root, trim)
    k.lamps(trim, (.352, -.954, .5), (.151, 1.01, .389))
    k.pipe(root, trim, 1.055, .239)
    k.finish(root, body, trim)
