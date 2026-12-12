using System.Reflection;

namespace PartyElephant.Core.Minigames;

/// <summary>The hand-authored Toyland Circuit (<c>Data/toyland_circuit.json</c>, embedded in the assembly). Documented in
/// <c>docs/TOYLAND_CIRCUIT.md</c>; the grey-box generator <see cref="ToylandCircuit"/> stays for tests.</summary>
public static class ToylandCircuitData
{
    public const string ResourceName = "PartyElephant.Core.Rally.toyland_circuit.json";

    public static string Json()
    {
        using var s = typeof(ToylandCircuitData).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("embedded track toyland_circuit.json is missing");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    /// <summary>Loads and validates the track (throws <see cref="RallyTrackException"/> when it is invalid).</summary>
    public static RallyTrack Load() => RallyTrackLoader.Load(Json());
}
