"""Distance mesh for Gingersnap with matching DriverSeat, Seat, SteeringGrip and Exhaust sockets.

Wheel_FL/FR/RL/RR spin freely about local X at their hubs.
Steer_FL/FR pivot about local Z at the front hubs through +/-22 degrees.
"""
import car_gingersnap as car

ASSET = "car_gingersnap_lod"
BUDGET = 1600
TEX_RES = 512
MANIFEST = dict(car.MANIFEST)


def build():
    car.make(ASSET, True)
