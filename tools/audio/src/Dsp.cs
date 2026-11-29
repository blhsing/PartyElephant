// Core DSP toolkit for Party Elephant audio: deterministic RNG, oscillators, envelopes, filters, effects.
// Mono buffers are float[] at 48 kHz; stereo is St (a pair).
namespace PeAudio;

public delegate double Fn(double t);

public static class A
{
    public const int SR = 48000;
    public const double TAU = Math.PI * 2;
    public static int N(double sec) => Math.Max(1, (int)Math.Round(sec * SR));
    public static double Db(double db) => Math.Pow(10, db / 20);
    public static double ToDb(double lin) => 20 * Math.Log10(Math.Max(lin, 1e-12));
    public static double Semi(double st) => Math.Pow(2, st / 12);
    public static double Mtof(double note) => 440 * Math.Pow(2, (note - 69) / 12);
    public static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
    public static double Lerp(double a, double b, double x) => a + (b - a) * x;
    public static double Smooth(double x) { x = Clamp(x, 0, 1); return x * x * (3 - 2 * x); }
    /// <summary>Exponential glide from a to b over dur seconds (clamped outside).</summary>
    public static Fn Glide(double a, double b, double dur, double curve = 1) => t => a * Math.Pow(b / a, Math.Pow(Clamp(t / dur, 0, 1), curve));
    public static Fn Const(double v) => _ => v;
    /// <summary>Percussive envelope: linear attack, exponential decay reaching -60 dB at t = att + dec.</summary>
    public static Fn Perc(double att, double dec) => t => t < 0 ? 0 : t < att ? t / att : Math.Exp(-6.9 * (t - att) / dec);
    /// <summary>Attack / hold / release trapezoid with smooth edges.</summary>
    public static Fn Ahr(double att, double hold, double rel) => t => t < 0 ? 0 : t < att ? Smooth(t / att) : t < att + hold ? 1 : 1 - Smooth((t - att - hold) / rel);
}

/// <summary>xoroshiro128+ seeded from an FNV-1a name hash so every sound is reproducible.</summary>
public sealed class Rng
{
    ulong s0, s1;
    public Rng(ulong seed) { s0 = Split(ref seed); s1 = Split(ref seed); if ((s0 | s1) == 0) s1 = 1; for (int i = 0; i < 8; i++) Next(); }
    public Rng(string name, int idx = 0) : this(Hash(name) ^ ((ulong)(idx + 1) * 0x9E3779B97F4A7C15UL)) { }
    static ulong Split(ref ulong x) { x += 0x9E3779B97F4A7C15UL; ulong z = x; z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL; return z ^ (z >> 31); }
    public static ulong Hash(string s) { ulong h = 14695981039346656037UL; foreach (char c in s) { h ^= c; h *= 1099511628211UL; } return h; }
    static ulong Rot(ulong x, int k) => (x << k) | (x >> (64 - k));
    public ulong Next() { ulong a = s0, b = s1, r = a + b; b ^= a; s0 = Rot(a, 24) ^ b ^ (b << 16); s1 = Rot(b, 37); return r; }
    /// <summary>Uniform in [0,1).</summary>
    public double U() => (Next() >> 11) * (1.0 / (1UL << 53));
    public double Range(double a, double b) => a + (b - a) * U();
    /// <summary>Uniform in [-1,1).</summary>
    public double Bi() => U() * 2 - 1;
    public int Int(int n) => (int)(U() * n);
}

