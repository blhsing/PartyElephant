namespace PartyElephant.Core.Minigames;

/// <summary>
/// Speed-up and slow-down strips, shared by Jingle Rally (road elements <c>boostStrip</c> / <c>slowStrip</c>) and Jingle Pop (arena elements of the
/// same names). A strip is a patch of floor with a speed multiplier on the kart's top speed: a boost strip lifts the cap to <c>mult</c> times
/// the top speed (1.15..1.45) and pushes the kart up to it quickly for as long as it is on the strip plus a short afterglow; a slow strip
/// (syrup, slush, sticky tape) lowers the cap to <c>mult</c> (0.45..0.85) and bleeds the speed off. Strips only act on a kart that is on the
/// ground, deterministically (no random numbers), and may be direction aware (<c>dir</c> +1 = along the strip's own direction, -1 = against it,
/// 0 = both). Code and rules live here so the two sims agree; wire codes for the phone and the TV are in docs/PROTOCOL.md.
/// </summary>
public static class SpeedStrips
{
    public const string BoostKindName = "boostStrip", SlowKindName = "slowStrip";
    public const float BoostMultMin = 1.15f, BoostMultMax = 1.45f, DefaultBoostMult = 1.3f;
    public const float SlowMultMin = 0.45f, SlowMultMax = 0.85f, DefaultSlowMult = 0.65f;
    /// <summary>Afterglow in ticks (60 Hz): a boost strip keeps its effect 0.5 s after the kart leaves it, a slow strip 0.3 s.</summary>
    public const int BoostGlowTicks = 30, SlowGlowTicks = 18;
    /// <summary>Extra acceleration (m/s^2, at multiplier 1.3; scaled by (mult-1)/0.3) that pushes the kart toward the raised cap, whether or not the throttle is held.</summary>
    public const float BoostAccel = 26f;
    /// <summary>Rate (1/s) at which speed above a lowered cap bleeds off on a slow strip (the normal over-cap decay is 2.4).</summary>
    public const float SlowDecay = 5.5f;
    /// <summary>Wire codes (phone own-kart field <c>St</c>, event value of <c>strip</c>): 0 none, 1 boost strip, 2 slow strip.</summary>
    public const int CodeNone = 0, CodeBoost = 1, CodeSlow = 2;
    /// <summary>A strip event is emitted at most this often per kart (ticks).</summary>
    public const int EventCooldownTicks = 60;

    public static bool IsStripKind(string? kind) => kind is BoostKindName or SlowKindName;
    public static bool IsBoostKind(string? kind) => kind == BoostKindName;
    public static float DefaultMult(string kind) => kind == BoostKindName ? DefaultBoostMult : DefaultSlowMult;

    /// <summary>True when a multiplier is in the allowed band of its kind.</summary>
    public static bool MultInRange(string kind, float mult) =>
        kind == BoostKindName ? mult >= BoostMultMin && mult <= BoostMultMax : mult >= SlowMultMin && mult <= SlowMultMax;

    /// <summary>Direction test: <paramref name="dir"/> 0 = always; +1 = the kart's velocity (vx, vz) points along (dx, dz); -1 = against it. A kart that is
    /// (nearly) at rest counts as matching, so a standing start on a strip works.</summary>
    public static bool DirectionMatches(float dir, float vx, float vz, float dx, float dz)
    {
        if (dir == 0f) return true;
        float v2 = vx * vx + vz * vz;
        if (v2 < 1f) return true;
        float dot = vx * dx + vz * dz;
        return dir > 0f ? dot >= 0f : dot <= 0f;
    }

    /// <summary>The effect a kart carries: the current multiplier and the ticks it still lasts (afterglow included).</summary>
    public struct Effect
    {
        public float Mult;
        public int Ticks;
        public int EventCd;

        /// <summary>The cap multiplier now (1 = no strip).</summary>
        public readonly float Cap => Ticks > 0 ? Mult : 1f;
        public readonly bool Boosting => Ticks > 0 && Mult > 1f;
        public readonly bool Slowing => Ticks > 0 && Mult < 1f;
        public readonly int Code => Ticks <= 0 ? CodeNone : Mult > 1f ? CodeBoost : CodeSlow;

        /// <summary>The kart is on a strip this tick. A slow strip wins over a boost strip; between two of a kind the stronger wins.</summary>
        /// <param name="speedScale">How much faster this game's karts run than the karts the afterglow was tuned for (Jingle Rally:
        /// <see cref="JingleRally.SpeedScale"/>): the afterglow is that much shorter in ticks, so it lasts the same stretch of road.</param>
        /// <returns>True when this is a new effect (nothing was active, or the kind changed): the sim emits the <c>strip</c> event and the haptic.</returns>
        public bool Touch(float mult, float speedScale = 1f)
        {
            int glow = (int)((mult > 1f ? BoostGlowTicks : SlowGlowTicks) / speedScale);
            bool fresh = Ticks <= 0 || (Mult > 1f) != (mult > 1f);
            if (Ticks > 0 && Mult < 1f && mult > 1f && Ticks > 0) { return false; }       // slow beats boost while it lasts
            if (fresh || (mult > 1f ? mult > Mult : mult < Mult)) Mult = mult;
            Ticks = glow + 1;                       // +1: Tick() runs once before the next read
            return fresh && EventCd <= 0;
        }

        /// <summary>Once per tick, before the strips are tested.</summary>
        public void Tick()
        {
            if (Ticks > 0) { Ticks--; if (Ticks == 0) Mult = 1f; }
            if (EventCd > 0) EventCd--;
        }

        public void MarkEvent() => EventCd = EventCooldownTicks;
        public void Clear() { Mult = 1f; Ticks = 0; }
    }

    /// <summary>One step of a kart's forward speed under a strip: returns the new forward speed. Boost: accelerate toward the raised cap (acceleration
    /// scales with the strength); slow: bleed the speed above the lowered cap off. <paramref name="top"/> is the kart's cap before the strip (already
    /// including surface and boost multipliers).</summary>
    public static float StepSpeed(in Effect e, float vf, float top, float dt)
    {
        if (e.Ticks <= 0 || vf <= 0f) return vf;
        float cap = top * e.Mult;
        if (e.Mult > 1f)
        {
            if (vf < cap) vf = MathF.Min(cap, vf + BoostAccel * ((e.Mult - 1f) / 0.3f) * (1f - 0.35f * Math.Clamp(vf / cap, 0f, 1f)) * dt);
        }
        else if (vf > cap) vf -= (vf - cap) * MathF.Min(1f, SlowDecay * dt);
        return vf;
    }
}
