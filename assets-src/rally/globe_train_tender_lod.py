"""Far LOD of globe_train_tender. See rally_real_train (node names the game animates, sizes, materials)."""
import rally_real_train as rt

ASSET = "globe_train_tender_lod"
BUDGET = 6500
TEXTURES = False


def build():
    rt.tender(ASSET, lod=True)
