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
        public Rig(int n)
        {
            G = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0 } };
            Players = MinigameSimTests.MakePlayers(n);
            G.Start(Players, 5, false);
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
    public void Tow_Hook_on_an_invulnerable_rival_pulls_but_steals_nothing_and_with_nobody_aimed_it_is_not_spent()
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
        q.G.DebugPlace(q.Id(1), 0f, 40f, 0f);         // behind: nobody aimed
        q.Use(0, "towHook");
        Assert.False(q.Saw("tow"));
        Assert.False(q.Saw("talent"));
    }
}
