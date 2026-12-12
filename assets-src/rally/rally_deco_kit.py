"""Shared Christmas trim and planting for the open verges. Dimensions in metres."""
from math import cos, sin, pi, tau, hypot
import rally_common as c

LIGHTS = ("Bulb", "BulbRed", "BulbGreen", "BulbBlue")
JEWELS = ("RubyGlass", "GoldMetal", "RubyGlass", "PeacockGlass", "Silver")
c.define("RubyGlass", "D7092C", rough=.15, metal=.42, coat=1)
c.define("PeacockGlass", "00878A", rough=.14, metal=.5, coat=1)
c.define("PineTips", "327551", rough=.84, coat=0)
c.define("ConeScale", "95512D", rough=.86, coat=0)
c.define("VermilionSilk", "CD0925", rough=.34, metal=.18, coat=.45)
c.define("CastIron", "213036", rough=.39, metal=.76, coat=.21)
c.define("StarGold", "FFB41B", rough=.21, metal=.69, glow=.54)
c.define("HotCore", "FFF3B1", rough=.34, glow=5)
c.define("Glacier", "56B6D9", rough=.22, metal=.21, coat=.9)
c.define("SlateRock", "475263", rough=.88, coat=0)
c.define("Oat", "BE8957", rough=.81, coat=0)


def radial(a, r, z):
    return (r*cos(a), r*sin(a), z)


def patch(m, verts, color, smooth=True):
    """One continuous double-sided glTF face, e.g. a paper inlay or a ribbon."""
    start = len(m.verts)
    m.verts.extend(verts)
    m.faces.append(tuple(range(start, start+len(verts))))
    m.colors.append(color)
    m.smooth.append(smooth)


def strip(m, rows, color):
    """Two edges of a cut fabric or foil strip, in corresponding pairs."""
    start = len(m.verts)
    for row in rows:
        m.verts.extend(row)
    for i in range(start, start+2*(len(rows)-1), 2):
        m.faces.append((i, i+1, i+3, i+2))
        m.colors.append(color)
        m.smooth.append(True)


def turned(m, start, origin, angle):
    """Place the most recently built part in a local frame about Z."""
    x, y, z = origin
    for i in range(start, len(m.verts)):
        a, b, h = m.verts[i]
        m.verts[i] = (x+a*cos(angle)-b*sin(angle), y+a*sin(angle)+b*cos(angle), z+h)


def jewel(m, bottom, ring, top, color, smooth=True):
    """Two points on either side of a shared (possibly irregular) girdle."""
    n = len(ring)
    faces = []
    for i in range(n):
        j = (i+1) % n
        faces.extend(((n, j, i), (n+1, i, j)))
    m.solid(ring+[bottom, top], faces, [color]*len(faces), [smooth]*len(faces))


def glint(m, p, r):
    x, y, z = p
    jewel(m, (x, y, z-r), [(x+u*w*.70, y+v*w*.70, z) for i, (u, v)
          in enumerate(c.circle(8)) for w in [r*(.20 if i % 2 else 1)]],
          (x, y, z+r), "Sparkle")


def bead(m, p, r, mat, n=6):
    m.ball(p, (r, r, r), mat, n, 1)


def bauble(m, p, r, mat, n=7, cap=True):
    x, y, z = p
    m.ball(p, (r, r, r*1.05), mat, n, 3 if n >= 7 else 2)
    if cap:
        m.profile((x, y, z), [(.86*r, .35*r), (1.24*r, .27*r)], "Brass", 5)


def wire(m, path, r, mat="CastIron", sides=3, loop=False):
    """Cord on a horizontal or spiralling path. The section stays upright."""
    rows = []
    for i, (x, y, z) in enumerate(path):
        prev = path[i-1] if i or loop else path[0]
        nxt = path[(i+1) % len(path)] if loop or i+1 < len(path) else path[-1]
        dx, dy = nxt[0]-prev[0], nxt[1]-prev[1]
        d = hypot(dx, dy)
        rows.append([(x+r*u*dy/d, y-r*u*dx/d, z+r*v) for u, v in c.circle(sides)])
    m.stack(rows, mat, loop=loop)


def tube(m, path, r, mat, sides=5, loop=False):
    m.sweep(path, [(r*a, r*b) for a, b in c.circle(sides)], mat, loop)


