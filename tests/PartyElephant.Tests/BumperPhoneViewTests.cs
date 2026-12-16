using System.Numerics;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Bumper Bash's phone view (docs/PROTOCOL.md "Phone views", bumper): every ball, the ice, charges and knock-outs, compact,
/// sampled at 15 Hz, the same picture for every player and for a spectator.</summary>
public class BumperPhoneViewTests
{
    private readonly ITestOutputHelper _out;
    public BumperPhoneViewTests(ITestOutputHelper output) => _out = output;

    private sealed class Rig
    {
        public readonly BumperBash G = new() { PhoneViews = true };
        public readonly List<MinigamePlayer> Players;
        public readonly Dictionary<int, PlayerInput> In = new();
        public Rig(int n, bool practice = false)
        {
            Players = MinigameSimTests.MakePlayers(n);
            G.Start(Players, 7, practice);
        }
        public int Id(int i) => Players[i].PlayerId;
        public void Tick(int n = 1) { for (int t = 0; t < n; t++) G.Tick(In); }
        /// <summary>Ticks on to the next 15 Hz sample and returns it (a partial view).</summary>
        public BumperView Next()
        {
            do Tick(); while (G.TickNo % BumperBash.ViewEveryTicks != 0);
            return (BumperView)G.PhoneView(Id(0), false)!;
        }
        public int[] Ball(BumperView v, int i) => v.B.Single(b => b[0] == Id(i));
    }

    [Fact]
    public void Full_messages_carry_the_rink_size_and_practice_flag_and_partial_ones_do_not()
    {
        var r = new Rig(6);
        var full = (BumperView)r.G.PhoneView(r.Id(0), true)!;
        Assert.Equal(BumperBash.StartRadius(6), full.R0!.Value, 2);
        Assert.Equal(0, full.Pr);
        Assert.Equal(full.R0!.Value, full.R, 2);
        var part = r.Next();
        Assert.Null(part.R0); Assert.Null(part.Pr);
        var json = CoreJson.Serialize(part);
        Assert.DoesNotContain("\"r0\"", json); Assert.DoesNotContain("\"pr\"", json); Assert.DoesNotContain("\"ko\"", json);
        Assert.Contains("\"b\":[[", json);
    }

    [Fact]
    public void Partial_views_come_at_15_hz_and_full_ones_on_any_tick()
    {
        var r = new Rig(3);
        int sent = 0;
        for (int k = 0; k < 60; k++)
        {
            r.Tick();
            if (r.G.PhoneView(r.Id(1), false) is not null) sent++;
            Assert.NotNull(r.G.PhoneView(r.Id(1), true));
        }
        Assert.Equal(60 / BumperBash.ViewEveryTicks, sent);
        Assert.Null(r.G.PhoneView(999_999, true));   // not playing
    }

    [Fact]
    public void Every_player_and_a_spectator_get_the_same_picture()
    {
        var r = new Rig(4);
        r.Tick(BumperBash.ViewEveryTicks * 3);
        // the same rink; only a player's own sample tick, input acknowledgement and ball state (own-avatar prediction) differ
        static string Rink(object v) => CoreJson.Serialize((BumperView)v with { Tk = null, Ak = null, An = null, Mx = null });
        string a = Rink(r.G.PhoneView(r.Id(0), false)!), b = Rink(r.G.PhoneView(r.Id(3), false)!);
        Assert.Equal(a, b);
        Assert.Equal(a, CoreJson.Serialize(r.G.SpectatorView(false)));
        Assert.Equal(4, ((BumperView)r.G.PhoneView(r.Id(0), false)!).B.Length);
    }

