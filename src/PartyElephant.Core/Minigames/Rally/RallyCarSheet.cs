using System.Text.Json;

namespace PartyElephant.Core.Minigames;

/// <summary>
/// What the kart pick shows about a car (the stat bars and its pros and cons), DERIVED from the numbers the physics uses (RallyCar), never
/// hand-written: each bar is the car's physics value placed back on the 1..5 stat table ("effective stat": Jingle Rally's speed and
/// acceleration include the Rally scales RallyTopScale and RallyAccScale, so the Comet Sled's slow start and the Snowplow's push show),
/// clamped to 0.5..5.5. Two trait rows appear only where
/// a car differs from the norm: ice grip (Pop: IceGrip; Rally: RallyIceGrip) and jump height (JumpLift, Rally only).
/// Pros and cons are the biggest gains and losses against the Dasher (the all-3 car) in "stat steps"; the phone and the TV word them from
/// i18n templates (<c>pick.car.pro.&lt;trait&gt;</c>, <c>pick.car.con.&lt;trait&gt;</c>).
/// The phone reads the same sheets from web/play/data/cars.json, which a test keeps equal to <see cref="Json"/>.
/// </summary>
public static class RallyCarSheet
{
    /// <summary>The six bars, in display order.</summary>
    public static readonly string[] Bars = ["speed", "accel", "handling", "weight", "drift", "offroad"];

    /// <param name="Bars">Effective stat per <see cref="RallyCarSheet.Bars"/> entry, 0.5..5.5 (3 = the Dasher), rounded to 0.1.</param>
    /// <param name="Ice">Grip on ice as a share of the normal (1 = normal; shown only when not 1).</param>
    /// <param name="Jump">Jump height as a share of the normal (Rally; shown only when not 1).</param>
    /// <param name="Pros">Up to two traits that beat the Dasher most, best first.</param>
    /// <param name="Cons">Up to two traits that lose most against the Dasher, worst first.</param>
    public sealed record Sheet(string Id, string NameZh, string NameEn, float[] Bars, float Ice, float Jump, string[] Pros, string[] Cons);

    /// <summary>The sheet of a car for a game ("rally" or "pop"; the arena karts of Pop use the base tables and no Rally scales).</summary>
    public static Sheet For(RallyCar c, string game)
    {
        bool rally = game == "rally";
        float speed = Place(RallyCar.TopSpeed, rally ? c.RallyTop : c.Top);
        float accel = Place(RallyCar.Acceleration, rally ? c.RallyAcc : c.Acc);
        // handling: the steering rate (Rally's small grip scales, at most 8%, stay inside the car's handling step and are not shown)
        float handling = Place(RallyCar.YawRate, c.Yaw);
        float weight = Place(RallyCar.Mass, c.Weight_);
        float drift = Place(RallyCar.DriftRate, c.DriftCharge);
        float offroad = Place(RallyCar.OffRoadIgnore, c.Ignore);
        float ice = rally ? c.RallyIceGrip : c.IceGrip;
        float jump = rally ? c.JumpLift : 1f;
        var bars = new[] { speed, accel, handling, weight, drift, offroad }.Select(v => MathF.Round(Math.Clamp(v, 0.5f, 5.5f), 1)).ToArray();
        // gains and losses in stat steps against the Dasher (3 everywhere): ice 0.1 of grip = 1 step, jump 0.05 of lift = 1 step
        var deltas = new List<(string Trait, float D)>();
        for (int i = 0; i < Bars.Length; i++) deltas.Add((Bars[i], bars[i] - 3f));
        if (MathF.Abs(ice - 1f) > 0.01f) deltas.Add(("ice", (ice - 1f) * 10f));
        if (MathF.Abs(jump - 1f) > 0.01f) deltas.Add(("jump", (jump - 1f) * 20f));
        string[] pros = deltas.Where(d => d.D >= 0.95f).OrderByDescending(d => d.D).ThenBy(d => Order(d.Trait)).Take(2).Select(d => d.Trait).ToArray();
        string[] cons = deltas.Where(d => d.D <= -0.95f).OrderBy(d => d.D).ThenBy(d => Order(d.Trait)).Take(2).Select(d => d.Trait).ToArray();
        return new Sheet(c.Id, c.NameZh, c.NameEn, bars, MathF.Round(ice, 2), MathF.Round(jump, 2), pros, cons);
    }

    private static int Order(string trait) => Array.IndexOf(Bars, trait) is var i && i >= 0 ? i : Bars.Length + (trait == "ice" ? 0 : 1);

    /// <summary>A physics value placed on its 1..5 table: linear between the rows, extended past the ends with the end rows' step.</summary>
    public static float Place(float[] table, float v)
    {
        int n = table.Length;
        if (v <= table[0]) return 1f - (table[0] - v) / (table[1] - table[0]);
        if (v >= table[n - 1]) return n + (v - table[n - 1]) / (table[n - 1] - table[n - 2]);
        for (int i = 0; i < n - 1; i++)
            if (v <= table[i + 1]) return i + 1 + (v - table[i]) / (table[i + 1] - table[i]);
        return n;
    }

    /// <summary>Every car's sheet for both games, as the phone reads it (web/play/data/cars.json).</summary>
    public static string Json()
    {
        object Of(string game) => RallyCars.All.Select(c => For(c, game)).Select(s => new
        {
            id = s.Id, zh = s.NameZh, en = s.NameEn, bars = s.Bars, ice = s.Ice, jump = s.Jump, pros = s.Pros, cons = s.Cons,
        }).ToArray();
        return JsonSerializer.Serialize(new { bars = Bars, rally = Of("rally"), pop = Of("pop") }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n";
    }
}
