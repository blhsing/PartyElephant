using PartyElephant.Core.Contracts;

namespace PartyElephant.Core;

/// <summary>Result of a phone's hello: the player (null when rejected outright) and any soft rejections.</summary>
public sealed record JoinResult(PlayerState? Player, IReadOnlyList<RejectReason> Rejects, bool Returned = false);

public sealed partial class Session
{
    public const string BotAvatarPrefix = "bot:";
    public const int MaxAvatarIdLength = 64;

    /// <summary>Players holding a slot (registered, including those who left: they keep their seat).</summary>
    private int ActiveCount => State.Players.Count(p => p.Registered);

    private int LowestFreeSlot()
    {
        var used = State.Players.Where(p => p.Slot >= 0).Select(p => p.Slot).ToHashSet();
        for (int s = 0; s < _opt.MaxPlayers; s++) if (!used.Contains(s)) return s;
        return -1;
    }

    /// <summary>Avatar ids held by anyone in this game.</summary>
    public IReadOnlyList<string> TakenAvatars =>
        State.Players.Where(p => p.AvatarId is not null).Select(p => p.AvatarId!).ToList();

    public bool IsNameTaken(string name, int exceptPlayerId = 0)
    {
        var key = NameRules.Key(name);
        return State.Players.Any(p => p.Id != exceptPlayerId && p.Name is not null && NameRules.Key(p.Name) == key);
    }

    public bool IsAvatarTaken(string avatarId, int exceptPlayerId = 0) =>
        State.Players.Any(p => p.Id != exceptPlayerId && p.AvatarId == avatarId);

    /// <summary>Name and avatar may change in the lobby, while waiting as a late joiner, or before first registering.</summary>
    public bool CanEditIdentity(PlayerState p) =>
        !p.Registered || State.Phase == Phase.Lobby || (p.Late && !p.Left);

    /// <summary>
    /// A phone said hello (every (re)connect). Known key → the same player reconnects (a player who quit comes
    /// back, waiting for the next minigame). Unknown key → a new player; name/avatar are applied when free.
    /// </summary>
    public JoinResult Hello(string playerKey, string? name = null, string? avatarId = null, string? lang = null)
    {
        if (string.IsNullOrWhiteSpace(playerKey)) return new(null, [RejectReason.Invalid]);
        if (State.BannedKeys.Contains(playerKey)) return new(null, [RejectReason.Kicked]);

        var rejects = new List<RejectReason>();
        var p = FindByKey(playerKey);
        bool returned = false;
        if (p is null)
        {
            if (ActiveCount >= _opt.MaxPlayers) return new(null, [RejectReason.Full]);
            p = new PlayerState { Id = State.NextPlayerId++, Keys = [playerKey], JoinedAt = _opt.Clock() };
            State.Players.Add(p);
        }
        else if (p.Left && !p.Kicked && p.Registered)
        {
            if (State.Phase == Phase.Finished) { /* game over: reconnect as a viewer, stays left */ }
            else { Rejoin(p); returned = true; }
        }

        if (lang is "en" or "zh-TW") p.Lang = lang;
        if (!p.Registered)
        {
            if (name is not null && p.Name is null)
            {
                var r = TrySetName(p, name);
                if (r is not null) rejects.Add(r.Value);
            }
            if (avatarId is not null && p.AvatarId is null)
            {
                var r = TrySetAvatar(p, avatarId);
                if (r is not null) rejects.Add(r.Value);
            }
        }
        p.Connected = true;
        p.Hidden = false;
        p.PauseWaived = false;
        // A late player who was away when the exchange started joins it now.
        if (State.Phase == Phase.WhiteElephant && p.Registered && p.Late && !p.Left) AddToWhiteElephant(p);
        Touch();
        return new(p, rejects, returned);
    }

    public RejectReason? SetName(int playerId, string name)
    {
        var p = Player(playerId);
        if (p is null) return RejectReason.Invalid;
        if (!CanEditIdentity(p)) return RejectReason.Locked;
        return TrySetName(p, name);
    }

    public RejectReason? SetAvatar(int playerId, string avatarId)
    {
        var p = Player(playerId);
        if (p is null) return RejectReason.Invalid;
        if (!CanEditIdentity(p)) return RejectReason.Locked;
        return TrySetAvatar(p, avatarId);
    }

