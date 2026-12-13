"""4.5 m star-topped spruce with gold tinsel swags and nine baubles.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "deco_fir_medium"
BUDGET = 4200
MANIFEST = trees.manifest([3.439, 4.5, 3.393],
                          "Star-topped spruce with gold tinsel swags and nine baubles")


def build():
    trees.spruce(ASSET, 1, 0, "tinsel")
