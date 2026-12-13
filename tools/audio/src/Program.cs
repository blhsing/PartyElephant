// Party Elephant audio tool.
//   dotnet run -c Release --project tools/audio -- sfx [id ...]        synthesize sound effects -> game/assets/audio/sfx
//   ... -- jingles                                                      synthesized stings -> game/assets/audio/music
//   ... -- phone                                                        phone controller sounds -> web/play/audio (.mp3 + .m4a, needs ffmpeg)
//   ... -- analyze [--loop] <file ...>                                  listening-proxy report for YuE2 takes (uses <name>.abc / <name>.vocals.mp3 beside each file)
//   ... -- music [id ...]                                               cut / loop / master the takes chosen in tools/audio/music/tracks.json
//   ... -- manifest                                                     re-measure everything on disk, write manifest.json + tools/audio/analysis.txt
//   ... -- all                                                          sfx + jingles + phone + music + manifest
//   ... -- list
// Options: --root <repo dir>   --ffmpeg <path to ffmpeg.exe>
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PeAudio;

public static class Program
{
    public static string Root = @"C:\source\PartyElephant";
    static string AudioDir => Path.Combine(Root, "game", "assets", "audio");
    static string ToolDir => Path.Combine(Root, "tools", "audio");
    static string PhoneDir => Path.Combine(Root, "web", "play", "audio");
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = Inv; CultureInfo.CurrentCulture = Inv;
        var names = new List<string>(); bool loopFlag = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--root" && i + 1 < args.Length) Root = args[++i];
            else if (args[i] == "--ffmpeg" && i + 1 < args.Length) Io.Ffmpeg = args[++i];
            else if (args[i] == "--loop") loopFlag = true;
            else names.Add(args[i]);
        }
        if (names.Count == 0) { Console.WriteLine("usage: sfx [ids] | jingles | phone | analyze [--loop] <files> | music [ids] | manifest | all | list   [--root dir] [--ffmpeg path]"); return 1; }
        Sfx.KenneyDir = Path.Combine(ToolDir, "_downloads", "kenney"); Sfx.Build();
        string cmd = names[0].ToLowerInvariant(); var rest = names.Skip(1).ToList();
        try
        {
            switch (cmd)
            {
                case "list":
                    foreach (var d in Sfx.All) Console.WriteLine($"sfx    {d.Cat,-9} {d.Id,-20} x{d.Vars} {(d.Loop ? "loop " : "")}{d.Desc}  [{d.Source}]");
                    foreach (var j in Jingles.All.Concat(GameStings.All)) Console.WriteLine($"jingle           {j.id,-20} {j.desc}");
                    foreach (var p in Phone.All) Console.WriteLine($"phone            {p.id,-20} {p.desc}");
                    return 0;
                case "sfx": return BuildSfx(rest);
                case "jingles": return BuildJingles();
                case "phone": return BuildPhone();
                case "analyze": return Analyze(rest, loopFlag);
                case "music": return BuildMusic(rest);
                case "manifest": return WriteManifest();
                case "fingerprint": return FingerprintCmd(rest, loopFlag);
                case "listen": return Listen.Run(rest);
                case "enc":   // diagnostic: encode a file with the tool's own Vorbis writer:  enc <in> <out.ogg> [quality 0..1]
                    Io.WriteOgg(rest[1], Io.Decode(rest[0]), rest.Count > 2 ? float.Parse(rest[2], Inv) : 0.6f, "test", false); return 0;
                case "cmp": return Compare(rest[0], rest[1]);
                case "seam":
                    {   // spot check: writes work/seam_<id>.wav = the last 4 s before each loop end followed by 4 s from the loop start
                        var man = JsonNode.Parse(File.ReadAllText(Path.Combine(AudioDir, "manifest.json")))!["music"]!.AsObject();
                        foreach (var kv in man)
                        {
                            if (!(bool)kv.Value!["loop"]! || (rest.Count > 0 && !rest.Contains(kv.Key))) continue;
                            var s = Io.Decode(Path.Combine(AudioDir, (string)kv.Value["file"]!)); int off = A.N((double)kv.Value["loop_offset"]!), w = A.N(4);
                            var o = new St(2 * w); Array.Copy(s.L, s.Len - w, o.L, 0, w); Array.Copy(s.R, s.Len - w, o.R, 0, w); Array.Copy(s.L, off, o.L, w, w); Array.Copy(s.R, off, o.R, w, w);
                            double before = A.ToDb(D.Rms(o.L.AsSpan(w - 4800, 4800).ToArray())), after = A.ToDb(D.Rms(o.L.AsSpan(w, 4800).ToArray())), step = Math.Abs(o.L[w] - o.L[w - 1]);
                            Io.WriteWav(Path.Combine(ToolDir, "work", $"seam_{kv.Key}.wav"), o);
                            // the step across the seam is only a click if it is larger than the steps the music makes anyway around it
                            double natural = 0; for (int i = w - 300; i < w + 300; i++) if (i != w) natural = Math.Max(natural, Math.Abs(o.L[i] - o.L[i - 1]));
                            int pk = 0; for (int i = 0; i < s.Len; i++) if (Math.Abs(s.L[i]) > Math.Abs(s.L[pk])) pk = i;
                            Console.WriteLine($"  {kv.Key,-14} level 100 ms before seam {before:F1} dB, after {after:F1} dB; step at seam {step:F4} vs largest nearby step {natural:F4}{(step > natural * 1.5 ? "  <-- CLICK?" : "")}; file peak {A.ToDb(Math.Abs(s.L[pk])):F1} dB at {(double)pk / A.SR:F2}s");
                        }
                        return 0;
                    }
                case "all": { int rc = BuildSfx(rest) | BuildJingles() | BuildPhone() | BuildMusic(rest); return rc | WriteManifest(); }
                default: Console.Error.WriteLine("unknown command " + cmd); return 1;
            }
        }
        catch (Exception ex) { Console.Error.WriteLine("FATAL: " + ex); return 2; }
    }

    /// <summary>Diagnostic: how a decoded file b differs from its source a. Aligns b (offset search +-3000 samples), then reports
    /// the waveform SNR, the low-frequency (below 150 Hz) SNR, and every burst where the error exceeds 0.3 of full scale.</summary>
    static int Compare(string pa, string pb)
    {
        var a = Io.Decode(pa); var b = Io.Decode(pb); int w = Math.Min(A.SR, Math.Min(a.Len, b.Len) / 2), mid = Math.Min(a.Len, b.Len) / 2 - w / 2, lag = 0; double bc = -2;
        for (int l = -3000; l <= 3000; l++)
        {
            double ab = 0, aa = 0, bb = 0;
            for (int i = 0; i < w; i += 2) { int j = mid + i + l; if (j < 0 || j >= b.Len) continue; double x = a.L[mid + i], y = b.L[j]; ab += x * y; aa += x * x; bb += y * y; }
            double c = ab / Math.Sqrt(aa * bb + 1e-20); if (c > bc) { bc = c; lag = l; }
        }
        int from = Math.Max(0, -lag) + 2400, to = Math.Min(a.Len, b.Len - lag) - 2400, n = to - from; var x0 = new float[n]; var y0 = new float[n];
        for (int i = 0; i < n; i++) { x0[i] = a.L[from + i]; y0[i] = b.L[from + i + lag]; }
        double Snr(float[] p, float[] q) { double e = 0, s = 0; for (int i = 0; i < p.Length; i++) { double d = p[i] - q[i]; e += d * d; s += p[i] * p[i]; } return 10 * Math.Log10(Math.Max(s, 1e-20) / Math.Max(e, 1e-20)); }
        double worst = 0; int at = 0, bursts = 0, last = -100000; var where = new StringBuilder();
        for (int i = 0; i < n; i++)
        {
            double e = Math.Abs(x0[i] - y0[i]); if (e > worst) { worst = e; at = i; }
            if (e > 0.3) { if (i - last > 4800) { bursts++; if (bursts <= 12) where.Append($" {(double)(from + i) / A.SR:F2}s"); } last = i; }
        }
        Console.WriteLine($"{Path.GetFileName(pb)} vs {Path.GetFileName(pa)}: offset {lag} samples (corr {bc:F4}), SNR {Snr(x0, y0):F1} dB, below 150 Hz {Snr(D.Lp(x0, 150), D.Lp(y0, 150)):F1} dB, largest error {worst:F3} at {(double)(from + at) / A.SR:F3}s, bursts > 0.3: {bursts}{where}");
        return 0;
    }

    static bool IsMono(St s) { for (int i = 0; i < s.Len; i++) if (s.L[i] != s.R[i]) return false; return true; }
    static string SfxFile(SfxDef d, int v, string ext) => d.Vars > 1 ? $"{d.Id}_{v + 1}.{ext}" : $"{d.Id}.{ext}";

    static int BuildSfx(List<string> only)
    {
        var defs = Sfx.All.Where(d => only.Count == 0 || only.Contains(d.Id)).ToList(); int failed = 0; string dir = Path.Combine(AudioDir, "sfx");
        Parallel.ForEach(defs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) }, d =>
        {
            for (int v = 0; v < d.Vars; v++)
            {
                try
                {
                    var s = d.Build(new Rng(d.Id, v), v);
                    if (!d.Loop) s = D.Trim(s);
                    // Level by ear, not by peak: PeakDb -6 means "a normal effect" = -17 LUFS in its loudest window; quieter / louder
                    // sounds shift with it. Spiky sounds are pushed into a limiter (at most 8 dB) and nothing exceeds -1 dBFS.
                    double target = -17 + (d.PeakDb + 6), gain = target - Meter.EventLoudness(s), room = -1 - A.ToDb(s.Peak());
                    gain = Math.Min(gain, room + (d.Loop ? 0 : 8)); s.Gain(A.Db(gain));
                    if (A.ToDb(s.Peak()) > -1) s = D.Limit(s, -1.0, 1.5, 60);
                    foreach (var ext in new[] { "wav", "ogg" }) { var old = Path.Combine(dir, SfxFile(d, v, ext)); if (File.Exists(old)) File.Delete(old); }
                    bool ogg = false;   // WAV only: the managed Vorbis encoder is not clean enough (see docs/AUDIO.md); loops carry a smpl chunk
                    if (ogg) Io.WriteOgg(Path.Combine(dir, SfxFile(d, v, "ogg")), s, 0.5f, d.Id, d.Loop);
                    else Io.WriteWav(Path.Combine(dir, SfxFile(d, v, "wav")), s.L, IsMono(s) ? null : s.R, d.Loop);
                    lock (Inv) Console.WriteLine($"  {SfxFile(d, v, ogg ? "ogg" : "wav"),-28} {s.Seconds,5:F2}s  peak {A.ToDb(s.Peak()),6:F1} dB");
                }
                catch (Exception ex) { Interlocked.Increment(ref failed); lock (Inv) Console.Error.WriteLine($"FAILED {d.Id} variant {v + 1}: {ex.Message}"); }
            }
        });
        Console.WriteLine($"sfx: {defs.Sum(d => d.Vars)} files, {failed} failed"); return failed == 0 ? 0 : 2;
    }

    static int BuildJingles()
    {
        foreach (var (id, desc, build) in Jingles.All.Concat(GameStings.All))
        {
            var s = Music.Master(D.Trim(build(new Rng(id))), -15, -2.2); Io.WriteWav(Path.Combine(AudioDir, "music", id + ".wav"), s);
            Console.WriteLine($"  music/{id}.wav {s.Seconds:F2}s {Meter.Measure(s)}");
        }
        // Synthesized stand-in loops: masters for encode_music.sh. Mastered on three tiled copies and the middle one kept, so the
        // filter and limiter states at the end of the loop are the ones the start expects.
        foreach (var p in Compose.All)
        {
            var one = p.Build(new Rng("compose_" + p.Id)); int n = one.Len; var tiled = new St(3 * n);
            for (int k = 0; k < 3; k++) { Array.Copy(one.L, 0, tiled.L, k * n, n); Array.Copy(one.R, 0, tiled.R, k * n, n); }
            var m = D.Each(tiled, c => D.Hp(c, 28)); m.Gain(A.Db(-16 - Meter.Lufs(one))); m = D.Limit(m, -1.5); var o = m.Slice(n, 2 * n);
            o.Gain(A.Db(-16 - Meter.Lufs(o))); if (A.ToDb(o.Peak()) > -1.5) o = D.Limit(o, -1.5);
            Io.WriteWav(Path.Combine(ToolDir, "work", "masters", p.Id + "_synth.wav"), o);
            Console.WriteLine($"  master {p.Id}_synth.wav {o.Seconds:F2}s ({o.Len} samples)  {Meter.Measure(o)}");
        }
        return 0;
    }

    static int BuildPhone()
    {
        string work = Path.Combine(ToolDir, "work", "phone"); Directory.CreateDirectory(work); Directory.CreateDirectory(PhoneDir);
        foreach (var (id, desc, peak, build) in Phone.All)
        {
            var x = D.Hp(build(new Rng("phone_" + id)), 260); x = D.Biquad(x, D.F.Peak, 2800, 0.8, 3); var s = D.Trim(St.FromMono(x)); { double g = Math.Min(-11 + (peak + 3) - Meter.EventLoudness(s), -1.5 - A.ToDb(s.Peak()) + 6); s.Gain(A.Db(g)); if (A.ToDb(s.Peak()) > -1.5) s = D.Limit(s, -1.5, 1.5, 60); }
            // 44.1 kHz mono keeps the files tiny and plays everywhere
            var m = D.Resample(s.L, 44100.0 / A.SR); string wav = Path.Combine(work, id + ".wav"); Io.WriteWav(wav, m, null, false, 44100);
            Io.RunFfmpeg($"-v error -y -i \"{wav}\" -c:a aac -b:a 80k -ac 1 -movflags +faststart \"{Path.Combine(PhoneDir, id + ".m4a")}\"");
            // CapCut's ffmpeg has no working MP3 encoder: the .mp3 fallbacks are made by tools/audio/phone_mp3.sh from the WAVs in work/phone
            Console.WriteLine($"  phone {id,-10} {s.Seconds:F2}s  m4a {new FileInfo(Path.Combine(PhoneDir, id + ".m4a")).Length} B");
        }
        return 0;
    }

    static int Analyze(List<string> files, bool loop)
    {
        var results = new List<(string file, double score, string text)>();
        foreach (var f in files.SelectMany(p => Directory.Exists(p) ? Directory.GetFiles(p, "*.mp3").Where(x => !x.EndsWith(".vocals.mp3")) : new[] { p }))
        {
            string stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(f))!, Path.GetFileNameWithoutExtension(f));
            string text = Music.Analyze(f, stem + ".abc", stem + ".vocals.mp3", loop, out _, out double score); Console.Write(text); results.Add((f, score, text));
        }
        return 0;
    }

    /// <summary>fingerprint &lt;out.json&gt; [--loop] [ref:]&lt;file|dir&gt;...  Listening proxies per file (see MusicFingerprint.cs). Files prefixed "ref:" are
    /// shipped tracks used as the reference for the diversity distance; the others are candidate takes (loop-analysed with --loop).</summary>
    static double ManifestBpm(string id)
    {
        try { var m = JsonNode.Parse(File.ReadAllText(Path.Combine(AudioDir, "manifest.json")))!["music"]![id]; return m?["bpm"] is JsonNode b ? (double)b : 0; } catch { return 0; }
    }
    static int FingerprintCmd(List<string> args, bool loop)
    {
        string outPath = args[0]; var refs = new List<Music.Fp>(); var takes = new List<(Music.Fp fp, string path)>();
        foreach (var a in args.Skip(1))
        {
            bool isRef = a.StartsWith("ref:"); string p = isRef ? a[4..] : a;
            var files = Directory.Exists(p) ? Directory.GetFiles(p).Where(x => new[] { ".mp3", ".ogg", ".flac", ".wav" }.Contains(Path.GetExtension(x).ToLowerInvariant()) && !x.EndsWith(".vocals.mp3")).OrderBy(x => x).ToArray() : new[] { p };
            foreach (var f in files)
            {
                string name = Path.GetFileNameWithoutExtension(f); if (isRef && refs.Any(r => r.Name == name)) continue; if (!isRef && takes.Any(t => t.fp.Name == name)) continue;
                double hint = isRef ? ManifestBpm(name) : Music.BpmFromAbc(Path.ChangeExtension(f, ".abc")); if (isRef && name.Contains("sting")) continue;
                var fp = Music.Fingerprint(name, Io.Decode(f), hint, !isRef && loop); Console.WriteLine($"  {name,-24} {fp.Seconds,6:F1}s {fp.Lufs,6:F1} LUFS {fp.Bpm,6:F1} BPM {fp.Key,-9} score {fp.Score,6:F2} {string.Join("; ", fp.Flags)}");
                if (isRef) refs.Add(fp); else takes.Add((fp, f));
            }
        }
        foreach (var t in takes) Music.FillNearest(t.fp, refs);
        var arr = new JsonArray();
        foreach (var r in refs) { var o = Music.ToJson(r); o["ref"] = true; arr.Add(o); }
        foreach (var t in takes) { var o = Music.ToJson(t.fp); o["ref"] = false; o["file"] = Path.GetFileName(t.path); arr.Add(o); }
        File.WriteAllText(outPath, arr.ToJsonString(Pretty)); Console.WriteLine($"wrote {outPath}: {refs.Count} references, {takes.Count} takes"); return 0;
    }

    static int BuildMusic(List<string> only)
    {
        string tracksPath = Path.Combine(ToolDir, "music", "tracks.json"); if (!File.Exists(tracksPath)) { Console.WriteLine("music: no tracks.json yet"); return 0; }
        var tracks = JsonNode.Parse(File.ReadAllText(tracksPath))!.AsArray(); string loopsPath = Path.Combine(ToolDir, "music", "loops.json");
        var loops = File.Exists(loopsPath) ? JsonNode.Parse(File.ReadAllText(loopsPath))!.AsObject() : new JsonObject(); string cand = Path.Combine(ToolDir, "candidates");
        foreach (var t in tracks)
        {
            string id = (string)t!["id"]!; if (only.Count > 0 && !only.Contains(id)) continue;
            string src = (string)t["source"]!; string file = new[] { ".flac", ".wav", ".mp3" }.Select(e => Path.Combine(cand, src + e)).FirstOrDefault(File.Exists);
            if (file == null) { Console.Error.WriteLine($"  {id}: source {src} not found in candidates/"); continue; }
            bool loop = (bool?)t["loop"] ?? true; var s = Io.Decode(file); double bpm = Music.BpmFromAbc(Path.Combine(cand, src + ".abc")); var meta = new JsonObject { ["source"] = Path.GetFileName(file) };
            St outp; double loopOffset = 0;
            if (loop)
            {
                LoopFit fit;
                if (t["start"] != null && t["end"] != null) fit = new LoopFit { Start = A.N((double)t["start"]!), End = A.N((double)t["end"]!), Found = true };
                else
                {
                    var log = new StringBuilder(); double minLen = (double?)t["minLen"] ?? Math.Min(Math.Max(24, s.Seconds * 0.45), s.Seconds - 12);
                    fit = Music.FindLoop(s, bpm, minLen, (double?)t["maxStart"] ?? s.Seconds * 0.4, (double?)t["minStart"] ?? 0, log); Console.WriteLine($"  {id}: {log}");
                    meta["mismatch"] = Math.Round(fit.Ratio, 3); meta["seam_corr"] = Math.Round(fit.Corr, 3);
                }
                bool intro = (bool?)t["keepIntro"] ?? true;
                var m = Music.Master(s); var rendered = Music.RenderLoop(m, fit);
                if (intro && fit.StartSec > 0.4) { outp = rendered; loopOffset = fit.StartSec; }
                else { outp = rendered.Slice(fit.Start, rendered.Len); loopOffset = 0; }
                // master again on the final cut so the loudness target holds for what is actually played
                double l = Meter.Lufs(outp); outp.Gain(A.Db(-16 - l)); outp = D.Limit(outp, -1.5); D.Fade(outp, loopOffset > 0 ? 0.01 : 0, 0);
                meta["loop_start_sec"] = Math.Round(fit.StartSec, 4); meta["loop_end_sec"] = Math.Round(fit.EndSec, 4);
            }
            else
            {
                double a = (double?)t["start"] ?? 0, b = (double?)t["end"] ?? s.Seconds, fo = (double?)t["fadeOut"] ?? 0.4;
                outp = s.Slice(Math.Max(0, A.N(a) - 1), Math.Min(s.Len, A.N(b))); outp = D.Trim(outp, -55, 0.05); D.Fade(outp, 0.005, fo); outp = Music.Master(outp);
            }
            var tiers = t["tiers"]?.AsArray().Select(x => (double)x!).ToArray() ?? new[] { (double?)t["speed"] ?? 1.0 }; var tierMeta = new JsonArray();
            for (int k = 0; k < tiers.Length; k++)
            {
                string name = tiers.Length > 1 ? $"{id}_{k + 1}" : id; var o = outp; int offS = (int)Math.Round(loopOffset * A.SR);
                if (Math.Abs(tiers[k] - 1) > 1e-6)
                {
                    // Speed tier: resample with the loop continuation appended, so the filter sees at the end of the file what the
                    // player will actually play next; the loop length is rounded to whole samples and the offset follows from it.
                    int pad = 4096, body = outp.Len - offS; var ext = new St(outp.Len + pad); Array.Copy(outp.L, ext.L, outp.Len); Array.Copy(outp.R, ext.R, outp.Len);
                    for (int i = 0; i < pad; i++) { ext.L[outp.Len + i] = loop ? outp.L[offS + i % body] : 0; ext.R[outp.Len + i] = loop ? outp.R[offS + i % body] : 0; }
                    var rs = D.Resample(ext, 1 / tiers[k]); int len = (int)Math.Round(outp.Len / tiers[k]); offS = (int)Math.Round(offS / tiers[k]);
                    o = D.Limit(rs.Slice(0, len), -1.5);
                }
                // The master is the deliverable of this step; encode_music.sh turns it into OGG with libvorbis and `verify` checks the result.
                Io.WriteWav(Path.Combine(ToolDir, "work", "masters", name + ".wav"), o);
                Console.WriteLine($"  master {name}.wav {o.Seconds:F2}s ({o.Len} samples) loop_offset {(double)offS / A.SR:F4}  {Meter.Measure(o)}");
                tierMeta.Add(new JsonObject { ["file"] = name + ".ogg", ["speed"] = tiers[k], ["samples"] = o.Len, ["loop_offset"] = Math.Round((double)offS / A.SR, 6), ["bpm"] = Math.Round(bpm * tiers[k], 1) });
            }
            meta["bpm"] = bpm; meta["files"] = tierMeta; loops[id] = meta;
        }
        File.WriteAllText(loopsPath, loops.ToJsonString(Pretty)); return 0;
    }

    static int WriteManifest()
    {
        var sb = new StringBuilder(); sb.AppendLine("Party Elephant audio analysis (written by `PeAudio manifest`; music target -16 LUFS, SFX peaks <= -1 dBFS)"); sb.AppendLine();
        var music = new JsonObject(); var sfx = new JsonObject(); int problems = 0;
        string tracksPath = Path.Combine(ToolDir, "music", "tracks.json"), loopsPath = Path.Combine(ToolDir, "music", "loops.json");
        var tracks = File.Exists(tracksPath) ? JsonNode.Parse(File.ReadAllText(tracksPath))!.AsArray() : new JsonArray();
        var loops = File.Exists(loopsPath) ? JsonNode.Parse(File.ReadAllText(loopsPath))!.AsObject() : new JsonObject();
        sb.AppendLine("== music");
        void AddMusic(string id, string file, bool loop, double loopOffset, double gain, string desc, double bpm, string source, string license, JsonObject extra = null)
        {
            string p = Path.Combine(AudioDir, "music", file); if (!File.Exists(p)) { sb.AppendLine($"  MISSING {file}"); problems++; return; }
            var s = Io.Decode(p); var lv = Meter.Measure(s);
            var o = new JsonObject { ["file"] = "music/" + file, ["loop"] = loop, ["loop_offset"] = loopOffset, ["gain_db"] = gain, ["duration"] = Math.Round(s.Seconds, 3), ["lufs"] = Math.Round(lv.Lufs, 1) };
            if (bpm > 0) o["bpm"] = bpm; o["desc"] = desc; o["source"] = source; o["license"] = license; if (extra != null) foreach (var kv in extra) o[kv.Key] = kv.Value?.DeepClone();
            music[id] = o; if (lv.TruePeakDb > -0.9 || Math.Abs(lv.Lufs + 16) > 1.6) problems++;
            sb.AppendLine($"  {id,-22} {file,-26} {s.Seconds,7:F2}s {(loop ? $"loop@{loopOffset,6:F2}" : "one-shot  ")} {lv}");
            // the encoded file against its master: same length, no time offset, no codec error bursts
            string master = Path.Combine(ToolDir, "work", "masters", Path.GetFileNameWithoutExtension(file) + ".wav");
            if (file.EndsWith(".ogg") && File.Exists(master))
            {
                var ms = Io.ReadWav(master).s; var (lag, corr) = Io.OggLag(p, ms); var (snr, worst, worstAt, rise) = Io.VerifyOgg(p, ms);
                bool bad = s.Len != ms.Len || lag != 0 || worst > 0.25 || snr < 18;
                sb.AppendLine($"      vs master: {s.Len} / {ms.Len} samples, offset {lag}, SNR {snr:F1} dB, largest sample error {worst:F3} at {worstAt:F2}s{(bad ? "   <-- ENCODE PROBLEM" : "   ok")}"); if (bad) problems++;
            }
            else if (file.EndsWith(".ogg")) sb.AppendLine("      vs master: no master in work/masters (run `PeAudio music` to check the encode)");
            if (loop)
            {   // loop seam: the step from the last sample to the loop start must not exceed what the music does anyway around it
                int off = (int)Math.Round(loopOffset * A.SR), n = s.Len; double step = Math.Abs(s.L[off] - s.L[n - 1]), natural = 0;
                for (int i = 1; i < 300; i++) natural = Math.Max(natural, Math.Max(Math.Abs(s.L[n - i] - s.L[n - i - 1]), Math.Abs(s.L[off + i] - s.L[off + i - 1])));
                bool click = step > natural * 1.5 + 0.002; if (click) problems++;
                sb.AppendLine($"      seam: step {step:F4} vs largest nearby step {natural:F4}{(click ? "   <-- CLICK" : "   ok")}");
            }
        }
        foreach (var t in tracks)
        {
            string id = (string)t!["id"]!; if (loops[id] is not JsonObject m) { sb.AppendLine($"  NOT BUILT {id}"); problems++; continue; }
            var files = m["files"]!.AsArray(); bool loop = (bool?)t["loop"] ?? true; string desc = (string)t["desc"] ?? "";
            for (int k = 0; k < files.Count; k++)
            {
                var f = files[k]!; string name = Path.GetFileNameWithoutExtension((string)f["file"]!);
                var extra = files.Count > 1 ? new JsonObject { ["tier"] = k + 1, ["tier_of"] = id, ["speed"] = (double)f["speed"]! } : t["variantOf"] != null ? new JsonObject { ["variant_of"] = (string)t["variantOf"]!, ["speed"] = (double)f["speed"]! } : null;
                AddMusic(name, (string)f["file"]!, loop, (double)f["loop_offset"]!, (double?)t["gain_db"] ?? 0, desc + (files.Count > 1 ? $" (intensity tier {k + 1} of {files.Count})" : ""), (double)f["bpm"]!, "YuE2 take " + (string)t["source"]!, "CC BY-NC 4.0 (YuE2 output)", extra);
            }
        }
        foreach (var (id, desc, _) in Jingles.All.Concat(GameStings.All)) AddMusic(id, id + ".wav", false, 0, 0, desc, 0, "synth (tools/audio)", "original, project license");
        foreach (var p in Compose.All)
        {
            AddMusic(p.Id + "_synth", p.Id + "_synth.ogg", true, 0, 0, p.Desc + " (synthesized)", p.Bpm, "synth (tools/audio, Compose.cs)", "original, project license");
            // no YuE2 take chosen for this id: the synthesized loop stands in under the plain id so game code never has to care
            if (music[p.Id] == null && music[p.Id + "_synth"] is JsonObject so) { var alias = so.DeepClone().AsObject(); alias["stand_in"] = true; alias["desc"] = p.Desc + " (synthesized stand-in until a YuE2 take is chosen)"; music[p.Id] = alias; }
        }
        if (music["results_jingle"] == null && music["results_jingle_synth"] is JsonObject rj) { var alias = rj.DeepClone().AsObject(); alias["stand_in"] = true; alias["desc"] = "Round results jingle (synthesized stand-in until a YuE2 take is chosen)"; music["results_jingle"] = alias; }
        sb.AppendLine(); sb.AppendLine("== sfx");
        foreach (var d in Sfx.All)
        {
            var files = new JsonArray(); double dur = 0, lufs = 0;
            for (int v = 0; v < d.Vars; v++)
            {
                string f = new[] { "wav", "ogg" }.Select(e => SfxFile(d, v, e)).FirstOrDefault(x => File.Exists(Path.Combine(AudioDir, "sfx", x)));
                if (f == null) { sb.AppendLine($"  MISSING {d.Id} variant {v + 1}"); problems++; continue; }
                var s = Io.Decode(Path.Combine(AudioDir, "sfx", f)); var lv = Meter.Measure(s); files.Add("sfx/" + f); dur = Math.Max(dur, s.Seconds); lufs = lv.Lufs;
                if (lv.PeakDb > -0.95) { problems++; sb.AppendLine($"  PEAK TOO HOT {f}"); }
                sb.AppendLine($"  {d.Cat,-9} {f,-26} {s.Seconds,6:F2}s {(d.Loop ? "loop" : "    ")} event {Meter.EventLoudness(s),6:F1} LUFS  peak {lv.PeakDb,6:F1} dBFS  TP {lv.TruePeakDb,6:F1}");
            }
            sfx[d.Id] = new JsonObject { ["files"] = files, ["loop"] = d.Loop, ["gain_db"] = 0, ["category"] = d.Cat, ["duration"] = Math.Round(dur, 3), ["desc"] = d.Desc, ["source"] = d.Source, ["license"] = d.Source.Contains("Kenney") ? "CC0 (Kenney) + original" : "original, project license" };
        }
        sb.AppendLine(); sb.AppendLine("== phone (web/play/audio)"); var phone = new JsonObject();
        foreach (var (id, desc, _, _) in Phone.All)
        {
            var fl = new JsonArray(); foreach (var e in new[] { "m4a", "mp3" }) { string p = Path.Combine(PhoneDir, id + "." + e); if (File.Exists(p)) { fl.Add(id + "." + e); var s = Io.Decode(p); sb.AppendLine($"  {id + "." + e,-18} {s.Seconds,5:F2}s {new FileInfo(p).Length,6} B  {Meter.Measure(s)}"); } }
            if (fl.Count == 0) { sb.AppendLine($"  MISSING phone {id}"); problems++; }
            phone[id] = new JsonObject { ["files"] = fl, ["desc"] = desc };
        }
        var root = new JsonObject
        {
            ["version"] = 1,
            ["notes"] = "Paths are relative to game/assets/audio (res://assets/audio/). music: play on the Music bus; loop=true -> set AudioStreamOggVorbis.loop = true and loop_offset (seconds) on the loaded stream; stand_in=true marks a synthesized loop filling an id until a generated take is chosen; tier/tier_of/speed mark intensity tiers of one piece. sfx: play on the SFX bus; several files = pick one at random; loop=true WAV files carry a 'smpl' loop chunk over the whole file (Godot's WAV importer detects it; or set loop_mode = Forward in code). gain_db is the default playback gain.",
            ["music"] = music, ["sfx"] = sfx,
        };
        File.WriteAllText(Path.Combine(AudioDir, "manifest.json"), root.ToJsonString(Pretty) + "\n");
        if (Directory.Exists(PhoneDir)) File.WriteAllText(Path.Combine(PhoneDir, "manifest.json"), new JsonObject { ["version"] = 1, ["notes"] = "Use .m4a (AAC) first, .mp3 as fallback; both play on iOS Safari and Android Chrome.", ["sounds"] = phone }.ToJsonString(Pretty) + "\n");
        sb.AppendLine(); sb.AppendLine(problems == 0 ? "No problems found." : $"{problems} problem(s) found (see lines above).");
        File.WriteAllText(Path.Combine(ToolDir, "analysis.txt"), sb.ToString()); Console.Write(sb.ToString());
        // Godot import sidecars (written by the editor on first import): put the loop settings there too, so a looped track loops
        // even when it is loaded without consulting the manifest. Only existing .import files are touched.
        foreach (var kv in music)
        {
            string imp = Path.Combine(AudioDir, ((string)kv.Value!["file"]!).Replace('/', Path.DirectorySeparatorChar) + ".import"); if (!imp.EndsWith(".ogg.import") || !File.Exists(imp)) continue;
            var lines = File.ReadAllLines(imp); bool changed = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string want = lines[i].StartsWith("loop=") ? "loop=" + ((bool)kv.Value["loop"]! ? "true" : "false") : lines[i].StartsWith("loop_offset=") ? "loop_offset=" + ((double)kv.Value["loop_offset"]!).ToString("0.######", Inv) : null;
                if (want != null && want != lines[i]) { lines[i] = want; changed = true; }
            }
            if (changed) File.WriteAllText(imp, string.Join("\n", lines) + "\n");
        }
        // keep the file tables in docs/AUDIO.md current (between the GENERATED markers)
        string doc = Path.Combine(Root, "docs", "AUDIO.md");
        if (File.Exists(doc))
        {
            var md = new StringBuilder(); md.AppendLine("### Music (`game/assets/audio/music/`, bus Music)"); md.AppendLine(); md.AppendLine("| id | file | length | loop from | BPM | what | source |"); md.AppendLine("|---|---|---|---|---|---|---|");
            foreach (var kv in music) { var o = kv.Value!; md.AppendLine($"| `{kv.Key}` | `{((string)o["file"]!).Replace("music/", "")}` | {(double)o["duration"]!:F1} s | {((bool)o["loop"]! ? $"{(double)o["loop_offset"]!:F2} s" : "one-shot")} | {(o["bpm"] != null ? ((double)o["bpm"]!).ToString("0.#") : "")} | {(string)o["desc"]} | {(string)o["source"]} |"); }
            md.AppendLine(); md.AppendLine("### Sound effects (`game/assets/audio/sfx/`, bus SFX)"); md.AppendLine(); md.AppendLine("| id | files | length | what | source |"); md.AppendLine("|---|---|---|---|---|");
            foreach (var kv in sfx) { var o = kv.Value!; var fl = o["files"]!.AsArray(); string files = fl.Count == 1 ? $"`{((string)fl[0]!).Replace("sfx/", "")}`" : $"`{kv.Key}_1..{fl.Count}.wav`"; md.AppendLine($"| `{kv.Key}` | {files}{((bool)o["loop"]! ? " (loop)" : "")} | {(double)o["duration"]!:F2} s | {(string)o["desc"]} | {(string)o["source"]} |"); }
            md.AppendLine(); md.AppendLine("### Phone sounds (`web/play/audio/`)"); md.AppendLine(); md.AppendLine("| id | files | what |"); md.AppendLine("|---|---|---|");
            foreach (var kv in phone) md.AppendLine($"| `{kv.Key}` | {string.Join(", ", kv.Value!["files"]!.AsArray().Select(f => $"`{(string)f!}`"))} | {(string)kv.Value["desc"]} |");
            string text = File.ReadAllText(doc); const string b = "<!-- BEGIN GENERATED (PeAudio manifest) -->", e = "<!-- END GENERATED -->"; int i0 = text.IndexOf(b), i1 = text.IndexOf(e);
            if (i0 >= 0 && i1 > i0) File.WriteAllText(doc, text[..(i0 + b.Length)] + "\n\n" + md.ToString().Replace("\r\n", "\n") + "\n" + text[i1..]);
        }
        Console.WriteLine($"manifest: {music.Count} music, {sfx.Count} sfx ids, {phone.Count} phone sounds; problems {problems}"); return 0;
    }
}
