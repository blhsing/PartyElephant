"""Carousel. Rotate Platform on Z. Hide Canopy and its crown for overhead play."""
import rally_common as c

ASSET = "globe_carousel"
BUDGET = 1100
SIDES = 24
POLES = 6
RADIUS = 8
PITCH = 5.46
DECK = 1
EAVE = 5.24


def build():
    root = c.new_root(ASSET)
    floor = c.Mesh()
    floor.profile((0, 0, 0), [(0, 7.814), (.113, RADIUS), (.627, RADIUS),
                  (.863, RADIUS), (DECK, 7.84), (DECK, 7.28)],
                  ["Red", "Red", "Gold", "Gold", "Red"], SIDES)
    floor.colors[-1] = "Cream"
    platform = floor.emit("Platform", root)
    posts = c.Mesh()
    posts.profile((0, 0, 0), [(.91, 1.092), (1.261, 1.092), (1.53, .719),
                  (4.63, .719), (5.059, 1.172), (5.748, 1.172)],
                  ["Gold", "Red", "Pine", "Red", "Gold"], 12)
    for x, y in c.circle(POLES):
        posts.profile((x*PITCH, y*PITCH, 0), [(.975, .306), (1.367, .20),
                      (4.819, .20), (5.45, .346)], "Gold", 8)
    posts.emit("Trim_Poles", platform)
    # Scallop the bottom edge and stripe alternate pairs of radial panels.
    top = c.Mesh()
    top.stack([[(x*r, y*r, z-(.324 if row == 1 and j % 2 else 0))
                for j, (x, y) in enumerate(c.circle(SIDES))]
               for row, (r, z) in enumerate(((7.582, EAVE-.209), (7.767, EAVE-.262), (7.898, EAVE),
                    (7.866, EAVE+.194), (5.33, 5.986), (1.073, 7.4), (.552, 7.557)))],
              ["Gold", "Gold", "Red", "Red", "Red", "Red"])
    for i in range(3*SIDES, 6*SIDES):
        if (i//2) % 2:
            top.colors[i] = "Cream"
    top.colors[-2] = "Red"
    canopy = top.emit("Canopy", platform, c.PROP_INK)
    crown = c.Mesh()
    crown.profile((0, 0, 0), [(7.372, 1.012), (7.621, .826), (7.954, .308)], "Gold", 12)
    crown.star((0, 0, 8.228), .772, .29)
    crown.emit("Trim_Finial", canopy)
