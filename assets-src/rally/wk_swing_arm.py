"""Santa's waving sleeve. Arm swings around the shoulder's vertical pin
(0,0,1) on local Z, base angle 1.571 +/- 1.55 radians. Mount stays fixed.
"""
from math import cos, sin, pi
import rally_common as c
import rally_deco_kit as d
from wkkit_hazards import Mesh, hinge, powder

ASSET = "wk_swing_arm"
BUDGET = 3700
MANIFEST = {
    "size": [2, 2.143, 15],
    "attach": "Road edge at u85.3. Shoulder at ground XY origin, glove reaches 14 m down -Y.",
    "animated": {"Arm": "Local Z at (0,0,1), base 1.571 +/- 1.55 rad over 4.8 s."},
    "notes": "Includes 1 m behind pivot. Scale Arm on local Y by 6.8/14 for mitten. Mount is static."
}
c.define("WKShearlingFur", "FFF8EA", .94, coat=0)
c.define("WKWool", "CE1232", .84, coat=.04)
c.define("WKMitten", "006250", .79, coat=.04)


def build():
    root = c.new_root(ASSET)
    m = Mesh()
    m.profile((0, 0, 0), [(0, 1), (.11, 1), (.16, .91), (.2, .74), (.35, .7),
                           (.4, .53), (1.78, .53), (1.84, .66), (1.91, .64), (1.96, .4)],
              ["Gunmetal", "Brass", "Bottle", "Bottle", "Brass", "Steel",
               "GoldMetal", "Brass", "Bottle"], 20)
    for u, v in c.circle(10):
        m.bead((.86*u, .86*v, .171), .072, "GoldMetal")
    powder(m, (0, 0, 1.91), (.617, .617, .233), .8, 12, 4)
    m.emit("Mount", root)

    a = Mesh()
    # A puffed shoulder, compressed inner elbow and a taper under the fur.
    sections = [(.85, .33), (.68, .65), (.19, .822), (-.51, .84),
                (-1.1, .87), (-1.66, .9), (-2.8, .84), (-4.2, .8),
                (-4.68, .85), (-4.94, .73), (-5.13, .83), (-5.56, .89),
                (-5.98, .82), (-6.18, .72), (-6.47, .78), (-7.75, .81),
                (-8.15, .75), (-8.38, .81), (-9.26, .79), (-9.9, .72)]
    a.stack([[(u*r, y, 1+v*r*.93+.066*sin(y)) for u, v in c.circle(20)]
             for y, r in sections], "WKWool")
    # Velvet facing with gold piping, running around the entire sleeve.
    for y, depth, r, mat in ((-1.45, .23, .924, "GiltSilk"), (-1.79, .13, .925, "Cream"),
                             (-7.3, .1, .839, "GiltSilk"), (-8.81, .13, .84, "GiltSilk"),
                             (-9.57, .98, .88, "Cream")):
        a.cyl((0, y, 1), r, depth, mat, 'Y', 20, .04)
    # Nordic diamond embroidery follows the cloth on both sides.
    for i, (u, v) in enumerate(c.circle(14)):
        def stitch(t, dy):
            return (.853*(u*cos(t)-v*sin(t)), -8.05+dy, 1+.853*(v*cos(t)+u*sin(t)))
        d.patch(a, [stitch(t, dy) for t, dy in ((0, -.56), (.205, 0), (0, .56), (-.205, 0))],
                "Icing" if i % 2 else "GiltSilk")
    for i, (u, v) in enumerate(c.circle(16)):
        a.ball((.775*u, -9.58+.045*cos(i*5), 1+.765*v),
               (.206, .57+.06*sin(i*3), .234), "WKShearlingFur", 8, 4)

    # Asymmetric glove, padded palm with a separate swept thumb.
    glove = [(-9.84, 0, .59, .52), (-10.54, -.05, .62, .53),
             (-11.21, -.13, .72, .6), (-12.42, -.17, .81, .685),
             (-13.14, -.145, .79, .621), (-13.66, -.11, .63, .53),
             (-13.91, -.09, .37, .28), (-13.983, -.08, .105, .079)]
    a.stack([[(x+u*w, y, 1+v*h) for u, v in c.circle(18)]
             for y, x, w, h in glove], "WKMitten")
    a.stack([[(x+u*w, y, z+v*w) for u, v in c.circle(12)]
             for y, x, z, w in ((-10.51, .28, 1.13, .22), (-11, .52, 1.23, .39),
                                (-11.52, .655, 1.4, .345), (-11.97, .71, 1.51, .269),
                                (-12.15, .72, 1.55, .12))], "WKMitten")
    a.cyl((0, -10.31, 1), .646, .225, "RubySilk", 'Y', 18, .046)
    a.bow((0, -10.26, 1.65), .49, tails=False)
    for s in (-1, 1):
        # Applique rosettes and gilt buttons inset into the long red panels.
        for i, y in enumerate((-2.54, -3.52, -4.48, -5.55, -6.61)):
            x = s*(.85 if i in (0, 3) else .799)
            a.glint((x, y, .99), .303, "GiltSilk", 'X', 5)
            a.bead((x+s*.071, y, .99), .079, "RubyGlass")
    for y, z in ((-2.7, 1.755), (-3.99, 1.784), (-5.53, 1.85), (-6.8, 1.71)):
        a.cyl((0, y, z), .21, .108, "Brass", n=12, rim=.03)
        a.glint((0, y, z+.063), .153, "Cream", 'Z')
    a.glint((-.17, -12.49, 1.672), .53, "Icing", 'Z', 6, .17)
    a.bead((-.17, -12.49, 1.747), .099, "GoldMetal")
    # Twin rolled seams and chain stitch along the glove.
    for s in (-1, 1):
        path = [(x+s*w, y, 1) for y, x, w, h in glove]
        d.wire(a, path, .018, "GiltSilk", 5)
        for j in range(9):
            y = -11.55-.21*j
            x = -.16+s*.46
            z = 1.52-.13*(y+12.36)**2
            a.rod((x-.05, y+.059, z), (x+.05, y-.056, z), .03, "Cream", 5)
        start = len(a.verts)
        a.holly((0, 0, 0), .48)
        d.turned(a, start, (s*.89, -9.62, 1), s*pi/2)
    hinge(a, "Arm", root, (0, 0, 1))
