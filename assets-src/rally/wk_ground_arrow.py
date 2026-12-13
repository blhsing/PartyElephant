"""Flush fork marker. Static, point down the branch along -Y."""
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh

ASSET = "wk_ground_arrow"
BUDGET = 600
MANIFEST = {
    "size": [8, .03, 6],
    "attach": "Road surface at branch mouth, centre laterally and aim -Y along cut.",
    "animated": {},
    "notes": "Tint ARROW base colour and emission together. Fixed ivory edge lights.",
}


def build():
    root = c.new_root(ASSET)
    c.define("ARROW", "C0EFFF", .22, coat=.8, glow=2.17)
    c.define("WkShadowRim", "73859F", .88, coat=0)
    c.define("WkShadow", "405675", .78, coat=0)
    c.define("WkRoadIce", "53B8EB", .28, glow=.64)
    m = Mesh()

    def chevron(y, margin, z):
        half = 4-margin
        leading = y+margin
        trailing = y+1.24-margin
        return [(-half, leading+.29*half, z), (0, leading, z),
                (half, leading+.29*half, z), (half, trailing+.29*half, z),
                (0, trailing, z), (-half, trailing+.29*half, z)]

    # Separate V-shaped feathered plates keep asphalt visible between markings.
    for row in range(3):
        y = -3+1.8*row
        m.stack([chevron(y, 0, 0), chevron(y, .068, .006)], "WkShadowRim")
        for margin, z, key in ((.07, .009, "WkShadow"), (.129, .012, "Midnight"),
                               (.184, .015, "WkRoadIce"), (.25, .019, "ARROW")):
            d.patch(m, chevron(y, margin, z), key)
        for s in (-1, 1):
            for i in range(9):
                x = .219+i*.395
                d.patch(m, [(s*(x+a), y+.29*(x+a)+b, .024)
                            for a, b in [(0, .846), (.247, .846), (.319, .974),
                                         (.072, .974)][::s]], "CaneRed" if i%2 else "Sparkle")
            # Low snow ridges catch the outer tips without raising the driving plane.
            for i in range(3):
                x = s*(3.913-.056*i)
                m.ball((x, y+1.377+.277*i, .017), (.087, .181, .013), "Powder", 6, 1)
    obj = m.emit("MouthChevrons", root)
    # Strip the fixed-trim prefix for the runtime colour slot.
    obj.data.materials["TRIM_ARROW"].name = "ARROW"
