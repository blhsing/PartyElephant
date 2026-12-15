using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Pop;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Jingle Pop 叮噹爆爆樂 on the TV: the balloon battle as a broadcast. The Snow Globe is built from the arena data the sim drives on
/// (<see cref="PopArenaScene"/>), the karts carry the players' own avatars and latex balloons (<see cref="PopKartRig"/>), items and projectiles
/// come from the frame (<see cref="PopProjectileLayer"/>), and the automatic director (<see cref="PopShotDirector"/>) cuts to where balloons are
/// popping: duels, hunts, item hits, the last stand, gremlin bursts, knock-outs, the closing cocoa and the winner. With 1 to 4 humans (setting
/// <c>rallySplitScreen</c>, same policy as Rally) the TV shows their chase cameras instead. Highlights, replays and the reel live in
/// <c>PopView.Highlights.cs</c>, cameras in <c>PopView.Cameras.cs</c>.
/// World as the sim: X right, Z down (north = -Z), Y up; heading 0 = north, clockwise positive.
/// </summary>
[MinigameView("pop")]
public partial class PopView : MgView
{
    /// <summary>Name tags sit just over the driver's head (heads end at about 1.2 to 1.3 m) and a few pixels higher, in front of the balloon
    /// strings. Above the balloons (the old 3.7 m) a tag in a crowd was too far from its own kart to tell whose it was.</summary>
    internal const float TagAnchor = 1.45f, TagLift = 6f;

    private sealed class K
    {
        public int Id, Index, Seat, Car, Paint;
        public string Name = "";
        public bool Human;
        public PopKart A, B;
        public readonly MgTrack<PopKart> Hist = new();
        public bool Has;
        public PopKartRig Rig = null!;
        public Vector3 Pos, Vel, Fwd = new(0, 0, -1);
        /// <summary>The point cameras aim at: the kart with its height low-passed, so bounces, hops and terrain bumps do not shake a shot.</summary>
        public Vector3 CamPos; public bool CamInit; public Vector2 AbV; public float AbVy; public bool TeleHold; public double TeleSince;
        /// <summary>In the air the camera point holds near the take-off height instead of riding up with the kart, so a jump rises and drops through the picture.</summary>
        public readonly PartyElephant.Game.Highlights.AirHold Hold = new();
        /// <summary>The heading follow cameras use: the direction of travel, held while the kart spins, slides or crawls, with its own rate limit.</summary>
        public float CamYaw, CamYawV; public bool CamYawInit;
        public float Yaw, PrevYaw, Pitch, Roll, Speed, YawRate;
        public float PitchV, RollV; public bool TiltPlaced;       // the body tilt spring (TiltSpring)
        public int State, Balloons, Place = 1, Pops, OutOrder, PrevBalloons = -1, Tier;
        public bool Boost;
        public float GroundY;
        public double TagAt;
    }

    private sealed class Cell
    {
        public K Kart = null!;
        public Camera3D Cam = null!;
        public PopCellHud Hud = null!;
        public Vector3 Pos, Look;
        public float Yaw, BaseY = float.NaN, Recover;
        public bool Placed;
        public TagLayer Tags = null!;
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
    private PartyElephant.Game.Minigames.Shared.SantaFlyover? _santa;     // Santa's flyover (game/src/Minigames/Shared/SantaFlyover.cs)
    private Camera3D _cam = null!;
    private PopHud _hud = null!;
    private PopArenaScene _scene = null!;
    private PopArenaModel _model = null!;
    private PopFx _pfx = null!;
    /// <summary>The last item each kart used and when (view seconds): the item camera turns around for one dropped behind.</summary>
    private readonly Dictionary<int, (int Item, double At)> _lastUse = new();
    private PopProjectileLayer _proj = null!;
    private PopTrackLayer _tracks = null!;
    private int _frameNo;
    private readonly List<Cell> _cells = new();
    private TagLayer? _bcastTags;
    private ColorRect _wipe = null!;
    private PopFrame? _prev, _cur;
    private float _alpha;
    private bool _karts;
    private int _outCounter;
    private readonly Dictionary<int, double> _noBurst = new();
    private readonly Dictionary<int, int> _lastItem0 = new(), _lastItem1 = new();

    // ---- logic
    private readonly PopShotDirector _dir = new();
    private readonly PopMusicLogic _music = new();
    private bool _lastZoneOn, _winnerSeen;
    private int _prevAlive = -1;
    private double _confettiAt;
    private float _timeLimit = 210;

    protected override int ParticleCapacity => 2400;
    protected override Camera3D? SharedCamera => _split ? null : _cam;

    // ------------------------------------------------------------------ build

