"""Snowplow | cab-over municipal truck with a rolled V mouldboard."""
import math
import rally_common as c
import rally_cars_kit as k

ASSET = "car_snowplow"
BUDGET = 2500
PAINT = "FF5B00"
FRONT = (-.404, .659, .333, .29)
REAR = (.866, .67, .36, .302)
HIP = (.234, .744)
BLADE = [(-1.202, .095), (-1.122, .211), (-1.032, .377),
         (-.986, .549), (-1.015, .695), (-1.091, .786),
         (-1.06, .824), (-.912, .768), (-.873, .552),
         (-.917, .362), (-1.105, .095)]
BLADE_HALF = 1.011
VEE = .138


def mouldboard(m):
    def point(x, y, z):
        return (x, y-VEE*(1-abs(x)/BLADE_HALF), z)
    m.stack([[point(x, y, z) for y, z in BLADE]
             for x in (-BLADE_HALF, 0, BLADE_HALF)], "Silver")
    m.stack([[point(x, y, z) for y, z in ((-1.224, .044), (-1.19, .14),
                                          (-1.113, .14), (-1.117, .044))]
             for x in (-BLADE_HALF, 0, BLADE_HALF)], "Rubber")
    for s in k.SIDES:
        # Retroreflective herringbone follows the concave face of the blade.
        m.strip([[point(s*x, y-.007, z) for x in (0, 1.009)]
                 for y, z in BLADE[2:5]], "Tread", reverse=s < 0)
        for i in range(4):
            m.strip([[point(s*(.01+i*.222+d+j), y-.014, z) for j in (0, .119)]
                     for (y, z), d in zip(BLADE[2:5], (.169, .081, 0))],
                    "Gold", reverse=s < 0)
        # Hinge and telescoping lift ram stay behind the mouldboard.
        m.block((s*.385, -.815, .39), (.114, .364, .136), "Rotor")
        m.tube([(s*.418, -.709, .429), (s*.555, -.857, .586)], .069, "Gold", n=3)
        m.tube([(s*.526, -.821, .551), (s*.679, -.97, .726)], .038, "Chrome", n=3)
        m.profile((s*.672, -.948, .714), [(-.079, .059), (.079, .059)], "Steel", 4, 'X')
        m.tube([(s*.945, -1.04, .785), (s*.945, -1.04, 1.084)], .021, "Berry", n=3)
        m.ball((s*.945, -1.04, 1.101), (.045, .044, .053), "Amber", 6, 1)


def snowbank(m):
    # The powder curls over the cutting edge, below the hazard markings.
    rows = []
    for i in range(-5, 6):
        x = i*.1836
        y = -1.194-VEE*(1-abs(x)/BLADE_HALF)
        h = (.385, .307, .328, .216, .23, .118)[abs(i)]
        rows.append([(x, y+d, z) for d, z in ((-.042, .095), (-.064, .49*h+.056),
                                               (.036, h), (.179, h*.78))])
    m.stack(rows, "Powder")


def flag(m):
    m.tube([(0, .707, 1.78), (0, .707, 2.15)], .019, "Steel", n=3)
    # Diagonal candy bands converge to the point of a tapering pennant.
    lower, upper = (0, .707, 1.948), (0, .707, 2.15)
    for t, mat in ((.17, "Berry"), (.37, "Snow"), (.55, "Berry"), (.75, "Snow")):
        a = (0, .707+.418*t, 1.948+.092*t)
        b = (0, .707+.418*(t+.145), 2.15-.11*(t+.145))
        m.panel([lower, a, b, upper], mat)
        lower, upper = a, b
    m.panel([lower, (0, 1.125, 2.04), upper], "Berry")


def fenders(body, trim, axle):
    """Rolled steel wings sit proud of the chains, with a short trailing flap."""
    y, track, r, width = axle
    for s in k.SIDES:
        start = len(body.verts)
        for i in range(9):
            angle = math.radians(-73+i*19.5)
            for x, dr in ((.46, .036), (track+.39*width, .059), (track+.57*width, .017)):
                body.verts.append((s*x, y+(r+dr)*math.sin(angle), r+(r+dr)*math.cos(angle)))
            if i:
                for j in (0, 1):
                    a = start+3*(i-1)+j
                    f = (a, a+1, a+4, a+3)
                    body.faces.append(f if s > 0 else f[::-1])
                    body.colors.append("Slot")
                    body.smooth.append(True)
        trim.panel([(s*(track+x), y+r+.029+.13*(.045-h), r+h)
                    for x, h in ((-.139, .063), (.139, .063), (.127, -.134), (-.127, -.134))],
                   "Rubber", s < 0)


