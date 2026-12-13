// Party Elephant sound effects: every sound is a small deterministic recipe. A few layer CC0 Kenney samples
// (tools/audio/_downloads/kenney, fetched by fetch_kenney.sh) under the synthesis for a more physical feel.
namespace PeAudio;

public sealed class SfxDef
{
    public string Id, Cat, Desc; public double PeakDb = -6; public bool Loop; public int Vars = 1;
    public Func<Rng, int, St> Build; public string Source = "synth";
}

public static class Sfx
{
    public static readonly List<SfxDef> All = new();
    public static string KenneyDir = "";

    static void Def(string id, string cat, string desc, double peakDb, Func<Rng, int, St> build, int vars = 1, bool loop = false, string source = "synth")
        => All.Add(new SfxDef { Id = id, Cat = cat, Desc = desc, PeakDb = peakDb, Build = build, Vars = vars, Loop = loop, Source = source });
    static St M(float[] x, double pan = 0) => St.FromMono(x, pan);
    static St Room(float[] x, double mix = 0.12, double size = 0.35, double tail = 0.5) => D.Reverb(x, size, mix, 0.5, tail);
    static double Hz(double m) => A.Mtof(m);

    /// <summary>Loads a Kenney CC0 sample as mono 48 kHz.</summary>
    static float[] K(string rel)
    {
        string p = Path.Combine(KenneyDir, rel.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(p)) throw new FileNotFoundException($"Kenney sample missing: {rel} (run tools/audio/fetch_kenney.sh)", p);
        return Io.Decode(p).Mono();
    }

    public static void Build()
    {
        if (All.Count > 0) return;
        Ui(); Flow(); Crowd(); Sizzle(); Glide(); Trapdoor(); Bumper(); Gift(); Podium(); Voice(); Santa();
    }

    // =================================================================== Santa's flyover (Rally and Pop)
    static float[] SleighBell(Rng r, double pitch = 1) => D.Mix(D.Hp(D.Noise(0.11, r, A.Perc(0.002, 0.11)), 7000),
        D.Modal(0.18, (4350 * pitch, 0.25, 0.14), (5720 * pitch, 0.22, 0.12), (7140 * pitch, 0.18, 0.1), (8830 * pitch, 0.12, 0.08)));
    static void Santa()
    {
        // a jolly, deep cartoon "Ho ho ho!": breathy h onsets, round o vowels, the last one held and falling
        Def("santa_hohoho", "santa", "Santa's jolly deep 'Ho ho ho!' as his sleigh flies over", -4, (r, v) =>
        {
            var s = new St(A.N(1.9));
            double[] at = { 0, 0.36, 0.72 }, len = { 0.26, 0.26, 0.6 }, f0 = { 118, 112, 108 };
            for (int i = 0; i < 3; i++)
            {
                double l = len[i], f = f0[i] * (v == 0 ? 1 : 0.94), last = i == 2 ? 1 : 0;
                var h = D.Bp(D.Noise(0.09, r, A.Ahr(0.01, 0.05, 0.03)), 900, 0.7);
                var o = Inst.Voice(r, l, t => f * (1 + 0.12 * Math.Exp(-t * 18) - 0.22 * last * t / l), "ouo", 0.08, 1.45, A.Ahr(0.02, l - 0.09, 0.07));
                var chest = Inst.Voice(r, l, t => f * 0.5 * (1 - 0.2 * last * t / l), "oo", 0.02, 1.6, A.Ahr(0.03, l - 0.1, 0.07));
                s.AddMono(h, at[i], 0.35); s.AddMono(o, at[i] + 0.05, 1.0); s.AddMono(chest, at[i] + 0.05, 0.35);
            }
            return D.Reverb(s, 0.45, 0.16, 0.5, 0.6);
        }, vars: 2);
        // sleigh bells at a reindeer's gallop: a seamless two-second loop (the tail wraps onto the start)
        Def("santa_bells", "santa", "sleigh bells jingling at a gallop (loop) while the sleigh is in the sky", -10, (r, v) =>
        {
            double loop = 2.0; int n = A.N(loop);
            var s = new St(A.N(loop + 0.6));
            for (int beat = 0; beat < 16; beat++)
            {
                double t = beat * loop / 16, acc = beat % 4 == 0 ? 1.0 : beat % 2 == 0 ? 0.7 : 0.45;
                for (int k = 0; k < 3; k++) s.AddMono(SleighBell(r, r.Range(0.96, 1.05)), t + k * 0.018 + r.Range(0, 0.01), acc * r.Range(0.5, 0.8), r.Bi() * 0.5);
            }
            var w = D.Reverb(s, 0.35, 0.1, 0.5, 0.3);
            var o = new St(n);
            for (int i = 0; i < w.L.Length; i++) { o.L[i % n] += w.L[i]; o.R[i % n] += w.R[i]; }
            return o;
        }, loop: true);
    }

