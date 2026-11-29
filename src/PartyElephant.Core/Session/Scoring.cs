using PartyElephant.Core.Contracts;

namespace PartyElephant.Core;

/// <summary>Scoring and ranking rules (PLAN §3).</summary>
public static class Scoring
{
    /// <summary>
    /// Points for one round: number of participants with a strictly worse place. Participants missing from
    /// the placements are treated as tied last (they beat nobody missing, and nobody beats them extra).
    /// </summary>
    public static List<RoundPlacement> RoundPoints(IReadOnlyList<Placement> placements, IReadOnlyCollection<int> participants)
    {
        var place = new Dictionary<int, int>();
        foreach (var p in placements)
            if (participants.Contains(p.PlayerId) && p.Place >= 1) place[p.PlayerId] = p.Place;
        int worst = place.Count == 0 ? 1 : place.Values.Max() + 1;
        foreach (var id in participants) place.TryAdd(id, worst);

        // Normalize to competition ranking (1,1,3,…) so displayed places are consistent.
        var sorted = place.Values.OrderBy(v => v).ToList();
        var result = new List<RoundPlacement>(place.Count);
        foreach (var (id, pl) in place.OrderBy(kv => kv.Value).ThenBy(kv => kv.Key))
        {
            int better = sorted.Count(v => v < pl);
            int worse = sorted.Count(v => v > pl);
            result.Add(new RoundPlacement(id, better + 1, worse));
        }
        return result;
    }

    /// <summary>Ranking: total points ▸ sum of squared round points ▸ earlier join.</summary>
    public static List<PlayerState> Rank(IEnumerable<PlayerState> players) =>
        players.OrderByDescending(p => p.TotalPoints)
               .ThenByDescending(p => p.SquaredPoints)
               .ThenBy(p => p.JoinSeq)
               .ToList();
}

/// <summary>Random minigame order (PLAN §3): passes are shuffles of the chosen set, no back-to-back repeats.</summary>
public static class MinigameOrder
{
    /// <summary>
    /// Fills <paramref name="order"/> to <paramref name="count"/> entries. The pass structure is measured from
    /// <paramref name="anchor"/>: the current partial pass is completed with the chosen games it has not used,
    /// then new shuffled passes follow. Entries beyond count are removed.
    /// </summary>
    public static void Fill(List<string> order, int anchor, IReadOnlyList<string> chosen, int count, Random rng)
    {
        if (order.Count > count) order.RemoveRange(count, order.Count - count);
        if (chosen.Count == 0) return;
        anchor = Math.Clamp(anchor, 0, order.Count);
        int k = chosen.Count;
        while (order.Count < count)
        {
            int passStart = anchor + (order.Count - anchor) / k * k;
            var used = order.Skip(passStart).ToHashSet();
            var pass = chosen.Where(g => !used.Contains(g)).ToList();
            if (pass.Count == 0) { anchor = order.Count; continue; } // defensive: stale pass contents
            Shuffle(pass, rng);
            string? prev = order.Count > 0 ? order[^1] : null;
            if (pass.Count > 1 && pass[0] == prev)
            {
                int j = 1 + rng.Next(pass.Count - 1);
                (pass[0], pass[j]) = (pass[j], pass[0]);
            }
            foreach (var g in pass)
            {
                if (order.Count >= count) break;
                order.Add(g);
            }
        }
    }

    /// <summary>Replace everything from <paramref name="from"/> on with a reshuffle of <paramref name="chosen"/>.</summary>
    public static void Reshuffle(List<string> order, int from, IReadOnlyList<string> chosen, int count, Random rng)
    {
        from = Math.Clamp(from, 0, order.Count);
        order.RemoveRange(from, order.Count - from);
        Fill(order, from, chosen, count, rng);
    }

    private static void Shuffle<T>(List<T> list, Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
