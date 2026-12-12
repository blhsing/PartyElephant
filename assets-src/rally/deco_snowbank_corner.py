"""Quarter-circle drift. The two ends face along the X and Y tangents."""
from rally_deco_kit import drift

ASSET = "deco_snowbank_corner"
BUDGET = 1500
INNER_RADIUS = 5.0


def build():
    drift(ASSET, corner=True, inner_radius=INNER_RADIUS)
