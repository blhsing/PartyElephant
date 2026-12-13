"""Gold foil chevron parcel. Lid opens about the rear pin (0,1.044,1.457)
on local X from 0 to -105 degrees. Box remains on the road.
The bow, tag, powder and upper hinge leaves travel with Lid.
"""
from wkkit_gifts import gift

ASSET = "wk_gift_box_boost"
BUDGET = 4800
MANIFEST = {
    "size": [2.2, 2.2, 2.2],
    "attach": "Road centre of gift footprint at bonbon (u98, lat -0.68) or truffle (u111.8, lat +0.72).",
    "animated": {"Lid": "Rotate about local X at rear hinge (0, 1.044, 1.457) from closed 0 to -105 degrees."},
    "notes": "Twin luminous chevrons on gold foil with ruby satin. Seals face up and out on all four sides. Box stays fixed. Size is closed."
}


def build():
    gift(ASSET, "boost")
