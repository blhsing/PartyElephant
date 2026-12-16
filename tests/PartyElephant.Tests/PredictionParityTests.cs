using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>
/// Own-avatar prediction on the online phones (PROTOCOL "Own-avatar prediction", web/play/js/ownpredict.js): the views acknowledge the
/// input each sample was made on, and the JS movement ports (glidephys.js, ...) match the sims. The scripted runs below are kept in
/// web/test/predict-*.json; web/test/predict-test.mjs replays the same inputs through the JS ports and compares tick by tick. This test
/// fails when a sim's movement changes without the vectors (and then the JS port) being renewed: PE_WRITE_PREDICT=1 rewrites them.
/// </summary>
public class PredictionParityTests
{
    private readonly ITestOutputHelper _out;
    public PredictionParityTests(ITestOutputHelper output) => _out = output;

    internal static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "PartyElephant.sln"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    private static double R5(float v) => Math.Round(v, 5);
    private static float R3(double v) => (float)Math.Round(v, 3);

    /// <summary>Writes the vectors (PE_WRITE_PREDICT=1) or checks the sim still makes the committed ones (1e-4 tolerance).</summary>
    private void WriteOrCheck(string name, JsonObject vec)
    {
        var file = Path.Combine(RepoRoot(), "web", "test", name);
        var json = vec.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
        if (Environment.GetEnvironmentVariable("PE_WRITE_PREDICT") == "1" || !File.Exists(file))
        {
            File.WriteAllText(file, json + "\n");
            _out.WriteLine($"wrote {file} ({json.Length} B)");
            return;
        }
        var have = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        var a = have["st"]!.AsArray(); var b = vec["st"]!.AsArray();
        Assert.Equal(a.Count, b.Count);
        double worst = 0;
        for (int t = 0; t < a.Count; t++)
        {
            var ra = a[t]!.AsArray(); var rb = b[t]!.AsArray();
            Assert.Equal(ra.Count, rb.Count);
            for (int k = 0; k < ra.Count; k++) worst = Math.Max(worst, Math.Abs(ra[k]!.GetValue<double>() - rb[k]!.GetValue<double>()));
        }
        _out.WriteLine($"{name}: {a.Count} ticks, worst difference to the committed vectors {worst:E2}");
        Assert.True(worst < 1e-4, $"{name}: the sim's movement changed ({worst}); renew the vectors (PE_WRITE_PREDICT=1) and the JS port");
        Assert.Equal(have["in"]!.ToJsonString(), vec["in"]!.ToJsonString());
    }

    private static JsonArray Row(params double[] v) { var a = new JsonArray(); foreach (var x in v) a.Add(x); return a; }

    // ------------------------------------------------------------------ Glide Academy

    /// <summary>One glider (no bumps), invincible, 6 s of scripted tilt: full tilt into the tunnel wall, a diagonal beyond full, a
    /// slalom, a stop; a new packet every tick while the tilt changes, every 4th tick (the phone's keep-alive) while it does not.</summary>
    [Fact]
    public void Glide_movement_vectors()
    {
        var g = new GlideAcademy { Invincible = true, PhoneViews = true };
        var players = MinigameSimTests.MakePlayers(1);
        int id = players[0].PlayerId;
        g.Start(players, 3, false);
        var ins = new JsonArray(); var st = new JsonArray();
        int seq = 0; (float, float) lastIn = (99, 99);
        for (int t = 0; t < 360; t++)
        {
            double s = t / 60.0;
            (float tx, float ty) = t < 70 ? (0.9f, 0f)
                : t < 130 ? (-0.8f, 0.8f)
                : t < 280 ? (R3(0.7 * Math.Sin(s * 4.1)), R3(-0.5 * Math.Cos(s * 2.3) + 0.1))
                : t < 300 ? (0f, -1f)
                : (0f, 0f);
            if ((tx, ty) != lastIn || t % 4 == 0) seq++;
            lastIn = (tx, ty);
            g.Tick(new Dictionary<int, PlayerInput> { [id] = new PlayerInput(0, 0, Buttons.None, tx, ty, 0, seq) });
            var (p, v) = g.DebugGlider(id);
            ins.Add(Row(seq, tx, ty));
            st.Add(Row(R5(p.X), R5(p.Y), R5(v.X), R5(v.Y)));
        }
        WriteOrCheck("predict-glide.json", new JsonObject
        {
            ["game"] = "glide", ["r0"] = GlideAcademy.StartTunnelRadius(1), ["practice"] = false, ["in"] = ins, ["st"] = st,
        });
    }

    // ------------------------------------------------------------------ Trapdoor Twirl

