using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Tests;

/// <summary>Overlap of the karts' real footprints (the rounded boxes of KartShapes) in a running Jingle Rally, measured after each tick from the
/// public read-out only (so the same code measures any version of the sim). Pairs that may touch: both racing, neither a ghost, heights within 1.5 m.</summary>
public static class KartPackMeasure
{
    public sealed class Stats
    {
        public float Max; public double Sum; public int N, Ticks, OverCm2; public readonly List<float> All = new();
        public float Mean => N == 0 ? 0f : (float)(Sum / N);
        public float P99 { get { if (All.Count == 0) return 0f; var a = All.OrderBy(x => x).ToArray(); return a[(int)(a.Length * 0.99)]; } }
        public override string ToString() => $"max {Max * 100:F1} cm, mean {Mean * 100:F2} cm, p99 {P99 * 100:F1} cm over {N} touching pairs in {Ticks} ticks ({OverCm2} pairs over 2 cm)";
    }

    public static int ShapeIndex(string carId) { for (int i = 0; i < RallyCars.All.Count; i++) if (RallyCars.All[i].Id == carId) return i; return 0; }

    public static void Measure(JingleRally g, IReadOnlyList<MinigamePlayer> players, Stats s)
    {
        var ks = players.Select(p => g.GetKart(p.PlayerId)).ToArray();
        s.Ticks++;
        for (int a = 0; a < ks.Length; a++)
            for (int b = a + 1; b < ks.Length; b++)
            {
                var ka = ks[a]; var kb = ks[b];
                if (ka.Ghost || kb.Ghost || ka.State is "falling" or "carried" or "gone" or "finished" || kb.State is "falling" or "carried" or "gone" or "finished") continue;
                if (MathF.Abs(ka.Y - kb.Y) > 1.5f) continue;
                var ba = KartContact.Body.Kart(KartShapes.For(ShapeIndex(ka.Car)), 1f, ka.X, ka.Z, ka.Heading, 0, 0, 0);
                var bb = KartContact.Body.Kart(KartShapes.For(ShapeIndex(kb.Car)), 1f, kb.X, kb.Z, kb.Heading, 0, 0, 0);
                if (!KartContact.Manifold(ba, bb, out _, out _, out float depth, out _, out _)) continue;
                s.N++; s.Sum += depth; s.All.Add(depth); if (depth > s.Max) s.Max = depth; if (depth > 0.02f) s.OverCm2++;
            }
    }

    /// <summary>36 bots from the grid with no start ghost (the whole pack collides at once), then the race. Returns (grid start first 6 s, whole race).</summary>
    public static (Stats Start, Stats Race, double FirstLap) Run(int n, int seed, int seconds, BotSkill skill = BotSkill.Normal, RallyTrack? track = null)
    {
        var players = MinigameSimTests.MakePlayers(n);
        var g = new JingleRally { Options = new RallyOptions { Laps = 2, GhostSeconds = 0f, Track = track, FinishCountdownSeconds = 60f, LastKartSeconds = 60f, Items = false } };     // kart packing (no item spins)
        g.Start(players, seed, false);
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
        var inputs = new Dictionary<int, PlayerInput>();
        var start = new Stats(); var race = new Stats();
        double firstLap = 0;
        for (int t = 0; t < seconds * 60 && !g.IsFinished; t++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], skill);
            g.Tick(inputs);
            Measure(g, players, t < 360 ? start : race);
            if (firstLap == 0 && players.Any(p => g.GetKart(p.PlayerId).LapsDone >= 1)) firstLap = (t + 1) / 60.0;
        }
        return (start, race, firstLap);
    }
}
