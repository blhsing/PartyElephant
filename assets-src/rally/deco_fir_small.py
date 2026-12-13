"""2.5 m ribbon spruce with a ruby bow, gilt knot and six glass baubles.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "deco_fir_small"
BUDGET = 2600
MANIFEST = trees.manifest([1.908, 2.5, 1.949],
                          "Ribbon spruce with a ruby bow, gilt knot and six glass baubles")


def build():
    trees.spruce(ASSET, 0, 0, "bow")
