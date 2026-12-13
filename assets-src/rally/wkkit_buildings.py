"""Workshop Run architecture, enamel lettering and wayside ornament. Metres, Z up."""
from math import pi, sin, cos, hypot
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh

# Manifest note for sections[].dressing and routes[].sections[].dressing.
# kind                  existing source(s) in assets-src/rally
# flags, bunting        deco_banner_pole.py
# lampPosts, lanterns   deco_lamp_post.py (coach lantern)
# garland, lights       deco_garland_lights.py
# boughs                deco_garland_lights.py / deco_wreath_big.py
# giftStacks            deco_present_pile.py
# snowBank              deco_snowbank_long.py / deco_snowbank_corner.py
# treeLine              deco_fir_small.py / deco_fir_medium.py / deco_fir_large.py
# rocks                 deco_snow_rock.py
# iceShore              deco_frozen_pond.py / deco_snow_rock.py
# cottages              deco_cottage_lit.py
# bushes                deco_fir_small.py (squat scaled instance)
# snowmen               prop_snowman.py
# candyCanes            prop_candy_cane_tree.py
# cliffLip              deco_snow_rock.py for scatter only, lip is a separate element
# crowd                 no matching deco_* file in this checkout

c.define("WkChestnut", "8F4227", .69, coat=.19)
c.define("WkLarch", "BB6835", .63, coat=.21)
c.define("WkEspresso", "47232B", .59, coat=.15)
c.define("WkMint", "006151", .34, coat=.58)
c.define("WkCookie", "C66B2D", .81, coat=.04)
c.define("WkCocoa", "642C20", .57, coat=.36)
c.define("WkLantern", "FFBE50", .14, coat=.95, glow=1.7, alpha=.49)
c.define("WkIceLamp", "72E4FF", .23, glow=3)
c.define("WkLetter", "FFF3CF", .28, glow=.48)
c.define("WkAmber", "AD500F", .29, coat=.75)
c.define("WkLake", "087EBB", .29, coat=.75)
c.define("WkOven", "D8390F", .29, coat=.75)


def panel(m, x, y, z, w, h, mat, r=0):
    d.patch(m, [(x+u, y, z+v) for u, v in c.rounded(w, h, r, 2)], mat)


def plaque(m, p, w, depth, h, mat, r=.13):
    x, y, z = p
    m.stack([[(x+u, y+t, z+v) for u, v in c.rounded(w, h, r, 2)]
             for t in (-depth/2, depth/2)], mat, caps=False)


def lights(m, path, radius, wire=True):
    if wire:
        d.tube(m, path, radius*.24, "CastIron", 4)
    for i, p in enumerate(path):
        m.ball(p, (radius, radius, radius*1.18), d.LIGHTS[i % 4], 6, 1)


def swag(m, p, width, drop, r, count=12, flags=False):
    """Sagging fir garland with overlapping sprays, sockets and optional pennants."""
    x, y, z = p
    path = [(x+width*(i/count-.5), y, z-drop*4*i*(count-i)/count**2)
            for i in range(count+1)]
    d.tube(m, path, r, "FirDark", 6)
    for i, (a, b, h) in enumerate(path):
        if i:
            start, _, prev = path[i-1]
            mid = (a+start)/2
            level = (prev+h)/2
            d.jewel(m, (start-.42*r, b, prev-.75*r),
                    [(mid, b+r*(u-.32), level+v*r*1.18) for u, v in c.circle(5)],
                    (a+.54*r, b, h+.42*r), "Fir" if i % 2 else "PineTips")
            if flags:
                w = (a-start)*.4
                d.patch(m, [(mid-w, b, level), (mid, b-.08, level-.37),
                            (mid+w, b, level)], ("Satin", "Gold", "Teal")[i % 3])
        m.ball((a, b-r, h-.36*r), (.69*r, .66*r, .83*r), d.LIGHTS[i % 4], 6, 1)


