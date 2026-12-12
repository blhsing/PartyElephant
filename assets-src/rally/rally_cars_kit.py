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
    """Turned rubber, inset brake rotor, spun rim and dished spokes."""
    m = Mesh()
    monster = style == "block"
    wire = style == "wire"
    n = 24 if monster else 16
    rim = {"block": .47, "chain": .52, "runner": .58, "slick": .72}.get(style, .63)
    rows = []
    for d, scale in ((-.49, .76), (-.36, 1), (.36, 1), (.5, .835), (.475, rim)):
        row = []
        for i, (a, b) in enumerate(c.circle(n)):
            k = scale if monster or scale < 1 else .986
            if scale == 1 and monster and i % 3 == 1:
                k -= .145
            if scale == 1 and style == "chain" and i % 2:
                k -= .045
            row.append((s*d*w, r*k*a, r*k*b))
        rows.append(row)
    m.stack(rows, "Rubber")
    # Raised circumferential rib or individual cross-chain links over the crown.
    if style == "chain":
        for i in range(8):
            t = TAU*i/8
            m.strip([[(s*d*w, r*k*math.cos(t+u), r*k*math.sin(t+u))
                      for u in (-.055, .055)]
                     for d, k in ((-.39, .977), (-.35, 1/math.cos(.055)), (.35, 1/math.cos(.055)),
                                  (.505, .84), (.50, .71))], "Silver", reverse=s < 0)
    elif not monster:
        m.strip([[(d*w, r*a, r*b) for d in (-.12, .12)]
                 for a, b in c.circle(n)], "Tread", True, True)

    def annulus(inner, outer, color, segments):
        m.strip([[(s*(w/2+r*d), a*r*k, b*r*k) for k, d in (inner, outer)]
                 for a, b in c.circle(segments)], color, True, s < 0)

    if wire:
        annulus((.65, .003), (.807, .008), "Cream", 16)
    metal = "GoldMetal" if style in ("brass", "runner") else "Chrome"
    annulus((rim-.095, .04), (rim+.025, .01), metal, 12)
    m.panel([(s*w*.5, r*rim*a, r*rim*b) for a, b in c.circle(12)], "Rotor", s < 0)
    count = 10 if wire else 6 if style in ("brass", "chain") else 5
    for a, b in c.circle(count):
        k = .027 if wire else .066 if style == "brass" else .092
        m.panel([(s*(w/2+r*d), r*(a*u-b*v), r*(b*u+a*v))
                 for u, v, d in ((.065, -k, .079), (rim-.045, -k*.7, .031),
                                 (rim-.045, k*.7, .031), (.065, k, .079))],
                metal, s < 0)
    m.profile((s*w/2, 0, 0), [(s*.03*r, .21*r), (s*.135*r, .145*r)],
              "GoldMetal" if wire or monster else "Silver", 6, 'X')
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


def arches(body, axle, depth=.06, sweep=1.51, steps=8, lip=.035):
    """Crowned wings with a rolled outer edge and clear radial wheel opening."""
    y, x, r, width = axle
    for s in SIDES:
        rows = []
        for i in range(steps+1):
            t = -sweep + 2*sweep*i/steps
            rows.append([(s*(x+u), y+math.sin(t)*(r+.025+h), r+math.cos(t)*(r+.025+h))
                         for u, h in ((-width/2-lip, 0), (-width/2-lip, depth*.72),
                                      (width*.28, depth), (width/2+lip, depth*.63),
                                      (width/2+lip, 0))])
        body.stack(rows, "Slot")


