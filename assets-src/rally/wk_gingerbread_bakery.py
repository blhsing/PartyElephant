"""Static candy shop beside the separate u104 wafer bridge."""
from math import pi, sin, cos
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh
import wkkit_buildings as k

ASSET = "wk_gingerbread_bakery"
BUDGET = 13000
TEX_RES = 1024
MANIFEST = {
    "size": [21, 14, 15],
    "attach": "bakery (224.956, 2, 64), heading 0, shopfront -Y toward canal.",
    "animated": {},
    "notes": "Static candy shop beside the separate u104 wafer bridge.",
}


SWEETS = ("RubyGlass", "Teal", "Gold", "Pink", "Lime", "Purple")


def mint(m, x, y, z, r):
    """Twisted peppermint wheel with swept alternating sugar wedges."""
    m.cyl((x, y, z), r, .19*r, "CaneIvory", "Y", 20, .056*r)
    for i in range(6):
        a = i*pi/3
        d.strip(m, [[(x+r*t*cos(a+v+t*.824), y-r*.104,
                      z+r*t*sin(a+v+t*.824)) for v in (.51, 0)]
                    for t in (.042, .49, .93)], "CaneRed")
    m.bead((x, y-r*.112, z), .143*r, "Icing")


def arched(m, x, z, w, h, y, color):
    r = w/2
    poly = [(x-r, z), (x+r, z)]
    poly += [(x+r*cos(i*pi/8), z+h-r+r*sin(i*pi/8)) for i in range(9)]
    m.stack([[(a, t, b) for a, b in poly] for t in (y, y+.244)], color, caps=False)


