using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Jingle Rally items (JingleRally.Items.cs): boxes, each item's effect, odds by place, bots using them, determinism.</summary>
public class RallyItemsTests
{
    private readonly ITestOutputHelper _out;
    public RallyItemsTests(ITestOutputHelper o) => _out = o;

    private sealed class Rig
    {
        public readonly JingleRally G;
        public readonly List<MinigamePlayer> Players;
        public readonly List<FrameEvent> Events = new();
        private readonly HashSet<(int, string, int, int)> _seen = new();
        private readonly Dictionary<int, PlayerInput> _in = new();

        public Rig(int n, int seed = 7, RallyOptions? o = null)
        {
            G = new JingleRally { Options = o ?? new RallyOptions { Laps = 3, GhostSeconds = 0f, Santa = false, NoObstacles = true } };
            Players = MinigameSimTests.MakePlayers(n);
            G.Start(Players, seed, false);
        }

        public int Id(int i) => Players[i].PlayerId;

        /// <summary>Ticks with every kart on the gas (or the given input), collecting the events.</summary>
        private readonly Random _rng = new(3);

        /// <summary>Ticks with the bots driving (they follow the road; they may use what they pick up on the way).</summary>
        public void Drive(int ticks) => Run(ticks, id => G.BotInput(id, _rng, BotSkill.Expert));

        public void Run(int ticks, Func<int, PlayerInput>? input = null)
        {
            for (int t = 0; t < ticks && !G.IsFinished; t++)
            {
                foreach (var p in Players) _in[p.PlayerId] = input?.Invoke(p.PlayerId) ?? new PlayerInput(0f, 0f, Buttons.A, 0f, 0f, 0f, t);
                G.Tick(_in);
                Collect();
            }
        }

        public void Collect()
        {
            foreach (var e in ((RallyFrame)G.Snapshot()).Ev) if (_seen.Add((e.T, e.K, e.P, e.Q ?? -9))) Events.Add(e);
        }

        public bool Has(string kind, int victim, int item) => Events.Any(e => e.K == kind && e.P == victim && (int)(e.V ?? -1) == item);
    }

    /// <summary>A rig on the main straight: kart 0 at 40 m, the others ahead or behind it on the same line.</summary>
    private static Rig Line(params float[] at)
    {
        var r = new Rig(at.Length);
        for (int i = 0; i < at.Length; i++) r.G.DebugPlace(r.Id(i), at[i], 0f, 20f);
        return r;
    }

    [Fact]
    public void Driving_through_a_box_gives_an_item_after_the_roulette_and_the_box_comes_back()
    {
        var r = new Rig(1);
        var box = r.G.ItemBoxes[0];
        Assert.True(r.G.ItemBoxes.Count >= 6, "rows of boxes on the track");
        Assert.Equal(-1, r.G.ItemsOf(r.Id(0)).Slot0);
        // drive the kart over the first box: find its place along the road and put the kart just before it
        var m = r.G.Model;
        var tp = m.Project(box.X, box.Z, -1);
        float rel = m.RelToStart(tp.S);
        r.G.DebugPlace(r.Id(0), rel - 3f, tp.D, 12f);
        r.Run(30);
        var it = r.G.ItemsOf(r.Id(0));
        Assert.InRange(it.Slot0, 0, RallyItems.Count - 1);
        Assert.True(it.Rl0 > 0, "the roulette is running");
        var f = (RallyFrame)r.G.Snapshot();
        Assert.NotNull(f.Ib);
        Assert.True((f.Ib![0] & 1) != 0, "box 0 is down");
        Assert.Contains(r.Events, e => e.K == "item");
        r.Run(JingleRally.RouletteTicks);
        Assert.Equal(0, r.G.ItemsOf(r.Id(0)).Rl0);
        r.Run(JingleRally.BoxRespawnTicks);
        f = (RallyFrame)r.G.Snapshot();
        Assert.True(f.Ib == null || (f.Ib[0] & 1) == 0, "the box grew back");
    }

