using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

public class MinigameBumperTests
{
    private readonly ITestOutputHelper _out;
    public MinigameBumperTests(ITestOutputHelper output) => _out = output;

    /// <summary>Two balls far apart; drives player 0 by hand, player 1 idles.</summary>
    private sealed class Rig
    {
        public readonly BumperBash G = new();
        public readonly int Me, Other;
        public int Seq;
        public Rig(bool practice = false, int n = 2)
        {
            var players = MinigameSimTests.MakePlayers(n);
            Me = players[0].PlayerId; Other = n > 1 ? players[1].PlayerId : -1;
            G.Start(players, 3, practice);
        }
        /// <summary>One tick with a new packet (Seq+1) unless <paramref name="repeat"/> (same packet again, as when
        /// newer ones were dropped) or <paramref name="unknown"/> (Idle: nothing known).</summary>
        public BumperFrame Step(bool a, float sx = 0, float sy = 0, bool repeat = false, bool unknown = false)
        {
            if (!repeat && !unknown) Seq++;
            var inp = unknown ? PlayerInput.Idle : new PlayerInput(sx, sy, a ? Buttons.A : Buttons.None, 0, 0, 0, Seq);
            var d = new Dictionary<int, PlayerInput> { [Me] = inp };
            if (Other >= 0) d[Other] = PlayerInput.Idle;
            G.Tick(d);
            return (BumperFrame)G.Snapshot();
        }
        public BumperBall Ball(BumperFrame f) => f.B[0];
        public static float Speed(BumperBall b) => MathF.Sqrt(b.Vx * b.Vx + b.Vz * b.Vz);
        public bool Dashed(BumperFrame f) => f.Ev.Any(e => e.K == "dash" && e.P == Me && e.T == f.T);
    }

    private static readonly float Damp = MathF.Exp(-BumperBash.Drag / 60f);

    [Fact]
    public void Tap_gives_minimum_and_full_hold_gives_maximum_impulse()
    {
        var r = new Rig();
        r.Step(false);
        r.Step(true);                         // seen in a single packet only
        var f = r.Step(false);
        Assert.True(r.Dashed(f));
        Assert.Equal(BumperBash.DashSpeed(BumperBash.ChargeLevel01(1)) * Damp, Rig.Speed(r.Ball(f)), 1);
        Assert.InRange(Rig.Speed(r.Ball(f)), BumperBash.DashMin * Damp - 0.05f, BumperBash.DashMin * Damp + 0.1f);

        var r2 = new Rig();
        r2.Step(false);
        for (int k = 0; k < BumperBash.ChargeTicks + 20; k++) r2.Step(true);
        Assert.Equal(1f, r2.Ball((BumperFrame)r2.G.Snapshot()).C);
        f = r2.Step(false);
        Assert.True(r2.Dashed(f));
        Assert.InRange(Rig.Speed(r2.Ball(f)), BumperBash.DashMax * Damp - 0.1f, BumperBash.DashMax * Damp + 0.1f);
        _out.WriteLine($"tap {BumperBash.DashMin} m/s, full {BumperBash.DashMax} m/s");
    }

    [Fact]
    public void Charge_eases_in_over_one_second()
    {
        var r = new Rig();
        var levels = new List<float>();
        for (int k = 0; k < 70; k++) levels.Add(r.Ball(r.Step(true)).C);
        Assert.True(levels[29] < 0.3f, $"half time gives {levels[29]}");          // ease-in: (½)² = 0.25
        Assert.Equal(1f, levels[59]);
        for (int k = 1; k < levels.Count; k++) Assert.True(levels[k] >= levels[k - 1]);
    }

    [Fact]
    public void Releases_on_the_first_packet_without_A_and_tolerates_dropped_or_unknown_ticks()
    {
        var r = new Rig();
        for (int k = 0; k < 20; k++) Assert.False(r.Dashed(r.Step(true)));
        // newer packets lost: the last one (with A) is repeated → still holding, still charging
        for (int k = 0; k < 10; k++) Assert.False(r.Dashed(r.Step(true, repeat: true)));
        // nothing known for a few ticks (Idle) → still holding
        for (int k = 0; k < 5; k++) Assert.False(r.Dashed(r.Step(false, unknown: true)));
        float c = r.Ball((BumperFrame)r.G.Snapshot()).C;
        Assert.Equal(BumperBash.ChargeLevel01(35), c, 2);
        var f = r.Step(false);                // first packet without A
        Assert.True(r.Dashed(f));
        Assert.Equal(0f, r.Ball(f).C);
    }

