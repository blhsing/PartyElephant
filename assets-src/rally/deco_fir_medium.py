"""Snow fir with tinsel trim."""
from rally_deco_kit import fir

ASSET = "deco_fir_medium"
BUDGET = 1500
HEIGHT = 4.5
RADIUS = 1.49
TIERS = (10, 9, 8, 7, 5)


def build():
    fir(ASSET, HEIGHT, RADIUS, TIERS, "tinsel")
