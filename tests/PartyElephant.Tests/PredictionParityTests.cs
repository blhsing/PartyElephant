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
