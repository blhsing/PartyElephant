"""A spiral of hooked peppermint boughs around a tapered evergreen spindle."""
import math
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_candy_cane_tree"
BUDGET = 1300
# Height at the trunk, reach to the bend, sugar radius, number of canes.
TIERS = ((2.68, 2.88, .358, 6), (3.94, 2.41, .339, 5),
         (5.12, 1.97, .303, 5), (6.19, 1.51, .261, 4), (7.12, 1.05, .216, 3))
SIDES = 5
HOOK = ((.04, .04), (.45, -.144), (.82, -.22), (1, -.36),
        (.98, -.59), (.78, -.69))
TWIST = .81


def cane(m, phase, height, reach, radius):
    # Wind two red facets around the bent stick. Sharing successive sections
    # keeps the spiral continuous from the trunk all the way to the hook.
    a, b = math.cos(phase), math.sin(phase)
    rows = []
    for i, (x, z) in enumerate(HOOK):
        p, q = HOOK[max(i-1, 0)], HOOK[min(i+1, len(HOOK)-1)]
        angle = math.atan2(q[1]-p[1], q[0]-p[0])
        r = radius*(.78 if i == len(HOOK)-1 else 1)
        row = []
        for u, v in c.circle(SIDES, TWIST*i):
            d = reach*x-r*u*math.sin(angle)
            row.append((a*d-b*r*v, b*d+a*r*v, height+reach*z+r*u*math.cos(angle)))
        rows.append(row)
    start = len(m.faces)
    m.stack(rows, "SugarWhite")
    for i in range(start, len(m.faces)-2, SIDES):
        m.colors[i:i+2] = ["Peppermint"]*2


def build():
    c.define("Peppermint", "E00625", rough=.17, coat=1)
    c.define("SugarWhite", "FFFAEE", rough=.19, coat=1)
    root = c.new_root(ASSET)
    tree = Mesh()
    tree.profile((0, 0, 0), [(.06, .369), (2.12, .36), (7.69, .105)], "Brass", 8)
    tree.profile((0, 0, 0), [(1.15, 1.65), (1.38, 1.81), (7.57, .081)], "FirDark", 9)
    tree.profile((0, 0, 0), [(0, 1.56), (.24, 1.35), (.464, .51)], "Powder", 10)
    tree.glint((0, 0, 8.03), .863, "GoldMetal", points=5, height=.52)
    tree.glint((0, -.39, 8.03), .24, "Glow", points=5)
    tree.emit("Trim_SnowBoot", root)

    branches = Mesh()
    sweets = Mesh()
    for tier, (z, reach, r, count) in enumerate(TIERS):
        phase = -c.PI/2+.59*tier
        for j in range(count):
            t = phase+c.TAU*j/count
            cane(branches, t, z, reach, r)
            if j % 2 == 0 and tier < 4:
                d = .73*reach
                sweets.ball((d*math.cos(t), d*math.sin(t), z-.224*reach-r),
                            (.9*r,)*3, ("GoldMetal", "Bottle", "ClaretTin")[(tier+j) % 3], 6, 1)
    branches.emit("Trim_Hooks", root)
    for s, x, z in ((1, 2.44, 3.56), (-1, 1.97, 4.75)):
        sweets.rod((s*(x-.89), -.83, z-1.29), (s*x, -.83, z), .065, "SugarWhite", 5)
        sweets.profile((s*x, -.83, z), [(-.157, .395), (.116, .355)],
                       "Peppermint", 8, 'Y')
        sweets.glint((s*x, -1, z), .285, "SugarWhite")
    sweets.emit("Trim_Sweets", root)
