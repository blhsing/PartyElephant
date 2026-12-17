using System.Numerics;
using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>
/// Sizzle Cube's phone view beyond the pan itself (PROTOCOL "Phone views", `sz`): what the phone's own-pan predictor needs
/// (<c>sq</c>, <c>sk</c>, <c>ph</c>: web/play/js/sizzlepredict.js) and the split-screen watch view of finished players (<c>w</c>).
/// </summary>
public class SizzlePhoneViewTests(ITestOutputHelper output)
{
    private sealed class Run
    {
        public readonly SizzleCube G = new();
        public readonly List<MinigamePlayer> P;
        private readonly Random _rng;
        private readonly Dictionary<int, int> _seq = new();
        public readonly HashSet<int> Idle = new();
        public Run(int n, int seed, bool practice = false, int bots = 0)
        {
            P = Enumerable.Range(0, n).Select(i => new MinigamePlayer(10 + i, i, "P" + i, "av" + i, i >= n - bots)).ToList();
            _rng = new Random(seed);
            G.Start(P, seed, practice);
        }
        /// <summary>One tick: bot inputs (people too, with a seq that changes on every packet as a phone's does).</summary>
        public void Step(int n = 1)
        {
            for (int k = 0; k < n && !G.IsFinished; k++)
            {
                var inputs = new Dictionary<int, PlayerInput>();
                foreach (var p in P)
                {
                    // an idle cook never flips but holds the phone as a person does (the pan wobbles a little)
                    var b = Idle.Contains(p.PlayerId) ? new PlayerInput(0, 0, Buttons.None, 0.2f * MathF.Sin(G.TickNo * 0.05f + p.PlayerId), 0, 0, 0)
                        : G.BotInput(p.PlayerId, _rng, BotSkill.Expert);
                    int s = _seq.GetValueOrDefault(p.PlayerId) + 1; _seq[p.PlayerId] = s;
                    inputs[p.PlayerId] = b with { Seq = s };
                }
                G.Tick(inputs);
            }
        }
        public SizzleView View(int id, bool full = false) => (SizzleView)G.PhoneView(id, full)!;
    }

    private static string Json(object o) => JsonSerializer.Serialize(o, o.GetType(), CoreJson.Options);

    [Fact]
    public void A_cooking_persons_view_carries_the_prediction_state_and_a_bots_does_not()
    {
        var r = new Run(3, 4, bots: 1);
        r.Step(30);
        var v = r.View(10);
        Assert.NotNull(v.Ph); Assert.NotNull(v.Ak); Assert.NotNull(v.An);
        Assert.Equal(30, v.Ak);                               // the seq applied on this tick
        Assert.Equal(1, v.An);                                // ... for one tick (every packet is new)
        Assert.InRange(v.Ph!.Length, SizzlePhysics.StateHead, SizzlePhysics.StateFull);
        Assert.Null(v.W);
        var bot = r.View(12);
        Assert.Null(bot.Ph); Assert.Null(bot.Ak);
        var j = Json(v);
        Assert.Contains("\"ak\":", j); Assert.Contains("\"an\":", j); Assert.Contains("\"ph\":[", j);
    }

    [Fact]
    public void An_counts_the_ticks_the_newest_input_ran_on()
    {
        var r = new Run(1, 2);
        var inp = new PlayerInput(0, 0, Buttons.None, 0.2f, 0, 0, 77);
        for (int t = 0; t < 10; t++) r.G.Tick(new Dictionary<int, PlayerInput> { [10] = inp });   // the same packet held for 10 ticks
        var v = r.View(10);
        Assert.Equal(77, v.Ak);
        Assert.Equal(10, v.An);
        Assert.Equal(10, r.G.TickNo);
    }

    /// <summary>The exported state continues the simulation as the original does (what the phone replays its inputs on).</summary>
    [Fact]
    public void Exported_state_continues_like_the_sim()
    {
        var a = new SizzlePhysics();
        a.Reset();
        float maxErr = 0;
        for (int t = 0; t < 900; t++)
        {
            float tx = MathF.Sin(t * 0.03f) * 0.5f, ty = MathF.Cos(t * 0.02f) * 0.3f;
            a.SetTilt(tx, ty);
            if (t % 75 == 20) a.Toss(1.6f + (t % 3) * 0.2f, tx, ty);
            a.Step(1 / 60f);
            if (a.Lost) { a.Reset(); continue; }
            if (t % 25 != 0) continue;
            var b = new SizzlePhysics();
            b.ImportState(a.ExportState());
            var c = a.Clone();
            for (int k = 1; k <= 20; k++)
            {
                float x = MathF.Sin((t + k) * 0.03f) * 0.5f, y = MathF.Cos((t + k) * 0.02f) * 0.3f;
                b.SetTilt(x, y); c.SetTilt(x, y);
                b.Step(1 / 60f); c.Step(1 / 60f);
            }
            maxErr = MathF.Max(maxErr, Vector3.Distance(b.X, c.X));
        }
        output.WriteLine($"max miss after 20 ticks from the exported state: {maxErr * 300:F2} mm");
        Assert.True(maxErr < 0.03f, $"{maxErr}");
    }

