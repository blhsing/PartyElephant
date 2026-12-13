// Music post-production for the YuE2 takes: listening-proxy analysis (levels, balance, tempo, structure, vocal leak),
// loop-point search by self-similarity, and mastering to a loudness target.
using System.Numerics;
using System.Text;

namespace PeAudio;

public sealed class LoopFit
{
    public int Start, End; public double Ratio, Corr, BarsLen; public bool Found;
    public double StartSec => (double)Start / A.SR; public double EndSec => (double)End / A.SR; public double LenSec => EndSec - StartSec;
}

public static partial class Music
{
    // ------------------------------------------------------------------ spectral features
    const int Win = 4096, Hop = 1024, Bands = 32;
    internal static void Fft(Complex[] a)
    {
        int n = a.Length;
        for (int i = 1, j = 0; i < n; i++) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) (a[i], a[j]) = (a[j], a[i]); }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len; var wl = new Complex(Math.Cos(ang), Math.Sin(ang));
            for (int i = 0; i < n; i += len) { var w = Complex.One; for (int k = 0; k < len / 2; k++) { var u = a[i + k]; var v = a[i + k + len / 2] * w; a[i + k] = u + v; a[i + k + len / 2] = u - v; w *= wl; } }
        }
    }
    /// <summary>Log band energies per frame (Bands log-spaced bands 50 Hz .. 10 kHz) and the raw magnitude flux onset curve.</summary>
    internal static (float[][] feat, float[] flux, double[] bandEnergy) Features(float[] mono)
    {
        int frames = Math.Max(1, (mono.Length - Win) / Hop + 1); var feat = new float[frames][]; var flux = new float[frames]; var total = new double[3];
        var window = new double[Win]; for (int i = 0; i < Win; i++) window[i] = 0.5 - 0.5 * Math.Cos(A.TAU * i / Win);
        var edges = new int[Bands + 1]; for (int b = 0; b <= Bands; b++) edges[b] = Math.Max(1, (int)Math.Round(50 * Math.Pow(10000.0 / 50, (double)b / Bands) * Win / A.SR));
        var prevAll = new float[frames][]; var locks = new object();
        Parallel.For(0, frames, () => new Complex[Win], (f, _, buf) =>
        {
            int at = f * Hop; for (int i = 0; i < Win; i++) buf[i] = at + i < mono.Length ? mono[at + i] * window[i] : 0;
            Fft(buf); var v = new float[Bands]; var mag = new float[Win / 2]; double lo = 0, mid = 0, hi = 0;
            for (int k = 1; k < Win / 2; k++) { double m2 = buf[k].Real * buf[k].Real + buf[k].Imaginary * buf[k].Imaginary; mag[k] = (float)Math.Sqrt(m2); double hz = (double)k * A.SR / Win; if (hz < 200) lo += m2; else if (hz < 4000) mid += m2; else hi += m2; }
            for (int b = 0; b < Bands; b++) { double e = 0; int k0 = edges[b], k1 = Math.Max(k0 + 1, edges[b + 1]); for (int k = k0; k < k1 && k < Win / 2; k++) e += mag[k] * mag[k]; v[b] = (float)Math.Log(1 + 2000 * e / (k1 - k0) / Win); }
            feat[f] = v; prevAll[f] = mag; lock (locks) { total[0] += lo; total[1] += mid; total[2] += hi; }
            return buf;
        }, _ => { });
        for (int f = 1; f < frames; f++) { double s = 0; var a = prevAll[f - 1]; var b = prevAll[f]; for (int k = 1; k < Win / 2; k++) { double d = Math.Log(1 + 50 * b[k]) - Math.Log(1 + 50 * a[k]); if (d > 0) s += d; } flux[f] = (float)s; }
        return (feat, flux, total);
    }

    /// <summary>Tempo (BPM) from the autocorrelation of the onset curve; searched within ±tol of hint when a hint is given.</summary>
    public static (double bpm, double strength) Tempo(float[] flux, double hint = 0, double tol = 0.08)
    {
        double fps = (double)A.SR / Hop; int n = flux.Length; double mean = flux.Average(); var x = flux.Select(v => v - mean).ToArray();
        double lo = hint > 0 ? hint * (1 - tol) : 70, hi = hint > 0 ? hint * (1 + tol) : 190, best = 0, bestBpm = hint; double e0 = 0; foreach (var v in x) e0 += v * v;
        for (double bpm = lo; bpm <= hi; bpm += 0.05)
        {
            double lag = 60.0 / bpm * fps * 4, acc = 0; int cnt = 0;   // correlate at one bar (4 beats) for a sharper peak
            for (int i = 0; i + lag + 1 < n; i++) { double p = i + lag; int p0 = (int)p; double fr = p - p0; acc += x[i] * (x[p0] * (1 - fr) + x[p0 + 1] * fr); cnt++; }
            double val = cnt > 0 ? acc / Math.Max(1e-9, e0) * n / cnt : 0; if (val > best) { best = val; bestBpm = bpm; }
        }
        return (bestBpm, best);
    }

    /// <summary>Finds loop points: a start and an end such that what follows the end sounds like what follows the start.</summary>
    public static LoopFit FindLoop(St s, double bpmHint, double minLenSec, double maxStartSec, double minStartSec = 0, StringBuilder log = null)
    {
        var mono = s.Mono(); var (feat, flux, _) = Features(mono); int n = feat.Length; double fps = (double)A.SR / Hop;
        var (bpm, tstr) = Tempo(flux, bpmHint); double barFrames = 4 * 60.0 / bpm * fps;
        int pre = (int)(1.0 * fps), post = (int)(3.5 * fps), minLen = (int)(minLenSec * fps);
        // reference distance between unrelated frames
        var rr = new Rng("loopref"); double refD = 0; for (int k = 0; k < 4000; k++) refD += Dist(feat[rr.Int(n)], feat[rr.Int(n)]); refD /= 4000;
        var fit = new LoopFit(); double bestCost = double.MaxValue; object lk = new();
        int iMin = Math.Max(pre, (int)(minStartSec * fps)), iMax = (int)Math.Min(maxStartSec * fps, n - minLen - post);
        Parallel.For(minLen, Math.Max(minLen, n - pre - post), lag =>
        {
            int cnt = n - lag; var d = new double[cnt + 1];
            for (int i = 0; i < cnt; i++) d[i + 1] = d[i] + Dist(feat[i], feat[i + lag]);
            for (int i = iMin; i <= iMax && i + lag + post < n; i++)
            {
                double mean = (d[i + post] - d[i - pre]) / (pre + post), ratio = mean / refD;
                double bars = lag / barFrames, off = Math.Abs(bars - Math.Round(bars)), off4 = Math.Abs(bars / 4 - Math.Round(bars / 4)) * 4;
                double cost = ratio + 0.25 * off + 0.03 * Math.Min(1, off4) + 0.12 * (1 - (double)lag / n) + 0.02 * (double)i / n;
                if (cost < bestCost) lock (lk) { if (cost < bestCost) { bestCost = cost; fit.Start = i; fit.End = i + lag; fit.Ratio = ratio; fit.BarsLen = bars; fit.Found = true; } }
            }
        });
        if (!fit.Found) return fit;
        // move the seam onto the strongest onset within half a beat (both ends together), then align at sample level
        int beat = (int)(barFrames / 4), bestShift = 0; double bestOn = -1;
        for (int sft = -beat / 2; sft <= beat / 2; sft++) { int a = fit.Start + sft, b = fit.End + sft; if (a < 2 || b + 2 >= n) continue; double on = flux[a + 2] + flux[b + 2]; if (on > bestOn) { bestOn = on; bestShift = sft; } }
        int s0 = (fit.Start + bestShift) * Hop + Win / 2 - (int)(0.012 * A.SR), s1 = (fit.End + bestShift) * Hop + Win / 2 - (int)(0.012 * A.SR);
        var lp = D.Lp(mono, 1500); int w = (int)(0.6 * A.SR), range = Hop * 2; double bestC = -2; int bestDelta = 0;
        for (int delta = -range; delta <= range; delta += 2)
        {
            double ab = 0, aa = 0, bb = 0; int a0 = s0 - w / 3, b0 = s1 + delta - w / 3; if (a0 < 0 || b0 < 0 || b0 + w >= lp.Length) continue;
            for (int k = 0; k < w; k += 3) { double a = lp[a0 + k], b = lp[b0 + k]; ab += a * b; aa += a * a; bb += b * b; }
            double c = ab / Math.Sqrt(aa * bb + 1e-12); if (c > bestC) { bestC = c; bestDelta = delta; }
        }
        fit.Start = Math.Max(0, s0); fit.End = Math.Min(s.Len, s1 + bestDelta); fit.Corr = bestC; fit.BarsLen = (fit.End - fit.Start) / (double)A.SR / (240.0 / bpm);
        log?.Append($"tempo {bpm:F1} BPM (strength {tstr:F2}); loop {fit.StartSec:F2}s -> {fit.EndSec:F2}s = {fit.LenSec:F1}s ({fit.BarsLen:F2} bars), spectral mismatch {fit.Ratio:F2} (0 same .. 1 unrelated), seam corr {fit.Corr:F2}");
        return fit;
    }
    internal static double Dist(float[] a, float[] b) { double s = 0; for (int i = 0; i < a.Length; i++) { double d = a[i] - b[i]; s += d * d; } return s; }

    /// <summary>Renders [0, End) so that jumping from the end back to Start is continuous (short cross-fade into the pre-start audio).</summary>
    public static St RenderLoop(St s, LoopFit fit, double xfadeSec = 0.05)
    {
        int f = Math.Min(A.N(xfadeSec), fit.Start); var o = s.Slice(0, fit.End);
        for (int k = 0; k < f; k++)
        {
            double a = (double)(k + 1) / (f + 1); int dst = fit.End - f + k, src = fit.Start - f + k;
            o.L[dst] = (float)(s.L[dst] * (1 - a) + s.L[src] * a); o.R[dst] = (float)(s.R[dst] * (1 - a) + s.R[src] * a);
        }
        return o;
    }

    public static double BpmFromAbc(string abcPath)
    {
        if (abcPath == null || !File.Exists(abcPath)) return 0;
        foreach (var line in File.ReadLines(abcPath)) if (line.StartsWith("Q:")) { int eq = line.IndexOf('='); if (eq > 0 && double.TryParse(line[(eq + 1)..].Trim(), out double q)) return q; }
        return 0;
    }

    // ------------------------------------------------------------------ candidate report
    public static string Analyze(string path, string abcPath, string vocalsPath, bool loop, out LoopFit fit, out double score)
    {
        var s = Io.Decode(path); var lv = Meter.Measure(s); var mono = s.Mono(); var (feat, flux, be) = Features(mono); double tot = be.Sum() + 1e-12;
        double th = A.Db(-50); int head = 0; while (head < mono.Length && Math.Abs(mono[head]) < th) head++; int tail = mono.Length - 1; while (tail > 0 && Math.Abs(mono[tail]) < th) tail--;
        double bpmHint = BpmFromAbc(abcPath); var (bpm, tstr) = Tempo(flux, bpmHint);
        var st = Meter.ShortTerm(s); int third = Math.Max(1, st.Length / 3); double early = st.Take(third).Average(), late = st.Skip(st.Length - third).Take(third).Average();
        double dip = st.Length > 6 ? st.Skip(2).Take(st.Length - 4).Min() - lv.Lufs : 0;
        double fps = (double)A.SR / Hop, fm = flux.Average(); int onsets = 0; for (int i = 1; i < flux.Length - 1; i++) if (flux[i] > fm * 1.6 && flux[i] >= flux[i - 1] && flux[i] > flux[i + 1]) onsets++;
        var sb = new StringBuilder();
        sb.AppendLine($"{Path.GetFileName(path)}: {s.Seconds:F1}s  {lv}");
        sb.AppendLine($"    silence head {head / (double)A.SR:F2}s tail {(mono.Length - 1 - tail) / (double)A.SR:F2}s | balance low {be[0] / tot * 100:F0}% mid {be[1] / tot * 100:F0}% high {be[2] / tot * 100:F0}% | onsets {onsets / s.Seconds:F1}/s | tempo {bpm:F1} BPM (plan {bpmHint:F0}, strength {tstr:F2})");
        sb.AppendLine($"    short-term loudness: first third {early:F1}, last third {late:F1} LUFS (trend {late - early:+0.0;-0.0}), deepest dip {dip:F1} LU below average");
        score = 0; fit = null;
        // vocal leak: share of the separated vocal stem in the mix
        if (vocalsPath != null && File.Exists(vocalsPath))
        {
            var v = Io.Decode(vocalsPath); double rv = Math.Sqrt((Math.Pow(D.Rms(v.L), 2) + Math.Pow(D.Rms(v.R), 2)) / 2), rm = Math.Sqrt((Math.Pow(D.Rms(s.L), 2) + Math.Pow(D.Rms(s.R), 2)) / 2);
            double rel = A.ToDb(rv / Math.Max(rm, 1e-9)); int blk = A.SR / 2, act = 0, blocks = 0;
            for (int at = 0; at + blk <= Math.Min(v.Len, s.Len); at += blk, blocks++) { double ev = 0, em = 0; for (int i = at; i < at + blk; i++) { ev += v.L[i] * v.L[i]; em += s.L[i] * s.L[i]; } if (ev > em * 0.1 && ev / blk > 1e-5) act++; }
            sb.AppendLine($"    vocal stem: {rel:F1} dB relative to the mix, prominent in {100.0 * act / Math.Max(1, blocks):F0}% of half-second blocks{(rel > -12 ? "   <-- likely voices" : "")}");
            score -= Math.Max(0, rel + 16) * 0.5;
        }
        else sb.AppendLine("    vocal stem: not available (take was made without stems)");
        if (loop)
        {
            var log = new StringBuilder(); fit = FindLoop(s, bpmHint, Math.Min(Math.Max(24, s.Seconds * 0.45), s.Seconds - 12), s.Seconds * 0.4, 0, log); sb.AppendLine("    " + log);
            score += 10 * (1 - fit.Ratio) + 2 * Math.Max(0, fit.Corr) + Math.Min(4, fit.LenSec / 20);
        }
        score += -Math.Abs(dip + 6) * 0.1 - lv.ClipRuns * 0.01 + Math.Min(2, tstr * 4);
        sb.AppendLine($"    proxy score {score:F2}");
        return sb.ToString();
    }

    /// <summary>High-pass, loudness-normalise and limit. Returns the mastered audio.</summary>
    public static St Master(St s, double targetLufs = -16, double ceilingDb = -1.5)
    {
        var x = D.Each(s, c => D.Hp(c, 28));
        for (int pass = 0; pass < 3; pass++) { double l = Meter.Lufs(x); x.Gain(A.Db(targetLufs - l)); x = D.Limit(x, ceilingDb); if (Math.Abs(Meter.Lufs(x) - targetLufs) < 0.15) break; }
        return x;
    }
}
