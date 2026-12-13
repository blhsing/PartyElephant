"""Distance mesh for Dasher with matching DriverSeat, Seat, SteeringGrip and Exhaust sockets.

Wheel_FL/FR/RL/RR spin freely about local X at their hubs.
Steer_FL/FR pivot about local Z at the front hubs through +/-22 degrees.
"""
import car_dasher as car

ASSET = "car_dasher_lod"
BUDGET = 1600
TEX_RES = 512
MANIFEST = dict(car.MANIFEST, size=[1.539, .801, 2.412])


def build():
    car.make(ASSET, True)
