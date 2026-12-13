"""Terrain shared forms. Local Z is up. All dimensions are in metres."""
from math import cos, sin, pi, tau, copysign, sqrt
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh

SLATE = ("DuskSlate", "BlueGranite", "SlateRock", "SmokeStone", "BlueGranite")
for key, rgb in (("DuskSlate", "343546"), ("BlueGranite", "48516A"), ("SmokeStone", "645B67"),
                 ("CairnStone", "817780"), ("ArchStone", "A17E6B"), ("MoonStone", "897478"),
                 ("KeyLimestone", "DDBB91"), ("RiverStone", "675861")):
    c.define(key, rgb, .84, coat=.04)
for key, rgb in (("PitchTimber", "53292A"), ("SpicedOak", "98412A"), ("SplitBark", "82442C"),
                 ("FirPlank", "C67C43"), ("HeartWood", "EEAF66"), ("CranberryWood", "AF182D"),
                 ("HoneyPlank", "AD5F36"), ("WornPlank", "D18D55")):
    c.define(key, rgb, .69, coat=.17)
c.define("SledIron", "293040", .63, .77, .13)
c.define("LampAmber", "FFB346", .14, coat=.89, glow=2.1, alpha=.57)
c.define("SnowPrint", "90B4D9", .91, coat=0)
c.define("BlueIce", "319CDB", .19, coat=.92)
c.define("MilkIce", "D7F9FF", .23, coat=.76)
c.define("DeepIce", "14588F", .18, coat=.95)
c.define("CascadeIce", "4CBFFF", .1, coat=1, alpha=.43)
c.define("Aurora", "4CEAFF", .18, glow=2.8)
c.define("IceVein", "91EAFF", .19, coat=.8)


def soft(v, power):
    return copysign(abs(v)**power, v) if abs(v) > 1e-9 else 0


def puff(m, p, radii, seed=0, n=12, power=.78, pitch=0, grade=0):
    """Rolled undercut and a wind-loaded crest. Radii include the lower lip."""
    x, y, z = p
    w, b, h = radii
    rows = []
    # The exposed rim sags in broad lobes. Ease the relief out before the
    # top ring so the crown closes on a plane even on pitched supports.
    for f, lift in ((.52, -.91), (.846, -.728), (.982, -.368), (.998, .089),
                    (.887, .56), (.61, .872), (.268, 1)):
        row = []
        for a, v in c.circle(n):
            ripple = sin(seed+4*a+2*v)+.57*cos(5*v-3*a+2*seed)
            weight = (1-lift*lift)**.5
            u = w*(soft(a, power)*f*(1+.056*ripple)+.129*(1-f)*sin(seed))
            t = b*(soft(v, power)*f*(1+.039*ripple)-.119*(1-f))
            sag = .142*ripple*weight*(1-.59*lift)
            row.append((x+u, y+t, z+grade*t+pitch*u+h*(lift+sag)))
        rows.append(row)
    m.stack(rows, "Powder")
    return rows


def wind_mark(m, rings, start, count, lift):
    """A tapering line of compressed snow just above two adjacent contours."""
    strip = []
    for j in range(count):
        f = j/(count-1)
        width = .016+.157*sin(pi*f)
        a, b = [ring[(start+j) % len(ring)] for ring in rings]
        strip.append([tuple(u+(v-u)*(.25+.41*f+s*width)+(lift if k==2 else 0)
                            for k, (u, v) in enumerate(zip(a, b))) for s in (1, -1)])
    d.strip(m, strip, "WindCrust")


