"""4.5 m narrow upright spruce with a pointed leader and dense, low skirts.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_medium_b"
BUDGET = 6000
MANIFEST = trees.manifest([2.177, 4.5, 2.081],
                          "Narrow upright spruce with a pointed leader and dense, low skirts")


def build():
    trees.spruce(ASSET, 1, 1)
