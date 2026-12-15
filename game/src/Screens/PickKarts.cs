using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Game.Minigames;

namespace PartyElephant.Game.Screens;

/// <summary>
/// The real 3D karts of the kart pick board (<see cref="PickBoard"/>): the car each player will race (<see cref="RallyKartModels"/>: the Dasher
/// for people, the seeded car for bots; PlayerView.Car, chosen at the start of the pick) in the card's picked paint and pattern, as a studio miniature on the cream card (art direction: astra, job A of stage 3).
/// ONE transparent SubViewport over the whole board with one orthographic camera (22° above, the karts' noses towards screen right at the 54° hero
/// angle), three shadowless directional lights (warm key, cool front fill, warm rear edge), a flat cool ambient and a soft contact shadow under
/// each kart. Every kart sits in the plane facing the camera at the place of its card's kart area, so 36 karts are one render pass. One scale for the
/// whole board (the union of the bounds of the cars on it), so a Big Stocking stays bigger than a Gingersnap.
/// The karts sweep together between 38° and 70° (12 s), hop on a paint change, settle at 54° when their player is ready; the viewport renders at
/// 30 fps while anything moves and not at all once the whole board stands still.
/// </summary>
public partial class PickKarts : Control
{
    /// <summary>One kart: its card's kart area (board pixels, centre and size, before the card's own scale <see cref="K"/>).</summary>
    public sealed class Slot
    {
        public Vector2 Centre, CardCentre;
        public float K = 1;
        /// <summary>The car this player races (index into RallyCars.All; PlayerView.Car): bots drive their seeded car, people the Dasher.</summary>
        public int Car;
        public int Paint;
        public bool Ready;
        /// <summary>false: the card is not on the board yet (its entry animation starts later).</summary>
        public bool Shown = true;
        internal Node3D Pivot = null!, Visual = null!;
        internal MeshInstance3D[] Painted = [];
        internal MeshInstance3D Shadow = null!;
        internal double ChangedAt = -10, ReadyAt = -10, UnreadyAt = -10;
        internal float YawAtReady = HeroYaw, YawAtUnready = HeroYaw;
        internal int ShownPaint = -1;
        internal int BuiltCar = -1;
        internal bool ShownReady;
        internal float Yaw = HeroYaw;
    }

    private const float HeroYaw = 54f, Sweep = 16f, Period = 12f;
    private const float Elevation = 22f;
    /// <summary>Render scale of the viewport over the displayed size (clean edges on the small karts).</summary>
    private const float Supersample = 1.25f;
    private const double FrameStep = 1.0 / 30.0;

    private SubViewport _vp = null!;
    private Camera3D _cam = null!;
    private Node3D _world = null!;
    private TextureRect _rect = null!;
    /// <summary>Per car: the model, its measured fit and its contact-shadow material (made on first use).</summary>
    private static readonly Dictionary<int, CarFit> Fits = new();
    private readonly Dictionary<int, ShaderMaterial> _shadowMats = new();
    private readonly Dictionary<int, Slot> _slots = new();
    private double _t, _sinceFrame = 1;
    /// <summary>Metres per board pixel (the fit of the kart into the card's kart area).</summary>
    private float _mpp = 0.01f;
    private Vector2 _area;
    private bool _dirty = true;
    /// <summary>The union of the sweep bounds of the cars on the board: one scale for every card, so the cars keep their sizes.</summary>
    private Rect2? _union;
    private static readonly Vector3 Right = new(-1, 0, 0);
    private static readonly Vector3 Up = new(0, Mathf.Cos(Mathf.DegToRad(Elevation)), Mathf.Sin(Mathf.DegToRad(Elevation)));
    private static readonly Vector3 Back = new(0, Mathf.Sin(Mathf.DegToRad(Elevation)), -Mathf.Cos(Mathf.DegToRad(Elevation)));

