namespace PartyElephant.Core.Minigames;

/// <summary>The six kart talents shared by Jingle Pop and Jingle Rally (one per player, button D, recharged every 40 s).
/// The index into <see cref="Ids"/> is the wire number (<c>Tal</c> in the phone views, <c>v</c> of the <c>talent</c> event).
/// Each game applies them its own way (docs/POP.md "Talents", docs/RALLY.md "Talents").</summary>
public static class KartTalents
{
    public static readonly string[] Ids = ["sugarRush", "groupHug", "iceRink", "towHook", "sootCloud", "switcheroo"];
    public const int SugarRush = 0, GroupHug = 1, IceRink = 2, TowHook = 3, SootCloud = 4, Switcheroo = 5;

    /// <summary>Recharge after a use (both games).</summary>
    public const int CooldownSeconds = 40;
    public const int CooldownTicks = CooldownSeconds * SimBase.Hz;

    // the parts of the effects both games share
    public const float SugarRushSeconds = 1.6f;
    public const float HugRange = 14f, HugSeconds = 2f;
    public const float SootRange = 12f, SootSeconds = 3f;
    public const float TowSeconds = 1.1f;

    // Group Hug: the rivals within HugRange of the caster (the caster never) steer for HugSeconds toward the nearest OTHER rival of the same
    // hug, so they clump and bump into each other; a hug that caught one rival only makes it wobble. Two hugging karts of the same hug that
    // touch closing faster than HugKnockMin are shoved apart by HugShove and wobble for HugWobbleTicks (a plain bump: no steal in Pop).
    public const float HugKnockMin = 1f, HugShove = 3f;
    public const int HugWobbleTicks = 24, HugKnockCooldown = 30;

    /// <summary>Steering of a wobbling kart (a lone hug victim, or knocked by another hugger): a weave of about 0.9 s, seeded by the kart.</summary>
    public static float Wobble(int tick, int kart) => 0.75f * MathF.Sin((tick + kart * 37) * 0.22f);

    /// <summary>The steering of a hugging kart toward a point (dx, dz from the kart) with its own wish mixed in a little (both games).</summary>
    public static float HugSteer(float wish, float heading, float dx, float dz)
    {
        float err = WrapAngle(MathF.Atan2(dx, -dz) - heading);
        return Math.Clamp(wish * 0.3f + err * 0.8f, -1f, 1f);
    }

    private static float WrapAngle(float a)
    {
        a %= MathF.Tau;
        if (a > MathF.PI) a -= MathF.Tau; else if (a < -MathF.PI) a += MathF.Tau;
        return a;
    }

    /// <summary>Index of a talent id, -1 when unknown.</summary>
    public static int IndexOf(string? id) => id is null ? -1 : Array.IndexOf(Ids, id);
    public static bool IsValid(string? id) => IndexOf(id) >= 0;
    public static string IdOf(int index) => index >= 0 && index < Ids.Length ? Ids[index] : Ids[0];

    /// <summary>Status bits of a kart on the wire (PopKart.Fx, RallyKart.Fx, the phone views' Fx), shared by both games. FxTowed: held on the end of a rival's Tow Hook tether.</summary>
    public const int FxLove = 4, FxSoot = 8, FxTow = 16, FxRam = 128, FxTowed = 4096;
}

/// <summary>Kart paint: an index into the 36 player colours (12 hues x 3 tones, the slot palette of docs/DESIGN.md section 6; the TV's
/// <c>Mg.SlotColor</c>, the phone's <c>slotColors(n + 1)</c>). Picked before a kart game's practice (Session phase <c>pick</c>), unique
/// among the players of a round; the default is the player's own slot.</summary>
public static class KartPaints
{
    public const int Count = 36;
    public static bool IsValid(int paint) => paint >= 0 && paint < Count;
}
