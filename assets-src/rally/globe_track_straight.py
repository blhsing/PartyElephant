"""Four-metre gift-wrap railway. Engine sits on the railheads at z=1."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_track_straight"
BUDGET = 400
TRACK_X = 1.235
SLEEPERS = 4
HALF = 2
c.define("GlobeFoilWrap", "CF1031", rough=.34, metal=.22, coat=.51)


def build():
    root = c.new_root(ASSET)
    rail = c.Mesh()
    rail.prism([(-2, 0), (2, 0), (2, .179), (1.939, .479), (1.84, .569),
                (-1.84, .569), (-1.939, .479), (-2, .179)], -HALF, HALF, "Powder")
    rail.colors[1] = rail.colors[5] = "GlobeSnowShade"
    for i in range(SLEEPERS):
        y = (i+.5)*4/SLEEPERS-HALF
        rail.prism([(y+u, .628+v) for u, v in c.rounded(.436, .247, .047)],
                   -1.866, 1.866, "GlobeCherryWood", 'X')
    rail.box((0, 0, .709), (2.174, 4, .129), "GlobeFoilWrap", 0, .012)
    # A foil diamond repeat. Both ends meet the next sheet on a point.
    for i in range(4):
        y = i-1.5
        for r, z, mat in ((1, .775, "Tinsel"), (.883, .778, "GlobeSpruce")):
            g.decal(rail, (0, y, z), [(-r, 0), (0, -.5*r), (r, 0), (0, .5*r)], mat)
        g.star(rail, (0, y, .781), .328, "Cream")
    for s in (-1, 1):
        x = s*TRACK_X
        rail.prism([(x+u, z) for u, z in ((-.168, .731), (.168, .731), (.168, .795),
                    (.081, .841), (.081, .903), (.133, .924), (.133, .976),
                    (.107, 1), (-.107, 1), (-.133, .976), (-.133, .924),
                    (-.081, .903), (-.081, .841), (-.168, .795))], -HALF, HALF, "Brass")
        rail.colors[-10:-7] = ["Silver"]*3
        rail.profile((s*1.677, 0, .76), [(-HALF, .041), (HALF, .041)], "FirDark", 5, 'Y')
        for i in range(8):
            rail.ball((s*1.677, i*.5-1.75, .817), (.091, .091, .122),
                      g.LIGHTS[i % 4], 5, 1)
    rail.emit("Trim_Railway", root)