def crag(m, p, radii, seed=0, n=9, mat=None):
    """Broken planes, pitched top and one continuous cap over the shoulder."""
    x, y, z = p
    w, b, h = radii
    slope = .14*sin(3.2*seed+.43)
    rows = []
    for scale, level in ((.85, 0), (1, .33), (.91, .746), (.64, .94)):
        row = []
        for i, (u, v) in enumerate(c.circle(n, seed)):
            r = scale*(1+.104*sin(i*3.81+seed))
            dx = w*(soft(u, .8)*r+level*.112)
            dz = level*(h*(1+.063*cos(i*5+seed))+slope*dx*h/w)
            row.append((x+dx, y+b*(r*v-.073*level), z+dz))
        rows.append(row)
    m.stack(rows, mat or SLATE[int(seed*3) % len(SLATE)], smooth=False)
    return puff(m, (x+.09*w, y-.08*b, z+.963*h), (1.045*w, b, .341*h),
         seed, n+3, .75, slope*h/w)


def fang(m, p, length, radius, seed=0, mat="IceGlass"):
    """A fluted root, tapered shaft and a slightly off-axis melted tip."""
    x, y, z = p
    m.stack([[(x+radius*(r*u+.24*t*sin(seed)), y+radius*r*v,
               z-length*t) for u, v in c.circle(6, seed)]
             for t, r in ((-.08, .78), (.105, 1), (.32, .68), (.76, .32), (1, .052))], mat)


def lantern(m, p, size):
    d.lantern(m, p, size, "LampAmber")
    x, y, z = p
    puff(m, (x, y, z+1.045*size), (.417*size, .412*size, .169*size), y, 8)


def festoon(m, a, b, sag, count, radius=.104, warm=False, fir=False):
    """Suspended cable with crimped sockets. Optional evergreen bundles."""
    path = []
    for i in range(count+1):
        t = i/count
        x, y, z = [u+(v-u)*t for u, v in zip(a, b)]
        path.append((x, y, z-4*t*(1-t)*sag))
    d.wire(m, path, radius*(1.12 if fir else .236), "FirDark" if fir else "SledIron", 5 if fir else 4)
    colors = ("Bulb", "Honey", "Bulb", "Flame") if warm else d.BRIGHTS
    for i, (x, y, z) in enumerate(path):
        if fir and i:
            px, py, pz = path[i-1]
            d.jewel(m, (px, py, pz-radius),
                    [((x+px)*.5+u*radius*1.65, (y+py)*.5, (z+pz)*.5+v*radius*1.74)
                     for u, v in c.circle(5)], (x, y, z+radius),
                    "Fir" if i % 2 else "PineTips")
        if i == count:
            continue
        if not fir:
            m.rod((x, y, z), (x, y, z-radius*1.04), .43*radius, "Brass", 5)
        m.ball((x, y, z-1.56*radius), (radius, radius, 1.27*radius), colors[i % 4], 6, 2)


def fit(m, low, high):
    """Fit a free-standing sculpture to a known scatter envelope."""
    spans = [(min(v), max(v)) for v in zip(*m.verts)]
    m.verts = [tuple(a+(x-u)*(b-a)/(v-u) for x, (u, v), a, b in zip(pt, spans, low, high))
               for pt in m.verts]


