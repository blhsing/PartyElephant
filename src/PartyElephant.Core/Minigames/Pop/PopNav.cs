namespace PartyElephant.Core.Minigames;

/// <summary>
/// Navigation grid for the bots (and the validator's reachability check): 3 m cells, one node per walkable level in a cell. A node is walkable when a surface
/// exists there that a kart can reach by ramps (not a lift, a bounce ledge or a trap floor), nothing solid or blocking stands on it, and the ground does not
/// end within 1.5 m (karts keep off the open edges). Danger nodes (blade circles, cannon lanes, presses, the train track, pads) are avoided unless the goal is there.
/// </summary>
public sealed class PopNav
{
    public const float Cell = 3f;
    private readonly int _w;
    private readonly float _x0, _z0;
    private readonly int[] _start;
    public readonly float[] NodeX, NodeZ, NodeY;
    public readonly bool[] Walk, Danger;
    public int Count => NodeX.Length;

    public PopNav(PopArenaModel m)
    {
        float ext = m.Radius + 2f;
        _x0 = -ext; _z0 = -ext; _w = (int)MathF.Ceiling(2 * ext / Cell);
        var xs = new List<float>(); var zs = new List<float>(); var ys = new List<float>(); var ok = new List<bool>(); var dg = new List<bool>();
        _start = new int[_w * _w + 1];
        var heights = new List<float>();
        for (int cz = 0; cz < _w; cz++)
            for (int cx = 0; cx < _w; cx++)
            {
                _start[cz * _w + cx] = xs.Count;
                float x = _x0 + (cx + 0.5f) * Cell, z = _z0 + (cz + 0.5f) * Cell;
                if (x * x + z * z > (m.Radius - 0.8f) * (m.Radius - 0.8f)) continue;
                heights.Clear();
                float ymax = 1000f;
                for (int guard = 0; guard < 8; guard++)
                {
                    var g = m.GroundAt(x, z, ymax, null);
                    if (!g.Has) break;
                    heights.Add(g.Y);
                    ymax = g.Y - 0.9f;
                }
                foreach (float y in heights)
                {
                    bool walk = Walkable(m, x, z, y);
                    bool danger = walk && IsDanger(m, x, z, y);
                    xs.Add(x); zs.Add(z); ys.Add(y); ok.Add(walk); dg.Add(danger);
                }
            }
        _start[_w * _w] = xs.Count;
        NodeX = [.. xs]; NodeZ = [.. zs]; NodeY = [.. ys]; Walk = [.. ok]; Danger = [.. dg];
        // the links: the eight neighbour cells, a node at most 0.95 m higher or lower, and the straight way there driveable (no step taller than a
        // kart drives up or down, no wall of a step or a bank too steep to climb): a bot never plans up the side of a ramp or a hill
        var adj = new List<int>(); _adjStart = new int[NodeX.Length + 1];
        for (int c = 0; c < _w * _w; c++)
        {
            int cx = c % _w, cz = c / _w;
            for (int n = _start[c]; n < _start[c + 1]; n++)
            {
                _adjStart[n] = adj.Count;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int ax = cx + dx, az = cz + dz;
                        if (ax < 0 || az < 0 || ax >= _w || az >= _w) continue;
                        int c2 = az * _w + ax;
                        for (int q = _start[c2]; q < _start[c2 + 1]; q++)
                            if (MathF.Abs(NodeY[q] - NodeY[n]) <= 0.95f && Driveable(m, NodeX[n], NodeZ[n], NodeY[n], NodeX[q], NodeZ[q], NodeY[q])) adj.Add(q);
                    }
            }
        }
        _adjStart[NodeX.Length] = adj.Count;
        _adj = [.. adj];
    }

    private readonly int[] _adj, _adjStart;
    /// <summary>Sample spacing (m) of the way between two nodes.</summary>
    public const float LinkStep = 0.5f;

    /// <summary>True when a kart drives straight from (x0, z0) on ground y0 to (x1, z1) on ground y1: ground all the way, no step taller than
    /// <see cref="PopArenaModel.StepUp"/> up or down, no wall (<see cref="PopArenaModel.Blocks"/>), and it arrives on the level y1.</summary>
    private static bool Driveable(PopArenaModel m, float x0, float z0, float y0, float x1, float z1, float y1)
    {
        float dx = x1 - x0, dz = z1 - z0;
        int n = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(dx * dx + dz * dz) / LinkStep));
        float px = x0, pz = z0, y = y0;
        for (int s = 1; s <= n; s++)
        {
            float qx = x0 + dx * s / n, qz = z0 + dz * s / n;
            if (m.Blocks(px, pz, y, qx, qz, true, null)) return false;
            var g = m.GroundAt(qx, qz, y + PopArenaModel.StepUp, null);
            if (!g.Has || g.Y < y - PopArenaModel.StepUp) return false;
            px = qx; pz = qz; y = g.Y;
        }
        return MathF.Abs(y - y1) < 0.2f;
    }

    /// <summary>True when a kart drives from node <paramref name="from"/> to its neighbour <paramref name="to"/> (see the links in the constructor).</summary>
    public bool Linked(int from, int to)
    {
        for (int a = _adjStart[from]; a < _adjStart[from + 1]; a++) if (_adj[a] == to) return true;
        return false;
    }

    private static bool Walkable(PopArenaModel m, float x, float z, float y)
    {
        var g = m.GroundAt(x, z, y + 0.1f, null);
        if (!g.Has || MathF.Abs(g.Y - y) > 0.2f) return false;
        if (g.Kind == 0)
        {
            var f = m.Floors[g.Index];
            if (f.Reach is "bounce" or "lift" or "none" || f.LiftPeriod > 0f || f.TrapPeriod > 0f) return false;
        }
        if (m.BlockedBelow(x, z, y)) return false;
        // not against the side of a hill, a ramp or a ledge (the scenery's raised ground and landmarks)
        if (m.Scenery.Blocked(x, z, y, 0.5f)) return false;
        foreach (var s in m.Solids)
        {
            if (y + 1.2f < s.Y0 || y > s.Y1 - 0.2f) continue;
            if (s.Gate != "") continue;
            if (PopGeom.Contains(s, x, z, 1.3f)) return false;
        }
        if (m.Data.Rim.Kind == "wall" && y < 3f && x * x + z * z > (m.RimRadius - 2.2f) * (m.RimRadius - 2.2f)) return false;
        // keep off the open edges: ground must continue 1.5 m around at about the same height
        for (int k = 0; k < 4; k++)
        {
            float ex = x + (k == 0 ? 1.5f : k == 1 ? -1.5f : 0f), ez = z + (k == 2 ? 1.5f : k == 3 ? -1.5f : 0f);
            if (ex * ex + ez * ez > m.Radius * m.Radius) { if (m.Data.Rim.Kind == "wall") continue; return false; }
            var e = m.GroundAt(ex, ez, y + PopArenaModel.StepUp, null);
            if (!e.Has || e.Y < y - 0.9f) return false;
        }
        return true;
    }

    private static bool IsDanger(PopArenaModel m, float x, float z, float y)
    {
        foreach (var e in m.Elements)
        {
            if (MathF.Abs(e.Y - y) > 2.5f) continue;
            float dx = x - e.X, dz = z - e.Z;
            switch (e.Kind)
            {
                case "spinBlade": case "swingArm":
                    { float r = e.Rt.Length + e.Rt.Thick + 1.2f; if (dx * dx + dz * dz < r * r) return true; break; }
                case "icicle": { float r = e.Rt.Radius + 1.4f; if (dx * dx + dz * dz < r * r) return true; break; }
                case "press": case "launchPad": case "drum": case "slowStrip": case "trapdoor": case "icePlate":
                    if (PopGeom.Contains(e.Data, x, z, 0.8f)) return true; break;
                case "snowballCannon":
                    {
                        var (mx, mz, ddx, ddz) = e.Rt.Muzzle();
                        float len = e.Rt.Life * e.Rt.Speed;
                        float t = Math.Clamp(((x - mx) * ddx + (z - mz) * ddz), 0f, len);
                        float px = mx + ddx * t - x, pz = mz + ddz * t - z;
                        if (px * px + pz * pz < 3.2f * 3.2f) return true;
                        break;
                    }
                case "train":
                    {
                        float tr = e.Data.V("radius", e.Data.R), rho = MathF.Sqrt(x * x + z * z);
                        if (MathF.Abs(rho - tr) < e.Data.V("width", 5f) * 0.5f + 1.5f) return true;
                        break;
                    }
            }
        }
        return false;
    }

    public int NodeAt(float x, float z, float y)
    {
        int cx = (int)MathF.Floor((x - _x0) / Cell), cz = (int)MathF.Floor((z - _z0) / Cell);
        int best = -1; float bd = float.MaxValue;
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int ax = cx + dx, az = cz + dz;
                if (ax < 0 || az < 0 || ax >= _w || az >= _w) continue;
                int c = az * _w + ax;
                for (int n = _start[c]; n < _start[c + 1]; n++)
                {
                    if (MathF.Abs(NodeY[n] - y) > 1.8f) continue;
                    float d = Score(n, x, z, y);
                    if (d < bd) { best = n; bd = d; }
                }
            }
        return best;
    }

    private float Score(int n, float x, float z, float y)
    {
        float ddx = NodeX[n] - x, ddz = NodeZ[n] - z;
        return MathF.Abs(NodeY[n] - y) * 2f + MathF.Sqrt(ddx * ddx + ddz * ddz) * 0.35f + (Walk[n] ? 0f : 2f);
    }

    /// <summary>Walking distance in cells from <paramref name="goal"/> to every node (int.MaxValue = unreachable). Danger nodes are skipped unless <paramref name="avoidDanger"/> is false.</summary>
    public void Distances(int goal, int[] dist, int[] queue, bool avoidDanger = true)
    {
        Array.Fill(dist, int.MaxValue);
        if (goal < 0) return;
        int head = 0, tail = 0;
        dist[goal] = 0; queue[tail++] = goal;
        while (head < tail)
        {
            int n = queue[head++];
            int c = CellOf(n);
            int cx = c % _w, cz = c / _w;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int ax = cx + dx, az = cz + dz;
                    if (ax < 0 || az < 0 || ax >= _w || az >= _w) continue;
                    int c2 = az * _w + ax;
                    for (int q = _start[c2]; q < _start[c2 + 1]; q++)
                    {
                        if (dist[q] != int.MaxValue || !Walk[q] || (avoidDanger && Danger[q])) continue;
                        if (!Linked(q, n)) continue;
                        dist[q] = dist[n] + 1; queue[tail++] = q;
                    }
                }
        }
    }

    private int[]? _cellOf;
    private int CellOf(int node)
    {
        if (_cellOf == null)
        {
            var co = new int[Count];
            for (int c = 0; c < _w * _w; c++) for (int n = _start[c]; n < _start[c + 1]; n++) co[n] = c;
            _cellOf = co;
        }
        return _cellOf[node];
    }

    /// <summary>The neighbour of <paramref name="node"/> (one step) with the smallest distance, or -1 when none is closer.</summary>
    public int Downhill(int node, int[] dist)
    {
        int c = CellOf(node), cx = c % _w, cz = c / _w, best = -1, bd = dist[node];
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                int ax = cx + dx, az = cz + dz;
                if (ax < 0 || az < 0 || ax >= _w || az >= _w) continue;
                int c2 = az * _w + ax;
                for (int q = _start[c2]; q < _start[c2 + 1]; q++)
                    if (dist[q] < bd && Linked(node, q)) { bd = dist[q]; best = q; }
            }
        return best;
    }

    /// <summary>Cells reachable from <paramref name="start"/> (ignoring danger): for the validator.</summary>
    public bool[] Reachable(int start)
    {
        var d = new int[Count]; var q = new int[Count];
        Distances(start, d, q, avoidDanger: false);
        return d.Select(v => v != int.MaxValue).ToArray();
    }
}
