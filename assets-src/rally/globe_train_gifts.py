"""Jingle Pop holiday train: the open gift wagon (weathered plank sides, iron stakes, a decorated fir and wrapped presents, garlands). See rally_real_train (node names the game animates, sizes, materials)."""
import rally_real_train as rt

ASSET = "globe_train_gifts"
BUDGET = 48000
TEXTURES = False


def build():
    rt.gifts(ASSET, lod=False)
