"""4.5 m broad spruce with forked powder loads, hanging cones and dense skirts.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_medium_c"
BUDGET = 4200
MANIFEST = trees.manifest([3.484, 4.5, 3.638],
                          "Broad spruce with forked powder loads, hanging cones and dense skirts")


def build():
    trees.spruce(ASSET, 1, 2)
