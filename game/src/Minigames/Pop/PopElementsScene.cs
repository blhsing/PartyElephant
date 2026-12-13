using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>The animated arena elements (plates, blades, nutcracker, cannons, icicles, train, presses, belts, strips, drums, pads, trapdoor, gift boxes, sleigh lift) and the item boxes.</summary>
public sealed partial class PopArenaScene
{
    private int[] _plateCrack = [];
    private readonly Dictionary<int, double> _drumKick = new();
    private double _giftOpenAt = -999, _giftHandled = -999;
    private Vector3 _giftPos;
    private Shader? _decalShader;
    private MultiMeshInstance3D? _boxMm;
    private readonly List<MultiMeshInstance3D> _boxParts = new();
    private readonly List<Transform3D> _boxLocal = new();
    private MultiMeshInstance3D? _boxGlow;
    private Vector3[] _boxPos = [];
    private float[] _boxS = [];

    private float Gy(PopElementRt e) => e.Y + ReliefAt(e.X, e.Z);

    public Vector3 BoxPos(int i) => i >= 0 && i < _boxPos.Length ? _boxPos[i] : Vector3.Zero;

    private ShaderMaterial DecalMat(int kind, Color baseCol, Color accent, Vector2 size, float speed = 0f, float alpha = 0.92f, float wobble = 0f)
    {
        _decalShader ??= GD.Load<Shader>("res://assets/minigames/shaders/pop_decal.gdshader");
        var m = new ShaderMaterial { Shader = _decalShader };
        m.SetShaderParameter("kind", kind);
        m.SetShaderParameter("base", baseCol);
        m.SetShaderParameter("accent", accent);
        m.SetShaderParameter("size", size);
        m.SetShaderParameter("speed", speed);
        m.SetShaderParameter("alpha", alpha);
        m.SetShaderParameter("wobble", wobble);
        return m;
    }

    private MeshInstance3D Decal(string name, Vector3 pos, float yaw, Vector2 size, ShaderMaterial mat)
    {
        var mi = AddMi(_geo, name, new PlaneMesh { Size = size }, mat, false);
        mi.Position = pos; mi.Rotation = new Vector3(0, yaw, 0);
        return mi;
    }

    private static float Cyc(float t, float period, float phase) { float p = MathF.Max(period, 0.05f); float c = (t / p + phase) % 1f; return c < 0 ? c + 1f : c; }

    private void BuildElements()
    {
        _plateCrack = new int[Model.Elements.Length];
        var plates = Model.Elements.Where(e => e.Code == PopEl.Ice).ToArray();
        if (plates.Length > 0) BuildPlates(plates);
        foreach (var e in Model.Elements)
        {
            switch (e.Code)
            {
                case PopEl.Blade: BuildBlade(e); break;
                case PopEl.Arm: BuildNutcracker(e); break;
                case PopEl.Cannon: BuildCannon(e); break;
                case PopEl.Icicle: BuildIcicle(e); break;
                case PopEl.Train: BuildTrain(e); break;
                case PopEl.Conveyor: BuildConveyor(e); break;
                case PopEl.Boost: BuildBoostStrip(e); break;
                case PopEl.Slow: BuildSlowStrip(e); break;
                case PopEl.Pad: BuildPad(e); break;
                case PopEl.Switch: BuildSwitch(e); break;
                case PopEl.Gift: BuildGift(e); break;
                default: if (e.Kind == "trapdoor") BuildTrapdoor(e); break;
            }
        }
        BuildPresses(Model.Elements.Where(x => x.Code == PopEl.Press).ToArray());
        BuildDrums(Model.Elements.Where(x => x.Code == PopEl.Drum).ToArray());
        BuildPuddlesFromZones();
        BuildLift();
        _updaters.Add(UpdateGiftEvents);
    }

    // ---- ice plates ----

