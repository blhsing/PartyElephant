"""Jingle Pop holiday train: the tender (riveted crimson tank, coal under snow, presents, garlands, bogies with separate wheelsets). See rally_real_train (node names the game animates, sizes, materials)."""
import rally_real_train as rt

ASSET = "globe_train_tender"
BUDGET = 40000
TEXTURES = False


def build():
    rt.tender(ASSET, lod=False)
