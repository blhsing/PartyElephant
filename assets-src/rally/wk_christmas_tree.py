"""The illuminated dispatch fir. Ground at (48, 10, -165), heading pi.
The inner turn at u36 has 40 m centre clearance and 8 m half-width.
No animated nodes. Sway weight = normalised local height, game bends
in the vertex shader. Keep the parcels planted at the foot.
"""
from math import atan2, cos, dist, hypot, sin, tau
from random import Random
import wkkit_trees as trees
import rally_common as c
import rally_deco_kit as d
import wkkit_factory as k

ASSET = "wk_christmas_tree"
BUDGET = 17000
TEX_RES = 1024
c.define("StarSunburst", "FFA622", rough=.25, metal=.65, glow=.78)
c.define("RadiantStar", "FFC229", rough=.26, metal=.24, glow=3.36)
c.define("StarBeam", "FFF498", rough=.23, glow=6.97)
c.define("WrapPlaidRed", "FFF4EB", rough=.51, coat=.28)
c.define("WrapStripeGreen", "D0FFFA", rough=.41, coat=.32)
c.define("WrapSnowNavy", "EAF7FF", rough=.56, coat=.24)
c.define("WrapFoilGold", "FFF1CB", rough=.44, metal=.25)
c.define("TreeFilament", "FFBB42", rough=.25, coat=.38, glow=2.67)
MANIFEST = {
    "size": [24, 49, 24],
    "attach": "Ground at fir (48,10,-165), heading pi. Star faces the finish at u5.",
    "animated": {},
    "notes": "Hollow trunk to 38 m, 2.1 m base radius. Entire tree within 12 m of centre. "
             "Gilt star aligned with u5. Keep RootsAndParcels fixed. " + trees.SWAY,
}


def foot(root):
    c.define("LarchBark", "884929", rough=.88, coat=0)
    m = k.Mesh()
    m.profile((0, 0, 0), [(0, 2.1), (1.21, 1.791), (8, 1.5), (38, .462),
              (38, .185), (8, 1.088), (0, 1.587)], "Bark", 12, loop=True)
    for i, (x, y) in enumerate(c.circle(9)):
        m.rod((2.09*x, 2.09*y, .115), (1.48*x, 1.48*y, 7.23),
              .431, "Bark" if i % 2 else "LarchBark", 5, .199)
    m.profile((0, 0, 0), [(0, 6.38), (.24, 6.276), (.491, 5.71), (.697, 4.16),
              (.894, 2.615), (.983, 2.048), (.93, 1.86), (.54, 1.88), (0, 2.031)], "Powder", 16, loop=True)
    for i in range(10):
        a = tau*i/10
        w = 2.991 if i % 2 else 2.473
        r = 5.37 if i % 2 else 6.753
        h = 2.585+.777*sin(i*7.61)
        paper, silk = (("WrapPlaidRed", "GiltSilk"), ("WrapStripeGreen", "RubySilk"),
                       ("WrapSnowNavy", "Tinsel"), ("WrapFoilGold", "RubySilk"))[i % 4]
        k.gift(m, d.radial(a, r, 0), w, h, paper, silk, .37*i, bow=i % 2 == 0)
        if i % 2 == 0:
            pos, turn, lid = d.radial(a+.261, 8.43, 0), a+.51, 1.369
            # The ribbon knot shelters the centre of the lid from the drift.
            start = len(m.verts)
            m.ball((-.29*w, .27*w, h+.063), (.59, .49, .26), "Powder", 7, 3)
            m.ball((-.41*w, .18*w, h-.01), (.27, .37, .19), "Powder", 6, 2)
            d.turned(m, start, d.radial(a, r, 0), .37*i)
        else:
            pos, turn, lid = d.radial(a, r, h*1.01), a-.11, 1.231
        k.gift(m, pos, 1.8, lid, paper, silk, turn, bow=i % 2 == 0)
        # A soft load curling off the lee corner, leaving the crossed bands exposed.
        start = len(m.verts)
        m.ball((.53, -.49, lid+.037), (.44, .43, .21+.041*sin(a)), "Powder", 6, 3)
        d.turned(m, start, pos, turn)
    # Soft, scalloped drift around the parcels. Keep the four cardinal
    # shoulders at 12 m, and vary the inward curl and the leeward crest.
    rows = []
    for r, h in ((11.53, 0), (12, .33), (11.84, .69), (11.32, 1.07),
                 (10.59, 1.29), (9.81, 1.12), (9.17, .83), (8.82, .38), (8.94, 0)):
        row = []
        for i in range(40):
            a = tau*i/40
            swell = .19*cos(7*a)+.14*sin(4*a)+.11*cos(11*a)
            inset = (.17+.14*sin(5*a))*sin(2*a)**2
            row.append(d.radial(a, r-inset, h*(1+swell)))
        rows.append(row)
    m.stack(rows, "Powder", loop=True)
    for i in range(7):
        a = tau*i/7+.27
        h = .72+.19*sin(i*4)
        m.ball(d.radial(a, 10.13, h), (1.48, 1.43, h), "Powder", 8, 3)
    m.emit("RootsAndParcels", root)


