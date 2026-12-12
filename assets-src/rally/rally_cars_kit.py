"""Coachwork, running gear and removable pilots for the six Jingle Rally cars.

Dimensions are metres. Axles use (y, half track, rolling radius, width).
Open sheets are deliberate double-sided trim, with no hidden backing faces.
"""
import math
import rally_common as c

SIDES = (-1, 1)
PI = math.pi
TAU = math.tau


def paint(color):
    # Keep the common tint hook (also used for previews) on the metallic finish.
    c.SPECIAL["Slot"] = ("SLOT_BODY", color, .225, 0, .38, 1.)
    c.set_slot(color)
    c.define("Peach", "FFB37C", .57, coat=.09)
    c.define("Rose", "FA6358", .55, coat=.12)
    c.define("TailLens", "FF0715", .12, coat=1, glow=3.1)
    c.define("Headglass", "FFF4BC", .09, coat=1, glow=1.8, alpha=.94)
    c.define("Hide", "C1602E", .51, coat=.16)
    c.define("Linen", "FFE4AE", .65, coat=.13)
    c.define("Mat", "926346", .95, coat=0)
    c.define("Visor", "123355", .1, .64, 1)
    c.define("Screen", "9BDEFF", .09, coat=.75, alpha=.23)
    c.define("Amber", "FF820D", .15, coat=1, glow=2.6)
    c.define("Rotor", "555967", .47, .73, 0)
    c.define("Tread", "15161B", .86, coat=0)
    c.define("Claret", "8B1026", .45, coat=.23)
    c.define("Marine", "134064", .53, coat=.21)
    c.define("FirSilk", "006448", .37, coat=.32)


class Mesh(c.Mesh):
    def panel(self, points, color, reverse=False):
        start = len(self.verts)
        self.verts.extend(points)
        indices = tuple(range(start, len(self.verts)))
        self.faces.append(indices[::-1] if reverse else indices)
        self.colors.append(color)
        self.smooth.append(True)

    def strip(self, rows, color, closed=False, reverse=False):
        """A pair of rails, optionally joined at the last station."""
        start = len(self.verts)
        for pair in rows:
            self.verts.extend(pair)
        for i in range(len(rows) - 1 + int(closed)):
            a = start + i*2
            b = start + ((i+1) % len(rows))*2
            f = (a, a+1, b+1, b)
            self.faces.append(f[::-1] if reverse else f)
            self.colors.append(color if isinstance(color, str) else color[i])
            self.smooth.append(True)

    def dome(self, ring, apex, color, reverse=False):
        """Open fan for a small convex lens, button or hub cap."""
        start = len(self.verts)
        self.verts.extend([apex] + ring)
        for i in range(len(ring)):
            f = (start, start+1+i, start+1+(i+1) % len(ring))
            self.faces.append(f[::-1] if reverse else f)
            self.colors.append(color)
            self.smooth.append(True)

    def block(self, p, size, color):
        self.stack([[(p[0]+u, p[1]+v, p[2]+s*size[2]/2)
                     for u, v in c.rounded(*size[:2], 0)] for s in SIDES], color)

    def tube(self, path, radius, color, ref='X', n=4):
        """Sweep along a spatial path. ref must stay off the tangent."""
        rows = []
        for i, center in enumerate(path):
            a, b = path[max(0, i-1)], path[min(len(path)-1, i+1)]
            t = unit(tuple(y-x for x, y in zip(a, b)))
            u = unit(cross(t, {'X': (1, 0, 0), 'Y': (0, 1, 0), 'Z': (0, 0, 1)}[ref]))
            v = cross(t, u)
            rows.append([tuple(p+radius*(d*j+e*k) for p, j, k in zip(center, u, v))
                         for d, e in c.circle(n, PI/4 if n == 4 else 0)])
        self.stack(rows, color)

    def badge(self, p, radius, ink="Berry", axis='X', slope=0, field="Cream"):
        """Raised star on a round race plate, optionally pitched with a deck."""
        def disc(count, relief, color, star):
            ring = []
            for i, (a, b) in enumerate(c.circle(count, PI/2)):
                r = radius*(.38 if i % 2 else .84) if star else radius
                x, y, z = c.axial(p, axis, relief, r*a, r*b)
                ring.append((x, y, z+slope*(y-p[1])))
            self.panel(ring, color, relief < 0)
        sign = -1 if axis == 'X' and p[0] < 0 else 1
        disc(12, sign*.003, field, False)
        disc(10, sign*.007, ink, True)


