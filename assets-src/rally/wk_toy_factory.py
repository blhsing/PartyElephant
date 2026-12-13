"""The roadside Toy Works. Ground at the footprint centre, front along -Y.
Reel_1 through Reel_4 turn continuously about local X at the centres of
their spindles (-26.9, -23.95, -21 or -18.05, Y=-5, Z=7.57). The take-off
guides, loose ribbon ends and parcel crane remain still.
"""
from math import cos, sin, pi
import rally_common as c
import rally_deco_kit as d
import wkkit_factory as k

ASSET = "wk_toy_factory"
BUDGET = 18000
SPINDLES = ((-26.9, -5, 7.57), (-23.95, -5, 7.57), (-21, -5, 7.57), (-18.05, -5, 7.57))
MANIFEST = {
    "size": [59.6, 36, 37.2],
    "attach": "Roadside landmark. Seat the footprint centre on level ground, local -Y facing the road. Keep the full footprint off the racing surface.",
    "animated": {"Reel_"+str(i+1): "Continuous local X rotation at spindle "+str(p)+", either direction."
                 for i, p in enumerate(SPINDLES)},
    "notes": "Three workshops and clock tower. Open central forecourt. The fir is placed independently. No track runs through this landmark.",
}

c.define("ToyWorksBrick", "AF392A", rough=.81, coat=.06)
c.define("FlueBrick", "8B3928", rough=.85, coat=.04)
c.define("LintelStone", "FFCC91", rough=.76, coat=.12)
c.define("SlateStone", "464157", rough=.92, coat=0)
c.define("DarkOakBeam", "64321E", rough=.68, coat=.24)
c.define("HollyPlank", "006045", rough=.54, coat=.33)
c.define("HoneyOak", "C47D41", rough=.53, coat=.31)
c.define("RedPlank", "96122A", rough=.45, coat=.47)
c.define("VerdigrisIron", "074645", rough=.37, metal=.4, coat=.27)
c.define("AtriumGlass", "6CCAE4", rough=.076, coat=.96, alpha=.232)
c.define("FanGlass", "FFCF76", rough=.17, coat=.63, glow=.79, alpha=.32)
c.define("EmberPane", "FF973A", rough=.23, glow=1.79)
c.define("ApricotPane", "FFC15A", rough=.24, glow=2.18)
c.define("IvoryPane", "FFE099", rough=.21, glow=2.41)
c.define("SignLight", "FFF0A2", rough=.24, glow=3.66)
c.define("EmeraldSilk", "009B70", rough=.31, coat=.42)
c.define("SteamPlume", "FFEADB", rough=1, coat=0, alpha=.55)
for key in ("WrapPlaidRed", "WrapSnowNavy", "WrapDotsGreen", "WrapStripeBlue", "WrapFoilGold"):
    c.define(key, "FFF7EE", rough=.44, coat=.37)
LIGHT = ("EmberPane", "ApricotPane", "IvoryPane")


def pane(m, x, y, z, w, h, key):
    d.patch(m, [(x+u*w, y, z+v*h) for u, v in c.rounded(1, 1, 0)], key)


def powder(m, p, length, depth, h, count=7, angle=0):
    """Scalloped powder roll. Round both ends and tuck the lower lip under."""
    start = len(m.verts)
    rows = []
    for i in range(count+1):
        t = i/count
        sway = sin(13*t+.83*p[0])
        w = (.41 if i in (0, count) else 1)*(.971+.055*sway)
        rows.append([((t-.5)*length, depth*w*u, h*w*(v+.11*sway-.085*sin(18*t+u)))
                     for u, v in ((-.28, -.29), (-.474, -.162), (-.511, .248),
                                  (-.342, .737), (.019, 1), (.324, .766), (.485, .212),
                                  (.424, -.178))])
    m.stack(rows, "Powder")
    d.turned(m, start, p, angle)


