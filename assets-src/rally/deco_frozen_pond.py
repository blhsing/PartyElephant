"""A shallow glacial pool with a plank landing at the near bank."""
import math
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_frozen_pond"
BUDGET = 3500
RADIUS = 3.58
SURFACE = .274
SAMPLES = 46
c.define("DeepFloe", "155572", rough=.23, coat=.72)
c.define("LakeGlass", "62C5FC", rough=.083, coat=.98, alpha=.49)
c.define("BlueEdge", "63D3FC", rough=.11, coat=.93, alpha=.77)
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


def skate(m, x, y, yaw):
    """One boot, fur cuff, laces and a swept steel runner."""
    start = len(m.verts)
    m.prism([(-.206, .0), (.182, .0), (.246, .044), (.247, .073),
             (.169, .033), (.129, .033), (.129, .107), (.072, .107),
             (.072, .033), (-.124, .033), (-.124, .107), (-.189, .107)],
            -.015, .015, "Chrome")
    m.stack([[(.006+.236*u, .112*v, z) for u, v in c.circle(8)]
             for z in (.091, .124)], "Bark")
    # Broader sole at the toe, tight waist where the leather turns up.
    m.stack([[(offset+rx*u, ry*v, z) for u, v in c.circle(8)]
             for z, offset, rx, ry in ((.097, .006, .237, .106), (.183, .012, .241, .118),
                                       (.244, -.043, .182, .112), (.307, -.089, .121, .103),
                                       (.438, -.094, .125, .117))], "DeepRed")
    m.profile((-.094, 0, .438), [(-.038, .138), (.035, .144), (.047, .118)], "Icing", 8)
    for z, dx, slope in ((.244, .146, -.036), (.289, .072, -.029), (.343, .037, 0)):
        d.strip(m, [[(dx-.036*abs(s)+slope*k, s*.077, z+.021*k+.014*s)
                     for k in (0, 1)] for s in (-1, 0, 1)], "Cream")
    d.turned(m, start, (x, y, .496), yaw)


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
              "DockOak" if i % 3 else "DockAsh", 0, .018)
        for s in (-1, 1):
            d.bead(m, (s*.439, y, .494), .022, "CastIron", 5)
        if i in (0, 1, 4, 7, 8):
            m.ball(((-1)**i*.36, y, .493), (.212, .131, .044), "Powder", 7, 2)
    skate(m, -.113, -1.963, -.166)
    skate(m, .076, -1.602, .209)
    d.turned(m, start, (0, 0, 0), -.46)


def build():
    root = c.new_root(ASSET)
    m = c.Mesh()
    angles = [c.TAU*i/SAMPLES for i in range(SAMPLES)]
    m.stack([[shore(a, r, z) for a in angles] for r, z in
             ((-.11, .005), (-.06, .056))], "DeepFloe", caps=False)
    m.stack([[shore(a, r, z) for a in angles] for r, z in
             ((0, .018), (.015, .218), (-.065, SURFACE))], "LakeGlass", caps=False)
    # Raised bevel seen through the snow at the waterline.
    m.stack([[shore(a, r, z) for r, z in ((-.576, .229), (-.545, .316),
              (-.431, .372+.019*math.sin(8*a)), (-.22, .341), (-.181, .201))]
             for a in angles], "BlueEdge", loop=True)
    for i, points in enumerate((
            [(3.34, .13), (2.69, .17), (2.3, .42), (1.38, .23), (.83, .31),
             (.11, .12), (-.29, .29), (-1.17, .19), (-1.58, .32)],
            [(1.38, .23), (1.24, -.27), (.81, -.78), (.83, -1.13), (.48, -1.81)],
            [(.81, -.78), (1.19, -.94), (1.43, -1.31)],
            [(-2.59, 1.66), (-1.97, 1.18), (-1.45, 1.24), (-.29, .29), (-.46, -.29)],
            [(-1.45, 1.24), (-1.29, 1.59), (-.76, 1.86)],
            [(-1.91, -1.52), (-1.59, -.95), (-1.3, -.83), (-.92, -.48), (-.60, -.47)],
            [(2.30, .42), (2.05, .97), (1.45, 1.27), (1.38, 1.58)],
            [(-1.17, .19), (-1.56, -.062), (-2.25, -.14), (-2.55, -.43)],
            [(.11, .12), (.18, .51), (.45, .86), (.41, 1.31), (.66, 1.82)],
            [(1.19, -.94), (1.86, -.84), (2.19, -1.16), (2.61, -1.236)],
            [(.48, -1.81), (-.05, -1.66), (-.33, -1.34)])):
        fracture(m, points, .035 if not i else .022, SURFACE+.002+i*.00043)
    for i in range(24):
        x, y, _ = shore(i*2.41, -1.28+.71*math.sin(i*2.15), 0)
        r = .035+.057*(.5+.5*math.cos(i*3.72))
        d.patch(m, [(x+r*u, y+r*v, SURFACE-.032-.021*(i % 3)) for u, v in c.circle(6)], "AirVein")
        if i % 4 == 0:
            d.glint(m, (x, y, SURFACE+.051), .09)
    rim = c.Mesh()
    rows = []
    for i, a in enumerate(angles):
        h = .38+.069*math.cos(i*2.4)+.048*math.sin(i*5)
        w = 1+.257*math.sin(i*3.6)
        rows.append([shore(a, r*w, z*h) for r, z in
                     ((-.32, .04), (-.43, .52), (-.27, .857), (.06, 1),
                      (.265, .85), (.417, .38), (.38, 0))])
    rim.stack(rows, "Powder", loop=True)
    for i, a in enumerate((.09, .38, 1.41, 2.48, 3.12, 5.73, 1.83, 5.949)):
        d.boulder(rim, shore(a, .092, .01), (.41, .346, .572+.197*math.sin(i*2.36+.37)), i, 8)
    for i, a in enumerate((.235, 1.14, 1.58, 2.70, 3.27, 4.99, 5.45, .744, 2.292, 5.999)):
        p = shore(a, -.26, .287)
        d.rushes(rim, p, .642+.16*math.cos(i*4.1), i, count=6)
        rim.ball((p[0], p[1], .342), (.194, .154, .093), "Powder", 6, 2)
    dock = c.Mesh()
    jetty(dock)
    parts = ((m, "BlueIce"), (rim, "FrostedMargin"), (dock, "OakLanding"))
    # Centre the complete irregular shoreline and landing on the placement pivot.
    xs, ys, _ = zip(*(p for mesh, _ in parts for p in mesh.verts))
    dx, dy = (min(xs)+max(xs))/2, (min(ys)+max(ys))/2
    for mesh, name in parts:
        mesh.emit(name, root, pos=(-dx, -dy, 0))
