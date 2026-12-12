"""Unrailed plank bridge. Place the base at z=1 to meet a two-metre landing."""
import rally_common as c

ASSET = "globe_fort_bridge"
BUDGET = 300
PLANKS = 8
TOP = 1


def build():
    root = c.new_root(ASSET)
    deck = c.Mesh()
    for s in (-1, 1):
        deck.box((s*1.381, 0, .364), (.496, 8, .728), "Red", .063)
    deck.box((0, 0, .683), (3.94, 8, .205), "Plum", 0, .046)
    pitch = 8/PLANKS
    for i in range(PLANKS):
        y = -4+pitch*(i+.5)
        # Bevel only the cross grain. Leave the long edge open for drops.
        plank = []
        for u, v in c.rounded(pitch-.014, .266, .056):
            end = (i == 0 and u < 0) or (i == PLANKS-1 and u > 0)
            if end:
                # The landing edge is square for a flush joint at y = +/-4.
                if abs(v) < .13:
                    continue
                u = pitch/2 if u > 0 else -pitch/2
            plank.append((y+u, TOP-.133+v))
        deck.prism(plank, -1.983, 1.983, "Caramel", 'X')
    deck.emit("Trim_Planks", root)
    bolts = c.Mesh()
    for s in (-1, 1):
        for y in (-3.5, 3.5):
            bolts.profile((0, y, .86), [(s*1.972, .101), (s*2, .096)], "Gold", 6, 'X')
    bolts.emit("Trim_Rivets", root)
