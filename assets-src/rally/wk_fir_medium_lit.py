"""4.5 m starless spruce with warm white, amber and copper lights and six baubles.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_medium_lit"
BUDGET = 4830
MANIFEST = trees.manifest([3.363, 4.5, 3.661],
                          "Starless spruce with warm white, amber and copper lights and six baubles")


def build():
    trees.spruce(ASSET, 1, 3, "lit")