    [Fact]
    public void A_kart_driving_between_two_boxes_takes_neither_but_one_driving_into_a_box_takes_only_that_one()
    {
        // the user saw a kart take both boxes of a pair it drove between without touching either: a box is taken only by the kart's body
        var r0 = new Rig(1);
        var m = r0.G.Model;
        var boxes = r0.G.ItemBoxes;
        // the widest pair of neighbouring boxes in one row (same place along the road)
        int a = -1, b = -1; float bestGap = 0f;
        for (int i = 0; i < boxes.Count; i++)
            for (int j = 0; j < boxes.Count; j++)
            {
                if (i == j) continue;
                var ti = m.Project(boxes[i].X, boxes[i].Z, -1); var tj = m.Project(boxes[j].X, boxes[j].Z, -1);
                if (MathF.Abs(ti.S - tj.S) > 0.5f || tj.D <= ti.D) continue;
                bool between = false;
                for (int q = 0; q < boxes.Count; q++)
                {
                    if (q == i || q == j) continue;
                    var tq = m.Project(boxes[q].X, boxes[q].Z, -1);
                    if (MathF.Abs(tq.S - ti.S) < 0.5f && tq.D > ti.D && tq.D < tj.D) between = true;
                }
                float gap = (tj.D - ti.D) * ti.Half;
                if (!between && gap > bestGap) { bestGap = gap; a = i; b = j; }
            }
        Assert.True(a >= 0, "a row with two boxes side by side");
        // room for the kart's body between them, clear of both touch radii (the rows are five or six across: a narrow slot, but there is one)
        var shape = KartShapes.For(0);
        Assert.True(bestGap > 2f * (shape.HalfWidth + JingleRally.BoxTouchRadius) + 0.2f, $"neighbouring boxes {bestGap:F2} m apart: room for a kart between them");

        // 1. straight down the middle between the two: neither box is taken
        var r = new Rig(1);
        var ta = r.G.Model.Project(boxes[a].X, boxes[a].Z, -1); var tb = r.G.Model.Project(boxes[b].X, boxes[b].Z, -1);
        float rel = r.G.Model.RelToStart(ta.S);
        r.G.DebugPlace(r.Id(0), rel - 4f, (ta.D + tb.D) * 0.5f, 12f);
        r.Run(50);
        var f = (RallyFrame)r.G.Snapshot();
        Assert.True(!Down(f, a) && !Down(f, b), "a box between which the kart drove was taken");
        Assert.Equal(-1, r.G.ItemsOf(r.Id(0)).Slot0);

        // 2. straight at one of them: that one is taken, its neighbour is not
        r = new Rig(1);
        r.G.DebugPlace(r.Id(0), rel - 4f, ta.D, 12f);
        r.Run(50);
        f = (RallyFrame)r.G.Snapshot();
        Assert.True(Down(f, a), "the box the kart drove into was not taken");
        Assert.True(!Down(f, b), "the neighbouring box was taken too");
    }

    /// <summary>Box <paramref name="i"/> is down in the frame (30 boxes per word of <see cref="RallyFrame.Ib"/>).</summary>
    private static bool Down(RallyFrame f, int i) => f.Ib is { } w && i / 30 < w.Length && ((w[i / 30] >> (i % 30)) & 1) != 0;

    [Fact]
    public void A_snowball_hits_the_kart_ahead_and_spins_it_out()
    {
        var r = Line(40f, 60f);
        r.G.DebugGiveItem(r.Id(0), RallyItems.Snowball);
        r.G.DebugUseItem(r.Id(0));
        r.Run(90);
        Assert.Contains(r.Events, e => e.K == "itemUse" && e.P == r.Id(0) && e.Q == r.Id(1) && e.R > 10f);
        Assert.True(r.Has("itemHit", r.Id(1), RallyItems.Snowball), "the snowball hits");
        var hit = r.Events.First(e => e.K == "itemHit");
        Assert.Equal(r.Id(0), hit.Q);
        Assert.Equal(-1, r.G.ItemsOf(r.Id(0)).Slot0);
    }

