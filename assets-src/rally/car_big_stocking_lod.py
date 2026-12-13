"""Big Stocking distance mesh. Wheel_FL/FR/RL/RR roll freely on hub-local X.
Steer_FL/FR pivot +/-20 degrees about local Z at the front hubs.
"""
import car_big_stocking as car

ASSET = "car_big_stocking_lod"
BUDGET = 1600
TEX_RES = 512
MANIFEST = dict(car.MANIFEST, detail="LOD", size=[1.526, 1.179, 2.46])


def build():
    car.build_car(ASSET, True)