def bow(m, p, size, ribbon="VermilionSilk", tails=True, angle=0):
    """Open silk loops, kicked forward at the return fold. Size is half-width."""
    start = len(m.verts)
    for s in (-1, 1):
        rows = []
        for x, y, z, w in ((.05, .02, .05, .12), (.54, .09, .45, .23),
                           (.91, .02, .50, .27), (1, -.09, .22, .27),
                           (.88, -.17, -.03, .23), (.48, -.18, -.07, .18),
                           (.04, -.12, 0, .1)):
            rows.append([(s*x*size, (y+k*w)*size, (z+k*.08)*size) for k in (-1, 1)])
        strip(m, rows, ribbon)
        if tails:
            strip(m, [[((s*x+k*w)*size, y*size, (z+k*s*.065)*size) for k in (-1, 1)]
                      for x, y, z, w in ((.07, .02, 0, .12), (.32, -.08, -.36, .17),
                                          (.40, .04, -.73, .18), (.69, -.11, -1.09, .21))], ribbon)
    m.ball((0, -.11*size, .03*size), (.24*size, .29*size, .22*size), ribbon, 6, 2)
    turned(m, start, p, angle)


def star(m, p, r, mat="StarGold", glow=True, angle=.27):
    """Folded five-point metal star with sharp ridges and a lamp at its heart."""
    start = len(m.verts)
    rim = [(u*r*k, 0, v*r*k) for i, (u, v) in enumerate(c.circle(10, pi/2))
           for k in [1 if i % 2 == 0 else .44]]
    jewel(m, (0, .28*r, 0), rim, (0, -.32*r, 0), mat, False)
    if glow:
        bead(m, (0, -.29*r, 0), r*.15, "HotCore")
    turned(m, start, p, angle)


def cone(m, p, r, compact=False):
    """Overlapping woody scales with offset tips."""
    x, y, z = p
    scales = ((-1.53, .25), (-.64, .89), (-.46, .65), (.27, 1),
              (.41, .73), (1, .78), (1.33, .39))
    if compact:
        scales = (scales[0], scales[1], scales[2], scales[3], scales[-1])
    m.stack([[(x+u*r*w, y+v*r*w, z+h*r+(.14*r if j % 2 else 0))
              for j, (u, v) in enumerate(c.circle(4 if compact else 6, .23*i))]
             for i, (h, w) in enumerate(scales)], "ConeScale")


def cane(m, p, r, height, angle=0, sides=5):
    """Skew stripe boundaries around a peppermint crook."""
    start = len(m.verts)
    bend = 3.2*r
    stem = height-bend-r
    rows = []
    for i in range(14):
        t = min(1, max(0, (i-6)/6))*pi
        for_ring = []
        for a, b in c.circle(sides):
            bias = .72*r*b if 0 < i < 13 else 0
            for_ring.append((bend-(bend-r*a)*cos(t)+bias*sin(t), r*b,
                             stem*min(i/6, 1)+(bend-r*a)*sin(t)+bias*cos(t)
                             - (2*r if i == 13 else 0)))
        rows.append(for_ring)
    m.stack(rows, ["RubyGlass" if i % 2 == 0 else "Icing" for i in range(13)])
    turned(m, start, p, angle)


def flame(m, p, h):
    x, y, z = p
    m.stack([[(x+(u*w+shift)*h, y+v*w*h, z+t*h) for u, v in c.circle(7)]
             for t, w, shift in ((0, .09, 0), (.23, .215, 0), (.52, .16, .015),
                                  (.79, .075, .10), (1, .012, .065))],
            ["HotCore", "HotCore", "Flame", "Flame"])


def lantern(m, p, scale, glass="GlassClear"):
    """Tapered six pane coach lantern. Pivot at lower brass shoe."""
    start = len(m.verts)
    m.profile((0, 0, 0), [(0, .17), (.09, .29), (.14, .27), (.16, .23)], "CastIron", 8)
    m.profile((0, 0, 0), [(.13, .21), (.20, .22)], "Brass", 8)
    m.profile((0, 0, 0), [(.18, .235), (.84, .34)], glass, 6)
    for u, v in c.circle(6):
        m.stack([[(u*r+.026*a, v*r+.026*b, z) for a, b in c.circle(4)]
                 for z, r in ((.13, .23), (.86, .35))], "CastIron")
    m.profile((0, 0, 0), [(.19, .124), (.25, .09), (.29, .12)], "Brass", 7)
    flame(m, (0, 0, .27), .48)
    m.profile((0, 0, 0), [(.82, .38), (.87, .41), (.91, .4), (1.12, .115),
                            (1.19, .095)], ["Brass", "CastIron", "CastIron", "CastIron"], 8)
    m.profile((0, 0, 0), [(.91, .35), (.95, .38), (1.15, .14), (1.18, .07)], "Powder", 8)
    m.ball((0, 0, 1.225), (.075, .075, .105), "Brass", 7, 2)
    for i in range(start, len(m.verts)):
        m.verts[i] = tuple(a+scale*b for a, b in zip(p, m.verts[i]))