def gable(m, x, y, w, length, eave, peak, key, load):
    """Solid pitched shell with a continuous, thick snow blanket over the ridge."""
    half = w*.5
    m.prism([(x-half, .168), (x+half, .168), (x+half, eave),
             (x, peak), (x-half, eave)], y-length/2, y+length/2, key)
    m.smooth[-2:] = [False, False]
    m.box((x, y, .585), (w+.32, length+.34, 1.17), "SlateStone", 0, .168)
    reach = half+.66*load
    low = peak-(peak-eave)*reach/half
    # The underside and bargeboards remain visible below the overhang.
    cross = [(-reach, low-.186), (0, peak-.186), (reach, low-.186),
             (reach, low+.433), (0, peak+.433), (-reach, low+.433)]
    m.stack([[(x+u, y+s*(length/2+.65*load), z) for u, z in cross]
             for s in (-1, 1)], "DarkOakBeam", smooth=False)
    rows = []
    for i in range(19):
        t = i/18
        v = y+(2*t-1)*(length/2+1.01*load)
        swell = .16*sin(18*t+x)+.097*cos(34*t)
        h = load*(.592 if i in (0, 18) else 1.058+swell)
        row = [(x, v, peak+.182)]
        for s in (-1, 1):
            edge = x+s*reach
            sag = load*(.121+.166*sin(27*t+2.36*s))
            lip = [(edge-s*.19*load, v, low+.256), (edge+s*.144*load, v, low-.054-sag),
                   (edge+s*.398*load, v, low+.074-sag), (edge+s*.489*load, v, low+.42),
                   (edge+s*.231*load, v, low+.431+.621*h),
                   (x+s*reach*.654, v, .654*low+.346*peak+.382+.827*h),
                   (x+s*reach*.147, v, .147*low+.853*peak+.43+.893*h),
                   (x+s*.411*load, v, peak+.37+.922*h)]
            if s < 0:
                row += lip
            else:
                row += [(x, v, peak+.447+.965*h)]+lip[::-1]
        rows.append(row)
    m.stack(rows, "Powder")
    for s in (-1, 1):
        powder(m, (x+s*reach, y, low+.384), length+1.349*load, 1.15*load, .683*load, 12, pi/2)


def sash(m, p, angle, w, h, light):
    start = len(m.verts)
    m.box((0, 0, 0), (w, .31, h), "DarkOakBeam", 0, .066)
    pane(m, 0, -.17, 0, w-.338, h-.342, light)
    pane(m, 0, -.204, 0, .151, h, "HollyPlank")
    for s in (-1, 1):
        pane(m, 0, -.218, s*.147*h, w-.139, .143, "HollyPlank")
    m.box((0, -.134, -h/2), (w+.34, .595, .259), "LintelStone", 0, .075)
    powder(m, (0, -.313, -h/2+.145), w+.272, .634, .319, 4)
    d.turned(m, start, p, angle)


def fanlight(m, x, y):
    """Two-storey arched glazing with sandstone voussoirs and radial leadwork."""
    spring, r, sill = 10.32, 6.183, 5.691
    arch = [(cos(i*pi/18), sin(i*pi/18)) for i in range(19)]
    d.patch(m, [(x-r, y, sill), (x+r, y, sill)]+[
            (x+r*u, y, spring+r*v) for u, v in arch], "ApricotPane")
    for i in range(8):
        width = r/4
        pane(m, x+(i-3.5)*width, y-.038, (spring+sill)/2, width-.035, spring-sill, LIGHT[i % 3])
    # A second, slightly projected amber glass layer catches the sky.
    d.patch(m, [(x-r, y-.071, sill), (x+r, y-.071, sill)]+[
            (x+r*u, y-.071, spring+r*v) for u, v in arch], "FanGlass")
    for j in range(-4, 5):
        m.box((x+j*r/4, y-.168, (spring+sill)/2), (.194, .254, spring-sill),
              "VerdigrisIron", 0, .043)
    for z in (spring, (spring+sill)/2):
        m.box((x, y-.208, z), (2*r, .266, .233), "VerdigrisIron", 0, .054)
    for j, (u, v) in enumerate(arch[:-1]):
        a, b = arch[j+1]
        size = .982 if j in (8, 9) else .69
        m.prism([(x+t*f, spring+t*g) for t, f, g in (
            (r, u, v), (r+size, u, v), (r+size, a, b), (r, a, b))],
            y-.414-.048*(j % 2), y+.148, "LintelStone" if j % 3 else "HoneyOak")
        if j % 2 and j < 18:
            m.rod((x, y-.228, spring), (x+r*u, y-.228, spring+r*v), .117, "VerdigrisIron", 5)
    for radius in (2.073, 4.311, r-.064):
        d.tube(m, [(x+radius*u, y-.218, spring+radius*v) for u, v in arch],
               .129, "VerdigrisIron", 5)
    for s in (-1, 1):
        m.box((x+s*(r+.363), y-.137, (spring+sill)/2), (.712, .695, spring-sill),
              "LintelStone", 0, .09)
    m.cyl((x, y-.272, spring), 1.386, .401, "WorksGreen", 'Y', 18)
    d.star(m, (x, y-.561, spring), 1.162, "StarGold", True, 0)


