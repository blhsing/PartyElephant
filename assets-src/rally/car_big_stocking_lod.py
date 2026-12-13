"""Big Stocking distance mesh. Wheel_FL/FR/RL/RR roll freely on hub-local X.
Steer_FL/FR pivot +/-20 degrees about local Z at the front hubs.
"""
import wkkit_cars_b as k
import car_big_stocking as car

ASSET = "car_big_stocking_lod"
BUDGET = 1600
TEX_RES = 512
MANIFEST = k.lod_manifest(car.MANIFEST, [1.526, 1.179, 2.46], rim=.751)


def build():
    car.build_car(ASSET, True)
