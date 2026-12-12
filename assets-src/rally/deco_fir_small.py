"""Snow fir with bow trim."""
from rally_deco_kit import fir

ASSET = "deco_fir_small"
BUDGET = 1500
HEIGHT = 2.5
RADIUS = 0.91
TIERS = (9, 8, 7, 5)


def build():
    fir(ASSET, HEIGHT, RADIUS, TIERS, "bow")
