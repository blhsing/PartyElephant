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


def cone(m, p, r):
    """Overlapping woody scales with offset tips."""
    x, y, z = p
    m.stack([[(x+u*r*w, y+v*r*w, z+h*r+(.14*r if j % 2 else 0))
              for j, (u, v) in enumerate(c.circle(6, .23*i))]
             for i, (h, w) in enumerate(((-1.53, .25), (-.64, .89), (-.46, .65),
                                          (.27, 1), (.41, .73), (1, .78), (1.33, .39)))],
            "ConeScale")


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


def lantern(m, p, scale):
    """Tapered six pane coach lantern. Pivot at lower brass shoe."""
    start = len(m.verts)
    m.profile((0, 0, 0), [(0, .17), (.09, .29), (.14, .27), (.16, .23)], "CastIron", 8)
    m.profile((0, 0, 0), [(.13, .21), (.20, .22)], "Brass", 8)
    m.profile((0, 0, 0), [(.18, .235), (.84, .34)], "GlassClear", 6)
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


def _bough(m, a, radius, z, width, rise, seed, dense):
    """A pitched, forked spray. Its centre rib holds snow above the bare tips."""
    def v(d, w, h):
        return (radius*d*cos(a)-width*w*sin(a), radius*d*sin(a)+width*w*cos(a),
                z+rise*h)
    lean = .15*sin(seed*7)
    rim = [v(.08, 0, 1.28), v(.52, -.90, .40), v(.89, -.83, -.04),
           v(.81, -.29, .08), v(1.04, lean, -.14), v(.79, .37, .08),
           v(.94, .81, -.04), v(.51, .94, .42)]
    jewel(m, v(.59, 0, .026), rim, v(.54, 0, .80),
          ("Fir", "FirDark", "PineTips", "Fir", "FirDark")[seed % 5])
    if dense:
        for s in (-1, 1):
            jewel(m, v(.35, s*.42, .58),
                  [v(.66, s*.82+u*.38, .32+b*.24) for u, b in c.circle(4)],
                  v(.93, s*1.24, -.17+lean), "Fir" if s == 1 else "PineTips")
    depth = .78+.096*cos(17*seed)
    jewel(m, v(.58, 0, .34), [v(.14, 0, 1.27), v(.53, -.68, .65),
          v(depth, -.47, .32), v(depth+.08, lean, .18), v(depth-.06, .52, .36),
          v(.50, .72, .67)], v(.53, 0, .97), "Powder")


def fir(name, height, spread, counts, style):
    root = c.new_root(name)
    m = c.Mesh()
    trunk = .052*height
    m.profile((0, 0, 0), [(h*height, w*trunk) for h, w in
              ((0, 1.3), (.035, 1), (.064, .96), (.072, 1.07), (.08, .95),
               (.124, .92), (.134, 1), (.142, .89), (.51, .56), (.90, .15))],
              ["Bark", "Bark", "ConeScale", "Bark", "Bark", "ConeScale",
               "Bark", "Bark", "Bark"], 8)
    m.profile((0, 0, 0), [(0, trunk*2), (.019*height, trunk*1.69),
              (.029*height, trunk*.98)], "Powder", 9)
    m.emit("WinterTrunk", root)
    f, trim = c.Mesh(), c.Mesh()
    crown = height*(1 if style == "bow" else .882)
    dz = (crown-.175*height)/(len(counts)+.65)
    for j, count in enumerate(counts):
        z = .175*height+dz*j
        radius = spread*(1-.86*j/len(counts))
        phase = j*2.41+.21
        # A shadowed interior keeps gaps between the outer sprays dark.
        jewel(f, (0, 0, z+.05*dz), [radial(phase+i*tau/count, radius*.74, z+.29*dz)
              for i in range(count)], (0, 0, z+1.54*dz), "FirDark")
        for i in range(count):
            seed = j*19+i
            a = phase+tau*i/count
            r = radius*(1+.058*sin(seed*5.7))
            h = z+.09*dz*sin(seed*13.8)
            _bough(f, a, r, h, radius*3.1/count, dz, seed,
                   style == "bow" or (style == "lights" and seed % 3 != 0))
            if (i == count-1 and j in (0, 2)) or (style == "lights" and j == 4 and i == 2):
                cone(trim, radial(a, r*.88, h-.022*height), height*.022)
            elif (i+j) % (4 if style == "bow" else 3 if style == "tinsel" else 2) == 0:
                size = height*(.036 if style == "bow" else .027)
                drop = .117*dz+size*(.68 if style == "tinsel" else .86)
                bauble(trim, radial(a, r*.995, h-drop), size,
                       "RubyGlass" if style == "bow" else JEWELS[(j+i*2) % 5],
                       7 if style == "bow" else 6, style != "tinsel")
    f.profile((0, 0, 0), [(crown-dz*1.2, .18*spread), (crown, .012*spread)], "Fir", 7)
    f.profile((0, 0, 0), [(crown-dz*.57, .113*spread), (crown, .022*spread)], "Powder", 6)
    f.emit("SnowLadenBoughs", root)
    if style == "bow":
        bow(trim, radial(-1.22, .59*spread, .58*height), height*.114, angle=.35)
    else:
        star(trim, (0, 0, height*.918), height*.082)
        trim.profile((0, 0, .84*height), [(0, .018*height), (.06*height, .012*height)], "Brass", 6)
        if style == "tinsel":
            for j in (0, 2):
                path = [radial(a, spread*(.932-.86*j/len(counts))*(1-.065*cos(5*a)),
                               .175*height+dz*(j+.48+.32*cos(5*a))) for a in
                        (tau*i/30 for i in range(30))]
                wire(trim, path, height*.009, "Tinsel", loop=True)
        else:
            path = []
            for i in range(73):
                t = i/72
                a = tau*4.25*t-1.28
                z = .182*height+t*dz*(len(counts)-.54)+.13*dz*cos(a*4)
                p = radial(a, spread*(1-.81*t), z)
                path.append(p)
                bead(trim, p, height*.012, LIGHTS[i % 4], 5)
            wire(trim, path, height*.0028)
            for a in (-1.1, 1.16, 3.15):
                rows = []
                for i in range(18):
                    t = i/17
                    b = a+.42*sin(8*t)
                    r = spread*(.105+.9*t)
                    z = height*.878-t*height*.747
                    rows.append([radial(b+s*.092*spread/r, r, z+s*.032*sin(i)) for s in (-1, 1)])
                strip(trim, rows, "VermilionSilk")
    trim.emit("FestiveTrim", root)