def powder(m, p, size, seed=0, slope=0, steps=2):
    """Soft snow load on a ledge. Size is full width, depth, thickness.

    The lower roll bulges below the support and tucks back underneath. Offset
    the cap of the mound from its footprint so it looks wind-loaded.
    """
    x, y, z = p
    w, depth, height = size
    rows = []
    for span, level in ((.73, -.43), (.963, -.29), (1, .005),
                        (.917, .278), (.664, .459), (.314, .545)):
        row = []
        r = min(w, depth)*span*.44
        for j, (u, v) in enumerate(c.rounded(w*span, depth*span, r, steps)):
            t = seed+2.19*j
            drift = .067*sin(t)+.034*cos(1.59*t)
            row.append((x+u+.086*w*(1-span)*sin(seed),
                        y+v+.104*depth*(1-span)*cos(seed),
                        z+slope*v+height*(level+drift)))
        rows.append(row)
    m.stack(rows, "Powder")


def gable(m, half, front, back, edge, rise, wood):
    """Plank fascia under deep snow, rolled over the verge and both eaves."""
    ridge = edge+rise
    section = [(-half+.36, edge-.28), (0, ridge-.28), (half-.36, edge-.28),
               (half-.36, edge+.16), (0, ridge+.16), (-half+.36, edge+.16)]
    m.stack([[(x, y, z) for x, z in section] for y in (front+.18, back-.18)],
            wood, smooth=False)
    # Round each end in depth as well as across the pitch. Left/right shoulders
    # vary independently along the roof, without seams between snow pillows.
    rows = []
    ends = [(front, .29), (front+.084, .69), (front+.247, .932)]
    stations = ends+[(front+.483+(back-front-.966)*i/16, 1) for i in range(17)]
    stations += [(front+back-y, scale) for y, scale in reversed(ends)]
    for i, (y, scale) in enumerate(stations):
        def flank(s):
            sag = .146*sin(1.78*i+s)+.096*cos(2.49*i-s)
            w = half-.296*(1-scale)-.044*(1-cos(i*1.59+s))
            if i == 10:
                w = half
            pts = [(w-.46, edge+.127), (w-.391, edge-.172+sag),
                   (w-.241, edge-.257+sag), (w-.071, edge-.168+sag),
                   (w, edge+.06+sag), (w-.029, edge+.357+sag*.68),
                   (w-.231, edge+.647+sag*.52), (w-.57, edge+.857+sag*.25)]
            for f in (.82, .58, .34, .12):
                h = ridge-rise*f+.693+.106*sin(1.32*i+s*13*f)+.047*cos(i+f*8)
                pts.append((half*f, h))
            pts.append((.273, ridge+.742+.088*sin(i+s)))
            return [(s*x, y, h*scale+(ridge-rise*x/half+.345)*(1-scale)) for x, h in pts]
        rows.append([(0, y, ridge+.058+.181*(1-scale))]+flank(1)+
                    [(0, y, ridge+.812+.061*sin(i)-.211*(1-scale))]+flank(-1)[::-1])
    m.stack(rows, "Powder")
    for y in (front, back):
        path = [(i*(half-.353)/14, y, ridge-.21-rise*abs(i)/14-.09*abs(sin(i)))
                for i in range(-14, 15)]
        lights(m, path, .112)


# Single-stroke capitals on a 4 by 6 grid. Mitred enamel strips need no font,
# text conversion, booleans or triangulation of contours with holes.
_GLYPHS = {
    "A": ("002640", "1232"), "B": ("00063645443303", "3342413000"),
    "E": ("46060040", "0333"), "F": ("000646", "0333"),
    "H": ("0006", "4046", "0343"), "I": ("0646", "2620", "0040"),
    "K": ("0006", "460340"), "L": ("060040",),
    "M": ("0006224640",), "N": ("00064046",),
    "O": ("011030414536160501",), "P": ("00063645443303",),
    "R": ("00063645443303", "2340"),
    "S": ("453616050413334241301001",),
    "V": ("062046",), "X": ("0046", "0640"), "Y": ("062346", "2320"),
}