def marquee(m, x, y):
    glyphs = {
        "T": ("0646", "2620"), "O": ("011030414536160501",),
        "Y": ("062346", "2320"), "W": ("0600234046",),
        "R": ("00063645443303", "2340"), "K": ("0006", "460340"),
        "S": ("46160504133342413000",),
    }
    m.box((x, y, 4.747), (16.314, .98, 3.097), "Brass", .134)
    m.box((x, y-.502, 4.747), (15.952, .264, 2.729), "WorksGreen", .094)
    powder(m, (x, y-.217, 6.254), 16.502, 1.345, .464, 13)
    for i, ch in enumerate("TOY WORKS"):
        cx = x+(i-4)*1.711
        if ch == " ":
            m.glint((cx, y-.711, 4.747), .778, "StarGold", 'Y', 5)
            continue
        for stroke in glyphs[ch]:
            points = [(cx+(int(u)-2)*.258, y-.702, 3.856+int(v)*.296)
                      for u, v in zip(stroke[::2], stroke[1::2])]
            for a, b in zip(points, points[1:]):
                m.rod(a, b, .169, "SignLight", 5)
            for p in points:
                m.bead(p, .174, "SignLight", 5)


def workshop(root):
    m = k.Mesh()
    x, y = -4.31, -5.663
    gable(m, x, 5.012, 21.496, 21.35, 14.7, 21.781, "ToyWorksBrick", 1.081)
    fanlight(m, x, y-.049)
    marquee(m, x, y-.5)
    m.box((x, y-.148, 1.639), (5.434, .543, 3.278), "DarkOakBeam", .087)
    for s in (-1, 1):
        m.box((x+s*1.212, y-.411, 1.561), (2.353, .278, 3.118), "HollyPlank", .057)
        pane(m, x+s*1.212, y-.564, 2.157, 1.699, 1.261, "EmberPane")
        m.bead((x+s*.32, y-.566, 1.341), .168, "WorksGold")
        for sign in (-1, 1):
            m.box((x+s*10.313, 5.012+sign*10.433, 7.453), (1.171, 1.186, 14.231),
                  "FlueBrick", .082)
        sash(m, (x+s*8.752, y, 8.428), 0, 2.696, 4.897, "EmberPane")
        d.wreath(m, (x+s*8.748, y-.332, 12.34), 1.542, 10)
        k.swag(m, (x+s*5.211, y-.627, 3.343), 5.104, .915, 6, True)
        powder(m, (x+s*6.866, y-.596, .435), 7.377, 2.016, .922, 9)
    for i in range(4):
        for z in (4.28, 10.732):
            sash(m, (x-10.764, -2.845+5.176*i, z), -pi/2, 2.957, 4.12, LIGHT[i % 3])
    # The glass shed sits lower than these side windows in the hero view.
    for i in range(3):
        sash(m, (x+10.761, 3.735+4.526*i, 11.37), pi/2, 2.815, 4.646, LIGHT[i])
    k.swag(m, (x+11.023, 8.582, 14.272), 13.772, 1.146, 12, True, pi/2)
    for j in range(3):
        for z in (4.124, 10.705):
            sash(m, (x+6.467*(j-1), 15.694, z), pi, 3.928, 4.492, LIGHT[j])
    path = []
    for i in range(25):
        dx = 11.354*(i/12-1)
        p = (x+dx, y-.875, 21.267-abs(dx)*.659-.228*abs(sin(i*pi/4)))
        d.bead(m, p, .231, d.BRIGHTS[i % 4])
        path.append(p)
    d.tube(m, path, .068, "Brass", 4)
    d.bow(m, (x, y-.61, 18.943), 2.286)
    m.emit("BrickWorkshop", root)


