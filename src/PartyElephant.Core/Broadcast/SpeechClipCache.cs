using System.Buffers.Binary;

namespace PartyElephant.Core.Broadcast;

/// <summary>A cached clip: raw PCM s16le mono at <see cref="Rate"/> Hz.</summary>
public sealed record CachedClip(int Rate, byte[] Pcm)
{
    public double Seconds => Rate > 0 ? Pcm.Length / 2.0 / Rate : 0;
}

/// <summary>
/// Disk cache of rendered speech clips (plan 4.9 and 4.12): one file per clip, named by its <see cref="ClipKey"/>, holding
/// a 20-byte header (magic, sample rate, sample count, FNV-1a checksum of the payload) and the PCM.
/// <list type="bullet">
/// <item><b>Size cap with LRU eviction</b>: after every <see cref="Put"/> the least recently used files go until the total
/// is within <see cref="MaxBytes"/>. Use order survives restarts through the files' modification times (touched on a hit).</item>
/// <item><b>Atomic writes</b>: written to a temporary file in the same folder, then moved over the final name, so a crash or a
/// second writer never leaves half a clip under a real name.</item>
/// <item><b>Corruption tolerance</b>: a file with a bad header, a wrong length or a failed checksum is deleted and counts as
/// a miss; stray temporary files are removed on start; no method throws for a file problem (a full disk or a locked file is
/// a failed Put or a miss).</item>
/// </list>
/// Thread safe. Nothing here knows about Godot.
/// </summary>
public sealed class SpeechClipCache
{
    private const int HeaderSize = 20;
    private static readonly byte[] Magic = "PEC1"u8.ToArray();
    public const string Extension = ".pcm";

    private readonly object _lock = new();
    private readonly Dictionary<string, Entry> _index = new();
    private long _total, _tick;

    private sealed class Entry { public long Size; public long Used; }

    public string Directory { get; }
    public long MaxBytes { get; }

    public SpeechClipCache(string directory, long maxBytes)
    {
        Directory = directory;
        MaxBytes = Math.Max(HeaderSize + 2, maxBytes);
        Scan();
    }

    public long TotalBytes { get { lock (_lock) return _total; } }
    public int Count { get { lock (_lock) return _index.Count; } }

    /// <summary>Raised after a clip is stored or the cache is cleared (any thread).</summary>
    public event Action? Changed;

    private string PathOf(string key) => System.IO.Path.Combine(Directory, key + Extension);

