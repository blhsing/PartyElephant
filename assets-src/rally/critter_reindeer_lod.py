"""critter_reindeer_lod: far LOD of critter_reindeer (same part names and pivots)."""
import rally_real_critters as rc

ASSET = "critter_reindeer_lod"
BUDGET = 1900
TEXTURES = False


def build():
    rc.reindeer(ASSET, lod=True)
