"""The mouth of an old woodcutters' adit through the sugar hill: two log posts, a cap log with a snow load, diagonal braces, plank
lagging over the cap, a hanging lantern and rocks at the feet. Front faces -Y; the opening is about 9.2 x 6.6 m."""
import rally_common as c
import rally_deco_kit as d
import wkkit_trail as t
import wkkit_terrain as k

ASSET = "wk_portal_timber"
BUDGET = 9000
TEX_RES = 512
MANIFEST = {"size": [10.6, 7.8, 1.6], "attach": "Road centre at the mouth, -Y faces out of the bore.", "animated": {}, "notes": "Timber adit portal; game scales X to the bore width."}


def build():
    m = t.Mesh()
    for s in (-1, 1):
        x = s*4.75
        rows = []
        for i in range(5):
            f = i/4
            r = .38*(1-.12*f)
            rows.append([(x+r*u+s*.04*f, r*v, -.3+7.0*f) for u, v in c.circle(12, s)])
        m.stack(rows, "LogBark")
        # brace from the post up to the cap
        m.rod((x, 0, 4.9), (x-s*1.5, 0, 6.55), .17, "OldPlankTimber", 7)
        # rocks against the foot
        k.crag(m, (x+s*.55, -.25, -.1), (.55, .45, .5), s+.3, 9, "TrailStone", cap_depth=.08)
        k.crag(m, (x-s*.05, -.6, -.1), (.32, .28, .3), s+1.1, 8, "MossStone", cap_depth=.06)
    # cap log, with a sawn end each side
    m.cyl((0, 0, 6.85), .42, 10.6, "LogBark", 'X', 12)
    for s in (-1, 1):
        m.cyl((s*5.31, 0, 6.85), .39, .02, "LogHeartwood", 'X', 12)
    # plank lagging above the cap, irregular lengths
    for i in range(9):
        x = -4.2+i*1.05
        h = .62+.06*((i*7) % 3)
        m.box((x, .1, 7.2+h/2), (.98, .08, h), "OldPlankTimber", bevel=.02)
    # snow load on the cap and the lagging
    t.snow_line(m, (-5.1, -.12, 7.24), (5.1, -.12, 7.24), .32, .16, 9, 4)
    t.snow_line(m, (-4.7, .1, 7.86), (4.7, .1, 7.86), .3, .2, 7, 6)
    # a hanging lantern under the middle of the cap
    m.rod((0, -.2, 6.45), (0, -.2, 6.05), .015, "Steel", 4)
    k.lantern(m, (0, -.2, 5.65), .42)
    m.emit("TimberPortal", c.new_root(ASSET))
