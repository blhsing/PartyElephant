"""Far model of the large spruces: three crossed impostor planes (12 vertices) carrying a Cycles render of wk_fir_large_c
(albedo with baked occlusion + camera-space normal map, alpha tested)."""
import rally_real as rr

ASSET = "wk_fir_large_lod"
BUDGET = 60
TEXTURES = False


def build():
    rr.reset_cache()
    rr.fir_lod("large", ASSET)
