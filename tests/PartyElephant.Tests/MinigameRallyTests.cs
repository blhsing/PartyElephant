using System.Diagnostics;
using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Jingle Rally: track data, validator, driving physics, race rules, bots and speed (kart step 1).</summary>
public class MinigameRallyTests
{
    private readonly ITestOutputHelper _out;
    public MinigameRallyTests(ITestOutputHelper output) => _out = output;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ---------------- helpers ----------------

    /// <summary>Runs a race with bot inputs; <paramref name="each"/> is called after every tick.</summary>
    private sealed class Race
    {
        public readonly JingleRally G;
        public readonly List<MinigamePlayer> Players;
        private readonly Dictionary<int, Random> _rngs;
        private readonly Dictionary<int, PlayerInput> _inputs = new();
        public readonly HashSet<int> Idle = new();
        public BotSkill Skill = BotSkill.Expert;
        public int Ticks;

        public Race(int n, int seed, RallyOptions? options = null, bool practice = false)
        {
            G = new JingleRally { Options = options ?? new RallyOptions() };
            Players = MinigameSimTests.MakePlayers(n);
            _rngs = Players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
            G.Start(Players, seed, practice);
        }

        public void Step()
        {
            foreach (var p in Players)
                _inputs[p.PlayerId] = Idle.Contains(p.PlayerId) ? PlayerInput.Idle : G.BotInput(p.PlayerId, _rngs[p.PlayerId], Skill);
            G.Tick(_inputs);
            Ticks++;
        }

        public void Run(int maxTicks, Action<int>? each = null, bool catchCancel = false)
        {
            try { for (int t = 0; t < maxTicks && !G.IsFinished; t++) { Step(); each?.Invoke(Ticks); } }
            catch (OperationCanceledException) when (catchCancel) { }
        }
    }

    /// <summary>Hand-driven kart(s) on the track; every other player idles.</summary>
    private sealed class Rig
    {
        public readonly JingleRally G;
        public readonly List<MinigamePlayer> Players;
        public readonly Dictionary<int, PlayerInput> In = new();
        private int _seq;
        public Rig(int n = 1, RallyOptions? options = null, bool practice = true, int seed = 4)
        {
            G = new JingleRally { Options = options ?? new RallyOptions() };
            Players = MinigameSimTests.MakePlayers(n);
            G.Start(Players, seed, practice);
            for (int i = 0; i < n; i++) G.DebugGhost(Players[i].PlayerId, 0);
        }
        public int Id(int i = 0) => Players[i].PlayerId;
        public RallyKartInfo K(int i = 0) => G.GetKart(Id(i));
        public RallyTrackModel M => G.Model;
        public void Set(int i, Buttons b, float steer = 0f) => In[Id(i)] = new PlayerInput(steer, 0, b, 0, 0, 0, ++_seq);
        public void Step(int ticks = 1) { for (int t = 0; t < ticks; t++) { foreach (var p in Players) { if (!In.ContainsKey(p.PlayerId)) In[p.PlayerId] = PlayerInput.Idle; } G.Tick(In); } }
        public IEnumerable<FrameEvent> Events() => ((RallyFrame)G.Snapshot()).Ev;
        public void Place(int i, float s, float d, float speed, float headingOffset = 0f) =>
            G.DebugPlace(Id(i), M.RelToStart(s), d, speed, headingOffset);
        /// <summary>Counts events of a kind over <paramref name="ticks"/> ticks of input, collecting each once.</summary>
        public List<FrameEvent> Drive(int ticks, Func<int, (Buttons, float)> input, int i = 0)
        {
            var seen = new HashSet<(int, string, int)>(); var list = new List<FrameEvent>();
            for (int t = 0; t < ticks; t++)
            {
                var (b, s) = input(t);
                Set(i, b, s);
                Step();
                foreach (var e in Events()) if (seen.Add((e.T, e.K, e.P))) list.Add(e);
            }
            return list;
        }
    }

    private static string Snap(IMinigame g) => JsonSerializer.Serialize(g.Snapshot(), Json);

    // ================= track data =================

    [Fact]
    public void Toyland_circuit_is_valid_with_the_eight_sections_of_the_plan()
    {
        var t = ToylandCircuit.Create();
        Assert.Empty(RallyTrackValidator.Validate(t));
        Assert.Equal(["giftWrap", "gingerbread", "candyCane", "frozenLake", "toyTrain", "skiJump", "avalanche", "greatTree"],
            t.Sections.Select(s => s.Id).ToArray());
        Assert.All(t.Sections, s => { Assert.False(string.IsNullOrEmpty(s.NameZh)); Assert.False(string.IsNullOrEmpty(s.NameEn)); });
        var m = new RallyTrackModel(t);
        _out.WriteLine($"Toyland: {t.Points.Length} points, lap {m.Length:F0} m");
        Assert.InRange(m.Length, 800f, 1200f);
        Assert.Equal(RallySurface.Ice, t.Sections[3].Surface);
        Assert.Contains(t.SurfaceZones, z => z.Surface == RallySurface.Icing);
        Assert.Contains(t.SurfaceZones, z => z.Surface == RallySurface.Boost);
        Assert.Equal(RallyEdge.Open, t.Sections[6].RightEdge);
        Assert.Single(t.Ramps);
        Assert.Equal(2, t.Gaps.Length);
        Assert.NotEmpty(t.ItemBoxes);
        Assert.Contains(t.ItemBoxes, b => b.Risky);
        // deterministic: generating twice gives identical data
        Assert.Equal(RallyTrackLoader.ToJson(t), RallyTrackLoader.ToJson(ToylandCircuit.Create()));
    }

    [Fact]
    public void Track_json_round_trips_and_the_loaded_track_behaves_the_same()
    {
        var t = ToylandCircuit.Create();
        string json = RallyTrackLoader.ToJson(t);
        var back = RallyTrackLoader.Load(json);
        Assert.Equal(json, RallyTrackLoader.ToJson(back));
        var a = new RallyTrackModel(t); var b = RallyTrackLoader.LoadModel(json);
        Assert.Equal(a.Length, b.Length);
        Assert.Equal(a.StartS, b.StartS);
        for (float s = 0; s < a.Length; s += 37)
        {
            var pa = a.PositionAt(s, 2f); var pb = b.PositionAt(s, 2f);
            Assert.Equal(pa.X, pb.X, 3); Assert.Equal(pa.Z, pb.Z, 3); Assert.Equal(pa.Y, pb.Y, 3);
        }
        // enums are camelCase strings, comments and trailing commas are accepted
        Assert.Contains("\"surface\": \"ice\"", json);
        Assert.Contains("\"rightEdge\": \"open\"", json);
        var withComment = json.Replace("\"version\": 1,", "// the format version\n  \"version\": 1,");
        Assert.NotNull(RallyTrackLoader.Load(withComment));
    }

