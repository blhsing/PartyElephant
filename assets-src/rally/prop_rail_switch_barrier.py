"""Powered railway crossing. Swing Arm about +Z to clear the road."""
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_rail_switch_barrier"
BUDGET = 1400
PIVOT = (0, 0, 1.19)
REACH = 6.0
STRIPES = 9
PAINT = ("SignalPaint", "Snow")
LAMPS = (1.135, 3.309, 5.601)


def gearbox(root):
    m = Mesh()
    m.box((0, 0, .121), (1.664, 1.503, .242), "Gunmetal", .058, .132)
    m.box((0, 0, .468), (1.186, 1.038, .529), "SignalPaint", .069)
    m.box((0, -.526, .506), (.996, .092, .476), "Gunmetal", 0, .077)
    # Meshed reduction gears recessed into the service plate.
    for x, z, r, teeth in ((-.151, .498, .217, 9), (.182, .527, .145, 6)):
        gear = [(x+u*r*k, z+v*r*k) for i, (u, v) in enumerate(c.circle(teeth*4))
                for k in [1 if i % 4 in (1, 2) else .789]]
        m.prism(gear, -.614, -.533, "Brass", 'Y')
        m.rod((x, -.662, z), (x, -.609, z), .055, "Chrome")
    for s in (-1, 1):
        for t in (-1, 1):
            m.rod((s*.689, t*.616, .201), (s*.689, t*.616, .307), .091, "Silver")
            m.bead((s*.438, -.576, .508+t*.162), .042, "Brass")
    m.profile((0, 0, 0), [(.683, .47), (.711, .552), (.746, .552),
              (.755, .397), (1.03, .334)], ["Brass", "Brass", "Steel", "Steel"], 12)
    m.emit("Trim_Pedestal", root)


def lamps(m, x, z, depth, radius, sides):
    """Paired convex red lenses in a through-mounted black bezel."""
    lens = [(depth, radius), (depth+.064, .88*radius), (depth+.107, .62*radius)]
    profile = [(-d, r) for d, r in reversed(lens)]+lens
    m.profile((x, 0, z), profile,
              ["CrossingLens", "Gunmetal", "Gunmetal", "Gunmetal", "CrossingLens"], sides, 'Y')


def signal(root, arm):
    m = Mesh()
    m.profile((0, 0, 0), [(.387, .386), (.465, .461), (.531, .458),
              (.591, .211)], ["Gunmetal", "Brass", "Brass"], 10)
    for x in LAMPS:
        tip = x == LAMPS[-1]
        lamps(m, x, 0, .422, .433 if tip else .296, 12 if tip else 8)
    m.emit("Trim_Hinge", arm)

    # The fixed signals face traffic even while the boom turns underneath.
    m = Mesh()
    m.rod((0, 0, .526), (0, 0, 2.214), .107, "Steel", 8)
    m.rod((-.623, 0, .941), (.623, 0, .941), .098, "Brass", 8)
    for s in (-1, 1):
        lamps(m, s*.583, .941, .206, .355, 10)
        for w, h, d, key in ((.908, .157, .058, "SignalPaint"), (.813, .086, .071, "Snow")):
            m.prism([(x*.819-s*z*.574, 1.704+s*x*.574+z*.819)
                     for x, z in c.rounded(2*w, 2*h, 0)], s*.061-d, s*.061+d, key)
    m.profile((0, 0, 0), [(2.163, .306), (2.231, .318), (2.307, .219),
              (2.462, .196), (2.553, .101)], "GoldMetal", 10)
    m.bead((0, 0, 2.555), .077, "Gunmetal")
    m.emit("Trim_PostLights", root, pos=PIVOT)


def build():
    root = c.new_root(ASSET)
    c.define("SignalPaint", "C90021", rough=.28, metal=.29, coat=.9)
    c.define("CrossingLens", "F00009", rough=.245, coat=.34, glow=3.2)
    gearbox(root)
    m = Mesh()
    rows = []
    for i in range(STRIPES+1):
        x = -.566+(REACH+.566)*i/STRIPES
        rows.append([(x+(.675*z if 0 < i < STRIPES else 0), y, z)
                     for y, z in c.rounded(.746, .878, .075)])
    m.stack(rows, [PAINT[i % 2] for i in range(STRIPES)])
    m.box((-1.013, 0, .079), (1.167, .816, .797), "Gunmetal", .072)
    for s in (-1, 1):
        for x in (-1.384, -1.092, -.8):
            m.prism([(x+u, .079+z) for u, z in ((-.094, -.296), (.062, -.296),
                    (.241, 0), (.062, .296), (-.094, .296), (.081, 0))],
                    s*.396, s*.427, "Gold")
        m.box((2.974, 0, s*.439), (6.037, .421, .055), "Silver", 0, .024)
        m.profile((0, s*.356, 0), [(s*d, r) for d, r in
                  ((0, .318), (.095, .313), (.147, .184), (.189, .127))],
                  ["Gunmetal", "Steel", "Brass"], 8, 'Y')
        for x in (.585, 2.29, 4.52, 5.145):
            m.bead((x, s*.374, .254), .048, "Steel")
    pivot = m.emit("Arm", root, pos=PIVOT)
    signal(root, pivot)
