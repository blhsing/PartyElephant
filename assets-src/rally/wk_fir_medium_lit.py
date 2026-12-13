"""4.5 m starless spruce with warm tip lights and hanging baubles.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_medium_lit"
BUDGET = 5500
MANIFEST = trees.manifest([2.85, 4.5, 2.921],
                          "Starless spruce with warm tip lights and hanging baubles")


def build():
    trees.spruce(ASSET, 1, 3, "lit")
