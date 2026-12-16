using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Rally;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Jingle Rally 叮噹飆車 on the TV (KART_BROADCAST_PLAN 2.2): the race as a broadcast. The track is built from the track data the sim
/// drives on (<see cref="RallyTrackScene"/>), the karts are the six Blender cars (or primitives) in the player's slot colour with the
/// shared name tag, and an automatic director (<see cref="RallyShotDirector"/>) cuts between the leader, the closest fight, a helicopter
/// view, crashes and the finish line, with the standings tower, the live map, the lap pill and a ticker of calls. With 1 to 4 humans
/// (setting <c>rallySplitScreen</c>) the TV shows their chase cameras in a <see cref="SplitScreenGrid"/> instead.
/// Sim to Godot: x, y, z are used as they are (X right, Z down on the map, Y up); heading 0 = north (-Z), clockwise positive.
/// </summary>
[MinigameView("rally")]
public partial class RallyView : MgView
{
    // ---- one kart on screen
    private sealed class K
    {
        public int Id, Index, Seat, Paint;
        public string Name = "";
        public bool Human, WarnedPos;
        public MgChibi? Driver;
        public float YawPrev, Lean;
        public int DriverMood = -1;
        public Node3D Root = null!, Balloon = null!;
        public MeshInstance3D Body = null!;
        public KartRig Rig = null!;
        public RallySurface Surf;
        public float Slip, CamDist;
        public int PrevState;
        public float SkSpeed, SkBrakeT, SkDriftT;
        public bool SkSeen;
        public readonly bool[] SkHasW = new bool[4];
        public readonly Vector3[] SkLast = new Vector3[4];
        public readonly bool[] RutHasW = new bool[2];
        public readonly Vector3[] RutLast = new Vector3[2];
        public readonly float[] Acc = new float[4], AccD = new float[4], AccG = new float[4], AccM = new float[4];
        public RallyKart A, B;           // A, B: the states around the render tick (B is the newest until the first draw)
        public readonly MgTrack<RallyKart> Hist = new();
        public bool Has;
        public Vector3 Pos, Fwd = new(0, 0, -1), Exhaust;
        public float Yaw, Pitch, Speed, Progress, Tumble;
        public readonly BodyBounce Bounce = new();
        public float VisPitch = float.NaN, VisRoll, PitchV, RollV;       // the body tilt spring (TiltSpring)
        public int State, Place = 1, Lap = 1, Tier, Car;
        public bool Boost, Ghost;
        public int Seg = -1;
        public float RelS;
        public double DustAt, SparkAt, FlameAt;
        /// <summary>What fired the current boost (the look of its flames, streaks and burst), when, and the emitters' clocks.</summary>
        public RallyBoostFx.Src BoostSrc;
        public double BoostSrcAt = -10, StreakAt, SprayAt, BoostOnAt = -10, BoostOffAt = -10;
        public bool WasBoost;
        public RallyKartModel Model = null!;
        public float FinishTime;
        public bool WrongWay;
    }

    private sealed class Cell
    {
        public K Kart = null!;
        public Camera3D Cam = null!;
        public RallyCellHud Hud = null!;
        public Vector3 Pos, Look;
        public float Yaw, BaseY = float.NaN, Recover;
        public readonly PartyElephant.Game.Highlights.HeadingFollower Head = new();
        public bool Placed;
        public TagLayer Tags = null!;
        public RallySpeedLines? Lines;
    }

    private sealed class TagLayer
    {
        public Control Parent = null!;
        public Camera3D Cam = null!;
        public readonly Dictionary<int, MgNameTag> Tags = new();
    }

    // ---- scene
    private readonly List<K> _list = new();
    private readonly Dictionary<int, K> _byId = new();
    private Node3D _world = null!;
    private SplitScreenGrid? _grid;
    private bool _split;
    private Camera3D _cam = null!;
    private RallyHud _hud = null!;
    private RallyTrackScene? _scene;
    private RallyTrackModel? _model;
    private MultiMeshInstance3D _shadows = null!;
    private MeshInstance3D _sky = null!;
    private readonly List<Cell> _cells = new();
    private TagLayer? _bcastTags;
    private ColorRect _wipe = null!;
    private StandardMaterial3D[] _lamps = [];
    private RallyAtmosphere? _atmos;
    private RallyPerf? _perf;
    private RallyFrame? _prev, _cur;
    private float _alpha;

    // ---- broadcast camera
    private readonly RallyShotDirector _dir = new();
    private Vector3 _cPos, _cLook;
    private float _cFov = 55, _cutFlash, _camYaw = float.NaN, _chaseY = float.NaN;

    /// <summary>The point a follow camera is mounted on: the kart's own ground-plane position (rigid, so the kart never surges or drops back
    /// in the frame) with a smoothed height, so bumps and landings don't jolt the picture.</summary>
    private Vector3 ChaseMount(Vector3 p, bool cut, double dt, int slot = 0)
    {
        if (!OldCam) return AlphaBeta(p, cut, dt, slot);       // the live picture smooths the height itself (StabilizeY)
        _chaseY = cut || float.IsNaN(_chaseY) ? p.Y : Mathf.Clamp(Mathf.Lerp(_chaseY, p.Y, Mg.Damp(7, dt)), p.Y - 1.2f, p.Y + 1.2f);
        return new Vector3(p.X, _chaseY, p.Z);
    }
    private bool _camPlaced;
    private Vector3 _cvOff, _ovFocus;
    private static float Hd(PartyElephant.Game.Highlights.HeadingFollower f, int id, Vector3 p, float yaw, float rate, bool hold, double dt) => f.Follow(id, new System.Numerics.Vector3(p.X, p.Y, p.Z), yaw, rate, hold, dt);
    private readonly PartyElephant.Game.Highlights.HeadingFollower _hdLead = new(), _hdBattle = new(), _hdOv = new(), _hdGuard = new();
    private readonly Dictionary<int, (Vector3 P, Vector3 V, ulong Frame)> _ab = new();

    /// <summary>
    /// Alpha-beta (position + velocity) filter for the mount point: no lag at constant velocity (so the follow distance stays fixed), and contact-resolution or
    /// interpolation noise in the kart position is removed. One state per call site; reset on cuts, teleports (over 4 m off the prediction) and long gaps.
    /// </summary>
    private Vector3 AlphaBeta(Vector3 z, bool cut, double dt, int slot)
    {
        ulong fr = Engine.GetProcessFrames();
        if (!_ab.TryGetValue(slot, out var st) || cut || dt > 0.25 || dt < 1e-5 || (st.P + st.V * (float)dt - z).Length() > 4f || st.Frame + 2 < fr)
        { _ab[slot] = (z, Vector3.Zero, fr); return z; }
        float h = (float)dt;
        var pred = st.P + st.V * h;
        var r = z - pred;
        var p = pred + r * 0.55f;
        var v = st.V + r * (0.12f / h);
        _ab[slot] = (p, v, fr);
        return p;
    }
    private bool _lastLapShown, _lastCallShown;
    private readonly PartyElephant.Game.Pop.RallyMusicLogic _rmusic = new();

    private void RallyMusicCue(string? sting)
    {
        if (Practice) return;
        if (sting is not null) Mg.Sting(sting, -2);
        if (_rmusic.FinalLap) Mg.MusicIntensity(true, 1.2f);
    }
    private readonly Dictionary<int, int> _placeOwner = new();
    private PartyElephant.Game.Minigames.Shared.SantaFlyover? _santa;     // Santa's flyover (game/src/Minigames/Shared/SantaFlyover.cs)
    private double _confettiAt;

    protected override int ParticleCapacity => 2600;
    protected override Camera3D? SharedCamera => _split ? null : _cam;

    // ------------------------------------------------------------------ build