    /// <summary>Numbered flicks (input `b`): repeated in every packet they count once; one that comes while the toss runs waits for it.</summary>
    [Fact]
    public void A_numbered_flick_counts_once_and_waits_for_a_running_toss()
    {
        var r = new Run(1, 3);
        int seq = 0, tosses = 0;
        void Tick(float f, uint serial)
        {
            r.G.Tick(new Dictionary<int, PlayerInput> { [10] = new PlayerInput(0, 0, (Buttons)serial, 0.05f, 0, f, ++seq) });
            tosses += (r.View(10).Ev ?? []).Count(e => e.T == r.G.TickNo && e.K is "flip" or "hop");
        }
        for (int t = 0; t < 60; t++) Tick(0, 0);
        for (int t = 0; t < 12; t++) Tick(1.9f, 1);           // flick 1 rides 12 packets: one toss
        Assert.Equal(1, tosses);
        Tick(1.9f, 2);                                         // flick 2 while the toss still runs: held
        Assert.Equal(1, tosses);
        Assert.NotNull(r.View(10).Hf);
        for (int t = 0; t < 40; t++) Tick(1.9f, 2);            // ... and tossed once the first toss is over
        Assert.Equal(2, tosses);
        Assert.Null(r.View(10).Hf);
        Assert.Equal(2, r.View(10).Ph![12] >> 16);             // the number seen, for the phone's replay
        for (int t = 0; t < 60; t++) Tick(0, 0);
        Tick(1.9f, 0); Tick(1.9f, 0);                          // unnumbered (an old phone, bots): each new packet may toss
        Assert.Equal(3, tosses);
    }

    [Fact]
    public void Exported_state_round_trips()
    {
        var a = new SizzlePhysics();
        a.Reset();
        a.SetTilt(0.3f, -0.2f);
        for (int t = 0; t < 30; t++) a.Step(1 / 60f);
        a.Toss(2f, 0.3f, -0.2f);
        for (int t = 0; t < 4; t++) a.Step(1 / 60f);
        var s = a.ExportState(1234);
        Assert.Equal(SizzlePhysics.StateFull, s.Length);   // tossing: the moving block is there
        var b = new SizzlePhysics();
        Assert.Equal(1234, b.ImportState(s));
        Assert.Equal(s, b.ExportState(1234));
        Assert.True(Vector3.Distance(a.PanPos, b.PanPos) < 1e-3f);
        // a resting cube on a level pan: only the head
        var r = new SizzlePhysics(); r.Reset();
        for (int t = 0; t < 120; t++) r.Step(1 / 60f);
        Assert.Equal(SizzlePhysics.StateHead, r.ExportState().Length);
    }

    [Fact]
    public void A_finished_player_watches_the_cooks_still_at_it_at_ten_per_second()
    {
        var r = new Run(12, 6);
        // half the field never flips (still cooking at the end); the rest finish
        foreach (var p in r.P.Skip(4)) r.Idle.Add(p.PlayerId);
        SizzleView? v = null;
        int done = -1;
        for (int t = 0; t < 60 * 60 && done < 0; t++)
        {
            r.Step();
            foreach (var p in r.P.Take(4)) if ((v = r.View(p.PlayerId)).W is not null) { done = p.PlayerId; break; }
        }
        Assert.True(done >= 0, "nobody finished");
        Assert.Equal(4, v!.S);
        Assert.NotNull(v.Fp);
        Assert.Null(v.Ph);                                    // no prediction once done
        Assert.InRange(v.W!.Length, 2, SizzleCube.WatchMax);
        Assert.Equal(SizzleCube.WatchMax, v.W.Length);        // 8+ still cooking: the cap
        Assert.True(v.Wn >= 8);
        Assert.All(v.W, e => Assert.Equal(24, e.Length));
        Assert.DoesNotContain(v.W, e => e[0] == done);
        Assert.Equal(SizzleCube.WatchLeaders, v.W.Count(e => e[5] == 1));
        // the view changes only on watch ticks (and when events come or go): about 10 a second
        var bodies = new List<string>();
        for (int t = 0; t < 120; t++) { r.Step(); var w = r.View(done); bodies.Add(Json(w with { Ev = null })); }
        int changes = bodies.Zip(bodies.Skip(1)).Count(x => x.First != x.Second);
        output.WriteLine($"view changed {changes} times in 2 s");
        Assert.InRange(changes, 15, 21);
        // the watched set is sticky: over 2 s at most one non-leader cell turns over (plus finishers)
        var sets = bodies.Select(b => JsonDocument.Parse(b).RootElement.GetProperty("w").EnumerateArray().Select(e => e[0].GetInt32()).ToHashSet()).ToList();
        int turnover = sets.Zip(sets.Skip(1)).Sum(x => x.Second.Except(x.First).Count());
        Assert.InRange(turnover, 0, 2);
    }

