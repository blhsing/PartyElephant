using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game;

/// <summary>
/// Music and sound effects by logical id from <c>res://assets/audio/manifest.json</c> (owned by the audio designer).
/// Two buses, "Music" and "SFX", whose volume and on/off follow the server settings (musicOn, musicVolume, sfxOn,
/// sfxVolume) — changed from the host menu, persisted by the server. <c>--mute</c> mutes Master for the run.
/// Missing ids or files are tolerated (logged once).
/// <code>
/// AudioService.Sfx("ui_click");
/// AudioService.Music("lobby_theme");            // crossfades; same id again = keep playing
/// AudioService.Instance.StopMusic();
/// var loop = AudioService.Instance.PlayLoop("sizzle_loop"); … loop?.Stop(); loop?.QueueFree();
/// var stream = AudioService.Instance.GetSfxStream("bump"); // for AudioStreamPlayer3D in minigames (bus "SFX")
/// </code>
/// </summary>
public partial class AudioService : Node
{
    public static AudioService Instance { get; private set; } = null!;
    public const string MusicBus = "Music", SfxBus = "SFX", CommentaryBus = "Commentary", CrowdBus = "Crowd";
    private const string Root = "res://assets/audio/";

    private sealed record Entry(string[] Files, bool Loop, float LoopOffset, float GainDb);
    private readonly Dictionary<string, Entry> _music = new(), _sfx = new();
    private readonly Dictionary<string, AudioStream?> _streams = new();
    private readonly HashSet<string> _warned = new();
    private readonly List<AudioStreamPlayer> _pool = new();
    private AudioStreamPlayer _musicA = null!, _musicB = null!;
    private string? _musicId;
    private readonly Random _rng = new();

