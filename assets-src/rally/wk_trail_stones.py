"""A cluster of half-buried field stones with thin powder caps and a few frozen grass blades (trail edges)."""
import rally_common as c
import rally_deco_kit as d
import wkkit_trail as t
import wkkit_terrain as k

ASSET = "wk_trail_stones"
BUDGET = 3200
TEX_RES = 512
MANIFEST = {"size": [1.9, .7, 1.5], "attach": "Ground centre.", "animated": {}, "notes": "Field stones."}

STONES = (((-.42, .1, -.08), (.5, .42, .5), "TrailStone"), ((.36, .22, -.06), (.38, .34, .36), "MossStone"),
          ((.08, -.4, -.05), (.3, .26, .26), "TrailStone"), ((.72, -.3, -.04), (.17, .15, .16), "MossStone"),
          ((-.8, -.35, -.03), (.14, .13, .12), "TrailStone"))


def build():
    m = t.Mesh()
    for i, (p, r, mat) in enumerate(STONES):
        t.stone(m, p, r, i+.41, 10, mat, dust=.55 if i % 2 == 0 else .35)
    for i, (x, y) in enumerate(((-.05, .45), (.62, .4), (-.75, .25), (.4, -.62))):
        d.rushes(m, (x, y, .0), .22+.06*i, i, 5)
    m.emit("FieldStones", c.new_root(ASSET))
