"""critter_snowman: a packed-snow snowman that turns its head and waves its twig arms (see rally_real_critters.snowman)."""
import rally_real_critters as rc

ASSET = "critter_snowman"
BUDGET = 5200
TEXTURES = False


def build():
    rc.snowman(ASSET)
