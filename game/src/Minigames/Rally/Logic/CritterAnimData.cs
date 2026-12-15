using System;
using System.Collections.Generic;
using System.Text.Json;

// Plain (Godot-free) reader of critter_anims.json, the critters' rigs and animation clips (designed with the models, assets-src/rally/
// critter_anims.json; the phone reads the same file, web/play/js/rallycritters.mjs). The unit tests compile this file too.
namespace PartyElephant.Game.Minigames;

/// <summary>
/// One critter's rig: the rest pivot of every rigid part (glTF metres, Y up, the front is +Z), its logical parent, the parts that fly off in a hit
/// (released and caught again at the times of the effects list), the timed effects of the hit reaction, and the clips (idle, walk, warn, hit,
/// recover): per part Euler rotations (radians, composed Rz * Ry * Rx) and for the root a translation and rotation, keyed in seconds, linear in between.
/// </summary>
public sealed class CritterRigData
{
    public sealed class Clip
    {
        public float Length = 1f, Stride;
        public bool Loop;
        /// <summary>Part name (or "root") to its keys: [t, rx, ry, rz] (root: [t, dx, dy, dz, rx, ry, rz]).</summary>
        public readonly Dictionary<string, float[][]> Tracks = new();
    }

    public readonly Dictionary<string, (float X, float Y, float Z)> Parts = new();
    public readonly Dictionary<string, string> Chains = new();
    public readonly List<string> Loose = new();
    public readonly List<(float T, string Action, string? Part)> Effects = new();
    public readonly Dictionary<string, Clip> Clips = new();
    /// <summary>The parts with every parent before its children.</summary>
    public readonly List<string> Order = new();

    public float Release(string part) { foreach (var e in Effects) if (e.Action == "release" && e.Part == part) return e.T; return -1f; }
    public float Catch(string part) { foreach (var e in Effects) if (e.Action == "catch" && e.Part == part) return e.T; return -1f; }

    /// <summary>Reads every rig of the file (critter name to rig).</summary>
    public static Dictionary<string, CritterRigData> Parse(string json)
    {
        var all = new Dictionary<string, CritterRigData>();
        using var doc = JsonDocument.Parse(json);
        foreach (var kind in doc.RootElement.EnumerateObject())
        {
            var r = new CritterRigData();
            var v = kind.Value;
            foreach (var p in v.GetProperty("parts").EnumerateObject())
                r.Parts[p.Name] = (p.Value[0].GetSingle(), p.Value[1].GetSingle(), p.Value[2].GetSingle());
            if (v.TryGetProperty("chains", out var ch)) foreach (var p in ch.EnumerateObject()) if (p.Value.ValueKind == JsonValueKind.String) r.Chains[p.Name] = p.Value.GetString()!;
            if (v.TryGetProperty("loose", out var lo)) foreach (var p in lo.EnumerateArray()) r.Loose.Add(p.GetString()!);
            if (v.TryGetProperty("effects", out var ef))
                foreach (var e in ef.EnumerateArray())
                    r.Effects.Add((e[0].GetSingle(), e[1].GetString()!, e.GetArrayLength() > 2 && e[2].ValueKind == JsonValueKind.String ? e[2].GetString() : null));
            foreach (var c in v.GetProperty("clips").EnumerateObject())
            {
                var clip = new Clip
                {
                    Length = c.Value.GetProperty("length").GetSingle(),
                    Loop = c.Value.TryGetProperty("loop", out var l) && l.ValueKind == JsonValueKind.True,
                    Stride = c.Value.TryGetProperty("stride", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetSingle() : 0f,
                };
                if (c.Value.TryGetProperty("tracks", out var tr))
                    foreach (var t in tr.EnumerateObject())
                    {
                        var keys = new float[t.Value.GetArrayLength()][];
                        int i = 0;
                        foreach (var k in t.Value.EnumerateArray())
                        {
                            var a = new float[k.GetArrayLength()];
                            int j = 0; foreach (var x in k.EnumerateArray()) a[j++] = x.GetSingle();
                            keys[i++] = a;
                        }
                        clip.Tracks[t.Name] = keys;
                    }
                r.Clips[c.Name] = clip;
            }
            var seen = new HashSet<string>();
            void Visit(string p)
            {
                if (!seen.Add(p)) return;
                if (r.Chains.TryGetValue(p, out var parent) && r.Parts.ContainsKey(parent)) Visit(parent);
                r.Order.Add(p);
            }
            foreach (var p in r.Parts.Keys) Visit(p);
            all[kind.Name] = r;
        }
        return all;
    }

    /// <summary>The clip time for <paramref name="t"/> seconds into it (wrapped when it loops, clamped otherwise).</summary>
    public static float ClipTime(Clip c, float t) => c.Loop ? ((t % c.Length) + c.Length) % c.Length : Math.Clamp(t, 0f, c.Length);

    /// <summary>A track's value at clip time t into <paramref name="out_"/> (3 rotations; 6 for the root: translation then rotation). False when the clip has no track for it.</summary>
    public static bool Sample(Clip c, string track, float t, Span<float> out_)
    {
        if (!c.Tracks.TryGetValue(track, out var keys) || keys.Length == 0) return false;
        int n = keys[0].Length - 1;
        if (keys.Length == 1) { for (int j = 0; j < n; j++) out_[j] = keys[0][j + 1]; return true; }
        int i = 1;
        while (i < keys.Length - 1 && keys[i][0] < t) i++;
        var a = keys[i - 1]; var b = keys[i];
        float span = b[0] - a[0];
        float f = span > 1e-6f ? Math.Clamp((t - a[0]) / span, 0f, 1f) : 1f;
        for (int j = 0; j < n; j++) out_[j] = a[j + 1] + (b[j + 1] - a[j + 1]) * f;
        return true;
    }
}
