"""Packed powder with a narrow parcel tie. Move the whole root at ball centre."""
from math import sin, cos
import rally_common as c
import rally_deco_kit as d
from wkkit_hazards import Mesh

ASSET = "wk_snowball"
BUDGET = 1900
MANIFEST = {
    "size": [1.2, 1.2, 1.25],
    "attach": "Projectile centre, not contact point. Scale uniformly by 0.65/0.60 for volley.",
    "animated": {},
    "notes": "Packed diameter 1.2 m plus 5 cm bow. Translate and roll the root as a unit."
}


def build():
    m = Mesh()
    m.ball((0, 0, 0), (.596,)*3, "Powder", 24, 15)
    # Stagger the pressed clumps on a golden-angle spiral.
    for i in range(49):
        v = .965-1.93*i/48
        a = i*2.399963
        h = (1-v*v)**.5
        u, w = cos(a)*h, sin(a)*h
        if abs(u) < .18:
            continue
        r = .055+.037*(1+sin(4.71*i))
        p = tuple(t*(.605-r) for t in (u, w, v))
        m.ball(p, (r,)*3, "Powder", 7, 3)
        if i % 3 == 0:
            m.glint((u*.598, w*.598, v*.598), .046+.018*cos(i), "WKSnowCrystal",
                    "XYZ"[max(range(3), key=lambda j: abs(p[j]))])
    m.profile((0, 0, 0), [(-.048, .58), (-.047, .595), (-.034, .6), (.034, .6),
              (.047, .595), (.048, .58)], ["GiltSilk", "GiltSilk", "RubySilk",
              "GiltSilk", "GiltSilk", "RubySilk"], 24, 'X', True)
    d.bow(m, (0, -.584, .033), .166)
    m.bead((0, -.611, .042), .04, "GoldMetal")
    m.emit("PackedSnow", c.new_root(ASSET))
