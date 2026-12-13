"""Jingle Pop holiday train: the lit passenger coach (pine green and cream, warm windows with curtains, end platforms, snowy roof, garlands). See rally_real_train (node names the game animates, sizes, materials)."""
import rally_real_train as rt

ASSET = "globe_train_coach"
BUDGET = 40000
TEXTURES = False


def build():
    rt.coach(ASSET, lod=False)
