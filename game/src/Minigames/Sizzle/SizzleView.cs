using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Sizzle Cube 滋滋骰子牛: split screen (1×1 … 6×6), one winter-cabin cooking stall per player in ONE shared world:
/// a stove with a ring gauge, a stainless frying pan (sizzle_pan: spun-brushed steel, curved wall, rolled rim, the
/// exact profile the simulation collides with) with a film of hot oil (sizzle_oil: glints, bubbles, a boiling ring
/// around a searing face, ripples on impacts), and the steak cube (sizzle_cube: raw red with marbling → golden-brown
/// crust → char, per face), all driven by the rigid-body physics of <see cref="SizzlePhysics"/> (pan pose and cube
/// pose interpolated between frames), plus oil spits, steam and a 2D badge per cell. FIRST-PERSON view (PLAN §4):
/// the camera looks down at the player's own pan, the handle (with the player's coloured grip) points at the bottom
/// of the cell; nobody holds the pan. The avatar stands small at the side of the stove and reacts to the frame events.
/// LOD: ≤ 16 cells with the 3D side avatar, above that only stove, pan and cube with a tighter camera (the portrait
/// badge of the cell HUD reacts instead) and the fine shader detail off.
/// Coordinates are the sim's stall frame (camera on the +Z side looking toward −Z, x to the right; origin = pan
/// floor centre at rest, lifted by <see cref="PanY"/>).
/// </summary>
[MinigameView("sizzle")]
public partial class SizzleView : MgView
{
    private const float Spacing = 40f, StoveTop = 0.64f, PanBase = 0.035f, PanY = StoveTop + PanBase + 0.004f;
    private const float Cube = SizzlePhysics.Cube, OilLevel = 0.012f;

    private sealed class Stall
    {
        public int Id, Slot, State = -1, Done;
        public Vector3 Origin;
        public Node3D Root = null!, Pan = null!, Cube = null!;
        public MeshInstance3D CubeMesh = null!, Gauge = null!, PanBody = null!, Oil = null!;
        public MgChibi? Chibi;
        public int MoodState = -1;   // last cooking (0) / flip-now (1) state the mood was set for
        public Camera3D Cam = null!;
        public SizzleCellHud Hud = null!;
        public float Punch, Tilt, Pop = 1, Steam, Spit, WinT = -1, Flash, Oi;
        public Vector3 CubePos, CubeLocal;
        public bool Winner;
    }

    private readonly Dictionary<int, Stall> _stalls = new();
    private readonly List<Stall> _order = new();
    private readonly Dictionary<int, int> _idx = new();
    private SizzleFrame? _prev, _cur, _idxFor;
    private SplitScreenGrid _grid = null!;
    private int _lod;          // 0 full, 1 reduced, 2 far
    private Vector3 _look;
    private float _camDist;
    private Viewport? _main;
    private bool _mainHad3D;
    private int _frameNo;
    private bool _narrow;

    protected override int ParticleCapacity => 3000;

