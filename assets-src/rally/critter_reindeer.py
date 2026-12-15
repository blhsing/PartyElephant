"""critter_reindeer: a realistic reindeer in festive tack, roaming the Jingle Rally road (see rally_real_critters.reindeer)."""
import rally_real_critters as rc

ASSET = "critter_reindeer"
BUDGET = 7200
TEXTURES = False


def build():
    rc.reindeer(ASSET)
