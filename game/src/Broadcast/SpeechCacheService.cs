using System;
using System.IO;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// The game's speech clip cache (plan 4.9): <c>speech_cache\</c> in the data folder (next to settings.json), capped at
/// <see cref="DefaultMaxMegabytes"/> MB (environment <c>PE_SPEECH_CACHE_MB</c> overrides), least recently used clips go first.
/// <see cref="BroadcastClient"/> checks it before every /speak and writes every completed live stream to it; the
/// <see cref="PrefetchService"/> fills it ahead of time. Keys come from <see cref="ClipKey"/> with the voice description
/// version of the shipped catalogue, so a changed voice never plays an old clip.
/// </summary>
public static class SpeechCacheService
{
    public const int DefaultMaxMegabytes = 512;
    /// <summary>A live stream longer than this is not cached (a runaway line).</summary>
    public const int MaxClipBytes = 24000 * 2 * 40;

    private static readonly object Gate = new();
    private static SpeechClipCache? _cache;
    private static string? _dir;

    public static long Hits, Misses, Stores;

    private static string? _root;

    /// <summary>The data folder is remembered once the server told it, so a dropped display connection never moves the cache.</summary>
    public static string Folder
    {
        get
        {
            if (GameClient.Instance?.Hello?.DataDir is { Length: > 0 } d) _root = d;
            _root ??= Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "PartyElephant");
            return Path.Combine(_root, "speech_cache");
        }
    }

    public static SpeechClipCache Cache
    {
        get
        {
            lock (Gate)
            {
            string dir = Folder;
            if (_cache is not null && _dir == dir) return _cache;
            long mb = long.TryParse(System.Environment.GetEnvironmentVariable("PE_SPEECH_CACHE_MB"), out var m) && m > 0 ? m : DefaultMaxMegabytes;
            _dir = dir;
            _cache = new SpeechClipCache(dir, mb * 1024 * 1024);
            Log.Info("broadcast", $"speech cache {dir}: {_cache.Count} clips, {_cache.TotalBytes / 1048576.0:0.0} of {mb} MB");
            return _cache;
            }
        }
    }

    /// <summary>The cache key of a request, or null when the voice is not in the catalogue.</summary>
    public static string? KeyFor(string voiceId, string lang, Delivery level, string text)
    {
        if (BroadcastData.Voices is not { } cat || cat.Find(voiceId) is not { } v) return null;
        return ClipKey.Compute(voiceId, level, lang, text, ClipKey.VoiceVersion(cat, v, level, lang));
    }

    /// <summary>
    /// Only a repeatable line is cacheable: not the voice picker's sample (a fresh random take each time) and not a line
    /// with an explicit seed (a deliberate different take).
    /// </summary>
    public static string? KeyFor(SpeechLine line) =>
        line.Sample || line.Seed is not null ? null : KeyFor(line.Voice, line.Lang, line.Level, line.Text);
}