def pilot(root, hip, jacket, helmet, scarf):
    """All clothing, including mitts and loose scarf, leaves with the pilot."""
    m = Mesh()
    m.stack([[(a*rx, cy+b*ry, z) for a, b in c.circle(8)]
             for z, cy, rx, ry in ((-.015, .01, .155, .13), (.25, .025, .189, .125),
                                   (.335, .016, .176, .124), (.40, .006, .092, .094))],
            jacket)
    for s in SIDES:
        m.tube([(s*.14, 0, .31), (s*.213, -.128, .193), (s*.158, -.28, .298)],
               .069, jacket, n=6)
        m.ball((s*.147, -.288, .30), (.061, .068, .069), "Linen", 6, 2)
    m.profile((0, 0, .407), [(-.049, .129), (.001, .16), (.065, .14)], scarf, 10)
    m.stack([[(a*width, y, z+b*.018) for a, b in c.rounded(2, 2, 0)]
             for y, z, width in ((.06, .42, .065), (.235, .486, .069),
                                 (.37, .449, .076), (.51, .50, .051))], scarf)
    # Full-face racing helmet, wraparound goggle glass and bright brow band.
    m.stack([[(a*rx, b*ry-.028, z) for a, b in c.circle(12)]
             for z, rx, ry in ((.438, .112, .127), (.49, .166, .17),
                               (.638, .181, .196), (.724, .15, .161),
                               (.78, .084, .086), (.792, .034, .034))], helmet)
    visor = [(math.sin(t), -math.cos(t)) for t in (-1.5, -1, -.51, 0, .51, 1, 1.5)]
    for z1, z2, mat in ((.529, .648, "Visor"), (.648, .668, "GoldMetal")):
        m.strip([[(a*.187, b*.205-.028, z+.018*abs(a)) for z in (z1, z2)]
                 for a, b in visor], mat, reverse=True)
    m.emit("Trim_Driver", root, pos=(0, *hip))


def cockpit(root, hip, jacket, helmet, scarf, leather="Hide"):
    y, z = hip
    c.empty("Seat", root, (0, y, z))
    cabin = Mesh()
    cabin.block((0, -.045, -.132), (.72, .79, .07), "Mat")
    cabin.stack([[(u, v, h) for u, v in c.rounded(w, d, .066)]
                 for w, d, h in ((.57, .47, -.106), (.615, .49, -.027),
                                 (.578, .45, 0))], leather)
    cabin.stack([[(u, cy+v, h) for u, v in c.rounded(w, .12, .046)]
                 for w, cy, h in ((.6, .227, -.074), (.61, .26, .292),
                                  (.49, .279, .393))], leather)
    cabin.tube([(-.286, .177, 0), (-.286, .212, .29), (-.23, .224, .38),
                (.23, .224, .38), (.286, .212, .29), (.286, .177, 0)],
               .021, "Linen", 'Y')
    cabin.block((0, -.401, .141), (.68, .072, .161), leather)
    for s in SIDES:
        cabin.panel([(s*.136+.063*a, -.361, .155+.063*b)
                     for a, b in c.circle(8)], "Visor", True)
        cabin.panel([(s*.132, -.356, .149), (s*.176, -.356, .189),
                     (s*.143, -.356, .145)], "Bulb", s < 0)
    cabin.tube([(0, -.395, .11), (0, -.29, .275)], .029, "Silver")
    cabin.ring((0, -.29, .275), .155, .023, "Marine", n=12, sides=4)
    cabin.block((0, -.29, .275), (.30, .027, .037), "Chrome")
    cabin.profile((0, -.29, .275), [(-.036, .047), (.028, .052)], "GoldMetal", 8, 'Y')
    cabin.emit("Trim_Cabin", root, pos=(0, y, z))
    pilot(root, hip, jacket, helmet, scarf)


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
        m.profile(p, [(radius*.98, radius*.65), (0, radius*1.07),
                      (-.17*radius, radius*.91)], "Chrome", 8, 'Y')
        m.profile(p, [(-.39*radius, radius*.52), (-.18*radius, radius*.84)],
                  "Lamp", 8, 'Y')
        m.panel([(s*x+radius*.59*a, y-radius*.404, z+radius*.59*b)
                 for a, b in c.circle(8)], "GlassClear")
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
