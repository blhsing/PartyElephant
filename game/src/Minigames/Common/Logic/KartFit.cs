using System;
using System.Numerics;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// How a kart model sits on the ground and its driver in the seat (Jingle Rally and Jingle Pop, TV; the phone's <c>models3d.js</c> /
/// <c>kartfx.js</c> use the same numbers). Godot-free so the art checks in the tests use exactly this.
/// <list type="bullet">
/// <item><b>Tyres.</b> The kart is posed by the sim's pitch and roll, which include the suspension's lean (nose up under throttle, body
/// rolled out of a corner), through a spring, plus the body's bounce. Rotating the whole car about its origin pushes some tyres into the road
/// and lifts others. <see cref="WheelLift"/> moves each wheel up or down (the suspension's travel) so its lowest point is on the ground
/// under its hub.</item>
/// <item><b>Drivers.</b> The players' chibi avatars (about 1 m tall: hips at 0.26, chest 0.40, neck 0.50, a big head to 1.0) sit at
/// <see cref="DriverScale"/> with the shoulders <see cref="ShoulderClear"/> above the cockpit rim of the car (<see cref="Rim"/>), so the
/// head and shoulders stand clear of the bodywork from the chase camera; the legs stay inside the cab.</item>
/// </list>
/// </summary>
public static class KartFit
{
    /// <summary>The most a wheel moves away from its modelled place (m), up or down: the body bounce (heave 0.24, pitch 0.2, roll 0.16)
    /// and the lean together at their limits move a wheel up to 0.65 m.</summary>
    public const float MaxTravel = 0.75f;

    /// <summary>
    /// World-space height (m, + up) to add to a wheel so its tyre touches the ground: <paramref name="hub"/> is the posed wheel centre,
    /// <paramref name="axle"/> its posed spin axis, <paramref name="radius"/> its rolling radius, <paramref name="groundY"/> the ground's height
    /// under the hub and <paramref name="normal"/> the ground's normal there (<see cref="GroundNormal"/> through the ground under the four
    /// wheels; default straight up). The tyre is a cylinder <paramref name="halfWidth"/> either side of its centre plane: it touches the ground plane at the
    /// point of its rim farthest along -normal (a cambered wheel, the body rolled on its springs, rests on one edge of the tread).
    /// </summary>
    public static float WheelLift(Vector3 hub, Vector3 axle, float radius, float groundY, Vector3? normal = null, float halfWidth = 0f)
    {
        var a = axle.LengthSquared() > 1e-12f ? Vector3.Normalize(axle) : Vector3.UnitX;
        var n = normal is { } nn && nn.Y > 0.2f ? Vector3.Normalize(nn) : Vector3.UnitY;
        // the circle's reach along -n is radius x |n projected off the axle|; the plane's height gap at the hub is (hub - ground) along n
        float na = Vector3.Dot(n, a);
        float reach = radius * (n - na * a).Length() + halfWidth * MathF.Abs(na);
        return Math.Clamp(groundY - hub.Y + reach / n.Y, -MaxTravel, MaxTravel);
    }

    /// <summary>
    /// The ground's normal under a kart from the ground's height at its wheels: <paramref name="contacts"/> are (hub x, ground height, hub z),
    /// in any order (they are taken round the kart by their bearing from its middle). Newell's plane fit; a contact with no ground (NaN height) is left out, and with
    /// fewer than three it is straight up.
    /// </summary>
    public static Vector3 GroundNormal(ReadOnlySpan<Vector3> contacts)
    {
        Span<Vector3> p = stackalloc Vector3[contacts.Length];
        int k = 0;
        foreach (var c in contacts) if (!float.IsNaN(c.Y)) p[k++] = c;
        if (k < 3) return Vector3.UnitY;
        float cx = 0, cz = 0;
        for (int i = 0; i < k; i++) { cx += p[i].X; cz += p[i].Z; }
        cx /= k; cz /= k;
        for (int i = 1; i < k; i++)                                       // insertion sort by bearing (four points)
            for (int j = i; j > 0 && MathF.Atan2(p[j].Z - cz, p[j].X - cx) < MathF.Atan2(p[j - 1].Z - cz, p[j - 1].X - cx); j--)
                (p[j], p[j - 1]) = (p[j - 1], p[j]);
        var n = Vector3.Zero;
        for (int i = 0; i < k; i++)
        {
            var a = p[i]; var b = p[(i + 1) % k];
            n += new Vector3((a.Y - b.Y) * (a.Z + b.Z), (a.Z - b.Z) * (a.X + b.X), (a.X - b.X) * (a.Y + b.Y));
        }
        if (n.Y < 0) n = -n;
        return n.Y > 1e-6f ? Vector3.Normalize(n) : Vector3.UnitY;
    }

    /// <summary>How far a tyre reaches from its hub along the axle (m): the larger side of its bounds <paramref name="minX"/>..<paramref name="maxX"/>
    /// about the hub (a wheel is not centred on its hub: the cap stands out).</summary>
    public static float SideReach(float minX, float maxX) => MathF.Max(MathF.Max(maxX, -minX), 0f);

    /// <summary>Order of <c>RallyCars.All</c>: Dasher, Gingersnap, Snowplow, Comet Sled, Wind-Up, Big Stocking.</summary>
    public static readonly string[] Cars = ["car_dasher", "car_gingersnap", "car_snowplow", "car_comet_sled", "car_windup", "car_big_stocking"];

    /// <summary>Height (m above the road) of each car's cockpit rim beside the driver's hips (the highest bodywork 0.2 to 0.45 m out from the
    /// seat, within 0.3 m fore and aft), measured from the glb files (the test re-measures them).</summary>
    public static readonly float[] Rim = [0.72f, 0.68f, 0.78f, 0.73f, 0.74f, 0.79f];

    /// <summary>Avatar scale in a kart (1 = the avatar's own ~1 m height, the cars' manifest <c>avatar_scale</c>).</summary>
    public const float DriverScale = 1.0f;
    /// <summary>Shoulder height of an avatar (fraction of its height), and how far above the rim the shoulders sit (m).</summary>
    public const float ShoulderFrac = 0.45f, ShoulderClear = 0.05f;

    /// <summary>Height above the road of the avatar's origin (between its feet) in car <paramref name="car"/>.</summary>
    public static float DriverFeet(int car) => Rim[Math.Clamp(car, 0, Rim.Length - 1)] + ShoulderClear - ShoulderFrac * DriverScale;
}