def cross(a, b):
    x, y, z = a
    i, j, k = b
    return y*k-z*j, z*i-x*k, x*j-y*i


def unit(v):
    length = math.sqrt(sum(x*x for x in v))
    return tuple(x/length for x in v)


def wheel(style, s, r, w):
    """A smooth bead behind the dished alloy. All angles are about local X."""
    m = Mesh()
    monster = style == "block"
    chain = style == "chain"
    rim = {"chain": .54, "runner": .59, "slick": .7}.get(style, .62)

    def point(d, scale, t):
        return s*d*w, r*scale*math.cos(t), r*scale*math.sin(t)

    if monster:
        # Square raised lands. Each leading shoulder extends beyond the sidewall.
        angles = [(TAU*i/12+offset, h, d) for i in range(12)
                  for offset, h, d in ((-.174, .925, .427), (-.143, 1, .49),
                                       (.143, 1, .49), (.174, .925, .427))]
        m.stack([[point(side*d, h/math.cos(.143), t) for t, h, d in angles]
                 for side in SIDES], "Rubber")
        # Fan the non-planar side flanks into the bead so triangulation
        # cannot smear a raised lug across the centre of the tyre.
        caps = m.faces[-2:]
        for values in (m.faces, m.colors, m.smooth):
            del values[-2:]
        for cap, side in zip(caps, SIDES):
            centre = len(m.verts)
            m.verts.append((s*side*.48*w, 0, 0))
            for a, b in zip(cap, cap[1:]+cap[:1]):
                m.faces.append((a, b, centre))
                m.colors.append("Rubber")
                m.smooth.append(True)
        # Deep stamped chrome dish. Its inner face sits behind a rolled lip,
        # with dark vents in the web between the four raised wheel nuts.
        m.stack([[point(d, k, TAU*i/24) for i in range(24)]
                 for d, k in ((.477, .608), (.635, .571), (.507, .411))], "Chrome")
        for i in range(4):
            angle = TAU*i/4
            m.panel([point(.516, scale, angle+u) for scale, u in
                     ((.301, -.246), (.389, -.33), (.389, .33), (.301, .246))],
                    "Rotor", s < 0)
            t = angle+PI/4
            m.dome([point(.518, scale, t+u) for scale, u in
                    ((.219, 0), (.263, -.158), (.304, 0), (.263, .158))],
                   point(.583, .263, t), "GoldMetal", s < 0)
        m.dome([point(.516, .192, TAU*i/12) for i in range(12)],
               (s*.689*w, 0, 0), "GoldMetal", s < 0)
        return m

    n = 28
    crown = .975 if chain else 1
    # The inboard cap shares the inner tread edge. No hidden shoulder.
    m.stack([[point(d-cut*(i % 2), h, TAU*i/n) for i in range(n)]
             for d, h, cut in ((-.403, crown, 0), (.333, crown, .023), (.5, .838, 0))],
            "Rubber")
    if style == "wire":
        m.panel([point(.507, .8, TAU*i/n) for i in range(n)], "Cream", s < 0)
    if chain:
        # Cross chains close on a continuous zigzag of linked side straps.
        for i in range(6):
            t = TAU*i/6+PI/6
            m.strip([[point(d, h, t+offset+u) for u in (-.048, .048)]
                     for d, h, offset in ((-.387, .996, PI/12),
                                          (.335, 1/math.cos(.048), 0), (.52, .773, 0))],
                    "Silver", reverse=s < 0)
        m.strip([[point(.519, (.774 if i % 2 else .62)+j, TAU*i/12)
                  for j in (-.029, .029)] for i in range(12)], "Silver", True, s < 0)

    metal = "GoldMetal" if style in ("brass", "runner") else "Silver"
    if style == "wire":
        # Nest the drum and hub into the whitewall, with no duplicate rim back.
        for d, radius, color in ((.515, rim, "Chrome"), (.522, rim-.065, "Rotor")):
            m.panel([point(d, radius, TAU*i/24) for i in range(24)], color, s < 0)
    else:
        m.strip([[point(d, k, TAU*i/24) for d, k in ((.494, rim-.067), (.553, rim))]
                 for i in range(24)], metal, True, s < 0)
    count = 8 if style == "wire" else 5
    half = .047 if style == "wire" else .146
    # Reuse the wheel well as the dark backing behind the cast spokes.
    m.panel([point(.529 if scale < .1 else .524, scale, TAU*i/count+angle)
             for i in range(count) for scale, angle in
             ((.097, -PI/count), (rim-.05, -half), (rim-.05, half))], metal, s < 0)
    m.dome([point(.531, .149, TAU*i/10) for i in range(10)],
           (s*(w*.531+.082*r), 0, 0), "Chrome" if metal == "GoldMetal" else "GoldMetal",
           s < 0)
    return m