    /// <summary>One player, 400 ticks (the doors first open after 420 at the earliest): walking, into the pillar and the outer wall,
    /// lunges along the stick and (stick released) along the facing, a press during the cooldown, A held down.</summary>
    [Fact]
    public void Trapdoor_movement_vectors()
    {
        var g = new TrapdoorTwirl { PhoneViews = true };
        var players = MinigameSimTests.MakePlayers(1);
        int id = players[0].PlayerId;
        g.Start(players, 4, false);
        var s0 = g.DebugMove(id);
        var ins = new JsonArray(); var st = new JsonArray();
        int seq = 0; (float, float, Buttons) last = (9, 9, Buttons.None);
        for (int t = 0; t < 400; t++)
        {
            double s = t / 60.0;
            (float sx, float sy) = t < 50 ? (-1f, 0f)                       // toward / around the pillar
                : t < 110 ? (R3(Math.Cos(s * 3)), R3(Math.Sin(s * 3)))
                : t < 170 ? (1f, 0.2f)                                          // into the outer wall
                : t < 200 ? (0f, 0f)
                : t < 300 ? (R3(0.8 * Math.Sin(s * 5)), R3(-0.9))
                : t < 340 ? (0.05f, 0.05f)                                      // (a lunge here goes along the facing)
                : (0.7f, 0.7f);
            var b = t is >= 60 and < 64 or >= 120 and < 123 or >= 150 and < 160 or >= 310 and < 314 or >= 350 and < 380 ? Buttons.A : Buttons.None;
            if ((sx, sy, b) != last || t % 4 == 0) seq++;
            last = (sx, sy, b);
            g.Tick(new Dictionary<int, PlayerInput> { [id] = new PlayerInput(sx, sy, b, 0, 0, 0, seq) });
            var m = g.DebugMove(id);
            ins.Add(Row(seq, sx, sy, (int)b));
            st.Add(Row(R5(m.Pos.X), R5(m.Pos.Y), R5(m.Vel.X), R5(m.Vel.Y), R5(m.Yaw), m.Lunge, m.ShoveCd));
        }
        Assert.Equal(1, ((TrapdoorView)g.PhoneView(id, false)!).Ph);       // still counting: no doors in the run
        WriteOrCheck("predict-trapdoor.json", new JsonObject
        {
            ["game"] = "trapdoor", ["ro"] = TrapdoorTwirl.OuterRadius(1), ["in"] = ins, ["st"] = st,
            ["s0"] = Row(R5(s0.Pos.X), R5(s0.Pos.Y), R5(s0.Vel.X), R5(s0.Vel.Y), R5(s0.Yaw), s0.Lunge, s0.ShoveCd),
        });
    }

    [Fact]
    public void Trapdoor_view_acknowledges_the_input()
    {
        var g = new TrapdoorTwirl { PhoneViews = true };
        var players = MinigameSimTests.MakePlayers(2);
        int me = players[0].PlayerId;
        g.Start(players, 4, false);
        int[] seqs = [3, 3, 4, 5, 5, 5, 6, 6];
        foreach (int s in seqs)
            g.Tick(new Dictionary<int, PlayerInput> { [me] = new PlayerInput(0.5f, 0, s == 5 ? Buttons.A : Buttons.None, 0, 0, 0, s), [players[1].PlayerId] = PlayerInput.Idle });
        var v = (TrapdoorView)g.PhoneView(me, true)!;
        Assert.Equal(g.TickNo, v.N);
        Assert.Equal(6, v.Ak); Assert.Equal(2, v.An);
        var m = g.DebugMove(me);
        Assert.Equal(10, v.Mx!.Length);
        Assert.Equal((int)MathF.Round(m.Vel.X * 100), v.Mx[0]);
        Assert.Equal(m.Lunge, v.Mx[4]); Assert.Equal(m.ShoveCd, v.Mx[7]);
        Assert.True(m.ShoveCd > 0);                                             // the A packet lunged
        Assert.Equal(0, v.Mx[9]);                                               // tick N ran on packet 6: no A
        Assert.NotNull(v.Ids);
        var spectator = (TrapdoorView)g.PhoneView(-1, false)!;
        Assert.Null(spectator.Ak); Assert.Null(spectator.Mx);
    }

    // ------------------------------------------------------------------ Bumper Bash