def drift(asset, length=6, inner=None):
    """Vary the crest, toe and two shoulders independently along the wind."""
    m = Mesh()
    radius = (inner or 0)+1.1
    span = radius*pi/2 if inner else length
    rows = []
    stations = 44 if inner else 40
    for i in range(stations+1):
        t = i/stations
        fade = sqrt(1-min(.99, max(0, 1-6.2*min(t, 1-t)))**2)
        crest = .786+.108*sin(15*t)+.083*cos(26*t)+.032*sin(38*t)
        row = []
        for j in range(17):
            a = pi*j/16
            f = -cos(a)
            wave = .087*sin(19*t+3*f)+.041*sin(34*t-5*f)
            shoulder = f*(1.018+wave)+.193*sin(17*t)*(1-f*f)
            h = .143+(.89+wave)*crest*sin(a)**.84
            row.append(((t-.5)*span, fade*shoulder, fade*h))
        rows.append([(row[0][0], -.83*fade, 0)]+row+[(row[0][0], .82*fade, 0)])
    m.stack(rows, "Powder", caps=False)

    # Large, asymmetrically loaded crests spill alternately down each side.
    # Sample each glint on the actual fold so it doesn't float off the drift.
    for i, (t, lean, z, reach) in enumerate((
            (.144, -.32, .493, .127), (.326, .35, .526, .144),
            (.517, -.258, .559, .173), (.719, .287, .447, .152),
            (.856, -.28, .482, .127))):
        x = (t-.5)*span
        sign = 1 if lean>0 else -1
        crown = puff(m, (x, lean, z), (span*reach, .779, z), i+.4, 16, .9)
        puff(m, (x-.135, .868*sign, .218), (.583, .346, .25), i+1, 11)
        start = 1 if sign>0 else 9
        wind_mark(m, crown[4:6], start, 7, .011)
        for j in range(3):
            a, b, h = crown[5][start+2*j+1]
            d.glint(m, (a, b, h+.018), .069+.023*cos(i*4+j*2.7))
    for i, t in enumerate((.245, .625, .81)):
        x = (t-.5)*span
        s = 1 if i == 2 else -1
        crag(m, (x, 1.023*s, 0), (.382, .314, .545+.102*sin(i*3.8)), i+.43, 7)
        if i != 2:
            d.sprig(m, (x+.164, -1.058, .218), .41, -.49)
            for k in range(3):
                d.bead(m, (x+.22+.087*k, -1.208, .354+.064*sin(k*3.9)), .063, "Berry")
    for i in range(4):
        end = 10+i*9
        band = 5 if i%2 else 12
        # Increasing station X crossed with increasing shoulder Y faces up.
        wind_mark(m, list(zip(*rows))[band:band+2], end-7, 8, .009)
    if inner:
        # From tangential X to radial Y reverses winding.
        m.verts = [((radius+y)*cos(pi/4+x/radius), (radius+y)*sin(pi/4+x/radius), z)
                   for x, y, z in m.verts]
        m.faces = [f[::-1] for f in m.faces]
    a, b = (3.521, 3.521) if inner else (length/2, 1.1)
    fit(m, (-a, -b, 0), (a, b, 1))
    m.emit("WindDrift", c.new_root(asset))


def sapling(m, p, h, seed, facing=-pi/2):
    """Drooping, staggered fans with spiral lights and a folded brass star."""
    start = len(m.verts)
    m.cyl((0, 0, .37*h), .045*h, .74*h, "SplitBark", n=6)
    for tier in range(3):
        z, r = h*(.234+.216*tier), h*(.335-.081*tier)
        phase = seed+2.4*tier
        m.profile((0, 0, z), [(0, r*.76), (.33*h, .037*h)], "FirDark", 8)
        for j in range(5):
            a = phase+tau*j/5
            d._bough(m, a, r, z+.032*h*sin(j*5.6+tier), r*.69, .199*h, j+7*tier, False)
    path = []
    for j in range(27):
        t = j/26
        path.append(d.radial(seed+t*2.44*tau, h*(.34-.232*t), h*(.226+.565*t)))
        m.bead(path[-1], h*.032, d.BRIGHTS[j%4])
    d.wire(m, path, .008*h, "Brass")
    d.star(m, (0, 0, .995*h), .115*h, angle=facing)
    d.turned(m, start, p, 0)


