"""2.5 m spruce with a ruby bow, gilt knot and five baubles.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "deco_fir_small"
BUDGET = 2950
MANIFEST = trees.manifest([1.562, 2.5, 1.608],
                          "Spruce with a ruby bow, gilt knot and five baubles")


def build():
    trees.spruce(ASSET, 0, 0, "bow")
