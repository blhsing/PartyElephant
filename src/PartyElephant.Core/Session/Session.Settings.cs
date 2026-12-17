using System.Text.Json;

namespace PartyElephant.Core;

/// <summary>Outcome of a settings change: what is now in effect and what changed (adjusted values flagged).</summary>
public sealed record SettingsChangeResult(GameSettings Effective, IReadOnlyList<SettingsChange> Changes, IReadOnlyList<string> Adjusted);

public sealed partial class Session
{
    /// <summary>Rounds can never go below the rounds already played plus the one in progress.</summary>
    public int MinRounds => Math.Max(1, State.Rounds.Count + (IsRoundRunning(State.Phase) ? 1 : 0));

    /// <summary>
    /// Apply new host settings with the mid-game rules of PLAN §3. Returns the effective settings (which the
    /// server persists as settings.json) and the change log entries.
    /// </summary>
    public SettingsChangeResult ChangeSettings(GameSettings requested)
    {
        var st = State;
        var old = st.Settings;
        var s = requested.Normalized(_opt.KnownMinigames());
        // Perpetual: the rotation owns the minigames and rounds (PerpetualOptions), and there is no White Elephant, time limit or bot total.
        if (IsPerpetual) s = PinPerpetualSettings(s) with { Minigames = old.Minigames, Rounds = old.Rounds };
        var adjusted = new List<string>();

        if (Started && st.Phase != Phase.Finished)
        {
            if (s.Rounds < MinRounds) { s = s with { Rounds = MinRounds }; adjusted.Add("rounds"); }
        }
        // White elephant can be toggled only until the podium has been shown.
        if (st.Phase is Phase.Podium or Phase.WhiteElephant or Phase.Finished && s.WhiteElephant != old.WhiteElephant)
        {
            s = s with { WhiteElephant = old.WhiteElephant };
            adjusted.Add("whiteElephant");
        }

        if (Started && st.Phase is not (Phase.Podium or Phase.WhiteElephant or Phase.Finished))
        {
            bool gamesChanged = !old.Minigames.ToHashSet().SetEquals(s.Minigames);
            int from = st.RoundIndex + 1; // first round not yet started
            if (gamesChanged)
            {
                MinigameOrder.Reshuffle(st.Order, from, s.Minigames, s.Rounds, NextRng());
                st.OrderAnchor = from;
            }
            else if (s.Rounds != old.Rounds)
            {
                MinigameOrder.Fill(st.Order, st.OrderAnchor, s.Minigames, s.Rounds, NextRng());
            }
        }

        var changes = Diff(old, s);
        st.Settings = s;
        if (s.TotalPlayers != old.TotalPlayers)
        {
            // Lobby: follow live (off = no bots). Started: raising adds late bots now; lowering waits for a round break.
            st.TrimBotsToZero = st.Phase != Phase.Lobby && s.TotalPlayers is null;
            if (st.Phase == Phase.Lobby && s.TotalPlayers is null)
                foreach (var bot in st.Players.Where(p => p.IsBot).ToList()) { st.Players.Remove(bot); Emit("playerLeft", new { playerId = bot.Id, removed = true, bot = true }); }
            else SyncBots();
        }
        if (s.Language != old.Language) TranslateBotNames();
        // Bonus Sack: changing the count mid-exchange tops up / trims the sack (draws already made stand).
        if (s.BonusGifts != old.BonusGifts && st.Phase == Phase.WhiteElephant && st.WhiteElephant is { } we
            && we.Turn != WeTurnState.Done)
            we.BonusRemaining = Math.Max(0, s.BonusGifts - we.BonusDropsDone);
        if (changes.Count == 0) { Touch(); return new(s, [], adjusted); }
        if (Started) st.SettingsLog.AddRange(changes);
        Emit("settingsChanged", new { changes, adjusted });
        return new(s, changes, adjusted);
    }

    private List<SettingsChange> Diff(GameSettings a, GameSettings b)
    {
        var now = _opt.Clock();
        var ea = JsonSerializer.SerializeToElement(a, CoreJson.Options);
        var eb = JsonSerializer.SerializeToElement(b, CoreJson.Options);
        var keys = ea.EnumerateObject().Select(p => p.Name).Union(eb.EnumerateObject().Select(p => p.Name));
        var list = new List<SettingsChange>();
        foreach (var k in keys)
        {
            string? va = ea.TryGetProperty(k, out var x) ? x.GetRawText() : null;
            string? vb = eb.TryGetProperty(k, out var y) ? y.GetRawText() : null;
            if (va == vb) continue;
            if (k == "hotspotPassword") { va = va is null ? null : "\"***\""; vb = vb is null ? null : "\"***\""; }
            list.Add(new SettingsChange(now, State.RoundIndex + 1, State.Phase, k, va, vb));
        }
        return list;
    }
}