def embankment(asset, tall=False, corner=False):
    """Distances are from the left verge. All end profiles match their mates."""
    root = c.new_root(asset)
    m = Mesh()
    profile = [(0, 0), (.049, .117), (.173, .204), (.414, .239),
               (.8, .303), (1.2, .423), (1.62, .59), (1.98, .826)]
    if tall:
        profile += [(2.29, 1.22), (2.58, 1.83), (2.81, 2.81), (3.31, 3.59),
                    (3.79, 4.88), (4.26, 6.06), (4.51, 7.08), (4.36, 7.41),
                    (3.96, 7.45), (3.48, 7.34), (3.12, 7.49), (2.99, 7.86),
                    (3.15, 8.23), (3.51, 8.6), (4.22, 8.88), (5.1, 9.08),
                    (6.13, 9.23), (6.87, 9.2), (7.37, 8.99), (7.6, 8.54)]
    else:
        profile += [(2.39, 1.23), (2.86, 1.57), (3.46, 1.83), (4.05, 2.01),
                    (4.66, 2.46), (5.02, 3.04), (5.44, 3.52), (6, 3.81),
                    (6.65, 3.95), (7.18, 3.88), (7.49, 3.72), (7.6, 3.41)]
    profile += [(7.63, profile[-1][1]-.41), (7.59, .25), (7.34, 0)]

    def location(u, y, z):
        if corner:
            a = (4-y)*pi/16
            return (17-(8-u)*cos(a), -(8-u)*sin(a), z)
        return (9+u, y, z)

    rows = []
    for i in range(33):
        y = i*.25-4
        row = []
        for u, z in profile:
            weight = sin(pi*i/32)**2*min(1, z/1.52)
            wave = .306*sin(y*1.52+u*.943)+.152*cos(y*2.59-u*1.65)+.093*sin(4.2*y+u)
            row.append(location(u, y, z+weight*wave))
        rows.append(row)
    m.stack(rows, "Powder", caps=False)
    # Small ice crystals catch light above the lip, following actual loft vertices.
    for i in range(13):
        a = 3+2*i
        b = (19 if tall else 12)+(i*5)%4
        x, y, z = rows[a][b]
        d.glint(m, (x-.025, y, z+.039), .083+.034*cos(4*i))
    # Replace four columns of the toe with fitted tread depressions. Keep
    # the slope's exact boundary positions, including the quarter turn.
    tracks = Mesh()
    stride = len(profile)
    removed = {i*stride+j for i in range(32) for j in range(2, 6)}
    for k in sorted(removed, reverse=True):
        for data in (m.faces, m.smooth, m.colors):
            del data[k]
    # Discard unreferenced interior samples before export.
    used = sorted({v for face in m.faces for v in face})
    indices = {v: i for i, v in enumerate(used)}
    m.verts = [m.verts[v] for v in used]
    m.faces = [tuple(indices[v] for v in face) for face in m.faces]
    m.emit("Cornice" if tall else "WindwardSlope", root)

    m = Mesh()
    for j, (u, y, z, w, b, h) in enumerate((
            (2.55, -2.67, .55, .74, .894, 1.28), (1.97, -1.96, .5, .46, .49, .62),
            (2.94, 2.85, .74, .915, .836, 1.17), (2.183, 2.069, .633, .452, .43, .623),
            (3.91, .639, 1.24, .783, .85, 1.159))):
        crag(m, location(u, y, z), (w, b, h), j+.13)
    if tall:
        for j in range(5):
            y = -2.8+j*1.39
            crag(m, location(3.67, y, 1.61), (1.04, 1.09, 2.62+.66*cos(j*2.4)), j+.81)
        for j in range(13):
            fang(m, location(3.41+.107*sin(j), -3.3+.55*j, 7.93),
                 .86+.72*(1+sin(j*4.3)), .096+.082*cos(2.4*j)**2, j)
    for j, (u, y) in enumerate(((1.62, -2.673), (1.53, 2.47), (2.04, -.06), (1.61, -1.09))):
        z = .417+(u-1.5)*.46
        d.rushes(m, location(u, y, z), .739+.143*sin(j), j)
        puff(m, location(u, y, z+.105), (.263, .344, .224), j, 9)
    for j in range(3 if not corner else 2):
        u, y, z, h = ((2.51, -1.16, 1.312, 2.106), (2.92, 1.62, 1.412, 1.51),
                      (4.86, -2.66, 2.667, 1.846))[j]
        if tall:
            u, z = ((2.219, 1.077), (2.127, .89), (2.071, .801))[j]
        sapling(m, location(u, y, z), h, j+.77)
    m.emit("LitFirsAndScree", root)

    def surface(u, y):
        j = next(i for i, p in enumerate(profile) if p[0] > u)
        i = int((y+4)*4)
        t = (u-profile[j-1][0])/(profile[j][0]-profile[j-1][0])
        f = (y+4)*4-i
        return sum((1-abs(t-b))*(1-abs(f-a))*rows[i+a][j-1+b][2]
                   for a in (0, 1) for b in (0, 1))

    # Outline starts on the left of the rounded toe, narrows at the
    # instep and ends at the inside edge. Mirror the twist at each step.
    sole = ((-.113, -.137), (-.078, -.176), (0, -.19), (.078, -.176),
            (.113, -.137), (.102, -.018), (.081, .133), (.063, .166),
            (0, .171), (-.063, .166), (-.081, .133), (-.102, -.018))
    for n in range(16):
        i = 2*n
        y = -3.75+.5*n
        side = (-1)**n
        u = .854+.15*sin(pi*y/4)+side*.104
        def point(a, b, h):
            x, t = u+a+.112*side*b, y+b
            return location(x, t, surface(x, t)+h)
        rim = rows[i][2:7]+[rows[i+1][6]]+rows[i+2][6:1:-1]+[rows[i+1][2]]
        rings = [rim]+[[point(a*r, b*r, h) for a, b in sole]
                     for r, h in ((1.26, .017), (1.119, .044), (.98, .025),
                                  (.899, -.047), (.796, -.068))]
        start = len(tracks.verts)
        tracks.verts.extend(v for ring in rings for v in ring)
        for band in range(len(rings)-1):
            for j in range(12):
                a = start+12*band+j
                b = start+12*band+(j+1)%12
                quad = (a, b, b+12, a+12)
                if band == 0:
                    # Where the wandering toe approaches a cell edge, take
                    # the diagonal that keeps both triangles upward facing.
                    def area(i, j, k):
                        p, q, r = (tracks.verts[v] for v in (i, j, k))
                        return (q[0]-p[0])*(r[1]-p[1])-(r[0]-p[0])*(q[1]-p[1])
                    options = [(quad[:3], (a, b+12, a+12)), ((a, b, a+12), quad[1:])]
                    pair = max(options, key=lambda pair: min(area(*tri) for tri in pair))
                    tracks.faces.extend(pair)
                    tracks.colors.extend(("Powder", "Powder"))
                    tracks.smooth.extend((True, True))
                else:
                    tracks.faces.append(quad)
                    tracks.colors.append("Powder" if band<3 else "SnowPrint")
                    tracks.smooth.append(True)
        tracks.faces.append(tuple(range(start+60, start+72)))
        tracks.colors.append("SnowPrint")
        tracks.smooth.append(True)
        for t in (-.092, -.029, .089):
            d.patch(tracks, [point(a, t+b, -.051) for a, b in c.rounded(.112, .022, 0)],
                    "WindCrust")
    tracks.emit("BootTracks", root)