    // =================================================================== UI
    static void Ui()
    {
        Def("ui_hover", "ui", "soft tick when the pointer enters a control", -16, (r, v) =>
            M(D.Mix(Inst.Blip(1500, 1950, 0.04), D.Gain(Inst.Blip(3000, 3600, 0.02), 0.25))));
        Def("ui_click", "ui", "bubbly pop for confirm / press", -7, (r, v) =>
            M(D.Mix(D.Osc(0.09, A.Glide(520, 1250, 0.045), Wave.Sine, A.Perc(0.002, 0.085)), D.Gain(Inst.Blip(1900, 2600, 0.03, Wave.Tri), 0.3), D.Gain(D.Bp(D.Noise(0.008, r), 2500, 1), 0.4))));
        Def("ui_back", "ui", "downward blip for back / cancel", -9, (r, v) =>
            M(D.Mix(D.Osc(0.12, A.Glide(980, 430, 0.08), Wave.Sine, A.Perc(0.002, 0.115)), D.Gain(D.Osc(0.1, A.Glide(1960, 860, 0.08), Wave.Tri, A.Perc(0.002, 0.06)), 0.2))));
        Def("ui_toggle_on", "ui", "switch on: two rising wood notes", -8, (r, v) => M(D.Seq((0, Inst.Wood(79, 0.12), 0.8), (0.055, Inst.Wood(86, 0.2), 1))));
        Def("ui_toggle_off", "ui", "switch off: two falling wood notes", -9, (r, v) => M(D.Seq((0, Inst.Wood(86, 0.12), 0.8), (0.055, Inst.Wood(77, 0.2), 1))));
        Def("ui_ready", "ui", "player ready: bright rising chime", -5, (r, v) =>
            Room(D.Seq((0, Inst.Glock(79, 0.5), 0.8), (0.07, Inst.Glock(84, 0.5), 0.9), (0.14, Inst.Glock(91, 0.9), 1), (0.14, Inst.Blip(1050, 2100, 0.12), 0.25)), 0.14, 0.4, 0.6));
        Def("ui_unready", "ui", "player no longer ready: soft falling chime", -9, (r, v) => Room(D.Seq((0, Inst.Glock(84, 0.4), 0.9), (0.08, Inst.Glock(77, 0.6), 1)), 0.1, 0.3, 0.4));
        Def("ui_join_pop", "ui", "a player joined the lobby: bubble pop (variants rise in pitch)", -5, (r, v) =>
        {
            double k = A.Semi(new[] { 0, 2, 4, 7 }[v]);
            var bub = D.Osc(0.13, t => 330 * k * Math.Pow(4.2, Math.Pow(Math.Min(1, t / 0.075), 1.6)), Wave.Sine, A.Ahr(0.004, 0.07, 0.03));
            var pop = D.Mix(D.Osc(0.05, A.Glide(1700 * k, 900 * k, 0.03), Wave.Sine, A.Perc(0.001, 0.05)), D.Gain(D.Bp(D.Noise(0.012, r, A.Perc(0.0005, 0.012)), 3200, 0.8), 0.8));
            return Room(D.Seq((0, bub, 0.9), (0.082, pop, 1), (0.085, Inst.Glock(84 + new[] { 0, 2, 4, 7 }[v], 0.35), 0.35)), 0.1, 0.3, 0.3);
        }, vars: 4);
        Def("ui_avatar_pick", "ui", "avatar chosen: little boing and ding", -6, (r, v) =>
            Room(D.Seq((0, Inst.Boing(300, 0.26, 1.7, 0.3, 22, 40), 0.9), (0.06, Inst.Glock(88, 0.5), 0.6), (0.13, Inst.Glock(93, 0.6), 0.5)), 0.1, 0.3, 0.4));
        Def("ui_error", "ui", "not allowed / name taken: cartoon 'nuh-uh'", -8, (r, v) =>
        {
            float[] Buzz(double f) => D.Lp(D.Osc(0.11, A.Glide(f, f * 0.86, 0.11), Wave.Pulse25, A.Ahr(0.004, 0.075, 0.03)), 1900);
            return M(D.Seq((0, Buzz(196), 1), (0.15, Buzz(155), 1), (0, D.Osc(0.11, A.Const(98), Wave.Sine, A.Perc(0.003, 0.1)), 0.5), (0.15, D.Osc(0.14, A.Const(78), Wave.Sine, A.Perc(0.003, 0.13)), 0.5)));
        });
        Def("ui_pause", "ui", "game paused: tape-stop droop", -8, (r, v) =>
        {
            var x = D.Mix(D.Osc(0.42, A.Glide(660, 196, 0.36, 1.6), Wave.Tri), D.Gain(D.Osc(0.42, A.Glide(990, 294, 0.36, 1.6), Wave.Sine), 0.5));
            return Room(D.Env(D.Svf(x, A.Glide(6000, 500, 0.4), 0.9), A.Ahr(0.005, 0.25, 0.16)), 0.12, 0.4, 0.4);
        });
        Def("ui_resume", "ui", "game resumed: spin back up", -8, (r, v) =>
        {
            var x = D.Mix(D.Osc(0.3, A.Glide(220, 660, 0.24, 0.7), Wave.Tri), D.Gain(D.Osc(0.3, A.Glide(330, 990, 0.24, 0.7), Wave.Sine), 0.5));
            x = D.Env(D.Svf(x, A.Glide(600, 6000, 0.26), 0.9), A.Ahr(0.01, 0.2, 0.09));
            return Room(D.Seq((0, x, 1), (0.25, Inst.Glock(88, 0.5), 0.5)), 0.12, 0.4, 0.4);
        });
        Def("ui_notify", "ui", "settings change announced / gentle notice", -9, (r, v) => Room(D.Seq((0, Inst.Bell(81, 0.9), 1), (0.11, Inst.Bell(88, 1.1), 0.8)), 0.15, 0.5, 0.6));
        Def("ui_turn", "ui", "your turn / next player: friendly two-note call", -6, (r, v) =>
            Room(D.Seq((0, Inst.Glock(76, 0.5), 0.9), (0, Inst.Wood(76, 0.3), 0.6), (0.13, Inst.Glock(81, 0.5), 0.9), (0.13, Inst.Wood(81, 0.3), 0.6), (0.26, Inst.Glock(88, 1.0), 1)), 0.15, 0.45, 0.6));
        Def("score_tick", "ui", "one point counted up (pitch it per step in game)", -10, (r, v) => M(D.Mix(Inst.Wood(91, 0.07), D.Gain(Inst.Blip(2100, 2500, 0.03), 0.4))));
        Def("score_up", "ui", "points awarded: rising sparkle", -7, (r, v) =>
            Room(D.Seq((0, Inst.Glock(84, 0.3), 0.8), (0.05, Inst.Glock(88, 0.3), 0.85), (0.10, Inst.Glock(91, 0.3), 0.9), (0.15, Inst.Glock(96, 0.8), 1)), 0.14, 0.4, 0.5));
        Def("rank_move", "ui", "a row slides to a new rank", -10, (r, v) => M(D.Mix(Inst.Whoosh(r, 0.22, 600, 3200, 1.4, 0.55), D.Gain(Inst.Blip(700, 1500, 0.16), 0.2))));
    }

