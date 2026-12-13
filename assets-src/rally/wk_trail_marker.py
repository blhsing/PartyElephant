"""Snowmobile trail marker: a split wooden stake with an orange diamond and a reflector band, a cap of powder. Faces -Y."""
import rally_common as c
import wkkit_trail as t
import wkkit_terrain as k

ASSET = "wk_trail_marker"
BUDGET = 1600
TEX_RES = 512
MANIFEST = {"size": [.45, 1.9, .3], "attach": "Ground centre, diamond faces -Y.", "animated": {}, "notes": "Trail marker."}


def diamond(m, z, r, y0, y1, mat):
    m.prism([(0, z-r), (r, z), (0, z+r), (-r, z)], y0, y1, mat, "Y")


def build():
    m = t.Mesh()
    top = t.bent_post(m, (0, 0, -.25), 2.05, .055, (.012, .006), seed=.7)
    diamond(m, 1.42, .2, -.08, -.055, "SignPlank")
    diamond(m, 1.42, .16, -.092, -.078, "MarkerOrange")
    m.box((0, -.065, 1.08), (.12, .012, .1), "MarkerReflect", bevel=.003)
    m.bead((0, -.095, 1.42), .012, "Steel", 4, 'Y')
    k.puff(m, (top[0], top[1], top[2]-.02), (.07, .07, .045), 1, 8)
    t.foot_drift(m, 0, 0, .3, 4)
    m.emit("TrailMarker", c.new_root(ASSET))