    [Fact]
    public void Json_example_from_the_docs_loads()
    {
        // the smallest useful track: a rounded rectangle, written by hand as a designer would
        var t = RallyTrackLoader.Load(ExampleJson);
        Assert.Equal("example-rectangle", t.Id);
        var m = new RallyTrackModel(t);
        _out.WriteLine($"example: lap {m.Length:F0} m");
        var g = new JingleRally { Options = new RallyOptions { Track = t, Laps = 2 } };
        var players = MinigameSimTests.MakePlayers(4);
        g.Start(players, 1, false);
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(p.PlayerId));
        var inputs = new Dictionary<int, PlayerInput>();
        for (int i = 0; i < 400 * 60 && !g.IsFinished; i++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Hard);
            g.Tick(inputs);
        }
        Assert.True(g.IsFinished, "bots finish a race on the example track");
    }

    /// <summary>Also printed in docs/RALLY_TRACK.md.</summary>
    public const string ExampleJson = """
        {
          "version": 1,
          "id": "example-rectangle",
          "nameZh": "範例長方形", "nameEn": "Example Rectangle",
          "points": [
            { "x": 0,     "z": 0,      "w": 20 }, { "x": 0,     "z": -40,    "w": 20 }, { "x": 0,     "z": -80,    "w": 20 },
            { "x": 0,     "z": -120,   "w": 16 }, { "x": 0,     "z": -160,   "w": 16 },
            { "x": 6.1,   "z": -190.6, "w": 16 }, { "x": 23.4,  "z": -216.6, "w": 16 }, { "x": 49.4,  "z": -233.9, "w": 16 },
            { "x": 80,    "z": -240,   "w": 16 }, { "x": 120,   "z": -240,   "w": 16 }, { "x": 160,   "z": -240,   "w": 16 },
            { "x": 200,   "z": -240,   "w": 16 }, { "x": 240,   "z": -240,   "w": 16 },
            { "x": 270.6, "z": -233.9, "w": 16 }, { "x": 296.6, "z": -216.6, "w": 16 }, { "x": 313.9, "z": -190.6, "w": 16 },
            { "x": 320,   "z": -160,   "w": 16 }, { "x": 320,   "z": -120,   "w": 16 }, { "x": 320,   "z": -80,    "w": 16 },
            { "x": 320,   "z": -40,    "w": 16 }, { "x": 320,   "z": 0,      "w": 16 }, { "x": 320,   "z": 40,     "w": 16 },
            { "x": 320,   "z": 80,     "w": 16 }, { "x": 320,   "z": 120,    "w": 16 },
            { "x": 313.9, "z": 150.6,  "w": 16 }, { "x": 296.6, "z": 176.6,  "w": 16 }, { "x": 270.6, "z": 193.9,  "w": 16 },
            { "x": 240,   "z": 200,    "w": 16 }, { "x": 200,   "z": 200,    "w": 16 }, { "x": 160,   "z": 200,    "w": 16 },
            { "x": 120,   "z": 200,    "w": 16 }, { "x": 80,    "z": 200,    "w": 16 },
            { "x": 49.4,  "z": 193.9,  "w": 16 }, { "x": 23.4,  "z": 176.6,  "w": 18 }, { "x": 6.1,   "z": 150.6,  "w": 20 },
            { "x": 0,     "z": 120,    "w": 20 }, { "x": 0,     "z": 80,     "w": 20 }, { "x": 0,     "z": 40,     "w": 20 }
          ],
          "sections": [
            { "id": "start", "nameZh": "起跑", "nameEn": "Start", "u0": 0, "u1": 8, "leftEdge": "wall", "rightEdge": "wall" },
            { "id": "loop", "nameZh": "繞圈", "nameEn": "Loop", "u0": 8, "u1": 38, "leftEdge": "shoulder", "rightEdge": "wall", "shoulderWidth": 5 }
          ],
          "surfaceZones": [ { "u0": 9, "u1": 11, "surface": "ice", "latMin": -1, "latMax": 0 } ],
          "startU": 0,
          "grid": { "columns": 3, "rowSpacing": 7.5, "columnSpacing": 5.5, "firstRowGap": 6 },
          "checkpoints": [ { "u": 3 }, { "u": 6 }, { "u": 9 }, { "u": 12 }, { "u": 15 }, { "u": 18 }, { "u": 21 }, { "u": 24 }, { "u": 27 }, { "u": 30 }, { "u": 33 } ],
          "respawns": [ { "u": 0.5, "lateral": 0 }, { "u": 4, "lateral": 0 }, { "u": 8, "lateral": 0 }, { "u": 12, "lateral": 0 }, { "u": 16, "lateral": 0 },
                        { "u": 20, "lateral": 0 }, { "u": 24, "lateral": 0 }, { "u": 28, "lateral": 0 }, { "u": 32, "lateral": 0 }, { "u": 36, "lateral": 0 } ],
          "itemBoxes": [ { "u": 6, "lateral": -0.5 }, { "u": 6, "lateral": 0.5 } ]
        }
        """;

    private static object[] Bad(string name, Func<RallyTrack, RallyTrack> f, string expected) => [name, f, expected];

    public static IEnumerable<object[]> BadTracks()
    {
        yield return Bad("too few points", t => t with { Points = t.Points.Take(5).ToArray() }, "points: need");
        yield return Bad("width too small", t => t with { Points = t.Points.Select((p, i) => i == 3 ? p with { W = 2f } : p).ToArray() }, "points[3].w");
        yield return Bad("bank too steep", t => t with { Points = t.Points.Select((p, i) => i == 4 ? p with { Bank = 1.2f } : p).ToArray() }, "points[4].bank");
        yield return Bad("not finite", t => t with { Points = t.Points.Select((p, i) => i == 2 ? p with { X = float.NaN } : p).ToArray() }, "must be finite");
        yield return Bad("points too far apart", t => t with { Points = t.Points.Select((p, i) => i == 6 ? p with { X = p.X + 400 } : p).ToArray() }, "spacing");
        yield return Bad("bad id", t => t with { Id = "has space" }, "id:");
        yield return Bad("bad version", t => t with { Version = 2 }, "version");
        yield return Bad("sections with a hole", t => t with { Sections = t.Sections.Select((s, i) => i == 2 ? s with { U0 = s.U0 + 1 } : s).ToArray() }, "must be");
        yield return Bad("duplicate section id", t => t with { Sections = t.Sections.Select((s, i) => i == 1 ? s with { Id = t.Sections[0].Id } : s).ToArray() }, "duplicate");
        yield return Bad("last section short", t => t with { Sections = t.Sections.Take(7).ToArray() }, "last section must end");
        yield return Bad("bad zone", t => t with { SurfaceZones = [new RallySurfaceZone { U0 = 5, U1 = 4 }] }, "surfaceZones[0]");
        yield return Bad("start line outside", t => t with { StartU = 500 }, "startU");
        yield return Bad("too few checkpoints", t => t with { Checkpoints = t.Checkpoints.Take(2).ToArray() }, "at least 3");
        yield return Bad("checkpoint gap", t => t with { Checkpoints = [t.Checkpoints[0], t.Checkpoints[1], t.Checkpoints[2]] }, "checkpoints: gap");
        yield return Bad("checkpoints out of order", t => t with { Checkpoints = t.Checkpoints.Reverse().ToArray() }, "greater than the previous");
        yield return Bad("no respawns", t => t with { Respawns = [] }, "at least 1");
        yield return Bad("respawn gap", t => t with { Respawns = [t.Respawns[0]] }, "respawns: gap");
        yield return Bad("respawn in a gap", t => t with { Respawns = t.Respawns.Append(new RallyRespawn { U = t.Gaps[0].U0 + 0.5f }).ToArray() }, "lies in a gap");
        yield return Bad("gap off the points", t => t with { Gaps = [t.Gaps[0] with { U0 = t.Gaps[0].U0 + 0.5f }, t.Gaps[1]] }, "whole control points");
        yield return Bad("gap too long", t => t with { Gaps = [t.Gaps[0] with { U1 = t.Gaps[0].U0 + 12 }, t.Gaps[1]] }, "at most");
        yield return Bad("ramp too steep", t => t with { Ramps = [t.Ramps[0] with { Pitch = 1.2f }] }, "pitch");
        yield return Bad("ramp into a gap", t => t with { Ramps = [t.Ramps[0] with { U1 = t.Ramps[0].U1 + 1 }] }, "overlaps a gap");
        yield return Bad("grid too wide", t => t with { Grid = t.Grid with { Columns = 4, ColumnSpacing = 10 } }, "grid: road is");
        yield return Bad("grid on a bend", t => t with { StartU = t.Sections[1].U0 + 2 }, "grid:");
        yield return Bad("item box out of range", t => t with { ItemBoxes = [new RallyItemBox { U = 3, Lateral = 2 }] }, "itemBoxes[0].lateral");
        yield return Bad("bad shoulder", t => t with { Sections = t.Sections.Select((s, i) => i == 3 ? s with { ShoulderWidth = 99 } : s).ToArray() }, "shoulderWidth");
        // a figure of eight crossing itself at ground level
        yield return Bad("road overlaps itself", t => t with { Sections = [new RallySection { Id = "all", U0 = 0, U1 = 64 }], SurfaceZones = [], Ramps = [], Gaps = [], StartU = 0, Checkpoints = Enumerable.Range(1, 8).Select(i => new RallyCheckpoint { U = i * 8 - 4 }).ToArray(), Respawns = Enumerable.Range(0, 8).Select(i => new RallyRespawn { U = i * 8 + 0.5f }).ToArray(), ItemBoxes = [], Points = Enumerable.Range(0, 64).Select(i => new RallyPoint { X = 200f * MathF.Sin(i * MathF.Tau / 64), Z = 120f * MathF.Sin(2 * i * MathF.Tau / 64), W = 16f }).ToArray() }, "overlap");
    }

    [Theory]
    [MemberData(nameof(BadTracks))]
    public void Validator_catches_bad_data(string name, Func<RallyTrack, RallyTrack> mutate, string expected)
    {
        var bad = mutate(ToylandCircuit.Create());
        var errors = RallyTrackValidator.Validate(bad);
        _out.WriteLine($"{name}: {string.Join(" | ", errors.Take(3))}");
        Assert.NotEmpty(errors);
        Assert.Contains(errors, e => e.Contains(expected, StringComparison.OrdinalIgnoreCase));
        // and the loader refuses it with the same list
        string json;
        try { json = RallyTrackLoader.ToJson(bad); } catch (ArgumentException) { return; }   // NaN cannot even be written as JSON
        Assert.False(RallyTrackLoader.TryLoad(json, out var loaded, out var errs));
        Assert.Null(loaded);
        Assert.NotEmpty(errs);
        Assert.Throws<RallyTrackException>(() => RallyTrackLoader.Load(json));
    }

    [Fact]
    public void Loader_rejects_malformed_json_and_unknown_members()
    {
        Assert.False(RallyTrackLoader.TryLoad("{ not json", out _, out var e1));
        Assert.StartsWith("json:", e1[0]);
        Assert.False(RallyTrackLoader.TryLoad("null", out _, out var e2));
        Assert.NotEmpty(e2);
        string json = RallyTrackLoader.ToJson(ToylandCircuit.Create()).Replace("\"startU\"", "\"startUU\"");
        Assert.False(RallyTrackLoader.TryLoad(json, out _, out var e3));
        Assert.Contains("startUU", e3[0]);
        string typoEnum = RallyTrackLoader.ToJson(ToylandCircuit.Create()).Replace("\"ice\"", "\"fudge\"");
        Assert.False(RallyTrackLoader.TryLoad(typoEnum, out _, out _));
    }

    // ================= track queries =================

    [Fact]
    public void Projection_gives_lateral_offset_offtrack_surface_and_wall_limits()
    {
        var m = new RallyTrackModel(ToylandCircuit.Create(walled: true));
        int hint = -1;
        for (float s = 5; s < m.Length; s += 13.7f)
        {
            foreach (float d in new[] { -3f, 0f, 2.5f })
            {
                var pl = m.PositionAt(s, d);
                var p = m.Project(pl.X, pl.Z, hint);
                hint = p.Seg;
                Assert.Equal(s, p.S, 0.8);
                Assert.Equal(d, p.D, 0.35);
                Assert.False(m.IsOffTrack(p));
            }
        }
        // the road is [-half, half]; beyond that is off the track
        var c = m.PositionAt(300, 0);
        var half = m.Project(c.X, c.Z).Half;
        var outside = m.PositionAt(300, half + 1.5f);
        var po = m.Project(outside.X, outside.Z);
        Assert.True(m.IsOffTrack(po));
        Assert.Equal(RallySurface.DeepSnow, m.SurfaceAt(po));
        // a Wall edge stops at the road edge, a Shoulder edge a shoulder width later, an Open edge never
        var (lo, hi) = m.WallLimits(m.Project(c.X, c.Z));
        Assert.Equal(-half, lo, 2); Assert.Equal(half, hi, 2);
        var lake = m.PositionAt(m.SAtU(35f), 0);
        var (llo, lhi) = m.WallLimits(m.Project(lake.X, lake.Z));
        Assert.True(lhi > lake.Half + 5f);
        var pass = m.PositionAt(m.SAtU(72f), 0);
        var (_, phi) = m.WallLimits(m.Project(pass.X, pass.Z));
        Assert.True(float.IsPositiveInfinity(phi));
        Assert.False(m.HasGround(m.Project(m.PositionAt(m.SAtU(72f), pass.Half + 3f).X, m.PositionAt(m.SAtU(72f), pass.Half + 3f).Z)));
        // ice on the lake, icing puddle, boost pad
        Assert.Equal(RallySurface.Ice, m.SurfaceAt(m.Project(lake.X, lake.Z)));
        var puddle = m.PositionAt(m.SAtU(m.Data.SurfaceZones[0].U0 + 0.5f), -0.3f * 6);
        Assert.Equal(RallySurface.Icing, m.SurfaceAt(m.Project(puddle.X, puddle.Z)));
        var pad = m.Data.SurfaceZones.First(z => z.Surface == RallySurface.Boost);
        var padPos = m.PositionAt(m.SAtU((pad.U0 + pad.U1) / 2), 0);
        Assert.Equal(RallySurface.Boost, m.SurfaceAt(m.Project(padPos.X, padPos.Z)));
    }

    [Fact]
    public void Ground_has_a_ramp_a_ravine_and_a_drop()
    {
        var m = new RallyTrackModel(ToylandCircuit.Create());
        var t = m.Data;
        var ramp = t.Ramps[0];
        float lip = m.GroundHeight(m.Project(m.PositionAt(m.SAtU(ramp.U1 - 0.02f), 0).X, m.PositionAt(m.SAtU(ramp.U1 - 0.02f), 0).Z));
        Assert.InRange(lip, 3f, 5f);
        var g = t.Gaps[0];
        var mid = m.PositionAt(m.SAtU((g.U0 + g.U1) / 2), 0);
        Assert.False(m.HasGround(m.Project(mid.X, mid.Z)));
        var landing = m.PositionAt(m.SAtU(g.U1 + 0.3f), 0);
        Assert.True(m.HasGround(m.Project(landing.X, landing.Z)));
        Assert.InRange(m.GroundHeight(m.Project(landing.X, landing.Z)), -0.2f, 0.2f);
        // the Great Tree climbs, the star jump drops back to the straight
        var star = t.Gaps[1];
        Assert.InRange(m.PositionAt(m.SAtU(star.U0), 0).Y, 6f, 8f);
        Assert.InRange(m.PositionAt(m.SAtU(0.2f), 0).Y, -0.2f, 0.2f);
    }

    [Fact]
    public void Start_grid_holds_36_karts_on_the_road_without_overlap()
    {
        var m = new RallyTrackModel(ToylandCircuit.Create());
        var pos = new List<(float X, float Z)>();
        for (int i = 0; i < 36; i++)
        {
            var (s, d) = m.GridSlot(i);
            var p = m.PositionAt(s, d);
            var pr = m.Project(p.X, p.Z);
            Assert.True(MathF.Abs(pr.D) < pr.Half - 1.5f, $"slot {i} on the road");
            Assert.True(m.RelToStart(s) > m.Length - 100f, $"slot {i} is behind the line");
            pos.Add((p.X, p.Z));
        }
        for (int a = 0; a < 36; a++)
            for (int b = a + 1; b < 36; b++)
                Assert.True(MathF.Sqrt((pos[a].X - pos[b].X) * (pos[a].X - pos[b].X) + (pos[a].Z - pos[b].Z) * (pos[a].Z - pos[b].Z)) > 2.2f, $"slots {a} and {b} apart");
    }

    [Fact]
    public void Mirrored_track_is_valid_and_can_be_raced()
    {
        var t = ToylandCircuit.Create().Mirrored();
        Assert.Empty(RallyTrackValidator.Validate(t));
        var r = new Race(6, 7, new RallyOptions { Laps = 2, Mirrored = true });
        Assert.True(r.G.Mirrored);
        r.Run(300 * 60);
        Assert.True(r.G.IsFinished);
        Assert.Equal(0, ((RallyFrame)r.G.Snapshot()).K.Count(k => k.S == 6));
        MinigameSimTests.AssertValidPlacements(r.Players, r.G.Results);
    }

    // ================= registration, contract =================

    [Fact]
    public void Rally_is_registered_with_the_drive_scheme_and_stays_out_of_the_menu_for_now()
    {
        PartyElephant.Core.Minigames.Minigames.RegisterAll();
        var g = MinigameRegistry.Create("rally");
        Assert.Equal("rally", g.Info.Id);
        Assert.Equal("叮噹飆車", g.Info.NameZh);
        Assert.Equal("Jingle Rally", g.Info.NameEn);
        Assert.Equal(ControlScheme.Drive, g.Info.Controls);
        Assert.Equal(ScreenLayout.Shared, g.Info.Layout);
        Assert.True(g.Info.NeedsMotion);
        Assert.Equal((1, 36), (g.Info.MinPlayers, g.Info.MaxPlayers));
        Assert.DoesNotContain("rally", MinigameRegistry.Builtin);
        Assert.Contains("rally", MinigameRegistry.Ids);
        // settings still validate, with and without the new id known
        var s = new GameSettings { Minigames = ["rally", "bumper", "nope"], RallyLaps = 99 };
        var n = s.Normalized([.. MinigameRegistry.Builtin]);
        Assert.Equal(["bumper"], n.Minigames);
        Assert.Equal(5, n.RallyLaps);
        var n2 = s.Normalized([.. MinigameRegistry.Builtin, "rally"]);
        Assert.Equal(["rally", "bumper"], n2.Minigames);
        Assert.Equal(1, (new GameSettings { RallyLaps = 0 }).Normalized().RallyLaps);
        Assert.Equal(1, (new GameSettings { RallyLaps = 1 }).Normalized().RallyLaps);   // a one-lap sprint is allowed
        Assert.Equal(3, GameSettings.Default().RallyLaps);
        Assert.True(CoreJson.Deserialize<GameSettings>(CoreJson.Serialize(n2))!.SameAs(n2));
        Assert.True(CoreJson.Deserialize<GameSettings>("{\"minigames\":[\"bumper\"]}")!.RallyLaps == 3);   // old settings files
    }

    [Fact]
    public void Six_cars_with_the_stats_of_the_plan()
    {
        Assert.Equal(["dasher", "gingersnap", "snowplow", "cometsled", "windup", "bigstocking"], RallyCars.All.Select(c => c.Id).ToArray());
        (string, int[])[] table =
        [
            ("dasher", [3, 3, 3, 3, 3, 3]), ("gingersnap", [3, 5, 4, 1, 3, 2]), ("snowplow", [2, 2, 2, 5, 2, 5]),
            ("cometsled", [5, 2, 2, 2, 2, 1]), ("windup", [2, 4, 5, 2, 5, 2]), ("bigstocking", [3, 3, 2, 4, 3, 4]),
        ];
        foreach (var (id, st) in table)
        {
            var c = RallyCars.Get(id);
            Assert.Equal(st, new[] { c.Speed, c.Accel, c.Handling, c.Weight, c.Drift, c.OffRoad });
        }
        Assert.True(RallyCars.CometSled.Top > RallyCars.Snowplow.Top);
        Assert.True(RallyCars.Snowplow.Weight_ > RallyCars.Gingersnap.Weight_);
        Assert.True(RallyCars.WindUp.DriftCharge > RallyCars.Dasher.DriftCharge);
        Assert.Equal(RallyCars.Dasher, RallyCars.Get("unknown"));
    }

    // ================= determinism =================

    [Fact]
    public void Same_seed_gives_the_same_race_and_another_seed_a_different_one()
    {
        string Run(int seed, int ticks)
        {
            var r = new Race(12, seed);
            var sb = new System.Text.StringBuilder();
            r.Run(ticks, t => { if (t % 120 == 0) sb.Append(Snap(r.G)); });
            sb.Append(Snap(r.G)).Append(JsonSerializer.Serialize(r.G.PhoneView(r.Players[3].PlayerId, true), Json));
            return sb.ToString();
        }
        string a = Run(5, 40 * 60), b = Run(5, 40 * 60), c = Run(6, 40 * 60);
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
    }

    [Fact]
    public void Random_variants_depend_only_on_the_seed()
    {
        var variants = new HashSet<(bool, bool)>();
        for (int seed = 1; seed <= 24; seed++)
        {
            var a = new Race(2, seed, new RallyOptions { RandomVariant = true }).G;
            var b = new Race(2, seed, new RallyOptions { RandomVariant = true }).G;
            Assert.Equal((a.Mirrored, a.Night), (b.Mirrored, b.Night));
            variants.Add((a.Mirrored, a.Night));
        }
        Assert.Equal(4, variants.Count);
    }

    // ================= bots race =================

    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    [InlineData(36)]
    public void Bots_complete_the_laps_nobody_gets_stuck_and_positions_are_consistent(int n)
    {
        const int laps = 3;
        // a 60 s finish countdown: this checks that every bot completes the laps and nobody gets stuck, not how tightly a 36-kart field of
        // personalities finishes (with the default 30 s the tail of a big field may be ranked by progress, as in the game)
        var r = new Race(n, 100 + n, new RallyOptions { Laps = laps, FinishCountdownSeconds = 60f, LastKartSeconds = 60f, Items = false });     // the bots' own driving (RallyItemsTests races with items)
        var lastGain = new float[n]; var lastProgress = new float[n]; var maxStall = new int[n];
        var stallStart = new int[n];
        int worstStall = 0;
        var kinds = new Dictionary<string, int>();
        int lastEv = 0;
        r.Run(400 * 60, t =>
        {
            for (int i = 0; i < n; i++)
            {
                var k = r.G.GetKart(r.Players[i].PlayerId);
                if (k.Progress > lastProgress[i] + 0.02f || k.Finished) { stallStart[i] = t; lastProgress[i] = MathF.Max(lastProgress[i], k.Progress); }
                else worstStall = Math.Max(worstStall, t - stallStart[i]);
            }
            if (t % 90 == 0)
            {
                // the places form 1..n and follow progress (finishers first, by time)
                var f = (RallyFrame)r.G.Snapshot();
                Assert.Equal(Enumerable.Range(1, n), f.K.Select(k => k.Pl).OrderBy(x => x));
                var infos = r.Players.Select(p => r.G.GetKart(p.PlayerId)).ToArray();
                foreach (var a in infos) foreach (var b in infos)
                    if (a.Place < b.Place)
                    {
                        Assert.True(a.Finished || !b.Finished, $"t={t}: unfinished kart ahead of a finished one");
                        if (a.Finished && b.Finished) Assert.True(a.FinishSeconds <= b.FinishSeconds);
                        else if (!a.Finished && !b.Finished) Assert.True(a.Progress >= b.Progress - 0.001f);
                    }
            }
            foreach (var e in ((RallyFrame)r.G.Snapshot()).Ev) if (e.T > lastEv) kinds[e.K] = kinds.GetValueOrDefault(e.K) + 1;
            lastEv = t;
        });
        Assert.True(r.G.IsFinished, $"{n} karts did not finish in 400 s");
        var res = r.G.Results;
        MinigameSimTests.AssertValidPlacements(r.Players, res);
        var f2 = (RallyFrame)r.G.Snapshot();
        Assert.All(f2.K, k => Assert.True(k.Ft > 0, "every bot finished"));
        Assert.All(f2.K, k => Assert.Equal(laps, k.Lp));
        // results follow finishing time
        var byTime = f2.K.OrderBy(k => k.Ft).Select(k => k.Id).ToArray();
        Assert.Equal(byTime, res.OrderBy(x => x.Place).ThenBy(x => Array.IndexOf(byTime, x.PlayerId)).Select(x => x.PlayerId).ToArray());
        double firstFinish = f2.K.Min(k => k.Ft);
        _out.WriteLine($"{n} karts: first finish {firstFinish:F1} s (lap {firstFinish / laps:F1} s), race over at {r.Ticks / 60.0:F1} s, worst stall {worstStall / 60.0:F1} s, " +
                       string.Join(", ", kinds.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value}")));
        Assert.True(worstStall < 8 * 60, $"a kart made no progress for {worstStall / 60.0:F1} s");
        Assert.InRange(firstFinish / laps, 30.0, 60.0);   // plan: a lap takes 45 to 55 s
        if (n >= 12) { Assert.True(kinds.GetValueOrDefault("overtake") > 0); Assert.True(kinds.GetValueOrDefault("bump") > 0); }
    }

    [Fact]
    public void Each_car_laps_the_circuit_and_the_spread_is_printed()
    {
        var times = new Dictionary<string, double>();
        foreach (var car in RallyCars.All)
        {
            var cars = new Dictionary<int, string> { [MinigameSimTests.MakePlayers(1)[0].PlayerId] = car.Id };
            var r = new Race(1, 21, new RallyOptions { Laps = 2, Cars = cars });
            r.Run(300 * 60);
            Assert.True(r.G.IsFinished, car.Id);
            var f = (RallyFrame)r.G.Snapshot();
            times[car.Id] = f.K[0].Ft / 2.0;
            Assert.Equal(Array.FindIndex(RallyCars.All.ToArray(), c => c.Id == car.Id), f.K[0].Car);
            _out.WriteLine($"{car.Id}: lap {times[car.Id]:F1} s");
        }
        double best = times.Values.Min(), worst = times.Values.Max();
        _out.WriteLine($"spread {100 * (worst / best - 1):F1} %");
        Assert.InRange(worst / best, 1.0, 1.35);      // balance to ±1.5 % is step 9; this only catches a broken car
        Assert.All(times.Values, t => Assert.InRange(t, 30.0, 65.0));
    }

    [Fact]
    public void Better_bots_lap_faster_than_weaker_ones()
    {
        double Lap(BotSkill level, int seed)
        {
            var r = new Race(1, seed, new RallyOptions { Laps = 2, Santa = false, Items = false }) { Skill = level };   // no Santa, no items: their boosts and hits would blur the skill levels
            r.Run(500 * 60);
            Assert.True(r.G.IsFinished, level.ToString());
            return ((RallyFrame)r.G.Snapshot()).K[0].Ft / 2.0;
        }
        double easy = Lap(BotSkill.Easy, 3), normal = Lap(BotSkill.Normal, 3), hard = Lap(BotSkill.Hard, 3), expert = Lap(BotSkill.Expert, 3);
        _out.WriteLine($"lap times: easy {easy:F1}, normal {normal:F1}, hard {hard:F1}, expert {expert:F1}");
        Assert.True(easy > normal && normal > hard - 0.5 && hard >= expert - 0.5, "slower with lower skill");
        Assert.True(easy > expert * 1.08);
    }

    [Fact]
    public void Mixed_skill_field_finishes_and_the_expert_wins_most_often()
    {
        int expertWins = 0;
        for (int seed = 1; seed <= 4; seed++)
        {
            var g = new JingleRally { Options = new RallyOptions { Laps = 2 } };
            var players = MinigameSimTests.MakePlayers(8);
            g.Start(players, seed, false);
            var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(seed * 7 + p.PlayerId));
            var inputs = new Dictionary<int, PlayerInput>();
            for (int i = 0; i < 400 * 60 && !g.IsFinished; i++)
            {
                for (int j = 0; j < players.Count; j++)
                    inputs[players[j].PlayerId] = g.BotInput(players[j].PlayerId, rngs[players[j].PlayerId], j == 0 ? BotSkill.Expert : j < 4 ? BotSkill.Normal : BotSkill.Easy);
                g.Tick(inputs);
            }
            Assert.True(g.IsFinished);
            MinigameSimTests.AssertValidPlacements(players, g.Results);
            if (g.Results.First(r => r.PlayerId == players[0].PlayerId).Place <= 2) expertWins++;
        }
        Assert.True(expertWins >= 3, $"the expert was in the first two {expertWins} of 4 times");
    }

    // ================= driving =================

    [Fact]
    public void Kart_accelerates_to_its_top_speed_brakes_and_reverses()
    {
        foreach (var car in RallyCars.All)
        {
            var rig = new Rig(1, new RallyOptions { Cars = new Dictionary<int, string> { [100] = car.Id } });
            rig.Place(0, rig.M.StartS - 97f, 0, 0);
            rig.Drive(60 * 4, _ => (Buttons.A, 0f));
            float v4 = rig.K().Forward;
            rig.Drive(90, _ => (Buttons.A, 0f));
            float vTop = rig.K().Forward;
            _out.WriteLine($"{car.Id}: 4 s {v4:F1} m/s, top {vTop:F1} (Rally top {car.RallyTop})");
            Assert.InRange(vTop, car.RallyTop * 0.9f, car.RallyTop + 0.5f);
            Assert.True(v4 > vTop * 0.6f);
        }
        var r = new Rig();
        r.Place(0, r.M.StartS - 80f, 0, 20f);
        r.Drive(30, _ => (Buttons.B, 0f));
        Assert.True(r.K().Forward < 20f - 8f, "braking slows the kart");
        r.Drive(60 * 3, _ => (Buttons.B, 0f));
        Assert.True(r.K().Forward < -2f, "holding brake at a standstill reverses");
        r.Drive(60 * 4, _ => (Buttons.None, 0f));
        Assert.True(MathF.Abs(r.K().Forward) < 2f, "letting go rolls to a stop");
    }

    [Fact]
    public void Steering_turns_the_kart_and_a_faster_kart_turns_wider()
    {
        float Radius(float speed)
        {
            var rig = new Rig();
            rig.Place(0, rig.M.StartS - 80f, 0, speed);
            rig.Drive(40, _ => (Buttons.A, 0.6f));
            float h0 = rig.K().Heading;
            rig.Drive(20, _ => (Buttons.A, 0.6f));
            float dh = RallyTrackModel.Wrap(rig.K().Heading - h0);
            return rig.K().Speed * (20f / 60f) / MathF.Abs(dh);
        }
        float slow = Radius(10f), fast = Radius(24f);
        _out.WriteLine($"turning radius at 0.6 lock: {slow:F1} m at 10 m/s, {fast:F1} m at 24 m/s");
        Assert.True(fast > slow * 1.5f);
        // tilt and stick are the same control; the stick wins when both are set
        var a = new Rig(); var b = new Rig();
        a.Place(0, a.M.StartS - 80f, 0, 15f); b.Place(0, b.M.StartS - 80f, 0, 15f);
        for (int t = 0; t < 30; t++)
        {
            a.In[a.Id()] = new PlayerInput(0.5f, 0, Buttons.A, 0, 0, 0, t + 1);
            b.In[b.Id()] = new PlayerInput(0, 0, Buttons.A, 0.5f, 0, 0, t + 1);
            a.Step(); b.Step();
        }
        Assert.Equal(a.K().Heading, b.K().Heading, 3);
        Assert.True(a.K().Heading > 0.1f, "positive steer turns right (clockwise from above)");
    }

    [Fact]
    public void Slippery_surfaces_grip_less_and_snow_is_slower()
    {
        float SlideAt(float s, float d)
        {
            var rig = new Rig();
            rig.Place(0, s, d, 20f);
            rig.Drive(20, _ => (Buttons.A, 0f));
            rig.Drive(25, _ => (Buttons.A, 1f));
            return MathF.Abs(rig.K().Lateral);      // sideways velocity after a full-lock turn-in
        }
        var m = new Rig().M;
        float road = SlideAt(m.StartS - 70f, 0);
        float ice = SlideAt(m.SAtU(34f), 0);     // the Frozen Lake is straight for a few metres at its start
        _out.WriteLine($"sideways speed after turn-in: road {road:F2}, ice {ice:F2}");
        Assert.True(ice > road + 1f, "the kart slides on ice");
        // deep snow: top speed on the shoulder is clearly lower than on the road
        float ShoulderTop(string car)
        {
            var rig = new Rig(1, new RallyOptions { Cars = new Dictionary<int, string> { [100] = car } });
            var p = rig.M.PositionAt(rig.M.SAtU(34.5f), 0);
            var hs = rig.M.Project(p.X, p.Z).Half;
            rig.Place(0, rig.M.SAtU(34.5f), -(hs + 3f), 22f);
            Assert.True(rig.M.IsOffTrack(rig.M.Project(rig.K().X, rig.K().Z)));
            rig.Drive(30, _ => (Buttons.A, 0f));
            return rig.K().Speed;
        }
        float dasher = ShoulderTop("dasher"), plow = ShoulderTop("snowplow");
        _out.WriteLine($"on the shoulder after 0.5 s: dasher {dasher:F1}, snowplow {plow:F1}");
        Assert.True(dasher < 18f, "deep snow drags the kart down quickly");
        Assert.True(plow > dasher + 1f, "the off-road stat keeps more speed");
    }

    [Fact]
    public void Drift_charges_in_tiers_and_releasing_gives_a_boost()
    {
        var rig = new Rig(1, new RallyOptions { Cars = new Dictionary<int, string> { [100] = "windup" } });
        rig.Place(0, rig.M.StartS - 92f, -8f, 19f);
        rig.Drive(10, _ => (Buttons.A, 0f));
        float vBefore = rig.K().Speed;
        int maxTier = 0; bool drifted = false;
        var ev = new List<FrameEvent>();
        ev.AddRange(rig.Drive(100, t => (Buttons.A | Buttons.B, t == 0 ? 0.4f : -1f)));
        maxTier = Math.Max(maxTier, rig.K().DriftTier); drifted = rig.K().Drifting;
        Assert.True(drifted, "A + B while steering starts a drift");
        Assert.True(rig.K().DriftTier >= 2, $"tier {rig.K().DriftTier} after 2 s with Wind-Up");
        Assert.True(MathF.Abs(rig.K().Lateral) > 2f, "the kart slides sideways in a drift");
        var f = (RallyFrame)rig.G.Snapshot();
        Assert.True(f.K[0].Dt >= 2 && f.K[0].S == 1, "snapshot shows the drift tier");
        // release the left thumb: boost by tier
        ev.AddRange(rig.Drive(60, _ => (Buttons.A, 0f)));
        var boost = ev.FirstOrDefault(e => e.K == "boost");
        Assert.Equal("boost", boost.K);
        Assert.True(boost.V >= 2f);
        Assert.False(rig.K().Drifting);
        _out.WriteLine($"before {vBefore:F1}, after the drift boost {rig.K().Speed:F1} (top {RallyCars.WindUp.Top})");
        Assert.True(rig.K().Speed > RallyCars.WindUp.Top + 0.5f || rig.K().Boosting, "boost lifts the kart over its normal top speed");
        // the boost has a haptic
        var rig2 = new Rig(1, new RallyOptions { Cars = new Dictionary<int, string> { [100] = "windup" } });
        rig2.Place(0, rig2.M.StartS - 92f, -8f, 19f);
        bool haptic = false;
        rig2.Drive(100, t => (Buttons.A | Buttons.B, t == 0 ? 0.4f : -1f));
        rig2.Set(0, Buttons.A, 0f);
        for (int t = 0; t < 3; t++) { rig2.Step(); haptic |= rig2.G.PhoneFeedback(rig2.Id()).Haptic == Haptics.Boost; }
        Assert.True(haptic, "boost haptic on release");
    }

    [Fact]
    public void Longer_drifts_give_bigger_boosts_and_a_slow_drift_gives_none()
    {
        FrameEvent Release(int driftTicks, string car)
        {
            var rig = new Rig(1, new RallyOptions { Cars = new Dictionary<int, string> { [100] = car } });
            rig.Place(0, rig.M.StartS - 94f, -8f, 18f);
            var ev = rig.Drive(driftTicks, t => (Buttons.A | Buttons.B, t == 0 ? 0.4f : -1f));
            ev.AddRange(rig.Drive(10, _ => (Buttons.A, 0f)));
            return ev.FirstOrDefault(e => e.K == "boost");
        }
        var none = Release(15, "windup");
        Assert.Null(none.K);
        var t1 = Release(40, "windup"); var t3 = Release(100, "windup");
        Assert.True(t3.V > t1.V, $"tier {t3.V} > {t1.V}");
        // Wind-Up charges faster than Snowplow
        var fast = Release(70, "windup"); var slow = Release(80, "snowplow");
        Assert.True(fast.V > (slow.V ?? 0f), $"Wind-Up tier {fast.V} vs Snowplow {slow.V}");
    }
    private static readonly RallyOptions WalledTrack = new() { Track = ToylandCircuit.Create(walled: true) };


    [Fact]
    public void Walls_scrape_scrub_speed_and_keep_the_kart_on_the_road()
    {
        var rig = new Rig(1, WalledTrack);
        var m = rig.M;
        rig.Place(0, m.StartS - 80f, 0, 22f, 0.5f);   // heading 29 degrees off, towards the right wall
        float half = m.PositionAt(m.StartS - 80f, 0).Half;
        var ev = rig.Drive(60 * 3, _ => (Buttons.A, 0f));
        var k = rig.K();
        _out.WriteLine($"after the wall: d={k.D:F2} (half {half:F1}) speed {k.Speed:F1}");
        Assert.True(MathF.Abs(k.D) <= half - JingleRally.KartRadius + 0.3f, "never through the wall");
        Assert.Contains(ev, e => e.K == "crash" && e.V > 5f);
        // a head-on hit costs far more speed than a glancing one
        float Speed(float angle)
        {
            var r = new Rig(1, WalledTrack);
            r.Place(0, m.StartS - 80f, 0, 22f, angle);
            r.Drive(60, _ => (Buttons.A, 0f));
            return r.K().Speed;
        }
        Assert.True(Speed(0.2f) > Speed(0.7f) + 1f, "glancing hits keep more speed");
        // the phone gets a hit haptic
        var r2 = new Rig(1, WalledTrack);
        r2.Place(0, m.StartS - 80f, 0, 22f, 0.6f);
        bool hit = false;
        for (int t = 0; t < 90; t++) { r2.Set(0, Buttons.A, 0); r2.Step(); hit |= r2.G.PhoneFeedback(r2.Id()).Haptic is Haptics.Hit or Haptics.Bump; }
        Assert.True(hit);
    }

    [Fact]
    public void Open_edges_let_the_kart_fly_off_and_an_elf_carries_it_back()
    {
        var rig = new Rig();
        var m = rig.M;
        float s = m.SAtU(72.0f);                      // Avalanche Pass: no barrier on the outside
        rig.Place(0, s, 3f, 20f, 0.7f);              // aimed at the open edge
        var ev = rig.Drive(60 * 2, _ => (Buttons.A, 0f));
        Assert.Contains(ev, e => e.K == "fell");
        Assert.Contains(rig.G.GetKart(rig.Id()).State, new[] { "falling", "carried" });
        Assert.Equal("fell", rig.G.PhoneFeedback(rig.Id()).State is "fell" or "respawn" ? "fell" : "other");
        ev.AddRange(rig.Drive(60 * 4, _ => (Buttons.None, 0f)));
        Assert.Contains(ev, e => e.K == "respawn");
        var k = rig.K();
        Assert.Equal("drive", k.State);
        Assert.True(MathF.Abs(k.D) < 6f && k.Grounded);
        // the whole trip costs about 2.5 s: fell at t0, back on the track after FallTicks + CarryTicks
        var fell = ev.First(e => e.K == "fell"); var back = ev.First(e => e.K == "respawn");
        Assert.InRange(back.T - fell.T, JingleRally.FallTicks + JingleRally.CarryTicks - 3, JingleRally.FallTicks + JingleRally.CarryTicks + 3);
        Assert.InRange((JingleRally.FallTicks + JingleRally.CarryTicks) / 60.0, 2.3, 2.7);
        // the respawn point is behind the place of the fall, never ahead of it
        Assert.True(m.RelToStart(k.S) <= m.RelToStart(s) + 1f || m.RelToStart(k.S) > m.Length - 50f);
    }

    [Fact]
    public void Jumps_need_speed_and_a_slow_kart_falls_short_of_the_ravine()
    {
        List<FrameEvent> Jump(float speed, string car = "dasher")
        {
            var rig = new Rig(1, new RallyOptions { Cars = new Dictionary<int, string> { [100] = car } });
            var m = rig.M;
            rig.Place(0, m.SAtU(m.Data.Ramps[0].U0 - 2.0f), 0, speed);
            return rig.Drive(60 * 5, _ => (speed > 20f ? Buttons.A : Buttons.None, 0f));
        }
        var fast = Jump(26f);
        Assert.Contains(fast, e => e.K == "jump" && e.V > 0.5f);
        Assert.DoesNotContain(fast, e => e.K == "fell");
        var slow = Jump(15f);
        Assert.Contains(slow, e => e.K == "fell");
        // the jump shows in the snapshot as airborne and in the phone feedback as "air"
        var rig = new Rig();
        var mm = rig.M;
        rig.Place(0, mm.SAtU(mm.Data.Ramps[0].U0 - 1.0f), 0, 26f);
        bool air = false, fbAir = false;
        for (int t = 0; t < 90; t++)
        {
            rig.Set(0, Buttons.A); rig.Step();
            air |= ((RallyFrame)rig.G.Snapshot()).K[0].S == 2;
            fbAir |= rig.G.PhoneFeedback(rig.Id()).State == "air";
        }
        Assert.True(air, "snapshot says airborne"); Assert.True(fbAir, "feedback says air");
        // Big Stocking flies further than the Dasher
        float Dist(string car)
        {
            var r = new Rig(1, new RallyOptions { Cars = new Dictionary<int, string> { [100] = car } });
            r.Place(0, r.M.SAtU(r.M.Data.Ramps[0].U0 - 1.0f), 0, 26f);
            float start = 0, end = 0; bool wasAir = false;
            for (int t = 0; t < 300; t++)
            {
                r.Set(0, Buttons.A); r.Step();
                var k = r.K();
                if (!k.Grounded && !wasAir) { start = k.S; wasAir = true; }
                if (wasAir && k.Grounded) { end = k.S; break; }
            }
            return end - start;
        }
        float db = Dist("bigstocking"), dd = Dist("dasher");
        _out.WriteLine($"jump distance: big stocking {db:F1} m, dasher {dd:F1} m");
        Assert.True(db > dd, $"{db} vs {dd}");
    }

    [Fact]
    public void Heavy_karts_win_bumps_and_ghosts_pass_through()
    {
        (RallyKartInfo Light, RallyKartInfo Heavy, List<FrameEvent> Ev) Crash(string a, string b, bool ghost)
        {
            var rig = new Rig(2, new RallyOptions { Cars = new Dictionary<int, string> { [100] = a, [103] = b } });
            var m = rig.M;
            rig.Place(0, m.StartS - 60f, 0, 20f);          // fast kart behind
            rig.Place(1, m.StartS - 52f, 0, 10f);          // slow kart ahead, same lane: a rear-end hit
            if (ghost) { rig.G.DebugGhost(rig.Id(0), 600); }
            var ev = new List<FrameEvent>(); var seen = new HashSet<(int, string, int)>();
            for (int t = 0; t < 50; t++) { rig.Set(0, Buttons.None); rig.Set(1, Buttons.None); rig.Step(); foreach (var e in rig.Events()) if (seen.Add((e.T, e.K, e.P))) ev.Add(e); }
            return (rig.K(0), rig.K(1), ev);
        }
        var (rearLight, aheadHeavy, ev1) = Crash("gingersnap", "snowplow", false);
        _out.WriteLine($"light rear-ends heavy: light {rearLight.Forward:F1}, heavy {aheadHeavy.Forward:F1}");
        Assert.Contains(ev1, e => e.K == "bump");
        Assert.True(aheadHeavy.Forward < 14f, "the heavy kart is barely pushed");
        Assert.True(rearLight.Forward < aheadHeavy.Forward + 3f, "the light kart stops behind");
        var (rearHeavy, aheadLight, ev2) = Crash("snowplow", "gingersnap", false);
        _out.WriteLine($"heavy rear-ends light: heavy {rearHeavy.Forward:F1}, light {aheadLight.Forward:F1}");
        Assert.True(aheadLight.Forward > aheadHeavy.Forward + 2f, "the light kart is shoved forward harder than the heavy one");
        Assert.True(rearHeavy.Forward > rearLight.Forward + 3f, "the heavy kart barely slows");
        // the bump call is about the lighter kart
        Assert.Contains(ev1, e => e.K == "bump" && e.P == 100);
        Assert.Contains(ev2, e => e.K == "bump" && e.P == 103);
        // a ghost passes through
        var (gh, ahead, ev3) = Crash("dasher", "dasher", true);
        Assert.DoesNotContain(ev3, e => e.K == "bump");
        Assert.True(gh.Forward > ahead.Forward + 3f, "the ghost drives through");
    }

    [Fact]
    public void First_five_seconds_are_ghost_time_then_karts_collide()
    {
        var r = new Race(6, 2, new RallyOptions { Laps = 2 });
        var f0 = (RallyFrame)r.G.Snapshot();
        Assert.All(f0.K, k => Assert.Equal(1, k.Gh));
        r.Run(4 * 60);
        Assert.All(((RallyFrame)r.G.Snapshot()).K, k => Assert.Equal(1, k.Gh));
        r.Run(2 * 60);
        Assert.All(((RallyFrame)r.G.Snapshot()).K.Where(k => k.S == 0), k => Assert.Equal(0, k.Gh));
        // practice has no ghost phase
        var p = new Race(6, 2, null, practice: true);
        Assert.All(((RallyFrame)p.G.Snapshot()).K, k => Assert.Equal(0, k.Gh));
    }

    // ================= race rules =================

    [Fact]
    public void Laps_count_only_with_all_checkpoints_and_the_lap_events_fire()
    {
        var r = new Race(1, 9, new RallyOptions { Laps = 3 });
        var lapEvents = new List<(int Tick, float Lap)>();
        var seen = new HashSet<(int, string)>();
        r.Run(300 * 60, t => { foreach (var e in ((RallyFrame)r.G.Snapshot()).Ev) if ((e.K is "lap" or "lastLap" or "finish") && seen.Add((e.T, e.K))) lapEvents.Add((e.T, e.K == "lap" ? e.V ?? 0 : -1)); });
        Assert.True(r.G.IsFinished);
        Assert.Equal([1f, 2f, 3f], lapEvents.Where(x => x.Lap > 0).Select(x => x.Lap).ToArray());
        Assert.Equal(2, lapEvents.Count(x => x.Lap < 0));    // lastLap and finish
        var times = lapEvents.Where(x => x.Lap > 0).Select(x => x.Tick / 60.0).ToArray();
        _out.WriteLine("lap times: " + string.Join(", ", times.Select(x => x.ToString("F1"))));
        Assert.True(times[1] - times[0] > 25 && times[2] - times[1] > 25);
    }

    [Fact]
    public void A_one_lap_race_finishes_on_its_first_lap_without_a_final_lap_call()
    {
        var r = new Race(1, 9, new RallyOptions { Laps = 1 });
        Assert.Equal(1, r.G.Laps);
        var kinds = new HashSet<string>();
        r.Run(300 * 60, t => { foreach (var e in ((RallyFrame)r.G.Snapshot()).Ev) kinds.Add(e.K); });
        Assert.True(r.G.IsFinished);
        Assert.Contains("finish", kinds);
        Assert.DoesNotContain("lastLap", kinds);    // the race starts on its last lap: no "final lap!" mid-race
        Assert.Equal(1, ((RallyFrame)r.G.Snapshot()).Laps);
    }

    [Fact]
    public void Crossing_the_line_from_the_grid_is_not_a_lap_but_the_next_crossing_is()
    {
        var r = new Rig(1, new RallyOptions { Laps = 3 }, practice: false);
        var m = r.M;
        // starting from the grid, driving over the line is the start, not a lap
        r.G.DebugPlace(r.Id(), -5f, 0, 10f);
        r.Drive(60 * 2, _ => (Buttons.A, 0f));
        Assert.True(r.K().Progress > 0);
        Assert.Equal(0, r.K().LapsDone);
        Assert.DoesNotContain(r.Events(), e => e.K == "lap");
        // with the checkpoints behind it, the same crossing is a lap
        var r2 = new Rig(1, new RallyOptions { Laps = 3 }, practice: false);
        r2.G.DebugPlace(r2.Id(), r2.M.Length - 15f, 0, 20f);
        var ev = r2.Drive(60 * 2, _ => (Buttons.A, 0f));
        Assert.Equal(1, r2.K().LapsDone);
        Assert.Contains(ev, e => e.K == "lap" && e.V == 1f);
    }

    [Fact]
    public void Finish_starts_a_countdown_then_the_rest_are_ranked_by_distance()
    {
        var r = new Race(5, 12, new RallyOptions { Laps = 2, FinishCountdownSeconds = 8f });
        r.Idle.Add(r.Players[4].PlayerId);           // someone who never drives
        int firstFinishTick = -1;
        float lastFc = -2;
        r.Run(400 * 60, t =>
        {
            var f = (RallyFrame)r.G.Snapshot();
            if (firstFinishTick < 0 && f.K.Any(k => k.Ft > 0)) { firstFinishTick = t; Assert.True(f.Fc > 7f && f.Fc <= 8f, $"countdown {f.Fc}"); }
            if (firstFinishTick < 0) Assert.Equal(-1f, f.Fc);
            lastFc = f.Fc;
        });
        Assert.True(r.G.IsFinished);
        Assert.InRange((r.Ticks - firstFinishTick) / 60.0, 0.0, 8.2 + JingleRally.DefaultCelebrateSeconds);       // the countdown, then the victory lap
        MinigameSimTests.AssertValidPlacements(r.Players, r.G.Results);
        Assert.Equal(5, r.G.Results.First(p => p.PlayerId == r.Players[4].PlayerId).Place);
        // before the end the finisher was already stopped and a ghost
        var fin = ((RallyFrame)r.G.Snapshot()).K.Where(k => k.Ft > 0).ToArray();
        Assert.NotEmpty(fin);
        Assert.All(fin, k => Assert.Equal(1, k.Gh));
        // ticking after the end changes nothing
        string before = JsonSerializer.Serialize(r.G.Results, Json);
        r.Step();
        Assert.Equal(before, JsonSerializer.Serialize(r.G.Results, Json));
    }

    [Fact]
    public void The_winner_cruises_on_through_a_victory_lap_before_the_results()
    {
        var r = new Race(4, 7, new RallyOptions { Laps = 1, FinishCountdownSeconds = 3f });
        int winTick = -1, firstId = -1;
        RallyFrame? atWin = null;
        r.Run(400 * 60, t =>
        {
            var f = (RallyFrame)r.G.Snapshot();
            if (firstId < 0 && f.W >= 0) firstId = f.W;
            if (winTick < 0 && f.Ev.Any(e => e.K == "win")) { winTick = t; atWin = f; }
        });
        Assert.True(r.G.IsFinished);
        Assert.True(winTick > 0, "a win event starts the victory lap");
        Assert.Equal(firstId, atWin!.Ev.First(e => e.K == "win").P);
        Assert.InRange((r.Ticks - winTick) / 60.0, JingleRally.DefaultCelebrateSeconds - 0.05, JingleRally.DefaultCelebrateSeconds + 0.05);
        Assert.Equal(firstId, r.G.Results.Single(p => p.Place == 1).PlayerId);
        Assert.True(atWin.Cel > 5.9f);
        Assert.All(atWin.K, k => Assert.Equal(5, k.S));       // everyone is on autopilot, the race is over
        // the winner never stopped: it kept a cruising pace through the whole lap of honour
        var final = (RallyFrame)r.G.Snapshot();
        var w = final.K.Single(k => k.Id == firstId);
        Assert.InRange(w.Sp, 8f, 16f);
        Assert.Equal(0f, final.Cel);
    }

    [Fact]
    public void During_the_victory_lap_every_phone_sees_the_winner_and_the_results_do_not_change()
    {
        var r = new Race(14, 3, new RallyOptions { Laps = 1, FinishCountdownSeconds = 2f });
        r.Run(400 * 60, _ => { if (r.G.Celebrating) throw new OperationCanceledException(); }, catchCancel: true);
        Assert.True(r.G.Celebrating);
        int w = r.G.WinnerId;
        for (int t = 0; t < 120; t++) r.Step();
        foreach (var p in r.Players)
        {
            var v = (RallyView)r.G.PhoneView(p.PlayerId, false)!;
            Assert.Equal(w, v.W);
            Assert.True(v.Cel is > 0f);
            if (p.PlayerId != w) Assert.Contains(v.Near, n => n.Id == w);
        }
        Assert.Equal("won", r.G.PhoneFeedback(w).State);
        r.Run(400 * 60);
        Assert.Equal(w, r.G.Results.Single(p => p.Place == 1).PlayerId);
    }

    [Fact]
    public void The_race_ends_at_once_when_everyone_has_finished()
    {
        var r = new Race(4, 3, new RallyOptions { Laps = 2, FinishCountdownSeconds = 600f, LastKartSeconds = 600f });
        r.Run(400 * 60);
        Assert.True(r.G.IsFinished);
        Assert.True(r.Ticks < 200 * 60, "no waiting for the countdown once all are over the line");
    }

    [Fact]
    public void When_all_but_one_kart_have_finished_the_last_one_gets_ten_seconds_and_is_placed_last()
    {
        // the user: "when all but one player reach the finish line, the game shall end in 10 seconds"
        var r = new Race(3, 5, new RallyOptions { Laps = 1, FinishCountdownSeconds = 600f, CelebrateSeconds = 0f });
        int idle = r.Players[2].PlayerId;
        r.Idle.Add(idle);                              // never drives: the one keeping everyone waiting
        int secondTick = -1, cutTick = -1; float fcAtCut = -1f;
        r.Run(400 * 60, t =>
        {
            var f = (RallyFrame)r.G.Snapshot();
            if (secondTick < 0 && f.K.Count(k => k.Ft > 0) == 2) secondTick = t;
            if (cutTick < 0 && f.Ev.Any(e => e.K == "lastKart")) { cutTick = t; fcAtCut = f.Fc; Assert.Equal(idle, f.Ev.First(e => e.K == "lastKart").P); }
        });
        Assert.True(r.G.IsFinished);
        Assert.True(secondTick > 0 && cutTick > 0, "the second kart finished and the last kart's countdown began");
        Assert.InRange(cutTick - secondTick, 0, 1);
        Assert.InRange(fcAtCut, 9.9f, 10f);            // the TV's finish countdown shows the 10 s
        Assert.InRange((r.Ticks - secondTick) / 60.0, 9.9, 10.1);
        Assert.Equal(3, r.G.Results.Single(p => p.PlayerId == idle).Place);
        MinigameSimTests.AssertValidPlacements(r.Players, r.G.Results);
    }

    [Fact]
    public void The_last_kart_rule_never_lengthens_a_shorter_countdown_and_a_lone_racer_gets_no_early_end()
    {
        // a 4 s countdown from the first finisher stays 4 s even when only one kart is left
        var r = new Race(2, 5, new RallyOptions { Laps = 1, FinishCountdownSeconds = 4f, CelebrateSeconds = 0f });
        r.Idle.Add(r.Players[1].PlayerId);
        int first = -1;
        r.Run(400 * 60, t => { if (first < 0 && ((RallyFrame)r.G.Snapshot()).K.Any(k => k.Ft > 0)) first = t; });
        Assert.True(r.G.IsFinished);
        Assert.InRange((r.Ticks - first) / 60.0, 3.9, 4.1);
        // one racer alone: nothing to wait for, no last-kart countdown
        var solo = new Race(1, 5, new RallyOptions { Laps = 1, FinishCountdownSeconds = 600f, CelebrateSeconds = 0f });
        solo.Idle.Add(solo.Players[0].PlayerId);
        bool cut = false;
        solo.Run(30 * 60, _ => cut |= ((RallyFrame)solo.G.Snapshot()).Ev.Any(e => e.K == "lastKart"));
        Assert.False(cut);
        Assert.False(solo.G.IsFinished);
    }

    [Fact]
    public void Results_rank_finishers_by_time_then_distance_and_equal_keys_tie()
    {
        // finish time in ms beats distance; quitters are last; ties share a place
        long a = JingleRally.ResultKey(false, 100_000, 3000f), b = JingleRally.ResultKey(false, 100_001, 3000f);
        long c = JingleRally.ResultKey(false, -1, 2999f), d = JingleRally.ResultKey(false, -1, 1500f), e = JingleRally.ResultKey(true, -1, 3500f);
        Assert.True(a > b && b > c && c > d && d > e);
        long f = JingleRally.ResultKey(false, -1, 1500.004f);
        Assert.Equal(d, f);                                             // distance counts in centimetres
        var players = MinigameSimTests.MakePlayers(5);
        var places = Ranking.FromKeys(players, [a, a, b, c, e]);
        Assert.Equal([1, 1, 3, 4, 5], places.Select(p => p.Place).ToArray());
        MinigameSimTests.AssertValidPlacements(players, places);
        // and the sim uses it: two identical karts side by side finish within the same millisecond more often than not
        // (here simply: the finish time is a multiple of 1 ms and reported with 3 decimals)
        var r = new Race(2, 5, new RallyOptions { Laps = 2 });
        r.Run(300 * 60);
        Assert.All(((RallyFrame)r.G.Snapshot()).K, k => Assert.Equal(MathF.Round(k.Ft * 1000f), k.Ft * 1000f, 1));
    }

    [Fact]
    public void A_quitter_becomes_a_ghost_that_stops_and_ranks_last()
    {
        var r = new Race(4, 4, new RallyOptions { Laps = 2 });
        r.Run(10 * 60);
        int quit = r.Players[1].PlayerId;
        r.G.Eliminate(quit);
        Assert.Contains(((RallyFrame)r.G.Snapshot()).Ev, e => e.K == "quit" && e.P == quit);
        r.Run(5 * 60);
        var k = r.G.GetKart(quit);
        Assert.Equal("gone", k.State);
        Assert.True(k.Speed < 6f, "the abandoned kart stops");
        Assert.True(k.Ghost);
        Assert.Equal("out", r.G.PhoneFeedback(quit).State);
        r.Run(400 * 60);
        Assert.True(r.G.IsFinished);
        Assert.Equal(4, r.G.Results.First(p => p.PlayerId == quit).Place);
        MinigameSimTests.AssertValidPlacements(r.Players, r.G.Results);
        // everyone quitting ends the race
        var all = new Race(3, 4);
        foreach (var p in all.Players) all.G.Eliminate(p.PlayerId);
        Assert.True(all.G.IsFinished);
    }

    [Fact]
    public void Practice_never_finishes_laps_keep_counting_and_fallen_karts_come_back()
    {
        var r = new Race(6, 11, null, practice: true);
        r.Idle.Add(r.Players[5].PlayerId);
        var kinds = new HashSet<string>();
        r.Run(200 * 60, t => { if (t % 10 == 0) foreach (var e in ((RallyFrame)r.G.Snapshot()).Ev) kinds.Add(e.K); });
        Assert.False(r.G.IsFinished);
        Assert.Empty(r.G.Results);
        Assert.Contains("lap", kinds);
        Assert.DoesNotContain("finish", kinds);
        Assert.DoesNotContain("lastCall", kinds);
        Assert.DoesNotContain("overtake", kinds);    // nothing is scored, so nothing is called
        Assert.True(r.G.GetKart(r.Players[0].PlayerId).LapsDone >= 3);
        Assert.Equal(-1f, ((RallyFrame)r.G.Snapshot()).Fc);
        // a kart that falls comes back by itself
        var rig = new Rig(1, practice: true);
        rig.Place(0, rig.M.SAtU(72f), 3f, 20f, 0.8f);
        var ev = rig.Drive(60 * 7, t => (t < 100 ? Buttons.A : Buttons.None, 0f));
        Assert.Contains(ev, e => e.K == "fell");
        Assert.Contains(ev, e => e.K == "respawn");
        Assert.Equal("drive", rig.K().State);
        // idle humans in practice are left alone (no elf rescue for people who are just watching)
        Assert.Equal("drive", r.G.GetKart(r.Players[5].PlayerId).State);
    }

    [Fact]
    public void Grid_order_can_be_set_and_pole_sits_in_front()
    {
        var players = MinigameSimTests.MakePlayers(6);
        var order = players.Select(p => p.PlayerId).Reverse().ToList();
        var g = new JingleRally { Options = new RallyOptions { GridOrder = order } };
        g.Start(players, 1, false);
        var progress = players.ToDictionary(p => p.PlayerId, p => g.GetKart(p.PlayerId).Progress);
        for (int i = 3; i < order.Count; i++) Assert.True(progress[order[i - 3]] > progress[order[i]], $"slot {i}");
        Assert.All(progress.Values, v => Assert.True(v < 0));
        Assert.True(progress[order[0]] > progress[order[^1]]);
        // without an order the grid is a seeded shuffle
        var g2 = new JingleRally(); g2.Start(players, 1, false);
        var g3 = new JingleRally(); g3.Start(players, 1, false);
        Assert.Equal(players.Select(p => g2.GetKart(p.PlayerId).Place), players.Select(p => g3.GetKart(p.PlayerId).Place));
    }

    // ================= what the phone and the TV receive =================

    [Fact]
    public void Snapshot_phone_view_and_feedback_have_the_agreed_shape()
    {
        var r = new Race(14, 8, new RallyOptions { Laps = 2, Items = false });     // the bare race (RallyItemsTests checks the size with items)
        r.Run(20 * 60);
        var doc = JsonSerializer.SerializeToElement(r.G.Snapshot(), Json);
        Assert.Equal(14, doc.GetProperty("k").GetArrayLength());
        Assert.Equal("toyland", doc.GetProperty("trk").GetString());
        foreach (string prop in new[] { "t", "tm", "laps", "night", "mir", "fc", "ev" }) Assert.True(doc.TryGetProperty(prop, out _), prop);
        var k0 = doc.GetProperty("k")[0];
        foreach (string prop in new[] { "id", "x", "y", "z", "h", "pt", "sp", "sl", "s", "dt", "bo", "lp", "pl", "ft", "car", "gh" }) Assert.True(k0.TryGetProperty(prop, out _), prop);
        Assert.InRange(doc.GetRawText().Length, 100, 4096 * 4);
        _out.WriteLine($"TV frame, 14 karts: {doc.GetRawText().Length} bytes");

        int me = r.Players[2].PlayerId;
        var full = JsonSerializer.SerializeToElement(r.G.PhoneView(me, true), Json);
        Assert.Equal("toyland", full.GetProperty("trk").GetString());
        Assert.Equal(12, full.GetProperty("near").GetArrayLength());
        Assert.Equal(1, full.GetProperty("far").GetArrayLength());           // 14 karts: me + 12 near + 1 far
        foreach (string prop in new[] { "x", "y", "z", "h", "vx", "vy", "vz", "om", "gr", "dr", "bo", "sf", "s", "lp", "pl", "d", "hf", "car" })
            Assert.True(full.GetProperty("me").TryGetProperty(prop, out _), prop);
        var lean = JsonSerializer.SerializeToElement(r.G.PhoneView(me, false), Json);
        Assert.True(!lean.TryGetProperty("trk", out var trkv) || trkv.ValueKind == JsonValueKind.Null);
        _out.WriteLine($"phone view: {lean.GetRawText().Length} bytes (full {full.GetRawText().Length})");
        Assert.InRange(PartyElephant.Core.CoreJson.Serialize(r.G.PhoneView(me, false)).Length, 100, 2400);   // as sent, nulls omitted (12 near rivals carry their body pitch and roll since the kart bodies; talents add tal/tc and fx flags)
        // the near list is the nearest karts, the far list is the rest, nobody twice, never myself
        var ids = full.GetProperty("near").EnumerateArray().Select(n => n.GetProperty("id").GetInt32())
            .Concat(full.GetProperty("far").EnumerateArray().Select(n => n.GetProperty("id").GetInt32())).ToList();
        Assert.Equal(13, ids.Distinct().Count());
        Assert.DoesNotContain(me, ids);
        Assert.Null(r.G.PhoneView(-5, true));

        var fb = r.G.PhoneFeedback(me);
        Assert.Contains(fb.State, new[] { "drive", "drift", "air" });
        Assert.InRange(fb.Progress ?? -1, 0f, 1f);
        Assert.NotNull(fb.Hint);
        Assert.NotNull(fb.Detail);
        Assert.Equal(6, fb.Detail!.Count);
        Assert.True(fb.Level >= 0);
        Assert.Equal("spectate", r.G.PhoneFeedback(-5).State);
    }

    [Fact]
    public void Event_feed_kinds_appear_with_the_values_the_director_needs()
    {
        var kinds = new Dictionary<string, List<FrameEvent>>();
        void Collect(RallyFrame f, HashSet<(int, string, int)> seen)
        {
            foreach (var e in f.Ev) if (seen.Add((e.T, e.K, e.P))) { if (!kinds.TryGetValue(e.K, out var l)) kinds[e.K] = l = []; l.Add(e); }
        }
        var rr = new Race(24, 15, new RallyOptions { Laps = 3, FinishCountdownSeconds = 90f, LastKartSeconds = 90f });     // every kart finishes (items spread the field)
        var seen = new HashSet<(int, string, int)>();
        rr.Run(400 * 60, _ => Collect((RallyFrame)rr.G.Snapshot(), seen));
        // fell and respawn come from a hand-driven kart
        var rig = new Rig(1, practice: false);
        rig.Place(0, rig.M.SAtU(72f), 3f, 20f, 0.8f);
        foreach (var e in rig.Drive(60 * 6, _ => (Buttons.A, 0f))) { if (!kinds.TryGetValue(e.K, out var l)) kinds[e.K] = l = []; l.Add(e); }
        _out.WriteLine(string.Join(", ", kinds.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value.Count}")));
        foreach (var k in new[] { "lap", "lastLap", "finish", "lastCall", "overtake", "bump", "boost", "jump", "fell", "respawn", "end" })
            Assert.True(kinds.ContainsKey(k), $"event '{k}' appears");
        Assert.All(kinds["overtake"], e => Assert.InRange(e.V!.Value, 1f, 24f));        // V = the new place
        Assert.All(kinds["finish"], e => Assert.InRange(e.V!.Value, 1f, 24f));          // V = the place
        Assert.Equal(Enumerable.Range(1, 24).Select(x => (float)x), kinds["finish"].Select(e => e.V!.Value).OrderBy(x => x));
        Assert.All(kinds["lap"], e => Assert.InRange(e.V!.Value, 1f, 3f));
        Assert.All(kinds["boost"], e => Assert.InRange(e.V!.Value, 0f, 3f));
        Assert.All(kinds["bump"], e => Assert.True(e.V > 3.5f));                        // V = closing speed, small touches are not called
        Assert.All(kinds.Values.SelectMany(x => x).Where(e => e.K is not ("end" or "lastCall" or "santaStart" or "giftDrop" or "santaEnd")), e => Assert.True(e.P >= 0));
        // every actor is a real participant
        var ids = rr.Players.Select(p => p.PlayerId).ToHashSet();
        Assert.All(kinds["overtake"], e => Assert.Contains(e.P, ids));
    }

    // ================= speed =================

    [Fact]
    public void Thirty_six_karts_tick_in_well_under_a_millisecond_each_on_average()
    {
        var players = MinigameSimTests.MakePlayers(36);
        var g = new JingleRally { Options = new RallyOptions { Laps = 5, GhostSeconds = 0 } };
        g.Start(players, 17, false);
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(p.PlayerId));
        var inputs = new Dictionary<int, PlayerInput>();
        void Step(Stopwatch? sw)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Hard);
            sw?.Start();
            g.Tick(inputs);
            sw?.Stop();
        }
        for (int t = 0; t < 600; t++) Step(null);                      // warm up the JIT and get the field moving
        var tick = new Stopwatch();
        int n = 1800;
        for (int t = 0; t < n; t++) Step(tick);
        double ms = tick.Elapsed.TotalMilliseconds / n;
        var bot = Stopwatch.StartNew();
        for (int t = 0; t < 600; t++) foreach (var p in players) g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Hard);
        double botMs = bot.Elapsed.TotalMilliseconds / 600;
        var snap = Stopwatch.StartNew();
        for (int t = 0; t < 300; t++) JsonSerializer.Serialize(g.Snapshot(), Json);
        double snapMs = snap.Elapsed.TotalMilliseconds / 300;
        _out.WriteLine($"36 karts: Tick {ms:F3} ms average over {n} ticks ({ms / 16.67 * 100:F1} % of a 60 Hz frame); bot inputs {botMs:F3} ms; snapshot + JSON {snapMs:F3} ms");
        Assert.True(ms < 1.0, $"Tick took {ms:F3} ms on average (budget 1 ms)");
    }
}

