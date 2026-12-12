"""Silvered blown glass, dipped enamel and a scalloped glitter girdle."""
import math
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_bauble"
BUDGET = 1150
RADIUS = 1.0
CENTRE = -1.528
SEGMENTS = 24
RINGS = 13
BANDS = (["RubyMirror"]*4 + ["Chrome", "GoldMetal", "ClaretTin", "ClaretTin",
                             "GoldMetal", "Chrome"] + ["RubyMirror"]*4)


def build():
    root = c.new_root(ASSET)
    c.define("RubyMirror", "BE0C35", rough=.106, metal=.83, coat=1)
    m = Mesh()
    # Both skins use the same latitudes so the silvering stays inside even
    # at grazing angles. Deform the stripe boundaries without changing radius.
    for radius, finish in ((RADIUS-.012, BANDS), (RADIUS, "GlassClear")):
        start = len(m.verts)
        m.ball((0, 0, CENTRE), (radius,)*3, finish, SEGMENTS, RINGS)
        for i in range(1, SEGMENTS*RINGS+1):
            row, col = divmod(i-1, SEGMENTS)
            if 3 <= row <= 9:
                angle = c.PI*(row+1)/(RINGS+1)+.078*math.cos(col*c.PI/2)
                t = c.TAU*col/SEGMENTS
                r = radius*math.sin(angle)
                m.verts[start+i] = r*math.cos(t), r*math.sin(t), CENTRE-radius*math.cos(angle)
    swing = m.emit("Swing", root)

    glitter = Mesh()
    for i, (x, y) in enumerate(c.circle(16)):
        # Radial pressed diamonds follow the curvature of the painted sash.
        z = CENTRE+.064*math.cos(3*c.PI*i/4)
        size = .155 if i % 2 == 0 else .072
        start = len(glitter.verts)
        glitter.glint((0, -RADIUS, z), size, "Tinsel" if i % 2 == 0 else "Sparkle")
        for j in range(start, len(glitter.verts)):
            u, v, h = glitter.verts[j]
            glitter.verts[j] = -v*x-u*y, -v*y+u*x, h
    glitter.emit("Trim_Glitter", swing)

    cap = Mesh()
    cap.stack([[(x*r, y*r, z+(.069 if i % 2 and j == 0 else 0))
                for i, (x, y) in enumerate(c.circle(20))]
               for j, (z, r) in enumerate(((-.675, .36), (-.55, .306),
                                           (-.456, .305), (-.421, .249)))], "GoldMetal")
    cap.ring((0, 0, -.483), .304, .019, "Brass", 'Z', 16, 4)
    # Flat ribbon threaded through a pinched ferrule. Top tangent at local zero.
    cap.sweep([(x*.198, 0, -.25+z*.221) for x, z in c.circle(12)],
              c.rounded(.058, .132, 0), "RubySilk", loop=True)
    cap.box((0, 0, -.419), (.269, .183, .127), "GiltSilk", 0, .042)
    cap.emit("Trim_Hanger", swing)
