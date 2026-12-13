"""4.5 m windswept spruce with a bent leader, exposed shoots and a broken skirt.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_medium_b"
BUDGET = 4200
MANIFEST = trees.manifest([3.55, 4.5, 3.297],
                          "Windswept spruce with a bent leader, exposed shoots and a broken skirt")


def build():
    trees.spruce(ASSET, 1, 1)