    [Fact]
    public void A_bauble_shield_blocks_one_hit_and_the_kart_is_briefly_untouchable_after_a_hit()
    {
        var r = Line(40f, 60f);
        r.G.DebugGiveItem(r.Id(1), RallyItems.BaubleShield);
        r.G.DebugUseItem(r.Id(1));
        Assert.True((r.G.ItemFxOf(r.Id(1)) & RallyItems.FxShield) != 0);
        r.G.DebugGiveItem(r.Id(0), RallyItems.Snowball);
        r.G.DebugUseItem(r.Id(0));
        r.Run(90);
        Assert.Contains(r.Events, e => e.K == "block" && e.P == r.Id(1));
        Assert.DoesNotContain(r.Events, e => e.K == "itemHit");
        Assert.Equal(0, r.G.ItemFxOf(r.Id(1)) & RallyItems.FxShield);
    }

    [Fact]
    public void Cocoa_boosts_and_triple_cocoa_has_three_uses()
    {
        var r = Line(40f);
        r.G.DebugGiveItem(r.Id(0), RallyItems.TripleCocoa);
        for (int n = 0; n < 3; n++) { r.G.DebugUseItem(r.Id(0)); Assert.True(r.G.GetKart(r.Id(0)).Boosting); r.Run(30); }
        Assert.Equal(-1, r.G.ItemsOf(r.Id(0)).Slot0);
        Assert.Equal(3, r.Events.Count(e => e.K == "itemUse"));
    }

    [Theory]
    [InlineData(RallyItems.EggnogSlick)]
    [InlineData(RallyItems.PrankPresent)]
    [InlineData(RallyItems.JackInBox)]
    public void A_trap_dropped_behind_catches_the_kart_behind(int item)
    {
        var r = Line(60f, 45f);
        r.G.DebugGiveItem(r.Id(0), item);
        r.G.DebugUseItem(r.Id(0));
        Assert.Equal(1, r.G.ProjectileCount);
        r.Run(120);
        Assert.True(r.Has("itemHit", r.Id(1), item), "the kart behind drives into it");
        if (item == RallyItems.JackInBox) Assert.Contains(r.Events, e => e.K == "jump" && e.P == r.Id(1));
    }

    [Fact]
    public void The_robin_homes_in_on_the_kart_one_place_ahead()
    {
        var r = Line(40f, 75f, 110f);
        r.Run(5);
        r.G.DebugGiveItem(r.Id(0), RallyItems.Robin);
        r.G.DebugUseItem(r.Id(0));
        r.Run(240);
        Assert.True(r.Has("itemHit", r.Id(1), RallyItems.Robin));
        Assert.False(r.Has("itemHit", r.Id(2), RallyItems.Robin));
    }

    [Fact]
    public void The_leaders_robin_still_launches_flies_on_along_the_road_and_spares_the_karts_behind()
    {
        // the user could not use the robin (追蹤知更鳥): with nobody within 200 m one place ahead the sim refused it and the item stayed in the slot
        var r = Line(60f, 40f);
        r.Run(5);
        Assert.Equal(1, r.G.GetKart(r.Id(0)).Place);
        r.G.DebugGiveItem(r.Id(0), RallyItems.Robin);
        r.G.DebugUseItem(r.Id(0));
        r.Collect();
        Assert.Contains(r.Events, e => e.K == "itemUse" && e.P == r.Id(0) && (int)(e.V ?? -1) == RallyItems.Robin && e.Q == -1);
        Assert.Equal(-1, r.G.ItemsOf(r.Id(0)).Slot0);
        Assert.Equal(1, r.G.ProjectileCount);
        var f = (RallyFrame)r.G.Snapshot();
        var pj = Assert.Single(f.Pj!);
        Assert.Equal(RallyItems.PjRobin, pj.Ty);
        float s0 = r.G.Model.Project(pj.X, pj.Z, -1).S;
        r.Run(60);
        f = (RallyFrame)r.G.Snapshot();
        pj = Assert.Single(f.Pj!);
        var tp = r.G.Model.Project(pj.X, pj.Z, -1);
        Assert.True(r.G.Model.WrapS(tp.S - s0) > 30f, "it flies on ahead along the road");
        Assert.True(MathF.Abs(tp.D) < tp.Half, "over the road");
        r.Run(8 * 60);
        Assert.Equal(0, r.G.ProjectileCount);
        Assert.DoesNotContain(r.Events, e => e.K == "itemHit");
    }

