"""8 m distant spruce with 18 crossed sprigs and nine powder loads.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_large_lod"
BUDGET = 300
MANIFEST = trees.manifest([5.999, 8, 5.887],
                          "Distant spruce with 18 crossed sprigs and nine powder loads")


def build():
    trees.distant(ASSET, 2)
