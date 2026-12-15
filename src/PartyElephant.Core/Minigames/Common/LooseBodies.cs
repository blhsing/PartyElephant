namespace PartyElephant.Core.Minigames;

/// <summary>
/// The shape and the ground behaviour of one loose body (shared by Jingle Rally and Jingle Pop): a rounded box in the ground plane (inner half length
/// <see cref="HalfLength"/> along its axis, inner half width <see cref="HalfWidth"/>, corner radius <see cref="Radius"/>; a log or a bottle is a
/// capsule: half width 0), <see cref="Height"/> m tall, <see cref="Mass"/> in kart units (a Dasher weighs 1). Ground friction is scaled by
/// <see cref="Along"/> along the axis and <see cref="Across"/> across it (a log or a bottle rolls across its length: a small Across), and a body that
/// <see cref="Rolls"/> keeps its roll angle about its axis for the renderers. <see cref="Bounce"/>: restitution of its contacts.
/// </summary>
public readonly record struct LooseShape(float HalfLength, float HalfWidth, float Radius, float Height, float Mass, float Along, float Across, float Bounce, bool Rolls)
{
    public float Bound => MathF.Sqrt(HalfLength * HalfLength + HalfWidth * HalfWidth) + Radius;
    /// <summary>Inverse yaw inertia of a solid box of the footprint.</summary>
    public float InvInertia { get { float l = 2f * (HalfLength + Radius), w = 2f * (HalfWidth + Radius); return 12f / (Mass * (l * l + w * w)); } }
}

/// <summary>
/// A small fixed set of loose bodies on a game's ground: logs, stones, presents, bottles... (docs/RALLY.md "Loose props"). Deterministic (fixed order,
/// no RNG) and cheap: only awake bodies are stepped; a sleeping one costs a grid lookup per query. The game owns the rest: what the ground under a
/// body is (<see cref="GroundFn"/>: height and friction share), which fixed solids push it out, when a moved body goes back to its spot, and who
/// meets it (karts in the game's contact solver through <see cref="Body"/> / <see cref="Take"/>, anything else through <see cref="Touch"/>).
/// <para>Physics per substep (<see cref="Step"/>): move, slow by ground friction (friction share x gravity x the shape's Along / Across factor, the
/// spin likewise), ride the ground; below <see cref="SleepSpeed"/> m/s and <see cref="SleepSpin"/> rad/s for <see cref="SleepSeconds"/> a body
/// sleeps. Wire (<see cref="Wire"/>): only the bodies away from their spots, six integers each.</para>
/// </summary>
public sealed class LooseBodies
{
    public const float SleepSpeed = 0.2f, SleepSpin = 0.08f, SleepSeconds = 0.35f;
    public const float CellSize = 8f;

    /// <summary>The motion state of one body. <see cref="Tag"/>: the game's own reference (a road piece, a floor).</summary>
    public sealed class State
    {
        public float X, Z, Y, Psi, Vx, Vz, W, Roll, YOff;
        public bool Awake, Moved;
        /// <summary>False for an empty slot of a pool (<see cref="LooseBodies(int)"/>): it takes part in nothing.</summary>
        public bool Active = true;
        /// <summary>Substeps below the sleep thresholds; ticks at rest while moved (the game's reset policy reads it).</summary>
        public int Calm, Rest, Seg = -1;
        public object? Tag;
    }

    /// <summary>The ground under body <paramref name="i"/> at its current place: false when there is none (it fell off), else the ground height and the
    /// friction share there (asphalt about 0.55, packed snow 0.45, soft snow 0.8, ice 0.1).</summary>
    public delegate bool GroundFn(int i, State s, out float groundY, out float friction);

    public LooseShape[] Shapes { get; }
    /// <summary>Spots: centre, ground height and heading (sim heading: the axis points along (sin psi, -cos psi)).</summary>
    public (float X, float Y, float Z, float Psi)[] Spots { get; }
    public State[] S { get; }
    private readonly List<int> _awake = new();
    private readonly Dictionary<long, int[]> _cells = new();
    private static readonly int[] None = [];
    public readonly float Reach;
    public int Count => S.Length;
    /// <summary>A pool (bodies that come and go with the game's objects, <see cref="Spawn"/>): no grid, <see cref="Near"/> lists every live body.</summary>
    public bool Pooled { get; }
    private readonly List<int> _live = new();
    private int[] _liveArr = [];