def build():
    k.paint(PAINT)
    root = c.new_root(ASSET)
    k.wheels(root, FRONT, REAR, "chain")
    k.cockpit(root, HIP, "Marine", "foreman", "Berry", "Hide")
    body, trim = k.Mesh(), k.Mesh()
    body.loft([(-.817, .865, 1.083, .333, .061), (-.758, .889, 1.263, .38, .073),
               (-.27, .919, 1.25, .382, .067), (-.181, .914, 1.133, .357, .046)], "Slot")
    body.box((0, .944, .895), (1.287, .692, .296), "Slot", 0, .078)
    body.box((0, .673, 1.25), (1.071, .199, .816), "Slot", 0, .057)
    k.sills(body, trim, [(-.217, .49, 1.068), (-.048, .503, 1.002),
                         (.51, .503, 1.002), (.623, .492, 1.1)], .39, "Chrome")
    trim.block((0, .247, .441), (.965, 2.009, .223), "Rotor")
    trim.block((0, .205, .638), (.945, 1.932, .248), "Steel")
    k.grille(trim, -.822, .88, .602, .305, bars=5)
    k.screen(trim, -.239, 1.059, 1.755, .52, .129)
    # Short roof with open sun hatch forward of the beacon rail.
    body.box((0, .507, 1.75), (1.179, .599, .116), "Slot", .049)
    trim.panel([(u, .564, 1.658+v) for u, v in c.rounded(.96, .102, 0)], "Cream")
    trim.block((0, .472, 1.842), (.946, .154, .076), "Chrome")
    trim.block((0, .195, 1.771), (1.038, .116, .133), "Rotor")
    for i in range(-2, 3):
        trim.panel([(.193*i+u, .133, 1.778+v)
                    for u, v in c.rounded(.163, .079, 0)], "Headglass")
    for s in k.SIDES:
        trim.tube([(s*.474, -.042, 1.732), (s*.492, .659, 1.732),
                   (s*.492, .697, .951)], .048, "Chrome")
        trim.profile((s*.342, .472, 1.882), [(0, .111), (.116, .105), (.135, .074)],
                     "Amber", 8)
        trim.block((s*.603, .22, .36), (.286, .488, .071), "Silver")
        trim.panel([(s*.655+u, .227+v, .402) for u, v in c.rounded(.169, .431, 0)], "Tread")
        trim.profile((s*.507, .859, 1.029), [(-.119, .083), (.214, .083),
                     (.25, .054), (.685, .054), (.685, .036)], "Steel", 6)
        trim.panel([(s*.506, .211+u, .542+v) for u, v in c.rounded(.556, .082, 0)],
                   "Cream", s < 0)
        trim.badge((s*.507, .214, .778), .163, "Tread", field="Gold")
    trim.badge((0, -.528, 1.098), .144, "Tread", 'Z', .063, "Gold")
    # A string of lights hangs from the visor rail.
    trim.tube([(-.468, -.073, 1.737), (0, -.149, 1.67), (.468, -.073, 1.737)],
              .032, "FirSilk", 'Z', 3)
    for i in range(-2, 3):
        trim.ball((i*.193, -.168+.031*abs(i), 1.662+.027*abs(i)),
                  (.038, .033, .038), "BulbRed" if i % 2 else "BulbGreen", 6, 1)
    for axle in (FRONT, REAR):
        fenders(body, trim, axle)
    mouldboard(trim)
    snowbank(trim)
    flag(trim)
    k.lamps(trim, (.462, -.818, .965), (.423, 1.295, .91), .115)
    k.plate(trim, 1.328, .852, "8")
    k.pipe(root, trim, 1.391, .562)
    k.finish(root, body, trim)
