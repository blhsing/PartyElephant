"""Tunnel wall lantern: wall plate and curled iron bracket (origin at the wall, bracket along glTF +Z), chain and a four-pane carriage lantern with glowing glass."""
import rally_real_props as rp

ASSET = "deco_lantern_wall"
BUDGET = 2500
TEXTURES = False


def build():
    import rally_real as rr
    rp.lantern_wall(rr.root(ASSET))