    /// <summary>A pool of <paramref name="capacity"/> empty slots for bodies that come and go (Jingle Pop's dropped items): a small arena, so no grid.</summary>
    public LooseBodies(int capacity)
    {
        Pooled = true; Reach = float.MaxValue;
        Shapes = new LooseShape[capacity]; Spots = new (float, float, float, float)[capacity];
        S = new State[capacity];
        for (int i = 0; i < capacity; i++) S[i] = new State { Active = false };
    }

    /// <summary>A body of <paramref name="shape"/> at rest at (x, y, z) with heading <paramref name="psi"/> (also its spot) in the first empty slot of a
    /// pool; -1 when the pool is full. <paramref name="tag"/>: the game's own reference.</summary>
    public int Spawn(LooseShape shape, float x, float y, float z, float psi, object? tag = null)
    {
        for (int i = 0; i < S.Length; i++)
        {
            if (S[i].Active) continue;
            Shapes[i] = shape; Spots[i] = (x, y, z, psi);
            S[i] = new State { X = x, Y = y, Z = z, Psi = psi, Active = true, Tag = tag };
            int at = _live.BinarySearch(i); if (at < 0) _live.Insert(~at, i);
            _liveArr = _live.ToArray();
            return i;
        }
        return -1;
    }

    /// <summary>Empties slot <paramref name="i"/> of a pool.</summary>
    public void Despawn(int i)
    {
        if (i < 0 || i >= S.Length || !S[i].Active) return;
        if (S[i].Awake) Sleep(i);
        S[i].Active = false;
        int at = _live.BinarySearch(i); if (at >= 0) _live.RemoveAt(at);
        _liveArr = _live.ToArray();
    }
    public IReadOnlyList<int> Awake => _awake;

    /// <param name="reach">A body never strays further than this from its spot while it can be found (its grid reach).</param>
    public LooseBodies(LooseShape[] shapes, (float X, float Y, float Z, float Psi)[] spots, float reach = 20f)
    {
        Shapes = shapes; Spots = spots; Reach = reach;
        S = new State[spots.Length];
        for (int i = 0; i < spots.Length; i++) S[i] = new State { X = spots[i].X, Y = spots[i].Y, Z = spots[i].Z, Psi = spots[i].Psi };
        var lists = new Dictionary<long, List<int>>();
        for (int i = 0; i < spots.Length; i++)
        {
            float r = shapes[i].Bound + reach + 2f;
            int x0 = Cell(spots[i].X - r), x1 = Cell(spots[i].X + r), z0 = Cell(spots[i].Z - r), z1 = Cell(spots[i].Z + r);
            for (int cx = x0; cx <= x1; cx++)
                for (int cz = z0; cz <= z1; cz++)
                {
                    long key = Key(cx, cz);
                    if (!lists.TryGetValue(key, out var l)) lists[key] = l = new();
                    l.Add(i);
                }
        }
        foreach (var (k, l) in lists) _cells[k] = l.ToArray();
    }

    private static int Cell(float v) => (int)MathF.Floor(v / CellSize);
    private static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

    private readonly List<int> _stray = new();          // ascending: bodies further than the reach (less 3 m) from their spots, which the grid may miss

    /// <summary>Indices (ascending) of the bodies whose spot is within the reach (plus their size and 2 m) of the point, then any body that strayed
    /// further than that from its spot (a rare few, until the game puts them back).</summary>
    public int[] Near(float x, float z)
    {
        if (Pooled) return _liveArr;
        var g = _cells.TryGetValue(Key(Cell(x), Cell(z)), out var l) ? l : None;
        if (_stray.Count == 0) return g;
        var all = new List<int>(g);
        foreach (int i in _stray) if (Array.BinarySearch(g, i) < 0) all.Add(i);
        return all.ToArray();
    }