    // =================================================================== round flow
    static float[] WhistleBlast(Rng r, double dur, double f = 2850)
    {
        // referee pea whistle: tone with a ~40 Hz flutter from the pea, a breathy edge and a tiny pitch scoop
        Fn fr = t => f * (1 - 0.12 * Math.Exp(-t * 55)) * (1 + 0.022 * Math.Sin(A.TAU * 41 * t));
        var tone = D.Mix(D.Osc(dur, fr, Wave.Sine), D.Gain(D.Osc(dur, t => fr(t) * 2.01, Wave.Sine), 0.16), D.Gain(D.Osc(dur, t => fr(t) * 1.07, Wave.Sine), 0.35));
        D.Env(tone, t => 0.62 + 0.38 * Math.Sin(A.TAU * 41 * t + 1));
        var air = D.Gain(D.Bp(D.Noise(dur, r), f * 1.05, 5), 0.7);
        return D.Env(D.Mix(tone, air), A.Ahr(0.012, Math.Max(0.02, dur - 0.012 - 0.05), 0.05));
    }
    static void Flow()
    {
        Def("countdown_beep", "flow", "3-2-1 beep", -6, (r, v) =>
            Room(D.Mix(D.Osc(0.2, A.Const(784), Wave.Tri, A.Ahr(0.004, 0.11, 0.08)), D.Gain(D.Osc(0.2, A.Const(1568), Wave.Sine, A.Perc(0.003, 0.18)), 0.35), D.Gain(Inst.Wood(79, 0.12), 0.5)), 0.12, 0.35, 0.3));
        Def("countdown_go", "flow", "GO! bright chord, zip and cymbal", -2.5, (r, v) =>
        {
            var s = new St(A.N(1.3));
            s.AddMono(Inst.Chord(m => Inst.Brass(m, 0.55, 1.2), 72, 76, 79, 84), 0, 1.0);
            s.AddMono(D.Osc(0.5, A.Const(1568), Wave.Tri, A.Ahr(0.004, 0.3, 0.15)), 0, 0.22);
            s.AddMono(Inst.Chord(m => Inst.Glock(m, 1.0), 84, 88, 91, 96), 0, 0.7);
            s.AddMono(Inst.Whoosh(r, 0.35, 800, 7000, 1.2, 0.8), 0, 0.5, -0.2);
            s.AddMono(Inst.Cymbal(r, 1.1), 0.01, 0.28, 0.2); s.AddMono(Inst.Kick(170, 55, 0.3), 0, 0.9);
            return D.Reverb(s, 0.5, 0.16, 0.4, 0.6);
        });
        Def("whistle", "flow", "referee whistle: one sharp blast (round start / foul)", -4, (r, v) => Room(WhistleBlast(r, 0.5), 0.14, 0.5, 0.5));
        Def("whistle_end", "flow", "round over: short-short-long whistle", -4, (r, v) =>
            Room(D.Seq((0, WhistleBlast(r, 0.16), 1), (0.24, WhistleBlast(r, 0.16), 1), (0.48, WhistleBlast(r, 0.85, 2800), 1)), 0.14, 0.5, 0.6));
        Def("timer_warning", "flow", "time is nearly up: two urgent pips", -7, (r, v) =>
            M(D.Seq((0, D.Osc(0.08, A.Const(1320), Wave.Square, A.Ahr(0.003, 0.05, 0.02)), 1), (0.12, D.Osc(0.08, A.Const(1320), Wave.Square, A.Ahr(0.003, 0.05, 0.02)), 1)).Select(x => x * 0.5f).ToArray()));
        Def("player_out", "flow", "a player is eliminated: comic 'wah-wah'", -6, (r, v) =>
        {
            float[] Wah(double m, double dur, double bend)
            {
                double f = Hz(m); var x = D.Mix(D.Osc(dur, t => f * (1 - bend * A.Smooth(t / dur)), Wave.Saw), D.Gain(D.Osc(dur, t => f * 1.005 * (1 - bend * A.Smooth(t / dur)), Wave.Saw), 0.7));
                x = D.Svf(x, t => 500 + 1500 * Math.Pow(Math.Sin(Math.PI * Math.Min(1, t / dur)), 0.7), 3.5, 1); return D.Env(x, A.Ahr(0.03, dur - 0.1, 0.07));
            }
            return Room(D.Seq((0, Wah(62, 0.28, 0.0), 1), (0.3, Wah(61, 0.62, 0.11), 1)), 0.14, 0.45, 0.5);
        });
        Def("drumroll_loop", "flow", "snare roll under the ranking reveal (loop)", -10, (r, v) =>
        {
            double dur = 2.4; var o = new float[A.N(dur)]; double step = 1.0 / 26; int k = 0;
            for (double t = 0; t < dur - 0.01; t += step, k++) D.AddTo(ref o, Inst.Snare(r, 0.09), t + r.Range(-0.002, 0.002), (k % 2 == 0 ? 1 : 0.72) * r.Range(0.85, 1.0));
            Array.Resize(ref o, A.N(dur)); return D.LoopXfade(Room(o, 0.1, 0.3, 0.0), 0.4);
        }, loop: true);
        Def("drumroll_end", "flow", "hit that ends the drum roll", -3, (r, v) =>
        {
            var s = new St(A.N(1.6)); s.AddMono(Inst.Snare(r, 0.25), 0, 1); s.AddMono(Inst.Kick(160, 50, 0.35), 0, 1); s.AddMono(Inst.Cymbal(r, 1.5), 0, 0.5, 0.15);
            s.AddMono(Inst.Chord(m => Inst.Brass(m, 0.4, 1.1), 60, 67, 72, 76), 0, 0.8); return D.Reverb(s, 0.55, 0.18, 0.4, 0.6);
        });
    }

    // =================================================================== crowd
    static void Crowd()
    {
        Def("applause", "crowd", "clapping crowd, about 4 s", -7, (r, v) =>
            D.Reverb(Inst.Applause(r, 4.0, 620, t => A.Smooth(t / 0.35) * Math.Pow(A.Smooth((4.0 - t) / 2.6), 0.8)), 0.6, 0.2, 0.5, 0.8));
        Def("cheer_small", "crowd", "short happy cheer (someone scores / finishes)", -6, (r, v) =>
        {
            var s = Inst.Cheer(r, 1.3, 16); s.Add(Inst.Applause(r, 1.5, 150, t => A.Smooth(t / 0.2) * A.Smooth((1.5 - t) / 1.0)), 0.05, 1.0);
            return D.Reverb(s, 0.55, 0.2, 0.5, 0.6);
        }, vars: 2);
        Def("cheer_big", "crowd", "big cheer with applause and whistles (winner, podium)", -4, (r, v) =>
        {
            var s = Inst.Cheer(r, 3.6, 46, 1.1); s.Add(Inst.Applause(r, 4.6, 640, t => A.Smooth(t / 0.4) * Math.Pow(A.Smooth((4.6 - t) / 3.0), 0.8)), 0.1, 1.2);
            for (int i = 0; i < 4; i++)
            {   // fan whistles: up-swoop then two-note "whee-whew"
                double at = r.Range(0.3, 2.8), f = r.Range(1700, 2400);
                s.AddMono(Inst.Slide(r, 0.42, t => f * (t < 0.2 ? 1 + 0.5 * t / 0.2 : 1.5 - 0.6 * (t - 0.2) / 0.22), 0.004, 7, 0.2), at, 0.22, r.Range(-0.8, 0.8));
            }
            return D.Reverb(s, 0.65, 0.22, 0.45, 1.0);
        });
        Def("crowd_aww", "crowd", "sympathetic 'awww' (bad luck, gift stolen)", -7, (r, v) =>
        {
            var s = new St(A.N(1.5));
            for (int i = 0; i < 14; i++)
            {
                double f0 = r.Range(190, 380), len = r.Range(0.8, 1.25);
                s.AddMono(Inst.Voice(r, len, t => f0 * (1.08 - 0.3 * A.Smooth(t / len)), "aoou", 0.06, r.Range(0.85, 1.1)), r.Range(0, 0.18), r.Range(0.4, 1), r.Range(-0.9, 0.9));
            }
            return D.Reverb(s, 0.55, 0.2, 0.5, 0.6);
        });
        Def("crowd_ooh", "crowd", "impressed 'oooh!' (close call, reveal)", -7, (r, v) =>
        {
            var s = new St(A.N(1.2));
            for (int i = 0; i < 14; i++)
            {
                double f0 = r.Range(200, 400), len = r.Range(0.6, 0.95);
                s.AddMono(Inst.Voice(r, len, t => f0 * (0.9 + 0.35 * Math.Sin(Math.PI * Math.Min(1, t / len * 1.15))), "uuoo", 0.06, r.Range(0.85, 1.1)), r.Range(0, 0.12), r.Range(0.4, 1), r.Range(-0.9, 0.9));
            }
            return D.Reverb(s, 0.55, 0.2, 0.5, 0.6);
        });
    }

