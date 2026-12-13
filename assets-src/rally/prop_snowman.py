"""Packed-snow snowman (realism pass 3): three lumpy hand-rolled balls with packing collars on a powder skirt (CC0 ambientCG Snow006/Snow010A), coal face and buttons, ringed carrot nose, knitted red scarf with a cream stripe and fringe (Fabric068), felt top hat with a red band and holly, forked twig arms (fir bark)."""
import rally_real_props as rp

ASSET = "prop_snowman"
BUDGET = 6000
TEXTURES = False


def build():
    import rally_real as rr
    rp.snowman(rr.root(ASSET))
