"""4.5 m spruce with a gold star, tinsel swags and eleven baubles.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "deco_fir_medium"
BUDGET = 5400
MANIFEST = trees.manifest([3.016, 4.5, 2.735],
                          "Spruce with a gold star, tinsel swags and eleven baubles")


def build():
    trees.spruce(ASSET, 1, 0, "tinsel")
