"""Far LOD of globe_train_gifts. See rally_real_train (node names the game animates, sizes, materials)."""
import rally_real_train as rt

ASSET = "globe_train_gifts_lod"
BUDGET = 6500
TEXTURES = False


def build():
    rt.gifts(ASSET, lod=True)