def wreath(m, p, r, n=14, berries=True):
    """Clipped fir hoop for door and lamp, with angled bundles of new growth."""
    x, y, z = p
    m.ring(p, .81*r, .22*r, "FirDark", n=n, sides=5)
    for i, (u, v) in enumerate(c.circle(n)):
        def leaf(d, depth, t):
            return (x+r*(u*d-v*t), y+r*depth, z+r*(v*d+u*t))
        jewel(m, leaf(.72, -.08, -.28),
              [leaf(.83+.22*a, -.16+.17*b, 0) for a, b in c.circle(4)],
              leaf(1.02, -.17, .39), "Fir" if i % 3 else "PineTips")
        if berries and i % 2:
            bead(m, leaf(.76, -.30, .07), r*.105, "Berry", 5)
    bow(m, (x, y-.31*r, z-.66*r), .49*r)


def sprig(m, p, length, angle=0):
    """Fans of narrow paired needles growing along a woody stem."""
    start = len(m.verts)
    tube(m, [(0, 0, 0), (.57*length, 0, .8*length)], .023*length, "Bark", 3)
    for i in range(5):
        x, z = .112*i, .16*i
        for s in (-1, 1):
            jewel(m, (x, 0, z), [(x+.09+.062*a, .09*s+.05*b, z+.14-.035*a)
                  for a, b in c.circle(4)], (x+.20+s*.11, .24*s, z+.32),
                  ("Fir", "PineTips", "FirDark")[(i+s) % 3])
    for i in range(start+6, len(m.verts)):
        m.verts[i] = tuple(v*length for v in m.verts[i])
    turned(m, start, p, angle)


BRIGHTS = ("FairyIvory", "FairyScarlet", "FairyGreen", "FairyBlue")
for key, rgb in zip(BRIGHTS, ("FFE09A", "FF1429", "0AF955", "2481FF")):
    c.define(key, rgb, rough=.16, coat=.95, glow=4.4)


def plume(m, base, shoulder, nose, tip, color):
    """Loft two offset oval sections between poles, with smooth shared normals."""
    n = len(shoulder)
    verts = shoulder+nose+[base, tip]
    faces = []
    for i in range(n):
        j = (i+1) % n
        faces.extend(((2*n, j, i), (i, j, j+n, i+n), (i+n, j+n, 2*n+1)))
    m.solid(verts, faces, [color]*len(faces), [True]*len(faces))


def rounded_spray(m, section, color):
    """A bent clump with broad, rolled ends. Stagger the rings by half a segment."""
    verts = []
    for i, phase in enumerate((pi/4, 0, pi/4)):
        verts.extend(section(i, u, v) for u, v in c.circle(4, phase))
    faces = [(3, 2, 1, 0), (8, 9, 10, 11)]
    for i in range(4):
        j = (i+1) % 4
        faces.extend(((i, j, 4+j), (i, 4+j, 4+i),
                      (4+i, 4+j, 8+i), (4+j, 8+j, 8+i)))
    m.solid(verts, faces, [color]*len(faces), [True]*len(faces))


