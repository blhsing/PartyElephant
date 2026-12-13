// Listening page for picking among takes: one block per track role, every take (and the shipped default) with an audio player,
// a one-line description and the measured numbers (see MusicFingerprint.cs). Written by `PeAudio listen <spec.json> <out.html> <fp.json>...`.
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace PeAudio;

public static class Listen
{
    static string H(string? s) => WebUtility.HtmlEncode(s ?? "");
    static string N(JsonNode? n, string fmt = "0.0") => n is null ? "" : ((double)n).ToString(fmt, System.Globalization.CultureInfo.InvariantCulture);

    public static int Run(List<string> args)
    {
        var spec = JsonNode.Parse(File.ReadAllText(args[0]))!.AsObject(); string outPath = args[1];
        var fps = new Dictionary<string, JsonObject>();
        foreach (var p in args.Skip(2)) foreach (var o in JsonNode.Parse(File.ReadAllText(p))!.AsArray()) { var jo = o!.AsObject(); fps[(string)jo["name"]!] = jo; }
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>").Append(H((string?)spec["title"])).Append("</title><style>");
        sb.Append("body{font:15px/1.45 system-ui,Segoe UI,sans-serif;margin:0;background:#14161c;color:#e8e8ee}main{max-width:1100px;margin:0 auto;padding:24px}h1{margin:.2em 0}h2{margin:1.6em 0 .3em;border-bottom:2px solid #3a4152;padding-bottom:.2em}");
        sb.Append("h3{margin:1.3em 0 .4em;color:#ffd479}.note{color:#aab;max-width:80ch}.take{background:#1d212b;border:1px solid #2c3345;border-radius:8px;padding:10px 14px;margin:8px 0}.take.def{border-color:#5fd38d;box-shadow:0 0 0 1px #5fd38d55}");
        sb.Append(".name{font-weight:600}.badge{display:inline-block;background:#5fd38d;color:#06210f;border-radius:4px;padding:0 6px;margin-left:8px;font-size:12px;font-weight:700}.badge.alt{background:#44506b;color:#dde}.badge.warn{background:#d9a441;color:#2a1b00}");
        sb.Append("audio{width:100%;margin:6px 0}table{border-collapse:collapse;font-size:13px}td,th{padding:1px 12px 1px 0;text-align:left;white-space:nowrap}th{color:#8e97ad;font-weight:500}.flags{color:#e8b25a;font-size:13px}.desc{color:#cfd3df}code{background:#262c3b;padding:0 4px;border-radius:3px}</style></head><body><main>");
        sb.Append("<h1>").Append(H((string?)spec["title"])).Append("</h1>");
        foreach (var para in spec["intro"]!.AsArray()) sb.Append("<p class=\"note\">").Append(H((string?)para)).Append("</p>");
        foreach (var sec in spec["sections"]!.AsArray())
        {
            sb.Append("<h2>").Append(H((string?)sec!["title"])).Append("</h2>");
            if (sec["note"] != null) sb.Append("<p class=\"note\">").Append(H((string?)sec["note"])).Append("</p>");
            foreach (var g in sec["groups"]!.AsArray())
            {
                sb.Append("<h3>").Append(H((string?)g!["label"])).Append("</h3>");
                if (g["note"] != null) sb.Append("<p class=\"note\">").Append(H((string?)g["note"])).Append("</p>");
                foreach (var it in g["items"]!.AsArray())
                {
                    bool def = (bool?)it!["default"] ?? false; string fpName = (string?)it["fp"] ?? (string)it["name"]!; fps.TryGetValue(fpName, out var f);
                    sb.Append("<div class=\"take").Append(def ? " def" : "").Append("\"><div><span class=\"name\">").Append(H((string?)it["name"])).Append("</span>");
                    sb.Append(def ? "<span class=\"badge\">DEFAULT (shipped)</span>" : "<span class=\"badge alt\">alternative</span>");
                    if (it["badge"] != null) sb.Append("<span class=\"badge warn\">").Append(H((string?)it["badge"])).Append("</span>");
                    sb.Append("</div><div class=\"desc\">").Append(H((string?)it["desc"])).Append("</div>");
                    if (it["audio"] != null) sb.Append("<audio controls preload=\"none\" src=\"").Append(H((string?)it["audio"])).Append("\"></audio>");
                    if (f != null)
                    {
                        bool loop = (bool)f["loop"]!;
                        sb.Append("<table><tr><th>length</th><th>loudness</th><th>true peak</th><th>tempo</th><th>key</th>");
                        if (loop) sb.Append("<th>loop join</th><th>loop</th>");
                        sb.Append("<th>quiet</th><th>score</th><th>closest existing track</th></tr><tr>");
                        sb.Append($"<td>{N(f["seconds"])} s</td><td>{N(f["lufs"])} LUFS</td><td>{N(f["true_peak_db"])} dBTP</td><td>{N(f["bpm"])} BPM (halves {N(f["bpm_first_half"])} / {N(f["bpm_second_half"])})</td><td>{H((string?)f["key"])} ({N(f["key_confidence"], "0.00")})</td>");
                        if (loop) sb.Append($"<td>mismatch {N(f["loop_mismatch"], "0.00")}, seam {N(f["loop_seam_corr"], "0.00")}</td><td>{N(f["loop_start_s"])} to {N(f["loop_end_s"])} s ({N(f["loop_bars"])} bars)</td>");
                        sb.Append($"<td>longest {N(f["longest_quiet_s"])} s</td><td>{N(f["score"], "0.0")}</td><td>{H((string?)f["nearest"])} (spectral {N(f["nearest_dist"], "0.00")}, tempo x{N(f["nearest_bpm_ratio"], "0.00")}, {H((string?)f["nearest_key"])})</td></tr></table>");
                        var flags = f["flags"]!.AsArray(); if (flags.Count > 0) sb.Append("<div class=\"flags\">flags: ").Append(H(string.Join("; ", flags.Select(x => (string?)x)))).Append("</div>");
                    }
                    if (it["extra"] != null) sb.Append("<div class=\"note\">").Append(H((string?)it["extra"])).Append("</div>");
                    sb.Append("</div>");
                }
            }
        }
        sb.Append("</main></body></html>");
        File.WriteAllText(outPath, sb.ToString()); Console.WriteLine($"wrote {outPath}"); return 0;
    }
}