/// <summary>Kart step 3: the session hands the race its grid (reverse of the overall ranking) and the lap setting.</summary>
public class RallySessionWiringTests
{
    private static (Session S, List<JingleRally> Games) Run(int rounds, int laps)
    {
        PartyElephant.Core.Minigames.Minigames.RegisterAll();
        var games = new List<JingleRally>();
        var s = new Session(new GameSettings { Rounds = rounds, Minigames = ["rally"], WhiteElephant = false, RallyLaps = laps, Language = "en" }, new SessionOptions
        {
            CountdownSeconds = 0.1, RoundResultsSeconds = 0.1, BotReadySeconds = 0.1,
            MinigameFactory = id => { var g = MinigameRegistry.Create(id); if (g is JingleRally r) games.Add(r); return g; },
            KnownMinigames = () => [.. MinigameRegistry.Builtin, "rally"],
            InfoLookup = id => MinigameRegistry.Create(id).Info,              // info probes are not races (keeps `games` to the real ones)
        }, seed: 5);
        for (int i = 0; i < 5; i++) s.AddBot();
        s.Start();
        s.RunUntil(_ => games.Count > 0, maxTicks: 60 * 60);                // past the kart pick: the race exists now
        return (s, games);
    }

    [Fact]
    public void A_one_lap_setting_reaches_the_race()
    {
        var (_, games) = Run(rounds: 1, laps: 1);
        Assert.NotEmpty(games);
        Assert.All(games, g => Assert.Equal(1, g.Options.Laps));
    }

