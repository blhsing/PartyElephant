namespace PartyElephant.Core.Minigames;

/// <summary>
/// "Demo Oval": the smallest track that uses a shortcut. A 260 m x 140 m stadium with a muddy stretch on the east straight and a clean bypass with a
/// ramp and a jump over a small ravine. The unit tests build on it (they add elements and mutate it), and it is a worked example of the route format
/// (docs/RALLY_TRACK.md). Not selectable in the game.
/// </summary>
public static class RallyDemoTrack
{
    public const string Id = "demo-oval";

    public static RallyTrack Create()
    {
        const float A = 260f, R = 70f, step = 32.5f;
        var pts = new List<RallyPoint>();
        for (int i = 0; i < 8; i++) pts.Add(new RallyPoint { X = 0, Z = -step * i, W = 16 });                     // u 0..7   west straight, north
        for (int k = 0; k < 7; k++) { float th = MathF.PI - k * MathF.PI / 7f; pts.Add(new RallyPoint { X = R + R * MathF.Cos(th), Z = -A - R * MathF.Sin(th), W = 16 }); }   // u 8..14 top arc
        for (int i = 0; i < 8; i++) pts.Add(new RallyPoint { X = 2 * R, Z = -A + step * i, W = 16 });             // u 15..22 east straight, south
        for (int k = 0; k < 7; k++) { float ph = k * MathF.PI / 7f; pts.Add(new RallyPoint { X = R + R * MathF.Cos(ph), Z = R * MathF.Sin(ph), W = 16 }); }                     // u 23..29 bottom arc

        RallySection Sec(string id, string en, float u0, float u1, RallySurface s = RallySurface.Road) => new() { Id = id, NameEn = en, NameZh = en, U0 = u0, U1 = u1, Surface = s };
        var route = new RallyRoute
        {
            Id = "bypass", NameEn = "Clean Bypass", NameZh = "乾淨便道", Kind = "jump", Sign = "BYPASS", FromU = 16, ToU = 21, Risk = 0.7f, GainMin = 0.55f, GainMax = 3f,
            Points =
            [
                new RallyPoint { X = 140, Z = -227.5f, W = 12 }, new RallyPoint { X = 152, Z = -205, W = 9 }, new RallyPoint { X = 156, Z = -180, W = 9 },
                new RallyPoint { X = 156, Z = -164, W = 9 }, new RallyPoint { X = 156, Z = -140, W = 9 }, new RallyPoint { X = 156, Z = -110, W = 9 },
                new RallyPoint { X = 150, Z = -85, W = 10 }, new RallyPoint { X = 140, Z = -65, W = 12 },
            ],
            Sections = [Sec("bypass", "Clean Bypass", 0, 7)],
            Ramps = [new RallyRamp { U0 = 1.3f, U1 = 2f, Pitch = 0.24f }],
            Gaps = [new RallyGap { U0 = 2, U1 = 3 }],
            SurfaceZones = [new RallySurfaceZone { U0 = 3.2f, U1 = 3.8f, Surface = RallySurface.Boost, LatMin = -0.65f, LatMax = 0.05f }],
            Checkpoints = [new RallyCheckpoint { U = 1f }, new RallyCheckpoint { U = 4.5f }],
            Respawns = [new RallyRespawn { U = 0.6f }, new RallyRespawn { U = 4f }],
            ItemBoxes = [new RallyItemBox { U = 5f, Lateral = 0f, Risky = true }],
        };
        return new RallyTrack
        {
            Id = Id, NameEn = "Demo Oval", NameZh = "示範橢圓",
            Points = pts.ToArray(),
            Sections =
            [
                Sec("west", "West Straight", 0, 8), Sec("top", "North Turn", 8, 15), Sec("east1", "East Straight", 15, 16), Sec("mud", "Muddy Stretch", 16, 21, RallySurface.Mud),
                Sec("east2", "East Run-out", 21, 23), Sec("south", "South Turn", 23, 30),
            ],
            // a strip of packed verge along the right of the muddy stretch: no patch closes the whole road (validator rule "clear lane")
            SurfaceZones = [new RallySurfaceZone { U0 = 16, U1 = 21, Surface = RallySurface.Verge, LatMin = 0.55f, LatMax = 1f }],
            StartU = 4,
            Checkpoints = Enumerable.Range(0, 7).Select(i => new RallyCheckpoint { U = new float[] { 6, 9.5f, 12.5f, 15.4f, 21.6f, 25f, 28.5f }[i] }).ToArray(),
            Respawns = new float[] { 1f, 4.5f, 7.5f, 11f, 14f, 15.5f, 18.5f, 21.5f, 24f, 27f }.Select(u => new RallyRespawn { U = u }).ToArray(),
            ItemBoxes = [new RallyItemBox { U = 6, Lateral = -0.4f }, new RallyItemBox { U = 6, Lateral = 0.4f }],
            Routes = [route],
        };
    }
}
