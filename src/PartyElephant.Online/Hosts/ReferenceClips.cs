using System.Text.Json;

namespace PartyElephant.Online.Hosts;

/// <summary>
/// The hosts' reference clips, shipped with the online app (copied from <c>tools/broadcast-service/refs</c> to
/// <c>{app}\data\refs</c>): one WAV per (voice, language, delivery level) with its transcript in <c>manifest.json</c>. The shared
/// speech route <c>/v1/audio/speech</c> clones the voice from the clip the caller sends, so every request carries one.
/// </summary>
public sealed class ReferenceClips
{
    /// <summary>One reference: the clip as a <c>data:audio/wav;base64</c> URL and its full transcript.</summary>
    public sealed record Ref(string DataUrl, string Text);

    private readonly Dictionary<(string Voice, string Lang, string Level), (string File, string Text)> _index = new();
    private readonly Dictionary<(string, string, string), Ref> _loaded = new();
    private readonly object _lock = new();

    public string Directory { get; }

    public ReferenceClips(string directory)
    {
        Directory = directory;
        string manifest = Path.Combine(directory, "manifest.json");
        if (!File.Exists(manifest)) return;
        using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
        if (!doc.RootElement.TryGetProperty("refs", out var refs) || refs.ValueKind != JsonValueKind.Array) return;
        foreach (var r in refs.EnumerateArray())
        {
            string? S(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            if (S("voice") is not { } voice || S("lang") is not { } lang || S("level") is not { } level || S("file") is not { } file || S("ref_text") is not { Length: > 0 } text) continue;
            if (file.Contains('/') || file.Contains('\\') || file.Contains("..")) continue;
            if (!File.Exists(Path.Combine(directory, file))) continue;
            _index[(voice, lang, level)] = (file, text);
        }
    }

    public int Count => _index.Count;

    /// <summary>True when every language and level of this voice can be cloned.</summary>
    public bool HasVoice(string voiceId) => _index.Keys.Count(k => k.Voice == voiceId) > 0;

    /// <summary>The reference of a voice in a service language ("zh", "en") at a level ("lively" ...), or null when none was shipped.</summary>
    public Ref? Get(string voiceId, string lang, string level)
    {
        var key = (voiceId, lang, level);
        lock (_lock)
        {
            if (_loaded.TryGetValue(key, out var have)) return have;
            if (!_index.TryGetValue(key, out var e)) return null;
            var bytes = File.ReadAllBytes(Path.Combine(Directory, e.File));
            var r = new Ref("data:audio/wav;base64," + Convert.ToBase64String(bytes), e.Text);
            _loaded[key] = r;
            return r;
        }
    }
}
