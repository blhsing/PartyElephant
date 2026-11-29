// Loudness and level measurement: ITU-R BS.1770 integrated loudness (K-weighting, gated), short-term curve,
// sample peak, 4x-oversampled true peak, clipping runs.
namespace PeAudio;

public sealed class Levels
{
    public double Lufs, PeakDb, TruePeakDb, RmsDb, Lra, Seconds; public int ClipRuns;
    public override string ToString() => $"{Lufs,6:F1} LUFS  peak {PeakDb,6:F1} dBFS  TP {TruePeakDb,6:F1}  LRA {Lra,4:F1}  clip {ClipRuns}";
}

public static class Meter
{
    static float[] KWeight(float[] x, int sr)
    {   // stage 1: high shelf +4 dB @ ~1.68 kHz, stage 2: high-pass @ 38 Hz (BS.1770 analog prototypes, re-derived for the sample rate)
        double f0 = 1681.974450955533, G = 3.999843853973347, Q = 0.7071752369554196;
        double K = Math.Tan(Math.PI * f0 / sr), Vh = Math.Pow(10, G / 20), Vb = Math.Pow(Vh, 0.4996667741545416), a0 = 1 + K / Q + K * K;
        double b0 = (Vh + Vb * K / Q + K * K) / a0, b1 = 2 * (K * K - Vh) / a0, b2 = (Vh - Vb * K / Q + K * K) / a0, a1 = 2 * (K * K - 1) / a0, a2 = (1 - K / Q + K * K) / a0;
        var y = new float[x.Length]; double z1 = 0, z2 = 0;
        for (int i = 0; i < x.Length; i++) { double v = x[i], o = b0 * v + z1; z1 = b1 * v - a1 * o + z2; z2 = b2 * v - a2 * o; y[i] = (float)o; }
        f0 = 38.13547087602444; Q = 0.5003270373238773; K = Math.Tan(Math.PI * f0 / sr); a0 = 1 + K / Q + K * K;
        a1 = 2 * (K * K - 1) / a0; a2 = (1 - K / Q + K * K) / a0; z1 = z2 = 0;
        for (int i = 0; i < y.Length; i++) { double v = y[i], o = v + z1; z1 = -2 * v - a1 * o + z2; z2 = v - a2 * o; y[i] = (float)o; }
        return y;
    }

    /// <summary>Mean-square energy of K-weighted L+R in blocks of blockSec with the given hop.</summary>
    static List<double> Blocks(St s, double blockSec, double hopSec, int sr)
    {
        var l = KWeight(s.L, sr); var r = KWeight(s.R, sr); int bl = (int)(blockSec * sr), hop = (int)(hopSec * sr); var res = new List<double>();
        if (s.Len < bl) { double e = 0; for (int i = 0; i < s.Len; i++) e += l[i] * l[i] + r[i] * r[i]; res.Add(e / Math.Max(1, s.Len)); return res; }
        var cum = new double[s.Len + 1]; for (int i = 0; i < s.Len; i++) cum[i + 1] = cum[i] + l[i] * l[i] + r[i] * r[i];
        for (int at = 0; at + bl <= s.Len; at += hop) res.Add((cum[at + bl] - cum[at]) / bl);
        return res;
    }
    static double L(double ms) => -0.691 + 10 * Math.Log10(Math.Max(ms, 1e-12));

    /// <summary>Loudness of the loudest window (K-weighted). Short sounds are measured over their own length (at least 0.12 s),
    /// so a click and a long cheer can be levelled against each other the way they are heard.</summary>
    public static double EventLoudness(St s, double win = 0.4)
    {
        double w = Math.Min(win, Math.Max(0.12, s.Seconds)); var x = s;
        if (s.Seconds < w) { x = new St(A.N(w)); Array.Copy(s.L, x.L, s.Len); Array.Copy(s.R, x.R, s.Len); }
        return Blocks(x, w, 0.02, A.SR).Select(L).Max();
    }

    public static double Lufs(St s, int sr = A.SR)
    {
        var b = Blocks(s, 0.4, 0.1, sr); var abs = b.Where(e => L(e) > -70).ToList(); if (abs.Count == 0) return -70;
        double rel = L(abs.Average()) - 10; var g = abs.Where(e => L(e) > rel).ToList(); return g.Count == 0 ? -70 : L(g.Average());
    }
    /// <summary>Short-term (3 s window, 1 s hop) loudness values.</summary>
    public static double[] ShortTerm(St s, double win = 3, double hop = 1) => Blocks(s, win, hop, A.SR).Select(L).ToArray();
    /// <summary>Loudness range: 95th minus 10th percentile of gated short-term loudness (EBU 3342 style).</summary>
    public static double Lra(St s)
    {
        var st = Blocks(s, 3, 1, A.SR); var abs = st.Where(e => L(e) > -70).ToList(); if (abs.Count < 4) return 0;
        double rel = L(abs.Average()) - 20; var g = abs.Where(e => L(e) > rel).Select(L).OrderBy(v => v).ToList(); if (g.Count < 4) return 0;
        return g[(int)(0.95 * (g.Count - 1))] - g[(int)(0.10 * (g.Count - 1))];
    }
    public static double TruePeak(float[] x)
    {   // 4x oversampling with a short windowed-sinc interpolator
        const int T = 12; double peak = 0; var h = new double[3][];
        for (int ph = 1; ph <= 3; ph++) { h[ph - 1] = new double[2 * T]; for (int k = -T + 1; k <= T; k++) { double d = k - ph / 4.0, w = 0.5 + 0.5 * Math.Cos(Math.PI * d / T); h[ph - 1][k + T - 1] = Math.Sin(Math.PI * d) / (Math.PI * d) * w; } }
        for (int i = 0; i < x.Length; i++)
        {
            double a = Math.Abs(x[i]); if (a > peak) peak = a;
            if (a < 0.25 * peak) continue;   // inter-sample peaks only matter near sample peaks
            for (int ph = 0; ph < 3; ph++) { double acc = 0; for (int k = -T + 1; k <= T; k++) { int j = i + k; if (j >= 0 && j < x.Length) acc += x[j] * h[ph][k + T - 1]; } acc = Math.Abs(acc); if (acc > peak) peak = acc; }
        }
        return peak;
    }
    public static int ClipRuns(float[] x, double level = 0.999, int minRun = 3)
    {
        int runs = 0, run = 0; foreach (var v in x) { if (Math.Abs(v) >= level) run++; else { if (run >= minRun) runs++; run = 0; } }
        return runs + (run >= minRun ? 1 : 0);
    }
    public static Levels Measure(St s)
    {
        double rms = Math.Sqrt((D.Rms(s.L) * D.Rms(s.L) + D.Rms(s.R) * D.Rms(s.R)) / 2);
        return new Levels { Lufs = Lufs(s), PeakDb = A.ToDb(s.Peak()), TruePeakDb = A.ToDb(Math.Max(TruePeak(s.L), TruePeak(s.R))), RmsDb = A.ToDb(rms), Lra = Lra(s), Seconds = s.Seconds, ClipRuns = ClipRuns(s.L) + ClipRuns(s.R) };
    }
}
