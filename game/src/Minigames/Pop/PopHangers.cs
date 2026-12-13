using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Visible supports for what hangs over the arena (the open sky has no ceiling to hang from):
/// the icicles hang from frosted ice clusters on festival wires strung between tall timber masts at the rim (the wire runs square to the
/// icicle's radius, so the masts stand outside the driving area and the wire crosses the train loop far above its envelope),
/// the presses ride in a steel column-and-crown frame, and the sleigh lift's cable runs from a steel pylon arm.
/// </summary>
public sealed partial class PopArenaScene
{
    private const float WireHeight = 14f, WireSag = 1.1f;
    private PropParts? _hangers;
    private PropParts Hangers => _hangers ??= new PropParts(true);

    /// <summary>A round bar from <paramref name="a"/> to <paramref name="b"/>.</summary>
    private static void Bar(MgMesh m, Vector3 a, Vector3 b, float r, Color col, int segs = 8)
    {
        var d = b - a; float len = d.Length();
        if (len < 1e-4f) return;
        var y = d / len;
        var x = (MathF.Abs(y.Y) < 0.95f ? Vector3.Up : Vector3.Right).Cross(y).Normalized();
        var z = x.Cross(y);
        m.Add(new CylinderMesh { TopRadius = r, BottomRadius = r, Height = 1f, RadialSegments = segs, Rings = 1 }, new Transform3D(new Basis(x, y * len, z), (a + b) * 0.5f), col);
    }

    /// <summary>A square beam from <paramref name="a"/> to <paramref name="b"/> (steel sections, timber).</summary>
    private static void Beam(MgMesh m, Vector3 a, Vector3 b, float w, float h, Color col)
    {
        var d = b - a; float len = d.Length();
        if (len < 1e-4f) return;
        var z = d / len;
        var x = (MathF.Abs(z.Y) < 0.95f ? Vector3.Up : Vector3.Right).Cross(z).Normalized();
        var y = z.Cross(x);
        m.Add(new BoxMesh { Size = Vector3.One }, new Transform3D(new Basis(x * w, y * h, z * len), (a + b) * 0.5f), col);
    }

