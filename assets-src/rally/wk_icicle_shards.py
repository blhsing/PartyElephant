"""Shard_1..6 each start at the impact origin (0,0,0).
Translate radially up/out and tumble freely about local XYZ, then despawn.
"""
from math import cos, tau
import rally_common as c
import rally_deco_kit as d
from wkkit_hazards import Mesh

ASSET = "wk_icicle_shards"
BUDGET = 1500
MANIFEST = {
    "size": [1.805, .618, 1.646],
    "attach": "Road at frost impact, u93.5. Replace the falling spike.",
    "animated": {f"Shard_{i}": "Impact origin (0,0,0). Translate outward and up, free XYZ tumble."
                 for i in range(1, 7)},
    "notes": "Six separate clusters at 60 degree intervals, starting along +X."
}


def build():
    root = c.new_root(ASSET)
    for i in range(6):
        m = Mesh()
        for j, (x, y, w, h) in enumerate(((.307, 0, .183, .618), (.649, .164, .121, .323),
                                         (.563, -.184, .098, .224), (.827, -.073, .076, .132))):
            h *= .81+.19*cos(i*4.7+j)
            ring = [(x+a*w, y+b*w*.89, h*(.31+.11*a)) for a, b in c.circle(6, i)]
            d.jewel(m, (x-.29*w, y, 0), ring, (x+w*.92, y+w*.36, h),
                    ("WindHollow", "IceGlass", "Glacier", "WindCrust")[j], False)
            if not j:
                d.jewel(m, (x, y, .012), [(x+a*w*.65, y+b*w*.6, h*.32)
                        for a, b in c.circle(5)], (x+w*.77, y+w*.32, h*.82), "Frost", False)
        d.glint(m, (.632, -.127, .195), .069)
        d.turned(m, 0, (0, 0, 0), tau*i/6)
        m.emit(f"Shard_{i+1}", root)
