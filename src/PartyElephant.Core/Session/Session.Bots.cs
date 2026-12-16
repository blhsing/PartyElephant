using PartyElephant.Core.Contracts;

namespace PartyElephant.Core;

/// <summary>Bots (PLAN §3 "Bots"): fill to a total, skills, avatars/names that humans always win, demo mode.</summary>
public sealed partial class Session
{
    /// <summary>Original bot names (zh-TW, en); the session language picks the column. Every name fits
    /// NameRules.Budget (checked by a test).</summary>
    public static readonly (string Zh, string En)[] BotNames =
    [
        ("嗶嗶", "Beepo"), ("齒輪", "Cogs"), ("螺絲釘", "Bolt"), ("電電", "Sparky"), ("小方", "Cubix"),
        ("滴答", "Ticktock"), ("鐵罐", "Tin Can"), ("晶片", "Chip"), ("天線", "Antenna"), ("馬達", "Motor Mo"),
        ("像素", "Pixel"), ("位元", "Bitsy"), ("雷達", "Radar"), ("轉轉", "Whirly"), ("燈泡", "Bulby"),
        ("咕嚕機", "Gizmo"), ("彈簧", "Springy"), ("鉚釘", "Rivet"), ("電池", "Batty"), ("開關", "Switch"),
        ("伺服", "Servo"), ("迴路", "Loopy"), ("訊號", "Signal"), ("扳手", "Wrench"), ("磁鐵", "Magnet"),
        ("雷射", "Lazer"), ("編碼", "Cody"), ("核心", "Core"), ("軸承", "Bearing"), ("渦輪", "Turbo"),
        ("霓虹", "Neon"), ("焊點", "Solder"), ("風扇", "Fanfan"), ("光碟", "Disky"), ("按鈕", "Buttons"),
        ("記憶體", "Memo"), ("充電寶", "Powerbot"), ("鏈條", "Chainy"), ("探針", "Probe"), ("活塞", "Piston"),
    ];

    private bool IsHumanHolding(Func<PlayerState, bool> what, int exceptPlayerId) =>
        State.Players.Any(p => p.Id != exceptPlayerId && !p.IsBot && what(p));

    public BotSkill EffectiveSkill(PlayerState p) => p.BotSkillOverride ?? State.Settings.BotSkill;

    /// <summary>A free avatar for a bot: a real one no one uses (deterministic order per session), else "bot:N".</summary>
    private string PickBotAvatar(int forPlayerId)
    {
        var catalog = _opt.AvatarIds();
        var id = catalog.OrderBy(a => StableHash(State.Seed, a)).ThenBy(a => a, StringComparer.Ordinal)
                        .FirstOrDefault(a => !IsAvatarTaken(a, forPlayerId));
        if (id is not null) return id;
        int k = 1;
        while (IsAvatarTaken($"{BotAvatarPrefix}{k}", forPlayerId)) k++;
        return $"{BotAvatarPrefix}{k}";
    }

    /// <summary>A unique original name for a bot (never clashing with anyone's).</summary>
    private string PickBotName(int forPlayerId)
    {
        bool zh = State.Settings.Language != "en";
        foreach (var (z, e) in BotNames.OrderBy(n => StableHash(State.Seed, n.En)))
        {
            var name = zh ? z : e;
            if (!IsNameTaken(name, forPlayerId)) return name;
        }
        int k = 1;
        while (IsNameTaken($"Bot {k}", forPlayerId)) k++;
        return $"Bot {k}";
    }

    /// <summary>
    /// The TV language changed: every bot whose name comes from <see cref="BotNames"/> takes the same name in the new
    /// language (when no one else holds it), so only one language is ever shown. "Bot N" names stay as they are.
    /// </summary>
    private void TranslateBotNames()
    {
        bool zh = State.Settings.Language != "en";
        foreach (var bot in State.Players.Where(b => b.IsBot && b.Name is not null))
        {
            bot.Lang = State.Settings.Language;
            int i = Array.FindIndex(BotNames, n => n.Zh == bot.Name || n.En == bot.Name);
            if (i < 0) continue;
            var name = zh ? BotNames[i].Zh : BotNames[i].En;
            if (name == bot.Name || IsNameTaken(name, bot.Id)) continue;
            bot.Name = name;
            Emit("botRenamed", new { playerId = bot.Id, name = bot.Name, language = true });
        }
    }

    private static uint StableHash(int seed, string s)
    {
        uint h = 2166136261u ^ (uint)seed;
        foreach (var ch in s) { h ^= ch; h *= 16777619u; }
        return h;
    }