def clock_tower(root):
    m = k.Mesh()
    x, y = 10.34, -2.663
    m.box((x, y, 11.853), (7.887, 8.318, 23.706), "FlueBrick", 0, .193)
    m.box((x, y, .852), (8.182, 8.686, 1.704), "SlateStone", 0, .11)
    for z in (6.191, 14.903, 18.222, 25.551):
        m.box((x, y, z), (8.257, 8.74, .52), "LintelStone", 0, .157)
    for s in (-1, 1):
        sash(m, (x+1.475*s, y-4.179, 10.695), 0, 2.03, 5.725, "ApricotPane")
        sash(m, (x+3.946, y+s*1.61, 10.772), pi/2, 2.062, 5.803, "EmberPane")
    m.box((x, y, 21.891), (8.187, 8.635, 7.39), "HollyPlank", .131)
    for angle, offset in ((0, 4.341), (pi/2, 4.122), (pi, 4.341)):
        start = len(m.verts)
        m.profile((0, -offset, 21.908), [(-.517, 3.074), (-.363, 3.461), (.21, 3.461)],
                  "WorksGold", 24, 'Y')
        m.profile((0, -offset, 21.908), [(-.581, 2.843), (-.502, 2.965)], "IvoryPane", 24, 'Y')
        for a, b in c.circle(12):
            m.rod((a*2.291, -offset-.617, 21.908+b*2.291),
                  (a*2.687, -offset-.617, 21.908+b*2.687), .121, "DarkOakBeam", 4)
        for a, b in ((-1.465, 1.086), (1.758, 1.36)):
            m.rod((0, -offset-.703, 21.908), (a, -offset-.703, 21.908+b),
                  .227, "VerdigrisIron", 5, .104)
        m.bead((0, -offset-.756, 21.908), .367, "RubyGlass")
        powder(m, (0, -offset, 18.443), 8.289, 1.352, .65, 6)
        d.turned(m, start, (x, y, 0), angle)
    # Bell-shaped four-sided copper spire with a loose quilt of powder.
    m.stack([[(x+u, y+v, z) for u, v in c.rounded(w, w, .26)] for z, w in (
        (25.577, 9.622), (26.227, 9.622), (27.225, 5.869), (30.979, 1.388))], "VerdigrisIron")
    rows = []
    for z, w, radius in ((26.135, 9.262, .971), (26.366, 10.025, 1.15),
                          (26.963, 9.076, 1.501), (27.769, 6.176, 1.137),
                          (30.771, 2.631, .868), (31.351, 1.352, .38)):
        rows.append([(x+u, y+v, z+.151*sin(i*7.93)) for i, (u, v) in
                     enumerate(c.rounded(w, w, radius, 3))])
    m.stack(rows, "Powder")
    m.cyl((x, y, 31.565), .353, 2.637, "WorksGold", n=9)
    d.star(m, (x, y, 33.4), 2.6, "Glow", True, .387)
    d.wreath(m, (x, y-4.217, 3.423), 2.312, 14)
    k.swag(m, (x, y-4.552, 15.164), 7.875, 1.204, 9, True)
    # Snow hangs off the stone cornice in front of the tower and doors.
    powder(m, (x, y-4.262, 6.431), 8.145, 1.133, .589)
    powder(m, (x, y-4.241, .453), 8.534, 1.974, .981)
    m.emit("NorthStarClock", root)