    [Fact]
    public void A_robin_with_its_rival_out_of_reach_launches_anyway_and_homes_in_once_it_sees_one()
    {
        var r = Line(40f, 280f);
        r.Run(5);
        Assert.Equal(2, r.G.GetKart(r.Id(0)).Place);          // the kart ahead is 240 m up the road: more than the 200 m aim
        r.G.DebugGiveItem(r.Id(0), RallyItems.Robin);
        r.G.DebugUseItem(r.Id(0));
        r.Collect();
        Assert.Contains(r.Events, e => e.K == "itemUse" && e.P == r.Id(0) && (int)(e.V ?? -1) == RallyItems.Robin);
        Assert.Equal(1, r.G.ProjectileCount);
        r.Run(7 * 60, id => id == r.Id(1) ? PlayerInput.Idle : new PlayerInput(0f, 0f, Buttons.A, 0f, 0f, 0f, 0));
        Assert.True(r.Has("itemHit", r.Id(1), RallyItems.Robin), "it caught the kart up the road");
    }

    [Fact]
    public void The_snow_owl_flies_to_the_leader_and_dives_on_it()
    {
        var r = Line(20f, 50f, 70f, 90f, 110f, 160f);
        r.Run(5);
        Assert.Equal(1, r.G.GetKart(r.Id(5)).Place);
        r.G.DebugGiveItem(r.Id(0), RallyItems.SnowOwl);
        r.G.DebugUseItem(r.Id(0));
        r.Drive(8 * 60);
        Assert.Contains(r.Events, e => e.K == "owlDive" && e.P == r.Id(5));
        Assert.True(r.Has("itemHit", r.Id(5), RallyItems.SnowOwl));
    }

    [Fact]
    public void Blizzard_and_pudding_hit_the_others_but_spare_the_user()
    {
        var r = Line(40f, 60f, 80f, 20f);
        r.Run(5);
        r.G.DebugGiveItem(r.Id(3), RallyItems.Blizzard);
        r.G.DebugUseItem(r.Id(3));
        for (int i = 0; i < 3; i++) Assert.True((r.G.ItemFxOf(r.Id(i)) & RallyItems.FxFrost) != 0, $"kart {i} frosted");
        Assert.Equal(0, r.G.ItemFxOf(r.Id(3)) & RallyItems.FxFrost);
        r.Drive(240);     // frost and the invulnerability are over
        var placeBefore = Enumerable.Range(0, 4).ToDictionary(r.Id, i => r.G.GetKart(r.Id(i)).Place);
        r.G.DebugGiveItem(r.Id(0), RallyItems.PuddingSplat);
        r.G.DebugUseItem(r.Id(0));
        r.Collect();
        Assert.Contains(r.Events, e => e.K == "splat" && e.Q == r.Id(0));
        Assert.DoesNotContain(r.Events, e => e.K == "splat" && e.P == r.Id(0) && e.Q == r.Id(0));     // never on its own screen
        Assert.DoesNotContain(r.Events, e => e.K == "frost" && e.P == r.Id(3) && e.Q == r.Id(3));
        // only karts ahead get the pudding, and they show it
        foreach (var e in r.Events.Where(e => e.K == "splat" && e.Q == r.Id(0)))
        {
            Assert.True(placeBefore[e.P] < placeBefore[r.Id(0)], "only karts ahead get the pudding");
            Assert.True((r.G.ItemFxOf(e.P) & RallyItems.FxSplat) != 0);
        }
    }

    [Fact]
    public void Shooting_star_drives_itself_and_bowls_karts_aside()
    {
        var r = Line(40f, 46f);
        r.G.DebugGiveItem(r.Id(0), RallyItems.ShootingStar);
        r.G.DebugUseItem(r.Id(0));
        float p0 = r.G.GetKart(r.Id(0)).Progress;
        // the player lets go of everything: the star steers and accelerates
        r.Run(120, _ => PlayerInput.Idle);
        Assert.True((r.G.ItemFxOf(r.Id(0)) & RallyItems.FxStar) != 0);
        Assert.True(r.G.GetKart(r.Id(0)).Progress > p0 + 40f, "it flies on by itself");
        Assert.True(r.Has("itemHit", r.Id(1), RallyItems.ShootingStar), "the kart in the way is bowled aside");
    }

