"""Open 4 x 8 m span. Set the root at z=1 for a two-metre landing."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_fort_bridge"
BUDGET = 600
PLANKS = 8
TOP = 1
LENGTH = 8


def build():
    root = c.new_root(ASSET)
    deck, bolts = c.Mesh(), c.Mesh()
    for s in (-1, 1):
        g.board(deck, (s*1.377, 0, .374), (.515, LENGTH, .748), "GlobeSpruce", 'Y', .087)
        g.decal(deck, (s*1.638, 0, .544), c.rounded(LENGTH, .116, 0), "Brass", 'X', s)
        # A wavy lip of snow hangs over each exposed edge, below the wheel plane.
        depths = (.051, .104, .077, .113, .069, .088, .063)
        g.snow_lip(deck, s, [(LENGTH*(i/6-.5), TOP, depth)
                             for i, depth in enumerate(depths)], 1.914, 1.999)
    deck.box((0, 0, .686), (3.94, LENGTH, .198), "GlobeHeartwood", 0, .043)
    pitch = LENGTH/PLANKS
    for i in range(PLANKS):
        y = pitch*(i+.5)-LENGTH/2
        # End boards meet adjoining modules squarely.
        section = []
        for u, v in c.rounded(pitch-.012, .253, .041):
            if (i == 0 and u < 0) or (i == PLANKS-1 and u > 0):
                if abs(v) < .125:
                    continue
                u = pitch/2 if u > 0 else -pitch/2
            section.append((y+u, TOP-.1295+v))
        deck.prism(section, -1.973, 1.973, "GlobeMaple" if i % 3 else "GlobeCherryWood", 'X')
        for s in (-1, 1):
            g.grain(deck, (s*.51, y+s*.197, TOP-.002), 1.74+.17*(i % 3), "GlobeHeartwood")
            g.decal(deck, (s*1.786, y, TOP-.001), c.rounded(.336, pitch-.102, 0),
                    "Powder" if i % 2 else "GlobeCandy")
            g.decal(bolts, (s*1.404, y, TOP), [(u*.095, v*.095)
                    for u, v in c.circle(6)], "GlobeGunmetal")
            g.decal(bolts, (s*2, y, .814), [(u*.107, v*.056) for u, v in c.circle(5)],
                    "Lamp" if i % 2 else "BulbRed", 'X', s)
    deck.emit("Trim_Planks", root)
    bolts.emit("Trim_Rivets", root)
