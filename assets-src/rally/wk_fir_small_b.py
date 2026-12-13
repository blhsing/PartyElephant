"""2.5 m narrow upright spruce with a pointed leader and dense, low skirts.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_small_b"
BUDGET = 3500
MANIFEST = trees.manifest([1.194, 2.5, 1.066],
                          "Narrow upright spruce with a pointed leader and dense, low skirts")


def build():
    trees.spruce(ASSET, 0, 1)
