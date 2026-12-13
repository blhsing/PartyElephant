"""8 m starless spruce with warm white, amber and copper lights and eight baubles.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_large_lit"
BUDGET = 6900
MANIFEST = trees.manifest([6.069, 8, 6.091],
                          "Starless spruce with warm white, amber and copper lights and eight baubles")


def build():
    trees.spruce(ASSET, 2, 3, "lit")
