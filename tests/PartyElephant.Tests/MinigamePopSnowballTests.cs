using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Jingle Pop's staple throw (docs/POP.md "Items"): the single Snowball pops a kart ahead, flies backward while braking, bounces once off a
/// wall and dies on the next; it is about a third of all draws; item boxes come back after 3 s; bots throw and use their items often.</summary>
public class MinigamePopSnowballTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;

    private sealed class Rig
    {
        public readonly JinglePop G;
        public readonly List<MinigamePlayer> Players;
        public readonly Dictionary<int, PlayerInput> In = new();
        public readonly List<FrameEvent> Ev = new();
        private int _seq;
        public Rig(int n = 3)
        {
            G = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0, Santa = false } };
            Players = MinigameSimTests.MakePlayers(n);
            G.Start(Players, 5, false);
            for (int i = 0; i < n; i++) { G.DebugGhost(Id(i), 0); G.DebugPlace(Id(i), -20f + 4f * i, 24f + (i % 2) * 3f, 0f); }
            Hold();
        }
        public int Id(int i) => Players[i].PlayerId;
        public PopKartInfo K(int i) => G.GetKart(Id(i));
        /// <summary>Sets the held buttons of a kart (kept every tick until changed).</summary>
        public void Hold(int i = -1, Buttons b = Buttons.None)
        {
            if (i < 0) { foreach (var p in Players) In[p.PlayerId] = new PlayerInput(0, 0, Buttons.None, 0, 0, 0, ++_seq); return; }
            In[Id(i)] = new PlayerInput(0, 0, b, 0, 0, 0, ++_seq);
        }
        public void Tick(int n = 1)
        {
            for (int t = 0; t < n; t++)
            {
                G.Tick(In);
                var f = (PopFrame)G.Snapshot();
                foreach (var e in f.Ev) if (e.T == f.T) Ev.Add(e);
                foreach (var p in Players) In[p.PlayerId] = In[p.PlayerId] with { Seq = ++_seq };
            }
        }
        /// <summary>Presses C once on top of the held buttons.</summary>
        public void Throw(int i)
        {
            var held = In[Id(i)].Buttons;
            In[Id(i)] = new PlayerInput(0, 0, held | Buttons.C, 0, 0, 0, ++_seq);
            Tick();
            In[Id(i)] = new PlayerInput(0, 0, held, 0, 0, 0, ++_seq);
        }
    }

    [Fact]
    public void A_snowball_pops_a_kart_ahead_with_the_aim_assist()
    {
        var r = new Rig();
        // the thrower faces +X; the target is 20 m ahead and 2.5 m off the line (7 degrees: inside the 12 degree assist, outside the ball's own reach)
        r.G.DebugPlace(r.Id(0), -12f, 10f, MathF.PI / 2f);
        r.G.DebugPlace(r.Id(1), 8f, 12.5f, MathF.PI / 2f);
        r.G.DebugPlace(r.Id(2), -20f, -24f, 0f);
        r.G.DebugGrant(r.Id(0), 0, "snowball");
        r.Tick(2);
        r.Throw(0);
        Assert.Contains(r.Ev, e => e.K == "itemUse" && e.V == PopItems.Snowball);
        Assert.Contains(r.Ev, e => e.K == "throw" && e.P == r.Id(0) && e.Q == r.Id(1) && e.V == 0);
        Assert.Equal("", r.K(0).Item0);                     // one charge: the slot is empty
        r.Tick(50);
        Assert.Equal(2, r.K(1).Balloons);
        Assert.Contains(r.Ev, e => e.K == "itemHit" && e.P == r.Id(1) && e.Q == r.Id(0) && e.V == PopCause.Snowball);
        Assert.Contains(r.Ev, e => e.K == "snowHit" && e.P == r.Id(1) && e.V == 0);
        Assert.Equal(0, r.G.ProjectileCount);
    }

    [Fact]
    public void A_snowball_thrown_while_braking_flies_backward_and_hits_a_chaser()
    {
        var r = new Rig();
        // the thrower drives +X; a chaser 12 m behind closes in at 16 m/s
        r.G.DebugPlace(r.Id(0), 2f, 10f, MathF.PI / 2f, 10f);
        r.G.DebugPlace(r.Id(1), -10f, 10f, MathF.PI / 2f, 16f);
        r.G.DebugPlace(r.Id(2), -20f, -24f, 0f);
        r.Hold(1, Buttons.A);
        r.G.DebugGrant(r.Id(0), 0, "snowball");
        r.Hold(0, Buttons.B);                                // braking: B without A
        r.Throw(0);
        Assert.Contains(r.Ev, e => e.K == "throw" && e.P == r.Id(0) && e.V == 1);
        r.Tick(40);
        Assert.Equal(2, r.K(1).Balloons);
        Assert.Contains(r.Ev, e => e.K == "snowHit" && e.P == r.Id(1) && e.Q == r.Id(0) && ((int)(e.V ?? 0) & 1) == 1);
    }

    [Fact]
    public void A_snowball_thrown_without_braking_does_not_hit_the_chaser_behind()
    {
        var r = new Rig();
        r.G.DebugPlace(r.Id(0), 2f, 10f, MathF.PI / 2f, 10f);
        r.G.DebugPlace(r.Id(1), -10f, 10f, MathF.PI / 2f, 16f);
        r.G.DebugPlace(r.Id(2), -20f, -24f, 0f);
        r.Hold(1, Buttons.A);
        r.G.DebugGrant(r.Id(0), 0, "snowball");
        r.Hold(0, Buttons.A);
        r.Throw(0);
        Assert.Contains(r.Ev, e => e.K == "throw" && e.V == 0);
        r.Tick(40);
        Assert.Equal(3, r.K(1).Balloons);
    }

    [Fact]
    public void A_snowball_bounces_once_off_a_wall_and_the_next_wall_ends_it()
    {
        // nine players: the middle ring with the gift-box maze. Thrown diagonally into the corner of two maze walls (mz3 the side wall at
        // x -10, mz1 the front wall at z 40): off the side wall once, then the front wall ends it, long before its reach runs out
        var r = new Rig(9);
        for (int i = 1; i < 9; i++) r.G.DebugPlace(r.Id(i), -40f + 3f * i, -10f + (i % 3) * 4f, 0f);
        r.G.DebugPlace(r.Id(0), -14f, 46f, MathF.PI / 4f);
        r.G.DebugGrant(r.Id(0), 0, "snowball");
        r.Tick(2);
        r.Throw(0);
        int t = 0;
        while (r.G.ProjectileCount > 0 && t < 120) { r.Tick(); t++; }
        _out.WriteLine($"gone after {t} ticks; events: {string.Join(",", r.Ev.Where(e => e.K.StartsWith("snow")).Select(e => e.K))}");
        Assert.Equal(1, r.Ev.Count(e => e.K == "snowBounce"));
        Assert.Equal(1, r.Ev.Count(e => e.K == "snowSplat"));
        Assert.True(t < JinglePop.SnowballLifeTicks - 10, $"ended by its reach, not by the second wall ({t} ticks)");
    }

    [Fact]
    public void The_glass_rim_bounces_a_snowball_back_into_the_arena()
    {
        var r = new Rig();
        // straight at the glass from 6 m in: it comes back past the thrower (who is never hit by his own ball) and flies on until its reach runs out
        r.G.DebugPlace(r.Id(0), 0f, -27f, 0f);
        r.G.DebugPlace(r.Id(1), 20f, 20f, 0f);
        r.G.DebugPlace(r.Id(2), -20f, 20f, 0f);
        r.G.DebugGrant(r.Id(0), 0, "snowball");
        r.Tick(2);
        r.Throw(0);
        r.Tick(80);
        Assert.Equal(1, r.Ev.Count(e => e.K == "snowBounce"));
        Assert.Equal(3, r.K(0).Balloons);
        Assert.Equal(0, r.G.ProjectileCount);
    }

    [Fact]
    public void The_snowball_is_a_third_of_all_draws_in_every_column_and_the_triple_is_rarer_for_trailing_karts()
    {
        Assert.Equal(PopItems.Snowball, JinglePop.ItemIndex("snowball"));
        Assert.Equal(PopItems.TripleSnowball, JinglePop.ItemIndex("tripleSnowball"));
        Assert.Equal(2, PopItems.TripleSnowball);           // the wire id of the orbiting three stays
        foreach (bool grem in new[] { false, true })
            for (int col = 0; col < 3; col++)
            {
                int total = 0;
                for (int it = 0; it < PopItems.Odds.Length; it++) total += JinglePop.Weight(it, col, grem);
                double share = JinglePop.Weight(PopItems.Snowball, col, grem) / (double)total;
                _out.WriteLine($"column {col} gremlins {grem}: snowball {share:P1}, triple {JinglePop.Weight(PopItems.TripleSnowball, col, grem) / (double)total:P1}");
                Assert.InRange(share, 0.30, 0.35);
            }
        Assert.True(JinglePop.Weight(PopItems.TripleSnowball, 2, false) < JinglePop.Weight(PopItems.TripleSnowball, 1, false));
        Assert.True(JinglePop.Weight(PopItems.TripleSnowball, 1, false) < JinglePop.Weight(PopItems.TripleSnowball, 0, false));
        Assert.Equal(1, JinglePop.ItemCharges(PopItems.Snowball));
        Assert.Equal(3, JinglePop.ItemCharges(PopItems.TripleSnowball));
    }

    [Fact]
    public void Item_draws_in_play_give_the_snowball_about_a_third_of_the_time()
    {
        // many pickups by bots: the share of snowballs among the drawn items
        var m = new PopBotsTests.Match(8, 4);
        int items = 0, snow = 0;
        for (int t = 0; t < 60 * 120 && !m.G.IsFinished; t++)
        {
            m.Step();
            var f = (PopFrame)m.G.Snapshot();
            foreach (var e in f.Ev) if (e.T == f.T && e.K == "item") { items++; if (e.V == PopItems.Snowball) snow++; }
        }
        _out.WriteLine($"{items} draws, {snow} snowballs ({snow / (double)Math.Max(1, items):P0})");
        Assert.True(items >= 40, $"{items} draws");
        Assert.InRange(snow / (double)items, 0.2, 0.45);
    }

    [Fact]
    public void An_item_box_comes_back_two_seconds_after_it_is_taken()
    {
        Assert.Equal(2 * 60, JinglePop.BoxRespawnTicks);
        var r = new Rig();
        var boxes = r.G.Model.Boxes;
        int b = Array.FindIndex(boxes, x => x.Spin == 0f && x.Y < 0.5f);
        Assert.True(b >= 0);
        var (bx, bz) = r.G.Model.BoxPos(boxes[b], 0f);
        r.G.DebugPlace(r.Id(0), bx, bz, 0f);
        int down = -1;
        for (int t = 0; t < 10 && down < 0; t++) { r.Tick(); if (((PopFrame)r.G.Snapshot()).Bx[b] == 0) down = t; }
        Assert.True(down >= 0, "the box was not taken");
        r.G.DebugPlace(r.Id(0), -20f, 24f, 0f);              // away, so it does not take it again
        int up = -1;
        for (int t = 1; t <= 300 && up < 0; t++) { r.Tick(); if (((PopFrame)r.G.Snapshot()).Bx[b] == 1) up = t; }
        Assert.InRange(up, 2 * 60 - 1, 2 * 60 + 1);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(11)]
    public void Bots_use_their_items_often_in_an_eight_bot_match(int seed)
    {
        // the item camera needs something to film (the user saw almost no item use in demos): a bot holding an item uses it within seconds, and
        // the field uses many. Measured before the snowball and the 3 s boxes (same seeds, 90 s or the end): 24 and 23 uses, one per 10 to 14 s of a
        // living bot; after: 75 and 48, one per 4 to 5 s; held about 3 s per use
        var m = new PopBotsTests.Match(8, seed, new PopOptions { Santa = false });
        int uses = 0, throws = 0, back = 0, snowHits = 0, holdTicks = 0;
        for (int t = 0; t < 60 * 90 && !m.G.IsFinished; t++)
        {
            m.Step();
            foreach (var p in m.Players) { var k = m.G.GetKart(p.PlayerId); if (k.Item0 != "" && k.State is not ("gremlin" or "gremdead" or "knocked" or "gone")) holdTicks++; }
            var f = (PopFrame)m.G.Snapshot();
            foreach (var e in f.Ev)
            {
                if (e.T != f.T) continue;
                if (e.K == "itemUse") uses++;
                else if (e.K == "throw") { throws++; if (e.V == 1) back++; }
                else if (e.K == "snowHit") snowHits++;
            }
        }
        double holdSecs = holdTicks / 60.0;
        _out.WriteLine($"seed {seed}: {m.Ticks / 60.0:F0} s, {uses} item uses ({throws} throws, {back} backward, {snowHits} snowball pops), " +
            $"held {holdSecs:F0} kart-seconds = one use per {holdSecs / Math.Max(1, uses):F1} s held");
        Assert.True(uses >= 30, $"only {uses} item uses in an 8-bot match");   // a kart with both slots full breaks the boxes it drives through (denying the karts behind), so a little fewer
        Assert.True(holdSecs / uses <= 10.0, $"one use per {holdSecs / uses:F1} s held");
        Assert.True(throws >= 10, $"{throws} throws");   // 2 s boxes: more items, shorter matches (seed 11 ends at 39 s with 11 throws)
        Assert.True(back >= 1, "no backward throw");
    }
}
