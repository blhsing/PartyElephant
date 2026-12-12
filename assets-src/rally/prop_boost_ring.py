"""A gold jump hoop, centred on the flight path, with twelve lit pearls."""
import rally_common as c

ASSET = "prop_boost_ring"
BUDGET = 760
RADIUS = 2.598
TUBE = .35
BULBS = 12
PEARL = .49


def build():
    root = c.new_root(ASSET)
    hoop = c.Mesh()
    hoop.ring((0, 0, 0), RADIUS, TUBE, "Gold", n=BULBS*3, sides=6)
    hoop.emit("Trim_Hoop", root, .023)
    lights = c.Mesh()
    for x, z in c.circle(BULBS):
        lights.ball((x*RADIUS, 0, z*RADIUS), (PEARL,)*3, "Glow", n=7, rings=3)
    lights.emit("Trim_Pearls", root)
