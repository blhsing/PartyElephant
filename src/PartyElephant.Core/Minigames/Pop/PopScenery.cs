namespace PartyElephant.Core.Minigames;

/// <summary>
/// What a kart body (<see cref="KartContact"/>) meets in a Jingle Pop arena besides the other karts and the train:
/// <list type="bullet">
/// <item>the solids (posts, maze walls, the tree, the gate, the ridge rocks; spinning poles and gates follow the sim);</item>
/// <item>the sides of the raised ground the TV draws as terrain: raised floors on terrain, rock or a stack (and every block floor), the ramps and
/// the spiral path, each grown by <see cref="Skirt"/> (the slope of the terrain mesh round them). Such an item stops a kart only where its top is
/// more than a step (<see cref="PopArenaModel.StepUp"/>) above the kart, so a kart drives up a ramp or onto a floor it can step on, and a kart
/// beside a ramp meets its side where the ramp is high;</item>
/// <item>landmark footprints: the presents banked round the gift mound, the train tunnel jambs, the elf workshop (the TV's boxes for them);</item>
/// <item>the dressing (<see cref="PopDecor"/>): the trunks of the rim firs, hill pines and pond trees, the snowmen, boulders, gift stacks and rim houses.</item>
/// </list>
/// Each item is a box (or a disc) whose top may rise along it (ramps, the spiral). Built once per arena and player count; the phone builds the
/// same list (<c>web/play/js/popmodel.js</c> scenery): change both.
/// </summary>
public sealed class PopScenery
{
    /// <summary>The terrain mesh's slope round raised ground, beyond the sim footprint (m).</summary>
    public const float Skirt = 0.7f;
    public const int SpiralSegments = 24;
    /// <summary>The TV's tunnel portal scale and its jambs (PopArenaScene.Glb.cs, PopLandmarks.cs).</summary>
    public const float TunnelScale = 1.55f, JambOffset = 3.05f, JambHalfX = 0.95f, JambHalfZ = 2.0f, JambHeight = 6f;
    /// <summary>Presents banked round a stack floor: margin (m) and how far below the top they reach (PopLandmarks.cs).</summary>
    public const float BankMargin = 2.6f, BankBelowTop = 1.9f;
    /// <summary>A kart's roof above its ground (m) for the solids' height range (as the old circle test).</summary>
    public const float KartTop = 1.1f;
    /// <summary>The train's swept envelope round its track's centre line: half width (m; the widest car, its overhang on the curve and the
    /// clearance margin; the TV measures it from the art, PopTrainClearance.cs, and its review check fails when that exceeds this) and the
    /// height range above the ground. No solid the karts meet may reach into it: the TV draws every solid, and nothing may stand in the train's way.</summary>
    public const float TrainEnvelopeHalf = 3.3f, TrainEnvelopeFloor = 0.6f, TrainEnvelopeTop = 6.4f;

    /// <summary>One item. Rect: centre, heading (Psi), half length along the heading (Hl) and half width (Hw); disc: Hl = Hw = 0 and radius R.
    /// Top at the centre and its rise per metre along the heading (clamped to the item's length). <see cref="Solid"/>: the index of the solid
    /// (its pose, gate and smashing are the sim's), or -1.</summary>
    public readonly record struct Item(int Solid, bool Ground, float X, float Z, float Psi, float Hl, float Hw, float R, float Y0, float Top, float Slope, float Run)
    {
        public float Bound { get; } = R > 0f && Hl == 0f ? R : MathF.Sqrt(Hl * Hl + Hw * Hw);

        /// <summary>Height of the top at a point (the ramps and the spiral rise along the heading).</summary>
        public float TopAt(float x, float z)
        {
            if (Slope == 0f) return Top;
            float u = Math.Clamp((x - X) * MathF.Sin(Psi) - (z - Z) * MathF.Cos(Psi), -Run, Run);
            return Top + Slope * u;
        }

        /// <summary>True when a kart whose ground is at <paramref name="y"/> meets the item at the point (x, z).</summary>
        public bool Stops(float y, float x, float z)
        {
            if (Ground) return TopAt(x, z) > y + PopArenaModel.StepUp;
            return y + KartTop >= Y0 && y <= Top - 0.15f;
        }
    }