def _fir_fan(m, angle, radius, z, width, rise, seed, tier):
    """A pendulous dark underside, a spreading upper spray and a brighter side shoot."""
    ca, sa = cos(angle), sin(angle)
    def local(d, w, h):
        return (radius*d*ca-width*w*sa, radius*d*sa+width*w*ca, z+rise*h)

    bend = .16*sin(seed*1.83)
    side = -1 if seed % 2 else 1
    # Stations give distance from the stem, sideways lean, height, breadth,
    # depth and forward tilt of the cross section. The buds curl downwards.
    sprays = (
        ("FirDark", ((.19, 0, .804, .72, .412, .072),
                     (.655, -.29*side, .274, 1.01, .451, .098),
                     (.947, -.53*side, -.155+bend, .466, .205, .083))),
        ("Fir", ((.213, 0, .944, .847, .377, .081),
                 (.704, 0, .471, 1.021, .428, .102),
                 (1.003, bend, -.086, .471, .218, .073))),
        ("PineTips", ((.452, .23*side, .643, .554, .249, .051),
                      (.782, .631*side, .295, .674, .33, .078),
                      (.951+bend*.31, .869*side, -.125-bend, .329, .192, .061))))
    for color, stations in sprays:
        def section(i, u, v):
            d, w, h, span, depth, tilt = stations[i]
            return local(d+tilt*v, w+span*u, h+depth*v)
        rounded_spray(m, section, color)

    # Separate domes sit in the upper needles. The rim curls under the load
    # instead of tracing a continuous white band around the whole tree.
    reach = .631+.079*sin(5.36*seed)
    lateral = .213*cos(seed*2.53)
    load = .238+.152*tier+.042*cos(3.71*seed)
    rows = []
    for i, (scale, lift) in enumerate(((.73, -.86), (1, .015), (.613, .869))):
        row = []
        for u, v in c.circle(5, seed*.74):
            x = .254*scale*u
            y = (.717+.125*tier)*scale*v
            row.append(local(reach+x, lateral+y, .897-1.26*(reach-.63)-1.33*x
                             +load*lift-.062*v*v+.038*sin(seed+i)*v))
        rows.append(row)
    m.stack(rows, "Powder")


def _bough(m, a, radius, z, width, rise, seed, extra):
    """A broad evergreen spray bends under snow, turning down at its outer bud."""
    def v(d, w, h):
        return (radius*d*cos(a)-width*w*sin(a), radius*d*sin(a)+width*w*cos(a),
                z+rise*h)

    def oval(d, w, h, span, depth, pitch, n):
        # Tip the section forwards as the spine bends downwards.
        return [v(d+pitch*b, w+span*u, h+depth*b) for u, b in c.circle(n)]

    lean = .17*sin(seed*7)
    plume(m, v(.02, 0, 1.15), oval(.52, 0, .59, 1.16, .404, .074, 6),
          oval(.905, lean, .074, .65, .248, .084, 6), v(1.025, lean, -.176),
          "FirDark" if seed % 4 == 0 else "Fir")
    for s in ((-1, 1) if extra else (1,)):
        plume(m, v(.328, s*.28, .667),
              oval(.669, s*.68, .287, .656, .311, .067, 4),
              oval(.878, s*.866, -.032+lean, .391, .158, .051, 4),
              v(.979, s*.993, -.154+lean),
              "PineTips" if (seed+s) % 3 else "Fir")

    # Vary the load and let the lower half of the outer lip slump over the needles.
    end = .795+.075*cos(17*seed)
    sag = .105+.115*sin(9.7*seed)
    plume(m, v(.104, 0, 1.256),
          oval(.48, -.081, .952, 1.007, .263, .102, 6),
          [v(end+.058*b, lean+.732*u, .493+.227*b-sag*max(0, -b*u*2))
           for u, b in c.circle(6)],
          v(end+.095, lean+.092, .286-sag*.57), "Powder")


def _light_spiral(trim, height, spread, dz, tiers):
    # Uniform pitch and angular steps keep each turn clear of the next.
    turns = 4.25
    path = []
    for i in range(77):
        t = i/76
        a = tau*turns*t-1.28
        z = .169*height+t*dz*(tiers-.34)
        r = spread*(1.048-.862*t)
        p = radial(a, r, z)
        path.append(p)
        trim.ball(p, (.014*height, .014*height, .016*height), BRIGHTS[i % 4], 6, 1)
    wire(trim, path, height*.003, "Brass")
    for a in (-1.1, 1.16, 3.15):
        rows = []
        for i in range(18):
            t = i/17
            b = a+.42*sin(8*t)
            r = spread*(.094+.934*t)
            z = height*(.878-t*.747)
            rows.append([radial(b+s*.066*spread/r, r, z+s*.032*sin(i)) for s in (-1, 1)])
        strip(trim, rows, "VermilionSilk")


