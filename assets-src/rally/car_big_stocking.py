"""Big Stocking | a turned-up toe and reinforced heel on a lifted ladder frame."""
import math
import rally_common as c
import rally_cars_kit as k

ASSET = "car_big_stocking"
BUDGET = 2500
PAINT = "00783E"
FRONT = (-.769, .842, .501, .427)
REAR = (.785, .859, .543, .447)
HIP = (.128, 1.142)
# (y, centre height, width, depth, corner, fore/aft shear per metre of height).
# The red and green fabric share exactly the same end profiles.
ANKLE = (-.313, 1.123, 1.142, .595, .157, 0)
SEAM = (-.902, .985, 1.025, .433, .194, .25)
HEEL = (.837, 1.054, 1.111, .525, .189, -.36)
TOE = [(-1.354, 1.292, .457, .141, .065, .47),
       (-1.303, 1.201, .864, .357, .175, .47),
       (-1.163, 1.063, 1.04, .496, .213, .32), SEAM]
FOOT = [SEAM, (-.729, .979, 1.053, .422, .168, 0),
        (-.541, 1.045, 1.095, .481, .162, 0), ANKLE]


def knit(m, stations, color):
    m.stack([[(a, y+b*shear, z+b) for a, b in c.rounded(w, h, corner, 2)]
             for y, z, w, h, corner, shear in stations], color)


def suspension(m):
    for s in k.SIDES:
        m.block((s*.386, -.004, .721), (.176, 2.394, .184), "Rotor")
        for y, x, r, w in (FRONT, REAR):
            m.tube([(s*.535, y, r), (s*.535, y, .858)], .054, "Chrome")
            m.strip([[(s*(.535+.066*math.cos(i*math.pi/2)), y+.066*math.sin(i*math.pi/2),
                       r+.041+(.754-r)*i/8+v) for v in (-.018, .018)]
                     for i in range(9)], "Enamel", reverse=s > 0)
            m.tube([(s*.425, y*.19, .71), (s*.556, y, r)], .044, "Silver", n=3)
    for y in (-1.191, 1.21):
        m.block((0, y, .774), (1.182, .116, .107), "Chrome")


def build():
    k.paint(PAINT)
    c.define("CableKnit", "CC0326", .72, coat=.135)
    root = c.new_root(ASSET)
    k.wheels(root, FRONT, REAR, "block")
    k.cockpit(root, HIP, "Enamel", "knit", "Marine", "Claret")
    body, trim = k.Mesh(), k.Mesh()
    suspension(trim)
    knit(trim, TOE, "CableKnit")
    knit(body, FOOT, "Slot")
    knit(body, [(.456, 1.125, 1.154, .615, .141, 0), HEEL], "Slot")
    knit(trim, [HEEL, (1.105, 1.025, 1.084, .518, .205, -.18),
                (1.285, .989, .836, .358, .156, 0)], "CableKnit")
    k.sills(body, trim, [(-.321, .565, 1.397), (-.219, .589, 1.381),
                         (.421, .589, 1.381), (.502, .566, 1.397)], .814)
    k.screen(trim, -.346, 1.378, 1.634, .373, .147)
    cuff = c.well(.996, .871, .092, 0, 24, .425)
    trim.stack([[(x*(1+a*r/.498), .092+(y-.092)*(1+a*r/.436), 1.43+b*r)
                 for a, b in c.circle(5)]
                for (x, y, _), r in zip(cuff, [.132, .091]*12)], "Linen", loop=True)
    for s in k.SIDES:
        for i in (-2, -1, 0, 1, 2):
            y = .089+i*.144
            trim.panel([(s*.594, y+u, 1.092+v) for u, v in
                        ((0, -.107), (.071, 0), (0, .107), (-.071, 0))], "Cream", s < 0)
        trim.badge((s*.596, .089, 1.092), .127, "Cream", field="Berry")
        for z in (.952, 1.231):
            trim.panel([(s*.594, .083+u, z+v) for u, v in c.rounded(.621, .027, 0)],
                       "Cream", s < 0)
    trim.badge((0, -.468, 1.338), .114, "GoldMetal", 'Z', .611, "Claret")
    path = [(-.449, .56, 1.317), (-.449, .56, 1.836), (-.358, .56, 1.933),
            (.358, .56, 1.933), (.449, .56, 1.836), (.449, .56, 1.317)]
    trim.tube(path, .068, "Berry", 'Y', 6)
    for x in (-.28, 0, .28):
        trim.profile((x, .56, 1.933), [(-.059, .072), (.059, .072)], "Cream", 4, 'X')
    # Gathered sack with an open, flared neck and a parcel peeking out.
    trim.stack([[(rx*a, y+ry*b, z) for a, b in c.circle(8)]
                for y, z, rx, ry in ((.927, 1.192, .315, .176), (.954, 1.361, .416, .293),
                                     (.97, 1.501, .334, .235), (.926, 1.637, .099, .089),
                                     (.923, 1.738, .253, .17))], "Fabric")
    trim.profile((0, .926, 1.63), [(-.027, .158), (.026, .135)], "GoldMetal", 6)
    trim.block((0, .928, 1.772), (.242, .176, .163), "Gold")
    trim.block((0, .928, 1.776), (.051, .187, .174), "FirSilk")
    for s in k.SIDES:
        trim.profile((s*.449, .56, 1.689), [(-.072, .073), (.072, .073)], "Cream", 4)
    k.bells(trim, .29, -1.261, 1.382, .075)
    k.lamps(trim, (.302, -1.363, 1.14), (.289, 1.284, .98), .116)
    k.pipe(root, trim, 1.392, .671)
    k.finish(root, body, trim)
