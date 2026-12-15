using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Game.Commentary;

/// <summary>Where a spoken line plays: one player per host seat, and one for the voice-picker sample.</summary>
public enum SpeechSlot { PlayByPlay, Colour, Sample }

public enum SpeechServerState
{
    /// <summary>No address in the settings.</summary>
    None,
    /// <summary>Address set, not asked yet.</summary>
    Unknown,
    Connected,
    /// <summary>The server did not answer (or a line failed): the hosts stay silent until /health answers again.</summary>
    NotReachable,
}

public enum LineStatus { Pending, Playing, Finished, Cancelled, Failed, Dropped }

/// <summary>One line being fetched and played. Created by <see cref="BroadcastClient.Speak"/>; events come on the main thread.</summary>
public sealed class SpeechLine
{
    public SpeechSlot Slot { get; init; }
    public string Voice { get; init; } = "";
    public string Lang { get; init; } = "zh";
    public Delivery Level { get; init; }
    public string Text { get; init; } = "";
    public bool Sample { get; init; }
    public int? Seed { get; init; }
    /// <summary>The line is dropped instead of played when its first audio would arrive after this (<see cref="Log.Now"/> seconds). Null = never.</summary>
    public double? StartDeadline { get; init; }
    /// <summary>Free for the caller (the controller keeps its LineTracker here).</summary>
    public object? Tag { get; set; }
    /// <summary>True when the audio comes from the clip cache: no network call was made for this line.</summary>
    public bool FromCache { get; internal set; }

    public LineStatus Status { get; internal set; } = LineStatus.Pending;
    /// <summary><see cref="Log.Now"/> when the first audio started.</summary>
    public double StartedAt { get; internal set; } = double.NaN;
    /// <summary>Seconds of audio actually played (set when the line ended).</summary>
    public double AudioSeconds { get; internal set; }
    public string? Error { get; internal set; }
    public bool Active => Status is LineStatus.Pending or LineStatus.Playing;

    /// <summary>First audio is sounding now.</summary>
    public event Action<SpeechLine>? Started;
    /// <summary>The line is over for any reason (check <see cref="Status"/>).</summary>
    public event Action<SpeechLine>? Ended;

    internal readonly ConcurrentQueue<float[]> Queue = new();
    internal readonly CancellationTokenSource Cts = new();
    internal long QueuedSamples;
    internal volatile bool NetDone;
    internal volatile string? NetError;
    /// <summary>The stream so far, kept to write the finished line to the clip cache (null when the line is not cacheable).</summary>
    internal MemoryStream? Capture;
    internal string? CacheKey;
    internal int Rate = 24000;
    internal volatile bool RateKnown;

    internal void RaiseStarted() => Started?.Invoke(this);
    internal void RaiseEnded() => Ended?.Invoke(this);
    public void Cancel() => BroadcastClient.Instance?.CancelLine(this);
}

/// <summary>
/// Talks to the speech service (plan 4.9, docs: tools/broadcast-service): <c>GET /health</c> and <c>POST /speak</c>,
/// which streams raw PCM s16le mono (24000 Hz). Each chunk goes into an AudioStreamGenerator on the Commentary bus as it
/// arrives, so the first sound starts with the first chunk. The network runs on the thread pool and never blocks the
/// game thread; every error is a log line, a <see cref="SpeechServerState.NotReachable"/> state and a silent line, never an
/// exception into the game.
/// </summary>
public partial class BroadcastClient : Node
{
    public static BroadcastClient? Instance { get; private set; }

    public const double HealthTimeout = 2.0;       // seconds
    public const double FirstAudioTimeout = 8.0;   // seconds to the first chunk
    public const double StallTimeout = 6.0;        // seconds without a chunk in the middle of a line
    public const double MaxLineSeconds = 30;
    private const double PreBuffer = 0.06;         // seconds of audio before playback starts (avoids a click on a slow first chunk)
    private const double FadeSeconds = 0.04;

    private static readonly System.Net.Http.HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    private sealed class Slot
    {
        public AudioStreamPlayer Player = null!;
        public SpeechLine? Line;
        public AudioStreamGeneratorPlayback? Playback;
        public int Capacity;
        public long Pushed;
        public float[]? Pending;
        public int PendingPos;
        public double Fade;
    }

    private readonly Dictionary<SpeechSlot, Slot> _slots = new();
    private Uri? _base;
    private string? _key;
    private bool _checking;