    // =================================================================== Sizzle Cube
    static float[] SizzleBed(Rng r, double dur, double pops)
    {
        // frying: bright hiss whose level crackles, plus fat pops
        int n = A.N(dur); var hiss = D.Hp(D.Noise(dur, r), 3800, 0.8); double lvl = 0.5, target = 0.5;
        for (int i = 0; i < n; i++) { if (i % 96 == 0) target = 0.25 + 0.75 * Math.Pow(r.U(), 2.2); lvl += 0.02 * (target - lvl); hiss[i] *= (float)lvl; }
        var o = D.Mix(hiss, D.Gain(D.Bp(D.Noise(dur, r), 7500, 1.2), 0.35));
        int count = (int)(dur * pops);
        for (int k = 0; k < count; k++)
        {
            double f = r.Range(900, 4200); var p = D.Bp(D.Noise(0.012, r, A.Perc(0.0003, r.Range(0.004, 0.012))), f, 2.5);
            D.AddTo(ref o, p, r.Range(0, dur - 0.02), r.Range(0.6, 2.4));
        }
        Array.Resize(ref o, n); return o;
    }
    static void Sizzle()
    {
        Def("sizzle_loop", "sizzle", "cube frying on the pan (loop; fade by cook progress)", -12, (r, v) =>
        {
            var l = SizzleBed(r, 4.6, 16); var rr = SizzleBed(new Rng("sizzle_r"), 4.6, 16);
            return D.LoopXfade(new St(D.Mix(l, D.Gain((float[])rr.Clone(), 0.35)), D.Mix(rr, D.Gain((float[])l.Clone(), 0.35))), 0.6);
        }, loop: true);
        Def("cook_ding", "sizzle", "face is cooked: kitchen bell, the cue to flip", -4, (r, v) =>
            Room(D.Mix(D.Modal(1.5, (2093, 1, 1.4), (4240, 0.45, 0.8), (6980, 0.25, 0.45), (10200, 0.1, 0.25)), D.Gain(D.Bp(D.Noise(0.01, r), 3000, 1), 0.5)), 0.14, 0.45, 0.7));
        Def("flip", "sizzle", "cube tossed into the air: fwip", -7, (r, v) =>
        {
            double k = A.Semi(new[] { 0, 2, -2 }[v]);
            return M(D.Mix(Inst.Whoosh(r, 0.24, 650 * k, 3800 * k, 2.2, 0.6), D.Gain(D.Osc(0.2, A.Glide(480 * k, 1700 * k, 0.17), Wave.Sine, A.Ahr(0.01, 0.1, 0.08)), 0.3)));
        }, vars: 3);
        Def("cube_land", "sizzle", "cube lands back on the pan: tonk + sizzle", -5, (r, v) =>
        {
            double k = A.Semi(new[] { 0, -2, 3 }[v]);
            var pan = D.Modal(0.6, (392 * k, 1, 0.42), (1090 * k, 0.5, 0.3), (2210 * k, 0.32, 0.2), (3460 * k, 0.2, 0.12), (5200 * k, 0.1, 0.08));
            var pot = D.Normalize(K($"rpg-audio/Audio/metalPot{v + 1}.ogg"), -6);
            var ss = D.Env(SizzleBed(r, 0.7, 30), A.Perc(0.004, 0.65));
            return Room(D.Mix(D.Gain(pan, 0.6), D.Gain(Inst.Thud(r, 150, 70, 0.14, 0.7), 0.8), D.Gain(pot, 0.5), D.Gain(ss, 0.45)), 0.1, 0.3, 0.3);
        }, vars: 3, source: "synth + Kenney RPG Audio (metalPot)");
        Def("cube_flyoff", "sizzle", "flicked too hard: cube whistles away and clatters", -6, (r, v) =>
        {
            var wh = D.Env(Inst.Slide(r, 0.75, t => 520 * Math.Pow(4.2, Math.Pow(t / 0.75, 0.75)), 0.006, 7, 0.1), t => 1 - 0.75 * A.Smooth(t / 0.75));
            var s = new St(A.N(1.5)); s.Add(St.FromMono(wh, 0).Gain(1));
            for (int i = 0; i < wh.Length; i++) { double p = (double)i / wh.Length; s.L[i] *= (float)(1 - 0.5 * p); s.R[i] *= (float)(0.5 + 0.9 * p); }
            s.AddMono(D.Lp(D.Modal(0.3, (1900, 0.6, 0.12), (3300, 0.4, 0.08), (5100, 0.3, 0.05)), 5000), 0.92, 0.25, 0.6);
            s.AddMono(D.Lp(D.Modal(0.2, (2400, 0.6, 0.08), (4100, 0.4, 0.05)), 5000), 1.05, 0.15, 0.7);
            return D.Reverb(s, 0.6, 0.22, 0.4, 0.5);
        });
        Def("sizzle_complete", "sizzle", "all six faces cooked: tasty little fanfare", -4, (r, v) =>
        {
            var s = new St(A.N(1.6)); double[] notes = { 72, 76, 79, 84 };
            for (int i = 0; i < 4; i++) { s.AddMono(Inst.Glock(notes[i] + 12, 0.6), i * 0.085, 0.8, -0.3 + 0.2 * i); s.AddMono(Inst.Brass(notes[i], i == 3 ? 0.55 : 0.1, 1.1), i * 0.085, 0.9); }
            s.AddMono(Inst.Chord(m => Inst.Brass(m, 0.5, 1.1), 72, 76, 79), 0.255, 0.7); s.AddMono(Inst.Cymbal(r, 1.0), 0.255, 0.25);
            return D.Reverb(s, 0.5, 0.16, 0.4, 0.6);
        });
    }

