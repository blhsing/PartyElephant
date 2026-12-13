using System;

// Plain logic of the music intensity switch (Jingle Pop / Jingle Rally "final" variants, Glide tiers): no Godot types here,
// the unit tests compile this file too. AudioService owns the two players and applies what this returns.
namespace PartyElephant.Game.AudioLogic;

/// <summary>Where to start the next variant of a piece so the music carries on at the same musical position.</summary>
public static class MusicVariants
{
    /// <summary>
    /// A variant of a piece is the same take played faster (<c>speed</c> 1.0, 1.1, ...): its file is shorter by that factor and
    /// its loop offset is scaled the same way, so the musical position is <c>position * speed</c> in both. The result is wrapped
    /// into the loop of the target when it runs past the end (loops jump back to <paramref name="loopOffset"/>).
    /// </summary>
    public static double MapPosition(double position, double fromSpeed, double toSpeed, double toLength, double loopOffset, bool loops)
    {
        if (fromSpeed <= 0) fromSpeed = 1;
        if (toSpeed <= 0) toSpeed = 1;
        double p = Math.Max(0, position) * fromSpeed / toSpeed;
        if (toLength <= 0) return 0;
        if (p < toLength) return p;
        if (!loops) return Math.Max(0, toLength - 0.05);
        double span = toLength - loopOffset;
        if (span <= 0.01) return 0;
        return loopOffset + (p - loopOffset) % span;
    }

    /// <summary>The id of the "final" variant of a track ("rally" -> "rally_final"); the id itself when it already is one.</summary>
    public static string FinalOf(string id) => id.EndsWith("_final", StringComparison.Ordinal) ? id : id + "_final";

    /// <summary>The id the "final" variant belongs to ("pop_final" -> "pop").</summary>
    public static string BaseOf(string id) => id.EndsWith("_final", StringComparison.Ordinal) ? id[..^6] : id;
}

/// <summary>
/// An equal-power cross-fade of two players over <see cref="Seconds"/>: the outgoing one falls from its own level to silence,
/// the incoming one rises from silence to its own level, with sin/cos gains so the summed power stays constant (no dip in the
/// middle that a straight dB ramp has).
/// </summary>
public sealed class MusicCrossfade
{
    public const float SilenceDb = -80f;
    public double Seconds { get; }
    public double Elapsed { get; private set; }
    private readonly float _outBaseDb, _inBaseDb;

    public MusicCrossfade(double seconds, float outBaseDb, float inBaseDb)
    {
        Seconds = Math.Max(0.0, seconds);
        _outBaseDb = outBaseDb;
        _inBaseDb = inBaseDb;
    }

    public bool Done => Elapsed >= Seconds;
    public double Progress => Seconds <= 0 ? 1 : Math.Clamp(Elapsed / Seconds, 0, 1);

    public void Advance(double dt) => Elapsed = Math.Min(Seconds, Elapsed + Math.Max(0, dt));

    /// <summary>Linear gains (0..1) at the current progress: outgoing, incoming.</summary>
    public (double Out, double In) Gains()
    {
        double a = Progress * Math.PI / 2;
        return (Math.Cos(a), Math.Sin(a));
    }

    /// <summary>Volume of the outgoing player in dB now.</summary>
    public float OutDb => Done ? SilenceDb : ToDb(Gains().Out, _outBaseDb);
    /// <summary>Volume of the incoming player in dB now.</summary>
    public float InDb => Done ? _inBaseDb : ToDb(Gains().In, _inBaseDb);

    private static float ToDb(double gain, float baseDb) => gain <= 1e-4 ? SilenceDb : Math.Max(SilenceDb, baseDb + (float)(20 * Math.Log10(gain)));
}
