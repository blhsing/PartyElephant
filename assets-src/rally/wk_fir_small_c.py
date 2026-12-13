"""Realistic snowy spruce (realism pass 3): bark trunk, drooping branch cards with a photo needle texture (CC0 Poly Haven fir twigs,
composed and rendered into a branch card in Blender), snow-laden cards and puffy powder pillows, sparse darker inner layer."""
import rally_real as rr

ASSET = "wk_fir_small_c"
BUDGET = 4200
TEXTURES = False


def build():
    rr.reset_cache()
    rr.fir("small_c", rr.root(ASSET))