    public Item[] Items { get; }
    /// <summary>The dressing (<see cref="PopDecor"/>), placed clear of the other items; its colliders are the last items.</summary>
    public PopDecorItem[] Decor { get; }

    /// <summary>Broad phase: the arena in square cells of <see cref="CellSize"/> m, each listing (in item order, so the contact order is the full
    /// list's) the items a kart whose centre is in the cell can touch: those within their bound plus <see cref="CellReach"/>, and the spinning
    /// solids whose circle about the arena centre comes that close.</summary>
    public const float CellSize = 8f, CellReach = 3f;
    private readonly int[][] _cells;
    private readonly int _gn;
    private readonly float _ext;

    /// <summary>Indices into <see cref="Items"/> a kart centred at (x, z) may touch (see <see cref="CellSize"/>); every item outside the grid.</summary>
    public int[] Near(float x, float z)
    {
        int ix = (int)MathF.Floor((x + _ext) / CellSize), iz = (int)MathF.Floor((z + _ext) / CellSize);
        return ix < 0 || iz < 0 || ix >= _gn || iz >= _gn ? _all : _cells[iz * _gn + ix];
    }
    private readonly int[] _all;
    /// <summary>The train's track (radius, half width with a margin; 0 without a train): the raised ground leaves its cutting clear.</summary>
    public float TrainR { get; }
    public float TrainHalf { get; }

    /// <summary>True when the item stops a kart (centre <paramref name="kx"/>, <paramref name="kz"/>, ground at <paramref name="y"/>) touching it at the point (x, z)
    /// (<see cref="Item.Stops"/>; raised ground leaves a kart in the train's cutting alone where it touches it inside the cutting).</summary>
    private bool InCutting(float x, float z) => TrainR > 0f && MathF.Abs(MathF.Sqrt(x * x + z * z) - TrainR) < TrainHalf;

    public bool Stops(in Item it, float y, float x, float z, float kx, float kz)
    {
        if (it.Ground && InCutting(kx, kz) && InCutting(x, z)) return false;
        return it.Stops(y, x, z);
    }

