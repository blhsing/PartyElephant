"""8 m star-topped spruce with multicolour fairy lights and seven baubles.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "deco_fir_large"
BUDGET = 6000
MANIFEST = trees.manifest([6.221, 8, 5.871],
                          "Star-topped spruce with multicolour fairy lights and seven baubles")


def build():
    trees.spruce(ASSET, 2, 0, "lights")