def light_spiral():
    for i in range(161):
        t = i/160
        a = tau*6.28*t-.71
        r = 11.45-6.74*t-3.029*t*t+.69*sin(c.PI*t)
        h = 5.014+35.82*t+.31*cos(5*a)
        yield d.radial(a, r, h), .516-.216*t


def streamers():
    """Shared centres for the falling silk, bow knots and ornament clearance."""
    for j in range(3):
        ribbon = []
        for i in range(33):
            t = i/32
            angle = j*tau/3-1.41+.436*sin(12*t)
            radius = 1.394+12.958*t-3.088*t*t
            ribbon.append((angle, radius, 40.9-34*t, .288+.354*t))
        yield ribbon


def hanger(options, size, globes, clearance):
    """Pick a plumb pendant that clears the cable and surrounding globes."""
    for scale in (1, .85, .70, .6):
        for a, hook in options:
            x, y, top = hook
            r = min(size*scale, 11.86-hypot(x, y))
            if r <= 0:
                continue
            p = (x, y, top-1.55*r)
            if (all(dist(p, q) > 1.07*(r+s) for q, s in globes) and
                    all(dist(p, q) > 1.05*r+s for q, s in clearance)):
                return a, hook, p, r
    return None


def fir(root, spiral):
    """Interleaved whorls with the outer sprays just inside the light helix."""
    rng = Random(48165)
    needles, jewels = k.Mesh(), k.Mesh()
    globes = []
    jewels_rng = Random(49)
    # Reserve the cable between bulbs and allow for its thickness.
    clearance = [(p, size*1.31) for p, size in spiral]
    for (u, _), (v, _) in zip(spiral, spiral[1:]):
        for t in (.25, .5, .75):
            clearance.append((tuple(a+t*(b-a) for a, b in zip(u, v)), .39))
    for ribbon in streamers():
        for i, (a, r, z, half) in enumerate(ribbon):
            p = d.radial(a, r, z)
            clearance.append((p, half+.14))
            if i:
                clearance.append((tuple((x+y)/2 for x, y in zip(p, prev)), half+.14))
            if i in (10, 23):
                clearance.append((d.radial(a, r+.265, z), 1.155+.52*i/32))
            prev = p
    angles = []
    for j in range(13):
        count = 9 if j < 9 else 8
        phase = j*2.40+rng.uniform(-.28, .28)
        angles.append([phase+tau*(i+rng.uniform(-.09, .09))/count for i in range(count)])
    loads = trees.snow_loads(angles, 48165)
    levels = []
    for j in range(13):
        t = j/12
        level = 10.56+29.82*t
        reach = 11.31-6.64*t-3.08*t*t
        droop = .21+.18*(1-t)
        skirt = level-.81*(reach-1.38+.99*t)*droop
        levels.extend(((skirt, .625*reach), (skirt+.72, .56*reach)))
        phase = angles[j][0]
        hangers = (5, 5, 5, 4, 4, 4, 4, 3, 3, 3, 2, 2, 2)[j]
        hooks = []
        for i, a in enumerate(angles[j]):
            z = level+rng.uniform(-.71, .71)
            # Root each limb in the outer wall, leaving the bore of the bole free.
            if z <= 38:
                bark = 1.5-(z-8)*.0346
                start = d.radial(a, bark*.944, z)
            else:
                # The crown continues on an eight-sided mast. Seat the
                # collars inside its apothem, including the last whorl.
                bark = .455-.079*(z-38)/1.9 if z < 39.9 else .376-.226*(z-39.9)/2.42
                start = d.radial(a, bark*.89, z)
            length = min(10.95, reach*rng.uniform(.93, 1.033))-bark
            drop = length*droop*rng.uniform(.88, 1.055)
            hook = trees.bough(needles, rng, start, a, length, drop, 3,
                               load=loads.get((j, i)), frost=(i+2*j) % 6 == 0)
            hooks.append((a, hook))
        # Distribute the hangers around each whorl. If a bulb occupies
        # the first choice, try a neighbouring free fork on this level.
        for i in range(hangers):
            target = phase+tau*i/hangers
            options = sorted(hooks, key=lambda item: -cos(item[0]-target))
            match = hanger(options, (1.64-.94*t)*jewels_rng.uniform(.88, 1.07), globes, clearance)
            if match is None:
                continue
            a, hook, p, r = match
            x, y, top = hook
            hooks.remove((a, hook))
            colour = d.JEWELS[len(globes) % len(d.JEWELS)]
            globes.append((p, r))
            d.bauble(jewels, p, r, colour, 9)
            jewels.rod((x, y, top-.39*r), hook, .055*r, "Brass", 4)
            if len(globes) % 3 == 1:
                d.glint(jewels, (x+.79*r*cos(a), y+.79*r*sin(a), p[2]+.55*r), .26*r)
    levels.append((42.28, .255))
    trees.core(needles, levels, lambda z: (0, 0), 48165, 20, hollow=True)
    needles.profile((0, 0, 0), [(38, .455), (39.9, .376), (42.32, .15)],
                    "BarkSpruce", 8)
    trees.leader(needles, (0, 0, 38.24), (0, 0, 42.72), 1.52)
    needles.emit("FrostedFans", root)
    jewels.emit("PendantGlobes", root)


