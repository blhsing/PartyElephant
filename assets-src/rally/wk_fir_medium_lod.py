"""4.5 m distant spruce with three crossed sprigs and twelve windblown snow patches.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_medium_lod"
BUDGET = 300
MANIFEST = trees.manifest([2.523, 4.5, 2.709],
                          "Distant spruce with three crossed sprigs and twelve windblown snow patches")


def build():
    trees.distant(ASSET, 1)