    protected override void Build()
    {
        _lod = N <= 9 ? 0 : N <= 16 ? 1 : 2;
        _look = new Vector3(0, PanY + 0.05f, 0.14f);
        _camDist = _lod == 2 ? 2.7f : 2.75f;
        IntroSeconds = 2.0f;
        Mg.Music("sizzle");

        _grid = new SplitScreenGrid { Name = "SizzleGrid", Gap = N > 16 ? 4 : 6, Background = Mg.Ink };
        Hud2D.AddChild(_grid);
        _grid.Setup(N);
        _grid.World.Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color("3B2F6B"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = Colors.White,
        };
        var root = _grid.WorldRoot;

        // shared meshes / materials
        var toon = Mg.Toon();
        float detail = _lod == 2 ? 0f : 1f;
        var panMesh = PanMesh();
        var panMat = Mg.Mat("sizzle_pan", ("floor_r", SizzlePhysics.FloorR), ("detail", detail));
        // first person: the handle points at the player (bottom of the cell), the grip in their colour
        var gripMesh = new MgMesh()
            .Capsule(0.052f, 0.5f, new Vector3(0, 0.335f, 1.31f), Colors.White, new Vector3(78, 0, 0))
            .Cyl(0.06f, 0.06f, 0.03f, new Vector3(0, 0.29f, 1.07f), new Color(Mg.Cream, 0.4f), 14, new Vector3(78, 0, 0)).Build();
        var gripMat = Mg.Mat("mg_slot", ("pattern_scale", 14f));
        var cubeMesh = CubeMesh(Cube, SizzlePhysics.Round);
        var cubeMat = Mg.Mat("sizzle_cube", ("detail", detail));
        var oilMesh = OilMesh();
        var oilMat = Mg.Mat("sizzle_oil", ("radius", OilRadius()), ("detail", detail));
        var gaugeMesh = Mg.GroundQuad(1.86f);
        var gaugeMat = Mg.Mat("sizzle_gauge");
        var stoveMesh = StoveMesh();
        var clothMesh = new QuadMesh { Size = new Vector2(3.9f, 3.0f), Orientation = PlaneMesh.OrientationEnum.Y };
        // cell shape decides where the side avatar fits (2 players: portrait cells)
        var cell0 = _grid.CellRect(0).Size;
        _narrow = cell0.Y > 1 && cell0.X / cell0.Y < 1.05f;
        var clothMat = Mg.Mat("mg_slot", ("pattern_scale", 2.2f));
        var backMesh = _lod == 0 ? BackdropMesh() : null;
        var floorMesh = new MgMesh().Box(new Vector3(9, 0.1f, 8), new Vector3(0, -0.05f, -1.2f), new Color("7A5A8C")).Build();
        MultiMeshInstance3D? bulbs = null;
        var bulbPos = new List<Vector3>();

        for (int i = 0; i < N; i++)
        {
            var p = Participants[i];
            int seat = Seat(i);
            var s = new Stall { Id = p.Id, Slot = i };
            s.Origin = new Vector3((i % 6) * Spacing, 0, (i / 6) * Spacing);
            s.Root = new Node3D { Name = "Stall" + i, Position = s.Origin };
            root.AddChild(s.Root);

            s.Root.AddChild(new MeshInstance3D { Mesh = floorMesh, MaterialOverride = toon });
            s.Root.AddChild(new MeshInstance3D { Mesh = stoveMesh, MaterialOverride = toon });
            var cloth = new MeshInstance3D { Mesh = clothMesh, MaterialOverride = clothMat, Position = new Vector3(0, 0.503f, -0.1f) };
            SetSlot(cloth, seat);
            s.Root.AddChild(cloth);
            if (backMesh is not null)
            {
                s.Root.AddChild(new MeshInstance3D { Mesh = backMesh, MaterialOverride = toon });
                for (int k = 0; k < 13; k++)
                {
                    float x = -3f + k * 0.5f;
                    bulbPos.Add(s.Origin + new Vector3(x, 0.62f - 0.12f * Mathf.Abs(Mathf.Sin(k * Mathf.Pi / 4f)), -2.25f));
                }
            }

            s.Gauge = new MeshInstance3D { Mesh = gaugeMesh, MaterialOverride = gaugeMat, Position = new Vector3(0, StoveTop + 0.002f, 0) };
            s.Gauge.SetInstanceShaderParameter("heat", 1f);
            s.Root.AddChild(s.Gauge);

            s.Pan = new Node3D { Name = "Pan", Position = new Vector3(0, PanY, 0) };
            s.PanBody = new MeshInstance3D { Mesh = panMesh, MaterialOverride = panMat };
            s.Pan.AddChild(s.PanBody);
            var grip = new MeshInstance3D { Mesh = gripMesh, MaterialOverride = gripMat };
            SetSlot(grip, seat);
            s.Pan.AddChild(grip);
            s.Oil = new MeshInstance3D { Mesh = oilMesh, MaterialOverride = oilMat, Position = new Vector3(0, OilLevel, 0) };
            s.Pan.AddChild(s.Oil);
            s.Root.AddChild(s.Pan);

            s.Cube = new Node3D { Name = "Cube" };
            s.CubeMesh = new MeshInstance3D { Mesh = cubeMesh, MaterialOverride = cubeMat };
            s.Cube.AddChild(s.CubeMesh);
            s.Root.AddChild(s.Cube);
            s.CubePos = new Vector3(0, PanY + Cube / 2, 0);
            s.Cube.Position = s.CubePos;

            // the avatar stands full-bodied and animated at the side of the pan, in every cell (the corner keeps just the name);
            // not in practice, where the view is shrunk between the practice panels and every pixel goes to the pan
            if (!Practice)
            {
                s.Chibi = MgChibi.Create(p.AvatarId, seat, 1.3f);
                s.Chibi.Scale = Vector3.One * (_narrow ? 0.6f : 0.68f);
                float aspect = cell0.Y > 1 ? cell0.X / cell0.Y : 1.78f;
                float ax = Mathf.Clamp(0.6f * aspect - 0.05f, 0.78f, 1.02f);     // keep the spectator inside the cell
                // stands on the stove top (it reaches x ±1.0): at counter height one leg sank into the stove
                s.Chibi.Position = _narrow ? new Vector3(-0.6f, StoveTop - 0.015f, 0.8f) : new Vector3(-ax, StoveTop - 0.015f, 0.5f);
                s.Chibi.Rotation = new Vector3(-0.5f, 0.5f, 0);      // leaning back to look up at the camera, turned to the pan
                s.Root.AddChild(s.Chibi);
                s.Chibi.Base("idle");
                s.Chibi.SetMood(MgMood.Effort);
                s.Chibi.Desync(Mg.Hash(i * 3 + 1));
            }

            s.Cam = new Camera3D { Fov = _narrow ? 40 : 32, Near = 0.3f, Far = 30 };
            _grid.SetCamera(i, s.Cam);

            s.Hud = new SizzleCellHud { Slot = seat, PlayerName = NameOf(p.Id), Badge = TagBadges };   // name tag only (no portrait square)
            _grid.CellOverlay(i).AddChild(s.Hud);

            _stalls[p.Id] = s;
            _order.Add(s);
            PlaceCamera(s, 0);
        }

        if (bulbPos.Count > 0)
        {
            bulbs = Mg.Multi(new SphereMesh { Radius = 0.07f, Height = 0.14f, RadialSegments = 8, Rings = 4 }, bulbPos.Count, Mg.Mat("mg_toon", ("twinkle", 1f), ("shade_value", 1f)), "Bulbs");
            for (int k = 0; k < bulbPos.Count; k++)
            {
                bulbs.Multimesh.SetInstanceTransform(k, new Transform3D(Basis.Identity, bulbPos[k]));
                bulbs.Multimesh.SetInstanceColor(k, Mg.Lin(Mg.Party[k % 7]));
            }
            root.AddChild(bulbs);
        }
        if (N > 9)
            for (int i = 0; i < N; i++)
            {
                var vp = _grid.CellViewport(i);
                vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled;
                vp.PositionalShadowAtlasSize = 0;
                vp.UseDebanding = false;
            }
        // nothing lives in the main 3D world during this game: skip its render pass
        _main = GetViewport();   // null while the pipeline warm-up builds this view off the tree (PipelineWarmup)
        if (_main is not null) { _mainHad3D = !_main.Disable3D; _main.Disable3D = true; }
        root.AddChild(Fx);
        // no sizzle loop on the TV: each phone plays its own pan sizzle (TV keeps flip, land, fly-off, done and the music)
    }

