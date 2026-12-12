"""Dasher | coachbuilt speedster with separate cycle wings and a boat tail."""
import rally_cars_kit as k
import rally_common as c

ASSET = "car_dasher"
BUDGET = 2500
PAINT = "C8102E"
FRONT = (-.785, .625, .303, .185)
REAR = (.801, .642, .331, .204)
HIP = (.296, .514)
HOOD = [(-1.162, .501, .492, .484, .072), (-1.091, .515, .588, .54, .106),
        (-.76, .543, .666, .57, .122), (-.27, .557, .838, .596, .142),
        (-.129, .54, .912, .566, .112)]
TAIL = [(.622, .534, .945, .568, .119), (.734, .537, .968, .58, .126),
        (.924, .511, .882, .514, .133), (1.132, .461, .64, .38, .092),
        (1.19, .437, .454, .285, .062)]


def build():
    k.paint(PAINT)
    root = c.new_root(ASSET)
    k.wheels(root, FRONT, REAR, "wire")
    k.cockpit(root, HIP, "Marine", "Cream", "FirSilk", "Hide")
    body, trim = k.Mesh(), k.Mesh()
    for deck in (HOOD, TAIL):
        body.loft(deck, "Slot", 2)
        k.stripe(trim, [(y, z+h/2) for y, z, w, h, r in deck], .09, .104, "Cream")
    k.sills(body, trim, [(-.16, .452, .788), (-.047, .476, .675),
                         (.333, .476, .639), (.482, .485, .715),
                         (.644, .478, .792)], .265)
    for axle in (FRONT, REAR):
        k.arches(body, axle, depth=.052, sweep=1.46, steps=9)
    k.screen(trim, -.181, .792, 1.006, rake=.097)
    k.grille(trim, -1.169, .507, .439, .488, bars=7)
    trim.star((0, -1.146, .831), .09, .038, "GoldMetal")
    trim.profile((0, -1.143, .762), [(-.043, .047), (.043, .024)], "GoldMetal", 8)
    trim.block((0, -1.089, .584), (1.205, .056, .061), "Chrome")
    for s in k.SIDES:
        # Coach line, louvred engine doors and a step between the wings.
        trim.tube([(s*(w/2+.002), y, z+.085) for y, z, w, h, r in HOOD],
                  .013, "GoldMetal")
        for i in range(5):
            y = -.701+i*.065
            trim.panel([(s*(.338+.176*(y+.76+u)), y+u, .498+v)
                        for u, v in c.rounded(.024, .164, 0)], "Rotor", s < 0)
        for y, x, r, width in (FRONT, REAR):
            trim.tube([(s*.263, y, r+.045), (s*(x-.05), y, 2*r+.045)],
                      .033, "Chrome")
        trim.block((s*.52, -.006, .27), (.245, .89, .067), "Chrome")
        trim.badge((s*.478, .109, .466), .135)
    trim.tube([(-.604, -1.103, .286), (-.412, -1.235, .286),
               (.412, -1.235, .286), (.604, -1.103, .286)], .061, "Chrome", 'Z', 6)
    # Holly sprig set against the chrome grille below the mascot.
    for s in k.SIDES:
        trim.panel([(s*x, -1.222, z) for x, z in
                    ((0, .565), (.048, .643), (.079, .631), (.151, .673),
                     (.123, .59), (.088, .597), (.087, .554))], "FirSilk", s > 0)
    trim.ball((0, -1.232, .582), (.048, .034, .047), "Berry", 6, 2)
    trim.block((0, 1.144, .319), (.911, .085, .079), "Chrome")
    trim.profile((0, .747, .826), [(-.025, .071), (.018, .066)], "Chrome", 10)
    trim.badge((0, -.528, .844), .115, "GoldMetal", 'Z', .055, "Claret")
    k.lamps(trim, (.406, -1.139, .628), (.182, 1.187, .461), .116)
    k.pipe(root, trim, 1.293, .244)
    k.finish(root, body, trim)
