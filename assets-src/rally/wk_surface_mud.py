"""Molasses mill ruts. Static, road-aligned. Highest clods Z=.04."""
from math import sin, cos
import rally_common as c
import rally_deco_kit as d
from wkkit_hazards import Mesh, film, puddle, ribbon, scatter, sheen

ASSET = "wk_surface_mud"
BUDGET = 2400
MANIFEST = {
    "size": [8, .04, 8],
    "attach": "Road centre of mill mud zone. Scale XY to wet patch, stretch along -Y.",
    "animated": {}, "notes": "Twin tyre ruts and wet clay clods. Alternate instances by 180 degrees."
}


def build():
    m = Mesh()
    film(m, 2.47, ["WKPuddle", "WKClay", "WKMire"])
    for i, (x, y, w, h) in enumerate(((.21, -.77, 1, 1.18), (-2, .48, .74, 1.23),
                                      (1.789, .673, .759, 1.227), (-.23, 1.69, .736, .41))):
        pts = puddle(m, x, y, w, h, i, ["WKSilt", "WKPuddle"], .024, 24)
        sheen(m, pts, x, y, 6, 9, .701, .025, "Tan", .061)
        sheen(m, pts, x, y, 19, 5, .661, .025, "WKSilt", .042)
    for s in (-1, 1):
        path = [(s*1.212+.27*sin(i*.201), -2.44+i*.205) for i in range(25)]
        # Raised clay shoulders roll into a low, wet channel.
        for side in (-1, 1):
            for a, b, za, zb, mat in ((.403, .312, .021, .04, "WKClay"),
                                      (.312, .217, .04, .027, "WKSilt"),
                                      (.217, 0, .027, .026, "WKPuddle")):
                rows = []
                for j, (x, y) in enumerate(path):
                    k = (.127+.873*sin(j*c.PI/24)**.5)*(.97+.03*cos(j*2.9))
                    rows.append([(x+side*k*w, y, z) for w, z in ((a, za), (b, zb))])
                d.strip(m, rows if side < 0 else rows[::-1], mat)
        for i, (x, y) in enumerate(path[2:-2:2]):
            ribbon(m, [(x-.176, y-.09), (x, y+.05), (x+.176, y-.09)],
                   [.034, .061, .034], .031, "WKMire")
    scatter(m, 21, ("WKClay", "WKSilt", "WKMire"), .182, .34)
    m.emit("WheelRuts", c.new_root(ASSET))