    private void Scan()
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            var files = new DirectoryInfo(Directory).GetFiles().OrderBy(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal).ToList();
            lock (_lock)
            {
                foreach (var f in files)
                {
                    string name = System.IO.Path.GetFileNameWithoutExtension(f.Name);
                    if (f.Extension != Extension || !ClipKey.IsValid(name) || !HeaderOk(f))
                    {
                        if (f.Name.Contains(".tmp", StringComparison.Ordinal) || f.Extension == Extension) TryDelete(f.FullName);   // stray temp files and bad clips; other files are not ours
                        continue;
                    }
                    _index[name] = new Entry { Size = f.Length, Used = ++_tick };
                    _total += f.Length;
                }
                EvictLocked();
            }
        }
        catch (Exception) { /* an unreadable folder is an empty cache */ }
    }

    private static bool HeaderOk(FileInfo f)
    {
        try
        {
            if (f.Length < HeaderSize + 2) return false;
            Span<byte> h = stackalloc byte[HeaderSize];
            using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Read(h) != HeaderSize) return false;
            return ParseHeader(h, out _, out int samples) && f.Length == HeaderSize + (long)samples * 2;
        }
        catch (Exception) { return false; }
    }

    private static bool ParseHeader(ReadOnlySpan<byte> h, out int rate, out int samples)
    {
        rate = 0; samples = 0;
        if (!h[..4].SequenceEqual(Magic)) return false;
        rate = BinaryPrimitives.ReadInt32LittleEndian(h[4..]);
        samples = BinaryPrimitives.ReadInt32LittleEndian(h[8..]);
        return rate is >= 8000 and <= 48000 && samples > 0;
    }

    private static ulong Checksum(ReadOnlySpan<byte> data)
    {
        ulong h = 14695981039346656037UL;
        foreach (byte b in data) { h ^= b; h *= 1099511628211UL; }
        return h;
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (Exception) { /* locked: the next scan or eviction tries again */ }
    }

    /// <summary>True when a clip of this key is stored (header checked at start-up; the checksum is only checked by <see cref="TryGet"/>).</summary>
    public bool Contains(string key)
    {
        lock (_lock) return ClipKey.IsValid(key) && _index.ContainsKey(key);
    }

    /// <summary>Loads a clip and marks it used. A bad file is deleted and reported as a miss.</summary>
    public bool TryGet(string key, out CachedClip clip)
    {
        clip = null!;
        if (!Contains(key)) return false;
        string path = PathOf(key);
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length < HeaderSize + 2 || !ParseHeader(bytes, out int rate, out int samples) || bytes.Length != HeaderSize + (long)samples * 2
                || BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(12)) != Checksum(bytes.AsSpan(HeaderSize)))
            {
                Remove(key);
                return false;
            }
            lock (_lock) { if (_index.TryGetValue(key, out var e)) e.Used = ++_tick; }
            try { File.SetLastWriteTimeUtc(path, DateTime.UtcNow); } catch (Exception) { /* LRU order across restarts is best effort */ }
            clip = new CachedClip(rate, bytes[HeaderSize..]);
            return true;
        }
        catch (Exception)
        {
            Remove(key);
            return false;
        }
    }

    /// <summary>
    /// Stores a clip (an odd trailing byte is dropped). False for an invalid key, empty audio, a clip bigger than the whole
    /// cache, or a disk error.
    /// </summary>
    public bool Put(string key, ReadOnlySpan<byte> pcm, int rate)
    {
        if (!ClipKey.IsValid(key) || rate is < 8000 or > 48000) return false;
        pcm = pcm[..(pcm.Length & ~1)];
        long size = HeaderSize + pcm.Length;
        if (pcm.Length == 0 || size > MaxBytes) return false;
        string path = PathOf(key), tmp = path + ".tmp" + Environment.CurrentManagedThreadId + "-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            var header = new byte[HeaderSize];
            Magic.CopyTo(header, 0);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), rate);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), pcm.Length / 2);
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(12), Checksum(pcm));
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(header);
                fs.Write(pcm);
            }
            lock (_lock)
            {
                File.Move(tmp, path, overwrite: true);
                if (_index.TryGetValue(key, out var old)) _total -= old.Size;
                _index[key] = new Entry { Size = size, Used = ++_tick };
                _total += size;
                EvictLocked(keep: key);
            }
        }
        catch (Exception)
        {
            TryDelete(tmp);
            return false;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>Convenience for a whole stream's PCM bytes.</summary>
    public bool Put(string key, byte[] pcm, int rate) => Put(key, pcm.AsSpan(), rate);

    public void Remove(string key)
    {
        if (!ClipKey.IsValid(key)) return;
        lock (_lock)
        {
            if (_index.Remove(key, out var e)) _total -= e.Size;
            TryDelete(PathOf(key));
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            foreach (var k in _index.Keys.ToList()) TryDelete(PathOf(k));
            _index.Clear();
            _total = 0;
        }
        Changed?.Invoke();
    }

    private void EvictLocked(string? keep = null)
    {
        if (_total <= MaxBytes) return;
        foreach (var (k, e) in _index.OrderBy(p => p.Value.Used).ToList())
        {
            if (_total <= MaxBytes) break;
            if (k == keep) continue;
            _index.Remove(k);
            _total -= e.Size;
            TryDelete(PathOf(k));
        }
    }
}
