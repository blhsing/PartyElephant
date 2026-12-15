namespace PartyElephant.Core.Minigames;

/// <summary>
/// One of the six cars (KART_BROADCAST_PLAN §1.2). The 1..5 stats are the plan's table; the numbers the physics uses
/// are looked up from them (tables below), so a car is balanced by changing a stat or a table row.
/// </summary>
public sealed record RallyCar(
    string Id, string NameZh, string NameEn,
    int Speed, int Accel, int Handling, int Weight, int Drift, int OffRoad,
    float IceGrip = 1f, float JumpLift = 1f, float RallyAccScale = 1f, float RallyIceScale = 1f)
{
    // stat 1..5 → physics value
    public static readonly float[] TopSpeed = [22f, 24f, 26f, 28f, 30f];            // m/s
    public static readonly float[] Acceleration = [9.5f, 11.5f, 13.5f, 16f, 18.5f];            // m/s² near standstill
    public static readonly float[] YawRate = [1.9f, 2.1f, 2.3f, 2.5f, 2.7f];             // rad/s at full lock, low speed
    public static readonly float[] GripScale = [0.84f, 0.92f, 1f, 1.09f, 1.18f];          // × tyre grip
    public static readonly float[] Mass = [0.7f, 0.85f, 1f, 1.25f, 1.6f];
    public static readonly float[] DriftRate = [0.6f, 0.8f, 1f, 1.4f, 2.2f];              // drift charge seconds per second
    public static readonly float[] OffRoadIgnore = [0f, 0.15f, 0.3f, 0.55f, 1f];         // share of the snow penalty ignored

    // Jingle Rally's own speed and acceleration (the rally karts run about 1.8 times as fast as the arena karts of Jingle Pop, which keep the
    // tables above): same stat steps, so each class keeps its character. docs/RALLY.md "Speed".
    public static readonly float[] RallyTopSpeed = [42.5f, 44.5f, 46.5f, 48.5f, 50.5f];       // m/s
    public static readonly float[] RallyAcceleration = [27.5f, 30f, 32.5f, 35.5f, 38.5f];  // m/s² near standstill

    private static float At(float[] t, int stat) => t[Math.Clamp(stat, 1, 5) - 1];

    public float Top => At(TopSpeed, Speed);
    public float Acc => At(Acceleration, Accel);
    /// <summary>Top speed in Jingle Rally (m/s).</summary>
    public float RallyTop => At(RallyTopSpeed, Speed);
    /// <summary>Acceleration near standstill in Jingle Rally (m/s²).</summary>
    public float RallyAcc => At(RallyAcceleration, Accel) * RallyAccScale;
    /// <summary>Grip share on ice, icing and oil in Jingle Rally (the Snowplow's studded tyres grip better there than in the arena).</summary>
    public float RallyIceGrip => IceGrip * RallyIceScale;
    public float Yaw => At(YawRate, Handling);
    public float Grip => At(GripScale, Handling);
    public float Weight_ => At(Mass, Weight);
    public float DriftCharge => At(DriftRate, Drift);
    public float Ignore => At(OffRoadIgnore, OffRoad);
}

public static class RallyCars
{
    public static readonly RallyCar Dasher = new("dasher", "達舍號", "Dasher", 3, 3, 3, 3, 3, 3);
    public static readonly RallyCar Gingersnap = new("gingersnap", "薑餅快車", "Gingersnap", 3, 5, 4, 1, 3, 2, RallyAccScale: 0.95f);
    public static readonly RallyCar Snowplow = new("snowplow", "鏟雪霸王", "Snowplow", 2, 2, 2, 5, 2, 5, RallyAccScale: 1.12f, RallyIceScale: 1.3f);
    public static readonly RallyCar CometSled = new("cometsled", "彗星雪橇", "Comet Sled", 5, 2, 2, 2, 2, 1, IceGrip: 0.7f, RallyAccScale: 0.85f);
    public static readonly RallyCar WindUp = new("windup", "發條小子", "Wind-Up", 2, 4, 5, 2, 5, 2);
    public static readonly RallyCar BigStocking = new("bigstocking", "大襪怪", "Big Stocking", 3, 3, 2, 4, 3, 4, JumpLift: 1.15f);

    public static readonly IReadOnlyList<RallyCar> All = [Dasher, Gingersnap, Snowplow, CometSled, WindUp, BigStocking];

    public static RallyCar Get(string? id) => All.FirstOrDefault(c => c.Id == id) ?? Dasher;
}
