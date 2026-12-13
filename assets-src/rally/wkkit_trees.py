"""Spruce whorls, from the saplings to the dispatch tree. Metres, Z up.

All positions stay in tree space. For wind, sway weight = normalised local
height, game bends in the vertex shader. No pivot animation or vertex colours.
"""
from math import asin, copysign, cos, sin, pi, tau
from random import Random

import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh

# The sprig already has dark green needles. These are multiplicative tints.
DEEP, MID, TIP = "NeedleDeep", "NeedleMid", "NeedleTip"
c.define(DEEP, "86A9BE", .88, coat=0)
c.define(MID, "BFE2DD", .85, coat=0)
c.define(TIP, "FFFCBE", .83, coat=0)
c.define("BarkSpruce", "623829", .91, coat=0)
c.define("BarkSnag", "976344", .95, coat=0)
c.define("AmberFairy", "FFAB37", .18, glow=3.9)
c.define("CopperFairy", "FF7C29", .18, glow=3.4)
c.define("PearlFairy", "FFF2C7", .19, glow=4.2)

SWAY = "sway weight = normalised local height, game bends in the vertex shader"
SIZES = ((2.5, 1.03, 6), (4.5, 1.74, 8), (8.0, 3.04, 11))


def manifest(size, note):
    return {"size": size, "attach": "Ground at trunk centre in treeLine dressing, "
            "keep at least 7 m off pavement.", "animated": {}, "notes": note + ". " + SWAY}


def card(m, root, tip, half, angle, mat, roll=0, flare=1):
    """One planar sprig, root-left to root-right to tip-right to tip-left.

    Use patch because signed-volume correction in solid can reverse a card.
    The texture pass reads these four loops directly, with +V along the twig.
    """
    # Ease the lowest pendants towards horizontal before a tilted corner
    # can touch the ground. Preserve a common side vector at both ends.
    clearance = .85*min(root[2], tip[2]/flare)
    if half*abs(sin(roll)) > clearance:
        roll = copysign(asin(max(0, clearance)/half), roll)
    side = (-sin(angle)*cos(roll)*half, cos(angle)*cos(roll)*half, sin(roll)*half)

    def edge(p, s):
        return tuple(x+s*y for x, y in zip(p, side))

    d.patch(m, [edge(root, 1), edge(root, -1), edge(tip, -flare), edge(tip, flare)], mat)


def pillow(m, point, width, depth, seed, sides, split, distant=False):
    """Snow follows the bent limb, with a rolled lip over the outer fork.

    Close the ends at poles so both shoulders roll under, including in
    silhouette from below. The lee fork sometimes catches a second load.
    """
    drift = .23*sin(seed)
    end = .85+.063*cos(2.7*seed)
    heel = .055+.065*(1+sin(3.2*seed))
    rings = []
    stations = ((.12, .64, .70, .70), (.42, 1, 1.09, .86),
                (.71, .94, 1.04, .72), (.93, .57, .74, .37))
    if distant:
        stations = (stations[0], (.51, 1, 1.13, .87), stations[-1])
    for t, span, thick, lift in stations:
        ring = []
        for u, v in c.circle(sides, pi/2):
            bulge = .10*sin(8*t+seed+3*u)
            w = span*(1+bulge)*u+drift*t
            level = lift+v*thick+.19*sin(seed+6*t)*u-.29*t*u*u
            ring.append(point(heel+(end-heel)*t, width*w, level*depth))
        rings.append(ring)
    verts = [point(heel, 0, .53*depth)]
    verts.extend(p for row in rings for p in row)
    verts.append(point(end, width*drift, .21*depth))
    faces = []
    last = 1+(len(rings)-1)*sides
    for i in range(sides):
        j = (i+1) % sides
        faces.append((0, j+1, i+1))
        for k in range(1, last, sides):
            faces.append((k+i, k+j, k+j+sides, k+i+sides))
        faces.append((last+i, last+j, len(verts)-1))
    m.solid(verts, faces, ["Powder"]*len(faces), [True]*len(faces))

    if split:
        s = 1 if drift > 0 else -1

        def fork(t, w, z):
            return point(t, s*width*(.13+t+w), depth*(z-.64*t))

        d.plume(m, fork(.28, 0, .72),
                [fork(.49, .52*u, .68+.82*v) for u, v in c.circle(6)],
                [fork(.68, .48*u, .49+.76*v) for u, v in c.circle(6)],
                fork(.78, 0, .19), "Powder")


