using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>
/// The user, in a live online race: "my kart just fell off a gap after a cliff and it started drive underground and then pushed in the mid-air
/// face down unable to move". Every gap of both tracks (plain and mirrored, main loop and shortcuts) is driven into at several speeds, lateral
/// offsets and steering angles: a fall into a gap must always end in the normal respawn on the road within the usual time, the kart never runs
/// on below the ground, never hangs in the air, is never carried upside down and is never left unable to move.
/// </summary>
public class RallyGapFallTests
{
    private readonly ITestOutputHelper _out;
    public RallyGapFallTests(ITestOutputHelper o) => _out = o;

    public static TheoryData<string, bool> Tracks() => new()
    {
        { RallyTracks.DefaultId, false }, { RallyTracks.DefaultId, true }, { RallyTracks.ToylandId, false }, { RallyTracks.ToylandId, true },
    };

    [Theory, MemberData(nameof(Tracks))]
    public void Every_drive_into_a_gap_ends_in_a_prompt_respawn_on_the_road(string id, bool mirrored)
    {
        var model = RallyTracks.Model(RallyTracks.Get(id), mirrored);
        int runs = 0, falls = 0;
        var problems = new List<string>();
        foreach (var piece in model.Pieces)
            foreach (var gap in piece.Data.Gaps)
            {
                float s0 = piece.SAtU(gap.U0);
                foreach (float speed in new[] { 4f, 9f, 16f })
                    foreach (float frac in new[] { -1.3f, -0.6f, 0f, 0.6f, 1.3f })
                        foreach (float steer in new[] { 0f, -0.6f, 0.6f })
                        {
                            runs++;
                            string what = $"{(piece.RouteId == "" ? "main" : piece.RouteId)} gap u{gap.U0:0.#} speed {speed} d {frac}*half steer {steer}";
                            var r = Drive(id, mirrored, piece, s0 - 12f, frac, speed, steer);
                            if (r.Fell) falls++;
                            if (r.Problem is { } p) problems.Add(what + ": " + p);
                        }
            }
        // the cliffs: every open edge (a real drop at the road's edge), driven off at a few speeds
        foreach (var piece in model.Pieces)
            for (int si = 0; si < piece.Data.Sections.Length; si++)
            {
                var sec = piece.Data.Sections[si];
                float sa = piece.SAtU(sec.U0), sb = piece.SAtU(si == piece.Data.Sections.Length - 1 ? piece.Data.Points.Length - (piece.IsOpen ? 1 : 0) : sec.U1);
                foreach (int side in new[] { -1, 1 })
                {
                    if ((side < 0 ? sec.LeftEdge : sec.RightEdge) != RallyEdge.Open) continue;
                    for (float f = 0.2f; f < 0.9f; f += 0.3f)
                        foreach (float speed in new[] { 6f, 14f, 22f })
                        {
                            runs++;
                            var r = Drive(id, mirrored, piece, sa + (sb - sa) * f, side * 0.7f, speed, side * 0.8f);
                            if (r.Fell) falls++;
                            if (r.Problem is { } p) problems.Add($"{(piece.RouteId == "" ? "main" : piece.RouteId)} open edge {sec.Id} side {side} at {f:F1} speed {speed}: {p}");
                        }
                }
            }
        _out.WriteLine($"{id}{(mirrored ? " mirrored" : "")}: {runs} drives at the gaps and cliffs, {falls} into one");
        foreach (var p in problems.Take(30)) _out.WriteLine("  " + p);
        Assert.True(runs == 0 || falls > 0, "some drives fall into the gaps");
        Assert.Empty(problems);
    }

    private sealed record Result(bool Fell, string? Problem);

