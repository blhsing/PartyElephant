"""Wind-Up | riveted, checkerboard tin racer with a butterfly clock key."""
import math
import rally_common as c
import rally_cars_kit as k

ASSET = "car_windup"
BUDGET = 2500
PAINT = "FFC400"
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
    trim.profile(KEY_PIVOT, [(-.075, .123), (.075, .096)], "Steel", 10)
    key = k.Mesh()
    for s in k.SIDES:
        key.ring((s*.209, 0, 0), KEY_RADIUS, .057, "GoldMetal", n=12, sides=5)
    # Rake the handle, leaving the spindle and local animation axis vertical.
    key.verts = [(x, .94*y+.341*z, .594+.94*z-.341*y) for x, y, z in key.verts]
    key.profile((0, 0, 0), [(0, .062), (.524, .062), (.603, .094),
                            (.665, .052)], "GoldMetal", 8)
    key.emit("Key", root, pos=KEY_PIVOT)


def clockworks(m, s):
    # A glass porthole inside the toothed race plate reveals the mainspring.
    m.panel([(s*.476, a*.103, .525+b*.103) for a, b in c.circle(12)], "Marine", s < 0)
    m.strip([[(s*.48, math.cos(t)*r, .525+math.sin(t)*r)
              for r in (.008+i*.007, .027+i*.007)]
             for i in range(11) for t in [i*math.pi/3]], "Tinsel", reverse=s < 0)
    m.panel([(s*.485, r*a, .525+r*b) for i, (a, b) in enumerate(c.circle(10, math.pi/2))
             for r in [.024 if i % 2 else .044]], "Cream", s < 0)

    def point(y, z, relief):
        # Match the two pitches of the bonnet panels.
        slope = .471 if y > -.594 else .214
        return s*(.321+(y+.594)*slope+relief), y, z

    m.strip([[point(y, z, .006) for z in (.501, .681)]
             for y in (-.858, -.594, -.379)], "Marine", reverse=s > 0)
    m.panel([point(-.49+a*r, .633+b*r, .016)
             for i, (a, b) in enumerate(c.circle(24))
             for r in [.093 if i % 4 in (1, 2) else .073]], "GoldMetal", s < 0)
    m.panel([point(-.49+.041*a, .633+.041*b, .022)
             for a, b in c.circle(8)], "Rotor", s < 0)
    for i in range(4):
        y = -.814+i*.071
        m.panel([point(y+a*.016, .658+b*.016, .013)
                 for a, b in c.circle(4)], "Chrome", s < 0)


def deck_springs(m):
    # Incline the spring drums forward on the rear shoulders, below the
    # butterfly's swept volume. The outer faces point toward the front wheels.
    for s in k.SIDES:
        def point(u, v, d):
            return (s*(.328+.707*u-.4*v+.583*d), .694+.707*u+.4*v-.583*d,
                    .786+.825*v+.566*d)

        m.stack([[point(r*a, r*b, depth) for a, b in c.circle(12)]
                 for depth, r in ((-.111, .129), (0, .166))], "Marine")
        m.strip([[point(r*math.cos(t), r*math.sin(t), .009)
                  for r in (.012+i*.0065, .044+i*.0065)]
                 for i in range(18) for t in [i*math.pi/4]], "GoldMetal", reverse=s < 0)


def build():
    k.paint(PAINT)
    root = c.new_root(ASSET)
    k.wheels(root, FRONT, REAR, "brass")
    k.cockpit(root, HIP, "Claret", "santa", "Enamel", "FirSilk")
    body, trim = k.Mesh(), k.Mesh()
    body.loft(HOOD, "Slot", 2)
    body.loft(TAIL, "Slot")
    k.sills(body, trim, [(-.375, .446, .75), (-.202, .465, .713),
                         (.18, .465, .691), (.408, .451, .767)], .225, "Chrome")
    for axle in (FRONT, REAR):
        k.arches(body, axle, depth=.106, sweep=1.87, steps=10, lip=.062, style="pontoon")
    k.screen(trim, -.411, .752, .919, .323, frame="GoldMetal")
    k.grille(trim, -.957, .49, .439, .512, "GoldMetal", 6)
    trim.block((0, -.875, .461), (1.228, .114, .083), "Steel")
    trim.block((0, -.984, .228), (1.032, .077, .079), "Chrome")
    trim.block((0, .965, .389), (.463, .069, .148), "Steel")
    trim.block((0, 1.008, .312), (.63, .076, .057), "Chrome")
    for s in k.SIDES:
        clockworks(trim, s)
        trim.block((s*.487, .008, .221), (.236, .732, .099), "Steel")
        # A single navy backing keeps the staggered checks on one continuous panel.
        trim.panel([(s*.47, y, .384+z) for y, z in c.rounded(.64, .23, 0)], "Marine", s < 0)
        for i in range(5):
            trim.panel([(s*.471, (i-2)*.128+y, .3265+(i % 2)*.115+z)
                        for y, z in c.rounded(.128, .115, 0)], "Snow", s < 0)
        for i in range(4):
            trim.panel([(s*.473, -.207+i*.138+.014*a, .65+.014*b)
                        for a, b in c.circle(4)], "Chrome", s < 0)
        # Stamp a toothed brass escutcheon around each race badge.
        trim.panel([(s*.472, y*.14*r, .525+z*.14*r)
                    for i, (y, z) in enumerate(c.circle(24))
                    for r in [1 if i % 4 in (1, 2) else .812]], "GoldMetal", s < 0)
    k.stripe(trim, [(y, z+h/2) for y, z, w, h, r in HOOD], .102, .068, "Marine")
    trim.badge((0, -.72, .828), .112, "Cream", 'Z', .146, "Marine")
    # Two ruby jewel bearings on the key pedestal.
    for s in k.SIDES:
        trim.ball((s*.113, .815, .724), (.038, .038, .038), "Berry", 4, 1)
    deck_springs(trim)
    winding_key(root, trim)
    k.lamps(trim, (.352, -.954, .5), (.151, 1.01, .389))
    k.plate(trim, 1.047, .368, "0")
    k.pipe(root, trim, 1.139, .182)
    k.finish(root, body, trim)
