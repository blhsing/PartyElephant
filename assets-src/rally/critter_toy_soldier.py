"""critter_toy_soldier: a nutcracker-style wooden toy soldier marching on the road (see rally_real_critters.toy_soldier)."""
import rally_real_critters as rc

ASSET = "critter_toy_soldier"
BUDGET = 4600
TEXTURES = False


def build():
    rc.toy_soldier(ASSET, lod=False)