def buttress(m, x, y, base, w, b, h, seed, mat, load=.42, lean=0):
    """Slant a broken bed along its strike. The brow projects over a dark toe."""
    pitch = .228*sin(seed*2.17)
    rows = []
    for i, (scale, t, reach) in enumerate(((.76, 0, .11), (.91, .24, .044),
                                            (1, .815, -.12), (.835, 1, -.087))):
        row = []
        for j, (a, v) in enumerate(c.circle(8, .202+.149*cos(seed))):
            f = scale*(1+.137*cos(seed+j*2.68)+.064*sin(i*3.3-j))
            dx = w*(soft(a, .55)*f+.173*t*sin(seed))+lean*t
            z = base+t*(h+pitch*dx+.149*sin(j*3.64+seed))
            row.append((x+dx, y+b*(soft(v, .55)*f+reach), z))
        rows.append(row)
    m.stack(rows, ["DuskSlate", mat, mat], smooth=h>6, caps=False)
    return puff(m, (x+.127*w*sin(seed)+lean, y-.19*b, base+h+.054+pitch*lean),
                (w*1.119, b*1.146, load), seed, 12, .615, pitch)


def split(m, start, seed):
    """Follow two adjacent rock facets down from the lip into the joint."""
    # The darker sliver lies directly on the two front planes of the slab.
    rows = []
    for ring in (2, 1, 0):
        offset = start+8*ring
        a, b = m.verts[offset+5:offset+7]
        centre = .421+.269*sin(seed+ring*2.4)
        rows.append([(a[0]+(b[0]-a[0])*t, a[1]+(b[1]-a[1])*t-.012,
                      a[2]+(b[2]-a[2])*t) for t in (centre+.031, centre-.031)])
    d.strip(m, rows, "DuskSlate")


