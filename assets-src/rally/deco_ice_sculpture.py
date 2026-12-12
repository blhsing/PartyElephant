"""Festival carving. A swan lifting its wings above a backlit ice plinth."""
from math import hypot
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_ice_sculpture"
BUDGET = 1500
NECK = ((.32, .775, .283), (.59, .887, .218), (.744, 1.041, .156),
        (.772, 1.24, .123), (.692, 1.418, .106), (.548, 1.585, .098),
        (.509, 1.764, .104), (.546, 1.905, .116), (.677, 2.02, .134),
        (.813, 2.037, .157), (.947, 1.991, .142), (1.04, 1.908, .092))
c.define("IceLantern", "5FE8FF", rough=.14, coat=.76, glow=2.36)
c.define("FrostCut", "A3EAFF", rough=.22, coat=.94, alpha=.77)


def build():
    root = c.new_root(ASSET)
    m = c.Mesh()
    m.profile((0, 0, 0), [(0, .858), (.058, .936), (.091, .943), (.118, .931),
              (.261, .927), (.285, .937), (.317, .769)],
              ["CastIron", "CastIron", "Silver", "IceLantern", "Silver", "CastIron"], 16)
    m.profile((0, 0, 0), [(.302, .72), (.338, .734), (.415, .62)], "IceLantern", 12)
    m.stack([[(u*r, v*r, z) for u, v in c.circle(12)]
             for z, r in ((.306, .809), (.432, .852), (.531, .656))],
            "IceGlass", smooth=False)
    m.emit("LitGranitePlinth", root)

    bird = c.Mesh()
    bird.stack([[(x, u*w, z+v*h) for u, v in c.circle(9)] for x, z, w, h in
               ((-1.132, 1.115, .034, .042), (-.815, .944, .234, .142),
                (-.54, .794, .418, .301), (-.134, .764, .488, .391),
                (.251, .765, .42, .348), (.519, .823, .296, .279),
                (.69, .917, .124, .142))], "IceGlass", smooth=False)
    rows = []
    for i, (x, z, w) in enumerate(NECK):
        x1, z1, _ = NECK[max(0, i-1)]
        x2, z2, _ = NECK[min(len(NECK)-1, i+1)]
        dx, dz = x2-x1, z2-z1
        k = w/hypot(dx, dz)
        rows.append([(x+u*dz*k, v*w, z-u*dx*k) for u, v in c.circle(9)])
    bird.stack(rows, "FrostCut")
    bird.stack([[(x, u*w, z+v*h) for u, v in c.circle(6)] for x, z, w, h in
                ((.974, 1.909, .089, .078), (1.116, 1.822, .071, .043),
                 (1.234, 1.73, .031, .02))], "Glacier", smooth=False)
    for s in (-1, 1):
        d.bead(bird, (.955, s*.125, 2.003), .029, "Midnight")
        for i in range(6):
            # Each feather is an individual chisel cut, splayed into a raised fan.
            x, y, z = -.138-.088*i, s*(.314+.044*i), 1.087-.041*i
            d.jewel(bird, (.381-.086*i, s*.26, .812-.053*i),
                    [(x+.175*a, y+.112*b, z+.107*a) for a, b in c.circle(5)],
                    (-.497-.132*i, s*(.651+.038*i), 1.773-.126*i),
                    "IceGlass" if i % 2 else "FrostCut", False)
        for x, y, z in ((-.497, .651, 1.773), (-1.017, .805, 1.27), (.515, .125, 1.74)):
            d.glint(bird, (x, s*y, z), .081)
    d.turned(bird, 0, (0, 0, 0), .247)
    bird.emit("CutCrystalSwan", root)
