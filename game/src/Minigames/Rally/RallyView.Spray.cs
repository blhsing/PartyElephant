using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

public partial class RallyView
{
    private RallySprayFx? _spray;
    private readonly List<K> _sprayOrder = new();
    private const float SprayRange = 80f;
    /// <summary>The longest step (m) between two rut points laid as one strip: a longer one (the kart was out of range, flew, respawned) starts the rut afresh.</summary>
    private const float RutMaxGap = 4f;

    private static readonly Color PowderCol = new("F4F9FF"), SlushCol = new("A9B6C4"), DustCol = new("B9B3A8"), MudCol = new("3E2B1D"), MudPuff = new("6B5037"), GlitterCol = new("E6F7FF");
    private static readonly Color SnowRut = new("6B80A3"), MudRut = new("3D2A1A");

    private Vector3 WheelLocal(K k, int i)
    {
        var m = k.Model;
        if (m.Wheels.Length == 4) return m.Wheels[i].Hub;
        float hx = m.HalfWidth * 0.85f, hz = m.HalfLength * 0.55f;
        return new Vector3(i % 2 == 0 ? -hx : hx, 0.3f, i < 2 ? -hz : hz);
    }
    private bool WheelFront(K k, int i) => k.Model.Wheels.Length == 4 ? k.Model.Wheels[i].Front : i < 2;
    private float WheelRadius(K k, int i) => k.Model.Wheels.Length == 4 ? k.Model.Wheels[i].Radius : 0.3f;

    private float CamDist(Vector3 p)
    {
        if (_split && _cells.Count > 0) { float m = float.MaxValue; foreach (var c in _cells) m = Math.Min(m, (c.Cam.GlobalPosition - p).Length()); return m; }
        return (_cam.GlobalPosition - p).Length();
    }