def lettering(m, text, p, width, height, mat="WkLetter"):
    x, y, z = p
    step = width/len(text)
    for i, ch in enumerate(text):
        for j, stroke in enumerate(_GLYPHS[ch]):
            xy = [(int(a), int(b)) for a, b in zip(stroke[::2], stroke[1::2])]
            loop = xy[0] == xy[-1]
            if loop:
                xy.pop()
            rows = []
            for k, (a, b) in enumerate(xy):
                normals = []
                for q in (k-1, k):
                    if not loop and not 0 <= q < len(xy)-1:
                        continue
                    u, v = xy[q]
                    l, h = xy[(q+1) % len(xy)]
                    length = hypot(l-u, h-v)
                    normals.append(((v-h)/length, (l-u)/length))
                nx, nz = map(sum, zip(*normals))
                scale = .56/max(.78, nx*normals[0][0]+nz*normals[0][1])
                rows.append([(x+step*(i+.5-len(text)/2+(a-2+s*nx*scale)/6.65),
                              y-j*.002, z+height*(b-3+s*nz*scale)/7.2)
                             for s in (1, -1)])
            if loop:
                rows.append(rows[0])
            d.strip(m, rows, mat)


def emblem(m, kind, p, r):
    """Raised pictograms inset into a dark roundel. Front faces -Y."""
    x, y, z = p
    m.cyl(p, r, .048, "GoldMetal", 'Y', 24)
    m.cyl((x, y-.027, z), .91*r, .018, "Midnight", 'Y', 24)
    face = y-.05

    def line(a, b, width=.07, mat="WkLetter"):
        m.rod((x+r*a[0], face, z+r*a[1]), (x+r*b[0], face, z+r*b[1]),
              r*width, mat, 6)

    if kind == "floe":
        for a, b in c.circle(6, pi/2):
            line((0, 0), (.78*a, .78*b), .063, "WkIceLamp")
            for s in (-1, 1):
                line((a*.39, b*.39), (.61*a-s*.21*b, .61*b+s*.21*a), .051)
        m.glint((x, face-.02, z), .27*r)
    elif kind == "mill":
        m.ring((x, face, z), r*.57, r*.093, "StarGold", n=20, sides=5)
        for a, b in c.circle(8):
            line((0, 0), (.73*a, .73*b), .064)
            line((.72*a-.17*b, .72*b+.17*a), (.72*a+.17*b, .72*b-.17*a),
                 .084, "WkLarch")
        m.bead((x, face-.016, z), r*.21, "GoldMetal", 8, axis="Y", depth=.052)
    elif kind == "oven":
        path = [(-.65, -.49)]+[(.65*cos(i*pi/10), -.03+.65*sin(i*pi/10))
                               for i in range(10, -1, -1)]+[(.65, -.49)]
        d.tube(m, [(x+r*a, face, z+r*b) for a, b in path], r*.081, "WkLetter")
        line((-.68, -.49), (.68, -.49))
        for k, mat in enumerate(("WkOven", "Flame")):
            d.patch(m, [(x+r*a*(1-.46*k), face-.015*k, z+r*(b*(1-.43*k)-.16*k))
                        for a, b in ((-.32, -.17), (-.3, .14), (-.17, .02),
                                     (.04, .46), (.27, .06), (.34, -.22),
                                     (.16, -.39), (-.16, -.39))], mat)
    else:
        for k in (0, .18):
            path = [(-.69, .48), (-.38, .41), (.04, -.24), (.28, -.4), (.66, -.4)]
            d.tube(m, [(x+r*a, face, z+r*(b-k)) for a, b in path],
                   .065*r, "WkLetter" if not k else "Gold")
        panel(m, x+.26*r, face, z+.26*r, .56*r, .49*r, "Satin")
        panel(m, x+.26*r, face-.007, z+.26*r, .12*r, .49*r, "Gold")
        d.bow(m, (x+.26*r, face, z+.54*r), .19*r, "GiltSilk", False)


