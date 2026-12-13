"""Snowplow | No. 8, open municipal rescue kart with a fixed hydraulic V-blade.

Wheel_FL/FR/RL/RR spin freely about local X at their hubs.
DriverSeat (0, .158, .381), SteeringGrip (0, -.170, .658) in Blender XYZ metres.
Steer_FL/FR pivot about local Z at the front hubs through +/-22 degrees.
"""
import rally_common as c
import wkkit_cars_a as k

ASSET = "car_snowplow"
BUDGET = 5000
PAINT = "FF5B00"
AXLES = ((-.551, .632, .252, .229), (.79, .641, .26, .241))
HIP = (.158, .381)
OUTLET = (0, 1.257, .287)
MANIFEST = k.manifest([1.72, 1.258, 2.516], HIP, OUTLET,
                      "Fixed plow in travel position. Amber beacons behind the seat.")
BLADE = [(-1.121, .092), (-1.043, .233), (-.981, .386), (-.968, .51),
         (-1.009, .586), (-.961, .608), (-.902, .515), (-.917, .362), (-1.06, .092)]


def point(x, y, z):
    return x, y-.107*(1-abs(x)/.86), z


def powder(m, low):
    # The drift thickens towards the vee. Turn the lower edge under and
    # bury the ends in the scoop, leaving the warning band unobstructed.
    rows = []
    for i in ([-7, -6, -4, -3, -1, 0, 1, 3, 4, 6, 7] if low else range(-7, 8)):
        x = .113*i
        r = (.118, .111, .091, .105, .093, .075, .058, .024)[abs(i)]
        y = -1.067+.021*k.sin(2*i)
        rows.append([point(x, y+(u+.31*v)*r, .137+.31*r+v*r)
                     for u, v in c.circle(6 if low else 8)])
    m.stack(rows, "Powder")
    # A second roll clings to the curled upper edge. Keep the centre low
    # to leave the grille and both working lamps visible above it.
    lip = []
    for i in range(-6, 7, 2 if low else 1):
        r = (.032, .041, .055, .046, .061, .051, .014)[abs(i)]
        lip.append([point(i*.137, -.979+r*u, .603+r*(.86*v+.13*k.sin(i*2)))
                    for u, v in c.circle(6 if low else 8)])
    m.stack(lip, "Powder")
    if not low:
        for x, y, z, r in ((-.504, -1.07, .195, .09), (-.309, -1.029, .227, .104),
                        (.037, -1.056, .241, .112), (.367, -1.068, .219, .097),
                        (.588, -1.081, .176, .083)):
            m.ball(point(x, y, z), (r*1.39, r*.83, r*.93), "Powder", 7, 3)


def blade(m, low):
    m.stack([[point(x, y, z) for y, z in BLADE] for x in (-.86, 0, .86)], "Silver")
    m.stack([[point(x, y, z) for y, z in
              ((-1.145, .042), (-1.106, .128), (-1.051, .128), (-1.062, .042))]
             for x in (-.86, 0, .86)], "Rubber")
    for s in k.SIDES:
        m.strip([[point(s*x, y-.006, z) for x in (0, .854)]
                 for y, z in BLADE[2:5]], k.DARK, reverse=s < 0)
        for i in range(4):
            m.strip([[point(s*(.008+i*.189+d+j), y-.011, z) for j in (0, .109)]
                     for (y, z), d in zip(BLADE[2:5], (.135, .064, 0))],
                    "Glow", reverse=s < 0)
        m.rod((s*.797, -.992, .55), (s*.797, -.992, .809), .016, k.RED, 4)
        m.bead((s*.797, -.992, .828), .039, "AmberLens")
        # Paired pivot ears, guide pins and a stepped hydraulic cylinder.
        m.block((s*.316, -.856, .279), (.091, .384, .091), k.METAL)
        m.rod((s*.327, -.738, .29), (s*.492, -.928, .49), .037, "Chrome", 5)
        if not low:
            m.rod((s*.327, -.738, .29), (s*.442, -.87, .429), .055, k.GOLD, 7)
            m.profile((s*.492, -.928, .49), [(-.077, .047), (.077, .047)], k.METAL, 8, 'X')
            for x in (.105, .31, .517, .729):
                m.dome([point(s*x+u, -1.143, .079+v) for u, v in
                        c.rounded(.031, .03, 0)], point(s*x, -1.155, .079), "Silver")
    powder(m, low)