def fir(name, height, spread, counts, style):
    root = c.new_root(name)
    m = c.Mesh()
    trunk = .052*height
    m.profile((0, 0, 0), [(h*height, w*trunk) for h, w in
              ((0, 1.3), (.035, 1), (.064, .96), (.072, 1.07), (.08, .95),
               (.124, .92), (.134, 1), (.142, .89), (.51, .56), (.90, .15))],
              ["Bark", "Bark", "ConeScale", "Bark", "Bark", "ConeScale",
               "Bark", "Bark", "Bark"], 7)
    m.profile((0, 0, 0), [(0, trunk*2), (.019*height, trunk*1.69),
              (.029*height, trunk*.98)], "Powder", 9)
    m.ball((.52*trunk, -.78*trunk, .058*height), (.601*trunk, .489*trunk, trunk),
           "Powder", 6, 2)
    m.emit("WinterTrunk", root)
    f, trim = c.Mesh(), c.Mesh()
    crown = height*(1 if style == "bow" else .882)
    dz = (crown-.175*height)/(len(counts)+.65)
    ornaments = {"tinsel": (4, 3, 3, 2, 1), "lights": (6, 5, 5, 4, 3, 3, 2)}
    if style != "lights":
        # One recessed canopy connects all levels without horizontal shelf edges.
        f.stack([[radial(a, spread*w, .175*height+h*dz) for a in
                  (tau*i/8 for i in range(8))]
                 for h, w in ((.015, .32), (.42, .638), (len(counts)-1, .248),
                              (len(counts)+.41, .053))], "FirDark")
    for j, count in enumerate(counts):
        z = .175*height+dz*j
        radius = spread*(1-.87*j/len(counts))*(1+.035*sin(4*j))
        phase = j*2.41+.21
        if style == "lights":
            jewel(f, (0, 0, z-.034*dz), [radial(phase+i*tau/count, radius*.82, z+.28*dz)
                  for i in range(count)], (0, 0, z+1.53*dz), "FirDark")
        else:
            phase += .27*sin(9.34*j+height)
        if style == "bow":
            # Put a bauble beside the bow and keep the centre knot clear.
            hangers = ((0, 3, 6, 9, 11), (0, 3, 6, 9), (2, 6, 10), (9,))[j]
        else:
            number = ornaments[style][j]
            hangers = [round(k*count/number) for k in range(number)]
        for i in range(count):
            seed = j*19+i
            if style == "lights":
                a = phase+tau*(i+.075*sin(seed*2.7))/count
                r = radius*(1+.067*sin(seed*5.7))
                h = z+.116*dz*sin(seed*13.8)
                _bough(f, a, r, h, radius*3.67/count, dz, seed, seed % 2 == 0)
                has_cone = i == count-1 and j in (0, 2, 4)
            else:
                a = phase+tau*(i+.131*sin(seed*2.77+height))/count
                r = radius*(1+.093*cos(seed*4.173)+.033*sin(3*a))
                h = z+dz*(.145*sin(seed*13.74)+.048*cos(3*a))
                _fir_fan(f, a, r, h, radius*3.89/count, dz, seed, j/(len(counts)-1))
                if style == "bow":
                    has_cone = i in ((1, 7, 10), (5, 11), (4,), (7,))[j]
                else:
                    has_cone = i == count-1 or (i == count-3 and j == 0)
            if has_cone:
                if style == "lights":
                    cone(trim, radial(a, r*.886, h-.025*height), height*.022)
                else:
                    cone(trim, radial(a, r*.974, h-.231*dz), height*.024, compact=style == "bow")
            elif i in hangers:
                size = height*{"bow": .039, "tinsel": .039, "lights": .027}[style]
                color = "RubyGlass"
                if style != "lights" and (hangers.index(i)+j) % 2:
                    color = "GoldMetal"
                if style == "lights":
                    color = JEWELS[(j+i*2) % 5]
                if style == "bow":
                    trim.ball(radial(a, r*1.016, h-.12*dz-.78*size),
                              (size, size, 1.05*size), color, 6, 3)
                else:
                    bauble(trim, radial(a, r*.987, h-.13*dz-.83*size), size, color,
                           6 if style == "lights" else 7, style == "lights")
    f.profile((0, 0, 0), [(crown-dz*1.25, .206*spread), (crown, .015*spread)], "Fir", 7)
    f.profile((0, 0, 0), [(crown-dz*.65, .119*spread), (crown-dz*.36, .105*spread),
              (crown, .024*spread)], "Powder", 6)
    f.emit("SnowLadenBoughs", root)
    if style == "bow":
        bow(trim, radial(-1.22, .633*spread, .58*height), height*.114, angle=.35)
    else:
        star(trim, (0, 0, height*.918), height*.082)
        trim.profile((0, 0, .84*height), [(0, .018*height), (.06*height, .012*height)], "Brass", 6)
        if style == "tinsel":
            for j in (0, 2):
                path = [radial(a, spread*(.957-.87*j/len(counts))*(1-.065*cos(5*a)),
                               .175*height+dz*(j+.46+.32*cos(5*a))) for a in
                        (tau*i/30 for i in range(30))]
                wire(trim, path, height*.009, "Tinsel", loop=True)
        else:
            _light_spiral(trim, height, spread, dz, len(counts))
    trim.emit("FestiveTrim", root)


