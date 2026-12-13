"""Far model of the medium spruces: three crossed impostor planes (12 vertices) carrying a Cycles render of wk_fir_medium_c
(albedo with baked occlusion + camera-space normal map, alpha tested)."""
import rally_real as rr

ASSET = "wk_fir_medium_lod"
BUDGET = 60
TEXTURES = False


def build():
    rr.reset_cache()
    rr.fir_lod("medium", ASSET)
