"""critter_toy_soldier_lod: a nutcracker-style wooden toy soldier marching on the road (see rally_real_critters.toy_soldier)."""
import rally_real_critters as rc

ASSET = "critter_toy_soldier_lod"
BUDGET = 1200
TEXTURES = False


def build():
    rc.toy_soldier(ASSET, lod=True)
