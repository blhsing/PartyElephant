using PartyElephant.Game.Minigames;

namespace PartyElephant.Tests;

/// <summary>The TV view clock under uneven frame arrival: karts must move smoothly forward, never back and forth.</summary>
public class GameMgClockTests
{
    /// <summary>Drives a kart at a constant 20 m/s; the sim sends a frame every 2 ticks (30 Hz) that arrives after a
    /// base latency plus random jitter (and an occasional stall that delivers a burst); the TV draws at 60 fps.
    /// Returns the drawn positions.</summary>
    private static List<double> Run(int seed, double jitterS, double stallEvery, bool buffered)
    {
        var rng = new Random(seed);
        double now = 0;
        var clock = new MgClock(() => now) { Buffered = buffered };
        var track = new MgTrack<double>();
        var arrivals = new List<(double at, int tick)>();
        double stallUntil = 0;
        for (int tick = 0; tick < 60 * 20; tick += 2)
        {
            double sent = tick / 60.0, at = sent + 0.03 + rng.NextDouble() * jitterS;
            if (stallEvery > 0 && rng.NextDouble() < 1.0 / stallEvery) stallUntil = sent + 0.15;
            if (at < stallUntil) at = stallUntil;
            arrivals.Add((at, tick));
        }
        arrivals.Sort((a, b) => a.at.CompareTo(b.at));   // stalls deliver bursts; a burst keeps tick order
        var drawn = new List<double>();
        int next = 0;
        for (now = 0; now < 20; now += 1 / 60.0)
        {
            while (next < arrivals.Count && arrivals[next].at <= now)
            {
                var (_, tick) = arrivals[next++];
                if (clock.OnFrame(tick, now)) track.Push(tick, tick / 60.0 * 20.0);
            }
            if (track.Count == 0 || now < 2) continue;      // the first seconds settle the clock
            track.Sample(clock.RenderTickAt(now), out var a, out var b, out float alpha);
            drawn.Add(a + (b - a) * alpha);
        }
        return drawn;
    }

    [Theory]
    [InlineData(1, 0.010, 0.0)]
    [InlineData(2, 0.060, 0.0)]
    [InlineData(3, 0.060, 40.0)]
    [InlineData(4, 0.100, 20.0)]
    public void A_kart_moves_forward_smoothly_whatever_the_frame_timing(int seed, double jitter, double stallEvery)
    {
        var p = Run(seed, jitter, stallEvery, buffered: true);
        Assert.True(p.Count > 900);
        int backwards = 0, rough = 0;
        double nominal = 20.0 / 60.0;                    // metres per drawn frame
        for (int i = 1; i < p.Count; i++)
        {
            double d = p[i] - p[i - 1];
            if (d < -1e-6) backwards++;
            if (Math.Abs(d - nominal) > nominal * 0.5) rough++;
        }
        Assert.Equal(0, backwards);
        // a frame step more than 50% off the true speed is a visible hitch; allow a few around long stalls
        Assert.True(rough <= p.Count / 100 + (stallEvery > 0 ? 25 : 2), $"{rough} rough steps of {p.Count}");
    }
}
