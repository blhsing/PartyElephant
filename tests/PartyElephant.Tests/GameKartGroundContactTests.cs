using System.Numerics;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>
/// Karts on what the TV draws (docs/RALLY.md "Kart fit"): the tyres of every car look on the road at rest and in any pose (slopes, banks, the
/// suspension's lean, the body's bounce, steering), the players' avatars seated with head and shoulders above the cockpit rim and the body inside
/// the cab, and the jump ramps drawn where the sim's ground is. Reads the same glb files the TV and the phones load.
/// </summary>
public class GameKartGroundContactTests(ITestOutputHelper output)
{
    private static string Rally(string file) => GlbReader.RepoFile("game", "assets", "minigames", "rally", file);
    private static readonly string[] Wheels = ["Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR"];

    public static TheoryData<int, bool> CarFiles()
    {
        var d = new TheoryData<int, bool>();
        for (int c = 0; c < KartFit.Cars.Length; c++) { d.Add(c, false); d.Add(c, true); }
        return d;
    }

    public static TheoryData<int> CarLooks()
    {
        var d = new TheoryData<int>();
        for (int c = 0; c < KartFit.Cars.Length; c++) d.Add(c);
        return d;
    }

    private static (Vector3 Hub, float Radius, Vector3[] Points, float HalfWidth) Wheel(GlbReader g, string name)
    {
        var pts = g.Parts.Where(p => p.Group == name).SelectMany(p => p.Points).ToArray();
        Assert.NotEmpty(pts);
        float r = MathF.Max(pts.Max(p => p.Y) - pts.Min(p => p.Y), pts.Max(p => p.Z) - pts.Min(p => p.Z)) / 2;   // as the TV and the phone take it
        var hub = g.Origins[name];
        // how far the tyre reaches either side of its hub along the axle (a wheel is not centred on its hub: the cap stands out)
        return (hub, r, pts, MathF.Max(pts.Max(p => p.X) - hub.X, hub.X - pts.Min(p => p.X)));
    }

    [Theory]
    [MemberData(nameof(CarFiles))]
    public void Every_tyre_rests_on_the_kart_origin_plane(int car, bool lod)
    {
        string file = KartFit.Cars[car] + (lod ? "_lod" : "") + ".glb";
        var g = GlbReader.Load(Rally(file), "Wheel_");
        foreach (var w in Wheels)
        {
            var (hub, r, pts, _) = Wheel(g, w);
            float low = pts.Min(p => p.Y);
            output.WriteLine($"{file} {w}: hub y {hub.Y:0.000}, radius {r:0.000}, lowest {low * 100:0.0} cm");
            Assert.True(Math.Abs(low) <= 0.02f, $"{file} {w}: the tyre's lowest point is {low * 100:0.0} cm from the road (the kart's origin): it {(low < 0 ? "sinks" : "floats")}");
            Assert.True(Math.Abs(hub.Y - r - low) <= 0.01f, $"{file} {w}: hub - radius = {(hub.Y - r) * 100:0.0} cm but the tyre reaches {low * 100:0.0} cm");
        }
    }

    // Godot's Basis composition (column vectors, Ry(-H) Rx(Pt) Rz(-Rl)) in System.Numerics' row-vector convention
    private static Matrix4x4 Rot(float yaw, float pitch, float roll) => Matrix4x4.CreateRotationZ(roll) * Matrix4x4.CreateRotationX(pitch) * Matrix4x4.CreateRotationY(yaw);

