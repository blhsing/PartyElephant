"""Wind-Up distance mesh. Wheel_FL/FR/RL/RR roll freely on hub-local X.
Steer_FL/FR pivot +/-20 degrees about local Z at the front hubs.
Key winds continuously on local Z at the bearing (0, .782, .682).
"""
import car_windup as car

ASSET = "car_windup_lod"
BUDGET = 1600
TEX_RES = 512
MANIFEST = dict(car.MANIFEST, detail="LOD", size=[1.526, 1.312, 2.378])


def build():
    car.build_car(ASSET, True)
