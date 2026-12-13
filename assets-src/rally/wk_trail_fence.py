"""One 4 m bay of a weathered split-rail fence: three crooked posts, two sagging rails, powder along the top rail. Runs along X."""
import rally_common as c
import wkkit_trail as t
import wkkit_terrain as k

ASSET = "wk_trail_fence"
BUDGET = 3000
TEX_RES = 512
MANIFEST = {"size": [4.2, 1.2, .4], "attach": "Ground centre, runs along X.", "animated": {}, "notes": "Split-rail fence bay."}


def build():
    m = t.Mesh()
    tops = []
    for i, (x, lean) in enumerate(((-2.0, (.01, .02)), (0, (-.015, -.01)), (2.0, (.02, -.015)))):
        tops.append(t.bent_post(m, (x, 0, -.2), 1.25+.06*i, .075, lean, seed=i*1.3))
    for z0, z1, sag, r in ((.42, .47, .025, .055), (.86, .9, .04, .06)):
        pts = []
        for j in range(5):
            f = j/4
            pts.append((-2.12+4.24*f, .07, z0+(z1-z0)*f-4*f*(1-f)*sag))
        for a, b in zip(pts, pts[1:]):
            m.rod(a, b, r, "RailTimber", 6)
    t.snow_line(m, (-2.0, .07, .95), (2.0, .07, .95), .075, .05, 6, 2)
    t.snow_line(m, (-2.0, .07, .5), (2.0, .07, .5), .06, .035, 4, 9)
    for x, _ in ((-2.0, 0), (0, 0), (2.0, 0)):
        t.foot_drift(m, x, 0, .28, x)
    m.emit("SplitRailFence", c.new_root(ASSET))