    public string? CurrentMusic => _musicId;

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        EnsureBus(MusicBus);
        EnsureBus(SfxBus);
        EnsureBus(CommentaryBus);
        EnsureBus(CrowdBus);
        AddLimiter(CrowdBus);
        if (Args.Mute) AudioServer.SetBusMute(0, true);
        _musicA = NewPlayer(MusicBus);
        _musicB = NewPlayer(MusicBus);
        LoadManifest();
    }

    private static void EnsureBus(string name)
    {
        if (AudioServer.GetBusIndex(name) >= 0) return;
        AudioServer.AddBus();
        int i = AudioServer.BusCount - 1;
        AudioServer.SetBusName(i, name);
        AudioServer.SetBusSend(i, "Master");
    }

    /// <summary>A hard limiter at -1 dBFS on the bus, so beds plus a few overlapping reactions never get uncomfortable on a TV.</summary>
    private static void AddLimiter(string bus)
    {
        int i = AudioServer.GetBusIndex(bus);
        if (i < 0 || AudioServer.GetBusEffectCount(i) > 0) return;
        AudioServer.AddBusEffect(i, new AudioEffectHardLimiter { CeilingDb = -1f, PreGainDb = 0f, Release = 0.1f });
        Log.Info("audio", $"bus {bus}: hard limiter at -1 dB");
    }

    private AudioStreamPlayer NewPlayer(string bus)
    {
        var p = new AudioStreamPlayer { Bus = bus };
        AddChild(p);
        return p;
    }

    private void LoadManifest()
    {
        const string path = Root + "manifest.json";
        if (!Godot.FileAccess.FileExists(path)) { Log.Warn("audio", "no " + path + "; audio is silent"); return; }
        try
        {
            using var doc = JsonDocument.Parse(Godot.FileAccess.GetFileAsString(path));
            var r = doc.RootElement;
            if (r.TryGetProperty("music", out var m)) foreach (var p in m.EnumerateObject()) _music[p.Name] = Read(p.Value);
            if (r.TryGetProperty("sfx", out var s)) foreach (var p in s.EnumerateObject()) _sfx[p.Name] = Read(p.Value);
            Log.Info("audio", $"manifest: {_music.Count} music, {_sfx.Count} sfx");
        }
        catch (Exception e) { Log.Warn("audio", "manifest: " + e.Message); }
    }

    private static Entry Read(JsonElement e)
    {
        var files = new List<string>();
        if (e.TryGetProperty("file", out var f) && f.ValueKind == JsonValueKind.String) files.Add(f.GetString()!);
        if (e.TryGetProperty("files", out var fs) && fs.ValueKind == JsonValueKind.Array)
            foreach (var x in fs.EnumerateArray()) if (x.ValueKind == JsonValueKind.String) files.Add(x.GetString()!);
        bool loop = e.TryGetProperty("loop", out var l) && l.ValueKind == JsonValueKind.True;
        float off = e.TryGetProperty("loop_offset", out var o) && o.ValueKind == JsonValueKind.Number ? (float)o.GetDouble() : 0;
        float gain = e.TryGetProperty("gain_db", out var g) && g.ValueKind == JsonValueKind.Number ? (float)g.GetDouble() : 0;
        return new Entry(files.ToArray(), loop, off, gain);
    }

    public bool HasSfx(string id) => _sfx.ContainsKey(id);
    public bool HasMusic(string id) => _music.ContainsKey(id);

    private AudioStream? Load(string file, bool loop, float loopOffset)
    {
        string key = file + (loop ? "|loop" : "");
        if (_streams.TryGetValue(key, out var cached)) return cached;
        AudioStream? s = null;
        string res = Root + file;
        if (ResourceLoader.Exists(res))
        {
            s = ResourceLoader.Load<AudioStream>(res);
            if (s is not null && loop)
            {
                s = (AudioStream)s.Duplicate();
                switch (s)
                {
                    case AudioStreamOggVorbis ogg: ogg.Loop = true; ogg.LoopOffset = loopOffset; break;
                    case AudioStreamWav wav: wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward; break;
                    case AudioStreamMP3 mp3: mp3.Loop = true; mp3.LoopOffset = loopOffset; break;
                }
            }
        }
        if (s is null && _warned.Add(res)) Log.Warn("audio", "missing audio file " + res);
        _streams[key] = s;
        return s;
    }

    /// <summary>A stream for an SFX id (random pick when the id has several files); null when missing.</summary>
    public AudioStream? GetSfxStream(string id)
    {
        if (!_sfx.TryGetValue(id, out var e) || e.Files.Length == 0) { WarnId("sfx", id); return null; }
        return Load(e.Files[_rng.Next(e.Files.Length)], e.Loop, e.LoopOffset);
    }

    /// <summary>Default gain of an id from the manifest (dB).</summary>
    public float GainOf(string id) => _sfx.TryGetValue(id, out var e) ? e.GainDb : _music.TryGetValue(id, out var m) ? m.GainDb : 0;

    private void WarnId(string kind, string id)
    {
        if (_warned.Add(kind + ":" + id)) Log.Warn("audio", $"unknown {kind} id '{id}'");
    }

    /// <summary>Plays a one-shot sound on the SFX bus.</summary>
    public void PlaySfx(string id, float volumeDb = 0, float pitch = 1)
    {
        var s = GetSfxStream(id);
        if (s is null) return;
        AudioStreamPlayer? p = null;
        foreach (var x in _pool) if (!x.Playing) { p = x; break; }
        if (p is null)
        {
            if (_pool.Count >= 24) p = _pool[0];
            else { p = NewPlayer(SfxBus); _pool.Add(p); }
        }
        p.Stream = s;
        p.VolumeDb = GainOf(id) + volumeDb;
        p.PitchScale = pitch;
        p.Play();
    }

    /// <summary>Starts a looping SFX (e.g. "sizzle_loop") and returns its player; the caller stops and frees it.</summary>
    public AudioStreamPlayer? PlayLoop(string id, float volumeDb = 0)
    {
        if (!_sfx.TryGetValue(id, out var e) || e.Files.Length == 0) { WarnId("sfx", id); return null; }
        var s = Load(e.Files[0], true, e.LoopOffset);
        if (s is null) return null;
        var p = NewPlayer(SfxBus);
        p.Stream = s;
        p.VolumeDb = e.GainDb + volumeDb;
        p.Play();
        return p;
    }

    /// <summary>Plays music by id (crossfade). The same id again keeps the current track playing.</summary>
    public void PlayMusic(string id, float fadeSeconds = 0.6f)
    {
        if (_musicId == id && (_musicA.Playing || _musicB.Playing)) return;
        if (!_music.TryGetValue(id, out var e) || e.Files.Length == 0) { WarnId("music", id); return; }
        var s = Load(e.Files[0], e.Loop, e.LoopOffset);
        if (s is null) return;
        _musicId = id;
        var from = _musicA.Playing ? _musicA : _musicB.Playing ? _musicB : null;
        var to = ReferenceEquals(from, _musicA) ? _musicB : _musicA;
        to.Stream = s;
        to.VolumeDb = fadeSeconds > 0 && from is not null ? -40 : e.GainDb;
        to.Play();
        if (fadeSeconds > 0 && from is not null)
        {
            var tw = CreateTween().SetParallel();
            tw.TweenProperty(to, "volume_db", e.GainDb, fadeSeconds);
            tw.TweenProperty(from, "volume_db", -40f, fadeSeconds);
            tw.Chain().TweenCallback(Callable.From(from.Stop));
        }
        else from?.Stop();
    }

    public void StopMusic(float fadeSeconds = 0.6f)
    {
        _musicId = null;
        foreach (var p in new[] { _musicA, _musicB })
        {
            if (!p.Playing) continue;
            if (fadeSeconds <= 0) { p.Stop(); continue; }
            var tw = CreateTween();
            tw.TweenProperty(p, "volume_db", -40f, fadeSeconds);
            tw.TweenCallback(Callable.From(p.Stop));
        }
    }

    /// <summary>Applies the audio settings (called by the spine on every SessionView).</summary>
    public void Apply(GameSettings s)
    {
        SetBus(MusicBus, s.MusicOn, s.MusicVolume);
        SetBus(SfxBus, s.SfxOn, s.SfxVolume);
        SetBus(CommentaryBus, s.CommentaryOn, s.CommentaryVolume);
        SetBus(CrowdBus, s.CommentaryOn, s.CrowdVolume);
    }

    private static void SetBus(string name, bool on, double volume)
    {
        int i = AudioServer.GetBusIndex(name);
        if (i < 0) return;
        AudioServer.SetBusMute(i, !on || volume <= 0.001);
        AudioServer.SetBusVolumeDb(i, Mathf.LinearToDb((float)Math.Clamp(volume, 0.001, 1)));
    }

    private bool _suspended;

    /// <summary>The window lost focus: every bus is routed to Silence (the live commentary stops talking while this is true).</summary>
    public bool IsSuspended => _suspended;

    /// <summary>
    /// Window focus lost (Alt-Tab, Win key, minimize): pause the music where it is and silence sound effects;
    /// focus back: resume from the same spot. Independent of the settings' music/SFX switches.
    /// </summary>
    public void SetSuspended(bool suspended)
    {
        if (_suspended == suspended) return;
        _suspended = suspended;
        foreach (var p in new[] { _musicA, _musicB }) if (p is not null) p.StreamPaused = suspended;
        foreach (var p in _pool) p.StreamPaused = suspended;
        // also route both buses into a muted bus, so sounds started while unfocused (e.g. 3D minigame players) stay
        // silent too — without touching the user's own Music/SFX mute and volume settings
        EnsureSilence();
        foreach (var name in new[] { MusicBus, SfxBus, CommentaryBus, CrowdBus })
        {
            int i = AudioServer.GetBusIndex(name);
            if (i >= 0) AudioServer.SetBusSend(i, suspended ? "Silence" : "Master");
        }
        Log.Info("audio", suspended ? "suspended (window unfocused)" : "resumed");
    }

    /// <summary>A muted bus that suspended buses send to, so the user's own bus mute/volume settings stay untouched.</summary>
    private static void EnsureSilence()
    {
        if (AudioServer.GetBusIndex("Silence") >= 0) return;
        AudioServer.AddBus();
        int i = AudioServer.BusCount - 1;
        AudioServer.SetBusName(i, "Silence");
        AudioServer.SetBusMute(i, true);
    }

    // ---- static shortcuts ----
    public static void Sfx(string id, float volumeDb = 0, float pitch = 1) => Instance?.PlaySfx(id, volumeDb, pitch);
    public static void Music(string id, float fadeSeconds = 0.6f) => Instance?.PlayMusic(id, fadeSeconds);
}
