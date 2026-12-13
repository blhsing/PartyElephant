namespace PartyElephant.Game.Minigames;

/// <summary>3D render layers of the Jingle Pop TV scene (same scheme as Rally's highlight layer, docs/BROADCAST_HIGHLIGHTS.md):
/// the arena, its moving props and the snowfall are on <see cref="World"/>; live karts, avatars, balloons, projectiles, shadows and effects on
/// <see cref="Live"/>; replay copies of karts and their effects on <see cref="Replay"/>. The main camera culls World+Live (or World+Replay during a
/// replay), the inset camera always World+Live.</summary>
public static class PopLayers
{
    public const uint World = 1, Live = 2, Replay = 4;
}

/// <summary>The pose of one kart for drawing, made by the view from an interpolated frame (live) or a replay sample. A rig applies it.
/// State follows PopFrame (0 drive, 1 drift, 2 air, 3 falling, 4 carried back, 5 knocked out, 6 gone, 7 gremlin, 8 gremlin out, 9 gremlin wound).</summary>
public struct PopKartPose
{
    public int Id, State, Balloons, Car, Tier, Orbit;
    /// <summary>Status bits from PopKart.Fx: 1 magnet, 2 inflating a spare balloon, 4 love (group hug), 8 soot, 16 towing.</summary>
    public int Fx;
    public Godot.Vector3 Pos, Vel;
    public float Yaw, Pitch, Roll, Speed;
    public bool Invuln, Ghost, Boost, Ram, Shield, Mirror, Holly;
}