def crystal(m, p, h, lean, mat="IceGlass", faceted=True):
    x, y, z = p
    jewel(m, (x, y, z), [(x+h*(.67*lean+.17*u), y+h*.17*v, z+h*.72)
          for u, v in c.circle(5)], (x+h*lean, y, z+h), mat, not faceted)


def rushes(m, p, size, seed, count=8):
    """Broad folded blades ending in narrow ice-white tips."""
    x, y, z = p
    for i in range(count):
        a = i*2.4+seed
        u, v = cos(a), sin(a)
        h = size*(.72+.26*sin(i*4+seed))
        w = size*(.13+.043*i)
        def edge(f, rise, half):
            return [(x+u*w*f+s*v*half*size, y+v*w*f-s*u*half*size, z+rise*h)
                    for s in (-1, 1)]
        d = edge(.54, .76, .035)
        strip(m, [edge(.18, 0, .022), edge(.31, .46, .043), d], "Oat")
        patch(m, d+[(x+u*w, y+v*w, z+h)], "Frost")


def boulder(m, p, dims, seed, sides=9, extra_snow=0):
    """Weathered planes with a snow cap following the same broken shoulder."""
    x, y, z = p
    rx, ry, h = dims
    rows = []
    for i, (height, r) in enumerate(((0, .86), (.28, 1), (.72, .874),
                                     (.92, .62), (.77, .90), (.94, .846), (1.08, .54))):
        row = []
        if i >= 4:
            height += extra_snow*(0, .57, 1)[i-4]
            r += extra_snow*(.22, .38, .46)[i-4]
        for j, (u, v) in enumerate(c.circle(sides, seed)):
            k = r*(1+.13*sin(j*4.19+seed)+.037*cos(i*3+j*13))
            dz = .085*sin(seed+j*2.7) if i else 0
            row.append((x+rx*(u*k+.19*height), y+ry*(v*k-.08*height), z+h*(height+dz)))
        rows.append(row)
    m.stack(rows[:4], "SlateRock")
    m.stack(rows[4:], "Powder")


c.define("WindCrust", "A3C6E5", rough=.77, coat=.08)
c.define("WindSnow", "D3E7F9", rough=.9, coat=.02)
c.define("WindHollow", "74BCE6", rough=.29, coat=.48, alpha=.83)


def _snow_pillow(m, centre, radii, face):
    """Sweep two tapered wind marks over the exposed shoulder of a snow mound."""
    start = len(m.verts)
    m.ball(centre, radii, "Powder", 12, 5)
    # Use the actual latitude rings so the streaks follow the snow surface.
    for k in range(2):
        track = []
        for j in range(-2, 3):
            longitude = (face+j) % 12
            low = start+1+12*(2+k)+longitude
            a, b = m.verts[low], m.verts[low+12]
            t = .46+.113*j+.11*cos(j*1.86+k)
            w = (.176, .123, .012)[abs(j)]
            track.append([tuple(u+(v-u)*(t+s*w)+(.013 if axis == 2 else 0)
                                for axis, (u, v) in enumerate(zip(a, b)))
                          for s in (-1, 1)])
        strip(m, track, "WindCrust")


