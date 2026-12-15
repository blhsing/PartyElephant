using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// The crowd of the live broadcast (plan 4.10): three looping beds cross-faded by the director's excitement level and
/// one-shot reactions (cheer, roar, gasp, ooh, laugh, groan, playful boo, applause, chant) started from the event feed,
/// the moments and the writer's laugh tag. It needs no speech server. Everything is played on the "Crowd" bus, which has
/// a hard limiter; the bus volume is <c>crowdVolume</c> and <c>commentaryOn = false</c> mutes it (see
/// <see cref="AudioService.Apply"/>).
/// <list type="bullet">
/// <item><b>Off means off</b>: while <see cref="CrowdGate.Enabled"/> is false nothing is loaded and no player exists, so the
/// switch costs no memory and no work; switching on again loads the files on a worker thread.</item>
/// <item><b>Ducking</b>: the peak of the Commentary bus (the hosts' speech) lowers the crowd, which swells a little in the gaps (<see cref="CrowdDucker"/>).</item>
/// <item><b>Cost</b>: a frame touches three bed players and a few counters, whatever the number of players in the game.</item>
/// </list>
/// All decisions live in the plain classes of <c>Logic/CrowdLogic.cs</c> (unit tested); this node loads files and drives players.
/// </summary>
public partial class CrowdMixer : Node
{
    public static CrowdMixer? Instance { get; private set; }

    private const string Root = "res://assets/audio/";
    private const int ShotVoices = 6;

    private CrowdBank? _bank;
    private bool _bankTried;
    private CrowdBrain? _brain;
    private readonly BedBlender _blend = new();
    private readonly CrowdDucker _duck = new();
    private readonly Dictionary<string, AudioStream> _streams = new();
    private readonly HashSet<string> _requested = new();
    private readonly AudioStreamPlayer?[] _beds = new AudioStreamPlayer?[3];
    private readonly List<AudioStreamPlayer> _shots = new();
    private readonly Random _rng = new();
    private bool _loaded, _bedOn, _paused, _wasSpeaking;
    private int _commentaryBus = -1;
    private double _nextBedLog;
    private bool _offLogged;
    // test hooks (docs/ARCHITECTURE.md section 5): --crowd-event-at=S[,S...] fires a cycle of feed events,
    // --crowd-voice-at=S plays a spoken sample on the Commentary bus (the ducking then reacts to its real level)
    private readonly List<double> _testEventAt = new(Args.SecondsList("crowd-event-at")), _testVoiceAt = new(Args.SecondsList("crowd-voice-at"));
    private int _testEventNo;
    private static readonly (string Kind, float Sig)[] TestEvents = [("overtake", 0.6f), ("crash", 0.7f), ("fell", 0.85f), ("steal", 0.6f), ("done", 0.9f), ("hit", 0.5f), ("steal", 0.6f), ("winner", 1f)];
    private AudioStreamPlayer? _testVoice;
    private float _testSpeechDb = -80;

    public bool Loaded => _loaded;
    public bool BedPlaying => _bedOn;
    public int PlayersInTree => GetChildCount();

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    // ------------------------------------------------------------------ input from the controller

    /// <summary>Called every frame by the broadcast controller. <paramref name="active"/>: crowd switched on and the window focused; <paramref name="bedWanted"/>: a round phase.</summary>
    public void Drive(bool enabled, bool suspended, bool paused, bool bedWanted, double excitement, double delta)
    {
        TestHooks(enabled);
        if (!enabled)
        {
            if (_loaded) Unload("switched off");
            else if (!_offLogged) { _offLogged = true; Log.Info("crowd", "off: nothing loaded, nothing playing"); }
            return;
        }
        _offLogged = false;
        if (!_loaded) Load();
        if (!_loaded) return;
        if (_commentaryBus < 0) _commentaryBus = AudioServer.GetBusIndex(AudioService.CommentaryBus);

        bool hold = suspended || paused;
        if (hold != _paused) { _paused = hold; SetPaused(hold); }

        // the speech level: the Commentary bus peak (test hook: an injected level)
        float speechDb = _commentaryBus >= 0 ? Math.Max(AudioServer.GetBusPeakVolumeLeftDb(_commentaryBus, 0), AudioServer.GetBusPeakVolumeRightDb(_commentaryBus, 0)) : -80;
        speechDb = Math.Max(speechDb, _testSpeechDb);
        _duck.Update(delta, speechDb);
        if (_duck.Speaking != _wasSpeaking)
        {
            _wasSpeaking = _duck.Speaking;
            Log.Info("crowd", _wasSpeaking ? $"ducking under speech (commentary {speechDb:0} dB, crowd {_duck.GainDb:0.0} dB)" : "speech over: crowd comes back, swells in the gap");
        }

        if (_paused) return;
        bool wantBed = bedWanted && _bank is { Beds.Count: > 0 };
        if (wantBed != _bedOn) { _bedOn = wantBed; if (wantBed) StartBeds(); else StopBeds(); }
        if (_bedOn)
        {
            _blend.Update(delta, excitement);
            ApplyBedLevels();
            double now = Log.Now;
            if (now >= _nextBedLog) { _nextBedLog = now + 5; LogBed(excitement); }
        }
        if (_brain is not null) foreach (var p in _brain.Tick(Log.Now)) if (bedWanted) PlayShot(p);       // no reactions outside a crowd phase (the ranking between minigames is quiet)
    }