def wheels(root, front, rear, style):
    frame = Mesh()
    for end, (y, x, r, w) in zip("FR", (front, rear)):
        frame.profile((0, y, r), [(-x+.29*w, .135*r), (x-.29*w, .135*r)], "Rotor", 3, 'X')
        for s, side in ((1, "L"), (-1, "R")):
            name = end + side
            p = (s*x, y, r)
            parent = root
            if end == "F":
                parent = c.empty("Steer_" + name, root, p)
                p = (0, 0, 0)
            wheel(style, s, r, w).emit("Wheel_" + name, parent, pos=p)
    frame.emit("Trim_Axles", root)


def arches(body, axle, depth=.06, sweep=1.51, steps=10, lip=.035, style="cycle"):
    """Open skins with a tapered leading edge. Keep the crown clear of the tread."""
    y, x, r, width = axle
    for s in SIDES:
        span = width/2+lip
        for i in range(steps+1):
            u = 2*i/steps-1
            t = sweep*u
            h = depth*(1-.5*u**4)
            if style == "pontoon":
                a = span*(1-.26*u**4)
                h = depth*(1-.77*u**4)
                profile = ((-span, .32*h), (-a*.56, .92*h), (a*.48, h),
                           (a, .52*h), (a*.91, .02*h))
            elif style == "tucked":
                # Narrow the leading shoulder into the nose. The outer edge
                # doubles back toward the tyre to form the cut arch lip.
                lead = max(0, -u)**2 if y < 0 else 0
                t += .59*lead
                a = span*(1-.37*lead-.06*u**4)
                profile = ((-span-.078, -.031), (-a*.38, .8*h), (a*.57, h),
                           (a, .32*h), (a-.008, -.006))
            else:
                # Slim, crowned cycle wings with the tread visible in front.
                a = span*(1-.39*u**4)
                profile = ((-a, .06*h), (-.09*a, h), (.93*a, .54*h), (a, 0))
            if style == "cycle" and y < 0:
                t += .36*(1-u)
            for j, (dx, dz) in enumerate(profile):
                radius = r+.021+dz
                body.verts.append((s*(x+dx), y+math.sin(t)*radius, r+math.cos(t)*radius))
                if i and j:
                    p = len(body.verts)-1
                    n = len(profile)
                    f = (p-n-1, p-n, p, p-1)
                    body.faces.append(f if s > 0 else f[::-1])
                    body.colors.append("Slot")
                    body.smooth.append(True)


