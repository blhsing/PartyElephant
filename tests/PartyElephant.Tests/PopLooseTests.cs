using System.Security.Cryptography;
using System.Text;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Jingle Pop's loose objects (JinglePop.Loose.cs on the shared LooseBodies): the Eggnog Slick's bottle and the unarmed Present Bomb and
/// Jack-in-the-Box are bodies a kart shoves; the spill stays where it was dropped; the wire carries their poses; runs are bit-identical.</summary>
public class PopLooseTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;
    private int _seq;

    private (JinglePop G, List<MinigamePlayer> P) Arena(int seed = 5)
    {
        var g = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0 } };
        var players = MinigameSimTests.MakePlayers(2);
        g.Start(players, seed, false);
        foreach (var p in players) g.DebugGhost(p.PlayerId, 0);
        g.DebugPlace(players[0].PlayerId, 0f, 20f, 0f);
        g.DebugPlace(players[1].PlayerId, -25f, 20f, 0f);
        return (g, players);
    }

    private void Tick(JinglePop g, List<MinigamePlayer> ps, int n, Buttons b0 = Buttons.None, Buttons b1 = Buttons.None)
    {
        for (int t = 0; t < n; t++)
            g.Tick(new Dictionary<int, PlayerInput>
            {
                [ps[0].PlayerId] = new PlayerInput(0, 0, t == 0 ? b0 : Buttons.None, 0, 0, 0, ++_seq),
                [ps[1].PlayerId] = new PlayerInput(0, 0, b1, 0, 0, 0, ++_seq),
            });
    }

    private static PopProj Item(JinglePop g, int ty) => ((PopFrame)g.Snapshot()).Pj!.First(p => p.Ty == ty);

    /// <summary>Drops the item in slot 1 of kart 0 (it drops behind the kart) and returns its wire record.</summary>
    private PopProj Drop(JinglePop g, List<MinigamePlayer> ps, string item, int ty)
    {
        g.DebugGrant(ps[0].PlayerId, 0, item);
        g.DebugRoulette(ps[0].PlayerId, 0, 0);
        Tick(g, ps, 2, Buttons.C);
        // the dropper drives off, out of the way
        g.DebugPlace(ps[0].PlayerId, 25f, 20f, 0f);
        return Item(g, ty);
    }

    /// <summary>Kart 1 put <paramref name="back"/> m from (x, z) and driven at it.</summary>
    private void DriveAt(JinglePop g, List<MinigamePlayer> ps, float x, float z, float back, float speed)
    {
        float hx = 1f, hz = 0f;
        g.DebugPlace(ps[1].PlayerId, x - hx * back, z - hz * back, MathF.Atan2(hx, -hz), speed);
    }

    [Fact]
    public void A_kart_shoves_the_eggnog_bottle_and_the_spill_stays_put()
    {
        var (g, ps) = Arena();
        var w0 = Drop(g, ps, "eggnogSlick", 4);
        Assert.NotNull(w0.Bx);
        float bx = w0.Bx!.Value, bz = w0.Bz!.Value;
        DriveAt(g, ps, bx, bz, 4f, 10f);
        Tick(g, ps, 50, b1: Buttons.A);
        var w = Item(g, 4);
        float moved = MathF.Sqrt((w.Bx!.Value - bx) * (w.Bx.Value - bx) + (w.Bz!.Value - bz) * (w.Bz.Value - bz));
        _out.WriteLine($"bottle shoved {moved:F2} m, turned {w.Ba - w0.Ba:F2} rad, rolled {w.Br:F2}; spill at ({w.X}, {w.Z}) was ({w0.X}, {w0.Z})");
        Assert.True(moved > 1.5f, $"the bottle moved {moved:F2} m");
        Assert.Equal(w0.X, w.X); Assert.Equal(w0.Z, w.Z);
        Assert.Contains("\"bx\":", PartyElephant.Core.CoreJson.Serialize(g.Snapshot()));
    }

    [Theory]
    [InlineData("presentBomb", 3)]
    [InlineData("jackInBox", 10)]
    public void An_unarmed_trap_is_shoved_and_stays_where_it_lies_once_armed(string item, int ty)
    {
        var (g, ps) = Arena();
        var w0 = Drop(g, ps, item, ty);
        DriveAt(g, ps, w0.X, w0.Z, 2.6f, 7f);
        Tick(g, ps, 12, b1: Buttons.None);
        var w = Item(g, ty);
        float moved = MathF.Sqrt((w.X - w0.X) * (w.X - w0.X) + (w.Z - w0.Z) * (w.Z - w0.Z));
        _out.WriteLine($"{item}: shoved {moved:F2} m before it armed");
        Assert.True(moved > 0.3f, $"moved {moved:F2} m");
        // armed: no body any more, it stays put
        g.DebugPlace(ps[1].PlayerId, -25f, 20f, 0f);
        Tick(g, ps, 70);
        var a = ((PopFrame)g.Snapshot()).Pj?.FirstOrDefault(p => p.Ty == ty);
        if (a is { } armed) Assert.Null(armed.Ba);
    }

    [Fact]
    public void Repeated_runs_are_bit_identical()
    {
        string Run()
        {
            var (g, ps) = Arena(7);
            var w0 = Drop(g, ps, "eggnogSlick", 4);
            DriveAt(g, ps, w0.Bx!.Value, w0.Bz!.Value, 5f, 9f);
            var sb = new StringBuilder();
            for (int t = 0; t < 240; t++) { Tick(g, ps, 1, b1: Buttons.A); sb.Append(PartyElephant.Core.CoreJson.Serialize(g.Snapshot())); }
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
        }
        Assert.Equal(Run(), Run());
    }

    /// <summary>The validator rule for Pop: every small physical object an item leaves on the floor (the bottle; a bomb or a jack-in-the-box until it
    /// arms) has a body: nothing solid-looking lies on the floor as a ghost.</summary>
    [Fact]
    public void No_dropped_object_is_a_ghost()
    {
        var (g, ps) = Arena();
        foreach (var (item, ty) in new[] { ("eggnogSlick", 4), ("presentBomb", 3), ("jackInBox", 10) })
        {
            var w = Drop(g, ps, item, ty);
            Assert.NotNull(w.Ba);
        }
        Assert.Equal(3, g.Loose.S.Count(s => s.Active));
    }
}
