"""Folded cartons, hand-tied bows and the lined pop-up gifts. Dimensions in metres."""
from math import cos, sin, pi, hypot
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh


# Wrap albedos contain full-colour printing. Avoid tinting white ink red or green.
for pattern in ("PlaidRed", "PlaidGreen", "StripeRed", "StripeGreen", "StripeBlue",
                "SnowNavy", "SnowRed", "Kraft", "FoilGold", "FoilSilver", "DotsRed", "DotsGreen"):
    foil = pattern.startswith("Foil")
    c.define("Wrap"+pattern, "FFFFFF", .24 if foil else .58,
             metal=.72 if foil else 0, coat=.37 if foil else .09)
for name, rgb in (("Ruby", "D00932"), ("Champagne", "FFBF45"), ("Peacock", "008E85"),
                  ("Pearl", "FFF3D5"), ("Orchid", "AD23CE"), ("Fern", "79CF21")):
    c.define("Satin"+name, rgb, .23, metal=.25, coat=.41)
c.define("TagVellum", "FFF0CB", .68, coat=.06)
c.define("FabricTwine", "FFE0A6", .77, coat=.02)
c.define("PaperTape", "D69D59", .39, coat=.29)
c.define("GiftVelvet", "431635", .82, coat=.05)
c.define("GiftInk", "511A2D", .57, coat=.09)


def powder(m, p, size, seed=0, n=10):
    """A curled-under lip, scalloped shoulder and wind-shifted mound. Size is full span."""
    x, y, z = p
    w, depth, h = size
    rows = []
    for span, level in ((.68, -.39), (.94, -.28), (1, .02), (.86, .335), (.38, .548)):
        row = []
        for i, (u, v) in enumerate(c.circle(n)):
            a = 2*pi*i/n+seed
            bulge = span*(1+.079*sin(3*a)+.055*cos(2*a+seed))
            row.append((x+w*(.5*u*bulge+.081*(1-span)),
                        y+depth*(.5*v*bulge-.063*(1-span)),
                        z+h*(level+span*(.078*sin(3*a+.5)+.055*cos(2*a)))))
        rows.append(row)
    m.stack(rows, "Powder")


def carton(m, w, depth, low, high, paper, lid=False, hollow=False, fine=False):
    """Rolled edges with flat broad panels for stable box-projected prints."""
    unit = min(w, depth)
    radius = .038*unit
    e = min(.014*unit, (high-low)*.19)
    profile = [(low, e), (low+e, 0), (high-e, 0), (high, e)]
    if lid:
        # Shallow recessed table within the turned-under lip.
        profile.extend(((high, 2*e), (high-.27*e, 2.6*e)))
    elif hollow:
        profile.extend(((high, .102), (high-.03, .125), (low+.116, .125)))
    steps = 2 if fine else 1
    rows = [[(x, y, z) for x, y in c.rounded(w-2*t, depth-2*t, max(.009*unit, radius-t), steps)]
            for z, t in profile]
    bands = [paper]*(len(rows)-1)
    if hollow:
        bands[2:] = ["GoldMetal", "Brass", "GoldMetal", "GiftVelvet"]
    first = len(m.faces)
    # Hidden faces can share the bevel normals on stacked miniatures.
    # Keep exposed lid tables planar for the wrapping-paper projection.
    m.stack(rows, bands, caps=not fine)
    if lid:
        m.smooth[-1] = False
    n = len(rows[0])
    for j in range(steps, n, steps+1):
        m.smooth[first+n+j] = False
    if not lid:
        # Folded bottom, tape ends stopping just short of the roll.
        d.patch(m, [(x, y, low-.0004) for x, y in reversed(c.rounded(unit*.054, depth-3*e, 0))], "PaperTape")
        return
    for j in range(4):
        start = len(m.verts)
        side, reach = (w, depth) if j % 2 == 0 else (depth, w)
        a, b = side/2-radius, reach/2
        f = min(.13*unit, (high-low)*.83)
        # A small turned triangle lifted at its diagonal crease.
        for sign in (-1, 1):
            d.patch(m, [(sign*(a-u*f), -b-v*unit, low+e+.92*t*f)
                        for u, v, t in ((0, .0007, 0), (.97, .0034, 0), (0, .001, 1))][::-sign], paper)
            if fine:
                d.patch(m, [(sign*(a-u*f), -b-.0037*unit, low+e+.92*t*f)
                            for u, t in ((.97, 0), (.89, 0), (0, .92), (0, 1))][::sign], "Brass")
        d.turned(m, start, (0, 0, 0), j*pi/2)