def sign(asset, kind, words, color, direction):
    root = c.new_root(asset)
    m = Mesh()
    for s in (-1, 1):
        start = len(m.verts)
        d.timber_foot(m, 1.55*s, 4.68, .09)
        d.turned(m, start, (0, .066, 0), 0)
        for h in (.39, 1.42):
            m.cyl((1.55*s, .066, h), .121, .105, "GoldMetal", n=8)
        m.box((s*1.55, .107, 1.31), (.23, .24, .35), "WkMint", .035)
    plaque(m, (0, .037, 3.15), 4, .226, 3.18, "WkEspresso", .34)
    plaque(m, (0, -.082, 3.15), 3.93, .038, 3.09, "GoldMetal", .32)
    panel(m, 0, -.104, 3.15, 3.79, 2.95, color, .25)
    panel(m, 0, -.109, 2.51, 3.55, 1.43, "Midnight", .17)
    for i, word in enumerate(words):
        lettering(m, word, (0, -.119, 2.837-.65*i), min(.58*len(word), 3.27), .56)
    emblem(m, kind, (-1.1*direction, -.128, 3.873), .565)
    arrow = [(-.32, -.19), (.95, -.19), (.95, -.51), (1.74, 0),
             (.95, .51), (.95, .19), (-.32, .19)]
    for size, y, mat in ((1.12, -.116, "Midnight"), (1, -.125, "Lamp")):
        d.patch(m, [(direction*(.7+size*(a-.7)), y, 3.86+size*b)
                    for a, b in arrow[::direction]], mat)
    for s in (-1, 1):
        for z in (1.79, 4.42):
            m.cyl((s*1.81, -.109, z), .052, .039, "Brass", 'Y', 6)
    for h in (1.98, 4.25):
        m.box((0, .177, h), (3.75, .082, .18), "WkChestnut", 0, .03)
        for s in (-1, 1):
            m.cyl((1.55*s, .226, h), .063, .048, "Brass", 'Y', 6)
    for i in range(5):
        panel(m, 0, .153, 2.21+i*.445, 3.8, .422, "WkChestnut" if i%2 else "Brown")
    m.emit("EnamelWayfinder", root)

    m = Mesh()
    m.box((0, 0, 4.757), (3.99, .50, .304), "Powder", .12)
    for i in range(-5, 6):
        m.ball((i*.34, -.005, 4.825), (.29, .226, .175-.024*(i % 4)), "Powder", 8, 3)
    for s in (-1, 1):
        swag(m, (.9*s, -.151, 4.697), 1.79, .135, .055, 7)
    d.bow(m, (0, -.159, 4.649), .217)
    swag(m, (0, -.101, 1.59), 3.21, .37, .085, 14)
    for s in (-1, 1):
        m.holly((s*1.55, -.166, 1.54), .278)
    m.emit("FirAndPowder", root)


c.define("WkSoot", "201B2B", .88, coat=.04)
c.define("WkFireBrick", "422323", .88, coat=.07)
c.define("WkEmber", "FF8B0C", .31, glow=2.24)
c.define("WkChocolateCookie", "642C20", .55, coat=.31)
c.define("WkToastedCookie", "A35522", .73, coat=.09)
c.define("WkDarkCookie", "471A10", .62, coat=.12)
c.define("WkOakPlank", "AD5F35", .69, coat=.15)
c.define("WkVanillaCookie", "E9A463", .72, coat=.12)
c.define("WkFirShutter", "006151", .38, coat=.55)
c.define("WkGreenWool", "006451", .83, coat=.03)
c.define("WkBannerFabric", "006151", .71, coat=.17)
c.define("WkCreamWool", "FFF3D1", .82, coat=.05)


