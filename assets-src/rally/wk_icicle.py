"""Drop the entire root from the ceiling. Attachment at zero, tip at Z -3.2."""
from math import sin, cos
import rally_common as c
from wkkit_hazards import Mesh, powder, ice_teeth

ASSET = "wk_icicle"
BUDGET = 1780
MANIFEST = {
    "size": [1.4, 3.2, 1.4],
    "attach": "Top at flue ceiling u93.5, lat -0.58. Drop along -Z until tip hits road.",
    "animated": {},
    "notes": "Pair with fixed wk_icicle_warn at the same ceiling origin. Swap for shards at impact."
}


def build():
    m = Mesh()
    # Close the crown well above the first ice ring. Lower melt bands
    # taper continuously, with a slight wandering axis inside the glass.
    for core in (False, True):
        rows = []
        for i, (depth, r) in enumerate((
                (.24, .451), (.385, .513), (.615, .476), (.74, .444),
                (.86, .45), (1.02, .389), (1.29, .332), (1.53, .285),
                (1.63, .29), (1.804, .253), (2.25, .168), (2.74, .091),
                (3.03, .038), (3.2, .009))):
            x = .046*sin(3.61*depth)
            y = .027*cos(4.3*depth)
            ring = []
            for j, (u, v) in enumerate(c.circle(16 if core else 24)):
                w = r*(.8 if core else 1)*(.978+.022*cos(j*1.56+i*.37))
                ring.append((x+w*u, y+w*v, -depth*(.984 if core else 1)))
            rows.append(ring)
        m.stack(rows, "WKIceMilk" if core else "WKClearIce")
    ice_teeth(m, .554, -.289, 7, 1.365)
    powder(m, (0, 0, -.27), (.7, .7, .27), .38, 32, 5)
    for z, r in ((-.97, .405), (-1.506, .293), (-2.42, .138)):
        for s in (-1, 1):
            m.glint((.046*sin(-3.61*z), .027*cos(z*4.3)+s*r, z), .066+.047*r, "Sparkle")
    # Account for the irregular cornice while keeping the exact ceiling fit.
    spans = list(zip(*m.verts))
    top = max(spans[2])
    def fit(v, bounds):
        return v*.7/(max(bounds) if v >= 0 else -min(bounds))
    width, depth = [(min(a), max(a)) for a in spans[:2]]
    m.verts = [(fit(x, width), fit(y, depth), (z-top)*3.2/(3.2+top))
               for x, y, z in m.verts]
    m.emit("FrostSpike", c.new_root(ASSET))