def hem(m, w, depth, z, height, mat, radius):
    """Continuous rolled border. Share the closing pair and leave the well open."""
    start = len(m.verts)
    rim = c.rounded(w, depth, radius)
    for x, y in rim:
        m.verts.extend(((x, y, z), (x, y, z+height)))
    for i in range(len(rim)):
        a, b = start+2*i, start+2*((i+1) % len(rim))
        m.faces.append((a, b, b+1, a+1))
        m.smooth.append(True)
        m.colors.append(mat)


def bands(body, lid, w, depth, seam, h, inset, width, mat, fine=False, compact=False):
    """Separate tucked ends on each side of the seam. Top strap passes over the first."""
    t = min(w, depth)*.005
    for j, half in enumerate((w/2, depth/2)):
        for sign in (-1, 1):
            start = len(body.verts)
            a = half-inset
            path = [(a-3*t, t), (a+.85*t, 3.3*t), (a+.85*t, seam-3*t), (a-2*t, seam-t)]
            if compact:
                # A double-sided fold sits directly on the printed paper backing.
                d.strip(body, [[(x, y, z) for y in (-width/2, width/2)] for x, z in path], mat)
            else:
                body.sweep([(x, 0, z) for x, z in path], c.rounded(1.5*t, width, 0), mat)
            if fine:
                for edge in (-1, 1):
                    d.patch(body, [(a+1.7*t, edge*width*.416+v, seam/2+z)
                                   for v, z in c.rounded(.042*width, seam-7*t, 0)], "Tinsel")
            d.turned(body, start, (0, 0, 0), j*pi/2+(pi if sign < 0 else 0))
        start = len(lid.verts)
        side = [(half-3*t, seam+t), (half+t, seam+3*t), (half+t, h-2.5*t),
                (half-2*t, h+t*(.9+1.85*j))]
        path = [(s*x, 0, z) for s in (-1, 1) for x, z in (side if s < 0 else side[::-1])]
        lid.sweep(path, c.rounded(t*1.52, width, 0), mat)
        if fine:
            for edge in (-1, 1):
                d.patch(lid, [(x, edge*width*.416+v, h+t*(1.77+1.85*j))
                              for x, v in c.rounded(2*half-5*t, .042*width, 0)], "Tinsel")
        d.turned(lid, start, (0, 0, 0), j*pi/2)


def parcel(m, size, paper, silk, fine=False, lid_mesh=None, width=None, compact=False):
    """Build locally about the foot. Supplying a lid mesh also opens the lined well."""
    w, depth, h = size
    u = min(w, depth)
    inset = .026*u
    lid = m if lid_mesh is None else lid_mesh
    seam = h-min(.15*u, .22*h)
    if lid_mesh is not None:
        seam = PIVOT[2]
    carton(m, w-2*inset, depth-2*inset, .0004, seam-.005*u, paper,
           hollow=lid_mesh is not None, fine=fine)
    carton(lid, w, depth, seam, h, paper, lid=True, fine=fine)
    if not compact:
        hem(lid, w+.004*u, depth+.004*u, seam+.016*u, .012*u, "GoldMetal", .039*u)
    hem(m, w-2*inset-.006*u, depth-2*inset-.006*u, seam-.014*u, .015*u,
        "GiftVelvet", .038*u)
    bands(m, lid, w, depth, seam, h, inset, width or .166*u, silk, fine, compact)


