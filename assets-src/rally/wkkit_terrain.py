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


def crag(m, p, radii, seed=0, n=9, mat=None, cap_depth=None):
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
    return puff(m, (x+.09*w, y-.08*b, z+.963*h), (1.045*w, b, cap_depth or .341*h),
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


def sapling(m, p, h, seed, facing=-pi/2, small=False):
    """Drooping, staggered fans with spiral lights and a folded brass star."""
    start = len(m.verts)
    m.cyl((0, 0, .37*h), .045*h, .74*h, "SplitBark", n=6)
    for tier in range(3):
        z, r = h*(.234+.216*tier), h*(.335-.081*tier)
        phase = seed+2.4*tier
        m.profile((0, 0, z), [(0, r*.76), (.33*h, .037*h)], "FirDark", 8)
        count = 4 if small else 5
        for j in range(count):
            a = phase+tau*j/count
            d._bough(m, a, r, z+.032*h*sin(j*5.6+tier), r*.69, .199*h, j+7*tier, False)
    path = []
    lights = 18 if small else 26
    for j in range(lights+1):
        t = j/lights
        path.append(d.radial(seed+t*2.44*tau, h*(.34-.232*t), h*(.226+.565*t)))
        m.bead(path[-1], h*.032, d.BRIGHTS[j%4])
    d.wire(m, path, .008*h, "Brass")
    d.star(m, (0, 0, .995*h), .115*h, angle=facing)
    d.turned(m, start, p, 0)


def embankment(asset, tall=False, corner=False):
    """Distances are from the left verge. All end profiles match their mates."""
    root = c.new_root(asset)
    m = Mesh()
    # The first twelve centimetres climb only a centimetre. The snow
    # runs onto the verge without an upright lip or a cut end at the road.
    profile = [(0, 0), (.12, .011), (.302, .063), (.466, .135),
               (.8, .251), (1.2, .401), (1.62, .59), (1.98, .826)]
    if tall:
        profile += [(2.29, 1.22), (2.58, 1.83), (2.81, 2.81), (3.31, 3.59),
                    (3.79, 4.88), (4.26, 6.06), (4.51, 7.08), (4.36, 7.41),
                    (3.96, 7.45), (3.48, 7.34), (3.12, 7.49), (2.99, 7.86),
                    (3.15, 8.23), (3.51, 8.6), (4.22, 8.88), (5.1, 9.08),
                    (5.94, 9.23), (6.6, 9.2), (7.058, 8.99), (7.316, 8.54),
                    (7.362, 7.969), (7.233, 7.513), (6.867, 7.176), (6.667, 6.346),
                    (6.579, 5.289), (6.789, 3.831), (7.01, 2.536), (7.291, 1.712)]
    else:
        profile += [(2.39, 1.23), (2.86, 1.57), (3.46, 1.83), (4.05, 2.01),
                    (4.66, 2.46), (5.02, 3.04), (5.44, 3.52), (6, 3.81),
                    (6.473, 3.95), (6.84, 3.88), (7.036, 3.72), (7.153, 3.41),
                    (7.118, 2.972), (6.986, 2.452), (7.035, 1.861), (7.291, 1.296)]
    profile += [(7.507, .884), (7.612, .58), (7.63, .324), (7.553, .122), (7.34, 0)]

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
            # Soften the lee slope without changing either mating profile.
            if u<.302:
                u += .079*sin(i*pi/32)**2*(.5+.5*cos(3.71*y))
            if u>6.47 and z>1.27:
                u += .128*weight*sin(y*1.72+.894*z)
            row.append(location(u, y, z+weight*wave))
        rows.append(row)
    m.stack(rows, "Powder", caps=False)
    # Small ice crystals catch light above the lip, following actual loft vertices.
    for i in range(13):
        a = 3+2*i
        b = (19 if tall else 12)+(i*5)%4
        x, y, z = rows[a][b]
        d.glint(m, (x-.025, y, z+.039), .083+.034*cos(4*i))
    # Press curled wind ripples into both slopes, following the actual
    # station contours. Pale blue troughs sit under soft raised white lips.
    for j, band in enumerate((6, 8, 10, 12, 14, 16, 18, 20, 22)):
        if corner and j in (5, 8):
            continue
        first = 1+(j*7)%21
        if tall and band>14:
            band += 9
        lip, shade = [], []
        for local in range(11):
            row = rows[first+local]
            a, b = row[band:band+2]
            f = local/10
            swell = sin(pi*f)
            t = .21+.46*f+.102*sin(j+7*f)
            def at(delta, lift):
                return tuple(u+(v-u)*(t+delta)+(.014+lift if axis==2 else 0)
                             for axis, (u, v) in enumerate(zip(a, b)))
            ridge = at(.08*swell, .066*swell)
            lip.append([at(-.09*swell-.013, 0), ridge])
            shade.append([ridge, at(.273*swell+.016, 0)])
        d.strip(m, lip, "Powder")
        d.strip(m, shade, "WindCrust")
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
            (2.47, -2.67, .48, .87, .894, 1.791), (1.97, -1.96, .431, .54, .49, .941),
            (2.74, 2.772, .667, 1.031, .884, 1.854), (2.183, 2.069, .515, .555, .521, .987),
            (3.91, .639, 1.24, .937, .967, 1.861))):
        crag(m, location(u, y, z), (w, b, h), j+.13, 8, "DuskSlate" if j%2 else "BlueGranite", .268+.103*h)
    if tall:
        for j in range(5):
            y = -2.8+j*1.39
            crag(m, location(3.67, y, 1.61), (1.04, 1.09, 2.62+.66*cos(j*2.4)), j+.81)
        for j in range(13):
            fang(m, location(3.41+.107*sin(j), -3.3+.55*j, 7.93),
                 .86+.72*(1+sin(j*4.3)), .096+.082*cos(2.4*j)**2, j)
    for j, (u, y) in enumerate(((1.557, -3.26), (1.427, 2.761), (1.742, .052), (1.566, -1.37))):
        z = .417+(u-1.5)*.46
        d.rushes(m, location(u, y, z), 1.031+.167*sin(j), j)
        puff(m, location(u, y, z+.105), (.263, .344, .224), j, 9)
    for j in range(3):
        u, y, z, h = ((2.59, -.986, 1.363, 2.575), (3.18, 1.435, 1.472, 1.392),
                      (4.86, -2.66, 2.667, 1.993))[j]
        if tall:
            u, z = ((2.219, 1.077), (2.127, .89), (2.071, .801))[j]
        if corner and j==2:
            u, y, z, h = 4.736, -1.769, 2.658, 1.513
        sapling(m, location(u, y, z), h, j+.77, small=corner or j==1)
    # Wind has scoured the dark rock on the lee side. Nest rushes and
    # little pillow drifts in the hollows so they catch raking light.
    if not corner:
        for j, y in enumerate((-2.158, 1.663)):
            reach = 6.882 if tall else 6.973
            height = (4.88 if tall else 2.433)+.533*j
            crag(m, location(reach, y, .179), (.518, 1.368, height), j+2.74, 9, "DuskSlate", .529)
            d.rushes(m, location(7.249, y-.844, 1.096), 1.052, j+.59, 7)
        for j, (y, width, z) in enumerate(((-2.969, .754, .729), (-.313, 1.166, 1.342),
                                            (1.031, .811, .977), (3.027, .785, .841))):
            u = 7.218
            crown = puff(m, location(u, y, z), (.352, width, .64+.13*sin(j)), j, 9)
            d.glint(m, crown[5][0], .112)
    for j, (band, i) in enumerate(((7, 5), (9, 18), (12, 24), (15, 7), (16, 21))):
        if tall and band>12:
            band += 8
        x, y, z = rows[i][band]
        crown = puff(m, (x, y, z+.023), (.536, .632, .291+.085*sin(j*3.7)), j, 8 if corner else 9)
        d.glint(m, crown[5][j], .112+.026*cos(j))
        if j in (1, 3):
            d.rushes(m, (x, y, z+.072), .664 if j==3 else 1.016, j+.341, 7)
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
                     for r, h in ((1.247, .014), (1.065, .051),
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
                    tracks.colors.append("Powder" if band<2 else "SnowPrint")
                    tracks.smooth.append(True)
        tracks.faces.append(tuple(range(len(tracks.verts)-12, len(tracks.verts))))
        tracks.colors.append("SnowPrint")
        tracks.smooth.append(True)
        for t in (-.092, -.029, .089):
            d.patch(tracks, [point(a, t+b, -.051) for a, b in c.rounded(.112, .022, 0)],
                    "WindCrust")
    tracks.emit("BootTracks", root)


c.define("RiftSlate", "211F2C", .93, coat=0)


def buttress(m, x, y, base, w, b, h, seed, mat, load=.42, lean=0, crack=False):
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
        if crack:
            # Cut a recessed V into the exposed facet. Jog the fissure at
            # the bedding planes and narrow it near the foot of the slab.
            edge = 5 if sin(seed)>.07 else 6
            a, b0 = row[edge:edge+2]
            centre = .506+.178*sin(seed+i*2.47)
            gap = (.019, .077, .058, .096)[i]
            notch = []
            for delta, depth in ((-gap, 0), (0, .177), (gap, 0)):
                notch.append(tuple(p+(q-p)*(centre+delta)+(depth if axis==1 else 0)
                                   for axis, (p, q) in enumerate(zip(a, b0))))
            row[edge+1:edge+1] = notch
        rows.append(row)
    first = len(m.faces)
    m.stack(rows, ["DuskSlate", mat, mat], smooth=h>6, caps=False)
    if crack:
        for band in range(3):
            at = first+band*len(rows[0])+edge+1
            m.colors[at:at+2] = ["RiftSlate"]*2
    return puff(m, (x+.127*w*sin(seed)+lean, y-.19*b, base+h+.054+pitch*lean),
                (w*1.119, b*1.146, load), seed, 12, .615, pitch)


def chute(m, line, seed):
    """A rolled runnel of snow following the steps down to a splayed fan."""
    rows = []
    for j, (x, y, z, w, depth) in enumerate(line):
        row = []
        for u, v in c.circle(12):
            lip = 1+.083*sin(4*u+j*.94+seed)+.034*cos(5*v-1.83*j)
            row.append((x+u*w*lip, y+v*depth*lip, z+.11*w*u*sin(seed+j)))
        rows.append(row)
    m.stack(rows, "Powder")
    for i in (1, 4, 7):
        x, y, z, w, depth = line[i]
        puff(m, (x+.28*w*sin(i+seed), y-.29*depth, z),
             (.964*w, depth, .357+.109*cos(i)), seed+i, 10)
        d.glint(m, rows[i][8], .107)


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
        cap = buttress(m, x, y, low, w, b, high-low, seed, SLATE[(i*3)%5],
                       .39+.18*cos(seed)**2, lean, crack=True)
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

    # The two catchments start on different shelves. Both pass behind
    # the cable and widen as they hit the broken rock at the toe.
    chute(m, ((-5.22, -3.03, 1.52, .52, .317), (-5.15, -3.13, 1.82, 1.011, .445),
              (-5.02, -2.902, 2.154, .908, .612), (-5.09, -2.489, 2.747, .582, .416),
              (-5.214, -2.575, 3.405, .644, .517), (-5.336, -2.367, 3.722, .594, .497),
              (-5.461, -1.635, 4.106, .443, .519), (-5.35, -1.468, 4.542, .369, .342),
              (-5.217, -1.512, 5.237, .297, .284), (-5.103, -1.531, 5.781, .206, .233)), .71)
    chute(m, ((2.96, -2.98, .696, .813, .412), (3.012, -3.017, 1.086, 1.143, .556),
              (3.037, -2.748, 1.417, .926, .641), (3.279, -2.231, 2.114, .511, .422),
              (3.224, -2.233, 2.978, .432, .465), (3.131, -2.346, 3.53, .563, .378),
              (2.869, -1.926, 3.838, .471, .502), (2.626, -1.751, 4.293, .341, .326),
              (2.793, -1.894, 5.069, .288, .283), (3.018, -1.749, 5.73, .344, .35),
              (3.292, -1.363, 6.478, .219, .287)), 2.41)

    # The lower limbs and trunks penetrate their individual shelves.
    for i, (x, y, z, h) in enumerate(((-6.56, -2.075, 3.01, 2.34),
                                      (5.38, -1.98, 4.21, 2.07),
                                      (.143, -1.17, 5.919, 1.726))):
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
