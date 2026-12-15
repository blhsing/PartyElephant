using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Tests;

/// <summary>
/// Santa's Workshop Run layout (tools/rally_map/gen_santa_workshop_run.mjs, docs/SANTA_WORKSHOP_RUN.md): speed strips that cover a third to a half of
/// the road, so going over or round them is a choice; rows of four to six item boxes across the road, evenly spaced, that bots line their way
/// through; gift box elements that are back a second after a kart opens them.
/// </summary>
public class RallySantaLayoutTests
{
    private static RallyTrack Santa => RallyTracks.Get(RallyTracks.DefaultId);

    [Fact]
    public void Every_speed_strip_covers_a_third_to_a_half_of_the_road_and_leaves_plain_road_beside_it()
    {
        var strips = Santa.Elements.Where(e => SpeedStrips.IsStripKind(e.Kind)).ToArray();
        Assert.True(strips.Length >= 15, $"{strips.Length} strips");
        foreach (var e in strips)
        {
            float share = (e.LatMax - e.LatMin) / 2f;               // lateral is a fraction of the half width
            Assert.InRange(share, 0.33f, 0.5f);
            float free = MathF.Max(e.LatMin + 1f, 1f - e.LatMax) / 2f;
            Assert.True(free >= 0.25f, $"{e.Id}: only {free:P0} of the road beside it");
        }
    }

    [Fact]
    public void Item_box_rows_have_four_to_six_boxes_evenly_spread_across_the_road()
    {
        var t = Santa;
        var m = new RallyTrackModel(t);
        var rows = t.ItemBoxes.GroupBy(b => b.U).ToArray();
        Assert.True(rows.Length >= 15, $"{rows.Length} rows");
        foreach (var row in rows)
        {
            var lat = row.Select(b => b.Lateral).OrderBy(x => x).ToArray();
            float width = 2f * m.PositionAt(m.SAtU(row.Key), 0f).Half;
            Assert.InRange(lat.Length, 4, 6);
            if (width >= 17f) Assert.Equal(6, lat.Length);
            Assert.True(MathF.Abs(lat[0] + lat[^1]) < 0.01f, $"row at u {row.Key} is not centred");
            float gap = lat[1] - lat[0];
            for (int i = 2; i < lat.Length; i++) Assert.True(MathF.Abs(lat[i] - lat[i - 1] - gap) < 0.01f, $"row at u {row.Key} is not evenly spaced");
            Assert.True(lat[^1] <= 0.8f, $"row at u {row.Key}: a box by the road edge");
        }
    }

    [Fact]
    public void A_gift_box_is_back_one_second_after_a_kart_opens_it()
    {
        Assert.Equal(1f, JingleRally.GiftRespawnSeconds);
        var gifts = Santa.Elements.Where(e => e.Kind == "giftBox").ToArray();
        Assert.NotEmpty(gifts);
        Assert.All(gifts, e => Assert.Equal(1f, e.V("respawn", JingleRally.GiftRespawnSeconds)));

        // two karts that pass through each other (ghosts): A opens the box, B comes through at once (nothing) and again a second later (back)
        var g = new JingleRally { Options = new RallyOptions { Track = Santa, Laps = 3, GhostSeconds = 1000f, Santa = false, NoObstacles = true, Items = false, NoTalents = true } };
        var players = MinigameSimTests.MakePlayers(2);
        g.Start(players, 7, false);
        int a = players[0].PlayerId, b = players[1].PlayerId;
        var m = g.Model;
        var gift = m.Elements.First(e => e.Data.Id == "bonbon");
        float rel = m.RelToStart(gift.S0), d = gift.LatMid * gift.Half;
        var seen = new HashSet<(int, string, int)>();
        int opened = -1;
        int Opens(int ticks, int who, float gasA = 1f)
        {
            int n = 0;
            for (int t = 0; t < ticks; t++)
            {
                g.Tick(new Dictionary<int, PlayerInput> { [a] = new(0f, 0f, gasA > 0f ? Buttons.A : Buttons.None, 0f, 0f, 0f, t), [b] = new(0f, 0f, Buttons.A, 0f, 0f, 0f, t) });
                foreach (var e in ((RallyFrame)g.Snapshot()).Ev) if (e.K == "gift" && seen.Add((e.T, e.K, e.P)) && e.P == who) { n++; opened = g.TickNo; }
            }
            return n;
        }
        g.DebugPlace(b, rel - 300f, 0f, 0f);
        g.DebugPlace(a, rel - 4f, d, 12f);
        Assert.Equal(1, Opens(30, a));                                // A opens it (within half a second)
        int first = opened;
        g.DebugPlace(a, rel + 300f, 0f, 0f);
        g.DebugPlace(b, rel - 4f, d, 12f);
        Assert.Equal(0, Opens(25, b));                                // B through it at once: still gone
        Opens(Math.Max(0, first + SimBase.Hz - g.TickNo), b);        // a second after A opened it
        g.DebugPlace(b, rel - 4f, d, 12f);
        Assert.Equal(1, Opens(30, b));                                // back for B
        Assert.InRange(opened - first, SimBase.Hz, SimBase.Hz + 30);

        // a kart left standing on a box (spun out, taped) is not surprised again every second: 2 s between its gifts
        g.DebugPlace(b, rel + 300f, 0f, 0f);
        Opens(SimBase.Hz, a);
        g.DebugPlace(a, rel, d, 0f);
        Assert.InRange(Opens(3 * SimBase.Hz, a, 0f), 1, 2);
    }

    [Theory]
    [InlineData(BotSkill.Easy)]
    [InlineData(BotSkill.Expert)]
    public void A_bot_with_a_free_slot_lines_up_through_a_box_of_every_row(BotSkill level)
    {
        // a box is taken only when the kart's body touches it: a bot that wants an item bends its line through the box nearest its own line
        var g = new JingleRally { Options = new RallyOptions { Track = Santa, Laps = 1, GhostSeconds = 0f, Santa = false, NoTalents = true } };
        var players = MinigameSimTests.MakePlayers(1);
        g.Start(players, 11, false);
        int id = players[0].PlayerId;
        var m = g.Model;
        var rows = g.ItemBoxes.Where(b => b.Piece == 0).Select(b => MathF.Round(m.Project(b.X, b.Z, -1).S)).Distinct().ToArray();
        var rng = new Random(5);
        var seen = new HashSet<(int, string, int)>();
        int chances = 0, hits = 0, due = -1; float last = -1e6f;
        for (int t = 0; t < 400 * 60 && !g.IsFinished && g.GetKart(id).LapsDone < 1; t++)
        {
            g.Tick(new Dictionary<int, PlayerInput> { [id] = g.BotInput(id, rng, level) });
            var k = g.GetKart(id);
            if (k.Route == "" && k.S > last && k.S - last < 5f && rows.Any(r => r - 3f > last && r - 3f <= k.S)) { chances++; due = t + 30; }
            last = k.Route == "" ? k.S : -1e6f;
            foreach (var e in ((RallyFrame)g.Snapshot()).Ev)
                if (e.K == "item" && seen.Add((e.T, e.K, e.P)) && t <= due) { hits++; due = -1; }
            g.DebugGiveItem(id, -1, 0); g.DebugGiveItem(id, -1, 1);     // it always wants one: what it got is thrown away
        }
        Assert.True(chances >= rows.Length - 2, $"{chances} of {rows.Length} rows passed");
        Assert.True(hits >= chances * 0.9, $"{hits} of {chances} rows gave an item");
    }
}
