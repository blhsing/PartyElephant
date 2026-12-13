"""2.5 m distant spruce with three crossed sprigs and twelve windblown snow patches.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_small_lod"
BUDGET = 300
MANIFEST = trees.manifest([1.418, 2.5, 1.588],
                          "Distant spruce with three crossed sprigs and twelve windblown snow patches")


def build():
    trees.distant(ASSET, 0)
