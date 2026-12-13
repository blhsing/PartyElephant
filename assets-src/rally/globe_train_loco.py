"""Jingle Pop holiday train: the 2-6-0 steam locomotive (crimson and black, brass bands, domes and bell, spoked drivers with rods, pilot, headlamp, wreath and garlands). See rally_real_train (node names the game animates, sizes, materials)."""
import rally_real_train as rt

ASSET = "globe_train_loco"
BUDGET = 48000
TEXTURES = False


def build():
    rt.loco(ASSET, lod=False)
