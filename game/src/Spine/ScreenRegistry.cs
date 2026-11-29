using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;

namespace PartyElephant.Game;

/// <summary>
/// Key → screen factory, and minigame id → renderer factory. Filled automatically from <see cref="ScreenAttribute"/>
/// and <see cref="MinigameViewAttribute"/> on classes of this assembly (scan at first use), plus anything registered
/// in code with <see cref="Register"/> / <see cref="RegisterMinigameView"/>. The highest priority wins; ties go to
/// the later registration. <c>--screens=debug</c> makes the debug screens win everywhere (for comparing).
/// </summary>
public static class ScreenRegistry
{
    public const int DebugPriority = 0;
    public const int DefaultPriority = 100;

    public sealed record Entry(string Key, int Priority, string Source, Func<Node> Factory);

    private static readonly Dictionary<string, List<Entry>> Screens = new();
    private static readonly Dictionary<string, List<Entry>> Views = new();
    private static bool _scanned;

    /// <summary>Registers a screen factory in code (the factory must return a Control).</summary>
    public static void Register(string key, Func<Control> factory, int priority = DefaultPriority, string source = "code") =>
        Add(Screens, new Entry(key, priority, source, factory));

    /// <summary>Registers a minigame renderer factory in code (must return a Node implementing IMinigameView).</summary>
    public static void RegisterMinigameView(string minigameId, Func<Node> factory, int priority = DefaultPriority, string source = "code") =>
        Add(Views, new Entry(minigameId, priority, source, factory));

    private static void Add(Dictionary<string, List<Entry>> map, Entry e)
    {
        if (!map.TryGetValue(e.Key, out var list)) map[e.Key] = list = new();
        list.Add(e);
    }

    private static bool PreferDebug => Args.Value("screens") == "debug";

    private static Entry? Best(Dictionary<string, List<Entry>> map, string key)
    {
        Scan();
        if (!map.TryGetValue(key, out var list) || list.Count == 0) return null;
        if (PreferDebug) return list.OrderBy(e => e.Priority).First();
        Entry best = list[0];
        foreach (var e in list) if (e.Priority >= best.Priority) best = e;
        return best;
    }

    /// <summary>Creates the winning screen for a key; null when nothing is registered (or it failed to build).</summary>
    public static Control? CreateScreen(string key)
    {
        var e = Best(Screens, key);
        if (e is null) return null;
        try
        {
            var node = e.Factory();
            if (node is Control c) return c;
            Log.Error("screens", $"screen '{key}' from {e.Source} is a {node?.GetType().Name}, not a Control");
            node?.QueueFree();
        }
        catch (Exception ex) { Log.Error("screens", $"screen '{key}' from {e.Source} failed to build", ex); }
        return null;
    }

    /// <summary>Creates the winning renderer for a minigame id (null when none).</summary>
    public static Node? CreateMinigameView(string minigameId)
    {
        var e = Best(Views, minigameId) ?? Best(Views, "*");
        if (e is null) return null;
        try
        {
            var node = e.Factory();
            if (node is IMinigameView) return node;
            Log.Error("screens", $"minigame view '{minigameId}' from {e.Source} does not implement IMinigameView");
            node?.QueueFree();
        }
        catch (Exception ex) { Log.Error("screens", $"minigame view '{minigameId}' from {e.Source} failed to build", ex); }
        return null;
    }

    public static string? SourceOf(string key) => Best(Screens, key)?.Source;
    public static string? ViewSourceOf(string minigameId) => (Best(Views, minigameId) ?? Best(Views, "*"))?.Source;

    /// <summary>All registrations, for the log and the debug panel.</summary>
    public static IEnumerable<Entry> AllScreens { get { Scan(); return Screens.Values.SelectMany(x => x); } }
    public static IEnumerable<Entry> AllViews { get { Scan(); return Views.Values.SelectMany(x => x); } }

    private static void Scan()
    {
        if (_scanned) return;
        _scanned = true;
        Type[] types;
        try { types = typeof(ScreenRegistry).Assembly.GetTypes(); }
        catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t is not null).ToArray()!; }
        foreach (var t in types)
        {
            if (t.IsAbstract) continue;
            foreach (var a in t.GetCustomAttributes<ScreenAttribute>(false))
                Add(Screens, new Entry(a.Key, a.Priority, t.FullName ?? t.Name, Factory(t, a.Scene)));
            foreach (var a in t.GetCustomAttributes<MinigameViewAttribute>(false))
                Add(Views, new Entry(a.MinigameId, a.Priority, t.FullName ?? t.Name, Factory(t, a.Scene)));
        }
        foreach (var key in Screens.Keys.OrderBy(k => k))
            Log.Info("screens", $"screen '{key}': {string.Join(", ", Screens[key].OrderByDescending(e => e.Priority).Select(e => $"{e.Source}({e.Priority})"))}");
        foreach (var key in Views.Keys.OrderBy(k => k))
            Log.Info("screens", $"minigame view '{key}': {string.Join(", ", Views[key].OrderByDescending(e => e.Priority).Select(e => $"{e.Source}({e.Priority})"))}");
    }

    private static Func<Node> Factory(Type t, string? scene)
    {
        if (!string.IsNullOrEmpty(scene))
            return () =>
            {
                var packed = ResourceLoader.Load<PackedScene>(scene) ?? throw new InvalidOperationException($"cannot load {scene}");
                return packed.Instantiate();
            };
        return () => (Node)(Activator.CreateInstance(t) ?? throw new InvalidOperationException($"cannot create {t.Name}"));
    }
}