def bow(m, p, span, silk, angle=0, fine=False, tails=True):
    """Half-span scale. A pinched, pleated web twists through each returning eye."""
    start = len(m.verts)
    # X, Y, elevation, half-width, roll. The return sits just above the lid.
    stations = ((.04, 0, .18, .10, .60), (.24, .035, .34, .17, .43),
                (.52, .079, .51, .225, .23), (.76, .092, .55, .255, -.06),
                (.93, .067, .48, .27, -.26), (1, .028, .34, .263, -.34),
                (.96, -.025, .19, .25, -.24), (.79, -.08, .092, .23, -.09),
                (.52, -.09, .074, .18, .06), (.26, -.057, .106, .14, .33),
                (.045, -.014, .158, .08, .58))
    if not fine:
        # On the small bows the knot conceals both neck transitions.
        stations = stations[:1]+stations[2:-2]+stations[-1:]
    for s in (-1, 1):
        rows = []
        for i, (x, y, z, width, roll) in enumerate(stations):
            a, b = stations[max(0, i-1)], stations[min(i+1, len(stations)-1)]
            dx, dz = b[0]-a[0], b[2]-a[2]
            length = hypot(dx, dz)
            # Cross section in the normal plane. Reverse the pleat underneath.
            section = ((-1, 0), (0, -.037), (1, 0), (1, .029), (0, -.008), (-1, .029))
            if not fine:
                section = ((-1, 0), (0, -.036), (1, 0))
            row = []
            for u, v in section:
                normal = u*width*sin(roll)+v
                row.append((s*(x-dz/length*normal), y+u*width*cos(roll)-v*sin(roll),
                            z*(1 if s == 1 else .94)+dx/length*normal))
            rows.append(row)
        if fine:
            m.stack(rows, silk)
            # Gilt rolled selvedge on the camera-facing lip.
            d.tube(m, [row[0] for row in rows], .012, "Tinsel", 4)
        else:
            # Share the central pleat along the folded fabric. At this scale
            # a single two-sided web keeps the return open from either side.
            base = len(m.verts)
            for row in rows:
                m.verts.extend(row)
            for k in range(base, base+3*(len(rows)-1), 3):
                for j in (k, k+1):
                    m.faces.append((j, j+1, j+4, j+3))
                    m.colors.append(silk)
                    m.smooth.append(True)
        if tails:
            tail(m, s, silk, fine)
    if not fine:
        m.ball((0, -.049, .199), (.23, .28, .198), silk, 6, 2)
    else:
        m.box((0, -.049, .199), (.39, .47, .36), silk, .079, .105)
        for s in (-1, 1):
            m.box((s*.136, -.049, .20), (.022, .482, .371), "Tinsel", .009)
    m.verts[start:] = [(span*x, span*y, span*z) for x, y, z in m.verts[start:]]
    d.turned(m, start, p, angle)


def tail(m, s, silk, fine):
    """Flared bias cut with the tip curling back up off the paper."""
    rows = []
    path = (
            (.06, -.05, .148, .11, .22), (.24, -.31, .065, .15, .07),
            (.43, -.52, .056, .18, -.08), (.60, -.69, .128, .19, -.34),
            (.71, -.84, .178, .18, .04), (.74, -1.04, .126, .17, .31),
            (.77, -1.19, .061, .21, .06), (.85, -1.30, .123, .23, -.32))
    if fine:
        # Fan around the hazard medallion. Both inner edges clear its bezel.
        path = ((.06, -.05, .148, .11, .22), (.385, -.195, .088, .135, .07),
                (.675, -.381, .056, .167, -.08), (.846, -.564, .128, .171, -.34),
                (.921, -.79, .178, .177, .04), (.92, -1.04, .126, .17, .31),
                (.906, -1.19, .061, .168, .06), (.887, -1.30, .123, .183, -.32))
    for x, y, z, width, roll in path:
        # The two free ends relax at different rates once they leave the knot.
        if s < 0:
            y *= .90
            roll *= -.88
            z += .04*y*y
        rows.append([(s*(x+u*width), y+u*width*.32, z+u*roll*width+v)
                     for u, v in ((-1, 0), (1, 0), (1, .026), (-1, .026))])
    if fine:
        m.stack(rows, silk)
        d.wire(m, [row[2] for row in rows], .009, "Tinsel", 4)
    else:
        d.strip(m, [rows[i][:2] for i in (0, 2, 3, 4, 6, 7)], silk)


