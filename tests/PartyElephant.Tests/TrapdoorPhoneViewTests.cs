using System.Numerics;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;

namespace PartyElephant.Tests;

/// <summary>The Trapdoor Twirl phone view (docs/PROTOCOL.md "Phone views"): the whole stage for the phone's landscape view and the
/// browser TV view, compact, sampled about 10–15 times a second, and matching the TV frame.</summary>
public class TrapdoorPhoneViewTests
{
    private sealed class Rig
    {
        public readonly TrapdoorTwirl G = new() { PhoneViews = true };
        public readonly List<MinigamePlayer> Players;
        private readonly Dictionary<int, PlayerInput> _in = new();
        public Rig(int n, bool practice = false)
        {
            Players = MinigameSimTests.MakePlayers(n);
            G.Start(Players, 7, practice);
        }
        public int Id(int i) => Players[i].PlayerId;
        public void Tick(int n = 1) { for (int t = 0; t < n; t++) G.Tick(_in); }
        public TrapdoorView View(int i = 0, bool full = false) => (TrapdoorView)G.PhoneView(Id(i), full)!;
        public TrapdoorFrame Frame => (TrapdoorFrame)G.Snapshot();
    }

    [Fact]
    public void Full_messages_carry_the_constants_and_the_others_do_not()
    {
        var r = new Rig(8);
        r.Tick();
        var full = r.View(0, true);
        Assert.Equal(r.Players.Select(p => p.PlayerId), full.Ids!);
        Assert.Equal(r.Players.Select(p => p.Slot), full.Sl!);
        Assert.Equal(TrapdoorTwirl.PillarRadius, full.Ri);
        Assert.Equal(TrapdoorTwirl.OuterRadius(8), full.Ro!.Value, 2);
        Assert.Equal(TrapdoorTwirl.WaveCap, full.Wn);
        Assert.Equal(0, full.Pr);
        var part = r.View(0);
        Assert.Null(part.Ids); Assert.Null(part.Sl); Assert.Null(part.Ri); Assert.Null(part.Ro); Assert.Null(part.Wn); Assert.Null(part.Pr);
        var json = CoreJson.Serialize(part);
        Assert.DoesNotContain("\"ids\"", json);
        Assert.DoesNotContain("\"ro\"", json);
        Assert.DoesNotContain("\"k\"", json);   // the host prepends the message's own `k`
    }

    [Fact]
    public void Every_phone_and_a_spectator_get_the_same_stage()
    {
        var r = new Rig(6);
        r.Tick(3);
        // the same stage; only a player's own input acknowledgement and movement state (own-avatar prediction) differ
        static string Stage(TrapdoorView v) => CoreJson.Serialize(v with { Ak = null, An = null, Mx = null });
        var a = Stage(r.View(0));
        Assert.Equal(a, Stage(r.View(5)));
        Assert.Equal(a, CoreJson.Serialize((TrapdoorView)r.G.PhoneView(-1, false)!));
        Assert.NotNull(r.View(0).Mx);
        Assert.Equal(6 * 5, r.View().P.Length);
    }

    [Fact]
    public void The_view_matches_the_TV_frame()
    {
        var r = new Rig(12);
        r.Tick(150);
        var v = r.View(0, true);
        var f = r.Frame;
        Assert.Equal(r.G.TickNo, v.N);
        Assert.Equal(f.W, v.W);
        Assert.Equal(f.K, v.Sk);
        Assert.Equal(f.Sw, v.Sw / 1000f, 2);
        Assert.Equal(f.Av, v.Av / 1000f, 2);
        Assert.Equal(f.Aa, v.Aa / 1000f, 2);
        Assert.Equal(f.Fa, v.Fa / 1000f, 2);
        float da = MathF.IEEERemainder(f.A - v.A / 1000f, MathF.Tau);
        Assert.True(MathF.Abs(da) < 0.002f, $"angle {f.A} vs {v.A}");
        Assert.Equal(new[] { "sweep", "count", "drop", "rest" }[v.Ph], f.Ph);
        for (int i = 0; i < 12; i++)
        {
            var pl = f.Pl[i];
            Assert.Equal(pl.Id, v.Ids![i]);
            Assert.Equal(pl.X, v.P[i * 5] / 100f, 1);
            Assert.Equal(pl.Z, v.P[i * 5 + 1] / 100f, 1);
            Assert.Equal(pl.Y, v.P[i * 5 + 2] / 100f, 1);
            Assert.Equal(pl.S, v.P[i * 5 + 4]);
            float dy = MathF.IEEERemainder(pl.R - v.P[i * 5 + 3] / 1000f, MathF.Tau);
            Assert.True(MathF.Abs(dy) < 0.01f);
        }
    }