def cliff(asset, corner=False):
    m = Mesh()
    # Broken ridgeline. Shoulders die away at different heights on either side.
    for i, (x, w, h, lean) in enumerate(((-6.09, 1.73, 6.13, .57),
            (-4.15, 1.97, 9.05, -.42), (-2.39, 1.68, 11.38, .69),
            (-.29, 1.64, 9.89, -.52), (1.91, 1.89, 7.92, .34),
            (4.28, 1.71, 10.44, -.79), (6.18, 1.59, 7.11, -.59))):
        buttress(m, x, 1.19+.27*sin(i), 0, w, 1.62, h, i+.24,
                 SLATE[(i+1)%5], .668, lean)

    # Outcrops overlap the joints behind them. Vary both the bedding thickness
    # and setback, leaving accessible snow shelves on three separate levels.
    # Centre X, depth Y, bottom, top, half width, half depth, horizontal shear.
    beds = (
        (-6.13, -.94, 0, 3.23, 1.61, 1.52, -.29),
        (-3.48, -.69, 0, 3.52, 1.86, 1.49, .39),
        (-.55, -1.23, 0, 2.05, 2.38, 1.45, .16),
        (2.45, -.73, 0, 3.47, 1.64, 1.37, -.37),
        (5.55, -.92, 0, 2.63, 2.15, 1.56, .38),
        (-6.12, -.14, 2.19, 5.72, 1.54, 1.44, .58),
        (-3.24, -.27, 2.46, 5.38, 1.64, 1.05, .42),
        (-.62, -.62, 1.52, 4.16, 1.68, 1.46, -.31),
        (1.71, -.51, 2.22, 5.07, 1.52, 1.24, .52),
        (4.78, -.68, 1.86, 4.29, 2.16, 1.62, .26),
        (6.59, .017, 1.73, 5.41, 1.18, 1.12, -.37),
        (-4.49, -.31, 4.75, 7.79, 2.13, 1.67, .23),
        (-1.33, -.089, 3.21, 6.27, 1.66, 1.52, .68),
        (1.27, .187, 3.83, 7.13, 1.64, 1.27, -.38),
        (4.14, .088, 3.79, 6.69, 1.89, 1.32, -.44),
        (5.23, -.016, 5.42, 8.12, 1.48, 1.61, -.72),
        (-3.28, .052, 6.49, 9.49, 1.69, 1.51, .78),
        (-1.05, .245, 5.76, 8.66, 1.42, 1.83, -.29),
        (2.83, .518, 6.39, 8.78, 1.47, 1.43, .51))
    for i, (x, y, low, high, w, b, lean) in enumerate(beds):
        seed = i*2.243+.859
        start = len(m.verts)
        cap = buttress(m, x, y, low, w, b, high-low, seed, SLATE[(i*3)%5],
                       .39+.18*cos(seed)**2, lean)
        split(m, start, seed)
        if i in (0, 2, 5, 7, 9, 11, 12, 14, 15, 16, 18):
            for j in range(5):
                t = .09+j*.44
                a, b = cap[2][8+int(t):10+int(t)]
                root = tuple(u+(v-u)*(t%1) for u, v in zip(a, b))
                fang(m, root, .51+1.29*sin(j*1.86+seed)**4,
                     .117+.102*cos(j*2.41+seed)**2, seed+j,
                     "IceVein" if j%3==1 else "IceGlass")
        elif i%2:
            a, t, z = cap[3][8+i%3]
            puff(m, (a, t+.122, z), (w*.49, .497, .418), seed, 10)

    for i, (x, w, h) in enumerate(((-7, .93, .72), (-5.77, 1.16, 1.78),
            (-4.11, .72, .84), (-2.86, 1.13, 1.14), (-1.37, .753, .62),
            (.04, 1.24, 1.22), (1.68, .94, 1.63), (3.35, 1.24, .951),
            (4.94, .76, .72), (6.32, 1.21, 1.42))):
        crown = crag(m, (x, -2.372+.25*cos(i*3.86), 0), (w, w*.79, h), i, 8)
        d.glint(m, crown[5][8], .091+.039*cos(i))
        if i%2:
            crag(m, (x-.61*w, -2.957, 0), (.457, .462, .586), i+.22, 6)

    # The lower limbs and trunks penetrate their individual shelves.
    for i, (x, y, z, h) in enumerate(((-6.56, -2.075, 3.21, 2.34),
                                      (5.38, -1.98, 4.21, 2.07),
                                      (.143, -1.17, 6.081, 1.726))):
        sapling(m, (x, y, z), h, i*1.53+.7, facing=0)

    # A warm watch light sits on a projecting shelf.
    buttress(m, -3.34, -2.165, 2.491, 1.864, 1.038, 1.424, 1.43, "SlateRock")
    m.cyl((-3.34, -2.777, 4.17), .514, .633, "SledIron", n=9)
    lantern(m, (-3.34, -2.777, 4.469), 1.437)
    d.bow(m, (-3.34, -3.267, 4.382), .518)
    for side in (-1, 1):
        d.sprig(m, (-3.34+side*.48, -2.919, 4.316), .65, 0 if side>0 else pi)
        for j in range(3):
            m.bead((-3.34+side*(.565+.136*j), -3.073, 4.503+.069*sin(j*4)), .094, "RubyGlass")
    anchors = [(-5.82, -2.671, 6.919), (-2.639, -2.615, 8.118),
               (2.119, -2.768, 7.027), (5.624, -2.559, 7.676)]
    for i, (x, y, z) in enumerate(anchors):
        m.rod((x, .42, z), (x, y, z), .103, "SledIron", 7)
        m.bead((x, y, z), .19, "Brass")
        d.bow(m, (x, y-.108, z), .603)
        if i:
            festoon(m, anchors[i-1], anchors[i], 1.272, 10, .138)
    for i in (1, 2):
        x, y, z = anchors[i]
        m.rod((x, y-.13, z), (x, y-.13, z-1.056), .043, "GoldMetal")
        d.star(m, (x, y-.13, z-1.37), .595, angle=0)
    fit(m, (-8, -3, 0), (8, 3, 12))
    if corner:
        # Preserve 16 m along the midline and 6 m between the radial edges.
        radius = 32/pi
        m.verts = [((radius-y)*sin(x/radius),
                    -(radius-y)*cos(x/radius), z) for x, y, z in m.verts]
        a, b = [(min(v)+max(v))*.5 for v in list(zip(*m.verts))[:2]]
        d.turned(m, 0, (-a, -b, 0), 0)
    m.emit("LanternCrags", c.new_root(asset))
