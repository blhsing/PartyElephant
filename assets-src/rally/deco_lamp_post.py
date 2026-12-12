"""Snow-capped Victorian gaslight with paired scroll brackets."""
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_lamp_post"
BUDGET = 1500
SHOE = 3.14
IRON = "CastIron"
c.define("GaslightGlass", "FFCF70", rough=.08, coat=1, glow=2.9, alpha=.33)


def build():
    root = c.new_root(ASSET)
    m = c.Mesh()
    m.profile((0, 0, 0), [(0, .29), (.055, .31), (.107, .31), (.15, .255),
              (.19, .24), (.225, .25), (.27, .20), (.57, .16), (.66, .19),
              (.72, .16), (.79, .115), (.88, .107), (2.86, .076), (2.92, .14),
              (2.97, .145), (3.02, .125), (SHOE, .21)], IRON, 12)
    for z, r in ((.19, .255), (.69, .19), (.86, .115), (2.52, .097), (2.95, .15)):
        m.profile((0, 0, z), [(-.02, r), (.012, r+.005), (.027, r-.007)], "Brass", 9)
    for u, v in c.circle(10):
        m.stack([[(u*r+.015*a, v*r+.015*b, h) for a, b in c.circle(4)]
                 for h, r in ((.87, .104), (2.515, .08))], IRON)
    for s in (-1, 1):
        d.tube(m, [(s*x, 0, z) for x, z in
               ((.048, 2.38), (.24, 2.42), (.41, 2.57), (.48, 2.72), (.56, 2.83),
                (.69, 2.85), (.78, 2.76), (.77, 2.655), (.68, 2.61), (.63, 2.68))],
               .035, IRON, 6)
        d.bead(m, (s*.63, 0, 2.68), .055, "Brass")
        d.cane(m, (s*.535, -.065, 2.16), .033, .72, 0 if s > 0 else c.PI)
    d.tube(m, [(-.62, 0, 2.80), (.62, 0, 2.80)], .036, "Brass", 6)
    m.emit("FlutedStandard", root)
    top = c.Mesh()
    d.lantern(top, (0, 0, SHOE), 1.06, "GaslightGlass")
    d.wreath(top, (0, -.17, 2.34), .422, 16)
    top.emit("CoachLight", root)