    // =================================================================== Glide Academy
    static void Glide()
    {
        Def("wind_loop", "glide", "rushing air in the tunnel (loop; raise pitch/volume with speed)", -14, (r, v) =>
        {
            double dur = 7.0; float[] Side(Rng q, double ph)
            {
                var n = D.Pink(dur, q);
                // modulation is periodic over the loop length (whole cycles) so the filter state lines up at the seam
                Fn c1 = t => 520 * Math.Pow(2, 0.7 * Math.Sin(A.TAU * 1 * t / 6.0 + ph) + 0.35 * Math.Sin(A.TAU * 3 * t / 6.0 + 2 * ph));
                Fn c2 = t => 1900 * Math.Pow(2, 0.4 * Math.Sin(A.TAU * 2 * t / 6.0 + 1 + ph));
                var a = D.Svf(n, c1, 1.1, 1); var b = D.Gain(D.Svf(n, c2, 3.5, 1), 0.28);
                return D.Env(D.Mix(a, b, D.Gain(D.Lp(n, 180), 0.8)), t => 0.75 + 0.25 * Math.Sin(A.TAU * 2 * t / 6.0 + ph));
            }
            return D.LoopXfade(new St(Side(r, 0), Side(new Rng("wind_r"), 1.3)), 1.0);
        }, loop: true);
        Def("glider_whoosh", "glide", "obstacle rushing past (variant 1 left-to-right, 2 right-to-left, 3 centre)", -8, (r, v) =>
        {
            double dur = 0.55; var w = D.Pink(dur, r);
            w = D.Svf(w, t => 350 + 2600 * Math.Exp(-Math.Pow((t - 0.25) / 0.11, 2)), 1.8, 1);
            D.Env(w, t => Math.Exp(-Math.Pow((t - 0.25) / 0.13, 2)));
            var s = new St(w.Length);
            for (int i = 0; i < w.Length; i++)
            {
                double p = v == 2 ? 0 : A.Clamp(((double)i / w.Length - 0.45) * 3.2, -1, 1) * (v == 1 ? -1 : 1), a = (p + 1) * Math.PI / 4;
                s.L[i] = (float)(w[i] * Math.Cos(a) * 1.41); s.R[i] = (float)(w[i] * Math.Sin(a) * 1.41);
            }
            return s;
        }, vars: 3);
        Def("obstacle_hit", "glide", "glider bonks an obstacle", -4, (r, v) =>
        {
            double k = A.Semi(new[] { 0, 3, -3 }[v]);
            var bonk = D.Modal(0.3, (250 * k, 1, 0.22), (640 * k, 0.5, 0.12), (1480 * k, 0.25, 0.07));
            var bwow = D.Lp(D.Osc(0.17, A.Glide(620 * k, 190 * k, 0.15), Wave.Pulse25, A.Perc(0.003, 0.17)), 2600);
            var plank = D.Normalize(K($"impact-sounds/Audio/impactPlank_medium_00{v}.ogg"), -6);
            return Room(D.Mix(bonk, D.Gain(Inst.Thud(r, 200, 70, 0.16, 0.8), 0.9), D.Gain(bwow, 0.28), D.Gain(plank, 0.55)), 0.1, 0.3, 0.3);
        }, vars: 3, source: "synth + Kenney Impact Sounds (impactPlank)");
        Def("glider_out", "glide", "third hit: glider spirals down and poofs", -5, (r, v) =>
        {
            double dur = 1.15; var wh = Inst.Slide(r, dur, t => 1650 * Math.Pow(0.17, Math.Pow(t / dur, 1.25)) * (1 + 0.07 * (t / dur) * Math.Sin(A.TAU * (5 + 9 * t / dur) * t)), 0.004, 6, 0.1);
            var poof = D.Lp(D.Noise(0.35, r, A.Perc(0.01, 0.34)), 1400); var s = new St(A.N(1.7));
            for (int i = 0; i < wh.Length; i++) { double p = Math.Sin(A.TAU * 2.2 * i / A.SR) * 0.7, a = (p + 1) * Math.PI / 4; s.L[i] = (float)(wh[i] * Math.Cos(a) * 1.41); s.R[i] = (float)(wh[i] * Math.Sin(a) * 1.41); }
            s.AddMono(poof, dur - 0.03, 1.0); s.AddMono(Inst.Thud(r, 140, 55, 0.2, 0.3), dur - 0.02, 0.8);
            return D.Reverb(s, 0.5, 0.16, 0.5, 0.4);
        });
        Def("near_miss", "glide", "squeaked through a gap: quick sparkle zip", -10, (r, v) =>
            M(D.Mix(Inst.Whoosh(r, 0.16, 2000, 7000, 2, 0.5), D.Gain(Inst.Glock(96, 0.25), 0.4))));
        Def("speed_up", "glide", "difficulty steps up: rising power sweep", -6, (r, v) =>
        {
            var x = D.Mix(D.Osc(0.6, A.Glide(220, 880, 0.55, 0.8), Wave.Saw), D.Osc(0.6, A.Glide(221.5, 886, 0.55, 0.8), Wave.Saw));
            x = D.Env(D.Svf(x, A.Glide(500, 7000, 0.55), 2.0), A.Ahr(0.03, 0.42, 0.15));
            var s = St.FromMono(D.Gain(x, 0.4)); s.AddMono(Inst.Whoosh(r, 0.6, 500, 8000, 1.2, 0.85), 0, 0.8); s.AddMono(Inst.Chord(m => Inst.Glock(m, 0.8), 93, 100), 0.52, 0.5);
            return D.Reverb(s, 0.5, 0.16, 0.4, 0.5);
        });
    }