    /// <summary>One ball, 420 ticks: rolling, a tap dash, a charged dash (slowed while charging), a hold cancelled by 40 ticks without a
    /// new packet, a dash along the velocity (stick released), spin and ice friction throughout.</summary>
    [Fact]
    public void Bumper_movement_vectors()
    {
        var g = new BumperBash { PhoneViews = true };
        var players = MinigameSimTests.MakePlayers(1);
        int id = players[0].PlayerId;
        g.Start(players, 6, false);
        var ins = new JsonArray(); var st = new JsonArray();
        int seq = 0; (float, float, Buttons) last = (9, 9, Buttons.None);
        for (int t = 0; t < 420; t++)
        {
            double s = t / 60.0;
            (float sx, float sy) = t < 40 ? (1f, 0f)
                : t < 70 ? (-1f, 0f)
                : t < 150 ? (R3(-0.6 * Math.Cos(s * 2)), R3(0.6 * Math.Sin(s * 2)))
                : t < 200 ? (0f, -0.5f)
                : t < 300 ? (-0.3f, 0.1f)
                : t < 330 ? (0f, 0f)
                : (R3(0.5 * Math.Sin(s * 4)), -0.1f);
            var b = t is >= 62 and < 64 or >= 100 and < 124 or >= 210 and < 290 or >= 320 and < 326 ? Buttons.A : Buttons.None;
            bool silent = t is >= 215 and < 255;                                // no new packet: the hold times out
            if (!silent && ((sx, sy, b) != last || t % 4 == 0)) seq++;
            if (!silent) last = (sx, sy, b);
            var (inSx, inSy, inB) = silent ? last : (sx, sy, b);
            g.Tick(new Dictionary<int, PlayerInput> { [id] = new PlayerInput(inSx, inSy, inB, 0, 0, 0, seq) });
            var ball = g.DebugBall(id);
            Assert.True(ball.InPlay && !ball.Airborne, $"tick {t}: left the ice");
            ins.Add(Row(seq, inSx, inSy, (int)inB));
            st.Add(Row(R5(ball.Pos.X), R5(ball.Pos.Z), R5(ball.Vel.X), R5(ball.Vel.Z), R5(ball.Spin.X), R5(ball.Spin.Y), R5(ball.Spin.Z)));
        }
        WriteOrCheck("predict-bumper.json", new JsonObject { ["game"] = "bumper", ["in"] = ins, ["st"] = st });
    }

    [Fact]
    public void Bumper_view_acknowledges_the_input()
    {
        var g = new BumperBash { PhoneViews = true };
        var players = MinigameSimTests.MakePlayers(2);
        int me = players[0].PlayerId;
        g.Start(players, 6, false);
        int[] seqs = [1, 2, 2, 3, 4, 4, 4, 4];
        foreach (int s in seqs)
            g.Tick(new Dictionary<int, PlayerInput> { [me] = new PlayerInput(0.5f, 0, s >= 3 ? Buttons.A : Buttons.None, 0, 0, 0, s), [players[1].PlayerId] = PlayerInput.Idle });
        var v = (BumperView)g.PhoneView(me, false)!;                            // tick 8: a sample tick
        Assert.Equal(8, v.Tk);
        Assert.Equal(4, v.Ak); Assert.Equal(4, v.An);
        var ball = g.DebugBall(me);
        Assert.Equal(13, v.Mx!.Length);
        Assert.Equal((int)MathF.Round(ball.Pos.X * 1000), v.Mx[0]);
        Assert.Equal((int)MathF.Round(ball.Vel.X * 1000), v.Mx[2]);
        Assert.Equal(5, v.Mx[10]);                                              // charging since packet 3 (tick 4): 5 ticks
        Assert.Equal(1, v.Mx[11]);                                              // A held
        Assert.Equal(3, v.Mx[12]);                                              // packet 4 arrived at tick 5
        Assert.Null(g.SpectatorView(false).Ak);
    }

    [Fact]
    public void Glide_view_acknowledges_the_input_and_sends_the_velocity()
    {
        var g = new GlideAcademy { Invincible = true, PhoneViews = true };
        var players = MinigameSimTests.MakePlayers(2);
        int me = players[0].PlayerId, other = players[1].PlayerId;
        g.Start(players, 3, false);
        var spectator = (GlidePhoneView)g.PhoneView(-1, true)!;
        Assert.Null(spectator.Ak); Assert.Null(spectator.Mv);
        int[] seqs = [7, 7, 7, 8, 9, 9];   // packet 7 runs three ticks, 8 one, 9 two
        foreach (int s in seqs)
            g.Tick(new Dictionary<int, PlayerInput> { [me] = new PlayerInput(0, 0, Buttons.None, 0.5f, 0.2f, 0, s), [other] = PlayerInput.Idle });
        var v = (GlidePhoneView)g.PhoneView(me, false)!;
        Assert.Equal(g.TickNo, v.Tk);
        Assert.Equal(9, v.Ak); Assert.Equal(2, v.An);
        var (_, vel) = g.DebugGlider(me);
        Assert.Equal([(int)MathF.Round(vel.X * 100), (int)MathF.Round(vel.Y * 100)], v.Mv!);
        var json = CoreJson.Serialize(v);
        Assert.Contains("\"ak\":9,\"an\":2,\"mv\":[", json);
        var vo = (GlidePhoneView)g.PhoneView(other, false)!;
        Assert.Equal(0, vo.Ak);                                  // never sent a packet (Idle, seq 0)
    }
}