def arch_point(i, y, inset=0, rise=2, n=24):
    """Half ellipse. The rectangular clearance ends at the spring line."""
    a = pi*(i/n-.5)
    return ((7+inset)*sin(a), y, 7+(rise+inset)*cos(a))


def arch_snow(m):
    """One soft continuous mantle over the crown with a rolled front and back."""
    rows = []
    for i in range(33):
        a = pi*(i/32-.5)
        lift = .123*sin(i*1.953)+.069*cos(i*3.167)
        lip = .13*sin(i*2.193)
        # Keep the outer edge above the impost and within the two pylons.
        section = ((-1.47, .769), (-1.778, .754+lip), (-1.934, .832+lip),
                   (-2, 1.051+lip), (-1.923, 1.305+lift), (-1.652, 1.46+lift),
                   (-1.167, 1.557+lift), (-.367, 1.629+.091*sin(i*2.64)),
                   (.546, 1.598-lift*.56), (1.298, 1.54-lift*.52),
                   (1.743, 1.394-lift), (1.956, 1.18-lip),
                   (1.951, .939-lip), (1.8, .799), (1.431, .762))
        row = []
        for y, r in section:
            # The snow rounds off into the shoulders as the roof goes vertical.
            x = (7+min(r, 1, .84+.16*(r-.84)/.7))*sin(a)
            row.append((x, y, 7+(2+r)*cos(a)))
        rows.append(row)
    m.stack(rows, "Powder")


def arch_band(m, front, back, inner, outer, mat, rise=2):
    # Sweep in the transverse direction. The front steps stand proud of the
    # continuous soffit and repeat at the far end to show the depth of the bore.
    m.stack([[arch_point(i, y, r, rise) for y, r in
              ((front, inner), (front, outer), (back, outer), (back, inner))]
             for i in range(25)], mat, caps=False)


def blocks(m, colors, count=24, inner=.24, outer=.83, y=-1.76):
    """Individually tapered voussoirs with dark mortar visible at the joints."""
    for i in range(count):
        m.stack([[arch_point(j, depth, r, n=count) for j, r in
                  ((i+.036, inner), (i+.964, inner), (i+.964, outer), (i+.036, outer))]
                 for depth in (y-.028*(i%2), -1.399)], colors[i % len(colors)])