    [Fact]
    public void The_first_race_has_a_seeded_grid_and_the_next_one_starts_in_reverse_ranking_order()
    {
        var (s, games) = Run(rounds: 2, laps: 2);
        Assert.NotEmpty(games);
        Assert.All(games, g => Assert.Null(g.Options.GridOrder));        // nothing scored yet: random grid
        Assert.All(games, g => Assert.Equal(2, g.Options.Laps));          // the lap setting reaches the race
        s.RunUntil(x => { if (x.Phase == Phase.Practice) x.ReadyAll(); return x.Phase == Phase.RoundResults; }, maxTicks: 60 * 60 * 15);
        s.Next();
        Assert.Equal(1, s.State.RoundIndex);
        var ranking = s.Ranking().Select(p => p.Id).ToList();
        var grid = games[^1].Options.GridOrder;
        Assert.NotNull(grid);
        Assert.Equal(Enumerable.Reverse(ranking).ToList(), grid!.ToList());     // last place on pole, the leader at the back
        Assert.Equal(grid![0], ranking[^1]);
        // and the sim really parks them like that: pole position is the first in the list
        var pole = games[^1].GetKart(grid[0]);
        var back = games[^1].GetKart(grid[^1]);
        Assert.True(pole.S > back.S || pole.Progress > back.Progress, "pole position must be ahead of the back of the grid");
    }

    [Fact]
    public void Every_minigame_is_on_by_default_and_the_split_screen_setting_defaults_on()
    {
        Assert.Equal(MinigameRegistry.All, GameSettings.Default().Minigames);
        Assert.Contains("rally", GameSettings.Default().Minigames);
        Assert.Contains("pop", GameSettings.Default().Minigames);
        Assert.Contains("rally", MinigameRegistry.Menu(true));
        Assert.True(GameSettings.Default().RallySplitScreen);
        var off = CoreJson.Deserialize<GameSettings>("{\"rallySplitScreen\":false}")!;
        Assert.False(off.RallySplitScreen);
        Assert.True(CoreJson.Deserialize<GameSettings>("{\"rounds\":3}")!.RallySplitScreen);    // old settings files
    }
}
