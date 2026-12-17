using System.Numerics;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>
/// Glide Academy judges a reporting phone's hits on what the phone drew (<see cref="GlideAcademy.ReportView"/>; PROTOCOL
/// "Own-avatar prediction"): a hit only when the picture showed contact, also when the sim's own glider (on late inputs) was
/// elsewhere; a stalled phone's verdict waits for its picture (at most <see cref="GlideAcademy.ReportWaitTicks"/>); bots and
/// non-reporting phones are judged at once on the sim's position, as before.
/// </summary>
public class GlideReportedViewTests
{
    private readonly ITestOutputHelper _out;
    public GlideReportedViewTests(ITestOutputHelper output) => _out = output;

    private const int Me = 100;

    private static GlideAcademy Start(int seed)
    {
        var g = new GlideAcademy();
        g.Start([new MinigamePlayer(Me, 0, "Me", "av0", false)], seed, practice: false);
        return g;
    }

    /// <summary>The next swarm to be judged (the nearest one not yet past its arrival).</summary>
    private static GlideSwarm? Next(GlideFrame f) =>
        f.Sw.Where(s => s.Ag < s.Ta - 1e-4f).OrderBy(s => s.Ta - s.Ag).Cast<GlideSwarm?>().FirstOrDefault();

    private static float Clearance(GlideSwarm s, Vector2 p)
    {
        float c = float.MaxValue;
        if (s.K == 0)
        {
            float best = float.MinValue;
            for (int k = 0; k + 2 < s.G.Length; k += 3)
                best = MathF.Max(best, s.G[k + 2] - GlideAcademy.GapForgive - Vector2.Distance(p, new Vector2(s.G[k], s.G[k + 1])));
            c = best;
        }
        for (int k = 0; k + 2 < s.B.Length; k += 3)
            c = MathF.Min(c, Vector2.Distance(p, new Vector2(s.B[k], s.B[k + 1])) - s.B[k + 2] - GlideAcademy.HitRadius);
        return c;
    }

    /// <summary>The spot in the tunnel with the most (<paramref name="clear"/>) or the least clearance.</summary>
    private static Vector2 Spot(GlideSwarm s, float r, bool clear)
    {
        Vector2 best = Vector2.Zero; float bc = clear ? float.MinValue : float.MaxValue;
        float lim = r - 0.6f;
        for (float x = -lim; x <= lim; x += 0.1f)
            for (float y = -lim; y <= lim; y += 0.1f)
            {
                var q = new Vector2(x, y);
                if (q.Length() > lim) continue;
                float c = Clearance(s, q);
                if (clear ? c > bc : c < bc) { bc = c; best = q; }
            }
        return best;
    }

    /// <summary>Runs <paramref name="seconds"/> with an idle input; <paramref name="report"/> (frame, tick about to run) -> a report
    /// (tick, spot) to deliver now, or null. Returns the game and the ticks of the own glider's hit / out events.</summary>
    private static (GlideAcademy G, List<int> Hits) Run(int seed, int seconds, Func<GlideFrame, int, (float T, Vector2 P)?>? report,
        Action<GlideAcademy>? everyTick = null)
    {
        var g = Start(seed);
        var hits = new List<int>();
        var inputs = new Dictionary<int, PlayerInput> { [Me] = new PlayerInput(0, 0, 0, 0, 0, 0, 1) };
        for (int t = 1; t <= seconds * 60 && !g.IsFinished; t++)
        {
            var f = (GlideFrame)g.Snapshot();
            if (report?.Invoke(f, g.TickNo + 1) is { } rp) g.ReportView(Me, rp.T, rp.P.X, rp.P.Y);
            everyTick?.Invoke(g);
            g.Tick(inputs);
            foreach (var e in ((GlideFrame)g.Snapshot()).Ev)
                if (e.P == Me && (e.K == "hit" || e.K == "out") && e.T == g.TickNo) hits.Add(e.T);
        }
        return (g, hits);
    }

