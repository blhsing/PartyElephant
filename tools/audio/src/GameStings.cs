// Synthesized one-shot stings for the two Christmas minigames Jingle Pop (balloon battle) and Jingle Rally (racing), played
// by the game on the Music bus next to (never instead of) the loops: ids pop_sting_* and rally_sting_*.
// Written for this project (no YuE2, no samples), same toy-orchestra voices as Extra.cs. Deterministic (seeded by id).
namespace PeAudio;

public static class GameStings
{
    static float[] Sleigh(Rng r) => D.Mix(D.Hp(D.Noise(0.11, r, A.Perc(0.002, 0.11)), 7000), D.Modal(0.16, (4350, 0.25, 0.14), (5720, 0.22, 0.12), (7140, 0.18, 0.1), (8830, 0.12, 0.08)));
    /// <summary>A shake of sleigh bells: many tiny hits swelling in and out.</summary>
    static void Shake(St s, Rng r, double at, double dur, double gain, double pan = 0)
    {
        int n = Math.Max(2, (int)(dur / 0.05));
        for (int i = 0; i < n; i++) s.AddMono(Sleigh(r), at + i * 0.05 + r.Range(0, 0.012), gain * (0.45 + 0.55 * Math.Sin(Math.PI * (i + 0.5) / n)) * r.Range(0.7, 1.0), pan + r.Bi() * 0.25);
    }
    static void Notes(St s, double t0, double unit, (double at, double midi, double len)[] mel, Func<double, double, float[]> inst, double gain, double pan = 0)
    { foreach (var (at, m, len) in mel) s.AddMono(inst(m, len * unit), t0 + at * unit, gain, pan); }
    static float[] Guitar(double midi, double dur) => D.Drive(D.Mix(Inst.Brass(midi, dur, 0.7, 0.0), Inst.Brass(midi + 7, dur, 0.6, 0.0)), 3.5);