    /// <summary>Humans always win: a bot holding the name/avatar a human just took gets another one.</summary>
    private void BotsYieldTo(PlayerState human)
    {
        if (human.IsBot) return;
        foreach (var bot in State.Players.Where(b => b.IsBot && b.Id != human.Id).ToList())
        {
            if (human.AvatarId is not null && bot.AvatarId == human.AvatarId)
            {
                bot.AvatarId = PickBotAvatar(bot.Id);
                Emit("botAvatarChanged", new { playerId = bot.Id, avatarId = bot.AvatarId });
            }
            if (human.Name is not null && bot.Name is not null && NameRules.Same(bot.Name, human.Name))
            {
                bot.Name = PickBotName(bot.Id);
                Emit("botRenamed", new { playerId = bot.Id, name = bot.Name });
            }
        }
    }

    /// <summary>Add one bot now (lobby: joins; in a game: a late joiner). Null when no slot is free.</summary>
    public PlayerState? AddBot() => AddBotCore(null);

    /// <summary><see cref="AddBot"/> with <paramref name="init"/> applied before the bot registers (perpetual filler bots).</summary>
    private PlayerState? AddBotCore(Action<PlayerState>? init)
    {
        if (LowestFreeSlot() < 0) return null;
        var p = new PlayerState
        {
            Id = State.NextPlayerId++, Keys = [$"bot-{Guid.NewGuid():N}"], IsBot = true, Connected = true,
            Lang = State.Settings.Language,
        };
        p.Name = PickBotName(p.Id);
        p.AvatarId = PickBotAvatar(p.Id);
        init?.Invoke(p);
        State.Players.Add(p);
        OnRegistered(p);
        return p;
    }

    public bool RemoveBot(int playerId)
    {
        var p = Player(playerId);
        if (p is null || !p.IsBot) return false;
        if (State.Phase == Phase.Lobby) { State.Players.Remove(p); Emit("playerLeft", new { playerId, removed = true }); return true; }
        return Quit(playerId);
    }

    /// <summary>Host: per-bot skill override (null = follow the global setting).</summary>
    public bool SetBotSkill(int playerId, BotSkill? skill)
    {
        var p = Player(playerId);
        if (p is null || !p.IsBot) return false;
        p.BotSkillOverride = skill;
        Emit("playerUpdated", new { playerId });
        return true;
    }

    private int HumansActive => State.Players.Count(p => p.Registered && !p.IsBot && !p.Left);
    private List<PlayerState> BotsActive => State.Players.Where(p => p.IsBot && !p.Left).OrderBy(p => p.JoinSeq).ToList();

    /// <summary>
    /// Bring the bot count in line with the target. Lobby: bots = target − humans, live. Started game (before the
    /// podium): only adds bots (late joiners) up to the target; lowering takes effect at the next round break.
    /// </summary>
    public void SyncBots()
    {
        if (_syncingBots || IsPerpetual) return; // perpetual: filler bots follow PerpetualOptions.MinPlayers (Session.Perpetual.cs)
        _syncingBots = true;
        try
        {
            var st = State;
            if (st.Settings.TotalPlayers is not { } target) return;
            if (st.Phase == Phase.Lobby)
            {
                var bots = BotsActive;
                int want = Math.Max(0, target - HumansActive);
                for (int i = bots.Count - 1; i >= want; i--) { st.Players.Remove(bots[i]); Emit("playerLeft", new { playerId = bots[i].Id, removed = true, bot = true }); }
                for (int i = bots.Count; i < want; i++) if (AddBot() is null) break;
            }
            else if (st.Phase is Phase.Pick or Phase.Practice or Phase.Countdown or Phase.Playing or Phase.RoundResults)
            {
                int active = st.Players.Count(p => p.Registered && !p.Left);
                for (; active < target; active++) if (AddBot() is null) break;
            }
        }
        finally { _syncingBots = false; }
    }

    private bool _syncingBots;

    /// <summary>At a round break: remove bots (newest first, marked left, points kept) above the target.</summary>
    private void TrimBotsAtRoundBreak()
    {
        // Off mid-game (TrimBotsToZero) means no bots; never set (manual/dev bots) means leave them.
        int target = State.Settings.TotalPlayers ?? (State.TrimBotsToZero ? 0 : int.MaxValue);
        int active = State.Players.Count(p => p.Registered && !p.Left);
        foreach (var bot in BotsActive.AsEnumerable().Reverse())
        {
            if (active <= target) break;
            bot.Left = true;
            bot.Ready = false;
            active--;
            Emit("playerLeft", new { playerId = bot.Id, removed = false, bot = true });
        }
    }

    // ------------------------------------------------------------------ demo mode

    /// <summary>Every player is a bot (the game plays itself).</summary>
    public bool AllBots => HumansActive == 0 && BotsActive.Count > 0;

    /// <summary>Host intervenes in a demo: back to the lobby now.</summary>
    public bool StopDemo()
    {
        if (!State.Demo || State.Phase == Phase.Lobby) return false;
        NewGame();
        return true;
    }

    /// <summary>After a demo podium: loop into a new demo game, or go to the lobby once a phone has joined.</summary>
    private void AfterDemoPodium()
    {
        NewGame();
        if (AllBots) Start();
    }
}