    public PopScenery(PopArenaModel m)
    {
        var l = new List<Item>();
        for (int n = 0; n < m.Solids.Length; n++)
        {
            var s = m.Solids[n];
            l.Add(s.Shape == "rect" ? new Item(n, false, s.X, s.Z, s.Heading, s.Hz, s.Hx, 0f, s.Y0, s.Y1, 0f, 0f)
                                    : new Item(n, false, s.X, s.Z, 0f, 0f, 0f, s.R, s.Y0, s.Y1, 0f, 0f));
        }
        float low = m.MinY - 50f;
        foreach (var f in m.Floors)
        {
            if (f.LiftPeriod > 0f || f.TrapPeriod > 0f || f.Shape == "ring") continue;
            if (!f.Block && f.Support is not ("terrain" or "rock" or "stack")) continue;
            l.Add(f.Shape == "rect" ? new Item(-1, true, f.X, f.Z, f.Heading, f.Hz + Skirt, f.Hx + Skirt, 0f, low, f.Y, 0f, 0f)
                                    : new Item(-1, true, f.X, f.Z, 0f, 0f, 0f, f.R + Skirt, low, f.Y, 0f, 0f));
            if (f.Support == "stack" && f.Shape == "rect")
                l.Add(new Item(-1, false, f.X, f.Z, f.Heading, f.Hz + BankMargin, f.Hx + BankMargin, 0f, low, MathF.Max(1.5f, f.Y - BankBelowTop), 0f, 0f));
        }
        foreach (var r in m.Ramps)
        {
            float s = MathF.Sin(r.Heading), c = MathF.Cos(r.Heading), h = r.Length * 0.5f;
            l.Add(new Item(-1, true, r.X + s * h, r.Z - c * h, r.Heading, h + Skirt, r.Width * 0.5f + Skirt, 0f, low, (r.Y0 + r.Y1) * 0.5f, (r.Y1 - r.Y0) / r.Length, h));
        }
        foreach (var sp in m.Spirals)
        {
            float da = sp.Sweep / SpiralSegments, sg = sp.Sweep >= 0f ? 1f : -1f;
            float hl = sp.Radius * MathF.Sin(MathF.Abs(da) * 0.5f), slope = (sp.Y1 - sp.Y0) / (MathF.Abs(sp.Sweep) * sp.Radius);
            for (int k = 0; k < SpiralSegments; k++)
            {
                float fm = (k + 0.5f) / SpiralSegments, am = sp.A0 + sp.Sweep * fm;
                l.Add(new Item(-1, true, sp.Cx + MathF.Sin(am) * sp.Radius, sp.Cz - MathF.Cos(am) * sp.Radius, am + sg * MathF.PI * 0.5f,
                    hl + 0.05f, sp.Width * 0.5f + Skirt, 0f, low, sp.Y0 + (sp.Y1 - sp.Y0) * fm, slope, hl));
            }
        }
        var tr = m.Elements.FirstOrDefault(e => e.Code == PopEl.Train);
        bool train = tr is not null;
        if (tr is not null) { TrainR = tr.Data.V("radius", 50f); TrainHalf = tr.Data.V("width", 5f) * 0.5f + 0.3f; }
        foreach (var lm in m.Data.Landmarks)
        {
            if (lm.Kind == "trainTunnel" && train)
                for (int sd = -1; sd <= 1; sd += 2)
                    l.Add(new Item(-1, false, lm.X + sd * JambOffset * TunnelScale, lm.Z, 0f, JambHalfZ * TunnelScale, JambHalfX * TunnelScale, 0f, low, JambHeight * TunnelScale, 0f, 0f));
            else if (lm.Kind == "elfWorkshop" && m.Radius >= 80f)
                l.Add(new Item(-1, false, lm.X - 1f, lm.Z, 0f, 7.3f, 3.3f, 0f, low, 10.8f, 0f, 0f));
        }
        // the dressing (PopDecor): tree trunks and snowmen as discs, boulders, gift stacks and houses as boxes turned by the drawn yaw
        // (a Godot yaw about +Y is the heading -yaw; the model's z half extent lies along the heading)
        Decor = PopDecor.Build(m, l);
        foreach (var d in Decor) l.Add(ItemOf(d, low));
        Items = l.ToArray();
        _all = Enumerable.Range(0, Items.Length).ToArray();
        _ext = m.Radius + 8f;
        _gn = (int)MathF.Ceiling(2f * _ext / CellSize);
        _cells = new int[_gn * _gn][];
        var cell = new List<int>();
        for (int iz = 0; iz < _gn; iz++)
            for (int ix = 0; ix < _gn; ix++)
            {
                float x0 = -_ext + ix * CellSize, z0 = -_ext + iz * CellSize, x1 = x0 + CellSize, z1 = z0 + CellSize;
                cell.Clear();
                for (int n = 0; n < Items.Length; n++)
                {
                    var it = Items[n];
                    float reach = it.Bound + CellReach;
                    if (it.Solid >= 0 && m.Solids[it.Solid].Spin != 0f)
                    {   // turns about the arena centre: the annulus it sweeps against the cell's nearest and farthest distance from the centre
                        float r = MathF.Sqrt(it.X * it.X + it.Z * it.Z);
                        float nx = Math.Clamp(0f, x0, x1), nz = Math.Clamp(0f, z0, z1), dMin = MathF.Sqrt(nx * nx + nz * nz);
                        float fx = MathF.Max(MathF.Abs(x0), MathF.Abs(x1)), fz = MathF.Max(MathF.Abs(z0), MathF.Abs(z1)), dMax = MathF.Sqrt(fx * fx + fz * fz);
                        if (dMin <= r + reach && dMax >= r - reach) cell.Add(n);
                    }
                    else
                    {
                        float cx = Math.Clamp(it.X, x0, x1) - it.X, cz = Math.Clamp(it.Z, z0, z1) - it.Z;
                        if (cx * cx + cz * cz <= reach * reach) cell.Add(n);
                    }
                }
                _cells[iz * _gn + ix] = cell.ToArray();
            }
    }

