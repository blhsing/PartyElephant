"""8 m broad spruce with forked powder loads, hanging cones and dense skirts.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_large_c"
BUDGET = 6000
MANIFEST = trees.manifest([6.434, 8, 6.2],
                          "Broad spruce with forked powder loads, hanging cones and dense skirts")


def build():
    trees.spruce(ASSET, 2, 2)
