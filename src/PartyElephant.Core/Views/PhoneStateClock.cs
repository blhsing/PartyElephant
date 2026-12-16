using System.Globalization;

namespace PartyElephant.Core;

/// <summary>
/// The phone <c>state</c> message's phase timer. <c>phaseEndsIn</c> is whole seconds and the state is only resent when it
/// changes (a session revision), which does not happen every second in every timed phase (round results, podium, the
/// perpetual practice cap): a phone that showed <c>phaseEndsIn</c> as it came froze at the first number. So each sent state
/// also carries <c>phaseEndsMs</c>, the exact time left when it was sent; the phone counts down from it with its own clock
/// (web/play/js/store.js <c>phaseLeft()</c>), the way the TV counts down from the session view's <c>phaseEndsIn</c>.
/// <c>phaseEndsMs</c> is added after the change check (it changes every tick, which must not resend the state).
/// </summary>
public static class PhoneStateClock
{
    public const string Field = "phaseEndsMs";

    /// <summary>The state JSON with <c>phaseEndsMs</c> as its first member (unchanged without a phase timer).</summary>
    public static string Stamp(string stateJson, double? phaseEndsIn)
    {
        if (phaseEndsIn is not { } e || !double.IsFinite(e) || stateJson.Length < 2 || stateJson[0] != '{') return stateJson;
        var ms = Math.Max(0, Math.Round(e * 1000)).ToString("0", CultureInfo.InvariantCulture);
        bool empty = stateJson.AsSpan(1).Trim().ToString() == "}";
        return "{\"" + Field + "\":" + ms + (empty ? "" : ",") + stateJson[1..];
    }
}
