"""Snow fir with lights trim."""
from rally_deco_kit import fir

ASSET = "deco_fir_large"
BUDGET = 3500
HEIGHT = 8
RADIUS = 2.68
TIERS = (11, 10, 9, 8, 7, 6, 5)


def build():
    fir(ASSET, HEIGHT, RADIUS, TIERS, "lights")
