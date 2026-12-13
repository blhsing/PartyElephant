using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;
using SNum = System.Numerics;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Trackside rail cameras, validated at build time against the terrain (line of sight to the road in both directions, camera not inside a bank),
/// and the keep-out cones around them: no tall dressing is planted between a rail camera and the road it films. Also the list of tall props
/// (<see cref="Occluders"/>) that <see cref="RallyOcclusion"/> uses to count how often something solid hides the subject.
/// </summary>
public sealed partial class RallyTrackScene
{
    public PartyElephant.Game.Highlights.RailSet Rails { get; private set; } = null!;
    public int RailsMoved, RailsDropped, RailsTotal, ConeSkipped;
    /// <summary>Tall props and landmarks: position, radius, height.</summary>
    public readonly List<(Vector3 Pos, float R, float H)> Occluders = new();
    /// <summary>Landmark footprints: the tall things that never fade (every instanced prop in <see cref="Occluders"/> does, see <see cref="RallyFade"/>).</summary>
    public readonly List<(Vector3 Pos, float R, float H)> HardOccluders = new();
    private readonly List<(Vector3 Rail, Vector3[] Targets)> _cones = new();

    private (Vector3 A, Vector3[] T) RailTargets(float s, Vector3 railPos)
    {
        var list = new List<Vector3>();
        float len = Model.Length;
        for (int i = -2; i <= 2; i++)
            foreach (float lat in new[] { -0.5f, 0f, 0.5f })
            {
                var p = Model.PositionAt(((s + i * 9f) % len + len) % len, lat * 2f * 0f + lat * 5f);
                list.Add(new Vector3(p.X, p.Y + 0.8f, p.Z));
            }
        return (railPos, list.ToArray());
    }

    private bool Sees(Vector3 a, Vector3 b)
    {
        for (int i = 1; i < 16; i++)
        {
            var p = a.Lerp(b, i / 16f);
            if (p.Y < Terrain.Height(p.X, p.Z) + 0.15f) return false;
        }
        return true;
    }

    private int Blockedness(Vector3 rail, Vector3[] targets)
    {
        int bad = 0;
        foreach (var t in targets) if (!Sees(rail, t)) bad++;
        return bad;
    }

    /// <summary>Builds the rail cameras (RailSet spacing) and moves or drops those that cannot see the road; registers their keep-out cones.</summary>
    private void BuildRails()
    {
        var m = Model;
        var raw = new PartyElephant.Game.Highlights.RailSet(m.Length, (s, lat) => { var p = m.PositionAt(s, lat); return (new SNum.Vector3(p.X, p.Y, p.Z), p.Tx, p.Tz, p.Half); });
        var ok = new List<PartyElephant.Game.Highlights.Rail>();
        RailsTotal = raw.Rails.Count;
        foreach (var r in raw.Rails)
        {
            var pos = new Vector3(r.Pos.X, r.Pos.Y, r.Pos.Z);
            var (_, tg) = RailTargets(r.S, pos);
            int bad = Blockedness(pos, tg);
            // the camera must also stand clear of the ground
            float g = Terrain.Height(pos.X, pos.Z);
            if (pos.Y < g + 2.2f) { pos.Y = g + 2.6f; bad = Blockedness(pos, tg); }
            float hill = MassFloor(pos, 2.2f);           // never inside a tunnel hill
            if (pos.Y < hill) { pos.Y = hill + 0.4f; bad = Blockedness(pos, tg); }
            bool moved = false;
            if (bad > 2)
            {
                var c = m.PositionAt(r.S, 0);
                foreach (float side in new[] { Math.Sign(((pos.X - c.X) * -c.Tz + (pos.Z - c.Z) * c.Tx)) == 0 ? 1f : Math.Sign(((pos.X - c.X) * -c.Tz + (pos.Z - c.Z) * c.Tx)), -1f })
                    foreach (float off in new[] { 9f, 6f, 13f, 18f })
                        foreach (float h in new[] { 3.4f, 5.5f, 8f })
                        {
                            var p = m.PositionAt(r.S, side * (c.Half + off));
                            var cand = new Vector3(p.X, p.Y + h, p.Z);
                            if (cand.Y < Terrain.Height(cand.X, cand.Z) + 2.2f) continue;
                            if (Blockedness(cand, tg) <= 2) { pos = cand; bad = 0; moved = true; goto found; }
                        }
                found:;
            }
            if (bad > 2) { RailsDropped++; continue; }
            if (moved) RailsMoved++;
            ok.Add(new PartyElephant.Game.Highlights.Rail(r.Index, r.S, new SNum.Vector3(pos.X, pos.Y, pos.Z)));
            _cones.Add((pos, tg));
        }
        Rails = new PartyElephant.Game.Highlights.RailSet(m.Length, ok);
        Log.Info("rally", $"rail cameras: {RailsTotal} planned, {RailsMoved} moved for line of sight, {RailsDropped} dropped, {ok.Count} kept");
    }

    /// <summary>True when a prop at (x, z) would stand in the view cone of a rail camera (it is not planted).</summary>
    private bool InRailCone(Vector3 pos, float radius)
    {
        foreach (var (rail, targets) in _cones)
        {
            float dx = pos.X - rail.X, dz = pos.Z - rail.Z;
            if (dx * dx + dz * dz > 110f * 110f) continue;
            foreach (var t in targets)
            {
                var ab = new Vector2(t.X - rail.X, t.Z - rail.Z);
                float l2 = ab.LengthSquared(); if (l2 < 1) continue;
                float u = Mathf.Clamp((dx * ab.X + dz * ab.Y) / l2, 0.06f, 1f);
                float ex = rail.X + ab.X * u - pos.X, ez = rail.Z + ab.Y * u - pos.Z;
                float w = 1.6f + radius + 2.2f * u;
                if (ex * ex + ez * ez < w * w) return true;
            }
        }
        return false;
    }
}
