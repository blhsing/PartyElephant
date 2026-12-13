"""Red velvet bow with tails and a gold bell for the crown of each tunnel garland; faces glTF +Z, origin at the back of the knot."""
import rally_real_props as rp

ASSET = "deco_tunnel_bow"
BUDGET = 1200
TEXTURES = False


def build():
    import rally_real as rr
    rp.velvet_bow(rr.root(ASSET))
