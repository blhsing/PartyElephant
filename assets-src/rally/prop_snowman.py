"""Round snowman with a bright flying scarf and a big coal smile."""
import math
import rally_common as c

ASSET = "prop_snowman"
BUDGET = 540
# y, z, radius, height radius, sides, visible latitudes. Hide the flat
# ends under the next ball, scarf or hat instead of carrying buried poles.
SNOWBALLS = [(0, .603, .795, .753, 12, (-53, -27, 0, 29, 54)),
             (0, 1.488, .629, .59, 10, (-45, -24, 0, 24, 46)),
             (-.041, 2.254, .51, .473, 10, (-41, -20, 0, 24, 52))]
SCARF = "Red"
HAT = "Midnight"
COAL = "Plum"


def build():
    root = c.new_root(ASSET)
    snow = c.Mesh()
    for index, (y, z, r, h, n, angles) in enumerate(SNOWBALLS):
        rows = []
        for degrees in angles:
            a = math.radians(degrees)
            radius = r*math.cos(a)
            height = 0 if index == 0 and not rows else z+h*math.sin(a)
            rows.append([(radius*u, y+radius*v, height) for u, v in c.circle(n, c.PI/2)])
        snow.stack(rows, "Snow")
    snow.emit("Trim_Snow", root, c.PROP_INK, floor=0)

    hat = c.Mesh()
    hat.stack([[(r*x, -.041+r*y, z) for x, y in c.circle(10)]
               for z, r in ((2.566, .563), (2.658, .563), (2.658, .369),
                            (2.791, .388), (3.171, .433))],
              [HAT, HAT, SCARF, HAT])
    hat.emit("Trim_TopHat", root)

    scarf = c.Mesh()
    scarf.cyl((0, -.018, 1.938), .543, .227, SCARF, n=8, rim=.06)
    # Sweep normal to the curling tail so its broad face stays visible.
    scarf.sweep([(.206, -.429, 1.966), (.292, -.584, 1.75),
                 (.497, -.572, 1.548), (.777, -.436, 1.545),
                 (.91, -.39, 1.606), (1.014, -.346, 1.669)],
                c.rounded(.237, .115, 0), [SCARF, SCARF, SCARF, "Gold", SCARF])
    scarf.emit("Trim_Scarf", root)

    face = c.Mesh()
    for s in (-1, 1):
        face.ball((s*.169, -.49, 2.364), (.081, .076, .095), COAL, 6, 1)
    face.stack([[(u*r, y, 2.229+v*r) for u, v in c.circle(7)]
                for y, r in ((-.954, .022), (-.491, .114))], "Caramel")
    for z, y in ((1.656, -.585), (1.35, -.593), (.94, -.704)):
        face.ball((0, y, z), (.083, .069, .09), COAL, 6, 1)
    for x in (-.164, 0, .164):
        face.ball((x, -.493, 2.104+abs(x)*.286), (.047, .057, .047), COAL, 5, 1)
    face.emit("Trim_Coal", root)