def lights(root, spiral):
    m = k.Mesh()
    for i, (p, size) in enumerate(spiral):
        m.ball(p, (size, size, size*1.31), d.BRIGHTS[i % 4], 6, 1)
    d.wire(m, [p for p, size in spiral], .198, "TreeFilament", 4)
    # Cascade three red streamers with a narrow gold selvedge and pinched bows.
    for ribbon in streamers():
        rows = []
        for i, (a, r, h, half) in enumerate(ribbon):
            t = i/32
            rows.append([d.radial(a+s*half/r, r+.141*s*sin(21*t), h+s*.17*cos(17*t))
                         for s in (-1, .69, 1)])
            if i in (10, 23):
                d.bow(m, d.radial(a, r+.265, h), 1.155+.52*t, angle=a+c.PI/2)
        d.strip(m, [row[:2] for row in rows], "RubySilk")
        d.strip(m, [row[1:] for row in rows], "GiltSilk")
    m.emit("SpiralAndStreamers", root)


def topper(root):
    m = k.Mesh()
    m.profile((0, 0, 0), [(41.02, .333), (41.816, .62), (42.118, .62),
              (42.241, .447), (45.22, .203)], "WorksGold", 10)
    facing = atan2(-48, 55)
    # A pierced gilt sunburst behind the folded star. Shorter twin rays
    # flank each valley. Give the gold a real edge in the side view.
    start = len(m.verts)
    for i in range(5):
        a = c.PI/2+(i+.5)*tau/5
        for delta in (-.14, .14):
            u, v = cos(a+delta), sin(a+delta)

            def ray(length, offset=0, depth=0):
                return (length*u-offset*v, depth, 44.2+length*v+offset*u)

            d.jewel(m, ray(1.83), [ray(2.71, .18*x, .21*y) for x, y in c.circle(4)],
                    ray(3.87), "StarSunburst", False)
            d.bead(m, ray(3.78), .152, "HotCore", 6)
    d.turned(m, start, (0, 0, 0), facing)
    d.star(m, (0, 0, 44.2), 4.8, "RadiantStar", False, facing)
    for s in (-1, 1):
        start = len(m.verts)
        d.star(m, (0, s*.721, 44.2), 3.624, "StarBeam", False, 0)
        m.glint((0, s*1.696, 44.2), 1.591, "HotCore", 'Y', 5, .396)
        d.turned(m, start, (0, 0, 0), facing)
    m.emit("NorthStar", root)


def build():
    root = c.new_root(ASSET)
    foot(root)
    spiral = list(light_spiral())
    fir(root, spiral)
    lights(root, spiral)
    topper(root)
