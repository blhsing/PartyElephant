"""critter_bauble: see rally_real_critters.bauble."""
import rally_real_critters as rc

ASSET = "critter_bauble"
BUDGET = 2600
TEXTURES = False


def build():
    rc.bauble(ASSET)
