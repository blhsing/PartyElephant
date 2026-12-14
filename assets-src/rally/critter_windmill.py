"""critter_windmill: a gingerbread windmill whose sails sweep across the road (see rally_real_critters.windmill)."""
import rally_real_critters as rc

ASSET = "critter_windmill"
BUDGET = 10200
TEXTURES = False


def build():
    rc.windmill(ASSET)
