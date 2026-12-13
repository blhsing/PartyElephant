"""Powder drift (unit radius, about 0.3 m high) banked at the foot of upright props: lumpy rings and two pillows of fresh powder (Snow010A)."""
import rally_real_props as rp

ASSET = "fx_snow_mound"
BUDGET = 900
TEXTURES = False


def build():
    import rally_real as rr
    rp.snow_mound(rr.root(ASSET))