def bough(m, rng, base, angle, length, drop, depth, detail, snowy=True,
          fringe=False, split=False):
    """Tapered elbow with a rising terminal shoot and paired hanging sprays."""
    x, y, z = base
    ca, sa = cos(angle), sin(angle)
    bend = length*rng.uniform(-.11, .11)
    rise = rng.uniform(.51, 1.14)*depth
    width = length*rng.uniform(.32, .405)
    seed = rng.random()*tau
    elbow = .72+.056*cos(seed)

    def point(t, across=0, up=0):
        # Use the same two straight segments for wood and every attachment.
        f = max(0, (t-elbow)/(1-elbow))
        lateral = across+bend*(elbow*t+f*(1-elbow))
        h = z-drop*min(1, t/elbow)+rise*f
        return (x+ca*length*t-sa*lateral, y+sa*length*t+ca*lateral, h+up)

    # Rounded branch collar just outside the bark. The two rings and
    # pointed bud share normals all the way out to the suspension point.
    stem = min(length*.035, depth*.34)
    d.plume(m, base, [point(.055, u*stem, v*stem) for u, v in c.circle(3)],
            [point(elbow, u*.52*stem, v*.52*stem) for u, v in c.circle(3)],
            point(1), "BarkSpruce")
    # The texture tapers quite hard. Fan the root sprays outward and cross
    # two smaller ones at the elbow to leave a green brush beyond the snow.
    card(m, base, point(.81), width, angle, DEEP, .21+.19*sin(seed), 1.47)
    card(m, point(.09), point(.81, 0, -depth), width*.88, angle, MID, -.71+.27*cos(seed), 1.33)
    card(m, point(.51), point(1.035), width*.72, angle, TIP, .38*sin(seed))
    card(m, point(elbow), point(1.054), min(width*.48, 1.42*depth), angle, MID, 1.49)
    for s in (-1, 1):
        for i in range(2 + (detail >= 1) + (detail >= 3)):
            t = (.17, .46, .31, .61)[i] + rng.uniform(-.042, .042)
            reach = (.65, .88, .76, .947)[i]+.028*sin(seed+i+s)
            spread = width*(1.44-t)*rng.uniform(.83, 1.15)
            sag = rng.uniform(.86, 1.73)*depth
            card(m, point(t), point(reach, s*spread, -sag), width*(.78-.49*t),
                 angle+s*.61, (MID, TIP, DEEP, MID)[i], s*rng.uniform(-1.12, -.43), .92)
        if detail >= 2:
            # Pendant tips under the snow on the far half of the branch.
            card(m, point(.49), point(.82, s*.71*width, -(2.12+.37*s*sin(seed))*depth),
                 width*.54, angle+s*.29, MID, .98*s, .73)
    if fringe:
        side = 1 if bend > 0 else -1
        card(m, point(.22), point(.55, side*width, -2.61*depth),
             .81*width, angle+side*.66, DEEP, -.56*side, .74)
    if not snowy:
        # Exposed forks carry upright light-green buds in the gap where
        # the heavier, snow-loaded neighbours have bowed down.
        side = 1 if sin(seed) > 0 else -1
        card(m, point(.37), point(.84, side*.54*width, 1.51*depth),
             width*.53, angle+side*.33, TIP, -.87*side, .68)
    else:
        pillow(m, point, width*rng.uniform(.74, 1.01), depth, seed,
               6 if detail < 2 else 7, split)
    return point(.966)


def leader(m, base, tip, radius):
    """Narrow upright feathered leader, with a tuft of new growth."""
    z = base[2]
    start = tuple(.46*b+.54*t for b, t in zip(base, tip))
    for i in range(3):
        a = pi*i/3
        card(m, base, tip, radius, a, (MID, TIP, DEEP)[i], flare=.46)
        card(m, base, (tip[0]+radius*cos(2*a), tip[1]+radius*sin(2*a),
                       z+.68*(tip[2]-z)), radius*.58, 2*a, MID)
        card(m, start, (tip[0]+.64*radius*cos(2*a+.83), tip[1]+.64*radius*sin(2*a+.83),
                        z+.84*(tip[2]-z)), radius*.39, 2*a+.83, TIP)


