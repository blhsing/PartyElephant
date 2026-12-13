using System;

namespace PartyElephant.Game.Pop;

/// <summary>What the closing-zone and Shake read-outs show.</summary>
public readonly record struct PopZoneState(float Warning, float OpenRadius, float NextRadius, float SecondsToNext, bool Closing, bool ShakeOn, float ShakeLeft, bool Closed);

public static class PopZoneLogic
{
    public const float WarnSeconds = 8f;

    /// <summary>From the frame fields: <paramref name="zr"/> open radius now, <paramref name="zn"/> radius of the next stage (0 none), <paramref name="zt"/> seconds until it closes (-1 none), <paramref name="sk"/> Shake seconds left.
    /// Warning 0..1 rises over the last <paramref name="warn"/> seconds before a closing.</summary>
    public static PopZoneState Compute(float zr, float zn, float zt, float sk, float arenaRadius, float warn = WarnSeconds)
    {
        bool planned = zn > 0 && zt >= 0;
        float w = planned && zt < warn ? Math.Clamp(1f - zt / warn, 0f, 1f) : 0f;
        bool closed = zr < arenaRadius - 0.5f;
        return new PopZoneState(w, zr, planned ? zn : 0, planned ? zt : -1, planned && zt < warn, sk > 0, Math.Max(0, sk), closed);
    }

    /// <summary>True when the open radius is the smallest the arena will get (no further stage planned and a ring is closed).</summary>
    public static bool IsLastStage(in PopZoneState z) => z.Closed && z.NextRadius <= 0;

    /// <summary>mm:ss of the match clock.</summary>
    public static string Clock(float seconds)
    {
        int s = Math.Max(0, (int)Math.Ceiling(seconds));
        return $"{s / 60}:{s % 60:00}";
    }
}
