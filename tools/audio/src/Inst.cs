// Small cartoon "instruments" shared by the sound effects and the synthesized jingles.
namespace PeAudio;

public static class Inst
{
    static double Hz(double midi) => A.Mtof(midi);

    /// <summary>Pitched blip: sine/triangle/square gliding f0 -> f1 with a percussive envelope.</summary>
    public static float[] Blip(double f0, double f1, double dur, Wave w = Wave.Sine, double att = 0.002, double glide = -1)
        => D.Osc(dur, A.Glide(f0, f1, glide > 0 ? glide : dur * 0.6), w, A.Perc(att, dur - att));

    /// <summary>Glockenspiel / toy bell note.</summary>
    public static float[] Glock(double midi, double dur = 0.9, double bright = 1)
    {
        double f = Hz(midi);
        var x = D.Modal(dur, (f, 1, dur), (f * 2.756, 0.45 * bright, dur * 0.45), (f * 5.404, 0.25 * bright, dur * 0.22), (f * 8.933, 0.12 * bright, dur * 0.12));
        return D.Mix(x, D.Gain(D.Noise(0.004, new Rng("glock" + midi)), 0.25));
    }
    /// <summary>Soft FM bell (kitchen "ding", notification).</summary>
    public static float[] Bell(double midi, double dur = 1.4, double index = 2.2)
        => D.Mix(D.Fm(dur, A.Const(Hz(midi)), 3.5, A.Perc(0.0, dur * 0.35), A.Perc(0.001, dur)).Select(v => v * 0.8f).ToArray(),
                 D.Gain(D.Fm(dur, A.Const(Hz(midi) * 2.0), 1.41, t => index * Math.Exp(-t * 9), A.Perc(0.001, dur * 0.6)), 0.3));

    /// <summary>Marimba / wood note.</summary>
    public static float[] Wood(double midi, double dur = 0.35)
    {
        double f = Hz(midi);
        return D.Mix(D.Modal(dur, (f, 1, dur), (f * 3.93, 0.3, dur * 0.25), (f * 9.6, 0.12, dur * 0.1)), D.Gain(D.Lp(D.Noise(0.006, new Rng("wood" + midi)), 3500), 0.35));
    }
    /// <summary>Pizzicato-ish pluck.</summary>
    public static float[] Pizz(double midi, double dur = 0.45, int seed = 0)
        => D.Env(D.Lp(D.Pluck(dur, Hz(midi), new Rng("pizz" + midi, seed), 0.25, 0.6), 4200), A.Perc(0.001, dur));

    /// <summary>Brassy stab: detuned saws through a filter that opens on the attack.</summary>
    public static float[] Brass(double midi, double dur, double bright = 1, double vib = 0.004)
    {
        double f = Hz(midi); Fn fr(double det) => t => f * det * (1 + vib * Math.Sin(A.TAU * 5.5 * t) * A.Smooth((t - 0.12) / 0.2)) * (1 - 0.03 * Math.Exp(-t * 60));
        var x = D.Mix(D.Osc(dur, fr(1), Wave.Saw), D.Osc(dur, fr(1.006), Wave.Saw), D.Osc(dur, fr(0.995), Wave.Saw), D.Gain(D.Osc(dur, fr(0.5), Wave.Square), 0.25));
        x = D.Svf(x, t => f * (1.2 + 5.5 * bright * (0.35 + 0.65 * Math.Min(1, t / 0.035)) * Math.Exp(-t * 1.6)) + 350, 1.1);
        return D.Gain(D.Env(x, A.Ahr(0.018, Math.Max(0.01, dur - 0.018 - 0.09), 0.09)), 0.3);
    }
    /// <summary>Chord helper for any single-note instrument.</summary>
    public static float[] Chord(Func<double, float[]> note, params double[] midis) => D.Gain(D.Mix(midis.Select(note).ToArray()), 1.0 / Math.Sqrt(midis.Length));

