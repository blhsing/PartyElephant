using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Core;

/// <summary>Why a phone's <c>pick</c> was refused (sent back as a toast key).</summary>
public enum PickResult { Ok, NotNow, Taken, Invalid }

// Kart pick (phase "pick", PROTOCOL §2 "pick"): before the practice of a kart game (Jingle Rally, Jingle Pop) every participant picks a kart
// colour (KartPaints: one of the 36 player colours, unique in the round), a talent (KartTalents) and a car (RallyCars; kept for the session) on the phone and taps Ready. Everyone
// holds a free colour and a talent from the start (the last pick, else the own slot colour and a seeded talent), so nobody blocks: practice
// starts when every participant is ready, after SessionOptions.PickSeconds, or on the host's force start. Bots pick at once and are ready after
// BotReadySeconds. The demo (all bots) skips the phase with the assigned picks. The picks go into RallyOptions / PopOptions (Talents, Paints), with the car of every participant (Cars: the garage, else the Dasher for
// humans and a seeded car for bots), chosen here so the pick screens show the kart the race will use.
public sealed partial class Session
{
    /// <summary>The minigame is a kart game whose round starts with the kart pick (the Drive control scheme: Jingle Rally, Jingle Pop).</summary>
    public bool UsesKartPick(string minigameId) => InfoFor(minigameId)?.Controls == ControlScheme.Drive;

    /// <summary>Gives every participant of the round a free colour and a talent (keeps their last picks where they still fit).
    /// Colours: first the players whose last pick is free (join order), then the rest take their own slot colour if free, else the lowest free one.</summary>
    private void AssignPicks()
    {
        var st = State;
        var ps = st.Participants.Select(Player).Where(p => p is not null).Cast<PlayerState>().OrderBy(p => p.JoinSeq).ToList();
        var used = new bool[KartPaints.Count];
        var keep = new HashSet<int>();
        foreach (var p in ps)
            if (p.Paint is { } pa && KartPaints.IsValid(pa) && !used[pa]) { used[pa] = true; keep.Add(p.Id); }
        foreach (var p in ps)
        {
            if (keep.Contains(p.Id)) continue;
            int slot = ((p.Slot % KartPaints.Count) + KartPaints.Count) % KartPaints.Count;
            int pick = p.Slot >= 0 && !used[slot] ? slot : Array.IndexOf(used, false);
            if (pick < 0) pick = slot;           // more than 36 players cannot happen; keep the slot colour
            used[pick] = true;
            p.Paint = pick;
        }
        var rng = NextRng();
        foreach (var p in ps)
        {
            if (!KartTalents.IsValid(p.Talent)) p.Talent = KartTalents.Ids[rng.Next(KartTalents.Ids.Length)];
            p.Car = RallyGarage.TryGetValue(p.Id, out var own) ? RallyCars.Get(own).Id : p.IsBot ? SeededCar(st.MinigameSeed, p.Id) : RallyCars.Dasher.Id;
            p.Ready = false;
        }
    }

    /// <summary>The participant holding paint <paramref name="paint"/> other than <paramref name="except"/> (null = free).</summary>
    private PlayerState? PaintHolder(int paint, int except) =>
        State.Participants.Select(Player).FirstOrDefault(p => p is { Left: false } && p.Id != except && p.Paint == paint);

    /// <summary>
    /// Phone <c>pick</c>: change the kart colour and/or the talent and/or the car, and/or set Ready, during the kart pick. The car (a RallyCars id)
    /// goes into <see cref="RallyGarage"/> as well, so it stays the player's car in the next kart rounds of this session. A colour another participant holds is
    /// refused (<see cref="PickResult.Taken"/>); an unknown colour or talent is <see cref="PickResult.Invalid"/>. Ready may be taken back.
    /// </summary>
    public PickResult SetPick(int playerId, int? paint, string? talent, bool? ready, string? car = null)
    {
        var p = Player(playerId);
        if (p is null || State.Phase != Phase.Pick || !State.Participants.Contains(playerId) || p.Left) return PickResult.NotNow;
        if (paint is { } pa && !KartPaints.IsValid(pa)) return PickResult.Invalid;
        if (talent is not null && !KartTalents.IsValid(talent)) return PickResult.Invalid;
        if (car is not null && !RallyCars.All.Any(c => c.Id == car)) return PickResult.Invalid;
        if (paint is { } want && want != p.Paint && PaintHolder(want, playerId) is not null) return PickResult.Taken;
        bool changed = false;
        if (paint is { } np && np != p.Paint) { p.Paint = np; changed = true; }
        if (talent is not null && talent != p.Talent) { p.Talent = talent; changed = true; }
        if (car is not null) { RallyGarage[playerId] = car; if (car != p.Car) { p.Car = car; changed = true; } }
        if (ready is { } r && r != p.Ready) { p.Ready = r; changed = true; }
        if (changed) Emit("pick", new { playerId, paint = p.Paint, talent = p.Talent, car = p.Car, ready = p.Ready });
        return PickResult.Ok;
    }

