"""Seven parcels, cut foil patterns and hand-tied satin."""
import math
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_present_pile"
BUDGET = 1500
# Centre of base, width, depth, height, yaw, wrap, braid, exposed lid
PARCELS = (
    ((-.53, .34, 0), 1.14, .97, .63, -.045, "WinePaper", "Tinsel", False),
    ((.62, .39, 0), .98, .89, .84, .065, "BluePaper", "Icing", False),
    ((-.53, .36, .645), .91, .80, .56, .104, "SprucePaper", "VermilionSilk", False),
    ((-.54, .34, 1.22), .68, .62, .57, -.144, "GoldMetal", "VermilionSilk", True),
    ((.61, .40, .855), .70, .77, .45, -.18, "WinePaper", "Tinsel", True),
    ((-.68, -.58, 0), .79, .69, .49, .11, "BluePaper", "Tinsel", True),
    ((.33, -.57, 0), .92, .72, .64, -.125, "SprucePaper", "VermilionSilk", True),
)
c.define("WinePaper", "BE0F31", rough=.51, coat=.18)
c.define("BluePaper", "18438E", rough=.47, coat=.25)
c.define("SprucePaper", "007052", rough=.48, coat=.19)


def parcel(m, origin, w, depth, h, yaw, paper, braid, top):
    start = len(m.verts)
    m.box((0, 0, h/2), (w, depth, h), paper, .025)
    for k in range(2):
        length = (depth if not k else w)/2+.006
        rows = []
        for a, z in ((-length, .012), (-length, h+.006+k*.006),
                     (length, h+.006+k*.006), (length, .012)):
            rows.append([(a, s*.086*depth, z) if k else (s*.086*w, a, z) for s in (-1, 1)])
        d.strip(m, rows, braid)
        for sign in (-1, 1):
            # Alternate foil stars, lozenges and polka dots between parcels.
            for i in (-.34, -.19, .19, .34):
                pts = []
                sides = {"WinePaper": 10, "BluePaper": 6}.get(paper, 4)
                if sign == 1 and not k:
                    sides = 4
                for j, (u, v) in enumerate(c.circle(sides, c.PI/2)):
                    scale = .43 if sides == 10 and j % 2 else 1
                    a = (i+.055*u*scale)*(depth if k else w)
                    b = sign*(length-.003)
                    z = (.51+.104*v*scale)*h
                    pts.append((b, a, z) if k else (a, b, z))
                d.patch(m, pts, "Cream" if paper == "GoldMetal" else "Tinsel")
    if top:
        d.bow(m, (0, 0, h+.064), w*.36, braid, False, -.25)
        m.ball((-.278*w, .295*depth, h), (.205*w, .161*depth, .053), "Powder", 7, 2)
    d.turned(m, start, origin, yaw)


def build():
    root = c.new_root(ASSET)
    m = c.Mesh()
    for gift in PARCELS:
        parcel(m, *gift)
    start = len(m.verts)
    d.cane(m, (0, 0, 0), .054, 1.22, 0, 7)
    # Lean from the right foot against the stack.
    for i in range(start, len(m.verts)):
        x, y, z = m.verts[i]
        m.verts[i] = (1.108+x-.28*z, -.243+y+.166*z, z)
    m.emit("ParcelsAndPeppermint", root)
