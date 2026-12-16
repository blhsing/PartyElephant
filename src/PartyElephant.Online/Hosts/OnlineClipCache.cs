using PartyElephant.Core.Broadcast;

namespace PartyElephant.Online.Hosts;

/// <summary>A clip on disk: its id (a <see cref="ClipKey"/>), path and length.</summary>
public sealed record ClipRef(string Id, string Path, int Ms);

/// <summary>
/// The online hosts' speech clips on disk (<c>C:\ProgramData\AIServices\PartyElephantOnline\speech</c>): one
/// <c>{clipId}.ogg</c> (Opus in Ogg) per rendered line, named by its <see cref="ClipKey"/> so the same voice, level, language
/// and text always map to the same file. Name-free lines are rendered once and kept; named lines land here too and are the
/// first to go when the cache is over its size (least recently used first). Thread-safe.
/// </summary>
public sealed class OnlineClipCache
{
    public const string Extension = ".ogg";
    private readonly object _lock = new();
    private readonly Dictionary<string, Entry> _index = new(StringComparer.Ordinal);
    private long _total, _clock;

    private sealed class Entry { public long Size; public int Ms; public long Used; }

    public string Directory { get; }
    public long MaxBytes { get; }

    public OnlineClipCache(string directory, long maxBytes = 2L << 30)
    {
        Directory = directory;
        MaxBytes = Math.Max(1 << 20, maxBytes);
        System.IO.Directory.CreateDirectory(directory);
        Load();
    }

    public int Count { get { lock (_lock) return _index.Count; } }
    public long TotalBytes { get { lock (_lock) return _total; } }

    private void Load()
    {
        foreach (var f in new DirectoryInfo(Directory).EnumerateFiles("*" + Extension))
        {
            string id = System.IO.Path.GetFileNameWithoutExtension(f.Name);
            if (!ClipKey.IsValid(id)) continue;
            int? ms;
            try { ms = OggOpus.DurationMs(File.ReadAllBytes(f.FullName)); }
            catch (IOException) { continue; }
            if (ms is not { } m) { TryDelete(f.FullName); continue; }      // a broken file is rendered again when needed
            _index[id] = new Entry { Size = f.Length, Ms = m, Used = f.LastWriteTimeUtc.Ticks / TimeSpan.TicksPerSecond };
            _total += f.Length;
        }
        foreach (var tmp in new DirectoryInfo(Directory).EnumerateFiles("*.tmp")) TryDelete(tmp.FullName);
        _clock = _index.Count == 0 ? 0 : _index.Values.Max(e => e.Used) + 1;
    }

    public string PathOf(string id) => System.IO.Path.Combine(Directory, id + Extension);

    public bool Contains(string id) { lock (_lock) return _index.ContainsKey(id); }

    /// <summary>The cached clip of <paramref name="id"/> (marks it as used), or null.</summary>
    public ClipRef? TryGet(string id)
    {
        if (!ClipKey.IsValid(id)) return null;
        lock (_lock)
        {
            if (!_index.TryGetValue(id, out var e)) return null;
            e.Used = ++_clock;
            return new ClipRef(id, PathOf(id), e.Ms);
        }
    }

    /// <summary>Stores an encoded clip (atomically: written to a temp file, then moved) and trims the cache to its size.</summary>
    public ClipRef Put(string id, byte[] ogg, int ms)
    {
        if (!ClipKey.IsValid(id)) throw new ArgumentException("not a clip id", nameof(id));
        string path = PathOf(id);
        string tmp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        File.WriteAllBytes(tmp, ogg);
        File.Move(tmp, path, overwrite: true);
        List<string> evict = [];
        lock (_lock)
        {
            if (_index.TryGetValue(id, out var old)) _total -= old.Size;
            _index[id] = new Entry { Size = ogg.Length, Ms = ms, Used = ++_clock };
            _total += ogg.Length;
            if (_total > MaxBytes)
                foreach (var (k, e) in _index.Where(kv => kv.Key != id).OrderBy(kv => kv.Value.Used).ToList())
                {
                    if (_total <= MaxBytes * 9 / 10) break;
                    _index.Remove(k);
                    _total -= e.Size;
                    evict.Add(k);
                }
        }
        foreach (var k in evict) TryDelete(PathOf(k));
        return new ClipRef(id, path, ms);
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