    private static void SetSlot(GeometryInstance3D g, int slot)
    {
        g.SetInstanceShaderParameter("color", Mg.SlotColor(slot));
        g.SetInstanceShaderParameter("color2", Mg.SlotColor2(slot));
        g.SetInstanceShaderParameter("pattern", (float)Mg.SlotTone(slot));
    }

    /// <summary>Radius where the oil film meets the curved wall.</summary>
    private static float OilRadius()
    {
        float d = SizzlePhysics.ArcR - OilLevel;
        return SizzlePhysics.FloorR + Mathf.Sqrt(SizzlePhysics.ArcR * SizzlePhysics.ArcR - d * d);
    }

    /// <summary>
    /// The pan body: one lathe from the centre of the cooking surface out along the simulation's exact inner profile
    /// (floor, fillet, straight wall), over a rolled rim, down the outside and under the thick base; plus the steel
    /// handle (riveted bracket and a long shank rising toward the player). COLOR.r tells the shader the part:
    /// 0 cooking surface, 0.5 (sRGB) rim, 1 outside and handle.
    /// </summary>
    private static ArrayMesh PanMesh()
    {
        var prof = new List<Vector2>();
        var cols = new List<Color>();
        var inner = new Color(0, 0, 0);
        var rimC = new Color(0.5f, 0.5f, 0.5f);
        var outer = Colors.White;
        void P(float r, float y, Color c) { prof.Add(new Vector2(r, y)); cols.Add(c); }
        // cooking surface: floor, fillet, wall (the collision profile)
        foreach (float r in new[] { 0.001f, 0.12f, 0.24f, 0.34f, 0.40f, SizzlePhysics.FloorR }) P(r, 0, inner);
        for (int k = 1; k <= 6; k++)
        {
            float a = Mathf.DegToRad(SizzlePhysics.WallDeg) * k / 6f;
            P(SizzlePhysics.FloorR + SizzlePhysics.ArcR * Mathf.Sin(a), SizzlePhysics.ArcR * (1 - Mathf.Cos(a)), inner);
        }
        float rim = SizzlePhysics.RimR, top = SizzlePhysics.Depth;
        float slope = Mathf.Tan(Mathf.DegToRad(SizzlePhysics.WallDeg));
        P(rim - (top - 0.16f) / slope, 0.16f, inner);
        P(rim - 0.006f / slope, top - 0.006f, inner);
        // rolled rim: a small round lip curling outward
        const float lip = 0.013f;
        var c0 = new Vector2(rim + lip * 0.6f, top - 0.002f);
        for (int k = 0; k <= 6; k++)
        {
            float a = Mathf.Pi * (0.85f - 1.25f * k / 6f);      // from the inner side over the top to the outside
            P(c0.X + lip * Mathf.Cos(a), c0.Y + lip * Mathf.Sin(a), rimC);
        }
        // outside wall down to the base
        float th = 0.016f;
        P(rim + th, top - 0.03f, outer);
        P(SizzlePhysics.ArcEndR + th * 1.1f, SizzlePhysics.ArcEndY - 0.006f, outer);
        P(SizzlePhysics.FloorR + 0.07f, -0.012f, outer);
        P(SizzlePhysics.FloorR + 0.02f, -PanBase + 0.004f, outer);
        P(SizzlePhysics.FloorR - 0.01f, -PanBase, outer);
        P(0.25f, -PanBase, outer);
        P(0.001f, -PanBase, outer);
        var m = new MgMesh();
        m.Lathe(prof.ToArray(), Vector3.Zero, inner, 72, cols.ToArray(), flip: true);
        // handle: riveted bracket on the wall, a long tapered shank rising toward the player
        var steel = Colors.White;
        float zr = rim + 0.03f;
        m.Box(new Vector3(0.14f, 0.09f, 0.03f), new Vector3(0, top - 0.06f, zr - 0.012f), steel, new Vector3(-20, 0, 0));
        m.Sphere(0.016f, new Vector3(-0.045f, top - 0.05f, zr - 0.03f), steel, new Vector3(1, 1, 0.5f), 8);
        m.Sphere(0.016f, new Vector3(0.045f, top - 0.05f, zr - 0.03f), steel, new Vector3(1, 1, 0.5f), 8);
        m.Cyl(0.034f, 0.046f, 0.5f, new Vector3(0, top - 0.01f, zr + 0.24f), steel, 14, new Vector3(78, 0, 0));
        m.Cyl(0.03f, 0.036f, 0.07f, new Vector3(0, top + 0.045f, zr + 0.5f), steel, 14, new Vector3(78, 0, 0));
        return m.Build();
    }

