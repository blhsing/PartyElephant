"""critter_penguin_lod: an emperor penguin in a Santa hat and knitted scarf (see rally_real_critters.penguin)."""
import rally_real_critters as rc

ASSET = "critter_penguin_lod"
BUDGET = 950
TEXTURES = False


def build():
    rc.penguin(ASSET, lod=True)