    [Fact]
    public void Balls_are_in_centimetres_with_their_state_readiness_and_charge()
    {
        var r = new Rig(2);
        r.G.DebugSetBall(r.Id(0), new Vector3(1.234f, 0, -2.5f), new Vector3(3.21f, 0, 0), Vector3.Zero);
        r.Tick(3);
        var (pos, vel, _, _, _) = r.G.DebugBall(r.Id(0));
        var v = r.Next();
        // the view was taken one tick after DebugBall: compare with the sim's own snapshot of the same tick
        var snap = ((BumperFrame)r.G.Snapshot()).B.Single(x => x.Id == r.Id(0));
        var me = r.Ball(v, 0);
        Assert.Equal(9, me.Length);
        Assert.Equal(0, me[1]);
        Assert.InRange(me[2], (int)(snap.X * 100) - 1, (int)(snap.X * 100) + 1);
        Assert.InRange(me[4], (int)(snap.Z * 100) - 1, (int)(snap.Z * 100) + 1);
        Assert.InRange(me[5], (int)(snap.Vx * 100) - 1, (int)(snap.Vx * 100) + 1);
        Assert.Equal(100, me[7]);   // dash ready
        Assert.Equal(0, me[8]);
        Assert.True(pos.X > 1.2f && vel.X > 2f);

        // hold A for half a second: the charge shows in percent ((30/60)² = 25 %)
        int seq = 1;
        for (int k = 0; k < 30; k++) { r.In[r.Id(0)] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, seq++); r.Tick(); }
        var c = r.Ball((BumperView)r.G.PhoneView(r.Id(0), true)!, 0);
        Assert.InRange(c[8], 24, 26);
        // release: a dash, the ball turns heavy (state 1) and readiness drops to 0
        r.In[r.Id(0)] = new PlayerInput(0, 0, Buttons.None, 0, 0, 0, seq++); r.Tick();
        var d = r.Ball((BumperView)r.G.PhoneView(r.Id(0), true)!, 0);
        Assert.Equal(1, d[1]);
        Assert.Equal(0, d[8]);
        Assert.InRange(d[7], 0, 2);
        Assert.Contains(((BumperView)r.G.PhoneView(r.Id(0), true)!).Ev!, e => e.K == "dash" && e.P == r.Id(0));
    }

    [Fact]
    public void A_ball_off_the_edge_falls_then_is_out_in_the_knockout_list()
    {
        var r = new Rig(3);
        float r0 = BumperBash.StartRadius(3);
        r.G.DebugSetBall(r.Id(2), new Vector3(r0 - 0.05f, 0, 0), new Vector3(6, 0, 0), Vector3.Zero);
        r.Tick(2);
        var v = (BumperView)r.G.PhoneView(r.Id(0), true)!;
        Assert.Equal(2, r.Ball(v, 2)[1]);
        Assert.Equal(2, v.Al);
        Assert.Equal([r.Id(2)], v.Ko!);
        Assert.Contains(v.Ev!, e => e.K == "fell" && e.P == r.Id(2));
        r.Tick(BumperBash.FallTicks + 2);
        v = (BumperView)r.G.PhoneView(r.Id(0), true)!;
        Assert.Equal([r.Id(2), 3], r.Ball(v, 2));
        // a second one goes later: the list keeps the order (first out first), and the game ends with one left
        r.G.DebugSetBall(r.Id(0), new Vector3(-r0 + 0.05f, 0, 0), new Vector3(-6, 0, 0), Vector3.Zero);
        r.Tick(2);
        v = (BumperView)r.G.PhoneView(r.Id(1), true)!;
        Assert.Equal([r.Id(2), r.Id(0)], v.Ko!);
        Assert.Equal(1, v.Al);
        Assert.True(r.G.IsFinished);
    }

    [Fact]
    public void The_ice_shrinks_in_the_view()
    {
        var r = new Rig(4);
        float r0 = ((BumperView)r.G.PhoneView(r.Id(0), true)!).R;
        r.Tick((int)((BumperBash.GraceSeconds + 10) * 60));
        var v = (BumperView)r.G.PhoneView(r.Id(0), true)!;
        Assert.True(v.R < r0 - 0.5f, $"{v.R} vs {r0}");
        Assert.Equal(BumperBash.GraceSeconds + 10, v.Tm, 1);
    }

    [Fact]
    public void Practice_has_no_knockouts_and_says_so_in_full()
    {
        var r = new Rig(2, practice: true);
        var v = (BumperView)r.G.PhoneView(r.Id(0), true)!;
        Assert.Equal(1, v.Pr);
        float r0 = v.R0!.Value;
        r.G.DebugSetBall(r.Id(1), new Vector3(r0, 0, 0), new Vector3(6, 0, 0), Vector3.Zero);
        r.Tick(3);
        v = (BumperView)r.G.PhoneView(r.Id(0), true)!;
        Assert.Null(v.Ko);
        Assert.Equal(2, r.Ball(v, 1)[1]);
    }

    [Fact]
    public void Thirty_six_players_fit_a_small_message()
    {
        var r = new Rig(36);
        var bots = new Random(1);
        int max = 0;
        for (int k = 0; k < 600; k++)
        {
            foreach (var p in r.Players) r.In[p.PlayerId] = r.G.BotInput(p.PlayerId, bots, BotSkill.Normal);
            r.Tick();
            if (r.G.PhoneView(r.Id(0), false) is BumperView v) max = Math.Max(max, CoreJson.Serialize(v).Length);
        }
        int fullLen = CoreJson.Serialize(r.G.PhoneView(r.Id(0), true)!).Length;
        _out.WriteLine($"36 balls: partial view up to {max} bytes, full {fullLen}");
        Assert.InRange(max, 200, 2600);   // ≈ 45 bytes a ball plus events: ≈ 30 KB/s per phone at 15 Hz
    }
}