def foot(m, h, radius, centre, seed):
    # Flared, fluted buttresses peter out before the live crown.
    rings = []
    for t, r in ((0, .059), (.075, .044), (.17, .036), (.52, .024),
                 (.79, .012), (.979, .003)):
        x, y, z = centre(t)
        row = []
        for i, (u, v) in enumerate(c.circle(8, .23*t)):
            rib = .19*cos(3*i+seed)*max(0, 1-4*t)
            w = h*r*(1+rib)
            row.append((x+w*u, y+w*v, z))
        rings.append(row)
    m.stack(rings, "BarkSpruce")
    m.stack([[(radius*u*w*(1+.1*sin(i*4+seed)), radius*v*w, h*z*(1+.12*v+.09*sin(i*2.29+seed)))
              for i, (u, v) in enumerate(c.circle(11))]
             for w, z in ((.32, 0), (.39, .017), (.35, .045), (.21, .068), (.075, .079))],
            "Powder")
    for i in range(3):
        x, y, _ = d.radial(seed+2.1*i, radius*.266, 0)
        m.ball((x, y, .027*h), (.176*radius, .14*radius, .027*h), "Powder", 7, 3)
    # Broken lower whorl, including forks where the tips have snapped off.
    for i in range(5):
        a = i*tau/5+seed+.12*sin(i*3.8)
        p = d.radial(a, radius*(.38+.14*sin(3*a)), h*(.091+.015*cos(a)))
        butt = centre(.143+.016*sin(2*a))
        m.rod(butt, p, .009*h, "BarkSnag", 4, .002*h)
        q = tuple(.4*u+.6*v for u, v in zip(butt, p))
        m.rod(q, d.radial(a+.31, .32*radius, .124*h), .004*h, "BarkSnag", 3, .001*h)


def trim(root, tiers, style, h, top):
    """Attach loops of cable at real shoots and let them sag between tips."""
    m = Mesh()
    if style == "bow":
        a, p = min(tiers[2], key=lambda item: sin(item[0]))
        d.bow(m, p, h*.116, angle=a+pi/2)
        d.bead(m, (p[0]+.038*h*cos(a), p[1]+.038*h*sin(a), p[2]),
               h*.024, "GoldMetal", 7)
    elif style in ("tinsel", "lights"):
        # Only the original decorated trees have star finials. Leave a
        # feathered, uncut leader above the warm woodland strings.
        x, y, z = top
        r = h*.078
        m.profile((x, y, z), [(-.061*h, .013*h), (0, .014*h),
                               (.011*h, .019*h), (.023*h, .011*h)], "Brass", 7)
        d.star(m, (x, y, h-r), r, angle=-.38)

    for j, row in enumerate(tiers[:-2]):
        if style in ("lights", "lit") and j % 3 == 1:
            continue
        for i in range(2 if j < 3 else 1):
            _, (x, y, z) = row[(3*i+2*j) % len(row)]
            r = h*(.038-.0023*j)
            d.bauble(m, (x, y, z-1.46*r), r, d.JEWELS[(i+j) % 5], 7)
            m.rod((x, y, z-.27*r), (x, y, z+.05*r), r*.07, "Brass", 3)

    if style != "bow":
        warm = ("Bulb", "AmberFairy", "PearlFairy", "CopperFairy")
        colors = warm if style == "lit" else d.BRIGHTS
        for j in range(0, len(tiers)-1, 3):
            path = []
            row = tiers[j]
            steps = 4 if style == "lit" else 3
            for i, (_, p) in enumerate(row):
                q = row[(i+1) % len(row)][1]
                for k in range(steps):
                    t = k/steps
                    x, y, z = (u+t*(v-u) for u, v in zip(p, q))
                    sag = 4*t*(1-t)
                    path.append((x*(1+.17*sag), y*(1+.17*sag), z-h*.051*sag))
            if style == "tinsel":
                d.wire(m, path, h*.008, "Tinsel", sides=4, loop=True)
            else:
                d.wire(m, path, h*.0038, "Brass", loop=True)
                for i, p in enumerate(path):
                    r = h*(.016-.00055*j)
                    m.bead(p, r, colors[i % 4], 5, depth=r*1.37)
    m.emit("FestiveTrim", root)


