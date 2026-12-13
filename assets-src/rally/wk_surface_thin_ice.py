"""Translucent road film with branching stress fractures and trapped bubbles."""
from math import sin, cos
import rally_common as c
from wkkit_hazards import Mesh, film, ribbon

ASSET = "wk_surface_thin_ice"
BUDGET = 1800
MANIFEST = {
    "size": [8, .04, 8],
    "attach": "Centre of thin ice footprint. Scale in XY and rotate alternate patches.",
    "animated": {}, "notes": "Translucent ice with subsurface shadows and white fracture rims. Road is visible through intact sheet."
}


def crack(m, path, r, z):
    # Parallax shadow at the underside, offset from the surface fracture.
    ribbon(m, [(x-.68*r, y+.45*r) for x, y in path],
           [1.44*r*(1-.9*i/(len(path)-1)) for i in range(len(path))], .006+(z-.027), "WKDepth")
    for offset, w, color in ((0, 1, "WKFracture"), (.002, .512, "Frost")):
        ribbon(m, [(x+(.27*r if offset else 0), y) for x, y in path],
               [r*w*(1-.95*i/(len(path)-1)) for i in range(len(path))], z+offset, color)


def build():
    m = Mesh()
    film(m, 1.22, "WKFloe", .024, .059)
    hub = (-.402, .16)
    for i, (u, v) in enumerate(c.circle(9, .13)):
        def xy(r, a):
            return (hub[0]+u*r-v*a, hub[1]+v*r+u*a)
        path = [hub, xy(.48, .131), xy(.91, -.072), xy(1.39, .225),
                xy(1.912, -.132), xy(2.466, .06), xy(3.139+.24*sin(i*3.5), -.242)]
        crack(m, path, .124, .032)
        crack(m, [path[2], xy(1.104, -.347), xy(1.472, -.335), xy(1.92, -.674)], .067, .029)
        crack(m, [path[4], xy(2.091, -.451), xy(2.63, -.872)], .048, .028)
        crack(m, [path[3], xy(1.136, .477), xy(1.37, .981)], .041, .027)
        for j in range(4):
            x, y = xy(2.04+.147*j, .524+.19*cos(j*3.91+i))
            m.bead((x, y, .028), .047+.043*sin(i+j)**2, "Frost", 8, depth=.012)
    m.glint((*hub, .032), .367, "WKBlue", 'Z', 6, .021)
    m.emit("FaultLines", c.new_root(ASSET))