def tag(m, p, size, string, slant=.22, ornate=False):
    """Shoulder-cut writing tag suspended from a brass eye. Front faces -Y."""
    x, y, z = p
    compact = size < .4 and not ornate
    for a, b in zip(string, string[1:]+[p]):
        m.rod(a, b, .016*size, "FabricTwine", 3 if compact else 5)
    start = len(m.verts)
    shape = [(-.14, .12), (-.30, -.06), (-.30, -.84),
             (.30, -.84), (.30, -.06), (.14, .12)]
    if compact:
        # On the small parcels a punched paper tag only needs one sheet.
        d.patch(m, [(u, -.011, v) for u, v in shape], "TagVellum")
        for r, t, mat in ((.071, -.023, "Brass"), (.036, -.033, "GiftInk")):
            d.patch(m, [(r*u, t, r*v) for u, v in c.circle(6)], mat)
    else:
        m.prism(shape, -.011, .008, "TagVellum")
        m.smooth[-2:] = [False, False]
        m.cyl((0, -.016, 0), .068, .019, "Brass", "Y", 9)
        m.cyl((0, -.029, 0), .031, .012, "GiftInk", "Y", 6)
    for v, length in ((-.568, .435), (-.668, .276)):
        d.patch(m, [(u-.214, -.019, v+t) for u, t in
                    ((0, 0), (length, 0), (length, .036), (0, .036))], "GiftInk")
    m.glint((0, -.025, -.265), .174, "ClaretTin", points=5, height=.19)
    if ornate:
        for u in (-.24, .24):
            d.patch(m, [(u+a, -.018, -.449+b) for a, b in c.rounded(.019, .708, 0)], "GoldMetal")
    a, b = cos(slant)*size, sin(slant)*size
    m.verts[start:] = [(x+a*u-b*v, y+size*t*(1 if ornate else .6), z+b*u+a*v) for u, t, v in m.verts[start:]]


PIVOT = (0, 1.044, 1.457)
STYLES = {
    "boost": ("WrapPlaidRed", "SatinChampagne", "FFB513"),
    "spin": ("WrapSnowNavy", "SatinOrchid", "FF64FF"),
    "sticky": ("WrapDotsGreen", "SatinFern", "99FF20"),
}


def seal(m, kind, p, radius, wall=False):
    """Raised gold bezel and luminous inlay. Up on the lid maps to travel (-Y)."""
    start = len(m.verts)
    glow = "GiftLight"+kind
    n = 24 if not wall else 20
    m.profile((0, 0, 0), [(0, 1), (.054, 1), (.082, .945), (.084, .884)],
              ["Brass", "GoldMetal", "Midnight"], n)
    if kind == "spin":
        rows = []
        for i in range(43):
            t = i/42
            a = t*3.3*pi-.58
            rows.append([(r*cos(a), r*sin(a), .095)
                         for r in (.042+.637*t, .147+.695*t)])
        d.strip(m, rows, glow)
    elif kind == "boost":
        d.patch(m, [(x, y, .095) for x, y in
                    ((-.61, .13), (-.055, .743), (.423, .743), (.033, .177),
                     (.564, .177), (-.35, -.814), (-.123, -.105), (-.61, -.105))][::-1], glow)
    else:
        goo = [(-.71, .28), (-.51, .51), (-.21, .64), (.29, .59), (.55, .47), (.71, .28)]
        for i, (x, y) in enumerate(((.52, -.22), (0, -.57), (-.52, -.08))):
            goo.extend((x+.19*cos(j*pi/6), y-.19*sin(j*pi/6)) for j in range(7))
            if i < 2:
                goo.extend(((x-.206, .045), (x-.26, .101), (x-.314, .045)))
        d.patch(m, [(x, y, .095) for x, y in goo[::-1]], glow)
        m.ball((-.519, -.455, .097), (.104, .119, .006), glow, 8, 2)
    x, y, z = p
    for i in range(start, len(m.verts)):
        a, b, h = [radius*v for v in m.verts[i]]
        m.verts[i] = (x+a, y-h, z+b) if wall else (x-a, y-b, z+h)