    public static float[] Timpani(double midi, double dur = 1.0)
    {
        double f = Hz(midi);
        var body = D.Osc(dur, t => f * (1 + 0.25 * Math.Exp(-t * 35)), Wave.Sine, A.Perc(0.002, dur));
        var over = D.Modal(dur, (f * 1.5, 0.35, dur * 0.6), (f * 1.99, 0.25, dur * 0.45), (f * 2.44, 0.12, dur * 0.3));
        return D.Mix(body, over, D.Gain(D.Lp(D.Noise(0.03, new Rng("timp" + midi), A.Perc(0.001, 0.03)), 900), 0.6));
    }
    public static float[] Kick(double f0 = 150, double f1 = 48, double dur = 0.28)
        => D.Mix(D.Osc(dur, A.Glide(f0, f1, 0.07), Wave.Sine, A.Perc(0.001, dur)), D.Gain(D.Lp(D.Noise(0.01, new Rng("kick")), 2500), 0.3));
    public static float[] Snare(Rng r, double dur = 0.16)
        => D.Mix(D.Gain(D.Osc(dur, A.Glide(260, 170, 0.04), Wave.Tri, A.Perc(0.001, dur * 0.6)), 0.6), D.Hp(D.Noise(dur, r, A.Perc(0.001, dur)), 1500));
    public static float[] Cymbal(Rng r, double dur = 1.6, double bright = 1)
    {
        var n = D.Hp(D.Noise(dur, r, A.Perc(0.002, dur)), 5000 / bright);
        var m = D.Modal(dur, (3140, 0.2, dur), (4350, 0.2, dur * 0.8), (5870, 0.18, dur * 0.7), (7420, 0.15, dur * 0.6), (9110, 0.1, dur * 0.5));
        return D.Mix(n, m);
    }
    public static float[] Clap(Rng r, double tone = 1300)
    {
        var o = new float[A.N(0.18)];
        for (int k = 0; k < 4; k++) D.AddTo(ref o, D.Noise(0.03, r, A.Perc(0.0005, k == 3 ? 0.09 : 0.012)), k * 0.009 + r.Range(0, 0.003), k == 3 ? 1 : 0.7);
        return D.Bp(D.Pad(o, 0.05), tone * r.Range(0.85, 1.2), 1.4);
    }

