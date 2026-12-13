"""8 m leaning spruce with dense fans, a snapped crown and a living side shoot.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_large_c"
BUDGET = 8200
MANIFEST = trees.manifest([4.851, 8, 5.049],
                          "Leaning spruce with dense fans, a snapped crown and a living side shoot")


def build():
    trees.spruce(ASSET, 2, 2)