    [Fact]
    public void Gift_swap_trades_places_with_a_kart_ahead()
    {
        var r = Line(40f, 70f);
        r.Run(5);
        Assert.Equal(2, r.G.GetKart(r.Id(0)).Place);
        r.G.DebugGiveItem(r.Id(0), RallyItems.GiftSwap);
        r.G.DebugUseItem(r.Id(0));
        r.Run(2);
        Assert.Contains(r.Events, e => e.K == "swap" && e.P == r.Id(0) && e.Q == r.Id(1));
        Assert.Equal(1, r.G.GetKart(r.Id(0)).Place);
        Assert.True(r.G.GetKart(r.Id(0)).Progress > r.G.GetKart(r.Id(1)).Progress + 20f);
    }

    /// <summary>The same silent refusal as the robin's and the Switcheroo's: the Gift Swap and the Mistletoe with nobody within reach ahead
    /// and the Snow Owl thrown by the leader stayed in the slot and nothing happened. They are always used now.</summary>
    [Fact]
    public void The_leaders_gift_swap_mistletoe_and_snow_owl_are_used_not_kept()
    {
        foreach (int item in new[] { RallyItems.GiftSwap, RallyItems.Mistletoe, RallyItems.SnowOwl })
        {
            var r = Line(200f, 40f, 30f);
            r.Run(5);
            Assert.Equal(1, r.G.GetKart(r.Id(0)).Place);
            r.G.DebugGiveItem(r.Id(0), item);
            r.G.DebugUseItem(r.Id(0));
            r.Collect();
            Assert.Contains(r.Events, e => e.K == "itemUse" && e.P == r.Id(0) && (int)(e.V ?? -1) == item);
            Assert.Equal(-1, r.G.ItemsOf(r.Id(0)).Slot0);
            Assert.Equal(1, r.G.GetKart(r.Id(0)).Place);                 // never a swap down the order
            if (item == RallyItems.SnowOwl)
            {
                // it dives on the best placed rival instead (the kart in second)
                r.Drive(6 * 60);
                Assert.Contains(r.Events, e => e.K == "owlDive" && e.P == r.Id(1));
                Assert.DoesNotContain(r.Events, e => e.K == "itemHit" && e.P == r.Id(0));
            }
            else
            {
                r.Run(1);
                Assert.True(r.G.GetKart(r.Id(0)).Boosting, $"item {item}: a dash forward");
                if (item == RallyItems.Mistletoe) Assert.Contains(r.Events, e => e.K == "slingshot" && e.P == r.Id(0));
            }
        }
        // and a kart whose next rivals are all far ahead swaps nothing either: it dashes
        var f = Line(40f, 260f);
        f.Run(5);
        f.G.DebugGiveItem(f.Id(0), RallyItems.GiftSwap);
        f.G.DebugUseItem(f.Id(0));
        f.Run(1);
        Assert.Equal(-1, f.G.ItemsOf(f.Id(0)).Slot0);
        Assert.DoesNotContain(f.Events, e => e.K == "swap");
        Assert.True(f.G.GetKart(f.Id(0)).Boosting);
    }

    [Fact]
    public void Mistletoe_pulls_the_kart_toward_the_one_ahead()
    {
        var r = Line(40f, 75f);
        r.Run(5);
        float gap0 = r.G.GetKart(r.Id(1)).Progress - r.G.GetKart(r.Id(0)).Progress;
        r.G.DebugGiveItem(r.Id(0), RallyItems.Mistletoe);
        r.G.DebugUseItem(r.Id(0));
        var f = (RallyFrame)r.G.Snapshot();
        Assert.Equal(r.Id(1), f.K[0].Tg);
        r.Drive(160);
        float gap1 = r.G.GetKart(r.Id(1)).Progress - r.G.GetKart(r.Id(0)).Progress;
        Assert.True(gap1 < gap0 - 5f, $"gap {gap0:F1} -> {gap1:F1}");
        Assert.Contains(r.Events, e => e.K == "slingshot" && e.P == r.Id(0));
        Assert.Single(r.Events, e => e.K == "slingshot" && e.P == r.Id(0));
    }