    [Theory]
    [MemberData(nameof(CarLooks))]
    public void Tyres_touch_the_ground_on_slopes_and_banks_through_lean_bounce_and_steering(int car)
    {
        var g = GlbReader.Load(Rally(KartFit.Cars[car] + ".glb"), "Wheel_");
        var ws = Wheels.Select(w => (Name: w, Data: Wheel(g, w))).ToArray();
        float worstSink = 0, worstFloat = 0; int n = 0;
        string worstAt = "", floatAt = "";
        foreach (float slope in new[] { -0.34f, 0f, 0.28f })
        foreach (float bank in new[] { -0.12f, 0f, 0.12f })
        foreach (var (lp, lr) in new[] { (0f, 0f), (0.05f, 0f), (-0.07f, 0f), (0f, 0.08f), (0.03f, -0.08f) })
        foreach (var (heave, bp, br) in new[] { (0f, 0f, 0f), (0.1f, 0.15f, -0.1f), (-0.2f, -0.2f, 0.16f) })
        foreach (float steer in new[] { 0f, 0.4f })
        foreach (float spin in new[] { 0f, 0.37f, 1.9f })
        {
            const float yaw = 0.7f;
            var ground = Rot(yaw, slope, bank);
            var nrm = Vector3.TransformNormal(Vector3.UnitY, ground);
            float PlaneY(float x, float z) => -(nrm.X * x + nrm.Z * z) / nrm.Y;
            var pose = Rot(0, lp, lr) * ground;                                               // the sim's pitch and roll include the lean
            var body = Matrix4x4.CreateRotationZ(br) * Matrix4x4.CreateRotationX(bp) * Matrix4x4.CreateTranslation(0, heave, 0);   // the visual bounce
            var full = body * pose;
            Matrix4x4.Invert(full, out var inv);
            // the game fits the ground's normal through the ground under the four hubs (FL, FR, RR, RL round the kart)
            var hubs = ws.Select(w => Vector3.Transform(w.Data.Item1, full)).ToArray();
            Vector3[] fourHubs = [.. new[] { 0, 1, 3, 2 }.Select(i => new Vector3(hubs[i].X, PlaneY(hubs[i].X, hubs[i].Z), hubs[i].Z))];
            foreach (var (name, (hub, r, pts, hw)) in ws)
            {
                bool front = hub.Z > 0;                                                       // the glb's front is +Z
                var turn = Matrix4x4.CreateRotationX(spin) * Matrix4x4.CreateRotationY(front ? steer : 0f);
                var hubW = Vector3.Transform(hub, full);
                var axle = Vector3.TransformNormal(Vector3.TransformNormal(Vector3.UnitX, turn), full);
                float lift = KartFit.WheelLift(hubW, axle, r, PlaneY(hubW.X, hubW.Z), KartFit.GroundNormal(fourHubs), hw);
                var liftLocal = Vector3.TransformNormal(new Vector3(0, lift, 0), inv);
                float low = float.MaxValue;
                foreach (var p in pts)
                {
                    var w = Vector3.Transform(Vector3.Transform(p - hub, turn) + hub + liftLocal, full);
                    low = MathF.Min(low, Vector3.Dot(nrm, w));                                // distance above the ground plane (through the origin)
                }
                n++;
                if (low < worstSink) { worstSink = low; worstAt = $"lift {lift:0.000} {name} slope {slope} bank {bank} lean {lp}/{lr} bounce {heave}/{bp}/{br} steer {steer} spin {spin}"; }
                if (low > worstFloat) { worstFloat = low; floatAt = $"{name} slope {slope} bank {bank} lean {lp}/{lr} bounce {heave}/{bp}/{br} steer {steer} spin {spin}"; }
            }
        }
        output.WriteLine($"{KartFit.Cars[car]}: {n} wheel poses, deepest {worstSink * 100:0.0} cm ({worstAt}), highest {worstFloat * 100:0.0} cm ({floatAt})");
        Assert.True(worstSink >= -0.01f, $"{KartFit.Cars[car]}: a tyre sinks {-worstSink * 100:0.0} cm into the ground ({worstAt})");
        Assert.True(worstFloat <= 0.025f, $"{KartFit.Cars[car]}: a tyre floats {worstFloat * 100:0.0} cm above the ground");
    }

    [Fact]
    public void Without_the_fit_the_lean_alone_pushes_tyres_into_the_road()
    {
        // the bug this guards: posing the whole car by the sim's pitch (0.05 rad nose up under throttle) puts the rear tyres under the road
        var g = GlbReader.Load(Rally("car_windup.glb"), "Wheel_");
        var (_, _, pts, _) = Wheel(g, "Wheel_RL");
        var pose = Rot(0, -0.05f, 0);
        float low = pts.Min(p => Vector3.Transform(p, pose).Y);
        output.WriteLine($"Wind-Up rear tyre at 0.05 rad nose up, no fit: {low * 100:0.0} cm");
        Assert.True(low < -0.02f);
    }

    // ---------------------------------------------------------------- drivers

    private static readonly Lazy<List<(string Id, Vector3[] Points)>> AvatarSet = new(() =>
    {
        var dir = Path.GetDirectoryName(GlbReader.RepoFile("game", "assets", "characters", "lod", "f-cool-01.glb"))!;
        return Directory.GetFiles(dir, "*.glb").OrderBy(x => x)
            .Select(f => (Path.GetFileNameWithoutExtension(f), GlbReader.Load(f).Parts.SelectMany(p => p.Points).ToArray())).ToList();
    });

