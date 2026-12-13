"""8 m narrow upright spruce with a pointed leader and dense, low skirts.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_large_b"
BUDGET = 8200
MANIFEST = trees.manifest([3.687, 8, 3.428],
                          "Narrow upright spruce with a pointed leader and dense, low skirts")


def build():
    trees.spruce(ASSET, 2, 1)
