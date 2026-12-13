"""Granular meltwater and swept banks. Static, road contact Z=0."""
from math import cos, sin
import rally_common as c
from wkkit_hazards import Mesh, film, puddle, sheen

ASSET = "wk_surface_slush"
BUDGET = 2800
MANIFEST = {
    "size": [8, .04, 8],
    "attach": "Floe Hop and Oven Express slush patches, scale XY to zone.",
    "animated": {}, "notes": "Dirty snow beads and thaw-water streaks run along the lane."
}


def build():
    m = Mesh()
    film(m, 4.23, ["WKThaw", "Powder", "WKSleet"], .016)
    for i, (x, y, w, h) in enumerate(((-1.37, .251, .587, 2.251), (1.09, -.22, .69, 2.35),
                                      (-2.49, -.171, .297, 1.28), (2.222, .852, .329, .816),
                                      (-.278, -.634, .311, 1.764), (.069, 1.784, .289, .752))):
        pts = puddle(m, x, y, w, h, i, ["Powder", "WKThaw"], .022, 17)
        sheen(m, pts, x, y, 8, 9, .761, .024, "Frost", .049)
        sheen(m, pts, x, y, 21, 6, .641, .025, "WindCrust", .029)
    # Build torn slush rafts from overlapping wet clumps along both ruts.
    # The 4 cm height limit applies to the crests, including the grains.
    for j in range(12):
        x = (-2.13, -.52, 1.919, .458)[j % 4]+.17*cos(j*1.63)
        y = -1.932+1.932*(j//4)+.25*sin(j*2.52)
        # Three joined pillows in one skin. Let the wet edge roll into
        # the underlying film, with the icy beads seated on the shoulder.
        rows = []
        for h, w in ((.01, .75), (.014, .95), (.019, 1), (.026, .966),
                     (.032, .867), (.036, .699), (.039, .478), (.04, .21)):
            row = []
            for k, (u, v) in enumerate(c.circle(12)):
                lobe = cos(k*c.PI/2+j)
                r = w*(1+.159*w*lobe)
                drop = .004*(1-lobe)*w*w
                row.append((x+.416*u*r, y+.667*v*r, h-drop if w > .21 else h))
            rows.append(row)
        m.stack(rows, "Powder")
        for i in range(3):
            m.bead(rows[4][5+i], .041, "WKSnowCrystal", 5, depth=.007)
    m.emit("ThawWater", c.new_root(ASSET))
