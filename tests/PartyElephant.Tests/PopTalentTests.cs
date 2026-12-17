using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Tests;

/// <summary>Jingle Pop talents (docs/POP.md "Talents"): Group Hug pulls rivals into each other, Tow Hook reels the aimed rival in.</summary>
public class PopTalentTests
{
    private sealed class Rig
    {
        public readonly JinglePop G;
        public readonly List<MinigamePlayer> Players;
        public readonly Dictionary<int, PlayerInput> In = new();
        private int _seq;
        public readonly List<FrameEvent> Seen = new();
        private readonly HashSet<(int, string, int)> _seen = new();
        public Rig(int n, bool practice = false)
        {
            G = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0 } };
            Players = MinigameSimTests.MakePlayers(n);
            G.Start(Players, 5, practice);
            for (int i = 0; i < n; i++) G.DebugGhost(Id(i), 0);
            for (int i = 0; i < n; i++) G.DebugPlace(Id(i), -20f + 10f * i, 20f, 0f);
        }
        public int Id(int i) => Players[i].PlayerId;
        public PopKartInfo K(int i) => G.GetKart(Id(i));
        public void Hold(int i, Buttons b, float steer = 0f) => In[Id(i)] = new PlayerInput(steer, 0, b, 0, 0, 0, ++_seq);
        public void Use(int i, string talent)
        {
            G.DebugSetTalent(Id(i), talent);
            var held = In.TryGetValue(Id(i), out var v) ? v.Buttons : Buttons.None;
            Hold(i, held | Buttons.D);
            Tick();
            Hold(i, held);
        }
        public void Tick(int n = 1)
        {
            for (int t = 0; t < n; t++)
            {
                foreach (var p in Players) if (!In.ContainsKey(p.PlayerId)) In[p.PlayerId] = PlayerInput.Idle;
                G.Tick(In);
                foreach (var e in ((PopFrame)G.Snapshot()).Ev) if (_seen.Add((e.T, e.K, e.P))) Seen.Add(e);
            }
        }
        public bool Saw(string kind) => Seen.Any(e => e.K == kind);
        public bool Saw(string kind, int i) => Seen.Any(e => e.K == kind && e.P == Id(i));
        public float Recharge(int i) => ((PopView)G.PhoneView(Id(i), false)!).Me.Tc;
    }

    /// <summary>The user pressed 大風吹 (Switcheroo) and nothing happened: with no rival in its aim cone the sim refused it and the button
    /// stayed full. A charged talent now always fires (event `talent`, the 40 s recharge), with nobody near, in the match and in practice.</summary>
    [Theory]
    [InlineData("sugarRush", false)] [InlineData("groupHug", false)] [InlineData("iceRink", false)] [InlineData("towHook", false)] [InlineData("sootCloud", false)] [InlineData("switcheroo", false)]
    [InlineData("sugarRush", true)] [InlineData("groupHug", true)] [InlineData("iceRink", true)] [InlineData("towHook", true)] [InlineData("sootCloud", true)] [InlineData("switcheroo", true)]
    public void Every_talent_fires_with_no_rival_near(string talent, bool practice)
    {
        var r = new Rig(3, practice);
        r.G.DebugPlace(r.Id(0), 0f, 22f, 0f);          // facing north; the rivals far off to the south-west and south-east, behind it
        r.G.DebugPlace(r.Id(1), -18f, 40f, 0f);       // 25 m away: out of the hug's and the soot's reach
        r.G.DebugPlace(r.Id(2), 18f, 40f, 0f);
        r.Tick();
        r.Use(0, talent);
        Assert.True(r.Saw("talent", 0), talent);
        Assert.InRange(r.Recharge(0), 39.9f, 40f);
    }

    [Fact]
    public void Switcheroo_with_nobody_aimed_swaps_with_the_nearest_rival_and_alone_it_dashes()
    {
        var r = new Rig(3);
        r.G.DebugPlace(r.Id(0), 0f, 22f, 0f);          // facing north
        r.G.DebugPlace(r.Id(1), 0f, 34f, 0f);          // 12 m behind: not in the cone, the nearest
        r.G.DebugPlace(r.Id(2), 25f, 50f, 0f);
        r.Tick();
        var a = r.K(0); var b = r.K(1);
        r.Use(0, "switcheroo");
        Assert.True(r.Saw("switch", 0));
        Assert.Equal(r.Id(1), r.Seen.First(e => e.K == "switch").Q);
        Assert.InRange(r.K(0).Z, b.Z - 0.6f, b.Z + 0.6f);
        Assert.InRange(r.K(1).Z, a.Z - 0.6f, a.Z + 0.6f);

        // the last kart standing in practice (the others knocked out): a dash forward
        var q = new Rig(2, practice: true);
        q.G.DebugPlace(q.Id(0), 0f, 22f, 0f);
        q.G.DebugSetBalloons(q.Id(1), 0);
        q.Tick();
        q.Use(0, "switcheroo");
        Assert.True(q.Saw("talent", 0));
        Assert.False(q.Saw("switch", 0));
        Assert.True(q.K(0).Boosting);
    }

    [Fact]
    public void A_talent_pressed_while_falling_is_used_when_the_kart_is_back()
    {
        var r = new Rig(2);
        r.G.DebugPlace(r.Id(0), 0f, 22f, 0f);
        r.G.DebugPlace(r.Id(1), 0f, 4f, 0f);
        r.G.DebugFall(r.Id(0));
        // pressed in the last half second of the carry back (the fall and the carry take FallTicks + CarryTicks)
        r.Tick(JinglePop.FallTicks + JinglePop.CarryTicks - 30);
        Assert.Equal("carried", r.K(0).State);
        r.Use(0, "sugarRush");
        Assert.False(r.Saw("talent", 0), "not while carried");
        for (int t = 0; t < 45 && !r.Saw("talent", 0); t++) r.Tick();
        Assert.True(r.Saw("talent", 0), "kept and used once the kart is back");
        Assert.True(r.K(0).Boosting);
    }

    [Fact]
    public void Group_Hug_steers_each_rival_toward_the_nearest_other_rival_and_never_the_caster()
    {
        var r = new Rig(4);
        r.G.DebugPlace(r.Id(0), 0f, 20f, 0f);
        r.G.DebugPlace(r.Id(1), -5f, 12f, 0f);
        r.G.DebugPlace(r.Id(2), 5f, 12f, 0f);
        r.G.DebugPlace(r.Id(3), 0f, -25f, 0f);       // 45 m away
        r.Use(0, "groupHug");
        Assert.Equal(-1, r.G.DebugTalentState(r.Id(0)).HugBy);
        Assert.Equal(r.Id(0), r.G.DebugTalentState(r.Id(1)).HugBy);
        Assert.Equal(r.Id(0), r.G.DebugTalentState(r.Id(2)).HugBy);
        Assert.Equal(-1, r.G.DebugTalentState(r.Id(3)).HugBy);
        Assert.Equal(r.Id(2), r.G.DebugHugPartner(r.Id(1)));
        Assert.Equal(r.Id(1), r.G.DebugHugPartner(r.Id(2)));
        // driving with the wheel straight they turn into each other and bump
        r.Hold(1, Buttons.A); r.Hold(2, Buttons.A);
        float gap0 = MathF.Abs(r.K(1).X - r.K(2).X);
        for (int t = 0; t < 120 && !r.Saw("hugBump"); t++) r.Tick();
        Assert.True(r.Saw("hugBump") || MathF.Abs(r.K(1).X - r.K(2).X) < gap0 - 3f);
    }

    [Fact]
    public void Group_Hug_on_a_lone_rival_is_a_wobble()
    {
        var r = new Rig(2);
        r.G.DebugPlace(r.Id(0), 0f, 20f, 0f);
        r.G.DebugPlace(r.Id(1), 0f, 10f, 0f);
        r.Use(0, "groupHug");
        Assert.Equal(r.Id(0), r.G.DebugTalentState(r.Id(1)).HugBy);
        Assert.Equal(-1, r.G.DebugHugPartner(r.Id(1)));
        r.Hold(1, Buttons.A);
        float minH = float.MaxValue, maxH = float.MinValue;
        for (int t = 0; t < 90; t++) { r.Tick(); minH = MathF.Min(minH, r.K(1).Heading); maxH = MathF.Max(maxH, r.K(1).Heading); }
        Assert.True(maxH - minH > 0.15f, $"heading range {maxH - minH:F2} rad");
    }

    [Fact]
    public void Tow_Hook_reels_the_aimed_rival_in_and_meeting_steals_a_balloon()
    {
        var r = new Rig(2);
        r.G.DebugPlace(r.Id(0), 0f, 22f, 0f);        // facing north (-Z), the rival 18 m ahead
        r.G.DebugPlace(r.Id(1), 0f, 4f, 0f);
        int a0 = r.K(0).Balloons, b0 = r.K(1).Balloons;
        r.Hold(0, Buttons.A);                         // the tower keeps driving at its rival
        r.Use(0, "towHook");
        Assert.True(r.Saw("tow"));
        Assert.True(r.G.DebugTalentState(r.Id(1)).Towed);
        float z0 = r.K(1).Z;
        r.Tick(30);
        Assert.True(r.K(1).Z > z0 + 3f, $"the rival comes toward the tower ({z0:F1} -> {r.K(1).Z:F1})");
        for (int t = 0; t < 90 && !r.Saw("steal"); t++) r.Tick();
        Assert.True(r.Saw("steal"), "meeting is a ram, even at low speed");
        Assert.Equal(b0 - 1, r.K(1).Balloons);
        Assert.Equal(a0 + 1, r.K(0).Balloons);
        Assert.False(r.G.DebugTalentState(r.Id(1)).Towed);
    }

    [Fact]
    public void Tow_Hook_on_an_invulnerable_rival_pulls_but_steals_nothing_and_with_nobody_aimed_it_takes_the_nearest_or_dashes()
    {
        var r = new Rig(2);
        r.G.DebugPlace(r.Id(0), 0f, 22f, 0f);
        r.G.DebugPlace(r.Id(1), 0f, 4f, 0f);
        r.G.DebugInvuln(r.Id(1), 600);
        int b0 = r.K(1).Balloons;
        r.Use(0, "towHook");
        Assert.True(r.G.DebugTalentState(r.Id(1)).Towed);
        r.Tick(120);
        Assert.False(r.Saw("steal"));
        Assert.Equal(b0, r.K(1).Balloons);

        var q = new Rig(2);
        q.G.DebugPlace(q.Id(0), 0f, 22f, 0f);
        q.G.DebugPlace(q.Id(1), 0f, 40f, 0f);         // 18 m behind: nobody aimed, the nearest rival within reach is hooked
        q.Use(0, "towHook");
        Assert.True(q.Saw("tow"));
        Assert.True(q.Saw("talent"));
        Assert.True(q.G.DebugTalentState(q.Id(1)).Towed);

        var w = new Rig(2);
        w.G.DebugPlace(w.Id(0), 0f, -20f, 0f);
        w.G.DebugPlace(w.Id(1), 0f, 40f, 0f);         // 60 m behind: out of reach, the hook slings the kart on
        w.Use(0, "towHook");
        Assert.False(w.Saw("tow"));
        Assert.True(w.Saw("talent"));
        Assert.True(w.K(0).Boosting);
    }

    [Fact]
    public void A_wind_up_key_with_no_gremlin_out_any_more_is_used_on_the_own_kart()
    {
        var r = new Rig(2);
        r.G.DebugPlace(r.Id(0), 0f, 22f, 0f);
        r.G.DebugGrant(r.Id(0), 0, "windUpKey");
        r.Hold(0, Buttons.C); r.Tick(); r.Hold(0, Buttons.None);
        Assert.True(r.Saw("itemUse", 0));
        Assert.Equal("", r.K(0).Item0 ?? "");
        Assert.True(r.K(0).Boosting);
    }
}
