"""Dasher | coachbuilt speedster with separate cycle wings and a boat tail."""
import rally_cars_kit as k
import rally_common as c

ASSET = "car_dasher"
BUDGET = 2500
PAINT = "D30421"
FRONT = (-.785, .606, .303, .17)
REAR = (.801, .642, .331, .204)
HIP = (.296, .514)
HOOD = [(-1.162, .501, .492, .484, .072), (-1.091, .515, .588, .54, .106),
        (-.76, .543, .666, .57, .122), (-.27, .557, .838, .596, .142),
        (-.129, .54, .912, .566, .112)]
TAIL = [(.622, .534, .945, .568, .119), (.734, .537, .968, .58, .126),
        (.924, .511, .882, .514, .133), (1.132, .461, .64, .38, .092),
        (1.19, .437, .454, .285, .062)]


def spare(m):
    """Clamp the spare to the sloping boot just behind the filler cap."""
    def point(x, y, z):
        return x, .986+.8849*y+.465*z, .789-.465*y+.8849*z

    m.stack([[point(r*round(a, 8), r*b, z) for a, b in c.circle(28)]
             for z, r in ((-.069, .22), (.063, .204))], "Rubber")
    m.panel([point(.179*a, .179*b, .068) for a, b in c.circle(28)], "Cream")
    m.panel([point(.125*a, .125*b, .073) for a, b in c.circle(24)], "Rotor")
    m.panel([point(a*r, b*r, .078) for i, (a, b) in enumerate(c.circle(16))
             for r in [.118 if i % 2 else .024]], "Silver")
    m.dome([point(.045*a, .045*b, .079) for a, b in c.circle(8)], point(0, 0, .114), "GoldMetal")


def build():
    k.paint(PAINT)
    root = c.new_root(ASSET)
    k.wheels(root, FRONT, REAR, "wire")
    k.cockpit(root, HIP, "Marine", "racer", "FirSilk", "Hide")
    body, trim = k.Mesh(), k.Mesh()
    for deck in (HOOD, TAIL):
        body.loft(deck, "Slot", 2)
        k.stripe(trim, [(y, z+h/2) for y, z, w, h, r in deck], .09, .104, "Cream")
    k.sills(body, trim, [(-.16, .452, .788), (-.047, .476, .675),
                         (.333, .476, .639), (.482, .485, .715),
                         (.644, .478, .792)], .265)
    for axle in (FRONT, REAR):
        k.arches(body, axle, depth=.031, sweep=1.44, steps=10, lip=.002)
    k.screen(trim, -.181, .792, 1.006, rake=.097)
    k.grille(trim, -1.169, .506, .469, .55, bars=11)
    # Centre hinge and raised bonnet spine, between the cream racing stripes.
    spine = HOOD[:3] + [(-.64, .5496, .707, .576, .125)]
    body.stack([[(u, y, z+h/2+v) for u, v in
                 ((-.039, -.005), (0, .036), (.039, -.005))]
                for y, z, w, h, r in spine], "Slot")
    trim.strip([[(-.009, y, z+h/2+.033), (.009, y, z+h/2+.033)]
                for y, z, w, h, r in spine], "Chrome")
    spare(trim)
    # Faceted mascot stands proud of the top rail, facing the front camera.
    trim.dome([(r*a, -1.236, .764+r*b) for i, (a, b) in enumerate(c.circle(10, k.PI/2))
               for r in [.052 if i % 2 else .118]], (0, -1.267, .766), "GoldMetal")
    trim.block((0, -1.204, .736), (.085, .074, .059), "GoldMetal")
    trim.strip([[(x, y, z) for z in (.817, .842)]
                for x, y in ((-.367, -.118), (0, -.175), (.367, -.118))], "Chrome", reverse=True)
    trim.block((0, -1.089, .584), (.971, .056, .061), "Chrome")
    for s in k.SIDES:
        # Coach line, louvred engine doors and a step between the wings.
        trim.tube([(s*(w/2+.002), y, z+.085) for y, z, w, h, r in HOOD],
                  .013, "GoldMetal", n=3)
        for i in range(7):
            y = -.715+i*.054
            trim.panel([(s*(.338+.176*(y+.76+u)), y+u, .521+v+.26*u)
                        for u, v in c.rounded(.024, .164, 0)], "Rotor", s < 0)
        for y, x, r, width in (FRONT, REAR):
            trim.tube([(s*.263, y, r+.045), (s*(x-.033), y, 2*r+.049)],
                      .033, "Chrome", n=3)
        trim.tube([(s*.356, -.472, .478), (s*.492, -.423, .451),
                   (s*.556, -.311, .332), (s*.558, .298, .332),
                   (s*.601, .395, .356)], .043, "Chrome", 'Z', 4)
        trim.tube([(s*.37, -.357, .47), (s*.513, -.309, .432),
                   (s*.558, -.211, .33)], .032, "Silver", 'Z')
        trim.block((s*.52, -.006, .27), (.245, .89, .067), "Chrome")
        trim.badge((s*.478, .109, .466), .135)
    trim.tube([(-.604, -1.103, .286), (-.412, -1.235, .286),
               (.412, -1.235, .286), (.604, -1.103, .286)], .061, "Chrome", 'Z', 6)
    # Holly sprig set against the chrome grille below the mascot.
    for s in k.SIDES:
        trim.panel([(s*x, -1.222, z) for x, z in
                    ((0, .565), (.048, .643), (.079, .631), (.151, .673),
                     (.123, .59), (.088, .597), (.087, .554))], "FirSilk", s > 0)
    trim.ball((0, -1.232, .582), (.048, .034, .047), "Berry", 6, 1)
    trim.block((0, 1.144, .319), (.911, .085, .079), "Chrome")
    trim.profile((0, .688, .826), [(-.025, .05), (.018, .044)], "Chrome", 8)
    trim.badge((0, -.528, .844), .115, "GoldMetal", 'Z', .055, "Claret")
    k.lamps(trim, (.406, -1.139, .628), (.193, 1.195, .469), .116)
    k.plate(trim, 1.213, .424, "1")
    k.pipe(root, trim, 1.328, .212)
    k.finish(root, body, trim)
