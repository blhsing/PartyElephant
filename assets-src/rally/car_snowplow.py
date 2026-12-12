"""Snowplow | cab-over municipal truck with a rolled V mouldboard."""
import rally_common as c
import rally_cars_kit as k

ASSET = "car_snowplow"
BUDGET = 2500
PAINT = "FF660B"
FRONT = (-.404, .659, .333, .29)
REAR = (.866, .67, .36, .302)
HIP = (.234, .744)
BLADE = [(-1.202, .095), (-1.122, .211), (-1.032, .377),
         (-.986, .549), (-1.015, .695), (-1.091, .786),
         (-1.06, .824), (-.966, .747), (-.92, .552),
         (-.975, .362), (-1.14, .095)]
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
        m.block((s*.282, -.865, .454), (.105, .504, .118), "Steel")
        m.tube([(s*.945, -1.04, .785), (s*.945, -1.04, 1.084)], .021, "Berry")
        m.ball((s*.945, -1.04, 1.101), (.045, .044, .053), "Amber", 6, 2)


def build():
    k.paint(PAINT)
    root = c.new_root(ASSET)
    k.wheels(root, FRONT, REAR, "chain")
    k.cockpit(root, HIP, "Marine", "Sky", "Berry", "Hide")
    body, trim = k.Mesh(), k.Mesh()
    body.loft([(-.817, .865, 1.083, .333, .061), (-.758, .889, 1.263, .38, .073),
               (-.27, .919, 1.25, .382, .067), (-.181, .914, 1.133, .357, .046)], "Slot")
    body.box((0, .944, .895), (1.287, .692, .296), "Slot", .059)
    body.box((0, .673, 1.169), (1.071, .199, .654), "Slot", .057)
    k.sills(body, trim, [(-.217, .49, 1.068), (-.048, .503, 1.002),
                         (.51, .503, 1.002), (.623, .492, 1.1)], .39, "Chrome")
    trim.block((0, .247, .441), (.965, 2.009, .223), "Rotor")
    trim.block((0, .205, .638), (.945, 1.932, .248), "Steel")
    k.grille(trim, -.822, .88, .602, .305, bars=5)
    k.screen(trim, -.239, 1.059, 1.593, .52, .129)
    # Short roof with open sun hatch forward of the beacon rail.
    body.box((0, .507, 1.588), (1.179, .599, .116), "Slot", .049)
    trim.block((0, .647, 1.496), (.96, .161, .102), "Cream")
    trim.block((0, .472, 1.68), (.946, .154, .076), "Chrome")
    for s in k.SIDES:
        trim.tube([(s*.474, -.042, 1.57), (s*.492, .659, 1.57),
                   (s*.492, .697, .951)], .048, "Chrome")
        trim.profile((s*.342, .472, 1.72), [(0, .111), (.116, .105), (.135, .074)],
                     "Amber", 8)
        trim.block((s*.603, .22, .36), (.286, .488, .071), "Silver")
        trim.block((s*.655, .227, .39), (.169, .431, .022), "Tread")
        trim.block((s*.442, -.469, .732), (.298, .628, .052), "Cream")
        trim.block((s*.432, .942, .76), (.314, .64, .052), "Cream")
        for y, z in ((-.006, .493), (1.235, .548)):
            trim.block((s*.664, y, z), (.313, .043, .514), "Rubber")
        trim.profile((s*.507, .859, 1.029), [(-.119, .083), (.214, .083),
                     (.25, .054), (.521, .054), (.521, .036), (.416, .036)], "Steel", 8)
        trim.block((s*.505, .211, .542), (.015, .556, .082), "Cream")
        trim.badge((s*.507, .214, .778), .163, "Tread", field="Gold")
    trim.badge((0, -.528, 1.098), .144, "Tread", 'Z', .063, "Gold")
    # A string of lights hangs from the visor rail.
    trim.tube([(-.468, -.073, 1.575), (0, -.149, 1.508), (.468, -.073, 1.575)],
              .032, "FirSilk", 'Z')
    for i in range(-2, 3):
        trim.ball((i*.193, -.168+.031*abs(i), 1.5+.027*abs(i)),
                  (.038, .033, .038), "BulbRed" if i % 2 else "BulbGreen", 6, 1)
    mouldboard(trim)
    k.lamps(trim, (.462, -.818, .965), (.423, 1.295, .91), .115)
    k.pipe(root, trim, 1.351, .577)
    k.finish(root, body, trim)
