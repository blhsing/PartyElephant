"""Seven wrapped boxes, a hatbox, scroll tube, tree bauble and velvet gift sack."""
from math import sin, cos, pi
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh
import wkkit_gifts as g

ASSET = "deco_present_pile"
BUDGET = 4830
MANIFEST = {
    "size": [2.37, 2.010, 1.868],
    "attach": "Ground centre in giftStacks dressing bands. Low parcels face -Y.",
    "animated": {},
    "notes": "Two skewed stacks with seven boxes, hatbox, tube, bauble and sack.",
}
c.define("SackVelvet", "AE092D", .69, coat=.07)
c.define("SackFur", "FFF2CC", .93, coat=0)

# Origin, dimensions, yaw, print, tie, exposed top, roll about local Y.
PACKS = (
    ((-.574, .416, 0), (1.102, .947, .624), -.034, "PlaidRed", "Champagne", False, 0),
    ((.555, .432, 0), (.991, .854, .826), .064, "StripeGreen", "Ruby", False, 0),
    ((-.574, .431, .636), (.929, .791, .547), .121, "SnowNavy", "Pearl", False, 0),
    ((-.542, .439, 1.216), (.658, .632, .614), -.173, "FoilGold", "Ruby", True, .074),
    ((.538, .466, .849), (.742, .691, .482), -.162, "DotsRed", "Champagne", True, -.057),
    ((-.749, -.529, 0), (.715, .766, .448), .092, "PlaidGreen", "Champagne", False, 0),
    ((.025, -.537, 0), (.71, .647, .641), -.109, "Kraft", "Pearl", True, 0),
)


def cord(m, width, depth, h):
    """Two turns of flax on cream tape, following both steps under the lid."""
    seam = h-min(.165*min(width, depth), .24*h)
    for axis, span in enumerate((width, depth)):
        a = span/2
        b = a-.033*min(width, depth)
        edge = [(b-.009, .006), (b+.005, .019), (b+.005, seam-.012),
                (a+.008, seam+.008), (a+.008, h-.007), (a-.008, h+.009+.006*axis)]
        for shift in (-.012, .012):
            start = len(m.verts)
            d.tube(m, [(s*x, shift, z) for s in (-1, 1)
                       for x, z in (edge if s < 0 else edge[::-1])], .007, "FabricTwine", 3)
            d.turned(m, start, (0, 0, 0), axis*pi/2)


def stack(m):
    for p, size, yaw, pattern, ribbon, top, roll in PACKS:
        start = len(m.verts)
        w, depth, h = size
        silk = "Satin"+ribbon
        kraft = pattern == "Kraft"
        g.parcel(m, size, "Wrap"+pattern, silk, width=.038 if kraft else None, compact=True)
        if top:
            if kraft:
                cord(m, w, depth, h)
                for s in (-1, 1):
                    loop = [(s*x, y, h+z) for x, y, z in (
                        (0, 0, .021), (.137, .092, .114), (.207, .064, .123),
                        (.227, .002, .097), (.152, -.041, .067), (.024, 0, .024),
                        (.087, -.118, .017), (.143, -.271, .015))]
                    d.wire(m, list(g.curve(loop[:6], 7))+loop[6:], .011, "FabricTwine", 5)
                m.ball((0, -.017, h+.033), (.043, .046, .033), "FabricTwine", 7, 3)
                m.holly((0, -.058, h+.036), .174)
                g.tag(m, (.103, -.338, .558), .281,
                      [(0, -.055, .697), (.097, -.313, .671)], .37)
            else:
                g.bow(m, (0, .034, h+.009), .409*w, silk, yaw, segments=16)
            g.drift(m, (-.036*w, .492*depth, h), .914*w, .346*depth, .073, yaw*12, steps=7)
        else:
            # Only the exposed leading edge of the lower stack collects snow.
            g.drift(m, (.181*w, -.492*depth, h), .57*w, .164*depth, .047, h*8, pi, 4)
        if roll:
            m.verts[start:] = [(x*cos(roll)+z*sin(roll), y, z*cos(roll)-x*sin(roll))
                               for x, y, z in m.verts[start:]]
        d.turned(m, start, p, yaw)


