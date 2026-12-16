using System.Text.Json;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Santa's flyover in Jingle Rally and Jingle Pop: schedule, determinism, gift count, landing spots, pickup and expiry.</summary>
public class MinigameSantaTests
{
    private readonly ITestOutputHelper _out;
    public MinigameSantaTests(ITestOutputHelper output) => _out = output;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ---------------- helpers ----------------

    private static void RunBots(IMinigame g, List<MinigamePlayer> players, int seed, int ticks, Action<int>? each = null)
    {
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
        var inputs = new Dictionary<int, PlayerInput>();
        for (int t = 0; t < ticks && !g.IsFinished; t++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Expert);
            g.Tick(inputs);
            each?.Invoke(t + 1);
        }
    }

    private static IEnumerable<FrameEvent> NewEvents(FrameEvent[] ev, HashSet<(int, string, int, float?)> seen) => ev.Where(e => seen.Add((e.T, e.K, e.P, e.V)));

    private static List<float[]> Gifts(SantaWire? w)
    {
        var list = new List<float[]>();
        if (w is null) return list;
        for (int o = 0; o + SantaSky.GiftWords <= w.G.Length; o += SantaSky.GiftWords) list.Add(w.G[o..(o + SantaSky.GiftWords)]);
        return list;
    }

    // ---------------- path ----------------

    [Fact]
    public void Path_is_flown_at_constant_speed()
    {
        float[] p = [0, 10, 0, 30, 10, 0, 30, 10, 10];   // 30 m then 10 m
        Assert.Equal(40f, SantaPath.Length(p), 3);
        var a = SantaPath.At(p, 0.5f);
        Assert.Equal(20f, a.X, 3); Assert.Equal(0f, a.Z, 3);
        var b = SantaPath.At(p, 0.875f);
        Assert.Equal(30f, b.X, 3); Assert.Equal(5f, b.Z, 3);
        Assert.Equal((30f, 10f, 10f), SantaPath.At(p, 1.5f));
    }

    /// <summary>Largest change of heading (degrees) between two points <paramref name="step"/> m apart along the flown curve.</summary>
    private static float MaxTurn(SantaCurve c, float step)
    {
        float worst = 0;
        for (float s = 0; s + step <= c.Length; s += 0.5f)
        {
            float a = c.Heading(s, 2.5f).Yaw, b = c.Heading(s + step, 2.5f).Yaw;   // the tangent as the team is posed (chord over 5 m)
            float d = MathF.Abs(MathF.IEEERemainder(b - a, MathF.Tau)) * 180f / MathF.PI;
            worst = MathF.Max(worst, d);
        }
        return worst;
    }

    [Fact]
    public void Flown_curve_rounds_the_corners_off_and_runs_on_past_the_ends()
    {
        float[] p = [0, 10, 0, 30, 10, 0, 30, 10, 30];   // a right-angle corner
        var c = new SantaCurve(p);
        Assert.Equal((0f, 10f, 0f), c.At(0));
        var end = c.At(c.Length);
        Assert.Equal(30f, end.X, 3); Assert.Equal(30f, end.Z, 3);
        var past = c.At(c.Length + 5f);                  // straight on along the last segment (+Z)
        Assert.Equal(30f, past.X, 2); Assert.Equal(35f, past.Z, 2);
        var before = c.At(-4f);
        Assert.Equal(-4f, before.X, 2);
        Assert.True(c.Length < 60f && c.Length > 50f, $"length {c.Length}");
        // the 90 degree corner is spread out: the posed heading turns less than 20 degrees within any metre
        Assert.True(MaxTurn(c, 1f) < 20f, $"turn {MaxTurn(c, 1f)}");
        Assert.Equal(MathF.PI / 2f, c.Heading(1f).Yaw, 3);   // heading 0 = -Z, clockwise: +X is a quarter turn
    }

    [Theory]
    [InlineData(RallyTracks.DefaultId)]
    [InlineData(RallyTracks.ToylandId)]
    public void Rally_santa_path_has_no_sharp_turns(string track)
    {
        var players = MinigameSimTests.MakePlayers(4);
        float worst = 0;
        for (int step = 0; step < 16; step++)
        {
            var g = new JingleRally { Options = new RallyOptions { TrackId = track, SantaAt = [0.05f] } };
            g.Start(players, 11, true);
            float rel = g.Model.Length * step / 16f;
            foreach (var p in players) g.DebugPlace(p.PlayerId, rel, 0f, 0f);
            var idle = players.ToDictionary(p => p.PlayerId, _ => PlayerInput.Idle);
            for (int t = 0; t < 4; t++) g.Tick(idle);
            Assert.NotNull(g.Santa.Path);
            var c = new SantaCurve(g.Santa.Path!);
            worst = MathF.Max(worst, MaxTurn(c, 5f));
            float speed = c.Length / ((g.Santa.T1 - g.Santa.T0) / (float)SimBase.Hz);
            Assert.InRange(speed, JingleRally.SantaSpeed - 1f, JingleRally.SantaSpeed + 1f);
        }
        _out.WriteLine($"{track}: worst turn {worst:0.0} degrees per 5 m");
        // a 5 m stretch turns less than 18 degrees: a radius of 16 m or more (the team is about 25 m long; measured about 13)
        Assert.True(worst < 18f, $"{track}: {worst:0.0} degrees in 5 m");
    }

    // ---------------- Rally ----------------

    [Fact]
    public void Rally_has_no_santa_in_practice()
    {
        var g = new JingleRally();
        g.Start(MinigameSimTests.MakePlayers(4), 7, true);
        Assert.Empty(g.SantaSchedule);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(17)]
    public void Rally_schedules_two_or_three_passes_after_15_seconds(int seed)
    {
        var g = new JingleRally { Options = new RallyOptions { Laps = 3 } };
        g.Start(MinigameSimTests.MakePlayers(6), seed, false);
        var s = g.SantaSchedule;
        Assert.InRange(s.Count, 2, 3);
        Assert.True(s[0] >= 15 * SimBase.Hz, $"first pass at {s[0]}");
        for (int j = 1; j < s.Count; j++) Assert.True(s[j] > s[j - 1] + 15 * SimBase.Hz, $"passes {s[j - 1]} {s[j]}");
    }

    [Fact]
    public void Rally_race_flies_santa_and_drops_gifts_on_the_road_deterministically()
    {
        string Run(out int passes, out int drops, out List<string> problems)
        {
            var players = MinigameSimTests.MakePlayers(8);
            var g = new JingleRally { Options = new RallyOptions { Laps = 3 } };
            g.Start(players, 5, false);
            var seen = new HashSet<(int, string, int, float?)>();
            var sb = new System.Text.StringBuilder();
            int p = 0, d = 0;
            var prob = new List<string>();
            var m = g.Model;
            RunBots(g, players, 5, 60 * 300, t =>
            {
                var f = (RallyFrame)g.Snapshot();
                foreach (var e in NewEvents(f.Ev, seen))
                {
                    if (e.K == "santaStart") { p++; sb.Append($"S{e.T}:{e.V};"); Assert.True(e.T >= 15 * SimBase.Hz); }
                    if (e.K == "giftDrop") d++;
                    if (e.K is "santaGift" or "santaEnd") sb.Append($"{e.K}{e.T}:{e.P}:{e.V};");
                }
                if (f.Sa is { } w && t % 30 == 0)
                {
                    sb.Append(JsonSerializer.Serialize(w, Json));
                    foreach (var gi in Gifts(w))
                    {
                        var tp = m.Project(gi[1], gi[3], -1, gi[2]);
                        if (!m.HasGround(tp) || MathF.Abs(tp.D) > tp.Half || MathF.Abs(m.GroundHeight(tp) - gi[2]) > 0.3f || m.CeilingAt(tp) > 0)
                            prob.Add($"gift {gi[0]} at {gi[1]},{gi[3]}: d {tp.D:0.0} half {tp.Half:0.0} y {gi[2]} ground {m.GroundHeight(tp):0.00}");
                    }
                }
            });
            passes = p; drops = d; problems = prob;
            return sb.ToString();
        }
        var a = Run(out int passes, out int drops, out var problems);
        var b = Run(out _, out _, out _);
        _out.WriteLine($"passes {passes}, drops {drops}");
        Assert.Equal(a, b);
        Assert.InRange(passes, 1, 3);
        Assert.True(drops >= passes * 4, $"only {drops} gifts in {passes} passes");
        Assert.True(problems.Count == 0, string.Join("\n", problems.Distinct().Take(10)));
    }

    /// <summary>At race pace the sleigh still drops its gifts ahead of the kart it flies for (pass 1 the middle of the field, 2 the leader,
    /// 3 the last kart), at every skill: most gifts land before that kart gets there, and karts pick gifts up on every pass.</summary>
    [Theory]
    [InlineData(BotSkill.Easy)]
    [InlineData(BotSkill.Normal)]
    [InlineData(BotSkill.Expert)]
    public void Rally_gifts_land_ahead_of_the_kart_the_pass_flies_for_at_race_pace(BotSkill skill)
    {
        var players = MinigameSimTests.MakePlayers(6);
        var g = new JingleRally { Options = new RallyOptions { TrackId = RallyTracks.DefaultId, Laps = 3, SantaAt = [30f, 85f, 140f] } };
        g.Start(players, 9, false);
        var m = g.Model;
        float L = m.Length;
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(9 * 31 + p.PlayerId));
        var inputs = new Dictionary<int, PlayerInput>();
        var seen = new HashSet<(int, string, int, float?)>();
        int pass = 0, refId = -1;
        var ahead = new int[4]; var total = new int[4]; var taken = new int[4];
        var gaps = new List<float>[4]; for (int p = 0; p < 4; p++) gaps[p] = [];
        var landed = new HashSet<int>();
        var reached = new int[4]; var due = new List<(int Pass, float At, int Expire)>();
        for (int t = 0; t < 175 * SimBase.Hz && !g.IsFinished; t++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], skill);
            g.Tick(inputs);
            foreach (var e in NewEvents(((RallyFrame)g.Snapshot()).Ev, seen))
            {
                if (e.K == "santaStart")
                {
                    pass = (int)e.V!;
                    var order = players.Select(p => g.GetKart(p.PlayerId)).Where(k => k.State is not ("gone" or "finished")).OrderBy(k => k.Place).ToList();
                    refId = ((pass - 1) % 3) switch { 0 => order[order.Count / 2].PlayerId, 1 => order[0].PlayerId, _ => order[^1].PlayerId };
                }
                if (e.K == "santaGift" && pass > 0) taken[pass]++;
            }
            if (pass == 0 || refId < 0) continue;
            foreach (var gi in g.Santa.Gifts)
            {
                if (gi.Pass != pass || g.TickNo != gi.LandTick || !landed.Add(gi.Id)) continue;
                var k = g.GetKart(refId);
                float ds = m.Project(gi.X, gi.Z, -1, gi.Y).S - k.S;
                ds -= MathF.Round(ds / L) * L;
                total[pass]++; gaps[pass].Add(ds);
                if (ds > 0f) { ahead[pass]++; due.Add((pass, k.Progress + ds, gi.ExpireTick)); }
            }
            // the kart it flew for drives past a gift that landed ahead of it before the gift expires (in reach, whether or not it takes it)
            var rk = g.GetKart(refId);
            for (int j = due.Count - 1; j >= 0; j--)
            {
                if (g.TickNo > due[j].Expire) { due.RemoveAt(j); continue; }
                if (rk.Progress >= due[j].At) { reached[due[j].Pass]++; due.RemoveAt(j); }
            }
        }
        for (int p = 1; p <= 3; p++)
        {
            _out.WriteLine($"{skill} pass {p}: {ahead[p]}/{total[p]} gifts landed ahead of the kart it flew for (m ahead at landing: {string.Join(" ", gaps[p].Select(x => x.ToString("0")))}), {reached[p]} reached by it in time, {taken[p]} taken");
            // measured at the original pace (seed 9, 6 players, 7 gifts a pass, the sleigh at 44 m/s): every gift landed ahead (40..200 m) and
            // the kart got to all of them in time
            Assert.True(total[p] >= 5, $"pass {p}: {total[p]} gifts");
            Assert.True(ahead[p] >= total[p] - 1, $"pass {p}: only {ahead[p]}/{total[p]} landed ahead");
            Assert.True(reached[p] >= total[p] - 2, $"pass {p}: the kart reached only {reached[p]}/{total[p]} before they expired");
        }
        // the leader's pass (2) at the original pace can see all its gifts land ahead and the leader alone at the front miss them all
        Assert.True(Enumerable.Range(1, 3).Count(p => taken[p] > 0) >= 2, $"gifts taken per pass: {taken[1]} {taken[2]} {taken[3]}");
        Assert.True(taken.Sum() >= 5, $"only {taken.Sum()} gifts taken in three passes");
    }

    [Theory]
    [InlineData(RallyTracks.DefaultId, false)]
    [InlineData(RallyTracks.DefaultId, true)]
    [InlineData(RallyTracks.ToylandId, false)]
    public void Rally_gift_count_and_spots_hold_round_the_whole_lap(string track, bool mirrored)
    {
        // force passes with the reference kart at many places round the lap: most spots must give the full count, on plain road
        var players = MinigameSimTests.MakePlayers(12);
        int full = 0, tries = 0;
        for (int step = 0; step < 16; step++)
        {
            var g = new JingleRally { Options = new RallyOptions { TrackId = track, Mirrored = mirrored, SantaAt = [0.05f] } };
            g.Start(players, 11, true);
            float rel = g.Model.Length * step / 16f;
            foreach (var p in players) g.DebugPlace(p.PlayerId, rel, 0f, 0f);
            var idle = players.ToDictionary(p => p.PlayerId, _ => PlayerInput.Idle);
            for (int t = 0; t < 4; t++) g.Tick(idle);
            int n = g.Santa.Gifts.Count;
            tries++;
            if (n == JingleRally.SantaGiftCount(players.Count)) full++;
            Assert.True(n >= 3, $"{track} step {step}: {n} gifts");
            foreach (var gi in g.Santa.Gifts)
            {
                var tp = g.Model.Project(gi.X, gi.Z, -1, gi.Y);
                Assert.True(g.Model.HasGround(tp) && MathF.Abs(tp.D) <= tp.Half - 0.9f, $"gift off the road at d {tp.D} half {tp.Half}");
                Assert.InRange(gi.LandTick - gi.DropTick, SantaSky.FallMinTicks, SantaSky.FallMaxTicks);
                Assert.True(gi.LandTick <= g.Santa.T1, "lands before the pass ends");
            }
        }
        _out.WriteLine($"{track} mirror {mirrored}: full count in {full}/{tries}");
        Assert.True(full * 2 >= tries, $"full count in only {full}/{tries}");
        Assert.Equal(8, JingleRally.SantaGiftCount(12));
        Assert.Equal(6, JingleRally.SantaGiftCount(2));
        Assert.Equal(12, JingleRally.SantaGiftCount(36));
    }

    [Fact]
    public void Rally_kart_through_a_gift_gets_the_boost_once_and_unclaimed_gifts_vanish()
    {
        var players = MinigameSimTests.MakePlayers(1);
        var g = new JingleRally();
        g.Start(players, 4, true);
        int id = players[0].PlayerId;
        g.DebugPlace(id, 120f, 0f, 12f);
        var m = g.Model;
        var pl = m.PositionAt(m.StartS + 132f, 0f);
        var gift = g.DebugSantaGift(pl.X, pl.Y, pl.Z);
        var far = m.PositionAt(m.StartS + 300f, 3f);
        g.DebugSantaGift(far.X, far.Y, far.Z, 40);
        var input = new Dictionary<int, PlayerInput> { [id] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, 1) };
        var seen = new HashSet<(int, string, int, float?)>();
        int got = 0;
        bool boosted = false;
        for (int t = 0; t < 90; t++)
        {
            g.Tick(input);
            foreach (var e in NewEvents(((RallyFrame)g.Snapshot()).Ev, seen))
                if (e.K == "santaGift") { got++; Assert.Equal(id, e.P); Assert.Equal(gift.Id, (int)e.V!); boosted = g.GetKart(id).Boosting; }
        }
        Assert.Equal(1, got);
        Assert.True(boosted);
        Assert.Empty(g.Santa.Gifts);   // taken, and the 40-tick one expired
        Assert.Null(((RallyFrame)g.Snapshot()).Sa);
    }

    [Fact]
    public void Rally_phone_view_carries_the_sky_after_changes_and_clears_it()
    {
        var players = MinigameSimTests.MakePlayers(1);
        var g = new JingleRally();
        g.Start(players, 4, true);
        int id = players[0].PlayerId;
        var idle = new Dictionary<int, PlayerInput> { [id] = PlayerInput.Idle };
        g.Tick(idle);
        Assert.Null(((RallyView)g.PhoneView(id, false)!).Sa);
        var k = g.GetKart(id);
        g.DebugSantaGift(k.X + 30f, k.Y, k.Z, 30);
        var v = (RallyView)g.PhoneView(id, false)!;
        Assert.NotNull(v.Sa);
        Assert.Single(Gifts(v.Sa));
        for (int t = 0; t < 31; t++) g.Tick(idle);
        var cleared = (RallyView)g.PhoneView(id, false)!;
        Assert.NotNull(cleared.Sa);
        Assert.Empty(cleared.Sa!.G);
        for (int t = 0; t < 60; t++) g.Tick(idle);
        if (g.TickNo % SantaSky.PhoneRefreshTicks != 0) Assert.Null(((RallyView)g.PhoneView(id, false)!).Sa);
    }

    // ---------------- Pop ----------------

    [Fact]
    public void Pop_schedules_passes_about_once_a_minute_and_none_in_practice()
    {
        var g = new JinglePop();
        g.Start(MinigameSimTests.MakePlayers(6), 3, false);
        var s = g.SantaSchedule;
        Assert.InRange(s.Count, 2, 5);
        Assert.True(s[0] >= 20 * SimBase.Hz);
        for (int j = 1; j < s.Count; j++) Assert.InRange(s[j] - s[j - 1], 45 * SimBase.Hz, 60 * SimBase.Hz);
        Assert.True(s[^1] < g.TimeLimit * SimBase.Hz - 18 * SimBase.Hz);
        var p = new JinglePop();
        p.Start(MinigameSimTests.MakePlayers(6), 3, true);
        Assert.Empty(p.SantaSchedule);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(12)]
    [InlineData(30)]
    public void Pop_gifts_land_on_plain_floors_inside_the_zone(int n)
    {
        int full = 0;
        for (int seed = 1; seed <= 6; seed++)
        {
            var players = MinigameSimTests.MakePlayers(n);
            // the second pass comes early: on the grippy asphalt a 4-kart match between expert bots can be over in under half a minute
            var g = new JinglePop { Options = new PopOptions { SantaAt = [0.5f, 20f] } };
            g.Start(players, seed, false);
            var seen = new HashSet<(int, string, int, float?)>();
            int starts = 0;
            RunBots(g, players, seed, 60 * 40, t =>
            {
                foreach (var e in NewEvents(((PopFrame)g.Snapshot()).Ev, seen)) if (e.K == "santaStart") starts++;
                if (g.Santa.Flying && g.Santa.T0 == g.TickNo)
                {
                    if (g.Santa.Gifts.Count == JingleRally.SantaGiftCount(n)) full++;
                    Assert.True(g.Santa.Gifts.Count >= 4, $"{n} players seed {seed}: {g.Santa.Gifts.Count} gifts");
                    foreach (var gi in g.Santa.Gifts)
                    {
                        var gr = g.Model.GroundAt(gi.X, gi.Z, 500f, null);
                        Assert.True(gr.Has && gr.Kind == 0 && MathF.Abs(gr.Y - gi.Y) < 0.05f, $"gift at {gi.X},{gi.Z} not on a floor");
                        Assert.True(MathF.Sqrt(gi.X * gi.X + gi.Z * gi.Z) < g.Model.Radius - 2.9f);
                    }
                    var p = g.Santa.Path!;
                    for (int j = 0; j < p.Length; j += 3) Assert.True(MathF.Sqrt(p[j] * p[j] + p[j + 2] * p[j + 2]) < g.Model.Radius);
                }
            });
            // (a small game can be over before the second pass at 20 s: the bots knock each other out; a pass still starts during the win celebration)
            Assert.Equal(g.IsFinished && g.ClockSeconds < 20f ? 1 : 2, starts);
        }
        _out.WriteLine($"{n} players: full count in {full}/12 passes");
        Assert.True(full >= 6);
    }

    [Fact]
    public void Pop_kart_with_a_free_slot_takes_a_gift_as_an_item_box()
    {
        var players = MinigameSimTests.MakePlayers(2);
        var g = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0 } };
        g.Start(players, 9, true);
        int a = players[0].PlayerId, b = players[1].PlayerId;
        g.DebugPlace(a, 0f, 6f, 0f, 8f);         // heading north towards the centre
        g.DebugPlace(b, 20f, 20f, 0f);
        g.DebugGrant(b, 0, "snowball"); g.DebugGrant(b, 1, "snowball");
        var gift = g.DebugSantaGift(0f, 2f);
        var gb = g.DebugSantaGift(20f, 20f, 60);
        var input = new Dictionary<int, PlayerInput> { [a] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, 1), [b] = PlayerInput.Idle };
        var seen = new HashSet<(int, string, int, float?)>();
        int got = 0, items = 0;
        for (int t = 0; t < 70; t++)
        {
            g.Tick(input);
            foreach (var e in NewEvents(((PopFrame)g.Snapshot()).Ev, seen))
            {
                if (e.K == "santaGift") { got++; Assert.Equal(a, e.P); Assert.Equal(gift.Id, (int)e.V!); }
                if (e.K == "item" && e.P == a) items++;
            }
        }
        Assert.Equal(1, got);
        Assert.Equal(1, items);
        Assert.NotEqual("", g.GetKart(a).Item0);
        Assert.Empty(g.Santa.Gifts);   // the full kart never took its gift; it vanished after 60 ticks
        Assert.Equal(gb.ExpireTick, gb.LandTick + 60);
    }
}
