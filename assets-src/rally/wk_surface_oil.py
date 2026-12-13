"""Wet black oil. Nested spectral bands share the same curved meniscus."""
from math import sin, cos, pi
import rally_common as c
from wkkit_hazards import Mesh, film, ripple

ASSET = "wk_surface_oil"
BUDGET = 2900
MANIFEST = {
    "size": [8, .04, 8],
    "attach": "Gingerbread Quays oil u106..107.2, scale XY to road zone.",
    "animated": {}, "notes": "Black glossy pools with flowing interference bands."
}

# Darken both ends of the spectrum into the carrier oil. Each interval
# shares edge positions and smooth normals with the next interval.
SPECTRUM = ("102043", "214889", "437BC3", "6862AF", "974EAC", "BB549B",
            "D9708B", "E4A577", "EEC774", "9C7450", "4B343D", "221C34")
for index, rgb in enumerate(SPECTRUM):
    c.define(f"WKInterference{index}", rgb, .084, .62, 1)


def pool(m, x, y, rx, ry, seed, n):
    rim = ripple(x, y, rx, ry, seed, n, .043)
    rows = []
    # Bunch the colours on one shoulder and let them fan out across the
    # other. Bellied cross section lifts the film out of the black puddle.
    for i in range(13):
        f = i/12
        row = []
        for j, (u, v) in enumerate(rim):
            a = 2*pi*j/n
            k = .96-.438*f+f*(.128*sin(a+seed)+.053*cos(2*a))
            row.append((x+(u-x)*k, y+(v-y)*k, .022+.018*sin(f*pi)**2))
        rows.append(row)
    rows += [[(x+(u-x)*.24, y+(v-y)*.24, .019) for u, v in rim],
             [(u, v, .012) for u, v in rim]]
    m.stack(rows, [f"WKInterference{i}" for i in range(12)]+["WKPetrol"]*3, loop=True)


def build():
    m = Mesh()
    film(m, .92, "WKPetrol", .017)
    pool(m, -1.18, -.52, 1.902, 2.096, .13, 38)
    pool(m, 1.436, 1.364, 1.221, 1.437, 1.7, 27)
    pool(m, 1.588, -1.437, 1.076, .927, 3.6, 22)
    m.emit("InterferencePools", c.new_root(ASSET))