    [Theory]
    [MemberData(nameof(CarLooks))]
    public void Drivers_sit_with_head_and_shoulders_above_the_cockpit_rim_and_the_body_inside_the_cab(int car)
    {
        var g = GlbReader.Load(Rally(KartFit.Cars[car] + ".glb"), "Wheel_", "Outline");
        var seat = g.Empties["DriverSeat"];
        var body = g.Parts.Where(p => p.Group == "").SelectMany(p => p.Points).ToArray();
        // the cockpit rim beside the hips (the table in KartFit / models3d.js)
        float rim = body.Where(p => Math.Abs(p.X - seat.X) is > 0.2f and < 0.45f && Math.Abs(p.Z - seat.Z) < 0.3f).Max(p => p.Y);
        Assert.True(Math.Abs(rim - KartFit.Rim[car]) <= 0.02f, $"{KartFit.Cars[car]}: the cockpit rim is at {rim:0.000} m, KartFit.Rim says {KartFit.Rim[car]}");
        float feet = KartFit.DriverFeet(car), s = KartFit.DriverScale;
        float bottom = body.Where(p => Math.Abs(p.Z - seat.Z) < 0.5f && Math.Abs(p.X - seat.X) < 0.3f).Min(p => p.Y);
        Assert.True(feet >= bottom, $"{KartFit.Cars[car]}: the driver's feet ({feet:0.00}) are below the car's floor ({bottom:0.00})");
        // the car's half width beside each 15 cm x 10 cm cell (fore-aft, height) around the cab
        var half = new Dictionary<(int, int), float>();
        foreach (var b in body)
        {
            var key = ((int)MathF.Floor((b.Z - seat.Z) / 0.15f), (int)MathF.Floor(b.Y / 0.1f));
            half[key] = MathF.Max(half.GetValueOrDefault(key), MathF.Abs(b.X - seat.X));
        }
        int checkedAvatars = 0;
        float lowestHead = float.MaxValue, widest = float.MinValue, lowestShoulder = float.MaxValue;
        string widestId = "";
        foreach (var (id, pts) in AvatarSet.Value)
        {
            // the avatar faces +Z like the glb car (the TV turns both half round), origin between the feet
            var placed = pts.Select(p => new Vector3(seat.X + s * p.X, feet + s * p.Y, seat.Z + s * p.Z)).ToArray();
            lowestHead = MathF.Min(lowestHead, placed.Max(p => p.Y));
            lowestShoulder = MathF.Min(lowestShoulder, feet + KartFit.ShoulderFrac * s * (pts.Max(p => p.Y) - pts.Min(p => p.Y)));
            // below the rim the avatar stays inside the car's body: never wider than the car beside it
            foreach (var p in placed)
            {
                if (p.Y >= rim) continue;
                var key = ((int)MathF.Floor((p.Z - seat.Z) / 0.15f), (int)MathF.Floor(p.Y / 0.1f));
                // the bodywork within a cell either way fore and aft and two up or down (big flat panels have few vertices)
                float carHalf = 0;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dy = -2; dy <= 2; dy++)
                        carHalf = MathF.Max(carHalf, half.GetValueOrDefault((key.Item1 + dz, key.Item2 + dy)));
                float outside = MathF.Abs(p.X - seat.X) - carHalf;
                if (outside > widest) { widest = outside; widestId = id; }
            }
            checkedAvatars++;
        }
        output.WriteLine($"{KartFit.Cars[car]}: seat {seat}, rim {rim:0.000} (table {KartFit.Rim[car]}), feet {feet:0.000}, scale {s}, lowest head top {lowestHead:0.00}, lowest shoulders {lowestShoulder:0.00}, most outside the body {widest * 100:0.0} cm ({widestId}), {checkedAvatars} avatars");
        Assert.True(checkedAvatars >= 6);
        Assert.True(lowestHead >= rim + 0.4f, $"{KartFit.Cars[car]}: a head tops out at {lowestHead:0.00} m, under 0.4 m above the rim {rim:0.00}");
        Assert.True(lowestShoulder >= rim + 0.02f, $"{KartFit.Cars[car]}: the shoulders ({lowestShoulder:0.00}) are not above the rim ({rim:0.00})");
        Assert.True(widest <= 0.02f, $"{KartFit.Cars[car]}: avatar {widestId} pokes {widest * 100:0.0} cm out through the bodywork below the rim");
    }

    // ---------------------------------------------------------------- ramps

    public static TheoryData<string, bool> Tracks() => new() { { RallyTracks.DefaultId, false }, { RallyTracks.DefaultId, true }, { RallyTracks.ToylandId, false }, { RallyTracks.ToylandId, true } };

    [Theory]
    [MemberData(nameof(Tracks))]
    public void The_road_ribbon_over_every_ramp_is_the_sims_ground(string id, bool mirror)
    {
        // the TV draws a ramp's road with the track model's PositionAt (RallyTrackScene.BuildPiece); a kart rests at GroundHeight
        var m = RallyTracks.Model(RallyTracks.Get(id), mirror);
        int samples = 0; float worst = 0;
        foreach (var piece in m.Pieces)
            foreach (var r in piece.Data.Ramps)
            {
                float s0 = piece.SAtU(r.U0), s1 = piece.SAtU(r.U1);
                for (float s = s0; s <= s1; s += 0.25f)
                    for (float f = -0.9f; f <= 0.91f; f += 0.3f)
                    {
                        var c = piece.PositionAt(s, 0);
                        var p = piece.PositionAt(s, f * c.Half);
                        var tp = piece.Project(p.X, p.Z, -1, p.Y);
                        if (!piece.HasGround(tp)) continue;
                        worst = MathF.Max(worst, MathF.Abs(piece.GroundHeight(tp) - p.Y));
                        samples++;
                    }
            }
        output.WriteLine($"{id}{(mirror ? " mirrored" : "")}: {samples} samples on ramps, worst {worst * 100:0.00} cm");
        Assert.True(samples > 50);
        Assert.True(worst <= 0.01f, $"the drawn ramp is {worst * 100:0.0} cm off the sim's ground");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Santas_belt_ramp_deck_is_drawn_on_the_sims_ground(bool mirror)
    {
        var m = RallyTracks.Model(RallyTracks.Get(RallyTracks.DefaultId), mirror);
        var l = m.Data.Landmarks.First(x => x.Kind == "santa");
        var belt = GlbReader.Load(Rally("wk_santa_belt_ramp.glb"));
        // the pieces are fitted to the road's plan, so the mirrored track places them mirrored (RallyLandmarks, RallyMirrorMesh)
        if (mirror) foreach (var part in belt.Parts) for (int i = 0; i < part.Points.Length; i++) part.Points[i].X = -part.Points[i].X;
        var origin = new Vector3(l.X, l.Y, l.Z);
        float yaw = -l.Heading + MathF.PI;                                                    // RallyLandmarks: the Santa pieces' placement
        var place = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(origin);
        Matrix4x4.Invert(place, out var toBelt);
        var ramp = m.Data.Ramps.First();
        float lip = m.SAtU(ramp.U1);
        (int Samples, float Worst, int Below, string At) Measure()
        {
            int n = 0, below = 0; float worst = 0; string at = "";
            for (float s = lip - 80f; s <= lip + 50f; s += 1f)
            {
                if (MathF.Abs(s - lip) < 0.5f) continue;                                    // the lip's edge: the deck ends there, the kart takes off
                var c = m.PositionAt(s, 0);
                if (!c.HasGround) continue;
                for (float d = -4.5f; d <= 4.51f; d += 1.5f)
                {
                    var p = m.PositionAt(s, d);
                    // the running surface is the belt's flat middle (|x| < 6.12 m); its welted, stitched edge is a kerb, and where the belt
                    // sits off the road's centre (up to 2.9 m at its start) the kerb reaches into the road's outer metres
                    if (MathF.Abs(Vector3.Transform(new Vector3(p.X, p.Y, p.Z), toBelt).X) > 6.1f) continue;
                    float top = belt.TopAt(p.X, p.Z, null, place, p.Y + 2.5f);
                    if (float.IsNaN(top)) continue;
                    if (top < p.Y - 0.5f) { below++; continue; }                             // under the road (hidden), not a deck a kart is on
                    n++;
                    float e = top - p.Y;
                    if (MathF.Abs(e) > MathF.Abs(worst)) { worst = e; at = $"{s - lip:0} m from the lip, d {d}"; }
                }
            }
            return (n, worst, below, at);
        }
        var before = Measure();
        output.WriteLine($"as modelled: {before.Samples} deck samples over the road, worst {before.Worst * 100:0} cm ({before.At}), {before.Below} under the road");
        foreach (var part in belt.Parts)
        {
            var off = SantaBeltDrape.Offsets(m, origin, yaw, part.Points);
            for (int i = 0; i < part.Points.Length; i++) part.Points[i].Y += off[i];
        }
        var after = Measure();
        output.WriteLine($"draped: {after.Samples} deck samples over the road, worst {after.Worst * 100:0.0} cm ({after.At}), {after.Below} under the road");
        Assert.True(after.Samples > 300, "the deck should cover the ramp, its run-up and the landing");
        // the deck floats SantaBeltDrape.Above (1.2 cm) over the road; its inlays (herringbone ribs, buckle castings) stand up to 1.8 cm on
        // it, and its flat panels span up to 1.6 m across a road that bends under the belt (up to 2.5 cm of sag): 5.5 cm at most, never under
        Assert.True(after.Worst >= -0.005f && after.Worst <= 0.055f, $"the deck is drawn {after.Worst * 100:0.0} cm from the sim's ground ({after.At}): a kart sinks in or floats over it");
    }
}
