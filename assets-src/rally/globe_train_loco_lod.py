"""Far LOD of globe_train_loco: same silhouette, flat materials, static running gear. See rally_real_train (node names the game animates, sizes, materials)."""
import rally_real_train as rt

ASSET = "globe_train_loco_lod"
BUDGET = 8000
TEXTURES = False


def build():
    rt.loco(ASSET, lod=True)
