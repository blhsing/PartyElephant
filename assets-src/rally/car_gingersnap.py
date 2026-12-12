"""Gingersnap | fluted biscuit sandwich, piped sugar and gumdrop lamps."""
import math
import rally_common as c

ASSET = "car_gingersnap"
BUDGET = 2500
FRONT = (-.697, .701, .293, .215)
REAR = (.738, .714, .305, .216)
HIP = (.06, .782)
FLUTES = 16
BISCUIT = "Caramel"
ICING = "Snow"


def build():
    root = c.new_root(ASSET)
    c.wheels(root, FRONT, REAR, "Red")
    c.cockpit(root, HIP, (1.134, .52), "Pine", .355, .23)
    base = c.Mesh()
    base.box((0, 0, .376), (.85, 1.66, .30), "Plum", .07, .24, 2)
    base.cyl((0, 1.025, .52), .105, .22, "Plum", 'Y')
    base.emit("Trim_Pan", root)

    # Three samples per lobe. The upper frosting follows the same cookie cutter.
    def edge(k, height):
        row = []
        for i, (u, v) in enumerate(c.circle(FLUTES*3, math.pi/(FLUTES*3))):
            scale = k*(.934 if i % 3 == 1 else 1)
            row.append((.705*u*scale, 1.154*v*scale, height))
        return row

    cookie = c.Mesh()
    cookie.stack([edge(.95, .505), edge(1, .548), edge(1, .642),
                  edge(.97, .68)], BISCUIT)
    cookie.emit("Trim_Biscuit", root, .021)
    icing = c.Mesh()
    icing.stack([edge(.998, .634), edge(1.004, .689), edge(.948, .722)], ICING)
    icing.emit("Trim_Icing", root)

    # A single continuous oval of player-coloured glaze around the well.
    def oval(w, h, z, y=0):
        return [(w*u, y+h*v, z) for u, v in c.circle(24)]

    glaze = c.Mesh()
    glaze.stack([oval(.623, 1.021, .706), oval(.62, 1.003, .861),
                 oval(.582, .951, .925), c.well(.769, .78, HIP[0], .924, 24, .5),
                 c.well(.692, .695, HIP[0], .863, 24), c.well(.692, .695, HIP[0], .705, 24)],
                "Slot", loop=True)
    glaze.emit("Body", root, .018)
    sweets = c.Mesh()
    for s in (-1, 1):
        sweets.ball((s*.27, -.715, .927), (.098, .098, .102), "Red", 8, 3)
        sweets.ball((s*.247, .706, .927), (.083, .083, .085), "Pine", 8, 3)
        sweets.ball((s*.217, -1.061, .599), (.093, .082, .092), "Lamp", 8, 3)
    sweets.ball((0, -.59, .927), (.104, .104, .102), "Gold", 8, 3)
    sweets.emit("Trim_Gumdrops", root)
