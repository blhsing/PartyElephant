using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Everything a Jingle Rally frame lists in <c>Pj</c> (<see cref="RallyProj"/>): snowballs (packed snow, a puff trail), curling stones (polished granite,
/// a red handle, a spray of ice), homing robins (flapping, a red target ring on their kart), the snow owl (white, a 4 m wingspan, a blue target ring
/// on the leader and a dive), candy cane boomerangs (spinning), eggnog slicks (Pop's puddle and bottle), prank presents (an item box with a sly face that
/// hops) and jack-in-the-boxes. Each type has its launch puff and its burst when it goes (a hit, a smash, a splash). Meshes are pooled per type and
/// matched to the frame list by type, owner and nearest position (the frame carries no ids). One layer per render layer: live, and replay copies.
/// </summary>
public sealed partial class RallyItemsLayer : Node3D
{
    private sealed class Slot
    {
        public Node3D Node = null!;
        public int Ty, Owner, Target = -1, Style;
        public Vector3 Pos, Dir = new(0, 0, -1);
        public float Roll, Phase, LastA, Pitch;
        public bool Active, Used;
        public double TrailAt, MarkAt, Born;
        public Node3D[] Parts = [];
        /// <summary>The Blender model (null: the code-built stand-in in <see cref="Parts"/>).</summary>
        public RallyItemArt.Rig? Rig;
    }

    private readonly Dictionary<int, List<Slot>> _pools = new();
    private readonly uint _layer;
    private readonly Node3D _root = new() { Name = "Items" };
    private readonly RandomNumberGenerator _rng = new() { Seed = 4242 };
    private bool _quiet;

    /// <summary>The particles of this layer (the kart effects of the same layer use them too).</summary>
    public MgParticles P { get; }
    /// <summary>Where a kart is (player id), for the target rings of the homing birds.</summary>
    public Func<int, Vector3?>? KartPos { get; set; }
    /// <summary>The camera position for the near cull (solid items at the lens are hidden).</summary>
    public Vector3? CameraPos { get; set; }
    public int Active { get; private set; }

    private readonly Dictionary<(int Ty, int Owner), (Vector3 Pos, double Age)> _gone = new();
    private double _age;

    public RallyItemsLayer(uint layer, int particles = 1100)
    {
        _layer = layer;
        Name = "RallyItems_" + layer;
        AddChild(_root);
        P = new MgParticles(particles) { Layers = layer };
        KartSeeThrough.Register(P);
        PopFx.NearFade(P);
        P.UseAtlas();
        AddChild(P);
    }

    /// <summary>Where an item of <paramref name="ty"/> of <paramref name="owner"/> is, or vanished less than half a second ago.</summary>
    public bool Where(int ty, int owner, out Vector3 pos)
    {
        pos = default;
        if (_pools.TryGetValue(ty, out var list)) foreach (var s in list) if (s.Active && s.Owner == owner) { pos = s.Pos; return true; }
        if (_gone.TryGetValue((ty, owner), out var g) && _age - g.Age < 0.5) { pos = g.Pos; return true; }
        return false;
    }

    /// <summary>Hides everything at once with no bursts (a replay cut), and treats the next update's items as already there (no launch puffs).</summary>
    public void Reset()
    {
        foreach (var list in _pools.Values) foreach (var s in list) { s.Active = false; s.Node.Visible = false; }
        _quiet = true;
        Active = 0;
    }

    // ------------------------------------------------------------------ building

    private MeshInstance3D Mi(Node3D parent, Mesh mesh, Material? mat, Vector3? pos = null, bool shadow = false)
    {
        var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off, Layers = _layer };
        if (pos is { } p) mi.Position = p;
        parent.AddChild(mi);
        return mi;
    }

    private Slot Build(int ty, int owner)
    {
        var s = new Slot { Ty = ty, Owner = owner, Node = new Node3D { Name = "Item" + ty, Visible = false } };
        _root.AddChild(s.Node);
        if (BuildModel(s, ty)) { AddToPool(s); return s; }
        switch (ty)
        {
            case RallyItems.PjSnowball:
                Mi(s.Node, PopProjectileLayer.SnowballMesh(0.42f), PopProjectileLayer.SnowballMaterial, null, true).Scale = Vector3.One * 1.35f;
                break;
            case RallyItems.PjCurling:
            {
                var spin = new Node3D();
                s.Node.AddChild(spin);
                Mi(spin, RallyItemArt.CurlingStone, RallyItemArt.Granite, null, true);
                Mi(spin, RallyItemArt.CurlingHandle, RallyItemArt.Vcol("curlHandle", 0.3f, 0f, 0.8f, new Color("FF2030"), 0.35f), null, true);
                spin.Scale = Vector3.One * 1.55f;
                s.Parts = [spin];
                break;
            }
            case RallyItems.PjRobin:
            {
                var body = new Node3D { Scale = Vector3.One * 1.8f };
                s.Node.AddChild(body);
                Mi(body, RallyItemArt.RobinBody, RallyItemArt.Vcol("robinBody", 0.7f));
                var wings = new Node3D[2];
                for (int i = 0; i < 2; i++)
                {
                    float sx = i == 0 ? -1 : 1;
                    var piv = new Node3D { Position = new Vector3(sx * 0.2f, 0.08f, -0.02f), Scale = new Vector3(sx, 1, 1) };
                    body.AddChild(piv);
                    Mi(piv, RallyItemArt.RobinWing, RallyItemArt.Vcol("robinWing", 0.8f));
                    wings[i] = piv;
                }
                s.Parts = wings;
                break;
            }
            case RallyItems.PjOwl:
            {
                var body = new Node3D { Scale = Vector3.One * 1.3f };
                s.Node.AddChild(body);
                Mi(body, RallyItemArt.OwlBody, RallyItemArt.Vcol("owlBody", 0.75f), null, true);
                var wings = new Node3D[2];
                for (int i = 0; i < 2; i++)
                {
                    float sx = i == 0 ? -1 : 1;
                    var piv = new Node3D { Position = new Vector3(sx * 0.3f, 0.12f, -0.05f), Scale = new Vector3(sx, 1, 1) };
                    body.AddChild(piv);
                    var w = Mi(piv, RallyItemArt.OwlWing, RallyItemArt.Vcol("owlWing", 0.8f), null, true);
                    wings[i] = piv;
                }
                s.Parts = [wings[0], wings[1], body];
                break;
            }
            case RallyItems.PjCandyCane:
            {
                var spin = new Node3D();
                s.Node.AddChild(spin);
                var cane = Mi(spin, RallyItemArt.CandyCane, RallyItemArt.Vcol("cane", 0.18f, 0f, 1f), null, true);
                cane.Position = new Vector3(-0.16f, 0, -0.2f);     // spin about the cane's middle
                spin.Scale = Vector3.One * 1.25f;
                s.Parts = [spin];
                break;
            }
            case RallyItems.PjSlick:
            {
                var (puddle, bottle) = PopEggnog.Create(s.Node, _layer);
                s.Parts = bottle is null ? [puddle] : [puddle, bottle];
                break;
            }
            case RallyItems.PjPrank:
            {
                var hop = new Node3D();
                s.Node.AddChild(hop);
                s.Style = Math.Abs(owner) % 7;
                var prop = RallyProps.Get("rally_itembox_" + s.Style);
                Mi(hop, prop.Near, null, null, true);
                Mi(hop, RallyItemArt.PrankFace, RallyItemArt.Vcol("prankFace", 0.4f, 0f, 0f, new Color("FFC830"), 0.6f));
                s.Parts = [hop];
                break;
            }
            case RallyItems.PjJack:
            {
                var box = new Node3D { Scale = Vector3.One * 1.45f };
                s.Node.AddChild(box);
                Mi(box, RallyItemArt.JackBox, RallyItemArt.Vcol("jackBox", 0.4f, 0f, 0.5f), null, true);
                var head = new Node3D { Position = new Vector3(0, 0.7f, 0) };
                box.AddChild(head);
                Mi(head, RallyItemArt.JackHead, RallyItemArt.Vcol("jackHead", 0.5f));
                s.Parts = [head];
                break;
            }
            default: Mi(s.Node, new SphereMesh { Radius = 0.4f, Height = 0.8f }, RallyItemArt.Vcol("unknown")); break;
        }
        AddToPool(s);
        return s;
    }

    private void AddToPool(Slot s)
    {
        if (!_pools.TryGetValue(s.Ty, out var list)) _pools[s.Ty] = list = new List<Slot>();
        list.Add(s);
    }

    /// <summary>The Blender model of an item (assets-src/rally/it_*.py), at its drawn size; false when its glb is missing (the code-built
    /// stand-in is used). The animation code finds the model in <see cref="Slot.Rig"/> and its spinning holder in <see cref="Slot.Parts"/>[0].</summary>
    private bool BuildModel(Slot s, int ty)
    {
        string? glb = ty switch
        {
            RallyItems.PjSnowball => "it_snowball", RallyItems.PjCurling => "it_curling_stone", RallyItems.PjRobin => "it_robin", RallyItems.PjOwl => "it_snow_owl",
            RallyItems.PjCandyCane => "it_candy_cane", RallyItems.PjJack => "it_jack_box", RallyItems.PjPrank => "it_prank_face", _ => null,
        };
        if (glb is null || !RallyGlb.Exists(glb)) return false;
        var holder = new Node3D { Name = "Holder" };
        s.Node.AddChild(holder);
        string[] parts = ty switch
        {
            RallyItems.PjRobin or RallyItems.PjOwl => ["WingL", "WingR"],
            RallyItems.PjJack => ["Lid", "Crank", "Spring", "Head"],
            _ => [],
        };
        if (ty == RallyItems.PjPrank)
        {
            s.Style = Math.Abs(s.Owner) % 7;
            Mi(holder, RallyProps.Get("rally_itembox_" + s.Style).Near, null, null, true);
        }
        var rig = RallyItemArt.Model(holder, glb, _layer, ty != RallyItems.PjPrank, parts);
        if (rig is null) { holder.QueueFree(); return false; }
        s.Rig = rig;
        s.Parts = [holder];
        return true;
    }

    // ------------------------------------------------------------------ per frame

    /// <summary>Shows the items of one (interpolated) frame. <paramref name="effects"/> = false: no launch puffs or bursts (a replay scrubbing).</summary>
    public void Update(IReadOnlyList<RallyProj> pj, double age, double dt, bool effects = true)
    {
        float fdt = (float)Math.Clamp(dt, 0.0005, 0.05);
        _age = age;
        foreach (var list in _pools.Values) foreach (var s in list) s.Used = false;
        bool fx = effects && !_quiet;
        int active = 0;
        foreach (var p in pj)
        {
            var pos = new Vector3(p.X, p.Y, p.Z);
            Slot? best = null; float bd = 14f;
            if (_pools.TryGetValue(p.Ty, out var list))
            {
                foreach (var s in list)
                {
                    if (!s.Active || s.Used || s.Owner != p.O) continue;
                    float d = (s.Pos - pos).Length();
                    if (d < bd) { bd = d; best = s; }
                }
                if (best is null) foreach (var s in list) if (!s.Active && !s.Used && (p.Ty != RallyItems.PjPrank || s.Style == Math.Abs(p.O) % 7)) { best = s; break; }
            }
            bool isNew = false;
            if (best is null) { best = Build(p.Ty, p.O); isNew = true; }
            else if (!best.Active) isNew = true;
            if (isNew)
            {
                best.Owner = p.O; best.Pos = pos; best.Dir = new Vector3(Mathf.Sin(p.H), 0, -Mathf.Cos(p.H)); best.Phase = _rng.Randf() * 6f; best.Roll = 0; best.Born = age; best.Pitch = 0;
                if (fx && p.A < 0.2f) Launch(p.Ty, pos, best.Dir);
            }
            best.Used = true; best.Active = true; best.LastA = p.A; best.Target = p.Tg ?? -1; active++;
            var delta = pos - best.Pos;
            Animate(best, p, pos, delta, age, fdt, fx);
            best.Pos = pos;
        }
        foreach (var list in _pools.Values)
            foreach (var s in list)
                if (s.Active && !s.Used)
                {
                    s.Active = false; s.Node.Visible = false;
                    _gone[(s.Ty, s.Owner)] = (s.Pos, age);
                    if (fx) Burst(s);
                }
        _quiet = false;
        Active = active;
        if (CameraPos is { } cp)
            foreach (var list in _pools.Values)
                foreach (var s in list)
                    if (s.Active && s.Ty is not RallyItems.PjSlick && s.Node.GlobalPosition.DistanceTo(cp) < (s.Ty == RallyItems.PjOwl ? 2.6f : 1.3f)) s.Node.Visible = false;
    }

    private void Animate(Slot s, in RallyProj p, Vector3 pos, Vector3 delta, double age, float dt, bool fx)
    {
        var n = s.Node;
        n.Visible = true;
        var flat = new Vector3(delta.X, 0, delta.Z);
        if (flat.LengthSquared() > 1e-5f) s.Dir = s.Dir.Lerp(flat.Normalized(), Mathf.Clamp(dt * 14f, 0, 1)).Normalized();
        else if (p.Ty is RallyItems.PjRobin or RallyItems.PjOwl) s.Dir = new Vector3(Mathf.Sin(p.H), 0, -Mathf.Cos(p.H));
        float yaw = Mathf.Atan2(s.Dir.X, -s.Dir.Z);
        float t = (float)age;
        float fadeEnd = Mathf.Clamp((1f - p.A) / 0.12f, 0f, 1f);
        var up = Vector3.Up;
        switch (p.Ty)
        {
            case RallyItems.PjSnowball:
                n.Position = pos;
                s.Roll += delta.Length() / 0.5f;
                n.Basis = new Basis(up, -yaw) * new Basis(Vector3.Right, -s.Roll);
                if (fx && s.TrailAt < age - 0.025)
                {
                    s.TrailAt = age;
                    P.Emit(MgParticles.Shape.Puff, pos, new Vector3(_rng.RandfRange(-0.3f, 0.3f), _rng.RandfRange(0.1f, 0.6f), _rng.RandfRange(-0.3f, 0.3f)), new Color("F4F8FF"), 0.5f, 0.3f, 0.75f, -0.2f, 2f, 0, 0.7f);
                    P.Emit(MgParticles.Shape.Sparkle, pos, Vector3.Zero, new Color("BFE6FF"), 0.22f, 0.6f, 0.1f);
                }
                break;
            case RallyItems.PjCurling:
            {
                n.Position = pos - up * 0.3f;
                n.Basis = new Basis(up, -yaw);
                s.Roll += dt * 2.4f;
                if (s.Parts.Length > 0) s.Parts[0].Rotation = new Vector3(0, s.Roll, 0);
                if (fx && s.TrailAt < age - 0.04 && delta.LengthSquared() > 1e-4f)
                {
                    s.TrailAt = age;
                    var side = new Vector3(-s.Dir.Z, 0, s.Dir.X);
                    foreach (float sd in new[] { -0.5f, 0.5f })
                        P.Emit(MgParticles.Shape.Puff, pos - up * 0.25f + side * sd - s.Dir * 0.5f, side * sd * 3f + up * 0.8f, new Color("EEF6FF"), 0.45f, 0.25f, 0.7f, 1f, 2.5f, 0, 0.75f);
                    P.Emit(MgParticles.Shape.Sparkle, pos - up * 0.28f - s.Dir * 0.6f, Vector3.Zero, new Color("D8F0FF"), 0.25f, 0.4f, 0.05f);
                }
                break;
            }
            case RallyItems.PjRobin:
            {
                float flap = Mathf.Sin(t * 26f + s.Phase) * 0.95f;
                n.Position = pos + up * (Mathf.Sin(t * 13f + s.Phase) * 0.08f);
                n.Basis = new Basis(up, -yaw);
                if (s.Rig is { } rr) { rr.Pose("WingL", new Basis(Vector3.Back, flap)); rr.Pose("WingR", new Basis(Vector3.Back, -flap)); }
                else if (s.Parts.Length == 2) { s.Parts[0].Rotation = new Vector3(0, 0, -flap); s.Parts[1].Rotation = new Vector3(0, 0, flap); }
                if (fx && s.TrailAt < age - 0.045)
                {
                    s.TrailAt = age;
                    P.Emit(MgParticles.Shape.Sparkle, pos, Vector3.Zero, new Color("FF7A5A"), 0.35f, 0.45f, 0.05f);
                    if (_rng.Randf() < 0.3f) P.Emit(MgParticles.Shape.Feather, pos, new Vector3(_rng.RandfRange(-1, 1), 0.5f, _rng.RandfRange(-1, 1)), new Color("B4442E"), 0.9f, 0.16f, 0.12f, 2f, 2f, _rng.RandfRange(-8, 8));
                }
                if (fx) TargetRing(s, age, new Color("FF4A3A"), 0.3, 3.2f);
                break;
            }
            case RallyItems.PjOwl:
            {
                // glides with slow deep beats; the dive pitches the nose down
                float climb = dt > 0 ? delta.Y / Math.Max(1e-3f, delta.Length()) : 0;
                s.Pitch = Mathf.Lerp(s.Pitch, Mathf.Clamp(climb * 1.6f, -0.9f, 0.4f), Mathf.Clamp(dt * 6f, 0, 1));
                bool diving = s.Pitch < -0.25f;
                float beat = diving ? -0.7f : Mathf.Sin(t * 6.5f + s.Phase) * 0.55f + 0.1f;
                n.Position = pos + up * (diving ? 0 : Mathf.Sin(t * 6.5f + s.Phase - 1f) * 0.12f);
                n.Basis = new Basis(up, -yaw) * new Basis(Vector3.Right, s.Pitch) * new Basis(Vector3.Back, Mathf.Sin(t * 1.3f) * 0.12f);
                if (s.Rig is { } ro)
                {
                    ro.Pose("WingL", new Basis(Vector3.Up, diving ? -0.5f : 0) * new Basis(Vector3.Back, beat));
                    ro.Pose("WingR", new Basis(Vector3.Up, diving ? 0.5f : 0) * new Basis(Vector3.Back, -beat));
                }
                else if (s.Parts.Length >= 2) { s.Parts[0].Rotation = new Vector3(0, diving ? 0.5f : 0, -beat); s.Parts[1].Rotation = new Vector3(0, diving ? -0.5f : 0, beat); }
                if (fx && s.TrailAt < age - 0.03)
                {
                    s.TrailAt = age;
                    var side = new Vector3(-s.Dir.Z, 0, s.Dir.X);
                    foreach (float sd in new[] { -1f, 1f })
                        P.Emit(MgParticles.Shape.Puff, pos + side * sd * 2f, up * 0.2f, new Color("E8F4FF"), 0.6f, 0.25f, 0.8f, -0.2f, 1.5f, 0, 0.55f);
                    P.Emit(MgParticles.Shape.Flake, pos + new Vector3(_rng.RandfRange(-1.5f, 1.5f), 0, _rng.RandfRange(-1.5f, 1.5f)), up * -0.6f, Colors.White, 1.0f, 0.24f, 0.14f, 0.6f, 1f, _rng.RandfRange(-4, 4));
                    if (_rng.Randf() < 0.25f) P.Emit(MgParticles.Shape.Feather, pos, new Vector3(_rng.RandfRange(-1, 1), 0.3f, _rng.RandfRange(-1, 1)), new Color("F4F6F8"), 1.2f, 0.22f, 0.16f, 1.5f, 2f, _rng.RandfRange(-6, 6));
                }
                if (fx) TargetRing(s, age, new Color("7FD0FF"), 0.25, 5.5f);
                break;
            }
            case RallyItems.PjCandyCane:
            {
                n.Position = pos;
                n.Basis = Basis.Identity;
                if (s.Parts.Length > 0) s.Parts[0].Rotation = new Vector3(0.18f, t * -15f + s.Phase, 0);
                if (fx && s.TrailAt < age - 0.03)
                {
                    s.TrailAt = age;
                    float a = t * -15f;
                    var tip = new Vector3(Mathf.Sin(a) * 1.1f, 0, Mathf.Cos(a) * 1.1f);
                    P.Emit(MgParticles.Shape.Sparkle, pos + tip, Vector3.Zero, new Color("FF4058"), 0.3f, 0.42f, 0.05f);
                    P.Emit(MgParticles.Shape.Sparkle, pos - tip, Vector3.Zero, Colors.White, 0.3f, 0.42f, 0.05f);
                }
                break;
            }
            case RallyItems.PjSlick:
            {
                n.Position = new Vector3(pos.X, pos.Y + 0.02f, pos.Z);
                n.Rotation = new Vector3(0, -((s.Owner * 2.4f) % Mathf.Tau), 0);
                float grow = Mathf.Min(1f, 0.25f + (float)(age - s.Born) * 3f);
                if (s.Parts.Length > 0 && s.Parts[0] is MeshInstance3D pud)
                {
                    pud.Scale = new Vector3(grow, 1f, grow) * (0.95f * (0.85f + 0.15f * fadeEnd));
                    pud.SetInstanceShaderParameter("fade", fadeEnd);
                }
                if (s.Parts.Length > 1) s.Parts[1].Scale = Vector3.One * PopEggnog.BottleScale * Mathf.Max(0.01f, Mathf.Min(1f, fadeEnd * 1.5f));
                if (fx && s.TrailAt < age - 0.35)
                {
                    s.TrailAt = age;
                    float r = _rng.RandfRange(0, 2f), a2 = _rng.RandfRange(0, Mathf.Tau);
                    P.Emit(MgParticles.Shape.Sparkle, pos + new Vector3(Mathf.Sin(a2) * r, 0.1f, Mathf.Cos(a2) * r), Vector3.Zero, new Color("FFF6D8"), 0.4f, 0.35f, 0.04f);
                }
                break;
            }
            case RallyItems.PjPrank:
            {
                // a box like the real ones, but it shuffles and hops now and then (and it has a face)
                n.Position = pos;
                n.Basis = new Basis(up, t * 0.5f + s.Phase);
                float cyc = (t + s.Phase) % 1.7f;
                float hop = cyc < 0.35f ? Mathf.Sin(cyc / 0.35f * Mathf.Pi) * 0.35f : 0f;
                float wig = cyc < 0.5f ? Mathf.Sin(cyc * 40f) * 0.12f * (1f - cyc / 0.5f) : 0f;
                float pop = Mg.EaseOutBack(Mathf.Min(1f, (float)(age - s.Born) * 4f));
                if (s.Parts.Length > 0) { s.Parts[0].Position = up * hop; s.Parts[0].Rotation = new Vector3(0, 0, wig); s.Parts[0].Scale = Vector3.One * pop * (0.4f + 0.6f * fadeEnd); }
                break;
            }
            case RallyItems.PjJack:
            {
                n.Position = pos;
                n.Rotation = new Vector3(0, s.Phase, 0);
                float pop = Mg.EaseOutBack(Mathf.Min(1f, (float)(age - s.Born) * 4f));
                n.Scale = Vector3.One * pop * (0.4f + 0.6f * fadeEnd);
                float bob = 0.5f + 0.5f * Mathf.Sin(t * 4f + s.Phase);
                if (s.Rig is { } rj)
                {
                    // the lid flies open, the jester rides the spring up and down, the crank keeps turning
                    float k = 0.3f + bob * 0.7f, open = Mathf.Min(1f, (float)(age - s.Born) * 5f);
                    rj.Pose("Lid", new Basis(Vector3.Right, -1.9f * open));
                    rj.Pose("Crank", new Basis(Vector3.Right, t * 7f));
                    rj.Scale("Spring", new Vector3(1, k, 1));
                    if (rj.Parts.TryGetValue("Head", out var hd) && rj.Parts.TryGetValue("Spring", out var sp))
                    {
                        float len = hd.Pivot.Origin.Y - sp.Pivot.Origin.Y;
                        rj.Pose("Head", new Basis(Vector3.Up, Mathf.Sin(t * 3f) * 0.4f) * new Basis(Vector3.Back, Mathf.Sin(t * 5f) * 0.12f), Vector3.Up * (len * (k - 1f)));
                    }
                }
                else if (s.Parts.Length > 0) { s.Parts[0].Scale = new Vector3(1, Mathf.Max(0.05f, 0.3f + bob * 0.7f), 1); s.Parts[0].Rotation = new Vector3(0, Mathf.Sin(t * 3f) * 0.4f, Mathf.Sin(t * 5f) * 0.12f); }
                break;
            }
            default: n.Position = pos; break;
        }
    }

    /// <summary>A pulsing ring on the road under the kart a homing bird hunts.</summary>
    private void TargetRing(Slot s, double age, Color c, double every, float size)
    {
        if (s.Target < 0 || KartPos?.Invoke(s.Target) is not { } kp || s.MarkAt > age - every) return;
        s.MarkAt = age;
        P.Emit(MgParticles.Shape.GroundRing, kp + Vector3.Up * 0.15f, Vector3.Zero, c, 0.45f, size, size * 0.35f, alpha: 0.9f);
    }

    // ------------------------------------------------------------------ launch and burst

    private void Launch(int ty, Vector3 pos, Vector3 dir)
    {
        var up = Vector3.Up;
        switch (ty)
        {
            case RallyItems.PjSnowball or RallyItems.PjCandyCane:
                P.Emit(MgParticles.Shape.Sparkle, pos, Vector3.Zero, Colors.White, 0.18f, 0.5f, 2.2f);
                P.Emit(MgParticles.Shape.Ring, pos, Vector3.Zero, ty == RallyItems.PjCandyCane ? new Color("FF8A9A") : Colors.White, 0.28f, 0.4f, 2.6f, alpha: 0.85f);
                for (int i = 0; i < 6; i++) P.Emit(MgParticles.Shape.Puff, pos, dir * _rng.RandfRange(1f, 4f) + RandV(1.2f), new Color("F4F8FF"), 0.45f, 0.3f, 0.9f, -0.3f, 3f, 0, 0.75f);
                break;
            case RallyItems.PjCurling:
                P.Emit(MgParticles.Shape.Ring, pos, Vector3.Zero, new Color("D8E6F4"), 0.3f, 0.5f, 3f, alpha: 0.8f);
                for (int i = 0; i < 8; i++) P.Emit(MgParticles.Shape.Puff, pos - up * 0.2f, dir * _rng.RandfRange(1f, 3f) + RandV(1.5f), new Color("EEF6FF"), 0.5f, 0.3f, 0.9f, 1f, 3f, 0, 0.75f);
                break;
            case RallyItems.PjRobin:
                P.Emit(MgParticles.Shape.Ring, pos, Vector3.Zero, new Color("FF8A6A"), 0.3f, 0.4f, 2.6f, alpha: 0.85f);
                for (int i = 0; i < 10; i++) P.Emit(MgParticles.Shape.Feather, pos, RandV(3f) + up, i % 2 == 0 ? new Color("C8452E") : new Color("F2A25C"), 1.0f, 0.18f, 0.12f, 3f, 2f, _rng.RandfRange(-10, 10));
                break;
            case RallyItems.PjOwl:
                P.Emit(MgParticles.Shape.Sparkle, pos, Vector3.Zero, Colors.White, 0.25f, 1f, 4f);
                P.Emit(MgParticles.Shape.Ring, pos, Vector3.Zero, new Color("9FDCFF"), 0.45f, 0.8f, 6f, alpha: 0.9f);
                for (int i = 0; i < 18; i++) P.Emit(MgParticles.Shape.Flake, pos, RandV(4f) + up * 2f, Colors.White, 1.2f, 0.32f, 0.16f, 1.5f, 1.5f, _rng.RandfRange(-5, 5));
                for (int i = 0; i < 10; i++) P.Emit(MgParticles.Shape.Feather, pos, RandV(3f) + up, new Color("F4F6F8"), 1.4f, 0.26f, 0.18f, 1.5f, 2f, _rng.RandfRange(-6, 6));
                break;
            case RallyItems.PjSlick:
                for (int i = 0; i < 12; i++) P.Emit(MgParticles.Shape.Drop, pos + up * 0.6f, RandV(2.5f) + up * 2f, new Color("F6EBC8"), 0.6f, 0.2f, 0.14f, 9f, 0.5f);
                break;
            case RallyItems.PjPrank or RallyItems.PjJack:
                P.Emit(MgParticles.Shape.Puff, pos + up * 0.3f, up * 0.5f, new Color("F2FBFF"), 0.5f, 0.6f, 1.6f, -0.2f, 2f, 0, 0.8f);
                P.Sparks(pos + up * 0.8f, ty == RallyItems.PjPrank ? new Color("C89BFF") : Mg.Gold, 8, 3f, 0.2f, 0.5f);
                break;
        }
    }

    private Vector3 RandV(float s) => new(_rng.RandfRange(-s, s), _rng.RandfRange(-s * 0.3f, s), _rng.RandfRange(-s, s));

    /// <summary>The item is gone: a burst of its own (a used-up trap that just expires only fades).</summary>
    private void Burst(Slot s)
    {
        var pos = s.Pos; var up = Vector3.Up;
        bool expired = s.LastA > 0.96f;
        switch (s.Ty)
        {
            case RallyItems.PjSnowball:
                P.Emit(MgParticles.Shape.Sparkle, pos, Vector3.Zero, Colors.White, 0.2f, 0.6f, 3f);
                for (int i = 0; i < (expired ? 5 : 12); i++) P.Emit(MgParticles.Shape.Puff, pos, RandV(4f), new Color("F6FAFF"), 0.6f, 0.4f, 1.2f, 2f, 2.5f, 0, 0.85f);
                for (int i = 0; i < 12; i++) P.Emit(MgParticles.Shape.Dot, pos, RandV(6f) + up * 2f, Colors.White, 0.7f, 0.16f, 0.1f, 12f, 0.5f);
                break;
            case RallyItems.PjCurling:
                P.Emit(MgParticles.Shape.Ring, pos, Vector3.Zero, new Color("C8CCD4"), 0.3f, 0.6f, 3.4f, alpha: 0.85f);
                P.Sparks(pos, Colors.White, 10, 6f, 0.2f, 0.4f);
                for (int i = 0; i < 10; i++) P.Emit(MgParticles.Shape.Shard, pos, RandV(5f) + up * 2.5f, i % 3 == 0 ? new Color("C8202E") : new Color("8E9196"), 0.8f, 0.18f, 0.14f, 14f, 0.4f);
                for (int i = 0; i < 6; i++) P.Emit(MgParticles.Shape.Puff, pos, RandV(2.5f), new Color("E4ECF4"), 0.6f, 0.4f, 1.1f, 0.5f, 2.5f, 0, 0.7f);
                break;
            case RallyItems.PjRobin:
                for (int i = 0; i < 18; i++) P.Emit(MgParticles.Shape.Feather, pos, RandV(4.5f) + up * 1.5f, i % 3 == 0 ? new Color("F2A25C") : i % 3 == 1 ? new Color("C8452E") : new Color("6B4A3A"), 1.3f, 0.2f, 0.14f, 3f, 2f, _rng.RandfRange(-10, 10));
                P.Emit(MgParticles.Shape.Ring, pos, Vector3.Zero, new Color("FF7A5A"), 0.3f, 0.4f, 3f, alpha: 0.8f);
                break;
            case RallyItems.PjOwl:
                P.Emit(MgParticles.Shape.Sparkle, pos, Vector3.Zero, Colors.White, 0.3f, 1.2f, 6f);
                P.Emit(MgParticles.Shape.Ring, pos, Vector3.Zero, new Color("9FDCFF"), 0.5f, 1f, 8f, alpha: 0.9f);
                P.Emit(MgParticles.Shape.GroundRing, pos - up * 0.6f, Vector3.Zero, new Color("CFEFFF"), 0.6f, 2f, 11f, alpha: 0.9f);
                for (int i = 0; i < 16; i++) P.Emit(MgParticles.Shape.Puff, pos, RandV(6f), new Color("F6FAFF"), 0.8f, 0.6f, 1.8f, 0.5f, 2f, 0, 0.85f);
                for (int i = 0; i < 24; i++) P.Emit(MgParticles.Shape.Feather, pos, RandV(6f) + up * 2f, new Color("F4F6F8"), 1.6f, 0.28f, 0.2f, 2f, 2f, _rng.RandfRange(-8, 8));
                break;
            case RallyItems.PjCandyCane:
                P.Sparks(pos, new Color("FF4058"), 10, 4f, 0.24f, 0.5f);
                P.Sparks(pos, Colors.White, 10, 4f, 0.24f, 0.5f);
                break;
            case RallyItems.PjSlick:
                if (!expired) for (int i = 0; i < 10; i++) P.Emit(MgParticles.Shape.Drop, pos + up * 0.3f, RandV(3f) + up * 2f, new Color("F6EBC8"), 0.6f, 0.2f, 0.14f, 9f, 0.5f);
                break;
            case RallyItems.PjPrank:
                if (expired) { P.Puff(pos + up * 0.4f, 0.7f, 4, new Color("F2FBFF")); break; }
                P.Emit(MgParticles.Shape.Sparkle, pos + up * 0.5f, Vector3.Zero, new Color("FFF0C0"), 0.22f, 0.8f, 4.5f);
                P.Emit(MgParticles.Shape.Ring, pos + up * 0.5f, Vector3.Zero, new Color("FFB040"), 0.35f, 0.8f, 5f, alpha: 0.9f);
                for (int i = 0; i < 8; i++) P.Emit(MgParticles.Shape.Puff, pos + up * 0.5f, RandV(3.5f), new Color(0.55f, 0.5f, 0.48f), 0.8f, 0.5f, 1.6f, -0.5f, 2.5f, 0, 0.75f);
                for (int i = 0; i < 30; i++) P.Emit(MgParticles.Shape.Confetti, pos + up * 0.5f, RandV(7f) + up * 3f, Mg.Party[_rng.RandiRange(0, Mg.Party.Length - 1)], 1.5f, 0.2f, 0.15f, 6f, 1.6f, _rng.RandfRange(-14, 14));
                break;
            case RallyItems.PjJack:
                if (expired) { P.Puff(pos + up * 0.4f, 0.7f, 4, new Color("F2FBFF")); break; }
                P.Emit(MgParticles.Shape.Ring, pos + up * 0.8f, Vector3.Zero, new Color("B79CFF"), 0.35f, 0.6f, 4f, alpha: 0.9f);
                for (int i = 0; i < 10; i++) { var d = RandV(2f); d.Y = Math.Abs(d.Y) + 4f; P.Emit(MgParticles.Shape.Star, pos + up, d, i % 2 == 0 ? Mg.Gold : new Color("B79CFF"), 0.9f, 0.42f, 0.1f, 9f, 1f, _rng.RandfRange(-8, 8)); }
                for (int i = 0; i < 6; i++) P.Emit(MgParticles.Shape.Puff, pos + up * 0.3f, RandV(2f), new Color("F2FBFF"), 0.6f, 0.4f, 1.2f, -0.2f, 2.5f, 0, 0.8f);
                break;
        }
    }
}