    /// <summary>Keeps the stray list up to date for body <paramref name="i"/> (after it moved or was placed).</summary>
    public void Placed(int i)
    {
        if (Pooled) return;
        var b = S[i]; var p = Spots[i];
        float dx = b.X - p.X, dz = b.Z - p.Z, r = Reach - 3f;
        bool far = dx * dx + dz * dz > r * r;
        int at = _stray.BinarySearch(i);
        if (far && at < 0) _stray.Insert(~at, i);
        else if (!far && at >= 0) _stray.RemoveAt(at);
    }

    public static float Toward0(float v, float d) => MathF.Abs(v) <= d ? 0f : v - MathF.Sign(v) * d;

    /// <summary>The solver body of body <paramref name="i"/> where it is now.</summary>
    public KartContact.Body Body(int i)
    {
        var d = Shapes[i]; var b = S[i];
        return new KartContact.Body
        {
            X = b.X, Z = b.Z, Vx = b.Vx, Vz = b.Vz, W = b.W, Fx = MathF.Sin(b.Psi), Fz = -MathF.Cos(b.Psi),
            InvM = 1f / d.Mass, InvI = d.InvInertia, R = d.Radius, Il = d.HalfLength, Iw = d.HalfWidth, Bound = d.Bound, E = d.Bounce,
        };
    }

    /// <summary>Body <paramref name="i"/> takes a solver body's state; true (and it wakes) when that changed it.</summary>
    public bool Take(int i, in KartContact.Body o)
    {
        var b = S[i];
        if (o.X == b.X && o.Z == b.Z && o.Vx == b.Vx && o.Vz == b.Vz && o.W == b.W) return false;
        b.X = o.X; b.Z = o.Z; b.Vx = o.Vx; b.Vz = o.Vz; b.W = o.W;
        Wake(i);
        return true;
    }

    public void Wake(int i)
    {
        var b = S[i];
        b.Calm = 0; b.Rest = 0; b.Moved = true;
        if (b.Awake) return;
        b.Awake = true;
        int at = _awake.BinarySearch(i);
        if (at < 0) _awake.Insert(~at, i);
    }

    public void Sleep(int i)
    {
        var b = S[i];
        b.Awake = false; b.Vx = b.Vz = b.W = 0f; b.Calm = 0;
        int at = _awake.BinarySearch(i);
        if (at >= 0) _awake.RemoveAt(at);
    }

    /// <summary>Puts body <paramref name="i"/> back on its spot, at rest.</summary>
    public void Home(int i)
    {
        var b = S[i]; var p = Spots[i];
        if (b.Awake) Sleep(i);
        b.X = p.X; b.Z = p.Z; b.Y = p.Y; b.Psi = p.Psi; b.Roll = 0f; b.Vx = b.Vz = b.W = 0f;
        b.Moved = false; b.Rest = 0; b.Calm = 0; b.Seg = -1;
        Placed(i);
    }

    /// <summary>True when body <paramref name="i"/> rests within 5 cm and 0.02 rad of its spot.</summary>
    public bool NearHome(int i)
    {
        var b = S[i]; var p = Spots[i];
        float hx = b.X - p.X, hz = b.Z - p.Z;
        float dpsi = MathF.IEEERemainder(b.Psi - p.Psi, MathF.Tau);
        return hx * hx + hz * hz < 0.05f * 0.05f && MathF.Abs(dpsi) < 0.02f;
    }

