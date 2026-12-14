using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace PartyElephant.Game;

/// <summary>
/// Command-line switches of the game (user args, after <c>--</c> when started through the Godot executable; an
/// exported PartyElephant.exe also accepts them directly). Forms: <c>--name</c>, <c>--name=value</c>,
/// <c>--name value</c> (only for switches listed in <see cref="TakesValue"/>). Full list: docs/ARCHITECTURE.md §5.
/// </summary>
public static class Args
{
    private static Dictionary<string, string>? _map;

    /// <summary>Switches whose value may follow as the next argument (<c>--bots 8</c>).</summary>
    private static readonly HashSet<string> TakesValue = ["bots", "data", "server", "shot", "shot-at", "quit-at", "shot-dir",
        "rounds", "blur-at", "focus-at", "screens", "lang", "display-port", "autoplay-games", "prtsc-at", "hostmenu-at", "seed"];

    private static Dictionary<string, string> Map
    {
        get
        {
            if (_map is not null) return _map;
            _map = new(StringComparer.OrdinalIgnoreCase);
            var list = new List<string>(OS.GetCmdlineUserArgs());
            // An exported exe gets its switches without "--" separation; take every --switch we know from both lists.
            foreach (var a in OS.GetCmdlineArgs()) if (!list.Contains(a)) list.Add(a);
            for (int i = 0; i < list.Count; i++)
            {
                string a = list[i];
                if (!a.StartsWith("--")) continue;
                string body = a[2..];
                int eq = body.IndexOf('=');
                if (eq >= 0) { _map[body[..eq]] = body[(eq + 1)..]; continue; }
                if (TakesValue.Contains(body) && i + 1 < list.Count && !list[i + 1].StartsWith("--")) { _map[body] = list[++i]; continue; }
                _map.TryAdd(body, "");
            }
            return _map;
        }
    }

    /// <summary>True when the switch was given (with or without a value). Leading dashes optional.</summary>
    public static bool Has(string name) => Map.ContainsKey(name.TrimStart('-'));

    /// <summary>The value of <c>--name=value</c> / <c>--name value</c>; null when absent or empty.</summary>
    public static string? Value(string name) =>
        Map.TryGetValue(name.TrimStart('-'), out var v) && v.Length > 0 ? v : null;

    public static int? Int(string name) =>
        int.TryParse(Value(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) ? i : null;

    public static double? Seconds(string name) =>
        double.TryParse(Value(name), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && d >= 0 ? d : null;

    /// <summary>Comma-separated list of seconds (<c>--shot-at=5,12.5</c>).</summary>
    public static List<double> SecondsList(string name)
    {
        var res = new List<double>();
        foreach (var part in (Value(name) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double t) && t >= 0) res.Add(t);
        res.Sort();
        return res;
    }

    // ---- well-known switches ----
    /// <summary><c>--win</c>: windowed test run (1600×900) instead of borderless fullscreen.</summary>
    public static bool Windowed => Has("win");
    /// <summary><c>--mute</c>: master bus muted for the whole run (not saved).</summary>
    public static bool Mute => Has("mute");
    /// <summary><c>--dev</c>: passed to the server (dev phone transport, dev tools in the host menu).</summary>
    public static bool Dev => Has("dev");
    /// <summary><c>--autoplay</c>: the spine drives a whole game by itself (needs <c>--dev</c> and bots).</summary>
    public static bool Autoplay => Has("autoplay");
    /// <summary>Real window focus changes are ignored (harness runs; implied by --autoplay and --shot).</summary>
    public static bool IgnoreFocus => Has("ignore-focus") || Autoplay || Has("shot") || Has("shot-dir");
}
