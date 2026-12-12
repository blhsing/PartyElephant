"""Open 4 x 8 m span. Set the root at z=1 for a two-metre landing."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_fort_bridge"
BUDGET = 750
PLANKS = 8
TOP = 1
LENGTH = 8


def bunting(m, side, axis, span, count):
    # Place the cord just under the exposed board ends, above the cross ties.
    p = (side*1.995, 0, .735) if axis == 'X' else (0, side*3.998, .735)
    g.decal(m, p, c.rounded(span, .055, 0), "Brass", axis, side)
    pitch = span/count
    for i in range(count):
        u = (i+.5)*pitch-span/2
        g.decal(m, p, [(u-pitch*.41, -.026), (u, -.397 if i % 2 else -.333),
                       (u+pitch*.41, -.026)], ("Satin", "GlobeSpruce", "Gold")[i % 3],
                axis, side)


def build():
    root = c.new_root(ASSET)
    deck, bolts = c.Mesh(), c.Mesh()
    # Separate bright block piers leave daylight through the whole span.
    for s in (-1, 1):
        x = s*1.62
        deck.prism([(x+u, .695+v) for u, v in c.rounded(.523, .16, 0)],
                   -3.97, 3.97, "GlobeSpruce")
        for y in (-3.624, 0, 3.624):
            for z, h, w, mat in ((.123, .246, .738, "GlobeMarine"),
                                 (.447, .41, .582, "GlobeCandy")):
                deck.prism([(x+u, z+v) for u, v in c.rounded(w, h, 0)],
                           y-w*.5, y+w*.5, mat)
        for a, b in ((-3.64, 0), (0, 3.64)):
            g.brace(deck, (a, .099), (b, .666), .148, s*1.711, s*1.854, "GlobeMaple")
            g.brace(deck, (b, .099), (a, .666), .148, s*1.548, s*1.697, "GlobeSpruce")
        for d in (-1, 1):
            y = s*(3.685+d*.089)
            g.brace(deck, (d*1.628, .082), (-d*1.628, .674), .158,
                    y-.077, y+.077, "GoldMetal" if d > 0 else "GlobeSpruce", 'Y')
        bunting(deck, s, 'X', LENGTH, 9)
        bunting(deck, s, 'Y', 4, 5)
        # A wavy lip of snow hangs over each exposed edge, below the wheel plane.
        depths = (.051, .104, .077, .113, .069, .088, .063)
        g.snow_lip(deck, s, [(LENGTH*(i/6-.5), TOP, depth)
                             for i, depth in enumerate(depths)], 1.914, 1.999)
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
    deck.emit("Trim_Planks", root)
    bolts.emit("Trim_Rivets", root)
