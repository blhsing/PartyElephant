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
HEEL = (.744, 1.067, 1.119, .596, .188, -.32)
TOE = [(-1.354, 1.292, .457, .141, .065, .47),
       (-1.303, 1.201, .864, .357, .175, .47),
       (-1.163, 1.063, 1.04, .496, .213, .32), SEAM]
FOOT = [SEAM, (-.729, .979, 1.053, .422, .168, 0),
        (-.541, 1.045, 1.095, .481, .162, 0), ANKLE]


def knit(m, stations, color, steps=1):
    m.stack([[(a, y+b*shear, z+b) for a, b in c.rounded(w, h, corner, steps)]
             for y, z, w, h, corner, shear in stations], color)


def suspension(m):
    for s in k.SIDES:
        m.block((s*.386, -.004, .721), (.176, 2.394, .184), "Rotor")
        for y, x, r, w in (FRONT, REAR):
            m.tube([(s*.535, y, r), (s*.535, y, .858)], .054, "Chrome", n=3)
            # Only the outward half of each coil is exposed past the rail.
            for h in (r+.081, r+.172):
                m.panel([(s*.578, y+u, h+v+.28*u)
                         for u, v in c.rounded(.143, .036, 0)], "Enamel", s < 0)
            m.strip([[(s*.422, y*.19, .71+d), (s*.656, y, r+d)]
                     for d in (-.041, .041)], "Silver", reverse=s*y < 0)
    for y in (-1.191, 1.21):
        m.block((0, y, .774), (1.182, .116, .107), "Chrome")


def fleece(m):
    """Six soft rolls along one continuous collar, dipping below the screen."""
    rows = []
    for a, b in c.circle(36):
        t = math.atan2(b, a)
        # A near-ellipse avoids flat sides. Sweep along its outward normal.
        size = (abs(a)**2.45+abs(b)**2.45)**(1/2.45)
        x, y = .521*a/size, .104+.452*b/size
        nx = a*abs(a)**.45/.521
        ny = b*abs(b)**.45/.452
        length = math.hypot(nx, ny)
        puff = .5-.5*math.cos(6*t)
        r = .127+.034*puff
        z = 1.316+.103*(1+b)+.016*puff
        # The underside sinks into the stocking. Spend the samples across
        # the two shoulders and crown of the fleece.
        rows.append([(x+r*u*nx/length, y+r*u*ny/length, z+r*v)
                     for u, v in c.circle(8, -math.pi/4)[:7]])
    m.stack(rows, "Fleece", loop=True)


def build():
    k.paint(PAINT)
    c.define("Fleece", "FFFBEF", .94, coat=0)
    c.define("CableKnit", "CC0326", .72, coat=.135)
    root = c.new_root(ASSET)
    k.wheels(root, FRONT, REAR, "block")
    k.cockpit(root, HIP, "Enamel", "knit", "Marine", "Claret")
    body, trim = k.Mesh(), k.Mesh()
    suspension(trim)
    knit(trim, TOE, "CableKnit")
    knit(body, FOOT, "Slot")
    knit(body, [(.456, 1.125, 1.154, .615, .141, 0), HEEL], "Slot")
    knit(trim, [HEEL, (1.035, 1.047, 1.172, .645, .262, -.112),
                (1.232, 1.016, 1.074, .526, .238, -.04), (1.325, .986, .786, .33, .151, 0)], "CableKnit", 2)
    k.sills(body, trim, [(-.321, .565, 1.397), (-.219, .589, 1.381),
                         (.421, .589, 1.381), (.502, .566, 1.397)], .814)
    k.screen(trim, -.346, 1.378, 1.634, .373, .147)
    fleece(trim)
    for s in k.SIDES:
        for i in (-2, -1, 1, 2):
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
    trim.tube(path, .073, "Berry", 'Y', 4)
    for x in (-.15, .15):
        trim.profile((x, .56, 1.933), [(-.059, .072), (.059, .072)], "Cream", 4, 'X')
    # Gathered sack with an open, flared neck and a parcel peeking out.
    trim.stack([[(rx*a, y+ry*b, z) for a, b in c.circle(8)]
                for y, z, rx, ry in ((.927, 1.192, .315, .176), (.954, 1.361, .416, .293),
                                     (.97, 1.501, .334, .235), (.926, 1.637, .099, .089),
                                     (.923, 1.738, .253, .17))], "Fabric")
    trim.profile((0, .926, 1.63), [(-.027, .158), (.026, .135)], "GoldMetal", 4)
    trim.block((0, .928, 1.772), (.242, .176, .163), "Gold")
    trim.block((0, .928, 1.776), (.051, .187, .174), "FirSilk")
    for s in k.SIDES:
        trim.panel([(s*.449+u, .507, 1.78+v+.36*s*u)
                    for u, v in c.rounded(.101, .109, 0)], "Cream")
    k.bells(trim, .29, -1.261, 1.382, .098)
    k.bells(trim, .304, .529, 1.982, .104)
    k.lamps(trim, (.302, -1.363, 1.14), (.263, 1.326, .984), .116)
    k.plate(trim, 1.352, .923, "111")
    k.pipe(root, trim, 1.425, .652)
    k.finish(root, body, trim)