    public SpeechServerState State { get; private set; } = SpeechServerState.None;
    public Uri? BaseUri => _base;
    /// <summary>Raised on the main thread when <see cref="State"/> changes.</summary>
    public event Action<SpeechServerState>? StateChanged;

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        foreach (var s in Enum.GetValues<SpeechSlot>())
        {
            var p = new AudioStreamPlayer { Bus = AudioService.CommentaryBus, Name = "Voice_" + s };
            AddChild(p);
            _slots[s] = new Slot { Player = p };
        }
        _key = EnvKey();   // never logged, never stored
    }

    /// <summary>
    /// The key from the environment (<c>PE_BROADCAST_KEY</c>) or, for test runs on the machine that hosts the speech service,
    /// from the file named by <c>--broadcast-key-file=PATH</c> (a <c>PE_KEY=...</c> line, or the key alone). Never logged, never stored.
    /// </summary>
    private static string? EnvKey()
    {
        if (System.Environment.GetEnvironmentVariable("PE_BROADCAST_KEY") is { Length: > 0 } env) return env;
        if (Args.Value("broadcast-key-file") is not { Length: > 0 } path) return null;
        try
        {
            var lines = System.IO.File.ReadAllLines(path);
            var line = lines.FirstOrDefault(l => l.StartsWith("PE_KEY=", StringComparison.Ordinal));
            string? key = line is not null ? line["PE_KEY=".Length..].Trim() : lines.Length == 1 ? lines[0].Trim() : null;
            return string.IsNullOrEmpty(key) ? null : key;
        }
        catch (Exception e) { Log.Warn("broadcast", "--broadcast-key-file: not readable (" + e.GetType().Name + ")"); return null; }
    }

    public override void _ExitTree()
    {
        CancelAll();
        if (Instance == this) Instance = null;
    }

    /// <summary>The GPU slot's key (from the encrypted endpoint settings); null or empty falls back to the PE_BROADCAST_KEY environment variable. Never logged.</summary>
    public void SetKey(string? key) => _key = string.IsNullOrEmpty(key) ? EnvKey() : key;

    /// <summary>Sets the service address (empty = none). A new address starts as <see cref="SpeechServerState.Unknown"/>.</summary>
    public bool Configure(string? url)
    {
        var u = BroadcastUrl.Normalize(url);
        if (u == _base) return false;
        CancelAll();
        _base = u;
        SetState(u is null ? SpeechServerState.None : SpeechServerState.Unknown);
        if (u is not null) Log.Info("broadcast", "server address " + u);
        return true;
    }

    private void SetState(SpeechServerState s)
    {
        if (State == s) return;
        State = s;
        Log.Info("broadcast", "server state " + s);
        StateChanged?.Invoke(s);
    }

    /// <summary>GET /health with a short timeout. Never throws; false = no server (state NotReachable).</summary>
    public async Task<bool> CheckHealthAsync(double timeoutSeconds = HealthTimeout)
    {
        var uri = _base;
        if (uri is null) return false;
        if (_checking) return State == SpeechServerState.Connected;
        _checking = true;
        bool ok = false;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(uri, "health"));
            AddKey(req);
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(true);
            if (resp.IsSuccessStatusCode)
            {
                ok = true;
                try
                {
                    string body = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(true);
                    using var doc = JsonDocument.Parse(body);
                    if (doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        if (doc.RootElement.TryGetProperty("ok", out var o) && o.ValueKind == JsonValueKind.False) ok = false;
                        if (doc.RootElement.TryGetProperty("status", out var st) && st.ValueKind == JsonValueKind.String
                            && st.GetString() is "error" or "down" or "failed") ok = false;
                    }
                }
                catch (Exception) { /* a non-JSON 200 still counts as up */ }
            }
            else Log.Warn("broadcast", $"/health answered HTTP {(int)resp.StatusCode}");
        }
        catch (Exception e) { Log.Info("broadcast", "/health failed: " + e.GetType().Name + " " + e.Message); }
        finally { _checking = false; }
        if (_base == uri) SetState(ok ? SpeechServerState.Connected : SpeechServerState.NotReachable);
        return ok;
    }

    private void AddKey(HttpRequestMessage req)
    {
        if (!string.IsNullOrEmpty(_key)) req.Headers.TryAddWithoutValidation("X-PE-Key", _key);
    }

    /// <summary>
    /// Starts speaking <paramref name="text"/>; whatever the slot was saying is stopped first. The returned line reports
    /// <see cref="SpeechLine.Started"/> and <see cref="SpeechLine.Ended"/> on the main thread. Never throws.
    /// </summary>
    public SpeechLine Speak(SpeechSlot slot, string voice, string lang, Delivery level, string text, bool sample = false, int? seed = null, double? startDeadline = null)
    {
        var line = new SpeechLine { Slot = slot, Voice = voice, Lang = lang, Level = level, Text = text, Sample = sample, Seed = seed, StartDeadline = startDeadline };
        try
        {
            var s = _slots[slot];
            if (s.Line is { Active: true } old) CancelLine(old);
            if (_base is null) { line.Error = "no server address"; Finish(s, line, LineStatus.Failed, queueEnd: true); return line; }
            s.Player.Stop();
            s.Player.VolumeDb = 0;
            s.Fade = 0;
            s.Line = line;
            s.Pending = null; s.PendingPos = 0; s.Pushed = 0; s.Playback = null;
            var uri = new Uri(_base, "speak");
            _ = Task.Run(() => FetchOrCacheAsync(uri, line));
        }
        catch (Exception e)
        {
            line.Error = e.Message;
            Log.Warn("broadcast", "speak failed to start: " + e.Message);
            line.Status = LineStatus.Failed;
            _failedStart.Enqueue(line);
        }
        return line;
    }

    private readonly ConcurrentQueue<SpeechLine> _failedStart = new();

    private async Task FetchAsync(Uri uri, SpeechLine line)
    {
        var chunker = new PcmChunker();
        try
        {
            string json = JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["voice"] = line.Voice,
                ["lang"] = line.Lang,
                ["level"] = BroadcastUrl.ServiceLevel(line.Level),
                ["text"] = line.Text,
                ["seed"] = line.Seed,
                ["sample"] = line.Sample ? true : null,
            }, new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(line.Cts.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(FirstAudioTimeout));
            using var req = new HttpRequestMessage(HttpMethod.Post, uri) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            AddKey(req);
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) { line.NetError = $"HTTP {(int)resp.StatusCode}"; return; }
            if (resp.Headers.TryGetValues("X-Sample-Rate", out var rates) && int.TryParse(System.Linq.Enumerable.FirstOrDefault(rates), out int rate) && rate is >= 8000 and <= 48000)
                line.Rate = rate;
            line.RateKnown = true;
            await using var stream = await resp.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            var buf = new byte[8192];
            while (true)
            {
                int n = await stream.ReadAsync(buf, timeout.Token).ConfigureAwait(false);
                if (n <= 0) break;
                var samples = chunker.Convert(buf.AsSpan(0, n));
                if (samples.Length > 0)
                {
                    Interlocked.Add(ref line.QueuedSamples, samples.Length);
                    line.Queue.Enqueue(samples);
                }
                CaptureChunk(line, buf, n);
                timeout.CancelAfter(TimeSpan.FromSeconds(StallTimeout));
            }
            StoreCapture(line);        // the stream ended by itself: keep it for the next time
        }
        catch (OperationCanceledException)
        {
            if (!line.Cts.IsCancellationRequested) line.NetError = "timeout";
        }
        catch (Exception e)
        {
            line.NetError = e.GetType().Name + ": " + e.Message;
        }
        finally { line.NetDone = true; }
    }

    // ---- main thread ----

    public override void _Process(double delta)
    {
        while (_failedStart.TryDequeue(out var f)) f.RaiseEnded();
        foreach (var s in _slots.Values)
        {
            try { Tick(s, delta); }
            catch (Exception e)
            {
                Log.Warn("broadcast", "playback error: " + e.Message);
                if (s.Line is { } l) { l.Error = e.Message; Finish(s, l, LineStatus.Failed); }
            }
        }
    }

    private void Tick(Slot s, double delta)
    {
        if (s.Fade > 0)
        {
            s.Fade -= delta;
            if (s.Fade <= 0) { s.Player.Stop(); s.Player.VolumeDb = 0; s.Fade = 0; }
            else s.Player.VolumeDb = Mathf.Lerp(-40f, 0f, (float)(s.Fade / FadeSeconds));
        }
        var line = s.Line;
        if (line is null) return;

        if (line.Status == LineStatus.Pending)
        {
            bool haveData = !line.Queue.IsEmpty;
            if (!haveData && line.NetDone)
            {
                MarkReachability(line.NetError is null);
                if (line.NetError is not null) { line.Error = line.NetError; Log.Info("broadcast", $"line failed ({line.NetError})"); }
                Finish(s, line, LineStatus.Failed);
                return;
            }
            if (!haveData) return;
            bool enough = line.RateKnown && Interlocked.Read(ref line.QueuedSamples) >= line.Rate * PreBuffer;
            if (!enough && !line.NetDone) return;
            if (line.StartDeadline is { } dl && Log.Now > dl)
            {
                Log.Info("broadcast", "line too late, dropped: " + line.Text);
                line.Cts.Cancel();
                Finish(s, line, LineStatus.Dropped);
                return;
            }
            var gen = new AudioStreamGenerator { MixRate = line.Rate, BufferLength = 0.6f };
            s.Player.Stream = gen;
            s.Player.VolumeDb = 0;
            s.Player.Play();
            s.Playback = (AudioStreamGeneratorPlayback)s.Player.GetStreamPlayback();
            s.Capacity = s.Playback.GetFramesAvailable();
            s.Pushed = 0;
            line.Status = LineStatus.Playing;
            line.StartedAt = Log.Now;
            if (!line.FromCache) MarkReachability(true);       // a clip from the cache says nothing about the server
            line.RaiseStarted();
        }

        if (line.Status != LineStatus.Playing || s.Playback is null) return;
        // feed the generator with whatever fits
        int free = s.Playback.GetFramesAvailable();
        while (free > 0)
        {
            if (s.Pending is null || s.PendingPos >= s.Pending.Length)
            {
                s.Pending = null; s.PendingPos = 0;
                if (!line.Queue.TryDequeue(out var next)) break;
                Interlocked.Add(ref line.QueuedSamples, -next.Length);
                s.Pending = next;
            }
            int n = Math.Min(free, s.Pending!.Length - s.PendingPos);
            var frames = new Vector2[n];
            for (int i = 0; i < n; i++) { float v = s.Pending[s.PendingPos + i]; frames[i] = new Vector2(v, v); }
            s.Playback.PushBuffer(frames);
            s.PendingPos += n;
            s.Pushed += n;
            free -= n;
        }
        bool drained = s.Pending is null || s.PendingPos >= s.Pending!.Length;
        int remaining = s.Capacity - s.Playback.GetFramesAvailable();
        if (line.NetDone && drained && line.Queue.IsEmpty && remaining <= 1)
        {
            if (line.NetError is not null) { Log.Info("broadcast", $"line cut short ({line.NetError})"); MarkReachability(false); }
            line.AudioSeconds = s.Pushed / (double)line.Rate;
            Finish(s, line, LineStatus.Finished);
        }
        else if (Log.Now - line.StartedAt > MaxLineSeconds)
        {
            Log.Warn("broadcast", "line ran too long, stopped");
            CancelLine(line);
        }
    }

    private void MarkReachability(bool ok)
    {
        if (_base is null) return;
        if (ok) SetState(SpeechServerState.Connected);
        else SetState(SpeechServerState.NotReachable);
    }

    private void Finish(Slot s, SpeechLine line, LineStatus status, bool queueEnd = false)
    {
        if (!line.Active && status != LineStatus.Failed) return;
        line.Status = status;
        line.Cts.Cancel();
        if (s.Line == line) s.Line = null;
        if (status is LineStatus.Finished) { s.Player.Stop(); }
        s.Playback = null;
        if (queueEnd) _failedStart.Enqueue(line); else line.RaiseEnded();
    }

    /// <summary>Stops one line quickly (a 40 ms fade, no click). The line's Ended event fires at once with the audio played so far.</summary>
    public void CancelLine(SpeechLine line)
    {
        if (!line.Active) return;
        var s = _slots[line.Slot];
        bool playing = line.Status == LineStatus.Playing && s.Line == line && s.Playback is not null;
        if (playing)
        {
            int remaining = Math.Max(0, s.Capacity - s.Playback!.GetFramesAvailable());
            line.AudioSeconds = Math.Max(0, (s.Pushed - remaining) / (double)line.Rate);
            s.Fade = FadeSeconds;
        }
        else line.AudioSeconds = 0;
        line.Cts.Cancel();
        line.Status = LineStatus.Cancelled;
        if (s.Line == line) { s.Line = null; s.Playback = null; s.Pending = null; }
        line.RaiseEnded();
    }

    /// <summary>Stops the slot's line (if any).</summary>
    public void Cancel(SpeechSlot slot)
    {
        if (_slots[slot].Line is { } l) CancelLine(l);
    }

    public void CancelAll()
    {
        foreach (var k in _slots.Keys) Cancel(k);
    }

    public bool IsSpeaking(SpeechSlot slot) => _slots[slot].Line is { Active: true };

    /// <summary>True when the server may be asked to speak (an address is set and the last contact did not fail).</summary>
    public bool CanSpeak => _base is not null && State != SpeechServerState.NotReachable;
}