    private void BuildPlates(PopElementRt[] plates)
    {
        int n = plates.Length;
        var slot = new Dictionary<int, int>();
        for (int i = 0; i < n; i++) slot[plates[i].Index] = i;
        var disc = new CylinderMesh { TopRadius = 1f, BottomRadius = 0.96f, Height = 0.34f, RadialSegments = 36, Rings = 1 };
        var plateMm = AddMulti(_geo, "IcePlates", disc, PbrLib.Mat("frozenPondIcePlate", false, false), n, true);
        // cracks: radial dark fissures on the plate
        var cm = new MgMesh();
        var rnd = new Random(31);
        for (int k = 0; k < 9; k++)
        {
            float a = MathF.Tau * k / 9f + (float)rnd.NextDouble() * 0.3f;
            float len = 0.55f + 0.4f * (float)rnd.NextDouble();
            var prev = Vector3.Zero;
            for (int s = 1; s <= 4; s++)
            {
                float rr = len * s / 4f, aa = a + (float)(rnd.NextDouble() - 0.5) * 0.35f;
                var cur = new Vector3(MathF.Cos(aa) * rr, 0, MathF.Sin(aa) * rr);
                var d = (cur - prev).Normalized(); var side = new Vector3(-d.Z, 0, d.X) * (0.035f * (1.2f - s * 0.2f));
                cm.Quad(prev - side, prev + side, cur + side * 0.6f, cur - side * 0.6f, new Color("0C1A2A"), true, Vector3.Up);
                prev = cur;
            }
        }
        var crackMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        var crackMm = AddMulti(_geo, "PlateCracks", cm.Build(), crackMat, n, false);
        var brokenAt = new double[n];
        Array.Fill(brokenAt, double.NaN);
        float lastCk = 0;
        _updaters.Add((f, age, dt) =>
        {
            if (f.Ck < lastCk - 1f) { Array.Clear(_plateCrack); Array.Fill(brokenAt, double.NaN); }
            lastCk = f.Ck;
            var broken = new HashSet<int>(f.Br);
            for (int i = 0; i < n; i++)
            {
                var e = plates[i];
                float r = e.Data.R + 0.55f;
                float y = Gy(e) - 0.15f;
                int cr = _plateCrack[e.Index];
                var basis = Basis.FromScale(new Vector3(r, 1f, r));
                var pos = new Vector3(e.X, y, e.Z);
                var tint = Colors.White.Lerp(new Color(0.55f, 0.65f, 0.75f), Math.Min(1f, cr * 0.18f));
                if (broken.Contains(e.Index))
                {
                    if (double.IsNaN(brokenAt[i])) brokenAt[i] = _clock;
                    float p = (float)((_clock - brokenAt[i]) / 0.8);
                    if (p >= 1f) { plateMm.Multimesh.SetInstanceTransform(i, Mg.Hidden); crackMm.Multimesh.SetInstanceTransform(i, Mg.Hidden); continue; }
                    float s = 1f - Mg.Smooth(p) * 0.25f;
                    basis = new Basis(new Vector3(MathF.Sin(i * 2.1f), 0, MathF.Cos(i * 2.1f)), Mathf.DegToRad(22f) * Mg.Smooth(p)).Scaled(new Vector3(r * s, 1f, r * s));
                    pos.Y -= 1.5f * p * p;
                    tint = tint.Darkened(0.4f * p);
                }
                else brokenAt[i] = double.NaN;
                plateMm.Multimesh.SetInstanceTransform(i, new Transform3D(basis, pos));
                plateMm.Multimesh.SetInstanceColor(i, tint);
                float cs = cr == 0 ? 0f : MathF.Min(1f, 0.4f + 0.13f * cr);
                crackMm.Multimesh.SetInstanceTransform(i, cs <= 0f || broken.Contains(e.Index) ? Mg.Hidden : new Transform3D(Basis.FromScale(new Vector3(r * cs, 1f, r * cs)), new Vector3(e.X, y + 0.2f, e.Z)));
                crackMm.Multimesh.SetInstanceColor(i, Colors.White);
            }
        });
    }

    // ---- hazards ----

    private void BuildBlade(PopElementRt e)
    {
        var root = Prop("candyBlade", new Vector3(e.X, Gy(e), e.Z));
        var pivot = new Node3D { Name = "Spin", Position = new Vector3(0, 1.0f, 0) };
        root.AddChild(pivot);
        int arms = Math.Max(1, e.Rt.Arms);
        var armsNode = PopArenaModels.BladeArms(arms, e.Rt.Length, 2f * JinglePop.ArmRadius(e.Rt.Thick));     // as thick as the sim's capsule
        SetLayers(armsNode); pivot.AddChild(armsNode); DrawStats += CountMeshes(armsNode);
        _updaters.Add((f, age, dt) => pivot.Rotation = new Vector3(0, -(e.Rt.Heading + e.Rt.ArmAngle(f.Ck)), 0));
    }

    private void BuildNutcracker(PopElementRt e)
    {
        var root = Prop("nutcracker", new Vector3(e.X, Gy(e), e.Z), 0f, new Vector3(1.15f, 1.15f, 1.15f));
        // the arm at the sim's size (the capsule JinglePop.ArmCapsules sweeps: radius ArmRadius, pivot to Length, 1 m up as the blades), at world
        // scale beside the soldier
        var pivot = new Node3D { Name = "Swing", Position = new Vector3(e.X, Gy(e) + 1.0f, e.Z) };
        var arm = PopArenaModels.NutcrackerArm(e.Rt.Length, JinglePop.ArmRadius(e.Rt.Thick));
        pivot.AddChild(arm);
        SetLayers(pivot); root.GetParent().AddChild(pivot); DrawStats += CountMeshes(pivot);
        _updaters.Add((f, age, dt) => pivot.Rotation = new Vector3(0, -(e.Rt.Heading + e.Rt.ArmAngle(f.Ck)), 0));
    }

