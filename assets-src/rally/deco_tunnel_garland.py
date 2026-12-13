"""One metre of fir garland rope for the tunnel vault (along glTF +Z, centred): spruce needle cards round a rope, some snow-dusted, warm bulbs and a pine cone."""
import rally_real_props as rp

ASSET = "deco_tunnel_garland"
BUDGET = 900
TEXTURES = False


def build():
    import rally_real as rr
    rp.garland_segment(rr.root(ASSET))