def stack(root):
    m = k.Mesh()
    # Freestanding kiln flue behind the packing house.
    x, y = -24.202, 13.273
    m.box((x, y, 3.326), (6.043, 5.75, 6.652), "FlueBrick", 0, .163)
    m.profile((x, y, 0), [(5.615, 2.746), (6.976, 2.727), (7.346, 2.339),
              (23.627, 1.631), (24.587, 2.014), (25.973, 2.014),
              (26.019, 1.349), (24.326, 1.297)], "ToyWorksBrick", 16)
    for z, radius in ((7.024, 2.769), (15.678, 2.126), (20.753, 1.914), (24.608, 2.132)):
        m.profile((x, y, z), [(-.248, radius), (.248, radius)], "VerdigrisIron", 16)
    m.ring((x, y, 26.012), 1.729, .498, "Powder", 'Z', 18, 7)
    for i in range(5):
        size = 1.126+.307*i
        m.ball((x-.361*i-.109*i*i, y+.162*i, 26.898+1.316*i),
               (size, size*.836, size*.882), "SteamPlume", 9, 4)
    m.emit("KilnStack", root)


def bear(m, x, y, z, size, angle):
    start = len(m.verts)
    m.ball((0, 0, 1.695), (1.364, 1.123, 1.577), "HoneyOak", 10, 4)
    m.ball((0, -.121, 3.746), (1.571, 1.269, 1.418), "Beech", 10, 5)
    for s in (-1, 1):
        m.ball((s*1.162, 0, 4.764), (.606, .429, .641), "HoneyOak", 7, 3)
        m.ball((s*1.283, -.136, 1.941), (.49, .645, 1.046), "Beech", 7, 3)
        m.ball((s*.936, -.761, .614), (.759, .891, .614), "HoneyOak", 7, 3)
        m.bead((s*.589, -1.322, 3.964), .179, "Rubber")
    m.ball((0, -1.302, 3.462), (.743, .399, .544), "Cream", 8, 3)
    m.bead((0, -1.697, 3.611), .238, "Rubber")
    d.bow(m, (0, -1.302, 2.583), .876, "RubySilk", tails=False)
    for j in range(start, len(m.verts)):
        m.verts[j] = tuple(v*size for v in m.verts[j])
    d.turned(m, start, (x, y, z), angle)


def toy_train(m, x, y, z):
    # Wooden engine faces along +Y, with its driving wheels on the glass side.
    m.box((x, y, z+1.175), (3.249, 7.851, .622), "RedPlank", .097)
    m.box((x, y-2.283, z+2.99), (3.145, 2.938, 3.527), "HollyPlank", .102)
    m.box((x, y-2.283, z+4.728), (3.708, 3.39, .412), "CaneRed", .121)
    m.cyl((x, y+1.336, z+2.393), 1.24, 4.706, "CaneRed", 'Y', 12, .123)
    m.cyl((x, y+3.741, z+2.393), 1.15, .308, "Brass", 'Y', 12)
    m.cyl((x, y+2.328, z+4.01), .456, 1.693, "VerdigrisIron", n=8, end=.741)
    m.cyl((x, y+2.328, z+4.863), .81, .3, "WorksGold", n=8)
    for s in (-1, 1):
        m.box((x+s*1.593, y-2.28, z+3.411), (.116, 1.751, 1.564), "ApricotPane", 0, .033)
        for dy in (-2.776, 0, 2.776):
            m.profile((x+s*1.675, y+dy, z+.937), [(-.211, .937), (.211, .937)], "Rubber", 10, 'X')
            m.profile((x+s*1.91, y+dy, z+.937), [(-.066, .578), (.066, .578)], "WorksGold", 8, 'X')
        m.rod((x+s*1.992, y-2.776, z+.908), (x+s*1.992, y+2.776, z+.908), .129, "Silver")