def head(m, style):
    """Rosy cheeks, a nose and smile under each winter hat."""
    goggles = style in ("racer", "ace")
    m.ball((0, -.021, .576), (.163, .167, .151), "Peach", 14, 8)
    m.dome([(.031*a, -.19, .545+.026*b) for a, b in c.circle(6)],
           (0, -.221, .547), "Rose")
    m.strip([[(x, -.168+abs(x)*.07, .493+.27*abs(x)+v)
              for v in (0, .011)] for x in (-.043, 0, .043)], "Claret", reverse=True)
    for s in SIDES:
        m.panel([(s*(.088+.031*a), -.163+.018*a, .536+.021*b)
                 for a, b in c.circle(6)], "Rose", s < 0)
        if goggles:
            r = .071 if style == "ace" else .063
            for scale, offset, color in ((1, -.193, "GoldMetal"), (.79, -.201, "Visor")):
                m.panel([(s*(.071+a*r*scale), offset+.031*a*scale, .606+b*r*scale*.745)
                         for a, b in c.circle(8)], color, s < 0)
        else:
            m.panel([(s*(.065+.015*a), -.179+.006*a, .593+.025*b)
                     for a, b in c.circle(6)], "Visor", s < 0)

    # (height, fore/aft offset, radius) for the hat crown.
    shapes = {
        "racer": ("Cream", [(.639, -.006, .18), (.71, 0, .166), (.771, 0, .12), (.802, 0, .058)]),
        "ace": ("Hide", [(.632, 0, .168), (.702, .004, .153), (.75, .008, .105), (.774, .018, .042)]),
        "foreman": ("Gold", [(.636, 0, .185), (.712, 0, .175), (.774, 0, .133), (.796, 0, .068)]),
        "elf": ("Berry", [(.64, 0, .174), (.763, .048, .127), (.887, .204, .018)]),
        "santa": ("Enamel", [(.646, 0, .174), (.814, .049, .116),
                             (.858, .147, .062), (.773, .252, .026)]),
        "knit": ("Marine", [(.631, 0, .19), (.733, 0, .172), (.789, 0, .121), (.814, 0, .06)]),
    }
    color, crown = shapes[style]
    m.stack([[(r*a, y-.013+1.09*r*b, h) for a, b in c.circle(16)]
             for h, y, r in crown], color)
    # The shell covers the nape behind the face opening.
    if goggles or style == "foreman":
        m.strip([[(.17*a, -.007+.179*b, z) for z in (.479, .661)]
                 for a, b in c.circle(8)[:5]], color, reverse=True)
    if style in ("elf", "santa", "knit"):
        h, y, r = crown[-1]
        m.ball((0, y-.008, h+.028), (.066, .066, .066), "Powder", 6, 2)
        m.profile((0, -.013, .653), [(-.032, .19), (.032, .194)],
                  "FirSilk" if style == "elf" else "Powder", 16)
    if style == "foreman":
        m.panel([(.213*a, -.068+.217*b, .651) for a, b in c.circle(12)], "Gold")
    if style in ("knit", "foreman", "ace", "racer"):
        for s in SIDES:
            muff = style == "knit"
            m.ball((s*.154, .002, .579), (.062, .107, .099 if muff else .132),
                   "Berry" if muff else "Hide" if style == "ace" else
                   "Cream" if style == "racer" else "Marine", 6, 1)