    /// <summary>The festival wire over an icicle at (x, z): masts at the rim, the wire, the ice cluster. Returns the height the icicle hangs from.</summary>
    private float IcicleWire(float x, float z)
    {
        float d = MathF.Sqrt(x * x + z * z), rm = Radius + 1.6f;
        var u = d > 0.5f ? new Vector2(-z / d, x / d) : new Vector2(1, 0);       // square to the icicle's radius
        float half = MathF.Sqrt(MathF.Max(1f, rm * rm - d * d));
        var p = new Vector2(x, z);
        var a2 = p - u * half; var b2 = p + u * half;
        float ga = HeightAt(a2.X, a2.Y), gb = HeightAt(b2.X, b2.Y);
        var A = new Vector3(a2.X, ga + WireHeight, a2.Y); var B = new Vector3(b2.X, gb + WireHeight, b2.Y);
        var pp = Hangers;
        var wood = pp.For("weatheredLogPlanks"); var steel = pp.For("brushedSteelChute"); var ice = pp.For("clearGlazeIce"); var lamp = pp.For("@glow");
        foreach (var (top, g) in new[] { (A, ga), (B, gb) })
        {
            var foot = new Vector3(top.X, g - 0.3f, top.Z);
            Bar(wood, foot, top + Vector3.Up * 0.6f, 0.32f, new Color("8A6B4C"), 10);
            // a cross-arm with a lantern, iron straps and a snow cap
            var outw = new Vector3(top.X, 0, top.Z).Normalized();
            var side = Vector3.Up.Cross(outw);
            Beam(wood, top + side * 1.1f + Vector3.Up * 0.2f, top - side * 1.1f + Vector3.Up * 0.2f, 0.22f, 0.26f, new Color("7A5C40"));
            for (int k = 0; k < 3; k++) Bar(steel, top + Vector3.Up * (-2f - k * 3.6f) - Vector3.Up * 0.06f, top + Vector3.Up * (-2f - k * 3.6f) + Vector3.Up * 0.06f, 0.35f, new Color("3A3836"), 10);
            pp.For("powderSnowDrift").Sphere(0.42f, top + Vector3.Up * 0.75f, new Color("F4F8FF"), new Vector3(1f, 0.45f, 1f), 8);
            lamp.Sphere(0.24f, top + side * 1.0f - Vector3.Up * 0.25f, new Color("FFD58A"), null, 8);
            lamp.Sphere(0.24f, top - side * 1.0f - Vector3.Up * 0.25f, new Color("FFD58A"), null, 8);
            // a guy wire to an anchor block outside the rim
            var anchor = foot + outw * 6.5f + Vector3.Up * 0.3f;
            Bar(steel, top + Vector3.Up * 0.1f, anchor, 0.03f, new Color("2E2C2A"), 5);
            steel.Box(new Vector3(0.7f, 0.5f, 0.7f), anchor - Vector3.Up * 0.1f, new Color("6E737A"));
        }
        // the wire sags as a parabola; segments with small fairy lights along it
        const int N = 24;
        Vector3 W(float t) => A.Lerp(B, t) - Vector3.Up * (WireSag * 4f * t * (1f - t));
        for (int k = 0; k < N; k++)
        {
            Bar(steel, W(k / (float)N), W((k + 1f) / N), 0.035f, new Color("2A2826"), 5);
            if (k > 0) lamp.Sphere(0.09f, W(k / (float)N) - Vector3.Up * 0.12f, k % 3 == 0 ? new Color("FF6B5A") : k % 3 == 1 ? new Color("FFD58A") : new Color("8FE3A8"), null, 6);
        }
        // the hang point: a clamp on the wire and a frosted cluster of ice the icicle grows from
        float tp = 0.5f;          // the icicle sits at the chord's middle (the wire is square to its radius through it)
        var hp = W(tp);
        steel.Box(new Vector3(0.5f, 0.3f, 0.3f), hp, new Color("3A3836"));
        for (int k = 0; k < 7; k++)
        {
            float a = k * 0.9f, rr = k == 0 ? 0f : 0.55f;
            ice.Sphere(0.55f - (k == 0 ? 0f : 0.15f), hp + new Vector3(MathF.Cos(a) * rr, -0.45f - (k % 2) * 0.2f, MathF.Sin(a) * rr), new Color("CFE6F2"), new Vector3(1f, 0.8f, 1f), 10);
        }
        return hp.Y - 0.6f;
    }

    /// <summary>The press's steel frame: two columns either side along its X axis, a crown beam on top with the cylinder housing. Returns the crown's underside.</summary>
    private float PressFrame(float x, float z, float gy, float heading, float hx, float hz, float top)
    {
        var steel = Hangers.For("brushedSteelPress");
        var paint = Hangers.For("@lacquer");
        var basis = new Basis(Vector3.Up, -heading);
        Vector3 L(float u, float y, float v) => new Vector3(x, gy + y, z) + basis * new Vector3(u, 0, v) ;
        float cx = hx + 0.55f;
        foreach (float s in new[] { -1f, 1f })
        {
            Beam(steel, L(s * cx, 0f, 0), L(s * cx, top + 0.6f, 0), 0.5f, 0.7f, new Color("7E8791"));
            // a foot plate and two braces
            steel.Box(new Vector3(1.2f, 0.12f, 1.4f), L(s * cx, 0.06f, 0), new Color("5E656D"), new Vector3(0, -Mathf.RadToDeg(heading), 0));
            Beam(steel, L(s * cx, 0.1f, -0.65f), L(s * cx, 2.2f, -0.05f), 0.16f, 0.16f, new Color("6E757D"));
            Beam(steel, L(s * cx, 0.1f, 0.65f), L(s * cx, 2.2f, 0.05f), 0.16f, 0.16f, new Color("6E757D"));
            // hazard stripes on the column foot
            for (int k = 0; k < 4; k++) paint.Box(new Vector3(0.54f, 0.22f, 0.74f), L(s * cx, 0.35f + k * 0.44f, 0), k % 2 == 0 ? new Color("F2C21B") : new Color("1A1A1A"), new Vector3(0, -Mathf.RadToDeg(heading), 0));
        }
        Beam(steel, L(-cx - 0.4f, top + 0.95f, 0), L(cx + 0.4f, top + 0.95f, 0), 0.9f, 0.7f, new Color("8A939C"));
        Bar(steel, L(0, top + 0.6f, 0), L(0, top + 2.1f, 0), 0.7f, new Color("6E757D"), 14);    // the cylinder housing
        paint.Box(new Vector3(0.3f, 0.3f, 0.3f), L(cx + 0.1f, top + 1.45f, -0.45f), new Color("E0362C"), new Vector3(0, -Mathf.RadToDeg(heading), 0));
        return gy + top + 0.6f;
    }

