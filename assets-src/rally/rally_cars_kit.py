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
    """24 sectors on the carcass. The truck tread has square raised lands."""
    m = Mesh()
    monster = style == "block"
    chain = style == "chain"
    rim = {"block": .455, "chain": .54, "runner": .59, "slick": .7}.get(style, .62)

    def point(d, scale, t):
        return s*d*w, r*scale*math.cos(t), r*scale*math.sin(t)

    if monster:
        # Each lug has a flat crown, two steep flanks and a recessed valley.
        # Roll the shoulders back to the circular bead without scalloping it.
        angles = [(TAU*i/12+offset, h) for i in range(12)
                  for offset, h in ((-.167, .931), (-.144, 1), (.144, 1), (.167, .931))]
        m.stack([[point(d, h/math.cos(.144), t) for t, h in angles]
                 for d in (-.419, .419)] +
                [[point(.504, .842, TAU*i/48-PI/16) for i in range(48)]], "Rubber")
    else:
        crown = .974 if chain else 1
        # Stagger the tread shoulders while keeping the full rolling radius.
        cut = .012 if style == "slick" else .044
        m.stack([[point(d-flute*(i % 2), h, TAU*i/24) for i in range(24)]
                 for d, h, flute in ((-.46, .842, 0), (-.335, crown, 0),
                                     (.335, crown, cut), (.5, .839, 0))],
                "Rubber")
    if chain:
        # Open diamond links around the bead and cross chains over the crown.
        for i in range(6):
            t = TAU*i/6+PI/6
            m.strip([[point(d, h, t+offset+u) for u in (-.048, .048)]
                     for d, h, offset in ((-.35, .996, PI/12),
                                          (.335, 1/math.cos(.048), 0), (.52, .738, 0))],
                    "Silver", reverse=s < 0)
            link = ((0, .739), (PI/6, .811), (PI/3, .739), (PI/6, .596))
            m.strip([[point(.514, .71+scale*(h-.71), t+PI/6+scale*(angle-PI/6))
                      for scale in (.59, 1.025)] for angle, h in link],
                    "Silver", True, s < 0)

    def disc(k, d, color, n=16):
        m.panel([point(d, k, TAU*i/n) for i in range(n)], color, s < 0)

    if style == "wire":
        disc(.793, .509, "Cream", 24)
    if monster:
        m.strip([[point(.512, k, TAU*i/20) for k in (.663, .709)]
                 for i in range(20)], "Cream", True, s < 0)
    metal = "GoldMetal" if style in ("brass", "runner") else "Silver"
    disc(rim, .52, metal)
    disc(rim-.067, .527, "Rotor")
    # A single stamped web joins all spokes under a domed centre lock.
    count = 9 if style == "wire" else 6 if style == "brass" else 5
    half = .045 if style == "wire" else .139
    m.panel([point(.543, scale, TAU*i/count+angle)
             for i in range(count) for scale, angle in
             ((.097, -PI/count), (rim-.049, -half), (rim-.049, half))], metal, s < 0)
    m.dome([point(.545, .164, TAU*i/16) for i in range(16)],
           (s*(w*.545+.091*r), 0, 0), "Chrome" if metal == "GoldMetal" else "GoldMetal",
           s < 0)
    return m


def wheels(root, front, rear, style):
    frame = Mesh()
    for end, (y, x, r, w) in zip("FR", (front, rear)):
        frame.profile((0, y, r), [(-x, .18*r), (x, .18*r)], "Rotor", 4, 'X')
        for s, side in ((1, "L"), (-1, "R")):
            name = end + side
            p = (s*x, y, r)
            parent = root
            if end == "F":
                parent = c.empty("Steer_" + name, root, p)
                p = (0, 0, 0)
            wheel(style, s, r, w).emit("Wheel_" + name, parent, pos=p)
    frame.emit("Trim_Axles", root)