    private RejectReason? TrySetName(PlayerState p, string name)
    {
        var clean = NameRules.Clean(name);
        if (clean.Length == 0) return RejectReason.Invalid;
        if (IsNameTaken(clean, p.Id)) return RejectReason.NameTaken;
        if (!p.Registered && p.AvatarId is not null && p.Slot < 0 && LowestFreeSlot() < 0) return RejectReason.Full;
        bool wasRegistered = p.Registered;
        if (p.Name == clean) return null;
        p.Name = clean;
        AfterIdentityChange(p, wasRegistered);
        return null;
    }

    private RejectReason? TrySetAvatar(PlayerState p, string avatarId)
    {
        if (string.IsNullOrWhiteSpace(avatarId) || avatarId.Length > MaxAvatarIdLength) return RejectReason.Invalid;
        if (!p.IsBot && avatarId.StartsWith(BotAvatarPrefix, StringComparison.Ordinal)) return RejectReason.Invalid;
        if (IsAvatarTaken(avatarId, p.Id)) return RejectReason.AvatarTaken;
        if (!p.Registered && p.Name is not null && p.Slot < 0 && LowestFreeSlot() < 0) return RejectReason.Full;
        bool wasRegistered = p.Registered;
        if (p.AvatarId == avatarId) return null;
        p.AvatarId = avatarId; // picking another frees the old one
        AfterIdentityChange(p, wasRegistered);
        return null;
    }

    private void AfterIdentityChange(PlayerState p, bool wasRegistered)
    {
        if (!wasRegistered && p.Registered) OnRegistered(p);
        else Emit("playerUpdated", new { playerId = p.Id });
    }

    private void OnRegistered(PlayerState p)
    {
        p.JoinSeq = State.NextJoinSeq++;
        if (p.Slot < 0) p.Slot = LowestFreeSlot();
        p.JoinedAt = _opt.Clock();
        if (State.Phase != Phase.Lobby) p.Late = true;
        if (State.Phase == Phase.WhiteElephant) AddToWhiteElephant(p);
        Emit("playerJoined", new { playerId = p.Id, late = p.Late });
    }

    /// <summary>"That's me": a phone with a fresh identity takes over a disconnected player (portal → browser switch).</summary>
    public PlayerState? Claim(int requesterId, int targetPlayerId)
    {
        var req = Player(requesterId);
        var target = Player(targetPlayerId);
        if (req is null || target is null || req == target) return null;
        if (req.Registered || !target.Registered || target.Connected || target.Kicked) return null;
        State.Players.Remove(req);
        foreach (var k in req.Keys) if (!target.Keys.Contains(k)) target.Keys.Add(k);
        if (target.Left && State.Phase != Phase.Finished) Rejoin(target);
        target.Connected = true; target.Hidden = false; target.PauseWaived = false;
        Emit("playerClaimed", new { playerId = target.Id });
        return target;
    }

    public void SetConnected(int playerId, bool connected)
    {
        var p = Player(playerId);
        if (p is null || p.IsBot || p.Connected == connected) return;
        p.Connected = connected;
        p.PauseWaived = false;
        if (!connected) p.Hidden = false;
        if (!connected && !p.Registered) { State.Players.Remove(p); _inputs.Remove(p.Id); }
        else _inputs.Remove(p.Id);
        Emit(connected ? "playerConnected" : "playerDisconnected", new { playerId });
    }

    public void SetVisible(int playerId, bool visible)
    {
        var p = Player(playerId);
        if (p is null || p.Hidden == !visible) return;
        p.Hidden = !visible;
        p.PauseWaived = false;
        Touch();
    }

    public void SetLang(int playerId, string lang)
    {
        var p = Player(playerId);
        if (p is null || lang is not ("en" or "zh-TW") || p.Lang == lang) return;
        p.Lang = lang;
        Touch();
    }

    public void SetVibration(int playerId, bool on)
    {
        var p = Player(playerId);
        if (p is null || p.Vibration == on) return;
        p.Vibration = on;
        Touch();
    }

    public bool SetReady(int playerId, bool ready)
    {
        var p = Player(playerId);
        if (p is null || State.Phase != Phase.Practice || !State.Participants.Contains(playerId) || p.Left) return false;
        if (p.Ready == ready) return true;
        p.Ready = ready;
        Emit("ready", new { playerId, ready });
        return true;
    }

    public void SetProvider(int? playerId)
    {
        foreach (var p in State.Players) p.IsProvider = p.Id == playerId;
        Touch();
    }

    public void SetInput(int playerId, PlayerInput input) => _inputs[playerId] = input;