    [Fact]
    public void Snowball_trio_orbits_as_a_shield_and_throws_one_at_a_time()
    {
        var r = Line(40f, 60f);
        r.G.DebugGiveItem(r.Id(1), RallyItems.SnowballTrio);
        Assert.Equal(3, (r.G.ItemFxOf(r.Id(1)) >> RallyItems.FxOrbitShift) & 3);
        r.G.DebugGiveItem(r.Id(0), RallyItems.Snowball);
        r.G.DebugUseItem(r.Id(0));
        r.Run(90);
        Assert.Contains(r.Events, e => e.K == "block" && e.P == r.Id(1));
        Assert.Equal(2, (r.G.ItemFxOf(r.Id(1)) >> RallyItems.FxOrbitShift) & 3);
        r.G.DebugUseItem(r.Id(1));
        Assert.Equal(1, (r.G.ItemFxOf(r.Id(1)) >> RallyItems.FxOrbitShift) & 3);
    }

    [Fact]
    public void Every_item_can_be_used_and_reaches_the_wire()
    {
        for (int item = 0; item < RallyItems.Count; item++)
        {
            var r = Line(40f, 70f, 20f, 100f, 120f, 140f);
            r.Run(5);
            r.G.DebugGiveItem(r.Id(0), item);
            r.G.DebugUseItem(r.Id(0));
            r.Collect();
            Assert.True(r.Events.Any(e => e.K == "itemUse" && (int)e.V! == item), $"{RallyItems.Names[item]} was used");
            r.Run(30);
            var f = (RallyFrame)r.G.Snapshot();
            var v = (RallyView)r.G.PhoneView(r.Id(2), true)!;
            Assert.NotNull(v.Me.It);
            Assert.Equal(6, v.Me.It!.Length);
            _ = f;
        }
    }

    [Fact]
    public void Odds_follow_the_place()
    {
        const int n = 12;
        // the leader-hunter never for the top four and only in a field of five or more; the big catch-up items only in the back half
        for (int p = 1; p <= 4; p++) Assert.Equal(0, RallyItems.Weight(RallyItems.SnowOwl, p, n));
        Assert.True(RallyItems.Weight(RallyItems.SnowOwl, 12, n) > 0);
        Assert.Equal(0, RallyItems.Weight(RallyItems.SnowOwl, 4, 4));
        foreach (int big in new[] { RallyItems.ShootingStar, RallyItems.GoldenBell, RallyItems.Blizzard, RallyItems.GiftSwap })
        {
            for (int p = 1; p <= n / 2; p++) Assert.Equal(0, RallyItems.Weight(big, p, n));
            Assert.True(RallyItems.Weight(big, n, n) > 0);
        }
        // the owl is rare even at the back
        int Total(int p) => Enumerable.Range(0, RallyItems.Count).Sum(it => RallyItems.Weight(it, p, n));
        Assert.True(RallyItems.Weight(RallyItems.SnowOwl, n, n) / (float)Total(n) < 0.05f);
        // the leader gets mostly defence and traps, the last mostly catch-up
        int[] defence = [RallyItems.BaubleShield, RallyItems.EggnogSlick, RallyItems.PrankPresent, RallyItems.JackInBox, RallyItems.SnowballTrio];
        int[] catchUp = [RallyItems.ShootingStar, RallyItems.GoldenBell, RallyItems.TripleCocoa, RallyItems.Robin, RallyItems.Mistletoe, RallyItems.Blizzard, RallyItems.GiftSwap, RallyItems.SnowOwl, RallyItems.PuddingSplat];
        float Share(int[] set, int p) => set.Sum(it => RallyItems.Weight(it, p, n)) / (float)Total(p);
        _out.WriteLine($"defence: 1st {Share(defence, 1):P0}, last {Share(defence, n):P0}; catch-up: 1st {Share(catchUp, 1):P0}, last {Share(catchUp, n):P0}");
        Assert.True(Share(defence, 1) > 0.45f);
        Assert.True(Share(catchUp, n) > 0.5f);
        Assert.True(Share(catchUp, 1) < 0.05f);
        Assert.True(Share(defence, n) < 0.2f);
        // nothing that needs a kart ahead for the leader
        Assert.Equal(0, RallyItems.Weight(RallyItems.Robin, 1, n));
        Assert.Equal(0, RallyItems.Weight(RallyItems.Mistletoe, 1, n));
    }