    /// <summary>Band-passed noise sweep: the basic whoosh.</summary>
    public static float[] Whoosh(Rng r, double dur, double f0, double f1, double q = 1.6, double att = 0.4, double curve = 1)
    {
        var n = D.Pink(dur, r); n = D.Svf(n, A.Glide(f0, f1, dur, curve), q, 1);
        return D.Env(n, t => Math.Pow(A.Smooth(t / (dur * att)), 1.5) * A.Smooth((dur - t) / (dur * (1 - att))));
    }
    /// <summary>Slide whistle / swanee: sine with a little breath and vibrato, pitch follows f(t).</summary>
    public static float[] Slide(Rng r, double dur, Fn f, double vibDepth = 0.012, double vibHz = 6.5, double breath = 0.12)
    {
        Fn fv = t => f(t) * (1 + vibDepth * Math.Sin(A.TAU * vibHz * t));
        var tone = D.Mix(D.Osc(dur, fv, Wave.Sine), D.Gain(D.Osc(dur, t => fv(t) * 2, Wave.Sine), 0.12), D.Gain(D.Osc(dur, t => fv(t) * 3, Wave.Sine), 0.05));
        var air = D.Gain(D.Svf(D.Noise(dur, r), t => fv(t) * 1.02, 6, 1), breath * 2.5);
        return D.Env(D.Mix(tone, air), A.Ahr(0.02, Math.Max(0.01, dur - 0.08), 0.06));
    }
    /// <summary>Cartoon spring "boing": pitch wobbles around a rising centre while the wobble speeds up.</summary>
    public static float[] Boing(double f0 = 170, double dur = 0.55, double rise = 1.9, double wob = 0.42, double rate0 = 17, double rate1 = 34)
    {
        int n = A.N(dur); var o = new float[n]; double ph = 0, wp = 0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / A.SR, x = t / dur, rate = A.Lerp(rate0, rate1, x); wp += rate / A.SR;
            double f = f0 * Math.Pow(rise, x) * (1 + wob * Math.Exp(-x * 2.2) * Math.Sin(A.TAU * wp)); ph += f / A.SR;
            double p = ph - Math.Floor(ph), v = Math.Sin(A.TAU * p) + 0.35 * Math.Sin(2 * A.TAU * p) + 0.15 * Math.Sin(3 * A.TAU * p);
            o[i] = (float)(v * Math.Exp(-3.2 * x) * Math.Min(1, t / 0.003));
        }
        return D.Fade(o, 0, 0.03);
    }
    /// <summary>Dull body thud with a click.</summary>
    public static float[] Thud(Rng r, double f0 = 190, double f1 = 60, double dur = 0.2, double click = 0.5)
        => D.Mix(D.Osc(dur, A.Glide(f0, f1, dur * 0.4), Wave.Sine, A.Perc(0.001, dur)), D.Gain(D.Bp(D.Noise(0.03, r, A.Perc(0.0005, 0.03)), 1800, 0.8), click));

    public static readonly Dictionary<char, (double, double, double)> Vowels = new()
    {
        ['a'] = (800, 1200, 2800), ['o'] = (470, 850, 2700), ['u'] = (330, 760, 2500), ['e'] = (480, 1900, 2600), ['i'] = (290, 2250, 3000), ['A'] = (660, 1650, 2500), ['v'] = (620, 1200, 2500),
    };
    /// <summary>Tiny cartoon voice: glottal pulse train at pitch(t) through formants that morph along the vowel string.</summary>
    public static float[] Voice(Rng r, double dur, Fn pitch, string vowels, double breath = 0.04, double size = 1.0, Fn env = null)
    {
        int n = A.N(dur); double jit = 0, ph = 0; var src = new float[n];
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / A.SR; if (i % 240 == 0) jit = r.Bi() * 0.012;
            double f = pitch(t) * (1 + jit + 0.018 * Math.Sin(A.TAU * 5.8 * t)); ph += f / A.SR; double p = ph - Math.Floor(ph);
            src[i] = (float)((p < 0.4 ? Math.Sin(Math.PI * p / 0.4) : 0) * 2 - 0.5 + r.Bi() * breath);   // rough glottal pulse
        }
        // morph formants through the vowel string
        Fn form(int k) => t =>
        {
            double x = A.Clamp(t / dur, 0, 0.9999) * (vowels.Length - 1); int a = (int)x; double fr = A.Smooth(x - a);
            var va = Vowels[vowels[a]]; var vb = Vowels[vowels[Math.Min(vowels.Length - 1, a + 1)]];
            double fa = k == 0 ? va.Item1 : k == 1 ? va.Item2 : va.Item3, fb = k == 0 ? vb.Item1 : k == 1 ? vb.Item2 : vb.Item3;
            return A.Lerp(fa, fb, fr) / size;
        };
        var y = D.Mix(D.Svf(src, form(0), 7, 1), D.Gain(D.Svf(src, form(1), 9, 1), 0.7), D.Gain(D.Svf(src, form(2), 10, 1), 0.35));
        y = D.Lp(y, 6500);
        return D.Env(y, env ?? A.Ahr(0.03, Math.Max(0.01, dur - 0.11), 0.08));
    }
    /// <summary>Applause: n hand claps spread over the duration following a density envelope, stereo.</summary>
    public static St Applause(Rng r, double dur, int claps, Fn density)
    {
        var s = new St(A.N(dur + 0.3)); int placed = 0, guard = 0;
        while (placed < claps && guard++ < claps * 30)
        {
            double t = r.Range(0, dur); if (r.U() > density(t)) continue;
            s.AddMono(Clap(r, r.Range(900, 2400)), t, r.Range(0.25, 1.0), r.Range(-0.9, 0.9)); placed++;
        }
        return s;
    }
    /// <summary>Crowd of little cartoon voices cheering ("yaaay" / "wooo").</summary>
    public static St Cheer(Rng r, double dur, int voices, double excitement = 1)
    {
        var s = new St(A.N(dur + 0.3));
        for (int v = 0; v < voices; v++)
        {
            double len = r.Range(0.5, 1.0) * Math.Min(dur, 1.6), at = r.Range(0, Math.Max(0.01, dur - len)) * (v < voices / 2 ? 0.35 : 1);
            double f0 = r.Range(170, 420) * (r.U() < 0.3 ? 1.6 : 1), up = r.Range(1.15, 1.6) * excitement, size = r.Range(0.8, 1.15);
            string vw = r.U() < 0.5 ? "eaaa" : r.U() < 0.5 ? "uuuo" : "iaaa";
            var voice = Voice(r, len, t => f0 * (1 + (up - 1) * Math.Sin(Math.PI * Math.Min(1, t / len * 1.3)) ), vw, 0.1, size);
            s.AddMono(voice, at, r.Range(0.35, 1.0), r.Range(-0.95, 0.95));
        }
        // crowd roar bed: the wash of many more voices than the ones we can afford to synthesize
        for (int ch = 0; ch < 2; ch++)
        {
            var roar = D.Mix(D.Bp(D.Pink(dur + 0.3, r), 900, 0.7), D.Gain(D.Bp(D.Pink(dur + 0.3, r), 2300, 0.9), 0.6));
            D.Env(roar, t => A.Smooth(t / 0.25) * Math.Pow(A.Smooth((dur + 0.3 - t) / (dur * 0.7)), 1.3) * (0.85 + 0.15 * Math.Sin(A.TAU * 0.9 * t + ch)));
            double g = 0.5 * Math.Sqrt(voices) * D.Rms(s.L) / Math.Max(1e-9, D.Rms(roar)) / Math.Sqrt(voices);
            D.AddTo(ref (ch == 0 ? ref s.L : ref s.R), roar, 0, g * 1.1);
        }
        int n = Math.Max(s.L.Length, s.R.Length); Array.Resize(ref s.L, n); Array.Resize(ref s.R, n);
        return s;
    }
}
