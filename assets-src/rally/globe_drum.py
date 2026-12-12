"""Marching drum trampoline. Moving membrane at 1 m, brass hoop at 1.2 m."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_drum"
BUDGET = 900
SIDES = 20
SHELL = 1.852
RIM = 2
ANCHOR = .818
c.define("GlobeVellum", "FFEAC3", rough=.61, coat=.13)


def build():
    root = c.new_root(ASSET)
    body = c.Mesh()
    body.profile((0, 0, 0), [(.1, SHELL), (.939, SHELL), (.705, 1.706)], "GlobeHollyRed", SIDES)
    for j in range(SIDES):
        body.colors[j] = "GlobeHollyRed" if j % 2 else "GlobeMarine"
    body.profile((0, 0, 0), [(0, 1.901), (.057, RIM), (.208, RIM), (.243, 1.867)],
                 "Brass", SIDES)
    body.profile((0, 0, 0), [(.865, 1.915), (.94, RIM), (1.145, RIM),
                 (1.179, 1.921), (1.179, 1.76), (.87, 1.748)], "GoldMetal", SIDES, loop=True)
    body.emit("Trim_Shell", root)
    ropes = c.Mesh()
    ropes.stack([[(x*(1.915+u*.054), y*(1.915+u*.054), (.98 if i % 2 else .137)+v*.083)
                  for u, v in c.circle(4)] for i, (x, y) in enumerate(c.circle(SIDES))],
                "Cream", loop=True)
    for i, (x, y) in enumerate(c.circle(SIDES)):
        z = .898 if i % 2 else .235
        ropes.ball((x*1.945, y*1.945, z), (.062, .062, .094), "Chrome", 5, 2)
        if i % 2:
            ropes.ball((x*1.843, y*1.843, 1.177), (.073, .073, .023), "Lamp", 5, 1)
    ropes.emit("Trim_Lacing", root)
    skin = c.Mesh()
    h = 1-ANCHOR-.004
    skin.profile((0, 0, 0), [(0, 1.766), (h, 1.766), (h, 1.54), (h, 1.49)],
                 ["GlobeVellum", "GlobeVellum", "GlobeHollyRed"], SIDES)
    skin.colors[-1] = "GlobeVellum"
    g.star(skin, (0, 0, h+.002), 1.269, "GlobeHollyRed", tips=5)
    g.star(skin, (0, 0, h+.004), .93, "Tinsel", tips=5)
    skin.emit("Skin", root, pos=(0, 0, ANCHOR))
