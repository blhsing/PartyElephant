namespace PartyElephant.Core.Minigames;

/// <summary>
/// Time of day (setting <c>rallyTimeOfDay</c>) and the sunset run: the light follows the race distance evenly, whatever the number of laps. The
/// start is the afternoon, half distance the golden hour, and by about 72 % the sun is gone and the lamps are on, so the last quarter is a night
/// race. The blend (<see cref="Dusk"/>, 0 = the
/// afternoon, 0.5 = golden hour, 1 = night) is a pure function of the leader's progress, smoothed so it never runs backwards nor jumps (at most
/// <see cref="DuskRate"/> a second). Renderers get it as a byte (<see cref="RallyFrame.Dk"/>, <see cref="RallyView.Dk"/>) and blend their palettes
/// from it; the TV and the phones share the same key points (docs/RALLY.md "Time of day"). No effect on physics.
/// </summary>
public partial class JingleRally
{
    /// <summary>The lamps start to come on at this blend (event "lightsOn") and are fully on at <see cref="LightsFullAt"/>.</summary>
    public const float LightsOnAt = 0.72f, LightsFullAt = 0.92f;
    /// <summary>The fastest the light changes, per second. The distance curve asks at most 2.8 per race duration, so this only holds the light
    /// back in races shorter than about 46 s; otherwise it just smooths a leader's jump (a shortcut, a respawn ahead).</summary>
    public const float DuskRate = 0.06f;
    /// <summary>Share of the race distance at which the night is full (the blend reaches 1); the last quarter or so is a night race.</summary>
    public const float DuskNightAt = 0.72f;

    private float _dusk;
    private int _dkWire, _dkChanged = -9999;
    private bool _lightsOn;

    /// <summary>Picks the mirror and the time of day of a race: the mirror 50/50 from the seed with <see cref="RallyOptions.RandomVariant"/>
    /// (else <see cref="RallyOptions.Mirrored"/>); a fixed <see cref="RallyOptions.TimeOfDay"/> wins, Random picks Day, Sunset or Night with equal
    /// odds from the seed (with RandomVariant; without it <see cref="RallyOptions.Night"/> decides between Night and Day).</summary>
    public static (bool Mirrored, RallyTimeOfDay TimeOfDay) PickVariant(RallyOptions o, int seed)
    {
        bool mir = o.Mirrored;
        var tod = o.Night ? RallyTimeOfDay.Night : RallyTimeOfDay.Day;
        if (o.RandomVariant)
        {
            var vr = new Random(seed ^ 0x5DEECE6);
            mir = vr.Next(2) == 1;
            int pick = vr.Next(3);
            tod = pick switch { 0 => RallyTimeOfDay.Day, 1 => RallyTimeOfDay.Sunset, _ => RallyTimeOfDay.Night };
        }
        if (o.TimeOfDay is RallyTimeOfDay.Day or RallyTimeOfDay.Sunset or RallyTimeOfDay.Night) tod = o.TimeOfDay;
        return (mir, tod);
    }

    /// <summary>The time of day of this race (never Random).</summary>
    public RallyTimeOfDay TimeOfDay => _sunset ? RallyTimeOfDay.Sunset : _night ? RallyTimeOfDay.Night : RallyTimeOfDay.Day;
    public bool Sunset => _sunset;
    /// <summary>The sunset run's light 0..1 (0 in other races): 0 afternoon, 0.5 golden hour, 1 night. Never decreases.</summary>
    public float Dusk => _dusk;
    /// <summary>The value on the wire (0..255): moves in steps of at least 2 (and to the ends), so the phones get it only when it changes.</summary>
    public int DuskWire => _dkWire;

    /// <summary>
    /// The light the leader's progress asks for, 0..1 (<paramref name="leaderTot"/> = metres from the start line, <paramref name="lapLength"/> m a lap).
    /// Only the leader's share of the race distance f = tot / (laps x lapLength) matters, so 1 to 5 laps get the same light at the same share:
    /// the blend is (f / <see cref="DuskNightAt"/>)², i.e. 0 at the start, about 0.12 at a quarter (afternoon), about 0.48 at half distance
    /// (golden hour), the lamps from about 61 % (<see cref="LightsOnAt"/>) and full night at 72 %. Smooth and monotonic in the progress.
    /// </summary>
    public static float DuskTarget(float leaderTot, float lapLength, int laps)
    {
        if (lapLength <= 0 || laps <= 0) return 0f;
        float t = Math.Clamp(leaderTot / (laps * lapLength) / DuskNightAt, 0f, 1f);
        return t * t;
    }

    /// <summary>One smoothing step toward <paramref name="target"/>: never back, at most <see cref="DuskRate"/> x <paramref name="dt"/> forward.</summary>
    public static float DuskStep(float current, float target, float dt) =>
        target <= current ? current : Math.Min(target, current + DuskRate * dt);

    /// <summary>Share of the night lights that is on (0..1) at blend <paramref name="dusk"/> (smooth between <see cref="LightsOnAt"/> and <see cref="LightsFullAt"/>).</summary>
    public static float LampLevel(float dusk)
    {
        float t = Math.Clamp((dusk - LightsOnAt) / (LightsFullAt - LightsOnAt), 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    private void DuskReset() { _dusk = 0; _dkWire = 0; _dkChanged = -9999; _lightsOn = false; }

    private void DuskTick()
    {
        if (!_sunset) return;
        int lead = -1; float best = float.MinValue;
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State == KS.Gone) continue;
            float tot = k.FinishMs >= 0 ? Math.Max(k.Tot, _laps * _m.Length) : k.Tot;
            if (tot > best) { best = tot; lead = i; }
        }
        if (lead < 0) return;
        _dusk = DuskStep(_dusk, DuskTarget(best, _m.Length, _laps), Dt);
        int b = (int)MathF.Round(_dusk * 255f);
        if (b - _dkWire >= 2 || (b == 255 && _dkWire != 255)) { _dkWire = b; _dkChanged = TickNo; }
        if (!_lightsOn && _dusk >= LightsOnAt)
        {
            _lightsOn = true;
            if (!Practice) Emit("lightsOn", lead, Math.Min(_k[lead].LapsDone + 1, _laps));
        }
    }

    /// <summary>Frame field: every frame of a sunset run.</summary>
    private int? DuskFrameWire() => _sunset ? _dkWire : null;

    /// <summary>Phone view field: full messages, 20 ticks after a change, and a 3-tick window once a second (the views go out every 2 or 3 ticks).</summary>
    private int? DuskPhoneWire(bool full) =>
        _sunset && (full || TickNo - _dkChanged <= 20 || TickNo % 60 < 3) ? _dkWire : null;
}