    /// <summary>
    /// TMC mode: presets a joining player's remembered kart choices (from the online profile) as if they had picked them before: the paint and
    /// talent stay the player's "last pick" for <see cref="AssignPicks"/> (a paint held by another player falls back as usual) and the car goes
    /// into <see cref="RallyGarage"/>. Choices made in this session are never overwritten; invalid values are ignored. True when anything was set.
    /// </summary>
    public bool PresetKart(int playerId, int? paint, string? talent, string? car)
    {
        var p = Player(playerId);
        if (p is null || p.IsBot) return false;
        bool any = false;
        if (p.Paint is null && paint is { } pa && KartPaints.IsValid(pa)) { p.Paint = pa; any = true; }
        if (p.Talent is null && talent is not null && KartTalents.IsValid(talent)) { p.Talent = talent; any = true; }
        if (car is not null && !RallyGarage.ContainsKey(playerId) && RallyCars.All.Any(c => c.Id == car)) { RallyGarage[playerId] = car; any = true; }
        if (any) Touch();
        return any;
    }

    private void TickPick()
    {
        var st = State;
        if (st.PhaseElapsed >= SessionOptions.Ticks(_opt.BotReadySeconds))
            foreach (var p in st.Players.Where(p => p.IsBot && !p.Ready && st.Participants.Contains(p.Id)))
            {
                p.Ready = true;
                Emit("pick", new { playerId = p.Id, paint = p.Paint, talent = p.Talent, ready = true });
            }
        bool all = st.Participants.All(id => Player(id) is { } p && (p.Ready || p.Left));
        if (all || --st.PhaseTicks <= 0) { EndPick(); return; }
        if (st.PhaseTicks % SessionOptions.TickRate == 0) Touch();         // the seconds shown
    }

    /// <summary>Ends the kart pick (everyone ready, time out or force start): the picks stand as they are, practice begins.</summary>
    private void EndPick()
    {
        var st = State;
        foreach (var p in st.Players) p.Ready = false;
        Emit("pickDone", new
        {
            picks = st.Participants.Select(Player).Where(p => p is not null).Select(p => new { playerId = p!.Id, paint = p.Paint, talent = p.Talent, car = p.Car }).ToArray(),
        });
        BeginPractice();
    }

    /// <summary>A bot's car for a kart round: one of RallyCars.All, from the round's seed and the player id (the same mix as SimBase.Trait), so it
    /// is known from the start of the kart pick and is the same in the practice and the race.</summary>
    public static string SeededCar(int seed, int playerId)
    {
        uint salt = 0xCA2u, h = unchecked((uint)seed * 0x9E3779B1u ^ (uint)playerId * 0x85EBCA77u ^ salt * 0xC2B2AE3Du);
        h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
        return RallyCars.All[(int)(h % (uint)RallyCars.All.Count)].Id;
    }

    /// <summary>Car id per participant for the kart game (assigned at the start of the kart pick; null when nobody has one).</summary>
    private Dictionary<int, string>? PickedCars()
    {
        var d = new Dictionary<int, string>();
        foreach (var id in State.Participants) if (Player(id) is { Car: { } c }) d[id] = c;
        return d.Count == 0 ? null : d;
    }

    /// <summary>Talent id per participant for the kart game (null when nobody has one).</summary>
    private Dictionary<int, string>? PickedTalents()
    {
        var d = new Dictionary<int, string>();
        foreach (var id in State.Participants) if (Player(id) is { Talent: { } t } && KartTalents.IsValid(t)) d[id] = t;
        return d.Count == 0 ? null : d;
    }

    /// <summary>Kart paint per participant for the kart game (null when nobody has one).</summary>
    private Dictionary<int, int>? PickedPaints()
    {
        var d = new Dictionary<int, int>();
        foreach (var id in State.Participants) if (Player(id) is { Paint: { } pa } && KartPaints.IsValid(pa)) d[id] = pa;
        return d.Count == 0 ? null : d;
    }
}
