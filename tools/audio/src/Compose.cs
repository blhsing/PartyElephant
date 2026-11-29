// Synthesized stand-in music loops ("toy orchestra"): original little pieces written as note strings and rendered with the
// instruments in Inst.cs. They fill a track id until a YuE2 take is chosen for it in music/tracks.json (then they stay
// available as <id>_synth). Every loop is rendered with its reverb tail folded back onto its start, so it loops from 0.
using System.Globalization;

namespace PeAudio;

public static class Compose
{
    public sealed record Piece(string Id, string Desc, double Bpm, int Beats, Func<Rng, St> Build);
    public static readonly List<Piece> All = new()
    {
        new("practice", "Practice: light marimba and glockenspiel loop", 104, 64, Practice),
        new("elephant", "White elephant: cozy bells, soft pad and sleigh bells", 92, 64, Elephant),
        new("ranking", "Ranking reveal: ticking suspense with timpani and a rising roll", 120, 64, Ranking),
        new("podium", "Podium celebration: brass march with snare and cymbals", 132, 64, Podium),
    };

    static int Midi(string n)
    {
        if (n == "x") return 60;
        int sem = "c d ef g a b".IndexOf(n[0]); int i = 1; if (i < n.Length && n[i] == '#') { sem++; i++; } else if (i < n.Length && n[i] == 'b') { sem--; i++; }
        return 12 * (int.Parse(n[i..], CultureInfo.InvariantCulture) + 1) + sem;
    }
    /// <summary>Plays a note string ("c4:1 e4+g4:.5 r:.5 |", lengths in beats) starting at beat0. swing delays off-beat eighths (in beats).</summary>
    static void Play(St mix, double bpm, double beat0, string notes, Func<double, double, float[]> inst, double gain = 1, double pan = 0, double swing = 0, double transpose = 0)
    {
        double beat = beat0, spb = 60 / bpm;
        foreach (var tok in notes.Split(new[] { ' ', '|', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var p = tok.Split(':'); double len = double.Parse(p[1], CultureInfo.InvariantCulture);
            if (p[0] != "r")
            {
                double t = beat, frac = t - Math.Floor(t); if (swing > 0 && Math.Abs(frac - 0.5) < 1e-6) t += swing;
                foreach (var nn in p[0].Split('+')) mix.AddMono(inst(Midi(nn) + transpose, len * spb), t * spb, gain, pan);
            }
            beat += len;
        }
        if (Math.Abs((beat - beat0) % 4) > 1e-6) throw new FormatException($"note string does not fill whole bars ({beat - beat0} beats): {notes[..Math.Min(40, notes.Length)]}...");
    }
    static string Rep(string s, int n) => string.Join(" ", Enumerable.Repeat(s, n));
    /// <summary>Adds reverb, then folds everything past the loop length back onto the start: the result loops seamlessly from 0.</summary>
    static St Finish(St dry, double bpm, int beats, double size, double mix)
    {
        var wet = D.Reverb(dry, size, mix, 0.45, 1.6); int n = (int)Math.Round(beats * 60 / bpm * A.SR); var o = new St(n);
        for (int i = 0; i < wet.Len; i++) { o.L[i % n] += wet.L[i]; o.R[i % n] += wet.R[i]; }
        return o;
    }
    static float[] Pad(double midi, double sec)
    {
        double f = A.Mtof(midi); var x = D.Mix(D.Osc(sec, A.Const(f), Wave.Tri), D.Gain(D.Osc(sec, A.Const(f * 1.004), Wave.Tri), 0.7), D.Gain(D.Osc(sec, A.Const(f * 2), Wave.Sine), 0.2));
        return D.Gain(D.Env(D.Lp(x, 1800), A.Ahr(Math.Min(0.25, sec * 0.3), Math.Max(0.01, sec * 0.5), Math.Min(0.5, sec * 0.3))), 0.3);
    }
    static float[] Shaker(Rng r, double len = 0.06) => D.Hp(D.Noise(len, r, A.Perc(0.004, len)), 6500);
    static float[] Sleigh(Rng r) => D.Mix(D.Hp(D.Noise(0.11, r, A.Perc(0.002, 0.11)), 7000), D.Modal(0.16, (4350, 0.25, 0.14), (5720, 0.22, 0.12), (7140, 0.18, 0.1), (8830, 0.12, 0.08)));
    static float[] Brush(Rng r) => D.Bp(D.Noise(0.22, r, A.Ahr(0.03, 0.05, 0.14)), 3200, 0.8);
    static float[] SoftKick() => Inst.Kick(120, 50, 0.22);

    static St Practice(Rng r)
    {
        const double bpm = 104; var s = new St(8);
        string bass = "c2:2 g2:2 | a2:2 e2:2 | f2:2 c3:2 | g2:2 d3:2";
        string comp = "r:.5 e4+g4:.5 r:.5 e4+g4:.5 r:.5 e4+g4:.5 r:.5 e4+g4:.5 | r:.5 e4+a4:.5 r:.5 e4+a4:.5 r:.5 e4+a4:.5 r:.5 e4+a4:.5 | r:.5 f4+a4:.5 r:.5 f4+a4:.5 r:.5 f4+a4:.5 r:.5 f4+a4:.5 | r:.5 d4+g4:.5 r:.5 d4+g4:.5 r:.5 f4+g4:.5 r:.5 f4+g4:.5";
        string melA = "e5:1 g5:1 c6:1.5 b5:.5 | a5:1 c6:1 e5:2 | f5:1 a5:1 c6:1.5 a5:.5 | g5:1 b5:1 d6:2";
        string melB = "e5:.5 g5:.5 c6:1 e6:1.5 d6:.5 | c6:1 a5:1 e5:2 | f5:.5 a5:.5 c6:1 d6:1 c6:1 | b5:1 g5:1 d5:1 g5:1";
        for (int rep = 0; rep < 4; rep++)
        {
            double b0 = rep * 16;
            Play(s, bpm, b0, bass, (m, d) => Inst.Pizz(m, 0.7, rep), 1.7); Play(s, bpm, b0, comp, (m, d) => Inst.Wood(m, 0.3), 0.42, -0.25);
            Play(s, bpm, b0, rep % 2 == 0 ? melA : melB, (m, d) => Inst.Glock(m, 0.8), 0.5, 0.25);
            if (rep >= 2) Play(s, bpm, b0, rep % 2 == 0 ? melA : melB, (m, d) => Inst.Wood(m - 12, 0.4), 0.55, 0.1);
            Play(s, bpm, b0, Rep("x:.5", 32), (m, d) => Shaker(r), 0.1, 0.4); Play(s, bpm, b0, Rep("x:2", 8), (m, d) => SoftKick(), 0.7);
            Play(s, bpm, b0, Rep("r:1 x:1", 8), (m, d) => Inst.Clap(r, 2200), 0.22, -0.3);
        }
        return Finish(s, bpm, 64, 0.45, 0.14);
    }

    static St Elephant(Rng r)
    {
        const double bpm = 92, sw = 0.14; var s = new St(8);
        string bass = "f2:2 a2:2 | d2:2 f2:2 | g2:2 bb2:2 | c2:2 e2:2 | f2:2 a2:2 | bb2:2 d3:2 | g2:2 c2:2 | f2:2 c2:2";
        string pad = "a3+c4+f4:4 | a3+c4+f4:4 | bb3+d4+f4:4 | bb3+c4+e4:4 | a3+c4+f4:4 | bb3+d4+f4:4 | bb3+d4+g4:2 bb3+c4+e4:2 | a3+c4+f4:4";
        string melA = "c5:1.5 a4:.5 c5:1 f5:1 | e5:1.5 d5:.5 f5:2 | d5:1.5 bb4:.5 d5:1 g5:1 | e5:1 g5:1 c5:2 | a5:1.5 g5:.5 f5:1 c5:1 | d5:1 f5:1 bb5:2 | a5:1 g5:1 e5:1 g5:1 | f5:3 r:1";
        string melB = "f5:.5 g5:.5 a5:1 c6:1.5 a5:.5 | f5:1 a5:1 d5:2 | g5:.5 a5:.5 bb5:1 d6:1.5 bb5:.5 | g5:1 e5:1 c5:2 | c6:1.5 a5:.5 f5:1 a5:1 | bb5:1 d6:1 f5:2 | g5:1 bb5:1 e5:1 g5:1 | f5:3 r:1";
        for (int rep = 0; rep < 2; rep++)
        {
            double b0 = rep * 32;
            Play(s, bpm, b0, bass, (m, d) => Inst.Pizz(m, 0.9, rep), 1.8); Play(s, bpm, b0, pad, (m, d) => Pad(m, d), 0.3);
            Play(s, bpm, b0, rep == 0 ? melA : melB, (m, d) => Inst.Bell(m, 1.3), 0.34, 0.2, sw); Play(s, bpm, b0, rep == 0 ? melA : melB, (m, d) => Inst.Glock(m + 12, 0.7), 0.16, -0.3, sw);
            if (rep == 1) Play(s, bpm, b0, melA, (m, d) => Inst.Wood(m - 12, 0.4), 0.3, -0.15, sw);
            Play(s, bpm, b0, Rep("x:1", 32), (m, d) => Sleigh(r), 0.11, 0.35); Play(s, bpm, b0, Rep("r:1 x:1", 16), (m, d) => Brush(r), 0.22, -0.2);
            Play(s, bpm, b0, Rep("x:2", 16), (m, d) => SoftKick(), 0.45);
        }
        return Finish(s, bpm, 64, 0.6, 0.2);
    }

    static St Ranking(Rng r)
    {
        const double bpm = 120; var s = new St(8);
        string ost = "d4:.5 f4:.5 a4:.5 f4:.5 d4:.5 f4:.5 bb4:.5 f4:.5 | d4:.5 f4:.5 a4:.5 f4:.5 d4:.5 f4:.5 c5:.5 a4:.5 | d4:.5 f4:.5 bb4:.5 f4:.5 d4:.5 g4:.5 bb4:.5 g4:.5 | c#4:.5 e4:.5 a4:.5 e4:.5 c#4:.5 e4:.5 g4:.5 e4:.5";
        string timp = "d2:2.5 d2:1.5 | d2:2.5 d2:1.5 | bb1:2.5 bb1:1.5 | a1:2.5 a1:1 a1:.5";
        string swell = "d3+a3:4 | d3+a3:4 | bb2+f3:4 | a2+e3:4";
        for (int rep = 0; rep < 4; rep++)
        {
            double b0 = rep * 16, lvl = 0.6 + 0.13 * rep;
            Play(s, bpm, b0, ost, (m, d) => Inst.Pizz(m, 0.3, rep), 0.75 * lvl, -0.2); Play(s, bpm, b0, timp, (m, d) => Inst.Timpani(m, 0.9), 0.45);
            Play(s, bpm, b0, Rep("x:1", 16), (m, d) => D.Modal(0.09, (rep % 2 == 0 ? 1180 : 990, 1, 0.07), (2400, 0.4, 0.04)), 0.22, 0.3);
            if (rep >= 1) Play(s, bpm, b0, swell, (m, d) => D.Env(Inst.Brass(m, d, 0.6), t => 0.35 + 0.65 * t / d), 0.5 * lvl, 0.1);
            if (rep >= 2) Play(s, bpm, b0, ost, (m, d) => Inst.Wood(m + 12, 0.2), 0.3, 0.3);
            if (rep % 2 == 1)
            {   // snare roll swelling through the last bar of the phrase
                int hits = 32; for (int k = 0; k < hits; k++) s.AddMono(Inst.Snare(r, 0.08), (b0 + 12 + k * 4.0 / hits) * 60 / bpm, 0.08 + 0.4 * k / hits, 0.1);
            }
        }
        return Finish(s, bpm, 64, 0.6, 0.18);
    }

    static St Podium(Rng r)
    {
        const double bpm = 132; var s = new St(8);
        string melA = "g4:.5 g4:.5 c5:1 e5:1 g5:1 | a5:1 g5:1 e5:2 | f5:1 a5:1 g5:1 e5:1 | d5:2 g4:2 | g4:.5 g4:.5 c5:1 e5:1 g5:1 | c6:1.5 b5:.5 a5:2 | g5:1 e5:1 f5:1 d5:1 | c5:3 r:1";
        string melB = "e5:.5 e5:.5 g5:1 c6:1 e6:1 | d6:1 c6:1 a5:2 | f5:.5 f5:.5 a5:1 c6:1 a5:1 | g5:2 b5:2 | e5:.5 e5:.5 g5:1 c6:1 e6:1 | f6:1.5 e6:.5 d6:2 | c6:1 a5:1 b5:1 d6:1 | c6:3 r:1";
        string bass = "c3:2 g2:2 | f2:2 c3:2 | f2:2 c3:2 | g2:2 g2:2 | c3:2 g2:2 | f2:2 f2:2 | g2:2 g2:2 | c3:2 c3:1 g2:1";
        string stab = "r:1 e4+g4:.5 r:.5 r:1 e4+g4:.5 r:.5 | r:1 f4+a4:.5 r:.5 r:1 e4+g4:.5 r:.5 | r:1 f4+a4:.5 r:.5 r:1 e4+g4:.5 r:.5 | r:1 d4+g4:.5 r:.5 r:1 d4+g4:.5 r:.5 | r:1 e4+g4:.5 r:.5 r:1 e4+g4:.5 r:.5 | r:1 f4+a4:.5 r:.5 r:1 f4+a4:.5 r:.5 | r:1 d4+g4:.5 r:.5 r:1 d4+g4:.5 r:.5 | r:1 e4+g4:.5 r:.5 e4+g4:1 r:1";
        string snare = Rep("x:.5 x:.25 x:.25 x:.5 x:.5", 16);
        for (int rep = 0; rep < 2; rep++)
        {
            double b0 = rep * 32;
            Play(s, bpm, b0, rep == 0 ? melA : melB, (m, d) => Inst.Brass(m, d * 0.92, 1.2), 0.85, 0.1); Play(s, bpm, b0, rep == 0 ? melA : melB, (m, d) => Inst.Glock(m + 12, 0.6), 0.3, -0.3);
            Play(s, bpm, b0, bass, (m, d) => Inst.Brass(m, d * 0.8, 0.7), 0.7); Play(s, bpm, b0, bass, (m, d) => Inst.Timpani(m, 0.6), 0.28);
            Play(s, bpm, b0, stab, (m, d) => Inst.Brass(m, d * 0.8, 0.9), 0.38, -0.25);
            Play(s, bpm, b0, snare, (m, d) => Inst.Snare(r, 0.1), 0.26, 0.15); Play(s, bpm, b0, Rep("r:1 x:1", 16), (m, d) => Inst.Snare(r, 0.16), 0.3, 0.15);
            Play(s, bpm, b0, Rep("x:2", 16), (m, d) => Inst.Kick(), 0.5); Play(s, bpm, b0, Rep("r:1 x:1", 16), (m, d) => Inst.Clap(r, 1700), 0.25, -0.3);
            foreach (double at in new[] { 0.0, 16 }) s.AddMono(Inst.Cymbal(r, 2.0), (b0 + at) * 60 / bpm, 0.3, 0.2);
        }
        return Finish(s, bpm, 64, 0.6, 0.18);
    }
}
