using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Camera occlusion handling. The shaders include <c>rally_occlude.gdshaderinc</c> and dissolve scenery between <see cref="SetCamera"/>'s camera and
/// its subject; this class owns the two global uniforms and measures how often the subject kart is actually hidden behind something solid
/// (<c>--rally-occ-check</c>: a physics ray from the camera to the kart against the scene's collision-free geometry is not available, so the check
/// samples the terrain heightfield and the instanced props along the sight line).
/// </summary>
public static class RallyOcclusion
{
    private static bool _added;
    public static void Ensure()
    {
        if (_added) return;
        _added = true;
        RenderingServer.GlobalShaderParameterAdd("rally_cam", RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(1e6f, 1e6f, 1e6f));
        RenderingServer.GlobalShaderParameterAdd("rally_subject", RenderingServer.GlobalShaderParameterType.Vec3, Vector3.Zero);
    }

    public static void SetCamera(Vector3 cam, Vector3 subject)
    {
        Ensure();
        RenderingServer.GlobalShaderParameterSet("rally_cam", cam);
        RenderingServer.GlobalShaderParameterSet("rally_subject", subject);
    }

    /// <summary>Turns the fade off (split screen: several cameras share the scene).</summary>
    public static void Disable() => SetCamera(new Vector3(1e6f, 1e6f, 1e6f), Vector3.Zero);

    // ---- the dev check
    public static int Frames, TerrainHidden, SolidHidden;
    public static double LastLog;

    /// <summary>Counts a frame in which the straight line camera to subject dips below the ground (hills, cliffs, banks): real occlusion the fade cannot solve.</summary>
    public static int PropsOnLine;
    public static void Sample(RallyTerrain t, System.Collections.Generic.List<(Vector3 Pos, float R, float H)> occluders, Vector3 cam, Vector3 subject)
    {
        Frames++;
        bool terrain = false;
        for (int i = 1; i < 12; i++)
        {
            var p = cam.Lerp(subject, i / 12f);
            if (p.Y < t.Height(p.X, p.Z) - 0.25f) { terrain = true; break; }
        }
        if (terrain) TerrainHidden++;
        // tall props / landmarks whose body the sight line passes through (before the shader's dissolve tunnel is applied)
        var ab = new Vector2(subject.X - cam.X, subject.Z - cam.Z);
        float l2 = ab.LengthSquared();
        if (l2 < 4) return;
        foreach (var (pos, r, h) in occluders)
        {
            float dx = pos.X - cam.X, dz = pos.Z - cam.Z;
            float u = (dx * ab.X + dz * ab.Y) / l2;
            if (u < 0.04f || u > 0.97f) continue;
            float ex = cam.X + ab.X * u - pos.X, ez = cam.Z + ab.Y * u - pos.Z;
            if (ex * ex + ez * ez > r * r * 0.5f) continue;
            float y = cam.Y + (subject.Y - cam.Y) * u;
            if (y < pos.Y + h && y > pos.Y - 0.2f) { PropsOnLine++; return; }
        }
    }

    private static readonly System.Collections.Generic.Dictionary<string, (double Sum, int N, int Small)> _frame = new();
    /// <summary>Subject height as a fraction of the frame height, per shot type.</summary>
    public static void Framing(string shot, float frac)
    {
        _frame.TryGetValue(shot, out var v);
        _frame[shot] = (v.Sum + frac, v.N + 1, v.Small + (frac < 0.08f ? 1 : 0));
    }

    public static string Report() => Frames == 0 ? "no frames" : $"subject hidden by ground in {TerrainHidden} of {Frames} frames ({100.0 * TerrainHidden / Frames:0.0} %), with a tall prop or landmark body on the sight line in {PropsOnLine} ({100.0 * PropsOnLine / Frames:0.0} %, before the shader dissolve); framing (subject height / frame): " + string.Join(", ", System.Linq.Enumerable.Select(_frame, kv => $"{kv.Key} {100 * kv.Value.Sum / kv.Value.N:0}% ({kv.Value.N} fr, {100.0 * kv.Value.Small / kv.Value.N:0}% under 8%)"));
}
