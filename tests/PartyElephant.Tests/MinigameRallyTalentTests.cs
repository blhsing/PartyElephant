using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Tests;

/// <summary>Jingle Rally talents (docs/RALLY.md "Talents"): the six kart talents shared with Jingle Pop, with their racing effects.</summary>
public class MinigameRallyTalentTests
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    /// <summary>Hand-placed karts on the start straight; every player idles unless told otherwise.</summary>
    private sealed class Rig
    {
        public readonly JingleRally G;
        public readonly List<MinigamePlayer> Players;
        public readonly Dictionary<int, PlayerInput> In = new();
        private int _seq;
        public readonly List<FrameEvent> Seen = new();
        private readonly HashSet<(int, string, int)> _seen = new();

        public Rig(int n, RallyOptions? options = null, bool practice = true)
        {
            G = new JingleRally { Options = options ?? new RallyOptions { Santa = false, NoObstacles = true } };
            Players = MinigameSimTests.MakePlayers(n);
            G.Start(Players, 4, practice: practice);
            for (int i = 0; i < n; i++) G.DebugGhost(Id(i), 0);
            // park everyone far apart first, so only the karts a test places take part
            for (int i = 0; i < n; i++) G.DebugPlace(Id(i), 400f + 40f * i, 0f, 0f);
        }
        public int Id(int i) => Players[i].PlayerId;
        public RallyKartInfo K(int i) => G.GetKart(Id(i));
        public RallyTalentInfo T(int i) => G.TalentInfo(Id(i));
        /// <summary>Puts kart i <paramref name="rel"/> m past the start line (the start straight is around -110..-60), <paramref name="d"/> m right.</summary>
        public void Place(int i, float rel, float d, float speed) => G.DebugPlace(Id(i), rel, d, speed);
        public void Talent(int i, string talent) => G.DebugSetTalent(Id(i), talent);
        public void Hold(int i, Buttons b, float steer = 0f) => In[Id(i)] = new PlayerInput(steer, 0, b, 0, 0, 0, ++_seq);
        public void Step(int ticks = 1)
        {
            for (int t = 0; t < ticks; t++)
            {
                foreach (var p in Players) if (!In.ContainsKey(p.PlayerId)) In[p.PlayerId] = PlayerInput.Idle;
                G.Tick(In);
                foreach (var e in ((RallyFrame)G.Snapshot()).Ev) if (_seen.Add((e.T, e.K, e.P))) Seen.Add(e);
            }
        }
        public void Use(int i) => G.DebugUseTalent(Id(i));
        public bool Saw(string kind, int i) => Seen.Any(e => e.K == kind && e.P == Id(i));
    }

    [Fact]
    public void The_kart_talents_are_the_Pop_talents_with_the_same_recharge()
    {
        Assert.Equal(PopTalents.Ids, KartTalents.Ids);
        Assert.Equal(["sugarRush", "groupHug", "iceRink", "towHook", "sootCloud", "switcheroo"], KartTalents.Ids);
        Assert.Equal(40f, KartTalents.CooldownSeconds);
        Assert.Equal(KartTalents.CooldownTicks, JinglePop.TalentCooldownTicks);
        Assert.Equal(KartTalents.Ids, PartyElephant.Core.Broadcast.PlayJudge.TalentIds("rally"));
    }

    [Fact]
    public void A_bot_race_with_talents_is_deterministic_and_the_bots_use_them()
    {
        string Run(out Dictionary<string, int> kinds)
        {
            var g = new JingleRally { Options = new RallyOptions { Laps = 1 } };
            var players = MinigameSimTests.MakePlayers(10);
            var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(77 + p.PlayerId));
            g.Start(players, 21, false);
            var inputs = new Dictionary<int, PlayerInput>();
            var seen = new HashSet<(int, string, int)>(); var k = new Dictionary<string, int>();
            for (int t = 0; t < 70 * 60 && !g.IsFinished; t++)
            {
                foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Hard);
                g.Tick(inputs);
                foreach (var e in ((RallyFrame)g.Snapshot()).Ev) if (seen.Add((e.T, e.K, e.P))) k[e.K] = k.GetValueOrDefault(e.K) + 1;
            }
            kinds = k;
            return JsonSerializer.Serialize(g.Snapshot(), Json);
        }
        string a = Run(out var ka), b = Run(out _);
        Assert.Equal(a, b);
        Assert.True(ka.GetValueOrDefault("talent") >= 5, $"bots used {ka.GetValueOrDefault("talent")} talents");
        // the frame carries every kart's talent and recharge
        var f = JsonDocument.Parse(a).RootElement.GetProperty("k")[0];
        Assert.True(f.TryGetProperty("tal", out _) && f.TryGetProperty("tc", out _) && f.TryGetProperty("pa", out _));
    }

    [Fact]
    public void Picked_talents_and_paints_reach_the_karts_and_the_views()
    {
        var players = MinigameSimTests.MakePlayers(3);
        var g = new JingleRally
        {
            Options = new RallyOptions
            {
                Talents = new Dictionary<int, string> { [players[0].PlayerId] = "switcheroo", [players[1].PlayerId] = "iceRink" },
                Paints = new Dictionary<int, int> { [players[0].PlayerId] = 17, [players[1].PlayerId] = 3 },
            },
        };
        g.Start(players, 5, true);
        Assert.Equal("switcheroo", g.TalentInfo(players[0].PlayerId).Talent);
        Assert.Equal("iceRink", g.TalentInfo(players[1].PlayerId).Talent);
        Assert.Equal(17, g.TalentInfo(players[0].PlayerId).Paint);
        var f = (RallyFrame)g.Snapshot();
        var k0 = f.K.Single(k => k.Id == players[0].PlayerId);
        Assert.Equal(17, k0.Pa); Assert.Equal(KartTalents.Switcheroo, k0.Tal); Assert.Equal(0f, k0.Tc);
        var v = (RallyView)g.PhoneView(players[1].PlayerId, true);
        Assert.Equal(KartTalents.IceRink, v.Me.Tal);
        // a kart without a pick gets its slot colour
        Assert.Equal(players[2].Slot % KartPaints.Count, g.TalentInfo(players[2].PlayerId).Paint);
    }

    [Fact]
    public void Using_a_talent_starts_the_40_second_recharge_and_a_second_press_does_nothing()
    {
        var r = new Rig(2);
        r.Talent(0, "sugarRush");
        r.Place(0, -100f, 0f, 15f);
        r.Use(0); r.Step();
        Assert.True(r.Saw("talent", 0));
        Assert.InRange(r.T(0).CooldownSeconds, 39.9f, 40f);
        int before = r.Seen.Count(e => e.K == "talent");
        r.Use(0); r.Step();
        Assert.Equal(before, r.Seen.Count(e => e.K == "talent"));
        // and with NoTalents nothing happens at all
        var off = new Rig(2, new RallyOptions { Santa = false, NoObstacles = true, NoTalents = true });
        off.Place(0, -100f, 0f, 15f); off.Use(0); off.Step();
        Assert.False(off.Saw("talent", 0));
        Assert.Equal(0f, off.T(0).CooldownSeconds);
    }

    [Fact]
    public void Sugar_Rush_boosts_and_shoves_aside_the_kart_it_hits()
    {
        var r = new Rig(2);
        r.Talent(0, "sugarRush");
        r.Place(0, -110f, 0f, 22f);
        r.Place(1, -102f, 0.4f, 10f);
        r.Hold(0, Buttons.A);
        r.Use(0);
        bool boosted = false;
        for (int t = 0; t < 60 && !r.Saw("shove", 1); t++) { r.Step(); boosted |= r.K(0).Boosting; }
        Assert.True(boosted);
        Assert.True(r.Saw("shove", 1), "the slower kart ahead is shoved");
        var shove = r.Seen.First(e => e.K == "shove");
        Assert.Equal(r.Id(0), shove.Q);
        Assert.True(r.K(1).Speed > 10f + JingleRally.ShoveSpeed * 0.6f, $"knocked away at {r.K(1).Speed:F1} m/s");     // along the hit (here: a rear-end, forward and aside)
    }

    [Fact]
    public void Group_Hug_pulls_the_rivals_near_the_user_toward_each_other_never_toward_the_user()
    {
        var r = new Rig(4);
        r.Talent(0, "groupHug");
        r.Place(0, -100f, 0f, 15f);
        r.Place(1, -92f, -4f, 15f);
        r.Place(2, -92f, 4f, 15f);
        r.Place(3, -40f, 0f, 15f);       // 60 m away: out of range
        r.Use(0); r.Step();
        Assert.False(r.T(0).Hugging);
        Assert.True(r.T(1).Hugging && r.T(2).Hugging);
        Assert.False(r.T(3).Hugging);
        Assert.Equal(r.Id(0), r.T(1).HugBy);
        Assert.Equal(r.Id(2), r.T(1).HugPartner);
        Assert.Equal(r.Id(1), r.T(2).HugPartner);
        // they steer into each other: the gap between them closes while they drive straight
        float gap0 = MathF.Abs(r.K(1).D - r.K(2).D);
        r.Hold(1, Buttons.A); r.Hold(2, Buttons.A);
        r.Step(40);
        Assert.True(MathF.Abs(r.K(1).D - r.K(2).D) < gap0 - 1.5f || r.Saw("hugBump", 1) || r.Saw("hugBump", 2),
            $"gap {gap0:F1} -> {MathF.Abs(r.K(1).D - r.K(2).D):F1}");
        r.Step(2 * 60);
        Assert.False(r.T(1).Hugging);
    }

    [Fact]
    public void Group_Hug_on_a_lone_rival_makes_it_wobble()
    {
        var r = new Rig(2);
        r.Talent(0, "groupHug");
        r.Place(0, -100f, 0f, 15f);
        r.Place(1, -92f, 0f, 15f);
        r.Use(0); r.Step();
        Assert.True(r.T(1).Hugging);
        Assert.Equal(-1, r.T(1).HugPartner);
        // with the wheel held straight, the kart still weaves
        r.Hold(1, Buttons.A);
        float minD = float.MaxValue, maxD = float.MinValue;
        for (int t = 0; t < 90; t++) { r.Step(); minD = MathF.Min(minD, r.K(1).D); maxD = MathF.Max(maxD, r.K(1).D); }
        Assert.True(maxD - minD > 0.5f, $"lateral range {maxD - minD:F2} m");
    }

    /// <summary>Lateral offset after a kart crosses the spot at (rel, 0) steering hard for a while, with or without a rink dropped there.</summary>
    private static float SteerAcross(bool rink, int driver, int owner)
    {
        var r = new Rig(3);
        r.Talent(owner, "iceRink");
        if (rink)
        {
            r.Place(owner, -90f + JingleRally.RinkBack, 0f, 0f);
            r.Use(owner); r.Step();
            Assert.Single(r.G.Rinks);
            if (owner != driver) r.Place(owner, 300f, 0f, 0f);
        }
        r.Place(driver, -93f, 0f, 18f);
        r.Hold(driver, Buttons.A, 1f);
        r.Step(20);
        return r.K(driver).D;
    }

    [Fact]
    public void Ice_Rink_drops_a_patch_behind_the_kart_that_slides_rivals_but_not_its_owner()
    {
        var r = new Rig(2);
        r.Talent(0, "iceRink");
        r.Place(0, -100f, 0f, 15f);
        var k = r.K(0);
        r.Use(0); r.Step();
        var rink = Assert.Single(r.G.Rinks);
        Assert.Equal(r.Id(0), rink.O);
        float fx = MathF.Sin(k.Heading), fz = -MathF.Cos(k.Heading);
        Assert.True((rink.X - k.X) * fx + (rink.Z - k.Z) * fz < -2f, "behind the kart");
        // a rival turns much less on the ice; the owner turns the same as on bare road
        float rivalDry = SteerAcross(false, 1, 0), rivalIce = SteerAcross(true, 1, 0);
        float ownerDry = SteerAcross(false, 0, 0), ownerIce = SteerAcross(true, 0, 0);
        Assert.True(MathF.Abs(rivalIce - rivalDry) > 0.3f, $"rival: dry {rivalDry:F2} ice {rivalIce:F2}");
        Assert.True(MathF.Abs(ownerIce - ownerDry) < 0.05f, $"owner: dry {ownerDry:F2} ice {ownerIce:F2}");
        // and it melts
        r.Step((int)(JingleRally.RinkSeconds * 60) + 2);
        Assert.Empty(r.G.Rinks);
    }

    [Fact]
    public void Tow_Hook_holds_the_kart_ahead_to_three_quarters_and_slingshots_the_user()
    {
        var r = new Rig(2);
        r.Talent(0, "towHook");
        r.Place(0, -110f, 0f, 18f);
        r.Place(1, -75f, 0f, 24f);
        r.Hold(0, Buttons.A); r.Hold(1, Buttons.A);
        r.Use(0); r.Step();
        Assert.True(r.Saw("tow", 0));
        Assert.Equal(r.Id(1), r.Seen.First(e => e.K == "tow").Q);
        Assert.True(r.T(0).Towing && r.T(1).Towed);
        r.Step(20);
        Assert.InRange(r.K(1).Speed, 0f, 24f * JingleRally.TowHold + 0.6f);
        for (int t = 0; t < 90 && !r.Saw("slingshot", 0); t++) r.Step();
        Assert.True(r.Saw("slingshot", 0));
        Assert.False(r.T(1).Towed);
        r.Step();
        Assert.True(r.K(0).Boosting);
    }

    /// <summary>The user pressed 大風吹 (Switcheroo) and nothing happened: with nobody within 30 m ahead (the leader, or the next kart too
    /// far) the sim refused it and the button stayed full. Now a charged talent always fires: it is spent (the 40 s recharge starts, event
    /// `talent`) wherever the kart is, in the practice and in the race.</summary>
    [Theory]
    [InlineData("sugarRush", true)] [InlineData("groupHug", true)] [InlineData("iceRink", true)] [InlineData("towHook", true)] [InlineData("sootCloud", true)] [InlineData("switcheroo", true)]
    [InlineData("sugarRush", false)] [InlineData("groupHug", false)] [InlineData("iceRink", false)] [InlineData("towHook", false)] [InlineData("sootCloud", false)] [InlineData("switcheroo", false)]
    public void Every_talent_fires_for_the_leader_with_no_rival_near(string talent, bool practice)
    {
        var r = new Rig(3, practice: practice);
        r.Talent(0, talent);
        r.Place(0, -60f, 0f, 15f);           // in front, the others far behind: nobody within any talent's reach
        r.Place(1, -150f, 0f, 15f);
        r.Place(2, -250f, 0f, 15f);
        r.Step();
        Assert.Equal(1, r.K(0).Place);
        r.Use(0); r.Step();
        Assert.True(r.Saw("talent", 0), $"{talent}: the talent event");
        Assert.InRange(r.T(0).CooldownSeconds, 39.9f, 40f);
    }

    [Theory]
    [InlineData("towHook")] [InlineData("switcheroo")]
    public void Tow_Hook_and_Switcheroo_with_nobody_ahead_in_range_dash_the_kart_forward(string talent)
    {
        foreach (float gap in new[] { -10f, talent == "towHook" ? JingleRally.TowRange + 8f : JingleRally.SwitchRange + 6f })
        {
            // the kart behind (never a target) or the one ahead out of reach
            var r = new Rig(2);
            r.Talent(0, talent);
            r.Place(0, -150f, 0f, 12f);
            r.Place(1, -150f + gap, 0f, 12f);
            var before = r.K(0);
            r.Use(0); r.Step();
            Assert.True(r.Saw("talent", 0), $"{talent} gap {gap}");
            Assert.True(r.K(0).Boosting, $"{talent} gap {gap}: a dash forward");
            Assert.False(r.Saw("switch", 0) || r.Saw("tow", 0), "nobody swapped or hooked");
            Assert.InRange(r.K(1).Progress, -150f + gap - 0.5f, -150f + gap + 1f);       // the other kart stays where it was
            Assert.True(r.K(0).Progress > before.Progress, "still in its own place");
            if (talent == "towHook") Assert.True(r.Saw("slingshot", 0));
            Assert.InRange(r.T(0).CooldownSeconds, 39.9f, 40f);
        }
    }

    [Fact]
    public void Switcheroo_on_a_lone_kart_in_practice_still_fires()
    {
        var r = new Rig(1);
        r.Talent(0, "switcheroo");
        r.Place(0, -100f, 0f, 10f);
        r.Use(0); r.Step();
        Assert.True(r.Saw("talent", 0));
        Assert.True(r.K(0).Boosting);
        Assert.InRange(r.T(0).CooldownSeconds, 39.9f, 40f);
    }

    [Fact]
    public void A_talent_pressed_while_the_kart_is_falling_is_kept_and_used_once_it_can()
    {
        var r = new Rig(2);
        r.Talent(0, "sugarRush");
        r.Place(0, -100f, 0f, 10f);
        r.G.DebugFall(r.Id(0));
        r.Use(0); r.Step();
        Assert.False(r.Saw("talent", 0), "not while falling");
        Assert.Equal(0f, r.T(0).CooldownSeconds);
        // back on the road within the second: it fires by itself
        r.Place(0, -100f, 0f, 10f);
        r.Step(2);
        Assert.True(r.Saw("talent", 0), "kept and used on the way back");
        // a press kept longer than TalentQueueTicks is let go
        var q = new Rig(2);
        q.Talent(0, "sugarRush");
        q.Place(0, -100f, 0f, 10f);
        q.G.DebugFall(q.Id(0));
        q.Use(0); q.Step(JingleRally.TalentQueueTicks + 2);
        q.Place(0, -100f, 0f, 10f);
        q.Step(2);
        Assert.False(q.Saw("talent", 0));
    }

    [Fact]
    public void Switcheroo_swaps_with_the_kart_directly_ahead_within_30_m()
    {
        var r = new Rig(3);
        r.Talent(0, "switcheroo");
        r.Place(0, -110f, -2f, 12f);
        r.Place(1, -88f, 2f, 20f);       // 22 m ahead
        r.Place(2, -70f, 0f, 20f);       // further ahead: not the one
        var a = r.K(0); var b = r.K(1); var c = r.K(2);
        r.Use(0); r.Step();
        Assert.True(r.Saw("switch", 0));
        Assert.Equal(r.Id(1), r.Seen.First(e => e.K == "switch").Q);
        Assert.InRange(r.K(0).Progress, b.Progress - 0.5f, b.Progress + 1f);
        Assert.InRange(r.K(1).Progress, a.Progress - 0.5f, a.Progress + 1f);
        Assert.InRange(r.K(0).D, b.D - 0.5f, b.D + 0.5f);
        Assert.InRange(r.K(0).Speed, 19f, 21f);      // the motion goes with the place
        Assert.InRange(r.K(2).Progress, c.Progress, c.Progress + 1f);
    }

    [Fact]
    public void Soot_Cloud_covers_the_rivals_within_12_m()
    {
        var r = new Rig(3);
        r.Talent(0, "sootCloud");
        r.Place(0, -100f, 0f, 0f);
        r.Place(1, -92f, 2f, 0f);
        r.Place(2, -80f, 0f, 0f);
        r.Use(0); r.Step();
        Assert.True(r.T(1).Sooty);
        Assert.False(r.T(2).Sooty);
        Assert.False(r.T(0).Sooty);
        var v = (RallyView)r.G.PhoneView(r.Id(1), false);
        Assert.NotNull(v.Me.So);
        Assert.Equal(KartTalents.FxSoot, (v.Me.Fx ?? 0) & KartTalents.FxSoot);
        r.Step((int)(KartTalents.SootSeconds * 60) + 1);
        Assert.False(r.T(1).Sooty);
    }
}
