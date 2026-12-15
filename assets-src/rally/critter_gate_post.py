"""critter_gate_post: see rally_real_critters.gate_post."""
import rally_real_critters as rc

ASSET = "critter_gate_post"
BUDGET = 3100
TEXTURES = False


def build():
    rc.gate_post(ASSET)