    private static (List<FrameEvent> Ev, int Ticks, JingleRally G, List<MinigamePlayer> P) BotRace(int n, int seed, int seconds, RallyOptions? o = null, BotSkill skill = BotSkill.Normal) =>
        BotRace(n, seed, seconds, o, skill, out _);

    /// <summary>A bot race; <paramref name="worstStall"/>: the longest time (s) a kart that was racing made no new progress.</summary>
    private static (List<FrameEvent> Ev, int Ticks, JingleRally G, List<MinigamePlayer> P) BotRace(int n, int seed, int seconds, RallyOptions? o, BotSkill skill, out float worstStall)
    {
        var g = new JingleRally { Options = o ?? new RallyOptions { Laps = 3 } };
        var players = MinigameSimTests.MakePlayers(n);
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
        g.Start(players, seed, false);
        var inputs = new Dictionary<int, PlayerInput>();
        var ev = new List<FrameEvent>(); var seen = new HashSet<(int, string, int, int)>();
        var best = new float[n]; var since = new int[n]; worstStall = 0f;
        int t = 0;
        for (; t < seconds * 60 && !g.IsFinished; t++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], skill);
            g.Tick(inputs);
            foreach (var e in ((RallyFrame)g.Snapshot()).Ev) if (seen.Add((e.T, e.K, e.P, e.Q ?? -9))) ev.Add(e);
            for (int i = 0; i < n; i++)
            {
                var k = g.GetKart(players[i].PlayerId);
                if (k.Progress > best[i] + 0.02f || k.Finished) { best[i] = MathF.Max(best[i], k.Progress); since[i] = t; }
                else worstStall = MathF.Max(worstStall, (t - since[i]) / 60f);
            }
        }
        return (ev, t, g, players);
    }

    [Fact]
    public void Bots_pick_up_and_use_items_often_in_a_90_second_race()
    {
        var (ev, _, _, _) = BotRace(8, 21, 90);
        int uses = ev.Count(e => e.K == "itemUse"), picks = ev.Count(e => e.K == "item"), hits = ev.Count(e => e.K == "itemHit");
        var byItem = ev.Where(e => e.K == "itemUse").GroupBy(e => RallyItems.Names[(int)e.V!]).OrderBy(gr => gr.Key).Select(gr => $"{gr.Key}={gr.Count()}");
        _out.WriteLine($"8 bots, 90 s: {picks} pickups, {uses} uses, {hits} hits, {ev.Count(e => e.K == "block")} blocks: {string.Join(", ", byItem)}");
        Assert.True(uses >= 40, $"{uses} item uses");
        Assert.True(hits >= 8, $"{hits} item hits");
        Assert.True(uses >= picks * 0.7, "what they pick up they use");
        // every user is a bot of the race, every use carries the item
        Assert.All(ev.Where(e => e.K == "itemUse"), e => Assert.InRange((int)e.V!, 0, RallyItems.Count - 1));
    }

    [Fact]
    public void The_item_wire_stays_small()
    {
        var (_, _, g, players) = BotRace(14, 8, 45);
        int me = players[2].PlayerId;
        string lean = PartyElephant.Core.CoreJson.Serialize(g.PhoneView(me, false));
        string tv = PartyElephant.Core.CoreJson.Serialize(g.Snapshot());
        _out.WriteLine($"with items, 14 karts: phone view {lean.Length} bytes, TV frame {tv.Length} bytes");
        Assert.Contains("\"it\":[", lean);
        Assert.InRange(lean.Length, 100, 2600);
        Assert.InRange(tv.Length, 100, 4096 * 4);
    }

    [Fact]
    public void A_race_with_items_is_deterministic()
    {
        var a = BotRace(8, 5, 70);
        var b = BotRace(8, 5, 70);
        Assert.Equal(a.Ev.Count, b.Ev.Count);
        Assert.Equal(a.Ev, b.Ev);
        Assert.True(a.Ev.Count(e => e.K == "itemUse") > 10);
        foreach (var p in a.P) Assert.Equal(a.G.GetKart(p.PlayerId), b.G.GetKart(p.PlayerId));
    }

    [Theory]
    [InlineData(12, 9)]
    [InlineData(36, 136)]
    public void Bots_still_finish_a_race_with_items_without_long_stalls(int n, int seed)
    {
        var (ev, ticks, g, players) = BotRace(n, seed, 600, new RallyOptions { Laps = 3, FinishCountdownSeconds = 90f, LastKartSeconds = 90f }, BotSkill.Normal, out float stall);
        int falls = ev.Count(e => e.K == "fell");
        string Cause(FrameEvent f)
        {
            var h = ev.LastOrDefault(h => h.K is "itemHit" or "frost" or "splat" or "swap" && (h.P == f.P || h.Q == f.P && h.K == "swap") && h.T <= f.T);
            return h.K == null || f.T - h.T > 300 ? "-" : $"{h.K}:{RallyItems.Names[(int)h.V!]}@{(f.T - h.T) / 60f:F1}";
        }
        _out.WriteLine("falls: " + string.Join(", ", ev.Where(f => f.K == "fell").Select(Cause)));
        _out.WriteLine($"{n} bots with items: race {ticks / 60.0:F1} s, worst stall {stall:F1} s, falls {falls}, uses {ev.Count(e => e.K == "itemUse")}, hits {ev.Count(e => e.K == "itemHit")}");
        Assert.True(g.IsFinished);
        Assert.All(players, p => Assert.True(g.GetKart(p.PlayerId).Finished, $"kart {p.PlayerId} finished"));
        Assert.True(falls <= n, $"{falls} falls");
        Assert.True(stall < 13f, $"a kart made no progress for {stall:F1} s");     // a fall at a gap and the ride back included
    }

    [Fact]
    public void The_host_play_judge_reads_Rally_item_hits()
    {
        var j = new PartyElephant.Core.Broadcast.PlayJudge("rally");
        var states = new Dictionary<int, PartyElephant.Core.Broadcast.PlayState> { [1] = new(0, 0, 0, 1, 0), [2] = new(0, 40, 0, 2, 0) };
        // 2 throws a snowball at the leader 1 from 34 m and hits it
        Assert.Empty(j.Feed([new FrameEvent(100, "itemUse", 2, RallyItems.Snowball, 1, 34f)], 100, states));
        var plays = j.Feed([new FrameEvent(130, "itemHit", 1, RallyItems.Snowball, 2, 34f)], 130, states);
        var p = Assert.Single(plays);
        Assert.Equal("leader", p.Kind); Assert.Equal(2, p.PlayerId); Assert.Equal(1, p.OtherId); Assert.Equal(34f, p.Range);
        Assert.Equal("Snowball", PartyElephant.Core.Broadcast.PlayNames.Of("en", "rally", p.ItemId, false));
        Assert.Equal("熱可可噴射", PartyElephant.Core.Broadcast.PlayNames.Of("zh-TW", "rally", RallyItems.CocoaTurbo, false));   // the Rally name, not Pop's
        // a shield put up just before a hit is a save
        Assert.Empty(j.Feed([new FrameEvent(200, "itemUse", 1, RallyItems.BaubleShield)], 200, states));
        Assert.Contains(j.Feed([new FrameEvent(230, "block", 1, RallyItems.Snowball, 2)], 230, states), x => x.Kind == "save" && x.PlayerId == 1);
        // a candy cane that hits two karts is a multi
        Assert.Contains(j.Feed([new FrameEvent(400, "itemUse", 2, RallyItems.CandyCane), new FrameEvent(410, "itemHit", 1, RallyItems.CandyCane, 2, 9f),
            new FrameEvent(410, "itemHit", 3, RallyItems.CandyCane, 2, 9f)], 410, states), x => x.Kind == "multi" && x.Victims == 2);
    }
}