def hardware(box, lid):
    """Interleaved knuckles share the X pin. Upper leaves travel with the lid."""
    for sign in (-1, 1):
        x = sign*.575
        centre = (x, *PIVOT[1:])
        # Keep the turning radius inside the clearance at the rolled rear rim.
        box.cyl(centre, .012, .512, "Silver", "X", 8)
        box.cyl(centre, .021, .249, "Brass", "X", 10, .004)
        box.box((x, 1.032, 1.36), (.244, .029, .196), "Brass", .012)
        for s in (-1, 1):
            u = x+s*.186
            lid.cyl((u, *PIVOT[1:]), .021, .111, "GoldMetal", "X", 10, .004)
            # A bent hinge leaf reaches past the overhanging lid to the pin.
            lid.prism([(1.049, 1.457), (1.062, 1.457), (1.094, 1.501),
                       (1.094, 1.647), (1.075, 1.647), (1.075, 1.503)],
                      u-.052, u+.052, "Brass", "X")
            lid.smooth[-2:] = [False, False]
            box.bead((x+s*.067, 1.051, 1.313), .024, "Silver", axis="Y", depth=.012)
            lid.bead((u, 1.093, 1.606), .021, "Silver", axis="Y", depth=.007)


def gift(asset, kind):
    """Box stays grounded. Lid swings about local X at PIVOT from 0 to -105 degrees."""
    root = c.new_root(asset)
    paper, silk, rgb = STYLES[kind]
    c.define("GiftLight"+kind, rgb, .21, coat=.57, glow=1.65)
    box, lid = Mesh(), Mesh()
    parcel(box, (2.162, 2.162, 1.78), paper, silk, True, lid, .407)
    box.box((0, 0, .124), (1.776, 1.776, .026), silk, .01, .067)
    box.glint((0, 0, .141), .705, "GiftLight"+kind, "Z", 5, .069)
    lid.box((0, 0, 1.45), (1.738, 1.738, .066), "GiftVelvet", .019, .075)
    lid.glint((0, 0, 1.415), .58, "GoldMetal", "Z", 5, .052)
    # Once open, the lights frame the gold star on the inside of the lid.
    for i, (u, v) in enumerate(c.circle(16, pi/16)):
        lid.ball((.732*u, .732*v, 1.414), (.048, .048, .036), d.LIGHTS[i % 4], 6, 2)
    hardware(box, lid)
    for j in range(4):
        b, l = len(box.verts), len(lid.verts)
        seal(box, kind, (0, -1.041, .747), .56, True)
        for s in (-1, 1):
            for i, x in enumerate((.326, .546, .768)):
                # Clear the knuckles at the back and the swing tag at the front.
                if (j == 2 and i != 1) or (j == 0 and s == 1 and i == 2):
                    continue
                lid.profile((s*x, -1.081, 1.633), [(-.007, .054), (.004, .059)], "Brass", 8, "Y")
                lid.bead((s*x, -1.087, 1.633), .045, d.LIGHTS[(i+j+s) % 4],
                         axis="Y", depth=.013)
            box.glint((s*.75, -1.027, .276 if s < 0 else 1.16), .117,
                      "GoldMetal", points=4, height=.17)
        d.turned(box, b, (0, 0, 0), j*pi/2)
        d.turned(lid, l, (0, 0, 0), j*pi/2)
    # Tie behind the medallion, with the tails opening to either side of it.
    start = len(lid.verts)
    bow(lid, (0, .476, 1.808), .886, silk, fine=True)
    peak = max(z for x, y, z in lid.verts[start:])
    lid.verts[start:] = [(x, y, 1.808+.392*(z-1.808)/(peak-1.808))
                         for x, y, z in lid.verts[start:]]
    seal(lid, kind, (0, -.409, 1.815), .606)
    tag(lid, (.677, -1.085, 1.553), .42,
        [(.08, .45, 1.904), (.402, .14, 1.834), (.625, -.19, 1.816),
         (.621, -.61, 1.811), (.708, -.99, 1.814),
         (.709, -1.09, 1.75)], .279)
    for s in (-1, 1):
        powder(lid, (s*.65, .91, 1.791), (.77, .342, .226), s*.76, 12)
        powder(lid, (s*.906, .721, 1.806), (.32, .486, .169), 2*s)
        powder(lid, (s*.806, -.894, 1.785), (.47, .36, .173), s)
    box.emit("Box", root)
    lid.verts = [(x, y-PIVOT[1], z-PIVOT[2]) for x, y, z in lid.verts]
    lid.emit("Lid", root, pos=PIVOT)
