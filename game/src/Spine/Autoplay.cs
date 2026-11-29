using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game;

/// <summary>
/// <c>--autoplay</c> (dev only; start with <c>--dev --bots N</c>): drives a whole game through the real host commands,
/// as a host would. Lobby: sets rounds (<c>--rounds N</c>, default 4) and minigames (<c>--autoplay-games=a,b</c>,
/// default all), white elephant on, start. Practice: force start after 4 s. Round 1: pause (kicks the last bot while
/// paused, from round 2 on when there are ≥ 3 players), resume; host menu open/close during round 1 results; results and podium are
/// skipped with <c>next</c>. White elephant: makes each bot's choice with the dev host command <c>devWe</c> and
/// sends the gift photo from a scripted camera phone on the dev transport. Finished: quits after 6 s (unless
/// <c>--autoplay-stay</c>). <c>--shot-dir=DIR</c> saves a PNG on every phase (and mid-minigame).
/// </summary>
public partial class Autoplay : Node
{
    private string _phaseKey = "";
    private double _since;
    private readonly HashSet<string> _done = new();
    private bool _busy;
    private int _shotIndex;
    private readonly string? _shotDir = Args.Value("shot-dir");
    private readonly Random _rng = new(12345);
    private DevPhone? _camera;
    private string _weKey = "";
    private double _weSince;
    private double _pausedAt = -1;
    private readonly List<(double at, string name)> _shots = new();

    public override void _EnterTree() => ProcessMode = ProcessModeEnum.Always;

    public override void _ExitTree() => _camera?.Dispose();

    private bool Once(string key) => _done.Add(key);

