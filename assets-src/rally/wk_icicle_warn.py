"""Stationary underside warning at the ceiling. Switch the whole GLB on for warn."""
from math import sin
import rally_common as c
from wkkit_hazards import Mesh, ribbon, ice_teeth, powder

ASSET = "wk_icicle_warn"
BUDGET = 1720
MANIFEST = {
    "size": [3.6, .64, 3.6],
    "attach": "Same ceiling origin as wk_icicle, underside facing -Z.",
    "animated": {},
    "notes": "Show for 1.3 s before frost drops. Fractures extend over the 1.8 m warning radius."
}


def build():
    m = Mesh()
    m.profile((0, 0, 0), [(0, 1.77), (-.04, 1.8), (-.092, 1.73), (-.11, 1.59)],
              ["Silver", "WKIceMilk", "WKDepth"], 32)
    m.ring((0, 0, -.119), 1.664, .034, "WKBlue", 'Z', 32, 4)
    m.profile((0, 0, -.11), [(0, .84), (-.05, .85), (-.125, .77), (-.13, .68)],
              ["Silver", "WKBlue", "WKBlue"], 24)
    m.ball((0, 0, -.237), (.669, .669, .21), "WKClearIce", 16, 5)
    m.ball((0, 0, -.239), (.486, .486, .157), "WKBlue", 12, 3)
    ice_teeth(m, .59, -.21, 5, .43, glow=True)
    powder(m, (0, 0, -.216), (.722, .722, .177), 1, 12, 4)
    # Follow alternating faults around the blue warning lens. Reverse strip
    # order so normals point down towards the driver.
    for i, (u, v) in enumerate(c.circle(12)):
        def xy(r, t):
            return (u*r-v*t, v*r+u*t)
        path = [xy(.8, 0), xy(1.034, .078), xy(1.165, -.055),
                xy(1.36+.062*sin(i*4), .124), xy(1.61, -.076)]
        for p, widths in ((path, [.072, .057, .043, .031, .006]),
                          ([path[2], xy(1.23, -.243), xy(1.49, -.294)], [.031, .024, .005])):
            ribbon(m, p[::-1], [-w for w in widths[::-1]], -.12, "WKBlue" if i % 2 else "Sparkle")
        m.bead((*xy(1.68, .08), -.113), .075, "BulbBlue" if i % 2 else "Sparkle")
        m.bead((*xy(.849, .179), -.155), .052, "Chrome")
    m.emit("FracturedLens", c.new_root(ASSET))