    /// <summary>The oil film: a disc out to the wall, with rings so the vertex positions carry the pan-local radius.</summary>
    private static ArrayMesh OilMesh()
    {
        float r = OilRadius();
        var prof = new List<Vector2>();
        for (int k = 0; k <= 6; k++) prof.Add(new Vector2(Mathf.Max(0.001f, r * k / 6f), 0));
        return new MgMesh().Lathe(prof.ToArray(), Vector3.Zero, Colors.White, 64, flip: true).Build();
    }

    private static ArrayMesh StoveMesh()
    {
        var m = new MgMesh();
        // counter
        m.Box(new Vector3(3.9f, 0.5f, 3.0f), new Vector3(0, 0.25f, -0.1f), Mg.Wood);
        m.Box(new Vector3(3.94f, 0.12f, 0.06f), new Vector3(0, 0.44f, 1.41f), Mg.WoodDark);
        // hob: enamel body, a dark cooktop, a burner ring under the pan
        m.Box(new Vector3(2.0f, 0.12f, 1.86f), new Vector3(0, 0.56f, 0), Mg.Red);
        m.Box(new Vector3(1.86f, 0.03f, 1.72f), new Vector3(0, 0.625f, 0), new Color("2E2833"));
        m.Cyl(0.3f, 0.32f, 0.02f, new Vector3(0, 0.63f, 0), new Color("1C1820"), 24);
        for (int k = -1; k <= 1; k++)
            m.Cyl(0.06f, 0.06f, 0.05f, new Vector3(k * 0.3f, 0.56f, 0.95f), Mg.Gold, 10, new Vector3(90, 0, 0));
        // little salt and pepper pots, a mitten: counter clutter
        m.Cyl(0.09f, 0.1f, 0.24f, new Vector3(1.55f, 0.62f, -1.05f), Mg.Snow, 10).Sphere(0.09f, new Vector3(1.55f, 0.75f, -1.05f), Mg.Ice, null, 8);
        m.Cyl(0.09f, 0.1f, 0.24f, new Vector3(1.27f, 0.62f, -1.15f), Mg.Snow, 10).Sphere(0.09f, new Vector3(1.27f, 0.75f, -1.15f), Mg.Pine, null, 8);
        m.Sphere(0.16f, new Vector3(1.5f, 0.58f, -0.55f), Mg.Gold, new Vector3(1, 0.5f, 1), 10);
        m.Sphere(0.13f, new Vector3(1.35f, 0.56f, -0.3f), Mg.Pink, new Vector3(1, 0.45f, 1), 10);
        return m.Build();
    }

    private static ArrayMesh BackdropMesh()
    {
        var m = new MgMesh();
        // log wall segments + snow drift, gifts and a tiny tree behind the avatar
        for (int k = 0; k < 4; k++)
            m.Cyl(0.16f, 0.16f, 8f, new Vector3(0, 0.16f + k * 0.3f, -2.5f), k % 2 == 0 ? Mg.Wood : Mg.WoodDark, 8, new Vector3(0, 0, 90));
        m.Sphere(1.0f, new Vector3(-2.6f, 0f, -2.0f), Mg.Frost, new Vector3(1.6f, 0.35f, 0.8f), 12);
        m.Sphere(1.0f, new Vector3(2.8f, 0f, -2.1f), Mg.Frost, new Vector3(1.4f, 0.3f, 0.7f), 12);
        m.Gift(new Vector3(-1.9f, 0f, -1.9f), new Vector3(0.6f, 0.5f, 0.6f), Mg.Pine, Mg.Gold, 15);
        m.Gift(new Vector3(-2.5f, 0.1f, -1.6f), new Vector3(0.42f, 0.36f, 0.42f), Mg.Ice, Mg.Snow, -20);
        m.Gift(new Vector3(2.1f, 0f, -1.9f), new Vector3(0.55f, 0.6f, 0.55f), Mg.Grape, Mg.Gold, 30);
        m.Pine(new Vector3(2.9f, 0.1f, -1.5f), 1.3f, 0.45f);
        m.CandyCane(new Vector3(-3.1f, 0f, -1.3f), 0.9f, 0.07f, 0);
        return m.Build();
    }

