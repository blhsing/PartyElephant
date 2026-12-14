"""critter_penguin: an emperor penguin in a Santa hat and knitted scarf (see rally_real_critters.penguin)."""
import rally_real_critters as rc

ASSET = "critter_penguin"
BUDGET = 3500
TEXTURES = False


def build():
    rc.penguin(ASSET, lod=False)