    // =================================================================== Trapdoor Twirl
    static float[] Tick(double f, Rng r) => D.Mix(D.Modal(0.09, (f, 1, 0.07), (f * 2.02, 0.4, 0.045), (f * 3.4, 0.2, 0.03)), D.Gain(D.Bp(D.Noise(0.004, r), 4000, 1), 0.6));
    static void Trapdoor()
    {
        Def("danger_tick", "trapdoor", "countdown tick (alternate with danger_tock; speed up as time runs out)", -8, (r, v) => Room(Tick(1180, r), 0.08, 0.25, 0.15));
        Def("danger_tock", "trapdoor", "countdown tock", -8, (r, v) => Room(Tick(830, r), 0.08, 0.25, 0.15));
        Def("danger_freeze", "trapdoor", "the danger sector locks in place: ka-chunk and a chill", -4, (r, v) =>
        {
            var s = new St(A.N(1.0)); s.AddMono(D.Normalize(K("rpg-audio/Audio/metalLatch.ogg"), -6), 0, 0.8);
            s.AddMono(D.Modal(0.3, (210, 1, 0.2), (540, 0.5, 0.12), (1320, 0.3, 0.07)), 0.03, 0.9); s.AddMono(Inst.Thud(r, 120, 50, 0.22, 0.5), 0.03, 1);
            for (int i = 0; i < 5; i++) s.AddMono(Inst.Glock(100 - i * 3, 0.5), 0.07 + i * 0.045, 0.3, -0.5 + 0.25 * i);
            return D.Reverb(s, 0.5, 0.16, 0.4, 0.5);
        }, source: "synth + Kenney RPG Audio (metalLatch)");
        Def("trapdoor_clunk", "trapdoor", "the floor drops away: latch, wooden clunk, creak", -3, (r, v) =>
        {
            var s = new St(A.N(1.0)); double k = v == 0 ? 1 : 0.88;
            s.AddMono(D.Gain(D.Bp(D.Noise(0.012, r, A.Perc(0.0005, 0.012)), 3200, 1.2), 1), 0, 0.7);
            s.AddMono(D.Modal(0.4, (176 * k, 1, 0.3), (402 * k, 0.55, 0.18), (955 * k, 0.3, 0.1), (1730 * k, 0.15, 0.06)), 0.035, 1);
            s.AddMono(Inst.Thud(r, 95, 42, 0.34, 0.4), 0.035, 1.2);
            s.AddMono(D.Normalize(K($"rpg-audio/Audio/doorOpen_{v + 1}.ogg"), -6), 0.02, 0.55, -0.1);
            s.AddMono(D.Normalize(K($"rpg-audio/Audio/creak{v + 1}.ogg"), -6), 0.16, 0.3, 0.2);
            return D.Reverb(s, 0.55, 0.16, 0.5, 0.5);
        }, vars: 2, source: "synth + Kenney RPG Audio (doorOpen, creak)");
        Def("trapdoor_reset", "trapdoor", "the floor swings shut again", -7, (r, v) =>
        {
            var s = new St(A.N(0.6)); s.AddMono(D.Normalize(K("rpg-audio/Audio/doorClose_2.ogg"), -6), 0, 0.8);
            s.AddMono(D.Modal(0.25, (230, 1, 0.16), (520, 0.5, 0.1)), 0.02, 0.7); return D.Reverb(s, 0.45, 0.12, 0.5, 0.3);
        }, source: "synth + Kenney RPG Audio (doorClose)");
        Def("elimination_fall", "trapdoor", "a player drops out of sight: falling whistle and far thump", -5, (r, v) =>
        {
            double dur = v == 0 ? 0.95 : 0.8, top = v == 0 ? 1500 : 1750;
            var wh = D.Env(Inst.Slide(r, dur, t => top * Math.Pow(0.16, Math.Pow(t / dur, 1.5)), 0.008, 6, 0.1), t => 1 - 0.55 * A.Smooth(t / dur));
            var s = new St(A.N(dur + 0.6)); s.AddMono(wh, 0, 1);
            s.AddMono(D.Lp(Inst.Thud(r, 110, 45, 0.3, 0.6), 900), dur + 0.02, 0.9); s.AddMono(Inst.Boing(120, 0.3, 1.3, 0.3, 14, 22), dur + 0.03, 0.2);
            return D.Reverb(s, 0.7, 0.24, 0.4, 0.6);
        }, vars: 2);
        Def("wave_start", "trapdoor", "a new wave begins: the sector starts to spin", -8, (r, v) =>
        {
            var x = D.Mix(D.Osc(0.5, A.Glide(140, 420, 0.45, 0.8), Wave.Saw), D.Gain(Inst.Whoosh(r, 0.5, 300, 2400, 1.5, 0.8), 2));
            return Room(D.Env(D.Svf(x, A.Glide(400, 3200, 0.45), 1.5), A.Ahr(0.04, 0.3, 0.16)), 0.12, 0.4, 0.4);
        });
    }

    // =================================================================== Bumper Bash
    static void Bumper()
    {
        Def("boing", "bumper", "rubbery spring boing", -5, (r, v) => Room(Inst.Boing(new[] { 150.0, 185, 230 }[v], 0.55), 0.1, 0.3, 0.3), vars: 3);
        Def("bump", "bumper", "two bumper balls collide", -4, (r, v) =>
        {
            double k = A.Semi(new[] { 0, 2, -3, 5 }[v]);
            var soft = D.Normalize(K($"impact-sounds/Audio/impactSoft_heavy_00{v}.ogg"), -6);
            return Room(D.Mix(Inst.Thud(r, 210 * k, 70, 0.18, 0.7), D.Gain(Inst.Boing(250 * k, 0.24, 1.5, 0.35, 20, 38), 0.55), D.Gain(soft, 0.5)), 0.1, 0.3, 0.3);
        }, vars: 4, source: "synth + Kenney Impact Sounds (impactSoft)");
        Def("bump_big", "bumper", "a hard dash hit that sends someone flying", -3, (r, v) =>
        {
            var punch = D.Normalize(K($"impact-sounds/Audio/impactPunch_heavy_00{v}.ogg"), -6);
            var s = St.FromMono(D.Mix(Inst.Thud(r, 240, 55, 0.26, 0.9), D.Gain(punch, 0.7), D.Gain(Inst.Boing(170 + 40 * v, 0.5, 2.1, 0.45, 16, 36), 0.6)));
            s.AddMono(Inst.Whoosh(r, 0.3, 500, 3500, 1.5, 0.3), 0.03, 0.4, 0.3); return D.Reverb(s, 0.45, 0.14, 0.5, 0.4);
        }, vars: 2, source: "synth + Kenney Impact Sounds (impactPunch)");
        Def("dash_whoosh", "bumper", "dash burst", -7, (r, v) =>
        {
            double k = v == 0 ? 1 : 1.25; var w = D.Mix(Inst.Whoosh(r, 0.3, 420 * k, 5200 * k, 1.8, 0.3), D.Gain(D.Osc(0.2, A.Glide(260 * k, 900 * k, 0.16), Wave.Tri, A.Ahr(0.01, 0.08, 0.1)), 0.18));
            var s = new St(w.Length); for (int i = 0; i < w.Length; i++) { double p = ((double)i / w.Length - 0.5) * 1.2, a = (p + 1) * Math.PI / 4; s.L[i] = (float)(w[i] * Math.Cos(a) * 1.41); s.R[i] = (float)(w[i] * Math.Sin(a) * 1.41); }
            return s;
        }, vars: 2);
        Def("dash_ready", "bumper", "dash recharged: tiny rising blip", -12, (r, v) => M(D.Seq((0, Inst.Blip(900, 1200, 0.06, Wave.Tri), 1), (0.05, Inst.Blip(1350, 1800, 0.08, Wave.Tri), 1))));
        Def("platform_crumble", "bumper", "the platform edge breaks away: crack, rumble, debris", -4, (r, v) =>
        {
            double dur = 1.7; var s = new St(A.N(dur + 0.2));
            s.AddMono(D.Env(D.Lp(D.Noise(dur, r), 140, 1.2), t => A.Smooth(t / 0.08) * Math.Pow(A.Smooth((dur - t) / 1.3), 1.2)), 0, 5.0);
            s.AddMono(D.Mix(D.Bp(D.Noise(0.06, r, A.Perc(0.0005, 0.06)), 1500, 0.7), Inst.Thud(r, 130, 45, 0.3, 0.3)), 0, 1.0);
            for (int i = 0; i < 34; i++)
            {
                double at = Math.Pow(r.U(), 1.6) * 1.35 + 0.03, f = r.Range(260, 1700), d = r.Range(0.02, 0.08);
                s.AddMono(D.Bp(D.Noise(d, r, A.Perc(0.0005, d)), f, r.Range(1.5, 5)), at, r.Range(0.3, 1.0) * (1 - at / 1.7), r.Range(-0.8, 0.8));
            }
            for (int i = 0; i < 4; i++) s.AddMono(D.Normalize(K($"impact-sounds/Audio/impactMining_00{(i + v * 2) % 5}.ogg"), -6), 0.05 + i * 0.22 + r.Range(0, 0.1), 0.45 - 0.07 * i, r.Range(-0.6, 0.6));
            return D.Reverb(s, 0.6, 0.18, 0.5, 0.6);
        }, vars: 2, source: "synth + Kenney Impact Sounds (impactMining)");
        Def("platform_warning", "bumper", "the next ring is about to fall: short tremble", -10, (r, v) =>
            M(D.Env(D.Mix(D.Gain(D.Lp(D.Noise(0.6, r), 160, 1.5), 5), D.Gain(D.Bp(D.Noise(0.6, r), 900, 2), 0.4)), t => (0.6 + 0.4 * Math.Sin(A.TAU * 17 * t)) * A.Smooth(t / 0.1) * A.Smooth((0.6 - t) / 0.25))));
    }

