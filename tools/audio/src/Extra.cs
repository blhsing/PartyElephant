// Synthesized music stings (played on the music bus) and the phone controller sounds.
namespace PeAudio;

public static class Jingles
{
    public static readonly List<(string id, string desc, Func<Rng, St> build)> All = new()
    {
        ("steal_sting", "\"Steal!\" sting: tiptoe run, cheeky stab and a falling giggle of bells", r =>
        {
            var s = new St(A.N(2.8)); double b = 0.17;   // eighth note at ~176 BPM
            double[] run = { 64, 65, 66, 67, 68 };
            for (int i = 0; i < run.Length; i++) { s.AddMono(Inst.Pizz(run[i], 0.3, i), i * b, 0.9, -0.5 + 0.2 * i); s.AddMono(Inst.Wood(run[i] + 12, 0.15), i * b, 0.5, -0.5 + 0.2 * i); s.AddMono(Inst.Pizz(run[i] - 12, 0.3, i + 9), i * b, 0.6); }
            double t0 = run.Length * b;
            s.AddMono(Inst.Chord(m => Inst.Brass(m, 0.5, 1.25), 61, 65, 69, 72), t0, 1.1); s.AddMono(Inst.Timpani(37, 0.9), t0, 0.9); s.AddMono(Inst.Snare(r, 0.2), t0, 0.6);
            s.AddMono(D.Env(Inst.Cymbal(r, 0.5, 1.2), A.Ahr(0.001, 0.12, 0.2)), t0, 0.35, 0.2);
            double[] fall = { 96, 93, 89, 85, 84 }; for (int i = 0; i < fall.Length; i++) s.AddMono(Inst.Glock(fall[i], 0.5), t0 + 0.34 + i * 0.075, 0.5, 0.6 - 0.3 * i);
            s.AddMono(Inst.Chord(m => Inst.Brass(m, 0.18, 1.0), 60, 64, 67, 72), t0 + 0.34 + 5 * 0.075 + 0.05, 0.8); s.AddMono(Inst.Timpani(36, 0.6), t0 + 0.34 + 5 * 0.075 + 0.05, 0.7);
            return D.Reverb(s, 0.55, 0.18, 0.4, 0.8);
        }),
        ("results_jingle_synth", "synthesized round-results jingle (fallback / alternative to the YuE2 one)", r =>
        {
            var s = new St(A.N(4.2)); double b = 0.15;
            (double at, double m, double len)[] mel = { (0, 67, 1), (1, 72, 1), (2, 76, 1), (3, 79, 2), (5, 76, 1), (6, 79, 1), (7, 84, 6) };
            foreach (var (at, m, len) in mel)
            {
                s.AddMono(Inst.Brass(m, len * b * 0.95, 1.2), at * b, 1.0); s.AddMono(Inst.Brass(m - 12, len * b * 0.95, 0.9), at * b, 0.5); s.AddMono(Inst.Glock(m + 12, 0.6), at * b, 0.5, 0.3);
            }
            s.AddMono(Inst.Chord(m => Inst.Brass(m, 6 * b, 1.0), 64, 67, 72), 7 * b, 0.8); s.AddMono(Inst.Chord(m => Inst.Brass(m, 3 * b, 0.9), 60, 64), 0, 0.5); s.AddMono(Inst.Chord(m => Inst.Brass(m, 2 * b, 0.9), 62, 67, 71), 5 * b, 0.5);
            foreach (double at in new[] { 0.0, 3, 5, 6 }) s.AddMono(Inst.Snare(r, 0.12), at * b, 0.4);
            s.AddMono(Inst.Timpani(43, 0.5), 5 * b, 0.6); s.AddMono(Inst.Timpani(48, 1.2), 7 * b, 0.9); s.AddMono(Inst.Cymbal(r, 2.0), 7 * b, 0.4, 0.2); s.AddMono(Inst.Kick(), 7 * b, 0.8);
            double[] arp = { 84, 88, 91, 96, 100 }; for (int i = 0; i < arp.Length; i++) s.AddMono(Inst.Glock(arp[i], 0.8), 7 * b + 0.2 + i * 0.06, 0.4, -0.5 + 0.25 * i);
            return D.Reverb(s, 0.6, 0.2, 0.4, 1.0);
        }),
    };
}

