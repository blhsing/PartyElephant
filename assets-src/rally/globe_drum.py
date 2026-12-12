"""Marching drum trampoline. Skin top at 1 m, raised hoops at 1.2 m."""
import rally_common as c

ASSET = "globe_drum"
BUDGET = 450
SIDES = 20
SHELL = 1.852
RIM = 2
ANCHOR = .818


def build():
    root = c.new_root(ASSET)
    body = c.Mesh()
    body.profile((0, 0, 0), [(.103, SHELL), (.951, SHELL), (.696, 1.714)], "Red", SIDES)
    for j in range(SIDES):
        body.colors[j] = "Red" if j % 2 else "Midnight"
    body.profile((0, 0, 0), [(0, 1.917), (.054, RIM), (.204, RIM), (.238, 1.896)],
                 "Gold", SIDES)
    body.profile((0, 0, 0), [(.87, 1.927), (.945, RIM), (1.157, RIM),
                 (1.2, 1.925), (1.2, 1.76), (.87, 1.748)], "Gold", SIDES, loop=True)
    body.emit("Trim_Shell", root)

    ropes = c.Mesh()
    ropes.stack([[(x*(1.921+dr), y*(1.921+dr), (.967 if i % 2 else .141)+dz)
                  for dr, dz in c.rounded(.079, .147, 0)]
                 for i, (x, y) in enumerate(c.circle(SIDES))], "Cream", loop=True)
    ropes.emit("Trim_Lacing", root)
    skin = c.Mesh()
    skin.profile((0, 0, 0), [(0, 1.769), (1-ANCHOR, 1.769)], "Cream", SIDES)
    skin.emit("Skin", root, pos=(0, 0, ANCHOR))
