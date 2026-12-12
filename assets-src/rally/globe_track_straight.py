"""Four-metre raised track. Place the engine root on the railheads at z=1."""
import rally_common as c

ASSET = "globe_track_straight"
BUDGET = 200
TRACK_X = 1.235
SLEEPERS = 4
HALF = 2


def build():
    root = c.new_root(ASSET)
    rail = c.Mesh()
    # Snow ballast makes the railhead an integer grid elevation.
    rail.prism([(-2, 0), (2, 0), (2, .161), (1.79, .571), (-1.79, .571), (-2, .161)],
               -HALF, HALF, "Frost")
    for i in range(SLEEPERS):
        y = (i+.5)*4/SLEEPERS-HALF
        rail.prism([(y+u, .628+v) for u, v in c.rounded(.436, .247, .047)],
                   -1.866, 1.866, "Caramel", 'X')
    for s in (-1, 1):
        x = s*TRACK_X
        rail.prism([(x+u, z) for u, z in ((-.168, .73), (.168, .73), (.168, .795),
                    (.083, .819), (.083, .89), (.133, .912), (.133, .975),
                    (.111, 1), (-.111, 1), (-.133, .975), (-.133, .912),
                    (-.083, .89), (-.083, .819), (-.168, .795))], -HALF, HALF, "Gold")
    rail.emit("Trim_Railway", root)
