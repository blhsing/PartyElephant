using System.Numerics;
using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Glide Academy's phone view (GlidePhoneView: the online landscape view and the browser TV view).</summary>
public class GlidePhoneViewTests
{
    private readonly ITestOutputHelper _out;
    public GlidePhoneViewTests(ITestOutputHelper output) => _out = output;

    private sealed class Run
    {
        public readonly GlideAcademy G;
        public readonly List<MinigamePlayer> Players;
        private readonly Dictionary<int, Random> _rngs;
        private readonly Dictionary<int, PlayerInput> _in = new();
        public Run(int n, int seed = 5, bool practice = false, bool invincible = false, bool? views = true)
        {
            G = new GlideAcademy { Invincible = invincible, PhoneViews = views };
            Players = MinigameSimTests.MakePlayers(n);
            _rngs = Players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
            G.Start(Players, seed, practice);
        }
        public int Id(int i) => Players[i].PlayerId;
        public void Step(int ticks = 1)
        {
            for (int t = 0; t < ticks && !G.IsFinished; t++)
            {
                foreach (var p in Players) _in[p.PlayerId] = G.BotInput(p.PlayerId, _rngs[p.PlayerId]);
                G.Tick(_in);
            }
        }
        public GlidePhoneView View(int i, bool full = false) => (GlidePhoneView)G.PhoneView(i < 0 ? -1 : Id(i), full)!;
    }

    private static string Json(object o) => CoreJson.Serialize(o);

    [Fact]
    public void Off_unless_switched_on()
    {
        var r = new Run(4, views: null);
        r.Step(30);
        Assert.False(GlideAcademy.PhoneViewEnabled);          // the party laptop: no view stream for Glide
        Assert.Null(r.G.PhoneView(r.Id(0), true));
        var off = new Run(4, views: false);
        off.Step(30);
        Assert.Null(off.G.PhoneView(off.Id(0), false));
        Assert.Null(new GlideAcademy { PhoneViews = true }.PhoneView(1, true));   // not started
    }

    [Fact]
    public void Matches_the_tv_frame_in_centimetres()
    {
        var r = new Run(8, seed: 11, invincible: true);
        for (int s = 0; s < 40; s++)
        {
            r.Step(GlideAcademy.ViewEveryTicks * 7 + 3);
            var v = r.View(2);                       // computed now: the sample tick is this tick
            var f = (GlideFrame)r.G.Snapshot();
            Assert.Equal(f.T, v.Tk);
            Assert.Equal(r.Id(2), v.Me);
            Assert.Equal(8 * 8, v.G.Length);
            Assert.InRange(v.R - f.R * 100, -1.01, 1.01);
            Assert.InRange(v.V - f.V * 100, -1.01, 1.01);
            for (int i = 0; i < 8; i++)
            {
                var b = f.G[i];
                Assert.Equal(b.Id, v.G[i * 8]);
                Assert.InRange(v.G[i * 8 + 1] - b.X * 100, -1.01, 1.01);
                Assert.InRange(v.G[i * 8 + 2] - b.Y * 100, -1.01, 1.01);
                Assert.InRange(v.G[i * 8 + 3] - b.Z * 100, -1.01, 1.01);
                Assert.InRange(v.G[i * 8 + 4] - b.Rl * 100, -1.01, 1.01);
                Assert.InRange(v.G[i * 8 + 5] - b.Pt * 100, -1.01, 1.01);
                Assert.Equal(b.L, v.G[i * 8 + 6]);
                Assert.Equal(b.S, v.G[i * 8 + 7]);
            }
            Assert.Equal(f.Sw.Select(x => x.Id), v.Sw.Select(x => x.Id));
            for (int k = 0; k < f.Sw.Length; k++)
            {
                var a = f.Sw[k]; var b = v.Sw[k];
                Assert.Equal(a.K, b.K);
                Assert.InRange(b.Z - a.Z * 100, -1.01, 1.01);
                Assert.InRange(b.Ag - a.Ag * 100, -1.01, 1.01);
                Assert.InRange(b.Ta - a.Ta * 100, -1.01, 1.01);
                Assert.Equal(a.G.Length, b.G.Length);
                Assert.Equal(a.B.Length, b.B.Length);
                for (int j = 0; j < a.G.Length; j++) Assert.InRange(b.G[j] - a.G[j] * 100, -1.01, 1.01);
                for (int j = 0; j < a.B.Length; j++) Assert.InRange(b.B[j] - a.B[j] * 100, -1.01, 1.01);
                // motion descriptors and unmoved positions only for moving swarms, and only the kind that moves (gaps or balls)
                if (a.M.Length == 0) { Assert.Null(b.M); Assert.Null(b.G0); Assert.Null(b.B0); }
                else
                {
                    Assert.Equal(a.M, b.M);
                    if (a.K == 0) { Assert.Equal(a.G0.Length, b.G0!.Length); Assert.Null(b.B0); }
                    else { Assert.Equal(a.B0.Length, b.B0!.Length); Assert.Null(b.G0); }
                }
            }
            // the camera hint: centre and spread of the flying flock (the TV's framing)
            var fly = f.G.Where(x => x.S <= 1).ToList();
            Assert.Equal(fly.Count, v.Al);
            if (fly.Count > 0)
            {
                var c = fly.Aggregate(Vector2.Zero, (acc, x) => acc + new Vector2(x.X, x.Y)) / fly.Count;
                Assert.InRange(v.Cam[0] - c.X * 100, -3, 3);
                Assert.InRange(v.Cam[1] - c.Y * 100, -3, 3);
                Assert.InRange(v.Cam[2], 160, (int)(f.R * 100) + 61);
            }
        }
    }

