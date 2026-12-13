"""White bakery piping with rolled vanilla ridges and sugar jimmies."""
from math import sin, cos
import rally_common as c
import rally_deco_kit as d
from wkkit_hazards import Mesh, film

ASSET = "wk_surface_icing"
BUDGET = 3000
MANIFEST = {
    "size": [8, .04, 8],
    "attach": "Mirrorbell Lake icing u76.5 and u78.6. Fit XY to the road zone.",
    "animated": {}, "notes": "Piped glaze and individually modelled sprinkles. Road contact Z=0."
}


def build():
    m = Mesh()
    film(m, 3.778, ["WKCrease", "Icing", "WKFondant"], .013)
    for x, y, r, angle in ((-.713, -.376, 2.171, -.79), (1.718, 1.135, 1.263, 2.544),
                           (1.796, -1.31, .905, -.03), (-1.264, 2.071, .849, .838)):
        path = []
        steps = 36
        for i in range(steps+1):
            t = 11.424*i/steps+angle
            w = r*(.097+.903*i/steps)
            path.append((x+w*cos(t), y+w*sin(t)))
        # A single fluted nozzle trail, with pale rolled shoulders and
        # a small centre groove pressed into the icing by the nozzle.
        rows = []
        for i, (px, py) in enumerate(path):
            a, b = path[max(0, i-1)], path[min(steps, i+1)]
            dx, dy = b[0]-a[0], b[1]-a[1]
            width = r*(.18+.82*min(1, i/6, (steps-i)/5))/(dx*dx+dy*dy)**.5
            rows.append([(px-dy*u*width, py+dx*u*width, z) for u, z in
                         ((-.121, .011), (-.136, .019), (-.098, .031), (-.046, .036),
                          (0, .031), (.046, .036), (.098, .031), (.136, .019), (.121, .011))])
        # Follow the spiral's outer shoulder with a caramel-coloured
        # crease, sharing the piping's vertices and smooth normals.
        first = len(m.faces)
        m.stack(rows, "Icing")
        for i in range(steps):
            m.colors[first+i*len(rows[0])+1] = "WKCrease"
    for i in range(38):
        a, r = i*2.4, .28+2.83*(i/38)**.5
        start = len(m.verts)
        m.ball((0, 0, 0), (.211, .066, .014),
               ("CaneRed", "Forest", "Gold", "Ice", "Pink", "Purple")[i % 6], 6, 3)
        d.turned(m, start, (r*cos(a), r*sin(a), .026), 3.871*i)
    m.emit("VanillaScrolls", c.new_root(ASSET))