    /// <summary>Rounded cube; COLOR.r = face index / 5 (0 +X, 1 −X, 2 +Y, 3 −Y, 4 +Z, 5 −Z), UV = position on the face.</summary>
    private static ArrayMesh CubeMesh(float size, float round)
    {
        float h = size / 2, c = (h - round) / h;
        // finer near the rounded edges, a few rows across the face for the shading
        float[] t = [-1, -(1 + c) / 2, -c, -c * 0.6f, -c * 0.2f, c * 0.2f, c * 0.6f, c, (1 + c) / 2, 1];
        Vector3[] normals = [Vector3.Right, Vector3.Left, Vector3.Up, Vector3.Down, Vector3.Back, Vector3.Forward];
        var v = new List<Vector3>(); var n = new List<Vector3>(); var col = new List<Color>(); var uv = new List<Vector2>(); var idx = new List<int>();
        for (int f = 0; f < 6; f++)
        {
            Vector3 fn = normals[f];
            Vector3 u = Mathf.Abs(fn.Y) > 0.5f ? Vector3.Right : Vector3.Up.Cross(fn).Normalized();
            Vector3 w = fn.Cross(u);
            int start = v.Count;
            for (int b = 0; b < t.Length; b++)
                for (int a = 0; a < t.Length; a++)
                {
                    Vector3 p = (fn + u * t[a] + w * t[b]) * h;
                    Vector3 q = new(Mathf.Clamp(p.X, -(h - round), h - round), Mathf.Clamp(p.Y, -(h - round), h - round), Mathf.Clamp(p.Z, -(h - round), h - round));
                    Vector3 d = (p - q).Normalized();
                    v.Add(q + d * round);
                    n.Add(d);
                    col.Add(new Color(f / 5f, 0, 0, 1));
                    uv.Add(new Vector2((t[a] + 1) / 2, (1 - t[b]) / 2));
                }
            int m = t.Length;
            for (int b = 0; b < m - 1; b++)
                for (int a = 0; a < m - 1; a++)
                {
                    int i0 = start + b * m + a, i1 = i0 + 1, i2 = i0 + m, i3 = i2 + 1;
                    AddTri(i0, i1, i2); AddTri(i1, i3, i2);
                }
            void AddTri(int a, int b, int cc)
            {
                // Godot front faces are clockwise: flip when the geometric normal points outward for a CCW order
                if ((v[b] - v[a]).Cross(v[cc] - v[a]).Dot(fn) > 0) (b, cc) = (cc, b);
                idx.Add(a); idx.Add(b); idx.Add(cc);
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = v.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = n.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = col.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    protected override void OnSimFrame(JsonElement frame)
    {
        var f = Frame<SizzleFrame>(frame);
        if (f is null || f.Pn is null) return;
        if (Clock.OnFrame(f.T)) { _prev = _cur ?? f; _cur = f; }
        foreach (var e in Events.Take(f.Ev)) OnEvent(e);
    }

    /// <summary>A faint ring of steam wisps that bursts OUTWARD from the cube's base (landing, new cube): never over the cube.</summary>
    private void Wisps(Stall s, int n, float alpha, float speed)
    {
        var cube = s.Origin + new Vector3(s.CubePos.X, PanY + 0.03f, s.CubePos.Z);
        for (int i = 0; i < n; i++)
        {
            float a = Mathf.Tau * (i + Fx.Rand(0, 0.6f)) / Math.Max(1, n);
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            Fx.Emit(MgParticles.Shape.Puff, cube + dir * (Cube * 0.62f), dir * speed * Fx.Rand(0.8f, 1.3f) + new Vector3(0, 0.15f, 0), new Color("FFF4E6"),
                Fx.Rand(0.35f, 0.5f), 0.08f, 0.22f, 0, 2.5f, 0, alpha);
        }
    }

    /// <summary>Hot oil spitting: tiny bright droplets jumping out of the oil around the cube's base.</summary>
    private void Spits(Stall s, int n, float speed)
    {
        var at = s.Origin + s.Pan.Position + s.Pan.Basis * new Vector3(s.CubeLocal.X, OilLevel + 0.005f, s.CubeLocal.Z);
        for (int i = 0; i < n; i++)
        {
            float a = Fx.Rand(0, Mathf.Tau);
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var from = at + dir * (Cube * Fx.Rand(0.52f, 0.7f));
            Fx.Emit(MgParticles.Shape.Dot, from, dir * Fx.Rand(0.2f, 0.7f) * speed + new Vector3(0, Fx.Rand(0.8f, 1.7f) * speed, 0),
                Fx.Rand(0, 1) < 0.5f ? new Color("FFF6D8") : new Color("FFD27A"), Fx.Rand(0.25f, 0.42f), Fx.Rand(0.018f, 0.03f), 0.01f, 9f);
        }
    }

    private void OnEvent(FrameEvent e)
    {
        if (e.K == "end") { RequestGameOver(); return; }
        if (!_stalls.TryGetValue(e.P, out var s)) return;
        Vector3 pan = s.Origin + new Vector3(0, PanY + 0.08f, 0);
        float vol = N > 16 ? -8 : N > 6 ? -5 : -2;
        switch (e.K)
        {
            case "cooked":
                Mg.Sfx("cook_ding", vol, 1f + Fx.Rand(-0.05f, 0.05f), 0.08);
                Fx.Sparks(pan + new Vector3(0, 0.3f, 0), Mg.Gold, _lod == 2 ? 4 : 8, 2.2f, 0.16f, 0.5f);
                s.Flash = 1;
                break;
            case "flip":
                Mg.Sfx("flip", vol, 1f + Fx.Rand(-0.08f, 0.08f), 0.06);
                s.Punch = 1;
                Spits(s, _lod == 2 ? 3 : 8, 1.2f);
                break;
            case "hop":
                Mg.Sfx("boing", vol - 6, 1.2f, 0.1);
                s.Chibi?.React(MgMood.Shock, 0.5f);
                s.Hud.React(2, 0.5f);
                break;
            case "hit":
            {
                float v = e.V ?? 1.5f;
                if (v > 2.2f) Mg.Sfx("cube_land", vol - 4 + Mathf.Min(4, v), 1.1f + Fx.Rand(-0.08f, 0.08f), 0.08);
                Spits(s, (int)Mathf.Clamp(v * (_lod == 2 ? 1.5f : 4f), 2, 18), 1f + Mathf.Min(0.8f, v * 0.12f));
                break;
            }
            case "land":
                Mg.Sfx("cube_land", vol, 1f + Fx.Rand(-0.08f, 0.08f), 0.06);
                Wisps(s, _lod == 2 ? 0 : 6, 0.25f, 0.7f);
                if (!Ended && !s.Winner) { s.Chibi?.React(MgMood.Cheer, 0.8f); s.Hud.React(1, 0.8f); }
                break;
            case "lost":
                Mg.Sfx("cube_flyoff", vol, 1f, 0.1);
                s.Hud.FlashLost();
                s.Tilt = 1;
                if (!Ended) { s.Chibi?.React(MgMood.Sad, 1.7f); s.Hud.React(2, 1.4f); }
                break;
            case "newcube":
                s.Pop = 0;
                Wisps(s, _lod == 2 ? 0 : 5, 0.22f, 0.5f);
                break;
            case "done":
                Crown(s);
                break;
            case "quit":
                s.Chibi?.SetMood(MgMood.Sad);
                break;
        }
    }

    /// <summary>The finisher's moment: gold ribbon, confetti over the pan, win clip, camera push-in.</summary>
    private void Crown(Stall s)
    {
        if (s.Winner) return;
        s.Winner = true;
        s.WinT = 0;
        s.Done = 6;
        s.Hud.SetState(4, 6);
        s.Hud.SetWinner();
        s.Chibi?.SetMood(MgMood.Victory);
        Mg.Sfx("sizzle_complete", 0, 1, 0.3);
        Mg.Sfx("cheer_small", -4, 1, 0.5);
        Fx.Confetti(s.Origin + new Vector3(0, PanY + 0.3f, 0), _lod == 2 ? 24 : 50, 4.2f, 0.7f, 0.5f);
    }

    protected override void GameOver(HashSet<int>? winnerIds)
    {
        if (!MarkEnded()) return;
        // the frame with the finisher's "done" event is usually the one that never arrives: crown from the results
        if (winnerIds is not null)
            foreach (var st in _order)
                if (winnerIds.Contains(st.Id) && (st.Done >= 5 || winnerIds.Count == 1)) Crown(st);
        Mg.Sfx("whistle_end");
        foreach (var st in _order)
        {
            st.Hud.Freeze();
            // finale (each cell is its own scene): the winner celebrates, far-behind cooks grieve beside their pan
            if (st.Winner) st.Chibi?.Celebrate();
            else if (st.State != 5)
            {
                if (st.Done >= 3) { st.Chibi?.Base("wave"); st.Chibi?.SetMood(MgMood.Neutral); }
                else st.Chibi?.Grieve();
            }
        }
    }

    protected override void Draw(double dt)
    {
        float fdt = (float)dt;
        if (_cur is not null && _prev is not null)
        {
            float alpha = Mathf.Min(Clock.Alpha(_prev.T, _cur.T), 1f);
            if (!ReferenceEquals(_idxFor, _prev))
            {
                _idx.Clear();
                for (int i = 0; i < _prev.Pn.Length; i++) _idx[_prev.Pn[i].Id] = i;
                _idxFor = _prev;
            }
            foreach (var c in _cur.Pn)
            {
                if (!_stalls.TryGetValue(c.Id, out var s)) continue;
                var p = _idx.TryGetValue(c.Id, out int pi) ? _prev.Pn[pi] : c;
                DrawStall(s, p, c, alpha, fdt);
            }
        }
        for (int i = 0; i < _order.Count; i++) PlaceCamera(_order[i], fdt);
        if (N > 16)
        {
            // 17+ cells: each cell renders every other frame (checkerboard), the HUD and the simulation stay at full rate
            _frameNo++;
            int cols = _grid.Columns;
            for (int i = 0; i < N; i++)
                _grid.CellViewport(i).RenderTargetUpdateMode = ((i % cols + i / cols + _frameNo) & 1) == 0 ? SubViewport.UpdateMode.Once : SubViewport.UpdateMode.Disabled;
        }
    }

    private static float Mi(int[]? a, int i) => a is not null && i < a.Length ? a[i] / 1000f : 0f;

    private void DrawStall(Stall s, SizzlePan p, SizzlePan c, float alpha, float dt)
    {
        int prevState = s.State;
        s.State = c.S;
        if (c.Fp > 0) s.Hud.SetPlace(c.Fp);
        if (s.Winner) s.Hud.SetState(4, 6);
        else { s.Done = c.Nd; s.Hud.SetState(Ended && c.S == 1 ? 0 : c.S, c.Nd); }
        if (c.S == 5)
        {
            s.Cube.Visible = false;
            return;
        }

        // pan pose (tilt + toss snap, lift and sideways catch) and cube pose, interpolated between sim frames
        bool snap = p.S == 3 && c.S != 3;          // new cube
        float L(int[]? a, int[]? b, int i) => snap ? Mi(b, i) : Mathf.Lerp(Mi(a, i), Mi(b, i), alpha);
        var rot = new Vector3(L(p.Pa, c.Pa, 0), 0, L(p.Pa, c.Pa, 1));
        float ang = rot.Length();
        s.Pan.Basis = ang > 1e-5f ? new Basis(rot / ang, ang) : Basis.Identity;
        s.Pan.Position = new Vector3(L(p.Pa, c.Pa, 2), PanY + L(p.Pa, c.Pa, 3), L(p.Pa, c.Pa, 4));
        Quaternion q0 = Quat(p.Q), q1 = Quat(c.Q);
        Quaternion q = snap ? q1 : q0.Slerp(q1, alpha);
        s.CubePos = new Vector3(L(p.P, c.P, 0), PanY + L(p.P, c.P, 1), L(p.P, c.P, 2));
        s.Cube.Position = s.CubePos;
        s.CubeMesh.Quaternion = q;
        s.Pop = Mathf.Min(1, s.Pop + dt * 5);
        float pop = Mathf.Max(0.01f, Mg.EaseOutBack(s.Pop));
        s.Cube.Scale = Vector3.One * pop;
        s.Cube.Visible = true;

        var cm = s.CubeMesh;
        float min = s.Winner ? 100 : 0;      // the finisher's last face: its final frame never arrives
        cm.SetInstanceShaderParameter("cook_a", new Vector3(Mathf.Max(min, c.C[0]), Mathf.Max(min, c.C[1]), Mathf.Max(min, c.C[2])) / 100f);
        cm.SetInstanceShaderParameter("cook_b", new Vector3(Mathf.Max(min, c.C[3]), Mathf.Max(min, c.C[4]), Mathf.Max(min, c.C[5])) / 100f);
        if (s.Flash > 0 || s.Winner)
        {
            s.Flash = Mathf.Max(0, s.Flash - dt * 4);
            cm.SetInstanceShaderParameter("flash", s.Flash * 0.45f);
        }

        // the cube seen from the pan: position on the floor, height of its lowest point (shadow, oil boiling ring)
        var inv = s.Pan.Basis.Inverse();
        var local = inv * (s.CubePos - s.Pan.Position);
        var cb = new Basis(q);
        float halfH = Cube / 2 * (Mathf.Abs(cb.X.Dot(s.Pan.Basis.Y)) + Mathf.Abs(cb.Y.Dot(s.Pan.Basis.Y)) + Mathf.Abs(cb.Z.Dot(s.Pan.Basis.Y)));
        float baseH = Mathf.Max(0, local.Y - halfH);
        s.CubeLocal = local;
        bool inPan = c.S != 3 && new Vector2(local.X, local.Z).Length() < SizzlePhysics.RimR;
        var shadow = inPan ? new Vector4(local.X, local.Z, baseH, Cube) : Vector4.Zero;
        s.PanBody.SetInstanceShaderParameter("shadow", shadow);
        int down = Mathf.Clamp(c.F, 0, 5);
        float cookDown = c.C[down] / 100f;
        bool searing = c.S is 0 or 1 && !s.Winner;
        float sizzle = searing ? (cookDown > 1.1f ? 0.85f : 0.45f + 0.55f * (1 - Mathf.Min(1, cookDown))) : 0;
        s.Oi = Mathf.Max(s.Oi - dt * 2f, Mathf.Lerp(p.Oi, c.Oi, alpha));
        s.Oil.SetInstanceShaderParameter("cube", inPan ? new Vector4(local.X, local.Z, baseH, Cube) : new Vector4(9, 9, 1, Cube));
        s.Oil.SetInstanceShaderParameter("sizzle", sizzle);
        s.Oil.SetInstanceShaderParameter("agitation", s.Oi);
        s.Oil.SetInstanceShaderParameter("pool", new Vector2(-rot.Z, rot.X) * 2f);

        // gauge
        float prog = c.S is 0 or 1 ? Mathf.Clamp(cookDown, 0, 1) : 0;
        s.Gauge.SetInstanceShaderParameter("done", (float)(c.S == 1 ? Math.Max(0, c.Nd - 1) : c.Nd));
        s.Gauge.SetInstanceShaderParameter("progress", c.S == 1 ? 1f : prog >= 1 ? 0f : prog);
        s.Gauge.SetInstanceShaderParameter("cue", c.S == 1 ? 1f : 0f);
        if (s.Winner)
        {
            s.Gauge.SetInstanceShaderParameter("done", 6f);
            s.Gauge.SetInstanceShaderParameter("progress", 0f);
            s.Gauge.SetInstanceShaderParameter("cue", 0f);
        }

        // spits and steam while a face sears (a raw face spits most; a burning face smokes)
        if (searing && !Ended)
        {
            bool burning = cookDown > 1.1f;
            s.Spit += dt * (_lod == 2 ? 2f : 7f) * sizzle;
            while (s.Spit >= 1) { s.Spit -= 1; Spits(s, 1, 0.8f + 0.4f * sizzle); }
            // Steam is a light cue, never a curtain: wisps start in a ring AROUND the cube's base and move outward + up,
            // which on screen carries them away from the cube; faint and short-lived. More while "flip now" or burning;
            // none at all in the tiny cells (17+ players).
            bool cue = c.S == 1 || burning;
            float rate = (_lod == 2 ? 0f : _lod == 1 ? 2.5f : 4f) * (cue ? 1.5f : 1f);
            s.Steam += dt * rate;
            var cube = s.Origin + new Vector3(s.CubePos.X, PanY + 0.03f, s.CubePos.Z);
            while (s.Steam >= 1)
            {
                s.Steam -= 1;
                float a = Fx.Rand(0, Mathf.Tau);
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var at = cube + dir * Fx.Rand(Cube * 0.6f, Cube * 0.75f);
                Fx.Emit(MgParticles.Shape.Puff, at, dir * Fx.Rand(0.25f, 0.45f) + new Vector3(0, Fx.Rand(0.3f, 0.5f), 0),
                    burning ? new Color("B9B2AC") : c.S == 1 ? new Color("FFE9CC") : Colors.White, Fx.Rand(0.55f, 0.85f), 0.07f, 0.24f, 0, 0.8f, 0,
                    burning ? 0.3f : cue ? 0.2f : 0.13f);
            }
        }
        if (s.Winner && s.WinT >= 0)
        {
            s.WinT += dt;
            if (s.WinT < 4 && Fx.Rand(0, 1) < dt * 6)
                Fx.Emit(MgParticles.Shape.Sparkle, s.Origin + s.CubePos + Fx.RandDir() * 0.4f, Vector3.Up * 0.6f, Mg.Gold, 0.6f, 0.22f, 0.02f);
        }
        // animation states (events switch the one-shots)
        // lasting mood: trying hard while a face cooks, on edge when it is time to flip
        // (only cooking ⇄ flip-now switch it: the cube is "moving" (2) whenever it so much as slides in the oil, and
        // switching on every such blip restarted the gesture over and over: the avatar shook)
        if (!Ended && !s.Winner && c.S is 0 or 1 && c.S != s.MoodState)
        {
            s.MoodState = c.S;
            s.Chibi?.SetMood(c.S == 1 ? MgMood.Nervous : MgMood.Effort);
            s.Hud.SetFace(c.S == 1 ? Characters.Expression.Nervous : Characters.Expression.Effort);
        }
    }

    private static Quaternion Quat(int[]? q) =>
        q is { Length: 4 } && (q[0] != 0 || q[1] != 0 || q[2] != 0 || q[3] != 0)
            ? new Quaternion(q[0], q[1], q[2], q[3]).Normalized() : Quaternion.Identity;

    private void PlaceCamera(Stall s, float dt)
    {
        s.Punch = Mathf.Max(0, s.Punch - dt * 3.2f);
        s.Tilt = Mathf.Max(0, s.Tilt - dt * 1.3f);
        float k = Mg.Smooth((float)((Age - s.Slot * 0.03) / IntroSeconds));
        float pitch = Mathf.DegToRad(Mathf.Lerp(30, 56, k));
        float dist = _camDist * Mathf.Lerp(1.7f, 1f, k) * (1 - 0.03f * Mathf.Sin(s.Punch * Mathf.Pi));
        Vector3 look = _look;
        if (s.Winner && s.WinT >= 0)
        {
            float e = Mg.Smooth(s.WinT / 1.2f);
            // finisher: ease toward the cheering avatar at the side
            look = look.Lerp(new Vector3(_lod == 2 ? 0 : -0.5f, 0.9f, -0.05f), e);
            dist *= 1 + 0.12f * e;
            pitch = Mathf.Lerp(pitch, Mathf.DegToRad(50), e);
        }
        var dir = new Vector3(0, Mathf.Sin(pitch), Mathf.Cos(pitch));
        s.Cam.Position = s.Origin + look + dir * dist;
        s.Cam.LookAt(s.Origin + look, Vector3.Up);
        // the spectator leans back by the camera pitch: on screen it stands upright and faces the viewer
        if (s.Chibi is not null) s.Chibi.Rotation = new Vector3(-pitch, 0, 0);
        if (s.Tilt > 0) s.Cam.RotateObjectLocal(Vector3.Back, 0.06f * Mathf.Sin(s.Tilt * Mathf.Pi * 3) * s.Tilt);
    }

    protected override void Finish()
    {
        if (_main is not null && IsInstanceValid(_main) && _mainHad3D) _main.Disable3D = false;
    }
}
