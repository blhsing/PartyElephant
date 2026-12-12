"""Big Stocking | knitted monster truck on a high twin-rail ladder frame."""
import math
import rally_common as c
import rally_cars_kit as k

ASSET = "car_big_stocking"
BUDGET = 2500
PAINT = "007343"
FRONT = (-.765, .772, .465, .367)
REAR = (.756, .788, .501, .391)
HIP = (.121, 1.008)
TOE = [(-1.279, .915, .603, .283, .114), (-1.222, .938, .924, .492, .18),
       (-1.063, .956, 1.067, .624, .212), (-.893, .933, 1.078, .537, .167),
       (-.769, .904, 1.063, .461, .13)]
FOOT = [(-.811, .903, 1.056, .456, .131), (-.646, .892, 1.062, .407, .111),
        (-.492, .938, 1.07, .484, .132), (-.306, 1.005, 1.084, .577, .126)]
HEEL = [(.447, 1.005, 1.105, .582, .137), (.672, .977, 1.073, .528, .135),
        (1.081, .905, 1.084, .414, .119), (1.217, .881, .875, .31, .104)]


def suspension(m):
    for s in k.SIDES:
        m.block((s*.381, -.004, .655), (.156, 2.258, .159), "Rotor")
        for y, x, r, w in (FRONT, REAR):
            m.tube([(s*.514, y, r), (s*.514, y, .795)], .047, "Chrome", n=6)
            # Two turns, ending at the same phase on the mirrored shock.
            m.tube([(s*(.514+.066*math.cos(i*math.pi/3)), y+.066*math.sin(i*math.pi/3),
                     r+.04+(.709-r)*i/12) for i in range(13)], .019, "Enamel", n=3)
            m.tube([(s*.426, y*.198, .668), (s*.547, y, r)], .051, "Silver")
    m.block((0, -1.123, .664), (1.179, .137, .126), "Chrome")
    m.block((0, 1.151, .67), (1.135, .107, .087), "Chrome")


def build():
    k.paint(PAINT)
    c.define("CableKnit", "CC1433", .81, coat=.08)
    root = c.new_root(ASSET)
    k.wheels(root, FRONT, REAR, "block")
    k.cockpit(root, HIP, "Enamel", "Gold", "Marine", "Claret")
    body, trim = k.Mesh(), k.Mesh()
    suspension(trim)
    trim.loft(TOE, "CableKnit", 2)
    body.loft(FOOT, "Slot", 2)
    body.loft(HEEL, "Slot", 2)
    k.sills(body, trim, [(-.323, .544, 1.277), (-.19, .558, 1.236),
                         (.351, .558, 1.236), (.504, .554, 1.279)], .704)
    k.screen(trim, -.346, 1.25, 1.483, .373, .147)
    # Continuous scalloped fur roll around the opening.
    cuff = c.well(.959, .863, .092, 0, 28, .425)
    trim.stack([[(x*(1+a*r/.48), .092+(y-.092)*(1+a*r/.432), 1.287+b*r)
                 for a, b in c.circle(5)]
                for (x, y, _), r in zip(cuff, [.123, .087]*14)],
               "Powder", loop=True)
    for s in k.SIDES:
        trim.block((s*.557, .087, .93), (.019, .747, .241), "CableKnit")
        trim.strip([[(s*.568, -.281+i*.074, .922+.083*(i % 2)+v)
                     for v in (-.058, .007)] for i in range(11)], "Cream", reverse=s > 0)
        trim.badge((s*.572, .091, 1.004), .127, "Berry")
    trim.badge((0, -.491, 1.191), .125, "GoldMetal", 'Z', .592, "Claret")
    # Striped hoop, cinched velvet sack and a pair of collar bells.
    path = [(-.439, .53, 1.263), (-.439, .53, 1.648), (-.358, .53, 1.744),
            (.358, .53, 1.744), (.439, .53, 1.648), (.439, .53, 1.263)]
    trim.tube(path, .064, "Berry", 'Y', 6)
    for x in (-.28, 0, .28):
        trim.profile((x, .53, 1.744), [(-.065, .067), (.065, .067)], "Cream", 6, 'X')
    trim.stack([[(rx*a, y+ry*b, z) for a, b in c.circle(10)]
                for y, z, rx, ry in ((.888, 1.071, .285, .18), (.901, 1.207, .405, .287),
                                     (.908, 1.398, .326, .233), (.945, 1.544, .09, .073),
                                     (.945, 1.651, .219, .141))], "Fabric")
    trim.profile((0, .945, 1.539), [(-.026, .139), (.028, .119)], "GoldMetal", 8)
    for s in k.SIDES:
        trim.profile((s*.439, .53, 1.5), [(-.072, .067), (.072, .067)], "Cream", 6)
        trim.tube([(s*.447, -.447, 1.113), (s*.391, -.339, 1.27)], .031, "GoldMetal")
    k.bells(trim, .374, -.344, 1.283, .081)
    k.lamps(trim, (.329, -1.237, .952), (.297, 1.212, .886), .127)
    k.pipe(root, trim, 1.291, .554)
    k.finish(root, body, trim)