    /// <summary>True when a kart placed at (x, z) with its ground at <paramref name="y"/> would be inside an item, or closer than <paramref name="margin"/>
    /// to one that stops it (spawns, respawns and gremlins are placed only where this is false). Solids are left to the caller: their pose moves.
    /// <paramref name="propsOnly"/>: the landmarks and props alone (no raised ground).</summary>
    public bool Blocked(float x, float z, float y, float margin, bool propsOnly = false)
    {
        foreach (var it in Items)
        {
            if (it.Solid >= 0 || (propsOnly && it.Ground)) continue;
            float dx = x - it.X, dz = z - it.Z, reach = it.Bound + margin;
            if (dx * dx + dz * dz > reach * reach) continue;
            float cx = it.X, cz = it.Z;
            if (it.Hl != 0f || it.Hw != 0f)
            {
                float s = MathF.Sin(it.Psi), c = MathF.Cos(it.Psi);
                float u = Math.Clamp(dx * s - dz * c, -it.Hl, it.Hl), v = Math.Clamp(dx * c + dz * s, -it.Hw, it.Hw);
                cx = it.X + u * s + v * c; cz = it.Z - u * c + v * s;
            }
            float ex = x - cx, ez = z - cz, d = MathF.Sqrt(ex * ex + ez * ez);
            if (d - it.R >= margin) continue;
            // the footprint point nearest the spot (the spot itself when it is inside)
            float px = x, pz = z;
            if (d > it.R) { float f = it.R / d; px = cx + ex * f; pz = cz + ez * f; }
            if (Stops(it, y, px, pz, x, z)) return true;
        }
        return false;
    }

    /// <summary>The collider of a prop (<see cref="PopDecor"/>): a disc, or a box turned by the drawn yaw (a Godot yaw about +Y is the heading
    /// -yaw; the model's z half extent lies along the heading), from <paramref name="low"/> up to its top.</summary>
    public static Item ItemOf(in PopDecorItem d, float low)
        => d.R > 0f ? new Item(-1, false, d.X, d.Z, 0f, 0f, 0f, d.R, low, d.Top, 0f, 0f) : new Item(-1, false, d.X, d.Z, -d.Yaw, d.Hz, d.Hx, 0f, low, d.Top, 0f, 0f);

    /// <summary>The contact body of an item at a pose (static: no velocity; a spinning solid turns about the arena centre at <paramref name="spin"/>).</summary>
    public static KartContact.Body Body(in Item it, float x, float z, float psi, float spin)
    {
        float vx = -spin * z, vz = spin * x;
        if (it.Hl == 0f && it.Hw == 0f)
            return new KartContact.Body { X = x, Z = z, Vx = vx, Vz = vz, W = spin, Fx = 0f, Fz = -1f, InvM = 0f, InvI = 0f, R = it.R, Bound = it.R };
        float r = MathF.Min(KartContact.CornerRadius, MathF.Min(it.Hl, it.Hw));
        return new KartContact.Body
        {
            X = x, Z = z, Vx = vx, Vz = vz, W = spin, Fx = MathF.Sin(psi), Fz = -MathF.Cos(psi), InvM = 0f, InvI = 0f,
            R = r, Il = it.Hl - r, Iw = it.Hw - r, Bound = it.Bound,
        };
    }
}
