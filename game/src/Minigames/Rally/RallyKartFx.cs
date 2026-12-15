using System;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The item effects on one Jingle Rally kart, from its <c>Fx</c> bits (<see cref="RallyItems"/> Fx*): the Bauble Shield (a glass bauble round the
/// kart, gold cap and loop on top), the Golden Bell (a gold sheen on the body, a swinging bell overhead, a gold aura and rings of sound), the
/// Shooting Star (a rainbow-gold shimmer, a spinning star and a trail of stars), frost (an ice glaze with snow on top and flakes), the pudding on the
/// bonnet, the Mistletoe Magnet (a sprig over the kart on a glowing line to the kart it pulls toward), dizzy stars, the three orbiting snowballs, the
/// cocoa boost's steam and the launch sparkle. Nodes are made on first use and hidden after; one instance per kart and render layer (live and replay copies).
/// The invulnerability blink is the view's (it owns the body flash).
/// </summary>
public sealed class RallyKartFx
{
    private readonly Node3D _root, _world;
    private readonly uint _layer;
    private readonly MgParticles _p;
    private readonly GeometryInstance3D[] _body;
    private readonly Vector3 _seat, _exhaust;
    private Node3D? _shield, _bell, _bellPivot, _star, _pud, _sprig, _dizzy;
    private MeshInstance3D? _beam, _bellAura, _starAura, _frostAura;
    private readonly Node3D?[] _orbit = new Node3D?[3];
    private int _overlay = -1, _prevFx;
    private double _emitAt, _ringAt, _trailAt, _flakeAt, _steamAt;
    private float _shieldIn, _pudIn, _pudScale = 1.45f;

    /// <param name="root">The kart's root node (moves and turns with the kart).</param>
    /// <param name="world">A node in world space for the parts that span two karts (the tow line).</param>
    /// <param name="body">The body meshes that take the frost / gold / star overlay.</param>
    public RallyKartFx(Node3D root, Node3D world, uint layer, MgParticles particles, GeometryInstance3D[] body, Vector3 seat, Vector3 exhaust)
    {
        _root = root; _world = world; _layer = layer; _p = particles; _body = body; _seat = seat; _exhaust = exhaust;
    }

    private RallyItemArt.Rig? _bellRig;

    /// <summary>The Blender model <paramref name="glb"/> under <paramref name="parent"/> (front -Z), or null when its glb is missing.</summary>
    private RallyItemArt.Rig? Glb(Node3D parent, string glb, Vector3 pos, float scale = 1f, params string[] parts)
    {
        var rig = RallyItemArt.Model(parent, glb, _layer, false, parts);
        if (rig is null) return null;
        rig.Root.Position = pos;
        rig.Root.Scale = Vector3.One * scale;
        return rig;
    }

    private MeshInstance3D Mi(Node3D parent, Mesh mesh, Material mat, Vector3? pos = null)
    {
        var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = _layer };
        if (pos is { } p) mi.Position = p;
        parent.AddChild(mi);
        return mi;
    }

    private Node3D Group(string name)
    {
        var n = new Node3D { Name = name, Visible = false };
        _root.AddChild(n);
        return n;
    }

    private static void Show(Node3D? n, bool on) { if (n is not null && n.Visible != on) n.Visible = on; }

    /// <summary>Hides everything (the kart is gone or out of range).</summary>
    public void Hide()
    {
        Show(_shield, false); Show(_bell, false); Show(_star, false); Show(_pud, false); Show(_sprig, false); Show(_dizzy, false); Show(_beam, false);
        foreach (var o in _orbit) Show(o, false);
        SetOverlay(-1);
        _prevFx = 0;
    }

    private void SetOverlay(int mode)
    {
        if (mode == _overlay) return;
        _overlay = mode;
        var mat = mode < 0 ? null : RallyItemArt.Overlay(mode);
        foreach (var b in _body) if (GodotObject.IsInstanceValid(b)) b.MaterialOverlay = mat;
    }

    /// <param name="fx">The kart's effect bits.</param>
    /// <param name="towTo">Where the kart it is pulled toward is (Mistletoe Magnet), if any.</param>
    /// <param name="camDist">Distance to the camera (particles only within 90 m).</param>
    /// <param name="vel">The kart's velocity (trails are left behind, not dragged along).</param>
    public void Apply(int fx, Vector3? towTo, double age, float dt, float camDist, Vector3 vel)
    {
        var up = Vector3.Up;
        float t = (float)age;
        bool emit = camDist < 90f;
        var pos = _root.GlobalPosition;
        var basis = _root.GlobalBasis;
        int started = fx & ~_prevFx;
        _prevFx = fx;

        // ---- Bauble Shield: a glass tree bauble round the kart (a fresnel shell, a clear glossy glass skin, the gold cap and loop on top)
        bool shield = (fx & RallyItems.FxShield) != 0;
        if (shield)
        {
            if (_shield is null)
            {
                _shield = Group("Shield");
                var sph = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 28, Rings = 14 };
                Mi(_shield, sph, RallyItemArt.Aura("shield", new Color(0.42f, 0.82f, 1f), 1.0f, 2.0f)).Scale = new Vector3(1.75f, 1.45f, 2.05f);
                var glass = RallyItemArt.NearFade(new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.78f, 0.92f, 1f, 0.1f), Roughness = 0.02f, Metallic = 0.1f, MetallicSpecular = 1f, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled, ClearcoatEnabled = true, Clearcoat = 1f, ClearcoatRoughness = 0.02f, RimEnabled = true, Rim = 0.6f,
                });
                if (RallyItemArt.FxTex("bauble_glass") is { } skin)
                {
                    // the Blender-rendered blown-glass skin: etched snowflakes, a glitter band, faint thickness variation (alpha = how much it occludes)
                    glass.AlbedoTexture = skin; glass.AlbedoColor = new Color(1f, 1f, 1f, 0.95f);
                    glass.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
                }
                Mi(_shield, sph, glass).Scale = new Vector3(1.75f, 1.45f, 2.05f);
                if (Glb(_shield, "it_bauble_cap", new Vector3(0, 1.4f, 0)) is null)
                    Mi(_shield, RallyItemArt.BaubleCap, RallyItemArt.Vcol("baubleCap", 0.25f, 0.9f), new Vector3(0, 1.38f, 0));
                _shieldIn = 0;
            }
            if (!_shield.Visible && emit) { _p.Emit(MgParticles.Shape.Ring, pos + up * 0.8f, Vector3.Zero, new Color("9FE0FF"), 0.35f, 1f, 4.2f, alpha: 0.9f); _p.Sparks(pos + up * 1.6f, new Color("CFF0FF"), 12, 3.5f, 0.2f, 0.5f); }
            Show(_shield, true);
            _shieldIn = Math.Min(1f, _shieldIn + dt * 5f);
            float pop = _shieldIn < 1f ? Mg.EaseOutBack(_shieldIn) : 1f + 0.025f * Mathf.Sin(t * 4.5f);
            _shield.Position = new Vector3(0, 0.72f, 0);
            _shield.Scale = Vector3.One * pop;
            _shield.Rotation = new Vector3(0, t * 0.6f, 0.05f * Mathf.Sin(t * 1.7f));
            if (emit && age - _emitAt > 0.18)
            {
                _emitAt = age;
                var d = _p.RandDir(); d.Y = Mathf.Abs(d.Y) * 0.8f;
                _p.Emit(MgParticles.Shape.Sparkle, pos + up * 0.72f + basis * new Vector3(d.X * 1.7f, d.Y * 1.4f, d.Z * 2f), vel * 0.9f, new Color("E6F8FF"), 0.35f, 0.32f, 0.04f);
            }
        }
        else if (_shield is { Visible: true }) _shield.Visible = false;

        // ---- Golden Bell: gold sheen, a bell swinging overhead, a gold aura, rings of sound and sparkle
        bool bell = (fx & RallyItems.FxBell) != 0;
        if (bell)
        {
            if (_bell is null)
            {
                _bell = Group("Bell");
                _bellPivot = new Node3D { Position = new Vector3(0, 3.6f, 0) };
                _bell.AddChild(_bellPivot);
                _bellRig = Glb(_bellPivot, "it_golden_bell", Vector3.Zero, 1f, "Clapper");
                if (_bellRig is null)
                {
                    var b = Mi(_bellPivot, RallyItemArt.Bell, RallyItemArt.Vcol("bell", 0.22f, 0.95f, 0.4f, new Color("FFB830"), 0.25f), new Vector3(0, -1.05f, 0));
                    b.Scale = Vector3.One * 1.15f;
                }
                _bellAura = Mi(_bell, new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 24, Rings = 12 }, RallyItemArt.Aura("bell", new Color(1f, 0.78f, 0.25f), 1.1f, 1.8f), new Vector3(0, 0.75f, 0));
                _bellAura.Scale = new Vector3(1.8f, 1.5f, 2.1f);
            }
            Show(_bell, true);
            _bellPivot!.Rotation = new Vector3(0.15f * Mathf.Sin(t * 5.3f), t * 1.2f, 0.55f * Mathf.Sin(t * 7.5f));
            _bellRig?.Pose("Clapper", new Basis(Vector3.Back, -0.7f * Mathf.Sin(t * 7.5f - 0.6f)));
            _bellAura!.Scale = new Vector3(1.8f, 1.5f, 2.1f) * (1f + 0.05f * Mathf.Sin(t * 15f));
            if (emit && age - _ringAt > 0.38)
            {
                _ringAt = age;
                _p.Emit(MgParticles.Shape.GroundRing, pos + up * 0.25f, vel, new Color("FFD45A"), 0.5f, 1.5f, 7.5f, alpha: 0.85f);
                _p.Emit(MgParticles.Shape.Ring, pos + up * 2.6f, vel, new Color("FFE9A0"), 0.4f, 0.5f, 2.8f, alpha: 0.7f);
            }
            if (emit && age - _emitAt > 0.05)
            {
                _emitAt = age;
                var d = _p.RandDir();
                _p.Emit(MgParticles.Shape.Sparkle, pos + up * 1f + d * 1.6f, vel * 0.8f + d * 1.5f, Mg.Gold, 0.45f, 0.38f, 0.05f, 0f, 1f, 4f);
            }
        }
        else Show(_bell, false);

        // ---- Shooting Star: rainbow-gold shimmer, a big spinning star overhead and a trail of stars
        bool star = (fx & RallyItems.FxStar) != 0;
        if (star)
        {
            if (_star is null)
            {
                _star = Group("Star");
                if (Glb(_star, "it_star", new Vector3(0, 2.9f, 0)) is null)
                {
                    var sm = Mi(_star, RallyItemArt.Star(0.75f, "FFD84A"), RallyItemArt.Vcol("starBig", 0.2f, 0.3f, 0f, new Color("FFC830"), 1.6f), new Vector3(0, 2.9f, 0));
                    sm.Name = "StarMesh";
                }
                _starAura = Mi(_star, new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 24, Rings = 12 }, RallyItemArt.Aura("star", new Color(1f, 0.92f, 0.55f), 1.3f, 1.6f), new Vector3(0, 0.75f, 0));
                _starAura.Scale = new Vector3(1.8f, 1.5f, 2.2f);
            }
            Show(_star, true);
            if (_star.GetChildCount() > 0 && _star.GetChild(0) is Node3D sn) { sn.Rotation = new Vector3(0, t * 7f, 0); sn.Scale = Vector3.One * (1f + 0.12f * Mathf.Sin(t * 18f)); }
            if (emit && age - _trailAt > 0.025)
            {
                _trailAt = age;
                var back = basis * new Vector3(0, 0, 1);
                var side = basis * new Vector3(1, 0, 0);
                for (int i = 0; i < 2; i++)
                {
                    var c = Color.FromHsv((t * 0.9f + i * 0.5f + _p.Rand(0, 0.2f)) % 1f, 0.55f, 1f);
                    var at = pos + up * _p.Rand(0.4f, 1.6f) + back * 1.4f + side * _p.Rand(-0.9f, 0.9f);
                    _p.Emit(MgParticles.Shape.Star, at, vel * 0.25f + back * 2f + up * _p.Rand(0f, 1.2f), c, _p.Rand(0.45f, 0.75f), 0.55f, 0.08f, 0f, 1.2f, _p.Rand(-8, 8));
                }
                _p.Emit(MgParticles.Shape.Sparkle, pos + up * 0.8f + back * 1.2f, vel * 0.5f, Colors.White, 0.3f, 1.4f, 0.2f);
            }
        }
        else Show(_star, false);

        // ---- frost: an ice glaze over the body (the overlay), a pale aura and flakes swirling round
        bool frost = (fx & RallyItems.FxFrost) != 0;
        if (frost)
        {
            _frostAura ??= MakeFrostAura();
            Show(_frostAura, true);
            if ((started & RallyItems.FxFrost) != 0 && emit)
            {
                _p.Emit(MgParticles.Shape.Ring, pos + up * 0.8f, Vector3.Zero, new Color("BFE8FF"), 0.4f, 1f, 4.5f, alpha: 0.9f);
                for (int i = 0; i < 14; i++) { var d = _p.RandDir(); d.Y = Mathf.Abs(d.Y); _p.Emit(MgParticles.Shape.Flake, pos + up * 0.9f, vel * 0.6f + d * _p.Rand(2f, 5f), new Color("EAF6FF"), _p.Rand(0.7f, 1.2f), 0.3f, 0.18f, 1.5f, 1.5f, _p.Rand(-5, 5)); }
            }
            if (emit && age - _flakeAt > 0.07)
            {
                _flakeAt = age;
                float a = _p.Rand(0, Mathf.Tau);
                var o = new Vector3(Mathf.Cos(a) * 1.5f, _p.Rand(0.3f, 2f), Mathf.Sin(a) * 1.7f);
                _p.Emit(MgParticles.Shape.Flake, pos + o, vel * 0.9f + new Vector3(-o.Z, -0.4f, o.X) * 1.4f, new Color("F2FAFF"), 0.8f, 0.26f, 0.14f, 0.5f, 1f, _p.Rand(-4, 4));
            }
        }
        else Show(_frostAura, false);
        SetOverlay(star ? 2 : bell ? 1 : frost ? 0 : -1);

        // ---- the pudding on the bonnet
        bool splat = (fx & RallyItems.FxSplat) != 0;
        if (splat)
        {
            if (_pud is null)
            {
                _pud = Group("Pudding");
                _pudScale = 1f;
                if (Glb(_pud, "it_pudding", Vector3.Zero) is null)
                {
                    Mi(_pud, RallyItemArt.Pudding, RallyItemArt.Vcol("pudding", 0.35f, 0f, 0.5f, new Color("F6E6B0"), 0.12f));
                    _pudScale = 1.45f;
                }
                _pudIn = 0;
            }
            if (!_pud.Visible)
            {
                _pudIn = 0;
                if (emit) for (int i = 0; i < 16; i++) { var d = _p.RandDir(); d.Y = Mathf.Abs(d.Y) * 0.7f + 0.2f; _p.Emit(MgParticles.Shape.Drop, pos + up * 1.0f, vel + d * _p.Rand(2f, 5f), i % 3 == 0 ? new Color("F6E6B0") : new Color("4A2716"), _p.Rand(0.5f, 0.9f), 0.2f, 0.12f, 9f, 0.5f); }
            }
            Show(_pud, true);
            _pudIn = Math.Min(1f, _pudIn + dt * 6f);
            float sq = _pudIn < 1f ? Mg.EaseOutBack(_pudIn) : 1f + 0.03f * Mathf.Sin(t * 6f);
            _pud.Position = new Vector3(0, _seat.Y + 0.42f, _seat.Z - 0.62f);
            _pud.Scale = new Vector3(_pudScale * sq, _pudScale * (2f - sq), _pudScale * sq);
            if (emit && age - _steamAt > 0.22)
            {
                _steamAt = age;
                _p.Emit(MgParticles.Shape.Drop, _pud.GlobalPosition + basis * new Vector3(_p.Rand(-0.5f, 0.5f), -0.1f, _p.Rand(-0.4f, 0.4f)), vel * 0.9f + up * -0.5f, new Color("5A3020"), 0.5f, 0.16f, 0.1f, 9f, 0.3f);
            }
        }
        else Show(_pud, false);

        // ---- Mistletoe Magnet: a sprig over the kart and a glowing line to the kart it pulls toward
        bool tow = (fx & RallyItems.FxTow) != 0;
        if (tow)
        {
            _sprig ??= MakeSprig();
            Show(_sprig, true);
            _sprig.Position = new Vector3(0, 2.6f + 0.1f * Mathf.Sin(t * 3f), 0);
            _sprig.Rotation = new Vector3(0, t * 1.4f, 0.15f * Mathf.Sin(t * 2f));
            if (towTo is { } tp)
            {
                _beam ??= MakeBeam();
                var a = pos + up * 1.2f; var b = tp + up * 1.2f;
                var d = b - a; float len = d.Length();
                if (len > 0.5f)
                {
                    var y = d / len;
                    var x = y.Cross(Mathf.Abs(y.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized();
                    var z = x.Cross(y);
                    float wob = 1f + 0.25f * Mathf.Sin(t * 20f);
                    _beam.GlobalTransform = new Transform3D(new Basis(x * wob, y * len, z * wob), (a + b) * 0.5f);
                    Show(_beam, true);
                    if (emit && age - _trailAt > 0.04)
                    {
                        _trailAt = age;
                        float u = _p.Rand(0, 1);
                        _p.Emit(MgParticles.Shape.Sparkle, a.Lerp(b, u), vel + -y * 6f, u < 0.5f ? new Color("B8F27A") : new Color("FFE38A"), 0.35f, 0.4f, 0.06f);
                    }
                }
                else Show(_beam, false);
            }
            else Show(_beam, false);
        }
        else { Show(_sprig, false); Show(_beam, false); }

        // ---- dizzy: gold stars circling over the driver
        bool dizzy = (fx & RallyItems.FxDizzy) != 0;
        if (dizzy)
        {
            if (_dizzy is null)
            {
                _dizzy = Group("Dizzy");
                for (int i = 0; i < 4; i++)
                {
                    var holder = new Node3D();
                    _dizzy.AddChild(holder);
                    if (Glb(holder, RallyGlb.Exists("it_star_lod") ? "it_star_lod" : "it_star", Vector3.Zero, 0.36f) is null)
                        Mi(holder, RallyItemArt.Star(0.26f, "FFD24A"), RallyItemArt.Vcol("dizzyStar", 0.3f, 0.4f, 0f, new Color("FFC020"), 1.4f));
                }
            }
            Show(_dizzy, true);
            _dizzy.Position = new Vector3(0, _seat.Y + 1.2f, _seat.Z);
            for (int i = 0; i < _dizzy.GetChildCount(); i++)
            {
                float a = t * 5.5f + i * Mathf.Tau / 4f;
                var s = (Node3D)_dizzy.GetChild(i);
                s.Position = new Vector3(Mathf.Cos(a) * 0.6f, 0.1f * Mathf.Sin(a * 2f), Mathf.Sin(a) * 0.6f);
                s.Rotation = new Vector3(0, -a, 0);
            }
        }
        else Show(_dizzy, false);

        // ---- three orbiting snowballs (Snowball Trio held)
        int orbit = (fx >> RallyItems.FxOrbitShift) & 3;
        for (int i = 0; i < 3; i++)
        {
            bool on = i < orbit;
            if (on)
            {
                _orbit[i] ??= OrbitBall();
                float a = t * 3.2f + i * Mathf.Tau / Math.Max(1, orbit);
                _orbit[i]!.Position = new Vector3(Mathf.Sin(a) * 1.85f, 0.75f + 0.12f * Mathf.Sin(a * 2f), Mathf.Cos(a) * 2.05f);
                _orbit[i]!.Rotation = new Vector3(t * 4f, a, 0);
                Show(_orbit[i], true);
            }
            else Show(_orbit[i], false);
        }

        // ---- the cocoa boost: warm cocoa steam and cream puffs out of the exhaust
        if ((fx & RallyItems.FxBoostItem) != 0 && emit && age - _steamAt > 0.025)
        {
            _steamAt = age;
            var ex = _root.ToGlobal(_exhaust);
            var back = basis * new Vector3(0, 0, 1);
            _p.Emit(MgParticles.Shape.Smoke, ex + up * 0.15f, vel * 0.4f + back * 3f + up * 1.2f, _p.Rand(0, 1) < 0.5f ? new Color("A8704A") : new Color("FFF1DC"), 0.8f, 0.5f, 1.6f, -1.2f, 2f, 0, 0.9f);
            if (_p.Rand(0, 1) < 0.35f) _p.Emit(MgParticles.Shape.Dot, ex, vel * 0.5f + back * 4f + up * 2f, new Color("FFF8EC"), 0.5f, 0.16f, 0.14f, 8f, 0.5f);
        }

        // ---- launched by a trap or the owl: a sparkle trail while airborne
        if ((fx & RallyItems.FxLaunched) != 0 && emit && age - _flakeAt > 0.05)
        {
            _flakeAt = age;
            _p.Emit(MgParticles.Shape.Star, pos + up * 0.8f, vel * 0.3f + _p.RandDir() * 1.5f, Mg.Gold, 0.5f, 0.32f, 0.06f, 2f, 1f, _p.Rand(-6, 6));
        }
    }

    private Node3D OrbitBall()
    {
        var n = new Node3D { Name = "OrbitBall" };
        _root.AddChild(n);
        if (Glb(n, "it_snowball", Vector3.Zero, 0.62f) is null) Mi(n, PopProjectileLayer.SnowballMesh(0.34f), PopProjectileLayer.SnowballMaterial);
        return n;
    }

    private MeshInstance3D MakeFrostAura()
    {
        var mi = Mi(_root, new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 20, Rings = 10 }, RallyItemArt.Aura("frost", new Color(0.55f, 0.85f, 1f), 0.55f, 2.6f), new Vector3(0, 0.7f, 0));
        mi.Scale = new Vector3(1.6f, 1.25f, 1.9f);
        mi.Visible = false;
        return mi;
    }

    private Node3D MakeSprig()
    {
        var n = Group("Mistletoe");
        if (Glb(n, "it_mistletoe", new Vector3(0, 0.5f, 0)) is null) Mi(n, RallyItemArt.Mistletoe, RallyItemArt.Vcol("mistletoe", 0.45f)).Scale = Vector3.One * 1.8f;
        Mi(n, new SphereMesh { Radius = 0.6f, Height = 1.2f, RadialSegments = 14, Rings = 7 }, RallyItemArt.Aura("sprig", new Color(0.6f, 1f, 0.45f), 0.8f, 1.6f));
        return n;
    }

    private MeshInstance3D MakeBeam()
    {
        var mi = new MeshInstance3D
        {
            Name = "TowBeam", Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.09f, Height = 1f, RadialSegments = 8, Rings = 1, CapTop = false, CapBottom = false },
            MaterialOverride = RallyItemArt.Glow("tow", new Color(0.62f, 1f, 0.42f), 0.85f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = _layer, Visible = false,
        };
        _world.AddChild(mi);
        return mi;
    }

    /// <summary>Frees the world-space parts (the kart's own parts go with its root).</summary>
    public void Free()
    {
        if (_beam is not null && GodotObject.IsInstanceValid(_beam)) _beam.QueueFree();
        SetOverlay(-1);
    }
}