def pilot(root, hip, jacket, style, scarf):
    m = Mesh()
    m.stack([[(a*rx, .015+b*.123, z) for a, b in c.circle(6)]
             for z, rx in ((-.012, .169), (.307, .204), (.405, .111))], jacket)
    for s in SIDES:
        m.tube([(s*.14, 0, .31), (s*.213, -.128, .193), (s*.158, -.28, .298)],
               .084, jacket, n=3)
        m.ball((s*.147, -.288, .30), (.073, .082, .091),
               "Gold" if style == "foreman" else "Linen", 6, 1)
    m.profile((0, 0, .413), [(-.049, .15), (.045, .146)], scarf, 6)
    # Keep the elf's scarf in front of the hoop, clear of the wafer tips.
    tail = ((.301, .479, .06), (.34, .44, .044)) if style == "elf" else (
        (.399, .461, .076), (.546, .547, .046))
    m.strip([[(-w, y, h), (w, y, h)]
             for y, h, w in ((.072, .431, .069), (.247, .51, .074), *tail)], scarf)
    head(m, style)
    m.emit("Trim_Driver", root, pos=(0, *hip))


def cockpit(root, hip, jacket, style, scarf, leather="Hide"):
    c.empty("Seat", root, (0, *hip))
    cabin = Mesh()
    cabin.panel([(u, v-.045, -.118) for u, v in c.rounded(.72, .8, 0)], "Mat")
    cabin.panel([(a, b, 0) for a, b in c.rounded(.59, .491, 0)], leather)
    cabin.stack([[(u, cy+v, h) for u, v in c.rounded(w, .12, .046)]
                 for w, cy, h in ((.61, .213, -.048), (.529, .279, .396))], leather)
    cabin.strip([[(x+b*dx, y, z+b*dz) for b in SIDES] for x, y, z, dx, dz in (
        (-.281, .163, .083, -.017, 0), (-.231, .211, .378, -.014, .014),
        (.231, .211, .378, .014, .014), (.281, .163, .083, .017, 0))], "Linen")
    cabin.panel([(u, -.366, .141+v) for u, v in c.rounded(.68, .161, 0)],
                "Chrome" if style == "racer" else leather, True)
    for s in SIDES:
        cabin.panel([(s*.136+.063*a, -.361, .155+.063*b)
                     for a, b in c.circle(6)], "Visor", True)
        cabin.panel([(s*.132, -.356, .149), (s*.176, -.356, .189),
                     (s*.143, -.356, .145)], "Bulb", s < 0)
    cabin.tube([(0, -.395, .11), (0, -.29, .275)], .029, "Silver", n=3)
    cabin.strip([[(r*a, -.29, .275+r*b) for r in (.132, .177)]
                 for a, b in c.circle(12)], "Marine", True)
    cabin.panel([(u, -.29, .275+v) for u, v in c.rounded(.30, .037, 0)], "Chrome")
    cabin.panel([(.05*a, -.272, .275+.05*b) for a, b in c.circle(6)], "GoldMetal", True)
    cabin.emit("Trim_Cabin", root, pos=(0, *hip))
    pilot(root, hip, jacket, style, scarf)


def screen(m, y, bottom, top, width=.368, rake=.083, frame="Chrome"):
    rows = []
    for t in (-1, -.72, 0, .72, 1):
        rows.append([(width*t, y+.071*t*t, bottom),
                     (width*.91*t, y+rake+.071*t*t, top-.024*t*t)])
    m.strip(rows, "Screen", reverse=True)
    m.tube([rows[0][0]] + [row[1] for row in rows] + [rows[-1][0]],
           .029 if frame == "Chrome" else .022, frame, 'Y', n=3)


def sills(body, trim, stations, base, belt="GoldMetal", inner=.345):
    """Door tops follow the scuttle and kick up over the haunches.
    Each station gives y, exterior half width and the height of the piping.
    """
    for s in SIDES:
        body.stack([[(s*u, y, z) for u, z in (
            (inner, base), (x, base),
            (x, h-.043), (x-.04, h), (inner, h))]
            for y, x, h in stations], "Slot")
        trim.strip([[(s*(inner-.002), y, z) for z in (base, h)]
                    for y, x, h in stations], "Linen", reverse=s < 0)
        trim.strip([[(s*(x-u), y, h-v) for u, v in ((.032, 0), (0, .031))]
                    for y, x, h in stations], belt, reverse=s < 0)


