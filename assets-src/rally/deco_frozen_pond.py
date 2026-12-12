"""A shallow glacial pool with a plank landing at the near bank."""
import math
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_frozen_pond"
BUDGET = 3500
RADIUS = 3.58
SURFACE = .214
SAMPLES = 52
c.define("DeepFloe", "34718E", rough=.27, coat=.72)
c.define("AirVein", "D8F9FF", rough=.3, glow=.39)
c.define("DockOak", "89522F", rough=.78, coat=0)
c.define("DockAsh", "AC7047", rough=.77, coat=0)


def shore(a, delta, z):
    r = RADIUS*(1+.068*math.sin(a*3+.61)+.076*math.cos(a*5)+.04*math.sin(a*8))+delta
    return (r*math.cos(a), .807*r*math.sin(a), z)


def fracture(m, path, w, z):
    """Tapering fracture with an offset blue shadow under the ice."""
    for mat, depth, dx in (("Glacier", z-.047, .035), ("AirVein", z, 0)):
        rows = []
        for i, (x, y) in enumerate(path):
            x0, y0 = path[max(0, i-1)]
            x1, y1 = path[min(len(path)-1, i+1)]
            a = math.atan2(y1-y0, x1-x0)
            width = w*(1-.9*i/(len(path)-1))
            rows.append([(x+dx+s*width*math.sin(a), y-s*width*math.cos(a), depth)
                         for s in (-1, 1)])
        d.strip(m, rows, mat)


def jetty(m):
    start = len(m.verts)
    for s in (-1, 1):
        m.box((s*.438, -2.19, .319), (.136, 2.31, .192), "Bark", .019)
        for y in (-1.23, -3.067):
            m.profile((s*.634, y, 0), [(0, .117), (.686, .129), (.733, .118)], "DockOak", 9)
            m.profile((s*.634, y, .573), [(0, .137), (.067, .137)], "CastIron", 9)
            m.ball((s*.634, y, .736), (.146, .146, .061), "Powder", 8, 2)
    for i in range(10):
        y = -3.235+i*.237
        m.box((.015*math.sin(i), y, .443), (1.158+.054*math.cos(i), .225, .106),
              "DockOak" if i % 3 else "DockAsh", .015)
        for s in (-1, 1):
            d.bead(m, (s*.439, y, .494), .022, "CastIron", 5)
        if i in (0, 1, 4, 7, 8):
            m.ball(((-1)**i*.36, y, .493), (.212, .131, .044), "Powder", 7, 2)
    d.turned(m, start, (0, 0, 0), -.46)


def build():
    root = c.new_root(ASSET)
    m = c.Mesh()
    angles = [c.TAU*i/SAMPLES for i in range(SAMPLES)]
    m.stack([[shore(a, r, z) for a in angles] for r, z in
             ((-.11, .005), (-.06, .056))], "DeepFloe", caps=False)
    m.stack([[shore(a, r, z) for a in angles] for r, z in
             ((0, .018), (.015, .176), (-.065, SURFACE))], "IceGlass", caps=False)
    for i, points in enumerate((
            [(3.34, .13), (2.69, .17), (2.3, .42), (1.38, .23), (.83, .31),
             (.11, .12), (-.29, .29), (-1.17, .19), (-1.58, .32)],
            [(1.38, .23), (1.24, -.27), (.81, -.78), (.83, -1.13), (.48, -1.81)],
            [(.81, -.78), (1.19, -.94), (1.43, -1.31)],
            [(-2.59, 1.66), (-1.97, 1.18), (-1.45, 1.24), (-.29, .29), (-.46, -.29)],
            [(-1.45, 1.24), (-1.29, 1.59), (-.76, 1.86)],
            [(-1.91, -1.52), (-1.59, -.95), (-1.3, -.83), (-.92, -.48), (-.60, -.47)],
            [(2.30, .42), (2.05, .97), (1.45, 1.27), (1.38, 1.58)])):
        fracture(m, points, .035 if not i else .022, SURFACE+.002+i*.00043)
    for i in range(32):
        x, y, _ = shore(i*2.41, -1.28+.71*math.sin(i*2.15), 0)
        r = .02+.04*(.5+.5*math.cos(i*3.72))
        d.patch(m, [(x+r*u, y+r*v, .19) for u, v in c.circle(6)], "AirVein")
        if i % 5 == 0:
            d.glint(m, (x, y, .27), .095)
    rim = c.Mesh()
    rows = []
    for i, a in enumerate(angles):
        h = .38+.069*math.cos(i*2.4)+.048*math.sin(i*5)
        w = 1+.257*math.sin(i*3.6)
        rows.append([shore(a, r*w, z*h) for r, z in
                     ((-.32, .04), (-.43, .52), (-.27, .857), (.06, 1),
                      (.265, .85), (.417, .38), (.38, 0))])
    rim.stack(rows, "Powder", loop=True)
    for i, a in enumerate((.09, .38, 1.41, 2.48, 3.12, 5.73)):
        d.boulder(rim, shore(a, .092, .01), (.41, .346, .49+.24*math.sin(i*2.36+.37)), i)
    for i, a in enumerate((.235, 1.14, 1.58, 2.70, 3.27, 4.99, 5.45)):
        d.rushes(rim, shore(a, -.26, .239), .54+.16*math.cos(i*4.1), i)
    dock = c.Mesh()
    jetty(dock)
    parts = ((m, "BlueIce"), (rim, "FrostedMargin"), (dock, "OakLanding"))
    # Centre the complete irregular shoreline and landing on the placement pivot.
    xs, ys, _ = zip(*(p for mesh, _ in parts for p in mesh.verts))
    dx, dy = (min(xs)+max(xs))/2, (min(ys)+max(ys))/2
    for mesh, name in parts:
        mesh.emit(name, root, pos=(-dx, -dy, 0))