    protected override void Build()
    {
        KartSeeThrough.Clear();
        KartSeeThrough.Register(Fx);
        RallyOcclusion.Ensure(); RallyOcclusion.Disable();      // the shared prop shader declares Rally's occlusion globals (its fade is off in Pop: props fade through OccluderFade)
        PopArenaScene.EnsureSeeGlobals();
        Mg.Music("pop_lobby");
        int humans = Participants.Count(p => !p.IsBot);
        _split = Session.Settings.RallySplitScreen && humans is >= 1 and <= 4;
        _world = new Node3D { Name = "PopWorld" };
        _probe = new PopVisProbe(_world);
        AddChild(_probe);
        _cam = new Camera3D { Name = "Camera", Fov = 55, Near = 0.3f, Far = 900, Current = !_split, CullMask = PopLayers.World | PopLayers.Live };   // never the probe card (layer 9) nor the replay karts, also with --hl-off
        _hud = new PopHud { Players = N, ArenaRadius = 60 };

        var arena = PopArenas.Get(null);
        _model = PopArenas.Model(arena, N);
        _scene = new PopArenaScene(_model, N);
        _world.AddChild(_scene.Root);
        _scene.ApplyTo(_cam);

        if (_split)
        {
            _grid = new SplitScreenGrid { Name = "PopGrid", Gap = 6, Background = Mg.Ink };
            Hud2D.AddChild(_grid);
            _grid.Setup(humans);
            _grid.World.Environment = _scene.Env;
            _grid.WorldRoot.AddChild(_world);
            Hud2D.AddChild(_hud);
            _hud.Compact = true; _hud.ShowMap = false;
        }
        else
        {
            AddChild(_world);
            _world.AddChild(_cam);
            Hud2D.AddChild(_hud);
        }
        _pfx = new PopFx(PopLayers.Live) { Name = "PopFx" };
        _world.AddChild(_pfx);
        _pfx.SnowLight = SnowLightOf(_scene.Sun);
        _tracks = new PopTrackLayer(PopLayers.Live) { Name = "PopTracks" };
        _world.AddChild(_tracks);
        _proj = new PopProjectileLayer(PopLayers.Live);
        _world.AddChild(_proj);
        _world.AddChild(Fx);
        Fx.Layers = PopLayers.Live;
        _santa = new PartyElephant.Game.Minigames.Shared.SantaFlyover(Fx, PopLayers.Live, "pop", 1.3f); _world.AddChild(_santa);
        HlBuild();
        _wipe = new ColorRect { Color = new Color(1, 1, 1, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        _wipe.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Hud2D.AddChild(_wipe);
        _bcastTags = new TagLayer { Parent = Hud2D, Cam = _cam };
        FillMap();
        _hud.ArenaRadius = _scene.Radius;
        InitCameras();
        Log.Info("pop", $"view: {N} karts, arena radius {_scene.Radius:0}, {(_split ? $"split screen ({humans} humans)" : "broadcast director")}, practice={Practice}");
    }

    private void FillMap()
    {
        var m = new PopMapData { Radius = _scene.Radius };
        foreach (var c in _model.Closings) m.Rings.Add(c.R);
        foreach (var f in _model.Floors)
        {
            int kind = f.Support is "ice" ? 1 : f.Support is "rock" ? 2 : 0;
            if (f.Y < 0.5f && f.LiftPeriod <= 0) { if (f.Id.Contains("Floor")) continue; }
            PopMapShape? s = f.Shape switch
            {
                "disc" => PopMapShape.Disc(f.X, f.Z, f.R, f.Y, kind),
                "rect" => PopMapShape.Rect(f.X, f.Z, f.Hx, f.Hz, f.Heading, f.Y, kind),
                _ => null,
            };
            if (s is not null) m.Shapes.Add(s);
        }
        foreach (var r in _model.Ramps)
        {
            float cx = r.X + MathF.Sin(r.Heading) * r.Length / 2, cz = r.Z - MathF.Cos(r.Heading) * r.Length / 2;
            m.Shapes.Add(PopMapShape.Rect(cx, cz, r.Width / 2, r.Length / 2, r.Heading + MathF.PI / 2 * 0, (r.Y0 + r.Y1) / 2, 0));
        }
        foreach (var z in _model.Zones) if (z.Surface == RallySurface.Ice && z.Shape == "ring") m.Shapes.Insert(0, PopMapShape.Ring(z.X, z.Z, z.R0, z.R1, 0, 1));
        m.Boxes = _model.Boxes.Select(b => new Vector2(b.X, b.Z)).ToArray();
        m.BoxUp = new bool[m.Boxes.Length];
        // the landmarks the players steer by, as icons; the toy train's track
        foreach (var l in _model.Data.Landmarks)
        {
            PopMapIconKind? kind = l.Kind switch
            {
                "christmasTree" => PopMapIconKind.Tree, "gingerbreadHouse" => PopMapIconKind.House, "trainTunnel" => PopMapIconKind.Tunnel,
                "elfWorkshop" => PopMapIconKind.Workshop, _ => null,
            };
            if (kind is { } kd) m.Icons.Add(new PopMapIcon(new Vector2(l.X, l.Z), kd, l.Heading));
        }
        foreach (var e in _model.Elements)
        {
            if (e.Kind == "snowballCannon") m.Icons.Add(new PopMapIcon(new Vector2(e.X, e.Z), PopMapIconKind.Cannon, e.Data.Heading));
            else if (e.Kind == "train") { m.TrackR = e.Data.V("radius", 0); m.TrackW = e.Data.V("width", 5); }
        }
        m.Icons.Sort((a, b) => a.Kind == PopMapIconKind.Tree ? 1 : b.Kind == PopMapIconKind.Tree ? -1 : 0);   // the tree on top
        _hud.Map = m;
    }

    /// <summary>Builds the karts from the first frame (it names the cars).</summary>
    private void EnsureKarts(PopFrame f)
    {
        if (_karts) return;
        _karts = true;
        double t0 = Log.Now;
        for (int i = 0; i < N; i++)
        {
            var p = Participants[i];
            var pk = f.K.FirstOrDefault(x => x.Id == p.Id);
            int car = pk.Id == p.Id ? pk.Car : 0;
            var k = new K { Id = p.Id, Index = i, Seat = Seat(i), Name = p.Name, Human = !p.IsBot, Car = car };
            k.Paint = pk.Id == p.Id && pk.Pa is >= 0 and < 36 ? pk.Pa : k.Seat;      // the kart paint picked before practice (body and balloons; tags keep the seat colour)
            k.Rig = new PopKartRig(p.Id, k.Seat, p.Name, p.AvatarId, car, PopLayers.Live, _world, paint: k.Paint) { Fx = _pfx, Tracks = _tracks, Ground = DrawnGround };
            k.Rig.BalloonLost += (pos, col, idx) => OnBalloonLost(k, pos, col);
            _list.Add(k);
            _byId[k.Id] = k;
        }
        _pfx.FlightArrived += p => { _pfx.Sparkles(p, Mg.Gold, 6); };
        BuildCells();
        HlSceneReady();
        Log.Info("pop", $"karts built: {N} rigs in {(Log.Now - t0) * 1000:0} ms");
    }

    private void BuildCells()
    {
        if (!_split) return;
        var humans = _list.Where(k => k.Human).Take(4).ToList();
        for (int i = 0; i < humans.Count; i++)
        {
            var cam = new Camera3D { Name = "Cam" + i, Fov = 62, Near = 0.3f, Far = 900 };
            _grid!.SetCamera(i, cam);
            _scene.ApplyTo(cam);
            var hud = new PopCellHud { PlayerName = humans[i].Name, Seat = humans[i].Seat };
            _grid.CellOverlay(i).AddChild(hud);
            _cells.Add(new Cell { Kart = humans[i], Cam = cam, Hud = hud, Tags = new TagLayer { Parent = _grid.CellOverlay(i), Cam = cam } });
        }
    }

    // ------------------------------------------------------------------ frames

    protected override void OnSimFrame(JsonElement frame)
    {
        Clock.Buffered = true;
        var f = Frame<PopFrame>(frame);
        if (f is null || f.K is null || f.K.Length == 0) return;
        EnsureKarts(f);
        if (Clock.OnFrame(f.T))
        {
            _prev = _cur ?? f;
            _cur = f;
            _timeLimit = Math.Max(_timeLimit, f.Tm + f.Left);
            foreach (var rk in f.K)
            {
                if (!_byId.TryGetValue(rk.Id, out var k)) continue;
                if (!k.Has) { k.A = rk; k.Has = true; } else k.A = k.B;
                k.B = rk;
                k.Hist.Push(f.T, rk);
                k.Place = Math.Max(1, rk.Pl); k.State = rk.S; k.Balloons = rk.B; k.Boost = rk.Bo != 0; k.Tier = rk.Dt;
                CheckItems(k, rk);
            }
            HlRecord(f);
        }
        _scene.Update(f, Age, 0.016);
        _santa?.Frame(f.Sa);
        foreach (var e in Events.Take(f.Ev)) OnEvent(e, f);
    }

    private K? Find(int id) => id >= 0 && _byId.TryGetValue(id, out var k) ? k : null;

    private void CheckItems(K k, PopKart rk)
    {
        _lastItem0[k.Id] = rk.It0; _lastItem1[k.Id] = rk.It1;
    }

    private void Callout(string text, Color c, int seat = -1) { if (!Practice) _hud.Call(text, c, seat); }

    private void OnEvent(FrameEvent e, PopFrame f)
    {
        var k = Find(e.P);
        var q = Find(e.Q ?? -1);
        if (e.K == "snowHit") e = SnowHitWithRange(e, k, q);   // + the long-shot bit (PopView.Snowball.cs)
        float v = e.V ?? 0;
        var pos = k?.Pos ?? Vector3.Zero;
        var up = Vector3.Up;
        ItOnEvent(e);
        HlOnEvent(e, f, k, q);
        // text callouts and stings
        var pev = new PopEv(e.K, (int)v, e.P, e.Q ?? -1, ToNum(pos), k?.Balloons ?? 0, k?.Place ?? 0, f.Al);
        MakeCallout(pev, k, q);
        if (e.K is "pop" or "steal" or "elim" or "end") Sting(e.K == "end" ? "win" : e.K);
        _scene.OnEvent(e, pos);
        if (SnowOnEvent(e, k, q)) { PopEventSnap(e.K); return; }
        ItemFxOnEvent(e, k, q);   // the item and talent visuals (PopView.ItemFx.cs)
        switch (e.K)
        {
            case "win":
                // the match is decided: the winner's victory cruise and celebration (PopView.Celebrate.cs)
                if (k is not null && !Practice) CelebStart(k);
                break;
            case "end":
                if (MarkEnded()) { Log.Info("pop", "match over"); RequestGameOver(); }
                break;
            case "pop":
                if (k is null) break;
                k.Rig.OnPopped();
                if (q is not null && q.Id != k.Id) q.Pops++;
                if (_hlOn) _dir.Incident(new PopIncident(PopIncidentKind.Pop, k.Id, q?.Id ?? -1, ToNum(k.Pos), v));
                if (Near(k.Pos, 60)) { Mg.Sfx("confetti", -5, 1.1f, 0.06); Shake(0.12f); }
                HlFlare(k.Pos + up * 2.4f, 0.7f);
                break;
            case "elim":
                if (k is null) break;
                k.OutOrder = ++_outCounter;
                k.Rig.OnKnockedOut();
                _pfx.KnockOut(k.Pos + up * 1.0f, k.Rig.BalloonColor);
                _dir.Incident(new PopIncident(PopIncidentKind.KnockOut, k.Id, q?.Id ?? -1, ToNum(k.Pos), v));
                if (Near(k.Pos, 70)) { Mg.Sfx("player_out", -3, 1f, 0.2); Shake(0.3f); }
                q?.Rig.OnSteal(true);
                break;
            case "steal":
                if (k is null || q is null) break;
                // p = thief, q = victim: the victim's balloon flies over to the thief (its burst is suppressed)
                _noBurst[q.Id] = Age + 0.35;
                _pfx.StealFlight(q.Rig.BalloonWorldPos(Math.Max(0, q.Balloons)), k.Rig.BalloonWorldPos(Math.Min(3, k.Balloons)), q.Rig.BalloonColor);
                k.Rig.OnSteal(true); q.Rig.OnSteal(false);
                _dir.Incident(new PopIncident(PopIncidentKind.Steal, k.Id, q.Id, ToNum(k.Pos), v));
                if (Near(k.Pos, 70)) Mg.Sfx("steal_whoosh", -4, 1f, 0.2);
                break;
            case "item":
                k?.Rig.OnItemPickup();
                if (k is not null && Near(k.Pos, 60)) Mg.Sfx("gift_ribbon", -9, 1.2f, 0.15);
                break;
            case "itemUse":
                if (k is null) break;
                k.Rig.OnItemUse();
                _lastUse[k.Id] = ((int)v, Age);
                // the staple snowball is thrown constantly: no item camera for it (a backward throw feeds one from "throw", PopView.Snowball.cs)
                if ((int)v != PopHighlightMap.Item.Snowball) _dir.Incident(new PopIncident(PopIncidentKind.ItemUse, k.Id, -1, ToNum(k.Pos), v));
                if (Near(k.Pos, 70)) ItemSfx((int)v);
                break;
            case "talent":
                if (k is null) break;
                k.Rig.OnItemUse();
                _dir.Incident(new PopIncident(PopIncidentKind.ItemUse, k.Id, -1, ToNum(k.Pos), 100 + v));
                if (Near(k.Pos, 70)) KartTalentFx.TalentSfx((int)v);
                break;
            case "tow":
                // the hook flies out and bites: the tether is drawn while the frame says the tower holds it (PopView.Talents.cs)
                if (k is null || q is null) break;
                TowThrown(k.Id);
                if (Near(k.Pos, 80)) Mg.Sfx("trapdoor_clunk", -6, 1.3f, 0.15);
                break;
            case "hugBump":
                // two group-hug victims knocked into each other: a small puff and a boing between them
                if (k is null || q is null) break;
                k.Rig.OnBlocked(); q.Rig.OnBlocked();
                if (Near(k.Pos, 70)) Mg.Sfx("boing", -7, 1.2f, 0.15);
                break;
            case "switch":
                if (k is null || q is null) break;
                if (Near(k.Pos, 80)) Mg.Sfx("steal_whoosh", -5, 0.8f, 0.2);
                break;
            case "wound":
                if (k is null) break;
                if (Near(k.Pos, 70)) Mg.Sfx("danger_tock", -8, 1.2f, 0.1);
                break;
            case "inflate":
                if (k is null) break;
                if (Near(k.Pos, 70)) Mg.Sfx("ui_join_pop", -6, 1f, 0.2);
                break;
            case "itemHit":
                if (k is null) break;
                _dir.Incident(new PopIncident(PopIncidentKind.ItemHit, k.Id, q?.Id ?? -1, ToNum(k.Pos), v));
                if (Near(k.Pos, 70)) Mg.Sfx("bump_big", -4, 1f, 0.1);
                if ((int)v == PopHighlightMap.Cause.Snowball) SnowSplash(k);
                break;
            case "block": case "shield": case "reflect":
                k?.Rig.OnBlocked();
                if (k is not null && Near(k.Pos, 60)) Mg.Sfx("bump", -7, 1.4f, 0.1);
                break;
            case "fall":
                if (k is null) break;
                k.Rig.OnFall();
                _dir.Incident(new PopIncident(PopIncidentKind.Fall, k.Id, -1, ToNum(k.Pos), v));
                if (Near(k.Pos, 60)) Mg.Sfx("elimination_fall", -6, 1f, 0.3);
                break;
            case "bang":
                if (k is null) break;
                {
                    var bp = _proj.Where(3, e.P, out var at) ? at : k.Pos;   // the blast is where the bomb was, not at its owner
                    ItemFxBang(bp);
                    if (Near(bp, 80)) Mg.Sfx("bump_big", -2, 0.8f, 0.15);
                }
                break;
            case "gremlin": if (k is not null) k.Rig.OnKnockedOut(); break;
            case "burst":
                if (k is null) break;
                _dir.Incident(new PopIncident(PopIncidentKind.GremlinBurst, k.Id, q?.Id ?? -1, ToNum(k.Pos), v));
                if (Near(k.Pos, 70)) Fx.Hit(k.Pos + up * 0.7f, 1.2f, 6);
                break;
            case "landHard":
                if (k is not null && Near(k.Pos, 70)) { Fx.Puff(k.Pos + up * 0.2f, 1.1f, 7, new Color("F2FBFF")); Mg.Sfx("boing", -9, 0.8f, 0.15); }
                break;
            case "boost":
                if (k is not null && v >= 1 && Near(k.Pos, 80)) Mg.Sfx("dash_whoosh", -9, 1f + 0.1f * v, 0.15);
                break;
            case "zoneWarn":
                Mg.Sfx("timer_warning", -3, 1f, 2.0);
                _dir.Incident(new PopIncident(PopIncidentKind.ZoneWarn, -1, -1, System.Numerics.Vector3.Zero, v));
                break;
            case "zone": _dir.Incident(new PopIncident(PopIncidentKind.Zone, -1, -1, System.Numerics.Vector3.Zero, v)); Shake(0.2f); break;
            case "shake":
                _dir.Incident(new PopIncident(PopIncidentKind.Shake, -1, -1, System.Numerics.Vector3.Zero, v));
                Mg.Sfx("bump_big", -2, 0.6f, 1.0);
                break;
            case "santaStart": case "giftDrop": case "santaEnd": case "santaGift":
                _santa?.Event(e.K, v, k?.Pos);
                if (e.K == "santaStart") { Callout(I18n.T("mgScenes.pop.santa"), Mg.Gold); if (!_split && _rd.Busy && _rd.Info is { Reel: false }) _rd.Skip(); }   // the live sky shot wins over a replay
                break;
            case "respawn": if (k is not null) Fx.Sparks(k.Pos + up * 0.6f, Mg.Gold, 8, 3f, 0.2f, 0.6f); break;
            case "drum": case "pad": if (k is not null && Near(k.Pos, 60)) Mg.Sfx("boing", -6, 1.2f, 0.1); break;
        }
        PopEventSnap(e.K);
    }

    private static System.Numerics.Vector3 ToNum(Vector3 v) => new(v.X, v.Y, v.Z);

    /// <summary>A sound of its own for each item when it is used (PopItems order), so the TV tells a thrown snowball from a dropped bomb by ear.
    /// The snowballs (2 Triple Snowball, 16 Snowball) sound on their "throw" event instead (PopView.Snowball.cs).</summary>
    private static void ItemSfx(int item)
    {
        if (item is PopHighlightMap.Item.TripleSnowball or PopHighlightMap.Item.Snowball) return;
        var (id, db, pitch) = item switch
        {
            0 => ("speed_up", -6f, 1f), 1 => ("speed_up", -7f, 1.15f), 3 => ("glider_out", -6f, 1.3f),
            4 => ("trapdoor_clunk", -6f, 1.2f), 5 => ("cube_land", -5f, 0.7f), 6 => ("cube_flyoff", -5f, 0.9f), 7 => ("dash_ready", -6f, 1f),
            8 => ("dash_ready", -6f, 1.4f), 9 => ("trapdoor_clunk", -6f, 0.9f), 10 => ("gift_ribbon", -5f, 0.9f), 11 => ("ui_join_pop", -6f, 0.8f),
            12 => ("danger_tick", -5f, 1.3f), 13 => ("santa_bells", -9f, 1.3f), 14 => ("danger_tock", -6f, 1f), 15 => ("bump_big", -4f, 1.5f),
            _ => ("dash_whoosh", -6f, 1.3f),
        };
        Mg.Sfx(id, db, pitch, 0.12);
    }

    /// <summary>The 3D icon of a ticker line: the item or talent used, a popped balloon, a fall.</summary>
    private static Ui.Icons3D.Ref? CalloutIcon(string key, int item) => key switch
    {
        "itemUse" when item >= 100 => Ui.Icons3D.Ref.Talent(item - 100),
        "itemUse" when item >= 0 && item < PopItems.Names.Length => new Ui.Icons3D.Ref("pop", PopItems.Names[item]),
        "popBy" or "popLoses" or "burst" or "lastBalloon" or "outBy" or "out1" => Ui.Icons3D.Ref.Event("pop"),
        _ when key.StartsWith("snow") => new Ui.Icons3D.Ref("pop", "snowball"),        // the snowball trick shots
        "fell" => Ui.Icons3D.Ref.Event("fall"),
        _ => null,
    };

    private void MakeCallout(in PopEv pev, K? k, K? q)
    {
        if (Practice) return;
        var c = PopHighlightMap.Callout(pev, N);
        if (c is not { } co) return;
        // a multi-charge item (Triple Snowball, Triple Cocoa, Snow Cannon) is named once, not on every press
        if (co.Key == "itemUse")
        {
            if (_itemCall.TryGetValue(co.A, out var ic) && ic.Item == co.Item && Age - ic.At < 4.0) return;
            _itemCall[co.A] = (co.Item, Age);
        }
        string NameOf(int id) => Find(id)?.Name ?? "";
        var args = new List<(string, object)> { ("a", NameOf(co.A)), ("b", NameOf(co.B)) };
        if (co.Item >= 0 && co.Key == "itemUse") args.Add(("item", I18n.T(co.Item >= 100 ? "mgScenes.pop.talent." + (co.Item - 100) : "mgScenes.pop.item." + co.Item)));
        var col = co.Tone switch { PopTone.Bad => Mg.Red, PopTone.Good => Mg.Pine, PopTone.Gold => Mg.Gold, _ => Mg.Cream };
        int seat = (Find(co.A) ?? Find(co.B))?.Seat ?? -1;
        // a snowball trick shot comes in the same tick as its plain "A pops B": the trick line replaces it
        if (co.Key.StartsWith("snow") && _popCall is { } pc && pc.A == co.A && pc.B == co.B && Age - pc.At < 0.05) _hud.Ticker.Remove(pc.Item);
        _hud.Call(I18n.T("mgScenes.pop." + co.Key, args.ToArray()), col, seat, CalloutIcon(co.Key, co.Item));
        _popCall = co.Key == "popBy" ? (Age, co.A, co.B, _hud.Ticker[^1]) : null;
    }

    private (double At, int A, int B, PopTickerItem Item)? _popCall;
    private readonly Dictionary<int, (int Item, double At)> _itemCall = new();

    private void Sting(string kind)
    {
        if (Practice) return;
        string? id = _music.StingFor(kind, Age, ReplayShown);
        if (id is not null) Mg.Sting(id, -2);
    }

    private void OnBalloonLost(K k, Vector3 pos, Color col)
    {
        if (_noBurst.TryGetValue(k.Id, out double until) && until > Age) return;   // a steal: the flight carries it
        _pfx.Burst(pos, col, k.Balloons == 0);
    }

    /// <summary>True when the point is within <paramref name="range"/> of a camera that is looking.</summary>
    private bool Near(Vector3 p, float range)
    {
        if (_split) { foreach (var c in _cells) if ((c.Cam.GlobalPosition - p).Length() < range) return true; return false; }
        return (_cam.GlobalPosition - p).Length() < range;
    }

    // ------------------------------------------------------------------ per display frame

    protected override void Draw(double dt)
    {
        if (_cur is null || !_karts) return;
        var f = _cur;
        _alpha = Mathf.Clamp(Clock.Alpha(_prev!.T, f.T), 0, 1.15f);
        bool started = f.Tm > 0.03f;

        Interpolate(dt);
        CelebUpdate(dt);
        _scene.Update(f, Age, dt);
        _proj.Update(f.Pj ?? [], Age, dt);
        UpdateMusic(f, started);
        var order = _list.OrderBy(k => k.Place).ToList();
        FeedDirector(dt, f, started);

        if (_split) SplitCameras(dt);
        else
        {
            HlUpdate(dt, f, started);
            BroadcastCamera(dt, started, f);
            HlReplayCamera(dt);
            HlPipCamera(dt);
        }
        LensCheck();
        SightSample(dt, started);
        PoseKarts(dt);
        UpdateTethers(dt);
        UpdateHud(f, order, started);
        _santa?.Update(dt, Clock.RenderTick, _split ? null : _cam, !_split && !_rd.Busy && !Ended && !ItFeaturing);   // an item play-test step keeps the camera
        _santa?.Fade(Cams(), Subjects(), dt);
        UpdateTags(dt);
        ItemFxUpdate(dt);
        _scene.SetOcclusion(Cams(), Subjects());
        FadeKarts(dt);
        ProbeTick();
        if (_cutFlash > 0)
        {
            _cutFlash = Math.Max(0, _cutFlash - (float)dt * 6f);
            _wipe.Color = new Color(1, 1, 1, _cutFlash * 0.3f);
        }
        if (Ended && _confettiAt < Age - 1.1 && EndAge < 5)
        {
            _confettiAt = Age;
            var w = order.FirstOrDefault();
            if (w is not null) _pfx.Confetti(w.Pos + new Vector3(0, 2.8f, 0), 14);       // a light sprinkle over the winner
        }
        SnapHooks();
        ItUpdate();
    }

    /// <summary>Spray, smoke and puffs in the line of sight to a kart thin out (<see cref="KartSeeThrough"/>).</summary>
    private void SeeThrough() => KartSeeThrough.Update(_list.Where(k => k.Has).Select(k => k.Pos + Vector3.Up * 0.8f), SeeCam());
    /// <summary>The camera the see-through picks its nearest karts for (split screen: the main camera is not in the tree, use the first cell).</summary>
    private Vector3 SeeCam() => !_split ? _cam.GlobalPosition : _cells.Count > 0 && _cells[0].Cam.IsInsideTree() ? _cells[0].Cam.GlobalPosition : _list.FirstOrDefault(k => k.Has)?.Pos ?? Vector3.Zero;

    /// <summary>The body's pitch and roll follow the sim's (suspension, lips, flights, roll-overs) through a critically damped spring
    /// (about 0.15 s), so a tilt never steps from one network frame's angle to the next.</summary>
    private static void TiltSpring(K k, float tp, float tr, double dt)
    {
        if (!k.TiltPlaced || Math.Abs(tp - k.Pitch) > 2.5f || Math.Abs(tr - k.Roll) > 2.5f) { k.Pitch = tp; k.Roll = tr; k.PitchV = 0; k.RollV = 0; k.TiltPlaced = true; return; }
        const float w = 16f;
        float h = Math.Min((float)dt, 0.05f);
        k.PitchV += (w * w * (tp - k.Pitch) - 2f * w * k.PitchV) * h; k.Pitch += k.PitchV * h;
        k.RollV += (w * w * (tr - k.Roll) - 2f * w * k.RollV) * h; k.Roll += k.RollV * h;
    }

    private void Interpolate(double dt)
    {
        SeeThrough();
        double rt = Clock.RenderTick;
        foreach (var k in _list)
        {
            if (!k.Has) continue;
            // the two states around the render tick (a history absorbs uneven frame arrival: no back-and-forth)
            if (!k.Hist.Sample(rt, out var a, out var b, out _alpha)) { a = k.A; b = k.B; }
            var pa = new Vector3(a.X, a.Y, a.Z); var pb = new Vector3(b.X, b.Y, b.Z);
            float tele = (pb - pa).Length();
            Vector3 pos = tele > 14f ? pb : pa.Lerp(pb, _alpha);
            float yaw = Mathf.LerpAngle(a.H, b.H, _alpha);
            if (Ended && k.Id == _winnerId) Coast(k, ref pos, ref yaw, dt);        // the finale: the winner keeps circling after the last frame
            if (SpinTest && k.Id == _dir.Target && ((int)(Age / 5.0)) % 2 == 1) { yaw += (float)(Age % 5.0) * 15f; _spinFrames++; }   // test hook: the targeted kart spins like a top every other 5 s
            float dtf = Mathf.Max(1e-3f, (float)dt);
            k.YawRate = tele > 14f ? 0 : Mathf.Lerp(k.YawRate, Mathf.Wrap(yaw - k.Yaw, -Mathf.Pi, Mathf.Pi) / dtf, Mg.Damp(14, dt));
            k.Vel = k.Vel.Lerp(tele > 14f ? Vector3.Zero : (pos - k.Pos) / dtf, Mg.Damp(18, dt));
            k.Pos = pos; k.Yaw = yaw;
            // a kart that is carried back or respawns jumps: the camera point stays where it was until the one-cut-per-second gate allows the jump (the shot holds on the spot, then cuts once)
            float camGap = new Vector2(pos.X - k.CamPos.X, pos.Z - k.CamPos.Z).Length();
            bool jumped = k.CamInit && (tele > 14f || camGap > 14f);
            bool doReset = !k.CamInit;
            if (jumped) { if (!k.TeleHold) { k.TeleHold = true; k.TeleSince = Age; } if (Age - _lastCutAt > 1.05 || Age - k.TeleSince > 1.6) { doReset = true; k.TeleHold = false; } }
            else k.TeleHold = false;
            float holdY = k.Hold.Step(k.Id, pos.Y, k.State == 2, float.NaN, dtf);
            if (doReset) { k.CamPos = pos; k.CamPos.Y = holdY; k.CamInit = true; k.AbV = Vector2.Zero; k.AbVy = 0; }
            else if (k.TeleHold) { }
            else
            {
                // alpha-beta filter on the ground position (position + velocity, critically damped): no lag at constant velocity, frame-to-frame noise removed
                float th = MathF.Exp(-dtf * 28f), ga = 1f - th * th, hb = (1f - th) * (1f - th);
                var pr = new Vector2(k.CamPos.X + k.AbV.X * dtf, k.CamPos.Z + k.AbV.Y * dtf);
                var rs = new Vector2(pos.X, pos.Z) - pr;
                // height: its own alpha-beta filter at about 1.3 Hz (no lag on a steady slope, suspension and step noise above 3 Hz removed): the camera never bobs with the kart
                float thy = MathF.Exp(-dtf * 8f), gay = 1f - thy * thy, hby = (1f - thy) * (1f - thy);
                float pry = k.CamPos.Y + k.AbVy * dtf, rsy = holdY - pry;
                k.CamPos = new Vector3(pr.X + ga * rs.X, pry + gay * rsy, pr.Y + ga * rs.Y);
                k.AbVy = Mathf.Clamp(k.AbVy + rsy * (hby / dtf), -16f, 16f);
                k.AbV += rs * (hb / dtf);
            }
            if (!k.TeleHold) UpdateCamHeading(k, dtf, doReset);
            TrackSubjectY(k, dtf);
            k.Speed = Mathf.Lerp(a.Sp, b.Sp, _alpha);
            k.Fwd = new Vector3(Mathf.Sin(yaw), 0, -Mathf.Cos(yaw));
            k.GroundY = pos.Y;
            // the sim's body pose (KartBody: suspension, lean, lips, flights, roll-overs; null = 0), pose Ry(-H) Rx(Pt) Rz(-Rl)
            TiltSpring(k, Mathf.LerpAngle(a.Pt ?? 0f, b.Pt ?? 0f, _alpha), -Mathf.LerpAngle(a.Rl ?? 0f, b.Rl ?? 0f, _alpha), dt);
        }
    }

    private float PitchAt(Vector3 pos, Vector3 fwd)
    {
        float y = pos.Y;
        var g1 = _model.GroundAt(pos.X + fwd.X * 1.1f, pos.Z + fwd.Z * 1.1f, y + 0.9f, null);
        var g0 = _model.GroundAt(pos.X - fwd.X * 1.1f, pos.Z - fwd.Z * 1.1f, y + 0.9f, null);
        if (!g1.Has || !g0.Has) return 0;
        return Mathf.Clamp(Mathf.Atan2(g1.Y - g0.Y, 2.2f), -0.7f, 0.7f);
    }

    private static Color SnowLightOf(DirectionalLight3D sun)
    {
        var c = sun.LightColor.Lerp(Colors.White, 0.55f);
        float e = Mathf.Clamp(0.45f + sun.LightEnergy * 0.35f, 0.65f, 1.1f);
        return new Color(c.R * e, c.G * e, c.B * e);
    }

    /// <summary>0 snow, 1 ice, 2 slush, 3 deep snow (the spray and tracks of the kart rig).</summary>
    private static readonly System.Text.RegularExpressions.Regex SoftWords = new("snow|powder|drift|slush|mud|dirt|ground|grass", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);
    private static readonly System.Text.RegularExpressions.Regex IceWords = new("ice|glacier|frozen|frost", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>What a point of the arena is made of for tyre marks: surface 0..3 as <see cref="SurfaceOf"/>, <paramref name="hard"/> for road, wood, biscuit and platforms, <paramref name="moving"/> for discs and conveyors.</summary>
    /// <summary>The arena ground under (x, z) for a kart at height y (its tyres stand on it), NaN where there is none.</summary>
    private float DrawnGround(float x, float z, float y)
    {
        var g = _model.GroundAt(x, z, y + 0.6f, null);
        return g.Has ? g.Y : float.NaN;
    }

    private static readonly bool SpinTest = Args.Has("pop-spintest");
    private int _spinFrames;
    private int SurfaceAt(Vector3 pos, int state, out bool hard, out bool moving)
    {
        hard = false; moving = false;
        if (state is 2 or 3 or 4) return 0;
        var g = _model.GroundAt(pos.X, pos.Z, pos.Y + 0.9f, null);
        int surf = _model.SurfaceAt(pos.X, pos.Z, pos.Y, g) switch
        {
            RallySurface.Ice or RallySurface.Icing => 1,
            RallySurface.Slush or RallySurface.Mud => 2,
            RallySurface.DeepSnow => 3,
            _ => 0,
        };
        if (g.Has && surf == 0)
        {
            string mat = g.Kind switch { 0 => _model.Floors[g.Index].Material, 1 => _model.Ramps[g.Index].Material, _ => _model.Spirals[g.Index].Material } ?? "";
            if (IceWords.IsMatch(mat) && !mat.Contains("snow", StringComparison.OrdinalIgnoreCase)) surf = 1;
            else if (mat.Length > 0 && !SoftWords.IsMatch(mat)) hard = true;
        }
        if (surf == 0 && !hard && g.Has && g.Y > 0.3f && g.Kind == 0 && _model.Floors[g.Index].Surface == RallySurface.Road && _model.Floors[g.Index].Material is { Length: > 0 } m2 && !SoftWords.IsMatch(m2)) hard = true;
        if (hard || surf == 1)
            foreach (var e in _model.Elements)
            {
                if (e.Code is not (PopEl.Conveyor or PopEl.Disc or PopEl.Drum)) continue;
                if (MathF.Abs(e.Y - pos.Y) < 1.2f && PopGeom.Contains(e.Data, pos.X, pos.Z)) { moving = true; break; }
            }
        return surf;
    }

    private int SurfaceOf(K k)
    {
        if (k.State is 2 or 3 or 4) return 0;
        var g = _model.GroundAt(k.Pos.X, k.Pos.Z, k.Pos.Y + 0.9f, null);
        return _model.SurfaceAt(k.Pos.X, k.Pos.Z, k.Pos.Y, g) switch
        {
            RallySurface.Ice or RallySurface.Icing => 1,
            RallySurface.Slush or RallySurface.Mud => 2,
            RallySurface.DeepSnow => 3,
            _ => 0,
        };
    }

    /// <summary>States whose actor stands on the ground (drive, drift, knocked out, gremlin, gremlin out, gremlin wound): drawn on the visual snow surface.</summary>
    private static bool GroundedState(int s) => s is 0 or 1 or 5 or 7 or 8 or 9;

    private void PoseKarts(double dt)
    {
        _frameNo++;
        var cams = Cams();
        foreach (var k in _list)
        {
            if (!k.Has) { k.Rig.Root.Visible = false; continue; }
            var rk = k.B;
            float camDist = 1e9f;
            foreach (var c in cams) camDist = Math.Min(camDist, (c - k.Pos).Length());
            float rel = GroundedState(k.State) ? (LegacySnow ? _scene.ReliefAt(k.Pos.X, k.Pos.Z) : _scene.RideOffset(k.Pos.X, k.Pos.Z, k.Pos.Y)) : 0f;
            if (GroundedState(k.State) && !Practice) SnowDiag(k, k.Pos.Y + rel);
            var pose = new PopKartPose
            {
                Id = k.Id, State = k.State, Balloons = rk.B, Car = k.Car, Tier = rk.Dt, Orbit = rk.Or,
                Pos = k.Pos + new Vector3(0, rel, 0), Vel = k.Vel, Yaw = k.Yaw, Pitch = k.Pitch, Roll = k.Roll, Speed = k.Speed,
                Invuln = rk.Iv != 0, Ghost = rk.Gh != 0, Boost = rk.Bo != 0, Ram = rk.Rm != 0, Shield = rk.Sh != 0, Mirror = rk.Mi != 0, Holly = rk.Ho != 0, Fx = rk.Fx ?? 0,
            };
            if ((_frameNo + k.Index) % 4 == 0 || camDist < 25) { k.Rig.Surface = SurfaceAt(k.Pos, k.State, out bool hd, out bool mv); k.Rig.Hard = hd; k.Rig.Moving = mv; }
            k.Rig.GroundY = k.GroundY + rel;
            k.Rig.Apply(pose, dt, Age, camDist, k.State != 6 && !ReplayShown);
        }
    }

    // ---- snow-over-wheels diagnostic: how often is snow (terrain mesh or a puff) more than 5 cm above a grounded kart's wheels
    private int _snLogs; private long _snKf, _snMesh, _snPuff, _snSolid, _snAny; private float _snWorst;
    private static readonly bool LegacySnow = System.Environment.GetEnvironmentVariable("POP_LEGACY_SNOW") == "1";

    private void SnowDiag(K k, float wheelY)
    {
        var p = k.Pos;
        float mesh = _scene.MeshHeightAt(p.X, p.Z);
        if (wheelY > mesh + 0.15f) return;   // airborne or on a deck above the ground mesh
        _snKf++;
        bool m = mesh - wheelY > 0.05f, pf = false, so = false;
        float worst = mesh - wheelY;
        foreach (var b in _scene.SnowBlobs)
        {
            float dx = p.X - b.X, dz = p.Z - b.Z, cs = MathF.Cos(b.Rot), sn = MathF.Sin(b.Rot);
            float lx = (dx * cs - dz * sn) / (b.Ax + 0.4f), lz = (dx * sn + dz * cs) / (b.Az + 0.4f);
            if (lx * lx + lz * lz > 1f) continue;
            if (b.Y0 < wheelY + 1.2f && b.Y1 > wheelY + 0.05f) { pf = true; worst = MathF.Max(worst, b.Y1 - wheelY); }
        }
        if (_scene.InsideSolid(new Vector3(p.X, wheelY + 0.1f, p.Z))) so = true;
        if (m) _snMesh++; if (pf) _snPuff++; if (so) _snSolid++;
        if (m || pf || so) { _snAny++; if (worst > _snWorst) _snWorst = worst; }
        if ((m || pf) && _snLogs < 40 && _snKf % 7 == 0)
        {
            _snLogs++;
            Log.Info("pop", $"snow sample: pos=({p.X:0.0},{p.Z:0.0}) wheel={wheelY:0.00} simY={p.Y:0.00} mesh={mesh:0.00} relief={_scene.ReliefAt(p.X, p.Z):0.00} mesh={m} puff={pf} solid={so} state={k.State} {(so ? _scene.SolidInfo(new Vector3(p.X, wheelY + 0.1f, p.Z)) : "")}");
        }
    }

    private void LogSnowDiag() => Log.Info("pop", $"snow-over-wheels: kartFrames={_snKf} meshAbove5cm={_snMesh * 100.0 / Math.Max(1, _snKf):0.00}% puffOver={_snPuff * 100.0 / Math.Max(1, _snKf):0.00}% insideSolid={_snSolid * 100.0 / Math.Max(1, _snKf):0.00}% any={_snAny * 100.0 / Math.Max(1, _snKf):0.00}% worst={_snWorst:0.00}m legacy={LegacySnow}");

    private readonly Dictionary<int, float> _kartFade = new();
    private readonly Dictionary<int, float> _repFade = new();
    /// <summary>Karts that are not the subject and stand between a camera and its subject, or within a few metres of a camera, dither away (live and replay copies).</summary>
    private void FadeKarts(double dt)
    {
        var cams = Cams();
        var subs = Subjects();
        var cn = new List<System.Numerics.Vector3>(cams.Count);
        foreach (var c in cams) cn.Add(new System.Numerics.Vector3(c.X, c.Y, c.Z));
        var sn = new List<System.Numerics.Vector3>(subs.Count);
        foreach (var s in subs) sn.Add(new System.Numerics.Vector3(s.X, s.Y + 0.8f, s.Z));
        float k = 1f - MathF.Exp(-(float)dt * 10f);
        void One(PopKartRig rig, Vector3 pos, Dictionary<int, float> store, bool visible)
        {
            float target = 0f;
            if (visible)
            {
                bool isSubject = false;
                foreach (var s in subs) if ((s - pos).LengthSquared() < 1.2f * 1.2f) { isSubject = true; break; }
                if (!isSubject) target = Shared.OcclusionMath.FadeAmount(new System.Numerics.Vector3(pos.X, pos.Y + 0.9f, pos.Z), 2.2f, cn, sn, 3.2f, 1.1f);
            }
            store.TryGetValue(rig.Id, out float cur);
            cur += (target - cur) * k;
            if (target == 0f && cur < 0.02f) cur = 0f;
            store[rig.Id] = cur;
            rig.SetDissolve(cur);
        }
        foreach (var kk in _list) if (kk.Has && kk.Rig is not null) One(kk.Rig, kk.Pos, _kartFade, kk.Rig.Root.Visible && !ReplayShown);
        foreach (var r in _repRig.Values) One(r, r.Root.GlobalPosition, _repFade, r.Root.Visible && ReplayShown);
    }

    private List<Vector3> Cams()
    {
        var l = new List<Vector3>(4);
        if (_split) foreach (var c in _cells) l.Add(c.Cam.GlobalPosition); else l.Add(_cam.GlobalPosition);
        return l;
    }

    private List<Vector3> Subjects()
    {
        var l = new List<Vector3>(4);
        if (_split) foreach (var c in _cells) l.Add(c.Kart.Pos);
        else
        {
            if (Find(_dir.Target) is { } t1) l.Add(t1.Pos);
            if (Find(_dir.Target2) is { } t2) l.Add(t2.Pos);
            if (_hl.Current is { } s && Find(s.Subject) is { } hs) l.Add(hs.Pos);
            if (ReplayShown) foreach (var rs in _repState) if (_rd.Segment is { } sg && (rs.Id == sg.Clip.Event.Actor || rs.Id == sg.Clip.Event.Other)) l.Add(new Vector3(rs.X, rs.Y, rs.Z));
        }
        return l;
    }

    private void UpdateMusic(PopFrame f, bool started)
    {
        if (Practice) { if (started && _music.State == PopMusic.Lobby) { _music.Update(Age, true, false, N, f.Al, f.Left, _timeLimit, false); Mg.Music("pop"); } return; }
        var z = PopZoneLogic.Compute(f.Zr, f.Zn, f.Zt, f.Sk, _scene.Radius);
        _lastZoneOn = PopZoneLogic.IsLastStage(z);
        if (_music.Update(Age, started, Ended, N, f.Al, f.Left, _timeLimit, _lastZoneOn))
        {
            Log.Info("pop", $"music -> {_music.Track} (alive {f.Al}, left {f.Left:0}s)");
            if (_music.State == PopMusic.Final) Mg.MusicIntensity(true, 1.4f); else Mg.Music(_music.Track);
        }
    }

    // ------------------------------------------------------------------ HUD and tags

    private void UpdateHud(PopFrame f, List<K> order, bool started)
    {
        _hud.Started = started || Ended; _hud.Ended = Ended; _hud.Left = f.Left; _hud.TimeLimit = _timeLimit;
        _hud.Zr = f.Zr; _hud.Zn = f.Zn; _hud.Zt = f.Zt; _hud.Sk = f.Sk; _hud.Alive = f.Al; _hud.Players = N;
        while (_hud.Rows.Count > _list.Count) _hud.Rows.RemoveAt(_hud.Rows.Count - 1);
        for (int i = 0; i < _list.Count; i++)
        {
            var k = _list[i];
            if (_hud.Rows.Count <= i) _hud.Rows.Add(new PopRow());
            var r = _hud.Rows[i];
            r.Id = k.Id; r.Seat = k.Seat; r.Balloons = k.Balloons; r.Pops = k.Pops; r.State = k.State; r.OutOrder = k.OutOrder; r.Name = k.Name;
            r.Map = new Vector2(k.Pos.X, k.Pos.Z); r.Heading = k.Yaw;
        }
        var bx = _hud.Map.BoxUp;
        if (f.Bx is { } bu) for (int i = 0; i < bx.Length && i < bu.Length; i++) bx[i] = bu[i] != 0;
        if (!_split)
        {
            _hud.CamPos = new Vector2(_cam.GlobalPosition.X, _cam.GlobalPosition.Z);
            var fw = -_cam.GlobalBasis.Z; _hud.CamHeading = Mathf.Atan2(fw.X, -fw.Z); _hud.CamValid = true;
        }
        _hud.Hot.Clear();
        foreach (var (id, until) in _hot) if (until > Age) _hud.Hot.Add(id);
        foreach (int id in _hl.Involved()) _hud.Hot.Add(id);
        if (_dir.Target >= 0) _hud.Hot.Add(_dir.Target);
        if (_dir.Target2 >= 0) _hud.Hot.Add(_dir.Target2);
    }

    private void UpdateTags(double dt)
    {
        if ((ReplayShown || _santa?.CutActive == true) && _bcastTags is not null) { foreach (var t in _bcastTags.Tags.Values) t.Visible = false; return; }
        if (_repTags is not null) foreach (var t in _repTags.Tags.Values) t.Visible = false;
        if (_split) { foreach (var c in _cells) DriveTags(c.Tags, 50, dt); }
        else DriveTags(_bcastTags!, N > 12 ? 52 : 70, dt);
    }

    /// <summary>True when a tag sits over one of the HUD panels (balloon strip, map, standings, inset): tags never draw over HUD.</summary>
    private bool InHudPanel(Control tag)
    {
        var s = Hud2D.Size;
        if (s.X < 10) return false;
        var c = tag.GlobalPosition + tag.Size / 2;
        float x = c.X / s.X, y = c.Y / s.Y;
        float left = N > 12 ? 0.29f : 0.23f;
        if (x < left && y < 0.70f) return true;
        if (x > 0.80f && y < 0.40f) return true;
        if (x > 0.80f && y > 0.66f && y < 0.90f) return true;
        if (_ov is { PipOn: true } && x > 0.74f && y > 0.40f && y < 0.68f) return true;
        if (y < 0.10f && x > 0.38f && x < 0.62f) return true;
        return false;
    }

    /// <summary>Pop tags always carry the numbered badge: the radar marks each kart with the same badge (PopHud.Map.cs). They fold to the
    /// badge alone where they overlap only with labelStyle = badge (MgView.DeclutterTags).</summary>
    protected override bool TagBadges => true;

    private void DriveTags(TagLayer layer, float range, double dt)
    {
        var cam = layer.Cam;
        if (!cam.IsInsideTree()) return;
        var camPos = cam.GlobalPosition;
        foreach (var k in _list)
        {
            bool show = k.Has && k.State is not (6 or 8) && (k.Pos - camPos).Length() < range && !cam.IsPositionBehind(k.Pos);
            if (!layer.Tags.TryGetValue(k.Id, out var tag))
            {
                if (!show) continue;
                float size = N <= 12 ? 30 : 26;
                tag = MgNameTag.Create(k.Seat, k.Name, size, N > 12, marker: TagBadges);
                tag.LifeFill = false;
                layer.Parent.AddChild(tag);
                layer.Tags[k.Id] = tag;
            }
            if (!show) { tag.Visible = false; continue; }
            tag.Follow(cam, k.Pos + new Vector3(0, TagAnchor, 0), TagLift, dt, 0);
            tag.SetDimmed(k.State is 5 or 7 or 9);
            // no hearts: the balloons over the kart already show how many are left
            if (!_split && InHudPanel(tag)) tag.Visible = false;
        }
        DeclutterTags(layer.Tags.Values, t => t.Slot == (Find(_dir.Target)?.Seat ?? -1) || t.Slot == (Find(_dir.Target2)?.Seat ?? -1));
    }

    // ------------------------------------------------------------------ end of the match

    protected override void GameOver(HashSet<int>? winnerIds)
    {
        if (!MarkEnded()) return;
        Mg.Sfx("cheer_big", -2, 1f, 1.0);
        var w = _list.FirstOrDefault(k => winnerIds?.Contains(k.Id) == true) ?? _list.OrderBy(k => k.Place).FirstOrDefault();
        if (w is not null) { if (_celebAt < 0) w.Rig.OnWin(); _pfx.Confetti(w.Pos + new Vector3(0, 2.8f, 0), 30); _winnerId = w.Id; }
        if (!Practice) Sting("end");
        LogCameraStats();
        Log.Info("pop", $"game over, winner {(w is null ? "-" : w.Name)}");
    }

    protected override void Finish() => LogCameraStats();
}
