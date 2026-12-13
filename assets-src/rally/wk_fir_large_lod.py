"""8 m distant spruce with three crossed sprigs and twelve windblown snow patches.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_large_lod"
BUDGET = 300
MANIFEST = trees.manifest([4.504, 8, 4.509],
                          "Distant spruce with three crossed sprigs and twelve windblown snow patches")


def build():
    trees.distant(ASSET, 2)