    // =================================================================== white elephant
    static float[] Rip(Rng r, double dur, double f0, double f1)
    {
        // tearing paper: bright noise chopped into irregular grains, sweeping upward
        int n = A.N(dur); var x = D.Noise(dur, r); double g = 0; int next = 0;
        for (int i = 0; i < n; i++) { if (i >= next) { g = Math.Pow(r.U(), 1.5); next = i + 20 + r.Int(140); } x[i] *= (float)(0.25 + 0.75 * g); }
        x = D.Svf(x, A.Glide(f0, f1, dur), 0.9, 1); x = D.Mix(x, D.Gain(D.Hp(D.Noise(dur, r), 5000), 0.25));
        return D.Env(x, t => Math.Pow(A.Smooth(t / 0.015), 1) * (0.55 + 0.45 * Math.Sin(Math.PI * t / dur)) * A.Smooth((dur - t) / (dur * 0.35)));
    }
    static void Gift()
    {
        Def("gift_paper_rip", "gift", "wrapping paper torn open", -5, (r, v) =>
        {
            double dur = new[] { 0.5, 0.38, 0.62 }[v]; var pack = D.Normalize(K($"casino-audio/Audio/cards-pack-open-{v % 2 + 1}.ogg"), -6);
            var s = St.FromMono(D.Mix(Rip(r, dur, 1500, 4200), D.Gain(pack, 0.6)));
            s.AddMono(Rip(r, dur * 0.6, 2200, 5200), dur * 0.35, 0.5, 0.5); return D.Reverb(s, 0.3, 0.08, 0.6, 0.25);
        }, vars: 3, source: "synth + Kenney Casino Audio (cards-pack-open)");
        Def("gift_ribbon", "gift", "ribbon pulled loose: silky zip and twinkle", -8, (r, v) =>
        {
            var s = St.FromMono(D.Mix(Inst.Whoosh(r, 0.36, 2600, 7500, 1.2, 0.5), D.Gain(D.Normalize(K("rpg-audio/Audio/cloth3.ogg"), -6), 0.5)));
            s.AddMono(D.Osc(0.2, A.Glide(900, 2600, 0.18), Wave.Sine, A.Ahr(0.02, 0.1, 0.08)), 0.05, 0.15);
            s.AddMono(Inst.Glock(93, 0.5), 0.26, 0.45, -0.3); s.AddMono(Inst.Glock(98, 0.6), 0.33, 0.4, 0.3); return D.Reverb(s, 0.45, 0.14, 0.4, 0.5);
        }, source: "synth + Kenney RPG Audio (cloth)");
        Def("gift_reveal", "gift", "the gift is revealed: ta-da!", -3, (r, v) =>
        {
            var s = new St(A.N(2.0));
            s.AddMono(Inst.Chord(m => Inst.Brass(m, 0.16, 1.1), 67, 71, 74), 0, 0.9); s.AddMono(Inst.Chord(m => Inst.Brass(m, 0.85, 1.2), 72, 76, 79, 84), 0.2, 1.0);
            s.AddMono(Inst.Timpani(48, 0.9), 0.2, 0.6); s.AddMono(Inst.Cymbal(r, 1.4), 0.2, 0.3, 0.2);
            double[] arp = { 84, 88, 91, 96, 100, 103 }; for (int i = 0; i < arp.Length; i++) s.AddMono(Inst.Glock(arp[i], 0.7), 0.2 + i * 0.05, 0.5, -0.6 + 0.24 * i);
            return D.Reverb(s, 0.6, 0.2, 0.4, 0.8);
        });
        Def("steal_whoosh", "gift", "a gift is snatched: sneaky swoop and 'yoink'", -5, (r, v) =>
        {
            var s = new St(A.N(0.9)); var suck = D.Reverse(D.Env(D.Svf(D.Pink(0.36, r), A.Glide(3500, 500, 0.36), 2, 1), A.Perc(0.002, 0.36)));
            s.AddMono(suck, 0, 0.9, -0.4); s.AddMono(Inst.Pizz(64, 0.2), 0.02, 0.6, -0.2); s.AddMono(Inst.Pizz(63, 0.2, 1), 0.13, 0.6, 0); s.AddMono(Inst.Pizz(62, 0.2, 2), 0.24, 0.6, 0.2);
            s.AddMono(Inst.Slide(r, 0.2, t => 420 * Math.Pow(4.2, Math.Pow(t / 0.17, 1.4)), 0.003, 7, 0.08), 0.36, 0.9, 0.3);
            s.AddMono(Inst.Whoosh(r, 0.22, 700, 5200, 1.6, 0.35), 0.36, 0.8, 0.4); return D.Reverb(s, 0.4, 0.12, 0.5, 0.4);
        });
        Def("steal_ohno", "gift", "the robbed player's cartoon 'uh-oh!'", -5, (r, v) =>
        {
            double k = v == 0 ? 1 : 1.3, size = v == 0 ? 0.88 : 0.78;
            var uh = Inst.Voice(r, 0.17, t => 340 * k * (1 + 0.04 * t / 0.17), "vv", 0.03, size, A.Ahr(0.015, 0.1, 0.05));
            var oh = Inst.Voice(r, 0.36, t => 255 * k * (1 - 0.13 * A.Smooth(t / 0.36)), "oou", 0.03, size, A.Ahr(0.02, 0.2, 0.14));
            return Room(D.Seq((0, uh, 1), (0.23, oh, 1)), 0.12, 0.35, 0.4);
        }, vars: 2);
        Def("camera_shutter", "gift", "phone photographs the gift: shutter click", -6, (r, v) =>
        {
            float[] Clack(double f) => D.Mix(D.Modal(0.06, (f, 0.8, 0.045), (f * 5.7, 0.5, 0.03), (f * 12.5, 0.3, 0.02)), D.Bp(D.Noise(0.006, r, A.Perc(0.0003, 0.006)), 2600, 0.8));
            var motor = D.Env(D.Bp(D.Osc(0.07, A.Glide(210, 330, 0.07), Wave.Saw), 1400, 2), A.Ahr(0.01, 0.04, 0.02));
            return Room(D.Seq((0, Clack(330), 1), (0.018, motor, 0.25), (0.092, Clack(270), 0.85)), 0.06, 0.2, 0.15);
        });
        Def("gift_locked", "gift", "a gift reached its steal limit and is locked", -7, (r, v) =>
        {
            var s = St.FromMono(D.Normalize(K("rpg-audio/Audio/metalClick.ogg"), -5)); s.AddMono(Inst.Glock(84, 0.4), 0.05, 0.5); s.AddMono(Inst.Glock(79, 0.5), 0.12, 0.5);
            return D.Reverb(s, 0.35, 0.1, 0.5, 0.3);
        }, source: "synth + Kenney RPG Audio (metalClick)");
    }