def drift(name, length=6.0, corner=False, inner_radius=5.0, width=2.2, peak=1.0):
    """Build in metre coordinates along the bank, then bend the entire drift."""
    m = c.Mesh()
    half = width/2
    radius = inner_radius+half
    span = radius*pi/2 if corner else length
    stations = 36 if corner else 32

    def shape(t):
        fade = min(1, (.034+min(t, 1-t)*8)**.54)
        w = half*(.969+.031*cos(10*pi*(t-.5)))
        h = peak*(.726+.048*sin(15*t)+.031*cos(26*t)+.017*sin(41*t))
        return w*fade, h*fade

    section = ((-.84, 0), (-1, .168), (-.919, .488), (-.692, .764),
               (-.378, .933), (.028, 1), (.344, .962), (.704, .797),
               (.916, .523), (1, .166), (.94, 0))
    # Scoop out the saddles between pillows. The blue lenses curl into the scoops.
    hollows = ((.225, 8 if corner else 2), (.409, 2), (.602, 8 if corner else 2),
               (.788, 2))
    rows = []
    for i in range(stations+1):
        t = i/stations
        w, h = shape(t)
        row = []
        for j, (x, z) in enumerate(section):
            hollow = sum(max(0, 1-((t-u)/.084)**2)*max(0, 1-abs(j-band)/2)
                         for u, band in hollows)
            lean = .135*sin(11*t)*z*z*(1-x*x)
            row.append((t*span, w*(x*(1-.108*hollow)+lean), z*h*(1-.173*hollow)))
        rows.append(row)
    m.stack(rows, "WindSnow")
    for t, band in hollows:
        lens = []
        for k in range(-2, 3):
            row = rows[round(stations*t)+k]
            w = (.71, .557, .035)[abs(k)]
            seam = row[band]
            lens.append([tuple(a+(b-a)*w+(.014 if j == 2 else 0)
                               for j, (a, b) in enumerate(zip(seam, row[band+s])))
                         for s in (-1, 0, 1)])
        for edge in (0, 1):
            strip(m, [row[edge:edge+2] for row in lens], "WindHollow")

    # Alternating loads roll over the crest and run down opposite shoulders.
    crests = ((.128, -.19, .906, .121, .742), (.306, .196, .951, .149, .774),
              (.506, -.263, 1, .161, .729), (.698, .18, .894, .148, .791),
              (.866, -.148, .946, .128, .743))
    for i, (t, lean, height, rx, ry) in enumerate(crests):
        z = peak*height*.5
        facing = 3 if corner and i < 2 else 9
        _snow_pillow(m, (t*span, lean*half, z), (rx*span, ry*half, z), facing)
    for i in range(6):
        t = .127+.742*i/5
        z = .174+.052*sin(i*5)
        m.ball((t*span, (-1)**i*.733*half, z), (.418, .261*half, z), "Powder", 6, 2)

    for i, t in enumerate((.166, .459, .826)):
        sprig(m, (t*span, -.71*half, .326), .455+.068*i, -.8+1.8*i)
        for k in range(3):
            crystal(m, ((t+.021*k)*span, -.854*half, .234),
                    .399+.102*cos(k*4+i), (k-1)*.39, faceted=False)
    for i in range(20):
        t = .107+i*.041
        w, h = shape(t)
        y = (-1)**i*.579*w
        high = h*.814
        for u, lean, height, rx, ry in crests:
            f = 1-((t-u)/rx)**2-((y/half-lean)/ry)**2
            if f > 0:
                high = max(high, peak*height*.5*(1+f**.5))
        glint(m, (t*span, y, min(high, peak-.104)), .08+.023*cos(i*2))

    if corner:
        m.verts = [((radius+y)*cos(x/radius), (radius+y)*sin(x/radius), z)
                   for x, y, z in m.verts]
    dx, dy = [(max(a)+min(a))/2 for a in list(zip(*m.verts))[:2]]
    m.emit("WindDrift", c.new_root(name), pos=(-dx, -dy, 0))


def post(m, x, h, r):
    """Turned timber stanchion with brass ferrules and a powder foot."""
    m.profile((x, 0, 0), [(0, r*1.52), (.21, r*1.5), (.28, r),
                           (h-.097, r*.88), (h, r*1.14)], "Bark", 8)
    for z in (.23, h-.16):
        m.profile((x, 0, z), [(0, r*1.42), (.078, r*1.41)], "Brass", 8)
    m.profile((x, 0, 0), [(0, r*2.6), (.078, r*2.45), (.137, r*1.4)], "Powder", 9)
    bead(m, (x, 0, h+.076), r*1.44, "GoldMetal", 8)


def timber_foot(m, x, h, r):
    """Timber support under a wreath or lantern, with a snowy boot."""
    origin = (x, 0, 0)
    m.profile(origin, [(0, 1.43*r), (.215, 1.43*r), (.287, r), (h, .87*r)], "Bark", 7)
    m.profile(origin, [(.19, 1.49*r), (.269, 1.36*r)], "Brass", 7)
    m.profile(origin, [(0, 2*r), (.083, 1.96*r), (.154, 1.36*r)], "Powder", 7)
