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

    // ---------- spin & pop-ups ----------

    private sealed class Lab
    {
        public readonly BumperBash G = new();
        public readonly int A, B, C;
        public Lab()
        {
            var players = MinigameSimTests.MakePlayers(3);
            A = players[0].PlayerId; B = players[1].PlayerId; C = players[2].PlayerId;
            G.Start(players, 1, practice: true);
            G.DebugSetBall(C, new System.Numerics.Vector3(0, 0, -5f), default, default);   // parked out of the way
        }
        public BumperFrame Step()
        {
            G.Tick(new Dictionary<int, PlayerInput> { [A] = PlayerInput.Idle, [B] = PlayerInput.Idle, [C] = PlayerInput.Idle });
            return (BumperFrame)G.Snapshot();
        }
        /// <summary>Rolling-without-slipping spin for a ground velocity: ω = ŷ × v / r.</summary>
        public static System.Numerics.Vector3 Rolling(System.Numerics.Vector3 v) =>
            System.Numerics.Vector3.Cross(System.Numerics.Vector3.UnitY, v with { Y = 0 }) / BumperBash.BallRadius;
    }

    private static System.Numerics.Vector3 V(float x, float y, float z) => new(x, y, z);

    [Fact]
    public void Friction_free_head_on_matches_the_plain_bounce()
    {
        var lab = new Lab();
        lab.G.BallFriction = 0;
        lab.G.DebugSetBall(lab.A, V(-0.62f, 0, 0), V(4, 0, 0), Lab.Rolling(V(4, 0, 0)));
        lab.G.DebugSetBall(lab.B, V(0.62f, 0, 0), V(-4, 0, 0), Lab.Rolling(V(-4, 0, 0)));
        lab.Step();
        var a = lab.G.DebugBall(lab.A); var b = lab.G.DebugBall(lab.B);
        // old rule: equal masses, e = 0.9 → each comes back at 0.9× its (drag-damped) speed
        Assert.Equal(-3.6f * Damp, a.Vel.X, 2);
        Assert.Equal(3.6f * Damp, b.Vel.X, 2);
        Assert.Equal(Lab.Rolling(V(4, 0, 0)).Z * Damp, a.Spin.Z, 2);   // spin untouched without friction
        Assert.False(a.Airborne || b.Airborne);
    }

    /// <summary>Striker at −x hits a ball at +x that rolls toward it; returns (popped, apex m, airtime s, energy gain J).</summary>
    private static (bool Popped, float Apex, float Air, float Gain, Lab Lab) PopShot(float strikerSpeed, int heavy, float rivalSpeed)
    {
        var lab = new Lab();
        lab.G.DebugSetBall(lab.A, V(-0.75f, 0, 0), V(strikerSpeed, 0, 0), default, heavy);   // dash: skidding, no spin
        lab.G.DebugSetBall(lab.B, V(0.6f, 0, 0), V(-rivalSpeed, 0, 0), Lab.Rolling(V(-rivalSpeed, 0, 0)));
        float e0 = lab.G.DebugEnergy(lab.A) + lab.G.DebugEnergy(lab.B);
        var f = lab.Step();
        float gain = lab.G.DebugEnergy(lab.A) + lab.G.DebugEnergy(lab.B) - e0;
        if (!lab.G.DebugBall(lab.B).Airborne) return (false, 0, 0, gain, lab);
        Assert.Equal(lab.B, f.Ev.Single(e => e.K == "pop").P);
        Assert.False(lab.G.DebugBall(lab.A).Airborne);        // the striker is pressed into the ice
        float peak = 0; int air = 1;
        while (lab.G.DebugBall(lab.B).Airborne && air < 300)
        {
            var g = lab.Step();
            if (g.Ev.Any(e => e.K == "land" && e.P == lab.B && e.T == g.T)) break;
            peak = MathF.Max(peak, lab.G.DebugBall(lab.B).Pos.Y);
            air++;
        }
        return (true, peak, air / 60f, gain, lab);
    }

    [Fact]
    public void Typical_hard_hit_gives_a_clearly_visible_hop()
    {
        var r = PopShot(8f, 0, 4f);
        _out.WriteLine($"typical: apex {r.Apex:F2} m, airtime {r.Air:F2} s");
        Assert.True(r.Popped);
        Assert.InRange(r.Apex, 0.5f, 1.0f);
        Assert.InRange(r.Air, 0.6f, 0.9f);
    }

    [Fact]
    public void Full_charge_on_a_rival_rolling_into_it_is_a_dramatic_launch()
    {
        var r = PopShot(BumperBash.DashMax, BumperBash.HeavyTicks(1f), 5f);
        _out.WriteLine($"full charge: apex {r.Apex:F2} m, airtime {r.Air:F2} s, energy added {r.Gain:F1} J");
        Assert.True(r.Popped);
        Assert.InRange(r.Apex, 2f, 3f);
        Assert.InRange(r.Air, 1.3f, 1.6f);
        // the lift adds energy by design, but never more than the cap allows
        Assert.True(r.Gain <= 0.5f * BumperBash.MaxLift * BumperBash.MaxLift, $"gain {r.Gain}");
    }

    [Fact]
    public void Lift_is_bounded_monotonic_and_leaves_sub_threshold_alone()
    {
        Assert.Equal(0.9f, BumperBash.GameLift(0.9f));
        Assert.Equal(BumperBash.PopThreshold, BumperBash.GameLift(BumperBash.PopThreshold));
        float prev = 0;
        for (float v = 0; v <= 10; v += 0.05f)
        {
            float g = BumperBash.GameLift(v);
            Assert.True(g >= prev - 1e-5f);
            Assert.True(g <= BumperBash.MaxLift);
            prev = g;
        }
        // a gentle nudge on a slowly rolling ball stays on the ice
        var r = PopShot(3f, 0, 1f);
        Assert.False(r.Popped);
        Assert.True(r.Gain <= 1e-3f, "no pop, so no energy may be added");
    }

    [Fact]
    public void Striker_topspin_pushes_the_struck_ball_down()
    {
        var lab = new Lab();
        lab.G.DebugSetBall(lab.A, V(-0.65f, 0, 0), V(8, 0, 0), Lab.Rolling(V(8, 0, 0)));   // rolling = topspin
        lab.G.DebugSetBall(lab.B, V(0.6f, 0, 0), default, default);
        float e0 = lab.G.DebugEnergy(lab.A) + lab.G.DebugEnergy(lab.B);
        var f = lab.Step();
        var b = lab.G.DebugBall(lab.B);
        Assert.False(b.Airborne);
        Assert.True(b.Vel.Y <= 0);
        Assert.DoesNotContain(f.Ev, e => e.K == "pop" && e.P == lab.B);
        Assert.True(b.Vel.X > 5f);                       // still knocked away
        // only a pop may add energy (the arcade lift, bounded); here the topspin striker itself may hop
        float allowed = f.Ev.Any(e => e.K == "pop") ? 0.5f * BumperBash.MaxLift * BumperBash.MaxLift : 0f;
        Assert.True(lab.G.DebugEnergy(lab.A) + lab.G.DebugEnergy(lab.B) <= e0 + allowed + 1e-3f, "collision gained energy");
    }

    [Fact]
    public void Airborne_ball_flies_ballistically_and_lands_with_a_damped_bounce()
    {
        var lab = new Lab();
        lab.G.DebugSetBall(lab.A, V(0, 2f, 0), V(1, 0, 0), default);
        for (int t = 1; t <= 18; t++) lab.Step();                       // 0.3 s
        var a = lab.G.DebugBall(lab.A);
        Assert.True(a.Airborne);
        Assert.InRange(a.Pos.Y, 2f - 0.5f * BumperBash.AirGravity * 0.09f - 0.05f, 2f - 0.5f * BumperBash.AirGravity * 0.09f + 0.05f);
        bool landed = false; int settledAt = -1;
        for (int t = 19; t <= 150; t++)
        {
            var f = lab.Step();
            landed |= f.Ev.Any(e => e.K == "land" && e.P == lab.A && e.T == f.T);
            if (settledAt < 0 && !lab.G.DebugBall(lab.A).Airborne) settledAt = t;
        }
        Assert.True(landed);
        Assert.InRange(settledAt, 38, 120);                             // first touch ≈ 0.64 s, then a smaller hop
        a = lab.G.DebugBall(lab.A);
        Assert.True(a.InPlay);
        Assert.Equal(0f, a.Pos.Y);
    }

    [Fact]
    public void Ball_landing_beyond_the_rim_is_out()
    {
        var lab = new Lab();
        float r = ((BumperFrame)lab.G.Snapshot()).R;
        lab.G.DebugSetBall(lab.A, V(r + 0.8f, 1.5f, 0), default, default);
        bool fell = false;
        for (int t = 0; t < 60; t++) { var f = lab.Step(); fell |= f.Ev.Any(e => e.K == "fell" && e.P == lab.A); }
        Assert.True(fell);
        Assert.False(lab.G.DebugBall(lab.A).InPlay);
        // the same drop inside the rim just lands
        var lab2 = new Lab();
        lab2.G.DebugSetBall(lab2.A, V(r - 1.5f, 1.5f, 0), default, default);
        for (int t = 0; t < 120; t++) lab2.Step();
        Assert.True(lab2.G.DebugBall(lab2.A).InPlay);
    }

    [Fact]
    public void Dash_skids_then_rolls()
    {
        var r = new Rig(practice: true, n: 1);
        r.Step(true);
        r.Step(false);                                 // tap dash from rest: no spin yet → sliding
        var b = r.G.DebugBall(r.Me);
        float rollSpin = Lab.Rolling(b.Vel).Length();
        Assert.True(b.Spin.Length() < 0.2f * rollSpin, "a dash starts as a slide");
        for (int t = 0; t < 120; t++) r.Step(false);
        b = r.G.DebugBall(r.Me);
        Assert.True(b.Spin.Length() > 0.3f * Lab.Rolling(b.Vel).Length(), "friction spins it up");
    }

    [Fact]
    public void Pops_happen_in_bot_games()
    {
        int pops = 0, games = 0; float maxH = 0; var heights = new List<float>();
        for (int seed = 1; seed <= 8; seed++)
        {
            var h = new MinigameSimTests.Harness("bumper", 8, seed, practice: false);
            for (int k = 0; k < 8; k++) h.Levels[h.Players[k].PlayerId] = (BotSkill)((k + seed) % 4);
            var seen = new HashSet<(int, int)>();
            h.RunToEnd(MinigameSimTests.MaxTicksPublic, _ =>
            {
                foreach (var e in ((BumperFrame)h.Game.Snapshot()).Ev)
                    if (e.K == "pop" && seen.Add((e.T, e.P))) { pops++; heights.Add(e.V ?? 0); maxH = MathF.Max(maxH, e.V ?? 0); }
            });
            Assert.True(h.Game.IsFinished);
            games++;
        }
        heights.Sort();
        _out.WriteLine($"pops {pops} in {games} games ({pops / (float)games:F1}/game), median {(heights.Count > 0 ? heights[heights.Count / 2] : 0)} m, max {maxH} m");
        Assert.True(pops > 0);
    }

    /// <summary>Bots of every skill keep moving and spread out in the first 30 s; no long still clump.</summary>
    [Theory]
    [InlineData(BotSkill.Normal)]
    [InlineData(BotSkill.Hard)]
    [InlineData(BotSkill.Expert)]
    public void Bots_stay_lively_and_do_not_park_in_a_clump(BotSkill level)
    {
        double speed = 0, pair = 0; long sp = 0, pp = 0; int clumpRun = 0, worstRun = 0;
        for (int seed = 1; seed <= 6; seed++)
        {
            var h = new MinigameSimTests.Harness("bumper", 8, seed, practice: false);
            foreach (var p in h.Players) h.Levels[p.PlayerId] = level;
            clumpRun = 0;
            h.RunToEnd(30 * 60, t =>
            {
                if (t % 6 != 0) return;
                var f = (BumperFrame)h.Game.Snapshot();
                var act = f.B.Where(b => b.S is 0 or 1 or 4).ToList();
                foreach (var b in act) { speed += MathF.Sqrt(b.Vx * b.Vx + b.Vz * b.Vz); sp++; }
                for (int a = 0; a < act.Count; a++)
                    for (int c = a + 1; c < act.Count; c++)
                    { pair += MathF.Sqrt(MathF.Pow(act[a].X - act[c].X, 2) + MathF.Pow(act[a].Z - act[c].Z, 2)); pp++; }
                bool clump = act.Any(b =>
                {
                    var grp = act.Where(o => MathF.Sqrt(MathF.Pow(o.X - b.X, 2) + MathF.Pow(o.Z - b.Z, 2)) < 2f).ToList();
                    return grp.Count >= 4 && grp.Average(o => MathF.Sqrt(o.Vx * o.Vx + o.Vz * o.Vz)) < 1f;
                });
                clumpRun = clump ? clumpRun + 1 : 0;
                worstRun = Math.Max(worstRun, clumpRun);
            });
        }
        double meanSpeed = speed / sp, meanPair = pair / pp, worstClumpS = worstRun * 0.1;
        _out.WriteLine($"{level}: speed {meanSpeed:F2} m/s, pairwise {meanPair:F2} m, longest still clump {worstClumpS:F1} s");
        Assert.True(meanSpeed > 1.6, $"mean speed {meanSpeed:F2}");
        Assert.True(meanPair > 2.8, $"mean spacing {meanPair:F2}");
        Assert.True(worstClumpS < 6, $"a still clump lasted {worstClumpS:F1} s");
    }

    [Theory]
    [InlineData(BotSkill.Expert)]
    [InlineData(BotSkill.Hard)]
    public void Skilled_duels_produce_a_winner_before_the_cap(BotSkill level)
    {
        var lengths = new List<float>();
        for (int seed = 1; seed <= 30; seed++)
        {
            var h = new MinigameSimTests.Harness("bumper", 2, seed, practice: false);
            foreach (var p in h.Players) h.Levels[p.PlayerId] = level;
            int ticks = h.RunToEnd();
            Assert.True(h.Game.IsFinished);
            Assert.True(ticks < BumperBash.CapSeconds * 60, $"seed {seed} reached the cap");
            Assert.Single(h.Game.Results, r => r.Place == 1);
            lengths.Add(ticks / 60f);
        }
        lengths.Sort();
        _out.WriteLine($"{level} duels: median {lengths[lengths.Count / 2]:F0} s, max {lengths[^1]:F0} s");
    }

    [Fact]
    public void The_last_ice_cracks_away_before_the_cap()
    {
        var g = new BumperBash();
        g.Start(MinigameSimTests.MakePlayers(2), 1, practice: false);
        var idle = new Dictionary<int, PlayerInput>();
        float rAt95 = 0;
        // two idle balls placed at the centre ±0.65 m would stand forever on a 0.7 m platform; not any more
        g.DebugSetBall(100, new System.Numerics.Vector3(-0.65f, 0, 0), default, default);
        g.DebugSetBall(103, new System.Numerics.Vector3(0.65f, 0, 0), default, default);
        int t = 0;
        for (; !g.IsFinished && t < BumperBash.CapSeconds * 60; t++)
        {
            g.Tick(idle);
            if (t == 95 * 60) rAt95 = g.Radius;
        }
        Assert.True(g.IsFinished);
        Assert.True(t / 60f <= BumperBash.VanishSeconds + 0.1f, $"ended at {t / 60f:F1} s");
        Assert.Equal(BumperBash.FinalRadius, rAt95, 1);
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