    [Fact]
    public void Watched_cells_rotate_when_more_cook_than_fit()
    {
        var r = new Run(14, 8);
        foreach (var p in r.P.Skip(1)) r.Idle.Add(p.PlayerId);   // one finisher, 13 cooks that never finish
        int t = 0;
        while (r.View(10).W is null && t++ < 60 * 90) r.Step();
        Assert.NotNull(r.View(10).W);
        var seen = new HashSet<int>();
        for (int k = 0; k < 60 * 40; k++) { r.Step(); foreach (var e in r.View(10).W ?? []) seen.Add(e[0]); }
        output.WriteLine($"{seen.Count} of 13 cooks shown in 40 s");
        Assert.True(seen.Count >= 9, $"only {seen.Count} cooks ever shown");
    }

    [Fact]
    public void Practice_never_switches_to_the_watch_view()
    {
        var r = new Run(4, 3, practice: true);
        for (int t = 0; t < 60 * 40; t++) { r.Step(); foreach (var p in r.P) Assert.Null(r.View(p.PlayerId).W); }
    }

    /// <summary>
    /// Bytes per second per phone at 36 players: a cooking phone's own pan (~30/s on the direct channel) and a finished phone's watch
    /// view (~10/s, it only changes that often), and the whole hotspot at the end of a round. Printed for docs/PROTOCOL.md.
    /// </summary>
    [Fact]
    public void Bandwidth_with_36_phones()
    {
        var r = new Run(36, 9);
        foreach (var p in r.P.Skip(12)) r.Idle.Add(p.PlayerId);     // 12 finish, 24 keep cooking
        long cookBytes = 0, cookN = 0, cookMax = 0, watchBytes = 0, watchN = 0, watchMax = 0, watchTicks = 0;
        string? lastWatch = null;
        for (int t = 0; t < 60 * 120; t++)
        {
            r.Step();
            var w = r.View(10);
            if (w.W is not null)
            {
                watchTicks++;
                var body = Json(w);                                  // the hosts resend only a changed view (or every 0.5 s)
                if (body != lastWatch) { watchBytes += body.Length + 16; watchN++; watchMax = Math.Max(watchMax, body.Length + 16); lastWatch = body; }
            }
            if (t % 2 != 0) continue;                                // a cooking phone on the direct channel: a view every 33 ms
            foreach (var p in r.P.Skip(12).Take(6))
            {
                int len = Json(r.View(p.PlayerId)).Length + 16;     // + {"t":"sz","k":…,
                cookBytes += len; cookN++; cookMax = Math.Max(cookMax, len);
            }
        }
        Assert.True(watchTicks > 600, "player 10 never finished");
        double cookPerS = cookBytes / (double)cookN * 30, watchPerS = watchBytes / (watchTicks / 60.0), watchHz = watchN / (watchTicks / 60.0);
        output.WriteLine($"cooking phone: {cookBytes / cookN} B per view (max {cookMax}), {cookPerS / 1024:F1} KB/s at 30/s");
        output.WriteLine($"finished phone: {watchBytes / watchN} B per view (max {watchMax}), {watchHz:F1} views/s, {watchPerS / 1024:F1} KB/s");
        output.WriteLine($"36 phones, 30 finished + 6 cooking: {(30 * watchPerS + 6 * cookPerS) / 1024:F0} KB/s; 36 cooking: {36 * cookPerS / 1024:F0} KB/s");
        Assert.InRange(watchHz, 5, 11);                                // at most every WatchTicks (plus an event now and then)
        Assert.True(watchPerS < 12 * 1024, $"watch view {watchPerS:F0} B/s");
        Assert.True(cookMax < 600, $"own view {cookMax} B");
    }
}