    private static Result Drive(string id, bool mirrored, RallyTrackModel piece, float s, float frac, float speed, float steer)
    {
        var g = new JingleRally { Options = new RallyOptions { TrackId = id, Mirrored = mirrored, NoObstacles = true, NoLooseProps = true, Santa = false, Items = false, NoTalents = true } };
        var players = MinigameSimTests.MakePlayers(1);
        g.Start(players, 4, true);
        int pid = players[0].PlayerId;
        g.DebugGhost(pid, 0);
        var m = g.Model;
        var pc = m.Pieces[piece.PieceIndex];
        float half = pc.PositionAt(s, 0).Half;
        if (pc == m) g.DebugPlace(pid, m.RelToStart(s), frac * half, speed);
        else g.DebugPlaceOnRoute(pid, pc.RouteId, s, frac * half, speed);
        bool fell = false; int carried = 0, falling = 0, air = 0, still = 0, back = -1, t;
        float lastX = float.NaN, lastZ = float.NaN;
        for (t = 0; t < 60 * 14 || fell && back < 0 && t < 60 * 18; t++)
        {
            float st = t < 30 ? 0f : steer;
            g.Tick(new Dictionary<int, PlayerInput> { [pid] = new PlayerInput(st, 0, Buttons.A, 0, 0, 0, t + 1) });
            var k = g.GetKart(pid);
            var f = ((RallyFrame)g.Snapshot()).K[0];
            switch (k.State)
            {
                case "falling": fell = true; falling++; if (falling > JingleRally.FallTicks + 2) return new(true, $"falling for {falling} ticks"); break;
                case "carried":
                    fell = true; carried++;
                    if (carried > JingleRally.CarryTicks + 2) return new(true, $"carried for {carried} ticks");
                    if (carried > 15 && (MathF.Abs(f.Rl ?? 0f) > 0.35f || MathF.Abs(f.Pt) > 0.35f)) return new(true, $"carried tilted: pitch {f.Pt:F2} roll {f.Rl:F2}");
                    break;
                case "air":
                    air++;
                    if (air > 6 * 60) return new(fell, "in the air for 6 s");
                    break;
                default: air = 0; break;
            }
            if (k.State is not ("falling" or "carried")) { falling = 0; carried = 0; }
            if (fell && back < 0 && k.State is "drive" or "drift")
            {
                back = t;
                var bp = m.Pieces.First(x => x.RouteId == k.Route); var bt = bp.Project(k.X, k.Z, -1, k.Y);
                if (MathF.Abs(bt.D) > bt.Half + 1f) return new(true, $"respawned off the road at D {bt.D:F1}");
            }
            // never moving on under the ground: a falling kart below a road's surface (inside its slab or embankment) does not slide along under it
            if (k.State == "falling" && falling > 1 && !float.IsNaN(lastX) && MathF.Abs(k.X - lastX) + MathF.Abs(k.Z - lastZ) > 0.01f)
                foreach (var p in m.Pieces)
                {
                    var tp = p.Project(k.X, k.Z, -1, k.Y);
                    if (tp.Dist > MathF.Abs(tp.D) + 0.5f || !p.HasGroundAt(tp, t / 60f)) continue;
                    float gy = p.GroundHeight(tp);
                    if (k.Y < gy - 0.5f && k.Y > gy - 8f) return new(true, $"falling kart moves along {gy - k.Y:F1} m under the road at D {tp.D:F1}");
                }
            // never left unable to move: on the gas, a racing kart on its wheels gets going again
            // (beside the road: hands off the wheel, a kart square against a tunnel's lining stays there, as it always did; the player steers off)
            if (k.State is "drive" && f.Tb is null && MathF.Abs(k.D) > 8.5f)
            {
                if (!float.IsNaN(lastX) && MathF.Abs(k.X - lastX) + MathF.Abs(k.Z - lastZ) < 0.002f) { if (++still > 90) return new(fell, "stuck: not moving for 1.5 s"); }
                else still = 0;
            }
            lastX = k.X; lastZ = k.Z;
            if (back >= 0 && t > back + 120) break;
        }
        if (fell)
        {
            var k = g.GetKart(pid);
            var p = m.Pieces.First(x => x.RouteId == k.Route);
            var tp = p.Project(k.X, k.Z, -1, k.Y);
            if (back < 0) return new(true, $"never back on its wheels (state {k.State})");
        }
        return new(fell, null);
    }
}
