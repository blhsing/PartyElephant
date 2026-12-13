"""Decorated Christmas tree (realism pass 3) for the candyCanes dressing: a full spruce with needle cards, glossy striped candy canes hung on the branches, baubles, fairy lights, a satin ribbon spiral and a gold star; powder skirt."""
import rally_real_props as rp

ASSET = "prop_candy_cane_tree"
BUDGET = 16000
TEXTURES = False


def build():
    import rally_real as rr
    rp.candy_tree(rr.root(ASSET))