    [Fact]
    public void A_new_sample_comes_at_most_every_few_ticks_so_the_host_sends_10_to_15_a_second()
    {
        var r = new Rig(4);
        r.Tick();
        var first = r.View();
        var samples = new HashSet<int> { first.N };
        // the direct channel polls every 2 ticks (33 ms), the relay every 3 (50 ms)
        for (int t = 0; t < 60; t++)
        {
            r.Tick();
            if (t % 2 == 1) samples.Add(r.View().N);
        }
        // phase changes may add a sample; 60 ticks = 1 s
        Assert.InRange(samples.Count, 10, 17);
        // between samples the very same object comes back (so the serialized body is unchanged and the host skips it)
        var v1 = r.View();
        Assert.Same(v1, r.View());
        var v2 = r.View(2);
        Assert.Same(v2, r.View(2));
        Assert.Same(v1.P, v2.P);                 // one stage, a per-player copy with its own input acknowledgement
    }

    [Fact]
    public void A_phase_change_is_sampled_at_once()
    {
        var r = new Rig(4);
        int lastPh = r.View().Ph;
        for (int t = 0; t < 60 * 12; t++)
        {
            r.Tick();
            var v = r.View();
            var ph = r.Frame.Ph;
            Assert.Equal(ph, new[] { "sweep", "count", "drop", "rest" }[v.Ph]);
            if (v.Ph != lastPh) Assert.Equal(r.G.TickNo, v.N);
            lastPh = v.Ph;
            if (r.G.IsFinished) break;
        }
    }

    [Fact]
    public void The_countdown_and_the_open_doors_are_sent()
    {
        var r = new Rig(4);
        bool sawCount = false, sawOpen = false;
        for (int t = 0; t < 60 * 15 && !r.G.IsFinished; t++)
        {
            r.Tick();
            var v = r.View();
            if (v.Ph == 1) { sawCount = true; Assert.InRange(v.Cd, 0, 500); }
            if (v.Ph == 2 && v.Fa > 1500) { sawOpen = true; Assert.InRange(v.Fa, 0, 1571); }
        }
        Assert.True(sawCount);
        Assert.True(sawOpen);
    }

    [Fact]
    public void Events_reach_the_view_and_a_fall_shows_in_the_state()
    {
        var r = new Rig(3);
        // a player standing on the open quarter drops: wait for the freeze, then put player 0 in the middle of the sector
        for (int t = 0; t < 60 * 15 && r.Frame.Ph != "drop"; t++) r.Tick();
        Assert.Equal("drop", r.Frame.Ph);
        var f = r.Frame;
        float mid = (TrapdoorTwirl.PillarRadius + f.Ro) / 2;
        r.G.DebugSetPlayer(r.Id(0), new Vector2(MathF.Cos(f.A), MathF.Sin(f.A)) * mid, Vector2.Zero);
        r.Tick(8);
        var v = r.View();
        Assert.NotNull(v.Ev);
        Assert.Contains(v.Ev!, e => e.K == "fell" && e.P == r.Id(0));
        Assert.Contains(v.P[4], new[] { 2, 3 });
    }

    [Fact]
    public void The_winners_are_in_the_last_view()
    {
        var r = new Rig(3);
        var rng = new Random(3);
        var inputs = new Dictionary<int, PlayerInput>();
        for (int t = 0; t < 60 * 120 && !r.G.IsFinished; t++)
        {
            foreach (var p in r.Players) inputs[p.PlayerId] = r.G.BotInput(p.PlayerId, rng, BotSkill.Easy);
            r.G.Tick(inputs);
        }
        Assert.True(r.G.IsFinished);
        var v = r.View();
        Assert.NotNull(v.Win);
        Assert.Equal(r.G.Results.Where(x => x.Place == 1).Select(x => x.PlayerId).OrderBy(x => x), v.Win!.OrderBy(x => x));
    }

    [Fact]
    public void A_full_36_player_view_stays_small()
    {
        var r = new Rig(36);
        r.Tick(30);
        var json = CoreJson.Serialize(r.View(0, true));
        var part = CoreJson.Serialize(r.View(0));
        Assert.True(part.Length < 1500, $"view {part.Length} bytes");
        Assert.True(json.Length < 2300, $"full {json.Length} bytes");
    }

    [Fact]
    public void Off_by_default_so_the_party_laptops_phones_get_no_view_stream()
    {
        Assert.False(TrapdoorTwirl.DefaultPhoneViews);
        var g = MinigameRegistry.Create("trapdoor");
        g.Start(MinigameSimTests.MakePlayers(3), 1, false);
        g.Tick(new Dictionary<int, PlayerInput>());
        Assert.Null(g.PhoneView(MinigameSimTests.MakePlayers(3)[0].PlayerId, true));
    }

    [Fact]
    public void Practice_is_flagged()
    {
        var r = new Rig(2, practice: true);
        r.Tick();
        Assert.Equal(1, r.View(0, true).Pr);
    }
}