    public void Event(BroadcastEvent e) { if (_loaded) _brain?.Event(e.Kind, e.Significance, Log.Now); }
    public void Moment(MomentKind kind) { if (_loaded) _brain?.Moment(kind, Log.Now); }
    public void Countdown() { if (_loaded) _brain?.Countdown(Log.Now); }
    public void JokeTag() { if (_loaded) _brain?.JokeTag(Log.Now); }

    /// <summary>Forget what is queued (a new round).</summary>
    public void NewRound()
    {
        _brain?.Clear();
        _blend.Reset();
    }

    private void TestHooks(bool enabled)
    {
        double now = Log.Now;
        if (_testVoiceAt.Count > 0 && now >= _testVoiceAt[0])
        {
            _testVoiceAt.RemoveAt(0);
            var s = AudioService.Instance?.GetSfxStream("vo_final_round");
            if (s is not null)
            {
                _testVoice ??= new AudioStreamPlayer { Bus = AudioService.CommentaryBus };
                if (_testVoice.GetParent() is null) AddChild(_testVoice);
                _testVoice.Stream = s; _testVoice.Play();
                Log.Info("test", "--crowd-voice-at: a spoken sample on the Commentary bus");
            }
        }
        if (_testEventAt.Count > 0 && now >= _testEventAt[0])
        {
            _testEventAt.RemoveAt(0);
            var (kind, sig) = TestEvents[_testEventNo++ % TestEvents.Length];
            Log.Info("test", $"--crowd-event-at: feed event {kind} ({sig:0.0}), crowd enabled {enabled}");
            Event(new BroadcastEvent("test", kind, 0, 0, null, null, sig));
        }
    }

    /// <summary>Test hook: pretends the hosts speak at this level (dB) until set to -80 again.</summary>
    public void TestSpeech(float db) => _testSpeechDb = db;

    // ------------------------------------------------------------------ loading

    private void Load()
    {
        if (!_bankTried)
        {
            _bankTried = true;
            const string path = Root + "crowd/crowd.json";
            if (Godot.FileAccess.FileExists(path))
            {
                try { _bank = CrowdBank.Parse(Godot.FileAccess.GetFileAsString(path)); }
                catch (Exception e) { Log.Warn("crowd", "crowd.json: " + e.Message); }
            }
            else Log.Warn("crowd", "no " + path + "; the crowd is silent");
        }
        if (_bank is null) { return; }
        foreach (var f in _bank.AllFiles()) Request(f);
        _brain = new CrowdBrain(new Random(_rng.Next()), k => _bank.Takes(k), (k, i) => LengthOf(k, i));
        _blend.Reset(); _duck.Reset();
        for (int i = 0; i < _beds.Length; i++)
            if (_beds[i] is null) { _beds[i] = NewPlayer(); }
        _loaded = true;
        Log.Info("crowd", $"on: {_bank.Beds.Count} beds, {_bank.OneShots.Values.Sum(l => l.Count)} one-shot takes requested (threaded load)");
    }

    private void Request(string file)
    {
        if (!_requested.Add(file)) return;
        string res = Root + file;
        if (ResourceLoader.Exists(res)) ResourceLoader.LoadThreadedRequest(res);
        else Log.Warn("crowd", "missing audio file " + res);
    }

    private AudioStream? Stream(string file)
    {
        if (_streams.TryGetValue(file, out var s)) return s;
        string res = Root + file;
        if (!ResourceLoader.Exists(res) || !_requested.Contains(file)) return null;
        if (ResourceLoader.LoadThreadedGetStatus(res) != ResourceLoader.ThreadLoadStatus.Loaded) return null;     // not ready yet: try again next time
        if (ResourceLoader.LoadThreadedGet(res) is not AudioStream raw) return null;
        _streams[file] = raw;
        return raw;
    }