    [Fact]
    public void A_phone_that_drew_its_glider_clear_is_not_hit_where_the_sim_glider_would_have_been()
    {
        // control: no reports, the idle glider in the middle is hit on the sim's position
        var (_, control) = Run(7, 40, null);
        Assert.True(control.Count >= 1, "the idle glider is hit without reports");
        // the phone drew its glider at each coming swarm's clearest spot: never hit, although the sim's glider sat in the middle
        var (_, clear) = Run(7, 40, (f, k) => Next(f) is { } s ? (k, Spot(s, f.R, clear: true)) : (k, Vector2.Zero));
        _out.WriteLine($"control hits at {string.Join(",", control)}; drawn clear: {clear.Count}");
        Assert.Empty(clear);
    }

    [Fact]
    public void A_phone_that_drew_contact_is_hit_and_bots_ignore_reports()
    {
        var (g, hits) = Run(7, 40, (f, k) => Next(f) is { } s ? (k, Spot(s, f.R, clear: false)) : (k, Vector2.Zero));
        _out.WriteLine($"drawn in contact: hits at {string.Join(",", hits)}");
        Assert.True(hits.Count >= 3, "every life is lost");
        Assert.True(g.IsFinished);

        // a bot's reports are ignored: its run is the same with and without them
        var a = new GlideAcademy(); var b = new GlideAcademy();
        var bots = MinigameSimTests.MakePlayers(2);
        a.Start(bots, 3, false); b.Start(bots, 3, false);
        var rngA = new Random(1); var rngB = new Random(1);
        for (int t = 0; t < 1800; t++)
        {
            b.ReportView(bots[0].PlayerId, b.TickNo + 1, 99, 99);
            b.ReportView(bots[0].PlayerId, b.TickNo + 1, 0, 0);
            var ia = bots.ToDictionary(p => p.PlayerId, p => a.BotInput(p.PlayerId, rngA));
            var ib = bots.ToDictionary(p => p.PlayerId, p => b.BotInput(p.PlayerId, rngB));
            a.Tick(ia); b.Tick(ib);
        }
        Assert.Equal(a.DebugGlider(bots[0].PlayerId), b.DebugGlider(bots[0].PlayerId));
        Assert.Equal(((GlideFrame)a.Snapshot()).G.Select(x => x.L), ((GlideFrame)b.Snapshot()).G.Select(x => x.L));
    }

    [Fact]
    public void A_stalled_phone_is_judged_once_its_picture_arrives_and_a_silent_one_after_the_wait()
    {
        // the phone draws in contact, but its reports reach the server in bursts 2.5 s late (a stalled link): the hits still come,
        // each judged when the picture of its tick has arrived (later than the tick, within the wait)
        var held = new List<(int At, float T, Vector2 P)>();
        var (_, late) = Run(7, 40, (f, k) =>
        {
            if (Next(f) is { } s) held.Add((k + 150, k, Spot(s, f.R, clear: false)));
            return null;
        }, g =>
        {
            for (int i = 0; i < held.Count; i++)
                if (held[i].At <= g.TickNo + 1) { g.ReportView(Me, held[i].T, held[i].P.X, held[i].P.Y); held.RemoveAt(i--); }
        });
        _out.WriteLine($"late pictures: hits at {string.Join(",", late)}");
        Assert.True(late.Count >= 3, "the late pictures still judge (lives lost)");

        // a phone that reported once and then went silent: judged on the sim's position after ReportWaitTicks
        var (_, control) = Run(7, 40, null);
        var (_, silent) = Run(7, 40, (f, k) => k == 1 ? (1, Vector2.Zero) : null);
        _out.WriteLine($"control {string.Join(",", control)}; silent {string.Join(",", silent)}");
        Assert.NotEmpty(silent);
        Assert.Equal(control[0] + GlideAcademy.ReportWaitTicks, silent[0]);
    }
}
