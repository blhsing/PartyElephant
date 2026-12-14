"""critter_snowball: a big rolling snowball, radius 1.1 m, origin at the ball centre (see rally_real_critters.snowball_roller)."""
import rally_real_critters as rc

ASSET = "critter_snowball"
BUDGET = 1650
TEXTURES = False


def build():
    rc.snowball_roller(ASSET)