    /// <summary>Spray and ruts of every kart near a camera: rooster tail of powder behind the driven wheels, side spray in drifts, a burst on landing, light dust on the road, glitter on ice, mud clumps.</summary>
    private void UpdateSpray(double dt)
    {
        if (_spray is null)
        {
            if (Args.Has("rally-no-spray")) return;
            _spray = new RallySprayFx();
            _world.AddChild(_spray);
        }
        var fx = _spray;
        fx.BeginFrame();
        fx.SetTime(Age);
        if (dt <= 1e-5) return;
        float fdt = (float)Math.Min(dt, 0.1);
        _sprayOrder.Clear();
        foreach (var k in _list)
        {
            k.CamDist = k.Has ? CamDist(k.Pos) : 999f;
            if (k.Has && k.CamDist < SprayRange) _sprayOrder.Add(k);
            else k.RutHasW[0] = k.RutHasW[1] = false;         // out of range: its next rut starts afresh (not a strip from where it left)
        }
        _sprayOrder.Sort((a, b) => a.CamDist.CompareTo(b.CamDist));          // the nearest karts get the budget first
        var up = Vector3.Up;
        foreach (var k in _sprayOrder)
        {
            bool air = k.State == 2;
            bool landed = k.PrevState == 2 && !air;
            k.PrevState = k.State;
            if (k.State is 3 or 4 or 6) { k.RutHasW[0] = k.RutHasW[1] = false; continue; }
            float sp = k.Speed;
            float lod = k.CamDist < 40 ? 1f : k.CamDist < 60 ? 0.6f : 0.3f;
            var surf = k.Surf;
            bool snowy = surf is RallySurface.Snow or RallySurface.DeepSnow or RallySurface.Verge or RallySurface.Slush;
            bool drift = k.State == 1 || Math.Abs(k.Slip) > 0.22f;
            float powder = surf switch { RallySurface.DeepSnow => 1.7f, RallySurface.Snow => 1.0f, RallySurface.Verge => 1.2f, RallySurface.Slush => 0.8f, RallySurface.Icing => 0.2f, _ => 0f };
            float dust = surf is RallySurface.Road or RallySurface.Oil ? 1f : 0f;
            float glitter = surf is RallySurface.Ice or RallySurface.Icing ? 1f : 0f;
            float mud = surf == RallySurface.Mud ? 1f : 0f;
            float speedF = Mathf.Clamp((sp - 4f) / 26f, 0f, 1f);
            var right = Right(k.Fwd);
            var back = -k.Fwd;
            var slideOut = k.Slip > 0 ? -right : right;                       // thrown to the outside of the slide
            var baseCol = surf == RallySurface.Slush ? SlushCol : PowderCol;
            int rear = 0;                                                     // the rut of each rear wheel: 0 and 1 in wheel order
            for (int w = 0; w < 4; w++)
            {
                bool front = WheelFront(k, w);
                bool driven = !front;
                int ri = driven ? Math.Min(rear++, 1) : -1;
                if (front && !drift) continue;
                var hub = k.Root.ToGlobal(WheelLocal(k, w) + new Vector3(0, -WheelRadius(k, w) + 0.06f, 0));
                if (!air)
                {
                    float scale = lod * (driven ? 1f : 0.5f);
                    // powder: a rooster tail up and back
                    if (powder > 0 && speedF > 0.03f)
                    {
                        k.Acc[w] += 46f * powder * speedF * (drift ? 1.5f : 1f) * scale * fdt;
                        while (k.Acc[w] >= 1f && fx.Has(SprayKind.Powder))
                        {
                            k.Acc[w] -= 1f;
                            var v = k.Fwd * sp * 0.18f + back * Fx.Rand(1.2f, 2.4f + sp * 0.1f) + up * Fx.Rand(1.2f, 2.4f + sp * 0.11f) + right * Fx.Rand(-1.1f, 1.1f);
                            if (drift) v += slideOut * Fx.Rand(2f, 3.5f + sp * 0.1f);
                            fx.Emit(SprayKind.Powder, hub + right * Fx.Rand(-0.12f, 0.12f), v, baseCol with { A = Fx.Rand(0.32f, 0.55f) });
                        }
                        if (k.Acc[w] > 4) k.Acc[w] = 0;
                    }
                    if (dust > 0 && speedF > 0.15f)
                    {
                        k.AccD[w] += (drift ? 22f : 9f) * speedF * scale * fdt;
                        while (k.AccD[w] >= 1f && fx.Has(SprayKind.Dust))
                        {
                            k.AccD[w] -= 1f;
                            fx.Emit(SprayKind.Dust, hub, back * Fx.Rand(0.5f, 1.6f) + up * Fx.Rand(0.3f, 1.0f) + right * Fx.Rand(-0.6f, 0.6f) + (drift ? slideOut * 1.5f : Vector3.Zero), DustCol with { A = Fx.Rand(0.12f, 0.24f) });
                        }
                        if (k.AccD[w] > 4) k.AccD[w] = 0;
                    }
                    if (glitter > 0 && speedF > 0.1f)
                    {
                        k.AccG[w] += 34f * speedF * scale * fdt;
                        while (k.AccG[w] >= 1f && fx.Has(SprayKind.Glitter))
                        {
                            k.AccG[w] -= 1f;
                            fx.Emit(SprayKind.Glitter, hub, back * Fx.Rand(0.5f, 3f) + up * Fx.Rand(1.2f, 3.4f) + right * Fx.Rand(-2f, 2f) + (drift ? slideOut * 2.5f : Vector3.Zero), GlitterCol with { A = Fx.Rand(0.6f, 1f) });
                        }
                        if (k.AccG[w] > 4) k.AccG[w] = 0;
                    }
                    if (mud > 0 && speedF > 0.08f)
                    {
                        k.AccM[w] += 26f * speedF * scale * fdt;
                        while (k.AccM[w] >= 1f && fx.Has(SprayKind.Clump))
                        {
                            k.AccM[w] -= 1f;
                            fx.Emit(SprayKind.Clump, hub, back * Fx.Rand(1f, 3.5f) + up * Fx.Rand(2.5f, 5.5f) + right * Fx.Rand(-1.6f, 1.6f), MudCol with { A = 0.95f });
                        }
                        if (k.AccM[w] > 4) k.AccM[w] = 0;
                        if (fx.Has(SprayKind.Dust) && Fx.Rand(0, 1) < 0.25f * speedF * scale)
                            fx.Emit(SprayKind.Dust, hub, back * Fx.Rand(0.5f, 1.4f) + up * Fx.Rand(0.4f, 1.1f), MudPuff with { A = 0.35f });
                    }
                }
                // ruts: two strips behind the rear wheels, laid every 1.6 m while the tyres are in snow or mud
                if (!driven) continue;                                        // (a front wheel spraying in a drift lays no rut, and leaves the rear ruts alone)
                if (!air && (snowy || mud > 0) && sp > 3f && k.CamDist < 90f)
                {
                    var p = k.Root.ToGlobal(new Vector3(WheelLocal(k, w).X, 0.0f, WheelLocal(k, w).Z)) + up * 0.035f;
                    float gap = (p - k.RutLast[ri]).Length();
                    if (!k.RutHasW[ri] || gap > RutMaxGap) { k.RutLast[ri] = p; k.RutHasW[ri] = true; }     // a jump, a teleport or a stale point: no strip across it
                    else if (gap >= 1.5f)
                    {
                        float life = surf switch { RallySurface.DeepSnow => 16f, RallySurface.Snow => 11f, RallySurface.Verge => 12f, RallySurface.Mud => 18f, _ => 8f };
                        float depth = surf switch { RallySurface.DeepSnow => 1f, RallySurface.Snow => 0.8f, RallySurface.Verge => 0.9f, RallySurface.Mud => 1f, _ => 0.7f };
                        fx.Rut(k.RutLast[ri], p, k.Model.Wheels.Length == 4 ? 0.34f : 0.3f, Age, life, depth, mud > 0 ? MudRut : SnowRut);
                        k.RutLast[ri] = p;
                    }
                }
                else k.RutHasW[ri] = false;
            }
            // landing: a ring of powder / dust thrown out from the kart
            if (landed && sp > 6f && k.CamDist < 60f)
            {
                int n = (int)Mathf.Clamp(sp * 1.1f, 10, 34);
                var kind = powder > 0 ? SprayKind.Powder : SprayKind.Dust;
                var col = powder > 0 ? baseCol with { A = 0.5f } : DustCol with { A = 0.3f };
                for (int i = 0; i < n && fx.Has(kind); i++)
                {
                    float a = Fx.Rand(0, Mathf.Tau);
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    fx.Emit(kind, k.Pos + dir * Fx.Rand(0.4f, 1.0f) + up * 0.1f, dir * Fx.Rand(2f, 5.5f) + up * Fx.Rand(0.8f, 2.6f) + k.Fwd * sp * 0.2f, col);
                }
            }
        }
    }
}