    /// <summary>Quit from the phone. Lobby: the player is removed (name and avatar freed).</summary>
    public bool Quit(int playerId)
    {
        var p = Player(playerId);
        if (p is null || p.Left) return false;
        if (State.Phase == Phase.Lobby || !p.Registered)
        {
            State.Players.Remove(p);
            _inputs.Remove(p.Id);
            Emit("playerLeft", new { playerId, removed = true });
            return true;
        }
        p.Left = true;
        p.Ready = false;
        RemoveFromPlay(p);
        Emit("playerLeft", new { playerId, removed = false });
        return true;
    }

    /// <summary>Kick (only while paused). Lobby: removed; in a game: marked as left, keeps points. The phone is banned.</summary>
    public bool Kick(int playerId)
    {
        if (!Paused) return false;
        var p = Player(playerId);
        if (p is null) return false;
        foreach (var k in p.Keys) if (!State.BannedKeys.Contains(k)) State.BannedKeys.Add(k);
        if (State.Phase == Phase.Lobby || !p.Registered)
        {
            State.Players.Remove(p);
        }
        else
        {
            p.Left = true; p.Kicked = true; p.Ready = false;
            RemoveFromPlay(p);
        }
        _inputs.Remove(p.Id);
        Emit("playerKicked", new { playerId });
        return true;
    }

    private void RemoveFromPlay(PlayerState p)
    {
        _inputs.Remove(p.Id);
        if (State.Participants.Contains(p.Id))
        {
            if (State.Phase == Phase.Practice)
            {
                State.Participants.Remove(p.Id);
                SafeEliminate(p.Id);
            }
            else if (State.Phase is Phase.Countdown or Phase.Playing)
            {
                SafeEliminate(p.Id); // counts as eliminated now; keeps their place in this round
                Emit("eliminated", new { playerId = p.Id, quit = true });
            }
        }
        if (State.Phase == Phase.WhiteElephant) WhiteElephantPlayerLeft(p.Id);
    }

    private void SafeEliminate(int id)
    {
        try { _game?.Eliminate(id); } catch (Exception) { /* a minigame bug must not break the session */ }
    }

    private void Rejoin(PlayerState p)
    {
        p.Left = false;
        p.Ready = false;
        p.Late = State.Phase != Phase.Lobby;
        if (State.Phase == Phase.WhiteElephant) AddToWhiteElephant(p);
        Emit("playerReturned", new { playerId = p.Id });
    }

    /// <summary>Explicit "come back" from a phone whose player quit.</summary>
    public bool Rejoin(int playerId)
    {
        var p = Player(playerId);
        if (p is null || !p.Left || p.Kicked || State.Phase == Phase.Finished) return false;
        Rejoin(p);
        return true;
    }

    /// <summary>Add a bot player (name "Bot N", avatar "bot:N"). Bots are always connected and ready.</summary>
    public PlayerState? AddBot()
    {
        if (ActiveCount >= _opt.MaxPlayers || LowestFreeSlot() < 0) return null;
        int n = 1;
        while (IsNameTaken($"Bot {n}")) n++;
        // A real avatar (exclusive like a human's), picked in a deterministic per-session order; "bot:N" only
        // when no catalog is configured or every avatar is taken.
        var catalog = _opt.AvatarIds();
        string? avatar = catalog.OrderBy(id => StableHash(State.Seed, id)).ThenBy(id => id, StringComparer.Ordinal)
                                .FirstOrDefault(id => !IsAvatarTaken(id));
        if (avatar is null)
        {
            int k = n;
            while (IsAvatarTaken($"{BotAvatarPrefix}{k}")) k++;
            avatar = $"{BotAvatarPrefix}{k}";
        }
        var p = new PlayerState
        {
            Id = State.NextPlayerId++, Keys = [$"bot-{Guid.NewGuid():N}"], IsBot = true, Connected = true,
            Name = $"Bot {n}", AvatarId = avatar, Lang = State.Settings.Language,
        };
        State.Players.Add(p);
        OnRegistered(p);
        return p;
    }

    private static uint StableHash(int seed, string s)
    {
        uint h = 2166136261u ^ (uint)seed;
        foreach (var ch in s) { h ^= ch; h *= 16777619u; }
        return h;
    }

    public bool RemoveBot(int playerId)
    {
        var p = Player(playerId);
        if (p is null || !p.IsBot) return false;
        if (State.Phase == Phase.Lobby) { State.Players.Remove(p); Emit("playerLeft", new { playerId, removed = true }); return true; }
        return Quit(playerId);
    }

    /// <summary>Current ranking (registered players incl. those who left), best first.</summary>
    public List<PlayerState> Ranking() => Scoring.Rank(State.Players.Where(p => p.Registered));
}
