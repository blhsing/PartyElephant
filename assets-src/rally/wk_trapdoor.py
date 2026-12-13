"""Reject hatch. LeafL rotates -88 degrees about Y at (4.096,0,-.20).
LeafR rotates +88 degrees about Y at (-4.096,0,-.20). Both open down.
"""
import rally_common as c
from wkkit_hazards import Mesh, hinge, inlay, flake, alert, powder
import rally_deco_kit as d

ASSET = "wk_trapdoor"
BUDGET = 4400
MANIFEST = {
    "size": [9, 5.874, 8],
    "attach": "Centre in the road cutout at rejects u7.75..8.2, lat 0.54..1. Deck Z=0.",
    "animated": {"LeafL": "Local Y at (4.096,0,-0.2), 0 to -88 degrees.",
                 "LeafR": "Local Y at (-4.096,0,-0.2), 0 to +88 degrees."},
    "notes": "Drive both leaves down together. 0.4 m deck above a 4.55 m reject shaft. Corner beacons rise above the frame. Split bow rides on the leaves."
}


c.define("WKHatchShadow", "050412", .78, coat=0)
c.define("WKBrassBand", "EDA835", .26, .68, .51)


def wrapping(a, s):
    # Split the broad gilt cross, both loops and both tails along the opening.
    # All moving relief is inset so that the drivable plane stays at zero.
    for x, y, width, length in ((1.945, 0, 3.67, .84), (.34, 0, .47, 6.64)):
        inlay(a, [(s*(x+u), y+v) for u, v in c.rounded(width, length, .044)],
              -.045 if x > 1 else -.041, "GiltSilk")
    for t in (-1, 1):
        inlay(a, [(s*x, t*y) for x, y in ((.12, .277), (3.765, .277), (3.765, .34), (.12, .34))],
              -.039, "Lemon")
        inlay(a, [(s*x, t*y) for x, y in ((.439, .42), (.496, .42), (.496, 3.31), (.439, 3.31))],
              -.038, "Lemon")
        flake(a, s*1.278, 2.321*t, -.052, .534)
    inlay(a, [(s*x, y) for x, y in ((.177, -.051), (.426, .344), (1.69, 1.23),
                                    (1.078, 1.27), (.89, 1.72), (.226, .42))], -.032, "WKFoil")
    # Folded ribbon with a dark return and a bright selvage.
    loop = ((.19, -.11), (.811, -.971), (1.497, -1.246), (1.96, -.89),
            (1.873, -.26), (1.455, .116), (.754, .224), (.19, .113))
    rows = []
    for x, y in loop:
        rows.append([(s*x, y, -.021), (s*(.99+.57*(x-.99)), -.529+.48*(y+.529), -.012)])
    if s > 0:
        rows.reverse()
    d.strip(a, rows+[rows[0]], "WKFoil")
    a.box((s*.244, 0, -.038), (.376, .694, .076), "RubySilk", .03, .121)
    a.glint((s*.255, 0, -.007), .136, "Lamp", 'Z', 4, .049)


def build():
    root = c.new_root(ASSET)
    frame = Mesh()
    # Four lined walls and a dark floor. The leaf corners swing down to
    # Z -4.111 and clear this stationary liner through the full sweep.
    frame.box((0, 0, -4.49), (8.99, 7.84, .12), "WKHatchShadow", 0, .04)
    for s in (-1, 1):
        frame.box((s*4.421, 0, -2.4), (.13, 7.128, 4.12), "WKTeak", 0)
        frame.box((0, s*3.678, -2.4), (8.958, .216, 4.12), "WKHatchShadow", 0)
        for z in (-.72, -2.427):
            frame.box((s*4.39, 0, z), (.12, 7.124, .218), "Gunmetal", 0)
        frame.box((0, s*3.701, -.208), (9, .598, .384), "WKHoneyOak", .04)
        frame.box((s*4.406, 0, -.208), (.188, 6.861, .384), "WKTeak", .026)
        # Recessed jambs catch the eye through the 38 cm centre seam.
        for j in range(17):
            frame.bead(((j-8)*.432, s*3.699, -.02), .149, d.LIGHTS[j % 4], depth=.02)
        for t in (-1, 1):
            x, y = t*4.072, s*3.583
            frame.profile((x, y, -.033), [(0, .313), (.162, .3), (.222, .171),
                          (.641, .139), (.69, .241)], ["Brass", "Brass", "WKRedOakPlank", "Brass"], 10)
            alert(frame, (x, y, .648), .40)
            powder(frame, (t*3.778, s*3.78, .019), (.327, .184, .158), t+s, 8, 2)

        a = Mesh()
        a.box((s*2.021, 0, -.259), (3.634, 6.714, .282), "WKTeak", .038)
        a.box((s*.241, 0, -.239), (.102, 6.69, .302), "WKHatchShadow", 0, .016)
        # Opposite paint colours and wide shadow joints separate the leaves.
        for i in range(5):
            x = s*(.569+.723*i)
            a.box((x, 0, -.133), (.692, 6.69, .15), "WKRedOakPlank" if s > 0 else "WKGreenOakPlank", .034)
        frame.cyl((s*4.096, 0, -.2), .116, 7.06, "Steel", 'Y', 8)
        for t in (-1, 1):
            y = 2.148*t
            for k in (-1, 1):
                frame.cyl((s*4.096, y+k*.668, -.2), .192, .351, "Brass", 'Y', 8, .03)
                frame.box((s*4.281, y+k*.668, -.2), (.261, .28, .182), "Brass", 0, .03)
            a.cyl((s*4.096, y, -.2), .2, .954, "WKBrassBand", 'Y', 12, .037)
            a.prism([(s*x, y+v) for x, v in ((4.086, -.422), (3.462, -.412),
                    (2.31, -.202), (2.068, -.238), (1.818, 0), (2.068, .238),
                    (2.31, .202), (3.462, .412), (4.086, .422))], -.142, -.024, "WKBrassBand", 'Z')
            a.smooth[-2:] = [False, False]
            for x in (2.163, 2.857, 3.53):
                a.cyl((s*x, y, -.024), .148, .023, "Gunmetal", n=6)
                a.cyl((s*x, y, -.016), .113, .032, "WKFoil", n=6, rim=.009)
        start = len(a.verts)
        wrapping(a, s)
        # Keep every ribbon end clear of the slot.
        for i in range(start, len(a.verts)):
            x, y, z = a.verts[i]
            a.verts[i] = (x*.953+s*.164, y, z)
        hinge(a, "LeafL" if s > 0 else "LeafR", root, (s*4.096, 0, -.2))
    frame.emit("HatchFrame", root)
