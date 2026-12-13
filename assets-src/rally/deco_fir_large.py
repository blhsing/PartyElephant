"""8 m spruce with a gold star, multicolour tip lights and nine baubles.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "deco_fir_large"
BUDGET = 7600
MANIFEST = trees.manifest([5.103, 8, 4.655],
                          "Spruce with a gold star, multicolour tip lights and nine baubles")


def build():
    trees.spruce(ASSET, 2, 0, "lights")
