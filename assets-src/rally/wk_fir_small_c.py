"""2.5 m broad spruce with forked powder loads, hanging cones and dense skirts.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_small_c"
BUDGET = 2600
MANIFEST = trees.manifest([2.094, 2.5, 2.025],
                          "Broad spruce with forked powder loads, hanging cones and dense skirts")


def build():
    trees.spruce(ASSET, 0, 2)