def rescue_bar(m, low):
    m.tube([(-.417, .553, .431), (-.417, .559, .938), (-.363, .559, .996),
            (.363, .559, .996), (.417, .559, .938), (.417, .553, .431)],
           .042, k.METAL, 'Y', 4 if low else 5)
    m.block((0, .559, 1.013), (.989, .116, .069), "Silver")
    for s in k.SIDES:
        # Amber skirt, luminous belt and a honey-coloured spherical crown.
        x = s*.375
        n = 6 if low else 9
        base = [(0, .079), (.077, .077), (.118, .036)]
        if not low:
            base = [(0, .083), (.029, .083), (.076, .079),
                    (.108, .064), (.127, .034)]
        m.profile((x, .559, 1.044), base, "BeaconAmber", n)
        if not low:
            m.strip([[(x+.084*u, .559+.084*v, z) for z in (1.083, 1.113)]
                     for u, v in c.circle(n)], "BeaconCore", True, True)
            m.profile((x, .559, 1.044), [(-.009, .088), (.016, .088)], k.DARK, 7)
            m.rod((s*.419, .551, .94), (s*.417, .903, .436), .029, "Chrome", 5)
    # Recess the work lights into the crossbar, leaving the coloured string below.
    m.panel([(u, .498, 1.014+v) for u, v in c.rounded(.619, .065, 0)], k.DARK)
    for i in range(-4, 5):
        m.panel([(.066*i+u, .495, 1.014+v) for u, v in c.rounded(.049, .041, 0)],
                "WorkLED")
    # A striped marshal's pennant at the outboard end of the beacon bar.
    m.rod((.476, .559, 1.01), (.476, .559, 1.258), .012, "Chrome", 5)
    rows = []
    for i in range(5):
        t = i/5
        x = .476+.033*k.sin(8*t)
        rows.append([(x, .559+.293*t, 1.12+.077*t),
                     (x, .559+.293*t+(.026 if i else 0), 1.258-.061*t)])
    m.strip(rows, ["RubySilk", k.WHITE, "RubySilk", k.WHITE])
    m.panel([rows[-1][0], (.494, .872, 1.197), rows[-1][1]], "RubySilk")
    k.lights(m, [(i*.096, .49, .944+.003*i*i) for i in range(-4, 5)], low)


def coachwork(body, m, low):
    k.bonnet(body, m, [(-.851, .659, 1.028, .19, .037), (-.783, .688, 1.117, .218, .055),
               (-.375, .704, 1.006, .236, .052), (-.326, .682, .848, .226, .044)], low, 1)
    m.block((0, -.597, .387), (.754, .462, .39), k.DARK)
    k.cars.grille(m, -.858, .678, .555, .19, k.METAL, 4 if low else 8)
    k.lamps(m, .407, -.873, .676, .092, low)
    m.glint((0, -.909, .693), .073, k.GOLD, points=5)
    for s in k.SIDES:
        # Folded truck wings sit above the full steering sweep.
        for y, x, r, _ in AXLES:
            fold = [(.357, .022), (.357, .081), (.719, .081), (.795, .051), (.795, .018)]
            if low:
                fold = [(.357, .081), (.795, .063), (.795, .018)]
            body.stack([[(s*t, y+v, h+2*r+h0) for t, h in fold]
                        for v, h0 in ((-.266, -.105), (-.166, 0), (.171, 0), (.277, -.119))], "Slot")
            if not low:
                k.crust(m, [(s*.79, y+v, 2*r+h) for v, h in
                            ((-.09, .036), (.028, .032), (.121, .031),
                             (.178, .025), (.252, -.053))])
                m.panel([(s*(x+u), y+.3-.18*v, r+v)
                         for u, v in ((-.14, .198), (.14, .198), (.12, -.157), (-.12, -.157))],
                        "Rubber", s < 0)
        m.block((s*.571, .155, .226), (.286, .533, .054), "DiamondPlate")
        body.box((s*.42, .751, .415), (.144, .639, .429), "Slot", 0, .035)
        if not low:
            m.panel([(s*.422+u, .761+v, .632) for u, v in c.rounded(.111, .506, .02)],
                    "DiamondPlate")
            m.tube([(s*.309, -.83, .775), (s*.311, -.77, .801), (s*.312, -.372, .829)],
                   .016, k.WHITE, n=4)
    if not low:
        k.holly(m, -.932, .65, .126)
    k.powertrain(m, HIP, OUTLET, low)
    k.tail(m, .357, 1.115, .468, "8", low)
    rescue_bar(m, low)
    start = len(m.verts)
    blade(m, low)
    k.deco.turned(m, start, (0, .034, 0), 0)


def make(name, low):
    c.define("BeaconAmber", "FF9106", .18, coat=.96, glow=.56)
    c.define("BeaconCore", "FFB817", .14, coat=1, glow=2.1)
    c.define("WorkLED", "E5F6FF", .13, coat=.6, glow=3.1)
    k.assemble(name, PAINT, AXLES, HIP, OUTLET, "8", .532, "Chrome",
               k.WHITE, "SeatLeather", coachwork, low)


def build():
    make(ASSET, False)
