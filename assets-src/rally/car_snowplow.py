"""Snowplow | cab-over municipal truck with a rolled V mouldboard."""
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
        m.tube([(s*.418, -.709, .429), (s*.555, -.857, .586)], .069, "Gold", n=4)
        m.tube([(s*.526, -.821, .551), (s*.679, -.97, .726)], .038, "Chrome", n=4)
        m.profile((s*.672, -.948, .714), [(-.079, .059), (.079, .059)], "Steel", 4, 'X')
        m.tube([(s*.945, -1.04, .785), (s*.945, -1.04, 1.084)], .021, "Berry")
        m.ball((s*.945, -1.04, 1.101), (.045, .044, .053), "Amber", 6, 1)


def snowbank(m):
    # The powder curls over the cutting edge, below the hazard markings.
    rows = []
    for i in range(-6, 7):
        x = i*.153
        y = -1.194-VEE*(1-abs(x)/BLADE_HALF)
        h = (.385, .307, .328, .227, .258, .178, .118)[abs(i)]
        rows.append([(x, y+d, z) for d, z in ((-.042, .095), (-.064, .49*h+.056),
                                               (.036, h), (.179, h*.78))])
    m.stack(rows, "Powder")


def flag(m):
    m.tube([(0, .707, 1.78), (0, .707, 2.15)], .019, "Steel")
    # Three red and white stripes on a single trailing pennant.
    for i, mat in enumerate(("Berry", "Snow", "Berry")):
        m.strip([[(0, y, z+(i-1.5+j)*w) for j in (0, 1)]
                 for y, z, w in ((.707, 2.053, .057), (.854, 2.073, .054),
                                 (1.066, 2.042, .042))], mat)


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
    trim.block((0, .647, 1.658), (.96, .161, .102), "Cream")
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
        trim.block((s*.442, -.469, .732), (.298, .628, .052), "Cream")
        trim.block((s*.432, .942, .76), (.314, .64, .052), "Cream")
        for y, z in ((-.006, .493), (1.235, .548)):
            trim.block((s*.664, y, z), (.313, .043, .514), "Rubber")
        trim.profile((s*.507, .859, 1.029), [(-.119, .083), (.214, .083),
                     (.25, .054), (.685, .054), (.685, .036), (.582, .036)], "Steel", 6)
        trim.panel([(s*.506, .211+u, .542+v) for u, v in c.rounded(.556, .082, 0)],
                   "Cream", s < 0)
        trim.badge((s*.507, .214, .778), .163, "Tread", field="Gold")
    trim.badge((0, -.528, 1.098), .144, "Tread", 'Z', .063, "Gold")
    # A string of lights hangs from the visor rail.
    trim.tube([(-.468, -.073, 1.737), (0, -.149, 1.67), (.468, -.073, 1.737)],
              .032, "FirSilk", 'Z')
    for i in range(-2, 3):
        trim.ball((i*.193, -.168+.031*abs(i), 1.662+.027*abs(i)),
                  (.038, .033, .038), "BulbRed" if i % 2 else "BulbGreen", 6, 1)
    mouldboard(trim)
    snowbank(trim)
    flag(trim)
    k.lamps(trim, (.462, -.818, .965), (.423, 1.295, .91), .115)
    k.plate(trim, 1.328, .852, "8")
    k.pipe(root, trim, 1.391, .562)
    k.finish(root, body, trim)