    [Fact]
    public void Refreshes_at_about_twelve_hertz_and_repeats_the_same_body_between()
    {
        var r = new Run(12, seed: 3);
        r.Step(200);
        var ts = new List<int>();
        string? last = null;
        int bodies = 0;
        for (int t = 0; t < 120; t++)
        {
            r.Step();
            var v = r.View(0);
            string body = Json(v);
            if (body != last) { bodies++; last = body; }
            ts.Add(v.Tk);
        }
        // 2 s of ticks: one new sample every ViewEveryTicks (24), never going back
        Assert.Equal(ts.OrderBy(x => x).ToList(), ts);
        Assert.InRange(ts.Distinct().Count(), 23, 25);
        Assert.InRange(bodies, 23, 25);
        Assert.All(ts.Zip(ts.Skip(1)), p => Assert.True(p.Second - p.First is 0 or GlideAcademy.ViewEveryTicks));
    }

    [Fact]
    public void Spectator_and_roster()
    {
        var r = new Run(5);
        r.Step(90);
        var spec = r.View(-1, full: true);
        Assert.Equal(-1, spec.Me);
        Assert.Equal(-1, ((GlidePhoneView)r.G.PhoneView(9999, false)!).Me);   // not in this round: the spectator view
        Assert.NotNull(spec.Ro);
        Assert.Equal(r.Players.Select(p => p.PlayerId), spec.Ro!.Select(p => p.Id));
        Assert.Equal(r.Players.Select(p => p.Slot), spec.Ro!.Select(p => p.Sl));
        Assert.Equal(r.Players.Select(p => p.AvatarId), spec.Ro!.Select(p => p.A));
        Assert.Equal(r.Players.Select(p => p.Name), spec.Ro!.Select(p => p.N));
        Assert.Equal((int)MathF.Round(GlideAcademy.StartTunnelRadius(5) * 100), spec.R0);
        // the roster order is the glider order
        for (int i = 0; i < 5; i++) Assert.Equal(spec.Ro![i].Id, spec.G[i * 8]);
        var lean = Json(r.View(1));
        Assert.DoesNotContain("\"ro\"", lean);
        Assert.DoesNotContain("\"r0\"", lean);
        Assert.Contains("\"ro\"", Json(r.View(1, full: true)));
        Assert.Contains($"\"me\":{r.Id(1)}", lean);
        // the server merges the body into {"t":"view","k":tick,...}: the body must not carry its own t or k
        var root = JsonDocument.Parse(lean).RootElement;
        Assert.False(root.TryGetProperty("t", out _));
        Assert.False(root.TryGetProperty("k", out _));
        Assert.True(root.TryGetProperty("tk", out _));
    }

    [Fact]
    public void Carries_the_flocks_events()
    {
        var r = new Run(6, seed: 9);
        bool hit = false, swarm = false;
        for (int t = 0; t < 60 * 60 && !r.G.IsFinished && !(hit && swarm); t++)
        {
            r.Step();
            var v = r.View(0);
            if (v.Ev is null) continue;
            hit |= v.Ev.Any(e => e.K is "hit" or "out");
            swarm |= v.Ev.Any(e => e.K == "swarm");
        }
        Assert.True(swarm, "no swarm event seen");
        Assert.True(hit, "no hit / out event seen");
    }

    /// <summary>
    /// Real views for the phone's node test (web/test/glide-vectors.json): 12 invincible gliders for 100 s, one view every
    /// second from 60 s on (moving swarms of every stage up to 80 s), printed between markers; copy them out of the test log
    /// (web/test/glide-view-test.mjs checks its motion formulas against the server's own element positions).
    /// </summary>
    [Fact]
    public void Prints_vectors_for_the_phone_test()
    {
        var r = new Run(12, seed: 17, invincible: true);
        var list = new List<string>();
        for (int s = 1; s <= 100; s++)
        {
            r.Step(60);
            if (s >= 60 && (s % 2 == 0 || s >= 85)) list.Add(Json(r.View(3, full: list.Count == 0)));
        }
        Assert.Contains(list, j => j.Contains("\"m\":["));
        _out.WriteLine("GLIDE-VECTORS-BEGIN[" + string.Join(",", list) + "]GLIDE-VECTORS-END");
    }

    [Fact]
    public void Small_enough_for_36_phones()
    {
        var r = new Run(36, seed: 21, invincible: true);
        int maxLean = 0, maxTv = 0, maxFull = 0;
        for (int t = 0; t < 150 * 60; t += 15)
        {
            r.Step(15);
            maxLean = Math.Max(maxLean, Json(r.View(4)).Length);
            maxTv = Math.Max(maxTv, Json(r.G.Snapshot()).Length);
            if (t % 600 == 0) maxFull = Math.Max(maxFull, Json(r.View(4, full: true)).Length);
        }
        _out.WriteLine($"36 gliders, 150 s: phone view max {maxLean} B (full {maxFull} B), TV frame max {maxTv} B");
        Assert.True(maxLean < maxTv * 0.8, $"view {maxLean} B vs TV frame {maxTv} B");
        Assert.InRange(maxLean, 500, 6000);   // ~12/s: under ~70 KB/s per phone at the worst moment
    }
}