def conservatory(root):
    m = k.Mesh()
    x, y = 22.367, 4.25
    front, back = -9.15, 17.65
    eave, peak, half = 8.375, 12.63, 6.372
    m.box((x, y, .761), (14.866, 27.134, 1.522), "SlateStone", .114)
    m.box((x, y, 1.582), (13.379, 27.181, .247), "Brass", 0, .186)
    # The open steel trusses sit inside single panes, avoiding nested
    # transparent solids on the sightline from the road to the toys.
    for s in (-1, 1):
        u = x+s*half
        d.patch(m, [(u, front, 1.634), (u, back, 1.634), (u, back, eave),
                    (u, front, eave)], "AtriumGlass")
        d.patch(m, [(u, front, eave), (u, back, eave),
                    (x, back, peak), (x, front, peak)], "AtriumGlass")
        m.box((u, y, eave), (.414, 27.336, .58), "VerdigrisIron", .093)
        m.box((u, y, 7.292), (.213, 26.818, .166), "WorksGold", 0, .04)
        powder(m, (u, y, eave+.233), 27.844, 1.471, .741, 15, pi/2)
        for j in range(7):
            v = front+(back-front)*j/6
            m.box((u, v, 4.917), (.317, .426, 7.292), "VerdigrisIron", 0, .063)
            m.rod((u, v, eave), (x, v, peak), .211, "VerdigrisIron", 6)
            if j < 6:
                m.box((u, v+2.233, 7.918), (.286, 3.434, .326), LIGHT[j % 3], 0, .045)
    for v in (front, back):
        d.patch(m, [(x-half, v, 1.673), (x+half, v, 1.673),
                    (x+half, v, eave), (x, v, peak), (x-half, v, eave)], "AtriumGlass")
        m.box((x, v, eave), (13.098, .327, .448), "VerdigrisIron", 0, .03)
        for s in (-1, 1):
            m.box((x+s*3.378, v, 5.052), (.278, .322, 6.848), "Brass", 0, .036)
            m.rod((x, v, eave), (x+s*3.27, v, peak-2.179), .12, "Brass", 6)
        m.rod((x, v, eave), (x, v, peak), .127, "Brass", 6)
    m.box((x, y, peak), (.724, 27.686, .621), "VerdigrisIron", .131)
    powder(m, (x, y, peak+.258), 28.7, 2.433, 1.115, 16, pi/2)
    k.swag(m, (x, front-.269, 8.738), 12.805, 1.257, 12, True)
    d.bow(m, (x, front-.498, 9.448), 1.802)
    # Suspended reflector shades light the showroom aisle. Keep the toy
    # silhouettes clear of the transom in the front and side elevations.
    for j in range(4):
        v = -5.454+6.179*j
        m.rod((x, v, 12.51), (x, v, 9.971), .086, "Brass", 5)
        m.profile((x, v, 0), [(9.519, 1.113), (9.762, .931), (10.24, .318)], "WorksGold", 10)
        m.ball((x, v, 9.508), (.834, .834, .449), LIGHT[(j+1) % 3], 8, 3)
    powder(m, (x+6.879, y, 1.49), 27.09, 1.015, .591, 13, pi/2)
    for s in (-1, 1):
        powder(m, (x+4.298*s, front-.361, .453), 4.774, 1.463, .998, 6)
    m.emit("Glasshouse", root)
    toys = k.Mesh()
    bear(toys, x, -5.44, 1.705, 1.048, .323)
    toy_train(toys, x+3.43, 2.619, 1.705)
    bear(toys, x+2.91, 11.208, 1.705, .957, pi*.5)
    for i in range(4):
        k.gift(toys, (x-3.934, -4.871+5.197*i, 1.705), 3.464, 2.93+.47*i,
               ("WrapDotsGreen", "WrapPlaidRed", "WrapFoilGold", "WrapSnowNavy")[i],
               "GiltSilk" if i % 2 else "RubySilk", .083*i)
    toys.emit("ToyShowroom", root)


def packing_house(root):
    m = k.Mesh()
    x, y = -22.491, 4.38
    gable(m, x, y, 11.714, 12.72, 9.341, 14.637, "HollyPlank", .908)
    for s in (-1, 1):
        for t in (-1, 1):
            m.box((x+s*5.643, y+t*6.104, 4.88), (.615, .619, 9.245), "DarkOakBeam", 0, .071)
        m.box((x+s*2.33, -2.064, 3.517), (4.581, .262, 5.742), "RedPlank", .071)
        for t in (-1, 1):
            m.rod((x+s*.26, -2.253, 3.508+t*2.556), (x+s*4.488, -2.253, 3.508-t*2.556),
                  .172, "HoneyOak", 5)
        for j in range(3):
            sash(m, (x+s*5.857, y+(j-1)*3.927, 5.214), s*pi/2, 2.531, 4.129, LIGHT[j])
    m.box((x, -2.282, 6.701), (10.07, .311, .372), "Brass", 0, .065)
    m.profile((x, -2.041, 11.147), [(-.373, 1.609), (-.147, 1.816), (.184, 1.816)],
              "WorksGold", 16, 'Y')
    m.cyl((x, -2.46, 11.147), 1.388, .19, "EmberPane", 'Y', 16)
    m.glint((x, -2.613, 11.147), 1.206, "StarGold", 'Y', 5, .201)
    for s in (-1, 1):
        m.rod((x+s*1.906, -2.114, 9.133), (x+s*5.416, -2.114, 9.133), .243, "HoneyOak")
    k.swag(m, (x-5.973, y, 8.898), 11.952, 1.381, 9, True, -pi/2)
    powder(m, (x-6.053, y, .411), 12.593, 1.636, .932, 9, pi/2)
    m.emit("PackingHouse", root)


