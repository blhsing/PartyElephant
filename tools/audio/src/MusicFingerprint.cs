// Listening proxies for music takes, since nobody can listen while they are produced: tempo (and how steady it is), key,
// loudness and its trend, quiet stretches, clipping, head/tail silence, loop-seam quality, a spectral fingerprint and the distance
// of that fingerprint to every other track (so takes can be picked for diversity, not only for quality).
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PeAudio;

public static partial class Music
{
    public sealed class Fp
    {
        public string Name = ""; public double Seconds, Lufs, TruePeak, Lra; public int ClipRuns;
        public double SilHead, SilTail, LongestQuiet, Bpm, BpmStrength, BpmFirst, BpmSecond, Centroid, OnsetRate, Trend, Dip;
        public string Key = ""; public double KeyConf; public double[] Bands = new double[32]; public double[] Chroma = new double[12];
        public bool Loop; public double LoopMismatch, LoopCorr, LoopLen, LoopStart, LoopEnd, LoopBars;
        public double Score;   // composite quality score (higher = better), see Quality()
        public string NearestId = ""; public double NearestDist, NearestBpmRatio; public string NearestKey = "";
        public List<string> Flags = new();
    }

    static readonly double[] MajorProfile = { 6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88 };
    static readonly double[] MinorProfile = { 6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17 };
    static readonly string[] PitchNames = { "C", "C#", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B" };

    static double Corr(double[] a, double[] b)
    {
        double ma = a.Average(), mb = b.Average(), ab = 0, aa = 0, bb = 0;
        for (int i = 0; i < a.Length; i++) { double x = a[i] - ma, y = b[i] - mb; ab += x * y; aa += x * x; bb += y * y; }
        return ab / Math.Sqrt(aa * bb + 1e-12);
    }

    public static Fp Fingerprint(string name, St s, double bpmHint, bool loop)
    {
        var f = new Fp { Name = name, Seconds = s.Seconds, Loop = loop }; var lv = Meter.Measure(s);
        f.Lufs = lv.Lufs; f.TruePeak = lv.TruePeakDb; f.Lra = lv.Lra; f.ClipRuns = lv.ClipRuns;
        var mono = s.Mono(); var (feat, flux, be) = Features(mono); double tot = be.Sum() + 1e-12;
        double th = A.Db(-50); int head = 0; while (head < mono.Length && Math.Abs(mono[head]) < th) head++; int tail = mono.Length - 1; while (tail > 0 && Math.Abs(mono[tail]) < th) tail--;
        f.SilHead = head / (double)A.SR; f.SilTail = (mono.Length - 1 - tail) / (double)A.SR;
        var mom = Meter.ShortTerm(s, 0.4, 0.2); int run = 0, best = 0; foreach (var m in mom) { if (m < -45) { run++; best = Math.Max(best, run); } else run = 0; }
        f.LongestQuiet = best * 0.2;
        (f.Bpm, f.BpmStrength) = Tempo(flux, bpmHint);
        int half = flux.Length / 2; f.BpmFirst = Tempo(flux[..half], f.Bpm, 0.06).bpm; f.BpmSecond = Tempo(flux[half..], f.Bpm, 0.06).bpm;
        var st = Meter.ShortTerm(s); int third = Math.Max(1, st.Length / 3);
        f.Trend = st.Length > 3 ? st.Skip(st.Length - third).Take(third).Average() - st.Take(third).Average() : 0;
        f.Dip = st.Length > 6 ? st.Skip(2).Take(st.Length - 4).Min() - lv.Lufs : 0;
        double fm = flux.Average(); int onsets = 0; for (int i = 1; i < flux.Length - 1; i++) if (flux[i] > fm * 1.6 && flux[i] >= flux[i - 1] && flux[i] > flux[i + 1]) onsets++;
        f.OnsetRate = onsets / s.Seconds;
        // mean band profile (log energy per band), spectral shape = profile minus its own mean
        for (int b = 0; b < 32; b++) f.Bands[b] = feat.Average(v => v[b]);
        double mean = f.Bands.Average(); for (int b = 0; b < 32; b++) f.Bands[b] -= mean;
        // chroma and centroid from a sample of frames
        const int W = 4096; var win = new double[W]; for (int i = 0; i < W; i++) win[i] = 0.5 - 0.5 * Math.Cos(A.TAU * i / W);
        var chroma = new double[12]; double cs = 0, cw = 0; var buf = new Complex[W]; int frames = Math.Max(1, (mono.Length - W) / (4 * 1024));
        for (int fr = 0; fr < frames; fr++)
        {
            int at = fr * 4 * 1024; if (at + W > mono.Length) break;
            for (int i = 0; i < W; i++) buf[i] = mono[at + i] * win[i];
            Fft(buf);
            for (int k = 2; k < W / 2; k++)
            {
                double hz = (double)k * A.SR / W, mag = buf[k].Magnitude; if (hz > 10000) break;
                cs += hz * mag; cw += mag;
                if (hz >= 80 && hz <= 2000) { double midi = 69 + 12 * Math.Log2(hz / 440); int pc = ((int)Math.Round(midi) % 12 + 12) % 12; chroma[pc] += mag * mag; }
            }
        }
        f.Centroid = cw > 0 ? cs / cw : 0; f.Chroma = chroma.Select(v => Math.Sqrt(v)).ToArray();
        double bestK = -2; string keyName = "";
        for (int r = 0; r < 12; r++)
            foreach (var (prof, nm) in new[] { (MajorProfile, "major"), (MinorProfile, "minor") })
            {
                var rot = new double[12]; for (int i = 0; i < 12; i++) rot[i] = prof[((i - r) % 12 + 12) % 12];
                double c = Corr(f.Chroma, rot); if (c > bestK) { bestK = c; keyName = $"{PitchNames[r]} {nm}"; }
            }
        f.Key = keyName; f.KeyConf = bestK;
        if (loop)
        {
            var fit = FindLoop(s, bpmHint, Math.Min(Math.Max(24, s.Seconds * 0.45), s.Seconds - 12), s.Seconds * 0.4, 0, null);
            f.LoopMismatch = fit.Ratio; f.LoopCorr = fit.Corr; f.LoopLen = fit.LenSec; f.LoopStart = fit.StartSec; f.LoopEnd = fit.EndSec; f.LoopBars = fit.BarsLen;
        }
        f.Score = Quality(f); f.Flags = Flags(f);
        return f;
    }

    /// <summary>One number for picking among takes of the same job: loop-ability, steady tempo and level, no clipping, no holes.</summary>
    public static double Quality(Fp f)
    {
        double s = 0;
        if (f.Loop) s += 10 * (1 - Math.Min(1, f.LoopMismatch)) + 2 * Math.Max(0, f.LoopCorr) + Math.Min(4, f.LoopLen / 20);
        s += Math.Min(2, f.BpmStrength * 4);
        s -= Math.Abs(f.BpmFirst - f.BpmSecond) / Math.Max(1, f.Bpm) * 20;     // tempo drift between halves (0.05 = -1)
        s -= Math.Abs(f.Dip + 6) * 0.1 + f.ClipRuns * 0.01 + f.LongestQuiet * 0.5 + Math.Abs(f.Trend) * 0.15;
        return s;
    }

    public static List<string> Flags(Fp f)
    {
        var l = new List<string>();
        if (f.ClipRuns > 20) l.Add($"clipping ({f.ClipRuns} runs)");
        if (f.LongestQuiet >= 1.0) l.Add($"quiet stretch {f.LongestQuiet:F1} s");
        if (f.SilTail > 1.5) l.Add($"silent tail {f.SilTail:F1} s");
        if (Math.Abs(f.BpmFirst - f.BpmSecond) / Math.Max(1, f.Bpm) > 0.03) l.Add("tempo drifts between halves");
        if (f.Loop && f.LoopMismatch > 0.35) l.Add($"weak loop join ({f.LoopMismatch:F2})");
        if (Math.Abs(f.Trend) > 3) l.Add($"loudness trend {f.Trend:+0.0;-0.0} LU");
        return l;
    }

    /// <summary>Spectral-shape distance (RMS difference of the mean band profiles, log units): ~0.1 near-identical sound, &gt;0.5 clearly different.</summary>
    public static double SpectralDistance(Fp a, Fp b) { double s = 0; for (int i = 0; i < 32; i++) { double d = a.Bands[i] - b.Bands[i]; s += d * d; } return Math.Sqrt(s / 32); }

    public static void FillNearest(Fp f, IEnumerable<Fp> others)
    {
        double best = double.MaxValue; Fp? nb = null;
        foreach (var o in others) { if (o.Name == f.Name) continue; double d = SpectralDistance(f, o); if (d < best) { best = d; nb = o; } }
        if (nb != null) { f.NearestId = nb.Name; f.NearestDist = best; f.NearestBpmRatio = f.Bpm / Math.Max(1, nb.Bpm); f.NearestKey = nb.Key; }
    }

    public static JsonObject ToJson(Fp f) => new()
    {
        ["name"] = f.Name, ["seconds"] = Math.Round(f.Seconds, 2), ["lufs"] = Math.Round(f.Lufs, 1), ["true_peak_db"] = Math.Round(f.TruePeak, 1), ["lra"] = Math.Round(f.Lra, 1), ["clip_runs"] = f.ClipRuns,
        ["silence_head_s"] = Math.Round(f.SilHead, 2), ["silence_tail_s"] = Math.Round(f.SilTail, 2), ["longest_quiet_s"] = Math.Round(f.LongestQuiet, 1),
        ["bpm"] = Math.Round(f.Bpm, 1), ["bpm_strength"] = Math.Round(f.BpmStrength, 2), ["bpm_first_half"] = Math.Round(f.BpmFirst, 1), ["bpm_second_half"] = Math.Round(f.BpmSecond, 1),
        ["key"] = f.Key, ["key_confidence"] = Math.Round(f.KeyConf, 2), ["centroid_hz"] = Math.Round(f.Centroid), ["onsets_per_s"] = Math.Round(f.OnsetRate, 1),
        ["trend_lu"] = Math.Round(f.Trend, 1), ["dip_lu"] = Math.Round(f.Dip, 1), ["loop"] = f.Loop,
        ["loop_mismatch"] = Math.Round(f.LoopMismatch, 3), ["loop_seam_corr"] = Math.Round(f.LoopCorr, 3), ["loop_len_s"] = Math.Round(f.LoopLen, 1), ["loop_start_s"] = Math.Round(f.LoopStart, 2), ["loop_end_s"] = Math.Round(f.LoopEnd, 2), ["loop_bars"] = Math.Round(f.LoopBars, 1),
        ["score"] = Math.Round(f.Score, 2), ["nearest"] = f.NearestId, ["nearest_dist"] = Math.Round(f.NearestDist, 3), ["nearest_bpm_ratio"] = Math.Round(f.NearestBpmRatio, 2), ["nearest_key"] = f.NearestKey,
        ["flags"] = new JsonArray(f.Flags.Select(x => (JsonNode)x).ToArray()),
        ["bands"] = new JsonArray(f.Bands.Select(x => (JsonNode)Math.Round(x, 3)).ToArray()),
    };
}
