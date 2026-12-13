"""Fallen spruce log beside a dirt shortcut: bark, sawn end, torn root plate, branch stubs, a snow load. Lies along X."""
import rally_common as c
import wkkit_trail as t
import wkkit_terrain as k

ASSET = "wk_trail_log"
BUDGET = 4000
TEX_RES = 512
MANIFEST = {"size": [5.2, 1.3, 1.4], "attach": "Ground centre, lies along X (along the road).", "animated": {}, "notes": "Trailside log."}


def build():
    m = t.Mesh()
    t.log(m, -2.0, 2.2, .3, .34, 1.3)
    for x, y, r in ((-.6, .42, .55), (1.2, -.4, .5), (.3, .38, .45)):
        t.foot_drift(m, x, y, r, x)
    m.emit("FallenLog", c.new_root(ASSET))