def spools(root):
    m = k.Mesh()
    # Mortised timber frame just in front of the packing doors.
    for x in (-28.526, -16.426):
        m.box((x, -5, 5.244), (.714, .774, 9.03), "DarkOakBeam", 0, .088)
        m.box((x, -5, 1.364), (1.072, 1.196, 1.271), "VerdigrisIron", .064)
        m.rod((x, -5, 7.06), (x, -2.12, 9.057), .232, "HoneyOak", 5)
        m.box((x, -3.54, 9.368), (.66, 3.527, .671), "DarkOakBeam", 0, .047)
        for z in (1.936, 7.567, 9.026):
            m.box((x, -5, z), (.851, .913, .255), "Brass", 0, .078)
    m.box((-22.476, -5, 9.646), (13.454, .961, .883), "HoneyOak", .085)
    powder(m, (-22.476, -5, 10.076), 13.706, 1.473, .744, 11)
    m.cyl((-22.476, -5, 7.57), .143, 13.471, "Steel", 'X', 8)
    for i, (x, y, z) in enumerate(SPINDLES):
        silk = ("RubySilk", "GiltSilk", "EmeraldSilk", "RubySilk")[i]
        m.rod((x-1.258, y, z), (x-1.258, y, 9.716), .114, "Brass")
        roll = k.Mesh()
        for s in (-1, 1):
            roll.profile((s*.918, 0, 0), [(-.096, 1.278), (.096, 1.278)], "WorksGold", 14, 'X')
            roll.glint((s*1.008, 0, 0), .932, "WorksPort", 'X', 5, .047)
        roll.profile((0, 0, 0), [(-.917, .995), (.917, .995)], silk, 16, 'X')
        roll.emit("Reel_"+str(i+1), root, pos=(x, y, z))
        m.cyl((x, -6.407, 6.862), .134, 2.404, "Brass", 'X', 8)
        for s in (-1, 1):
            m.rod((x+s*1.184, -5, z), (x+s*1.184, -6.407, 6.862), .083, "Brass", 5)
        d.strip(m, [[(x+t*.717, y+v, z+h) for t in (-1, 1)] for v, h in
                    ((-.995, 0), (-1.018, -.294), (-1.49, -.585), (-1.558, -.781), (-1.26, -1.689),
                     (-1.128, -2.354-.26*(i % 3)), (-1.514, -3.395-.281*(i % 3)))], silk)
    k.swag(m, (-22.476, -5.604, 10.034), 12.932, .656, 12, True)
    m.emit("RibbonGantry", root)


