"""Comet Sled distance mesh. Wheel_FL/FR/RL/RR roll freely on hub-local X.
Steer_FL/FR pivot +/-20 degrees about local Z at the front hubs.
"""
import wkkit_cars_b as k
import car_comet_sled as car

ASSET = "car_comet_sled_lod"
BUDGET = 1600
TEX_RES = 512
MANIFEST = k.lod_manifest(car.MANIFEST, [1.526, 1.226, 2.493], rim=.611)


def build():
    car.build_car(ASSET, True)
