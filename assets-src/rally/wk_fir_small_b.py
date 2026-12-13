"""2.5 m windswept spruce with a bent leader, exposed shoots and a broken skirt.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_small_b"
BUDGET = 2600
MANIFEST = trees.manifest([2.089, 2.5, 1.956],
                          "Windswept spruce with a bent leader, exposed shoots and a broken skirt")


def build():
    trees.spruce(ASSET, 0, 1)