/// <summary>Phone controller sounds: short, bright, mid-heavy (phone speakers have no bass), mono.</summary>
public static class Phone
{
    public static readonly List<(string id, string desc, double peakDb, Func<Rng, float[]> build)> All = new()
    {
        ("tap", "button / stick tap", -6, r => D.Mix(D.Osc(0.06, A.Glide(800, 1700, 0.035), Wave.Sine, A.Perc(0.002, 0.058)), D.Gain(D.Bp(D.Noise(0.006, r), 3000, 1), 0.4))),
        ("ready", "ready toggled on", -3, r => D.Seq((0, Inst.Glock(84, 0.4), 0.9), (0.08, Inst.Glock(91, 0.7), 1), (0.08, Inst.Blip(1050, 2100, 0.1), 0.25))),
        ("your_turn", "it is your turn (white elephant) / attention", -2, r =>
            D.Seq((0, D.Mix(Inst.Glock(81, 0.4), Inst.Wood(81, 0.25)), 0.9), (0.12, D.Mix(Inst.Glock(86, 0.4), Inst.Wood(86, 0.25)), 0.95), (0.24, D.Mix(Inst.Glock(93, 0.9), Inst.Wood(93, 0.3)), 1), (0.24, D.Osc(0.3, A.Const(1865), Wave.Tri, A.Ahr(0.004, 0.14, 0.14)), 0.2))),
        ("flip_cue", "face cooked: flick now!", -2, r =>
            D.Seq((0, D.Modal(0.7, (2093, 1, 0.65), (4240, 0.45, 0.4), (6980, 0.25, 0.25)), 1), (0.0, D.Osc(0.14, A.Glide(900, 2800, 0.12), Wave.Sine, A.Ahr(0.005, 0.08, 0.05)), 0.4))),
        ("hit", "you were hit / bumped", -3, r =>
            D.Mix(D.Modal(0.22, (420, 1, 0.16), (980, 0.6, 0.1), (2100, 0.3, 0.06)), D.Gain(D.Lp(D.Osc(0.16, A.Glide(900, 320, 0.14), Wave.Pulse25, A.Perc(0.003, 0.16)), 3200), 0.4), D.Gain(D.Bp(D.Noise(0.03, r, A.Perc(0.0005, 0.03)), 1800, 0.8), 0.8))),
        ("out", "you are out of this round", -3, r =>
        {
            float[] Wah(double f, double dur, double bend)
            {
                var x = D.Mix(D.Osc(dur, t => f * (1 - bend * A.Smooth(t / dur)), Wave.Saw), D.Gain(D.Osc(dur, t => f * 2.01 * (1 - bend * A.Smooth(t / dur)), Wave.Saw), 0.5));
                return D.Env(D.Svf(x, t => 700 + 1700 * Math.Pow(Math.Sin(Math.PI * Math.Min(1, t / dur)), 0.7), 3.5, 1), A.Ahr(0.03, dur - 0.1, 0.07));
            }
            return D.Seq((0, Wah(587, 0.24, 0), 1), (0.26, Wah(554, 0.5, 0.12), 1));
        }),
        ("steal", "your gift was stolen / you may steal", -2, r =>
            D.Seq((0, Inst.Slide(r, 0.2, t => 500 * Math.Pow(4, Math.Pow(t / 0.17, 1.4)), 0.003, 7, 0.08), 1), (0.24, D.Osc(0.09, A.Const(1568), Wave.Tri, A.Ahr(0.004, 0.05, 0.03)), 0.6), (0.36, D.Osc(0.14, A.Const(1245), Wave.Tri, A.Ahr(0.004, 0.08, 0.05)), 0.6))),
        ("error", "not allowed / name taken", -4, r =>
        {
            float[] Buzz(double f) => D.Lp(D.Osc(0.1, A.Glide(f, f * 0.86, 0.1), Wave.Pulse25, A.Ahr(0.004, 0.065, 0.03)), 2600);
            return D.Seq((0, Buzz(392), 1), (0.14, Buzz(311), 1));
        }),
        ("go", "round starts", -2, r => D.Mix(Inst.Chord(m => Inst.Brass(m, 0.4, 1.3), 72, 76, 79, 84), D.Gain(Inst.Chord(m => Inst.Glock(m, 0.7), 84, 91, 96), 0.7))),
    };
}
