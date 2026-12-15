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
/// as a host would. Lobby: up to three scripted human players join through the dev phone transport
/// (<c>--autoplay-humans=N</c>, default 3; bots fill the rest of the <c>--bots</c> total), sets rounds
/// (<c>--rounds N</c>, default 4) and minigames (<c>--autoplay-games=a,b</c>, default all), white elephant on, start.
/// Kart pick (before Rally / Pop practice): the humans pick a colour and a talent and ready up, force start after 5 s
/// (<c>--pick-hold=S</c> adds S s). Practice: the humans ready up, force start after 4 s. Round 1: pause (kicks the last bot while paused, from round 2
/// on when there are ≥ 3 players), resume; host menu open/close during round 1 results; results and podium are
/// skipped with <c>next</c> (<c>--autoplay-results-hold=S</c> keeps the results from round 2 on up for S s). White elephant (humans only, bots never take part): each scripted human makes its
/// choice and sends the gift photo from its own phone, and one of them jumps in during a jump-in countdown.
/// Finished: quits after 6 s (unless <c>--autoplay-stay</c>). <c>--shot-dir=DIR</c> saves a PNG on every phase
/// (and mid-minigame).
/// <c>--autoplay-demo</c>: no humans; presses Start (a demo: every player a bot) and then only watches while the
/// demo advances by itself (opens the host menu once to show "Stop the demo"); quits once the second demo game
/// is playing (<c>--autoplay-stay</c> keeps it running).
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
    private string _weKey = "";
    private double _weSince;
    private double _pausedAt = -1;
    private readonly List<(double at, string name)> _shots = new();
    private readonly List<string> _demoGames = new();

    public override void _EnterTree() => ProcessMode = ProcessModeEnum.Always;

    public override void _ExitTree()
    {
        foreach (var h in _humans) h.Phone.Dispose();
        _humans.Clear();
    }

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
        PumpHumans();
        if (s.Demo && !_demoGames.Contains(s.GameId)) { _demoGames.Add(s.GameId); Log.Info("autoplay", $"demo game #{_demoGames.Count} ({s.GameId})"); }

        string key = $"{s.GameId}|{s.Phase}|{s.Round}";
        if (key != _phaseKey)
        {
            _phaseKey = key;
            _since = Log.Now;
            Log.Info("autoplay", $"phase {s.Phase} round {s.Round}/{s.Rounds}{(s.Demo ? " (demo)" : "")}");
            // bots ready up after ~1-2 s, so practice is short with bots only: shoot it early
            string prefix = s.Demo ? $"demo{Math.Max(1, _demoGames.Count)}_" : "";
            Shot($"{prefix}{s.Phase}_{s.Round}", s.Phase switch { Phase.Lobby => 3, Phase.Pick => 2.6 + (Args.Seconds("pick-hold") ?? 0) * 0.5, Phase.Practice => 0.6, Phase.Countdown => 0.5, _ => 2 });
            if (s.Phase == Phase.Playing) Shot($"{prefix}{s.Phase}_{s.Round}_mid", 11);
        }
        if (_busy) return;
        double t = Log.Now - _since;

        if (s.Demo || Args.Has("autoplay-demo"))
        {
            Demo(s, t);
            return;
        }

        switch (s.Phase)
        {
            case Phase.Lobby: Lobby(s, t); break;
            case Phase.Pick: Pick(s, t); break;
            case Phase.Practice:
                if (s.Paused) break;
                // --practice-hold=S keeps practice going S seconds longer (to look at the practice screen)
                double hold = Args.Seconds("practice-hold") ?? 0;
                if (t > 1.5 + hold && Once($"ready{s.Round}"))
                    foreach (var h in _humans) Say(h, "ready", new { t = "ready", ready = true });
                if (t > 4 + hold && Once($"force{s.Round}")) Do("force start", c.ForceStart);
                break;
            case Phase.Playing: Playing(s, t); break;
            case Phase.RoundResults: Results(s, t); break;
            case Phase.Podium:
                if (t > (Args.Int("podium-dwell") ?? 8) && Once("podium")) Do("next (leave podium)", c.Next);
                break;
            case Phase.WhiteElephant: WhiteElephant(s); break;
            case Phase.Finished:
                if (t > 6 && !Args.Has("autoplay-stay") && Once("quit")) { Log.Info("autoplay", "game finished; quitting"); App.Instance.Quit(); }
                break;
        }
    }

    /// <summary><c>--autoplay-demo</c>: start once, then only watch (the demo advances and loops by itself).</summary>
    private void Demo(SessionView s, double t)
    {
        var c = GameClient.Instance;

        if (s.Phase == Phase.Lobby && !s.Demo)
        {
            if (t > 1.5 && Once("settings"))
            {
                int rounds = Args.Int("rounds") ?? 2;
                // --autoplay-games=a,b limits the demo's minigames too (e.g. a Pop-only demo for the frame-rate checks)
                var games = (Args.Value("autoplay-games") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                Do($"settings: rounds={rounds} games={(games.Length > 0 ? string.Join(',', games) : "as set")}", () => c.ChangeSettings(x => x with
                {
                    Rounds = rounds, TimeLimitMinutes = null, Minigames = games.Length > 0 ? games : x.Minigames,
                }));
                return;
            }
            if (t > 5 && s.Players.Any(p => !p.Left) && Once("start")) Do("start (demo: no phones, bots only)", c.StartGame);
            return;
        }
        if (!s.Demo) return;
        // once, during the first results: the host menu with its "Stop the demo" button
        if (s.Phase == Phase.RoundResults && _demoGames.Count == 1 && t > 1.0 && Once("demoMenu"))
        {
            ScreenRouter.Instance.SetHostMenu(true);
            Shot("demo_HostMenu", 1.2);
            return;
        }
        if (_done.Contains("demoMenu") && t > 3.0 && Once("demoMenuClose")) { ScreenRouter.Instance.SetHostMenu(false); return; }
        if (_demoGames.Count >= 2 && s.Phase == Phase.Playing && t > 12 && !Args.Has("autoplay-stay") && Once("quit"))
        {
            Log.Info("autoplay", "demo looped into a second game; quitting");
            App.Instance.Quit();
        }
    }

    private void Lobby(SessionView s, double t)
    {
        var c = GameClient.Instance;
        if (t > 0.5 && HumansWanted > 0 && Once("humans")) { _ = ConnectHumans(); return; }
        if (t > 1.5 && Once("settings"))
        {
            int rounds = Args.Int("rounds") ?? 4;
            var games = (Args.Value("autoplay-games") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Do($"settings: rounds={rounds} games={(games.Length > 0 ? string.Join(',', games) : "all")}", () => c.ChangeSettings(x => x with
            {
                Rounds = rounds,
                Minigames = games.Length > 0 ? games : [.. Core.Contracts.MinigameRegistry.All],
                WhiteElephant = true,
                TimeLimitMinutes = null,
                RallyTrack = Args.Value("rally-track") ?? x.RallyTrack,
            }));
            return;
        }
        // wait (up to 20 s) for the scripted humans to be registered
        int humans = s.Players.Count(p => !p.IsBot && !p.Left && !p.Hidden);
        if (t > 5 && (humans >= HumansWanted || t > 20) && s.Players.Any(p => !p.Left && !p.Hidden) && Once("start")) Do($"start ({humans} humans)", c.StartGame);
    }

    /// <summary>
    /// Kart pick (phase pick, before a kart game's practice): each scripted human picks a free colour and a talent from its phone, the first
    /// half tap Ready at once, the rest a little later (<c>--pick-hold=S</c> holds them S seconds longer, for screenshots); a force start
    /// follows in case anything still waits, so the run never blocks here.
    /// </summary>
    private void Pick(SessionView s, double t)
    {
        if (s.Paused) return;
        var c = GameClient.Instance;
        double hold = Args.Seconds("pick-hold") ?? 0;
        var mine = _humans.Where(h => h.Phone.Open && h.Id is not null).ToList();
        if (t > 0.6 && Once($"pick{s.GameId}{s.Round}"))
        {
            var used = new HashSet<int>(s.Players.Where(p => p.Playing && !p.Left && p.Paint is not null).Select(p => p.Paint!.Value));
            for (int i = 0; i < mine.Count; i++)
            {
                var me = s.Players.FirstOrDefault(p => p.Id == mine[i].Id);
                if (me is not null && me.Paint is { } own) used.Remove(own);
                int paint = (7 + i * 13 + s.Round * 5) % Core.Minigames.KartPaints.Count;
                while (used.Contains(paint)) paint = (paint + 1) % Core.Minigames.KartPaints.Count;
                used.Add(paint);
                string talent = Core.Minigames.KartTalents.Ids[(i * 2 + s.Round) % Core.Minigames.KartTalents.Ids.Length];
                string car = Core.Minigames.RallyCars.All[(i * 5 + 3 + s.Round) % Core.Minigames.RallyCars.All.Count].Id;      // each scripted human its own car
                Say(mine[i], $"picks colour {paint}, {talent} and the {car}", new { t = "pick", paint, talent, car });
            }
            return;
        }
        if (t > 1.2 && Once($"pickReadyA{s.Round}"))
            foreach (var h in mine.Take((mine.Count + 1) / 2)) Say(h, "ready (pick)", new { t = "pick", ready = true });
        if (t > 3.0 + hold && Once($"pickReadyB{s.Round}"))
            foreach (var h in mine.Skip((mine.Count + 1) / 2)) Say(h, "ready (pick)", new { t = "pick", ready = true });
        if (t > 5.0 + hold && Once($"pickForce{s.Round}")) Do("force start (pick)", c.ForceStart);
    }

    private void Playing(SessionView s, double t)
    {
        var c = GameClient.Instance;
        if (Args.Value("autoplay-settings-pause") is { Length: > 0 } sp) { SettingsPause(s, t, sp); return; }
        if (s.Round != 1 && s.Round != 2) return;
        if (t > 5 && !s.Paused && Once($"pause{s.Round}")) { _pausedAt = Log.Now; Do("pause", c.Pause); return; }
        if (_pausedAt > 0 && s.Paused)
        {
            double p = Log.Now - _pausedAt;
            // round 2: kick the last bot while paused (keeps ≥ 2 players)
            if (s.Round == 2 && p > 1.2 && s.Players.Count(x => !x.Left) > 2 && s.Players.Any(x => !x.Left && x.IsBot) && Once("kick"))
            {
                var victim = s.Players.Last(x => !x.Left && x.IsBot);
                Do($"kick {victim.Name}", () => c.Kick(victim.Id));
                return;
            }
            if (p > 1.0 && Once($"pauseShot{s.Round}")) Shot($"Paused_{s.Round}");
            if (p > 2.5 && Once($"resume{s.Round}")) { _pausedAt = -1; Do("resume", c.Resume); }
        }
    }

    /// <summary>
    /// <c>--autoplay-settings-pause=S[,HOLD]</c> (replaces the host pause of round 1): S seconds into round 1, the first
    /// scripted human opens its phone's settings sheet (`settings {open: true}`, which pauses the game for everyone),
    /// and closes it HOLD seconds later (default 6), so the TV shows the waiting overlay and then the 3-2-1.
    /// </summary>
    private void SettingsPause(SessionView s, double t, string arg)
    {
        if (s.Round != 1) return;
        var parts = arg.Split(',');
        double at = double.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var a) ? a : 6;
        double hold = parts.Length > 1 && double.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out var hv) ? hv : 6;
        var h = _humans.FirstOrDefault(x => x.Phone.Open && x.Id is not null);
        if (h is null) { if (t > at && !_done.Contains("settingsOpen") && Once("settingsNoHuman")) Log.Warn("autoplay", "settings pause: no scripted human (use --autoplay-humans=1 or more)"); return; }
        if (t > at && Once("settingsOpen"))
        {
            _settingsAt = Log.Now;
            Say(h, "opens the settings sheet (pauses the game)", new { t = "settings", open = true });
            Shot("SettingsPause", 2.0);
            if (hold > 16.5) Shot("SettingsPause_skippable", 16.5);
            return;
        }
        if (_settingsAt > 0 && Log.Now - _settingsAt > hold && Once("settingsClose"))
        {
            Say(h, "closes the settings sheet", new { t = "settings", open = false });
            Shot("SettingsResume", 1.5);
        }
    }
    private double _settingsAt = -1;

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
        // --autoplay-results-hold=S (screenshots): leave the results (from round 2 on) on screen for S seconds before pressing next
        double hold = Args.Seconds("autoplay-results-hold") ?? 4;
        if (t > hold && !s.Paused && Once($"next{s.Round}")) Do("next (skip results)", c.Next);
    }

    private void WhiteElephant(SessionView s)
    {
        var c = GameClient.Instance;
        var we = s.WhiteElephant;
        if (we is null || s.Paused) return;
        string key = $"{we.CurrentPlayerId}|{we.Turn}|{we.Gifts.Count}|{we.Log.Count}|{we.NextInLineId}";
        if (key != _weKey) { _weKey = key; _weSince = Log.Now; return; }
        double t = Log.Now - _weSince;

        // jump-in: once per game, a scripted human who ranks higher taps "I'll go next!" (after the first gift is out)
        if (we.Turn == WeTurnState.JumpWindow && !_jumped && we.Gifts.Count >= 1 && t > 1.2 && we.JumpSecondsLeft is > 0.5)
        {
            var jumper = we.JumpEligible.Select(id => HumanOf(id)).FirstOrDefault(h => h is not null);
            if (jumper is not null)
            {
                _jumped = true;
                Say(jumper, $"jumps in over player {we.NextInLineId}", new { t = "we", act = "jump" });
                Shot("WE_jump", 0.6);
                return;
            }
        }
        if (we.CurrentPlayerId is not { } cur) return;
        var me = s.Players.FirstOrDefault(p => p.Id == cur);
        var human = HumanOf(cur);

        if (we.Turn == WeTurnState.Choosing && t > 1.4 && Once("choose:" + key))
        {
            if (human is null && me is { IsBot: false })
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
                if (human is not null) Say(human, $"steals {gift}", new { t = "we", act = "steal", giftId = gift });
                else Do($"{me?.Name} steals {gift}", () => c.Request("devWe", new { playerId = cur, act = "steal", giftId = gift }));
                Shot("WE_steal", 0.8);
            }
            else if (we.CanUnwrap)
            {
                if (human is not null) Say(human, "unwraps", new { t = "we", act = "unwrap" });
                else Do($"{me?.Name} unwraps", () => c.Request("devWe", new { playerId = cur, act = "unwrap" }));
            }
            else Do("nothing to do: cancel turn", c.WeCancelTurn);
            return;
        }
        if (we.Turn == WeTurnState.AwaitingPhoto && t > 1.0 && Once("photo:" + key))
        {
            var camera = human ?? _humans.FirstOrDefault(h => h.Phone.Open);
            if (camera is not { Phone.Open: true })
            {
                Log.Warn("autoplay", "no scripted phone; a stub photo through devWe");
                Do("stub photo", () => c.Request("devWe", new { playerId = cur, act = "photo" }));
                return;
            }
            int number = we.Gifts.Count + 1;
            var jpeg = GiftPicture(number);
            Log.Info("autoplay", $"{camera.Name}'s phone sends the photo of gift #{number} ({jpeg.Length} bytes)");
            _ = camera.Phone.SendPhotoAsync(jpeg);
            Shot("WE_photo", 1.5);
        }
    }

    // ---------------------------------------------------------------- scripted human players (dev phones)

    /// <summary>A scripted human on the dev phone transport: registers with a name and avatar, readies up in
    /// practice and makes its white elephant choices and photos through the real phone protocol.</summary>
    private sealed class Human
    {
        public DevPhone Phone = null!;
        public string Name = "";
        public int? Id;
    }

    private readonly List<Human> _humans = new();
    private bool _jumped;
    // One language at a time (the session language of this run), so screenshots never mix the two.
    private static readonly string[] HumanNamesEn = ["Ada", "Ben", "Coco", "Dora", "Eli", "Fay", "Gus", "Hana"];
    private static readonly string[] HumanNamesZh = ["小艾", "阿斌", "可可", "朵拉", "阿理", "小菲", "阿古", "花花"];
    private static string[] HumanNames => I18n.IsZh ? HumanNamesZh : HumanNamesEn;

    /// <summary>How many scripted humans join: <c>--autoplay-humans=N</c> (0..8, default 3); none in a demo run.</summary>
    private static int HumansWanted => Args.Has("autoplay-demo") ? 0 : Math.Clamp(Args.Int("autoplay-humans") ?? 3, 0, 8);

    private Human? HumanOf(int? playerId) => playerId is null ? null : _humans.FirstOrDefault(h => h.Id == playerId);

    private async Task ConnectHumans()
    {
        int port = 47801;
        if (GameClient.Instance.Hello?.DevUrl is { } u && Uri.TryCreate(u, UriKind.Absolute, out var uri)) port = uri.Port;
        string[] ids = ["f-cute-03", "m-cool-05", "f-evil-08", "f-cool-02", "m-cute-07", "f-cute-10", "m-evil-04", "f-cool-09"];
        for (int i = 0; i < HumansWanted; i++)
        {
            var phone = new DevPhone($"ws://127.0.0.1:{port}/ws", $"autoplay-human{i}-" + Guid.NewGuid().ToString("N")[..8]);
            string avatar = ids[i];
            bool ok = await phone.ConnectAsync(new
            {
                t = "hello", playerKey = phone.Key, name = HumanNames[i], avatarId = avatar, lang = I18n.Language, client = "browser",
                ua = "PartyElephant autoplay human",
            });
            Log.Info("autoplay", ok ? $"scripted human '{HumanNames[i]}' ({avatar}) connected" : $"scripted human {i} could not connect");
            if (ok) _humans.Add(new Human { Phone = phone, Name = HumanNames[i] }); else phone.Dispose();
        }
    }

    /// <summary>Reads each scripted phone's inbox (on the main thread): learns its player id from <c>welcome</c>.</summary>
    private void PumpHumans()
    {
        foreach (var h in _humans)
            while (h.Phone.Inbox.TryDequeue(out var m))
            {
                if (m.ValueKind != System.Text.Json.JsonValueKind.Object || !m.TryGetProperty("t", out var t)) continue;
                if (t.GetString() == "welcome" && m.TryGetProperty("playerId", out var pid) && pid.TryGetInt32(out int id) && h.Id != id)
                {
                    h.Id = id;
                    Log.Info("autoplay", $"scripted human '{h.Name}' is player {id}");
                }
            }
    }

    private void Say(Human h, string what, object message)
    {
        Log.Info("autoplay", $"{h.Name}: {what}");
        _ = h.Phone.SendAsync(message);
    }

    /// <summary>A recognisable fake gift photo: coloured box with ribbon, colour by gift number.
    /// <c>--autoplay-photos=DIR</c>: send the JPEG files of that folder instead (sorted by name, gift n gets file n,
    /// wrapping around), e.g. real-looking photos for the auto-crop.</summary>
    private static byte[] GiftPicture(int n)
    {
        if (Args.Value("autoplay-photos") is { Length: > 0 } dir && Directory.Exists(dir))
        {
            var files = Directory.GetFiles(dir, "*.jpg").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
            if (files.Length > 0) return File.ReadAllBytes(files[(n - 1) % files.Length]);
        }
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