    private void Do(string what, Func<Task<HostReply>> call)
    {
        _busy = true;
        Log.Info("autoplay", what);
        call().ContinueWith(t =>
        {
            var r = t.Result;
            if (!r.Ok) Log.Warn("autoplay", $"{what}: refused ({r.Error})");
            _busy = false;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void Shot(string name, double delay = 0)
    {
        if (_shotDir is null) return;
        _shots.Add((Log.Now + delay, name));
    }

    public override void _Process(double delta)
    {
        for (int i = _shots.Count - 1; i >= 0; i--)
        {
            if (Log.Now < _shots[i].at) continue;
            var name = _shots[i].name;
            _shots.RemoveAt(i);
            Screenshot.Instance.SaveTo(Path.Combine(_shotDir!, $"{++_shotIndex:00}_{name}.png"));
        }

        var c = GameClient.Instance;
        var s = c?.Session;
        if (c is null || s is null || !c.IsConnected) return;
        if (c.Hello is { Dev: false } && Once("nodev")) Log.Warn("autoplay", "the server is not in --dev mode: bots and devWe are unavailable");

        string key = $"{s.Phase}|{s.Round}";
        if (key != _phaseKey)
        {
            _phaseKey = key;
            _since = Log.Now;
            Log.Info("autoplay", $"phase {s.Phase} round {s.Round}/{s.Rounds}");
            // bots ready up after ~1-2 s, so practice is short with bots only: shoot it early
            Shot($"{s.Phase}_{s.Round}", s.Phase switch { Phase.Lobby => 3, Phase.Practice => 0.6, Phase.Countdown => 0.5, _ => 2 });
            if (s.Phase == Phase.Playing) Shot($"{s.Phase}_{s.Round}_mid", 11);
        }
        if (_busy) return;
        double t = Log.Now - _since;

        switch (s.Phase)
        {
            case Phase.Lobby: Lobby(s, t); break;
            case Phase.Practice:
                if (s.Paused) break;
                if (t > 4 && Once($"force{s.Round}")) Do("force start", c.ForceStart);
                break;
            case Phase.Playing: Playing(s, t); break;
            case Phase.RoundResults: Results(s, t); break;
            case Phase.Podium:
                if (t > 5 && Once("podium")) Do("next (leave podium)", c.Next);
                break;
            case Phase.WhiteElephant: WhiteElephant(s); break;
            case Phase.Finished:
                _camera?.Dispose();
                _camera = null;
                if (t > 6 && !Args.Has("autoplay-stay") && Once("quit")) { Log.Info("autoplay", "game finished; quitting"); App.Instance.Quit(); }
                break;
        }
    }

    private void Lobby(SessionView s, double t)
    {
        var c = GameClient.Instance;
        if (t > 1.5 && Once("settings"))
        {
            int rounds = Args.Int("rounds") ?? 4;
            var games = (Args.Value("autoplay-games") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Do($"settings: rounds={rounds} games={(games.Length > 0 ? string.Join(',', games) : "all")}", () => c.ChangeSettings(x => x with
            {
                Rounds = rounds,
                Minigames = games.Length > 0 ? games : x.Minigames.Length == 4 ? x.Minigames : [.. Core.Contracts.MinigameRegistry.Builtin],
                WhiteElephant = true,
                TimeLimitMinutes = null,
            }));
            return;
        }
        if (t > 5 && s.Players.Any(p => !p.Left && !p.Hidden) && Once("start")) Do("start", c.StartGame);
    }

    private void Playing(SessionView s, double t)
    {
        var c = GameClient.Instance;
        if (s.Round != 1 && s.Round != 2) return;
        if (t > 5 && !s.Paused && Once($"pause{s.Round}")) { _pausedAt = Log.Now; Do("pause", c.Pause); return; }
        if (_pausedAt > 0 && s.Paused)
        {
            double p = Log.Now - _pausedAt;
            // round 2: kick the last bot while paused (keeps ≥ 2 players)
            if (s.Round == 2 && p > 1.2 && s.Players.Count(x => !x.Left) > 2 && Once("kick"))
            {
                var victim = s.Players.Last(x => !x.Left && x.IsBot);
                Do($"kick {victim.Name}", () => c.Kick(victim.Id));
                return;
            }
            if (p > 1.0 && Once($"pauseShot{s.Round}")) Shot($"Paused_{s.Round}");
            if (p > 2.5 && Once($"resume{s.Round}")) { _pausedAt = -1; Do("resume", c.Resume); }
        }
    }

    private void Results(SessionView s, double t)
    {
        var c = GameClient.Instance;
        var router = ScreenRouter.Instance;
        if (s.Round == 1)
        {
            if (t > 1.5 && Once("menuOpen")) { Log.Info("autoplay", "host menu open"); router.SetHostMenu(true); Shot("HostMenu", 1.2); return; }
            if (t > 3.5 && Once("menuClose")) { Log.Info("autoplay", "host menu close"); router.SetHostMenu(false); return; }
            if (t > 6 && !s.Paused && Once("next1")) Do("next (skip results)", c.Next);
            return;
        }
        if (t > 4 && !s.Paused && Once($"next{s.Round}")) Do("next (skip results)", c.Next);
    }

    private void WhiteElephant(SessionView s)
    {
        var c = GameClient.Instance;
        var we = s.WhiteElephant;
        if (we is null || s.Paused) return;
        if (_camera is null && Once("camera")) { _ = ConnectCamera(); return; }
        string key = $"{we.CurrentPlayerId}|{we.Turn}|{we.Gifts.Count}|{we.Log.Count}";
        if (key != _weKey) { _weKey = key; _weSince = Log.Now; return; }
        double t = Log.Now - _weSince;
        if (we.CurrentPlayerId is not { } cur) return;
        var me = s.Players.FirstOrDefault(p => p.Id == cur);

        if (we.Turn == WeTurnState.Choosing && t > 1.4 && Once("choose:" + key))
        {
            if (me is { IsBot: false })
            {
                Log.Info("autoplay", $"{me.Name} is a phone player; waiting for their phone (cancel after 20 s)");
                _done.Remove("choose:" + key);
                if (t > 20 && Once("cancel:" + key)) Do("cancel turn", c.WeCancelTurn);
                return;
            }
            bool steal = we.Stealable.Count > 0 && (!we.CanUnwrap || _rng.NextDouble() < 0.45);
            if (steal)
            {
                string gift = we.Stealable[_rng.Next(we.Stealable.Count)];
                Do($"{me?.Name} steals {gift}", () => c.Request("devWe", new { playerId = cur, act = "steal", giftId = gift }));
                Shot("WE_steal", 0.8);
            }
            else if (we.CanUnwrap) Do($"{me?.Name} unwraps", () => c.Request("devWe", new { playerId = cur, act = "unwrap" }));
            else Do("nothing to do: cancel turn", c.WeCancelTurn);
            return;
        }
        if (we.Turn == WeTurnState.AwaitingPhoto && t > 1.0 && Once("photo:" + key))
        {
            if (_camera is not { Open: true }) { Log.Warn("autoplay", "no camera phone; cancelling the unwrap"); Do("cancel unwrap", c.WeCancelTurn); return; }
            int number = we.Gifts.Count + 1;
            var jpeg = GiftPicture(number);
            Log.Info("autoplay", $"camera phone sends the photo of gift #{number} ({jpeg.Length} bytes)");
            _ = _camera.SendPhotoAsync(jpeg);
            Shot("WE_photo", 1.5);
        }
    }

    private async Task ConnectCamera()
    {
        int port = 47801;
        if (GameClient.Instance.Hello?.DevUrl is { } u && Uri.TryCreate(u, UriKind.Absolute, out var uri)) port = uri.Port;
        var phone = new DevPhone($"ws://127.0.0.1:{port}/ws", "autoplay-camera-" + Guid.NewGuid().ToString("N")[..8]);
        bool ok = await phone.ConnectAsync(new
        {
            t = "hello", playerKey = phone.Key, lang = I18n.Language, client = "browser", ua = "PartyElephant autoplay camera",
        });
        Log.Info("autoplay", ok ? $"camera phone connected ({phone.Url})" : "camera phone could not connect");
        if (ok) _camera = phone; else phone.Dispose();
    }

    /// <summary>A recognisable fake gift photo: coloured box with ribbon, colour by gift number.</summary>
    private static byte[] GiftPicture(int n)
    {
        const int w = 800, h = 600;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgb8);
        var bg = Color.FromHsv((n * 0.13f) % 1f, 0.25f, 0.95f);
        var box = Color.FromHsv((n * 0.13f + 0.5f) % 1f, 0.7f, 0.85f);
        var ribbon = Color.FromHsv((n * 0.13f + 0.15f) % 1f, 0.8f, 0.6f);
        img.Fill(bg);
        img.FillRect(new Rect2I(200, 170, 400, 330), box);
        img.FillRect(new Rect2I(380, 170, 40, 330), ribbon);
        img.FillRect(new Rect2I(200, 310, 400, 40), ribbon);
        for (int i = 0; i < n && i < 12; i++) img.FillRect(new Rect2I(40 + i * 60, 40, 40, 40), ribbon); // n dots = gift number
        return img.SaveJpgToBuffer(0.85f);
    }
}
