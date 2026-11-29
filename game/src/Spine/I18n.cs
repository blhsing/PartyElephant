using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Game;

/// <summary>
/// TV texts in zh-TW and en (docs/ARCHITECTURE.md §0). Files <c>res://i18n/zh-TW.json</c> and <c>res://i18n/en.json</c>
/// (flat or nested JSON objects; nested keys join with dots: {"lobby":{"title":"…"}} = "lobby.title") are owned by
/// the host-screens designer. Default language: zh-TW when the OS locale is a Chinese variant, else en; after
/// connecting, the server's <c>settings.language</c> is the truth (persisted in settings.json).
/// <code>
/// label.Text = I18n.T("lobby.title");
/// label.Text = I18n.T("toast.playerJoined", ("name", p.Name));   // "{name} joined"
/// I18n.SetLanguage("en");                                       // switches now + saves through server settings
/// I18n.LanguageChanged += Relabel;
/// </code>
/// Missing key: the other language's text, then the fallback argument, then the key itself (logged once).
/// </summary>
public static class I18n
{
    public const string ZhTw = "zh-TW", En = "en";
    private static readonly Dictionary<string, Dictionary<string, string>> Tables = new();
    private static readonly HashSet<string> Missing = new();
    private static bool _loaded, _forcedPushed;

    /// <summary>Current language: "zh-TW" or "en".</summary>
    public static string Language { get; private set; } = DetectOsLanguage();
    public static bool IsZh => Language == ZhTw;
    public static event Action? LanguageChanged;

    public static string DetectOsLanguage() =>
        OS.GetLocale().StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? ZhTw : En;

    public static void Init()
    {
        if (Args.Value("lang") is "en" or "zh-TW") Language = Args.Value("lang")!;
        Reload();
        Log.Info("i18n", $"language {Language} (OS locale {OS.GetLocale()}); keys zh-TW={Count(ZhTw)} en={Count(En)}");
    }

    /// <summary>Re-reads both files (e.g. after the designer edited them).</summary>
    public static void Reload()
    {
        Tables.Clear();
        Missing.Clear();
        foreach (var lang in new[] { ZhTw, En }) Tables[lang] = LoadFile($"res://i18n/{lang}.json");
        _loaded = true;
    }

    private static int Count(string lang) => Tables.TryGetValue(lang, out var t) ? t.Count : 0;

    private static Dictionary<string, string> LoadFile(string path)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Godot.FileAccess.FileExists(path)) return map;
        try
        {
            using var doc = JsonDocument.Parse(Godot.FileAccess.GetFileAsString(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            Flatten(doc.RootElement, "", map);
        }
        catch (Exception e) { Log.Warn("i18n", $"{path}: {e.Message}"); }
        return map;
    }

    private static void Flatten(JsonElement e, string prefix, Dictionary<string, string> map)
    {
        if (e.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in e.EnumerateObject()) Flatten(p.Value, prefix.Length == 0 ? p.Name : prefix + "." + p.Name, map);
        }
        else if (e.ValueKind == JsonValueKind.String) map[prefix] = e.GetString() ?? "";
        else if (e.ValueKind != JsonValueKind.Null) map[prefix] = e.ToString();
    }

    public static bool Has(string key) => Tables.TryGetValue(Language, out var t) && t.ContainsKey(key);

    /// <summary>Text for <paramref name="key"/> in the current language.</summary>
    public static string T(string key) => Lookup(key, null);

    /// <summary>Text with a fallback when the key is in neither file (e.g. while the designer has not written it yet).</summary>
    public static string T(string key, string fallback) => Lookup(key, fallback);

    /// <summary>Text for a key in a given language ("zh-TW" / "en"), whatever the current one is; "" when missing. (Added by host-screens.)</summary>
    public static string In(string key, string lang)
    {
        if (!_loaded) Reload();
        return Tables.TryGetValue(lang, out var t) && t.TryGetValue(key, out var s) ? s : "";
    }

    /// <summary>Text with {name} placeholders replaced.</summary>
    public static string T(string key, params (string name, object? value)[] args)
    {
        var s = Lookup(key, null);
        foreach (var (n, v) in args) s = s.Replace("{" + n + "}", v?.ToString() ?? "");
        return s;
    }

    /// <summary>Picks between two inline texts by language (for code that has no key yet, e.g. debug screens).</summary>
    public static string Pick(string en, string zh) => IsZh ? zh : en;

    private static string Lookup(string key, string? fallback)
    {
        if (!_loaded) Reload();
        if (Tables.TryGetValue(Language, out var t) && t.TryGetValue(key, out var s)) return s;
        if (fallback is not null) return fallback;
        if (Tables.TryGetValue(Language == ZhTw ? En : ZhTw, out var o) && o.TryGetValue(key, out var s2)) return s2;
        if (Missing.Add(key)) Log.Debug("i18n", $"missing key '{key}' ({Language})");
        return key;
    }

    /// <summary>Localized minigame name from MinigameInfo (NameZh / NameEn).</summary>
    public static string MinigameName(MinigameInfo? info) => info is null ? "" : IsZh ? info.NameZh : info.NameEn;

    /// <summary>Switch language now and persist it through the server settings.</summary>
    public static void SetLanguage(string lang, bool persist = true)
    {
        lang = lang == En ? En : ZhTw;
        Apply(lang);
        if (persist && GameClient.Instance?.Session?.Settings is { } s && s.Language != lang)
            GameClient.Instance.ChangeSettings(x => x with { Language = lang });
    }

    /// <summary>Called by the spine whenever a SessionView arrives.</summary>
    internal static void FromSettings(GameSettings s)
    {
        if (Args.Value("lang") is { } forced)
        {
            // forced for this run: also make it the session language once, so server-side texts in the TV language
            // (bot names) match what the TV shows
            if (!_forcedPushed && forced is En or ZhTw && s.Language != forced && GameClient.Instance is { } c)
            {
                _forcedPushed = true;
                c.ChangeSettings(x => x with { Language = forced });
            }
            return;
        }
        Apply(s.Language == En ? En : ZhTw);
    }

    private static void Apply(string lang)
    {
        if (lang == Language) return;
        Language = lang;
        Log.Info("i18n", $"language → {lang}");
        TranslationServer.SetLocale(lang == ZhTw ? "zh_TW" : "en");
        LanguageChanged?.Invoke();
    }
}
