"""Christmas mechanisms, wrapping paper and road inlays for Workshop Run."""
from math import cos, sin, pi, tau, hypot
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh

c.define("WKAmber", "FF980D", .14, coat=.92, glow=6.8)
c.define("WKTeak", "813622", .47, coat=.32)
c.define("WKLacquerOak", "A94027", .36, coat=.62)
c.define("WKBlue", "82EAFF", .13, coat=.9, glow=2.8)
c.define("WKDepth", "2474AE", .18, .21, .88)
c.define("WKJade", "005449", .3, .26, .7)
c.define("WKFoil", "FFD066", .25, .61, .6)
c.define("WKSignal", "FFBD17", .31, .26, .44, .32)


c.define("WKIceMilk", "CEF9FF", .17, coat=.84, glow=.42)
c.define("WKClearIce", "83DCFF", .055, coat=1, alpha=.46)
c.define("WKSnowCrystal", "FFFFFF", .18, coat=.8)
c.define("WKRedOakPlank", "DC1B31", .36, coat=.5)
c.define("WKGreenOakPlank", "008B59", .4, coat=.45)
c.define("WKHoneyOak", "C57838", .44, coat=.41)


def powder(m, centre, radii, seed=0, n=12, bumps=3):
    """One smooth snow skin. The rim curls under the ledge and sags in
    broad overlapping scallops. Keep the crown quieter than the underside.
    """
    x, y, z = centre
    rx, ry, rz = radii
    n = max(n, 12, bumps*5)
    rows = []
    for w, h, load in ((.36, -.6, .04), (.72, -.745, .68), (.89, -.66, 1),
                       (.977, -.385, 1), (1, .018, .83), (.91, .435, .55),
                       (.725, .766, .26), (.47, .947, .09), (.218, 1, 0)):
        row = []
        for j, (u, v) in enumerate(c.circle(n)):
            t = tau*j/n
            wave = .5+.32*cos(bumps*t+seed)+.18*sin((bumps-1)*t-seed)
            k = w*(1+load*(.115*wave-.062))
            sag = load*(.11-.405*wave*wave)
            row.append((x+rx*k*u, y+ry*k*v, z+rz*(h+sag)))
        rows.append(row)
    m.stack(rows, "Powder")
    for i in range(5):
        p = rows[6][(3*n//4+i-2) % n]
        m.bead(p, min(rx, ry, rz)*(.059+.026*(i % 2)), "WKSnowCrystal", 5)


def ice_teeth(m, radius, z, count, length, glow=False):
    """Paired runs of meltwater. Each pale centre follows the glass tip."""
    for i in range(count):
        angle = tau*i/count+.3+.26*(-1)**i
        u, v = cos(angle), sin(angle)
        h = length*(.78+.22*cos(4.2*i))
        w = .205*radius*(1+.14*sin(2.1*i))
        for core in (False, True):
            rows = []
            for t, k in ((0, .78), (.16, 1), (.42, .76), (.82, .263), (1, .069)):
                f = t*(.9 if core else 1)
                d0 = radius*(1+.128*f)
                r = w*k*(.68 if core else 1)
                rows.append([(d0*u+r*a, d0*v+r*b, z-h*f)
                             for a, b in c.circle(6 if core else 12)])
            m.stack(rows, ("WKBlue" if glow else "WKIceMilk") if core else "WKClearIce")


def hinge(m, name, parent, pivot):
    """Rebase closed-pose vertices once, leaving unit object transforms."""
    m.verts = [(x-pivot[0], y-pivot[1], z-pivot[2]) for x, y, z in m.verts]
    return m.emit(name, parent, pos=pivot)


def inlay(m, points, z, mat):
    """Keep thin foil faces facing up even when mirrored."""
    if sum(points[i-1][0]*y-x*points[i-1][1] for i, (x, y) in enumerate(points)) < 0:
        points = points[::-1]
    d.patch(m, [(x, y, z) for x, y in points], mat, False)


def ribbon(m, path, widths, z, mat):
    """Open XY strip with variable half width and shared bend normals."""
    pairs = []
    for i, (x, y) in enumerate(path):
        a, b = path[max(i-1, 0)], path[min(i+1, len(path)-1)]
        dx, dy = b[0]-a[0], b[1]-a[1]
        k = widths[i]/hypot(dx, dy)
        pairs.append([(x-s*dy*k, y+s*dx*k, z) for s in (1, -1)])
    d.strip(m, pairs, mat)


def lights(m, path, r, offset=0):
    d.wire(m, path, .23*r, "CastIron")
    for i, (x, y, z) in enumerate(path):
        m.ball((x, y, z-.58*r), (r, r, 1.27*r), d.LIGHTS[(i+offset) % 4], 6, 2)


def alert(m, p, r):
    m.profile(p, [(0, r), (.23*r, r), (.32*r, .79*r)], "Gunmetal", 10)
    m.profile(p, [(.27*r, .8*r), (.47*r, .84*r)], "Brass", 10)
    m.profile(p, [(.46*r, .72*r), (1.22*r, .71*r), (1.57*r, .55*r),
                  (1.69*r, .22*r)], "WKAmber", 10)


def flake(m, x, y, z, r, mat="Icing"):
    """Six branching arms of a painted snow crystal."""
    for u, v in c.circle(6, pi/2):
        inlay(m, [(x+r*(u*a-v*b), y+r*(v*a+u*b)) for a, b in
                  ((0, -.063), (.51, -.063), (.716, -.265), (.8, -.18),
                   (.667, -.05), (.93, -.05), (1, 0), (.93, .05), (.667, .05),
                   (.8, .18), (.716, .265), (.51, .063), (0, .063))], z, mat)


def chevron(m, y, width, depth, z, mat, x=0):
    inlay(m, [(x+a*width, y+b*depth) for a, b in
              ((-.5, .13), (0, -.5), (.5, .13), (.5, .5), (0, -.13), (-.5, .5))], z, mat)


def stripes(m, x, y, width, depth, z, count, candy=False):
    """Diagonal warning strip across a full-width threshold."""
    inlay(m, [(x+u, y+v) for u, v in c.rounded(width, depth, .055)], z, "CaneRed" if candy else "Gunmetal")
    pitch = width/(count+.29)
    for i in range(count):
        a = x-width/2+(i+.13)*pitch
        inlay(m, [(a+u*pitch, y+v*depth) for u, v in
                  ((0, -.43), (.55, -.43), (1, .43), (.45, .43))], z+.003, "CaneIvory" if candy else "WKSignal")


def bell(m, p, r):
    m.profile(p, [(h*r, w*r) for h, w in
                 ((0, .81), (.06, 1), (.23, .97), (.36, .72),
                  (1.05, .59), (1.32, .39), (1.4, .14))], "GoldMetal", 9)
    m.bead(p, .31*r, "Brass")
    m.ring((p[0], p[1], p[2]+1.53*r), .19*r, .066*r, "Brass", n=7, sides=4)


c.define("WKMarigoldPaper", "FFA012", .23, .33, 1)
c.define("WKOrchidPaper", "8429D4", .25, .29, .9)
c.define("WKAbsinthePaper", "51BD36", .21, .24, .96)
c.define("WKTurquoiseSilk", "12D2CE", .24, .43, .8)
c.define("WKPlumSilk", "5C175E", .25, .29, .89)
c.define("WKLime", "BDFF42", .17, coat=.9, glow=.64)

PAPER = {"boost": ("WKMarigoldPaper", "RubySilk", "Glow"),
         "spin": ("WKOrchidPaper", "WKTurquoiseSilk", "Sparkle"),
         "sticky": ("WKAbsinthePaper", "WKPlumSilk", "WKLime")}


def gift_seal(m, kind, p, r, wall=False):
    """Enamel medallion. Its top points towards -Y on the lid."""
    start = len(m.verts)
    mat = PAPER[kind][2]
    m.profile((0, 0, 0), [(0, r), (.036, r), (.047, .91*r),
                           (.049, .88*r)], ["Brass", "WKFoil", "Midnight"], 24)
    if kind == "boost":
        bolt = [(-.07, .767), (.448, .767), (.093, .15), (.49, .15),
                (-.316, -.788), (-.111, -.107), (-.499, -.107)]
        inlay(m, [(u*r, v*r) for u, v in bolt], .057, mat)
    elif kind == "spin":
        path = []
        for i in range(41):
            a = 9.64*i/40-.23
            w = r*(.056+.0168*i)
            path.append((w*cos(a), w*sin(a)))
        ribbon(m, path, [r*(.047+.067*i/40) for i in range(41)], .057, mat)
    else:
        # Dripping glaze with unequal rounded ends.
        blob = [(-.669, .281), (-.423, .516), (0, .624), (.49, .499), (.668, .243)]
        for u, v in ((.488, -.223), (0, -.558), (-.488, -.088)):
            blob.extend((u+.175*cos(i*pi/6), v-.175*sin(i*pi/6)) for i in range(7))
            if u > -.4:
                blob.extend([(u-.19, .051), (u-.244, .122), (u-.298, .051)])
        inlay(m, [(u*r, v*r) for u, v in blob], .057, mat)
        m.bead((-.49*r, -.463*r, .056), .106*r, mat, depth=.011)
    x, y, z = p
    for i in range(start, len(m.verts)):
        u, v, w = m.verts[i]
        m.verts[i] = (x+u, y-w, z+v) if wall else (x-u, y-v, z+w)


def gift(asset, kind):
    root = c.new_root(asset)
    paper, silk, _ = PAPER[kind]
    box, lid = Mesh(), Mesh()
    # Single folded shell with a deep lined well exposed in the open pose.
    box.stack([[(x, y, z) for x, y in c.rounded(w, w, .082, 2)]
               for z, w in ((0, 1.94), (.052, 2.026), (1.433, 2.026),
                            (1.46, 1.981), (1.46, 1.79), (.112, 1.79))],
              [paper, paper, "WKFoil", "WKFoil", "Plum"])
    box.box((0, 0, .113), (1.76, 1.76, .021), silk, 0, .058)
    box.glint((0, 0, .126), .69, "Glow", 'Z', 5, .069)
    lid.box((0, 0, 1.61), (2.156, 2.156, .29), paper, .047, .095, 2)
    lid.box((0, 0, 1.502), (2.172, 2.172, .058), "WKFoil", .014, .09)
    lid.box((0, 0, 1.458), (1.72, 1.72, .073), "Midnight", .026)
    for j in range(4):
        b, l = len(box.verts), len(lid.verts)
        box.box((0, -1.023, .746), (.442, .033, 1.413), silk, 0, .012)
        lid.box((0, -1.084, 1.615), (.45, .032, .295), silk, .012)
        for s in (-1, 1):
            x = s*.186
            d.patch(box, [(x+u, -1.041, .747+v) for u, v in c.rounded(.022, 1.412, 0)], "WKFoil")
            for i in range(4):
                x = s*(.558+.215*(i % 2))
                box.glint((x, -1.015, .234+.312*i), .121 if i % 2 else .091,
                          "WKFoil" if i % 2 else "Icing", points=5 if i % 2 else 4, height=.11)
            for x in (.446, .683, .91):
                lid.bead((s*x, -1.081, 1.641), .042, d.LIGHTS[(int(x*5)+j) % 4], axis='Y', depth=.018)
        gift_seal(box, kind, (0, -1.033, .775), .506, True)
        d.turned(box, b, (0, 0, 0), j*pi/2)
        d.turned(lid, l, (0, 0, 0), j*pi/2)

    for j in range(2):
        start = len(lid.verts)
        lid.box((0, 0, 1.763+j*.012), (.446, 2.163, .022), silk, .009)
        for s in (-1, 1):
            inlay(lid, [(s*.186+u, v) for u, v in c.rounded(.024, 2.11, 0)],
                  1.776+j*.012, "WKFoil")
        d.turned(lid, start, (0, 0, 0), j*pi/2)

    # Keep the loop crown behind the seal so both silhouettes read overhead.
    gift_seal(lid, kind, (0, -.438, 1.787), .55)
    for s in (-1, 1):
        d.strip(lid, [[(s*x+u, y, z+.016*u) for u in (-w, w)]
                      for x, y, z, w in ((0, .429, 1.868, .078), (.47, .26, 1.839, .109),
                                         (.777, -.28, 1.807, .129), (.813, -.769, 1.793, .153))], silk)
        for i in range(3):
            lid.glint((s*.798, .328+.24*i, 1.76), .1, "Icing", 'Z', 4, .168)
        box.cyl((s*.587, 1.044, 1.457), .054, .31, "Brass", 'X', 10, .014)
        for x in (.37, .805):
            lid.cyl((s*x, 1.044, 1.457), .055, .112, "GoldMetal", 'X', 10, .013)
    start = len(lid.verts)
    lid.bow((0, .434, 1.869), .819, silk, "WKFoil", False)
    for i in range(start, len(lid.verts)):
        x, y, z = lid.verts[i]
        lid.verts[i] = x, y, 1.869+.619*(z-1.869)
    box.emit("Box", root)
    hinge(lid, "Lid", root, (0, 1.044, 1.457))


# Road films. Keep the colour body opaque on a moving road. Wet areas have
# a rolled meniscus and nested highlight contours rather than stacked alpha.
c.define("WKMire", "542813", .246, coat=.93)
c.define("WKClay", "7A3F21", .44, coat=.62)
c.define("WKSilt", "A56033", .28, coat=.84)
c.define("WKPuddle", "281913", .117, coat=1)
c.define("WKThaw", "677987", .15, .08, 1)
c.define("WKSleet", "C1CFD5", .26, coat=.85)
c.define("WKPetrol", "090918", .096, .46, 1)
c.define("WKIndigo", "5130B3", .104, .61, 1)
c.define("WKCoral", "F03B87", .137, .46, 1)
c.define("WKFilm", "04B9C6", .123, .53, 1)
c.define("WKCurrant", "880031", .116, coat=1)
c.define("WKJam", "DA0034", .087, coat=1)
c.define("WKCherry", "FF1437", .095, coat=1, alpha=.82)
c.define("WKPectin", "71FF2A", .086, coat=1, alpha=.85)
c.define("WKGooseberry", "00B440", .11, coat=1)
c.define("WKFondant", "FFEBCF", .394, coat=.66)
c.define("WKCrease", "D59272", .49, coat=.3)
c.define("WKFracture", "19527C", .186, .18, .77)
c.define("WKFloe", "A2E4FF", .105, .08, .92, alpha=.78)


def ripple(x, y, rx, ry, seed, n=36, rough=.1):
    pts = []
    for i, (u, v) in enumerate(c.circle(n)):
        t = tau*i/n
        r = 1+rough*(sin(3*t+seed)+.63*cos(5*t-seed)+.43*sin(9*t+seed))
        pts.append((x+rx*r*u, y+ry*r*v))
    return pts


def film(m, seed, colors, z=.021, rough=.084):
    """Normalize an organic shoreline to an exact 8 x 8 metre footprint."""
    pts = ripple(0, 0, 1, 1, seed, 64, rough)
    xs, ys = zip(*pts)
    def norm(a, values):
        return 8*(a-min(values))/(max(values)-min(values))-4
    pts = [(norm(x, xs), norm(y, ys)) for x, y in pts]
    m.stack([[(x*k, y*k, h) for x, y in pts]
             for k, h in ((.99, 0), (1, .006), (.969, .82*z), (.915, z))],
            colors, caps=False)
    return pts


def puddle(m, x, y, rx, ry, seed, colors, z=.032, n=28):
    pts = ripple(x, y, rx, ry, seed, n)
    m.stack([[(x+(a-x)*k, y+(b-y)*k, h) for a, b in pts]
             for k, h in ((1, .012), (.891, z-.005), (.77, z))], colors, caps=False)
    return pts


def sheen(m, pts, x, y, start, count, scale, z, mat, w=.044):
    arc = [(x+(pts[i % len(pts)][0]-x)*scale, y+(pts[i % len(pts)][1]-y)*scale)
           for i in range(start, start+count)]
    ribbon(m, arc, [w*(.04+sin(pi*i/(count-1))) for i in range(count)], z, mat)


def scatter(m, n, color, size, phase=0):
    """Golden-angle wet granules. Leave the middle clear for the main motif."""
    for i in range(n):
        a, r = phase+i*2.4, 1.04+2.06*((i*17 % n)/n)**.5
        x, y = r*cos(a), r*sin(a)
        w = size*(.47+.53*cos(i*2.75)**2)
        m.ball((x, y, .024), (w, w*.682, .016), color[i % len(color)], 7, 2)


def cornice(m):
    # The shoulder of the drift follows a continuous, rolled cross section.
    # Let alternating lobes hang below the fascia, over the icicle roots.
    rows = []
    for i in range(41):
        x = (i-20)*.299
        z = -.441-.074*sin(2.16*i)
        h = .197+.047*cos(1.78*i)
        rows.append([(x, -1.185+.274*u, z+h*v) for u, v in c.circle(9)])
    m.stack(rows, "Powder")
    for i in range(20):
        x = -5.6+11.2*i/19
        z = -.463+.073*sin(3.63*i)
        h = .279+.064*cos(3.38*i)
        m.ball((x, -1.191, z), (.399, .287, h), "Powder", 10, 5)
        if i % 3 == 1:
            for j in range(5):
                a = 3.8+.354*j
                m.bead((x+.391*cos(a), -1.191+.283*sin(a), z-.008),
                       .016+.006*(j % 2), "WKSnowCrystal", 5)
        if i % 3:
            m.profile((x, -1.335, z), [(-.048, .09), (-.21, .128), (-.468, .082),
                      (-.83-.328*sin(i*4.57), .016)], "WKClearIce", 8)


def lip(asset, cliff):
    """The caller supplies the road pitch. The nose is on the -Y side."""
    root = c.new_root(asset)
    m = Mesh()
    if cliff:
        # Fractured basalt face with an undercut frozen cornice.
        for i in range(13):
            x = -6+12*(i+.5)/13
            h = .082*sin(i*4.742)
            m.stack([[(x+a*w, y+b*depth, z) for a, b in c.rounded(1, 1, .17)]
                     for z, w, y, depth in ((-2, .91, .347, 2.251), (-1.42+h, .922, .217, 2.46),
                                            (-.94+h, .922, .072, 2.701), (-.23, .92, .213, 2.496))],
                    "SlateRock" if i % 3 else "WKDepth", smooth=True, caps=False)
        m.box((0, .155, -1.13), (11.84, 2.69, 1.74), "Gunmetal", 0, .063)
        cornice(m)
    else:
        # Open-web launch truss, with riveted end plates and a brass sill.
        for y in (-1.242, 1.272):
            m.box((0, y, -1.858), (12, .302, .284), "WKJade", .037)
            m.box((0, y, -1.721), (11.965, .316, .078), "Brass", .02)
            for i in range(12):
                x = i-6
                a, b = (-1.749, -.322) if i % 2 else (-.322, -1.749)
                m.rod((x*.974, y, a), ((x+1)*.974, y, b), .132, "ClaretTin", 8)
                m.bead((x*.974, y*1.091, a), .096, "GoldMetal")
        for x in (-5.823, 0, 5.823):
            m.box((x, 0, -1.1), (.301, 2.616, 1.655), "WKTeak", .048)
            for y in (-1.21, 1.21):
                m.box((x, y, -1.095), (.335, .423, 1.61), "Brass", .026)
    m.box((0, .16, -.219), (12, 2.68, .406), "Gunmetal", .049)
    m.box((0, 0, -.089), (11.964, 3, .158), "WKTeak" if cliff else "Bottle", .038)
    stripes(m, 0, -.969, 11.723, .731, -.004, 16, candy=True)
    for j in range(25):
        m.bead(((j-12)*.464, -.484, -.012), .122, d.LIGHTS[j % 4], depth=.012)
    for i in range(5):
        x = (i-2)*2.213
        for y in (.024, .817):
            chevron(m, y, 1.98, .747, -.006, "CaneRed" if cliff else "WKJade", x)
            chevron(m, y, 1.702, .624, 0, "Glow" if cliff else "Lamp", x)
    for s in (-1, 1):
        for j in range(4):
            m.bead((s*5.668, -.246+j*.431, -.039), .142, "WKAmber", depth=.039)
    if cliff:
        lights(m, [(-5.697+i*.475, -1.392, -.859-.124*abs(sin(i*pi/6)))
                   for i in range(25)], .082)
    else:
        for j in range(3):
            x = (j-1)*3.854
            lights(m, [(x+i*.447, -1.36, -.893+.032*i*i) for i in range(-4, 5)],
                   .087, j)
            d.bow(m, (x, -1.296, -.86), .496)
        for s in (-1, 1):
            powder(m, (s*5.465, -1.209, -1.66), (.441, .249, .237), s, 8, 3)
        for x in (-3.86, 3.86):
            m.box((x, -1.332, -.384), (1.157, .189, .178), "Brass", .035)
            powder(m, (x, -1.325, -.269), (.49, .156, .195), x, 8, 2)
    m.emit("Cornice" if cliff else "LaunchTruss", root)
