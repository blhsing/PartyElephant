"""Powered railway crossing. Swing Arm about +Z to clear the road."""
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_rail_switch_barrier"
BUDGET = 1400
PIVOT = (0, 0, 1.19)
REACH = 6.0
STRIPES = 9
PAINT = ("SignalPaint", "Snow")
LAMPS = (1.135, 3.309, 5.714)


def gearbox(root):
    m = Mesh()
    m.box((0, 0, .121), (1.664, 1.503, .242), "Gunmetal", .058, .132)
    m.box((0, 0, .509), (1.186, 1.038, .611), "SignalPaint", .069)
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
    m.profile((0, 0, 0), [(.727, .47), (.782, .552), (.831, .552),
              (.847, .397), (1.03, .334)], ["Brass", "Brass", "Steel", "Steel"], 12)
    m.emit("Trim_Pedestal", root)


def signal(parent):
    m = Mesh()
    m.profile((0, 0, 0), [(.281, .386), (.373, .461), (.442, .458),
              (.512, .211)], ["Gunmetal", "Brass", "Brass"], 12)
    m.rod((0, 0, .439), (0, 0, 1.833), .107, "Steel", 8)
    for s in (-1, 1):
        for w, h, d, key in ((.908, .157, .058, "SignalPaint"), (.813, .086, .071, "Snow")):
            m.prism([(x*.819-s*z*.574, 1.18+s*x*.574+z*.819)
                     for x, z in c.rounded(2*w, 2*h, 0)], s*.061-d, s*.061+d, key)
        m.profile((s*.517, 0, 1.54), [(-.243, .105), (-.205, .162), (.149, .162)],
                  ["CrossingLens", "Gunmetal"], 8, 'Y')
    # Bronze warning bell on top of the moving signal.
    m.profile((0, 0, 0), [(1.713, .306), (1.781, .318), (1.857, .219),
              (2.012, .196), (2.103, .101)], "GoldMetal", 10)
    m.bead((0, 0, 2.105), .077, "Gunmetal")
    for x in LAMPS:
        m.profile((x, 0, 0), [(-.475, .146), (-.431, .224), (-.366, .283),
                  (.366, .283), (.431, .224), (.475, .146)],
                  ["CrossingLens", "Gunmetal", "Gunmetal", "Gunmetal", "CrossingLens"], 10, 'Y')
    m.emit("Trim_Hinge", parent)


def build():
    root = c.new_root(ASSET)
    c.define("SignalPaint", "C90021", rough=.28, metal=.29, coat=.9)
    c.define("CrossingLens", "FF0014", rough=.115, coat=1, glow=3.7)
    gearbox(root)
    m = Mesh()
    rows = []
    for i in range(STRIPES+1):
        x = -.566+(REACH+.566)*i/STRIPES
        rows.append([(x+(.675*z if 0 < i < STRIPES else 0), y, z)
                     for y, z in c.rounded(.574, .675, .058)])
    m.stack(rows, [PAINT[i % 2] for i in range(STRIPES)])
    m.box((-1.013, 0, .079), (1.167, .816, .797), "Gunmetal", .072)
    for s in (-1, 1):
        for x in (-1.384, -1.092, -.8):
            m.prism([(x+u, .079+z) for u, z in ((-.094, -.296), (.062, -.296),
                    (.241, 0), (.062, .296), (-.094, .296), (.081, 0))],
                    s*.396, s*.427, "Gold")
        m.box((2.974, 0, s*.337), (6.037, .362, .055), "Silver", 0, .024)
        m.profile((0, s*.26, 0), [(s*d, r) for d, r in
                  ((0, .318), (.095, .313), (.147, .184), (.189, .127))],
                  ["Gunmetal", "Steel", "Brass"], 10, 'Y')
        for x in (.585, 2.29, 4.52, 5.145):
            m.bead((x, s*.289, .191), .048, "Steel")
    pivot = m.emit("Arm", root, pos=PIVOT)
    signal(pivot)