    [Fact]
    public void Silence_while_holding_cancels_the_charge_without_dashing()
    {
        var r = new Rig();
        for (int k = 0; k < 20; k++) r.Step(true);
        bool dashed = false;
        for (int k = 0; k < BumperBash.HoldTimeoutTicks + 5; k++) dashed |= r.Dashed(r.Step(true, repeat: true));
        var f = (BumperFrame)r.G.Snapshot();
        Assert.False(dashed);
        Assert.Equal(0f, r.Ball(f).C);
        f = r.Step(false);
        Assert.False(r.Dashed(f));
    }

    [Fact]
    public void Charging_slows_the_ball()
    {
        var free = new Rig(practice: true, n: 1);
        var charging = new Rig(practice: true, n: 1);
        float vFree = 0, vCharge = 0;
        for (int k = 0; k < 60; k++)   // 1 s from rest at the centre (stays on the platform)
        {
            vFree = Rig.Speed(free.Ball(free.Step(false, 0, 1)));
            vCharge = Rig.Speed(charging.Ball(charging.Step(true, 0, 1)));
        }
        float top = BumperBash.Accel / BumperBash.Drag;
        _out.WriteLine($"free {vFree:F2} m/s, charging {vCharge:F2} m/s (top {top:F2})");
        Assert.True(vFree > 0.7f * top);
        Assert.True(vCharge <= top * BumperBash.ChargeMoveFactor + 0.1f);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(80)]
    public void Cooldown_scales_with_power_and_blocks_charging(int holdTicks)
    {
        var r = new Rig(practice: true, n: 1);
        for (int k = 0; k < holdTicks; k++) r.Step(true);
        float c = BumperBash.ChargeLevel01(holdTicks);
        var f = r.Step(false);
        Assert.True(r.Dashed(f));
        // hold A straight away: no charging during the cooldown
        int ticks = 1;
        while (r.Ball(f).D < 1f && ticks < 400)
        {
            f = r.Step(true);
            if (r.Ball(f).D < 1f) Assert.Equal(0f, r.Ball(f).C);
            ticks++;
        }
        int expected = BumperBash.CooldownTicks(c);
        _out.WriteLine($"hold {holdTicks}: charge {c:F2} cooldown {ticks} ticks (expected {expected})");
        Assert.InRange(ticks, expected - 1, expected + 2);   // +1: the readiness frame itself
        // once ready (and back on the platform if the dash carried it off), the still-held A starts charging
        for (int k = 0; k < 200 && r.G.PhoneFeedback(r.Me).State == "respawn"; k++) r.Step(true);
        for (int k = 0; k < 20; k++) f = r.Step(true);
        var fb = r.G.PhoneFeedback(r.Me);
        Assert.Equal("charging", fb.State);
        Assert.True(r.Ball(f).C > 0);
        Assert.Equal(r.Ball(f).C, fb.Progress!.Value, 2);
    }

    [Fact]
    public void Full_charge_gives_a_tick_haptic_once()
    {
        var r = new Rig();
        int ticks = 0;
        for (int k = 0; k < 90; k++)
        {
            r.Step(true);
            if (r.G.PhoneFeedback(r.Me).Haptic == Haptics.Tick) { ticks++; Assert.Equal(BumperBash.ChargeTicks - 1, k); }
        }
        Assert.Equal(1, ticks);
    }

    [Fact]
    public void Expert_bots_land_full_charges_and_easy_bots_tap()
    {
        int full = 0, easyStrong = 0, easyDashes = 0;
        for (int seed = 1; seed <= 6; seed++)
        {
            var h = new MinigameSimTests.Harness("bumper", 8, seed, practice: false);
            for (int k = 0; k < 8; k++) h.Levels[h.Players[k].PlayerId] = k < 4 ? BotSkill.Expert : BotSkill.Easy;
            h.RunToEnd(MinigameSimTests.MaxTicksPublic, _ =>
            {
                for (int k = 0; k < 8; k++)
                {
                    var fb = h.Game.PhoneFeedback(h.Players[k].PlayerId);
                    if (fb.Haptic != Haptics.Dash) continue;
                    if (k < 4 && fb.HapticStrength >= 0.99f) full++;
                    if (k >= 4) { easyDashes++; if (fb.HapticStrength > 0.8f) easyStrong++; }
                }
            });
            Assert.True(h.Game.IsFinished);
        }
        _out.WriteLine($"expert full-charge dashes {full}; easy dashes {easyDashes} ({easyStrong} strong)");
        Assert.True(full > 0);
        Assert.True(easyStrong <= easyDashes / 4);
    }
}