    private double LengthOf(CrowdKind k, int take)
    {
        if (_bank is null || !_bank.OneShots.TryGetValue(k, out var l) || take < 0 || take >= l.Count) return 2;
        return _streams.TryGetValue(l[take].File, out var s) ? s.GetLength() : 2;
    }

    private void Unload(string why)
    {
        StopBeds();
        foreach (var p in _shots) { p.Stop(); p.QueueFree(); }
        _shots.Clear();
        for (int i = 0; i < _beds.Length; i++) { _beds[i]?.QueueFree(); _beds[i] = null; }
        _streams.Clear(); _requested.Clear();
        _brain = null; _loaded = false; _bedOn = false; _paused = false; _wasSpeaking = false;
        _blend.Reset(); _duck.Reset();
        Log.Info("crowd", $"off ({why}): players freed, nothing loaded, nothing playing");
    }

    private AudioStreamPlayer NewPlayer()
    {
        var p = new AudioStreamPlayer { Bus = AudioService.CrowdBus };
        AddChild(p);
        return p;
    }

    // ------------------------------------------------------------------ beds

    private void StartBeds()
    {
        if (_bank is null) return;
        foreach (var kv in _bank.Beds)
        {
            var p = _beds[(int)kv.Key];
            if (p is null) continue;
            var s = Stream(kv.Value.File);
            if (s is null) { _bedOn = false; return; }        // still loading: try again next frame
            p.Stream = LoopOf(s);
            p.VolumeDb = -80;
            p.Play();
        }
        Log.Info("crowd", "bed on (murmur, lively, roaring started together, cross-faded by excitement)");
    }

    private void StopBeds()
    {
        foreach (var p in _beds) if (p is { Playing: true }) p.Stop();
        if (_bedOn) Log.Info("crowd", "bed off");
        _bedOn = false;
    }

    private static AudioStream LoopOf(AudioStream s)
    {
        if (s is AudioStreamWav w)
        {
            var d = (AudioStreamWav)w.Duplicate();
            int bytes = d.Format switch { AudioStreamWav.FormatEnum.Format8Bits => 1, AudioStreamWav.FormatEnum.Format16Bits => 2, _ => 2 };
            if (d.Format is AudioStreamWav.FormatEnum.Format8Bits or AudioStreamWav.FormatEnum.Format16Bits)
            {
                d.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                d.LoopBegin = 0;
                d.LoopEnd = d.Data.Length / (bytes * (d.Stereo ? 2 : 1));
            }
            else d.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            return d;
        }
        return s;
    }

    private void ApplyBedLevels()
    {
        if (_bank is null) return;
        foreach (var kv in _bank.Beds)
        {
            var p = _beds[(int)kv.Key];
            if (p is null) continue;
            p.VolumeDb = BedBlender.Db(_blend.Level(kv.Key)) + kv.Value.GainDb + _duck.GainDb;
        }
    }

    private void LogBed(double excitement) =>
        Log.Info("crowd", $"bed excitement {excitement:0.00}: murmur {_blend.Level(CrowdBed.Murmur):0.00} lively {_blend.Level(CrowdBed.Lively):0.00} roaring {_blend.Level(CrowdBed.Roaring):0.00}, duck {_duck.GainDb:0.0} dB");

    private void SetPaused(bool paused)
    {
        foreach (var p in _beds) if (p is not null) p.StreamPaused = paused;
        foreach (var p in _shots) p.StreamPaused = paused;
    }

    // ------------------------------------------------------------------ one-shots

    private void PlayShot(CrowdPlay play)
    {
        if (_bank is null || !_bank.OneShots.TryGetValue(play.Kind, out var takes) || play.Take < 0 || play.Take >= takes.Count) return;
        var file = takes[play.Take];
        var s = Stream(file.File);
        if (s is null) return;       // not loaded yet: this reaction is skipped, the next one will have it
        AudioStreamPlayer? p = null;
        foreach (var x in _shots) if (!x.Playing) { p = x; break; }
        if (p is null)
        {
            if (_shots.Count >= ShotVoices) return;
            p = NewPlayer(); _shots.Add(p);
        }
        p.Stream = s;
        p.PitchScale = 1f + (float)(_rng.NextDouble() - 0.5) * 0.06f;
        p.VolumeDb = file.GainDb + Mathf.LinearToDb(Math.Clamp(play.Level, 0.05f, 1.5f)) + _duck.OneShotGainDb;
        p.StreamPaused = _paused;
        p.Play();
        Log.Info("crowd", $"one-shot {play.Kind} take {play.Take + 1}/{takes.Count} {System.IO.Path.GetFileName(file.File)} ({play.Why}, level {play.Level:0.00}, {p.VolumeDb:0.0} dB)");
    }

}