def rounds(m):
    # Hatbox, silk hatband and a bowed lid.
    x, y, z = -.76, -.531, .458
    m.profile((x, y, z), [(0, .282), (.026, .30), (.236, .30), (.24, .324),
                          (.263, .324), (.318, .324), (.336, .304)],
              ["WrapSnowRed", "WrapSnowRed", "GiftVelvet", "GoldMetal", "WrapSnowRed", "WrapSnowRed"], 16)
    m.profile((x, y, z), [(.061, .303), (.143, .303)], "SatinPeacock", 16)
    m.box((x, y, z+.338), (.092, .621, .012), "SatinPeacock", .005)
    m.box((x, y, z+.35), (.62, .087, .012), "SatinPeacock", .005)
    g.bow(m, (x, y, z+.352), .235, "SatinPeacock", .16, segments=15)
    g.powder(m, (x-.108, y+.198, z+.34), (.321, .182, .063), .8, 9)
    # Diagonally striped poster tube leaning in the crook of the stack.
    start = len(m.verts)
    m.profile((0, 0, 0), [(0, .137), (.047, .137), (.051, .127), (.912, .127),
                          (.921, .14), (.939, .14), (1, .14), (1.011, .123)],
              ["GoldMetal", "Brass", "WrapStripeBlue", "Brass", "GoldMetal",
               "WrapFoilSilver", "WrapFoilSilver"], 12)
    m.profile((0, 0, 0), [(.767, .131), (.851, .131)], "SatinRuby", 12)
    g.powder(m, (.023, 0, 1.009), (.267, .285, .08), .349, 9)
    a = -.192
    m.verts[start:] = [(1.038+x*cos(a)+z*sin(a), y-.175, .0262+z*cos(a)-x*sin(a))
                       for x, y, z in m.verts[start:]]
    # Loop and embossed waist on a round mirror-gold ornament.
    p = (.488, -.767, .1512)
    d.bauble(m, p, .144, "GoldMetal", 12)
    m.ring(p, .144, .009, "SatinRuby", "Z", 12, 4)
    m.ring((.488, -.767, .355), .036, .008, "Brass", "Y", 8, 3)
    m.glint((.488, -.91, .153), .063, "SatinRuby", points=5, height=.18)
    g.powder(m, (.39, -.74, .043), (.31, .28, .082), .84, 9)


def sack(m):
    """Gathered scarlet velvet. The fluted neck folds inward above the drawcord."""
    x, y = .885, -.607
    rows = []
    for z, r, pleat in ((0, .189, .04), (.068, .281, .033), (.219, .335, .049),
                        (.403, .321, .06), (.581, .263, .076), (.731, .122, .157),
                        (.779, .117, .094), (.872, .19, .164), (.927, .215, .196),
                        (.949, .181, .213), (.916, .147, .18), (.823, .073, .12)):
        row = []
        for j, (u, v) in enumerate(c.circle(16)):
            t = j*pi/8
            radius = r*(1+pleat*cos(6*t+z*2)+.043*sin(3*t))
            row.append((x+u*radius-.115*z*z, y+v*radius*.93, z+max(0, z-.78)*.19*sin(5*t)))
        rows.append(row)
    m.stack(rows, ["SackVelvet"]*7+["SackFur"]*3+["GiftVelvet"])
    # A doubled drawcord comes forward from the cinch, past the holly.
    m.ring((.821, y, .752), .135, .031, "FabricTwine", "Z", 12, 4)
    m.holly((.818, -.761, .752), .148)
    for s in (-1, 1):
        loop = [(.818, -.757, .744), (.818+.128*s, -.808, .784),
                (.818+.182*s, -.826, .739), (.818+.129*s, -.838, .693),
                (.818, -.822, .721)]
        ends = [(.818+.131*s, -.884, .562), (.818+.15*s, -.926, .443)]
        d.tube(m, list(g.curve(loop, 6))+ends, .018, "FabricTwine", 5)
        d.bauble(m, (.818+.15*s, -.926, .406), .046, "GoldMetal", 6)
    m.ball((.818, -.826, .723), (.056, .043, .049), "FabricTwine", 6, 2)
    g.tag(m, (.824, -.948, .576), .302,
          [(.818, -.827, .733), (.816, -.901, .654)], .184)
    g.powder(m, (.874, -.535, .944), (.257, .19, .115), .3, 8)


def build():
    root = c.new_root(ASSET)
    m = Mesh()
    stack(m)
    rounds(m)
    sack(m)
    # Centre the whole silhouette on the placement point, including the sack.
    x, y, _ = zip(*m.verts)
    d.turned(m, 0, (-(min(x)+max(x))/2, -(min(y)+max(y))/2, 0), 0)
    m.emit("ParcelsAndStockingFillers", root)