    public PickKarts()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Ready()
    {
        _vp = new SubViewport
        {
            TransparentBg = true, OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa2X, HandleInputLocally = false, Size = new Vector2I(64, 64),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once, ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled,
        };
        AddChild(_vp);
        _world = new Node3D { Name = "PickWorld" };
        _vp.AddChild(_world);
        _world.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0, 0, 0, 0),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color("F3F5FF"), AmbientLightEnergy = 0.32f, AmbientLightSkyContribution = 0,
                ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled, TonemapMode = Godot.Environment.ToneMapper.Linear, TonemapExposure = 1f,
                GlowEnabled = false, FogEnabled = false, SsaoEnabled = false, SsilEnabled = false, SsrEnabled = false,
            },
        });
        Light(new Vector3(0.35857f, 0.71714f, -0.59761f), "FFF3DF", 0.78f, 0.85f, "Key");
        Light(new Vector3(-0.81784f, 0.24934f, -0.51863f), "E1EEFF", 0.38f, 0.20f, "Fill");
        Light(new Vector3(-0.36020f, 0.58032f, 0.73040f), "FFF0CF", 0.36f, 0.65f, "Rim");
        _cam = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal, KeepAspect = Camera3D.KeepAspectEnum.Height, Size = 2f, Near = 0.05f, Far = 40f, Current = true,
        };
        _cam.Transform = new Transform3D(Basis.LookingAt(-Back, Vector3.Up), Back * 12f);
        _world.AddChild(_cam);
        _rect = new TextureRect
        {
            Texture = _vp.GetTexture(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.Linear,
        };
        _rect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_rect);
        FitOf(0);
    }

    private void Light(Vector3 toSource, string col, float energy, float spec, string name)
    {
        var l = new DirectionalLight3D { Name = name, LightColor = new Color(col), LightEnergy = energy, LightSpecular = spec, ShadowEnabled = false, LightIndirectEnergy = 0 };
        var d = toSource.Normalized();
        l.Transform = new Transform3D(Basis.LookingAt(-d, Mathf.Abs(d.Y) > 0.99f ? Vector3.Forward : Vector3.Up), d * 5f);
        _world.AddChild(l);
    }

    /// <summary>The kart area of a card (board pixels): every card of the board has the same size, so one fit serves them all.</summary>
    public void SetArea(Vector2 size)
    {
        if (size.IsEqualApprox(_area)) return;
        _area = size;
        _dirty = true;
    }

    /// <summary>The slots of this sync (by player id); karts of players no longer listed are removed.</summary>
    public void Sync(IReadOnlyDictionary<int, Slot> want)
    {
        foreach (var id in new List<int>(_slots.Keys))
            if (!want.ContainsKey(id)) { if (_slots[id].BuiltCar >= 0) _slots[id].Pivot.QueueFree(); _slots.Remove(id); }
        foreach (var (id, s) in want) _slots.TryAdd(id, s);
        Refresh();
    }

    /// <summary>Builds the karts whose car is loaded and recomputes the board's common scale. A car not loaded yet is loaded in _Process, one per
    /// frame (a glb takes 0.2 to 1.6 s on the laptop: six at once would freeze the screen); its cards stay empty until then.</summary>
    private void Refresh()
    {
        Rect2? u = null;
        foreach (var s in _slots.Values)
        {
            if (!Fits.TryGetValue(Math.Clamp(s.Car, 0, 5), out var f)) continue;
            if (s.BuiltCar != s.Car)
            {
                bool swap = s.BuiltCar >= 0;           // the player chose another car: the new one hops in (220 ms)
                if (swap) s.Pivot.QueueFree();
                Build(s);
                if (swap) s.ChangedAt = _t;
            }
            u = u is { } r ? r.Merge(f.Bounds) : f.Bounds;
        }
        _union = u;
        _dirty = true;
    }

    public Slot? Get(int id) => _slots.GetValueOrDefault(id);

    /// <summary>Forces a frame (the board moved or a card animates).</summary>
    public void Touch() => _dirty = true;

    private void Build(Slot s)
    {
        var f = FitOf(s.Car);
        var m = f.Model;
        s.BuiltCar = s.Car;
        s.Pivot = new Node3D { Name = "Kart" };
        s.Visual = new Node3D { Name = "Visual" };
        s.Pivot.AddChild(s.Visual);
        var painted = new List<MeshInstance3D>();
        var lift = new Vector3(0, -f.Bottom, 0);
        bool split = m.BodyNear is not null;
        var body = new MeshInstance3D
        {
            Name = "Body", Mesh = split ? m.BodyNear : m.Body, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = lift,
            MaterialOverride = m.Textured || split ? null : m.FromGlb ? Mg.Mat("rally_kart") : Mg.Mat("mg_slot"),
        };
        s.Visual.AddChild(body);
        painted.Add(body);
        if (split)
            foreach (var w in m.Wheels)
            {
                var wi = new MeshInstance3D { Name = "Wheel", Mesh = w.Mesh, Position = lift + w.Hub, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                s.Visual.AddChild(wi);
                painted.Add(wi);
            }
        s.Painted = painted.ToArray();
        // the soft contact shadow: on the card's floor, turning with the kart but not hopping with it
        if (!_shadowMats.TryGetValue(s.Car, out var shadowMat)) _shadowMats[s.Car] = shadowMat = ShadowMaterial(f);
        s.Shadow = new MeshInstance3D
        {
            Name = "Shadow", Mesh = new PlaneMesh { Size = f.Shadow }, MaterialOverride = shadowMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = new Vector3(0, 0.006f, 0),
        };
        s.Pivot.AddChild(s.Shadow);
        _world.AddChild(s.Pivot);
        s.ShownPaint = -1;
        s.ShownReady = s.Ready;
    }

    /// <summary>A car on the board: its model, the union of its projected bounds over the sweep (u: screen right, v: screen up; metres, the
    /// tyres on y = 0), how far its model reaches below its origin, and its contact shadow size.</summary>
    private sealed record CarFit(RallyKartModel Model, Rect2 Bounds, float Bottom, Vector2 Shadow);

    private static CarFit FitOf(int car)
    {
        car = Math.Clamp(car, 0, 5);
        if (Fits.TryGetValue(car, out var f)) return f;
        double t0 = Log.Now;
        var m = RallyKartModels.Get(car);
        f = Measure(m);
        Log.Info("pick", $"pick karts: car {car} ready in {(Log.Now - t0) * 1000:0} ms, sweep bounds {f.Bounds}, footprint {f.Shadow / new Vector2(1.15f, 1.10f)}, hubs {string.Join(" ", Array.ConvertAll(m.Wheels, w => $"({w.Hub.X:0.00},{w.Hub.Z:0.00})"))}");
        return Fits[car] = f;
    }

    /// <summary>
    /// The union of the kart's projected bounds over its sweep (38° to 70°, every degree): the camera fit, so the kart never seems to breathe.
    /// Uses the real vertices (body and the four wheels at their hubs); also measures the floor (bottom of the tyres) and the shadow size.
    /// </summary>
    private static CarFit Measure(RallyKartModel m)
    {
        var boxes = new List<Aabb>();
        if (m.BodyNear is not null)
        {
            boxes.Add(m.BodyNear.GetAabb());
            foreach (var w in m.Wheels) { var b = w.Mesh.GetAabb(); b.Position += w.Hub; boxes.Add(b); }
        }
        else boxes.Add(m.Body.GetAabb());
        var all = boxes[0];
        foreach (var b in boxes) all = all.Merge(b);
        float bottomY = all.Position.Y;
        var shadow = new Vector2(all.Size.X * 1.15f, all.Size.Z * 1.10f);
        // the real vertices (a box's corners overshoot the rounded body by a lot): every 3rd one of the body, all of the wheels
        var pts = new List<Vector3>();
        void Add(Mesh mesh, Vector3 at, int step)
        {
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                if (mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].As<Vector3[]>() is not { } vs) continue;
                for (int i = 0; i < vs.Length; i += step) pts.Add(vs[i] + at - new Vector3(0, bottomY, 0));
            }
        }
        if (m.BodyNear is not null) { Add(m.BodyNear, Vector3.Zero, 3); foreach (var w in m.Wheels) Add(w.Mesh, w.Hub, 2); }
        else Add(m.Body, Vector3.Zero, 3);
        float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
        for (int deg = (int)(HeroYaw - Sweep); deg <= (int)(HeroYaw + Sweep); deg++)
        {
            var basis = new Basis(Vector3.Up, Mathf.DegToRad(deg));
            var ru = basis.Inverse() * Right; var rv = basis.Inverse() * Up;      // project without turning every point
            foreach (var p in pts)
            {
                float u = p.Dot(ru), v = p.Dot(rv);
                if (u < minU) minU = u; if (u > maxU) maxU = u; if (v < minV) minV = v; if (v > maxV) maxV = v;
            }
        }
        return new CarFit(m, new Rect2(minU, minV, maxU - minU, maxV - minV), bottomY, shadow);
    }

    private static ShaderMaterial ShadowMaterial(CarFit f)
    {
        var m = f.Model;
        var sh = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
                uniform vec3 shadow_color : source_color = vec3(0.286, 0.2, 0.2);
                uniform vec2 size = vec2(1.65, 2.65);
                uniform vec4 wheels_a = vec4(0.0);
                uniform vec4 wheels_b = vec4(0.0);
                uniform float wheel_count = 0.0;
                instance uniform float fade = 1.0;
                float contact(vec2 p, vec2 c) {
                    vec2 q = (p - c) / vec2(0.135, 0.21);
                    return exp(-2.2 * dot(q, q));
                }
                void fragment() {
                    vec2 q = (UV - vec2(0.5)) * 2.0;
                    float r2 = dot(q, q);
                    float a = 0.205 * exp(-2.7 * r2) * (1.0 - smoothstep(0.60, 1.0, r2));
                    if (wheel_count > 3.5) {
                        vec2 p = (UV - vec2(0.5)) * size;
                        float w = contact(p, wheels_a.xy) + contact(p, wheels_a.zw) + contact(p, wheels_b.xy) + contact(p, wheels_b.zw);
                        a = min(0.29, a + 0.12 * min(1.0, w));
                    }
                    ALBEDO = shadow_color;
                    ALPHA = a * fade;
                }
                """,
        };
        var mat = new ShaderMaterial { Shader = sh };
        mat.SetShaderParameter("shadow_color", new Color("493333"));
        mat.SetShaderParameter("size", f.Shadow);
        if (m.Wheels.Length == 4)
        {
            // PlaneMesh UV: u along +X, v along +Z
            Vector2 W(int i) => new(m.Wheels[i].Hub.X, m.Wheels[i].Hub.Z);
            mat.SetShaderParameter("wheels_a", new Vector4(W(0).X, W(0).Y, W(1).X, W(1).Y));
            mat.SetShaderParameter("wheels_b", new Vector4(W(2).X, W(2).Y, W(3).X, W(3).Y));
            mat.SetShaderParameter("wheel_count", 4f);
        }
        return mat;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized) _dirty = true;
    }

    public override void _Process(double delta)
    {
        _t += delta;
        _sinceFrame += delta;
        foreach (var s in _slots.Values)
            if (!Fits.ContainsKey(Math.Clamp(s.Car, 0, 5))) { FitOf(s.Car); Refresh(); break; }      // one car a frame
        if (_vp is null || _union is not { } bounds || Size.X < 4 || Size.Y < 4) return;
        var px = new Vector2I(Math.Clamp((int)(Size.X * Supersample), 16, 3200), Math.Clamp((int)(Size.Y * Supersample), 16, 2000));
        if (_vp.Size != px) { _vp.Size = px; _dirty = true; }

        // the fit: the sweep's bounds into 90 % of the area's width and 86 % of its height, 2 px kept clear
        if (_area.X > 8 && _area.Y > 8)
        {
            float aw = Math.Max(4, _area.X - 4), ah = Math.Max(4, _area.Y - 4);
            float size = Math.Max(bounds.Size.Y / 0.86f, bounds.Size.X / (0.90f * aw / ah));
            _mpp = size / ah;
        }
        _cam.Size = Size.Y * _mpp;

        bool moving = false;
        float sweep = HeroYaw + Sweep * Mathf.Sin(Mathf.Tau * (float)(_t / Period));
        foreach (var s in _slots.Values)
        {
            if (s.BuiltCar < 0) continue;              // its car is still loading
            if (s.Ready != s.ShownReady)
            {
                s.ShownReady = s.Ready;
                if (s.Ready) { s.ReadyAt = _t; s.YawAtReady = s.Yaw; } else { s.UnreadyAt = _t; s.YawAtUnready = s.Yaw; }
            }
            if (s.Paint != s.ShownPaint)
            {
                if (s.ShownPaint >= 0) s.ChangedAt = _t;
                s.ShownPaint = s.Paint;
                foreach (var mi in s.Painted)
                {
                    mi.SetInstanceShaderParameter("color", Mg.SlotColor(s.Paint));
                    mi.SetInstanceShaderParameter("color2", Mg.SlotColor2(s.Paint));
                    mi.SetInstanceShaderParameter("pattern", (float)Mg.SlotTone(s.Paint));
                }
                _dirty = true;
            }
            // yaw: the shared sweep; ready eases to the hero angle (380 ms cubic out) and stays; unready blends back into the sweep (450 ms)
            float yaw;
            if (s.Ready)
            {
                float u = Math.Clamp((float)(_t - s.ReadyAt) / 0.38f, 0, 1);
                float e = 1 - (1 - u) * (1 - u) * (1 - u);
                yaw = Mathf.Lerp(s.YawAtReady, HeroYaw, e);
                if (u < 1) moving = true;
            }
            else
            {
                float u = Math.Clamp((float)(_t - s.UnreadyAt) / 0.45f, 0, 1);
                float e = u * u * (3 - 2 * u);
                yaw = Mathf.Lerp(s.YawAtUnready, sweep, e);
                moving = true;
            }
            s.Yaw = yaw;
            // a paint change: a 220 ms lift and settle (no pitch on tiny karts)
            float bump = 0;
            double since = _t - s.ChangedAt;
            if (since < 0.22) { bump = Mathf.Sin(Mathf.Pi * (float)(since / 0.22)); moving = true; }
            bool tiny = _area.Y < 55;
            s.Visual.Position = Vector3.Up * (tiny ? _mpp * bump : 0.045f * bump);
            s.Visual.RotationDegrees = new Vector3(tiny ? 0 : -1.8f * bump, 0, 0);
            s.Shadow.SetInstanceShaderParameter("fade", 1f - 0.15f * bump);
            if (s.Pivot.Visible != s.Shown) { s.Pivot.Visible = s.Shown; _dirty = true; }

            // the place: the card's kart area centre (the card's scale about its own centre), the sweep's bounds centred in it, 2 % of the height high
            var c = s.CardCentre + (s.Centre - s.CardCentre) * s.K;
            float ah = Math.Max(4, _area.Y - 4);
            var own = FitOf(s.Car).Bounds;            // each car centred on its own bounds, at the board's common scale
            float u0 = (c.X - Size.X / 2) * _mpp - own.GetCenter().X * s.K;
            float v0 = (Size.Y / 2 - c.Y) * _mpp - own.GetCenter().Y * s.K + 0.02f * ah * _mpp * s.K;
            s.Pivot.Transform = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(yaw)).Scaled(Vector3.One * s.K), Right * u0 + Up * v0);
        }
        if ((moving || _dirty) && _sinceFrame >= FrameStep)
        {
            _sinceFrame = 0;
            _dirty = false;
            _vp.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        }
    }
}