def windows(m, p, angle, locations):
    start = len(m.verts)
    for i, x in enumerate(locations):
        arched(m, x, 1.135, 2.989, 3.8, -.12, "WkChocolateCookie")
        arched(m, x, 1.331, 2.531, 3.36, -.188, "Window")
        for s in (-1, 1):
            k.panel(m, x+s*.431, -.2, 2.49, .114, 2.32, "WkChocolateCookie")
        for h in (2.417, 3.464):
            k.panel(m, x, -.212, h, 2.668, .118, "WkChocolateCookie")
        for a in (pi/4, pi/2, 3*pi/4):
            m.rod((x, -.222, 3.45), (x+1.251*cos(a), -.222, 3.45+1.251*sin(a)),
                  .057, "WkChocolateCookie", 4)
        path = [(x+1.443*cos(j*pi/10), -.217, 3.444+1.443*sin(j*pi/10))
                for j in range(11)]
        d.tube(m, path, .139, "Icing", 5)
        for j in range(1, 10, 2):
            a, b, h = path[j]
            m.bead((a, b-.114, h), .165, SWEETS[(i+j//2) % 6], 5)
        m.box((x, -.163, 1.234), (3.237, .598, .322), "WkChocolateCookie", 0, .079)
        m.ball((x, -.312, 1.419), (1.649, .348, .181), "Icing", 8, 2)
    d.turned(m, start, p, angle)


def frosting(m):
    k.gable(m, 10.5, -5.5, 7.403, 6.26, 5.67, "WkChocolateCookie")
    for s in (-1, 1):
        # Four ordered courses, each glazed in one fruit colour.
        for i in range(4):
            x = s*(1.384+i*2.498)
            for j in range(5):
                y = -3.896+2.41*j
                if 3 < x < 7 and 1.5 < y < 5.5:
                    continue
                z = 12.662-abs(x)*.54
                m.stack([[(x+a*r, y+b*r, z+h-s*.54*a*r) for a, b in c.circle(7)]
                         for r, h in ((.779, -.292), (.69, .476), (.363, .722))],
                        ("WkCherry", "WkApricot", "WkApple", "WkCherry")[i])
        for i in range(14):
            y = -4.943+.865*i
            m.ball((s*10.155, y, 6.352), (.339, .535, .43+.231*sin(i*5.7)),
                   "Icing", 6, 2)
            if i % 2:
                m.profile((s*10.264, y, 6.291), [(-.929, .041), (-.848, .151),
                          (-.478, .133), (-.141, .224), (.031, .218)], "Icing", 5)
        for y in (-5.43, 7.256):
            path = []
            for j in range(25):
                x = j*.411
                z = 11.971-.54*x-.295*abs(sin(j*pi/4))
                path.append((s*x, y, z))
            d.tube(m, path, .156, "Icing", 4)
    # Chimney built of chocolate wafer layers, with dripping icing and a dark bore.
    for j in range(7):
        m.box((5.214, 3.382, 9.41+j*.609), (2.33, 2.33, .626),
              "WkCookie" if j%2 else "WkChocolateCookie", 0, .064)
    k.powder(m, (5.214, 3.382, 13.553), (2.973, 3.006, .664), 1.245, steps=3)
    m.box((5.214, 3.382, 13.787), (1.482, 1.482, .426), "WkDarkCookie", .04)
    for j, (a, b) in enumerate(c.circle(16)):
        h = .524+.218*cos(j*4)
        m.ball((5.214+1.197*a/max(abs(a), abs(b)), 3.382+1.197*b/max(abs(a), abs(b)),
                13.216), (.226, .238, h), "Icing", 6, 2)


def display(m):
    for s in (-1, 1):
        # Crooked striped standards hold coach lanterns clear of the wafer doors.
        d.cane(m, (s*3.067, -5.428, .681), .125, 3.419, pi if s > 0 else 0, 5)
        m.cyl((s*3.067, -5.428, .874), .221, .347, "Brass", n=8, rim=.036)
        m.rod((s*2.267, -5.428, 3.602), (s*2.267, -5.428, 3.143), .048, "Brass")
        d.lantern(m, (s*2.267, -5.428, 2.149), .789, "WkLantern")
        # Tiered cakes on fluted stands across the lower shop windows.
        x = s*6.995
        m.box((x, -4.997, 1.472), (3.124, .788, .139), "WkChocolateCookie", 0, .089)
        for j in (-1, 0, 1):
            p = (x+.888*j, -5.055, 1.534)
            m.profile(p, [(0, .217), (.107, .079), (.203, .429)], "GoldMetal", 8)
            for tier in range(1 if j else 2):
                z = .193+tier*.318
                w = .372-.121*tier
                m.profile(p, [(z, w), (z+.21, w), (z+.272, w+.014), (z+.321, w-.053)],
                          ["WkCookie" if j else "WkChocolateCookie", "Icing", "Icing"], 7)
            m.ball((p[0], p[1], p[2]+(.556 if j else .879)), (.094,)*3,
                   "RubyGlass", 6, 2)


def storefront(m):
    for x in (-3.83, 3.83):
        start = len(m.verts)
        m.peppermint([(x, .566+i*.34) for i in range(14)], .268, sides=8, slant=.76)
        d.turned(m, start, (0, -6.516, 0), 0)
        for z in (.761, 4.628):
            m.cyl((x, -6.516, z), .372, .286, "Brass", n=10, rim=.064)
    for i in range(-5, 6):
        for j in range(2):
            m.box((i*.881, -5.165-1.282*j, .354), (.874, 1.29, .706),
                  "CaneIvory" if (i+j)%2 else "WkSugarCube", 0, .112)
    m.box((0, -7.063, .162), (3.687, .874, .324), "WkCookie", .082)
    arched(m, 0, .648, 3.565, 4.537, -4.644, "WkChocolateCookie")
    arched(m, 0, .687, 3.066, 4.189, -4.731, "WkVanillaCookie")
    # Diamond wafer embossing, clipped below the fanlight.
    for i in range(-2, 3):
        for j in range(4):
            x, z = i*.548, 1.158+.603*j
            d.patch(m, [(x+a, -4.742, z+b) for a, b in
                        ((0, -.26), (.239, 0), (0, .26), (-.239, 0))], "WkToastedCookie")
    k.panel(m, 0, -4.756, 2.12, .087, 2.88, "WkChocolateCookie")
    for s in (-1, 1):
        m.bead((s*.292, -4.836, 2.07), .154, "GoldMetal", 8)
    mint(m, 0, -4.861, 4.124, .609)
    m.prism([(-6.977, 4.8), (-4.442, 5.57), (-4.442, 5.968), (-6.977, 5.198)],
            -4.777, 4.777, "WkChocolateCookie", "X")
    for j in range(-6, 7):
        x = j*.725
        m.prism([(-7.05, 5.179), (-4.42, 5.933), (-4.42, 6.022), (-7.05, 5.286)],
                x-.3625, x+.3625, "CaneRed" if j%2 else "Icing", "X")
        m.ball((x, -7.042, 5.068), (.402, .149, .433),
               "CaneRed" if j%2 else "Icing", 8, 2)
    k.swag(m, (0, -7.108, 4.903), 8.697, .433, .152, 18)
    for s in (-1, 1):
        d.bow(m, (s*4.282, -7.224, 4.896), .457)
    k.plaque(m, (0, -4.737, 7.09), 10.21, .641, 2.369, "WkChocolateCookie", .637)
    k.panel(m, 0, -5.065, 7.09, 9.867, 2.137, "GoldMetal", .554)
    k.panel(m, 0, -5.083, 7.09, 9.641, 1.951, "Burgundy", .478)
    k.lettering(m, "BAKERY", (0, -5.106, 7.091), 8.89, 1.505)
    mint(m, 0, -4.718, 9.673, 1.254)
    m.cyl((0, -4.529, 9.673), 1.299, .298, "WkChocolateCookie", "Y", 24)
    for s in (-1, 1):
        mint(m, s*6.971, -4.566, 6.017, .608)
        k.swag(m, (s*6.998, -4.697, 5.787), 4.103, .422, .12, 8)


def build():
    c.define("WkSugarCube", "FFF6E7", .69, coat=.33)
    for key, rgb in (("WkCherry", "C51034"), ("WkApricot", "FF970D"), ("WkApple", "07AC78")):
        c.define(key, rgb, .117, coat=1)
    root = c.new_root(ASSET)
    m = Mesh()
    m.prism([(-9.36, 0), (9.36, 0), (9.36, 6.954), (0, 11.939),
             (-9.36, 6.954)], -4.52, 6.399, "WkCookie")
    m.smooth[-2:] = [False, False]
    m.box((0, .94, .403), (19.22, 11.369, .806), "WkChocolateCookie", .127)
    windows(m, (0, -4.52, 0), 0, (-6.995, 6.995))
    windows(m, (0, 6.399, 0), pi, (-6.868, -2.29, 2.29, 6.868))
    for s in (-1, 1):
        windows(m, (s*9.36, .94, 0), s*pi/2, (-2.647, 2.647))
        for y in (-4.52, 6.399):
            m.cyl((s*9.36, y, 3.55), .36, 6.36, "Icing", n=8)
            for i in range(9):
                m.bead((s*9.511, y+.208*(1 if y > 0 else -1), 1.129+i*.596),
                       .237, SWEETS[i%6])
        for i in range(12):
            x = s*(.49+i*.684)
            h = 6.062+(11.161-.52*abs(x)-6.062)*(.52+.465*sin(i*13.77))
            for y in (6.446, -4.554):
                if y < 0 and (h < 8.42 or abs(x)<1.4):
                    continue
                m.rod((x-.107, y, h), (x+.123, y, h+.243*(-1)**i),
                      .086, SWEETS[(i+1)%6], 5)
    # Wind builds up under the windows, leaving the wafer step clear.
    for s in (-1, 1):
        for j in range(6):
            h = .447+.135*sin(j*2.479+s)
            m.ball((s*9.511, -4.127+1.958*j, h), (.938, 1.528, h), "Powder", 10, 3)
            m.ball((s*9.322, -4.021+1.979*j, .287), (1.164, 1.293, .287),
                   "Powder", 8, 3)
        for j in range(3):
            h = .427+.096*sin(j*2.051+s)
            m.ball((s*(5.582+j*1.767), -4.667, h), (1.32, .81, h), "Powder", 8, 3)
        for j in range(4):
            m.ball((s*(1.193+j*2.242), 6.536, .403), (1.596, .88, .403),
                   "Powder", 8, 3)
    m.emit("BiscuitAndSugarGlass", root)
    m = Mesh()
    frosting(m)
    m.emit("GumdropsAndButtercream", root)
    m = Mesh()
    storefront(m)
    display(m)
    m.emit("WaferShopfront", root)