public sealed class St
{
    public float[] L, R;
    public St(int n) { L = new float[n]; R = new float[n]; }
    public St(float[] l, float[] r) { L = l; R = r; }
    public int Len => L.Length;
    public double Seconds => (double)L.Length / A.SR;
    public static St FromMono(float[] m, double pan = 0)
    {   // equal-power pan, -1 left .. +1 right; centre keeps unity gain per channel
        double a = (pan + 1) * Math.PI / 4; float gl = (float)(Math.Cos(a) * Math.Sqrt(2)), gr = (float)(Math.Sin(a) * Math.Sqrt(2));
        var s = new St(m.Length); for (int i = 0; i < m.Length; i++) { s.L[i] = m[i] * gl; s.R[i] = m[i] * gr; }
        return s;
    }
    public float[] Mono() { var m = new float[Len]; for (int i = 0; i < m.Length; i++) m[i] = 0.5f * (L[i] + R[i]); return m; }
    public St Add(St src, double atSec = 0, double gain = 1)
    {
        D.AddTo(ref L, src.L, atSec, gain); D.AddTo(ref R, src.R, atSec, gain);
        int n = Math.Max(L.Length, R.Length); Array.Resize(ref L, n); Array.Resize(ref R, n); return this;
    }
    public St AddMono(float[] m, double atSec = 0, double gain = 1, double pan = 0) => Add(FromMono(m, pan), atSec, gain);
    public St Gain(double g) { D.Gain(L, g); D.Gain(R, g); return this; }
    public double Peak() => Math.Max(D.Peak(L), D.Peak(R));
    public St Slice(int from, int to) { var s = new St(to - from); Array.Copy(L, from, s.L, 0, to - from); Array.Copy(R, from, s.R, 0, to - from); return s; }
    public St Clone() => new St((float[])L.Clone(), (float[])R.Clone());
}

public enum Wave { Sine, Tri, Saw, Square, Pulse25 }