    public static readonly List<(string id, string desc, Func<Rng, St> build)> All = new()
    {
        ("pop_sting_pop", "Jingle Pop: balloon pop sting: rubbery pop, confetti glitter and a cheeky two-chord stab", r =>
        {
            var s = new St(A.N(2.1));
            s.AddMono(D.Mix(D.Hp(D.Noise(0.06, r, A.Perc(0.0003, 0.05)), 900), D.Gain(D.Osc(0.14, A.Glide(300, 80, 0.05), Wave.Sine, A.Perc(0.001, 0.11)), 0.9), D.Gain(D.Bp(D.Noise(0.12, r, A.Perc(0.0005, 0.12)), 2600, 0.8), 0.4)), 0, 0.95);
            double[] sp = { 84, 88, 91, 93, 96, 91, 100, 96 };
            for (int i = 0; i < sp.Length; i++) s.AddMono(Inst.Glock(sp[i], 0.5), 0.12 + i * 0.055, 0.5, r.Range(-0.8, 0.8));
            double t0 = 0.62;
            s.AddMono(Inst.Chord(m => Inst.Brass(m, 0.2, 1.2), 67, 71, 74), t0, 0.9); s.AddMono(Inst.Chord(m => Inst.Brass(m, 0.5, 1.3), 72, 76, 79), t0 + 0.2, 1.0);
            s.AddMono(Inst.Chord(m => Inst.Glock(m, 0.9), 84, 88, 91), t0 + 0.2, 0.5); s.AddMono(Inst.Timpani(48, 0.7), t0 + 0.2, 0.7);
            Shake(s, r, t0 + 0.2, 0.5, 0.35);
            return D.Reverb(s, 0.5, 0.18, 0.4, 0.8);
        }),
        ("pop_sting_steal", "Jingle Pop: balloon steal sting: tiptoe pizzicato, slide-whistle swipe and a smug woodblock 'gotcha'", r =>
        {
            var s = new St(A.N(2.3)); double b = 0.12;
            double[] run = { 60, 63, 66, 69, 72 };
            for (int i = 0; i < run.Length; i++) { s.AddMono(Inst.Pizz(run[i], 0.25, i), i * b, 0.85, -0.6 + 0.3 * i); s.AddMono(Inst.Wood(run[i] + 12, 0.12), i * b, 0.35, -0.6 + 0.3 * i); }
            double t1 = run.Length * b + 0.04;
            s.AddMono(Inst.Slide(r, 0.42, t => 520 * Math.Pow(3.6, Math.Pow(t / 0.34, 1.3)), 0.004, 8, 0.05), t1, 0.8);
            double t2 = t1 + 0.46;
            s.AddMono(Inst.Wood(79, 0.3), t2, 0.9, 0.3); s.AddMono(Inst.Wood(74, 0.3), t2 + 0.14, 0.9, -0.2); s.AddMono(Inst.Wood(67, 0.5), t2 + 0.28, 1.0, 0);
            s.AddMono(Inst.Chord(m => Inst.Pizz(m, 0.5, 3), 55, 62, 67), t2 + 0.28, 0.8); s.AddMono(Inst.Chord(m => Inst.Brass(m, 0.3, 0.8), 67, 71, 74), t2 + 0.28, 0.45);
            double[] giggle = { 98, 95, 98, 93, 91 }; for (int i = 0; i < giggle.Length; i++) s.AddMono(Inst.Glock(giggle[i], 0.35), t2 + 0.5 + i * 0.07, 0.35, 0.5 - 0.25 * i);
            return D.Reverb(s, 0.45, 0.15, 0.4, 0.7);
        }),
        ("pop_sting_out", "Jingle Pop: elimination sting: falling brass 'wah wah wah', a slide down and a soft poof", r =>
        {
            var s = new St(A.N(3.0)); double b = 0.26;
            double[] fall = { 67, 66, 65 };
            for (int i = 0; i < fall.Length; i++) s.AddMono(Inst.Brass(fall[i], b * 0.92, 0.45, 0.01), i * b, 0.9, -0.1);
            double t1 = fall.Length * b;
            s.AddMono(D.Env(Inst.Slide(r, 1.0, t => 349 * Math.Pow(0.45, t / 1.0 * 0.9), 0.02, 5.5, 0.1), A.Ahr(0.02, 0.6, 0.35)), t1, 0.9);
            s.AddMono(Inst.Brass(53, 0.9, 0.35, 0.012), t1, 0.35);
            double t2 = t1 + 0.95;
            s.AddMono(D.Mix(D.Lp(D.Noise(0.25, r, A.Perc(0.002, 0.2)), 1400), D.Gain(Inst.Thud(r, 150, 50, 0.3), 0.8)), t2, 0.7);
            s.AddMono(Inst.Pizz(43, 0.5, 2), t2 + 0.3, 0.6); s.AddMono(Inst.Glock(103, 0.4), t2 + 0.1, 0.2, 0.5);
            return D.Reverb(s, 0.5, 0.15, 0.5, 0.8);
        }),
        ("pop_sting_win", "Jingle Pop: victory sting: brass and bells play the first phrase of 'Jingle Bells' (public domain) into a big chord and sleigh-bell shake", r =>
        {
            var s = new St(A.N(4.6)); double u = 0.15;
            (double at, double midi, double len)[] mel = { (0, 76, 1), (1, 76, 1), (2, 76, 2), (4, 76, 1), (5, 76, 1), (6, 76, 2), (8, 76, 1), (9, 79, 1), (10, 72, 1.5), (11.5, 74, 0.5), (12, 76, 5) };
            foreach (var (at, m, len) in mel)
            {
                s.AddMono(Inst.Brass(m, len * u * 0.97, 1.15), at * u, 0.95); s.AddMono(Inst.Glock(m + 12, 0.6), at * u, 0.45, 0.3); s.AddMono(Inst.Brass(m - 12, len * u * 0.97, 0.7), at * u, 0.35, -0.2);
            }
            foreach (double at in new[] { 0.0, 2, 4, 6, 8, 10 }) { s.AddMono(Inst.Snare(r, 0.12), at * u, 0.35); s.AddMono(Inst.Kick(), at * u, 0.5); }
            double t = 12 * u;
            s.AddMono(Inst.Chord(m => Inst.Brass(m, 5 * u, 1.1), 60, 64, 67, 72), t, 0.85); s.AddMono(Inst.Chord(m => Inst.Glock(m, 1.5), 84, 88, 91, 96), t, 0.5);
            s.AddMono(Inst.Timpani(48, 1.6), t, 0.9); s.AddMono(Inst.Cymbal(r, 2.2), t, 0.4, 0.2); Shake(s, r, t, 1.1, 0.5);
            return D.Reverb(s, 0.6, 0.2, 0.4, 1.2);
        }),
        ("rally_sting_lap", "Jingle Rally: lap sting: two bright bell dings, a brass stab and a short sleigh-bell shake", r =>
        {
            var s = new St(A.N(1.9));
            s.AddMono(Inst.Bell(84, 0.8), 0, 0.8, -0.2); s.AddMono(Inst.Bell(91, 1.0), 0.16, 0.9, 0.2); s.AddMono(Inst.Glock(103, 0.6), 0.16, 0.35);
            s.AddMono(Inst.Chord(m => Inst.Brass(m, 0.35, 1.2), 67, 72, 76), 0.32, 0.8); s.AddMono(Inst.Snare(r, 0.1), 0.32, 0.35); s.AddMono(Inst.Timpani(43, 0.5), 0.32, 0.5);
            Shake(s, r, 0.32, 0.45, 0.4);
            return D.Reverb(s, 0.4, 0.15, 0.4, 0.6);
        }),
        ("rally_sting_final_lap", "Jingle Rally: final-lap sting: rising siren sweep, snare roll and three climbing brass stabs with a cymbal", r =>
        {
            var s = new St(A.N(2.9));
            s.AddMono(Inst.Slide(r, 0.7, t => 330 * Math.Pow(3, Math.Pow(t / 0.7, 1.5)), 0.01, 6, 0.04), 0, 0.6);
            for (int i = 0; i < 18; i++) { double t = 0.05 + i * 0.036; s.AddMono(Inst.Snare(r, 0.07), t, 0.15 + 0.5 * i / 17.0); }
            double t0 = 0.75, u = 0.14; double[] root = { 62, 65, 69 };
            for (int i = 0; i < 3; i++) { double len = i == 2 ? 1.5 : 0.11; s.AddMono(Inst.Chord(m => Guitar(m, len), root[i] - 12, root[i], root[i] + 7), t0 + i * u * 1.3, 0.8); s.AddMono(Inst.Chord(m => Inst.Brass(m, len, 1.3), root[i] + 12, root[i] + 16, root[i] + 19), t0 + i * u * 1.3, 0.75); s.AddMono(Inst.Kick(), t0 + i * u * 1.3, 0.6); }
            double tc = t0 + 2 * u * 1.3;
            s.AddMono(Inst.Cymbal(r, 2.0), tc, 0.45, 0.2); s.AddMono(Inst.Timpani(45, 1.2), tc, 0.8); Shake(s, r, tc, 0.9, 0.5);
            double[] arp = { 93, 97, 100, 105 }; for (int i = 0; i < arp.Length; i++) s.AddMono(Inst.Glock(arp[i], 0.7), tc + 0.06 * i, 0.4, -0.4 + 0.3 * i);
            return D.Reverb(s, 0.5, 0.15, 0.4, 0.9);
        }),
        ("rally_sting_photo", "Jingle Rally: photo-finish sting: three camera shutters over a heartbeat of timpani, then a flash chord", r =>
        {
            var s = new St(A.N(3.4));
            float[] Shutter() => D.Mix(D.Hp(D.Noise(0.012, r, A.Perc(0.0003, 0.012)), 2500), D.Gain(D.Bp(D.Noise(0.03, r, A.Perc(0.0003, 0.03)), 4200, 1.2), 0.5), D.Gain(D.Osc(0.03, A.Const(1900), Wave.Tri, A.Perc(0.0005, 0.02)), 0.25));
            double[] sh = { 0.0, 0.34, 0.62, 0.86, 1.06 };
            for (int i = 0; i < sh.Length; i++) { s.AddMono(Shutter(), sh[i], 0.8, -0.5 + 0.25 * i); s.AddMono(Inst.Glock(96 + (i % 2) * 3, 0.15), sh[i] + 0.01, 0.2, 0.5 - 0.25 * i); }
            foreach (var (at, mid, g) in new[] { (0.0, 38.0, 0.9), (0.17, 38.0, 0.6), (0.62, 38.0, 0.9), (0.79, 38.0, 0.6), (1.06, 38.0, 1.0) }) s.AddMono(Inst.Timpani(mid, 0.5), at, g);
            s.AddMono(D.Env(Inst.Whoosh(r, 0.5, 600, 5000, 2.0, 0.9), A.Ahr(0.1, 0.2, 0.2)), 0.7, 0.35);
            double t0 = 1.5;
            s.AddMono(D.Mix(D.Hp(D.Noise(0.14, r, A.Perc(0.001, 0.14)), 3000), D.Gain(D.Osc(0.3, A.Glide(2400, 900, 0.2), Wave.Sine, A.Perc(0.001, 0.3)), 0.5)), t0, 0.7);
            s.AddMono(Inst.Chord(m => Inst.Brass(m, 1.1, 1.0), 62, 66, 69, 74), t0, 0.85); s.AddMono(Inst.Chord(m => Inst.Glock(m, 1.4), 81, 86, 90, 93), t0, 0.5); s.AddMono(Inst.Timpani(50, 1.4), t0, 0.8); s.AddMono(Inst.Cymbal(r, 1.8), t0, 0.35, -0.2);
            Shake(s, r, t0, 0.7, 0.35);
            return D.Reverb(s, 0.6, 0.2, 0.4, 1.1);
        }),
        ("rally_sting_win", "Jingle Rally: victory sting: bugle-style fanfare with rock power chords, snare roll, cymbal crash and a sleigh-bell shake", r =>
        {
            var s = new St(A.N(4.7)); double u = 0.17;
            (double at, double midi, double len)[] mel = { (0, 67, 0.75), (0.75, 67, 0.75), (1.5, 67, 0.5), (2, 72, 1.5), (3.5, 67, 0.5), (4, 72, 0.75), (4.75, 76, 0.75), (5.5, 79, 6.5) };
            foreach (var (at, m, len) in mel) { s.AddMono(Inst.Brass(m, len * u * 0.97, 1.3), at * u, 0.95); s.AddMono(Inst.Brass(m + 12 > 100 ? m : m + 12, len * u * 0.97, 1.0), at * u, 0.3); }
            for (int i = 0; i < 14; i++) s.AddMono(Inst.Snare(r, 0.08), 0.3 + i * 0.045 + 0.0, 0.1 + 0.45 * i / 13.0);
            double t = 5.5 * u;
            foreach (double at in new[] { 0.0, 2, 4 }) { s.AddMono(Inst.Kick(), at * u, 0.6); s.AddMono(Inst.Snare(r, 0.1), (at + 1) * u, 0.45); }
            s.AddMono(Inst.Chord(m => Guitar(m, 6.5 * u), 48, 55, 60, 64), t, 0.85); s.AddMono(Inst.Chord(m => Inst.Brass(m, 6.5 * u, 1.1), 60, 67, 72, 76), t, 0.7);
            s.AddMono(Inst.Cymbal(r, 2.4), t, 0.45, 0.2); s.AddMono(Inst.Timpani(48, 1.8), t, 0.9); s.AddMono(Inst.Kick(), t, 0.7); Shake(s, r, t + 0.1, 1.2, 0.5);
            double[] run = { 84, 88, 91, 96, 100, 103 }; for (int i = 0; i < run.Length; i++) s.AddMono(Inst.Glock(run[i], 1.0), t + 0.15 + i * 0.07, 0.4, -0.5 + 0.2 * i);
            return D.Reverb(s, 0.6, 0.2, 0.4, 1.3);
        }),
    };
}
