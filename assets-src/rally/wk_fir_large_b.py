"""8 m windswept spruce with a bent leader, exposed shoots and a broken skirt.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_large_b"
BUDGET = 6000
MANIFEST = trees.manifest([6.054, 8, 6.004],
                          "Windswept spruce with a bent leader, exposed shoots and a broken skirt")


def build():
    trees.spruce(ASSET, 2, 1)