    /// <summary>One substep of the awake bodies (in descending index order, so one going to sleep leaves the list safely): move, ground friction by
    /// <paramref name="ground"/>, the ground height, sleep. A body with no ground under it is handed to <paramref name="offGround"/> (the game puts it back).</summary>
    public void Step(float dt, float gravity, GroundFn ground, Action<int> offGround)
    {
        if (_awake.Count == 0) return;
        int calmMax = (int)(SleepSeconds * 120f);     // two substeps a tick at 60 Hz
        for (int n = _awake.Count - 1; n >= 0; n--)
        {
            int i = _awake[n];
            var b = S[i]; var d = Shapes[i];
            b.X += b.Vx * dt; b.Z += b.Vz * dt;
            b.Psi = MathF.IEEERemainder(b.Psi + b.W * dt, MathF.Tau);
            if (!ground(i, b, out float gy, out float fr)) { offGround(i); continue; }
            b.Y = gy + b.YOff;
            float mu = fr * gravity * dt;
            float ax = MathF.Sin(b.Psi), az = -MathF.Cos(b.Psi), rx = -az, rz = ax;
            float va = b.Vx * ax + b.Vz * az, vc = b.Vx * rx + b.Vz * rz;
            if (d.Rolls) b.Roll = MathF.IEEERemainder(b.Roll + vc * dt / MathF.Max(0.05f, d.Radius), MathF.Tau);
            va = Toward0(va, mu * d.Along); vc = Toward0(vc, mu * d.Across);
            b.Vx = ax * va + rx * vc; b.Vz = az * va + rz * vc;
            b.W = Toward0(b.W, mu * d.Along * 1.5f / MathF.Max(0.3f, d.HalfLength + d.Radius));
            Placed(i);
            if (b.Vx * b.Vx + b.Vz * b.Vz < SleepSpeed * SleepSpeed && MathF.Abs(b.W) < SleepSpin)
            {
                if (++b.Calm >= calmMax) Sleep(i);
            }
            else b.Calm = 0;
        }
    }

    /// <summary>Pushes body <paramref name="i"/> out along (nx, nz) by <paramref name="depth"/> (a fixed solid): its speed into it reflected a little.</summary>
    public void PushOut(int i, float nx, float nz, float depth)
    {
        var b = S[i];
        b.X += nx * depth; b.Z += nz * depth;
        float vn = b.Vx * nx + b.Vz * nz;
        if (vn < 0f) { b.Vx -= nx * vn * 1.2f; b.Vz -= nz * vn * 1.2f; b.W *= 0.7f; }
    }

    /// <summary>
    /// Any other body (a critter, a thrown item, a dynamic body of the game's own) against the loose bodies round it: every body whose height band
    /// meets [<paramref name="bottom"/>, <paramref name="top"/>] (metres above its own ground; <paramref name="y"/> NaN = any level, else within 1.5 m)
    /// is resolved against <paramref name="body"/> with <see cref="KartContact.ResolvePair"/>, both by their masses (give <paramref name="body"/> its
    /// own InvM, or 0 to make it unpushable). Touched bodies wake and are handed to <paramref name="touched"/> (the game keeps them out of its fixed
    /// solids); <paramref name="body"/> comes back with its own push. Returns the number touched.
    /// </summary>
    public int Touch(ref KartContact.Body body, float y, float bottom, float top, Action<int>? touched = null)
    {
        int n = 0;
        foreach (int i in Near(body.X, body.Z))
        {
            var d = Shapes[i]; var b = S[i];
            if (bottom >= d.Height || top <= 0f) continue;
            if (!float.IsNaN(y) && MathF.Abs(y - b.Y) > 1.5f) continue;
            float dx = b.X - body.X, dz = b.Z - body.Z, br = d.Bound + body.Bound;
            if (dx * dx + dz * dz >= br * br) continue;
            var pb = Body(i);
            if (!KartContact.ResolvePair(ref pb, ref body, out _)) continue;
            Take(i, pb);
            Wake(i);
            touched?.Invoke(i);
            n++;
        }
        return n;
    }

    /// <summary>The moved bodies on the wire: six integers each, [index, dx cm, dz cm, dy cm, art yaw change mrad (minus the heading change: Godot's
    /// yaw turns the other way), roll crad]; null when every body is on its spot.</summary>
    public int[]? Wire()
    {
        List<int>? w = null;
        for (int i = 0; i < S.Length; i++)
        {
            var b = S[i];
            if (!b.Moved) continue;
            var p = Spots[i];
            (w ??= new()).Add(i);
            w.Add((int)MathF.Round((b.X - p.X) * 100f));
            w.Add((int)MathF.Round((b.Z - p.Z) * 100f));
            w.Add((int)MathF.Round((b.Y - p.Y) * 100f));
            w.Add((int)MathF.Round(-MathF.IEEERemainder(b.Psi - p.Psi, MathF.Tau) * 1000f));
            w.Add((int)MathF.Round(b.Roll * 100f));
        }
        return w?.ToArray();
    }
}