def arches(body, axle, depth=.06, sweep=1.51, steps=10, lip=.035, pontoon=False):
    """Open wing skin. Fold back the outboard lip and taper the wing ends."""
    y, x, r, width = axle
    for s in SIDES:
        span = width/2+lip
        for i in range(steps+1):
            u = 2*i/steps-1
            t = sweep*u
            a = span*(1-(.26 if pontoon else .095)*u**4)
            h = depth*(1-(.77 if pontoon else .5)*u**4)
            profile = ((-span, .32*h), (-a*.56, .92*h), (a*.48, h),
                       (a, .52*h), (a*.91, .02*h)) if pontoon else (
                       (-span, .55*h), (a*.84, h), (a, h*.8), (a, 0))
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
    m.stack([[(a*rx, b*ry-.025, z) for a, b in c.circle(8)]
             for z, rx, ry in ((.445, .096, .114), (.536, .155, .16),
                               (.641, .148, .153))], "Peach")
    m.dome([(.031*a, -.183, .545+.026*b) for a, b in c.circle(6)],
           (0, -.221, .547), "Rose")
    m.strip([[(x, -.17+abs(x)*.34, .493+.32*abs(x)+v)
              for v in (0, .011)] for x in (-.043, 0, .043)], "Claret", reverse=True)
    for s in SIDES:
        m.panel([(s*(.088+.031*a), -.154+.014*a, .536+.021*b)
                 for a, b in c.circle(6)], "Rose", s < 0)
        if goggles:
            r = .071 if style == "ace" else .063
            for scale, offset, color in ((1, -.182, "GoldMetal"), (.79, -.189, "Visor")):
                m.panel([(s*(.071+a*r*scale), offset+.031*a*scale, .606+b*r*scale*.745)
                         for a, b in c.circle(8)], color, s < 0)
        else:
            m.panel([(s*(.065+.015*a), -.168+.006*a, .593+.025*b)
                     for a, b in c.circle(6)], "Visor", s < 0)

    # (height, fore/aft offset, radius) for the hat crown.
    shapes = {
        "racer": ("Cream", [(.642, -.006, .178), (.733, 0, .159), (.794, 0, .074)]),
        "ace": ("Hide", [(.632, 0, .166), (.721, .008, .151), (.765, .02, .07)]),
        "foreman": ("Gold", [(.636, 0, .185), (.745, 0, .162), (.789, 0, .096)]),
        "elf": ("Berry", [(.64, 0, .174), (.763, .048, .127), (.887, .204, .018)]),
        "santa": ("Enamel", [(.646, 0, .174), (.814, .049, .116),
                             (.858, .147, .062), (.773, .252, .026)]),
        "knit": ("Marine", [(.631, 0, .19), (.759, 0, .161), (.814, 0, .06)]),
    }
    color, crown = shapes[style]
    m.stack([[(r*a, y-.013+1.09*r*b, h) for a, b in c.circle(10)]
             for h, y, r in crown], color)
    # The cap covers the nape behind the face opening.
    if goggles or style == "foreman":
        m.strip([[(.17*a, -.007+.179*b, z) for z in (.479, .661)]
                 for a, b in c.circle(8)[:5]], color, reverse=True)
    if style in ("elf", "santa", "knit"):
        h, y, r = crown[-1]
        m.ball((0, y-.008, h+.028), (.066, .066, .066), "Powder", 6, 2)
        m.profile((0, -.013, .653), [(-.032, .19), (.032, .194)],
                  "FirSilk" if style == "elf" else "Powder", 10)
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
               .078, jacket, n=4)
        m.ball((s*.147, -.288, .30), (.073, .082, .091),
               "Gold" if style == "foreman" else "Linen", 6, 1)
    m.profile((0, 0, .413), [(-.049, .15), (.045, .146)], scarf, 8)
    m.strip([[(-w, y, h), (w, y, h)] for y, h, w in (
        (.072, .431, .069), (.247, .51, .074), (.399, .461, .076), (.546, .547, .046))],
        scarf)
    head(m, style)
    m.emit("Trim_Driver", root, pos=(0, *hip))