    private void BuildCannon(PopElementRt e)
    {
        var (mx, mz, dx, dz) = e.Rt.Muzzle();
        float yaw = MathF.Atan2(dx, dz);
        var pos = new Vector3(mx - dx * 1.6f, Gy(e), mz - dz * 1.6f);
        Node3D root; Node3D? barrel;
        var barrelBase = new Vector3(0, 1.25f, 0);
        if (GlbProp.Exists("wk_snowball_cannon"))
        {
            // the art's snowball cannon (muzzle toward +Z like the stand-in): carriage and snowball bundle static, the barrel recoils
            root = new Node3D { Name = "SnowballCannon", Position = pos, Rotation = new Vector3(0, yaw, 0), Scale = new Vector3(1.15f, 1.15f, 1.15f) };
            _geo.AddChild(root);
            GlbPart("wk_snowball_cannon", null, ["Barrel"], Transform3D.Identity, root, "Carriage", fold: 0.14f);
            barrel = GlbPart("wk_snowball_cannon", "Barrel", null, Transform3D.Identity, root, "Barrel", fold: 0.14f);
            if (barrel is not null) barrelBase = barrel.Position;
            _fade.AddNode(root, pos + new Vector3(0, 1.2f, 0), 2.4f);
            _occ.Add(OccluderVolume.Cylinder(pos.X, pos.Z, 1.6f, pos.Y - 0.5f, pos.Y + 2.3f));
        }
        else
        {
            root = Prop("tinCannon", pos, yaw, new Vector3(1.2f, 1.2f, 1.2f));
            barrel = root.GetNodeOrNull<Node3D>("Barrel");
        }
        var flash = AddMi(_geo, "MuzzleFlash", new SphereMesh { Radius = 0.7f, Height = 1.4f, RadialSegments = 10, Rings = 5 },
            new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.4f, 1.2f, 0.8f, 0.9f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha }, false);
        flash.Position = new Vector3(mx, Gy(e) + 1.5f, mz);
        flash.Visible = false;
        float p = MathF.Max(e.Rt.Period, 0.2f);
        _updaters.Add((f, age, dt) =>
        {
            float rel = f.Ck - e.Rt.Phase * p;
            float a = rel < 0 ? 99f : rel - MathF.Floor(rel / p) * p;
            if (barrel is not null) barrel.Position = barrelBase + new Vector3(0, 0, -0.6f * MathF.Exp(-a * 7f) * (a < 1.2f ? 1f : 0f));
            flash.Visible = a < 0.16f;
            float s = 0.5f + a * 8f; flash.Scale = new Vector3(s, s, s);
        });
    }

    private void BuildIcicle(PopElementRt e)
    {
        float ceil = CeilingAt(e.X, e.Z);
        var mdl = Prop("icicle", new Vector3(e.X, ceil, e.Z));
        var shadow = AddMi(_geo, "IcicleWarn", new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 0.03f, RadialSegments = 32, Rings = 1 },
            new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.1f, 0.25f, 0.5f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }, false);
        shadow.Position = new Vector3(e.X, HeightAt(e.X, e.Z) + 0.05f, e.Z);
        shadow.Visible = false;
        float R = e.Rt.Radius > 0.1f ? e.Rt.Radius : 2.2f;
        _updaters.Add((f, age, dt) =>
        {
            int st = e.Rt.IcicleState(f.Ck, out float fr);
            float len = MathF.Max(6f, ceil * 0.3f);
            if (st == 0) { mdl.Position = new Vector3(e.X, ceil, e.Z); mdl.Scale = new Vector3(1.0f, 0.55f, 1.0f); shadow.Visible = false; }
            else if (st == 1)
            {
                float s = Mg.Smooth(fr);
                mdl.Scale = new Vector3(1f + 0.1f * MathF.Sin(f.Ck * 60f) * fr, 0.55f + 0.45f * s, 1f);
                mdl.Position = new Vector3(e.X, ceil, e.Z);
                shadow.Visible = true; shadow.Scale = new Vector3(R * (0.2f + 0.8f * s), 1f, R * (0.2f + 0.8f * s));
                ((StandardMaterial3D)shadow.MaterialOverride).AlbedoColor = new Color(0.05f, 0.1f, 0.25f, 0.2f + 0.4f * s);
            }
            else
            {
                float gy = HeightAt(e.X, e.Z) + 6f * 1.0f;
                mdl.Scale = Vector3.One;
                mdl.Position = new Vector3(e.X, Mathf.Lerp(ceil, gy, fr * fr), e.Z);
                shadow.Visible = true; shadow.Scale = new Vector3(R, 1f, R);
                ((StandardMaterial3D)shadow.MaterialOverride).AlbedoColor = new Color(0.6f, 0.75f, 1f, 0.5f * fr);
                if (fr >= 0.98f) mdl.Visible = false;
            }
            if (st != 2) mdl.Visible = true;
            _ = len;
        });
    }

    private void BuildTrain(PopElementRt e)
    {
        float R = e.Data.V("radius", 58f);
        int cars = (int)e.Data.V("cars", 6f);
        float dir = e.Data.V("omega", 0.16f) >= 0 ? 1f : -1f;
        // track: ballast strip, sleepers and two rails (one merged mesh per material)
        var bal = new MgMesh();
        bal.Lathe([new Vector2(R - 2.9f, 0.02f), new Vector2(R - 2.3f, 0.13f), new Vector2(R + 2.3f, 0.13f), new Vector2(R + 2.9f, 0.02f)], Vector3.Zero, new Color("5C5750"), 160);
        AddMi(_geo, "TrackBallast", bal.Build(), PbrLib.Mat("mossyGraniteSnow", true, true, new Color(0.55f, 0.55f, 0.55f)), false);
        var sl = new MgMesh();
        int ns = (int)(MathF.Tau * R / 1.6f);
        for (int i = 0; i < ns; i++)
        {
            float a = MathF.Tau * i / ns;
            sl.Box(new Vector3(4.3f, 0.12f, 0.45f), new Vector3(MathF.Sin(a) * R, 0.2f, -MathF.Cos(a) * R), new Color("5A3E2A"), new Vector3(0, -Mathf.RadToDeg(a) + 90f, 0));
        }
        sl.Ring(0.1f, R - 1.55f, new Vector3(0, 0.34f, 0), new Color("B7BDC4"), null, 160, 6);
        sl.Ring(0.1f, R + 1.55f, new Vector3(0, 0.34f, 0), new Color("B7BDC4"), null, 160, 6);
        AddMi(_geo, "Rails", sl.Build(), new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.55f, Metallic = 0.4f }, false);
        if (BuildGlbTrain(e, R, cars, dir)) return;   // the textured steam train (PopTrain.cs); below: the procedural stand-in
        var loco = Prop("trainLoco", new Vector3(0, 0.3f, -R));
        var wagons = MakeInst("trainWagon", Math.Max(1, cars - 1), "Wagons");
        _updaters.Add((f, age, dt) =>
        {
            var ang = JinglePop.TrainCarAngles(e.Data, f.Ck);
            for (int c = 0; c < cars && c < ang.Length; c++)
            {
                float a = ang[c];
                var pos = new Vector3(MathF.Sin(a) * R, 0.3f, -MathF.Cos(a) * R);
                float yaw = MathF.Atan2(-MathF.Cos(a), -MathF.Sin(a)) + (dir < 0 ? MathF.PI : 0f);
                if (c == 0) { loco.Position = pos; loco.Rotation = new Vector3(0, yaw, 0); }
                else wagons.Set(c - 1, new Transform3D(new Basis(Vector3.Up, yaw), pos));
            }
        });
    }

    private void BuildPresses(PopElementRt[] presses)
    {
        if (presses.Length == 0) return;
        int n = presses.Length;
        var bp = new PropParts();
        foreach (var e in presses)
        {
            var d = e.Data; float gy = Gy(e);
            var basis = new Basis(Vector3.Up, -d.Heading);
            float w = d.Hx * 2 + 0.8f;
            bp.For("brushedSteelPress").Box(new Vector3(w, 0.1f, d.Hz * 2 + 0.8f), new Vector3(e.X, gy + 0.05f, e.Z), new Color("7E8791"), new Vector3(0, -Mathf.RadToDeg(d.Heading), 0));
            for (int k = 0; k < 8; k++)
            {
                float t = (k + 0.5f) / 8f * w - w / 2f;
                foreach (float sg in new[] { -1f, 1f })
                {
                    var p = new Vector3(e.X, gy + 0.06f, e.Z) + basis * new Vector3(t, 0, sg * (d.Hz + 0.2f));
                    bp.For("@paper").Box(new Vector3(w / 8f * 0.98f, 0.11f, 0.4f), p, (k % 2 == 0) == (sg > 0) ? new Color("F2C21B") : new Color("1A1A1A"), new Vector3(0, -Mathf.RadToDeg(d.Heading), 0));
                }
            }
        }
        var baseN = bp.Build("PressBases");
        SetLayers(baseN); _geo.AddChild(baseN); DrawStats += CountMeshes(baseN);
        var heads = MakeInst("press", n, "PressHeads");
        var rods = AddMulti(_geo, "PressRods", new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.28f, Height = 1f, RadialSegments = 10, Rings = 1 }, PbrLib.Mat("brushedSteelPress", true, false), n, true);
        var lampMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true };
        var lamps = AddMulti(_geo, "PressLamps", new SphereMesh { Radius = 0.32f, Height = 0.64f, RadialSegments = 10, Rings = 5 }, lampMat, n, false);
        _updaters.Add((f, age, dt) =>
        {
            for (int i = 0; i < n; i++)
            {
                var e = presses[i]; var d = e.Data;
                float gy = Gy(e), ceil = CeilingAt(e.X, e.Z), topY = MathF.Min(ceil - 1.5f, 10f);
                float p = MathF.Max(e.Rt.Period, 0.5f), warn = e.Rt.Warn;
                float rel = f.Ck + e.Rt.Phase * p;
                float c = rel - MathF.Floor(rel / p) * p;
                float y;
                if (c < warn) y = Mathf.Lerp(topY, 3.4f, Mg.Smooth(c / MathF.Max(warn, 0.1f)));
                else if (c < warn + 0.35f) y = Mathf.Lerp(3.4f, 0f, Mg.Smooth((c - warn) / 0.08f));
                else y = Mathf.Lerp(0f, topY, Mg.Smooth((c - warn - 0.35f) / 0.6f));
                heads.Set(i, new Transform3D(new Basis(Vector3.Up, -d.Heading).Scaled(new Vector3(d.Hx * 2 / 5.6f, 1f, d.Hz * 2 / 5.6f)), new Vector3(e.X, gy + y, e.Z)));
                float top = gy + y + 1.6f, len = MathF.Max(0.1f, ceil - top);
                rods.Multimesh.SetInstanceTransform(i, new Transform3D(Basis.FromScale(new Vector3(1f, len, 1f)), new Vector3(e.X, top + len / 2f, e.Z)));
                bool warning = c < warn && c > warn * 0.35f;
                lamps.Multimesh.SetInstanceTransform(i, new Transform3D(Basis.Identity, new Vector3(e.X + d.Hx + 0.9f, gy + 3.0f, e.Z - d.Hz - 0.9f)));
                lamps.Multimesh.SetInstanceColor(i, warning && (int)(c * 9f) % 2 == 0 ? new Color(2f, 0.3f, 0.1f) : new Color(0.35f, 0.04f, 0.03f));
            }
        });
    }

    private void BuildConveyor(PopElementRt e)
    {
        var d = e.Data;
        float gy = Gy(e);
        var rails = new PropParts();
        foreach (float s in new[] { -1f, 1f })
        {
            rails.For("brushedSteelChute").Box(new Vector3(0.3f, 0.35f, d.Hz * 2 + 0.6f), new Vector3(s * (d.Hx + 0.3f), 0.17f, 0), new Color("A9B0B8"));
            for (int k = 0; k < 6; k++) rails.For("@gold").Cyl(0.16f, 0.16f, 0.5f, new Vector3(s * (d.Hx + 0.3f), 0.35f, -d.Hz + (k + 0.5f) * d.Hz * 2 / 6f), new Color("E6B045"), 8);
        }
        var rn = rails.Build("BeltRails");
        rn.Position = new Vector3(e.X, gy, e.Z); rn.Rotation = new Vector3(0, -d.Heading, 0);
        SetLayers(rn); _geo.AddChild(rn); DrawStats += CountMeshes(rn);
        float sp = e.Rt.Speed != 0 ? e.Rt.Speed : d.V("speed", 8f);
        Decal("Belt_" + d.Id, new Vector3(e.X, gy + 0.04f, e.Z), -d.Heading, new Vector2(d.Hx * 2, d.Hz * 2), DecalMat(2, new Color("1D1C22"), new Color("F2C21B"), new Vector2(d.Hx * 2, d.Hz * 2), sp * 0.6f, 1f));
    }

    private void BuildBoostStrip(PopElementRt e)
    {
        var d = e.Data;
        Decal("Boost_" + d.Id, new Vector3(e.X, Gy(e) + 0.05f, e.Z), -d.Heading, new Vector2(d.Hx * 2, d.Hz * 2), DecalMat(0, new Color("FFB81F"), Colors.White, new Vector2(d.Hx * 2, d.Hz * 2), 1.2f * (d.V("dir", 1f) >= 0f ? 1f : -1f), 0.95f));      // a calm glide the way the strip boosts (values.dir, as the phone)
    }

    private void BuildSlowStrip(PopElementRt e)
    {
        var d = e.Data;
        bool tape = d.Material.Contains("Tape");
        var size = new Vector2(d.Hx * 2f + 1.5f, d.Hz * 2f + 1.5f);
        var mat = tape ? DecalMat(1, new Color("B88A55"), Colors.White, size, 0f, 0.9f, 0.1f) : DecalMat(1, new Color("B8680F"), Colors.White, size, 0f, 0.9f, 1f);
        Decal("Slow_" + d.Id, new Vector3(e.X, Gy(e) + 0.045f, e.Z), -d.Heading, size, mat);
    }

    private void BuildPuddlesFromZones()
    {
        foreach (var z in Model.Zones)
        {
            if (z.Shape != "disc") continue;
            Color c; int kind = 1; float a = 0.9f;
            switch (z.Surface)
            {
                case RallySurface.Jelly: c = new Color("D0182E"); a = 0.82f; break;
                case RallySurface.Oil: c = new Color("141218"); kind = 3; a = 0.95f; break;
                case RallySurface.Slush: c = new Color("A5AEB8"); a = 0.85f; break;
                default: continue;
            }
            float s = z.R * 2.5f;
            Decal("Puddle_" + z.Id, new Vector3(z.X, ReliefAt(z.X, z.Z) + 0.04f, z.Z), PopNoise.Hash(z.X, z.Z) * 6f, new Vector2(s, s), DecalMat(kind, c, Colors.White, new Vector2(s, s), 0f, a, 1f));
        }
    }

    private void BuildDrums(PopElementRt[] drums)
    {
        if (drums.Length == 0) return;
        int n = drums.Length;
        var set = MakeInst("drum", n, "Drums");
        _updaters.Add((f, age, dt) =>
        {
            for (int i = 0; i < n; i++)
            {
                var e = drums[i];
                float sc = e.Data.R / 3.0f, k = 0f;
                if (_drumKick.TryGetValue(e.Index, out double t0)) { float a = (float)(_clock - t0); if (a >= 0 && a < 0.8f) k = MathF.Exp(-7f * a) * MathF.Cos(24f * a); }
                set.Set(i, new Transform3D(Basis.FromScale(new Vector3(sc * (1f + 0.12f * k), sc * (1f - 0.4f * k), sc * (1f + 0.12f * k))), new Vector3(e.X, Gy(e), e.Z)));
            }
        });
    }

    private void BuildPad(PopElementRt e)
    {
        var d = e.Data;
        float gy = Gy(e);
        var p = new PropParts();
        p.For("brushedSteelChute").Box(new Vector3(d.Hx * 2 + 0.6f, 0.1f, d.Hz * 2 + 0.6f), new Vector3(0, 0.05f, 0), new Color("AEB6BE"));
        foreach (float s in new[] { -1f, 1f })
            p.For("@paper").Box(new Vector3(0.35f, 0.3f, d.Hz * 2 + 0.6f), new Vector3(s * (d.Hx + 0.2f), 0.15f, 0), new Color("F27A1A"));
        var n = p.Build("PadBody");
        n.Position = new Vector3(e.X, gy, e.Z); n.Rotation = new Vector3(0, -d.Heading, 0);
        SetLayers(n); _geo.AddChild(n); DrawStats += CountMeshes(n);
        var dm = Decal("PadChevrons", new Vector3(e.X, gy + 0.115f, e.Z), -d.Heading, new Vector2(d.Hx * 2, d.Hz * 2), DecalMat(0, new Color("FF6A1A"), Colors.White, new Vector2(d.Hx * 2, d.Hz * 2), 1.5f, 0.95f));
        _ = dm;
        _updaters.Add((f, age, dt) =>
        {
            float k = 0f;
            if (_drumKick.TryGetValue(e.Index, out double t0)) { float a = (float)(_clock - t0); if (a >= 0 && a < 0.5f) k = MathF.Exp(-9f * a); }
            n.Scale = new Vector3(1f, 1f + k * 2f, 1f);
        });
    }

    private void BuildSwitch(PopElementRt e)
    {
        var d = e.Data;
        var p = new PropParts();
        p.For("yellowPressurePlate").Cyl(d.R, d.R + 0.15f, 0.14f, new Vector3(0, 0.07f, 0), new Color("FFFFFF"), 32);
        p.For("@paper").Ring(0.1f, d.R * 0.7f, new Vector3(0, 0.15f, 0), new Color("1A1A1A"), null, 32, 6);
        p.For("@glow").Cyl(d.R * 0.35f, d.R * 0.35f, 0.04f, new Vector3(0, 0.15f, 0), new Color("FF5A3A"), 20);
        var n = p.Build("SwitchPlate");
        n.Position = new Vector3(e.X, Gy(e), e.Z);
        SetLayers(n); _geo.AddChild(n); DrawStats += CountMeshes(n);
        float amt = 0f;
        _updaters.Add((f, age, dt) =>
        {
            bool shut = e.GateIndex >= 0 && Array.IndexOf(f.Gs, e.GateIndex) >= 0;
            amt += ((shut ? 1f : 0f) - amt) * Mg.Damp(14f, dt);
            n.Position = new Vector3(e.X, Gy(e) - 0.09f * amt, e.Z);
        });
    }

    private readonly Dictionary<int, (Node3D Lid, Vector3 Pos)> _giftLids = new();
    private readonly Dictionary<int, double> _giftLidAt = new();

    private void BuildGift(PopElementRt e)
    {
        float s = e.Data.R * 1.5f;
        var p = new PropParts();
        var lid = new PropParts();
        var paper = new Color("D9283D"); var rib = new Color("F8E7B0");
        p.For("@paper").Box(new Vector3(s, s * 0.7f, s), new Vector3(0, s * 0.35f, 0), paper);
        p.For("@satin").Box(new Vector3(s * 1.02f, s * 0.7f, s * 0.2f), new Vector3(0, s * 0.35f, 0), rib);
        p.For("@satin").Box(new Vector3(s * 0.2f, s * 0.7f, s * 1.02f), new Vector3(0, s * 0.35f, 0), rib);
        p.For("@glow").Sphere(s * 0.12f, new Vector3(0, s * 0.5f, -s * 0.51f), new Color("FFE9A0"), null, 6);
        lid.For("@paper").Box(new Vector3(s * 1.08f, s * 0.26f, s * 1.08f), Vector3.Zero, paper.Lightened(0.08f));
        lid.For("@satin").Box(new Vector3(s * 1.1f, s * 0.27f, s * 0.2f), Vector3.Zero, rib);
        lid.For("@satin").Box(new Vector3(s * 0.2f, s * 0.27f, s * 1.1f), Vector3.Zero, rib);
        lid.For("@satin").Sphere(s * 0.2f, new Vector3(-s * 0.2f, s * 0.22f, 0), rib, new Vector3(1.2f, 0.7f, 0.8f), 8);
        lid.For("@satin").Sphere(s * 0.2f, new Vector3(s * 0.2f, s * 0.22f, 0), rib, new Vector3(1.2f, 0.7f, 0.8f), 8);
        var body = p.Build("Gift"); body.Position = new Vector3(e.X, Gy(e), e.Z);
        var lidN = lid.Build("Lid"); lidN.Position = new Vector3(e.X, Gy(e) + s * 0.83f, e.Z);
        SetLayers(body); SetLayers(lidN);
        _geo.AddChild(body); _geo.AddChild(lidN);
        DrawStats += CountMeshes(body) + CountMeshes(lidN);
        _giftLids[e.Index] = (lidN, lidN.Position);
        float respawn = e.Data.V("respawn", 12f);
        _updaters.Add((f, age, dt) =>
        {
            float bob = 0.12f * MathF.Sin(f.Ck * 2.2f + e.X);
            // taken: the box is gone in a blink (its lid flies off and fades), back with a little pop when the sim respawns it
            float bs = 1f, ls = 1f;
            if (_giftLidAt.TryGetValue(e.Index, out double g0))
            {
                float a = (float)(_clock - g0);
                if (a >= 0f && a < respawn) { bs = 1f - Mg.Smooth(Math.Clamp(a / 0.1f, 0f, 1f)); ls = 1f - Mg.Smooth(Math.Clamp((a - 0.45f) / 0.25f, 0f, 1f)); }
                else if (a >= respawn) { float q = Math.Clamp((a - respawn) / 0.45f, 0f, 1f); bs = ls = q >= 1f ? 1f : Mg.Smooth(q) * (1f + 0.25f * MathF.Sin(MathF.PI * q)); }
            }
            body.Visible = bs > 0.01f; lidN.Visible = ls > 0.01f;
            body.Scale = Vector3.One * Math.Max(bs, 0.01f); lidN.Scale = Vector3.One * Math.Max(ls, 0.01f);
            body.Position = new Vector3(e.X, Gy(e) + bob, e.Z);
            float k = 0f;
            if (_giftLidAt.TryGetValue(e.Index, out double t0)) { float a = (float)(_clock - t0); if (a >= 0 && a < 1.3f) k = a / 1.3f; }
            float up = k <= 0f ? 0f : 3.2f * MathF.Sin(MathF.PI * MathF.Min(1f, k * 1.4f));
            lidN.Position = new Vector3(e.X, Gy(e) + s * 0.83f + bob + up, e.Z);
            lidN.Rotation = new Vector3(k * 5f, k * 9f, k * 3f);
        });
    }

    private void UpdateGiftEvents(PopFrame f, double age, double dt)
    {
        if (_giftOpenAt <= _giftHandled) return;
        _giftHandled = _giftOpenAt;
        int best = -1; float bd = 5f * 5f;
        foreach (var e in Model.Elements.Where(e => e.Code == PopEl.Gift))
        {
            float dx = e.X - _giftPos.X, dz = e.Z - _giftPos.Z, d2 = dx * dx + dz * dz;
            if (d2 < bd) { bd = d2; best = e.Index; }
        }
        if (best >= 0) _giftLidAt[best] = _giftOpenAt;
    }

    private void BuildTrapdoor(PopElementRt e)
    {
        var d = e.Data;
        var root = new Node3D { Name = "Trapdoor_" + d.Id, Position = new Vector3(e.X, Gy(e), e.Z), Rotation = new Vector3(0, -d.Heading, 0) };
        var flaps = new Node3D[2];
        for (int s = 0; s < 2; s++)
        {
            float sg = s == 0 ? -1f : 1f;
            var hinge = new Node3D { Name = "Flap" + s, Position = new Vector3(sg * (d.Hx + 0.1f), -0.02f, 0) };
            var p = new PropParts();
            p.For("woodenTrapdoorHatch").Box(new Vector3(d.Hx + 0.15f, 0.2f, d.Hz * 2 + 0.3f), new Vector3(-sg * (d.Hx + 0.15f) / 2f, -0.1f, 0), new Color("FFFFFF"));
            p.For("@gold").Cyl(0.18f, 0.18f, 0.08f, new Vector3(-sg * (d.Hx + 0.15f) * 0.6f, 0.03f, 0), new Color("E6B045"), 10);
            hinge.AddChild(p.Build("FlapMesh"));
            root.AddChild(hinge);
            flaps[s] = hinge;
        }
        var seamMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.6f, 0.55f, 0.15f) };
        var seam = new MeshInstance3D { Name = "SeamWarn", Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.05f, d.Hz * 2f) }, MaterialOverride = seamMat, Position = new Vector3(0, 0.03f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false, Layers = PopLayers.World };
        root.AddChild(seam);
        SetLayers(root); _geo.AddChild(root); DrawStats += CountMeshes(root);
        float ang = 0f;
        _updaters.Add((f, age, dt) =>
        {
            bool open = e.Rt.TrapOpen(f.Ck);
            bool warn = !open && e.Rt.TrapOpen(f.Ck + 0.6f);
            seam.Visible = warn;
            if (warn) { float g = 1.1f + 0.9f * MathF.Sin(f.Ck * 22f); seamMat.AlbedoColor = new Color(1.6f * g, 0.55f * g, 0.15f * g); }
            float target = open ? Mathf.DegToRad(88f) : 0f;
            ang += (target - ang) * Mg.Damp(16f, dt);
            flaps[0].Rotation = new Vector3(0, 0, -ang);
            flaps[1].Rotation = new Vector3(0, 0, ang);
        });
    }

    // ---- the sleigh lift ----

    private void BuildLift()
    {
        int idx = Array.FindIndex(Model.Floors, f => f.LiftPeriod > 0f);
        if (idx < 0) return;
        var fl = Model.Floors[idx];
        var sleigh = Prop("sleighLift", new Vector3(fl.X, fl.Y, fl.Z), 0f, new Vector3(1.15f, 1.15f, 1.15f));
        float ceil = CeilingAt(fl.X, fl.Z);
        var cable = AddMi(_geo, "LiftCable", new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.09f, Height = 1f, RadialSegments = 6, Rings = 1 }, new StandardMaterial3D { AlbedoColor = new Color("2A2724"), Metallic = 0.6f, Roughness = 0.4f }, false);
        var hanger = AddMi(_geo, "LiftHanger", new BoxMesh { Size = new Vector3(3.4f, 0.14f, 0.14f) }, PbrLib.Mat("brushedSteelChute", true, false), false);
        _updaters.Add((f, age, dt) =>
        {
            float y = Model.FloorY(idx, f.Ck);
            sleigh.Position = new Vector3(fl.X, y, fl.Z);
            float top = y + 3.8f, len = MathF.Max(0.1f, ceil - top);
            cable.Position = new Vector3(fl.X, top + len / 2f, fl.Z); cable.Scale = new Vector3(1f, len, 1f);
            hanger.Position = new Vector3(fl.X, top, fl.Z);
        });
    }

    // ---- item boxes ----

    private void BuildBoxes()
    {
        int n = Model.Boxes.Length;
        _boxPos = new Vector3[n]; _boxS = new float[n];
        for (int i = 0; i < n; i++) { _boxS[i] = 1f; _boxPos[i] = new Vector3(Model.Boxes[i].X, Model.Boxes[i].Y, Model.Boxes[i].Z); }
        if (n == 0) return;
        var src = ModelRegistry.Create("itemBox");
        foreach (var mi in Descend(src).OfType<MeshInstance3D>())
        {
            var local = mi.Transform; var parent = mi.GetParent() as Node3D;
            while (parent is not null && parent != src) { local = parent.Transform * local; parent = parent.GetParent() as Node3D; }
            var mm = AddMulti(_geo, "ItemBoxes_" + _boxParts.Count, mi.Mesh, mi.MaterialOverride, n, false);
            _boxParts.Add(mm); _boxLocal.Add(local);
        }
        src.Free();
        var grad = new GradientTexture2D { Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0f), Width = 64, Height = 64,
            Gradient = new Gradient { Colors = [new Color(1f, 0.85f, 0.45f, 0.85f), new Color(1f, 0.6f, 0.2f, 0f)], Offsets = [0f, 1f] } };
        var gmat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BlendMode = BaseMaterial3D.BlendModeEnum.Add, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoTexture = grad, VertexColorUseAsAlbedo = true };
        _boxGlow = AddMulti(_geo, "ItemBoxGlow", new QuadMesh { Size = new Vector2(3.6f, 3.6f), Orientation = PlaneMesh.OrientationEnum.Y }, gmat, n, false);
        _updaters.Add(UpdateBoxes);
        UpdateBoxes(new PopFrame(0, 0, "", 0, 0, 0, -1, 0, 0, 0, [], Enumerable.Repeat((byte)1, n).ToArray(), [], [], [], [], []), 0, 0);
    }

    private void UpdateBoxes(PopFrame f, double age, double dt)
    {
        int n = Model.Boxes.Length;
        for (int i = 0; i < n; i++)
        {
            var b = Model.Boxes[i];
            var (bx, bz) = Model.BoxPos(b, f.Ck);
            float gy = b.Y + ReliefAt(bx, bz);
            bool up = i < f.Bx.Length ? f.Bx[i] != 0 : true;
            float target = up ? 1f : 0f;
            float rate = up ? 3.2f : 7f;
            _boxS[i] = Math.Clamp(_boxS[i] + MathF.Sign(target - _boxS[i]) * (float)dt * rate, 0f, 1f);
            if (Math.Abs(target - _boxS[i]) < (float)dt * rate) _boxS[i] = target;
            float s = _boxS[i];
            float sc = s <= 0f ? 0f : Mg.Smooth(s) * (1f + (up ? 0.22f * MathF.Sin(MathF.PI * s) : 0f));
            float bob = 0.07f * (0.5f + 0.5f * MathF.Sin(f.Ck * 2.4f + i * 1.7f));     // a gentle hover just above the floor
            float spin = f.Ck * 1.6f + i * 0.9f;
            var pos = new Vector3(bx, gy + 0.1f + bob, bz);                             // the model stands on its own base
            _boxPos[i] = new Vector3(bx, gy + 1.3f, bz);
            var basis = new Basis(Vector3.Up, spin).Scaled(new Vector3(sc, sc, sc)) * new Basis(Vector3.Right, 0.0f);
            var t = new Transform3D(basis, pos);
            var tint = b.Risky ? new Color(1.0f, 0.55f, 1.15f) : Colors.White;
            for (int k = 0; k < _boxParts.Count; k++)
            {
                _boxParts[k].Multimesh.SetInstanceTransform(i, t * _boxLocal[k]);
                _boxParts[k].Multimesh.SetInstanceColor(i, tint);
            }
            if (_boxGlow is not null)
            {
                float gs = sc * (1f + 0.1f * MathF.Sin(f.Ck * 3f + i));
                _boxGlow.Multimesh.SetInstanceTransform(i, new Transform3D(Basis.FromScale(new Vector3(gs, 1f, gs)), new Vector3(bx, gy + 0.06f, bz)));
                _boxGlow.Multimesh.SetInstanceColor(i, b.Risky ? new Color(1f, 0.4f, 1f, 1f) : Colors.White);
            }
        }
    }
}