def crystal(m, p, h, lean, mat="IceGlass"):
    x, y, z = p
    jewel(m, (x, y, z), [(x+h*(.67*lean+.17*u), y+h*.17*v, z+h*.72)
          for u, v in c.circle(5)], (x+h*lean, y, z+h), mat, False)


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


def boulder(m, p, dims, seed, sides=9):
    """Weathered planes with a snow cap following the same broken shoulder."""
    x, y, z = p
    rx, ry, h = dims
    rows = []
    for i, (height, r) in enumerate(((0, .86), (.28, 1), (.72, .874),
                                     (.92, .62), (.77, .90), (.94, .846), (1.08, .54))):
        row = []
        for j, (u, v) in enumerate(c.circle(sides, seed)):
            k = r*(1+.13*sin(j*4.19+seed)+.037*cos(i*3+j*13))
            dz = .085*sin(seed+j*2.7) if i else 0
            row.append((x+rx*(u*k+.19*height), y+ry*(v*k-.08*height), z+h*(height+dz)))
        rows.append(row)
    m.stack(rows[:4], "SlateRock")
    m.stack(rows[4:], "Powder")


def drift(name, length, corner):
    """Sweep a skewed wind lip over the verge, thinning at both ends."""
    m = c.Mesh()
    def place(t, lateral=0, z=0):
        if corner:
            a = t*pi/2
            r = length*2/pi
            return ((r+lateral)*sin(a)-r/2, r/2-(r+lateral)*cos(a), z)
        return ((t-.5)*length, lateral, z)

    def crest(t):
        return .604+.105*sin(16*t)+.065*cos(27*t)+.042*sin(43*t)

    rows = []
    for i in range(31):
        t = i/30
        w = .77+.135*sin(21*t)+.046*sin(50*t)
        h = crest(t)
        shift = .135*sin(11*t)
        k = min(1, (.007+min(t, 1-t)*7)**.51)
        rows.append([place(t, shift+x*w*k, k*h*z) for x, z in
                     ((-.79, 0), (-1, .107), (-.91, .38), (-.55, .735),
                      (-.14, .95), (.16, 1), (.52, .852), (.86, .54),
                      (1, .176), (.96, 0))])
    m.stack(rows, "Powder")
    for i in range(15):
        t = .06+.88*i/14
        w = .275+.121*cos(i*7)
        side = (-1)**i
        p = place(t, side*(.547+.125*sin(21*t)), .143+.06*sin(i*5))
        m.ball(p, (w, .86*w, p[2]), "Powder", 8, 3)
    for i, t in enumerate((.15, .47, .82)):
        p = place(t, -.372, .226)
        sprig(m, p, .44+.12*i, -.8+1.8*i)
        for k in range(3):
            crystal(m, place(t+.047*k, -.62, .13), .38+.102*cos(k*4+i), (k-1)*.39)
    for i in range(8):
        t = .16+i*.092
        glint(m, place(t, .135*sin(11*t), crest(t)+.034), .059+.023*cos(i*2))
    if corner:
        # Centre the bounding footprint of the outside powder, including the toes.
        x, y = [(max(a)+min(a))*.5 for a in list(zip(*m.verts))[:2]]
        m.verts = [(u-x, v-y, h) for u, v, h in m.verts]
    m.emit("WindDrift", c.new_root(name))


def post(m, x, h, r):
    """Turned timber stanchion with brass ferrules and a powder foot."""
    m.profile((x, 0, 0), [(0, r*1.52), (.21, r*1.5), (.28, r),
                           (h-.097, r*.88), (h, r*1.14)], "Bark", 8)
    for z in (.23, h-.16):
        m.profile((x, 0, z), [(0, r*1.42), (.078, r*1.41)], "Brass", 8)
    m.profile((x, 0, 0), [(0, r*2.6), (.078, r*2.45), (.137, r*1.4)], "Powder", 9)
    bead(m, (x, 0, h+.076), r*1.44, "GoldMetal", 8)