def cockpit(root, hip, jacket, style, scarf, leather="Hide"):
    c.empty("Seat", root, (0, *hip))
    cabin = Mesh()
    cabin.panel([(u, v-.045, -.118) for u, v in c.rounded(.72, .8, 0)], "Mat")
    cabin.block((0, 0, -.06), (.592, .49, .12), leather)
    cabin.stack([[(u, cy+v, h) for u, v in c.rounded(w, .12, .046)]
                 for w, cy, h in ((.61, .213, -.048), (.529, .279, .396))], leather)
    cabin.strip([[(x+b*dx, y, z+b*dz) for b in SIDES] for x, y, z, dx, dz in (
        (-.281, .163, .083, -.017, 0), (-.231, .211, .378, -.014, .014),
        (.231, .211, .378, .014, .014), (.281, .163, .083, .017, 0))], "Linen")
    cabin.block((0, -.401, .141), (.68, .072, .161), leather)
    for s in SIDES:
        cabin.panel([(s*.136+.063*a, -.361, .155+.063*b)
                     for a, b in c.circle(6)], "Visor", True)
        cabin.panel([(s*.132, -.356, .149), (s*.176, -.356, .189),
                     (s*.143, -.356, .145)], "Bulb", s < 0)
    cabin.tube([(0, -.395, .11), (0, -.29, .275)], .029, "Silver")
    cabin.ring((0, -.29, .275), .155, .023, "Marine", n=12, sides=3)
    cabin.block((0, -.29, .275), (.30, .027, .037), "Chrome")
    cabin.panel([(.05*a, -.272, .275+.05*b) for a, b in c.circle(8)], "GoldMetal", True)
    cabin.emit("Trim_Cabin", root, pos=(0, *hip))
    pilot(root, hip, jacket, style, scarf)


def screen(m, y, bottom, top, width=.368, rake=.083, frame="Chrome"):
    rows = []
    for t in (-1, -.72, 0, .72, 1):
        rows.append([(width*t, y+.071*t*t, bottom),
                     (width*.91*t, y+rake+.071*t*t, top-.024*t*t)])
    m.strip(rows, "Screen", reverse=True)
    m.tube([rows[0][0]] + [row[1] for row in rows] + [rows[-1][0]],
           .019, frame, 'Y')


def sills(body, trim, stations, base, belt="GoldMetal", inner=.345):
    """Door tops follow the scuttle and kick up over the haunches.
    Each station gives y, exterior half width and the height of the piping.
    """
    for s in SIDES:
        body.stack([[(s*u, y, z) for u, z in (
            (inner, base), (x-.038, base), (x, base+.062),
            (x, h-.043), (x-.04, h), (inner, h))]
            for y, x, h in stations], "Slot")
        trim.strip([[(s*(inner-.002), y, z) for z in (base, h)]
                    for y, x, h in stations], "Linen", reverse=s < 0)
        trim.tube([(s*(x-.019), y, h-.014) for y, x, h in stations], .019, belt)


def stripe(m, stations, center, width, color):
    for s in SIDES:
        m.strip([[(s*(center+side*width/2), y, z+.003) for side in SIDES]
                 for y, z in stations], color, reverse=s < 0)


def grille(m, y, z, w, h, metal="Chrome", bars=5):
    m.stack([[(a, y+d, b+z) for a, b in c.rounded(w*k, h*k, .067)]
             for d, k in ((.052, .96), (-.016, 1), (-.033, .88))], metal)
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
                  "Chrome", 16, 'Y')
        m.dome([(s*x+radius*.86*a, y-.155*radius, z+radius*.86*b)
                for a, b in c.circle(16)], (s*x, y-.454*radius, z), "Headglass")
        m.ball((s*(x+radius*.97), y, z-radius*.68), (.036, .03, .032), "Amber", 6, 1)
        m.block((s*rx, ry, rz), (.141, .048, .072), "BulbRed")
    by, bz = brake or (ry, rz+.042)
    m.block((0, by, bz), (min(.36, rx*1.32), .034, .028), "BulbRed")


def pipe(root, m, y, z):
    c.empty("Exhaust", root, (0, y, z))
    m.profile((0, y, z), [(-.297, .067), (-.026, .087), (0, .079),
                           (0, .059), (-.084, .054)], "Chrome", 8, 'Y')
    m.panel([(.057*a, y-.066, z+.057*b) for a, b in c.circle(8)], "Tread", True)


def bells(m, x, y, z, r):
    for s in SIDES:
        m.ball((s*x, y, z), (r, r, r), "GoldMetal", 8, 3)
        m.block((s*x, y-.96*r, z), (1.06*r, .103*r, .23*r), "Bark")


def finish(root, body, trim):
    body.emit("Body", root)
    trim.emit("Trim_Coachwork", root)
