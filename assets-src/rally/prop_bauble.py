"""Silvered blown glass, dipped enamel and a scalloped glitter girdle."""
import math
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_bauble"
BUDGET = 1150
RADIUS = 1.0
CENTRE = -1.528
SEGMENTS = 32
RINGS = 15
BANDS = (["RubyMirror"]*5 + ["GoldMetal", "RubyMirror", "GoldMetal",
                             "GoldMetal", "RubyMirror", "GoldMetal"] + ["RubyMirror"]*5)


def build():
    root = c.new_root(ASSET)
    # The silvered red glass and its clear surface share one coated finish.
    # A separate blue alpha shell masked the ruby under studio lighting.
    c.define("RubyMirror", "A40021", rough=.108, metal=.81, coat=1)
    m = Mesh()
    m.ball((0, 0, CENTRE), (RADIUS,)*3, BANDS, SEGMENTS, RINGS)
    # Narrow parallel gilt threads framing a broad scalloped equatorial sash.
    for i in range(1, SEGMENTS*RINGS+1):
        row, col = divmod(i-1, SEGMENTS)
        if 4 <= row <= 10:
            angle = c.PI/2+(-.511, -.447, -.233, 0, .233, .447, .511)[row-4]
            angle += .047*math.cos(col*c.PI/2)
            t = c.TAU*col/SEGMENTS
            r = RADIUS*math.sin(angle)
            m.verts[i] = r*math.cos(t), r*math.sin(t), CENTRE-RADIUS*math.cos(angle)
    swing = m.emit("Swing", root)

    glitter = Mesh()
    for i, (x, y) in enumerate(c.circle(16)):
        z = CENTRE+.047*(-1)**i
        if i % 2:
            glitter.bead((x, y, z), .05, "Sparkle", 5)
        else:
            start = len(glitter.verts)
            glitter.glint((0, -RADIUS, z), .153, "RubyMirror", points=5)
            for j in range(start, len(glitter.verts)):
                u, v, h = glitter.verts[j]
                glitter.verts[j] = -v*x-u*y, -v*y+u*x, h
            for s in (-1, 1):
                glitter.bead((.943*x, .943*y, z+s*.324), .046, "Tinsel", 5)
    glitter.emit("Trim_Glitter", swing)

    cap = Mesh()
    cap.stack([[(x*r, y*r, z+(.069 if i % 2 and j == 0 else 0))
                for i, (x, y) in enumerate(c.circle(20))]
               for j, (z, r) in enumerate(((-.675, .36), (-.55, .306),
                                           (-.456, .305), (-.421, .249)))], "Brass")
    cap.ring((0, 0, -.483), .304, .019, "GoldMetal", 'Z', 12, 4)
    # Flat ribbon threaded through a pinched ferrule. Top tangent at local zero.
    cap.sweep([(x*.198, 0, -.25+z*.221) for x, z in c.circle(12)],
              c.rounded(.058, .132, 0), "RubySilk", loop=True)
    cap.box((0, 0, -.419), (.269, .183, .127), "GiltSilk", 0, .042)
    cap.emit("Trim_Hanger", swing)