    // =================================================================== podium
    static void Podium()
    {
        St Hit(Rng r, double[] chord, double dur, double timp, bool crash, double bright)
        {
            var s = new St(A.N(dur + 0.5));
            s.AddMono(Inst.Chord(m => Inst.Brass(m, dur, bright), chord), 0, 1.0); s.AddMono(Inst.Chord(m => Inst.Brass(m - 12, dur, bright * 0.7), chord[0], chord[^1]), 0, 0.5);
            s.AddMono(Inst.Timpani(timp, 1.0), 0, 0.8); s.AddMono(Inst.Snare(r, 0.2), 0, 0.5);
            if (crash) s.AddMono(Inst.Cymbal(r, 1.8), 0, 0.4, 0.2);
            return s;
        }
        Def("podium_hit_3", "podium", "third place steps up", -5, (r, v) => D.Reverb(Hit(r, new double[] { 60, 64, 67 }, 0.5, 48, false, 0.9), 0.55, 0.18, 0.4, 0.6));
        Def("podium_hit_2", "podium", "second place steps up", -4, (r, v) => D.Reverb(Hit(r, new double[] { 65, 69, 72 }, 0.6, 53, true, 1.0), 0.55, 0.18, 0.4, 0.7));
        Def("podium_hit_1", "podium", "the winner: big three-chord fanfare", -2, (r, v) =>
        {
            var s = new St(A.N(3.2));
            s.Add(Hit(r, new double[] { 67, 71, 74 }, 0.2, 55, false, 1.0), 0, 0.85); s.Add(Hit(r, new double[] { 67, 71, 74 }, 0.14, 55, false, 1.0), 0.24, 0.8);
            s.Add(Hit(r, new double[] { 72, 76, 79, 84 }, 1.5, 48, true, 1.25), 0.42, 1.0);
            double[] arp = { 84, 88, 91, 96, 100, 103, 108 }; for (int i = 0; i < arp.Length; i++) s.AddMono(Inst.Glock(arp[i], 0.9), 0.42 + i * 0.055, 0.45, -0.7 + 0.23 * i);
            return D.Reverb(s, 0.65, 0.2, 0.4, 1.0);
        });
        Def("confetti", "podium", "confetti cannon: pop and sparkling shower", -5, (r, v) =>
        {
            var s = new St(A.N(2.0));
            s.AddMono(D.Mix(Inst.Thud(r, 320, 90, 0.12, 1.2), D.Lp(D.Noise(0.2, r, A.Perc(0.001, 0.2)), 3500)), 0, 1.0, v == 0 ? -0.3 : 0.3);
            s.AddMono(D.Env(D.Hp(D.Noise(1.5, r), 6000), t => A.Smooth(t / 0.1) * Math.Pow(A.Smooth((1.5 - t) / 1.3), 2)), 0.03, 0.25);
            for (int i = 0; i < 70; i++)
            {
                double at = 0.05 + Math.Pow(r.U(), 1.4) * 1.5; int m = 91 + r.Int(20);
                s.AddMono(Inst.Glock(m, 0.18, 1.3), at, r.Range(0.08, 0.3) * (1 - at / 1.8), r.Range(-0.95, 0.95));
            }
            return D.Reverb(s, 0.5, 0.16, 0.3, 0.6);
        }, vars: 2);
    }

    // =================================================================== announcer (CC0 voice, English only)
    static void Voice()
    {
        foreach (var (id, file, desc) in new[] { ("vo_ready", "ready", "announcer: \"Ready?\""), ("vo_go", "go", "announcer: \"Go!\""), ("vo_time_over", "time_over", "announcer: \"Time over!\""),
            ("vo_final_round", "final_round", "announcer: \"Final round!\""), ("vo_congratulations", "congratulations", "announcer: \"Congratulations!\"") })
            Def(id, "voice", desc + " (English only, optional)", -3, (r, v) => Room(K($"voiceover-pack/Female/{file}.ogg"), 0.08, 0.3, 0.3), source: "Kenney Voiceover Pack (Female)");
    }
}