def loading_dock(root):
    m = k.Mesh()
    m.box((-22.572, -7.636, .353), (14.456, 11.362, .706), "DarkOakBeam", .113)
    for j in range(14):
        m.box((-29.222+j*1.025, -7.629, .726), (1.012, 11.412, .203), "HoneyOak", 0, .053)
    for i in range(6):
        m.box((-28.984+2.561*i, -13.346, .428), (.664, .329, .841), "DarkOakBeam", .058)
        m.cyl((-28.984+2.561*i, -13.539, .411), .153, .072, "Brass", 'Y', 6)
    powder(m, (-16.472, -13.107, .387), 2.414, 2.641, .872, 6)
    powder(m, (-29.022, -6.68, .916), 7.51, 1.269, .602, 6, pi/2)
    # The rear boxes form a step, leaving alternating ribbon tails in view.
    for x, y, z, w, h, mat, tie, a, bow in (
        (-18.27, -8.66, .828, 4.232, 3.366, "WrapPlaidRed", "GiltSilk", .033, False),
        (-18.23, -8.66, 4.221, 3.049, 2.737, "WrapSnowNavy", "RubySilk", -.156, True),
        (-20.75, -11.902, .828, 2.599, 2.329, "WrapDotsGreen", "GiltSilk", .19, True),
        (-25.337, -9.084, .828, 3.277, 2.831, "WrapFoilGold", "RubySilk", .084, False),
        (-25.311, -9.088, 3.683, 2.57, 2.056, "WrapStripeBlue", "GiltSilk", -.194, True),
        (-23.422, -11.893, .828, 2.096, 1.931, "WrapSnowNavy", "RubySilk", .073, True)):
        k.gift(m, (x, y, z), w, h, mat, tie, a, bow)
    m.emit("ParcelDock", root)


def ribbon_crane(root):
    m = k.Mesh()
    base = (-28.394, -10.73)
    tip = (-22.39, -16.55705)
    x, y = base
    m.box((x, y, 1.389), (2.245, 2.273, 1.123), "VerdigrisIron", .136)
    m.profile((x, y, 0), [(1.712, 1.146), (2.112, 1.146), (2.336, .761),
              (12.273, .538), (12.714, .365)], "WorksPort", 10)
    for z, radius in ((2.19, 1.075), (3.018, .847), (9.533, .711), (12.19, .714)):
        m.cyl((x, y, z), radius, .317, "Brass", n=10)
    # Triangulated jib with an outboard sheave, winch and broad lifting strap.
    for z, r, mat in ((9.581, .381, "WorksGreen"), (10.771, .233, "Brass")):
        m.rod((x, y, z), (*tip, z), r, mat, 6)
    last = (x, y, 9.581)
    for j in range(1, 9):
        p = (x+(tip[0]-x)*j/8, y+(tip[1]-y)*j/8, 10.771 if j % 2 else 9.581)
        m.rod(last, p, .132, "Brass", 5)
        last = p
    m.rod((x, y, 12.239), (*tip, 10.765), .109, "Steel")
    m.rod((x, y, 5.774), ((x+tip[0])/2, (y+tip[1])/2, 9.556), .233, "WorksGreen")
    m.cyl((x, y-.813, 4.266), .969, .687, "WorksGreen", 'Y', 12)
    k.gear(m, (x, y-1.252, 4.268), 1.057, 10)
    m.ball((x, y, 12.71), (.471, .471, .628), "Pilot", 8, 3)
    x, y = tip
    for s in (-1, 1):
        m.cyl((x+s*.484, y, 10.088), .875, .209, "WorksGold", 'X', 12)
        m.cyl((x+s*.633, y, 10.088), .273, .138, "WorksGreen", 'X', 8)
    m.cyl((x, y, 10.088), .653, .894, "RubySilk", 'X', 14)
    m.box((x, y, 8.074), (.743, .117, 3.055), "RubySilk", 0, .034)
    m.ring((x, y, 6.392), .445, .134, "WorksGold", 'Y', 12, 5)
    for s in (-1, 1):
        m.rod((x, y, 6.139), (x+s*1.776, y, 5.237), .124, "GiltSilk", 5)
    k.gift(m, (x, y, 1.476), 4.49, 3.811, "WrapDotsGreen", "RubySilk")
    # Clip-on pilot lights and a winter cap along the lifting jib.
    for i in range(8):
        t = (i+.5)/8
        m.bead((base[0]+t*(x-base[0]), base[1]+t*(y-base[1]), 9.194), .231, d.BRIGHTS[i % 4])
    powder(m, ((base[0]+x)/2, (base[1]+y)/2, 11.0), 8.208, .872, .469, 9, -.771)
    m.emit("RibbonHoist", root)


def build():
    root = c.new_root(ASSET)
    workshop(root)
    clock_tower(root)
    stack(root)
    conservatory(root)
    packing_house(root)
    spools(root)
    loading_dock(root)
    ribbon_crane(root)
