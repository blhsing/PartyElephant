"""critter_yeti: a 3.3 m friendly-scary yeti in a red knitted scarf (see rally_real_critters.yeti)."""
import rally_real_critters as rc

ASSET = "critter_yeti"
BUDGET = 9700
TEXTURES = False


def build():
    rc.yeti(ASSET)
