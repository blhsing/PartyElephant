"""Five evenly spaced peppermint skirts on a brass pole in a glazed planter."""
import math
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_candy_cane_tree"
BUDGET = 3000
CANES = 8
# Shoulder elevation, maximum reach, vertical drop, stick radius.
TIERS = ((2.85, 2.94, 1.52, .452), (4.19, 2.45, 1.43, .401),
         (5.44, 1.99, 1.31, .349), (6.51, 1.50, 1.17, .281),
         (7.43, 1.01, 1.04, .209))
HOOK = ((.29, 0), (.465, .133), (.646, .251), (.827, .362),
        (.952, .531), (1, .79), (.931, 1))


def build():
    root = c.new_root(ASSET)
    c.define("CherryStick", "B80016", rough=.25, coat=.79)
    c.define("SugarStick", "FFFEF9", rough=.27, coat=.76)
    stripes = ["CherryStick"]*2+["SugarStick"]*2+["CherryStick"]*2
    stand = Mesh()
    stand.profile((0, 0, 0), [(.3, .266), (7.94, .127)], "Brass", 8)
    stand.profile((0, 0, 0), [(0, .76), (.684, .956), (.717, 1.018), (.867, 1.018)],
                  ["ClaretTin", "GoldMetal", "GoldMetal"], 10)
    stand.profile((0, 0, 0), [(0, 1.434), (.157, 1.278), (.343, .821)], "Powder", 10)
    stand.glint((0, 0, 8.111), .955, "GoldMetal", points=5, height=.45)
    stand.glint((0, -.374, 8.111), .306, "Honey", points=5)
    stand.emit("Trim_SnowBoot", root)

    hooks = Mesh()
    sweets = Mesh()
    core = Mesh()
    for i, (top, reach, drop, r) in enumerate(TIERS):
        # Separate flared green skirts fill the gaps between the candy ribs.
        core.profile((0, 0, 0), [(top-drop+.023, reach*.788),
                     (top+.24, reach*.245)], "Fir", CANES)
        path = [(x*reach, top-h*drop) for x, h in HOOK]
        for j in range(CANES):
            t = -math.pi/2+c.TAU*(j+.5*(i % 2))/CANES
            hooks.peppermint(path, r, t, sides=6, bands=stripes, slant=.31)
            # Mirror the ornaments about the front even on half-step tiers.
            pair = min(j, CANES-1-j) if i % 2 else min(j, CANES-j)
            if i == 0:
                # Place jelly sweets in the open bays between the lowest hooks.
                a = t+math.pi/CANES
                pos = (2.268*math.cos(a), 2.268*math.sin(a), top-drop)
                sweets.profile(pos, [(-.169, .324), (-.044, .373), (.267, .327),
                              (.428, .225), (.461, .136)],
                              ("Gold", "Pine", "Enamel", "Gold")[min(j, CANES-1-j)], 8)
            elif i < 4 and pair % 2 == 0:
                x, z = path[-1]
                sweets.bead((x*math.cos(t), x*math.sin(t), z-.67*r), .785*r,
                            ("GoldMetal", "Bottle", "GoldMetal", "ClaretTin")[i])
    for s in (-1, 1):
        sweets.rod((s*1.73, -.9, 2.139), (s*2.584, -.9, 3.581), .061, "CaneIvory", 4)
        sweets.profile((s*2.584, -.9, 3.581), [(-.139, .371), (.132, .359)],
                       "CaneRed", 8, 'Y')
        sweets.glint((s*2.584, -1.05, 3.581), .262, "CaneIvory", points=5)
    core.emit("Trim_Fir", root)
    hooks.emit("Trim_Hooks", root)
    sweets.emit("Trim_Sweets", root)
