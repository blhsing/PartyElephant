"""8 m starless spruce with warm tip lights and hanging baubles.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_large_lit"
BUDGET = 7600
MANIFEST = trees.manifest([5.1, 8, 4.844],
                          "Starless spruce with warm tip lights and hanging baubles")


def build():
    trees.spruce(ASSET, 2, 3, "lit")