def stripe(m, stations, center, width, color):
    for s in SIDES:
        m.strip([[(s*(center+side*width/2), y, z+.003) for side in SIDES]
                 for y, z in stations], color, reverse=s < 0)


def grille(m, y, z, w, h, metal="Chrome", bars=5):
    m.stack([[(a, y+d, b+z) for a, b in c.rounded(w*k, h*k, .067)]
             for d, k in ((.017, 1), (-.033, .899))], metal)
    m.panel([(a, y-.036, b+z) for a, b in c.rounded(w*.84, h*.87, .048)], "Tread")
    for i in range(bars):
        x = w*.68*(i/(bars-1)-.5)
        m.panel([(x+a, y-.042, z+b) for a, b in c.rounded(.018, h*.75, 0)], metal)


def lamps(m, front, rear, radius=.094, brake=None):
    x, y, z = front
    rx, ry, rz = rear
    for s in SIDES:
        p = (s*x, y, z)
        m.profile(p, [(radius*.81, radius*.74), (-.144*radius, radius*1.09)],
                  "Chrome", 20, 'Y')
        m.dome([(s*x+radius*.86*a, y-.155*radius, z+radius*.86*b)
                for a, b in c.circle(20)], (s*x, y-.454*radius, z), "Headglass")
        m.ball((s*(x+radius*.97), y, z-radius*.68), (.036, .03, .032), "Amber", 6, 1)
        w = min(.193, rx*.88)
        m.dome([(s*rx+u, ry+.012, rz+v) for u, v in c.rounded(w, .104, .025)],
               (s*rx, ry+.058, rz), "TailLens", True)
    by, bz = brake or (ry, rz+.042)
    m.panel([(u, by+.019, bz+v) for u, v in c.rounded(min(.34, rx), .035, 0)],
            "TailLens", True)


def pipe(root, m, y, z):
    c.empty("Exhaust", root, (0, y, z))
    # One common edge for the sleeve and rolled lip. Set the bore behind it.
    start = len(m.verts)
    n = 12
    for d, radius in ((-.239, .071), (0, .104), (.002, .073)):
        m.verts.extend((radius*a, y+d, z+radius*b) for a, b in c.circle(n))
    for i in range(2*n):
        p = start+i
        q = p+1 if (i+1) % n else p+1-n
        m.faces.append((p, p+n, q+n, q))
        m.colors.append("Chrome")
        m.smooth.append(True)
    m.panel([(.081*a, y-.013, z+.081*b) for a, b in c.circle(10)], "Tread", True)


def plate(m, y, z, number):
    """Rear registration in cream enamel with a dark inset numeral."""
    m.panel([(u, y, z+v) for u, v in c.rounded(.176, .098, 0)], "Cream", True)
    # Use only mirror-symmetric digits so both edges of the car stay identical.
    for i, digit in enumerate(number):
        x = .057*(i-(len(number)-1)/2)
        m.panel([(x+u, y+.003, z+v) for u, v in
                 c.rounded(.02 if digit == "1" else .044, .072, 0)], "Marine", True)
        if digit != "1":
            for dz in ((0,) if digit == "0" else (-.017, .017)):
                m.panel([(x+u, y+.005, z+dz+v)
                         for u, v in c.rounded(.017, .042 if digit == "0" else .016, 0)],
                        "Cream", True)


def bells(m, x, y, z, r):
    for s in SIDES:
        m.ball((s*x, y, z), (r, r, r), "GoldMetal", 8, 3)
        m.panel([(s*x+u, y-.99*r, z+v) for u, v in c.rounded(1.06*r, .23*r, 0)], "Bark")


def finish(root, body, trim):
    body.emit("Body", root)
    trim.emit("Trim_Coachwork", root)
