"""Hand-painted trail sign at a shortcut fork: a rough post, two weathered arrow boards with brushed-on paint, rope lashing,
powder on top. Lettering is left to the game's label. Faces -Y."""
import rally_common as c
import rally_deco_kit as d
import wkkit_trail as t
import wkkit_terrain as k

ASSET = "wk_trail_sign"
BUDGET = 3600
TEX_RES = 512
MANIFEST = {"size": [1.9, 2.7, .5], "attach": "Ground centre, boards face -Y.", "animated": {}, "notes": "Shortcut trail sign."}


def board(m, z, length, side, paint, seed):
    """An arrow board along X pointing to `side` (+1 right / -1 left) at height z."""
    x0, x1 = (-.18, length-.18) if side > 0 else (-length+.18, .18)
    cx = (x0+x1)/2
    body = length-.3
    m.box((cx-side*.08, 0, z), (body, .05, .3), "SignPlank", bevel=.012)
    tip = x1 if side > 0 else x0
    base = tip-side*.32
    m.prism([(base, z-.15), (base, z+.15), (tip, z)], -.025, .025, "SignPlank", "Y")
    # brushed paint: a stripe and an arrow head on the front face, a little uneven
    m.box((cx-side*.12, -.032, z+.005), (body-.28, .01, .13), paint, bevel=.004)
    m.prism([(base-side*.04, z-.1), (base-side*.04, z+.1), (tip-side*.07, z)], -.04, -.03, paint, "Y")
    # nails
    for x in (cx-.03, cx+.03):
        m.bead((x, -.03, z+.09), .012, "Steel", 4, 'Y')
    t.snow_line(m, (x0+.12, 0, z+.165), (x1-.25, 0, z+.165), .05, .035, 5, seed)


def build():
    m = t.Mesh()
    top = t.bent_post(m, (0, .07, -.3), 2.75, .085, (.006, -.004), seed=.3)
    board(m, 2.05, 1.6, 1, "ArrowRed", 1)
    board(m, 1.62, 1.35, -1, "ArrowCream", 2)
    # rope lashing round the post over each board
    for z in (2.05, 1.62):
        m.ring((0, .07, z), .1, .018, "RopeHemp", 'Z', 10, 4)
    k.puff(m, (top[0], top[1], top[2]-.03), (.1, .1, .06), 3, 8)
    t.foot_drift(m, 0, .07, .55, 5)
    for x, y in ((-.5, .3), (.45, .35)):
        d.rushes(m, (x, y, 0), .3, int(x*10), 5)
    m.emit("TrailSign", c.new_root(ASSET))