def spruce(asset, size, variant, style=None):
    """A regular woodland tree, a windswept B or a broad, heavy C."""
    height, radius, count = SIZES[size]
    h = height*.9 if style in ("tinsel", "lights") else height
    if style in ("bow", "lights"):
        count -= 1
    seed = 317*size+(71, 103, 283, 61)[variant]
    rng = Random(seed)
    lean = (.025, -.096, .051, -.021)[variant]
    first = (.274, .31, .254, .28)[variant]
    exponent = (.90, 1.12, .74, .86)[variant]

    def centre(t):
        return (h*(lean*t*t+.01*sin(6*t)*t), .29*h*lean*t, h*t)

    root = c.new_root(asset)
    trunk, crown = Mesh(), Mesh()
    foot(trunk, h, radius, centre, seed)
    trunk.emit("WinterTrunk", root)
    tiers = []
    for j in range(count):
        f = j/(count-1)
        level = first+(.914-first)*(f+.21*f*(1-f))
        span = radius*(1-.872*f)**exponent
        n = (6, 5, 5 if size == 0 else 6)[j % 3]
        phase = seed+2.4*j+rng.uniform(-.27, .27)
        row = []
        for i in range(n):
            a = phase+tau*(i+rng.uniform(-.105, .105))/n
            wind = .95-.145*cos(a) if variant == 1 else 1
            length = span*wind*rng.uniform(.861, 1.027)
            if i == (2*j+1) % n and j % 2:
                length *= .64
            drop = min(length*.48, h*(first-.176))*(1-.48*f)*rng.uniform(.81, 1.09)
            depth = min(.19*length, h*(.043-.011*f))*rng.uniform(.87, 1.08)
            depth *= (.99, .91, 1.14, 1.05)[variant]
            base = centre(level+rng.uniform(-.017, .017))
            drop = min(drop, base[2]-.18*h)
            snow = (i+2*j+seed) % (4, 3, 8, 5)[variant] != 0
            split = j < count-2 and (i+j) % (4, 4, 3, 3)[variant] == 0
            detail = size
            if style == "lights" and j % 3 == 1:
                detail -= 1
            # Spend extra sprigs on the exposed lower tiers of the sparse
            # trees. The dense C and the light strands already fill gaps.
            if (variant == 1 and j < count-2) or (style == "bow" and j < 3):
                detail += 1
            elif variant == 2 and size == 1 and j < 4:
                detail += 1
            fringe = j > 0 and (variant in (1, 2) or size == 0 or i % 2 == 0)
            p = bough(crown, rng, base, a, length, drop, depth, detail, snow, fringe, split)
            row.append((a, p))
            if style in (None, "bow") and j < 3 and i == 2 and not split:
                r = h*(.024-.002*j)
                d.cone(crown, (p[0], p[1], p[2]-r), r, compact=True)
        if size == 1 and variant in (1, 3) and 0 < j < count-1:
            # At medium range the camera can look between the open whorls.
            # Short shaded shoots droop into these gaps close to the trunk.
            start = centre(level-.017)
            x, y, z = start
            for i in range(n):
                a = phase+tau*(i+.5)/n
                reach = span*(.38+.081*sin(i+j))
                tip = (x+reach*cos(a), y+reach*sin(a), z-h*(.093-.034*f))
                card(crown, start, tip, .24*span, a, DEEP, .68*(-1)**i, .83)
        tiers.append(row)
    leader(crown, centre(.839), centre(1), h*.064)
    crown.emit("SnowLadenBoughs", root)
    if style:
        trim(root, tiers, style, height, centre(1))


def distant(asset, size):
    """Three crossed crowns plus nine lateral sprays, 18 quads in total."""
    h, r, _ = SIZES[size]
    root = c.new_root(asset)
    m = Mesh()
    m.stack([[((.038*t*t+w*u)*h, w*v*h, t*h) for u, v in c.circle(5)]
             for t, w in ((0, .048), (.18, .034), (.91, .005))], "BarkSpruce")
    # The same drift and flared foot seen from afar. A small wind scoop
    # offsets the crest and breaks the regular outline against the ground.
    m.stack([[(r*(u*w+.041*z/.074), r*v*w, h*z*(1+.17*u-.11*v))
              for u, v in c.circle(6)]
             for w, z in ((.33, 0), (.395, .018), (.35, .046), (.22, .067), (.08, .074))],
            "Powder")
    for j, (lo, hi, span) in enumerate(((.137, .61, 1), (.36, .82, .74), (.61, 1, .43))):
        for i in range(3):
            a = tau*i/3+1.6*j+.18*size
            # Let upper crosses grow out of the lower ones, with a shared
            # leaning tip. Keep the lowest cross clear of the drift.
            card(m, (.038*lo*lo*h, 0, lo*h), (.038*hi*hi*h, 0, hi*h),
                 span*r, a, (DEEP, MID, TIP)[i], flare=.81-.13*j)
            # Keep the powder seated on the same tilted plane as the spray.
            phase = a*3.7+size
            length = span*r*(.914+.053*cos(phase))
            drop = (.102-.014*j)*h
            z = (lo+.154+.018*sin(phase))*h

            def point(t, across=0, up=0):
                return (.038*lo*lo*h+t*length*cos(a)-across*sin(a),
                        t*length*sin(a)+across*cos(a),
                        z-t*drop+up)

            card(m, point(0), point(1), .48*span*r, a, MID, .48*(-1)**i, .67)
            pillow(m, point, .385*span*r, (.057-.007*j)*h, phase, 6, False, distant=True)
    m.emit("DistantSpruce", root)