public static class D
{
    // ------------------------------------------------------------------ sources
    public static float[] Osc(double sec, Fn freq, Wave w = Wave.Sine, Fn amp = null, double phase0 = 0)
    {
        int n = A.N(sec); var o = new float[n]; double ph = phase0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / A.SR, f = freq(t), dt = f / A.SR, v;
            switch (w)
            {
                case Wave.Sine: v = Math.Sin(A.TAU * ph); break;
                case Wave.Tri: v = 4 * Math.Abs(ph - 0.5) - 1; break;
                case Wave.Saw: v = 2 * ph - 1 - Blep(ph, dt); break;
                default:
                    double pw = w == Wave.Pulse25 ? 0.25 : 0.5;
                    v = (ph < pw ? 1 : -1) + Blep(ph, dt) - Blep((ph - pw + 1) % 1, dt); break;
            }
            o[i] = (float)(v * (amp?.Invoke(t) ?? 1));
            ph += dt; ph -= Math.Floor(ph);
        }
        return o;
    }
    static double Blep(double t, double dt)
    {
        if (dt <= 0) return 0;
        if (t < dt) { t /= dt; return t + t - t * t - 1; }
        if (t > 1 - dt) { t = (t - 1) / dt; return t * t + t + t + 1; }
        return 0;
    }
    /// <summary>Two-operator FM: carrier at freq, modulator at freq*ratio, index(t) in radians.</summary>
    public static float[] Fm(double sec, Fn freq, double ratio, Fn index, Fn amp = null)
    {
        int n = A.N(sec); var o = new float[n]; double pc = 0, pm = 0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / A.SR, f = freq(t);
            o[i] = (float)(Math.Sin(A.TAU * pc + index(t) * Math.Sin(A.TAU * pm)) * (amp?.Invoke(t) ?? 1));
            pc += f / A.SR; pm += f * ratio / A.SR; pc -= Math.Floor(pc); pm -= Math.Floor(pm);
        }
        return o;
    }
    public static float[] Noise(double sec, Rng r, Fn amp = null)
    {
        int n = A.N(sec); var o = new float[n];
        for (int i = 0; i < n; i++) o[i] = (float)(r.Bi() * (amp?.Invoke((double)i / A.SR) ?? 1));
        return o;
    }
    public static float[] Pink(double sec, Rng r, Fn amp = null)
    {   // Paul Kellet's economy filter
        int n = A.N(sec); var o = new float[n]; double b0 = 0, b1 = 0, b2 = 0;
        for (int i = 0; i < n; i++)
        {
            double w = r.Bi(); b0 = 0.99765 * b0 + w * 0.0990460; b1 = 0.96300 * b1 + w * 0.2965164; b2 = 0.57000 * b2 + w * 1.0526913;
            o[i] = (float)((b0 + b1 + b2 + w * 0.1848) * 0.25 * (amp?.Invoke((double)i / A.SR) ?? 1));
        }
        return o;
    }
    /// <summary>Karplus-Strong pluck.</summary>
    public static float[] Pluck(double sec, double freq, Rng r, double sustain = 0.5, double bright = 0.9)
    {
        int n = A.N(sec); var o = new float[n]; int len = Math.Max(2, (int)Math.Round(A.SR / freq)); var d = new double[len];
        double lp = 0; for (int i = 0; i < len; i++) { double w = r.Bi(); lp += bright * (w - lp); d[i] = lp; }
        double fb = Math.Pow(0.001, 1.0 / (freq * Math.Max(0.05, sec) * (0.4 + sustain))); int p = 0; double prev = 0;
        for (int i = 0; i < n; i++) { double v = d[p]; double nv = 0.5 * (v + prev) * fb; prev = v; d[p] = nv; o[i] = (float)v; p = (p + 1) % len; }
        return o;
    }
    /// <summary>Sum of exponentially decaying sine partials (bells, metal, wood): (freq, amp, seconds to -60 dB).</summary>
    public static float[] Modal(double sec, params (double f, double a, double d)[] modes)
    {
        int n = A.N(sec); var o = new float[n];
        foreach (var (f, a, d) in modes)
        {
            if (f >= A.SR * 0.45) continue; double w = A.TAU * f / A.SR, k = 6.9 / (d * A.SR);
            for (int i = 0; i < n; i++) o[i] += (float)(a * Math.Exp(-k * i) * Math.Sin(w * i));
        }
        return o;
    }

    // ------------------------------------------------------------------ gain / mixing
    public static float[] Gain(float[] x, double g) { float f = (float)g; for (int i = 0; i < x.Length; i++) x[i] *= f; return x; }
    public static float[] Env(float[] x, Fn e) { for (int i = 0; i < x.Length; i++) x[i] *= (float)e((double)i / A.SR); return x; }
    public static double Peak(float[] x) { float p = 0; foreach (var v in x) { float a = Math.Abs(v); if (a > p) p = a; } return p; }
    public static double Rms(float[] x) { double s = 0; foreach (var v in x) s += v * v; return Math.Sqrt(s / Math.Max(1, x.Length)); }
    public static void AddTo(ref float[] dst, float[] src, double atSec = 0, double gain = 1)
    {
        int at = (int)Math.Round(atSec * A.SR); if (at < 0) at = 0;
        if (dst.Length < at + src.Length) Array.Resize(ref dst, at + src.Length);
        float g = (float)gain; for (int i = 0; i < src.Length; i++) dst[at + i] += src[i] * g;
    }
    public static float[] Mix(params float[][] xs) { var o = new float[xs.Max(x => x.Length)]; foreach (var x in xs) for (int i = 0; i < x.Length; i++) o[i] += x[i]; return o; }
    public static float[] Seq(params (double at, float[] x, double gain)[] parts) { var o = new float[1]; foreach (var (at, x, g) in parts) AddTo(ref o, x, at, g); return o; }
    public static float[] Fade(float[] x, double inSec, double outSec)
    {
        int a = Math.Min(x.Length, A.N(inSec)), b = Math.Min(x.Length, A.N(outSec));
        if (inSec > 0) for (int i = 0; i < a; i++) x[i] *= (float)A.Smooth((double)i / a);
        if (outSec > 0) for (int i = 0; i < b; i++) x[x.Length - 1 - i] *= (float)A.Smooth((double)i / b);
        return x;
    }
    public static St Fade(St s, double inSec, double outSec) { Fade(s.L, inSec, outSec); Fade(s.R, inSec, outSec); return s; }
    public static float[] Pad(float[] x, double sec) { var o = new float[x.Length + A.N(sec)]; Array.Copy(x, o, x.Length); return o; }
    public static float[] Reverse(float[] x) { var o = (float[])x.Clone(); Array.Reverse(o); return o; }
    public static float[] Normalize(float[] x, double peakDb) { double p = Peak(x); if (p > 0) Gain(x, A.Db(peakDb) / p); return x; }
    public static St Normalize(St s, double peakDb) { double p = s.Peak(); if (p > 0) s.Gain(A.Db(peakDb) / p); return s; }
    public static float[] Drive(float[] x, double amount) { double g = 1 + amount; for (int i = 0; i < x.Length; i++) x[i] = (float)(Math.Tanh(x[i] * g) / Math.Tanh(g)); return x; }

    // ------------------------------------------------------------------ filters
    public enum F { Lp, Hp, Bp, Notch, Peak, LowShelf, HighShelf }
    /// <summary>RBJ biquad, fixed parameters. Returns a new buffer.</summary>
    public static float[] Biquad(float[] x, F type, double freq, double q = 0.707, double gainDb = 0, int sr = A.SR)
    {
        freq = A.Clamp(freq, 10, sr * 0.49);
        double w = A.TAU * freq / sr, cs = Math.Cos(w), sn = Math.Sin(w), al = sn / (2 * q), Aa = Math.Pow(10, gainDb / 40);
        double b0, b1, b2, a0, a1, a2;
        switch (type)
        {
            case F.Lp: b0 = (1 - cs) / 2; b1 = 1 - cs; b2 = b0; a0 = 1 + al; a1 = -2 * cs; a2 = 1 - al; break;
            case F.Hp: b0 = (1 + cs) / 2; b1 = -(1 + cs); b2 = b0; a0 = 1 + al; a1 = -2 * cs; a2 = 1 - al; break;
            case F.Bp: b0 = al; b1 = 0; b2 = -al; a0 = 1 + al; a1 = -2 * cs; a2 = 1 - al; break;
            case F.Notch: b0 = 1; b1 = -2 * cs; b2 = 1; a0 = 1 + al; a1 = -2 * cs; a2 = 1 - al; break;
            case F.Peak: b0 = 1 + al * Aa; b1 = -2 * cs; b2 = 1 - al * Aa; a0 = 1 + al / Aa; a1 = -2 * cs; a2 = 1 - al / Aa; break;
            case F.LowShelf:
                {
                    double s2 = 2 * Math.Sqrt(Aa) * al; b0 = Aa * ((Aa + 1) - (Aa - 1) * cs + s2); b1 = 2 * Aa * ((Aa - 1) - (Aa + 1) * cs); b2 = Aa * ((Aa + 1) - (Aa - 1) * cs - s2);
                    a0 = (Aa + 1) + (Aa - 1) * cs + s2; a1 = -2 * ((Aa - 1) + (Aa + 1) * cs); a2 = (Aa + 1) + (Aa - 1) * cs - s2; break;
                }
            default:
                {
                    double s2 = 2 * Math.Sqrt(Aa) * al; b0 = Aa * ((Aa + 1) + (Aa - 1) * cs + s2); b1 = -2 * Aa * ((Aa - 1) + (Aa + 1) * cs); b2 = Aa * ((Aa + 1) + (Aa - 1) * cs - s2);
                    a0 = (Aa + 1) - (Aa - 1) * cs + s2; a1 = 2 * ((Aa - 1) - (Aa + 1) * cs); a2 = (Aa + 1) - (Aa - 1) * cs - s2; break;
                }
        }
        b0 /= a0; b1 /= a0; b2 /= a0; a1 /= a0; a2 /= a0;
        var o = new float[x.Length]; double z1 = 0, z2 = 0;
        for (int i = 0; i < x.Length; i++) { double v = x[i], y = b0 * v + z1; z1 = b1 * v - a1 * y + z2; z2 = b2 * v - a2 * y; o[i] = (float)y; }
        return o;
    }
    public static float[] Lp(float[] x, double f, double q = 0.707) => Biquad(x, F.Lp, f, q);
    public static float[] Hp(float[] x, double f, double q = 0.707) => Biquad(x, F.Hp, f, q);
    public static float[] Bp(float[] x, double f, double q = 1) => Biquad(x, F.Bp, f, q);
    public static St Each(St s, Func<float[], float[]> f) => new St(f(s.L), f(s.R));
    /// <summary>State-variable filter (TPT) with time-varying cutoff. mode: 0 LP, 1 BP, 2 HP.</summary>
    public static float[] Svf(float[] x, Fn cutoff, double q, int mode = 0)
    {
        var o = new float[x.Length]; double ic1 = 0, ic2 = 0, k = 1 / q;
        for (int i = 0; i < x.Length; i++)
        {
            double t = (double)i / A.SR, g = Math.Tan(Math.PI * A.Clamp(cutoff(t), 15, A.SR * 0.45) / A.SR);
            double a1 = 1 / (1 + g * (g + k)), a2 = g * a1, a3 = g * a2, v3 = x[i] - ic2, v1 = a1 * ic1 + a2 * v3, v2 = ic2 + a2 * ic1 + a3 * v3;
            ic1 = 2 * v1 - ic1; ic2 = 2 * v2 - ic2;
            o[i] = (float)(mode == 0 ? v2 : mode == 1 ? v1 * k : x[i] - k * v1 - v2);
        }
        return o;
    }
    /// <summary>Vowel-ish formant bank: parallel band-passes (freq, q, gain).</summary>
    public static float[] Formants(float[] x, params (double f, double q, double g)[] fs)
    {
        var o = new float[x.Length];
        foreach (var (f, q, g) in fs) { var b = Bp(x, f, q); for (int i = 0; i < o.Length; i++) o[i] += (float)(b[i] * g); }
        return o;
    }

    // ------------------------------------------------------------------ effects
    public static float[] Echo(float[] x, double delaySec, double feedback, double mix, double tailSec = 0.6, double lpHz = 5000)
    {
        int d = A.N(delaySec); var o = new float[x.Length + A.N(tailSec)]; Array.Copy(x, o, x.Length); var wet = new float[o.Length]; double lp = 0, k = 1 - Math.Exp(-A.TAU * lpHz / A.SR);
        for (int i = d; i < o.Length; i++) { double src = (i - d < x.Length ? x[i - d] : 0) + wet[i - d] * feedback; lp += k * (src - lp); wet[i] = (float)lp; }
        for (int i = 0; i < o.Length; i++) o[i] += (float)(wet[i] * mix);
        return o;
    }
    /// <summary>Small stereo Freeverb-style reverb. Returns dry + wet with tail.</summary>
    public static St Reverb(St s, double size = 0.6, double mix = 0.2, double damp = 0.4, double tailSec = 1.0)
    {
        int n = s.Len + A.N(tailSec); var outp = new St(n);
        int[] combs = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 }, aps = { 556, 441, 341, 225 };
        double fb = 0.70 + 0.28 * A.Clamp(size, 0, 1), sc = A.SR / 44100.0;
        for (int ch = 0; ch < 2; ch++)
        {
            var src = ch == 0 ? s.L : s.R; var wet = new float[n]; int spread = ch == 0 ? 0 : 23;
            foreach (int c0 in combs)
            {
                int len = (int)((c0 + spread) * sc); var buf = new double[len]; int p = 0; double store = 0;
                for (int i = 0; i < n; i++) { double inp = i < src.Length ? src[i] * 0.03 : 0, y = buf[p]; store = y * (1 - damp) + store * damp; buf[p] = inp + store * fb; wet[i] += (float)y; p = (p + 1) % len; }
            }
            foreach (int a0 in aps)
            {
                int len = (int)((a0 + spread) * sc); var buf = new double[len]; int p = 0;
                for (int i = 0; i < n; i++) { double b = buf[p], inp = wet[i]; wet[i] = (float)(b - inp); buf[p] = inp + b * 0.5; p = (p + 1) % len; }
            }
            var dst = ch == 0 ? outp.L : outp.R;
            for (int i = 0; i < n; i++) dst[i] = (float)((i < src.Length ? src[i] * (1 - mix * 0.5) : 0) + wet[i] * mix * 3);
        }
        return outp;
    }
    public static St Reverb(float[] m, double size = 0.6, double mix = 0.2, double damp = 0.4, double tailSec = 1.0) => Reverb(St.FromMono(m), size, mix, damp, tailSec);
    /// <summary>Variable-rate playback (cubic interpolation): rate(t) is the read speed at output time t.</summary>
    public static float[] Vari(float[] x, Fn rate, double outSec = -1)
    {
        var o = new List<float>(x.Length); double pos = 0; int i = 0; int max = outSec > 0 ? A.N(outSec) : int.MaxValue;
        while (pos < x.Length - 2 && i < max)
        {
            int p = (int)pos; double f = pos - p; float y0 = x[Math.Max(0, p - 1)], y1 = x[p], y2 = x[p + 1], y3 = x[Math.Min(x.Length - 1, p + 2)];
            double c0 = y1, c1 = 0.5 * (y2 - y0), c2 = y0 - 2.5 * y1 + 2 * y2 - 0.5 * y3, c3 = 0.5 * (y3 - y0) + 1.5 * (y1 - y2);
            o.Add((float)(((c3 * f + c2) * f + c1) * f + c0)); pos += Math.Max(0.01, rate((double)i / A.SR)); i++;
        }
        return o.ToArray();
    }
    /// <summary>Windowed-sinc resampler; ratio = output length / input length.</summary>
    public static float[] Resample(float[] x, double ratio, int taps = 32)
    {
        int n = (int)Math.Round(x.Length * ratio); var o = new float[n]; double cutoff = Math.Min(1.0, ratio) * 0.97;
        Parallel.For(0, n, i =>
        {
            double c = i / ratio; int ci = (int)Math.Floor(c); double acc = 0, wsum = 0;
            for (int k = ci - taps + 1; k <= ci + taps; k++)
            {
                if (k < 0 || k >= x.Length) continue; double d = c - k, wd = d / taps;
                double w = 0.42 + 0.5 * Math.Cos(Math.PI * wd) + 0.08 * Math.Cos(2 * Math.PI * wd), sx = d * cutoff;
                double h = (Math.Abs(sx) < 1e-9 ? 1 : Math.Sin(Math.PI * sx) / (Math.PI * sx)) * w; acc += x[k] * h; wsum += h;
            }
            o[i] = (float)(wsum != 0 ? acc / wsum : 0);
        });
        return o;
    }
    public static St Resample(St s, double ratio) => new St(Resample(s.L, ratio), Resample(s.R, ratio));
    public static St Trim(St s, double threshDb = -66, double keepTail = 0.012)
    {
        double th = A.Db(threshDb); int e = s.Len - 1; while (e > 0 && Math.Abs(s.L[e]) < th && Math.Abs(s.R[e]) < th) e--;
        int b = 0; while (b < e && Math.Abs(s.L[b]) < th * 0.5 && Math.Abs(s.R[b]) < th * 0.5) b++;
        b = Math.Max(0, b - 24);
        int n = Math.Min(s.Len, e + 1 + A.N(keepTail)); var o = s.Slice(b, n); double f = Math.Min(0.012, o.Seconds / 4); Fade(o.L, 0.0005, f); Fade(o.R, 0.0005, f); return o;
    }
    /// <summary>Makes a buffer loop seamlessly by cross-fading its tail into its head (output is shorter by xfade).</summary>
    public static float[] LoopXfade(float[] x, double xfadeSec)
    {
        int f = A.N(xfadeSec), n = x.Length - f; var o = new float[n]; Array.Copy(x, o, n);
        for (int i = 0; i < f; i++) { double a = (double)i / f; o[i] = (float)(x[i] * Math.Sqrt(a) + x[n + i] * Math.Sqrt(1 - a)); }
        return o;
    }
    public static St LoopXfade(St s, double xfadeSec) => new St(LoopXfade(s.L, xfadeSec), LoopXfade(s.R, xfadeSec));
    /// <summary>Look-ahead peak limiter (stereo-linked), ceiling in dBFS (sample peak).</summary>
    public static St Limit(St s, double ceilingDb = -1, double lookMs = 3, double relMs = 120)
    {
        int n = s.Len, la = Math.Max(1, (int)(lookMs * A.SR / 1000)); double ceil = A.Db(ceilingDb), rel = Math.Exp(-1.0 / (relMs * A.SR / 1000));
        var need = new double[n];
        for (int i = 0; i < n; i++) { double p = Math.Max(Math.Abs(s.L[i]), Math.Abs(s.R[i])); need[i] = p > ceil ? ceil / p : 1; }
        // gain = min of `need` over [i, i+la], released slowly, then smoothed with a short moving average (window la) which cannot overshoot
        var g = new double[n]; var dq = new int[n]; int head = 0, tail = 0, j = 0; double cur = 1;
        for (int i = 0; i < n; i++)
        {
            while (j < n && j <= i + la) { while (tail > head && need[dq[tail - 1]] >= need[j]) tail--; dq[tail++] = j; j++; }
            while (dq[head] < i) head++;
            double m = need[dq[head]]; cur = m < cur ? m : Math.Min(1, 1 - (1 - cur) * rel); if (cur > m) cur = Math.Min(cur, 1); g[i] = Math.Min(cur, m);
        }
        var o = new St(n); double acc = 0; int win = la;
        for (int i = 0; i < n; i++)
        {
            acc += g[i]; if (i >= win) acc -= g[i - win];
            double sm = Math.Min(g[i], acc / Math.Min(i + 1, win));
            // moving average of a running-minimum signal looks back; combine with the look-ahead minimum to stay safe
            o.L[i] = (float)(s.L[i] * sm); o.R[i] = (float)(s.R[i] * sm);
        }
        return o;
    }
}