    /// <summary>The sleigh lift's pylon: a steel lattice mast beside the platform with an arm over the sleigh. Returns the arm's height.</summary>
    private float LiftPylon(float x, float z, float r, float armY)
    {
        var steel = Hangers.For("brushedSteelChute");
        var red = Hangers.For("@lacquer");
        // the mast stands beside the platform, off its round edge, the arm reaching over the sleigh
        var outw = new Vector3(x, 0, z).Normalized();
        var side = Vector3.Up.Cross(outw);
        var foot = new Vector3(x, 0, z) + side * (r + 1.6f);
        float g = HeightAt(foot.X, foot.Z);
        var top = new Vector3(foot.X, armY + 0.8f, foot.Z);
        // four legs tapering up, with cross bracing
        var legs = new List<(Vector3 Bottom, Vector3 Top)>();
        foreach (var (a, b) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
        {
            var off = outw * (a * 0.9f) + side * (b * 0.9f);
            legs.Add((new Vector3(foot.X, g - 0.2f, foot.Z) + off, top + off * 0.35f));
        }
        foreach (var (lb, lt) in legs) Beam(steel, lb, lt, 0.16f, 0.16f, new Color("9AA3AC"));
        for (int k = 0; k < 4; k++)
        {
            var (b0, t0) = legs[k]; var (b1, t1) = legs[(k + 1) % 4];
            for (int j = 0; j < 4; j++)
            {
                float f0 = j / 4f, f1 = (j + 1) / 4f;
                Beam(steel, b0.Lerp(t0, f0), b1.Lerp(t1, f1), 0.07f, 0.07f, new Color("8A939C"));
                Beam(steel, b1.Lerp(t1, f0), b0.Lerp(t0, f1), 0.07f, 0.07f, new Color("8A939C"));
            }
        }
        // the arm over the sleigh, a sheave wheel at its end, a red cap
        var tip = new Vector3(x, armY, z);
        Beam(steel, top - Vector3.Up * 0.4f, tip + Vector3.Up * 0.1f, 0.35f, 0.45f, new Color("B0B8C0"));
        Beam(steel, top + Vector3.Up * 0.5f, tip + Vector3.Up * 0.25f, 0.08f, 0.08f, new Color("8A939C"));
        red.Cyl(0.55f, 0.55f, 0.18f, tip - Vector3.Up * 0.15f, new Color("D9283D"), 16, new Vector3(0, 0, 90));
        red.Sphere(0.45f, top + Vector3.Up * 0.5f, new Color("D9283D"), null, 10);
        return armY - 0.3f;
    }

    /// <summary>Adds the supports built so far to the scene (once, after the elements).</summary>
    private void FlushHangers()
    {
        if (_hangers is null) return;
        var n = _hangers.Build("Hangers");
        SetLayers(n); _geo.AddChild(n); DrawStats += CountMeshes(n);
        _hangers = null;
    }
}
