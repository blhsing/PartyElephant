using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>The closing zone: hot cocoa rising from the rim, the orange warning ring at the next radius, steam at the edge, marshmallows, and the gate rings of "gates" stages.</summary>
public sealed partial class PopArenaScene
{
    private ShaderMaterial _cocoaMat = null!, _warnMat = null!, _steamMat = null!;
    private MeshInstance3D _cocoa = null!, _warn = null!, _steam = null!;
    private MultiMeshInstance3D? _marsh;
    private float _zr = float.NaN;
    /// <summary>Phase of the warning ring's blink, advanced by the current rate each frame. Sin(clock * rate) with a rising rate made the
    /// effective rate rate + clock * d(rate)/dt: about 2 x the race clock (well over 30 Hz late in a round), a strobe instead of a quickening pulse.</summary>
    private double _warnPhase;
    private const float CocoaY = 0.62f;

    private void BuildZoneFx()
    {
        float R = Radius;
        var shader = GD.Load<Shader>("res://assets/minigames/shaders/pop_cocoa.gdshader");
        ShaderMaterial Mat(int mode)
        {
            var m = new ShaderMaterial { Shader = shader };
            m.SetShaderParameter("mode", mode); m.SetShaderParameter("outer_r", R + 4f);
            return m;
        }
        _cocoaMat = Mat(0); _warnMat = Mat(1); _steamMat = Mat(2);
        float half = R + 4f;
        _cocoa = AddMi(_geo, "Cocoa", new PlaneMesh { Size = new Vector2(half * 2, half * 2), SubdivideWidth = 160, SubdivideDepth = 160 }, _cocoaMat, false);
        _cocoa.Position = new Vector3(0, CocoaY, 0); _cocoa.Visible = false;
        _warn = AddMi(_geo, "CocoaWarn", new PlaneMesh { Size = new Vector2(half * 2, half * 2) }, _warnMat, false);
        _warn.Position = new Vector3(0, 0.7f, 0); _warn.Visible = false;
        _steam = AddMi(_geo, "CocoaSteam", new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 6f, RadialSegments = 96, Rings = 1, CapTop = false, CapBottom = false }, _steamMat, false);
        _steam.Position = new Vector3(0, 3f, 0); _steam.Visible = false;
        // marshmallows bobbing in the cocoa
        int nm = 120;
        var mesh = new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.46f, Height = 0.62f, RadialSegments = 12, Rings = 1 };
        var mmat = new StandardMaterial3D { AlbedoColor = new Color("FFF3E4"), Roughness = 0.85f, VertexColorUseAsAlbedo = true };
        _marsh = AddMulti(_geo, "Marshmallows", mesh, mmat, nm, false);
        for (int i = 0; i < nm; i++) _marsh.Multimesh.SetInstanceColor(i, i % 5 == 0 ? new Color("F7C6D4") : new Color("FFF3E4"));
        BuildGateRings();
        _updaters.Add(UpdateZone);
    }

    private void UpdateZone(PopFrame f, double age, double dt)
    {
        float R = Radius;
        float zr = f.Zr <= 0 ? R : MathF.Min(f.Zr, R);
        if (float.IsNaN(_zr) || MathF.Abs(zr - _zr) > 12f) _zr = zr;
        else _zr += (zr - _zr) * Mg.Damp(5f, dt);
        bool closed = _zr < R - 0.4f;
        _cocoa.Visible = closed; _steam.Visible = closed;
        float pulse = 0.5f + 0.5f * MathF.Sin(f.Ck * 6f);
        if (closed)
        {
            _cocoaMat.SetShaderParameter("open_r", _zr); _cocoaMat.SetShaderParameter("pulse", pulse);
            _steam.Scale = new Vector3(_zr + 0.2f, 1f, _zr + 0.2f);
            _steamMat.SetShaderParameter("open_r", _zr);
        }
        // the warning ring at the next radius
        bool warning = f.Zn > 0 && f.Zt >= 0 && f.Zt <= 8f;
        _warn.Visible = warning;
        if (warning)
        {
            float amt = Math.Clamp((8f - f.Zt) / 2f, 0f, 1f);
            _warnPhase = (_warnPhase + dt * (6f + (8f - f.Zt) * 2f)) % (Math.PI * 2);   // 1 Hz rising to about 3.5 Hz as the closing nears
            float fast = 0.5f + 0.5f * (float)Math.Sin(_warnPhase);
            _warnMat.SetShaderParameter("warn_r", f.Zn); _warnMat.SetShaderParameter("warn_amt", amt); _warnMat.SetShaderParameter("pulse", fast);
        }
        // marshmallows float in the open cocoa band
        if (_marsh is not null)
        {
            int nm = _marsh.Multimesh.InstanceCount;
            for (int i = 0; i < nm; i++)
            {
                if (!closed || R - _zr < 3f) { _marsh.Multimesh.SetInstanceTransform(i, Mg.Hidden); continue; }
                float a = PopNoise.Hash(i, 1.7f) * MathF.Tau + f.Ck * 0.02f * (i % 2 == 0 ? 1 : -1);
                float rr = _zr + 1.2f + (R - _zr - 1.5f) * PopNoise.Hash(i, 9.1f);
                float bob = 0.06f * MathF.Sin(f.Ck * 1.4f + i);
                var basis = new Basis(Vector3.Up, i * 2.1f) * new Basis(Vector3.Right, 0.15f * MathF.Sin(f.Ck + i)) * Basis.FromScale(Vector3.One * (0.8f + 0.7f * PopNoise.Hash(i, 3.3f)));
                _marsh.Multimesh.SetInstanceTransform(i, new Transform3D(basis, new Vector3(MathF.Sin(a) * rr, CocoaY + 0.05f + bob, -MathF.Cos(a) * rr)));
            }
        }
        UpdateGateRings(f);
    }

    // ---- gate rings (closing stages of kind "gates") ----

    private readonly List<(float R, MultiMeshInstance3D Booms, float[] Ang)> _gateRings = new();

    private void BuildGateRings()
    {
        foreach (var c in Model.Closings.Where(c => c.Kind == "gates" && c.R < Radius))
        {
            int n = 18;
            float rg = c.R, chord = 2f * rg * MathF.Sin(MathF.PI / n);
            var posts = new PropParts();
            var boom = new PropParts();
            for (int k = 0; k < 10; k++) boom.For("@lacquer").Box(new Vector3(chord / 10f * 1.01f, 0.5f, 0.5f), new Vector3(chord / 10f * (k + 0.5f), 0, 0), k % 2 == 0 ? new Color("C4202E") : new Color("FAF6F0"));
            for (int i = 0; i < n; i++)
            {
                float a = MathF.Tau * i / n;
                var p = new Vector3(MathF.Sin(a) * rg, 0, -MathF.Cos(a) * rg);
                for (int k = 0; k < 8; k++) posts.For("@lacquer").Cyl(0.26f, 0.3f, 0.45f, p + new Vector3(0, 0.23f + k * 0.45f, 0), k % 2 == 0 ? new Color("C4202E") : new Color("FAF6F0"), 10);
                posts.For("@gold").Sphere(0.38f, p + new Vector3(0, 3.8f, 0), new Color("E6B045"), null, 8);
            }
            var pn = posts.Build("GatePosts_" + (int)rg);
            SetLayers(pn); _geo.AddChild(pn); DrawStats += CountMeshes(pn);
            var bm = boom.Build("b");
            var mesh = bm.GetChildren().OfType<MeshInstance3D>().First();
            var mm = AddMulti(_geo, "GateBooms_" + (int)rg, mesh.Mesh, mesh.MaterialOverride!, n, true);
            bm.QueueFree();
            var angs = new float[n]; Array.Fill(angs, Mathf.DegToRad(82f));
            _gateRings.Add((rg, mm, angs));
        }
    }

    private void UpdateGateRings(PopFrame f)
    {
        foreach (var (rg, mm, ang) in _gateRings)
        {
            int n = ang.Length;
            bool shut = f.Zr > 0 && f.Zr <= rg + 0.6f;
            bool warn = f.Zn > 0 && MathF.Abs(f.Zn - rg) < 0.6f && f.Zt >= 0 && f.Zt <= 8f;
            float target = shut ? 0f : warn ? Mathf.DegToRad(60f * (f.Zt / 8f) + 12f) : Mathf.DegToRad(82f);
            bool show = shut || warn;
            for (int i = 0; i < n; i++)
            {
                ang[i] += (target - ang[i]) * 0.12f;
                if (!show && ang[i] > Mathf.DegToRad(80f)) { mm.Multimesh.SetInstanceTransform(i, Mg.Hidden); continue; }
                float a = MathF.Tau * i / n;
                var p = new Vector3(MathF.Sin(a) * rg, 3.4f, -MathF.Cos(a) * rg);
                // tangent (clockwise) direction (cos a, sin a); boom runs along it from this post
                var tang = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                var basis = new Basis(Vector3.Up, MathF.Atan2(-tang.Z, tang.X)) * new Basis(Vector3.Forward, 0f);
                // lifting: rotate about the post's own horizontal axis (perpendicular to the boom)
                basis = basis * new Basis(Vector3.Back, ang[i]);
                mm.Multimesh.SetInstanceTransform(i, new Transform3D(basis, p - new Vector3(0, ang[i] > 0.01f ? 0f : 0f, 0)));
                mm.Multimesh.SetInstanceColor(i, Colors.White);
            }
        }
    }
}