def portal(root, pier, beam, trim, glow, glass="WkLantern", kind="hall"):
    """Four-metre vaulted entrance, curved lining above the 14 by 7 m road."""
    m = Mesh()
    oven = kind == "oven"
    lining = "WkFireBrick" if oven else "WkSoot"
    for s in (-1, 1):
        # Recess the mill axle and the open oven leaf into the outboard cheek.
        narrow = s > 0 and kind in ("mill", "oven")
        outer = 7.61 if narrow else 7.93
        x = s*(7.07+outer)/2
        w = outer-7.07
        if kind == "mill" and s < 0:
            m.box((x, .197, 5.14), (w, 3.59, 3.76), pier, 0)
            m.box((-7.369, .197, 1.64), (.598, 3.59, 3.28), pier, 0)
        elif oven:
            m.box((x+s*.168, .197, 3.51), (w-.336, 3.59, 7.02), pier, 0)
        else:
            m.box((x, .197, 3.51), (w, 3.59, 7.02), pier, 0)
        face = 7.377 if oven else 7.053
        m.box((s*face, .19, 3.52), (.08, 3.55, 6.99), lining, 0)
        for y in (-1.64, 1.815):
            m.box((s*(7.21 if oven else 7.117), y, 3.53), (.42 if oven else .234, .301, 6.98), trim, 0, .034)
        for z, h, mat in ((.223, .446, "CastIron"), (.543, .151, trim),
                          (6.615, .225, trim), (6.884, .315, beam)):
            m.box((x, .059, z), (w+(.14 if z>1 else .008), 3.845, h), mat, 0, .044)
        # Loose snow gathers against each shoe, clear of the lane.
        for j in range(3):
            r = .398+.072*cos(4*j+s)
            m.ball((x, (j-1)*1.126, r), ((w+.126)/2, .868, r), "Powder", 8, 3)
        # Inset panel between the two illuminated strips.
        for y in (-1.087, 1.196):
            m.box((s*7.029, y, 3.526), (.056, .126, 5.174), glow, 0)
        for z in (.948, 6.062):
            m.box((s*7.029, .054, z), (.055, 2.324, .122), trim, 0)
        plaque(m, (s*7.539, -1.647, 2.178), .745, .173, 2.836, trim)
        panel(m, s*7.539, -1.742, 2.178, .568, 2.588, lining, .18)
        panel(m, s*7.539, -1.748, 2.178, .134, 2.147, glow)
        for z in (1.159, 3.197):
            m.glint((s*7.539, -1.764, z), .241, "GoldMetal")
        m.box((s*7.5, -1.566, 5.026), (.914, .672, .191), trim, .053)
        scale = 1.12 if kind == "hall" else .968
        start = len(m.verts)
        d.lantern(m, (s*7.5, 0, 5.105), scale, glass)
        # Half-depth mounting recess exposes the flame in front of the panel.
        for i in range(start, len(m.verts)):
            a, b, h = m.verts[i]
            m.verts[i] = a, -1.723+.594*b, h
        m.box((s*7.5, -1.664, 4.692), (.171, .188, .66), "RubySilk", 0, .027)
        d.wreath(m, (s*7.5, -1.734, 4.161), .431, 10)
        d.bow(m, (s*7.54, -1.805, 6.861), .398)
    m.emit("RecessedJambs", root)

    m = Mesh()
    # Unbroken barrel vault. The inside is deliberately dark so the separate
    # transverse rings read as a succession of smaller openings in perspective.
    arch_band(m, -1.455, 1.993, .024, .87, beam)
    d.strip(m, [[arch_point(i, y, .009) for y in (-1.445, 1.995)]
                for i in range(25)], lining)
    arch_band(m, -1.828, -1.385, 0, .206, trim)
    arch_band(m, -1.698, -1.374, .195, .862, beam)
    arch_band(m, -1.846, -1.406, .825, .971, trim)
    arch_snow(m)
    arch_band(m, 1.776, 2, 0, .328, trim, 1.774)
    for y, rise in ((-1.305, 1.686 if oven else 1.805), (1.368, 1.621)):
        # Taper the reveal at the springing instead of intruding into the road.
        for low, high, depth, mat in ((rise-.055, 2.041, .185, "CastIron"),
                                      (rise, rise+(.257 if oven else .115), .033, glow)):
            m.stack([[arch_point(i, y+v, r, h) for v, r, h in
                      ((-depth if mat == glow else 0, 0, low),
                       (-depth if mat == glow else 0, .061, high),
                       (.028 if mat == glow else depth, .061, high),
                       (.028 if mat == glow else depth, 0, low))]
                     for i in range(25)], mat, caps=False)
    for i in (4, 8, 12, 16, 20):
        d.strip(m, [[arch_point(j, y, .001, 1.981) for j in (i-.139, i+.139)]
                    for y in (-1.224, 1.446)], "WkEmber" if oven else glow)
    for s in (-1, 1):
        swag(m, (s*5.237, -1.781, 7.819), 3.194, .247, .111, 8, flags=True)
        # Tie the garland ends back to the face of the arch.
        for x in (3.64, 6.834):
            z = 7+2.355*(1-(x/7.355)**2)**.5
            m.rod((s*x, -1.78, 7.81), (s*x, -1.783, z), .041, "Brass", 5)
    m.emit("SteppedArchivoltAndVault", root)