    protected override void Build()
    {
        KartSeeThrough.Clear();
        KartSeeThrough.Register(Fx);
        Fx.UseAtlas();       // the Blender-rendered sprites (snow volumes, real sparkles, feathers, chips...) for every rally effect
        Mg.Music("rally");
        int humans = Participants.Count(p => !p.IsBot);
        int splitBots = Math.Clamp(Args.Int("rally-split-bots") ?? 0, 0, 4);       // dev: split-screen cells that follow bots (the chase-camera look in autoplay)
        if (splitBots > 0) humans = splitBots;
        _split = (Session.Settings.RallySplitScreen || splitBots > 0) && humans is >= 1 and <= 4;
        _world = new Node3D { Name = "RallyWorld" };
        _sky = Mg.SkyDome(1400, Mg.Mat("mg_sky", ("horizon", -0.08f), ("aurora", 0f), ("stars", 0f)));
        _world.AddChild(_sky);
        _cam = new Camera3D { Name = "Camera", Fov = 55, Near = 0.4f, Far = 3200, Current = !_split };
        _hud = new RallyHud { ShowMap = true, TotalKarts = N };

        if (_split)
        {
            _grid = new SplitScreenGrid { Name = "RallyGrid", Gap = 6, Background = Mg.Ink };
            Hud2D.AddChild(_grid);
            _grid.Setup(humans);
            _grid.WorldRoot.AddChild(_world);
            Hud2D.AddChild(_hud);
            _hud.ShowMap = false; _hud.Compact = true;   // the cells carry place and lap
        }
        else
        {
            AddChild(_world);
            _world.AddChild(_cam);
            Hud2D.AddChild(_hud);
        }
        HlBuild();
        _wipe = new ColorRect { Color = new Color(1, 1, 1, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        _wipe.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Hud2D.AddChild(_wipe);
        _bcastTags = new TagLayer { Parent = Hud2D, Cam = _cam };
        if (!_split) _bcastLines = LinesUnder(Hud2D, _hud);
        _world.AddChild(Fx);
        _cPos = new Vector3(0, 40, 60);
        _cLook = Vector3.Zero;
        Log.Info("rally", $"view: {N} karts, {(_split ? $"split screen ({humans} humans)" : "broadcast director")}, practice={Practice}");
    }

    /// <summary>Builds the track and the karts from the first frame (it names the track and the variant).</summary>
    private void EnsureScene(RallyFrame f)
    {
        if (_scene is not null) return;
        double t0 = Log.Now;
        var track = RallyTracks.ForFrame(f.Trk, f.Mir);
        _model = RallyTracks.Model(track, false);
        var tod = TimeOfDayOf(f);         // RallyView.Dusk.cs: day, sunset run or night (and the debug switches)
        bool night = tod == PartyElephant.Core.RallyTimeOfDay.Night;
        _scene = new RallyTrackScene(_model, night, N);
        _world.AddChild(_scene.Root);
        LooseInit();                 // the loose props at their sim poses (RallyView.Loose.cs)
        _scene.UpdateLanguage();
        _atmos = new RallyAtmosphere(_scene, tod);
        _atmos.Attach(_world);
        _atmos.Apply(_cam);
        _sky.MaterialOverride = _atmos.SkyMaterial();
        if (Args.Has("rally-perf")) _perf = new RallyPerf(GetViewport());
        TourStart();
        SpotsStart();
        Log.Info("rally", $"track '{f.Trk}' mirrored={f.Mir} night={f.Night} time={tod}: model + mesh in {(Log.Now - t0) * 1000:0} ms");

        _shadows = Mg.Multi(Mg.GroundQuad(), N, Mg.Flat(new Color(Mg.Ink, 0.34f), soft: 0.6f), "Shadows");
        _world.AddChild(_shadows);

        // start lights on the gantry
        _lamps = new StandardMaterial3D[3];
        for (int i = 0; i < 3; i++)
        {
            var p = _model.PositionAt(_model.StartS, (i - 1) * 2.6f);
            _lamps[i] = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color("2A2140") };
            _world.AddChild(new MeshInstance3D
            {
                Name = "Lamp" + i, Mesh = new SphereMesh { Radius = 0.7f, Height = 1.4f, RadialSegments = 14, Rings = 8 }, MaterialOverride = _lamps[i],
                Position = new Vector3(p.X, p.Y + 5.2f, p.Z), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        // karts
        var slotMat = Mg.Mat("mg_slot");
        var kartMat = Mg.Mat("rally_kart");
        var hullMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color("3A2348") };
        var stringMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Mg.Cream };
        var balloonMesh = new SphereMesh { Radius = 1.1f, Height = 1.5f, RadialSegments = 16, Rings = 8 };
        var stringMesh = new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.03f, Height = 3.1f, RadialSegments = 4 };
        for (int i = 0; i < N; i++)
        {
            var p = Participants[i];
            var rk = f.K.FirstOrDefault(x => x.Id == p.Id);
            int car = rk.Id == p.Id ? rk.Car : 0;
            var model = RallyKartModels.Get(car);
            var k = new K { Id = p.Id, Index = i, Seat = Seat(i), Name = p.Name, Human = !p.IsBot, Car = car, Model = model };
            k.Paint = rk.Id == p.Id && rk.Pa is >= 0 and < 36 ? rk.Pa : k.Seat;      // the kart paint picked before practice (the body; tags, badges, map and standings keep the seat colour)
            k.Root = new Node3D { Name = "Kart" + i };
            k.Rig = BuildKartRig(k.Root, model, k.Paint, 1, kartMat, slotMat, hullMat);
            var rig0 = k.Rig; rig0.Ground = (x, z, y) => DrawnGround(rig0, x, z, y);
            k.Body = k.Rig.Body;
            // the driver: the player's own avatar sits in the seat (shoulders and head above the cockpit rim, legs hidden in the cab)
            if (!Args.Has("rally-no-drivers"))
            {
                k.Driver = MgChibi.Create(p.AvatarId, i, 0f, emotes: false);
                k.Driver.Scale = Vector3.One * DriverSize(model);
                k.Driver.Position = DriverSpot(model, car);
                k.Driver.Rotation = new Vector3(0, Mathf.Pi, 0);
                k.Driver.Base("hold");
                k.Root.AddChild(k.Driver);
            }
            // the balloon of the elf that carries a fallen kart back
            k.Balloon = new Node3D { Name = "Balloon", Visible = false };
            var bm = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Mg.SlotColor(k.Paint) };
            k.Balloon.AddChild(new MeshInstance3D { Mesh = balloonMesh, MaterialOverride = bm, Position = new Vector3(0, 4.6f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            k.Balloon.AddChild(new MeshInstance3D { Mesh = stringMesh, MaterialOverride = stringMat, Position = new Vector3(0, 2.4f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            k.Root.AddChild(k.Balloon);
            _world.AddChild(k.Root);
            // on the grid until the first real position arrives
            var (gs, gd) = _model.GridSlot(i);
            var gp = _model.PositionAt(gs, gd);
            k.Pos = new Vector3(gp.X, gp.Y, gp.Z);
            k.Yaw = Mathf.Atan2(gp.Tx, -gp.Tz);
            _list.Add(k);
            _byId[k.Id] = k;
        }

        // minimap data
        var pts = new List<Vector2>();
        for (int i = 0; i < _model.Count; i += 3) pts.Add(new Vector2(_model.X[i], _model.Z[i]));
        _hud.Track = pts.ToArray();
        _hud.BoundsMin = _scene.Min; _hud.BoundsMax = _scene.Max;
        _hud.Laps = f.Laps;

        if (_split) BuildCells(f);
        DuskStart(tod);
        _santa =new PartyElephant.Game.Minigames.Shared.SantaFlyover(Fx, LiveLayer, "rally", 1.7f); _world.AddChild(_santa);
        HlSceneReady();
        Log.Info("rally", $"scene ready in {(Log.Now - t0) * 1000:0} ms: {_scene.Root.GetChildCount()} track nodes, {N} karts");
    }

    private void BuildCells(RallyFrame f)
    {
        var humans = Args.Int("rally-split-bots") is > 0 and var sb ? _list.Take(Math.Min(4, sb)).ToList() : _list.Where(k => k.Human).Take(4).ToList();
        for (int i = 0; i < humans.Count; i++)
        {
            var cam = new Camera3D { Name = "Cam" + i, Fov = 62, Near = 0.4f, Far = 3200 };
            _atmos?.Apply(cam);
            _grid!.SetCamera(i, cam);
            var hud = new RallyCellHud { PlayerName = humans[i].Name, Seat = humans[i].Seat, Laps = f.Laps };
            _grid.CellOverlay(i).AddChild(hud);
            var layer = new TagLayer { Parent = _grid.CellOverlay(i), Cam = cam };
            _cells.Add(new Cell { Kart = humans[i], Cam = cam, Hud = hud, Tags = layer, Lines = LinesUnder(_grid.CellOverlay(i), hud) });
        }
    }

    // ------------------------------------------------------------------ frames

    protected override void OnSimFrame(JsonElement frame)
    {
        Clock.Buffered = true;
        var f = Frame<RallyFrame>(frame);
        if (f is null || f.K is null || f.K.Length == 0) return;
        EnsureScene(f);
        if (Clock.OnFrame(f.T))
        {
            _prev = _cur ?? f;
            _cur = f;
            HlRecord(f);
            ItemsRecord(f);            // the items in play and the kart effects (RallyView.Items.cs)
            LooseRecord(f);            // the loose props (RallyView.Loose.cs)
            _placeOwner.Clear();
            foreach (var k in _list) _placeOwner[k.Place] = k.Id;       // the standings before this frame
            foreach (var rk in f.K)
            {
                if (!_byId.TryGetValue(rk.Id, out var k)) continue;
                if (!k.Has) { k.A = rk; k.Has = true; } else k.A = k.B;
                k.B = rk;
                k.Hist.Push(f.T, rk);
                k.Place = Math.Max(1, rk.Pl); k.Lap = Math.Max(1, rk.Lp); k.State = rk.S; k.Tier = rk.Dt; k.Boost = rk.Bo != 0; k.Car = rk.Car;
                k.Ghost = rk.Gh != 0; k.FinishTime = rk.Ft;
            }
        }
        _santa?.Frame(f.Sa);
        foreach (var e in Events.Take(f.Ev)) OnEvent(e, f);
    }

    private K? Find(int id) => id >= 0 && _byId.TryGetValue(id, out var k) ? k : null;

    private void OnEvent(FrameEvent e, RallyFrame f)
    {
        HlOnEvent(e, f);
        ItemsOnEvent(e, f);
        LooseOnEvent(e);
        BoostOnEvent(e);
        var k = Find(e.P);
        var up = Vector3.Up;
        float v = e.V ?? 0;
        if (OnTalentEvent(e, k)) return;
        switch (e.K)
        {
            case "end":
                if (MarkEnded()) { Log.Info("rally", "race over"); RequestGameOver(); }
                break;
            case "crash":
                if (k is null) break;
                Fx.Hit(k.Pos + up * 0.8f, 0.9f + Math.Min(v, 20) / 25f, 5);
                if (Near(k.Pos, 120)) KartFireSmoke.Of(Fx).Crash(k.Pos + up * 0.6f, v);
                k.Bounce.Kick(-Math.Min(v, 20f) * 0.06f, -Math.Min(v, 20f) * 0.05f, Fx.Rand(-0.6f, 0.6f));
                if (Near(k.Pos, 70)) Mg.Sfx("bump", -4, 0.9f, 0.1);
                if (Near(k.Pos, 40)) Shake(Math.Clamp(v / 24f, 0.1f, 0.5f));
                if (v >= 14) HlFlare(k.Pos + up, 0.7f);
                if (v >= 14 && (k.Place <= 5 || N <= 12)) Callout(I18n.T("mgScenes.rally.crash", ("a", k.Name)), Mg.Red, k.Seat, Ui.Icons3D.Ref.Event("crash"));
                break;
            case "gift":
                if (k is not null && _scene.TakeGift(k.Pos) is { } gc && Near(gc, 90))
                {
                    Fx.Sparks(gc + up * 1.0f, Mg.Gold, 14, 4f, 0.2f, 0.6f);
                    Fx.Puff(gc + up * 0.6f, 0.8f, 5, new Color("F2FBFF"));
                }
                break;
            // the critters (RallyCritters): a hit (v = the element kind), a close dodge, a herd or thrower about to go, the yeti's roar
            case "hazard":
                if (k is null) break;
                {
                    bool slow = (int)v is (int)RallyElementKind.PenguinParade or (int)RallyElementKind.ToySoldiers;
                    if ((int)v == (int)RallyElementKind.Yeti) { if (Near(k.Pos, 70)) Fx.Puff(k.Pos + up * 0.4f, 1.1f, 6, new Color("F2FBFF")); break; }
                    k.Bounce.Kick(slow ? -0.25f : -0.6f, slow ? 0.1f : 0.25f, Fx.Rand(-0.8f, 0.8f));
                    if (Near(k.Pos, 90)) CritterHitFx(k, (int)v);
                    if (Near(k.Pos, 70)) Mg.Sfx(slow ? "boing" : "obstacle_hit", -6, slow ? 1.3f : 1f, 0.12);
                }
                break;
            case "dodge":
                if (k is not null && Near(k.Pos, 60)) { Fx.Sparks(k.Pos + up * 0.8f, Mg.Gold, 5, 3f, 0.14f, 0.35f); Mg.Sfx("near_miss", -10, 1f, 0.4); }
                break;
            case "critter":           // a herd gathers or a thrower winds up: no warning any more, the critters simply cross
                break;
            case "knock":             // a kart (or its item) knocked a critter flying: a thump (the reaction's own effects come from the scene)
                KnockShotStart(k, (int)v);
                if (k is not null && Near(k.Pos, 70)) Mg.Sfx((int)v is (int)RallyElementKind.PenguinParade or (int)RallyElementKind.ToySoldiers or (int)RallyElementKind.ElfThrower ? "boing" : "bump_big", -8, Fx.Rand(0.9f, 1.15f), 0.1);
                break;
            case "roar":
                if (k is not null && Near(k.Pos, 120)) { Mg.Sfx("danger_freeze", -6, 0.6f, 1.5); if (Near(k.Pos, 50)) Shake(0.25f); }
                break;
            case "bump":
                if (k is not null) k.Bounce.Kick(-Math.Min(v, 12f) * 0.04f, 0f, Fx.Rand(-0.5f, 0.5f));
                if (k is not null && v >= 6 && Near(k.Pos, 50)) { Fx.Sparks(k.Pos + up * 0.8f, Mg.Gold, 3, 3f, 0.14f, 0.3f); Mg.Sfx("bump", -9, 1.2f, 0.12); }
                break;
            case "boost":
                if (k is not null && v >= 1 && Near(k.Pos, 80)) { Fx.Sparks(k.Pos + up * 0.6f, TierColor((int)v), 8 + 4 * (int)v, 5f, 0.2f, 0.5f); Mg.Sfx("dash_whoosh", -9, 1f + 0.1f * v, 0.15); KartFireSmoke.Of(Fx).Backfire(k.Exhaust, -k.Fwd, k.Fwd * k.Speed); }
                break;
            case "landHard":
                k?.Bounce.Kick(-0.7f, 0.3f);
                if (k is not null && Near(k.Pos, 80)) { Fx.Puff(k.Pos + up * 0.2f, 0.9f, 6, new Color("F2FBFF")); Mg.Sfx("boing", -9, 0.8f, 0.15); }
                break;
            case "fell":
                if (k is null) break;
                Fx.Puff(k.Pos, 1.4f, 8, Mg.IceLight);
                if (k.Place <= 5 || N <= 12) Callout(I18n.T("mgScenes.rally.fellOff", ("a", k.Name)), Mg.Tangerine, k.Seat, Ui.Icons3D.Ref.Event("fall"));
                break;
            case "respawn":
                if (k is not null) Fx.Sparks(k.Pos + up * 0.6f, Mg.Gold, 8, 3f, 0.2f, 0.6f);
                break;
            case "lap":
                if (k is not null && k.Place == 1 && v >= 1) RallyMusicCue(_rmusic.OnLeaderLap((int)v + 1, f.Laps));
                if (k is not null && (k.Place == 1 || N <= 6) && v >= 1 && v < f.Laps) Callout(I18n.T("mgScenes.rally.lapStart", ("a", k.Name), ("n", (int)v + 1)), Mg.Ice, k.Seat);
                break;
            case "lastLap":
                RallyMusicCue(_rmusic.OnLeaderLap(f.Laps, f.Laps));
                if (!_lastLapShown) { _lastLapShown = true; Callout(I18n.T("mgScenes.rally.lastLap"), Mg.Gold); Mg.Sfx("timer_warning", -4, 1f, 1.0); }
                break;
            case "overtake":
                if (k is not null && (v <= 5 || N <= 12))
                {
                    _placeOwner.TryGetValue((int)v, out int victim);
                    var other = Find(victim);
                    if (other is not null && other.Id != k.Id)
                        Callout(I18n.T("mgScenes.rally.passes", ("a", k.Name), ("b", other.Name)), v == 1 ? Mg.Gold : Mg.Cream, k.Seat, Ui.Icons3D.Ref.Event(v == 1 ? "leadChange" : "overtake"));
                }
                break;
            case "finish":
                if (k is not null && (int)v == 1) { RallyMusicCue(_rmusic.OnFinish(1)); CelebStart(k); }
                if (k is null) break;
                if (v <= 3 || N <= 8)
                {
                    Callout(I18n.T("mgScenes.rally.finishPlace", ("a", k.Name), ("n", (int)v)), v == 1 ? Mg.Gold : Mg.Pine, k.Seat, Ui.Icons3D.Ref.Event("finish"));
                    if (_scene is not null) Fx.Confetti(_scene.StartPos + new Vector3(0, 4, 0), v == 1 ? 44 : 20, 6.5f, 0.7f);
                    Mg.Sfx(v == 1 ? "cheer_big" : "cheer_small", -4, 1f, 0.5);
                }
                break;
            case "santaStart": case "giftDrop": case "santaEnd": case "santaGift":
                _santa?.Event(e.K, v, k?.Pos);
                if (e.K == "santaStart") { Callout(I18n.T("mgScenes.rally.santa"), Mg.Gold); if (!_split && _rd.Busy && _rd.Info is { Reel: false }) _rd.Skip(); }   // the live sky shot wins over a replay
                break;
            case "win":
                // the race is decided: the victory lap starts (a quick return to the winner when its celebration was a while ago)
                if (k is not null && !Practice) { _winId = k.Id; if (Age - _celebAt > 12) CelebStart(k); }
                break;
            case "lightsOn":          // a sunset run's lamps come on (the rest of the race is a night race)
                Callout(I18n.T("mgScenes.rally.lightsOn"), Mg.Gold);
                break;
            case "lastCall":
                if (!_lastCallShown && k is not null)
                {
                    _lastCallShown = true;
                    Callout(I18n.T("mgScenes.rally.lastCall", ("a", k.Name)), Mg.Red, k.Seat);
                    Mg.Sfx("timer_warning", -2, 1f, 1.0);
                }
                break;
        }
    }

    private void Callout(string text, Color c, int seat = -1, Ui.Icons3D.Ref? icon = null) { if (!Practice) _hud.Call(text, c, seat, icon); }

    private static Color TierColor(int tier) => tier switch { 1 => Mg.Ice, 2 => Mg.Gold, _ => Mg.Red.Lightened(0.1f) };

    /// <summary>True when the point is within <paramref name="range"/> of a camera that is looking (the broadcast camera or a split cell).</summary>
    private bool Near(Vector3 p, float range)
    {
        if (_split) { foreach (var c in _cells) if ((c.Cam.GlobalPosition - p).Length() < range) return true; return false; }
        return (_cam.GlobalPosition - p).Length() < range;
    }

    // ------------------------------------------------------------------ per display frame

    protected override void Draw(double dt)
    {
        if (_scene is null || _model is null || _cur is null) return;
        var f = _cur;
        _alpha = Mathf.Clamp(Clock.Alpha(_prev!.T, f.T), 0, 1.15f);
        bool started = f.Tm > 0.03f;

        Interpolate(dt);
        CelebUpdate(dt);
        UpdateShadows();
        GroundCheck();
        _scene.ApplyBoxDown(BoxIb(f), Age, Fx);
        _scene.AnimateBoxes(Age);
        _scene.SetCritterKnocks(f.Cr, f.T / 60f);
        _scene.UpdateElements((float)(Clock.RenderTick / 60.0));
        CritterReactionFx();
        LooseDraw();
        UpdateLamps(f);
        var order = _list.OrderBy(k => k.Place).ToList();

        if (_split) SplitCameras(dt);
        else
        {
            HlUpdate(dt, f, started);
            BroadcastCamera(dt, started, BuildDirKarts(), f);
            HlReplayCamera(dt);
            HlPipCamera(dt);
            LensCheck();
            HlSide();
        }

        TourUpdate();
        BoxShotsUpdate();
        CritterShotsUpdate();
        KnockShotsUpdate();
        SpotsUpdate(started);
        LooseShotsUpdate(started);        // dev: --rally-propshots (RallyView.Loose.cs)
        DuskUpdate(dt);
        CarShotsUpdate(started);
        MomentShotsUpdate(started);
        _atmos?.Update(_split && _cells.Count > 0 ? _cells[0].Cam.GlobalPosition : _cam.GlobalPosition, Age);
        _perf?.Tick(dt);
        UpdateEffects();
        BoostStep(dt);
        ItemsDraw(dt);             // items, item effects on the karts, their replays (RallyView.Items.cs)
        UpdateTalents(dt);
        UpdateSpray(dt);
        UpdateSkids(dt);
        UpdateHud(f, order, started);
        _santa?.Update(dt, Clock.RenderTick, _split ? null : _cam, !_split && !_rd.Busy && !Ended && !ItemShotsOn);
        _santa?.Fade(_split ? _cells.Select(c => c.Cam.GlobalPosition).ToList() : [_cam.GlobalPosition], _split ? _cells.Select(c => c.Look).ToList() : [_cAim], dt);
        UpdateTags(dt);
        // the sky follows whichever camera looks (it is huge: only the horizon matters)
        _sky.GlobalPosition = _split && _cells.Count > 0 ? _cells[0].Cam.GlobalPosition : _cam.GlobalPosition;
        if (_cutFlash > 0)
        {
            _cutFlash = Math.Max(0, _cutFlash - (float)dt * 6f);
            _wipe.Color = new Color(1, 1, 1, _cutFlash * 0.3f);
        }
        if (Ended && _confettiAt < Age - 1.1 && EndAge < 5)
        {
            _confettiAt = Age;
            var w = order.FirstOrDefault();
            if (w is not null) Fx.Confetti(w.Pos + new Vector3(0, 2.6f, 0), 14, 5f, 0.5f, 0.8f);       // a light sprinkle over the winner
        }
    }

    /// <summary>Spray, smoke and puffs in the line of sight to a kart thin out (<see cref="KartSeeThrough"/>).</summary>
    private void SeeThrough() => KartSeeThrough.Update(_list.Where(k => k.Has && k.State != 6).Select(k => k.Pos + Vector3.Up * 0.7f), SeeCam());
    /// <summary>The camera the see-through picks its nearest karts for (split screen: the main camera is not in the tree, use the first cell).</summary>
    private Vector3 SeeCam() => !_split ? _cam.GlobalPosition : _cells.Count > 0 && _cells[0].Cam.IsInsideTree() ? _cells[0].Cam.GlobalPosition : _list.FirstOrDefault(k => k.Has)?.Pos ?? Vector3.Zero;

    private void Interpolate(double dt)
    {
        SeeThrough();
        var up = Vector3.Up;
        double rt = Clock.RenderTick;
        foreach (var k in _list)
        {
            if (!k.Has) continue;
            // the two states around the render tick (a history absorbs uneven frame arrival: no back-and-forth)
            if (!k.Hist.Sample(rt, out var a, out var b, out _alpha)) { a = k.A; b = k.B; }
            var pa = new Vector3(a.X, a.Y, a.Z); var pb = new Vector3(b.X, b.Y, b.Z);
            Vector3 pos = (pb - pa).Length() > 22f ? pb : pa.Lerp(pb, _alpha);       // a respawn is a jump: no sliding across the track
            float yaw = Mathf.LerpAngle(a.H, b.H, _alpha);
            if (Ended && k.Id == _winId) Coast(k, ref pos, ref yaw, dt);        // the finale: the winner rolls on after the last frame
            float pitch = Mathf.LerpAngle(a.Pt, b.Pt, _alpha), roll = Mathf.LerpAngle(a.Rl ?? 0f, b.Rl ?? 0f, _alpha);   // KartBody pose (null = 0)
            k.Pos = pos; k.Yaw = yaw; k.Pitch = pitch;
            k.Speed = Mathf.Lerp(a.Sp, b.Sp, _alpha);
            k.Slip = Mathf.Lerp(a.Sl, b.Sl, _alpha);
            k.Fwd = new Vector3(Mathf.Sin(yaw), 0, -Mathf.Cos(yaw));
            if (k.State == 3) k.Tumble += (float)dt * 5f; else k.Tumble = Mathf.Lerp(k.Tumble, 0, Mg.Damp(10, dt));
            TiltSpring(k, pos, pitch, -roll, dt);       // the sim's suspension pitch and roll (Rz(-Rl)), through a spring: never a jump
            var basis = new Basis(up, -yaw) * new Basis(Vector3.Right, k.VisPitch) * new Basis(Vector3.Back, k.VisRoll);   // Ry(-H) Rx(Pt) Rz(-Rl)
            k.Root.Transform = new Transform3D(basis, pos);
            if (k.Root.IsInsideTree() && (k.Root.GlobalPosition - pos).Length() > 0.5f && !k.WarnedPos) { k.WarnedPos = true; Log.Warn("rally", $"kart {k.Name} rendered at {k.Root.GlobalPosition} but the sim says {pos}"); }
            // the body bobs on its springs over the wheels (landings, bumps, crashes); the wheels stay on the ground
            k.Bounce.Step(pos, k.Fwd, dt, (pb - pa).Length() > 22f || CamDist(pos) > 110f || k.State is 3 or 6);
            k.Body.Position = new Vector3(0, k.Bounce.Heave, 0);
            k.Body.Rotation = new Vector3(k.Bounce.Pitch, 0, Mathf.Sin(k.Tumble) * 0.6f + k.Bounce.Roll);
            k.Rig.Heave = k.Bounce.Heave;
            if (k.Driver is { } drv) drv.Position = DriverSpot(k.Model, k.Car) + new Vector3(0, k.Bounce.Heave * 0.9f, 0);
            k.Body.Visible = k.State != 6;
            UpdateDriver(k, dt);
            k.Balloon.Visible = k.State == 4;
            k.Exhaust = k.Root.ToGlobal(k.Model.Exhaust);
            // body blink while it passes through other karts after a respawn (not at the start: everyone is a ghost then)
            float blink = k.Ghost && _cur!.Tm > 6f && k.State != 5 ? (Mathf.Sin((float)Age * 22f) > 0 ? 0.35f : 0f) : 0f;
            SetFlash(k.Rig, blink);
            k.Rig.Piece = b.Rt;
            UpdateWheels(k.Rig, k.Speed, k.Yaw, CamDist(k.Pos), dt, Age, k.Index, k.State is 0 or 1 or 5, -1, k.Rig.Ground, k.State is 0 or 1 or 5 && CamDist(k.Pos) < 90f);
            // progress along the race (for the standings gap and the director)
            var tp = _model!.Project(pos.X, pos.Z, k.Seg);
            k.Seg = tp.Seg;
            if (_split || CamDist(k.Pos) < 100f) k.Surf = _model.SurfaceAt(tp);
            // a kart on a shortcut (Rt > 0) is measured along its own route, mapped onto the main loop between fork and rejoin: projected onto
            // the main loop it jumped to whatever stretch lay nearest (a fake 40 m "pack" for the helicopter, a wrong gap in the standings)
            float sMain = tp.S;
            if (k.B.Rt > 0 && k.B.Rt < _model.Pieces.Length) sMain = _model.ProgressS(_model.Pieces[k.B.Rt], pos.X, pos.Z, pos.Y);
            float rel = _model.RelToStart(sMain);
            if (k.B.Lp <= 1 && rel > _model.Length * 0.75f) rel -= _model.Length;        // still on the grid behind the line
            float prog = (k.Lap - 1) * _model.Length + rel;
            if (k.State == 5) prog = Math.Max(prog, _cur!.Laps * _model.Length);
            if (prog < k.Progress - _model.Length / 2) prog += _model.Length;
            else if (prog > k.Progress + _model.Length / 2) prog -= _model.Length;
            k.Progress = prog;
            k.RelS = rel;
            // wrong way: heading against the track direction
            k.WrongWay = k.State is 0 or 1 && k.Speed > 4 && (tp.Tx * k.Fwd.X + tp.Tz * k.Fwd.Z) < -0.5f;
        }
    }

    /// <summary>The body's pitch and roll follow the sim's (per-wheel suspension, roll-overs) through a critically damped spring, so a kart
    /// rolling onto a ramp, a platform or a banked turn tips over smoothly instead of stepping from one network frame's angle to the next.</summary>
    private void TiltSpring(K k, Vector3 pos, float tp, float tr, double dt)
    {
        bool near = CamDist(pos) < 110f;
        if (!near || float.IsNaN(k.VisPitch) || Math.Abs(tp - k.VisPitch) > 2.5f || Math.Abs(tr - k.VisRoll) > 2.5f)
        { k.VisPitch = tp; k.VisRoll = tr; k.PitchV = 0; k.RollV = 0; return; }       // far away, or a respawn / wrap: take it as it is
        // critically damped spring (about 0.15 s to settle): smooth, but quick enough to follow a take-off or a roll-over
        const float w = 16f;
        float h = Math.Min((float)dt, 0.05f);
        k.PitchV += (w * w * (tp - k.VisPitch) - 2f * w * k.PitchV) * h; k.VisPitch += k.PitchV * h;
        k.RollV += (w * w * (tr - k.VisRoll) - 2f * w * k.RollV) * h; k.VisRoll += k.RollV * h;
    }

    private const float DriverScale = 0.5f, DriverLift = -0.1f;      // primitive karts (and --kart-fit-old)

    /// <summary>The driver's origin (between the feet) in a kart: a glb car seats the avatar at <see cref="KartFit.DriverScale"/> with the shoulders
    /// just above its cockpit rim (<see cref="KartFit.DriverFeet"/>).</summary>
    private static Vector3 DriverSpot(RallyKartModel m, int car) => m.FromGlb && !KartFitOld ? new Vector3(m.Seat.X, KartFit.DriverFeet(car), m.Seat.Z) : m.Seat + new Vector3(0, DriverLift, 0);
    private static float DriverSize(RallyKartModel m) => m.FromGlb && !KartFitOld ? KartFit.DriverScale : DriverScale;

    /// <summary>The driver leans into turns, reacts to what happens to the kart, freezes when far away and disappears beyond 110 m.</summary>
    private void UpdateDriver(K k, double dt)
    {
        if (k.Driver is not { } d) return;
        float dist = CamDist(k.Pos);      // the nearest looking camera (split screen: _cam is not in the tree)
        bool show = k.State != 6 && dist < 110f;
        d.Visible = show;
        if (!show) return;
        if (d.Actor.Player is { } ap) ap.SpeedScale = dist < 50f ? 1f : 0f;     // beyond 50 m the pose is frozen: no skinning updates worth paying for
        float dyaw = Mathf.Wrap(k.Yaw - k.YawPrev, -Mathf.Pi, Mathf.Pi); k.YawPrev = k.Yaw;
        float rate = dt > 1e-4 ? dyaw / (float)dt : 0f;
        k.Lean = Mathf.Lerp(k.Lean, Mathf.Clamp(-rate * 0.16f, -0.35f, 0.35f), Mg.Damp(8, dt));
        d.Rotation = new Vector3(0, Mathf.Pi, k.Lean);
        int mood = k.State switch { 3 => 1, 5 => k.Place == 1 ? 3 : 2, 4 => 4, _ => k.Speed > 18 ? 0 : 5 };
        if (mood == k.DriverMood) return;
        k.DriverMood = mood;
        switch (mood)
        {
            case 1: d.SetMood(MgMood.Dizzy, true); break;
            case 2: d.SetMood(MgMood.Cheer, true); break;
            case 3: d.Celebrate(); break;
            case 4: d.SetMood(MgMood.Sad, true); break;
            case 0: d.SetMood(MgMood.Effort, false); d.Base("hold"); break;
            default: d.SetMood(MgMood.Neutral, false); d.Base("hold"); break;
        }
    }

    private void UpdateShadows()
    {
        var mm = _shadows.Multimesh;
        for (int i = 0; i < _list.Count; i++)
        {
            var k = _list[i];
            if (!k.Has || k.State == 6) { mm.SetInstanceTransform(i, Mg.Hidden); continue; }
            float gy = k.Pos.Y;
            if (k.State == 2 && _model is not null)
            {
                var tp = _model.Project(k.Pos.X, k.Pos.Z, k.Seg);
                if (_model.HasGround(tp)) gy = _model.GroundHeight(tp);
            }
            float air = Mathf.Clamp(k.Pos.Y - gy, 0, 6);
            float size = 3.2f * (1 - air * 0.08f);
            mm.SetInstanceTransform(i, new Transform3D(new Basis(Vector3.Up, -k.Yaw).Scaled(new Vector3(size * 0.62f, 1, size)), new Vector3(k.Pos.X, gy + 0.07f, k.Pos.Z)));
        }
    }

    private void UpdateLamps(RallyFrame f)
    {
        if (_lamps.Length == 0) return;
        int lit = 0; bool green = false;
        if (Session.Phase == Phase.Countdown && Session.PhaseEndsIn is { } left) lit = Math.Clamp(4 - Mathf.CeilToInt((float)left), 0, 3);
        else if (Session.Phase == Phase.Playing && f.Tm < 3.5f) green = true;
        for (int i = 0; i < 3; i++)
            _lamps[i].AlbedoColor = green ? Mg.Pine.Lightened(0.15f) : i < lit ? Mg.Red : new Color("2A2140");
    }

    private List<DirKart> BuildDirKarts()
    {
        var list = new List<DirKart>(_list.Count);
        foreach (var k in _list)
        {
            if (!k.Has) continue;
            list.Add(new DirKart(k.Id, new System.Numerics.Vector3(k.Pos.X, k.Pos.Y, k.Pos.Z), k.Yaw, k.Speed, k.Place, k.State, k.Progress, k.State == 5));
        }
        return list;
    }

    // ------------------------------------------------------------------ broadcast camera

    private static Vector3 Right(Vector3 fwd) => new(-fwd.Z, 0, fwd.X);

    private void BroadcastCamera(double dt, bool started, List<DirKart> dk, RallyFrame f)
    {
        var track = new DirTrack(_model!.Length, f.Laps, new System.Numerics.Vector3(_scene!.StartPos.X, _scene.StartPos.Y, _scene.StartPos.Z));
        _dir.Update(dt, f.Tm, started, Ended, dk, track, _winId);
        bool cut = _dir.Cut;
        if (cut) { _cutFlash = 1; _camYaw = float.NaN; _hdLead.Reset(); _hdBattle.Reset(); _hdOv.Reset(); }
        var up = Vector3.Up;
        Vector3 pos = _cPos, look = _cLook;
        float fov = 55, posRate = 4, lookRate = 6;
        var t1 = Find(_dir.Target); var t2 = Find(_dir.Target2);
        var sf = _scene.StartDir.Normalized(); var sr = Right(sf);
        float half = _scene.StartHalf;
        string label = "";
        bool hlNow = HlLivePose(dt, ref pos, ref look, ref fov, ref posRate, ref lookRate, ref label, ref cut);
        if (_hlWas && !hlNow && _dir.Target != _hlLastSubject) CamCut(ref cut, "hl-end");
        if (_guardWasForced && (_guardHoldLeft <= 0 || _split)) CamCut(ref cut, "guard-end");      // the guard's rig hands back to the shot: a cut, not a swoop across the track
        if (SubjectTeleported(hlNow, dt)) CamCut(ref cut, "respawn");                      // a respawned kart (carried back to the road) is a new picture
        if (cut && !_dir.Cut) { _cutFlash = 1; _camYaw = float.NaN; _hdLead.Reset(); _hdBattle.Reset(); _hdOv.Reset(); }
        _hlWas = hlNow; if (hlNow && _hl.Current is { } hs) _hlLastSubject = hs.Subject;
        AerialShotCheck(hlNow);
        if (!hlNow)
        switch (_dir.Kind)
        {
            case ShotKind.Grid:
            {
                float depth = Mathf.Clamp(6 + Mathf.Ceil(N / 3f) * 7.5f, 24, 130);
                float u = Practice ? Mg.Smooth((float)(Age % 12 / 12)) : Mg.Smooth((float)(Age / 3.0));
                var p0 = _scene.StartPos - sf * (depth + 14) + sr * (half + 8) + up * 20;
                var l0 = _scene.StartPos - sf * (depth * 0.45f);
                var p1 = _scene.StartPos + sf * 15 + sr * (half + 2) + up * 4.6f;
                var l1 = _scene.StartPos - sf * 12;
                pos = p0.Lerp(p1, u); look = l0.Lerp(l1, u); fov = 58; posRate = 40; lookRate = 40;
                label = I18n.T("mgScenes.rally.cam.grid");
                break;
            }
            case ShotKind.Leader when t1 is not null:
            {
                _camYaw = Hd(_hdLead, t1.Id, t1.Pos, t1.Yaw, 3.2f, t1.State == 3, dt);       // the direction of travel, not the spinning body
                var fw = new Vector3(Mathf.Sin(_camYaw), 0, -Mathf.Cos(_camYaw));
                var kp = ChaseMount(t1.Pos, cut, dt);       // rigidly mounted 14 m behind the kart: it never surges or drops back in the frame
                // wide (the kart about an eighth of the frame height): the road ahead, the karts round it and the scenery are the picture (before: 7 m
                // back at 55 degrees, then zoomed to the kart)
                pos = kp - fw * 14f + up * 4.4f;
                look = kp + fw * 10 + up * 1.0f;
                fov = 62; posRate = 40; lookRate = 40;
                label = I18n.T("mgScenes.rally.cam.leader");
                break;
            }
            case ShotKind.Battle when t1 is not null && t2 is not null:
            {
                var lead = t1.Progress >= t2.Progress ? t1 : t2;
                // the pair's middle is kept as a sprung offset from the shot's own kart (Target): when the director pairs it with a new rival mid-shot, the
                // framing glides over instead of jumping, and the heading follower keeps its state (keyed on the shot's kart, not on the pair)
                var halfRaw = (t2.Pos - t1.Pos) / 2;
                if ((t1.State == 2 || t2.State == 2) && PartyElephant.Game.Highlights.AirHold.DefaultFollow < 1f && !cut && _camPlaced && _bT1 == t1.Id) halfRaw.Y = _bHalf.Y;       // a kart in the air does not lift the pair's middle (the lens holds its height, AirHold)
                if (!cut && _camPlaced && _bT1 == t1.Id && _bHalf.DistanceTo(halfRaw) > 30f) CamCut(ref cut, "battle-pair");        // too far to glide: cut
                if (cut || !_camPlaced || _bT1 != t1.Id) { _bHalf = halfRaw; _bHalfV = Vector3.Zero; _bT1 = t1.Id; }
                else Spring(ref _bHalf, ref _bHalfV, halfRaw, 5f, dt, 12f);
                _camYaw = Hd(_hdBattle, t1.Id, t1.Pos + _bHalf, lead.Yaw, 2.5f, t1.State == 3 || t2.State == 3, dt);
                var fw = new Vector3(Mathf.Sin(_camYaw), 0, -Mathf.Cos(_camYaw));
                var mid = ChaseMount(t1.Pos + _bHalf, cut, dt, 1);
                float gap = _bHalf.Length() * 2f;
                float side = _dir.ShotNo % 2 == 0 ? 1 : -1;
                pos = mid - fw * (15f + gap * 0.45f) + Right(fw) * side * (7f + gap * 0.3f) + up * 5.0f;       // wide, as the leader shot
                look = mid + fw * 3f + up * 0.7f;
                fov = 64; posRate = 40; lookRate = 40;
                label = I18n.T("mgScenes.rally.cam.battle");
                break;
            }
            case ShotKind.Crash when t1 is not null:
            {
                var a = new Vector3(_dir.Anchor.X, _dir.Anchor.Y, _dir.Anchor.Z);
                var fw = t1.Fwd;
                if (cut) { pos = a + fw * 10 + Right(fw) * 4.5f + up * 2.8f; _cPos = pos; }
                else pos = _cPos;
                look = t1.Pos + up * 0.8f;
                fov = 50; posRate = 0; lookRate = 8;
                label = I18n.T("mgScenes.rally.cam.crash");
                break;
            }
            case ShotKind.FinishLine:
            {
                pos = _scene.StartPos + sf * 14 + sr * (half + 6.5f) + up * 3.2f;
                look = t1 is not null && (t1.Pos - _scene.StartPos).Length() < 75 ? t1.Pos + up * 0.7f : _scene.StartPos - sf * 22;
                fov = 46; posRate = 0; lookRate = 5;
                label = I18n.T("mgScenes.rally.cam.finish");
                break;
            }
            case ShotKind.Celebrate when t1 is not null:
            case ShotKind.Winner when t1 is not null:
            {
                // the winner's moment (RallyView.Celebrate.cs): in front at the driver's eye height, then round the side as the kart drives through;
                // in the finale (Winner) the same rig, the winner rolling on after the last frame
                (pos, look, fov) = CelebPose(t1, _dir.Kind == ShotKind.Celebrate ? _dir.ShotAge : EndAge, cut, dt, 3);
                posRate = 40; lookRate = 40;
                label = I18n.T("mgScenes.rally.cam.winner");
                break;
            }
            default: // overview, or a shot whose karts are not there
            {
                // the pack the director chose (Target = its front kart, Target2 = its last): every racing kart between them; a shot without its
                // karts falls back to the front of the field
                List<K> top;
                if (_dir.Kind == ShotKind.Overview && t1 is not null && t2 is not null)
                {
                    float p0 = Math.Min(t1.Progress, t2.Progress) - 3f, p1 = Math.Max(t1.Progress, t2.Progress) + 3f;
                    top = _list.Where(k => k.Has && k.State is not (5 or 6) && k.Progress >= p0 && k.Progress <= p1).ToList();
                    if (!top.Contains(t1)) top.Add(t1);
                    if (!top.Contains(t2)) top.Add(t2);
                }
                else
                {
                    top = _list.Where(k => k.Has && k.State != 6 && k.Place <= 12).ToList();
                    if (top.Count == 0) top = _list;
                }
                var c = Vector3.Zero;
                foreach (var k in top) c += k.Pos;
                c /= Math.Max(1, top.Count);
                var lead = _dir.Kind == ShotKind.Overview && t1 is not null ? t1 : OverviewLeader() ?? t1 ?? top[0];
                float spread = 0;
                foreach (var k in top) spread = Math.Max(spread, (k.Pos - c).Length());
                // a high oblique helicopter (about 37 degrees down to the pack) behind and beside the chase, far enough back to hold every kart of it
                float height = Mathf.Clamp(12 + spread * 0.75f, 12, 34);
                // the spread jumps when a kart falls off or is carried back: the helicopter climbs and sinks at most 5 m/s
                _ovH = cut || !_camPlaced || float.IsNaN(_ovH) ? height : Mathf.MoveToward(_ovH, Mathf.Lerp(_ovH, height, Mg.Damp(2f, dt)), 5f * (float)dt);
                height = _ovH;
                // the focus rides on the leader as a sprung offset: a change of leader re-expresses the offset from the new leader (no jump) and the
                // helicopter glides over; a new leader too far away for a glide is a cut. The heading follower is keyed on the shot, not on the leader.
                var focusRaw = c.Lerp(lead.Pos, 0.35f);
                if (!cut && _camPlaced && _ovLead != lead.Id && (focusRaw - _ovFocus).Length() > 40f) { CamCut(ref cut, "overview-leader"); _hdOv.Reset(); }
                if (cut || !_camPlaced || _ovLead < 0) { _ovOff = focusRaw - lead.Pos; _ovOffV = Vector3.Zero; }
                else
                {
                    if (_ovLead != lead.Id) _ovOff = _ovFocus - lead.Pos;
                    Spring(ref _ovOff, ref _ovOffV, focusRaw - lead.Pos, 3f, dt, 14f);
                }
                _ovLead = lead.Id;
                _ovFocus = lead.Pos + _ovOff;
                var focus = _ovFocus;
                _camYaw = Hd(_hdOv, -1, focus, lead.Yaw, 1.2f, lead.State == 3, dt);
                var fw = new Vector3(Mathf.Sin(_camYaw), 0, -Mathf.Cos(_camYaw));
                // behind the pack and a little to the side (the side alternates per shot), looking well ahead along the road: the karts sit in the
                // lower half, the road ahead, the scenery and a strip of horizon fill the rest (before: 11 m up, 8 m back, almost straight down)
                float back = height / 0.75f, side = (_dir.ShotNo % 2 == 0 ? 1f : -1f) * back * 0.32f;
                pos = focus - fw * back + Right(fw) * side + up * height;
                look = lead.Pos + fw * (16f + spread * 0.6f) + up * 0.5f;
                fov = 56; posRate = 9f; lookRate = 12f;
                label = I18n.T("mgScenes.rally.cam.heli");
                break;
            }
        }
        LeaderCamHold(started);
        GuardOverride(dt, hlNow, ref pos, ref look, ref fov, ref posRate, ref lookRate, ref label, ref cut);
        SpStage(0, pos);
        ClearMoved = false;
        bool fixedHl = FixedRigOnAir(hlNow);      // fixed cameras (trackside rigs, the crash and finish-line cameras) keep their place
        if (!_split && _dir.Kind != ShotKind.Grid && started && !fixedHl && GuardSubject(hlNow) is { } gs)
        {
            var np = ClearView(gs, pos, dt);
            ClearMoved = np != pos;
            // the swing to a clear angle (and back) is a sprung glide (about a second, at most 12 m/s), never a jump; a swing too far to glide is a cut
            var want = np - pos;
            if (!cut && _camPlaced && !OldCam && (want - _cvOff).Length() > 16f && Age - _cvCutAt > 2.5) { CamCut(ref cut, "clearview"); _cvCutAt = Age; }
            if (cut || !_camPlaced) { _cvOff = want; _cvOffV = Vector3.Zero; }
            else if (OldCam) _cvOff = _cvOff.Lerp(want, Mg.Damp(5f, dt));
            else Spring(ref _cvOff, ref _cvOffV, want, 4.5f, dt, 12f);
            if (_cvOff.LengthSquared() > 0.0004f)
            {
                pos += _cvOff;
                float w = Mathf.Clamp(_cvOff.Length() / 0.6f, 0f, 1f);
                look = look.Lerp(gs.Pos + up * 0.8f, w);       // the displaced lens re-aims at the kart
                fov = FrameFov(pos, gs.Pos, Math.Min(fov, Mathf.Lerp(fov, 60f, w)), WideFrame);       // a lens further back zooms in only as far as a wide shot
            }
        }
        if (started) LiveSight(dt, hlNow, cut, ref pos, ref look, ref fov, ref posRate);       // another kart hiding the subject: orbit to a clear angle (RallyView.Sight.cs)
        SpStage(1, pos);
        StabilizeY(hlNow, cut, dt, ref pos, ref look);
        SpStage(2, pos);
        pos.Y = Math.Max(pos.Y, _scene.GroundY + 1.4f);
        pos.Y = Math.Max(pos.Y, _scene.Terrain.Height(pos.X, pos.Z) + 1.5f);       // never inside a hill or a drift
        pos.Y = Math.Max(pos.Y, _scene.MassFloor(pos));                              // nor inside the hill over a tunnel (the bore itself is fine)
        pos.Y = Math.Max(pos.Y, RoadFloor(pos));                                     // and 1 m over the road under it: a ramp, a bank, a raised road (RallyView.Sight.cs)
        // shot limits (RallyView.ShotLimit.cs): a lens the floors or a lift took over 40 degrees above its kart comes down onto the limit or steps back
        // (not the onboard lens: a driver's view along the road, not a view of the kart)
        K? slk = !_split && started && !SlExempt(hlNow) && !(hlNow && _hl.Current is { Rig: PartyElephant.Game.Highlights.CamRig.Onboard }) ? GuardSubject(hlNow) : null;
        string slKind = SpKind(hlNow);
        float slMin = SlMinDist(hlNow);
        if (slk is not null) pos = CapLens(slKind, pos, slk.Pos, p => { p.Y = Math.Max(p.Y, _scene.GroundY + 1.4f); return AboveGround(p); }, false, -slk.Fwd, slMin);
        SpStage(3, pos);
        // the crash and finish-line cameras (a moment that earns a close-up) zoom to their kart; the leader and battle shots stay wide, the helicopter shows the pack
        if (!hlNow && !_guardForced && _dir.Kind is ShotKind.Crash or ShotKind.FinishLine && Find(_dir.Target) is { } fk) fov = FrameFov(pos, fk.Pos, fov, _dir.Kind == ShotKind.Crash ? 0.22f : 0.13f);       // the line: medium
        if (!_split && _dir.Kind != ShotKind.Grid && started && GuardSubject(hlNow) is { } ks)
            fov = Math.Max(fov, KeepInFrameFov(pos, look, ks.Pos + up * 0.8f));       // a zoomed lens never pushes the subject out of the picture
        if (slk is not null) fov = CapFov(slKind, fov, pos, look, slk.Pos, slk.Yaw);       // and never fills the frame with one kart
        if (cut || !_camPlaced) { _cPos = pos; _cLook = look; _cFov = fov; _camPlaced = true; }
        else
        {
            _cPos = posRate <= 0 ? _cPos : posRate >= 40 ? pos : _cPos.Lerp(pos, Mg.Damp(posRate, dt));
            if (posRate <= 0 && _dir.Kind == ShotKind.FinishLine) _cPos = pos;
            _cLook = posRate >= 40 && lookRate >= 40 ? look : _cLook.Lerp(look, Mg.Damp(lookRate, dt));
            _cFov = Mathf.Lerp(_cFov, fov, Mg.Damp(fov < _cFov ? (JustLanded ? 3 : 12) : _stBelow > 0.2f ? 9 : 3, dt));       // zooming in follows quickly (gently after a landing), zooming out slowly (quickly for a kart in the air)
        }
        if (_santa is not null) _cPos = _santa.KeepOut(_cPos);      // never inside one of Santa's presents
        _cPos.Y = Math.Max(_cPos.Y, _scene.MassFloor(_cPos, 1.2f));
        _cPos.Y = Math.Max(_cPos.Y, RoadFloor(_cPos));
        SpStage(4, _cPos);
        bool cutBefore = cut;
        var (eye, lookOut) = Continuity(hlNow, ref cut, dt, _cPos, _cLook);
        if (cut && !cutBefore) { _cPos = eye = pos; _cLook = lookOut = look; _cFov = fov; }       // a jump too big to glide became a cut: the lens takes its new place at once
        if (!_split && !cut && _scene.MassFloor(eye, 0.3f) > eye.Y) { CamCut(ref cut, "glide-through-hill"); _cPos = eye = pos; _cLook = lookOut = look; _cFov = fov; }       // a glide whose path runs through a tunnel hill is a cut instead (RallyView.Sight.cs)
        LimitPan(hlNow, cut, dt, eye, ref lookOut);
        if (!_split) { float dip = LandingDip(hlNow, cut, dt); eye.Y += dip; lookOut.Y += dip * 0.6f; }       // the landing thump
        if (!_split) eye.Y = Math.Max(eye.Y, Math.Max(Math.Max(RoadFloor(eye, 0.7f), _scene.MassFloor(eye, 0.7f)), _scene.Terrain.Height(eye.X, eye.Z) + 0.7f));       // the glide and the dip never take the lens under the surface
        if (slk is not null)
        {
            // the safety net (counted as "net caps" under --sight-stats): whatever the glide, the hold in the air or the floors did, the picture never looks
            // down on its kart from over 40 degrees nor fills the frame with it
            eye = CapLens(slKind, eye, slk.Pos, FinalFloor, true, -slk.Fwd, slMin);
            _cFov = CapFov(slKind, _cFov, eye, lookOut, slk.Pos, slk.Yaw);
        }
        _cEye = eye; _cAim = lookOut;
        var shake = ShakeOffset((eye - lookOut).Length(), _cFov);
        if (!OldCam) { shake *= 0.2f; if (shake.Length() > 0.03f) shake = shake.Normalized() * 0.03f; }       // a few centimetres at most
        _cam.Fov = _cFov + BroadcastBoostPunch(hlNow, eye);
        BroadcastLines(hlNow, eye);
        _cam.LookAtFromPosition(eye, lookOut, up);
        SpikeCheck(hlNow, cut, dt, pos, ClearMoved);
        if (shake != Vector3.Zero) _cam.GlobalPosition += _cam.GlobalBasis * shake;
        RallyOcclusion.SetCamera(_cam.GlobalPosition, lookOut);
        GuardEvaluate(dt, hlNow, started);
        if (started && !ReplayShown && !_split && GuardSubject(hlNow) is { } sk2) ShotLimitSample(SpKind(hlNow), _cam, sk2.Pos, sk2.Yaw, SlExempt(hlNow), true, hlNow && _hl.Current is { Rig: PartyElephant.Game.Highlights.CamRig.Onboard }, SightShotDir is null ? null : SlMoment(sk2));
        _guardWasForced = _guardForced;
        if (AirCheck.On && !ReplayShown && GuardSubject(hlNow) is { } airK) _airCheck.Sample("live", SpKind(hlNow), airK.Id, airK.Pos, airK.State == 2, GroundUnder(airK), _cam, Hud2D.Size, Age);
        UpdateFade(dt, hlNow);
        if (Args.Has("rally-occ-check") && _scene is not null)
        {
            var subj = hlNow && _hl.Current is { } hsx ? Find(hsx.Subject) : t1;
            string key = hlNow && _hl.Current is { } hsy ? "HL." + hsy.Rig : "Dir." + _dir.Kind;
            if (subj is not null)
            {
                float dd = (_cam.GlobalPosition - subj.Pos).Length();
                bool inFront = !_cam.IsPositionBehind(subj.Pos + up);
                RallyOcclusion.Framing(key, inFront ? 1.7f / (2f * Math.Max(1f, dd) * MathF.Tan(Mathf.DegToRad(_cFov) / 2f)) : 0f);
                if (!Args.Has("rally-tour")) RallyOcclusion.Sample(_scene.Terrain, _scene.Occluders, _cam.GlobalPosition, subj.Pos + up * 0.8f);
            }
            if (Age - RallyOcclusion.LastLog > 10) { RallyOcclusion.LastLog = Age; Log.Info("rally", "occlusion: " + RallyOcclusion.Report() + $"; rails waited for subject {_railWaited}"); }
        }
        _hud.CamLabel = Ended ? I18n.T("mgScenes.rally.cam.winner") : label;
    }

    // ------------------------------------------------------------------ split-screen chase cameras

    private void SplitCameras(double dt)
    {
        var up = Vector3.Up;
        foreach (var c in _cells)
        {
            var k = c.Kart;
            if (!k.Has) continue;
            if (!c.Placed) c.Head.Reset();
            c.Yaw = Hd(c.Head, k.Id, k.Pos, k.Yaw, 4.2f, k.State == 3, dt);
            var fw = new Vector3(Mathf.Sin(c.Yaw), 0, -Mathf.Cos(c.Yaw));
            c.BaseY = !c.Placed || float.IsNaN(c.BaseY) ? k.Pos.Y : Mathf.Clamp(Mathf.Lerp(c.BaseY, k.Pos.Y, Mg.Damp(7, dt)), k.Pos.Y - 1.2f, k.Pos.Y + 1.2f);
            var kp = new Vector3(k.Pos.X, c.BaseY, k.Pos.Z);
            var wantPos = kp - fw * 7.6f + up * 3.5f;       // rigidly mounted at a fixed distance: the kart stays pinned in the picture
            var wantLook = kp + fw * 6.5f + up * 1.1f;
            bool fall = k.State is 3 or 4;
            if (fall) { wantPos = c.Placed ? c.Pos : wantPos; wantLook = k.Pos + up * 0.6f; }      // a fall: stay put and watch it
            if (!c.Placed) { c.Pos = wantPos; c.Look = wantLook; c.Placed = true; }
            else if (fall) { c.Pos = c.Pos.Lerp(wantPos, Mg.Damp(1.5f, dt)); c.Look = c.Look.Lerp(wantLook, Mg.Damp(10, dt)); }
            else if (c.Recover > 0) { c.Recover = Math.Max(0, c.Recover - (float)dt); c.Pos = c.Pos.Lerp(wantPos, Mg.Damp(6f, dt)); c.Look = c.Look.Lerp(wantLook, Mg.Damp(8, dt)); }
            else { c.Pos = wantPos; c.Look = wantLook; }
            if (fall) c.Recover = 0.8f;       // after a fall the camera glides back onto its mount instead of snapping
            var p = c.Pos; p.Y = Math.Max(p.Y, (_scene?.GroundY ?? 0) + 1.2f);
            c.Cam.Fov = 62 + Mathf.Clamp(k.Speed - 18, 0, 14) * 0.6f + BoostPunch(k);
            if (c.Lines is { } cl) DriveLines(cl, k, 1f);
            c.Cam.LookAtFromPosition(_santa?.KeepOut(p) ?? p, c.Look, up);
            var h = c.Hud;
            h.Place = k.Place; h.Total = _list.Count(x => x.State != 6); h.Lap = k.Lap; h.Laps = _cur?.Laps ?? 3; h.State = k.State; h.Speed = k.Speed;
            h.FinishTime = k.FinishTime; h.WrongWay = k.WrongWay; h.FinishCountdown = _cur?.Fc ?? -1;
            h.Talent = k.Has ? k.B.Tal : -1; h.TalentCd = k.B.Tc;
        }
    }

    // ------------------------------------------------------------------ effects

    private void UpdateEffects()
    {
        UpdateDizzy();
        double now = Age;
        var up = Vector3.Up;
        foreach (var k in _list)
        {
            if (!k.Has || k.State is 3 or 4 or 6) continue;
            if (!Near(k.Pos, 75)) continue;
            // (the snow and dust spray of the wheels is RallyView.Spray.cs: GPU particles)
            // drift sparks in the colour of the tier
            if (k.State == 1 && k.Tier != 0 && now - k.SparkAt > 0.05)
            {
                k.SparkAt = now;
                int tier = Math.Abs(k.Tier);
                var back = -k.Fwd; var rs = Right(k.Fwd);
                foreach (float sd in new[] { -0.8f, 0.8f })
                    Fx.Emit(MgParticles.Shape.Sparkle, k.Pos + back * 1.0f + rs * sd + up * 0.2f, back * 2f + rs * sd * 2f + up * Fx.Rand(1f, 3f), TierColor(tier),
                        Fx.Rand(0.25f, 0.45f), 0.26f + 0.06f * tier, 0.05f, 7f, 1f, Fx.Rand(-6, 6));
                if (Fx.Rand(0, 1) < 0.35f + 0.15f * tier) KartFireSmoke.Of(Fx).Tyre(k.Pos + back * 1.0f + rs * (Fx.Rand(0, 1) < 0.5f ? -0.8f : 0.8f), k.Fwd * k.Speed * 0.35f + back * 1.5f, 0.4f + 0.2f * tier);
            }
            if (BoostDraw(k, now)) { }
            // boost flame (the plain sprite when the rendered boost sheet is missing)
            else if (k.Boost && now - k.FlameAt > 0.03)
            {
                k.FlameAt = now;
                var back = -k.Fwd;
                KartFireSmoke.Of(Fx).Boost(k.Exhaust + up * 0.1f, back, k.Fwd * k.Speed);
            }
            // the engines rev on the grid
            if (_cur!.Tm < 0.03f && now - k.DustAt > 0.2 && Session.Phase == Phase.Countdown)
            {
                k.DustAt = now;
                KartFireSmoke.Of(Fx).Exhaust(k.Exhaust, -k.Fwd * 0.8f + up * 0.5f);
            }
        }
    }

    // ------------------------------------------------------------------ HUD and tags

    private void UpdateHud(RallyFrame f, List<K> order, bool started)
    {
        _hud.Started = started || Ended; _hud.Ended = Ended; _hud.RaceTime = f.Tm; _hud.FinishCountdown = f.Fc;
        _hud.Laps = f.Laps; _hud.TotalKarts = N;
        var leader = order.FirstOrDefault();
        _hud.Lap = leader?.Lap ?? 1;
        while (_hud.Rows.Count > order.Count) _hud.Rows.RemoveAt(_hud.Rows.Count - 1);
        for (int i = 0; i < order.Count; i++)
        {
            var k = order[i];
            if (_hud.Rows.Count <= i) _hud.Rows.Add(new RallyRow());
            var r = _hud.Rows[i];
            r.Id = k.Id; r.Seat = k.Seat; r.Place = k.Place; r.Lap = k.Lap; r.State = k.State; r.Name = k.Name;
            r.Finished = k.FinishTime > 0; r.FinishTime = k.FinishTime;
            // once the leader is home its progress stops at the line (the victory lap does not count), so the old distance gap shrank to +0.0 for a
            // kart about to finish: after the first finish the gap is the projected finish time (now plus the distance left at its pace) minus the winner's
            float speed = Math.Max(14f, k.Speed);
            r.GapSeconds = leader is null ? 0 : leader.FinishTime > 0 && k.FinishTime <= 0
                ? Math.Max(0, f.Tm + Math.Max(0, f.Laps * _model!.Length - k.Progress) / speed - leader.FinishTime)
                : Math.Max(0, (leader.Progress - k.Progress) / speed);
            r.Map = new Vector2(k.Pos.X, k.Pos.Z);
        }
        if (_split) _hud.CamLabel = "";
    }

    private void UpdateTags(double dt)
    {
        if ((ReplayShown || _santa?.CutActive == true) && _bcastTags is not null) { foreach (var t in _bcastTags.Tags.Values) t.Visible = false; return; }
        if (_repTags is not null) foreach (var t in _repTags.Tags.Values) t.Visible = false;
        if (_split) { foreach (var c in _cells) DriveTags(c.Tags, 52, dt); }
        else DriveTags(_bcastTags!, RallyTagRule.Range, dt);
    }

    /// <summary>Name tags sit just over the kart (the cars are 0.7 to 1.2 m tall, a driver's head about 1 m) and a few pixels higher: with the old 2.3 m a
    /// close lens (side by side, orbit, a replay) showed the tag a metre of sky above its kart, nearer the kart behind it than its own.</summary>
    internal const float TagAnchor = RallyTagRule.Anchor, TagLift = 6f;

    /// <summary>Rally tags always carry the numbered badge: the minimap marks each kart with the same badge.</summary>
    protected override bool TagBadges => true;

    private void DriveTags(TagLayer layer, float range, double dt)
    {
        var cam = layer.Cam;
        if (!cam.IsInsideTree()) return;
        var camPos = cam.GlobalPosition;
        foreach (var k in _list)
        {
            bool show = k.Has && RallyTagRule.Shows(k.State, (k.Pos - camPos).Length(), range: range);
            if (!layer.Tags.TryGetValue(k.Id, out var tag))
            {
                if (!show) continue;
                float size = N <= 12 ? 30 : 26;
                tag = MgNameTag.Create(k.Seat, k.Name, size, N > 12, marker: TagBadges);
                layer.Parent.AddChild(tag);
                layer.Tags[k.Id] = tag;
            }
            if (!show) { tag.Visible = false; continue; }
            tag.Follow(cam, k.Pos + new Vector3(0, TagAnchor, 0), TagLift, dt, 0);
            tag.SetDimmed(k.State == 5);
        }
        DeclutterTags(layer.Tags.Values, t => t.Slot == (Find(_dir.Target)?.Seat ?? -1) || (_list.FirstOrDefault(x => x.Seat == t.Slot)?.Place ?? 99) == 1);
    }

    // ------------------------------------------------------------------ end of the race

    protected override void GameOver(HashSet<int>? winnerIds)
    {
        if (!MarkEnded()) return;
        Mg.Sfx("cheer_big", -2, 1f, 1.0);
        var w = _list.FirstOrDefault(k => winnerIds?.Contains(k.Id) == true) ?? _list.OrderBy(k => k.Place).FirstOrDefault();
        if (w is not null && _scene is not null) Fx.Confetti(w.Pos + new Vector3(0, 2.5f, 0), 30, 6f, 0.6f, 0.85f);
        if (w is not null) _winId = w.Id;
        Log.Info("rally", $"game over, winner {(w is null ? "-" : w.Name)}");
    }
}
