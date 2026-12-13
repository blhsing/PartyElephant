"""4.5 m leaning spruce with dense fans, a snapped crown and a living side shoot.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_medium_c"
BUDGET = 6000
MANIFEST = trees.manifest([3.076, 4.5, 2.858],
                          "Leaning spruce with dense fans, a snapped crown and a living side shoot")


def build():
    trees.spruce(ASSET, 1, 2)
